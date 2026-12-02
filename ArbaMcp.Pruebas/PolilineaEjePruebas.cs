using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using ArbaMcp.Nucleo;
using Xunit;

namespace ArbaMcp.Pruebas
{
    /// <summary>Herramienta polilinea (1.26.0, B-5.1): lógica sin Civil 3D de ArbaMcp.Nucleo.PolilineaEje.</summary>
    public class PolilineaEjePruebas
    {
        private static JsonElement J(string json)
        {
            using (var d = JsonDocument.Parse(json)) return d.RootElement.Clone();
        }

        private static readonly string[] Segmentos =
        {
            "LeftOutShoulderCrossSlope", "LeftOutLaneCrossSlope", "LeftInLaneCrossSlope", "LeftInShoulderCrossSlope",
            "RightInShoulderCrossSlope", "RightInLaneCrossSlope", "RightOutLaneCrossSlope", "RightOutShoulderCrossSlope"
        };

        private static EstacionLeida Est(double pk, string tipo, params (string seg, double pct)[] p)
        {
            var e = new EstacionLeida { Progresiva = pk, Tipo = tipo };
            foreach (var (seg, pct) in p) e.Pendientes[seg] = pct;
            return e;
        }

        // ------------------------------------------------------------------ argumentos
        [Fact]
        public void AccionTipoYCotaSeNormalizanYLosValoresDesconocidosSonError()
        {
            Assert.Equal("vertices", PolilineaEje.Accion(" Vertices "));
            Assert.Equal("desde_eje", PolilineaEje.Accion("desde-eje"));
            Assert.Contains("desde_eje", Assert.Throws<ArgumentException>(() => PolilineaEje.Accion("borrar")).Message);
            Assert.Equal("3d", PolilineaEje.Tipo("3D"));
            Assert.Null(PolilineaEje.Tipo(" "));
            Assert.Throws<ArgumentException>(() => PolilineaEje.Tipo("lw"));
            Assert.Equal("rasante", PolilineaEje.ModoCota("Rasante"));
            Assert.Contains("necesita 'cota'", Assert.Throws<ArgumentException>(() => PolilineaEje.ModoCota(null)).Message);
            Assert.Throws<ArgumentException>(() => PolilineaEje.ModoCota("terreno"));
        }

        [Fact]
        public void LaCapaPorDefectoEsPropiaYLosCaracteresProhibidosSeRechazan()
        {
            Assert.Equal(PolilineaEje.CapaPorDefecto, PolilineaEje.Capa(null));
            Assert.Equal("MCP_POLILINEAS", PolilineaEje.Capa("  "));
            Assert.Equal("Bordes berma", PolilineaEje.Capa(" Bordes berma "));
            Assert.Contains("'*'", Assert.Throws<ArgumentException>(() => PolilineaEje.Capa("Borde*1")).Message);
            Assert.Throws<ArgumentException>(() => PolilineaEje.Capa(new string('a', 256)));
        }

        [Fact]
        public void VerticesAceptaListasConYSinZTextoJsonYObjetos()
        {
            var o = PolilineaEje.LeerOpcionesVertices(J("{\"vertices\": [[0, 0], [10, 0], [10, 5]], \"cerrada\": true, \"capa\": \"Contornos\"}"));
            Assert.False(o.ConZ);
            Assert.True(o.Cerrada);
            Assert.Equal("Contornos", o.Capa);
            Assert.Equal(3, o.Puntos.Count);

            var t = PolilineaEje.LeerOpcionesVertices(J("{\"vertices\": \"[[0, 0, 100], [10, 0, 101.5]]\"}"));
            Assert.True(t.ConZ);
            Assert.Equal(101.5, t.Puntos[1].Z);

            var ob = PolilineaEje.LeerOpcionesVertices(J("{\"vertices\": [{\"x\": 1, \"y\": 2, \"z\": 3}, {\"x\": 4, \"y\": 5, \"z\": 6}]}"));
            Assert.True(ob.ConZ);
            Assert.Equal(4, ob.Puntos[1].X);
        }

        [Fact]
        public void VerticesRechazaMezclasPuntosMalosYParametrosDeDesdeEje()
        {
            Assert.Contains("mezclan", Assert.Throws<ArgumentException>(() => PolilineaEje.LeerOpcionesVertices(J("{\"vertices\": [[0, 0], [1, 1, 2]]}"))).Message);
            Assert.Contains("al menos 2", Assert.Throws<ArgumentException>(() => PolilineaEje.LeerOpcionesVertices(J("{\"vertices\": [[0, 0]]}"))).Message);
            Assert.Contains("vértice 2", Assert.Throws<ArgumentException>(() => PolilineaEje.LeerOpcionesVertices(J("{\"vertices\": [[0, 0], [1]]}"))).Message);
            Assert.Contains("necesita 'vertices'", Assert.Throws<ArgumentException>(() => PolilineaEje.LeerOpcionesVertices(J("{}"))).Message);
            Assert.Contains("desde_eje", Assert.Throws<ArgumentException>(() => PolilineaEje.LeerOpcionesVertices(J("{\"vertices\": [[0, 0], [1, 1]], \"eje\": \"Eje 1\"}"))).Message);
        }

        [Fact]
        public void PlanificarVerticesEligeElTipoYLaElevacion()
        {
            var avisos = new List<string>();
            var sinZ = PolilineaEje.PlanificarVertices(PolilineaEje.LeerOpcionesVertices(J("{\"vertices\": [[0, 0], [3, 4]]}")), avisos);
            Assert.Equal("2d", sinZ.Tipo);
            Assert.Equal(0, sinZ.Elevacion);
            Assert.Equal(5, sinZ.Longitud, 9);
            Assert.Empty(avisos);

            var conZ = PolilineaEje.PlanificarVertices(PolilineaEje.LeerOpcionesVertices(J("{\"vertices\": [[0, 0, 0], [3, 4, 12]]}")), avisos);
            Assert.Equal("3d", conZ.Tipo);
            Assert.Equal(13, conZ.Longitud, 9);

            // 2D con la misma z en todos: esa es la elevación
            var comun = PolilineaEje.PlanificarVertices(PolilineaEje.LeerOpcionesVertices(J("{\"vertices\": [[0, 0, 50], [3, 4, 50]], \"tipo\": \"2d\"}")), avisos);
            Assert.Equal(50, comun.Elevacion);
            Assert.All(comun.Puntos, p => Assert.Equal(50, p.Z));
            Assert.Equal(5, comun.Longitud, 9);
            Assert.Empty(avisos);

            // 2D con z distintas: error sin elevacion, aviso con elevacion
            Assert.Contains("tipo '3d'", Assert.Throws<ArgumentException>(() => PolilineaEje.PlanificarVertices(PolilineaEje.LeerOpcionesVertices(J("{\"vertices\": [[0, 0, 50], [3, 4, 51]], \"tipo\": \"2d\"}")), new List<string>())).Message);
            var conElev = PolilineaEje.PlanificarVertices(PolilineaEje.LeerOpcionesVertices(J("{\"vertices\": [[0, 0, 50], [3, 4, 51]], \"tipo\": \"2d\", \"elevacion\": 20}")), avisos);
            Assert.Equal(20, conElev.Elevacion);
            Assert.Contains(avisos, a => a.Contains("se ignoran las z"));

            // 3D sin z: todos a 'elevacion', con aviso
            avisos.Clear();
            var tresD = PolilineaEje.PlanificarVertices(PolilineaEje.LeerOpcionesVertices(J("{\"vertices\": [[0, 0], [3, 4]], \"tipo\": \"3d\", \"elevacion\": 7}")), avisos);
            Assert.Equal("3d", tresD.Tipo);
            Assert.All(tresD.Puntos, p => Assert.Equal(7, p.Z));
            Assert.Contains(avisos, a => a.Contains("no traen z"));
        }

        [Fact]
        public void PlanificarVerticesCerradaQuitaElUltimoRepetidoYExigeTresVertices()
        {
            var avisos = new List<string>();
            var p = PolilineaEje.PlanificarVertices(PolilineaEje.LeerOpcionesVertices(J("{\"vertices\": [[0, 0], [10, 0], [10, 10], [0, 10], [0, 0]], \"cerrada\": true}")), avisos);
            Assert.Equal(4, p.Puntos.Count);
            Assert.True(p.Cerrada);
            Assert.Equal(40, p.Longitud, 9);   // el tramo de cierre cuenta
            Assert.Contains(avisos, a => a.Contains("repite el primero"));

            Assert.Contains("al menos 3", Assert.Throws<ArgumentException>(() => PolilineaEje.PlanificarVertices(PolilineaEje.LeerOpcionesVertices(J("{\"vertices\": [[0, 0], [10, 0]], \"cerrada\": true}")), new List<string>())).Message);
            Assert.Contains("mismo punto", Assert.Throws<ArgumentException>(() => PolilineaEje.PlanificarVertices(PolilineaEje.LeerOpcionesVertices(J("{\"vertices\": [[0, 0], [0, 0], [1, 1]]}")), new List<string>())).Message);
            // en 2D, dos vértices que solo difieren en z son el mismo punto en planta
            Assert.Contains("en planta", Assert.Throws<ArgumentException>(() => PolilineaEje.PlanificarVertices(PolilineaEje.LeerOpcionesVertices(J("{\"vertices\": [[0, 0, 1], [0, 0, 2], [1, 1, 2]], \"tipo\": \"2d\", \"elevacion\": 0}")), new List<string>())).Message);
        }

        [Fact]
        public void DesdeEjeLeeLasOpcionesYRechazaCombinacionesSinSentido()
        {
            var o = PolilineaEje.LeerOpcionesDesdeEje(J("{\"eje\": \"Eje 1\", \"desplazamiento\": -8.4, \"desde\": 100, \"hasta\": 300, \"paso\": 0.25, \"cota\": \"rasante\", \"perfil\": \"Rasante 1\", \"peralte\": true, \"progresivas_extra\": \"[150.5, 220]\"}"));
            Assert.Equal("Eje 1", o.Eje);
            Assert.Equal(-8.4, o.Desplazamiento);
            Assert.Equal(0.25, o.Paso);
            Assert.True(o.Peralte);
            Assert.Equal(new[] { 150.5, 220 }, o.ProgresivasExtra);
            Assert.Equal(PolilineaEje.CapaPorDefecto, o.Capa);

            var def = PolilineaEje.LeerOpcionesDesdeEje(J("{\"eje\": \"Eje 1\", \"cota\": \"superficie\", \"superficie\": \"Terreno\", \"progresivas_extra\": \"10; 20,5\"}"));
            Assert.Equal(1.0, def.Paso);
            Assert.Null(def.Desde);
            Assert.Equal(new[] { 10, 20.5 }, def.ProgresivasExtra);

            void Error(string json, string texto) => Assert.Contains(texto, Assert.Throws<ArgumentException>(() => PolilineaEje.LeerOpcionesDesdeEje(J(json))).Message);
            Error("{\"cota\": \"rasante\", \"perfil\": \"R\"}", "'eje'");
            Error("{\"eje\": \"E\"}", "necesita 'cota'");
            Error("{\"eje\": \"E\", \"cota\": \"superficie\"}", "necesita 'superficie'");
            Error("{\"eje\": \"E\", \"cota\": \"rasante\"}", "necesita 'perfil'");
            Error("{\"eje\": \"E\", \"cota\": \"constante\"}", "necesita 'valor_cota'");
            Error("{\"eje\": \"E\", \"cota\": \"rasante\", \"perfil\": \"R\", \"peralte\": true, \"pendiente_transversal\": -2}", "no los dos");
            Error("{\"eje\": \"E\", \"cota\": \"superficie\", \"superficie\": \"T\", \"peralte\": true}", "solo valen con cota = rasante");
            Error("{\"eje\": \"E\", \"cota\": \"rasante\", \"perfil\": \"R\", \"segmento\": \"LeftOutLaneCrossSlope\"}", "solo vale con peralte");
            Error("{\"eje\": \"E\", \"cota\": \"constante\", \"valor_cota\": 10, \"paso\": 0.05}", "mínimo");
            Error("{\"eje\": \"E\", \"cota\": \"constante\", \"valor_cota\": 10, \"cerrada\": true}", "abierta");
            Error("{\"eje\": \"E\", \"cota\": \"constante\", \"valor_cota\": 10, \"tipo\": \"2d\"}", "polilínea 3D");
            Error("{\"eje\": \"E\", \"cota\": \"constante\", \"valor_cota\": 10, \"desde\": 50, \"hasta\": 50}", "mayor que 'desde'");
            Error("{\"eje\": \"E\", \"cota\": \"constante\", \"valor_cota\": 10, \"superficie\": \"T\"}", "solo vale con cota = superficie");
            Error("{\"eje\": \"E\", \"cota\": \"constante\", \"valor_cota\": 10, \"progresivas_extra\": \"[1, \\\"a\\\"]\"}", "lista de números");
            Error("{\"eje\": \"E\", \"cota\": \"constante\", \"valor_cota\": 10, \"elevacion\": 3}", "acción vertices");
        }

        // ------------------------------------------------------------------ progresivas
        [Fact]
        public void RangoPorDefectoEsElEjeEnteroYSeAjustaHastaUnMilimetro()
        {
            Assert.Equal((0.0, 500.0), PolilineaEje.Rango(null, null, 0, 500, "Eje 1"));
            Assert.Equal((0.0, 500.0), PolilineaEje.Rango(-0.0005, 500.0008, 0, 500, "Eje 1"));
            Assert.Contains("0+500.000", Assert.Throws<ArgumentException>(() => PolilineaEje.Rango(10, 501, 0, 500, "Eje 1")).Message);
            Assert.Contains("'desde'", Assert.Throws<ArgumentException>(() => PolilineaEje.Rango(-5, null, 0, 500, "Eje 1")).Message);
            Assert.Throws<ArgumentException>(() => PolilineaEje.Rango(500, null, 0, 500, "Eje 1"));
        }

        [Fact]
        public void ProgresivasCadaPasoConLosExtremosLasExtraYLasCriticasEnOrdenYSinRepetir()
        {
            var avisos = new List<string>();
            Assert.Equal(new[] { 0.0, 1, 2, 3, 4, 5 }, PolilineaEje.Progresivas(0, 5, 1, null, null, avisos));
            Assert.Equal(new[] { 0.0, 2, 4, 5.5 }, PolilineaEje.Progresivas(0, 5.5, 2, null, null, avisos));
            // la malla empieza en 'desde'
            Assert.Equal(new[] { 12.3, 13.3, 14 }, PolilineaEje.Progresivas(12.3, 14, 1, null, null, avisos).Select(x => Math.Round(x, 6)));
            Assert.Empty(avisos);

            var r = PolilineaEje.Progresivas(100, 110, 2.5, new[] { 103.0, 120, 95 }, new[] { 101.2, 105.0004, 99, 110, 107.5 }, avisos);
            Assert.Equal(new[] { 100, 101.2, 102.5, 103, 105.0004, 107.5, 110 }, r);
            Assert.Contains(avisos, a => a.Contains("fuera del rango") && a.Contains("120") && a.Contains("95"));
            Assert.True(r.Zip(r.Skip(1), (a, b) => b > a).All(x => x), "en orden y sin repetir");

            // una extra a menos de 1 mm de un extremo se ajusta y no duplica el extremo
            Assert.Equal(new[] { 0.0, 5 }, PolilineaEje.Progresivas(0, 5, 5, new[] { 5.0004 }, null, avisos));
        }

        [Fact]
        public void ProgresivasCompruebaPasoMinimoYMaximoDeVertices()
        {
            Assert.Contains("mínimo", Assert.Throws<ArgumentException>(() => PolilineaEje.Progresivas(0, 10, 0.01, null, null, new List<string>())).Message);
            var ex = Assert.Throws<ArgumentException>(() => PolilineaEje.Progresivas(0, 10000, 0.1, null, null, new List<string>()));
            Assert.Contains(PolilineaEje.MaximoVertices.ToString(), ex.Message);
            Assert.Contains("paso mayor", ex.Message);
            Assert.Equal(PolilineaEje.MaximoVertices, PolilineaEje.Progresivas(0, 9999.9, 0.1, null, null, new List<string>()).Count);
        }

        // ------------------------------------------------------------------ peralte
        [Fact]
        public void EstacionesDelPeralteJuntanCurvasYEjeEnOrdenYAvisanSiDifieren()
        {
            var p = new PeralteLeido { Alineamiento = "Eje 1" };
            var c = new CurvaLeida { Nombre = "Curva.1" };
            c.Estaciones.Add(Est(140, "EndNormalCrown", ("LeftOutLaneCrossSlope", -2), ("RightOutLaneCrossSlope", -2)));
            c.Estaciones.Add(Est(180, "BeginFullSuper", ("LeftOutLaneCrossSlope", 6), ("RightOutLaneCrossSlope", -6)));
            c.Estaciones.Add(Est(120, "BeginNormalCrown", ("LeftOutLaneCrossSlope", -2), ("RightOutLaneCrossSlope", -2)));
            p.Curvas.Add(c);
            p.EstacionesDelEje.Add(Est(0, "BeginAlignment", ("LeftOutLaneCrossSlope", 0), ("RightOutLaneCrossSlope", 0)));
            p.EstacionesDelEje.Add(Est(180.0004, "BeginFullSuper", ("LeftOutLaneCrossSlope", 5), ("LeftInLaneCrossSlope", 6)));
            var avisos = new List<string>();
            var e = PolilineaEje.EstacionesDelPeralte(p, avisos);
            Assert.Equal(new[] { 0.0, 120, 140, 180 }, e.Select(x => x.Progresiva));
            Assert.Equal(6, e[3].Pendientes["LeftOutLaneCrossSlope"]);   // la de la curva manda
            Assert.Equal(6, e[3].Pendientes["LeftInLaneCrossSlope"]);    // el segmento que faltaba se completa
            Assert.Single(avisos);
            Assert.Contains("LeftOutLaneCrossSlope", avisos[0]);
            Assert.Empty(PolilineaEje.EstacionesDelPeralte(null, avisos));
        }

        [Fact]
        public void ElSegmentoSeEligePorElLadoOSePideConElNombreDelEnumerado()
        {
            Assert.Equal("LeftOutLaneCrossSlope", PolilineaEje.ElegirSegmento(null, -8.4, Segmentos));
            Assert.Equal("RightOutLaneCrossSlope", PolilineaEje.ElegirSegmento(null, 3.6, Segmentos));
            Assert.Null(PolilineaEje.ElegirSegmento(null, 0, Segmentos));
            Assert.Equal("LeftOutShoulderCrossSlope", PolilineaEje.ElegirSegmento("leftoutshouldercrossslope", -8.4, Segmentos));
            Assert.Contains("listar_peralte", Assert.Throws<ArgumentException>(() => PolilineaEje.ElegirSegmento("Izquierda", -1, Segmentos)).Message);
            // sin carril exterior, el primer carril del lado; sin carriles, hay que pedirlo
            Assert.Equal("LeftInLaneCrossSlope", PolilineaEje.ElegirSegmento(null, -1, new[] { "LeftInLaneCrossSlope", "RightInLaneCrossSlope" }));
            Assert.Contains("indica 'segmento'", Assert.Throws<ArgumentException>(() => PolilineaEje.ElegirSegmento(null, -1, new[] { "LeftOutShoulderCrossSlope" })).Message);
            Assert.NotNull(PolilineaEje.AvisoLado("RightOutLaneCrossSlope", -8.4));
            Assert.Null(PolilineaEje.AvisoLado("LeftOutLaneCrossSlope", -8.4));
            Assert.Null(PolilineaEje.AvisoLado("RightOutLaneCrossSlope", 0));
        }

        [Fact]
        public void LaPendienteSeInterpolaLinealmenteEntreProgresivasCriticas()
        {
            var est = new List<EstacionLeida>
            {
                Est(0, "BeginAlignment", ("LeftOutLaneCrossSlope", -2)),
                Est(120, "EndNormalCrown", ("LeftOutLaneCrossSlope", -2)),
                Est(140, "LevelCrown", ("RightOutLaneCrossSlope", 0)),   // sin el segmento izquierdo: no cuenta
                Est(160, "BeginFullSuper", ("LeftOutLaneCrossSlope", 6)),
                Est(300, "EndFullSuper", ("LeftOutLaneCrossSlope", 6)),
            };
            var t = PolilineaEje.Tabla(est, "LeftOutLaneCrossSlope");
            Assert.Equal(4, t.Count);
            Assert.Equal(-2, t.En(-10));     // antes de la primera: la del extremo
            Assert.Equal(-2, t.En(60));
            Assert.Equal(-2, t.En(120));
            Assert.Equal(2, t.En(140).Value, 9);   // mitad de -2 → 6
            Assert.Equal(4, t.En(150).Value, 9);
            Assert.Equal(6, t.En(300));
            Assert.Equal(6, t.En(500));      // después de la última: la del extremo
            Assert.Null(PolilineaEje.Tabla(est, "LeftInLaneCrossSlope").En(10));
        }

        [Fact]
        public void LaCotaEsRasanteMasPendientePorElDesplazamientoAbsoluto()
        {
            Assert.Equal(99.832, PolilineaEje.CotaConPendiente(100, -2, -8.4), 9);
            Assert.Equal(100.504, PolilineaEje.CotaConPendiente(100, 6, -8.4), 9);
            Assert.Equal(100.504, PolilineaEje.CotaConPendiente(100, 6, 8.4), 9);
            Assert.Equal(100, PolilineaEje.CotaConPendiente(100, null, 8.4));
        }

        // ------------------------------------------------------------------ sin cota, relectura, muestra
        [Fact]
        public void ElErrorSinCotaCitaLosPrimerosPkYCuantosMas()
        {
            var pks = Enumerable.Range(0, 14).Select(i => 100.0 + i).ToList();
            string m = PolilineaEje.ErrorSinCota(pks, "fuera de la superficie 'Terreno'");
            Assert.StartsWith("14 vértice(s) sin cota (fuera de la superficie 'Terreno')", m);
            Assert.Contains("0+100.000", m);
            Assert.Contains("0+109.000", m);
            Assert.DoesNotContain("0+110.000", m);
            Assert.Contains("y 4 más", m);
            Assert.Contains("omitir_sin_cota", m);
            Assert.StartsWith("Se omitieron 2", PolilineaEje.AvisoSinCota(new[] { 1.0, 2 }, "x"));
        }

        [Fact]
        public void LaRelecturaComparaPrimerYUltimoPuntoYLongitudAUnMilimetro()
        {
            var p = new PolilineaPrevista { Tipo = "3d", Puntos = { new Punto3(0, 0, 10), new Punto3(3, 4, 10), new Punto3(3, 4, 22) } };
            Assert.Equal(17, p.Longitud, 9);
            Assert.Empty(PolilineaEje.DiferenciasRelectura(p, new Punto3(0.0004, 0, 10), new Punto3(3, 4, 22.0009), 17.0008));
            var d = PolilineaEje.DiferenciasRelectura(p, new Punto3(0, 0, 10), new Punto3(3, 4, 22.01), 16.9);
            Assert.Equal(2, d.Count);
            Assert.Contains(d, x => x.StartsWith("último vértice"));
            Assert.Contains(d, x => x.StartsWith("longitud"));
            // en 2D la longitud es en planta
            var p2 = new PolilineaPrevista { Tipo = "2d", Puntos = { new Punto3(0, 0, 5), new Punto3(3, 4, 5) } };
            Assert.Equal(5, p2.Longitud, 9);
        }

        [Fact]
        public void LaMuestraIncluyePrimeroYUltimoSinRepetir()
        {
            Assert.Equal(new[] { 0, 1, 2 }, PolilineaEje.IndicesMuestra(3, 10));
            var i = PolilineaEje.IndicesMuestra(1001, 10);
            Assert.Equal(10, i.Count);
            Assert.Equal(0, i[0]);
            Assert.Equal(1000, i[9]);
            Assert.Equal(i.Distinct().Count(), i.Count);
            Assert.Empty(PolilineaEje.IndicesMuestra(0, 10));

            var p = new PolilineaPrevista { Tipo = "3d", Puntos = { new Punto3(1, 2, 3), new Punto3(4, 5, 6) }, Progresivas = { 100, 101.5 } };
            var m = PolilineaEje.Muestra(p);
            Assert.Equal(2, m.Count);
            Assert.Equal(101.5, m[1]["pk"]);
            Assert.Equal("0+101.500", m[1]["progresiva"]);
            Assert.False(PolilineaEje.Muestra(new PolilineaPrevista { Tipo = "2d", Puntos = { new Punto3(1, 2, 0), new Punto3(4, 5, 0) } })[0].ContainsKey("pk"));
        }

        [Fact]
        public void LaComparacionDelPeralteAvisaSiPasaDeLaTolerancia()
        {
            var avisos = new List<string>();
            var r = PolilineaEje.ResumenComparacion(new List<(double, double, double?, string)> { (100, -2, -2.01, null), (150, 4, 4.2, null), (160, 6, null, "Error: x") }, "LeftOutLaneCrossSlope", avisos);
            Assert.Equal(0.2, (double)r["diferencia_maxima"], 9);
            Assert.Single(avisos);
            Assert.Contains("0.2", avisos[0]);
            var filas = (List<Dictionary<string, object>>)r["puntos"];
            Assert.Equal("Error: x", filas[2]["error"]);

            avisos.Clear();
            PolilineaEje.ResumenComparacion(new List<(double, double, double?, string)> { (100, -2, -2.01, null) }, "LeftOutLaneCrossSlope", avisos);
            Assert.Empty(avisos);
            PolilineaEje.ResumenComparacion(new List<(double, double, double?, string)> { (100, -2, null, "MissingMethodException: no") }, "LeftOutLaneCrossSlope", avisos);
            Assert.Contains(avisos, a => a.Contains("MissingMethodException"));
        }
    }
}
