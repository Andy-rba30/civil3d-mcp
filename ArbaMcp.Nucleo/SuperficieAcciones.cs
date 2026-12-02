using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ArbaMcp.Nucleo
{
    /// <summary>Tipo de contorno de una TIN: el valor de SurfaceBoundaryType y su texto.</summary>
    public sealed class TipoContorno
    {
        public string Api, Texto;
    }

    /// <summary>
    /// Lo leído de un contorno de una TIN (una operación SurfaceOperationAddBoundary de BoundariesDefinition): nombre, tipo,
    /// número de vértices (null si no se pudieron contar) y el error de la lectura, si lo hubo.
    /// </summary>
    public sealed class ContornoLeido
    {
        public string Nombre, Tipo, Error;
        public int? Vertices;
    }

    /// <summary>
    /// 1.25.0 (bloque C): acciones de la herramienta 'superficie' y lo que se decide sin Civil 3D (nombres de acción, tipos
    /// de contorno de una TIN y de una superficie de corredor, el contorno que se quita). Desde la 1.26.0 (B-1.1, B-1.2,
    /// B-8.1 a B-8.3 y B-5.2): dem, reemplazar_datos, elevar, operaciones (solo lectura), quitar_operacion y
    /// activar_operacion; lo que se decide sin Civil 3D para ellas está en DatosSuperficie y ContornoVertices.
    /// </summary>
    public static class SuperficieAcciones
    {
        public const string Crear = "crear", Pegar = "pegar", Rotura = "rotura", Contorno = "contorno", QuitarContorno = "quitar_contorno";
        public const string Dem = "dem", ReemplazarDatos = "reemplazar_datos", Elevar = "elevar", Operaciones = "operaciones",
            QuitarOperacion = "quitar_operacion", ActivarOperacion = "activar_operacion";
        // Las nuevas van al final: los mensajes de error siguen empezando por la lista de la 1.25.0
        public static readonly string[] Acciones = { Crear, Pegar, Rotura, Contorno, QuitarContorno, Dem, ReemplazarDatos, Elevar, Operaciones, QuitarOperacion, ActivarOperacion };

        public static string Normalizar(string accion)
        {
            string a = Alias(accion);
            if (!Acciones.Contains(a)) throw new ArgumentException("accion '" + accion + "' no existe. Acciones de superficie: " + string.Join(", ", Acciones) + ".");
            return a;
        }

        /// <summary>El nombre de la acción con sus alias resueltos, sin comprobar que exista (no lanza).</summary>
        private static string Alias(string accion)
        {
            string a = (accion ?? "").Trim().ToLowerInvariant().Replace(' ', '_').Replace('ñ', 'n');
            switch (a)
            {
                case "rotura_linea": case "lineas_rotura": case "linea_rotura": return Rotura;
                case "quitar": case "borrar_contorno": return QuitarContorno;
                case "anadir_dem": case "agregar_dem": case "archivo_dem": return Dem;
                case "reemplazar_archivo": case "cambiar_datos": case "cambiar_archivo": return ReemplazarDatos;
                case "elevar_bajar": case "subir_bajar": case "raise": return Elevar;
                case "definicion": case "listar_operaciones": return Operaciones;
                case "borrar_operacion": return QuitarOperacion;
                case "activar": return ActivarOperacion;
                default: return a;
            }
        }

        /// <summary>
        /// 1.26.0: true si la llamada solo lee (accion = operaciones). El servidor la lleva al contexto de aplicación, sin
        /// copia ni entrada de Deshacer, como regiones verificar. No lanza con una acción desconocida (devuelve false).
        /// </summary>
        public static bool EsLectura(string accion) => Alias(accion) == Operaciones;

        /// <summary>exterior (por defecto) → Outer, ocultar → Hide, mostrar → Show (SurfaceBoundaryType).</summary>
        public static TipoContorno TipoContornoTin(string tipo)
        {
            switch ((tipo ?? "exterior").Trim().ToLowerInvariant())
            {
                case "": case "exterior": case "outer": case "envolvente": return new TipoContorno { Api = "Outer", Texto = "exterior" };
                case "ocultar": case "hide": case "interior": return new TipoContorno { Api = "Hide", Texto = "de ocultar" };
                case "mostrar": case "show": return new TipoContorno { Api = "Show", Texto = "de mostrar" };
                default: throw new ArgumentException("El tipo de contorno de una TIN debe ser 'exterior', 'ocultar' o 'mostrar' (recibido: '" + tipo + "').");
            }
        }

        /// <summary>Tipos de contorno de una superficie de corredor (los de agregar_contorno_superficie_corredor), con extension_corredor como alias del automático.</summary>
        public static string TipoContornoCorredor(string tipo)
        {
            switch ((tipo ?? "extension_corredor").Trim().ToLowerInvariant())
            {
                case "": case "extension_corredor": case "extension": case "talud_automatico": return "talud_automatico";
                case "talud_por_linea_base": return "talud_por_linea_base";
                case "exterior_poligono": case "poligono": case "exterior": return "exterior_poligono";
                default: throw new ArgumentException("El tipo de contorno de una superficie de corredor debe ser 'extension_corredor', 'talud_por_linea_base' o 'exterior_poligono' (recibido: '" + tipo + "').");
            }
        }

        /// <summary>Índice del contorno por su índice («0») o por su nombre (el texto antes de « [»); error con la lista.</summary>
        public static int IndiceContorno(IList<string> contornos, string cual)
        {
            string c = (cual ?? "").Trim();
            if (int.TryParse(c, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i) && i >= 0 && i < contornos.Count) return i;
            for (int k = 0; k < contornos.Count; k++)
            {
                string n = contornos[k]; int p = n.IndexOf(" [", StringComparison.Ordinal);
                if (string.Equals(p >= 0 ? n.Substring(0, p) : n, c, StringComparison.OrdinalIgnoreCase)) return k;
            }
            throw new ArgumentException("La superficie no tiene el contorno '" + cual + "'. Contornos (índice: nombre): "
                + (contornos.Count == 0 ? "ninguno" : string.Join(", ", contornos.Select((x, k) => k + ": " + x))) + ".");
        }

        // ------------------------------------------------------------------ contornos rotos (uso real de la 1.25.0, 30/11/2026)
        // En obra, al borrar la polilínea de un contorno, la TIN quedó con una operación rota y el contorno siguiente falló
        // con «SurfaceException: Failure». Un contorno cuya lectura falla o que no tiene vértices se marca como posiblemente roto.

        /// <summary>True si el contorno parece roto: su lectura falló o no tiene ningún vértice.</summary>
        public static bool PareceRoto(ContornoLeido c) => c != null && (c.Error != null || c.Vertices == 0);

        /// <summary>«Nombre [Tipo]», con « (posiblemente roto: ...)» si lo parece. IndiceContorno sigue leyendo el nombre antes de « [».</summary>
        public static string Describir(ContornoLeido c)
        {
            if (c == null) return null;
            string s = (string.IsNullOrWhiteSpace(c.Nombre) ? "(sin nombre)" : c.Nombre.Trim()) + (string.IsNullOrEmpty(c.Tipo) ? "" : " [" + c.Tipo + "]");
            if (PareceRoto(c)) s += " (posiblemente roto: " + (c.Error != null ? "no se puede leer, " + c.Error : "sin vértices") + ")";
            return s;
        }

        /// <summary>Índices de los contornos que parecen rotos.</summary>
        public static List<int> IndicesRotos(IList<ContornoLeido> contornos)
            => (contornos ?? new List<ContornoLeido>()).Select((c, k) => PareceRoto(c) ? k : -1).Where(k => k >= 0).ToList();

        /// <summary>Aviso de la acción contorno: la polilínea del contorno no se debe borrar.</summary>
        public static string AvisoNoBorrarPoligono(string poligono)
            => "No borres la polilínea o línea característica '" + poligono + "' del contorno: si se borra, la superficie queda con una operación rota y "
             + "Civil 3D rechaza los contornos siguientes («SurfaceException: Failure»). Para cambiar el contorno, quítalo antes con superficie accion=quitar_contorno.";

        /// <summary>Aviso previo si la superficie ya tiene contornos que parecen rotos (null si ninguno).</summary>
        public static string AvisoContornosRotos(IList<ContornoLeido> contornos)
        {
            var rotos = IndicesRotos(contornos);
            if (rotos.Count == 0) return null;
            return "La superficie tiene " + (rotos.Count == 1 ? "un contorno que parece roto" : rotos.Count + " contornos que parecen rotos") + ": "
                + string.Join(", ", rotos.Select(k => k + ": " + Describir(contornos[k]))) + ". Suele pasar cuando se borró su polilínea. "
                + "Si el contorno nuevo falla, quita antes " + (rotos.Count == 1 ? "ese contorno" : "esos contornos") + " con superficie accion=quitar_contorno (contorno = el índice).";
        }

        /// <summary>
        /// Error de la acción contorno cuando Civil 3D rechaza el contorno nuevo: el error original, los contornos que
        /// parecen rotos (con su índice para quitar_contorno) o, si no se detecta ninguno, la causa más probable.
        /// </summary>
        public static string ErrorContornoRechazado(string error, IList<ContornoLeido> contornos)
        {
            var l = contornos ?? new List<ContornoLeido>();
            var rotos = IndicesRotos(l);
            string s = "Civil 3D no pudo añadir el contorno (" + (string.IsNullOrWhiteSpace(error) ? "sin mensaje" : error.Trim()) + "). La superficie no cambia. ";
            if (rotos.Count > 0)
                return s + "Causa probable: " + (rotos.Count == 1 ? "el contorno " : "los contornos ") + string.Join(", ", rotos.Select(k => k + ": " + Describir(l[k])))
                    + " parece" + (rotos.Count == 1 ? "" : "n") + " roto" + (rotos.Count == 1 ? "" : "s") + ", seguramente porque se borró su polilínea. "
                    + "Quítalo con superficie accion=quitar_contorno (contorno = '" + rotos[0] + "') y vuelve a añadir el contorno.";
            return s + "Si la superficie tiene un contorno hecho con una polilínea que después se borró, queda con una operación rota y Civil 3D rechaza los contornos nuevos: "
                + "quítalo con superficie accion=quitar_contorno y vuelve a intentarlo. Contornos actuales (índice: nombre): "
                + (l.Count == 0 ? "ninguno" : string.Join(", ", l.Select((c, k) => k + ": " + Describir(c)))) + ".";
        }
    }
}
