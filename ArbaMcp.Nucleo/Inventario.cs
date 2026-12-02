using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace ArbaMcp.Nucleo
{
    /// <summary>
    /// 1.26.0 (B-14.1): lo que inventario_dibujo decide sin Civil 3D: secciones que se piden, nombre del archivo de
    /// salida, qué perfiles llevan sus PVI, en qué progresivas se muestrea un perfil de superficie, el recuento por tipo y
    /// la cabecera del JSON. El plugin llena cada sección con lo que ya leen las herramientas listar_* (las llama por
    /// dentro) más la definición de las superficies (OperacionesSuperficie) y los volúmenes. La comparación de dos
    /// inventarios la hace comparar_inventarios en el puente.
    /// </summary>
    public static class Inventario
    {
        /// <summary>Formato del JSON: comparar_inventarios rechaza otro.</summary>
        public const string Formato = "arbamcp.inventario/1";

        public const string Ejes = "ejes";
        public const string Ensamblajes = "ensamblajes";
        public const string Corredores = "corredores";
        public const string Superficies = "superficies";
        public const string LineasMuestreo = "lineas_muestreo";
        public const string Intersecciones = "intersecciones";

        /// <summary>Secciones del inventario, en el orden en que se escriben.</summary>
        public static readonly IReadOnlyList<string> Secciones = new[] { Ejes, Ensamblajes, Corredores, Superficies, LineasMuestreo, Intersecciones };

        /// <summary>Muestras por defecto de un perfil de superficie (EG): VALIDACION_126_REPLICA, paso 3.1.</summary>
        public const int MuestrasPerfilSuperficie = 20;

        /// <summary>
        /// Secciones pedidas (todas si la lista está vacía), sin repetir y en el orden de Secciones. Error con las válidas
        /// si alguna no existe.
        /// </summary>
        public static List<string> LeerSecciones(IEnumerable<string> pedidas)
        {
            var l = (pedidas ?? Enumerable.Empty<string>()).Select(s => (s ?? "").Trim().ToLowerInvariant()).Where(s => s.Length > 0).ToList();
            if (l.Count == 0) return Secciones.ToList();
            var malas = l.Where(s => !Secciones.Contains(s)).Distinct().ToList();
            if (malas.Count > 0) throw new ArgumentException("Secciones desconocidas: " + string.Join(", ", malas) + ". Válidas: " + string.Join(", ", Secciones) + ".");
            return Secciones.Where(l.Contains).ToList();
        }

        /// <summary>«inventario_&lt;dibujo&gt;_&lt;AAAAMMDD_HHMMSS&gt;.json», con el nombre del dibujo sin extensión ni caracteres no válidos.</summary>
        public static string NombreArchivo(string dibujo, DateTime fecha)
        {
            string n = string.IsNullOrWhiteSpace(dibujo) ? "dibujo" : dibujo.Trim();
            int p = Math.Max(n.LastIndexOf('\\'), n.LastIndexOf('/'));
            if (p >= 0) n = n.Substring(p + 1);
            if (n.EndsWith(".dwg", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - 4);
            var sb = new StringBuilder();
            foreach (char c in n) sb.Append("<>:\"/\\|?*".IndexOf(c) >= 0 || char.IsControl(c) ? '_' : c);
            if (sb.Length == 0) sb.Append("dibujo");
            return "inventario_" + sb + "_" + fecha.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + ".json";
        }

        /// <summary>
        /// True si el perfil lleva su lista de PVI en el inventario. Los perfiles de superficie (EG) tienen miles de
        /// vértices que no son PVI de diseño: de esos se guardan muestras de cota (ProgresivasMuestra).
        /// </summary>
        public static bool PerfilConPvis(string tipoPerfil) => !EsPerfilDeSuperficie(tipoPerfil);

        /// <summary>True para ProfileType EG (perfil tomado de una superficie).</summary>
        public static bool EsPerfilDeSuperficie(string tipoPerfil) => string.Equals((tipoPerfil ?? "").Trim(), "EG", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// 'n' progresivas repartidas de 'inicio' a 'fin', los dos incluidos (con n = 1, el punto medio). Lista vacía si el
        /// rango no es válido.
        /// </summary>
        public static List<double> ProgresivasMuestra(double inicio, double fin, int n = MuestrasPerfilSuperficie)
        {
            var l = new List<double>();
            if (double.IsNaN(inicio) || double.IsNaN(fin) || double.IsInfinity(inicio) || double.IsInfinity(fin) || fin < inicio || n < 1) return l;
            if (n == 1) { l.Add((inicio + fin) / 2); return l; }
            for (int i = 0; i < n; i++) l.Add(i == n - 1 ? fin : inicio + (fin - inicio) * i / (n - 1));
            return l;
        }

        /// <summary>Cabecera del JSON (formato, versión, fecha y nombre del dibujo, sin carpeta).</summary>
        public static Dictionary<string, object> Cabecera(string version, DateTime fecha, string dibujo)
        {
            string nombre = dibujo;
            if (!string.IsNullOrWhiteSpace(nombre))
            {
                int p = Math.Max(nombre.LastIndexOf('\\'), nombre.LastIndexOf('/'));
                if (p >= 0) nombre = nombre.Substring(p + 1);
            }
            return new Dictionary<string, object>
            {
                ["formato"] = Formato,
                ["version_plugin"] = version,
                ["fecha"] = fecha.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                ["dibujo"] = nombre
            };
        }
    }

    /// <summary>
    /// 1.26.0: recuento de objetos por tipo del inventario (ejes, pis, perfiles, pvis, regiones...), en el orden en que
    /// se suman, y errores de lectura (sección, objeto y texto). Un error no corta el inventario: queda en la lista.
    /// </summary>
    public sealed class RecuentoInventario
    {
        private readonly List<string> _orden = new List<string>();
        private readonly Dictionary<string, int> _n = new Dictionary<string, int>(StringComparer.Ordinal);
        public readonly List<Dictionary<string, object>> Errores = new List<Dictionary<string, object>>();

        public void Sumar(string tipo, int cuantos = 1)
        {
            if (string.IsNullOrWhiteSpace(tipo)) return;
            if (!_n.ContainsKey(tipo)) { _n[tipo] = 0; _orden.Add(tipo); }
            _n[tipo] += Math.Max(0, cuantos);
        }

        public int De(string tipo) => _n.TryGetValue(tipo ?? "", out int v) ? v : 0;

        public void Error(string seccion, string objeto, string texto)
            => Errores.Add(new Dictionary<string, object> { ["seccion"] = seccion, ["objeto"] = objeto, ["error"] = texto });

        public Dictionary<string, object> ComoDiccionario()
        {
            var d = new Dictionary<string, object>();
            foreach (var t in _orden) d[t] = _n[t];
            return d;
        }
    }
}
