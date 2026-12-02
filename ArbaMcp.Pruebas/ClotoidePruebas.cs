using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using ArbaMcp.Nucleo;
using Xunit;

namespace ArbaMcp.Pruebas
{
    /// <summary>
    /// 1.26.0 (B-3.1): geometría de la clotoide y de la curva espiral–círculo–espiral (ArbaMcp.Nucleo.Clotoide) y su uso
    /// en el plan de crear_alineamiento_desde_polilinea. Los valores no se copian de ninguna tabla: se comprueban con la
    /// integración numérica (regla de Simpson) del rumbo de la clotoide dentro de la propia prueba. Coordenadas genéricas.
    /// </summary>
    public class ClotoidePruebas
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

        /// <summary>
        /// Avanza 'longitud' desde (x0, y0) con rumbo φ0 + g(s), integrando (cos φ, sen φ) por Simpson con n intervalos.
        /// Devuelve el punto final y el rumbo final.
        /// </summary>
        private static (double x, double y, double phi) Avanzar(double x0, double y0, double phi0, Func<double, double> g, double longitud, int n = 20000)
        {
            if (longitud <= 0) return (x0, y0, phi0);
            double h = longitud / n, sx = 0, sy = 0;
            for (int i = 0; i <= n; i++)
            {
                double s = i * h, w = (i == 0 || i == n) ? 1 : (i % 2 == 1 ? 4 : 2);
                double phi = phi0 + g(s);
                sx += w * Math.Cos(phi); sy += w * Math.Sin(phi);
            }
            return (x0 + sx * h / 3, y0 + sy * h / 3, phi0 + g(longitud));
        }

        // ---------------------------------------------------------------- la clotoide sola
        [Theory]
        [InlineData(200, 60)]
        [InlineData(50, 40)]      // θs = 0,4 rad
        [InlineData(30, 45)]      // θs = 0,75 rad (43°): la serie sigue convergiendo
        [InlineData(1000, 120)]
        public void LasCoordenadasDeLaSerieSonLasDeLaIntegracionNumerica(double r, double l)
        {
            var e = Clotoide.Calcular(r, l);
            // rumbo de la clotoide: s²/(2·R·L)
            var (x, y, phi) = Avanzar(0, 0, 0, s => s * s / (2 * r * l), l);
            Assert.Equal(x, e.Xs, 8);
            Assert.Equal(y, e.Ys, 8);
            Assert.Equal(phi, e.Theta, 12);
            Assert.Equal(l / (2 * r), e.Theta, 12);
            Assert.Equal(Math.Sqrt(r * l), e.ParametroA, 10);
            Assert.Equal(l, Clotoide.LongitudDesdeA(e.ParametroA, r), 9);
            // p y k por su definición: el círculo desplazado es tangente a la recta a distancia R + p
            Assert.Equal(e.Ys - r * (1 - Math.Cos(e.Theta)), e.P, 10);
            Assert.Equal(e.Xs - r * Math.Sin(e.Theta), e.K, 10);
            // el centro del círculo desde el SC: (Xs − R·sen θ, Ys + R·cos θ) = (k, R + p)
            Assert.Equal(e.K, x - r * Math.Sin(phi), 7);
            Assert.Equal(r + e.P, y + r * Math.Cos(phi), 7);
            // tangente larga: corte de la tangente en el SC con el eje x
            Assert.Equal(x - y / Math.Tan(phi), e.TangenteLarga, 7);
        }

        [Fact]
        public void SinLongitudEsUnaEspiralNulaYLosDatosMalosSeRechazan()
        {
            var e = Clotoide.Calcular(100, 0);
            Assert.True(e.EsNula);
            Assert.Equal(0, e.Xs); Assert.Equal(0, e.P); Assert.Equal(0, e.K);
            Assert.Throws<ArgumentException>(() => Clotoide.Calcular(0, 30));
            Assert.Throws<ArgumentException>(() => Clotoide.Calcular(100, -1));
            Assert.Throws<ArgumentException>(() => Clotoide.LongitudDesdeA(50, 0));
        }

        // ---------------------------------------------------------------- la curva espiral–círculo–espiral
        [Theory]
        [InlineData(40, 300, 80, 80)]     // simétrica
        [InlineData(60, 200, 60, 40)]     // asimétrica
        [InlineData(75, 150, 0, 50)]      // solo espiral de salida
        [InlineData(30, 400, 70, 0)]      // solo espiral de entrada
        [InlineData(120, 80, 40, 30)]     // deflexión grande
        public void LasTangentesLlevanDelTsAlStPorLasRectasDelPi(double deflexionGrados, double r, double l1, double l2)
        {
            double delta = deflexionGrados * Math.PI / 180;
            var c = Clotoide.Curva(delta, r, l1, l2);
            Assert.Equal(delta - l1 / (2 * r) - l2 / (2 * r), c.DeflexionCircular, 12);
            Assert.Equal(r * c.DeflexionCircular, c.LongitudCircular, 9);
            Assert.Equal(l1 + c.LongitudCircular + l2, c.LongitudTotal, 9);
            // PI en el origen, recta de entrada por el eje x hacia +x, giro a la izquierda: el TS está a T1 antes del PI
            double ts = -c.TangenteEntrada;
            var p1 = Avanzar(ts, 0, 0, s => l1 > 0 ? s * s / (2 * r * l1) : 0, l1);
            var p2 = Avanzar(p1.x, p1.y, p1.phi, s => s / r, c.LongitudCircular);
            var p3 = Avanzar(p2.x, p2.y, p2.phi, s => l2 > 0 ? s / r - s * s / (2 * r * l2) : 0, l2);
            // llega con el rumbo de la recta de salida y está sobre ella, a T2 del PI
            Assert.Equal(delta, p3.phi, 10);
            Assert.Equal(c.TangenteSalida * Math.Cos(delta), p3.x, 6);
            Assert.Equal(c.TangenteSalida * Math.Sin(delta), p3.y, 6);
        }

        [Fact]
        public void SinEspiralesEsLaCurvaCircular()
        {
            double delta = Math.PI / 2;
            var c = Clotoide.Curva(delta, 50, 0, 0);
            Assert.False(c.ConEspirales);
            Assert.Equal(50, c.TangenteEntrada, 9); Assert.Equal(50, c.TangenteSalida, 9);
            Assert.Equal(50 * Math.PI / 2, c.LongitudTotal, 9);
        }

        [Fact]
        public void SiLasEspiralesGiranTodoNoQuedaArcoYEsError()
        {
            // θs1 + θs2 = (60 + 60)/(2·100) = 0,6 rad = 34,4° > 30°
            var ex = Assert.Throws<ArgumentException>(() => Clotoide.Curva(30 * Math.PI / 180, 100, 60, 60));
            Assert.Contains("no queda arco circular", ex.Message);
            Assert.Throws<ArgumentException>(() => Clotoide.Curva(0, 100, 10, 10));
            Assert.Throws<ArgumentException>(() => Clotoide.Curva(Math.PI, 100, 10, 10));
        }

        [Fact]
        public void CabeEntreLosPiVecinosConLasTangentesDeAlLado()
        {
            var c = Clotoide.Curva(Math.PI / 3, 200, 50, 50);   // T ≈ 140,7
            Assert.True(Clotoide.CabeEntre(c, 300, 0, 300, 0));
            Assert.True(Clotoide.CabeEntre(c, 300, 300 - c.TangenteEntrada, 300, 0));          // justo
            Assert.False(Clotoide.CabeEntre(c, 300, 300 - c.TangenteEntrada + 0.01, 300, 0));  // la curva anterior se come 1 cm de más
            Assert.False(Clotoide.CabeEntre(c, 300, 0, 200, 100));
            Assert.Contains("tangente de salida", Clotoide.MotivoNoCabe(c, 300, 100));
        }

        [Fact]
        public void RadioMaximoConEspiralesEsElBordeDeLoQueCabe()
        {
            double delta = Math.PI / 3;
            var r = Clotoide.RadioMaximo(delta, 150, 150, x => (40, 40));
            Assert.True(r.HasValue);
            Assert.Null(Clotoide.MotivoNoCabe(Clotoide.Curva(delta, r.Value, 40, 40), 150, 150));
            Assert.NotNull(Clotoide.MotivoNoCabe(Clotoide.Curva(delta, r.Value + 0.01, 40, 40), 150, 150));
            // con parametro_a (L = A²/R) también
            var ra = Clotoide.RadioMaximo(delta, 150, 150, x => (Clotoide.LongitudDesdeA(100, x), Clotoide.LongitudDesdeA(100, x)));
            Assert.True(ra.HasValue);
            double l = Clotoide.LongitudDesdeA(100, ra.Value);
            Assert.Null(Clotoide.MotivoNoCabe(Clotoide.Curva(delta, ra.Value, l, l), 150, 150));
            // si las espirales solas no caben, ningún radio vale
            Assert.Null(Clotoide.RadioMaximo(delta, 20, 20, x => (60, 60)));
        }

        // ---------------------------------------------------------------- en el plan del eje
        /// <summary>Un giro de 60° a la izquierda en (300, 0); tramos de 300 m.</summary>
        private static List<Punto2> Giro60() => Puntos(0, 0, 300, 0, 300 + 300 * Math.Cos(Math.PI / 3), 300 * Math.Sin(Math.PI / 3));

        [Fact]
        public void ElPlanConEspiralesUsaT1YT2YLaLongitudTotal()
        {
            var esp = Alineamiento.EspiralesPorPi(default, 1, 50, null);
            var plan = Alineamiento.Planificar(Giro60(), 200, null, 100, esp);
            var c = Clotoide.Curva(Math.PI / 3, 200, 50, 50);
            Assert.Empty(plan.Avisos);
            var pi = plan.Pis[0];
            Assert.Equal(200, pi.RadioAplicado);
            Assert.True(pi.ConEspirales);
            Assert.Equal(c.TangenteEntrada, pi.Tangente.Value, 9);
            Assert.Equal(c.TangenteSalida, pi.TangenteSalida.Value, 9);
            Assert.Equal(c.LongitudTotal, pi.LongitudCurva.Value, 9);
            Assert.Equal(100 + 300 - c.TangenteEntrada, pi.ProgresivaPc.Value, 9);   // TS
            Assert.Equal(400, pi.Progresiva, 9);                                     // TS + T1
            Assert.Equal(pi.ProgresivaPc.Value + c.LongitudTotal, pi.ProgresivaPt.Value, 9);   // ST
            Assert.Equal(600 - (c.TangenteEntrada + c.TangenteSalida) + c.LongitudTotal, plan.LongitudTotal, 9);
            var d = pi.ComoDiccionario();
            Assert.Equal(50.0, ((Dictionary<string, object>)d["espiral_entrada"])["longitud"]);
            Assert.Equal(Math.Round(Math.Sqrt(200 * 50.0), 4), ((Dictionary<string, object>)d["espiral_salida"])["parametro_a"]);
            Assert.Equal(Math.Round(pi.ProgresivaPc.Value + 50, 4), ((Dictionary<string, object>)d["espiral_entrada"])["progresiva_sc"]);
            Assert.Equal(Math.Round(pi.ProgresivaPt.Value, 4), ((Dictionary<string, object>)d["espiral_salida"])["progresiva_st"]);
            Assert.True(d.ContainsKey("tangente_salida"));
        }

        [Fact]
        public void ElPlanSinEspiralesNoCambia()
        {
            var con = Alineamiento.Planificar(Giro60(), 200, null, 0, null);
            Assert.Null(Alineamiento.EspiralesPorPi(default, 1, null, null));
            Assert.Null(Alineamiento.EspiralesPorPi(default, 1, 0, null));
            Assert.Equal(200 * Math.Tan(Math.PI / 6), con.Pis[0].Tangente.Value, 9);
            Assert.False(con.Pis[0].ConEspirales);
            Assert.False(con.Pis[0].ComoDiccionario().ContainsKey("espiral_entrada"));
        }

        [Fact]
        public void UnaCurvaConEspiralesQueNoCabeQuedaSinCurvaConElRadioMaximo()
        {
            var esp = Alineamiento.EspiralesPorPi(default, 1, 80, null);
            var plan = Alineamiento.Planificar(Giro60(), 600, null, 0, esp);
            var pi = plan.Pis[0];
            Assert.Null(pi.RadioAplicado);
            Assert.Single(plan.Avisos);
            Assert.Contains("espirales de 80 y 80 m no cabe", plan.Avisos[0]);
            Assert.True(pi.RadioMaximo.HasValue);
            var conMaximo = Alineamiento.Planificar(Giro60(), pi.RadioMaximo.Value, null, 0, esp);
            Assert.Equal(1, conMaximo.NumeroCurvas);
            // espirales que giran más que el PI: sin curva y el motivo
            var mal = Alineamiento.Planificar(Giro60(), 50, null, 0, Alineamiento.EspiralesPorPi(default, 1, 60, null));
            Assert.Null(mal.Pis[0].RadioAplicado);
            Assert.Contains("no queda arco circular", mal.Avisos[0]);
        }

        [Fact]
        public void DosCurvasConEspiralesCompitenPorElTramoYGanaLaPrimera()
        {
            // Zigzag: PI 1 en (300, 0) a la izquierda 60° y PI 2 a 200 m girando a la derecha 60°
            double c60 = Math.Cos(Math.PI / 3), s60 = Math.Sin(Math.PI / 3);
            var v = Puntos(0, 0, 300, 0, 300 + 200 * c60, 200 * s60, 300 + 200 * c60 + 300, 200 * s60);
            var esp = Alineamiento.EspiralesPorPi(Json("[{\"pi\": 2, \"radio\": 200, \"espiral_entrada\": 30, \"espiral_salida\": 20}]"), 2, 40, null);
            var plan = Alineamiento.Planificar(v, 200, null, 0, esp);
            var c1 = Clotoide.Curva(Math.PI / 3, 200, 40, 40);
            var c2 = Clotoide.Curva(Math.PI / 3, 200, 30, 20);
            Assert.True(c1.TangenteSalida + c2.TangenteEntrada > 200);   // no caben las dos en el tramo de 200 m
            Assert.Equal(200, plan.Pis[0].RadioAplicado);
            Assert.Null(plan.Pis[1].RadioAplicado);
            Assert.Contains("PI 2", plan.Avisos.Single());
            Assert.Equal(30, plan.Pis[1].EspiralEntradaPedida); Assert.Equal(20, plan.Pis[1].EspiralSalidaPedida);
            // con radios menores caben las dos, cada una con sus espirales
            var plan2 = Alineamiento.Planificar(v, 120, null, 0, esp);
            Assert.Equal(2, plan2.NumeroCurvas);
            Assert.Equal(40, plan2.Pis[0].EspiralEntradaAplicada); Assert.Equal(20, plan2.Pis[1].EspiralSalidaAplicada);
            Assert.Equal("derecha", plan2.Pis[1].Giro);
        }

        [Fact]
        public void EspiralesPorPiDesdeLosParametros()
        {
            var json = Json("[{\"pi\": 1, \"radio\": 100}, {\"pi\": 2, \"radio\": 250, \"espiral_entrada\": 30, \"espiral_salida\": 0}, {\"pi\": 3, \"espiral_salida\": \"12,5\"}]");
            // parametro_a: L = A²/R con el radio de cada PI; lo que dice el PI manda
            var a = Alineamiento.EspiralesPorPi(json, 3, null, 100);
            Assert.Equal(100, a[0].Longitudes(100).l1, 9);
            Assert.Equal(50, a[0].Longitudes(200).l2, 9);
            Assert.Equal((30.0, 0.0), a[1].Longitudes(250));
            Assert.Equal(12.5, a[2].Longitudes(400).l2, 9);
            Assert.Equal(25, a[2].Longitudes(400).l1, 9);     // la entrada sigue con A
            var l = Alineamiento.EspiralesPorPi(json, 3, 40, null);
            Assert.Equal((40.0, 40.0), l[0].Longitudes(100));
            Assert.Equal((30.0, 0.0), l[1].Longitudes(100));
            // solo por PI, sin parámetro global
            var solo = Alineamiento.EspiralesPorPi(json, 3, null, null);
            Assert.False(solo[0].Alguna); Assert.True(solo[1].Alguna);
            Assert.Throws<ArgumentException>(() => Alineamiento.EspiralesPorPi(default, 2, 40, 100));
            Assert.Throws<ArgumentException>(() => Alineamiento.EspiralesPorPi(default, 2, -1, null));
            Assert.Throws<ArgumentException>(() => Alineamiento.EspiralesPorPi(default, 2, null, 0));
            Assert.Throws<ArgumentException>(() => Alineamiento.EspiralesPorPi(Json("[{\"pi\": 1, \"espiral_entrada\": -3}]"), 2, null, null));
            Assert.Throws<ArgumentException>(() => Alineamiento.EspiralesPorPi(Json("[{\"pi\": 1, \"espiral_entrada\": \"x\"}]"), 2, null, null));
            // y radios_por_pi sigue leyendo los radios de esos objetos
            Assert.Equal(new List<double> { 100, 250, 77 }, Alineamiento.RadiosPorPi(json, 3, 77));
        }

        // ---------------------------------------------------------------- elementos en planta y relectura
        private static PlanAlineamiento PlanDeDosCurvas()
        {
            double c60 = Math.Cos(Math.PI / 3), s60 = Math.Sin(Math.PI / 3);
            var v = Puntos(1000, 2000, 1300, 2000, 1300 + 400 * c60, 2000 + 400 * s60, 1300 + 400 * c60 + 350, 2000 + 400 * s60, 1300 + 400 * c60 + 600, 2000 + 400 * s60 - 150);
            var esp = Alineamiento.EspiralesPorPi(Json("[{\"pi\": 2, \"espiral_entrada\": 25, \"espiral_salida\": 35}, {\"pi\": 3, \"radio\": 0}]"), 3, 40, null);
            return Alineamiento.Planificar(v, 150, Alineamiento.RadiosPorPi(Json("[{\"pi\": 3, \"radio\": 0}]"), 3, 150), 0, esp);
        }

        [Fact]
        public void LosElementosDelPlanSonContinuosYMidenLoQueElEje()
        {
            var plan = PlanDeDosCurvas();
            Assert.Equal(2, plan.NumeroCurvas);
            var el = Clotoide.ElementosDelPlan(plan);
            Assert.Equal(new[] { "Line", "Spiral", "Curve", "Spiral", "Line", "Spiral", "Curve", "Spiral", "Line", "Line" }, el.Select(e => e.Tipo).ToArray());
            for (int i = 1; i < el.Count; i++) Assert.True(el[i - 1].Fin.DistanciaA(el[i].Inicio) < 1e-6, "hueco entre " + (i - 1) + " y " + i);
            Assert.Equal(plan.LongitudTotal, el.Sum(e => e.Longitud), 6);
            foreach (var arco in el.Where(e => e.Tipo == "Curve"))
            {
                Assert.Equal(arco.Radio.Value, arco.Centro.Value.DistanciaA(arco.Inicio), 6);
                Assert.Equal(arco.Radio.Value, arco.Centro.Value.DistanciaA(arco.Fin), 6);   // el CS calculado desde el ST cae en el círculo
            }
            Assert.Equal("ccw", el[2].Giro); Assert.Equal("cw", el[6].Giro);
            Assert.Null(el[1].RadioInicio); Assert.Equal(150, el[1].RadioFin); Assert.Equal(150, el[3].RadioInicio); Assert.Null(el[3].RadioFin);
            Assert.Equal(25, el[5].Longitud, 9); Assert.Equal(35, el[7].Longitud, 9);
            // El último PI no tiene curva: las dos rectas se tocan en él
            Assert.True(el[8].Fin.DistanciaA(plan.Vertices[3]) < 1e-9);
        }

        /// <summary>Las entidades que leería listar_pis de un eje con estos elementos (progresivas desde 0).</summary>
        private static List<EntidadEje> EntidadesDe(List<ElementoLandXml> el)
        {
            var l = new List<EntidadEje>();
            double s = 0;
            foreach (var e in el)
            {
                var x = new EntidadEje { ProgresivaInicio = s, ProgresivaFin = s + e.Longitud, PuntoInicio = e.Inicio, PuntoFin = e.Fin };
                if (e.Tipo == "Line") x.Tipo = EntidadEje.Tangente;
                else if (e.Tipo == "Spiral")
                {
                    x.Tipo = EntidadEje.Espiral; x.Longitud = e.Longitud;
                    x.RadioEntrada = e.RadioInicio ?? double.PositiveInfinity; x.RadioSalida = e.RadioFin ?? double.PositiveInfinity;
                }
                else
                {
                    x.Tipo = EntidadEje.Curva; x.Radio = e.Radio.Value; x.Horario = e.Giro == "cw";
                    x.DeflexionRad = e.Longitud / e.Radio.Value;
                }
                l.Add(x);
                s += e.Longitud;
            }
            return l;
        }

        [Fact]
        public void LaRelecturaCompruebaRadiosEspiralesYPis()
        {
            var plan = PlanDeDosCurvas();
            var ent = EntidadesDe(Clotoide.ElementosDelPlan(plan));
            var tabla = TablaPi.Calcular("Eje 1", ent, 0, plan.LongitudTotal, plan.Vertices[0], plan.Vertices[plan.Vertices.Count - 1]);
            Assert.Null(Clotoide.MotivoCurvasNoCoinciden(plan, tabla, 0.001));
            Assert.Null(Clotoide.MotivoPisNoCoinciden(plan, ent, 0.001));
            var pis = Clotoide.PisEntreTangentes(ent);
            Assert.Equal(3, pis.Count);
            Assert.True(pis[1].Value.DistanciaA(plan.Vertices[2]) < 1e-6);
            // una espiral 2 mm más larga, un radio 2 mm mayor o una curva de menos: error con el motivo
            var otra = EntidadesDe(Clotoide.ElementosDelPlan(plan));
            otra[5].Longitud += 0.002;
            otra[2].Radio += 0.002;
            var t2 = TablaPi.Calcular("Eje 1", otra, 0, plan.LongitudTotal, null, null);
            string m = Clotoide.MotivoCurvasNoCoinciden(plan, t2, 0.001);
            Assert.Contains("PI 1: radio 150.002", m);
            Assert.Contains("PI 2: espiral de entrada de 25.002 m y se pidió 25 m", m);
            var sinCurva = Alineamiento.Planificar(plan.Vertices, 150, new List<double> { 150, 0, 0 }, 0, Alineamiento.EspiralesPorPi(default, 3, 40, null));
            Assert.Contains("se leyeron 2 curvas y se previeron 1", Clotoide.MotivoCurvasNoCoinciden(sinCurva, tabla, 0.001));
            // un PI movido 2 mm
            var movido = EntidadesDe(Clotoide.ElementosDelPlan(plan));
            movido[0].PuntoFin = new Punto2(movido[0].PuntoFin.Value.X, movido[0].PuntoFin.Value.Y + 0.002);
            Assert.Contains("PI 1", Clotoide.MotivoPisNoCoinciden(plan, movido, 0.001));
        }

        [Fact]
        public void CorteDeRectas()
        {
            var p = Clotoide.Corte(new Punto2(0, 0), new Punto2(1, 0), new Punto2(5, 5), new Punto2(5, 6));
            Assert.Equal(5, p.Value.X, 12); Assert.Equal(0, p.Value.Y, 12);
            Assert.Null(Clotoide.Corte(new Punto2(0, 0), new Punto2(1, 0), new Punto2(0, 1), new Punto2(1, 1)));
        }
    }
}
