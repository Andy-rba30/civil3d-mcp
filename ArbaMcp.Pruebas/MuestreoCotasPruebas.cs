using System;
using System.Text.Json;
using ArbaMcp.Nucleo;
using Xunit;

namespace ArbaMcp.Pruebas
{
    /// <summary>1.26.0: cota_superficie con muchos puntos (puntos, malla, alineamiento) en una llamada.</summary>
    public class MuestreoCotasPruebas
    {
        private static JsonElement J(string s) { using (var d = JsonDocument.Parse(s)) return d.RootElement.Clone(); }

        [Fact]
        public void UnSoloModoPorLlamada()
        {
            Assert.Equal(MuestreoCotas.Modo.Punto, MuestreoCotas.ElegirModo(J("{\"superficie\":\"T\",\"x\":1,\"y\":2}")));
            Assert.Equal(MuestreoCotas.Modo.Puntos, MuestreoCotas.ElegirModo(J("{\"puntos\":\"[[1,2]]\"}")));
            Assert.Equal(MuestreoCotas.Modo.Malla, MuestreoCotas.ElegirModo(J("{\"malla\":{}}")));
            Assert.Equal(MuestreoCotas.Modo.Eje, MuestreoCotas.ElegirModo(J("{\"alineamiento\":\"Eje 1\",\"paso\":10}")));
            Assert.Contains("un solo modo", Assert.Throws<ArgumentException>(() => MuestreoCotas.ElegirModo(J("{\"x\":1,\"y\":2,\"malla\":{}}"))).Message);
            Assert.Contains("'x' e 'y'", Assert.Throws<ArgumentException>(() => MuestreoCotas.ElegirModo(J("{\"x\":1}"))).Message);
            Assert.Throws<ArgumentException>(() => MuestreoCotas.ElegirModo(J("{\"superficie\":\"T\"}")));
        }

        [Fact]
        public void PuntosComoParesOObjetos()
        {
            var p = MuestreoCotas.LeerPuntos(J("[[1,2],{\"x\":3,\"y\":\"4,5\"}]"));
            Assert.Equal(2, p.Count);
            Assert.Equal((3.0, 4.5), p[1]);
            Assert.Throws<ArgumentException>(() => MuestreoCotas.LeerPuntos(J("[]")));
            Assert.Contains("punto 2", Assert.Throws<ArgumentException>(() => MuestreoCotas.LeerPuntos(J("[[1,2],[3]]"))).Message);
            Assert.Throws<ArgumentException>(() => MuestreoCotas.LeerPuntos(J("{\"x\":1}")));
        }

        [Fact]
        public void MallaConNodosEnLosBordesYTope()
        {
            var m = MuestreoCotas.LeerMalla(J("{\"xmin\":0,\"ymin\":0,\"xmax\":100,\"ymax\":50,\"paso\":10}"));
            Assert.Equal(11, m.Nx);
            Assert.Equal(6, m.Ny);
            Assert.Equal(100, m.X(10));
            Assert.Equal(50, m.Y(5));
            // un paso que no divide el lado: el último nodo no pasa de xmax
            var m2 = MuestreoCotas.LeerMalla(J("{\"xmin\":0,\"ymin\":0,\"xmax\":25,\"ymax\":10,\"paso\":10}"));
            Assert.Equal(3, m2.Nx);
            Assert.Contains("nodos", Assert.Throws<ArgumentException>(() => MuestreoCotas.LeerMalla(J("{\"xmin\":0,\"ymin\":0,\"xmax\":10000,\"ymax\":10000,\"paso\":1}"))).Message);
            Assert.Throws<ArgumentException>(() => MuestreoCotas.LeerMalla(J("{\"xmin\":0,\"ymin\":0,\"xmax\":10,\"ymax\":10,\"paso\":0}")));
            Assert.Throws<ArgumentException>(() => MuestreoCotas.LeerMalla(J("{\"xmin\":10,\"ymin\":0,\"xmax\":0,\"ymax\":10,\"paso\":1}")));
            Assert.Contains("'ymax'", Assert.Throws<ArgumentException>(() => MuestreoCotas.LeerMalla(J("{\"xmin\":0,\"ymin\":0,\"xmax\":10,\"paso\":1}"))).Message);
        }

        [Fact]
        public void ProgresivasConLaUltimaSiempre()
        {
            var r = MuestreoCotas.Progresivas(0, 95, 20, null, null, 1000);
            Assert.Equal(new double[] { 0, 20, 40, 60, 80, 95 }, r);
            var r2 = MuestreoCotas.Progresivas(0, 100, 20, 10, 50, 1000);
            Assert.Equal(new double[] { 10, 30, 50 }, r2);
            Assert.Contains("fuera del eje", Assert.Throws<ArgumentException>(() => MuestreoCotas.Progresivas(0, 100, 10, -5, null, 1000)).Message);
            Assert.Throws<ArgumentException>(() => MuestreoCotas.Progresivas(0, 100, 0, null, null, 1000));
            Assert.Throws<ArgumentException>(() => MuestreoCotas.Progresivas(0, 100, 10, 50, 50, 1000));
            Assert.Contains("progresivas", Assert.Throws<ArgumentException>(() => MuestreoCotas.Progresivas(0, 1000, 1, null, null, 100)).Message);
        }

        [Fact]
        public void DesplazamientosPorDefectoCero()
        {
            Assert.Equal(new double[] { 0 }, MuestreoCotas.LeerDesplazamientos(default));
            Assert.Equal(new double[] { -10, 0, 10 }, MuestreoCotas.LeerDesplazamientos(J("[-10,0,10]")));
            Assert.Equal(new double[] { 5 }, MuestreoCotas.LeerDesplazamientos(J("5")));
            Assert.Throws<ArgumentException>(() => MuestreoCotas.LeerDesplazamientos(J("{\"a\":1}")));
        }

        [Fact]
        public void FueraDeLaExtensionNoSePregunta()
        {
            Assert.True(MuestreoCotas.EnExtension(5, 5, 0, 0, 10, 10));
            Assert.True(MuestreoCotas.EnExtension(10, 0, 0, 0, 10, 10));
            Assert.False(MuestreoCotas.EnExtension(10.1, 5, 0, 0, 10, 10));
        }
    }
}
