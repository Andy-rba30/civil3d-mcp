using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using ArbaMcp.Nucleo;
using Xunit;

namespace ArbaMcp.Pruebas
{
    /// <summary>1.26.0 (B-4.1): editar_rasante con mismo_objeto (perfil reescrito en el mismo objeto).</summary>
    public class RasanteMismoObjetoPruebas
    {
        private static JsonElement J(string json) { using (var d = JsonDocument.Parse(json)) return d.RootElement.Clone(); }

        private static List<PviEditable> Rasante3() => new List<PviEditable>
        {
            new PviEditable { Progresiva = 0, Cota = 100 }, new PviEditable { Progresiva = 400, Cota = 110, LongitudCurva = 120 }, new PviEditable { Progresiva = 831.33, Cota = 105 }
        };

        private static PlanRasante Planificar(IEnumerable<PviEditable> pvis, double inicio, double fin)
            => Nucleo.Rasante.Planificar(Nucleo.Rasante.LeerPvis(EdicionEjes.ComoJson(pvis), null), inicio, fin);

        /// <summary>Lo que se usó en obra para un bordillo de retorno: un PVI cada 'paso' m, sin curvas, con la cota de una función.</summary>
        private static List<PviEditable> TangentesCada(double inicio, double fin, double paso, Func<double, double> cota)
        {
            var l = new List<PviEditable>();
            for (double s = inicio; fin - s > EdicionEjes.ToleranciaPvi; s += paso) l.Add(new PviEditable { Progresiva = s, Cota = cota(s) });
            l.Add(new PviEditable { Progresiva = fin, Cota = cota(fin) });
            return l;
        }

        private static double CotaBordillo(double s) => 100 + 0.02 * s - 0.0004 * s * s;

        [Fact]
        public void MismoObjetoSoloConLasAccionesQueCalculanUnaListaYMetodoSoloConMismoObjeto()
        {
            foreach (var accion in new[] { "anadir_pvi", "quitar_pvi", "mover_pvi", "longitud_curva", "reemplazar" })
                Assert.Equal(RasanteMismoObjeto.VaciadoClear, RasanteMismoObjeto.ValidarParametros(accion, true, null));
            Assert.Equal(RasanteMismoObjeto.VaciadoRemoveAt, RasanteMismoObjeto.ValidarParametros("reemplazar", true, "remove_at"));
            Assert.Equal(RasanteMismoObjeto.VaciadoRemoveAt, RasanteMismoObjeto.ValidarParametros("reemplazar", true, " RemoveAt "));
            Assert.Equal(RasanteMismoObjeto.VaciadoClear, RasanteMismoObjeto.ValidarParametros("reemplazar", true, "Clear"));
            Assert.Null(RasanteMismoObjeto.ValidarParametros("reemplazar", false, null));
            Assert.Null(RasanteMismoObjeto.ValidarParametros("reproyectar", false, ""));
            var e = Assert.Throws<ArgumentException>(() => RasanteMismoObjeto.ValidarParametros("reproyectar", true, null));
            Assert.Contains("otro eje", e.Message);
            Assert.Throws<ArgumentException>(() => RasanteMismoObjeto.ValidarParametros("reemplazar", false, "remove_at"));
            Assert.Throws<ArgumentException>(() => RasanteMismoObjeto.ValidarParametros("reemplazar", true, "borrar_todo"));
        }

        [Fact]
        public void SeAceptaCualquierPerfilDeDisenoMenosElDeTerrenoYLosQueNoSonFgPidenMismoObjeto()
        {
            // FG y tipo no legible (cuenta como FG, como en la 1.25.0): los dos caminos
            RasanteMismoObjeto.ComprobarTipo("reemplazar", "FG", "Rasante 1", false);
            RasanteMismoObjeto.ComprobarTipo("reemplazar", "FG", "Rasante 1", true);
            RasanteMismoObjeto.ComprobarTipo("anadir_pvi", null, "Rasante 1", false);
            RasanteMismoObjeto.ComprobarTipo("reproyectar", "fg", "Rasante 1", false);
            // terreno: nunca, con un error claro
            foreach (bool mismo in new[] { false, true })
            {
                var eg = Assert.Throws<ArgumentException>(() => RasanteMismoObjeto.ComprobarTipo("reemplazar", "EG", "Terreno - Eje 1", mismo));
                Assert.Contains("terreno", eg.Message);
                Assert.Contains("Terreno - Eje 1", eg.Message);
            }
            // bordillo de retorno (y cualquier otro tipo de diseño): solo en el mismo objeto
            var sin = Assert.Throws<ArgumentException>(() => RasanteMismoObjeto.ComprobarTipo("reemplazar", "CurbReturn", "Retorno 1", false));
            Assert.Contains("mismo_objeto: true", sin.Message);
            Assert.Contains("CurbReturn", sin.Message);
            RasanteMismoObjeto.ComprobarTipo("reemplazar", "CurbReturn", "Retorno 1", true);
            RasanteMismoObjeto.ComprobarTipo("mover_pvi", "Other", "Niveles ajustados", true);
            Assert.Throws<ArgumentException>(() => RasanteMismoObjeto.ComprobarTipo("reproyectar", "CurbReturn", "Retorno 1", false));
            // el nombre real en 2027 (ProfileType.CurbReturnProfile, leído con InspectC3D)
            RasanteMismoObjeto.ComprobarTipo("reemplazar", "CurbReturnProfile", "Retorno 1", true);
        }

        [Theory]
        [InlineData("Superimposed")]
        [InlineData("CorridorFeature")]
        [InlineData("OffsetProfile")]
        public void LosPerfilesQueSalenDeOtroObjetoNoSeEditanNiConMismoObjeto(string tipo)
        {
            foreach (bool mismo in new[] { false, true })
            {
                var ex = Assert.Throws<ArgumentException>(() => RasanteMismoObjeto.ComprobarTipo("reemplazar", tipo, "Perfil 1", mismo));
                Assert.Contains("sale de otro objeto", ex.Message);
                Assert.Contains(tipo, ex.Message);
            }
        }

        [Fact]
        public void UnaTangenteCadaMetroSinCurvasSePlanificaComoUnaRasante()
        {
            // Un bordillo de retorno de 53,7 m con un PVI cada 1 m (55 PVI, 54 tangentes, ninguna curva)
            var pvis = TangentesCada(0, 53.7, 1, CotaBordillo);
            Assert.Equal(55, pvis.Count);
            var plan = Planificar(pvis, 0, 53.7);
            Assert.Equal(55, plan.NumeroPvis);
            Assert.Equal(0, plan.NumeroCurvas);
            Assert.Equal(54, plan.Tramos.Count);
            Assert.Empty(plan.Avisos);
            Assert.All(plan.Pvis, p => Assert.Null(p.LongitudAplicada));
            Assert.Equal(CotaBordillo(17), Nucleo.Rasante.CotaEn(plan, 17), 9);
            Assert.Equal(0.7, plan.Tramos.Last().Longitud, 9);
            // Lo releído igual que lo pedido pasa la comprobación de mismo_objeto (±0,001)
            var leidos = plan.Pvis.Select(p => (p.Progresiva, p.Cota)).Reverse().ToList();
            Assert.Null(RasanteMismoObjeto.MotivoNoCoincide("2F1", "2f1", plan.Pvis, leidos, new List<(double, double)>()));
            // Las ediciones de un PVI también valen sobre la lista densa
            var sinUno = EdicionEjes.Editar(pvis, "quitar_pvi", J("{\"progresiva\":10.004}"));
            Assert.Equal(54, sinUno.Count);
            var movido = EdicionEjes.Editar(pvis, "mover_pvi", J("{\"progresiva\":20,\"cota\":99.5}"));
            Assert.Equal(99.5, movido[20].Cota);
        }

        [Fact]
        public void MilesDePviSinCurvasSePlanificanRapido()
        {
            var reloj = Stopwatch.StartNew();
            var pvis = TangentesCada(0, 1000, 0.5, s => 100 + 0.01 * s);
            var plan = Planificar(pvis, 0, 1000);
            Assert.Equal(2001, plan.NumeroPvis);
            Assert.Equal(0, plan.NumeroCurvas);
            Assert.Equal(110, plan.CotaMaxima, 6);
            Assert.True(reloj.ElapsedMilliseconds < 5000, "Planificar 2001 PVI tardó " + reloj.ElapsedMilliseconds + " ms");
        }

        [Fact]
        public void LaRelecturaExigeElMismoHandleLosPviAlMilimetroYLasCurvasAlCentimetro()
        {
            var plan = Planificar(Rasante3(), 0, 831.33);
            var pvis = plan.Pvis.Select(p => (p.Progresiva, p.Cota)).ToList();
            var curva = new List<(double, double)> { (340, 460) };
            Assert.Null(RasanteMismoObjeto.MotivoNoCoincide("1A2B", "1A2B", plan.Pvis, pvis, curva));
            // otro objeto
            Assert.Contains("otro objeto", RasanteMismoObjeto.MotivoNoCoincide("1A2B", "1A2C", plan.Pvis, pvis, curva));
            Assert.Contains("otro objeto", RasanteMismoObjeto.MotivoNoCoincide(null, null, plan.Pvis, pvis, curva));
            // PVI: ±0,001
            var cotaCasi = pvis.Select((p, i) => i == 1 ? (p.Progresiva, p.Cota + 0.0005) : p).ToList();
            Assert.Null(RasanteMismoObjeto.MotivoNoCoincide("1A2B", "1A2B", plan.Pvis, cotaCasi, curva));
            var cotaMal = pvis.Select((p, i) => i == 1 ? (p.Progresiva, p.Cota + 0.002) : p).ToList();
            Assert.Contains("cota", RasanteMismoObjeto.MotivoNoCoincide("1A2B", "1A2B", plan.Pvis, cotaMal, curva));
            var pkMal = pvis.Select((p, i) => i == 1 ? (p.Progresiva + 0.002, p.Cota) : p).ToList();
            Assert.Contains("progresiva", RasanteMismoObjeto.MotivoNoCoincide("1A2B", "1A2B", plan.Pvis, pkMal, curva));
            Assert.Contains("2 PVI", RasanteMismoObjeto.MotivoNoCoincide("1A2B", "1A2B", plan.Pvis, pvis.Take(2).ToList(), curva));
            // curvas: ±0,01, número y PVI dentro
            Assert.Null(RasanteMismoObjeto.MotivoNoCoincide("1A2B", "1A2B", plan.Pvis, pvis, new List<(double, double)> { (340.004, 460) }));
            Assert.Contains("longitud", RasanteMismoObjeto.MotivoNoCoincide("1A2B", "1A2B", plan.Pvis, pvis, new List<(double, double)> { (340.02, 460) }));
            Assert.Contains("0 curvas", RasanteMismoObjeto.MotivoNoCoincide("1A2B", "1A2B", plan.Pvis, pvis, new List<(double, double)>()));
            Assert.Contains("no contiene", RasanteMismoObjeto.MotivoNoCoincide("1A2B", "1A2B", plan.Pvis, pvis, new List<(double, double)> { (500, 620) }));
            Assert.Contains("curvas", RasanteMismoObjeto.MotivoNoCoincide("1A2B", "1A2B", plan.Pvis, pvis, null));
        }

        [Fact]
        public void LosObjetivosQueApuntabanAlPerfilNoSePierden()
        {
            Assert.Null(RasanteMismoObjeto.MotivoObjetivosPerdidos(new[] { "Corredor 1", "Corredor 2" }, new[] { "corredor 2", "Corredor 1" }));
            Assert.Null(RasanteMismoObjeto.MotivoObjetivosPerdidos(new string[0], new[] { "Corredor 1" }));
            Assert.Null(RasanteMismoObjeto.MotivoObjetivosPerdidos(null, null));
            string m = RasanteMismoObjeto.MotivoObjetivosPerdidos(new[] { "Corredor 1", "Corredor 2" }, new[] { "Corredor 1" });
            Assert.Contains("Corredor 2", m);
            Assert.DoesNotContain("Corredor 1", m);
        }
    }
}
