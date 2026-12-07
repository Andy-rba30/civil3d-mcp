using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace ArbaMcp.Nucleo
{
    /// <summary>
    /// 1.28.0: cota_superficie con muchos puntos en una sola llamada (de lectura). Hasta la 1.25.0 daba la cota de un
    /// punto (x, y); la optimización de la geometría (optimizar_geometria, en el puente) necesita miles. Modos, uno por
    /// llamada: 'x' e 'y' (un punto, la respuesta de siempre), 'puntos' (lista de [x, y] o de {x, y}), 'malla'
    /// ({xmin, ymin, xmax, ymax, paso}: los nodos de una cuadrícula, por filas de y) y 'alineamiento' con 'paso' (las
    /// progresivas del eje cada 'paso', con 'desde', 'hasta' y 'desplazamientos' opcionales). Pura lógica: lee y comprueba
    /// lo pedido y genera los puntos; el plugin llama a FindElevationAtXY en cada uno.
    /// </summary>
    public static class MuestreoCotas
    {
        /// <summary>Puntos como máximo en una llamada (unos 10 s de FindElevationAtXY; la respuesta, unos 2 MB).</summary>
        public const int MaxPuntos = 250000;
        public const int MaxDesplazamientos = 50;

        public enum Modo { Punto, Puntos, Malla, Eje }

        public sealed class Malla
        {
            public double Xmin, Ymin, Xmax, Ymax, Paso;
            public int Nx, Ny;
            public double X(int i) => Xmin + i * Paso;
            public double Y(int j) => Ymin + j * Paso;
        }

        /// <summary>El modo de la llamada; error si no hay ninguno o hay más de uno.</summary>
        public static Modo ElegirModo(JsonElement a)
        {
            bool punto = Argumentos.Tiene(a, "x") || Argumentos.Tiene(a, "y");
            var modos = new List<Modo>();
            if (punto) modos.Add(Modo.Punto);
            if (Argumentos.Tiene(a, "puntos")) modos.Add(Modo.Puntos);
            if (Argumentos.Tiene(a, "malla")) modos.Add(Modo.Malla);
            if (Argumentos.Tiene(a, "alineamiento")) modos.Add(Modo.Eje);
            if (modos.Count == 0) throw new ArgumentException("Indica 'x' e 'y' (un punto), 'puntos' (lista de [x, y]), 'malla' ({xmin, ymin, xmax, ymax, paso}) o 'alineamiento' con 'paso'.");
            if (modos.Count > 1) throw new ArgumentException("Usa un solo modo por llamada: 'x'/'y', 'puntos', 'malla' o 'alineamiento' (llegaron " + string.Join(", ", modos.Select(Nombre)) + ").");
            if (modos[0] == Modo.Punto && !(Argumentos.Tiene(a, "x") && Argumentos.Tiene(a, "y"))) throw new ArgumentException("Faltan los parámetros obligatorios 'x' e 'y'.");
            return modos[0];
        }

        public static string Nombre(Modo m) => m == Modo.Punto ? "x/y" : m == Modo.Puntos ? "puntos" : m == Modo.Malla ? "malla" : "alineamiento";

        private static double Numero(JsonElement v, string donde)
        {
            if (v.ValueKind == JsonValueKind.Number) return v.GetDouble();
            if (v.ValueKind == JsonValueKind.String && double.TryParse((v.GetString() ?? "").Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double d)) return d;
            throw new ArgumentException(donde + " debe ser un número.");
        }

        private static double Finito(double v, string donde)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) throw new ArgumentException(donde + " debe ser un número finito.");
            return v;
        }

        /// <summary>'puntos': [[x, y], ...] o [{"x": .., "y": ..}, ...]. Al menos uno y como mucho MaxPuntos.</summary>
        public static List<(double X, double Y)> LeerPuntos(JsonElement v)
        {
            if (v.ValueKind != JsonValueKind.Array) throw new ArgumentException("'puntos' debe ser una lista de [x, y] o de {\"x\": .., \"y\": ..}.");
            var r = new List<(double, double)>();
            int i = 0;
            foreach (var p in v.EnumerateArray())
            {
                string donde = "El punto " + (i + 1) + " de 'puntos'";
                double x, y;
                if (p.ValueKind == JsonValueKind.Array)
                {
                    var l = p.EnumerateArray().ToList();
                    if (l.Count < 2) throw new ArgumentException(donde + " debe tener x e y.");
                    x = Numero(l[0], donde + " (x)"); y = Numero(l[1], donde + " (y)");
                }
                else if (p.ValueKind == JsonValueKind.Object && p.TryGetProperty("x", out var px) && p.TryGetProperty("y", out var py))
                {
                    x = Numero(px, donde + " (x)"); y = Numero(py, donde + " (y)");
                }
                else throw new ArgumentException(donde + " debe ser [x, y] o {\"x\": .., \"y\": ..}.");
                r.Add((Finito(x, donde + " (x)"), Finito(y, donde + " (y)")));
                if (r.Count > MaxPuntos) throw new ArgumentException("'puntos' tiene más de " + MaxPuntos + " puntos: divide la petición.");
                i++;
            }
            if (r.Count == 0) throw new ArgumentException("'puntos' está vacía.");
            return r;
        }

        /// <summary>'malla': {xmin, ymin, xmax, ymax, paso}, con xmax &gt; xmin, ymax &gt; ymin, paso &gt; 0 y como mucho MaxPuntos nodos.</summary>
        public static Malla LeerMalla(JsonElement v)
        {
            if (v.ValueKind != JsonValueKind.Object) throw new ArgumentException("'malla' debe ser {\"xmin\", \"ymin\", \"xmax\", \"ymax\", \"paso\"}.");
            double Campo(string n)
            {
                if (!v.TryGetProperty(n, out var c) || c.ValueKind == JsonValueKind.Null) throw new ArgumentException("Falta '" + n + "' en 'malla'.");
                return Finito(Numero(c, "'" + n + "' de 'malla'"), "'" + n + "' de 'malla'");
            }
            var m = new Malla { Xmin = Campo("xmin"), Ymin = Campo("ymin"), Xmax = Campo("xmax"), Ymax = Campo("ymax"), Paso = Campo("paso") };
            if (m.Paso <= 0) throw new ArgumentException("'paso' de 'malla' debe ser mayor que 0.");
            if (m.Xmax <= m.Xmin || m.Ymax <= m.Ymin) throw new ArgumentException("En 'malla', xmax debe ser mayor que xmin e ymax mayor que ymin.");
            double nx = Math.Floor((m.Xmax - m.Xmin) / m.Paso + 1e-9) + 1, ny = Math.Floor((m.Ymax - m.Ymin) / m.Paso + 1e-9) + 1;
            if (nx * ny > MaxPuntos)
                throw new ArgumentException("La malla tiene " + (long)(nx * ny) + " nodos (" + (long)nx + " × " + (long)ny + "), más de " + MaxPuntos + ": sube 'paso' o divide la zona.");
            m.Nx = (int)nx; m.Ny = (int)ny;
            return m;
        }

        /// <summary>
        /// Progresivas de 'desde' a 'hasta' (por defecto, el eje entero) cada 'paso', con la última siempre incluida. Error
        /// si el rango queda fuera del eje, paso ≤ 0 o salen más de 'maximo'.
        /// </summary>
        public static List<double> Progresivas(double inicioEje, double finEje, double paso, double? desde, double? hasta, int maximo)
        {
            if (!(paso > 0) || double.IsInfinity(paso)) throw new ArgumentException("'paso' debe ser mayor que 0.");
            double a = desde ?? inicioEje, b = hasta ?? finEje;
            const double tol = 1e-6;
            // 1.26.0 (auditoría, C3): listar_pis da las progresivas redondeadas a 4 decimales; un 'desde'/'hasta' que se
            // sale del eje menos de 1 mm es ese redondeo y se recorta al extremo (antes era error en la mitad de los ejes)
            const double redondeo = 1e-3;
            if (a < inicioEje && a >= inicioEje - redondeo) a = inicioEje;
            if (b > finEje && b <= finEje + redondeo) b = finEje;
            if (a < inicioEje - tol || b > finEje + tol)
                throw new ArgumentException("El rango " + a + "-" + b + " queda fuera del eje (" + Math.Round(inicioEje, 4) + "-" + Math.Round(finEje, 4) + ").");
            a = Math.Max(a, inicioEje); b = Math.Min(b, finEje);
            if (b <= a) throw new ArgumentException("'hasta' debe ser mayor que 'desde'.");
            double n = Math.Floor((b - a) / paso + 1e-9);
            if (n + 2 > maximo) throw new ArgumentException("Salen " + (long)(n + 2) + " progresivas, más de " + maximo + ": sube 'paso' o acorta el rango.");
            var r = new List<double>();
            for (int i = 0; i <= n; i++) r.Add(Math.Min(a + i * paso, b));   // nunca más allá del final (M1)
            if (b - r[r.Count - 1] > tol) r.Add(b);
            else r[r.Count - 1] = b;   // la última, el final exacto
            return r;
        }

        /// <summary>'desplazamientos': lista de números (m; negativo a la izquierda). Sin ella, [0].</summary>
        public static List<double> LeerDesplazamientos(JsonElement v)
        {
            if (v.ValueKind == JsonValueKind.Undefined || v.ValueKind == JsonValueKind.Null) return new List<double> { 0 };
            var r = new List<double>();
            if (v.ValueKind == JsonValueKind.Number || v.ValueKind == JsonValueKind.String) r.Add(Finito(Numero(v, "'desplazamientos'"), "'desplazamientos'"));
            else if (v.ValueKind == JsonValueKind.Array)
                foreach (var d in v.EnumerateArray()) r.Add(Finito(Numero(d, "Cada desplazamiento"), "Cada desplazamiento"));
            else throw new ArgumentException("'desplazamientos' debe ser una lista de números, por ejemplo [-10, 0, 10].");
            if (r.Count == 0) return new List<double> { 0 };
            if (r.Count > MaxDesplazamientos) throw new ArgumentException("Como mucho " + MaxDesplazamientos + " desplazamientos.");
            return r;
        }

        /// <summary>True si (x, y) cae en la extensión de la superficie (con un margen): fuera, ni se pregunta a Civil 3D.</summary>
        public static bool EnExtension(double x, double y, double minX, double minY, double maxX, double maxY, double margen = 1e-6)
            => x >= minX - margen && x <= maxX + margen && y >= minY - margen && y <= maxY + margen;
    }
}
