using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ArbaMcp.Nucleo
{
    /// <summary>
    /// 1.26.0 (B-4.1): lógica sin Civil 3D de editar_rasante con mismo_objeto. En vez de crear otra rasante con la lista
    /// de PVI nueva (el camino de la 1.25.0, que rompe los objetivos de elevación que apuntan al perfil y no sirve para
    /// perfiles que no son FG), el plugin vacía las entidades del MISMO perfil (ProfileEntityCollection.Clear o, como plan
    /// B, RemoveAt desde la última) y vuelve a poner los PVI y las curvas como crear_rasante. Así sirve para los perfiles
    /// de bordillo de retorno de una intersección y los «Niveles ajustados» de una glorieta, y el objeto (ObjectId,
    /// handle) no cambia. Aquí se decide qué camino toma cada llamada, qué tipos de perfil se aceptan y cómo se comprueba
    /// lo releído del dibujo.
    /// </summary>
    public static class RasanteMismoObjeto
    {
        /// <summary>Progresivas y cotas de los PVI releídos frente a los pedidos (metros).</summary>
        public const double ToleranciaPvi = 0.001;
        /// <summary>Longitud de cada curva vertical releída frente a la pedida (metros).</summary>
        public const double ToleranciaCurva = 0.01;
        /// <summary>Texto de Profile.ProfileType de un perfil de superficie (terreno): no se edita.</summary>
        public const string TipoTerreno = "EG";
        /// <summary>Texto de Profile.ProfileType de una rasante de composición (crear_rasante).</summary>
        public const string TipoRasante = "FG";
        /// <summary>
        /// Tipos de perfil que salen de otro objeto y que Civil 3D vuelve a calcular: no tienen PVI de composición propios, así
        /// que no se editan. Valores de ProfileType leídos en AeccDbMgd.dll de Civil 3D 2027 con InspectC3D (02/12/2026): EG = 0,
        /// FG = 1, Superimposed = 2, File = 3, CorridorFeature = 4, OffsetProfile = 6, CurbReturnProfile = 7.
        /// </summary>
        public static readonly string[] TiposDerivados = { "Superimposed", "CorridorFeature", "OffsetProfile" };
        /// <summary>Vaciado por defecto: ProfileEntityCollection.Clear().</summary>
        public const string VaciadoClear = "clear";
        /// <summary>Plan B: ProfileEntityCollection.RemoveAt desde la última entidad (curvas primero) y, si quedan PVI, ProfilePVICollection.RemoveAt.</summary>
        public const string VaciadoRemoveAt = "remove_at";
        /// <summary>Acciones de editar_rasante que calculan una lista de PVI nueva (las únicas que aceptan mismo_objeto).</summary>
        public static readonly string[] AccionesConLista = { "anadir_pvi", "quitar_pvi", "mover_pvi", "longitud_curva", "reemplazar" };

        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static bool EsAccionConLista(string accion) => AccionesConLista.Contains(accion);

        private static bool EsTipo(string tipoPerfil, string tipo) => string.Equals((tipoPerfil ?? "").Trim(), tipo, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Comprueba los parámetros antes de abrir el dibujo y devuelve el método de vaciado normalizado ('clear' o
        /// 'remove_at'; null sin mismo_objeto). Errores: mismo_objeto con una acción que no calcula una lista de PVI
        /// (reproyectar pasa la rasante a otro eje, que es otro objeto) y 'metodo' sin mismo_objeto. renombrar no llega
        /// aquí: siempre trabaja en el mismo objeto.
        /// </summary>
        public static string ValidarParametros(string accion, bool mismoObjeto, string metodo)
        {
            bool conMetodo = !string.IsNullOrWhiteSpace(metodo);
            if (!mismoObjeto)
            {
                if (conMetodo) throw new ArgumentException("'metodo' solo vale con mismo_objeto: true (es cómo se vacía el perfil antes de reescribirlo).");
                return null;
            }
            if (!EsAccionConLista(accion))
                throw new ArgumentException("'mismo_objeto' solo vale con las acciones que calculan una lista de PVI nueva (" + string.Join(", ", AccionesConLista) + "). "
                    + (accion == "reproyectar" ? "reproyectar pasa la rasante a otro eje, así que siempre es otro objeto." : "La acción '" + accion + "' no la usa."));
            string m = (metodo ?? "").Trim().ToLowerInvariant().Replace(' ', '_').Replace('-', '_');
            if (m.Length == 0 || m == VaciadoClear || m == "vaciar") return VaciadoClear;
            if (m == VaciadoRemoveAt || m == "removeat" || m == "quitar") return VaciadoRemoveAt;
            throw new ArgumentException("'metodo' debe ser '" + VaciadoClear + "' (por defecto: ProfileEntityCollection.Clear) o '" + VaciadoRemoveAt + "' (plan B: quita las entidades una a una desde la última); llegó '" + metodo + "'.");
        }

        /// <summary>
        /// Comprueba el tipo del perfil (texto de Profile.ProfileType) para la acción. Un perfil de superficie (EG) nunca se
        /// edita. Sin mismo_objeto solo se rehacen las rasantes FG (el camino de la 1.25.0 crea otra FG en su lugar); un
        /// perfil de diseño de otro tipo (bordillo de retorno, niveles ajustados...) pide mismo_objeto: true. reproyectar
        /// solo pasa rasantes FG a otro eje. Un tipo vacío (no legible) cuenta como FG, como en la 1.25.0.
        /// </summary>
        public static void ComprobarTipo(string accion, string tipoPerfil, string nombrePerfil, bool mismoObjeto)
        {
            string tipo = string.IsNullOrWhiteSpace(tipoPerfil) ? TipoRasante : tipoPerfil.Trim();
            if (EsTipo(tipo, TipoTerreno))
                throw new ArgumentException("El perfil '" + nombrePerfil + "' es de terreno (tipo " + tipo + "): sale de una superficie y no tiene PVI de diseño, así que editar_rasante no lo toca. "
                    + "Para cambiarlo, cambia la superficie (superficie) o crea una rasante con crear_rasante. editar_rasante edita perfiles de diseño: rasantes FG y, con mismo_objeto: true, los demás (bordillo de retorno, niveles ajustados...).");
            var derivado = TiposDerivados.FirstOrDefault(t => EsTipo(tipo, t));
            if (derivado != null)
                throw new ArgumentException("El perfil '" + nombrePerfil + "' es de tipo " + derivado + ": sale de otro objeto (perfil superpuesto, línea característica de corredor o perfil de desfase) y Civil 3D lo vuelve a calcular, así que editar_rasante no lo toca. "
                    + "Cambia el objeto del que sale. editar_rasante edita perfiles de diseño: rasantes FG y, con mismo_objeto: true, los de bordillo de retorno (CurbReturnProfile) y los demás de composición.");
            if (EsTipo(tipo, TipoRasante)) return;
            if (accion == "reproyectar")
                throw new ArgumentException("El perfil '" + nombrePerfil + "' es de tipo " + tipo + ": reproyectar solo pasa rasantes (FG) a otro eje. Para cambiar sus PVI en su sitio usa reemplazar con mismo_objeto: true.");
            if (!mismoObjeto)
                throw new ArgumentException("El perfil '" + nombrePerfil + "' es de tipo " + tipo + " (no es una rasante FG): editar_rasante no crea otro perfil en su lugar, porque se perderían su tipo y los objetivos que apuntan a él. "
                    + "Repite con mismo_objeto: true para reescribir sus PVI en el mismo objeto (mismo handle).");
        }

        /// <summary>
        /// Relectura de un perfil reescrito en el mismo objeto. Devuelve el motivo del fallo o null si todo coincide:
        /// mismo handle antes y después; mismo número de PVI y cada progresiva y cota dentro de ToleranciaPvi (en orden de
        /// progresiva); mismo número de curvas verticales y la longitud de cada una (fin − inicio, en orden de progresiva)
        /// dentro de ToleranciaCurva de la pedida, con el PVI dentro de la curva.
        /// </summary>
        public static string MotivoNoCoincide(string handleAntes, string handleDespues, IList<PviRasante> previstos,
            IList<(double progresiva, double cota)> pvisLeidos, IList<(double inicio, double fin)> curvasLeidas)
        {
            if (string.IsNullOrWhiteSpace(handleAntes) || !string.Equals(handleAntes.Trim(), (handleDespues ?? "").Trim(), StringComparison.OrdinalIgnoreCase))
                return "es otro objeto: el handle era " + (handleAntes ?? "null") + " y después es " + (handleDespues ?? "null");
            string motivo = Rasante.MotivoPvisNoCoinciden(previstos, pvisLeidos, ToleranciaPvi);
            if (motivo != null) return motivo;
            var pedidas = previstos.Where(p => p.LongitudAplicada.HasValue).OrderBy(p => p.Progresiva).ToList();
            if (curvasLeidas == null) return "no se pudieron leer sus curvas verticales";
            if (curvasLeidas.Count != pedidas.Count) return "tiene " + curvasLeidas.Count + " curvas verticales y se pidieron " + pedidas.Count;
            var leidas = curvasLeidas.OrderBy(c => c.inicio).ToList();
            for (int i = 0; i < pedidas.Count; i++)
            {
                var p = pedidas[i];
                double l = leidas[i].fin - leidas[i].inicio;
                if (Math.Abs(l - p.LongitudAplicada.Value) > ToleranciaCurva)
                    return "la curva vertical del PVI " + p.Numero + " (progresiva " + Num(p.Progresiva) + ") quedó con longitud " + Num(l) + " y se pidió " + Num(p.LongitudAplicada.Value);
                if (p.Progresiva < leidas[i].inicio - ToleranciaPvi || p.Progresiva > leidas[i].fin + ToleranciaPvi)
                    return "la curva vertical " + (i + 1) + " va de " + Num(leidas[i].inicio) + " a " + Num(leidas[i].fin) + " y no contiene el PVI " + p.Numero + " (progresiva " + Num(p.Progresiva) + ")";
            }
            return null;
        }

        /// <summary>
        /// Objetivos de corredor que apuntaban al perfil antes de reescribirlo y ya no apuntan (corredores sin distinguir
        /// mayúsculas). Devuelve el motivo o null. Es la comprobación decisiva de mismo_objeto: el perfil sigue siendo el
        /// mismo objeto, así que los objetivos no deben perderse.
        /// </summary>
        public static string MotivoObjetivosPerdidos(IEnumerable<string> antes, IEnumerable<string> despues)
        {
            var quedan = new HashSet<string>((despues ?? Enumerable.Empty<string>()).Select(x => (x ?? "").Trim()), StringComparer.OrdinalIgnoreCase);
            var perdidos = (antes ?? Enumerable.Empty<string>()).Select(x => (x ?? "").Trim()).Where(x => x.Length > 0 && !quedan.Contains(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return perdidos.Count == 0 ? null : "los corredores " + string.Join(", ", perdidos) + " tenían objetivos que apuntaban al perfil y ya no los tienen";
        }

        private static string Num(double v) => Math.Round(v, 4).ToString("0.####", Inv);
    }
}
