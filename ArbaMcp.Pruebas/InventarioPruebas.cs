using System;
using System.Collections.Generic;
using System.Linq;
using ArbaMcp.Nucleo;
using Xunit;

namespace ArbaMcp.Pruebas
{
    // Clases falsas con los nombres y propiedades de las operaciones de superficie de la API (catálogo de memoria-firma):
    // OperacionesSuperficie las lee por reflexión, como en Civil 3D.
    public class SurfaceOperationAddDEMFile { public bool Enabled { get; set; } = true; public string DEMFileName { get; set; } }
    public class SurfaceOperationAddPointFile { public bool Enabled { get; set; } = true; public string PointFileName { get; set; } }
    public class SurfaceOperationPasteSurface { public bool Enabled { get; set; } = true; public IdFalso SurfaceId { get; set; } }
    public class SurfaceOperationRaise { public bool Enabled { get; set; } = true; public double DeltaElevation { get; set; } }
    public class SurfaceOperationAddBoundary { public bool Enabled { get; set; } = true; public string Name { get; set; } public TipoContornoFalso BoundaryType { get; set; } }
    public class SurfaceOperationDeleteLine { public bool Enabled { get; set; } = true; }
    public class SurfaceOperationRota { public bool Enabled => throw new InvalidOperationException("rota"); }
    public enum TipoContornoFalso { Outer, Hide, Show }
    public class IdFalso { public string Handle; }

    /// <summary>
    /// 1.26.0 (B-14.1, B-8.3, B-1.2): lectura de la definición de una superficie (OperacionesSuperficie) y lo que
    /// inventario_dibujo decide sin Civil 3D (Inventario, RecuentoInventario). Nombres genéricos; ningún dato real.
    /// </summary>
    public class InventarioPruebas
    {
        private static readonly Dictionary<string, string> Nombres = new Dictionary<string, string> { ["2A"] = "Terreno", ["2B"] = "Corredor 1 - Top" };
        private static string NombreDe(object id) => id is IdFalso f && Nombres.TryGetValue(f.Handle, out var n) ? n : null;

        private static List<OperacionSuperficie> Definicion() => new object[]
        {
            new SurfaceOperationAddDEMFile { DEMFileName = @"C:\Proyectos\entradas\terreno.tif" },
            new SurfaceOperationPasteSurface { SurfaceId = new IdFalso { Handle = "2B" } },
            new SurfaceOperationAddBoundary { Name = "Exterior", BoundaryType = TipoContornoFalso.Outer },
            new SurfaceOperationRaise { DeltaElevation = -0.08, Enabled = false },
            new SurfaceOperationAddPointFile { PointFileName = "C:/Proyectos/entradas/puntos.csv" },
            new SurfaceOperationDeleteLine()
        }.Select((o, i) => OperacionesSuperficie.Leer(o, i, NombreDe)).ToList();

        // ---------------------------------------------------------------- lectura de operaciones
        [Fact]
        public void LeeCadaTipoConSusDatos()
        {
            var d = Definicion();
            Assert.Equal(new[] { "dem", "pegar", "contorno", "elevar", "archivo_puntos", "DeleteLine" }, d.Select(o => o.Tipo));
            Assert.Equal("terreno.tif", d[0].Archivo);
            Assert.Equal(@"C:\Proyectos\entradas\terreno.tif", d[0].Ruta);
            Assert.Equal("Corredor 1 - Top", d[1].Superficie);
            Assert.Equal("Exterior", d[2].Nombre);
            Assert.Equal("Outer", d[2].TipoContorno);
            Assert.Equal(-0.08, d[3].Delta.Value, 9);
            Assert.False(d[3].Activa);
            Assert.True(d[0].Activa);
            Assert.Equal("puntos.csv", d[4].Archivo);
            Assert.Equal(Enumerable.Range(0, 6), d.Select(o => o.Indice));
        }

        [Fact]
        public void UnaOperacionQueNoSeLeeNoRompeLaLista()
        {
            var o = OperacionesSuperficie.Leer(new SurfaceOperationRota(), 3, NombreDe);
            Assert.Equal("Rota", o.Tipo);
            Assert.Null(o.Activa);
            var nula = OperacionesSuperficie.Leer(null, 4, NombreDe);
            Assert.Equal("desconocida", nula.Tipo);
            Assert.NotNull(nula.Error);
        }

        [Fact]
        public void ElDiccionarioSoloLlevaLosDatosQueTiene()
        {
            var d = Definicion();
            var dem = d[0].ComoDiccionario();
            Assert.Equal("dem", dem["tipo"]);
            Assert.Equal("terreno.tif", dem["archivo"]);
            Assert.False(dem.ContainsKey("delta"));
            var elevar = d[3].ComoDiccionario();
            Assert.Equal(-0.08, (double)elevar["delta"], 9);
            Assert.False(elevar.ContainsKey("archivo"));
        }

        [Theory]
        [InlineData(@"C:\a\b\terreno.tif", "terreno.tif")]
        [InlineData("C:/a/b/puntos.csv", "puntos.csv")]
        [InlineData("solo.tif", "solo.tif")]
        [InlineData("  ", null)]
        [InlineData(null, null)]
        public void NombreDeArchivoSinCarpeta(string ruta, string esperado) => Assert.Equal(esperado, OperacionesSuperficie.NombreArchivo(ruta));

        [Fact]
        public void TiposSinTablaQuedanConElNombreDeLaClase()
        {
            Assert.Equal("SwapEdge", OperacionesSuperficie.Normalizar("SurfaceOperationSwapEdge"));
            Assert.Equal("desconocida", OperacionesSuperficie.Normalizar(""));
            Assert.Equal("simplificar", OperacionesSuperficie.Normalizar("SurfaceOperationSimplify"));
        }

        // ---------------------------------------------------------------- elegir una operación (quitar, activar, reemplazar_datos)
        [Theory]
        [InlineData("2", 2)]
        [InlineData("dem", 0)]
        [InlineData("TERRENO.TIF", 0)]
        [InlineData("Corredor 1 - Top", 1)]
        [InlineData("exterior", 2)]
        [InlineData("elevar", 3)]
        public void ResuelvePorIndiceTipoArchivoSuperficieONombre(string cual, int indice)
            => Assert.Equal(indice, OperacionesSuperficie.Resolver(Definicion(), cual));

        [Fact]
        public void UnIndiceQueNoExisteDaErrorConLaLista()
        {
            var ex = Assert.Throws<ArgumentException>(() => OperacionesSuperficie.Resolver(Definicion(), "9"));
            Assert.Contains("índice 9", ex.Message);
            Assert.Contains("0: dem 'terreno.tif'", ex.Message);
            Assert.Contains("3: elevar '-0.08' (desactivada)", ex.Message);
        }

        [Fact]
        public void UnTipoRepetidoPideElIndice()
        {
            var d = Definicion();
            d.Add(OperacionesSuperficie.Leer(new SurfaceOperationAddDEMFile { DEMFileName = "otro.tif" }, 6, NombreDe));
            var ex = Assert.Throws<ArgumentException>(() => OperacionesSuperficie.Resolver(d, "dem"));
            Assert.Contains("coincide con 2", ex.Message);
            Assert.Equal(6, OperacionesSuperficie.Resolver(d, "otro.tif"));
        }

        [Fact]
        public void ConFiltroSoloCuentanLasOperacionesConArchivo()
        {
            var d = Definicion();
            Assert.Equal(4, OperacionesSuperficie.Resolver(d, "archivo_puntos", OperacionesSuperficie.TieneArchivo));
            Assert.Throws<ArgumentException>(() => OperacionesSuperficie.Resolver(d, "1", OperacionesSuperficie.TieneArchivo));
            // Sin 'cual' y con dos posibles (DEM y puntos): pide cuál
            var ex = Assert.Throws<ArgumentException>(() => OperacionesSuperficie.Resolver(d, null, OperacionesSuperficie.TieneArchivo));
            Assert.Contains("hay 2 posibles", ex.Message);
            // Con una sola posible, se elige sola
            Assert.Equal(0, OperacionesSuperficie.Resolver(d.Take(3).ToList(), null, OperacionesSuperficie.TieneArchivo));
        }

        [Fact]
        public void SinOperacionCorreLosIndices()
        {
            var resto = OperacionesSuperficie.SinOperacion(Definicion(), 1);
            Assert.Equal(5, resto.Count);
            Assert.Equal(new[] { 0, 1, 2, 3, 4 }, resto.Select(o => o.Indice));
            Assert.Equal("dem, contorno, elevar(off), archivo_puntos, DeleteLine", OperacionesSuperficie.Firma(resto));
        }

        // ---------------------------------------------------------------- inventario
        [Fact]
        public void SeccionesPorDefectoTodasYEnOrden()
        {
            Assert.Equal(Inventario.Secciones, Inventario.LeerSecciones(null));
            Assert.Equal(new[] { "ejes", "superficies" }, Inventario.LeerSecciones(new[] { "Superficies", "ejes", "ejes" }));
            var ex = Assert.Throws<ArgumentException>(() => Inventario.LeerSecciones(new[] { "ejes", "planos" }));
            Assert.Contains("planos", ex.Message);
            Assert.Contains("lineas_muestreo", ex.Message);
        }

        [Fact]
        public void NombreDelArchivoDeSalida()
        {
            var f = new DateTime(2026, 12, 2, 9, 5, 7);
            Assert.Equal("inventario_prueba_20261202_090507.json", Inventario.NombreArchivo(@"C:\Proyectos\prueba.dwg", f));
            Assert.Equal("inventario_Dibujo1_20261202_090507.json", Inventario.NombreArchivo("Dibujo1", f));
            Assert.Equal("inventario_a_b_20261202_090507.json", Inventario.NombreArchivo("a:b.dwg", f));
            Assert.Equal("inventario_dibujo_20261202_090507.json", Inventario.NombreArchivo(null, f));
        }

        [Fact]
        public void LosPerfilesDeSuperficieLlevanMuestrasYLosDeDisenoSusPvis()
        {
            Assert.False(Inventario.PerfilConPvis("EG"));
            Assert.True(Inventario.PerfilConPvis("FG"));
            Assert.True(Inventario.PerfilConPvis("CurbReturn"));
            Assert.True(Inventario.PerfilConPvis(null));
        }

        [Fact]
        public void ProgresivasDeMuestraIncluyenLosExtremos()
        {
            var l = Inventario.ProgresivasMuestra(100, 200, 5);
            Assert.Equal(new[] { 100.0, 125, 150, 175, 200 }, l);
            Assert.Equal(new[] { 150.0 }, Inventario.ProgresivasMuestra(100, 200, 1));
            Assert.Empty(Inventario.ProgresivasMuestra(200, 100, 5));
            Assert.Empty(Inventario.ProgresivasMuestra(double.NaN, 100, 5));
            Assert.Equal(20, Inventario.ProgresivasMuestra(0, 831.3274).Count);
        }

        [Fact]
        public void CabeceraSinCarpetaDelDibujo()
        {
            var c = Inventario.Cabecera("1.26.0", new DateTime(2026, 12, 2, 10, 0, 0), @"C:\Proyectos\prueba.dwg");
            Assert.Equal(Inventario.Formato, c["formato"]);
            Assert.Equal("prueba.dwg", c["dibujo"]);
            Assert.Equal("2026-12-02 10:00:00", c["fecha"]);
        }

        [Fact]
        public void RecuentoEnOrdenYErrores()
        {
            var r = new RecuentoInventario();
            r.Sumar("ejes"); r.Sumar("pis", 3); r.Sumar("ejes"); r.Sumar("pvis", -2); r.Sumar("");
            r.Error("ejes", "Eje 1", "listar_pis: falló");
            Assert.Equal(new[] { "ejes", "pis", "pvis" }, r.ComoDiccionario().Keys);
            Assert.Equal(2, r.De("ejes"));
            Assert.Equal(0, r.De("pvis"));
            Assert.Equal(0, r.De("nada"));
            Assert.Single(r.Errores);
            Assert.Equal("Eje 1", r.Errores[0]["objeto"]);
        }
    }
}
