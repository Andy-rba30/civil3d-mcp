using System;
using System.Linq;
using ArbaMcp.Nucleo;
using Xunit;
using V2 = ArbaMcp.Nucleo.Interseccion.V2;

namespace ArbaMcp.Pruebas
{
    /// <summary>1.29.0: geometría de una intersección a nivel (esquinas, acuerdos y conexiones), DG-2018, 502.</summary>
    public class InterseccionPruebas
    {
        private static Interseccion.Via Via(string n, double dx, double dy, double pk = 0, double media = 3.6, bool adelante = true, bool atras = true)
            => new Interseccion.Via { Nombre = n, Direccion = new V2(dx, dy), ProgresivaCruce = pk, MediaCalzada = media, RamaAdelante = adelante, RamaAtras = atras };

        [Fact]
        public void CruceEnAnguloRectoTieneCuatroEsquinasDeNoventaGrados()
        {
            var p = Via("Eje 1", 1, 0, 500);
            var s = Via("Eje 2", 0, 1, 200);
            var ramas = Interseccion.Ramas(p, s);
            Assert.Equal(4, ramas.Count);
            var e = Interseccion.Esquinas(new V2(0, 0), ramas);
            Assert.Equal(4, e.Count);
            Assert.All(e, x => Assert.Equal(90.0, x.AnguloGiro, 6));
            Assert.Equal(90.0, Interseccion.AnguloCruce(p, s), 6);
            // la esquina entre Eje 1 hacia delante (+x) y Eje 2 hacia delante (+y): bordes a 3.6 de cada eje
            var q = e.Single(x => x.Entrada.Eje == "Eje 1" && x.Entrada.Sentido == 1);
            Assert.Equal("Eje 2", q.Salida.Eje);
            Assert.Equal(3.6, q.CruceBordes.X, 9);
            Assert.Equal(3.6, q.CruceBordes.Y, 9);
        }

        [Fact]
        public void EnUnaTElLadoRectoNoLlevaAcuerdo()
        {
            var p = Via("Eje 1", 1, 0);
            var s = Via("Eje 2", 0, 1, adelante: true, atras: false);   // la secundaria solo sale hacia +y
            var e = Interseccion.Esquinas(new V2(0, 0), Interseccion.Ramas(p, s));
            Assert.Equal(2, e.Count);
            Assert.All(e, x => Assert.True(x.Entrada.Eje != x.Salida.Eje));
        }

        [Fact]
        public void CruceEsviadoDaGirosSuplementarios()
        {
            double a = 60 * Math.PI / 180;
            var p = Via("Eje 1", 1, 0);
            var s = Via("Eje 2", Math.Cos(a), Math.Sin(a));
            var e = Interseccion.Esquinas(new V2(0, 0), Interseccion.Ramas(p, s));
            Assert.Equal(4, e.Count);
            var giros = e.Select(x => Math.Round(x.AnguloGiro, 6)).OrderBy(x => x).ToArray();
            Assert.Equal(new[] { 60.0, 60.0, 120.0, 120.0 }, giros);
            Assert.Equal(60.0, Interseccion.AnguloCruce(p, s), 6);
        }

        [Fact]
        public void EjesCasiParalelosOConMenosDeTresRamasSeRechazan()
        {
            Assert.Contains("paralelos", Assert.Throws<ArgumentException>(() => Interseccion.Ramas(Via("A", 1, 0), Via("B", 1, 0.01))).Message);
            Assert.Contains("tres", Assert.Throws<ArgumentException>(() => Interseccion.Ramas(Via("A", 1, 0, atras: false), Via("B", 0, 1, atras: false))).Message);
        }

        [Theory]
        [InlineData(15, 90)]
        [InlineData(9, 90)]
        [InlineData(20, 60)]
        [InlineData(30, 120)]
        public void TangenteCircularEsRPorTanDeMedioDelta(double r, double giro)
        {
            double d = giro * Math.PI / 180;
            Assert.Equal(r * Math.Tan(d / 2), Interseccion.TangenteCurvaCompuesta(r, r, 0, d), 9);
        }

        [Fact]
        public void TresCentrosDesplazaLaCurvaYAlargaLaTangente()
        {
            // DG-2018, Tabla 502.02: VP, 90°, 36-12-36 con 0.60 m
            var e = Interseccion.Esquinas(new V2(0, 0), Interseccion.Ramas(Via("Eje 1", 1, 0, 1000), Via("Eje 2", 0, 1, 50)))
                                .Single(x => x.Entrada.Eje == "Eje 1" && x.Entrada.Sentido == 1);
            Interseccion.AplicarRadios(e, new V2(0, 0), new Interseccion.Radios { RadioExtremo = 36, RadioCentral = 12, Desplazamiento = 0.6 });
            double alfa = Math.Acos(1 - 0.6 / 24);
            Assert.Equal(alfa * 180 / Math.PI, e.AnguloExtremo, 9);
            Assert.Equal(36 * alfa, e.LongitudExtremo, 9);
            Assert.Equal(12 * (Math.PI / 2 - 2 * alfa), e.LongitudCentral, 9);
            // la tangente de los tres centros es la del arco central de 12 m desplazado 0.6 m más el avance de los extremos:
            // T = (R2 + p)·tan(Δ/2) + (R1 − R2)·sen α (fórmula cerrada de la curva compuesta simétrica)
            double tCerrada = (12 + 0.6) * Math.Tan(Math.PI / 4) + 24 * Math.Sin(alfa);
            Assert.Equal(tCerrada, e.Tangente, 9);
            Assert.True(e.Tangente > 12);
            // conexiones: en Eje 1 a la izquierda (−3.6) y adelante; en Eje 2 a la derecha (+3.6) y adelante
            Assert.Equal(1000 + 3.6 + e.Tangente, e.ConexionEntrada.Progresiva, 9);
            Assert.Equal(-3.6, e.ConexionEntrada.Desplazamiento, 9);
            Assert.Equal(50 + 3.6 + e.Tangente, e.ConexionSalida.Progresiva, 9);
            Assert.Equal(3.6, e.ConexionSalida.Desplazamiento, 9);
        }

        [Fact]
        public void ConexionesHaciaAtrasRestanProgresiva()
        {
            var e = Interseccion.Esquinas(new V2(10, 20), Interseccion.Ramas(Via("Eje 1", 1, 0, 1000), Via("Eje 2", 0, 1, 50)))
                                .Single(x => x.Entrada.Eje == "Eje 2" && x.Entrada.Sentido == 1);   // +y → −x
            Interseccion.AplicarRadios(e, new V2(10, 20), new Interseccion.Radios { Radio = 15 });
            Assert.Equal(15.0, e.Tangente, 9);
            Assert.Equal(15 * Math.PI / 2, e.Longitud, 9);
            Assert.Equal(50 + 3.6 + 15, e.ConexionEntrada.Progresiva, 9);
            Assert.Equal(-3.6, e.ConexionEntrada.Desplazamiento, 9);          // a la izquierda de Eje 2
            Assert.Equal("Eje 1", e.ConexionSalida.Eje);
            Assert.Equal(1000 - 3.6 - 15, e.ConexionSalida.Progresiva, 9);
            Assert.Equal(-3.6, e.ConexionSalida.Desplazamiento, 9);           // +y está a la izquierda de Eje 1
        }

        [Fact]
        public void TresCentrosQueNoCabenOMalDefinidosSeRechazan()
        {
            var e = Interseccion.Esquinas(new V2(0, 0), Interseccion.Ramas(Via("A", 1, 0), Via("B", Math.Cos(Math.PI * 25 / 180), Math.Sin(Math.PI * 25 / 180))))
                                .OrderBy(x => x.AnguloGiro).First();   // giro de 25°
            Assert.Contains("no caben", Assert.Throws<ArgumentException>(() => Interseccion.AplicarRadios(e, new V2(0, 0), new Interseccion.Radios { RadioExtremo = 55, RadioCentral = 18, Desplazamiento = 1.8 })).Message);
            Assert.Contains("mayor que el central", Assert.Throws<ArgumentException>(() => Interseccion.AplicarRadios(e, new V2(0, 0), new Interseccion.Radios { RadioExtremo = 10, RadioCentral = 18, Desplazamiento = 1 })).Message);
            Assert.Contains("desplazamiento", Assert.Throws<ArgumentException>(() => Interseccion.AplicarRadios(e, new V2(0, 0), new Interseccion.Radios { RadioExtremo = 30, RadioCentral = 10 })).Message);
            Assert.Throws<ArgumentException>(() => Interseccion.AplicarRadios(e, new V2(0, 0), new Interseccion.Radios()));
            Interseccion.AplicarRadios(e, new V2(0, 0), new Interseccion.Radios { Radio = 60 });  // Tabla 502.02: 25°, VA, 60 m
            Assert.Equal(60 * Math.Tan(25 * Math.PI / 360), e.Tangente, 9);
        }

        [Fact]
        public void TrianguloDeVisibilidadSobreLasRamas()
        {
            var e = Interseccion.Esquinas(new V2(0, 0), Interseccion.Ramas(Via("A", 1, 0), Via("B", 0, 1))).Single(x => x.Entrada.Eje == "A" && x.Entrada.Sentido == 1);
            var (a, b) = Interseccion.Triangulo(e, new V2(0, 0), 85, 50);
            Assert.Equal(85, a.X, 9); Assert.Equal(0, a.Y, 9);
            Assert.Equal(0, b.X, 9); Assert.Equal(50, b.Y, 9);
        }

        [Fact]
        public void TipoDeCurvaDelEnumeradoPorNombre()
        {
            var n = new[] { "Arc", "SpiralCurveSpiral", "CCC" };
            Assert.Equal("Arc", Interseccion.ElegirTipoCurva(n, false));
            Assert.Equal("CCC", Interseccion.ElegirTipoCurva(n, true));
            Assert.Equal("ThreeCenteredCurve", Interseccion.ElegirTipoCurva(new[] { "SimpleCurve", "ThreeCenteredCurve", "SCS" }, true));
            Assert.Equal("SimpleCurve", Interseccion.ElegirTipoCurva(new[] { "SimpleCurve", "ThreeCenteredCurve", "SCS" }, false));
            Assert.Equal("CCC", Interseccion.ElegirTipoCurva(n, false, "ccc"));   // forzado manda
            Assert.Contains("Valores: A, B", Assert.Throws<ArgumentException>(() => Interseccion.ElegirTipoCurva(new[] { "A", "B" }, false)).Message);
            Assert.Contains("no es un valor", Assert.Throws<ArgumentException>(() => Interseccion.ElegirTipoCurva(n, false, "Otro")).Message);
            Assert.Contains("encajan", Assert.Throws<ArgumentException>(() => Interseccion.ElegirTipoCurva(new[] { "Arc", "CircularCurve" }, false)).Message);
        }

        [Fact]
        public void TresCurvasEnElNombreEsTresCentros()
        {
            // auditoría 1.27.0, I3: «CurveCurveCurve» no contiene CCC ni Compound ni Three
            var n = new[] { "Curve", "CurveCurveCurve", "SpiralCurveSpiral" };
            Assert.Equal("Curve", Interseccion.ElegirTipoCurva(n, false));
            Assert.Equal("CurveCurveCurve", Interseccion.ElegirTipoCurva(n, true));
        }

        [Fact]
        public void ConvencionesDelDesplazamiento()
        {
            // auditoría 1.27.0, I5: el signo de OffsetIn/OffsetOut puede ir por progresivas, por circulación o sin signo
            var e = Interseccion.Esquinas(new V2(0, 0), Interseccion.Ramas(Via("A", 1, 0), Via("B", 0, 1)))
                                .Single(x => x.Entrada.Eje == "A" && x.Entrada.Sentido == 1);
            Interseccion.AplicarRadios(e, new V2(0, 0), new Interseccion.Radios { Radio = 15 });
            Assert.Equal((-3.6, 3.6), Interseccion.DesplazamientosApi(e, "progresivas"));
            // la entrada se recorre hacia atrás (contra las progresivas de A): su izquierda es la derecha de A
            Assert.Equal((3.6, 3.6), Interseccion.DesplazamientosApi(e, "circulacion"));
            Assert.Equal((3.6, 3.6), Interseccion.DesplazamientosApi(e, "sin_signo"));
            Assert.Throws<ArgumentException>(() => Interseccion.DesplazamientosApi(e, "otra"));
        }

        [Fact]
        public void PorDefectoSinSignoYSolapeMayorQueCero()
        {
            // VALIDACION_129, paso 0 (06/12/2026): con 'progresivas' el acuerdo salía del lado contrario; sin signo, en su
            // esquina. Y Civil 3D rechaza ConnectionOverlapLengthIn = 0.
            Assert.Equal("sin_signo", Interseccion.ConvencionPorDefecto);
            Assert.Contains(Interseccion.ConvencionPorDefecto, Interseccion.Convenciones);
            Assert.True(Interseccion.SolapeConexion > 0);
            var e = Interseccion.Esquinas(new V2(0, 0), Interseccion.Ramas(Via("A", 1, 0), Via("B", 0, 1)))
                                .Single(x => x.Entrada.Eje == "A" && x.Entrada.Sentido == -1);
            Interseccion.AplicarRadios(e, new V2(0, 0), new Interseccion.Radios { Radio = 15 });
            var (dIn, dOut) = Interseccion.DesplazamientosApi(e, null);
            Assert.True(dIn > 0 && dOut > 0);
            Assert.Equal(Interseccion.DesplazamientosApi(e, "circulacion"), (dIn, dOut));
        }

        [Fact]
        public void GiroRealConLasDireccionesEnLasConexiones()
        {
            // C1: con un eje curvo, el giro entre las direcciones en los puntos de tangencia no es el del cruce
            Assert.Equal(90.0, Interseccion.AnguloGiro(new V2(1, 0), new V2(0, 1)), 9);
            double a = 97.9 * Math.PI / 180;
            Assert.Equal(180 - 97.9, Interseccion.AnguloGiro(new V2(1, 0), new V2(Math.Cos(a), Math.Sin(a))), 9);
        }

        [Fact]
        public void PendientesDe502_12()
        {
            var p = Via("Eje 1", 1, 0);
            var s = Via("Eje 2", 0, 1);
            var ramas = Interseccion.Ramas(p, s);
            var haciaY = ramas.Single(r => r.Eje == "Eje 2" && r.Sentido == 1);
            var haciaMenosY = ramas.Single(r => r.Eje == "Eje 2" && r.Sentido == -1);
            // en un cruce recto la pendiente longitudinal de la principal no cuenta; el bombeo baja hacia los dos lados
            var (c1, s1) = Interseccion.Pendientes502_12(p, 0.03, 0.02, haciaY, 0.05);
            Assert.Equal(-0.02, c1, 9); Assert.Equal(0.05, s1, 9);
            var (c2, s2) = Interseccion.Pendientes502_12(p, 0.03, 0.02, haciaMenosY, 0.05);
            Assert.Equal(-0.02, c2, 9); Assert.Equal(-0.05, s2, 9);
            // esviado 60°: entra la componente longitudinal
            double a = 60 * Math.PI / 180;
            var s60 = Via("Eje 2", Math.Cos(a), Math.Sin(a));
            var r60 = Interseccion.Ramas(p, s60).Single(r => r.Eje == "Eje 2" && r.Sentido == 1);
            var (c3, _) = Interseccion.Pendientes502_12(p, 0.03, 0.02, r60, 0);
            Assert.Equal(0.03 * 0.5 - 0.02 * Math.Sin(a), c3, 9);
        }
    }
}
