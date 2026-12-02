using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace ArbaMcp.Nucleo
{
    /// <summary>
    /// Un polígono de contorno ya validado: sus vértices distintos en orden (sin repetir el primero al final) y su área.
    /// </summary>
    public sealed class PoligonoContorno
    {
        /// <summary>Vértices en orden, sin el de cierre y sin dos seguidos iguales.</summary>
        public List<Punto2> Puntos = new List<Punto2>();
        /// <summary>Área en m² (valor absoluto, fórmula del área de Gauss).</summary>
        public double Area;
        /// <summary>Vértices quitados por repetir el anterior o por cerrar el polígono (el último igual al primero).</summary>
        public int Quitados;

        /// <summary>Los vértices cerrados: el primero repetido al final (lo que se pasa a AddBoundaries).</summary>
        public List<Punto2> Cerrado()
        {
            var l = new List<Punto2>(Puntos);
            if (l.Count > 0) l.Add(l[0]);
            return l;
        }
    }

    /// <summary>
    /// 1.26.0 (B-5.2): 'vertices' de la acción contorno de 'superficie' ([[x, y], ...]), para pasar el contorno a
    /// SurfaceDefinitionBoundaries.AddBoundaries(Point2dCollection, ...) sin dibujar la polilínea. Al menos 3 puntos
    /// distintos y finitos y área no nula. Excluyente con 'poligono' (lo comprueba el plugin).
    /// </summary>
    public static class ContornoVertices
    {
        /// <summary>Dos vértices a menos de esto (m) son el mismo punto.</summary>
        public const double Coincidencia = 1e-6;

        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>
        /// Lee 'vertices': un arreglo JSON (o su texto) de [x, y] (o [x, y, z]: la z se ignora) o {"x": .., "y": ..}, con
        /// números o textos numéricos. Lanza ArgumentException con el vértice que falla.
        /// </summary>
        public static PoligonoContorno Leer(JsonElement v)
        {
            if (v.ValueKind == JsonValueKind.String)
            {
                try { using (var d = JsonDocument.Parse(v.GetString())) v = d.RootElement.Clone(); }
                catch (JsonException ex) { throw new ArgumentException("'vertices' debe ser JSON válido: " + ex.Message); }
            }
            if (v.ValueKind != JsonValueKind.Array)
                throw new ArgumentException("'vertices' debe ser una lista [[x, y], [x, y], [x, y], ...] con los vértices del contorno en orden (al menos 3).");
            var l = new List<Punto2>();
            int i = 0;
            foreach (var e in v.EnumerateArray())
            {
                i++;
                double? x = null, y = null;
                if (e.ValueKind == JsonValueKind.Array && (e.GetArrayLength() == 2 || e.GetArrayLength() == 3)) { x = Numero(e[0]); y = Numero(e[1]); }
                else if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty("x", out var jx) && e.TryGetProperty("y", out var jy)) { x = Numero(jx); y = Numero(jy); }
                if (!x.HasValue || !y.HasValue)
                    throw new ArgumentException("El vértice " + i + " de 'vertices' no es [x, y] ni {\"x\": .., \"y\": ..} con números finitos: " + e.GetRawText());
                l.Add(new Punto2(x.Value, y.Value));
            }
            return Validar(l);
        }

        private static double? Numero(JsonElement e)
        {
            double d;
            if (e.ValueKind == JsonValueKind.Number) d = e.GetDouble();
            else if (e.ValueKind == JsonValueKind.String && double.TryParse(e.GetString().Trim().Replace(',', '.'), NumberStyles.Float, Inv, out double s)) d = s;
            else return null;
            return double.IsNaN(d) || double.IsInfinity(d) ? (double?)null : d;
        }

        /// <summary>
        /// Valida los vértices: quita los seguidos iguales y el de cierre (último igual al primero), exige al menos 3
        /// distintos y un área no nula (no todos alineados). El área se calcula respecto al primer vértice para no perder
        /// precisión con coordenadas UTM grandes.
        /// </summary>
        public static PoligonoContorno Validar(IList<Punto2> vertices)
        {
            var entrada = vertices ?? new List<Punto2>();
            for (int k = 0; k < entrada.Count; k++)
                if (double.IsNaN(entrada[k].X) || double.IsInfinity(entrada[k].X) || double.IsNaN(entrada[k].Y) || double.IsInfinity(entrada[k].Y))
                    throw new ArgumentException("El vértice " + (k + 1) + " de 'vertices' no es un número finito.");
            var p = new PoligonoContorno();
            foreach (var v in entrada)
            {
                if (p.Puntos.Count > 0 && p.Puntos[p.Puntos.Count - 1].DistanciaA(v) < Coincidencia) { p.Quitados++; continue; }
                p.Puntos.Add(v);
            }
            while (p.Puntos.Count > 1 && p.Puntos[p.Puntos.Count - 1].DistanciaA(p.Puntos[0]) < Coincidencia) { p.Puntos.RemoveAt(p.Puntos.Count - 1); p.Quitados++; }
            int distintos = Distintos(p.Puntos);
            if (distintos < 3)
                throw new ArgumentException("'vertices' necesita al menos 3 puntos distintos para cerrar un contorno (tiene " + distintos + (entrada.Count != distintos ? " de " + entrada.Count + " vértices" : "") + ").");
            p.Area = Area(p.Puntos);
            double ancho = p.Puntos.Max(q => q.X) - p.Puntos.Min(q => q.X), alto = p.Puntos.Max(q => q.Y) - p.Puntos.Min(q => q.Y);
            if (p.Area <= 1e-9 * Math.Max(1.0, ancho * ancho + alto * alto))
                throw new ArgumentException("Los vértices de 'vertices' están alineados: el contorno tendría área nula. Revisa el orden y las coordenadas.");
            return p;
        }

        private static int Distintos(List<Punto2> l)
        {
            var unicos = new List<Punto2>();
            foreach (var q in l) if (!unicos.Any(u => u.DistanciaA(q) < Coincidencia)) unicos.Add(q);
            return unicos.Count;
        }

        /// <summary>Área (valor absoluto) del polígono, con la fórmula de Gauss sobre coordenadas relativas al primer vértice.</summary>
        public static double Area(IList<Punto2> l)
        {
            if (l == null || l.Count < 3) return 0;
            double x0 = l[0].X, y0 = l[0].Y, s = 0;
            for (int k = 0; k < l.Count; k++)
            {
                var a = l[k]; var b = l[(k + 1) % l.Count];
                s += (a.X - x0) * (b.Y - y0) - (b.X - x0) * (a.Y - y0);
            }
            return Math.Abs(s) / 2.0;
        }
    }
}
