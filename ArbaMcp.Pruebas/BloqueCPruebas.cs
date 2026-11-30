using System;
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
    }
}
