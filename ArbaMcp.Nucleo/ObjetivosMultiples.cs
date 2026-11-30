using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace ArbaMcp.Nucleo
{
    /// <summary>
    /// 1.25.0 (bloque A2, P§6 ter): varios objetivos en el mismo parámetro de un subensamblaje, como hace Civil 3D (por
    /// ejemplo el carril de un retorno con el eje del ramal y el borde de la vía principal). Hasta la 1.24.1, en
    /// asignar_objetivos cada elemento del lote sobre el mismo parámetro reemplazaba al anterior y la verificación del
    /// primero fallaba. Ahora:
    ///  - 'objetivo' acepta un arreglo JSON de nombres (o el texto de un arreglo, como lo manda el puente);
    ///  - 'agregar: true' suma los objetivos nuevos a los que ya tiene el parámetro, sin repetir;
    ///  - en un lote, los elementos del mismo parámetro se combinan en orden y se escribe una sola vez el resultado final;
    ///    todos esos elementos esperan ese mismo final, y la restauración guarda lo que había antes del primero.
    /// Pura lógica, genérica en el tipo del id (ObjectId en el plugin, texto en las pruebas).
    /// </summary>
    public static class ObjetivosMultiples
    {
        /// <summary>
        /// Nombres de objetivo de un parámetro: un arreglo JSON, el texto de un arreglo JSON («["A","B"]») o un nombre
        /// suelto. Vacío si falta. 'ninguno' en un arreglo de un solo elemento se respeta (quita el objetivo).
        /// </summary>
        public static List<string> LeerNombres(JsonElement a, string n)
        {
            var l = new List<string>();
            if (!Argumentos.Tiene(a, n)) return l;
            var v = a.GetProperty(n);
            if (v.ValueKind == JsonValueKind.String)
            {
                string s = (v.GetString() ?? "").Trim();
                if (s.StartsWith("[", StringComparison.Ordinal))
                {
                    try { using (var d = JsonDocument.Parse(s)) return DeArreglo(d.RootElement, n); }
                    catch (JsonException ex) { throw new ArgumentException("El parámetro '" + n + "' parece una lista JSON pero no es válida: " + ex.Message); }
                }
                if (s.Length > 0) l.Add(s);
                return l;
            }
            if (v.ValueKind == JsonValueKind.Array) return DeArreglo(v, n);
            l.Add(v.ToString());
            return l;
        }

        private static List<string> DeArreglo(JsonElement arr, string n)
        {
            if (arr.ValueKind != JsonValueKind.Array) throw new ArgumentException("El parámetro '" + n + "' debe ser un nombre o una lista de nombres.");
            var l = new List<string>();
            foreach (var e in arr.EnumerateArray())
            {
                string s = e.ValueKind == JsonValueKind.String ? e.GetString() : e.ToString();
                if (!string.IsNullOrWhiteSpace(s)) l.Add(s.Trim());
            }
            if (l.Count == 0) throw new ArgumentException("La lista '" + n + "' está vacía. Para quitar el objetivo usa \"ninguno\".");
            return l;
        }

        /// <summary>True si el texto quita el objetivo («ninguno», «none» o vacío).</summary>
        public static bool EsNinguno(string s)
        {
            string t = (s ?? "").Trim();
            return t.Length == 0 || string.Equals(t, "ninguno", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "none", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Combina en orden los pasos sobre un mismo parámetro: con 'agregar' suma (sin repetir) a lo acumulado; sin él,
        /// reemplaza. 'original' es lo que tiene el parámetro antes del primer paso.
        /// </summary>
        public static List<T> Combinar<T>(IEnumerable<T> original, IEnumerable<(bool agregar, IEnumerable<T> ids)> pasos, IEqualityComparer<T> cmp = null)
        {
            cmp = cmp ?? EqualityComparer<T>.Default;
            var acc = new List<T>(original ?? Enumerable.Empty<T>());
            foreach (var (agregar, ids) in pasos ?? Enumerable.Empty<(bool, IEnumerable<T>)>())
            {
                var nuevos = (ids ?? Enumerable.Empty<T>()).ToList();
                if (!agregar) acc = new List<T>();
                foreach (var id in nuevos) if (!acc.Contains(id, cmp)) acc.Add(id);
            }
            return acc;
        }

        /// <summary>
        /// Grupos de un lote por parámetro: para cada clave, los índices de sus elementos en orden. El plugin escribe
        /// solo en el último índice de cada grupo, con el resultado de Combinar sobre todos.
        /// </summary>
        public static Dictionary<string, List<int>> Agrupar(IList<string> claves)
        {
            var d = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < claves.Count; i++)
            {
                if (!d.TryGetValue(claves[i], out var l)) d[claves[i]] = l = new List<int>();
                l.Add(i);
            }
            return d;
        }

        /// <summary>Clave de un parámetro de objetivo dentro de un corredor: línea base, región, subensamblaje, tipo, grupo y parámetro.</summary>
        public static string Clave(string lineaBase, string region, string sub, string tipo, string grupo, string parametro)
            => string.Join("|", new[] { lineaBase, region, sub, tipo, grupo, parametro }.Select(x => (x ?? "").Trim().ToLowerInvariant()));
    }
}
