using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Xml.Linq;
using ArbaMcp.Nucleo;
using Xunit;

namespace ArbaMcp.Pruebas
{
    /// <summary>generar_pkt (1.24.0): lectura del JSON, comprobación estructural y escritura del paquete. Piezas inventadas.</summary>
    public class PktPruebas
    {
        /// <summary>Losa rectangular con bisel opcional y dos acabados; usa casi todos los tipos de paso.</summary>
        public const string Losa = @"{
          ""nombre"": ""LosaPrueba"", ""descripcion"": ""Losa de prueba"", ""version"": ""1.0"",
          ""parametros"": [
            {""nombre"":""Ancho"",""tipo"":""double"",""por_defecto"":1.2,""etiqueta"":""Ancho de la losa""},
            {""nombre"":""Espesor"",""tipo"":""double"",""por_defecto"":0.15},
            {""nombre"":""Talud"",""tipo"":""pendiente"",""por_defecto"":2},
            {""nombre"":""Acabado"",""tipo"":""lista"",""opciones"":[""Plano"",{""nombre"":""Bisel"",""etiqueta"":""Con bisel""}],""por_defecto"":""Plano""}
          ],
          ""pasos"": [
            {""variable"":""Pend"",""tipo"":""double"",""valor"":""IF(Side=Left, -0.02, -0.02)""},
            {""punto"":""P1"",""codigos"":[""Losa_Origen""]},
            {""punto"":""P2"",""desde"":""P1"",""dx"":""Ancho"",""dy"":""Ancho*Pend"",""codigos"":[""Losa_Extr""]},
            {""punto"":""P3"",""desde"":""P2"",""dy"":""-Espesor""},
            {""punto"":""P4"",""desde"":""P1"",""dy"":""-Espesor""},
            {""enlace"":""L1"",""de"":""P1"",""a"":""P2"",""codigos"":[""Top""]},
            {""enlace"":""L2"",""de"":""P2"",""a"":""P3""},
            {""enlace"":""L3"",""de"":""P3"",""a"":""P4"",""codigos"":[""Datum""]},
            {""enlace"":""L4"",""de"":""P4"",""a"":""P1""},
            {""forma"":""S1"",""enlaces"":[""L1"",""L2"",""L3"",""L4""],""codigos"":[""Losa""]},
            {""si"":""Ancho < 0.5"",""entonces"":[{""error"":""Losa muy estrecha"",""nivel"":""Warning""}]},
            {""segun"":""Acabado"",""casos"":{
              ""Bisel"":[
                {""punto_aux"":""AP1"",""desde"":""P2"",""angulo"":""90"",""distancia"":""0.05"",""referencia_angulo"":""P1""},
                {""interseccion"":""P5"",""punto1"":""P2"",""pendiente1"":""-Talud"",""punto2"":""P4"",""pendiente2"":""0"",""codigos"":[""Bisel""]},
                {""punto_aux"":""AP2"",""desde"":""P1"",""hacia"":""P2"",""fraccion"":""0.5""},
                {""curva"":""C1"",""de"":""P2"",""medio"":""AP1"",""a"":""P5"",""segmentos"":4}
              ]}}
          ]}";

        public static DefinicionPkt LeerLosa()
        {
            using (var d = JsonDocument.Parse(Losa)) return PktModelo.Leer(d.RootElement.Clone());
        }

        private static DefinicionPkt Def(string json)
        {
            using (var d = JsonDocument.Parse(json)) return PktModelo.Leer(d.RootElement.Clone());
        }

        [Fact]
        public void LeeLaDefinicion()
        {
            var def = LeerLosa();
            Assert.Equal("LosaPrueba", def.Nombre);
            Assert.Equal(4, def.Parametros.Count);
            var acabado = def.Parametros[3];
            Assert.Equal("lista", acabado.Tipo);
            Assert.Equal(new[] { 301, 302 }, acabado.Opciones.Select(o => o.Clave));
            Assert.Equal("Con bisel", acabado.Opciones[1].Etiqueta);
            Assert.Equal(12, def.Pasos.Count);
            var p2 = (PasoPunto)def.Pasos[2];
            Assert.Equal("P1", p2.Desde);
            Assert.Equal("Ancho*Pend", p2.Dy);
            var segun = (PasoSegun)def.Pasos[11];
            var aux = (PasoPunto)segun.Casos["Bisel"][0];
            Assert.Equal("angulo", aux.Modo);
            Assert.True(aux.Auxiliar);
            Assert.Equal("interpolar", ((PasoPunto)segun.Casos["Bisel"][2]).Modo);
            Assert.Empty(PktValidacion.Comprobar(def));
        }

        [Theory]
        [InlineData(@"{""nombre"":""1x"",""pasos"":[]}", "'nombre'")]
        [InlineData(@"{""nombre"":""X""}", "'pasos'")]
        [InlineData(@"{""nombre"":""X"",""parametros"":[{""nombre"":""A"",""tipo"":""raro""}],""pasos"":[]}", "'tipo'")]
        [InlineData(@"{""nombre"":""X"",""parametros"":[{""nombre"":""A"",""tipo"":""lista""}],""pasos"":[]}", "'opciones'")]
        [InlineData(@"{""nombre"":""X"",""parametros"":[{""nombre"":""A"",""tipo"":""lista"",""opciones"":[""U""],""por_defecto"":""V""}],""pasos"":[]}", "opciones: U")]
        [InlineData(@"{""nombre"":""X"",""pasos"":[{""punto"":""P1"",""enlace"":""L1""}]}", "exactamente una")]
        [InlineData(@"{""nombre"":""X"",""pasos"":[{""enlace"":""L1"",""de"":""P1""}]}", "'de' y 'a'")]
        [InlineData(@"{""nombre"":""X"",""pasos"":[{""punto"":""P1"",""angulo"":""90""}]}", "'distancia'")]
        public void ErroresDeLectura(string json, string fragmento)
        {
            var ex = Assert.Throws<ArgumentException>(() => Def(json));
            Assert.Contains(fragmento, ex.Message);
        }

        [Theory]
        [InlineData(@"{""punto"":""P1""},{""enlace"":""L1"",""de"":""P1"",""a"":""P9""}", "'P9', que no existe antes")]
        [InlineData(@"{""punto"":""P1""},{""punto"":""P1""}", "ya se usó")]
        [InlineData(@"{""punto"":""P1"",""dx"":""Nada*2""}", "usa 'Nada'")]
        [InlineData(@"{""punto"":""P1"",""dx"":""(2""}", "paréntesis")]
        [InlineData(@"{""punto"":""P1""},{""punto"":""P2"",""dx"":""1""},{""punto"":""P3"",""dy"":""1""},{""enlace"":""L1"",""de"":""P1"",""a"":""P2""},{""enlace"":""L2"",""de"":""P2"",""a"":""P3""},{""forma"":""S1"",""enlaces"":[""L1"",""L2""]}", "no cierra")]
        [InlineData(@"{""segun"":""Ancho"",""casos"":{}}", "parámetro de lista")]
        [InlineData(@"{""si"":""Ancho>1"",""entonces"":[{""punto"":""P1""}]},{""punto"":""P2"",""desde"":""P1""}", "'P1', que no existe antes")]
        [InlineData(@"{""punto"":""Ancho""}", "ya es un parámetro")]
        [InlineData(@"{""punto"":""P1""},{""enlace"":""L1"",""de"":""P1"",""a"":""P1""}", "mismo punto")]
        public void ErroresDeValidacion(string pasos, string fragmento)
        {
            var def = Def(@"{""nombre"":""X"",""parametros"":[{""nombre"":""Ancho"",""tipo"":""double"",""por_defecto"":1}],""pasos"":[" + pasos + "]}");
            var errores = PktValidacion.Comprobar(def);
            Assert.Contains(errores, e => e.Contains(fragmento));
        }

        [Fact]
        public void ElMismoPuntoEnCasosDistintosNoEsRepetido()
        {
            var def = Def(@"{""nombre"":""X"",""parametros"":[{""nombre"":""T"",""tipo"":""lista"",""opciones"":[""A"",""B""]}],
              ""pasos"":[{""segun"":""T"",""casos"":{""A"":[{""punto"":""P1""}],""B"":[{""punto"":""P1"",""dx"":""1""}]}}]}");
            Assert.Empty(PktValidacion.Comprobar(def));
        }

        [Fact]
        public void NotacionCientificaYCadenasNoSonNombres()
        {
            var def = Def(@"{""nombre"":""X"",""pasos"":[{""punto"":""P1"",""dx"":""1E-3"",""dy"":""IF(Side=Left, 1, 2)""},{""error"":""texto ""}]}");
            Assert.Empty(PktValidacion.Comprobar(def));
        }

        [Fact]
        public void FormaCerradaConEnlacesDesordenados()
        {
            Assert.Null(PktValidacion.MotivoNoCerrada(new[] { ("P1", "P2"), ("P3", "P4"), ("P2", "P3"), ("P4", "P1") }));
            Assert.Contains("más de un contorno", PktValidacion.MotivoNoCerrada(new[] { ("A", "B"), ("B", "C"), ("C", "A"), ("D", "E"), ("E", "F"), ("F", "D") }));
        }

        [Fact]
        public void EscribeUnPaqueteQueSeVuelveALeer()
        {
            var def = LeerLosa();
            string ruta = Path.Combine(Path.GetTempPath(), "losa_" + Guid.NewGuid().ToString("N") + ".pkt");
            try
            {
                string guid = PktEscritura.Escribir(def, ruta);
                var piezas = PaquetePkt.Leer(ruta);
                Assert.Single(piezas);
                Assert.Equal("Subassembly.LosaPrueba", piezas[0].Clase);
                Assert.Equal(new[] { "Ancho", "Espesor", "Talud", "Acabado" }, piezas[0].Parametros.Select(p => p.Clave));
                Assert.Equal(1.2, piezas[0].Parametros[0].PorDefecto);
                Assert.Equal(301, piezas[0].Parametros[3].PorDefecto);
                using (var zip = System.IO.Compression.ZipFile.OpenRead(ruta))
                {
                    // Ordenadas las dos: el guid es al azar y puede quedar antes o después de '[' (prueba frágil, 28/11/2026)
                    Assert.Equal(new[] { "[Content_Types].xml", guid + ".atc", guid + ".cdmd", guid + ".cfg", guid + ".emd", guid + ".pvd", guid + ".xaml" }.OrderBy(x => x, StringComparer.Ordinal),
                        zip.Entries.Select(e => e.FullName).OrderBy(x => x, StringComparer.Ordinal));
                    foreach (var e in zip.Entries)
                        using (var s = e.Open()) XDocument.Load(s);   // todos son XML válido
                }
            }
            finally { File.Delete(ruta); }
        }

        [Fact]
        public void ElXamlTieneUnaActividadPorPaso()
        {
            var x = XDocument.Parse(PktEscritura.Xaml(LeerLosa()));
            XNamespace asa2 = "clr-namespace:Autodesk.SubassemblyComposer.ActivityLibrary;assembly=Subassembly.ActivityLibrary";
            XNamespace wf = "http://schemas.microsoft.com/netfx/2009/xaml/activities";
            int Cuenta(string n) => x.Descendants(asa2 + n).Count();
            Assert.Equal(4, Cuenta("CreatePoint"));
            Assert.Equal(2, Cuenta("CreateAuxPoint"));
            Assert.Equal(4, Cuenta("CreateLink"));
            Assert.Equal(1, Cuenta("CreateShape"));
            Assert.Equal(1, Cuenta("LinkIntersection"));
            Assert.Equal(1, Cuenta("CreateCurve"));
            Assert.Equal(1, Cuenta("InternalVariableDefine"));
            Assert.Equal(1, Cuenta("CustomErrorReportActivity"));
            Assert.Single(x.Descendants(wf + "FlowDecision"));
            Assert.Single(x.Descendants(wf + "FlowSwitch"));
            string texto = x.ToString();
            Assert.Contains("[Ancho*Pend]", texto);
            Assert.Contains("[Acabado.value]", texto);
            Assert.Contains("new EnumType(301, &quot;Plano&quot;, &quot;Acabado&quot;)", PktEscritura.Xaml(LeerLosa()));
            Assert.Contains("[new Slope(2)]", PktEscritura.Xaml(LeerLosa()));
        }

        [Fact]
        public void LosObjetivosVanEnElXamlPeroNoEnElCatalogo()
        {
            var def = Def(@"{""nombre"":""X"",""parametros"":[
                {""nombre"":""Ancho"",""tipo"":""double"",""por_defecto"":1},
                {""nombre"":""Borde"",""tipo"":""objetivo_desfase"",""por_defecto"":2.5},
                {""nombre"":""Terreno"",""tipo"":""objetivo_superficie""}],
              ""pasos"":[{""punto"":""P1"",""dx"":""if(Borde.IsValid, Borde.Offset, CDbl(Ancho))""}]}");
            Assert.Empty(PktValidacion.Comprobar(def));
            string xaml = PktEscritura.Xaml(def);
            Assert.Contains("Type=\"InArgument(asw:OffsetTarget)\"", xaml);
            Assert.Contains("[new PreviewOffsetTarget(&quot;Borde&quot;, False, 2.5)]", xaml);
            Assert.Contains("Type=\"InArgument(asw:SurfaceTarget)\"", xaml);
            string ruta = Path.Combine(Path.GetTempPath(), "obj_" + Guid.NewGuid().ToString("N") + ".pkt");
            try
            {
                PktEscritura.Escribir(def, ruta);
                Assert.Equal(new[] { "Ancho" }, PaquetePkt.Leer(ruta)[0].Parametros.Select(p => p.Clave));
            }
            finally { File.Delete(ruta); }
        }

        [Fact]
        public void ValorDeUnaExpresion()
        {
            Assert.Equal("0.15", PktEscritura.Valor("0.15"));
            Assert.Equal("-2", PktEscritura.Valor(" -2 "));
            Assert.Equal("[Ancho/2]", PktEscritura.Valor("Ancho/2"));
            Assert.Equal("0", PktEscritura.Valor(null));
        }
    }
}
