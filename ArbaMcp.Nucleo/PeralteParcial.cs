using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace ArbaMcp.Nucleo
{
    /// <summary>
    /// 1.25.0 (bloque A5, P§3 y P§6 bis): aplicar_peralte sobre un eje que ya tiene peralte en otras curvas ('pis'), con
    /// reemplazo explícito del que hay ('reemplazar' + 'confirmar_reemplazo') y el bombeo normal solo en los extremos de un
    /// eje sin curvas ('solo_bombeo'). Y el aviso de crear_corredor cuando el eje no tiene progresivas críticas: entonces
    /// BeginAlignment y EndAlignment quedan en 0 % y LaneSuperelevationAOR pone los carriles a 0 %.
    /// </summary>
    public static class PeralteParcial
    {
        /// <summary>Lista de PI de 'pis' (enteros ≥ 1, sin repetir); null si no se pasó.</summary>
        public static List<int> LeerPis(JsonElement v)
        {
            if (v.ValueKind == JsonValueKind.Undefined || v.ValueKind == JsonValueKind.Null) return null;
            if (v.ValueKind != JsonValueKind.Array) throw new ArgumentException("'pis' debe ser una lista de números de PI de listar_pis, por ejemplo [3, 4, 5].");
            var l = new List<int>();
            foreach (var e in v.EnumerateArray())
            {
                if (e.ValueKind != JsonValueKind.Number || !e.TryGetInt32(out int pi) || pi < 1)
                    throw new ArgumentException("'pis' solo admite números enteros de PI (≥ 1) de listar_pis; llegó " + e.GetRawText() + ".");
                if (!l.Contains(pi)) l.Add(pi);
            }
            if (l.Count == 0) throw new ArgumentException("'pis' está vacía: indica al menos un PI o no la pases.");
            return l;
        }

        /// <summary>Progresivas mínima y máxima de una curva pedida (sus progresivas críticas) o del arco PC-PT.</summary>
        private static (double ini, double fin)? Rango(CurvaPeralte c)
        {
            if (c.Estaciones.Count > 0) return (c.Estaciones.Min(e => e.Progresiva), c.Estaciones.Max(e => e.Progresiva));
            if (c.ProgresivaPc.HasValue && c.ProgresivaPt.HasValue) return (c.ProgresivaPc.Value, c.ProgresivaPt.Value);
            return null;
        }

        private static (double ini, double fin)? Rango(CurvaLeida c)
        {
            if (c.Estaciones.Count > 0) return (c.Estaciones.Min(e => e.Progresiva), c.Estaciones.Max(e => e.Progresiva));
            if (c.Inicio.HasValue && c.Fin.HasValue) return (c.Inicio.Value, c.Fin.Value);
            return null;
        }

        /// <summary>
        /// Con 'pis': cada curva pedida debe estar en 'pis', y el arco PC-PT de cada una no puede tener ya progresivas
        /// críticas (error: «usa reemplazar»). Devuelve los avisos: una curva nueva cuya transición pisa la de una curva que
        /// ya tiene peralte. Las curvas deben traer ya PC y PT (ComprobarContraEje).
        /// </summary>
        public static List<string> ComprobarPis(IList<CurvaPeralte> curvas, IList<int> pis, PeralteLeido actual)
        {
            var avisos = new List<string>();
            var fuera = curvas.Where(c => !pis.Contains(c.Pi)).Select(c => c.Pi).ToList();
            if (fuera.Count > 0)
                throw new ArgumentException("'curvas' trae los PI " + string.Join(", ", fuera) + ", que no están en 'pis' (" + string.Join(", ", pis) + "). Con 'pis' solo se escriben esas curvas.");
            var sinCurva = pis.Where(p => !curvas.Any(c => c.Pi == p)).ToList();
            if (sinCurva.Count > 0)
                avisos.Add("Los PI " + string.Join(", ", sinCurva) + " de 'pis' no tienen curva en 'curvas': no se les escribe nada.");
            var conPeralte = actual.Curvas.Where(c => c.Estaciones.Count > 0).ToList();
            foreach (var c in curvas)
            {
                if (!c.ProgresivaPc.HasValue || !c.ProgresivaPt.HasValue) continue;
                double pc = c.ProgresivaPc.Value, pt = c.ProgresivaPt.Value;
                // Ocupada: una curva con peralte cuyas progresivas críticas cubren parte del arco PC-PT
                var ocupada = conPeralte.FirstOrDefault(x =>
                {
                    var rx = Rango(x);
                    return rx != null && rx.Value.ini < pt - Peralte.ToleranciaProgresiva && rx.Value.fin > pc + Peralte.ToleranciaProgresiva;
                });
                if (ocupada != null)
                    throw new ArgumentException("El PI " + c.Pi + " ya tiene peralte (curva de peralte '" + ocupada.Nombre + "', con progresivas críticas que cubren su arco, del PC " + TablaPi.Progresiva(pc)
                        + " al PT " + TablaPi.Progresiva(pt) + "). Quítalo de 'pis' o usa reemplazar=true con confirmar_reemplazo para vaciar el peralte del eje y escribirlo de nuevo. Míralo con listar_peralte.");
                var r = Rango(c);
                if (r == null) continue;
                foreach (var x in conPeralte)
                {
                    var rx = Rango(x);
                    if (rx == null) continue;
                    if (r.Value.ini < rx.Value.fin - Peralte.ToleranciaProgresiva && r.Value.fin > rx.Value.ini + Peralte.ToleranciaProgresiva)
                        avisos.Add("La transición del PI " + c.Pi + " (" + TablaPi.Progresiva(r.Value.ini) + " a " + TablaPi.Progresiva(r.Value.fin) + ") pisa la de la curva de peralte '"
                            + x.Nombre + "', que ya tiene peralte (" + TablaPi.Progresiva(rx.Value.ini) + " a " + TablaPi.Progresiva(rx.Value.fin) + "): revisa las dos en el editor tabular del peralte o con listar_peralte.");
                }
            }
            return avisos;
        }

        /// <summary>
        /// Con 'pis': el bombeo de los extremos solo se escribe si ninguna curva con peralte queda entre el extremo y las
        /// curvas pedidas (si no, el extremo es de otra curva y no se toca).
        /// </summary>
        public static List<BombeoExtremo> FiltrarExtremos(List<BombeoExtremo> extremos, IList<CurvaPeralte> curvas, PeralteLeido actual)
        {
            var pedidas = curvas.Select(Rango).Where(r => r != null).Select(r => r.Value).ToList();
            if (pedidas.Count == 0) return new List<BombeoExtremo>();
            double minPedida = pedidas.Min(r => r.ini), maxPedida = pedidas.Max(r => r.fin);
            var otras = actual.Curvas.Where(c => c.Estaciones.Count > 0).Select(Rango).Where(r => r != null).Select(r => r.Value).ToList();
            return extremos.Where(b => b.Extremo == "inicio" ? !otras.Any(o => o.ini < minPedida) : !otras.Any(o => o.fin > maxPedida)).ToList();
        }

        /// <summary>
        /// Con 'reemplazar': las curvas pedidas usan la curva de peralte del eje que se solapa con su arco PC-PT (ya vacía),
        /// aunque no empiece justo en el PC (una curva de usuario puede empezar en su primera progresiva crítica).
        /// </summary>
        public static void AsignarCurvasPorSolape(IList<CurvaPeralte> curvas, PeralteLeido actual)
        {
            var usadas = new HashSet<CurvaLeida>();
            foreach (var c in curvas)
            {
                c.CurvaExistente = null;
                if (!c.ProgresivaPc.HasValue || !c.ProgresivaPt.HasValue) continue;
                double pc = c.ProgresivaPc.Value, pt = c.ProgresivaPt.Value, medio = (pc + pt) / 2;
                var l = actual.Curvas.Where(x => !usadas.Contains(x) && !string.IsNullOrEmpty(x.Nombre) && x.Inicio.HasValue && x.Fin.HasValue
                        && x.Inicio.Value < pt - Peralte.ToleranciaProgresiva && x.Fin.Value > pc + Peralte.ToleranciaProgresiva)
                    .OrderBy(x => Math.Abs((x.Inicio.Value + x.Fin.Value) / 2 - medio)).FirstOrDefault();
                if (l == null) continue;
                usadas.Add(l);
                c.CurvaExistente = l.Nombre;
            }
        }

        /// <summary>El peralte tal como queda después de vaciarlo: mismas curvas sin progresivas y solo las de contorno del eje.</summary>
        public static PeralteLeido TrasVaciar(PeralteLeido p)
        {
            var r = new PeralteLeido { Alineamiento = p.Alineamiento };
            foreach (var c in p.Curvas) r.Curvas.Add(new CurvaLeida { Nombre = c.Nombre, Inicio = c.Inicio, Fin = c.Fin });
            r.EstacionesDelEje.AddRange(p.EstacionesDelEje.Where(Peralte.EsDeContorno));
            return r;
        }

        /// <summary>Confirmación de reemplazo: 'confirmar_reemplazo' debe ser el nombre del eje (sin mayúsculas).</summary>
        public static void ComprobarConfirmacion(string eje, string confirmacion)
        {
            if (!string.Equals((confirmacion ?? "").Trim(), (eje ?? "").Trim(), StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("reemplazar=true vacía TODO el peralte del eje '" + eje + "' antes de escribir: pide la confirmación al usuario y pásala con confirmar_reemplazo = \"" + eje
                    + "\" (el nombre del eje). Sin ella no se toca nada. Simula primero.");
        }

        /// <summary>
        /// Pendientes del bombeo normal para 'solo_bombeo': 'carril' (%) en los segmentos de carril y 'berma' (%, opcional)
        /// en los de berma. 'segmentos' son los nombres del enumerado de la API (SuperelevationCrossSegmentType).
        /// </summary>
        /// <summary>'solo_bombeo': el bombeo de los carriles y el de las bermas van con signo negativo (bajan hacia el borde).</summary>
        public static void ComprobarSignoBombeo(double carril, double? berma)
        {
            // Auditoría de la 1.25.0 (H1): con +2 el agua iría hacia el eje y nada lo avisaba. En Civil 3D la pendiente
            // transversal es negativa cuando baja del eje hacia el borde (−2 % en los dos carriles es el bombeo normal).
            if (carril > 0)
                throw new ArgumentException("Con solo_bombeo, 'bombeo' va con signo negativo: la pendiente baja del eje hacia el borde (por ejemplo -2, no 2). Con "
                    + carril.ToString(CultureInfo.InvariantCulture) + " el agua iría hacia el eje. No se toca nada.");
            if (berma.HasValue && berma.Value > 0)
                throw new ArgumentException("Con solo_bombeo, 'bombeo_bermas' va con signo negativo: la pendiente baja hacia el borde (por ejemplo -4, no 4). No se toca nada.");
        }

        public static List<KeyValuePair<string, double>> PendientesBombeo(IEnumerable<string> segmentos, double carril, double? berma)
        {
            var l = new List<KeyValuePair<string, double>>();
            foreach (var s in segmentos)
            {
                if (s.IndexOf("Lane", StringComparison.OrdinalIgnoreCase) >= 0) l.Add(new KeyValuePair<string, double>(s, carril));
                else if (berma.HasValue && s.IndexOf("Shoulder", StringComparison.OrdinalIgnoreCase) >= 0) l.Add(new KeyValuePair<string, double>(s, berma.Value));
            }
            return l;
        }

        /// <summary>
        /// 'solo_bombeo': el bombeo normal en BeginAlignment y EndAlignment de un eje sin peralte (P§6 bis: sin progresivas
        /// críticas el corredor pone los carriles a 0 %). Un extremo sin su progresiva de contorno lleva Motivo.
        /// </summary>
        public static List<BombeoExtremo> BombeoSolo(PeralteLeido actual, List<KeyValuePair<string, double>> pendientes)
        {
            var l = new List<BombeoExtremo>();
            foreach (var (extremo, tipo) in new[] { ("inicio", Peralte.TiposDeContorno[0]), ("fin", Peralte.TiposDeContorno[1]) })
            {
                var c = Peralte.EstacionDeContorno(actual, tipo);
                var b = new BombeoExtremo { Extremo = extremo, TipoContorno = tipo, Progresiva = c?.Progresiva, TipoOrigen = "solo_bombeo", Pendientes = pendientes.ToList() };
                if (c == null) b.Motivo = "El eje no tiene la progresiva de contorno " + tipo + " (Civil 3D la crea con el eje): no se le pone el bombeo. Míralo con listar_peralte.";
                l.Add(b);
            }
            return l;
        }

        /// <summary>
        /// Aviso de crear_corredor (P§6 bis): el eje no tiene progresivas críticas y sus extremos están en 0 % (o sin leer):
        /// los LaneSuperelevationAOR dejarán los carriles a 0 %. Null si el eje tiene peralte o bombeo en los extremos.
        /// </summary>
        public static string AvisoEjeSinPeralte(PeralteLeido p, string eje)
        {
            if (p == null || p.TienePeralte) return null;
            bool conBombeo = p.EstacionesDelEje.Where(Peralte.EsDeContorno).Any(e => e.Pendientes.Values.Any(v => Math.Abs(v) > Peralte.ToleranciaPendiente));
            if (conBombeo) return null;
            return "El eje '" + eje + "' no tiene progresivas críticas de peralte y sus extremos (BeginAlignment y EndAlignment) están en 0 %: los carriles que siguen el peralte "
                + "(LaneSuperelevationAOR) quedarán a 0 % en todo el corredor. Si tiene curvas, aplica antes aplicar_peralte; si no tiene curvas, aplicar_peralte con solo_bombeo=true y bombeo (por ejemplo -2).";
        }
    }
}
