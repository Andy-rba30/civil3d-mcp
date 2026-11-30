using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using ArbaMcp.Nucleo;
using Xunit;

namespace ArbaMcp.Pruebas
{
    /// <summary>1.25.0, bloque B: plan de regiones, nombres al dividir, verificación de objetivos y contexto de las lecturas.</summary>
    public class BloqueBPruebas
    {
        private static JsonElement J(string json) { using (var d = JsonDocument.Parse(json)) return d.RootElement.Clone(); }

        [Fact]
        public void DividirNombraLaSiguienteRegionLibre()
        {
            Assert.Equal("R02", PlanRegiones.Siguiente("R01", new[] { "R01" }));
            Assert.Equal("R03", PlanRegiones.Siguiente("R01", new[] { "R01", "R02" }));
            Assert.Equal("R02", PlanRegiones.Siguiente("R01 [Copiar] [Copiar]", new[] { "R01" }));
            Assert.Equal("Región 10", PlanRegiones.Siguiente("Región 9", new string[0]));
            Assert.Equal("Tramo (2)", PlanRegiones.Siguiente("Tramo", new[] { "Tramo" }));
            Assert.Equal("Tramo (3)", PlanRegiones.Siguiente("Tramo", new[] { "Tramo", "Tramo (2)" }));
            Assert.Equal("R010", PlanRegiones.Siguiente("R009", new string[0]));
        }

        [Fact]
        public void ElPlanLeeHuecosFrecuenciasYNombres()
        {
            var p = PlanRegiones.Leer(J("[{\"desde\":0,\"hasta\":100},{\"desde\":100,\"hasta\":120,\"ensamblaje\":null},{\"desde\":120,\"hasta\":300,\"ensamblaje\":\"B\",\"frecuencias\":5,\"objetivos\":[{\"subensamblaje\":\"X\",\"tipo\":\"desplazamiento\",\"objetivo\":\"E\"}]}]"), false);
            Assert.Equal(3, p.Count);
            Assert.Equal("R01", p[0].Nombre); Assert.Null(p[0].Ensamblaje);
            Assert.True(p[1].Hueco); Assert.Null(p[1].Nombre);
            Assert.Equal("R02", p[2].Nombre); Assert.Equal("B", p[2].Ensamblaje);
            Assert.Equal(4, p[2].Frecuencias.Count); Assert.Equal(5, p[2].Frecuencias["frecuencia_curvas"]);
            Assert.Single(p[2].Objetivos);
            PlanRegiones.Validar(p, 0, 300);
            var f = PlanRegiones.Leer(J("[{\"desde\":0,\"hasta\":10,\"frecuencias\":{\"tangentes\":10,\"curvas\":2}}]"), false);
            Assert.Equal(2, f[0].Frecuencias.Count);
        }

        [Fact]
        public void ElPlanRechazaLoQueNoTieneSentido()
        {
            Assert.Throws<ArgumentException>(() => PlanRegiones.Leer(J("[]"), false));
            Assert.Throws<ArgumentException>(() => PlanRegiones.Leer(J("[{\"desde\":10,\"hasta\":5}]"), false));
            Assert.Throws<ArgumentException>(() => PlanRegiones.Leer(J("[{\"desde\":0,\"hasta\":5,\"ensamblaje\":null}]"), false));
            Assert.Throws<ArgumentException>(() => PlanRegiones.Leer(J("[{\"desde\":0,\"hasta\":5,\"region_vieja\":\"R01\"}]"), false));
            Assert.Throws<ArgumentException>(() => PlanRegiones.Leer(J("[{\"desde\":0,\"hasta\":5,\"ensamblaje\":null,\"frecuencias\":5},{\"desde\":5,\"hasta\":6}]"), false));
            Assert.Throws<ArgumentException>(() => PlanRegiones.Leer(J("[{\"desde\":0,\"hasta\":5,\"nombre\":\"A\"},{\"desde\":5,\"hasta\":6,\"nombre\":\"a\"}]"), false));
            Assert.Throws<ArgumentException>(() => PlanRegiones.Leer(J("[{\"desde\":0,\"hasta\":5,\"frecuencias\":{\"rectas\":5}}]"), false));
            var p = PlanRegiones.Leer(J("[{\"desde\":0,\"hasta\":50},{\"desde\":40,\"hasta\":60}]"), false);
            Assert.Throws<ArgumentException>(() => PlanRegiones.Validar(p, 0, 100));
            var fuera = PlanRegiones.Leer(J("[{\"desde\":0,\"hasta\":150}]"), false);
            Assert.Throws<ArgumentException>(() => PlanRegiones.Validar(fuera, 0, 100));
            var viejo = PlanRegiones.Leer(J("[{\"region_vieja\":\"R01\",\"desde\":0,\"hasta\":50}]"), true);
            Assert.Equal("R01", viejo[0].RegionVieja);
        }

        [Fact]
        public void LaNormalCortaLaPolilineaConSigno()
        {
            // Eje hacia el este en y = 0: la derecha es (0, -1). Una polilínea en y = -3,6 está a la derecha (+3,6)
            var p = new Punto2(10, 0); var derecha = new Punto2(0, -1);
            var borde = new List<Punto2> { new Punto2(0, -3.6), new Punto2(50, -3.6) };
            Assert.Equal(new[] { 3.6 }, VerificacionRegiones.CortesNormal(p, derecha, borde, 60).Select(x => Math.Round(x, 6)));
            var izq = new List<Punto2> { new Punto2(0, 3.6), new Punto2(50, 3.6) };
            Assert.Equal(new[] { -3.6 }, VerificacionRegiones.CortesNormal(p, derecha, izq, 60).Select(x => Math.Round(x, 6)));
            Assert.Empty(VerificacionRegiones.CortesNormal(new Punto2(60, 0), derecha, borde, 60));   // fuera del objetivo
            Assert.Empty(VerificacionRegiones.CortesNormal(p, derecha, borde, 2));                      // más allá del alcance
            Assert.Equal(-3.6, VerificacionRegiones.Elegir(new[] { 7.0, -3.6, -8.0 }, "izquierda"));
            Assert.Equal(7.0, VerificacionRegiones.Elegir(new[] { 7.0 }, "izquierda"));
            Assert.Null(VerificacionRegiones.Elegir(new double[0], "derecha"));
        }

        private static ObjetivoMuestreado Obj(string sub, string lado, int orden, Func<double, double?> f, IEnumerable<double> pks)
        {
            var o = new ObjetivoMuestreado { Subensamblaje = sub, Grupo = "Derecha", Lado = lado, Orden = orden, Objetivos = { "eje:" + sub } };
            foreach (var pk in pks) o.Desplazamientos[pk] = f(pk);
            return o;
        }

        [Fact]
        public void VerificarEncuentraLosTresCasosDeObra()
        {
            var pks = VerificacionRegiones.Progresivas(0, 10, 0.25);
            Assert.Equal(41, pks.Count);
            // 1: la isleta empieza 1 cm después que la región → sin objetivo en el pk 0
            var isleta = Obj("Isleta", "derecha", 0, pk => pk < 0.01 ? (double?)null : 2.0, pks);
            // 3: la berma con el mismo borde que el carril hasta el pk 5
            var carril = Obj("Carril", "derecha", 1, pk => 3.6, pks);
            var berma = Obj("Berma", "derecha", 2, pk => pk <= 5 ? 3.6 : 4.8, pks);
            // 2: carril de giro del lado contrario hasta el pk 2
            var giro = Obj("Giro", "izquierda", 0, pk => pk <= 2 ? 0.5 : -3.0, pks);
            var r = VerificacionRegiones.Analizar("R03", 0, 10, 0.25, new[] { isleta, carril, berma, giro });
            Assert.False((bool)r["ok"]);
            var piezas = ((List<object>)r["piezas"]).Cast<Dictionary<string, object>>().ToDictionary(x => (string)x["subensamblaje"]);
            Assert.False((bool)piezas["Isleta"]["cubre_inicio"]);
            Assert.Single((System.Collections.IList)piezas["Isleta"]["sin_objetivo"]);
            Assert.Single((System.Collections.IList)piezas["Giro"]["lado_equivocado"]);
            Assert.Equal("Carril", piezas["Berma"]["encadenada_con"]);
            Assert.Single((System.Collections.IList)piezas["Berma"]["ancho_menor_1cm"]);
            Assert.True((bool)piezas["Carril"]["ok"]);
            var lim = (double?[])r["limites_validos"];
            Assert.Equal(5.25, lim[0]); Assert.Equal(10, lim[1]);
            Assert.Contains("regiones (accion=rango)", (string)r["propuesta"]);
        }

        [Fact]
        public void VerificarSinProblemasDaOk()
        {
            var pks = VerificacionRegiones.Progresivas(0, 1, 0.5);
            var r = VerificacionRegiones.Analizar("R01", 0, 1, 0.5, new[] { Obj("Carril", "derecha", 0, pk => 3.6, pks) });
            Assert.True((bool)r["ok"]); Assert.Null(r["limites_validos"]);
            Assert.Throws<ArgumentException>(() => VerificacionRegiones.Progresivas(0, 1e6, 0.01));
            Assert.Throws<ArgumentException>(() => VerificacionRegiones.Progresivas(0, 1, 0));
            Assert.Equal(new[] { 0, 0.5, 1, 1.2 }, VerificacionRegiones.Progresivas(0, 1.2, 0.5));
        }

        [Fact]
        public void LasLecturasDeUnaHerramientaConAccionesNoDejanEntradaEnDeshacer()
        {
            Assert.Equal(ContextoEjecucion.Aplicacion, ContextoLlamada.Elegir(ContextoEjecucion.Documento, false, false, true));
            Assert.Equal(ContextoEjecucion.Aplicacion, ContextoLlamada.Elegir(ContextoEjecucion.Documento, true, false, false));
            Assert.Equal(ContextoEjecucion.Documento, ContextoLlamada.Elegir(ContextoEjecucion.Documento, true, true, false));
            Assert.Equal(ContextoEjecucion.Documento, ContextoLlamada.Elegir(ContextoEjecucion.Documento, false, false, false));
            Assert.Equal(ContextoEjecucion.Inmediato, ContextoLlamada.Elegir(ContextoEjecucion.Inmediato, false, false, true));
        }
    }
}
