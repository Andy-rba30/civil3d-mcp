using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace ArbaMcp.Nucleo
{
    /// <summary>Un elemento de la geometría de un alineamiento de LandXML (CoordGeom): recta, curva circular o espiral.</summary>
    public sealed class ElementoLandXml
    {
        /// <summary>"Line", "Curve" o "Spiral".</summary>
        public string Tipo;
        public Punto2 Inicio, Fin;
        /// <summary>Curva: centro, radio y sentido («cw» o «ccw»).</summary>
        public Punto2? Centro;
        public double? Radio;
        public string Giro;
        public double Longitud;
    }

    public sealed class PerfilLandXml
    {
        public string Nombre;
        public List<PviEditable> Pvis = new List<PviEditable>();
    }

    public sealed class AlineamientoLandXml
    {
        public string Nombre, Descripcion;
        public double ProgresivaInicial, Longitud;
        public List<ElementoLandXml> Elementos = new List<ElementoLandXml>();
        public List<PerfilLandXml> Perfiles = new List<PerfilLandXml>();
        public List<string> Avisos = new List<string>();
        public double MinX = double.MaxValue, MinY = double.MaxValue, MaxX = double.MinValue, MaxY = double.MinValue;

        public Dictionary<string, object> ComoDiccionario() => new Dictionary<string, object>
        {
            ["nombre"] = Nombre,
            ["descripcion"] = Descripcion,
            ["progresiva_inicial"] = Argumentos.Redondear(ProgresivaInicial),
            ["longitud"] = Argumentos.Redondear(Longitud),
            ["elementos"] = Elementos.GroupBy(e => e.Tipo).ToDictionary(g => g.Key, g => (object)g.Count()),
            ["extension"] = Elementos.Count == 0 ? null : new[] { Argumentos.Redondear(MinX), Argumentos.Redondear(MinY), Argumentos.Redondear(MaxX), Argumentos.Redondear(MaxY) },
            ["perfiles"] = Perfiles.Select(p => new Dictionary<string, object> { ["nombre"] = p.Nombre, ["pvis"] = p.Pvis.Count }).ToList(),
            ["avisos"] = Avisos.Count == 0 ? null : Avisos
        };
    }

    public sealed class ArchivoLandXml
    {
        public List<AlineamientoLandXml> Alineamientos = new List<AlineamientoLandXml>();
        public List<Dictionary<string, object>> Superficies = new List<Dictionary<string, object>>();
    }

    /// <summary>
    /// 1.25.0 (bloque E, P§7): lectura de un archivo LandXML 1.x para landxml (importar): alineamientos (CoordGeom con
    /// Line y Curve; las espirales se avisan), sus perfiles (ProfAlign con PVI, ParaCurve y CircCurve) y la lista de
    /// superficies (solo nombre y número de puntos y caras: no se importan). LandXML da las coordenadas como «norte este»:
    /// aquí ya salen como (x = este, y = norte). Sin Civil 3D; el plugin crea cada eje con Alignment.Create +
    /// AddFixedLine/AddFixedCurve y relee su longitud.
    /// </summary>
    public static class LandXml
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        public const double Tolerancia = 0.01;

        private static IEnumerable<XElement> Hijos(XElement e, string nombre) => e.Elements().Where(x => x.Name.LocalName == nombre);
        private static IEnumerable<XElement> Todos(XContainer e, string nombre) => e.Descendants().Where(x => x.Name.LocalName == nombre);

        /// <summary>«norte este [cota]» → (este, norte).</summary>
        public static Punto2 Punto(string texto, string donde)
        {
            var p = (texto ?? "").Split(new[] { ' ', '\t', '\r', '\n', ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length < 2 || !double.TryParse(p[0], NumberStyles.Float, Inv, out double n) || !double.TryParse(p[1], NumberStyles.Float, Inv, out double e))
                throw new ArgumentException("Punto no válido en " + donde + ": '" + texto + "' (LandXML da «norte este»).");
            return new Punto2(e, n);
        }

        private static double Atributo(XElement e, string n, double def = double.NaN)
        {
            var a = e.Attribute(n);
            return a != null && double.TryParse(a.Value, NumberStyles.Float, Inv, out double v) ? v : def;
        }

        public static ArchivoLandXml Leer(string xml)
        {
            XDocument doc;
            try { doc = XDocument.Parse(xml); }
            catch (XmlException ex) { throw new ArgumentException("El archivo no es un LandXML válido: " + ex.Message); }
            if (doc.Root == null || doc.Root.Name.LocalName != "LandXML") throw new ArgumentException("El archivo no es LandXML (la raíz es '" + doc.Root?.Name.LocalName + "').");
            var r = new ArchivoLandXml();
            foreach (var a in Todos(doc, "Alignment"))
            {
                var al = new AlineamientoLandXml
                {
                    Nombre = (string)a.Attribute("name") ?? "Alineamiento " + (r.Alineamientos.Count + 1),
                    Descripcion = (string)a.Attribute("desc"),
                    ProgresivaInicial = Atributo(a, "staStart", 0),
                    Longitud = Atributo(a, "length")
                };
                var geom = Hijos(a, "CoordGeom").FirstOrDefault();
                if (geom != null)
                    foreach (var g in geom.Elements())
                    {
                        string donde = "'" + al.Nombre + "', " + g.Name.LocalName + " " + (al.Elementos.Count + 1);
                        var ini = Hijos(g, "Start").FirstOrDefault(); var fin = Hijos(g, "End").FirstOrDefault();
                        if (ini == null || fin == null) { al.Avisos.Add(donde + ": sin Start/End, se salta."); continue; }
                        var el = new ElementoLandXml { Tipo = g.Name.LocalName, Inicio = Punto(ini.Value, donde), Fin = Punto(fin.Value, donde) };
                        if (el.Tipo == "Curve")
                        {
                            var c = Hijos(g, "Center").FirstOrDefault();
                            if (c == null) { al.Avisos.Add(donde + ": curva sin Center, se salta."); continue; }
                            el.Centro = Punto(c.Value, donde);
                            el.Radio = Atributo(g, "radius", el.Centro.Value.DistanciaA(el.Inicio));
                            el.Giro = ((string)g.Attribute("rot") ?? "ccw").Trim().ToLowerInvariant();
                            el.Longitud = Atributo(g, "length", LongitudArco(el));
                        }
                        else if (el.Tipo == "Line") el.Longitud = Atributo(g, "length", el.Inicio.DistanciaA(el.Fin));
                        else
                        {
                            el.Longitud = Atributo(g, "length", el.Inicio.DistanciaA(el.Fin));
                            al.Avisos.Add(donde + ": las espirales (" + el.Tipo + ") no se importan todavía; el eje no se crea. Impórtalo con LANDXMLIN.");
                        }
                        foreach (var p in new[] { el.Inicio, el.Fin }) { al.MinX = Math.Min(al.MinX, p.X); al.MinY = Math.Min(al.MinY, p.Y); al.MaxX = Math.Max(al.MaxX, p.X); al.MaxY = Math.Max(al.MaxY, p.Y); }
                        al.Elementos.Add(el);
                    }
                if (double.IsNaN(al.Longitud)) al.Longitud = al.Elementos.Sum(e => e.Longitud);
                foreach (var pr in Todos(a, "ProfAlign"))
                {
                    var perfil = new PerfilLandXml { Nombre = (string)pr.Attribute("name") ?? "Rasante" };
                    foreach (var p in pr.Elements())
                    {
                        string n = p.Name.LocalName;
                        if (n != "PVI" && n != "ParaCurve" && n != "CircCurve" && n != "UnsymParaCurve") continue;
                        var v = (p.Value ?? "").Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                        if (v.Length < 2 || !double.TryParse(v[0], NumberStyles.Float, Inv, out double sta) || !double.TryParse(v[1], NumberStyles.Float, Inv, out double z))
                        { al.Avisos.Add("Perfil '" + perfil.Nombre + "': PVI no válido '" + p.Value + "', se salta."); continue; }
                        double lc = n == "PVI" ? 0 : Atributo(p, "length", 0);
                        if (n == "UnsymParaCurve") { lc = Atributo(p, "lengthIn", 0) + Atributo(p, "lengthOut", 0); al.Avisos.Add("Perfil '" + perfil.Nombre + "': curva asimétrica en " + sta + " importada como simétrica de " + lc + " m."); }
                        perfil.Pvis.Add(new PviEditable { Progresiva = sta, Cota = z, LongitudCurva = lc });
                    }
                    if (perfil.Pvis.Count >= 2) al.Perfiles.Add(perfil);
                    else al.Avisos.Add("Perfil '" + perfil.Nombre + "': menos de 2 PVI, no se importa.");
                }
                r.Alineamientos.Add(al);
            }
            foreach (var s in Todos(doc, "Surface"))
                r.Superficies.Add(new Dictionary<string, object>
                {
                    ["nombre"] = (string)s.Attribute("name"),
                    ["puntos"] = Todos(s, "P").Count(),
                    ["caras"] = Todos(s, "F").Count()
                });
            return r;
        }

        /// <summary>Longitud de una curva desde su centro, inicio, fin y sentido.</summary>
        public static double LongitudArco(ElementoLandXml c) => c.Radio.Value * Math.Abs(Barrido(c));

        /// <summary>Ángulo barrido (rad, con signo: + antihorario) de inicio a fin.</summary>
        private static double Barrido(ElementoLandXml c)
        {
            double a0 = Math.Atan2(c.Inicio.Y - c.Centro.Value.Y, c.Inicio.X - c.Centro.Value.X);
            double a1 = Math.Atan2(c.Fin.Y - c.Centro.Value.Y, c.Fin.X - c.Centro.Value.X);
            double d = a1 - a0;
            if (c.Giro == "cw") { while (d > 0) d -= 2 * Math.PI; }
            else { while (d < 0) d += 2 * Math.PI; }
            return d;
        }

        /// <summary>Punto medio del arco (para AddFixedCurve por tres puntos).</summary>
        public static Punto2 PuntoMedio(ElementoLandXml c)
        {
            double a0 = Math.Atan2(c.Inicio.Y - c.Centro.Value.Y, c.Inicio.X - c.Centro.Value.X) + Barrido(c) / 2;
            double r = c.Centro.Value.DistanciaA(c.Inicio);
            return new Punto2(c.Centro.Value.X + r * Math.Cos(a0), c.Centro.Value.Y + r * Math.Sin(a0));
        }

        /// <summary>Filtro de nombres: vacío = todos; con * o ?, comodines; si no, contiene (sin mayúsculas).</summary>
        public static bool PasaFiltro(string nombre, string filtro)
        {
            if (string.IsNullOrWhiteSpace(filtro)) return true;
            string f = filtro.Trim();
            if (f.Contains('*') || f.Contains('?'))
                return Regex.IsMatch(nombre ?? "", "^" + Regex.Escape(f).Replace("\\*", ".*").Replace("\\?", ".") + "$", RegexOptions.IgnoreCase);
            return (nombre ?? "").IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>El nombre que se usa si ya existe: renombrar → «nombre (LandXML)», «nombre (LandXML 2)»...; omitir → null; error → excepción.</summary>
        public static string NombreLibre(string nombre, ICollection<string> existentes, string siExiste)
        {
            if (!existentes.Contains(nombre, StringComparer.OrdinalIgnoreCase)) return nombre;
            switch ((siExiste ?? "error").Trim().ToLowerInvariant())
            {
                case "omitir": return null;
                case "renombrar":
                    for (int k = 1; ; k++)
                    {
                        string c = nombre + (k == 1 ? " (LandXML)" : " (LandXML " + k + ")");
                        if (!existentes.Contains(c, StringComparer.OrdinalIgnoreCase)) return c;
                    }
                case "error": throw new ArgumentException("Ya existe el alineamiento '" + nombre + "'. Pasa si_existe = 'renombrar' u 'omitir', o filtra los nombres con 'filtro'.");
                default: throw new ArgumentException("'si_existe' debe ser 'renombrar', 'omitir' o 'error'.");
            }
        }

        /// <summary>
        /// Nombres posibles del AlignmentType de la API .NET para 'tipo_alineamiento', en orden de preferencia. En Civil 3D
        /// 2027 el enumerado tiene Centerline, Offset, CurbReturn, Utility y Rail (AeccDbMgd.dll, InspectC3D, 30/11/2026):
        /// el «Misceláneo» de la interfaz es Utility; «Miscellaneous» no existe (validación de la 1.25.0: «Requested value
        /// 'Miscellaneous' was not found»). Se deja como alternativa por si otra versión lo tiene.
        /// </summary>
        public static string[] TiposAlineamientoPosibles(string tipo)
        {
            switch ((tipo ?? "miscelaneo").Trim().ToLowerInvariant())
            {
                case "": case "miscelaneo": case "misceláneo": case "utility": case "miscellaneous": return new[] { "Utility", "Miscellaneous" };
                case "eje": case "centerline": return new[] { "Centerline" };
                case "desplazado": case "offset": return new[] { "Offset" };
                case "acuerdo": case "curbreturn": return new[] { "CurbReturn" };
                default: throw new ArgumentException("'tipo_alineamiento' debe ser miscelaneo, eje, desplazado o acuerdo (recibido: '" + tipo + "').");
            }
        }

        /// <summary>miscelaneo → Utility, eje → Centerline, desplazado → Offset, acuerdo → CurbReturn (el primero de TiposAlineamientoPosibles).</summary>
        public static string TipoAlineamiento(string tipo) => TiposAlineamientoPosibles(tipo)[0];

        /// <summary>
        /// El primero de 'posibles' que existe entre los nombres del enumerado real (sin distinguir mayúsculas), con la
        /// grafía del enumerado; null si no existe ninguno.
        /// </summary>
        public static string ElegirNombreEnum(IEnumerable<string> nombresDelEnum, IEnumerable<string> posibles)
        {
            var nombres = (nombresDelEnum ?? Enumerable.Empty<string>()).ToList();
            foreach (var p in posibles ?? Enumerable.Empty<string>())
            {
                string real = nombres.FirstOrDefault(n => string.Equals(n, p, StringComparison.OrdinalIgnoreCase));
                if (real != null) return real;
            }
            return null;
        }
    }
}
