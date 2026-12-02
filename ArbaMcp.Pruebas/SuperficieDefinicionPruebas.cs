using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using ArbaMcp.Nucleo;
using Xunit;

namespace ArbaMcp.Pruebas
{
    /// <summary>
    /// 1.26.0 (B-1.1, B-1.2, B-8.1 a B-8.3 y B-5.2): acciones nuevas de la herramienta superficie (dem, reemplazar_datos,
    /// elevar, operaciones, quitar_operacion, activar_operacion y contorno con vértices), lo que se decide sin Civil 3D.
    /// </summary>
    public class SuperficieDefinicionPruebas
    {
        // ------------------------------------------------------------------ nombres de acción
        [Fact]
        public void LasAccionesNuevasSeNormalizanConSusAlias()
        {
            Assert.Equal("dem", SuperficieAcciones.Normalizar(" DEM "));
            Assert.Equal("dem", SuperficieAcciones.Normalizar("añadir dem"));
            Assert.Equal("reemplazar_datos", SuperficieAcciones.Normalizar("reemplazar datos"));
            Assert.Equal("elevar", SuperficieAcciones.Normalizar("Elevar"));
            Assert.Equal("operaciones", SuperficieAcciones.Normalizar("definicion"));
            Assert.Equal("quitar_operacion", SuperficieAcciones.Normalizar("quitar operacion"));
            Assert.Equal("activar_operacion", SuperficieAcciones.Normalizar("activar_operacion"));
            var ex = Assert.Throws<ArgumentException>(() => SuperficieAcciones.Normalizar("rehacer"));
            Assert.Contains("crear, pegar, rotura, contorno, quitar_contorno, dem, reemplazar_datos, elevar, operaciones, quitar_operacion, activar_operacion", ex.Message);
        }

        [Fact]
        public void SoloOperacionesEsLecturaYNoLanzaConAccionesDesconocidas()
        {
            Assert.True(SuperficieAcciones.EsLectura("operaciones"));
            Assert.True(SuperficieAcciones.EsLectura(" Operaciones "));
            Assert.True(SuperficieAcciones.EsLectura("listar_operaciones"));
            Assert.False(SuperficieAcciones.EsLectura("elevar"));
            Assert.False(SuperficieAcciones.EsLectura("quitar_operacion"));
            Assert.False(SuperficieAcciones.EsLectura(null));
            Assert.False(SuperficieAcciones.EsLectura("no_existe"));
        }

        // ------------------------------------------------------------------ archivo de datos (dem y reemplazar_datos)
        private static string ArchivoTemporal(string extension, int bytes)
        {
            string ruta = Path.Combine(Path.GetTempPath(), "arba_prueba_" + Guid.NewGuid().ToString("N") + extension);
            File.WriteAllBytes(ruta, new byte[bytes]);
            return ruta;
        }

        [Fact]
        public void UnDemConocidoPasaSinAvisoYDaSuTamano()
        {
            string ruta = ArchivoTemporal(".TIF", 2048);
            try
            {
                var info = DatosSuperficie.Comprobar("  " + ruta + "  ", OperacionesSuperficie.Dem);
                Assert.Equal(Path.GetFullPath(ruta), info.Ruta);
                Assert.Equal(".tif", info.Extension);
                Assert.Equal(2048, info.Bytes);
                Assert.Null(info.Aviso);
                Assert.Equal(Path.GetFileName(ruta), info.Nombre);
                Assert.Equal(2048L, info.ComoDiccionario()["bytes"]);
            }
            finally { File.Delete(ruta); }
        }

        [Fact]
        public void UnaExtensionDesconocidaSoloAvisa()
        {
            string ruta = ArchivoTemporal(".xyz", 10);
            try
            {
                var dem = DatosSuperficie.Comprobar(ruta, OperacionesSuperficie.Dem);
                Assert.Contains("'.xyz' no es una de las conocidas para un archivo DEM", dem.Aviso);
                var puntos = DatosSuperficie.Comprobar(ruta, OperacionesSuperficie.ArchivoPuntos);
                Assert.Null(puntos.Aviso);
            }
            finally { File.Delete(ruta); }
        }

        [Fact]
        public void ElArchivoDebeExistirSerRutaCompletaYNoEstarVacio()
        {
            Assert.Contains("Falta el parámetro obligatorio 'archivo'", Assert.Throws<ArgumentException>(() => DatosSuperficie.Comprobar("  ", OperacionesSuperficie.Dem)).Message);
            Assert.Contains("ruta completa", Assert.Throws<ArgumentException>(() => DatosSuperficie.Comprobar("terreno.tif", OperacionesSuperficie.Dem)).Message);
            string noExiste = Path.Combine(Path.GetTempPath(), "arba_no_existe_" + Guid.NewGuid().ToString("N") + ".tif");
            Assert.Contains("No existe el archivo", Assert.Throws<ArgumentException>(() => DatosSuperficie.Comprobar(noExiste, OperacionesSuperficie.Dem)).Message);
            Assert.Contains("es una carpeta", Assert.Throws<ArgumentException>(() => DatosSuperficie.Comprobar(Path.GetTempPath(), OperacionesSuperficie.Dem)).Message);
            string vacio = ArchivoTemporal(".tif", 0);
            try { Assert.Contains("está vacío", Assert.Throws<ArgumentException>(() => DatosSuperficie.Comprobar(vacio, OperacionesSuperficie.Dem)).Message); }
            finally { File.Delete(vacio); }
        }

        [Fact]
        public void LaSobrecargaDeAddDemFileSaleDeLosParametros()
        {
            Assert.Equal(SobrecargaDem.SoloArchivo, DatosSuperficie.ElegirSobrecargaDem(null, null));
            Assert.Equal(SobrecargaDem.SoloArchivo, DatosSuperficie.ElegirSobrecargaDem("  ", null));
            Assert.Equal(SobrecargaDem.CotaNula, DatosSuperficie.ElegirSobrecargaDem(null, -9999));
            Assert.Equal(SobrecargaDem.SistemaCoordenadas, DatosSuperficie.ElegirSobrecargaDem("UTM84-18S", null));
            Assert.Equal(SobrecargaDem.SistemaCoordenadas, DatosSuperficie.ElegirSobrecargaDem("UTM84-18S", -9999));
            Assert.Throws<ArgumentException>(() => DatosSuperficie.ElegirSobrecargaDem(null, double.NaN));
        }

        [Fact]
        public void ElMetodoDeReemplazoEsNombrePorDefecto()
        {
            Assert.Equal(DatosSuperficie.MetodoNombre, DatosSuperficie.Metodo(null));
            Assert.Equal(DatosSuperficie.MetodoNombre, DatosSuperficie.Metodo(" Nombre "));
            Assert.Equal(DatosSuperficie.MetodoQuitarYAnadir, DatosSuperficie.Metodo("quitar_y_añadir"));
            Assert.Equal(DatosSuperficie.MetodoQuitarYAnadir, DatosSuperficie.Metodo("quitar y anadir"));
            var ex = Assert.Throws<ArgumentException>(() => DatosSuperficie.Metodo("borrar"));
            Assert.Contains("quitar_y_anadir", ex.Message);
        }

        [Fact]
        public void LasRutasSeComparanSinMayusculasNiSeparadores()
        {
            Assert.True(DatosSuperficie.MismaRuta("C:\\Proyectos\\Terreno.TIF", " c:/proyectos/terreno.tif "));
            Assert.False(DatosSuperficie.MismaRuta("C:\\Proyectos\\terreno.tif", "C:\\Proyectos\\nuevo\\terreno.tif"));
            Assert.False(DatosSuperficie.MismaRuta(null, "C:\\a.tif"));
            Assert.Null(DatosSuperficie.NormalizarRuta("  "));
            Assert.Equal("C:\\a\\b.tif", DatosSuperficie.NormalizarRuta("\"C:/a/b.tif\""));
        }

        [Fact]
        public void LaOperacionAnadidaSubeHastaSuIndice()
        {
            Assert.Equal(3, DatosSuperficie.SubidasParaVolver(5, 1));
            Assert.Equal(0, DatosSuperficie.SubidasParaVolver(5, 4));
            Assert.Equal(0, DatosSuperficie.SubidasParaVolver(1, 0));
            Assert.Throws<ArgumentException>(() => DatosSuperficie.SubidasParaVolver(3, 3));
            Assert.Throws<ArgumentException>(() => DatosSuperficie.SubidasParaVolver(0, 0));
        }

        [Fact]
        public void LaPropuestaDeQuitarYAnadirDiceElMetodo()
        {
            string s = DatosSuperficie.PropuestaQuitarYAnadir(2, "C:\\viejo.tif", "C:\\nuevo.tif");
            Assert.Contains("metodo=quitar_y_anadir", s);
            Assert.Contains("C:\\viejo.tif", s);
            Assert.Contains("No se reintenta", s);
        }

        // ------------------------------------------------------------------ elevar
        [Fact]
        public void ElDeltaEsObligatorioFinitoYDistintoDeCero()
        {
            Assert.Equal(-0.08, DatosSuperficie.LeerDelta(-0.08));
            Assert.Contains("Falta el parámetro obligatorio 'delta'", Assert.Throws<ArgumentException>(() => DatosSuperficie.LeerDelta(null)).Message);
            Assert.Contains("distinto de 0", Assert.Throws<ArgumentException>(() => DatosSuperficie.LeerDelta(0)).Message);
            Assert.Throws<ArgumentException>(() => DatosSuperficie.LeerDelta(double.PositiveInfinity));
            Assert.Equal("+0.25 m", DatosSuperficie.TextoDelta(0.25));
            Assert.Equal("-0.08 m", DatosSuperficie.TextoDelta(-0.08));
        }

        [Fact]
        public void LasCotasDebenDesplazarseElDeltaConUnMilimetro()
        {
            Assert.True(DatosSuperficie.CotasDesplazadas(100, 150, 99.92, 149.92, -0.08));
            Assert.True(DatosSuperficie.CotasDesplazadas(100, 150, 99.9209, 149.9191, -0.08));
            Assert.False(DatosSuperficie.CotasDesplazadas(100, 150, 99.918, 149.92, -0.08));
            Assert.False(DatosSuperficie.CotasDesplazadas(100, 150, 100, 150, -0.08));
            Assert.False(DatosSuperficie.CotasDesplazadas(null, 150, 99.92, 149.92, -0.08));
            Assert.False(DatosSuperficie.CotasDesplazadas(100, double.NaN, 99.92, 149.92, -0.08));
        }

        // ------------------------------------------------------------------ quitar_operacion
        [Fact]
        public void LaOperacionDelCorredorNoSeQuitaYLasDeDatosAvisan()
        {
            var cor = new OperacionSuperficie { Indice = 0, Tipo = "desde_corredor", Clase = "SurfaceOperationCreatedFromCorridor" };
            Assert.Contains("no se quita", Assert.Throws<ArgumentException>(() => DatosSuperficie.ComprobarQuitable(cor)).Message);
            Assert.Contains("no se desactiva", Assert.Throws<ArgumentException>(() => DatosSuperficie.ComprobarQuitable(cor, desactivar: true)).Message);
            var dem = new OperacionSuperficie { Indice = 1, Tipo = OperacionesSuperficie.Dem, Archivo = "terreno.tif", Activa = true };
            DatosSuperficie.ComprobarQuitable(dem);
            Assert.Contains("1: dem 'terreno.tif'", DatosSuperficie.AvisoQuitar(dem));
            Assert.Null(DatosSuperficie.AvisoQuitar(new OperacionSuperficie { Indice = 2, Tipo = OperacionesSuperficie.Elevar, Delta = 0.5 }));
        }

        [Fact]
        public void ReemplazarDatosEligeLaUnicaOperacionConArchivoYQuitarPrevéLaLista()
        {
            var ops = new List<OperacionSuperficie>
            {
                new OperacionSuperficie { Indice = 0, Tipo = OperacionesSuperficie.Pegar, Superficie = "Terreno base", Activa = true },
                new OperacionSuperficie { Indice = 1, Tipo = OperacionesSuperficie.Dem, Archivo = "dron.tif", Ruta = "C:\\Datos\\dron.tif", Activa = true },
                new OperacionSuperficie { Indice = 2, Tipo = OperacionesSuperficie.Elevar, Delta = -0.08, Activa = true }
            };
            Assert.Equal(1, OperacionesSuperficie.Resolver(ops, null, OperacionesSuperficie.TieneArchivo));
            Assert.Equal(2, OperacionesSuperficie.Resolver(ops, "elevar"));
            var resto = OperacionesSuperficie.SinOperacion(ops, 1);
            Assert.Equal(new[] { "0: pegar 'Terreno base'", "1: elevar '-0.08'" }, resto.Select(OperacionesSuperficie.Describir).ToArray());
        }

        // ------------------------------------------------------------------ contorno con vértices
        private static JsonElement Json(string s) { using (var d = JsonDocument.Parse(s)) return d.RootElement.Clone(); }

        [Fact]
        public void UnCuadradoCerradoQuitaElVerticeDeCierreYDaSuArea()
        {
            var p = ContornoVertices.Leer(Json("[[0,0],[10,0],[10,10],[0,10],[0,0]]"));
            Assert.Equal(4, p.Puntos.Count);
            Assert.Equal(1, p.Quitados);
            Assert.Equal(100, p.Area, 9);
            var c = p.Cerrado();
            Assert.Equal(5, c.Count);
            Assert.Equal(c[0].X, c[4].X);
            Assert.Equal(c[0].Y, c[4].Y);
        }

        [Fact]
        public void LosVerticesAceptanTextoObjetosYZetaQueSeIgnora()
        {
            var p = ContornoVertices.Leer(Json("\"[[0,0,5],{\\\"x\\\":4,\\\"y\\\":0},[\\\"4\\\",\\\"3\\\"]]\""));
            Assert.Equal(3, p.Puntos.Count);
            Assert.Equal(6, p.Area, 9);
        }

        [Fact]
        public void LosVerticesRepetidosSeguidosSeQuitan()
        {
            var p = ContornoVertices.Leer(Json("[[0,0],[0,0],[5,0],[5,5],[5,5]]"));
            Assert.Equal(3, p.Puntos.Count);
            Assert.Equal(2, p.Quitados);
        }

        [Fact]
        public void MenosDeTresPuntosDistintosOAreaNulaDanError()
        {
            Assert.Contains("al menos 3 puntos distintos", Assert.Throws<ArgumentException>(() => ContornoVertices.Leer(Json("[[0,0],[1,1]]"))).Message);
            Assert.Contains("al menos 3 puntos distintos", Assert.Throws<ArgumentException>(() => ContornoVertices.Leer(Json("[[0,0],[1,1],[0,0]]"))).Message);
            Assert.Contains("alineados", Assert.Throws<ArgumentException>(() => ContornoVertices.Leer(Json("[[0,0],[1,1],[2,2]]"))).Message);
            // Coordenadas UTM grandes y alineadas: el área relativa al primer vértice no inventa superficie
            Assert.Contains("alineados", Assert.Throws<ArgumentException>(() => ContornoVertices.Leer(Json("[[500000.1,8000000.2],[500100.1,8000100.2],[500200.1,8000200.2]]"))).Message);
        }

        [Fact]
        public void LasCoordenadasUtmGrandesDanElAreaExacta()
        {
            var p = ContornoVertices.Leer(Json("[[500000,8000000],[500020,8000000],[500020,8000015],[500000,8000015]]"));
            Assert.Equal(300, p.Area, 6);
        }

        [Fact]
        public void UnVerticeMalFormadoDiceCual()
        {
            Assert.Contains("El vértice 2", Assert.Throws<ArgumentException>(() => ContornoVertices.Leer(Json("[[0,0],[1],[2,2]]"))).Message);
            Assert.Contains("El vértice 1", Assert.Throws<ArgumentException>(() => ContornoVertices.Leer(Json("[[\"a\",0],[1,0],[2,2]]"))).Message);
            Assert.Contains("debe ser una lista", Assert.Throws<ArgumentException>(() => ContornoVertices.Leer(Json("{\"x\":1}"))).Message);
            Assert.Contains("JSON válido", Assert.Throws<ArgumentException>(() => ContornoVertices.Leer(Json("\"[[0,0],\""))).Message);
            Assert.Contains("no es un número finito", Assert.Throws<ArgumentException>(() => ContornoVertices.Validar(new[] { new Punto2(0, 0), new Punto2(double.NaN, 1), new Punto2(1, 1) })).Message);
        }
    }
}
