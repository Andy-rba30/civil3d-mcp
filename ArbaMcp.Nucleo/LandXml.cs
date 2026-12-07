using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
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
        /// <summary>Curva: centro, radio y sentido («cw» o «ccw»). Espiral: sentido.</summary>
        public Punto2? Centro;
        public double? Radio;
        public string Giro;
        public double Longitud;
        /// <summary>1.30.0: espiral: radios de inicio y fin (null = infinito, «INF»: el extremo que toca una recta).</summary>
        public double? RadioInicio, RadioFin;
        /// <summary>1.30.0: el PI del elemento (de la espiral o del arco), si el archivo lo trae.</summary>
        public Punto2? Pi;
        /// <summary>1.30.0: espiral: spiType («clothoid»...).</summary>
        public string TipoEspiral;
    }

    /// <summary>1.30.0: un PVI de un ProfAlign tal como va en el archivo: PVI, ParaCurve, CircCurve o UnsymParaCurve.</summary>
    public sealed class PviLandXml
    {
        public const string Pvi = "PVI", Parabola = "ParaCurve", Circular = "CircCurve", Asimetrica = "UnsymParaCurve";
        public string Tipo = Pvi;
        public double Progresiva, Cota;
        /// <summary>Longitud de la curva (0 en un PVI sin curva; en la asimétrica, la suma de las dos).</summary>
        public double Longitud;
        public double? Radio, LongitudEntrada, LongitudSalida;
    }

    public sealed class PerfilLandXml
    {
        public string Nombre;
        public List<PviEditable> Pvis = new List<PviEditable>();
        /// <summary>1.30.0: los mismos PVI con el tipo de su curva (para exportar e importar sin perder la circular o la asimétrica).</summary>
        public List<PviLandXml> Elementos = new List<PviLandXml>();
    }

    /// <summary>
    /// 1.30.0 (B-3.2): un eje de LandXML pasado a PI, como lo crea crear_alineamiento_desde_polilinea: los vértices (inicio,
    /// PI y fin), el radio de cada PI (0 = sin curva) y sus espirales. Motivo != null si no se puede pasar.
    /// </summary>
    public sealed class EjeEnPis
    {
        public List<Punto2> Vertices = new List<Punto2>();
        public List<double> Radios = new List<double>();
        public List<EspiralesPedidas> Espirales = new List<EspiralesPedidas>();
        public string Motivo;

        public List<Dictionary<string, object>> PisComoDiccionarios() => Enumerable.Range(1, Math.Max(0, Vertices.Count - 2)).Select(k => new Dictionary<string, object>
        {
            ["numero"] = k,
            ["x"] = Argumentos.Redondear(Vertices[k].X),
            ["y"] = Argumentos.Redondear(Vertices[k].Y),
            ["radio"] = Argumentos.Redondear(Radios[k - 1]),
            ["espiral_entrada"] = Argumentos.Redondear(Espirales[k - 1].Entrada),
            ["espiral_salida"] = Argumentos.Redondear(Espirales[k - 1].Salida)
        }).ToList();
    }

    public sealed class AlineamientoLandXml
    {
        public string Nombre, Descripcion;
        public double ProgresivaInicial, Longitud;
        public List<ElementoLandXml> Elementos = new List<ElementoLandXml>();
        public List<PerfilLandXml> Perfiles = new List<PerfilLandXml>();
        public List<string> Avisos = new List<string>();
        public double MinX = double.MaxValue, MinY = double.MaxValue, MaxX = double.MinValue, MaxY = double.MinValue;
        /// <summary>1.30.0: el eje pasado a PI (solo si tiene espirales; null si no las tiene).</summary>
        public EjeEnPis EnPis;
        public bool TieneEspirales => Elementos.Any(e => e.Tipo == "Spiral");

        public Dictionary<string, object> ComoDiccionario()
        {
            var d = new Dictionary<string, object>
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
            if (EnPis != null && EnPis.Motivo == null) d["pis"] = EnPis.PisComoDiccionarios();
            return d;
        }
    }

    public sealed class ArchivoLandXml
    {
        public List<AlineamientoLandXml> Alineamientos = new List<AlineamientoLandXml>();
        public List<Dictionary<string, object>> Superficies = new List<Dictionary<string, object>>();
    }

    /// <summary>
    /// 1.25.0 (bloque E, P§7): lectura de un archivo LandXML 1.x para landxml (importar): alineamientos (CoordGeom con
    /// Line y Curve), sus perfiles (ProfAlign con PVI, ParaCurve y CircCurve) y la lista de superficies (solo nombre y
    /// número de puntos y caras: no se importan). LandXML da las coordenadas como «norte este»: aquí ya salen como
    /// (x = este, y = norte). Sin Civil 3D; el plugin crea cada eje con Alignment.Create + AddFixedLine/AddFixedCurve y
    /// relee su longitud.
    /// 1.30.0 (B-3.2 y B-3.3): lee las espirales (Spiral) y pasa a PI + radio + espirales los ejes que las tienen
    /// (EnPis, ConvertirAPis: recta–espiral–curva–espiral–recta y recta–curva–recta), que el plugin crea como
    /// crear_alineamiento_desde_polilinea; y escribe LandXML 1.2 (Escribir) para exportar sin el cuadro de LANDXMLOUT.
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
                            var cpi = Hijos(g, "PI").FirstOrDefault();
                            if (cpi != null) el.Pi = Punto(cpi.Value, donde);
                        }
                        else if (el.Tipo == "Line") el.Longitud = Atributo(g, "length", el.Inicio.DistanciaA(el.Fin));
                        else if (el.Tipo == "Spiral")
                        {
                            // 1.30.0 (B-3.2): la espiral con sus radios (INF = recta), sentido, tipo y su PI si viene
                            el.Longitud = Atributo(g, "length", el.Inicio.DistanciaA(el.Fin));
                            el.RadioInicio = RadioEspiral(g, "radiusStart");
                            el.RadioFin = RadioEspiral(g, "radiusEnd");
                            el.Giro = ((string)g.Attribute("rot") ?? "").Trim().ToLowerInvariant();
                            el.TipoEspiral = ((string)g.Attribute("spiType") ?? "").Trim();
                            var spi = Hijos(g, "PI").FirstOrDefault();
                            if (spi != null) el.Pi = Punto(spi.Value, donde);
                        }
                        else
                        {
                            el.Longitud = Atributo(g, "length", el.Inicio.DistanciaA(el.Fin));
                            al.Avisos.Add(donde + ": los elementos " + el.Tipo + " no se importan (solo Line, Curve y Spiral); el eje no se crea. Impórtalo con LANDXMLIN.");
                        }
                        foreach (var p in new[] { el.Inicio, el.Fin }) { al.MinX = Math.Min(al.MinX, p.X); al.MinY = Math.Min(al.MinY, p.Y); al.MaxX = Math.Max(al.MaxX, p.X); al.MaxY = Math.Max(al.MaxY, p.Y); }
                        al.Elementos.Add(el);
                    }
                if (double.IsNaN(al.Longitud)) al.Longitud = al.Elementos.Sum(e => e.Longitud);
                if (al.TieneEspirales)
                {
                    al.EnPis = ConvertirAPis(al.Elementos);
                    if (al.EnPis.Motivo != null)
                        al.Avisos.Add("'" + al.Nombre + "' no se importa: " + al.EnPis.Motivo + ". Las espirales se importan en la secuencia recta–espiral–curva–espiral–recta (o recta–curva–recta), con una recta entre dos curvas; las curvas compuestas o inversas sin recta entre ellas no.");
                }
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
                        var elemento = new PviLandXml { Tipo = n, Progresiva = sta, Cota = z };
                        if (n == "UnsymParaCurve")
                        {
                            elemento.LongitudEntrada = Atributo(p, "lengthIn", 0); elemento.LongitudSalida = Atributo(p, "lengthOut", 0);
                            lc = elemento.LongitudEntrada.Value + elemento.LongitudSalida.Value;
                            al.Avisos.Add("Perfil '" + perfil.Nombre + "': curva asimétrica en " + sta + " importada como simétrica de " + lc + " m.");
                        }
                        if (n == "CircCurve") { double radioCurva = Atributo(p, "radius"); if (!double.IsNaN(radioCurva)) elemento.Radio = radioCurva; }
                        elemento.Longitud = lc;
                        perfil.Elementos.Add(elemento);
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

        /// <summary>Radio de un extremo de espiral: «INF», «Infinity», sin atributo, 0 o muy grande = null (recta).</summary>
        private static double? RadioEspiral(XElement e, string n)
        {
            string t = ((string)e.Attribute(n) ?? "").Trim();
            if (t.Length == 0 || t.StartsWith("inf", StringComparison.OrdinalIgnoreCase)) return null;
            if (!double.TryParse(t, NumberStyles.Float, Inv, out double v)) return null;
            return TablaPi.EsRecta(v) ? (double?)null : v;
        }

        // ------------------------------------------------------------------ 1.30.0 (B-3.2): de elementos a PI
        /// <summary>Tolerancia al comprobar que el archivo es coherente con la clotoide calculada (tangentes y radios), en m.</summary>
        public const double ToleranciaGeometria = 0.01;

        /// <summary>
        /// Pasa los elementos de un eje a PI + radio + espirales: cada grupo de elementos entre dos rectas es la curva de un
        /// PI (vacío: PI sin curva; Curve; Spiral + Curve + Spiral; Spiral + Curve; Curve + Spiral), y el PI es el corte de
        /// las dos rectas. Comprueba que las espirales son clotoides que van de la recta (radio infinito) al radio de la
        /// curva y que las tangentes T1 y T2 calculadas (Clotoide.Curva) son las del archivo (±ToleranciaGeometria).
        /// Motivo != null si el eje empieza o acaba en curva, tiene curvas compuestas o inversas sin recta entre ellas,
        /// espirales sueltas o de otro tipo, o rectas paralelas a los dos lados de una curva.
        /// </summary>
        public static EjeEnPis ConvertirAPis(IList<ElementoLandXml> elementos)
        {
            var r = new EjeEnPis();
            var l = (elementos ?? new List<ElementoLandXml>()).ToList();
            string Secuencia(IEnumerable<ElementoLandXml> g) => string.Join("–", g.Select(e => e.Tipo));
            EjeEnPis Falla(string motivo) { r.Motivo = motivo; return r; }
            if (l.Count == 0) return Falla("no tiene geometría");
            var raro = l.FirstOrDefault(e => e.Tipo != "Line" && e.Tipo != "Curve" && e.Tipo != "Spiral");
            if (raro != null) return Falla("tiene elementos " + raro.Tipo + " (solo Line, Curve y Spiral)");
            if (l[0].Tipo != "Line") return Falla("empieza con " + l[0].Tipo + " (hace falta una recta al principio para situar el primer PI)");
            if (l[l.Count - 1].Tipo != "Line") return Falla("acaba con " + l[l.Count - 1].Tipo + " (hace falta una recta al final para situar el último PI)");
            r.Vertices.Add(l[0].Inicio);
            int i = 0;
            while (i < l.Count - 1)
            {
                var antes = l[i];
                int j = i + 1;
                while (l[j].Tipo != "Line") j++;
                var despues = l[j];
                var grupo = l.Skip(i + 1).Take(j - i - 1).ToList();
                int numero = r.Vertices.Count;   // número del PI (1 = el primero)
                string dondePi = "en el PI " + numero + " (" + (grupo.Count == 0 ? "dos rectas seguidas" : Secuencia(grupo)) + ")";
                Punto2? corte = Clotoide.Corte(antes.Inicio, antes.Fin, despues.Inicio, despues.Fin);
                if (grupo.Count == 0)
                {
                    // PI sin curva: el punto común de las dos rectas (alineadas: el final de la primera)
                    r.Vertices.Add(corte ?? antes.Fin);
                    r.Radios.Add(0); r.Espirales.Add(new EspiralesPedidas());
                    i = j; continue;
                }
                var curvas = grupo.Where(e => e.Tipo == "Curve").ToList();
                if (curvas.Count != 1)
                    return Falla(dondePi + ": " + (curvas.Count == 0 ? "espirales sin arco circular entre ellas" : "curvas compuestas o inversas sin recta entre ellas"));
                int posArco = grupo.IndexOf(curvas[0]);
                var entrada = posArco == 1 ? grupo[0] : null;
                var salida = posArco == grupo.Count - 2 ? grupo[grupo.Count - 1] : null;
                if (grupo.Count > 3 || posArco > 1 || grupo.Count - 1 - posArco > 1 || (grupo.Count == 2 && entrada == null && salida == null))
                    return Falla(dondePi + ": secuencia no soportada");
                if (!corte.HasValue) return Falla(dondePi + ": las rectas de antes y de después son paralelas y no definen el PI");
                double radio = curvas[0].Radio ?? 0;
                if (!(radio > 0)) return Falla(dondePi + ": la curva no tiene radio");
                string mal = MotivoEspiral(entrada, true, radio) ?? MotivoEspiral(salida, false, radio);
                if (mal != null) return Falla(dondePi + ": " + mal);
                double l1 = entrada?.Longitud ?? 0, l2 = salida?.Longitud ?? 0;
                // Coherencia con la clotoide: las tangentes calculadas son las del archivo
                var pi = corte.Value;
                double delta = Alineamiento.Deflexion(antes.Inicio, pi, despues.Fin, out int giro);
                CurvaConEspirales c;
                try { c = Clotoide.Curva(delta, radio, l1, l2); }
                catch (ArgumentException ex) { return Falla(dondePi + ": " + ex.Message); }
                double t1 = pi.DistanciaA(grupo[0].Inicio), t2 = pi.DistanciaA(grupo[grupo.Count - 1].Fin);
                if (Math.Abs(t1 - c.TangenteEntrada) > ToleranciaGeometria || Math.Abs(t2 - c.TangenteSalida) > ToleranciaGeometria)
                    return Falla(dondePi + ": las tangentes del archivo (" + Num(t1) + " y " + Num(t2) + " m) no son las de una clotoide con radio " + Num(radio) + " y espirales de " + Num(l1) + " y " + Num(l2) + " m (" + Num(c.TangenteEntrada) + " y " + Num(c.TangenteSalida) + " m)");
                r.Vertices.Add(pi);
                r.Radios.Add(radio);
                r.Espirales.Add(new EspiralesPedidas { Entrada = l1, Salida = l2 });
                i = j;
            }
            r.Vertices.Add(l[l.Count - 1].Fin);
            return r;
        }

        /// <summary>
        /// El plan con el que el plugin crea un eje de LandXML con espirales (el mismo cálculo que
        /// crear_alineamiento_desde_polilinea: Alineamiento.Planificar con sus PI, radios y espirales). Null con el motivo
        /// si no se puede: no se pudo pasar a PI, alguna curva no cabe con ese cálculo o la longitud calculada no es la del
        /// archivo (±Tolerancia): en esos casos el eje no se crea, para no dejar en el dibujo uno distinto del archivo.
        /// </summary>
        public static PlanAlineamiento PlanDesdePis(AlineamientoLandXml al, out string motivo)
        {
            motivo = null;
            if (al.EnPis == null) { motivo = "no tiene espirales (se importa con AddFixedLine/AddFixedCurve)"; return null; }
            if (al.EnPis.Motivo != null) { motivo = al.EnPis.Motivo; return null; }
            PlanAlineamiento plan;
            try { plan = Alineamiento.Planificar(al.EnPis.Vertices, 1.0, al.EnPis.Radios, al.ProgresivaInicial, al.EnPis.Espirales); }
            catch (ArgumentException ex) { motivo = ex.Message; return null; }
            var sinCurva = plan.Pis.Where(p => p.RadioPedido > 0 && !p.RadioAplicado.HasValue).ToList();
            if (sinCurva.Count > 0) { motivo = "con el cálculo del plugin no cabe" + (sinCurva.Count == 1 ? "" : "n") + " " + string.Join("; ", sinCurva.Select(p => p.Aviso)); return null; }
            if (!double.IsNaN(al.Longitud) && Math.Abs(plan.LongitudTotal - al.Longitud) > Tolerancia)
            {
                motivo = "la longitud calculada con los PI, radios y espirales (" + Num(plan.LongitudTotal) + ") no es la del archivo (" + Num(al.Longitud) + ", ±" + Num(Tolerancia) + ")";
                return null;
            }
            return plan;
        }

        /// <summary>Null si la espiral (o su ausencia) vale: clotoide, de entrada de recta a radio R, de salida de R a recta.</summary>
        private static string MotivoEspiral(ElementoLandXml e, bool entrada, double radio)
        {
            if (e == null) return null;
            if (e.Tipo != "Spiral") return "se esperaba una espiral y hay " + e.Tipo;
            if (!string.IsNullOrWhiteSpace(e.TipoEspiral) && !string.Equals(e.TipoEspiral, "clothoid", StringComparison.OrdinalIgnoreCase))
                return "la espiral es de tipo '" + e.TipoEspiral + "' y solo se importan clotoides (clothoid)";
            if (!(e.Longitud > 0)) return "la espiral no tiene longitud";
            double? recta = entrada ? e.RadioInicio : e.RadioFin, curva = entrada ? e.RadioFin : e.RadioInicio;
            string cual = entrada ? "de entrada" : "de salida";
            if (recta.HasValue) return "la espiral " + cual + " no empieza o acaba en una recta (radio " + Num(recta.Value) + " en vez de INF)";
            if (!curva.HasValue || Math.Abs(curva.Value - radio) > ToleranciaGeometria)
                return "el radio de la espiral " + cual + " en el lado de la curva (" + (curva.HasValue ? Num(curva.Value) : "INF") + ") no es el de la curva (" + Num(radio) + ")";
            return null;
        }

        // ------------------------------------------------------------------ 1.30.0 (B-3.3): escritura de LandXML 1.2
        public const string EspacioNombres = "http://www.landxml.org/schema/LandXML-1.2";

        /// <summary>Número para el archivo: hasta 8 decimales, punto decimal.</summary>
        public static string Numero(double v) => Math.Round(v, 8).ToString("0.########", Inv);

        /// <summary>«norte este», el orden de LandXML.</summary>
        private static string NorteEste(Punto2 p) => Numero(p.Y) + " " + Numero(p.X);

        /// <summary>
        /// LandXML 1.2 con los alineamientos (CoordGeom con Line, Curve y Spiral spiType="clothoid" y, por eje, un Profile
        /// con un ProfAlign por perfil de diseño: PVI, ParaCurve, CircCurve y UnsymParaCurve). 'unidades' es la de
        /// Civil 3D (DrawingUnits: con «Feet» o «Foot» se escribe Imperial en pies; si no, Metric en metros). Lo lee de
        /// vuelta LandXml.Leer (prueba de ida y vuelta).
        /// </summary>
        public static string Escribir(IList<AlineamientoLandXml> alineamientos, string unidades, DateTime fecha, string version, string proyecto = null)
        {
            XNamespace ns = EspacioNombres;
            bool pies = (unidades ?? "").IndexOf("feet", StringComparison.OrdinalIgnoreCase) >= 0 || (unidades ?? "").IndexOf("foot", StringComparison.OrdinalIgnoreCase) >= 0;
            var unidadesXml = pies
                ? new XElement(ns + "Imperial", new XAttribute("areaUnit", "squareFoot"), new XAttribute("linearUnit", "foot"), new XAttribute("volumeUnit", "cubicFeet"), new XAttribute("temperatureUnit", "fahrenheit"), new XAttribute("pressureUnit", "inchHG"), new XAttribute("angularUnit", "decimal degrees"), new XAttribute("directionUnit", "decimal degrees"))
                : new XElement(ns + "Metric", new XAttribute("areaUnit", "squareMeter"), new XAttribute("linearUnit", "meter"), new XAttribute("volumeUnit", "cubicMeter"), new XAttribute("temperatureUnit", "celsius"), new XAttribute("pressureUnit", "milliBars"), new XAttribute("angularUnit", "decimal degrees"), new XAttribute("directionUnit", "decimal degrees"));
            var raiz = new XElement(ns + "LandXML",
                new XAttribute("version", "1.2"),
                new XAttribute("date", fecha.ToString("yyyy-MM-dd", Inv)),
                new XAttribute("time", fecha.ToString("HH:mm:ss", Inv)),
                new XElement(ns + "Units", unidadesXml),
                new XElement(ns + "Project", new XAttribute("name", string.IsNullOrWhiteSpace(proyecto) ? "ArbaMcp" : proyecto)),
                new XElement(ns + "Application", new XAttribute("name", "ArbaMcp"), new XAttribute("desc", "landxml exportar (metodo api)"), new XAttribute("version", version ?? "")));
            var ejes = new XElement(ns + "Alignments", new XAttribute("name", string.IsNullOrWhiteSpace(proyecto) ? "ArbaMcp" : proyecto));
            foreach (var al in alineamientos ?? new List<AlineamientoLandXml>())
            {
                var x = new XElement(ns + "Alignment", new XAttribute("name", al.Nombre ?? ""), new XAttribute("length", Numero(al.Longitud)), new XAttribute("staStart", Numero(al.ProgresivaInicial)));
                if (!string.IsNullOrWhiteSpace(al.Descripcion)) x.Add(new XAttribute("desc", al.Descripcion));
                var geom = new XElement(ns + "CoordGeom");
                foreach (var e in al.Elementos) geom.Add(Elemento(ns, e));
                x.Add(geom);
                if (al.Perfiles.Count > 0)
                {
                    var perfil = new XElement(ns + "Profile", new XAttribute("name", al.Nombre ?? ""), new XAttribute("staStart", Numero(al.ProgresivaInicial)));
                    foreach (var pr in al.Perfiles)
                    {
                        var pa = new XElement(ns + "ProfAlign", new XAttribute("name", pr.Nombre ?? ""));
                        var lista = pr.Elementos.Count > 0 ? pr.Elementos
                            : pr.Pvis.Select(v => new PviLandXml { Tipo = v.LongitudCurva > 0 ? PviLandXml.Parabola : PviLandXml.Pvi, Progresiva = v.Progresiva, Cota = v.Cota, Longitud = v.LongitudCurva }).ToList();
                        foreach (var v in lista) pa.Add(Pvi(ns, v));
                        perfil.Add(pa);
                    }
                    x.Add(perfil);
                }
                ejes.Add(x);
            }
            raiz.Add(ejes);
            var doc = new XDocument(new XDeclaration("1.0", "UTF-8", null), raiz);
            var sb = new StringBuilder();
            using (var w = XmlWriter.Create(new StringWriterUtf8(sb), new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false) })) doc.Save(w);
            return sb.ToString();
        }

        private sealed class StringWriterUtf8 : System.IO.StringWriter
        {
            public StringWriterUtf8(StringBuilder sb) : base(sb, CultureInfo.InvariantCulture) { }
            public override Encoding Encoding => new UTF8Encoding(false);
        }

        private static XElement Elemento(XNamespace ns, ElementoLandXml e)
        {
            switch (e.Tipo)
            {
                case "Line":
                    return new XElement(ns + "Line", new XAttribute("length", Numero(e.Longitud)),
                        new XElement(ns + "Start", NorteEste(e.Inicio)), new XElement(ns + "End", NorteEste(e.Fin)));
                case "Curve":
                {
                    var c = new XElement(ns + "Curve", new XAttribute("rot", Giro(e.Giro)), new XAttribute("crvType", "arc"),
                        new XAttribute("radius", Numero(e.Radio ?? 0)), new XAttribute("length", Numero(e.Longitud)),
                        new XElement(ns + "Start", NorteEste(e.Inicio)));
                    if (e.Centro.HasValue) c.Add(new XElement(ns + "Center", NorteEste(e.Centro.Value)));
                    c.Add(new XElement(ns + "End", NorteEste(e.Fin)));
                    if (e.Pi.HasValue) c.Add(new XElement(ns + "PI", NorteEste(e.Pi.Value)));
                    return c;
                }
                case "Spiral":
                {
                    var s = new XElement(ns + "Spiral", new XAttribute("length", Numero(e.Longitud)),
                        new XAttribute("radiusStart", e.RadioInicio.HasValue ? Numero(e.RadioInicio.Value) : "INF"),
                        new XAttribute("radiusEnd", e.RadioFin.HasValue ? Numero(e.RadioFin.Value) : "INF"),
                        new XAttribute("rot", Giro(e.Giro)), new XAttribute("spiType", string.IsNullOrWhiteSpace(e.TipoEspiral) ? "clothoid" : e.TipoEspiral),
                        new XElement(ns + "Start", NorteEste(e.Inicio)));
                    if (e.Pi.HasValue) s.Add(new XElement(ns + "PI", NorteEste(e.Pi.Value)));
                    s.Add(new XElement(ns + "End", NorteEste(e.Fin)));
                    return s;
                }
                default: throw new ArgumentException("Elemento '" + e.Tipo + "' sin escritura en LandXML (solo Line, Curve y Spiral).");
            }
        }

        private static string Giro(string g) => string.Equals((g ?? "").Trim(), "cw", StringComparison.OrdinalIgnoreCase) ? "cw" : "ccw";

        private static XElement Pvi(XNamespace ns, PviLandXml v)
        {
            string texto = Numero(v.Progresiva) + " " + Numero(v.Cota);
            switch (v.Tipo)
            {
                case PviLandXml.Parabola: return new XElement(ns + PviLandXml.Parabola, new XAttribute("length", Numero(v.Longitud)), texto);
                case PviLandXml.Circular:
                {
                    var c = new XElement(ns + PviLandXml.Circular, new XAttribute("length", Numero(v.Longitud)), texto);
                    if (v.Radio.HasValue) c.Add(new XAttribute("radius", Numero(v.Radio.Value)));
                    return c;
                }
                case PviLandXml.Asimetrica:
                    return new XElement(ns + PviLandXml.Asimetrica, new XAttribute("lengthIn", Numero(v.LongitudEntrada ?? v.Longitud / 2)), new XAttribute("lengthOut", Numero(v.LongitudSalida ?? v.Longitud / 2)), texto);
                default: return new XElement(ns + PviLandXml.Pvi, texto);
            }
        }

        /// <summary>
        /// 1.30.0 (B-3.3): el sentido de una espiral desde su inicio, su PI y su fin («cw» si gira a la derecha); null si
        /// falta el PI o los tres puntos están alineados.
        /// </summary>
        public static string GiroDeEspiral(Punto2 inicio, Punto2? pi, Punto2 fin)
        {
            if (!pi.HasValue) return null;
            double ux = pi.Value.X - inicio.X, uy = pi.Value.Y - inicio.Y, vx = fin.X - pi.Value.X, vy = fin.Y - pi.Value.Y;
            double cruz = ux * vy - uy * vx;
            if (Math.Abs(cruz) < 1e-12) return null;
            return cruz < 0 ? "cw" : "ccw";
        }

        /// <summary>
        /// 1.30.0 (B-3.3): completa el sentido de las espirales que no lo tienen con el del arco de al lado (el de antes o
        /// el de después). Devuelve cuántas quedaron sin sentido.
        /// </summary>
        public static int CompletarGiroDeEspirales(IList<ElementoLandXml> elementos)
        {
            int sin = 0;
            for (int i = 0; i < elementos.Count; i++)
            {
                var e = elementos[i];
                if (e.Tipo != "Spiral" || !string.IsNullOrWhiteSpace(e.Giro)) continue;
                var vecino = (i + 1 < elementos.Count && elementos[i + 1].Tipo == "Curve") ? elementos[i + 1] : (i > 0 && elementos[i - 1].Tipo == "Curve") ? elementos[i - 1] : null;
                if (vecino != null && !string.IsNullOrWhiteSpace(vecino.Giro)) e.Giro = vecino.Giro;
                else sin++;
            }
            return sin;
        }

        private static string Num(double v) => v.ToString("0.###", Inv);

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
