using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace ArbaMcp.Nucleo
{
    /// <summary>Un PVI de una rasante existente o editada: progresiva, cota y longitud de curva (0 = quiebre).</summary>
    public sealed class PviEditable
    {
        public double Progresiva, Cota, LongitudCurva;
        /// <summary>Solo en reproyectar: dónde estaba en planta (en el eje viejo).</summary>
        public double? X, Y;
        public PviEditable Copia() => new PviEditable { Progresiva = Progresiva, Cota = Cota, LongitudCurva = LongitudCurva, X = X, Y = Y };
        public Dictionary<string, object> ComoDiccionario() => new Dictionary<string, object>
        {
            ["progresiva"] = Argumentos.Redondear(Progresiva), ["cota"] = Argumentos.Redondear(Cota), ["longitud_curva"] = Argumentos.Redondear(LongitudCurva)
        };
    }

    /// <summary>
    /// 1.25.0 (bloque D, P§1 y P§2): lógica sin Civil 3D de editar_rasante y editar_alineamiento.
    /// editar_rasante NUNCA edita los PVI en su sitio (PVIs.RemoveAt exige quitar antes la curva, AddPVI falla más allá
    /// del final, y escribir ProfilePVI.Station abrió un cuadro modal que colgó Civil 3D, obra del 28/11/2026): calcula aquí
    /// la lista de PVI nueva y el plugin crea una rasante nueva con ella, copia estilo y capa, cambia las líneas base que
    /// usaban la vieja (Baseline.SetAlignmentAndProfile), borra la vieja y le pone su nombre. reproyectar pasa los PVI de
    /// una rasante a otro eje por su posición en planta (el eje rehecho 1 a 5 m al lado).
    /// </summary>
    public static class EdicionEjes
    {
        public const double ToleranciaPvi = 0.01;
        public static readonly string[] AccionesRasante = { "anadir_pvi", "quitar_pvi", "mover_pvi", "longitud_curva", "reemplazar", "reproyectar", "renombrar" };
        public static readonly string[] AccionesAlineamiento = { "prolongar", "recortar", "unir", "borrar", "renombrar", "reemplazar" };
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static string NormalizarAccion(string accion, string[] validas, string herramienta)
        {
            string a = (accion ?? "").Trim().ToLowerInvariant().Replace(' ', '_').Replace("ñ", "n");
            if (a == "agregar_pvi" || a == "anadir") a = "anadir_pvi";
            if (a == "borrar_pvi" || a == "quitar") a = "quitar_pvi";
            if (a == "mover") a = "mover_pvi";
            if (!validas.Contains(a)) throw new ArgumentException("accion '" + accion + "' no existe en " + herramienta + ". Acciones: " + string.Join(", ", validas) + ".");
            return a;
        }

        private static int Buscar(IList<PviEditable> pvis, double progresiva, string que)
        {
            int i = -1; double mejor = double.MaxValue;
            for (int k = 0; k < pvis.Count; k++)
            {
                double d = Math.Abs(pvis[k].Progresiva - progresiva);
                if (d < mejor) { mejor = d; i = k; }
            }
            if (i < 0 || mejor > ToleranciaPvi)
                throw new ArgumentException("No hay ningún PVI en la progresiva " + Texto(progresiva) + " (±" + Texto(ToleranciaPvi) + " m) para " + que + ". PVI de la rasante: "
                    + string.Join(", ", pvis.Select(p => Texto(p.Progresiva))) + ". Usa listar_pvis.");
            return i;
        }

        /// <summary>
        /// La lista de PVI después de la acción. anadir_pvi (progresiva, cota, longitud_curva), quitar_pvi (progresiva; no el
        /// primero ni el último), mover_pvi (progresiva; nueva_progresiva y/o cota), longitud_curva (progresiva, longitud; 0 =
        /// quiebre). Error si queda desordenada o con menos de 2 PVI. Los extremos no llevan curva.
        /// </summary>
        public static List<PviEditable> Editar(IList<PviEditable> actuales, string accion, JsonElement a)
        {
            var l = actuales.Select(p => p.Copia()).OrderBy(p => p.Progresiva).ToList();
            double Req(string n)
            {
                if (!Argumentos.Tiene(a, n)) throw new ArgumentException(accion + " necesita '" + n + "'.");
                return Argumentos.Num(a, n, double.NaN);
            }
            switch (accion)
            {
                case "anadir_pvi":
                {
                    double pk = Req("progresiva"), z = Req("cota"), lc = Argumentos.Num(a, "longitud_curva", 0);
                    if (l.Any(p => Math.Abs(p.Progresiva - pk) <= ToleranciaPvi)) throw new ArgumentException("Ya hay un PVI en la progresiva " + Texto(pk) + ": usa mover_pvi.");
                    if (pk < l[0].Progresiva || pk > l[l.Count - 1].Progresiva)
                        throw new ArgumentException("La progresiva " + Texto(pk) + " está fuera de la rasante (" + Texto(l[0].Progresiva) + "–" + Texto(l[l.Count - 1].Progresiva) + "). Para alargarla usa reemplazar con la lista entera, o mover_pvi en el extremo.");
                    l.Add(new PviEditable { Progresiva = pk, Cota = z, LongitudCurva = lc });
                    break;
                }
                case "quitar_pvi":
                {
                    int i = Buscar(l, Req("progresiva"), "quitarlo");
                    if (i == 0 || i == l.Count - 1) throw new ArgumentException("No se quita el primer ni el último PVI (la rasante se acortaría): usa mover_pvi o reemplazar.");
                    l.RemoveAt(i);
                    break;
                }
                case "mover_pvi":
                {
                    int i = Buscar(l, Req("progresiva"), "moverlo");
                    if (!Argumentos.Tiene(a, "nueva_progresiva") && !Argumentos.Tiene(a, "cota")) throw new ArgumentException("mover_pvi necesita 'nueva_progresiva', 'cota' o las dos.");
                    if (Argumentos.Tiene(a, "nueva_progresiva")) l[i].Progresiva = Argumentos.Num(a, "nueva_progresiva", l[i].Progresiva);
                    if (Argumentos.Tiene(a, "cota")) l[i].Cota = Argumentos.Num(a, "cota", l[i].Cota);
                    break;
                }
                case "longitud_curva":
                {
                    int i = Buscar(l, Req("progresiva"), "cambiar su curva");
                    if (i == 0 || i == l.Count - 1) throw new ArgumentException("El primer y el último PVI no llevan curva vertical.");
                    double lc = Req("longitud");
                    if (lc < 0) throw new ArgumentException("'longitud' debe ser 0 (quiebre) o mayor.");
                    l[i].LongitudCurva = lc;
                    break;
                }
                default: throw new ArgumentException("accion '" + accion + "' no edita la lista de PVI.");
            }
            l = l.OrderBy(p => p.Progresiva).ToList();
            for (int k = 1; k < l.Count; k++)
                if (l[k].Progresiva - l[k - 1].Progresiva <= ToleranciaPvi)
                    throw new ArgumentException("Dos PVI quedarían en la misma progresiva (" + Texto(l[k].Progresiva) + "): revisa 'nueva_progresiva'.");
            l[0].LongitudCurva = 0; l[l.Count - 1].LongitudCurva = 0;
            return l;
        }

        /// <summary>La lista de PVI como el JSON que acepta Rasante.LeerPvis (el mismo cálculo que crear_rasante).</summary>
        public static JsonElement ComoJson(IEnumerable<PviEditable> pvis)
        {
            string t = JsonSerializer.Serialize(pvis.Select(p => new Dictionary<string, double> { ["progresiva"] = p.Progresiva, ["cota"] = p.Cota, ["longitud_curva"] = p.LongitudCurva }));
            using (var d = JsonDocument.Parse(t)) return d.RootElement.Clone();
        }

        /// <summary>
        /// reproyectar: 'proyectados' trae, por PVI viejo, la progresiva y el desplazamiento de su punto en planta sobre el
        /// eje nuevo (null si no se pudo proyectar). Devuelve los PVI nuevos dentro del eje nuevo (ordenados) y los avisos:
        /// PVI fuera del eje nuevo (se quitan), desplazamientos grandes, orden roto y tramos nuevos sin PVI al principio o al
        /// final (se añade un PVI en el extremo con la pendiente del primer o último tramo).
        /// </summary>
        public static List<PviEditable> Reproyectar(IList<PviEditable> viejos, IList<(double? pk, double? desplazamiento)> proyectados, double inicioNuevo, double finNuevo, double desplazamientoMaximo, List<string> avisos)
        {
            var nuevos = new List<PviEditable>();
            for (int i = 0; i < viejos.Count; i++)
            {
                var (pk, d) = proyectados[i];
                string que = "El PVI de la progresiva " + Texto(viejos[i].Progresiva) + " (cota " + Texto(viejos[i].Cota) + ")";
                if (!pk.HasValue) { avisos.Add(que + " no se pudo proyectar en el eje nuevo: se quita."); continue; }
                if (pk.Value < inicioNuevo - ToleranciaPvi || pk.Value > finNuevo + ToleranciaPvi) { avisos.Add(que + " cae en la progresiva " + Texto(pk.Value) + ", fuera del eje nuevo (" + Texto(inicioNuevo) + "–" + Texto(finNuevo) + "): se quita."); continue; }
                if (d.HasValue && Math.Abs(d.Value) > desplazamientoMaximo) avisos.Add(que + " está a " + Texto(Math.Abs(d.Value)) + " m del eje nuevo (más de " + Texto(desplazamientoMaximo) + " m): revisa que es el mismo trazado.");
                nuevos.Add(new PviEditable { Progresiva = Math.Min(Math.Max(pk.Value, inicioNuevo), finNuevo), Cota = viejos[i].Cota, LongitudCurva = viejos[i].LongitudCurva });
            }
            var ordenados = nuevos.OrderBy(p => p.Progresiva).ToList();
            if (!nuevos.Select(p => p.Progresiva).SequenceEqual(ordenados.Select(p => p.Progresiva))) avisos.Add("Los PVI no quedan en el mismo orden en el eje nuevo: se ordenan por progresiva; revisa la rasante.");
            for (int k = ordenados.Count - 1; k > 0; k--)
                if (ordenados[k].Progresiva - ordenados[k - 1].Progresiva <= ToleranciaPvi) { avisos.Add("Dos PVI caen en la misma progresiva " + Texto(ordenados[k].Progresiva) + " del eje nuevo: se deja uno."); ordenados.RemoveAt(k); }
            if (ordenados.Count < 2) throw new ArgumentException("Solo " + ordenados.Count + " PVI de la rasante caen en el eje nuevo: no se puede reproyectar. Mira 'avisos'.");
            // Tramos nuevos sin PVI: se extiende con la pendiente del tramo del extremo
            if (ordenados[0].Progresiva > inicioNuevo + ToleranciaPvi)
            {
                var p0 = ordenados[0]; var p1 = ordenados[1];
                double g = (p1.Cota - p0.Cota) / (p1.Progresiva - p0.Progresiva);
                avisos.Add("El eje nuevo empieza " + Texto(p0.Progresiva - inicioNuevo) + " m antes del primer PVI: se añade un PVI en " + Texto(inicioNuevo) + " con la pendiente del primer tramo (" + Texto(g * 100) + " %).");
                ordenados.Insert(0, new PviEditable { Progresiva = inicioNuevo, Cota = p0.Cota - g * (p0.Progresiva - inicioNuevo) });
            }
            int u = ordenados.Count - 1;
            if (ordenados[u].Progresiva < finNuevo - ToleranciaPvi)
            {
                var pn = ordenados[u]; var pm = ordenados[u - 1];
                double g = (pn.Cota - pm.Cota) / (pn.Progresiva - pm.Progresiva);
                avisos.Add("El eje nuevo sigue " + Texto(finNuevo - pn.Progresiva) + " m después del último PVI: se añade un PVI en " + Texto(finNuevo) + " con la pendiente del último tramo (" + Texto(g * 100) + " %).");
                ordenados.Add(new PviEditable { Progresiva = finNuevo, Cota = pn.Cota + g * (finNuevo - pn.Progresiva) });
            }
            ordenados[0].LongitudCurva = 0; ordenados[ordenados.Count - 1].LongitudCurva = 0;
            return ordenados;
        }

        /// <summary>Confirmación: 'confirmar' debe ser el nombre del objeto (sin mayúsculas).</summary>
        public static void Confirmar(string que, string nombre, string confirmar)
        {
            if (!string.Equals((confirmar ?? "").Trim(), (nombre ?? "").Trim(), StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException(que + ": pide la confirmación al usuario y pásala con confirmar = \"" + nombre + "\". Sin ella no se toca nada.");
        }

        /// <summary>
        /// Lista de vértices [[x, y], ...] de crear_alineamiento_desde_polilinea (sin polilínea): al menos 2, finitos, sin
        /// dos seguidos iguales.
        /// </summary>
        public static List<Punto2> LeerVertices(JsonElement v)
        {
            if (v.ValueKind == JsonValueKind.String)
            {
                try { using (var d = JsonDocument.Parse(v.GetString())) v = d.RootElement.Clone(); }
                catch (JsonException ex) { throw new ArgumentException("'vertices' debe ser JSON válido: " + ex.Message); }
            }
            if (v.ValueKind != JsonValueKind.Array) throw new ArgumentException("'vertices' debe ser una lista [[x, y], [x, y], ...] (los PI del eje, en orden).");
            var l = new List<Punto2>();
            int i = 0;
            foreach (var e in v.EnumerateArray())
            {
                i++;
                double x, y;
                if (e.ValueKind == JsonValueKind.Array && e.GetArrayLength() >= 2 && e[0].ValueKind == JsonValueKind.Number && e[1].ValueKind == JsonValueKind.Number) { x = e[0].GetDouble(); y = e[1].GetDouble(); }
                else if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty("x", out var jx) && e.TryGetProperty("y", out var jy) && jx.ValueKind == JsonValueKind.Number && jy.ValueKind == JsonValueKind.Number) { x = jx.GetDouble(); y = jy.GetDouble(); }
                else throw new ArgumentException("El vértice " + i + " de 'vertices' no es [x, y] ni {\"x\": .., \"y\": ..}: " + e.GetRawText());
                if (double.IsNaN(x) || double.IsInfinity(x) || double.IsNaN(y) || double.IsInfinity(y)) throw new ArgumentException("El vértice " + i + " no es un número válido.");
                var p = new Punto2(x, y);
                if (l.Count > 0 && l[l.Count - 1].DistanciaA(p) < 1e-6) throw new ArgumentException("Los vértices " + (i - 1) + " y " + i + " son el mismo punto.");
                l.Add(p);
            }
            if (l.Count < 2) throw new ArgumentException("'vertices' necesita al menos 2 puntos.");
            return l;
        }

        /// <summary>Punto a 'distancia' m más allá de 'fin' en la dirección de 'inicio' → 'fin' (prolongar una tangente).</summary>
        public static Punto2 Prolongar(Punto2 inicio, Punto2 fin, double distancia)
        {
            double dx = fin.X - inicio.X, dy = fin.Y - inicio.Y, m = Math.Sqrt(dx * dx + dy * dy);
            if (m < 1e-9) throw new ArgumentException("La tangente tiene longitud 0.");
            return new Punto2(fin.X + dx / m * distancia, fin.Y + dy / m * distancia);
        }

        private static string Texto(double v) => Math.Round(v, 4).ToString("0.####", Inv);
    }
}
