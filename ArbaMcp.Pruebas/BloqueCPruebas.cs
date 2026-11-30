using System;
using System.Linq;
using ArbaMcp.Nucleo;
using Xunit;

namespace ArbaMcp.Pruebas
{
    /// <summary>1.25.0, bloque C: acciones de la herramienta superficie.</summary>
    public class BloqueCPruebas
    {
        [Fact]
        public void LasAccionesSeNormalizanYLasDesconocidasDanError()
        {
            Assert.Equal("crear", SuperficieAcciones.Normalizar(" Crear "));
            Assert.Equal("quitar_contorno", SuperficieAcciones.Normalizar("quitar contorno"));
            Assert.Equal("rotura", SuperficieAcciones.Normalizar("lineas_rotura"));
            var ex = Assert.Throws<ArgumentException>(() => SuperficieAcciones.Normalizar("borrar"));
            Assert.Contains("crear, pegar, rotura, contorno, quitar_contorno", ex.Message);
        }

        [Fact]
        public void TiposDeContornoDeUnaTinYDeUnaSuperficieDeCorredor()
        {
            Assert.Equal("Outer", SuperficieAcciones.TipoContornoTin(null).Api);
            Assert.Equal("Hide", SuperficieAcciones.TipoContornoTin("ocultar").Api);
            Assert.Equal("Show", SuperficieAcciones.TipoContornoTin("Mostrar").Api);
            Assert.Throws<ArgumentException>(() => SuperficieAcciones.TipoContornoTin("recorte"));
            Assert.Equal("talud_automatico", SuperficieAcciones.TipoContornoCorredor(null));
            Assert.Equal("exterior_poligono", SuperficieAcciones.TipoContornoCorredor("exterior"));
            Assert.Throws<ArgumentException>(() => SuperficieAcciones.TipoContornoCorredor("ocultar"));
        }

        [Fact]
        public void ElContornoQueSeQuitaPorIndiceONombre()
        {
            var c = new[] { "Exterior [Outer]", "Isleta [Hide]" };
            Assert.Equal(1, SuperficieAcciones.IndiceContorno(c, "isleta"));
            Assert.Equal(0, SuperficieAcciones.IndiceContorno(c, "0"));
            var ex = Assert.Throws<ArgumentException>(() => SuperficieAcciones.IndiceContorno(c, "Otra"));
            Assert.Contains("1: Isleta [Hide]", ex.Message);
            Assert.Throws<ArgumentException>(() => SuperficieAcciones.IndiceContorno(new string[0], "0"));
        }

        // Uso real de la 1.25.0 (30/11/2026): contornos leídos con Count + indexador y contornos rotos por una polilínea borrada
        [Fact]
        public void UnContornoSanoSeDescribeComoAntesYUnoRotoSeMarca()
        {
            var sano = new ContornoLeido { Nombre = "Exterior", Tipo = "Outer", Vertices = 12 };
            var sinVertices = new ContornoLeido { Nombre = "Isleta", Tipo = "Hide", Vertices = 0 };
            var ilegible = new ContornoLeido { Error = "SurfaceException: Failure" };
            Assert.Equal("Exterior [Outer]", SuperficieAcciones.Describir(sano));
            Assert.False(SuperficieAcciones.PareceRoto(sano));
            Assert.False(SuperficieAcciones.PareceRoto(new ContornoLeido { Nombre = "X" }));   // vértices sin contar: no se marca
            Assert.True(SuperficieAcciones.PareceRoto(sinVertices));
            Assert.Equal("Isleta [Hide] (posiblemente roto: sin vértices)", SuperficieAcciones.Describir(sinVertices));
            Assert.Equal("(sin nombre) (posiblemente roto: no se puede leer, SurfaceException: Failure)", SuperficieAcciones.Describir(ilegible));
            // quitar_contorno sigue encontrando el contorno roto por su nombre
            var textos = new[] { sano, sinVertices }.Select(SuperficieAcciones.Describir).ToList();
            Assert.Equal(1, SuperficieAcciones.IndiceContorno(textos, "isleta"));
            Assert.Equal(new[] { 1, 2 }, SuperficieAcciones.IndicesRotos(new[] { sano, sinVertices, ilegible }));
        }

        [Fact]
        public void AvisosDeContornoNoBorrarLaPolilineaYContornosRotos()
        {
            Assert.Contains("No borres la polilínea o línea característica '2A3F'", SuperficieAcciones.AvisoNoBorrarPoligono("2A3F"));
            Assert.Contains("quitar_contorno", SuperficieAcciones.AvisoNoBorrarPoligono("2A3F"));
            Assert.Null(SuperficieAcciones.AvisoContornosRotos(new[] { new ContornoLeido { Nombre = "Exterior", Tipo = "Outer", Vertices = 4 } }));
            Assert.Null(SuperficieAcciones.AvisoContornosRotos(null));
            var aviso = SuperficieAcciones.AvisoContornosRotos(new[] { new ContornoLeido { Nombre = "Exterior", Tipo = "Outer", Vertices = 4 }, new ContornoLeido { Nombre = "Viejo", Tipo = "Outer", Vertices = 0 } });
            Assert.Contains("un contorno que parece roto: 1: Viejo [Outer]", aviso);
        }

        [Fact]
        public void ElErrorDeUnContornoRechazadoExplicaLaCausaYComoQuitarla()
        {
            var conRoto = new[] { new ContornoLeido { Nombre = "Exterior", Tipo = "Outer", Error = "SurfaceException: Failure" } };
            var e1 = SuperficieAcciones.ErrorContornoRechazado("SurfaceException: Failure", conRoto);
            Assert.StartsWith("Civil 3D no pudo añadir el contorno (SurfaceException: Failure). La superficie no cambia.", e1);
            Assert.Contains("el contorno 0: Exterior [Outer]", e1);
            Assert.Contains("contorno = '0'", e1);
            var sinRoto = new[] { new ContornoLeido { Nombre = "Exterior", Tipo = "Outer", Vertices = 8 } };
            var e2 = SuperficieAcciones.ErrorContornoRechazado("SurfaceException: Failure", sinRoto);
            Assert.Contains("polilínea que después se borró", e2);
            Assert.Contains("Contornos actuales (índice: nombre): 0: Exterior [Outer].", e2);
            Assert.Contains("ninguno", SuperficieAcciones.ErrorContornoRechazado(null, null));
        }
    }
}
