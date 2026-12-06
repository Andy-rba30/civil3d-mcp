using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using ArbaMcp.Nucleo;
using Xunit;

namespace ArbaMcp.Pruebas
{
    /// <summary>1.25.0, bloque A: pegado de superficies (A1) y varios objetivos en un parámetro (A2).</summary>
    public class BloqueAPruebas
    {
        private static JsonElement J(string json) { using (var d = JsonDocument.Parse(json)) return d.RootElement.Clone(); }

        public struct IdFalso { public string H; public override string ToString() => H; }
        public class OperacionPegarFalsa { public IdFalso PastedSurfaceIdX { get; set; } public string Description { get; set; } public int N { get; set; } }
        public class SurfaceOperation { public string SurfaceName { get; set; } }

        [Fact]
        public void PegadoReconoceElOrigenPorCualquierPropiedadDeId()
        {
            var op = PegadoSuperficie.Leer(new OperacionPegarFalsa { PastedSurfaceIdX = new IdFalso { H = "2AF" }, Description = "x" }, typeof(IdFalso), o => o.ToString());
            Assert.Equal("OperacionPegarFalsa", op.Tipo);
            Assert.Equal("2AF", op.Ids["PastedSurfaceIdX"]);
            Assert.True(PegadoSuperficie.EstaPegada(new[] { op }, "2af", null));
            Assert.False(PegadoSuperficie.EstaPegada(new[] { op }, "2B0", "Otra"));
        }

        [Fact]
        public void PegadoPorNombreSoloEnOperacionesDePegado()
        {
            var op = PegadoSuperficie.Leer(new SurfaceOperation { SurfaceName = " Terreno " }, typeof(IdFalso), o => o.ToString());
            Assert.False(PegadoSuperficie.EsPegado(op.Tipo));
            Assert.False(PegadoSuperficie.EstaPegada(new[] { op }, "1", "terreno"));   // revisión: sería un falso positivo
            var pegado = new PegadoSuperficie.Operacion { Tipo = "SurfaceOperationPasteSurface" };
            pegado.Textos["SurfaceName"] = "Terreno";
            Assert.True(PegadoSuperficie.EstaPegada(new[] { op, pegado }, "1", "terreno"));
        }

        [Fact]
        public void PegadoSinPropiedadQueLoNombreDecideElNumeroDeOperaciones()
        {
            var (p1, a1) = PegadoSuperficie.Decidir(true, false, 2, 3, 0, 0);
            Assert.True(p1); Assert.Contains("2 → 3", a1);
            var (p2, a2) = PegadoSuperficie.Decidir(true, false, 2, 2, 0, 0);
            Assert.False(p2); Assert.Null(a2);
            var (p3, a3) = PegadoSuperficie.Decidir(false, false, 0, 0, 0, 0);
            Assert.Null(p3); Assert.Contains("cota_superficie", a3);
            Assert.True(PegadoSuperficie.Decidir(true, true, 3, 3, 1, 1).pegada);
        }

        [Fact]
        public void ObjetivoAceptaListaJsonTextoDeListaONombre()
        {
            Assert.Equal(new[] { "Eje ramal", "Borde via" }, ObjetivosMultiples.LeerNombres(J("{\"o\":[\"Eje ramal\",\" Borde via \"]}"), "o"));
            Assert.Equal(new[] { "A", "B" }, ObjetivosMultiples.LeerNombres(J("{\"o\":\"[\\\"A\\\",\\\"B\\\"]\"}"), "o"));
            Assert.Equal(new[] { "Terreno" }, ObjetivosMultiples.LeerNombres(J("{\"o\":\"Terreno\"}"), "o"));
            Assert.Empty(ObjetivosMultiples.LeerNombres(J("{}"), "o"));
            Assert.Throws<ArgumentException>(() => ObjetivosMultiples.LeerNombres(J("{\"o\":[]}"), "o"));
            Assert.Throws<ArgumentException>(() => ObjetivosMultiples.LeerNombres(J("{\"o\":\"[\\\"A\\\"\"}"), "o"));
        }

        [Fact]
        public void CombinarSumaConAgregarYReemplazaSinEl()
        {
            var r = ObjetivosMultiples.Combinar(new[] { "X" }, new List<(bool, IEnumerable<string>)> { (true, new[] { "A" }), (true, new[] { "B", "A" }) });
            Assert.Equal(new[] { "X", "A", "B" }, r);
            var r2 = ObjetivosMultiples.Combinar(new[] { "X" }, new List<(bool, IEnumerable<string>)> { (false, new[] { "A" }), (true, new[] { "B" }) });
            Assert.Equal(new[] { "A", "B" }, r2);
            var r3 = ObjetivosMultiples.Combinar(new[] { "X" }, new List<(bool, IEnumerable<string>)> { (true, new[] { "A" }), (false, new[] { "C" }) });
            Assert.Equal(new[] { "C" }, r3);
        }

        [Fact]
        public void AgruparJuntaLosElementosDelMismoParametroEnOrden()
        {
            string k1 = ObjetivosMultiples.Clave("Eje 1", "R01", "Carril", "desplazamiento", null, "Width");
            string k2 = ObjetivosMultiples.Clave("eje 1", "r01", "carril", "desplazamiento", "", "width");
            Assert.Equal(k1, k2);
            var g = ObjetivosMultiples.Agrupar(new[] { k1, "otra", k2 });
            Assert.Equal(new[] { 0, 2 }, g[k1]);
            Assert.Equal(new[] { 1 }, g["otra"]);
            Assert.True(ObjetivosMultiples.EsNinguno(" Ninguno ")); Assert.False(ObjetivosMultiples.EsNinguno("Terreno"));
        }
    }
}

namespace ArbaMcp.Pruebas
{
    /// <summary>1.25.0, bloque A3: copiar_de, aviso de UseSuperelevation por defecto y error de LinkVertical.</summary>
    public class BloqueA3Pruebas
    {
        private static JsonElement J(string json) { using (var d = JsonDocument.Parse(json)) return d.RootElement.Clone(); }

        [Fact]
        public void CopiarDeNoCopiaElLadoNiLaVersion()
        {
            // Validación final de la 1.25.0: copiar la pieza izquierda en un carril derecho lo dejaba a la izquierda
            Assert.False(EnsamblajeCopia.SeCopia("Side"));
            Assert.False(EnsamblajeCopia.SeCopia("side"));
            Assert.False(EnsamblajeCopia.SeCopia("Version"));
            Assert.False(EnsamblajeCopia.SeCopia(null));
            Assert.True(EnsamblajeCopia.SeCopia("Width"));
            Assert.True(EnsamblajeCopia.SeCopia("UseSuperelevation"));
        }

        [Fact]
        public void EspejarPasaLasOpcionesDePeralteAlOtroLado()
        {
            Assert.Equal("RightLO", EnsamblajeCopia.EspejarOpcion("UseSuperelevation", "LeftLO", "izquierda", "derecha"));
            Assert.Equal("LeftLI", EnsamblajeCopia.EspejarOpcion("UseSuperelevationSlope", "RightLI", "derecha", "izquierda"));
            Assert.Equal("LeftLO", EnsamblajeCopia.EspejarOpcion("UseSuperelevation", "LeftLO", "izquierda", "izquierda"));
            Assert.Equal("None", EnsamblajeCopia.EspejarOpcion("UseSuperelevation", "None", "izquierda", "derecha"));
            Assert.Equal("LeftThing", EnsamblajeCopia.EspejarOpcion("Side", "LeftThing", "izquierda", "derecha"));
            Assert.True(EnsamblajeCopia.DependeDelLado("UseSuperelevation", "RightLO"));
            Assert.False(EnsamblajeCopia.DependeDelLado("UseSuperelevation", "None"));
        }

        [Fact]
        public void LeerPiezasAceptaCopiarDeYLoValida()
        {
            var l = Ensamblaje.LeerPiezas(J("[{\"id\":\"c\",\"clase\":\"Subassembly.LaneSuperelevationAOR\",\"lado\":\"derecha\",\"copiar_de\":{\"ensamblaje\":\"Via\",\"pieza\":\"Via - carril_i\"}}]"));
            Assert.Equal("Via", l[0].CopiarDe.Ensamblaje);
            Assert.Equal("Via - carril_i", l[0].CopiarDe.Pieza);
            Assert.Throws<ArgumentException>(() => Ensamblaje.LeerPiezas(J("[{\"id\":\"c\",\"clase\":\"X\",\"lado\":\"derecha\",\"copiar_de\":{\"ensamblaje\":\"Via\"}}]")));
            Assert.Throws<ArgumentException>(() => Ensamblaje.LeerPiezas(J("[{\"id\":\"c\",\"clase\":\"X\",\"lado\":\"derecha\",\"copiar_de\":\"Via\"}]")));
        }

        [Fact]
        public void AvisaDelCarrilConUseSuperelevationPorDefecto()
        {
            var pp = new PiezaPaleta { Clase = "Subassembly.LaneSuperelevationAOR" };
            pp.Parametros.Add(new ParametroPaleta { Clave = "UseSuperelevation", Tipo = "long", PorDefecto = 6, Opciones = { new OpcionPaleta { Nombre = "None", Valor = 6 } } });
            var p = Ensamblaje.LeerPiezas(J("[{\"id\":\"c\",\"clase\":\"Subassembly.LaneSuperelevationAOR\",\"lado\":\"izquierda\"}]"))[0];
            string av = EnsamblajeCopia.AvisoPeraltePorDefecto(p, pp);
            Assert.Contains("(None)", av); Assert.Contains("LeftLO", av);
            var pedido = Ensamblaje.LeerPiezas(J("[{\"id\":\"c\",\"clase\":\"Subassembly.LaneSuperelevationAOR\",\"lado\":\"izquierda\",\"parametros\":{\"usesuperelevation\":\"LeftLO\"}}]"))[0];
            Assert.Null(EnsamblajeCopia.AvisoPeraltePorDefecto(pedido, pp));
            var otra = Ensamblaje.LeerPiezas(J("[{\"id\":\"c\",\"clase\":\"Subassembly.BasicLane\",\"lado\":\"izquierda\"}]"))[0];
            Assert.Null(EnsamblajeCopia.AvisoPeraltePorDefecto(otra, pp));
        }

        [Fact]
        public void ElFalloDeLinkVerticalSugiereUnPkt()
        {
            string m = EnsamblajeCopia.MensajeFalloPieza("escalon", "Subassembly.LinkVertical", "engancharla en el eje (Assembly.AddSubassembly)", "Operation is not valid due to the current state of the object");
            Assert.Contains("engancharla en el eje", m); Assert.Contains("generar_pkt", m); Assert.EndsWith("Nada queda escrito.", m);
            string m2 = EnsamblajeCopia.MensajeFalloPieza("c", "Subassembly.BasicLane", "importarla", "otro error");
            Assert.DoesNotContain("generar_pkt", m2);
        }

        [Fact]
        public void ElFalloFueraDeUnaPiezaTambienDiceElPasoYSugiereUnPkt()
        {
            // Validación de la 1.25.0 (F7): LinkVertical (simular) dio el error genérico, sin paso ni sugerencia
            string m = EnsamblajeCopia.MensajeFalloEnsamblaje("releer las piezas importadas", "Operation is not valid due to the current state of the object",
                new[] { "Subassembly.BasicLane", "Subassembly.LinkVertical" });
            Assert.StartsWith("El ensamblaje falló al releer las piezas importadas:", m);
            Assert.Contains("Subassembly.LinkVertical", m); Assert.Contains("generar_pkt", m); Assert.EndsWith("Nada queda escrito.", m);
            Assert.DoesNotContain("generar_pkt", EnsamblajeCopia.MensajeFalloEnsamblaje("crear el ensamblaje", "otro error", new[] { "Subassembly.BasicLane" }));
            Assert.Contains("generar_pkt", EnsamblajeCopia.MensajeFalloEnsamblaje("crear el ensamblaje", "Operation is not valid due to the current state of the object", null));
        }

        [Fact]
        public void CopiarDeConDosPiezasIgualesPideElGrupo()
        {
            // Validación de la 1.25.0 (F8): las dos LaneSuperelevationAOR del ensamblaje; se tomaba la primera (la derecha)
            var piezas = new List<(string, string)> { ("Derecha", "LaneSuperelevationAOR"), ("Derecha", "ShoulderExtendSubbase"), ("Izquierda", "LaneSuperelevationAOR") };
            var sinGrupo = CopiaDePieza.Leer(J("{\"ensamblaje\":\"Ensamblaje 1\",\"pieza\":\"LaneSuperelevationAOR\"}"), "Pieza 'c'");
            var ex = Assert.Throws<ArgumentException>(() => sinGrupo.Elegir(piezas, "carril_i"));
            Assert.Contains("2 piezas llamadas 'LaneSuperelevationAOR'", ex.Message); Assert.Contains("\"grupo\"", ex.Message);
            var conGrupo = CopiaDePieza.Leer(J("{\"ensamblaje\":\"Ensamblaje 1\",\"pieza\":\"LaneSuperelevationAOR\",\"grupo\":\"izquierda\"}"), "Pieza 'c'");
            Assert.Equal(2, conGrupo.Elegir(piezas, "carril_i"));
            Assert.Equal(1, CopiaDePieza.Leer(J("{\"ensamblaje\":\"E\",\"pieza\":\"shoulderextendsubbase\"}"), "x").Elegir(piezas, "b"));
            Assert.Throws<ArgumentException>(() => CopiaDePieza.Leer(J("{\"ensamblaje\":\"E\",\"pieza\":\"LaneSuperelevationAOR\",\"grupo\":\"Centro\"}"), "x").Elegir(piezas, "b"));
            Assert.Throws<ArgumentException>(() => CopiaDePieza.Leer(J("{\"ensamblaje\":\"E\",\"pieza\":\"Otra\"}"), "x").Elegir(piezas, "b"));
        }
    }
}

namespace ArbaMcp.Pruebas
{
    /// <summary>1.25.0, bloques A4 (bordes que se actualizan) y A5 (peralte parcial).</summary>
    public class BloqueA4A5Pruebas
    {
        private static JsonElement J(string json) { using (var d = JsonDocument.Parse(json)) return d.RootElement.Clone(); }

        [Fact]
        public void ElMargenRecortaLaTransicionQueEmpiezaEnElInicioDelEje()
        {
            // Caso de obra: PC en 30,67 y transición de 30,67 → empezaba justo en el inicio del eje
            var l = BordesCalzada.Leer(J("[{\"borde\":\"izquierdo\",\"progresiva_inicial\":30.67,\"progresiva_final\":120,\"sobreancho\":0.6,\"longitud_transicion\":30.67}]"), 0, 500);
            var avisos = BordesMetadatos.AplicarMargen(l, 0, 500);
            Assert.Single(avisos);
            Assert.Equal(29.67, l[0].LongitudTransicion.Value, 6);
            Assert.Equal(1.0, l[0].InicioAddWidening, 6);
            Assert.Contains("escalón", avisos[0]);
        }

        [Fact]
        public void ElMargenTambienValeEnElFinalYNoTocaLoQueYaTieneSitio()
        {
            var l = BordesCalzada.Leer(J("[{\"borde\":\"derecho\",\"progresiva_inicial\":400,\"progresiva_final\":460,\"sobreancho\":0.6,\"longitud_transicion\":40}]"), 0, 500);
            var avisos = BordesMetadatos.AplicarMargen(l, 0, 500);
            Assert.Single(avisos);
            Assert.Equal(39, l[0].LongitudTransicion.Value, 6);
            var bien = BordesCalzada.Leer(J("[{\"borde\":\"derecho\",\"progresiva_inicial\":100,\"progresiva_final\":200,\"sobreancho\":0.6,\"longitud_transicion\":40}]"), 0, 500);
            Assert.Empty(BordesMetadatos.AplicarMargen(bien, 0, 500));
            Assert.Equal(40, bien[0].LongitudTransicion.Value);
        }

        [Fact]
        public void LosParametrosSeGuardanYSeLeenEnLaDescripcion()
        {
            string t = BordesMetadatos.Texto(new Dictionary<string, object> { ["desplazamiento"] = 3.6, ["firma_eje"] = "aaa", ["firma_peralte"] = "bbb" });
            Assert.StartsWith(BordesMetadatos.Marca, t);
            var g = BordesMetadatos.Leer(t);
            Assert.Equal(3.6, g.Value.GetProperty("desplazamiento").GetDouble());
            Assert.Null(BordesMetadatos.Leer("Borde hecho a mano"));
            Assert.Null(BordesMetadatos.Leer(BordesMetadatos.Marca + "{roto"));
            Assert.Equal((false, (string)null), BordesMetadatos.Comparar(g, "aaa", "bbb"));
            var (d, m) = BordesMetadatos.Comparar(g, "aaa", "ccc");
            Assert.True(d); Assert.Contains("peralte", m); Assert.DoesNotContain("geometría", m);
            Assert.Equal((null, null), BordesMetadatos.Comparar(null, "aaa", "bbb"));
        }

        [Fact]
        public void LaFirmaCambiaConLaGeometriaYNoConElRuidoDeRedondeo()
        {
            Assert.Equal(BordesMetadatos.Firma(new[] { 100.0, 220.0001 }), BordesMetadatos.Firma(new[] { 100.0, 220.00012 }));
            Assert.NotEqual(BordesMetadatos.Firma(new[] { 100.0, 220.0 }), BordesMetadatos.Firma(new[] { 100.0, 221.0 }));
            Assert.Equal(12, BordesMetadatos.Firma(new double[0]).Length);
        }

        private static PeralteLeido EjeConPeralteEnElPi1()
        {
            var p = new PeralteLeido { Alineamiento = "Eje 1" };
            var c1 = new CurvaLeida { Nombre = "Curva 1", Inicio = 80, Fin = 260 };
            c1.Estaciones.Add(new EstacionLeida { Progresiva = 90, Tipo = "EndNormalCrown" });
            c1.Estaciones.Add(new EstacionLeida { Progresiva = 250, Tipo = "BeginNormalCrown" });
            p.Curvas.Add(c1);
            p.Curvas.Add(new CurvaLeida { Nombre = "Curva 2", Inicio = 485.6637, Fin = 611.3274 });
            p.EstacionesDelEje.Add(new EstacionLeida { Progresiva = 0, Tipo = "BeginAlignment" });
            p.EstacionesDelEje.Add(new EstacionLeida { Progresiva = 831.3274, Tipo = "EndAlignment" });
            return p;
        }

        private static CurvaPeralte Curva(int pi, double pc, double pt, double ini, double fin)
        {
            var c = new CurvaPeralte { Pi = pi, ProgresivaPc = pc, ProgresivaPt = pt };
            c.Estaciones.Add(new EstacionPeralte { Progresiva = ini, Tipo = "EndNormalCrown" });
            c.Estaciones.Add(new EstacionPeralte { Progresiva = fin, Tipo = "BeginNormalCrown" });
            return c;
        }

        [Fact]
        public void PisEscribeSoloEnLasCurvasSinPeralteYAvisaDelSolape()
        {
            var actual = EjeConPeralteEnElPi1();
            var c2 = Curva(2, 485.6637, 611.3274, 440, 650);
            Assert.Empty(PeralteParcial.ComprobarPis(new[] { c2 }, new[] { 2 }, actual));
            var c2larga = Curva(2, 485.6637, 611.3274, 240, 650);
            Assert.Contains(PeralteParcial.ComprobarPis(new[] { c2larga }, new[] { 2 }, actual), a => a.Contains("pisa") && a.Contains("Curva 1"));
            var c1 = Curva(1, 100, 240, 60, 270);
            var ex = Assert.Throws<ArgumentException>(() => PeralteParcial.ComprobarPis(new[] { c1 }, new[] { 1 }, actual));
            Assert.Contains("ya tiene peralte", ex.Message); Assert.Contains("reemplazar", ex.Message);
            Assert.Throws<ArgumentException>(() => PeralteParcial.ComprobarPis(new[] { c2 }, new[] { 3 }, actual));
            Assert.Contains(PeralteParcial.ComprobarPis(new[] { c2 }, new[] { 2, 3 }, actual), a => a.Contains("PI 3"));
        }

        [Fact]
        public void ConPisElExtremoDeOtraCurvaNoSeToca()
        {
            var actual = EjeConPeralteEnElPi1();
            var c2 = Curva(2, 485.6637, 611.3274, 440, 650);
            var ext = new List<BombeoExtremo> { new BombeoExtremo { Extremo = "inicio" }, new BombeoExtremo { Extremo = "fin" } };
            var r = PeralteParcial.FiltrarExtremos(ext, new[] { c2 }, actual);
            Assert.Equal(new[] { "fin" }, r.Select(b => b.Extremo));
        }

        [Fact]
        public void LeerPisValidaLaLista()
        {
            Assert.Equal(new[] { 3, 4 }, PeralteParcial.LeerPis(J("[3,4,3]")));
            Assert.Null(PeralteParcial.LeerPis(default));
            Assert.Throws<ArgumentException>(() => PeralteParcial.LeerPis(J("[]")));
            Assert.Throws<ArgumentException>(() => PeralteParcial.LeerPis(J("[0]")));
            Assert.Throws<ArgumentException>(() => PeralteParcial.LeerPis(J("\"3\"")));
        }

        [Fact]
        public void ReemplazarVaciaYAsignaLaCurvaQueSeSolapa()
        {
            var vacio = PeralteParcial.TrasVaciar(EjeConPeralteEnElPi1());
            Assert.False(vacio.TienePeralte);
            Assert.Equal(2, vacio.Curvas.Count);
            Assert.Equal(2, vacio.EstacionesDelEje.Count);
            var c1 = Curva(1, 100, 240, 60, 270);
            PeralteParcial.AsignarCurvasPorSolape(new[] { c1 }, vacio);
            Assert.Equal("Curva 1", c1.CurvaExistente);
            PeralteParcial.ComprobarConfirmacion("Eje 1", " eje 1 ");
            Assert.Throws<ArgumentException>(() => PeralteParcial.ComprobarConfirmacion("Eje 1", null));
            Assert.Throws<ArgumentException>(() => PeralteParcial.ComprobarConfirmacion("Eje 1", "si"));
        }

        [Fact]
        public void SoloBombeoPoneLosCarrilesYLasBermasEnLosDosExtremos()
        {
            var seg = new[] { "LeftOutShoulderCrossSlope", "LeftOutLaneCrossSlope", "LeftInLaneCrossSlope", "RightInLaneCrossSlope", "RightOutShoulderCrossSlope" };
            var p = PeralteParcial.PendientesBombeo(seg, -2, null);
            Assert.Equal(3, p.Count); Assert.All(p, kv => Assert.Equal(-2, kv.Value));
            Assert.Equal(5, PeralteParcial.PendientesBombeo(seg, -2, -4).Count);
            var eje = new PeralteLeido { Alineamiento = "Recta" };
            eje.EstacionesDelEje.Add(new EstacionLeida { Progresiva = 0, Tipo = "BeginAlignment" });
            var b = PeralteParcial.BombeoSolo(eje, p);
            Assert.Null(b[0].Motivo); Assert.Equal(0, b[0].Progresiva);
            Assert.NotNull(b[1].Motivo);   // sin EndAlignment
        }

        [Fact]
        public void SoloBombeoRechazaElBombeoPositivo()
        {
            // Auditoría de la 1.25.0 (H1): +2 escribía el bombeo al revés (el agua hacia el eje) sin aviso
            PeralteParcial.ComprobarSignoBombeo(-2, null);
            PeralteParcial.ComprobarSignoBombeo(-2, -4);
            var e = Assert.Throws<ArgumentException>(() => PeralteParcial.ComprobarSignoBombeo(2, null));
            Assert.Contains("-2", e.Message);
            Assert.Contains("No se toca nada", e.Message);
            Assert.Throws<ArgumentException>(() => PeralteParcial.ComprobarSignoBombeo(0.5, -4));
            var b = Assert.Throws<ArgumentException>(() => PeralteParcial.ComprobarSignoBombeo(-2, 4));
            Assert.Contains("bombeo_bermas", b.Message);
        }

        [Fact]
        public void CrearCorredorAvisaDelEjeSinPeralte()
        {
            var eje = new PeralteLeido { Alineamiento = "Recta" };
            eje.EstacionesDelEje.Add(new EstacionLeida { Progresiva = 0, Tipo = "BeginAlignment" });
            Assert.Contains("0 %", PeralteParcial.AvisoEjeSinPeralte(eje, "Recta"));
            eje.EstacionesDelEje[0].Pendientes["LeftInLaneCrossSlope"] = -2;
            Assert.Null(PeralteParcial.AvisoEjeSinPeralte(eje, "Recta"));
            Assert.Null(PeralteParcial.AvisoEjeSinPeralte(EjeConPeralteEnElPi1(), "Eje 1"));
        }
    }
}
