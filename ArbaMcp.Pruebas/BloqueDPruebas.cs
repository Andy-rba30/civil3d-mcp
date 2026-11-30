using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using ArbaMcp.Nucleo;
using Xunit;

namespace ArbaMcp.Pruebas
{
    /// <summary>1.25.0, bloque D: edición de rasantes por lista de PVI, reproyección y vértices de un eje.</summary>
    public class BloqueDPruebas
    {
        private static JsonElement J(string json) { using (var d = JsonDocument.Parse(json)) return d.RootElement.Clone(); }

        private static List<PviEditable> Rasante3() => new List<PviEditable>
        {
            new PviEditable { Progresiva = 0, Cota = 100 }, new PviEditable { Progresiva = 400, Cota = 110, LongitudCurva = 120 }, new PviEditable { Progresiva = 831.33, Cota = 105 }
        };

        [Fact]
        public void AnadirQuitarMoverYCambiarLaCurva()
        {
            var r = EdicionEjes.Editar(Rasante3(), "anadir_pvi", J("{\"progresiva\":600,\"cota\":108,\"longitud_curva\":80}"));
            Assert.Equal(new double[] { 0, 400, 600, 831.33 }, r.Select(p => p.Progresiva));
            Assert.Equal(80, r[2].LongitudCurva);
            var q = EdicionEjes.Editar(r, "quitar_pvi", J("{\"progresiva\":400.005}"));
            Assert.Equal(3, q.Count); Assert.DoesNotContain(q, p => p.Progresiva == 400);
            var m = EdicionEjes.Editar(Rasante3(), "mover_pvi", J("{\"progresiva\":400,\"nueva_progresiva\":420,\"cota\":111}"));
            Assert.Equal(420, m[1].Progresiva); Assert.Equal(111, m[1].Cota);
            var c = EdicionEjes.Editar(Rasante3(), "longitud_curva", J("{\"progresiva\":400,\"longitud\":0}"));
            Assert.Equal(0, c[1].LongitudCurva);
            Assert.Equal(120, Rasante3()[1].LongitudCurva);   // la lista original no cambia
        }

        [Fact]
        public void LasEdicionesQueNoTienenSentidoDanErrorSinTocarNada()
        {
            Assert.Throws<ArgumentException>(() => EdicionEjes.Editar(Rasante3(), "quitar_pvi", J("{\"progresiva\":0}")));
            Assert.Throws<ArgumentException>(() => EdicionEjes.Editar(Rasante3(), "quitar_pvi", J("{\"progresiva\":250}")));
            Assert.Throws<ArgumentException>(() => EdicionEjes.Editar(Rasante3(), "anadir_pvi", J("{\"progresiva\":900,\"cota\":1}")));
            Assert.Throws<ArgumentException>(() => EdicionEjes.Editar(Rasante3(), "anadir_pvi", J("{\"progresiva\":400,\"cota\":1}")));
            Assert.Throws<ArgumentException>(() => EdicionEjes.Editar(Rasante3(), "mover_pvi", J("{\"progresiva\":400,\"nueva_progresiva\":831.33}")));
            Assert.Throws<ArgumentException>(() => EdicionEjes.Editar(Rasante3(), "longitud_curva", J("{\"progresiva\":0,\"longitud\":50}")));
            Assert.Throws<ArgumentException>(() => EdicionEjes.Editar(Rasante3(), "mover_pvi", J("{\"progresiva\":400}")));
            Assert.Equal("anadir_pvi", EdicionEjes.NormalizarAccion("Añadir PVI", EdicionEjes.AccionesRasante, "editar_rasante"));
            Assert.Throws<ArgumentException>(() => EdicionEjes.NormalizarAccion("girar", EdicionEjes.AccionesAlineamiento, "editar_alineamiento"));
        }

        [Fact]
        public void LaListaEditadaSePlanificaComoEnCrearRasante()
        {
            var r = EdicionEjes.Editar(Rasante3(), "anadir_pvi", J("{\"progresiva\":600,\"cota\":108,\"longitud_curva\":80}"));
            var plan = Nucleo.Rasante.Planificar(Nucleo.Rasante.LeerPvis(EdicionEjes.ComoJson(r), null), 0, 831.33);
            Assert.Equal(4, plan.NumeroPvis);
            Assert.Equal(2, plan.NumeroCurvas);
        }

        [Fact]
        public void ReproyectarPasaLosPviAlEjeNuevoYAvisa()
        {
            var avisos = new List<string>();
            var viejos = Rasante3();
            // El eje nuevo está 2 m al lado y empieza 5 m antes: progresivas +5; el último PVI cae fuera
            var proy = new List<(double?, double?)> { (5, 2), (405, 2), (null, null) };
            var n = EdicionEjes.Reproyectar(viejos, proy, 0, 700, 10, avisos);
            Assert.Equal(new double[] { 0, 5, 405, 700 }, n.Select(p => Math.Round(p.Progresiva, 6)));
            Assert.Contains(avisos, a => a.Contains("no se pudo proyectar"));
            Assert.Contains(avisos, a => a.Contains("empieza 5 m antes"));
            Assert.Contains(avisos, a => a.Contains("sigue 295 m después"));
            Assert.Equal(0, n[0].LongitudCurva); Assert.Equal(0, n[3].LongitudCurva); Assert.Equal(120, n[2].LongitudCurva);
            // pendiente del primer tramo (100 → 110 en 400 m = 2,5 %): en 0, 5 m antes del PVI de cota 100
            Assert.Equal(100 - 0.025 * 5, n[0].Cota, 6);
            var lejos = new List<string>();
            EdicionEjes.Reproyectar(viejos, new List<(double?, double?)> { (0, 15), (400, 0), (831.33, 0) }, 0, 831.33, 10, lejos);
            Assert.Contains(lejos, a => a.Contains("a 15 m del eje nuevo"));
            Assert.Throws<ArgumentException>(() => EdicionEjes.Reproyectar(viejos, new List<(double?, double?)> { (null, null), (null, null), (5, 0) }, 0, 10, 10, new List<string>()));
        }

        [Fact]
        public void VerticesYProlongar()
        {
            var v = EdicionEjes.LeerVertices(J("[[1000,2000],[1300,2000],{\"x\":1300,\"y\":2300}]"));
            Assert.Equal(3, v.Count); Assert.Equal(2300, v[2].Y);
            Assert.Equal(2, EdicionEjes.LeerVertices(J("\"[[0,0],[1,1]]\"")).Count);
            Assert.Throws<ArgumentException>(() => EdicionEjes.LeerVertices(J("[[0,0]]")));
            Assert.Throws<ArgumentException>(() => EdicionEjes.LeerVertices(J("[[0,0],[0,0]]")));
            Assert.Throws<ArgumentException>(() => EdicionEjes.LeerVertices(J("[[0,\"a\"],[1,1]]")));
            var p = EdicionEjes.Prolongar(new Punto2(0, 0), new Punto2(3, 4), 5);
            Assert.Equal(6, p.X, 9); Assert.Equal(8, p.Y, 9);
            EdicionEjes.Confirmar("x", "Eje 1", "eje 1");
            Assert.Throws<ArgumentException>(() => EdicionEjes.Confirmar("x", "Eje 1", null));
        }
    }
}
