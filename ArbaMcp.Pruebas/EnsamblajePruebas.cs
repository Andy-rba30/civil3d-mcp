using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using ArbaMcp.Nucleo;
using Xunit;

namespace ArbaMcp.Pruebas
{
    /// <summary>
    /// Lógica de listar_paleta_subensamblajes, crear_ensamblaje y cambiar_parametros_subensamblaje (1.23.0) que no
    /// depende de Civil 3D. El catálogo .atc de estas pruebas es INVENTADO (misma estructura que los instalados, otras
    /// clases y valores): no se copia ningún catálogo de Autodesk al repositorio (regla 7 de CLAUDE.md).
    /// </summary>
    public class EnsamblajePruebas
    {
        private const string Archivo = "C3D Metric Basic Subassembly Catalog.atc";

        private const string AtcEjemplo = @"<Category>
  <Properties><ItemName src=""Recursos.dll"" resource=""1""/></Properties>
  <Tools>
    <Tool>
      <Properties>
        <ItemName resource=""501"" src=""Recursos.dll""/>
        <Keywords>_lane carril de prueba</Keywords>
      </Properties>
      <Data>
        <AeccDbSubassembly>
          <GeometryGenerateMode>UseDotNet</GeometryGenerateMode>
          <DotNetClass Assembly=""%AECCCONTENT_DIR%\Ejemplo.dll"">Ejemplo.CarrilPrueba</DotNetClass>
          <Params>
            <Version DataType=""String"" DisplayName=""1"">R2019</Version>
            <Side DataType=""Long"" DisplayName=""2"">0
              <Enum><Right DisplayName=""3"">0</Right><Left DisplayName=""4"">1</Left></Enum>
            </Side>
            <Width DataType=""Double"" TypeInfo=""16"" DisplayName=""5"">3.5</Width>
            <Slope DataType=""Double"" TypeInfo=""9"" DisplayName=""6"">-0.025</Slope>
            <Mode DataType=""Long"" DisplayName=""7"">1
              <Enum><Fijo DisplayName=""8"">0</Fijo><Variable DisplayName=""9"">1</Variable></Enum>
            </Mode>
            <Paved DataType=""Bool"" DisplayName=""10"">true</Paved>
            <Empty DataType=""Double"" DisplayName=""11""></Empty>
            <Odd DataType=""Raro"" DisplayName=""12"">x</Odd>
          </Params>
        </AeccDbSubassembly>
      </Data>
    </Tool>
    <Tool>
      <Data>
        <AeccDbSubassembly>
          <DotNetClass Assembly=""x.dll"">Ejemplo.BermaPrueba</DotNetClass>
          <Params><Width DataType=""Double"">1.2</Width></Params>
        </AeccDbSubassembly>
      </Data>
    </Tool>
    <Tool><Data><AeccDbSubassembly><Params/></AeccDbSubassembly></Data></Tool>
  </Tools>
</Category>";

        private static List<PiezaPaleta> Paleta() => PaletaSubensamblajes.Leer(AtcEjemplo, Archivo);

        private static JsonElement J(string json)
        {
            using (var d = JsonDocument.Parse(json)) return d.RootElement.Clone();
        }

        // ---------------------------------------------------------------- catálogos
        [Fact]
        public void SoloLosCatalogosMetricosDeSubensamblajesSinVba()
        {
            Assert.True(PaletaSubensamblajes.EsCatalogoDeSubensamblajes("C3D Metric Basic Subassembly Catalog.atc"));
            Assert.True(PaletaSubensamblajes.EsCatalogoDeSubensamblajes(@"C:\x\C3D Metric Lanes Subassembly Catalog.atc"));
            Assert.False(PaletaSubensamblajes.EsCatalogoDeSubensamblajes("C3D Metric VBA Basic Subassembly Catalog.atc"));
            Assert.False(PaletaSubensamblajes.EsCatalogoDeSubensamblajes("C3D Imperial Basic Subassembly Catalog.atc"));
            Assert.False(PaletaSubensamblajes.EsCatalogoDeSubensamblajes("C3D Metric Assemblies Catalog.atc"));
            Assert.Equal("Basic", PaletaSubensamblajes.Categoria("C3D Metric Basic Subassembly Catalog.atc"));
            Assert.Equal("New Rehab", PaletaSubensamblajes.Categoria(@"C:\x\C3D Metric New Rehab Subassembly Catalog.atc"));
        }

        [Fact]
        public void LeeLasPiezasConSusParametros()
        {
            var p = Paleta();
            Assert.Equal(2, p.Count);   // la herramienta sin DotNetClass se ignora
            var carril = p[0];
            Assert.Equal("Ejemplo.CarrilPrueba", carril.Clase);
            Assert.Equal("CarrilPrueba", carril.Nombre);
            Assert.Equal("Basic", carril.Categoria);
            Assert.Equal("_lane carril de prueba", carril.Palabras);
            Assert.DoesNotContain(carril.Parametros, x => x.Clave == "Side");      // el lado va con 'lado'
            Assert.DoesNotContain(carril.Parametros, x => x.Clave == "Version");   // interno
            var ancho = carril.Parametros.Single(x => x.Clave == "Width");
            Assert.Equal("double", ancho.Tipo);
            Assert.Equal(3.5, ancho.PorDefecto);
            Assert.Equal(-0.025, carril.Parametros.Single(x => x.Clave == "Slope").PorDefecto);
            var modo = carril.Parametros.Single(x => x.Clave == "Mode");
            Assert.Equal("long", modo.Tipo);
            Assert.Equal(1, modo.PorDefecto);
            Assert.Equal(new[] { "Fijo", "Variable" }, modo.Opciones.Select(o => o.Nombre));
            Assert.Equal(true, carril.Parametros.Single(x => x.Clave == "Paved").PorDefecto);
            Assert.Null(carril.Parametros.Single(x => x.Clave == "Empty").PorDefecto);
            var raro = carril.Parametros.Single(x => x.Clave == "Odd");
            Assert.Equal("desconocido", raro.Tipo);
            Assert.Null(raro.PorDefecto);
        }

        [Fact]
        public void UnXmlRotoDaErrorConElArchivo()
        {
            var ex = Assert.Throws<ArgumentException>(() => PaletaSubensamblajes.Leer("<Category><Tools>", Archivo));
            Assert.Contains(Archivo, ex.Message);
        }

        [Fact]
        public void FiltraPorCategoriaYTexto()
        {
            var p = Paleta();
            Assert.Equal(2, PaletaSubensamblajes.Filtrar(p, "basic", null).Count);
            Assert.Empty(PaletaSubensamblajes.Filtrar(p, "Lanes", null));
            Assert.Single(PaletaSubensamblajes.Filtrar(p, null, "berma"));
            Assert.Single(PaletaSubensamblajes.Filtrar(p, null, "carril de prueba"));   // por palabras clave
        }

        [Fact]
        public void ResuelveLaClaseCortaOLarga()
        {
            var p = Paleta();
            Assert.Equal("Ejemplo.CarrilPrueba", PaletaSubensamblajes.Resolver(p, "CarrilPrueba").Clase);
            Assert.Equal("Ejemplo.CarrilPrueba", PaletaSubensamblajes.Resolver(p, "ejemplo.carrilprueba").Clase);
            var ex = Assert.Throws<ArgumentException>(() => PaletaSubensamblajes.Resolver(p, "Carril"));
            Assert.Contains("No existe la pieza 'Carril'", ex.Message);
            Assert.Contains("Ejemplo.CarrilPrueba", ex.Message);       // parecida
            Assert.Contains("listar_paleta_subensamblajes", ex.Message);
        }

        // ---------------------------------------------------------------- piezas pedidas
        [Fact]
        public void EngancheYLadoPorDefecto()
        {
            var piezas = Ensamblaje.LeerPiezas(J(@"[
                {""id"":""c_d"",""clase"":""BasicLane"",""lado"":""derecha"",""grupo"":"" Derecha ""},
                {""id"":""b_d"",""clase"":""BasicShoulder"",""lado"":""derecha""},
                {""id"":""c_i"",""clase"":""BasicLane"",""lado"":""izquierda""},
                {""id"":""b_i"",""clase"":""BasicShoulder"",""lado"":""Left"",""engancha_en"":""c_i"",""punto"":2,
                 ""parametros"":{""Width"":1.5}}]"));
            Assert.Equal(4, piezas.Count);
            Assert.Equal("eje", piezas[0].EnganchaEn);
            Assert.Equal("Derecha", piezas[0].Grupo);
            Assert.Null(piezas[2].Grupo);
            Assert.Equal("c_d", piezas[1].EnganchaEn);
            Assert.Equal("eje", piezas[2].EnganchaEn);   // primera de su lado
            Assert.Equal("izquierda", piezas[3].Lado);
            Assert.Equal("c_i", piezas[3].EnganchaEn);
            Assert.Equal("2", piezas[3].Punto);
            Assert.Equal(1.5, piezas[3].Parametros["Width"].GetDouble());
        }

        [Fact]
        public void LasPiezasSeAceptanComoTextoJson()
        {
            var piezas = Ensamblaje.LeerPiezas(J("\"[{\\\"id\\\":\\\"a\\\",\\\"clase\\\":\\\"X\\\",\\\"lado\\\":\\\"derecha\\\"}]\""));
            Assert.Single(piezas);
        }

        [Theory]
        [InlineData(@"[]", "al menos una pieza")]
        [InlineData(@"{""id"":""a""}", "lista")]
        [InlineData(@"[{""clase"":""X"",""lado"":""derecha""}]", "'id'")]
        [InlineData(@"[{""id"":""a"",""lado"":""derecha""}]", "'clase'")]
        [InlineData(@"[{""id"":""a"",""clase"":""X"",""lado"":""arriba""}]", "'lado'")]
        [InlineData(@"[{""id"":""a"",""clase"":""X"",""lado"":""derecha""},{""id"":""A"",""clase"":""Y"",""lado"":""izquierda""}]", "repetido")]
        [InlineData(@"[{""id"":""a"",""clase"":""X"",""lado"":""derecha"",""engancha_en"":""b""},{""id"":""b"",""clase"":""Y"",""lado"":""derecha""}]", "anterior")]
        [InlineData(@"[{""id"":""a"",""clase"":""X"",""lado"":""derecha"",""engancha_en"":""a""}]", "anterior")]
        [InlineData(@"[{""id"":""eje"",""clase"":""X"",""lado"":""derecha""}]", "reservado")]
        [InlineData(@"[{""id"":""a"",""clase"":""X"",""lado"":""derecha""},{""id"":""b"",""clase"":""Y"",""lado"":""derecha"",""grupo"":""Derecha""}]", "'grupo'")]
        [InlineData(@"[{""id"":""a"",""clase"":""X"",""lado"":""derecha"",""parametros"":[1]}]", "'parametros'")]
        public void PiezasInvalidas(string json, string fragmento)
        {
            var ex = Assert.Throws<ArgumentException>(() => Ensamblaje.LeerPiezas(J(json)));
            Assert.Contains(fragmento, ex.Message);
        }

        // ---------------------------------------------------------------- PKT (1.23.0)
        private static string CrearPkt(string atc)
        {
            string ruta = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "prueba_" + Guid.NewGuid().ToString("N") + ".pkt");
            using (var zip = System.IO.Compression.ZipFile.Open(ruta, System.IO.Compression.ZipArchiveMode.Create))
            {
                if (atc != null)
                    using (var w = new System.IO.StreamWriter(zip.CreateEntry("abc.atc").Open())) w.Write(atc);
                using (var w = new System.IO.StreamWriter(zip.CreateEntry("abc.xaml").Open())) w.Write("<Activity/>");
            }
            return ruta;
        }

        [Fact]
        public void LeeLasPiezasDeUnPkt()
        {
            string ruta = CrearPkt(AtcEjemplo);
            try
            {
                var p = PaquetePkt.Leer(ruta);
                Assert.Equal(2, p.Count);
                Assert.Equal("Ejemplo.CarrilPrueba", p[0].Clase);
                Assert.Equal("PKT", p[0].Categoria);
                Assert.Equal(System.IO.Path.GetFullPath(ruta), p[0].Archivo);
                Assert.Equal(3.5, p[0].Parametros.Single(x => x.Clave == "Width").PorDefecto);
            }
            finally { System.IO.File.Delete(ruta); }
        }

        [Fact]
        public void ErroresDeUnPkt()
        {
            Assert.Contains("No existe el archivo", Assert.Throws<ArgumentException>(() => PaquetePkt.Leer(@"C:\no\existe.pkt")).Message);
            string sinAtc = CrearPkt(null);
            string noZip = System.IO.Path.GetTempFileName();
            try
            {
                Assert.Contains("no tiene catálogo", Assert.Throws<ArgumentException>(() => PaquetePkt.Leer(sinAtc)).Message);
                System.IO.File.WriteAllText(noZip, "hola");
                Assert.Contains("no es un PKT válido", Assert.Throws<ArgumentException>(() => PaquetePkt.Leer(noZip)).Message);
            }
            finally { System.IO.File.Delete(sinAtc); System.IO.File.Delete(noZip); }
        }

        [Fact]
        public void PiezaConPktSinClase()
        {
            var piezas = Ensamblaje.LeerPiezas(J(@"[{""id"":""cuneta_d"",""pkt"":""C:\\x\\cuneta.pkt"",""lado"":""derecha""}]"));
            Assert.Equal(@"C:\x\cuneta.pkt", piezas[0].Pkt);
            Assert.Null(piezas[0].Clase);
        }

        [Fact]
        public void LimiteDePiezas()
        {
            var lista = string.Join(",", Enumerable.Range(0, Ensamblaje.MaximoPiezas + 1).Select(i => "{\"id\":\"p" + i + "\",\"clase\":\"X\",\"lado\":\"derecha\"}"));
            var ex = Assert.Throws<ArgumentException>(() => Ensamblaje.LeerPiezas(J("[" + lista + "]")));
            Assert.Contains(Ensamblaje.MaximoPiezas.ToString(), ex.Message);
        }

        [Fact]
        public void NombreDeCadaPieza()
        {
            Assert.Equal("Sección 1 - carril_d", Ensamblaje.NombrePieza("Sección 1", "carril_d"));
        }

        // ---------------------------------------------------------------- parámetros
        private static readonly IList<(string clave, string nombre)> Disponibles = new List<(string, string)>
        {
            ("Width", "Anchura"), ("Slope", "Pendiente"), ("Mode", "Modo")
        };

        [Fact]
        public void ParametroPorClaveONombreVisible()
        {
            Assert.Equal("Width", Ensamblaje.ResolverParametro("width", Disponibles));
            Assert.Equal("Slope", Ensamblaje.ResolverParametro("Pendiente", Disponibles));
            var ex = Assert.Throws<ArgumentException>(() => Ensamblaje.ResolverParametro("Grosor", Disponibles));
            Assert.Contains("'Grosor'", ex.Message);
            Assert.Contains("Width (Anchura)", ex.Message);
        }

        [Fact]
        public void ConversionDeValores()
        {
            var opciones = Paleta()[0].Parametros.Single(x => x.Clave == "Mode").Opciones;
            Assert.Equal(3.6, Ensamblaje.ConvertirValor(J("3.6"), "double", null));
            Assert.Equal(3.6, Ensamblaje.ConvertirValor(J("\"3.6\""), "double", null));
            Assert.Equal(0, Ensamblaje.ConvertirValor(J("\"fijo\""), "long", opciones));
            Assert.Equal(1, Ensamblaje.ConvertirValor(J("1"), "long", opciones));
            Assert.Equal(true, Ensamblaje.ConvertirValor(J("true"), "bool", null));
            Assert.Equal("abc", Ensamblaje.ConvertirValor(J("\"abc\""), "string", null));
            var ex = Assert.Throws<ArgumentException>(() => Ensamblaje.ConvertirValor(J("\"curvo\""), "long", opciones));
            Assert.Contains("Fijo (0)", ex.Message);
            Assert.Throws<ArgumentException>(() => Ensamblaje.ConvertirValor(J("5"), "long", opciones));       // fuera de la lista
            Assert.Throws<ArgumentException>(() => Ensamblaje.ConvertirValor(J("\"ancho\""), "double", null));
            Assert.Throws<ArgumentException>(() => Ensamblaje.ConvertirValor(J("\"si\""), "bool", null));
        }

        [Fact]
        public void ComparacionConTolerancia()
        {
            Assert.True(Ensamblaje.Iguales(3.6, 3.60004));
            Assert.False(Ensamblaje.Iguales(3.6, 3.6002));
            Assert.True(Ensamblaje.Iguales(1, 1L));
            Assert.True(Ensamblaje.Iguales(true, true));
            Assert.True(Ensamblaje.Iguales("a", "a"));
            Assert.False(Ensamblaje.Iguales("a", "b"));
            Assert.False(Ensamblaje.Iguales(1.0, null));
        }

        // ---------------------------------------------------------------- punto de enganche
        private static readonly IList<PuntoPieza> Puntos = new List<PuntoPieza>
        {
            new PuntoPieza { Indice = 0, Desplazamiento = 0, Cota = 0, Codigos = new[] { "Crown" } },
            new PuntoPieza { Indice = 1, Desplazamiento = 3.6, Cota = -0.072, Codigos = new[] { "ETW" } },
            new PuntoPieza { Indice = 2, Desplazamiento = 3.6, Cota = -0.272, Codigos = new[] { "ETW_Sub" } },
        };

        [Fact]
        public void PuntoEnganchadoPorPosicion()
        {
            Assert.Equal(2, Ensamblaje.PuntoEnganchado(Puntos, 3.6, -0.2725).Indice);
            Assert.Equal(1, Ensamblaje.PuntoEnganchado(Puntos, 3.6004, -0.072).Indice);
            Assert.Null(Ensamblaje.PuntoEnganchado(Puntos, 1.0, 0));
            Assert.Null(Ensamblaje.PuntoEnganchado(null, 0, 0));
        }

        [Fact]
        public void PuntoDeEnganche()
        {
            Assert.Equal(1, Ensamblaje.ElegirPuntoEnganche(Puntos, null));      // el más alejado y, a igualdad, el más alto
            Assert.Equal(2, Ensamblaje.ElegirPuntoEnganche(Puntos, "2"));
            Assert.Equal(0, Ensamblaje.ElegirPuntoEnganche(Puntos, "crown"));
            var ex = Assert.Throws<ArgumentException>(() => Ensamblaje.ElegirPuntoEnganche(Puntos, "9"));
            Assert.Contains("ETW_Sub", ex.Message);
            Assert.Throws<InvalidOperationException>(() => Ensamblaje.ElegirPuntoEnganche(new List<PuntoPieza>(), null));
        }
    }
}
