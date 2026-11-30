using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ArbaMcp.Nucleo
{
    /// <summary>Un tramo del plan de regiones de crear_corredor (regiones) o de regiones (rehacer).</summary>
    public sealed class TramoPlan
    {
        public int Indice;
        public double Desde, Hasta;
        /// <summary>Región que se conserva (nombre o índice de listar_regiones), solo en 'rehacer'; null = región nueva.</summary>
        public string RegionVieja;
        /// <summary>Ensamblaje de la región; null con Hueco = false = el de por defecto (o el de la región vieja).</summary>
        public string Ensamblaje;
        /// <summary>"ensamblaje": null explícito: tramo sin región (un hueco del corredor).</summary>
        public bool Hueco;
        /// <summary>Frecuencias pedidas (frecuencia_tangentes...), vacío = las de por defecto (o las de la región vieja).</summary>
        public Dictionary<string, double> Frecuencias = new Dictionary<string, double>();
        /// <summary>Asignaciones de objetivos (como los elementos de asignar_objetivos, sin región ni línea base).</summary>
        public List<JsonElement> Objetivos = new List<JsonElement>();
        /// <summary>Nombre de la región (por defecto R01, R02... por orden); null en un hueco.</summary>
        public string Nombre;
        /// <summary>True si el nombre no vino en el plan (lo puso Leer); rehacer conserva entonces el de la región vieja.</summary>
        public bool NombreAutomatico;
        /// <summary>
        /// Parámetros con algún objetivo copiados de la región vieja (los rellena rehacer con lo que copió de verdad:
        /// auditoría de la 1.25.0, H2); null si no se sabe o no hay región vieja.
        /// </summary>
        public int? ObjetivosCopiados;

        public Dictionary<string, object> ComoDiccionario() => new Dictionary<string, object>
        {
            ["indice"] = Indice,
            ["nombre"] = Nombre,
            ["desde"] = Argumentos.Redondear(Desde),
            ["hasta"] = Argumentos.Redondear(Hasta),
            ["ensamblaje"] = Hueco ? null : Ensamblaje,
            ["hueco"] = Hueco,
            ["region_vieja"] = RegionVieja,
            ["frecuencias"] = Frecuencias.Count == 0 ? null : Frecuencias.ToDictionary(k => k.Key, k => (object)k.Value),
            ["objetivos"] = Objetivos.Count,
            // validación de la 1.25.0 (F13): 'objetivos' cuenta solo los del plan; los que se copian de la región vieja, aquí
            ["objetivos_copiados"] = ObjetivosCopiados
        };
    }

    /// <summary>
    /// 1.25.0 (bloque B, P§6 bis): plan de regiones de un corredor y nombres de región. crear_corredor con 'regiones'
    /// arma todas las regiones de una vez (en obra, 17 regiones costaron unas 40 llamadas); regiones (rehacer) rehace el
    /// corredor conservando ensamblajes, frecuencias y objetivos de las regiones viejas. dividir nombra «R02», «R03»...
    /// en vez de «R01 [Copiar]».
    /// </summary>
    public static class PlanRegiones
    {
        /// <summary>
        /// Auditoría de la 1.25.0 (H2): GetTargets() da una entrada por cada parámetro que admite objetivo, lo tenga o no;
        /// solo cuentan los que tienen alguno ('idsPorParametro': cuántos objetivos tiene cada parámetro).
        /// </summary>
        public static int ConObjetivo(IEnumerable<int> idsPorParametro) => (idsPorParametro ?? Enumerable.Empty<int>()).Count(n => n > 0);

        public const int MaximoTramos = 200;
        public const double Tolerancia = 1e-6;
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>
        /// Lee el plan: [{desde, hasta, ensamblaje | null, frecuencias, objetivos, nombre, region_vieja}]. 'frecuencias' es un
        /// número (las cuatro iguales) o {tangentes, curvas, espirales, perfil}. 'region_vieja' solo si se permite (rehacer).
        /// Los nombres que faltan se ponen R01, R02... en orden, sin contar los huecos.
        /// </summary>
        public static List<TramoPlan> Leer(JsonElement plan, bool conRegionVieja)
        {
            if (plan.ValueKind == JsonValueKind.String)
            {
                try { using (var d = JsonDocument.Parse(plan.GetString())) plan = d.RootElement.Clone(); }
                catch (JsonException ex) { throw new ArgumentException("El plan de regiones debe ser JSON válido: " + ex.Message); }
            }
            if (plan.ValueKind != JsonValueKind.Array || plan.GetArrayLength() == 0)
                throw new ArgumentException("El plan de regiones debe ser una lista: [{\"desde\": 0, \"hasta\": 120, \"ensamblaje\": \"Seccion A\"}, {\"desde\": 120, \"hasta\": 150, \"ensamblaje\": null}, ...] (ensamblaje null = tramo sin región).");
            if (plan.GetArrayLength() > MaximoTramos) throw new ArgumentException("El plan admite como máximo " + MaximoTramos + " tramos.");
            var l = new List<TramoPlan>();
            int i = 0;
            foreach (var e in plan.EnumerateArray())
            {
                string donde = "Tramo " + i;
                if (e.ValueKind != JsonValueKind.Object) throw new ArgumentException(donde + " no es un objeto con desde y hasta.");
                var t = new TramoPlan { Indice = i, Desde = Numero(e, "desde", donde), Hasta = Numero(e, "hasta", donde) };
                if (t.Hasta <= t.Desde + Tolerancia) throw new ArgumentException(donde + " va de " + Texto(t.Desde) + " a " + Texto(t.Hasta) + ": 'hasta' debe ser mayor que 'desde'.");
                if (e.TryGetProperty("ensamblaje", out var en))
                {
                    if (en.ValueKind == JsonValueKind.Null) t.Hueco = true;
                    else if (en.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(en.GetString())) t.Ensamblaje = en.GetString().Trim();
                    else throw new ArgumentException(donde + ": 'ensamblaje' debe ser el nombre de un ensamblaje o null (tramo sin región).");
                }
                if (e.TryGetProperty("region_vieja", out var rv) && rv.ValueKind != JsonValueKind.Null)
                {
                    if (!conRegionVieja) throw new ArgumentException(donde + ": 'region_vieja' solo vale en regiones (rehacer).");
                    t.RegionVieja = rv.ValueKind == JsonValueKind.String ? rv.GetString().Trim() : rv.GetRawText();
                }
                if (e.TryGetProperty("nombre", out var nm) && nm.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(nm.GetString())) t.Nombre = nm.GetString().Trim();
                if (e.TryGetProperty("frecuencias", out var fr) && fr.ValueKind != JsonValueKind.Null) t.Frecuencias = Frecuencias(fr, donde);
                if (e.TryGetProperty("objetivos", out var ob) && ob.ValueKind != JsonValueKind.Null)
                {
                    if (ob.ValueKind != JsonValueKind.Array) throw new ArgumentException(donde + ": 'objetivos' debe ser una lista de asignaciones como las de asignar_objetivos (subensamblaje, tipo, objetivo...).");
                    foreach (var o in ob.EnumerateArray()) t.Objetivos.Add(o.Clone());
                }
                if (t.Hueco && (t.Objetivos.Count > 0 || t.Frecuencias.Count > 0 || t.RegionVieja != null))
                    throw new ArgumentException(donde + " es un hueco (ensamblaje null): no lleva frecuencias, objetivos ni region_vieja.");
                l.Add(t);
                i++;
            }
            int k = 1;
            var usados = new HashSet<string>(l.Where(x => x.Nombre != null).Select(x => x.Nombre), StringComparer.OrdinalIgnoreCase);
            foreach (var t in l.Where(x => !x.Hueco))
            {
                if (t.Nombre != null) { k++; continue; }
                string n;
                do n = NombreRegion(k++); while (usados.Contains(n));
                t.Nombre = n;
                t.NombreAutomatico = true;
                usados.Add(n);
            }
            var repetido = l.Where(x => !x.Hueco).GroupBy(x => x.Nombre, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
            if (repetido != null) throw new ArgumentException("El nombre de región '" + repetido.Key + "' está repetido en el plan.");
            if (!l.Any(x => !x.Hueco)) throw new ArgumentException("El plan no tiene ninguna región (todos los tramos son huecos).");
            return l;
        }

        /// <summary>
        /// Validación de la 1.25.0 (F13): en rehacer, un tramo con region_vieja y sin 'nombre' conserva el nombre de su región
        /// vieja (antes, R03 pasaba a llamarse R02). Si dos tramos vienen de la misma región, solo el primero lo conserva.
        /// Los demás tramos sin nombre toman el R01, R02... libre más bajo. 'nombreDeVieja' da el nombre real de una
        /// region_vieja (nombre o índice de listar_regiones).
        /// </summary>
        public static void ConservarNombresViejos(IList<TramoPlan> plan, Func<string, string> nombreDeVieja)
        {
            var regiones = plan.Where(t => !t.Hueco).ToList();
            var usados = new HashSet<string>(regiones.Where(t => !t.NombreAutomatico).Select(t => t.Nombre), StringComparer.OrdinalIgnoreCase);
            var conservados = new HashSet<TramoPlan>();
            foreach (var t in regiones.Where(t => t.NombreAutomatico && t.RegionVieja != null))
            {
                string n = nombreDeVieja(t.RegionVieja);
                if (string.IsNullOrWhiteSpace(n) || usados.Contains(n)) continue;
                t.Nombre = n;
                usados.Add(n);
                conservados.Add(t);
            }
            int k = 1;
            foreach (var t in regiones.Where(t => t.NombreAutomatico && !conservados.Contains(t)))
            {
                string n;
                do n = NombreRegion(k++); while (usados.Contains(n));
                t.Nombre = n;
                usados.Add(n);
            }
        }

        /// <summary>
        /// Validación de la 1.25.0 (F3): posición de una región en la lista leída de la línea base, por nombre y rango
        /// (±1e-6). Cada recorrido de BaselineRegions da objetos nuevos, así que ReferenceEquals nunca coincide. −1 si no está.
        /// </summary>
        public static int IndiceRegion(IList<(string nombre, double inicio, double fin)> regiones, string nombre, double inicio, double fin)
        {
            for (int i = 0; i < regiones.Count; i++)
                if (string.Equals(regiones[i].nombre, nombre, StringComparison.Ordinal) && Math.Abs(regiones[i].inicio - inicio) <= Tolerancia && Math.Abs(regiones[i].fin - fin) <= Tolerancia)
                    return i;
            return -1;
        }

        /// <summary>En orden, sin solapes (un tramo empieza donde acaba el anterior o después) y dentro de [inicio, fin].</summary>
        public static void Validar(IList<TramoPlan> plan, double inicio, double fin)
        {
            for (int i = 0; i < plan.Count; i++)
            {
                var t = plan[i];
                if (t.Desde < inicio - 0.01 || t.Hasta > fin + 0.01)
                    throw new ArgumentException("El tramo " + i + " (" + Texto(t.Desde) + "–" + Texto(t.Hasta) + ") sale del rango del corredor (" + Texto(inicio) + "–" + Texto(fin) + ", el tramo común del eje y la rasante).");
                if (i > 0 && t.Desde < plan[i - 1].Hasta - Tolerancia)
                    throw new ArgumentException("Los tramos " + (i - 1) + " y " + i + " se solapan o no van en orden (" + Texto(plan[i - 1].Desde) + "–" + Texto(plan[i - 1].Hasta) + " y " + Texto(t.Desde) + "–" + Texto(t.Hasta) + "). Ordénalos por progresiva.");
            }
        }

        /// <summary>«R01», «R02»...</summary>
        public static string NombreRegion(int k) => "R" + k.ToString("00", Inv);

        /// <summary>
        /// Nombre de la región que sale de dividir 'nombre' (1.25.0): si acaba en número, el siguiente libre con los mismos
        /// dígitos (R01 → R02, o R03 si R02 ya existe); si no, «nombre (2)», «nombre (3)»... Nunca «[Copiar]».
        /// </summary>
        public static string Siguiente(string nombre, IEnumerable<string> existentes)
        {
            var usados = new HashSet<string>(existentes ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            string limpio = Regex.Replace(nombre ?? "", @"(\s*\[[^\]]*\])+\s*$", "").Trim();
            var m = Regex.Match(limpio, @"^(.*?)(\d+)$");
            if (m.Success)
            {
                string pre = m.Groups[1].Value; int digitos = m.Groups[2].Value.Length;
                long n = long.Parse(m.Groups[2].Value, Inv);
                string c;
                do c = pre + (++n).ToString(new string('0', digitos), Inv); while (usados.Contains(c));
                return c;
            }
            for (int k = 2; ; k++)
            {
                string c = limpio + " (" + k + ")";
                if (!usados.Contains(c)) return c;
            }
        }

        private static Dictionary<string, double> Frecuencias(JsonElement fr, string donde)
        {
            var d = new Dictionary<string, double>();
            if (fr.ValueKind == JsonValueKind.Number)
            {
                double v = fr.GetDouble();
                if (v <= 0) throw new ArgumentException(donde + ": la frecuencia debe ser mayor que 0.");
                foreach (var k in new[] { "frecuencia_tangentes", "frecuencia_curvas", "frecuencia_espirales", "frecuencia_perfil" }) d[k] = v;
                return d;
            }
            if (fr.ValueKind != JsonValueKind.Object) throw new ArgumentException(donde + ": 'frecuencias' debe ser un número o {\"tangentes\": 10, \"curvas\": 5, \"espirales\": 5, \"perfil\": 5}.");
            foreach (var p in fr.EnumerateObject())
            {
                string clave = p.Name.Trim().ToLowerInvariant();
                if (!new[] { "tangentes", "curvas", "espirales", "perfil" }.Contains(clave)) throw new ArgumentException(donde + ": frecuencia desconocida '" + p.Name + "' (tangentes, curvas, espirales o perfil).");
                if (p.Value.ValueKind != JsonValueKind.Number || p.Value.GetDouble() <= 0) throw new ArgumentException(donde + ": la frecuencia '" + p.Name + "' debe ser un número mayor que 0.");
                d["frecuencia_" + clave] = p.Value.GetDouble();
            }
            return d;
        }

        private static double Numero(JsonElement e, string n, string donde)
        {
            if (!e.TryGetProperty(n, out var v) || v.ValueKind != JsonValueKind.Number) throw new ArgumentException(donde + " no tiene '" + n + "' (número, progresiva en m).");
            return v.GetDouble();
        }

        private static string Texto(double v) => Math.Round(v, 4).ToString("0.####", Inv);
    }
}
