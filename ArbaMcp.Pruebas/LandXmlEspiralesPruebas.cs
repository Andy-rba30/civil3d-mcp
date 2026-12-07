using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using ArbaMcp.Nucleo;
using Xunit;

namespace ArbaMcp.Pruebas
{
    /// <summary>
    /// 1.30.0 (B-3.2 y B-3.3): LandXML con espirales. Lectura de Spiral, paso de los elementos a PI + radio + espirales
    /// (el constructor de crear_alineamiento_desde_polilinea) y escritura de LandXML 1.2 con ida y vuelta: escribir →
    /// LandXml.Leer → los mismos elementos. Ejes genéricos (Eje 1...), sin datos reales.
    /// </summary>
    public class LandXmlEspiralesPruebas
    {
        private static List<Punto2> Puntos(params double[] xy)
        {
            var l = new List<Punto2>();
            for (int i = 0; i < xy.Length; i += 2) l.Add(new Punto2(xy[i], xy[i + 1]));
            return l;
        }

        private static JsonElement Json(string texto)
        {
            using (var d = JsonDocument.Parse(texto)) return d.RootElement.Clone();
        }

        /// <summary>Tres PI: espirales simétricas, asimétricas a la derecha y una curva circular; el último tramo recto.</summary>
        private static PlanAlineamiento Plan()
        {
            double c60 = Math.Cos(Math.PI / 3), s60 = Math.Sin(Math.PI / 3);
            var v = Puntos(5000, 8000, 5300, 8000, 5300 + 400 * c60, 8000 + 400 * s60, 5300 + 400 * c60 + 450, 8000 + 400 * s60, 5300 + 400 * c60 + 750, 8000 + 400 * s60 - 200);
            var esp = Alineamiento.EspiralesPorPi(Json("[{\"pi\": 2, \"espiral_entrada\": 25, \"espiral_salida\": 35}, {\"pi\": 3, \"espiral_entrada\": 0, \"espiral_salida\": 0}]"), 3, 40, null);
            var plan = Alineamiento.Planificar(v, 150, null, 1000, esp);
            Assert.Equal(3, plan.NumeroCurvas);
            Assert.Empty(plan.Avisos);
            return plan;
        }

        private static AlineamientoLandXml EjeDelPlan(PlanAlineamiento plan, string nombre)
        {
            var el = Clotoide.ElementosDelPlan(plan);
            var al = new AlineamientoLandXml { Nombre = nombre, Descripcion = "Eje de prueba", ProgresivaInicial = plan.ProgresivaInicial, Longitud = plan.LongitudTotal, Elementos = el };
            var perfil = new PerfilLandXml { Nombre = "Rasante 1" };
            perfil.Elementos.Add(new PviLandXml { Tipo = PviLandXml.Pvi, Progresiva = 1000, Cota = 100 });
            perfil.Elementos.Add(new PviLandXml { Tipo = PviLandXml.Parabola, Progresiva = 1200, Cota = 104, Longitud = 80 });
            perfil.Elementos.Add(new PviLandXml { Tipo = PviLandXml.Circular, Progresiva = 1500, Cota = 101, Longitud = 60, Radio = 3000 });
            perfil.Elementos.Add(new PviLandXml { Tipo = PviLandXml.Asimetrica, Progresiva = 1800, Cota = 105, Longitud = 70, LongitudEntrada = 30, LongitudSalida = 40 });
            perfil.Elementos.Add(new PviLandXml { Tipo = PviLandXml.Pvi, Progresiva = 2000, Cota = 103 });
            foreach (var p in perfil.Elementos) perfil.Pvis.Add(new PviEditable { Progresiva = p.Progresiva, Cota = p.Cota, LongitudCurva = p.Longitud });
            al.Perfiles.Add(perfil);
            return al;
        }

        [Fact]
        public void IdaYVueltaEscribirYLeerDaLosMismosElementos()
        {
            var plan = Plan();
            var eje = EjeDelPlan(plan, "Eje 1");
            var recta = new AlineamientoLandXml { Nombre = "Eje 2", Longitud = 50, Elementos = { new ElementoLandXml { Tipo = "Line", Inicio = new Punto2(0, 0), Fin = new Punto2(30, 40), Longitud = 50 } } };
            string xml = LandXml.Escribir(new[] { eje, recta }, "Meters", new DateTime(2026, 12, 2, 10, 30, 0), "1.30.0");
            Assert.Contains("http://www.landxml.org/schema/LandXML-1.2", xml);
            Assert.Contains("spiType=\"clothoid\"", xml);
            Assert.Contains("radiusStart=\"INF\"", xml);
            Assert.Contains("linearUnit=\"meter\"", xml);
            Assert.Contains("<Start>8000 5000</Start>", xml);   // «norte este»

            var leido = LandXml.Leer(xml);
            Assert.Equal(2, leido.Alineamientos.Count);
            var a = leido.Alineamientos[0];
            Assert.Equal("Eje 1", a.Nombre); Assert.Equal("Eje de prueba", a.Descripcion);
            Assert.Equal(1000, a.ProgresivaInicial, 6);
            Assert.Equal(plan.LongitudTotal, a.Longitud, 6);
            Assert.DoesNotContain(a.Avisos, x => !x.Contains("asimétrica"));
            Assert.Equal(eje.Elementos.Count, a.Elementos.Count);
            for (int i = 0; i < a.Elementos.Count; i++)
            {
                var o = eje.Elementos[i]; var r = a.Elementos[i];
                Assert.Equal(o.Tipo, r.Tipo);
                Assert.True(o.Inicio.DistanciaA(r.Inicio) < 1e-6 && o.Fin.DistanciaA(r.Fin) < 1e-6, "puntos del elemento " + i);
                Assert.Equal(o.Longitud, r.Longitud, 6);
                if (o.Tipo != "Line") Assert.Equal(o.Giro, r.Giro);
                if (o.Tipo == "Curve") { Assert.Equal(o.Radio.Value, r.Radio.Value, 6); Assert.True(o.Centro.Value.DistanciaA(r.Centro.Value) < 1e-6); Assert.True(r.Pi.HasValue); }
                if (o.Tipo == "Spiral")
                {
                    Assert.Equal(o.RadioInicio.HasValue, r.RadioInicio.HasValue); Assert.Equal(o.RadioFin.HasValue, r.RadioFin.HasValue);
                    Assert.Equal(o.RadioInicio ?? 0, r.RadioInicio ?? 0, 6); Assert.Equal(o.RadioFin ?? 0, r.RadioFin ?? 0, 6);
                    Assert.Equal("clothoid", r.TipoEspiral);
                    Assert.True(o.Pi.Value.DistanciaA(r.Pi.Value) < 1e-6);
                }
            }
            // El perfil: los cinco PVI con su tipo de curva
            var pr = a.Perfiles.Single();
            Assert.Equal("Rasante 1", pr.Nombre);
            Assert.Equal(new[] { "PVI", "ParaCurve", "CircCurve", "UnsymParaCurve", "PVI" }, pr.Elementos.Select(x => x.Tipo).ToArray());
            Assert.Equal(new[] { 0.0, 80, 60, 70, 0 }, pr.Pvis.Select(x => x.LongitudCurva).ToArray());
            Assert.Equal(3000, pr.Elementos[2].Radio);
            Assert.Equal(30, pr.Elementos[3].LongitudEntrada); Assert.Equal(40, pr.Elementos[3].LongitudSalida);
            Assert.Equal(new[] { 100.0, 104, 101, 105, 103 }, pr.Pvis.Select(x => x.Cota).ToArray());
            // Y el eje con espirales se pasa a los PI, radios y espirales del plan de partida
            var enPis = a.EnPis;
            Assert.NotNull(enPis); Assert.Null(enPis.Motivo);
            Assert.Equal(plan.Vertices.Count, enPis.Vertices.Count);
            for (int i = 0; i < plan.Vertices.Count; i++) Assert.True(plan.Vertices[i].DistanciaA(enPis.Vertices[i]) < 1e-6, "vértice " + i);
            Assert.Equal(new[] { 150.0, 150, 150 }, enPis.Radios.ToArray());
            Assert.Equal(new[] { 40.0, 25, 0 }, enPis.Espirales.Select(x => Math.Round(x.Entrada, 6)).ToArray());
            Assert.Equal(new[] { 40.0, 35, 0 }, enPis.Espirales.Select(x => Math.Round(x.Salida, 6)).ToArray());
            // el plan que sale de esos PI es el mismo eje
            var replan = Alineamiento.Planificar(enPis.Vertices, 1, enPis.Radios, a.ProgresivaInicial, enPis.Espirales);
            Assert.Equal(plan.LongitudTotal, replan.LongitudTotal, 6);
            Assert.Equal(3, replan.NumeroCurvas);
            Assert.NotNull(a.ComoDiccionario()["pis"]);
            // el plan con el que el plugin lo crea (landxml importar)
            var deImportar = LandXml.PlanDesdePis(a, out string motivo);
            Assert.Null(motivo);
            Assert.Equal(a.Longitud, deImportar.LongitudTotal, 6);
            Assert.Equal(40, deImportar.Pis[0].EspiralEntradaAplicada, 6);
            a.Longitud += 0.02;   // un archivo cuya longitud no cuadra con su geometría no se importa
            Assert.Null(LandXml.PlanDesdePis(a, out motivo));
            Assert.Contains("no es la del archivo", motivo);
            Assert.Null(LandXml.PlanDesdePis(leido.Alineamientos[1], out motivo));
            Assert.Contains("no tiene espirales", motivo);
            // el eje sin espirales sigue por el camino de siempre (sin EnPis)
            Assert.Null(leido.Alineamientos[1].EnPis);
            Assert.Equal(50, leido.Alineamientos[1].Longitud, 6);
        }

        [Fact]
        public void EnPiesSeEscribeImperial()
        {
            string xml = LandXml.Escribir(new List<AlineamientoLandXml>(), "Feet", DateTime.Now, "1.30.0");
            Assert.Contains("<Imperial", xml);
            Assert.Contains("linearUnit=\"foot\"", xml);
            Assert.Empty(LandXml.Leer(xml).Alineamientos);
        }

        private const string Plantilla = @"<?xml version=""1.0""?>
<LandXML xmlns=""http://www.landxml.org/schema/LandXML-1.2"" version=""1.2"">
  <Alignments name=""Prueba""><Alignment name=""Eje 1"" staStart=""0"">
    <CoordGeom>{0}</CoordGeom>
  </Alignment></Alignments>
</LandXML>";

        private static string Linea(double x0, double y0, double x1, double y1) => "<Line><Start>" + y0 + " " + x0 + "</Start><End>" + y1 + " " + x1 + "</End></Line>";

        [Fact]
        public void CurvasCompuestasEspiralesSueltasYOtrosTiposNoSeImportan()
        {
            // Dos arcos seguidos sin recta entre ellos (curva compuesta)
            string compuesta = Linea(0, 0, 100, 0)
                + "<Curve rot=\"ccw\" radius=\"100\"><Start>0 100</Start><Center>100 100</Center><End>100 200</End></Curve>"
                + "<Curve rot=\"ccw\" radius=\"100\"><Start>100 200</Start><Center>100 100</Center><End>200 100</End></Curve>"
                + Linea(100, 200, 0, 200);
            var a = LandXml.Leer(string.Format(Plantilla, compuesta)).Alineamientos[0];
            // sin espirales el eje va por el camino de la 1.25 (AddFixedLine/AddFixedCurve), que sí crea la compuesta
            Assert.Null(a.EnPis);
            Assert.Empty(a.Avisos);
            // pasada a PI, la compuesta no se puede
            Assert.Contains("curvas compuestas o inversas sin recta entre ellas", LandXml.ConvertirAPis(a.Elementos).Motivo);

            // Con espirales y dos arcos seguidos
            var plan = Alineamiento.Planificar(Puntos(0, 0, 300, 0, 300, 300), 100, null, 0, Alineamiento.EspiralesPorPi(default, 1, 30, null));
            var el = Clotoide.ElementosDelPlan(plan);
            var arco = el.First(e => e.Tipo == "Curve");
            var conDos = new List<ElementoLandXml>(el);
            conDos.Insert(conDos.IndexOf(arco) + 1, arco);
            Assert.Contains("curvas compuestas o inversas sin recta entre ellas", LandXml.ConvertirAPis(conDos).Motivo);
            // Empieza con una espiral
            Assert.Contains("empieza con Spiral", LandXml.ConvertirAPis(el.Skip(1).ToList()).Motivo);
            // Espiral de otro tipo
            var bloss = el.Select(e => e).ToList();
            bloss[1] = new ElementoLandXml { Tipo = "Spiral", Inicio = el[1].Inicio, Fin = el[1].Fin, Longitud = el[1].Longitud, RadioFin = 100, TipoEspiral = "bloss", Giro = "ccw" };
            Assert.Contains("solo se importan clotoides", LandXml.ConvertirAPis(bloss).Motivo);
            // Una espiral que no llega al radio de la curva
            var malRadio = el.Select(e => e).ToList();
            malRadio[1] = new ElementoLandXml { Tipo = "Spiral", Inicio = el[1].Inicio, Fin = el[1].Fin, Longitud = el[1].Longitud, RadioFin = 120, TipoEspiral = "clothoid", Giro = "ccw" };
            Assert.Contains("no es el de la curva", LandXml.ConvertirAPis(malRadio).Motivo);
            // Una espiral más corta de lo que dicen sus puntos: las tangentes no cuadran
            var corta = el.Select(e => e).ToList();
            corta[1] = new ElementoLandXml { Tipo = "Spiral", Inicio = el[1].Inicio, Fin = el[1].Fin, Longitud = 20, RadioFin = 100, TipoEspiral = "clothoid", Giro = "ccw" };
            Assert.Contains("no son las de una clotoide", LandXml.ConvertirAPis(corta).Motivo);
            // Y la buena sí
            var bien = LandXml.ConvertirAPis(el);
            Assert.Null(bien.Motivo);
            Assert.True(bien.Vertices[1].DistanciaA(new Punto2(300, 0)) < 1e-6);
        }

        [Fact]
        public void LeeUnaEspiralConRadiosInfYAvisaSiNoSePuedeImportar()
        {
            // Espiral sola entre dos rectas sin arco: se lee, pero el eje no se importa (con el aviso)
            string xml = string.Format(Plantilla, Linea(0, 0, 100, 0)
                + "<Spiral length=\"30\" radiusStart=\"INF\" radiusEnd=\"Infinity\" rot=\"cw\" spiType=\"clothoid\"><Start>0 100</Start><PI>0 115</PI><End>0 130</End></Spiral>"
                + Linea(130, 0, 200, 0));
            var a = LandXml.Leer(xml).Alineamientos[0];
            var s = a.Elementos[1];
            Assert.Equal("Spiral", s.Tipo);
            Assert.Null(s.RadioInicio); Assert.Null(s.RadioFin);
            Assert.Equal("cw", s.Giro); Assert.Equal("clothoid", s.TipoEspiral);
            Assert.Equal(115, s.Pi.Value.X);
            Assert.NotNull(a.EnPis.Motivo);
            Assert.Contains(a.Avisos, x => x.Contains("espirales") && x.Contains("no se importa"));
            Assert.False(a.ComoDiccionario().ContainsKey("pis"));
        }

        [Fact]
        public void SentidoDeLasEspirales()
        {
            Assert.Equal("ccw", LandXml.GiroDeEspiral(new Punto2(0, 0), new Punto2(10, 0), new Punto2(20, 1)));
            Assert.Equal("cw", LandXml.GiroDeEspiral(new Punto2(0, 0), new Punto2(10, 0), new Punto2(20, -1)));
            Assert.Null(LandXml.GiroDeEspiral(new Punto2(0, 0), null, new Punto2(20, -1)));
            var l = new List<ElementoLandXml>
            {
                new ElementoLandXml { Tipo = "Line" },
                new ElementoLandXml { Tipo = "Spiral" },
                new ElementoLandXml { Tipo = "Curve", Giro = "cw" },
                new ElementoLandXml { Tipo = "Spiral" },
                new ElementoLandXml { Tipo = "Spiral" }
            };
            Assert.Equal(1, LandXml.CompletarGiroDeEspirales(l));
            Assert.Equal("cw", l[1].Giro); Assert.Equal("cw", l[3].Giro); Assert.Null(l[4].Giro);
        }
    }
}
