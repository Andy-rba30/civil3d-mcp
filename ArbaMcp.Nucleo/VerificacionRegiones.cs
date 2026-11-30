using System;
using System.Collections.Generic;
using System.Linq;

namespace ArbaMcp.Nucleo
{
    /// <summary>Un objetivo de desplazamiento de una pieza de una región, medido en cada progresiva (desplazamiento con signo: negativo a la izquierda).</summary>
    public sealed class ObjetivoMuestreado
    {
        public string Subensamblaje, Grupo, Parametro;
        /// <summary>"izquierda", "derecha" o "ninguno".</summary>
        public string Lado;
        /// <summary>Posición de la pieza en su grupo (para encadenar las piezas del mismo lado).</summary>
        public int Orden;
        public List<string> Objetivos = new List<string>();
        /// <summary>Progresiva → desplazamiento del objetivo en la normal al eje; null = la normal no lo corta.</summary>
        public SortedDictionary<double, double?> Desplazamientos = new SortedDictionary<double, double?>();
    }

    /// <summary>
    /// 1.25.0 (bloque B, P§6 bis): regiones (verificar). Los errores del visor de sucesos de un corredor de intersección
    /// salieron de tres casos que se calculan sin reconstruir, trazando la normal al eje cada 0,25 m:
    ///  1. el objetivo no cubre la progresiva de inicio o de fin de la región (Civil 3D usa el ancho por defecto ahí);
    ///  2. el objetivo queda del lado contrario del eje o con desplazamiento 0 (carril de giro que nace con ancho 0);
    ///  3. dos objetivos encadenados del mismo lado se cruzan o casi (ancho &lt; 1 cm entre piezas: borde de pavimento
    ///     igual al de carril y la berma ShoulderExtendAll con ancho negativo, «El valor está en el lado equivocado»).
    /// Devuelve, por pieza, los tramos de cada caso y, por región, los límites con todo bien. Pura geometría.
    /// </summary>
    public static class VerificacionRegiones
    {
        public const double PasoPorDefecto = 0.25;
        public const double AnchoMinimo = 0.01;
        public const double DesplazamientoMinimo = 0.001;
        public const int MaximoMuestras = 40000;

        /// <summary>Progresivas de 'inicio' a 'fin' cada 'paso', con las dos de los extremos.</summary>
        public static List<double> Progresivas(double inicio, double fin, double paso)
        {
            if (!(paso > 0)) throw new ArgumentException("'paso' debe ser mayor que 0 (por defecto " + PasoPorDefecto + " m).");
            if (fin < inicio) throw new ArgumentException("La región termina antes de empezar.");
            int n = (int)Math.Floor((fin - inicio) / paso + 1e-9);
            if (n + 2 > MaximoMuestras) throw new ArgumentException("Con paso " + paso + " m salen " + (n + 2) + " progresivas (máximo " + MaximoMuestras + "): verifica una región cada vez o usa un paso mayor.");
            var l = new List<double>();
            for (int i = 0; i <= n; i++) l.Add(inicio + i * paso);
            if (fin - l[l.Count - 1] > 1e-6) l.Add(fin);
            return l;
        }

        /// <summary>Agrupa progresivas consecutivas (separadas como mucho 1,5 pasos) en tramos [desde, hasta].</summary>
        public static List<double[]> Tramos(IEnumerable<double> pks, double paso)
        {
            var l = new List<double[]>();
            foreach (var pk in pks.OrderBy(x => x))
            {
                if (l.Count > 0 && pk - l[l.Count - 1][1] <= paso * 1.5 + 1e-9) l[l.Count - 1][1] = pk;
                else l.Add(new[] { pk, pk });
            }
            return l;
        }

        private static bool LadoMal(string lado, double d)
            => Math.Abs(d) < DesplazamientoMinimo || (lado == "izquierda" && d > 0) || (lado == "derecha" && d < 0);

        /// <summary>Analiza una región: por pieza, los tramos sin objetivo, con el lado equivocado y con ancho menor de 1 cm con la pieza anterior del mismo lado.</summary>
        public static Dictionary<string, object> Analizar(string region, double inicio, double fin, double paso, IList<ObjetivoMuestreado> objetivos)
        {
            var piezas = new List<object>();
            var malas = new HashSet<double>();
            var todas = new SortedSet<double>(objetivos.SelectMany(o => o.Desplazamientos.Keys));
            // Encadenadas: mismo grupo y lado, en orden; el ancho de una es su |d| menos el |d| de la anterior
            var anterior = new Dictionary<ObjetivoMuestreado, ObjetivoMuestreado>();
            foreach (var g in objetivos.Where(o => o.Lado == "izquierda" || o.Lado == "derecha").GroupBy(o => (o.Grupo ?? "") + "|" + o.Lado))
            {
                var orden = g.OrderBy(o => o.Orden).ToList();
                for (int i = 1; i < orden.Count; i++) anterior[orden[i]] = orden[i - 1];
            }
            foreach (var o in objetivos)
            {
                var sin = o.Desplazamientos.Where(kv => kv.Value == null).Select(kv => kv.Key).ToList();
                var lado = o.Desplazamientos.Where(kv => kv.Value.HasValue && LadoMal(o.Lado, kv.Value.Value)).Select(kv => kv.Key).ToList();
                var estrecho = new List<double>();
                string conQuien = null;
                if (anterior.TryGetValue(o, out var a))
                {
                    conQuien = a.Subensamblaje;
                    foreach (var kv in o.Desplazamientos)
                        if (kv.Value.HasValue && a.Desplazamientos.TryGetValue(kv.Key, out var da) && da.HasValue
                            && Math.Abs(kv.Value.Value) - Math.Abs(da.Value) < AnchoMinimo)
                            estrecho.Add(kv.Key);
                }
                foreach (var pk in sin.Concat(lado).Concat(estrecho)) malas.Add(pk);
                bool cubreInicio = o.Desplazamientos.Count > 0 && o.Desplazamientos.First().Value.HasValue;
                bool cubreFin = o.Desplazamientos.Count > 0 && o.Desplazamientos.Last().Value.HasValue;
                piezas.Add(new Dictionary<string, object>
                {
                    ["subensamblaje"] = o.Subensamblaje,
                    ["grupo"] = o.Grupo,
                    ["lado"] = o.Lado,
                    ["parametro"] = o.Parametro,
                    ["objetivos"] = o.Objetivos,
                    ["cubre_inicio"] = cubreInicio,
                    ["cubre_fin"] = cubreFin,
                    ["sin_objetivo"] = Tramos(sin, paso).Select(Redondear).ToList(),
                    ["lado_equivocado"] = Tramos(lado, paso).Select(Redondear).ToList(),
                    ["ancho_menor_1cm"] = Tramos(estrecho, paso).Select(Redondear).ToList(),
                    ["encadenada_con"] = conQuien,
                    ["ok"] = sin.Count == 0 && lado.Count == 0 && estrecho.Count == 0
                });
            }
            // Límites válidos: el tramo más largo de progresivas seguidas sin ningún problema
            double[] mejor = null;
            foreach (var t in Tramos(todas.Where(pk => !malas.Contains(pk)), paso))
                if (mejor == null || t[1] - t[0] > mejor[1] - mejor[0]) mejor = t;
            bool ok = malas.Count == 0;
            return new Dictionary<string, object>
            {
                ["region"] = region,
                ["inicio"] = Argumentos.Redondear(inicio),
                ["fin"] = Argumentos.Redondear(fin),
                ["paso"] = paso,
                ["ok"] = ok,
                ["piezas"] = piezas,
                ["limites_validos"] = ok ? null : mejor == null ? null : Redondear(mejor),
                ["propuesta"] = ok ? null : mejor == null
                    ? "Ninguna progresiva de la región está bien: revisa los objetivos con listar_objetivos."
                    : "Ajusta la región a " + Texto(mejor[0]) + "–" + Texto(mejor[1]) + " con regiones (accion=rango), o corrige los objetivos de las piezas marcadas."
            };
        }

        /// <summary>
        /// Desplazamientos con signo (positivo a la derecha) donde la normal al eje en 'p', de dirección 'derecha' (unitaria,
        /// hacia la derecha del eje), corta la polilínea 'puntos' (en planta), hasta 'alcance' m a cada lado.
        /// </summary>
        public static List<double> CortesNormal(Punto2 p, Punto2 derecha, IList<Punto2> puntos, double alcance)
        {
            var l = new List<double>();
            for (int i = 1; i < puntos.Count; i++)
            {
                var a = puntos[i - 1]; var b = puntos[i];
                // p + t·derecha = a + u·(b − a), con t en [−alcance, alcance] y u en [0, 1]
                double ex = b.X - a.X, ey = b.Y - a.Y;
                double den = derecha.X * (-ey) - derecha.Y * (-ex);
                if (Math.Abs(den) < 1e-12) continue;
                double rx = a.X - p.X, ry = a.Y - p.Y;
                double t = (rx * (-ey) - ry * (-ex)) / den;
                double u = (derecha.X * ry - derecha.Y * rx) / den;
                if (u < -1e-9 || u > 1 + 1e-9 || Math.Abs(t) > alcance) continue;
                if (!l.Any(x => Math.Abs(x - t) < 1e-6)) l.Add(t);
            }
            return l;
        }

        /// <summary>
        /// El desplazamiento que cuenta para una pieza entre los cortes de sus objetivos: el más cercano al eje del lado de la
        /// pieza; si no hay ninguno de ese lado, el más cercano del otro (y saldrá como lado equivocado); null si no hay cortes.
        /// </summary>
        public static double? Elegir(IEnumerable<double> cortes, string lado)
        {
            var l = (cortes ?? Enumerable.Empty<double>()).ToList();
            if (l.Count == 0) return null;
            var propios = lado == "izquierda" ? l.Where(d => d < 0).ToList() : lado == "derecha" ? l.Where(d => d > 0).ToList() : l;
            var de = propios.Count > 0 ? propios : l;
            return de.OrderBy(d => Math.Abs(d)).First();
        }

        private static object Redondear(double[] t) => new[] { Argumentos.Redondear(t[0]), Argumentos.Redondear(t[1]) };
        private static string Texto(double v) => Math.Round(v, 3).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
    }
}
