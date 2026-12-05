using System;
using System.Collections.Generic;
using System.Linq;
using ArbaMcp.Nucleo;
using Xunit;

namespace ArbaMcp.Pruebas
{
    /// <summary>1.27.0: red_tuberias (redes de tuberías por gravedad para alcantarillas), lo que se decide sin Civil 3D.</summary>
    public class RedTuberiasPruebas
    {
        private static List<MedidaPieza> Lista() => new List<MedidaPieza>
        {
            new MedidaPieza { Familia = "Concrete Pipe", Tamano = "900 mm Concrete Pipe", Forma = "Circular", TipoPieza = "Pipe", Diametro = 0.9 },
            new MedidaPieza { Familia = "Concrete Pipe", Tamano = "1200 mm Concrete Pipe", Forma = "Circular", TipoPieza = "Pipe", Diametro = 1.2 },
            new MedidaPieza { Familia = "Corrugated Metal Pipe", Tamano = "900 mm CMP", Forma = "Circular", TipoPieza = "Pipe", Diametro = 0.9 },
            new MedidaPieza { Familia = "Rectangular Culvert", Tamano = "4000 x 3250", Forma = "Rectangular", TipoPieza = "Pipe", Ancho = 4.0, Alto = 3.25 },
            new MedidaPieza { Familia = "Rectangular Culvert", Tamano = "1200 x 600", Forma = "Rectangular", TipoPieza = "Pipe", Ancho = 1.2, Alto = 0.6 },
        };

        private static ObraTubo Obra(string forma, double? d = null, double? b = null, double? h = null, string material = null, string familia = null)
            => new ObraTubo { Id = "O1", Forma = forma, Diametro = d, Ancho = b, Alto = h, Material = material, Familia = familia, XEnt = 0, YEnt = 0, ZEnt = 10, XSal = 30, YSal = 40, ZSal = 9.5 };

        [Fact]
        public void AccionesYLecturas()
        {
            Assert.Equal(RedTuberias.Crear, RedTuberias.NormalizarAccion("crear_red_tuberias"));
            Assert.Equal(RedTuberias.ObrasDesdeCsv, RedTuberias.NormalizarAccion("Crear obras desde CSV"));
            Assert.Equal(RedTuberias.ListarPiezas, RedTuberias.NormalizarAccion("piezas"));
            Assert.Throws<ArgumentException>(() => RedTuberias.NormalizarAccion("borrar"));
            Assert.True(RedTuberias.EsLectura("leer"));
            Assert.True(RedTuberias.EsLectura("listar_piezas"));
            Assert.False(RedTuberias.EsLectura("agregar_tubo"));
            Assert.False(RedTuberias.EsLectura("no_existe"));
        }

        [Fact]
        public void FormasYMateriales()
        {
            Assert.Equal(RedTuberias.Circular, RedTuberias.NormalizarForma("TMC"));
            Assert.Equal(RedTuberias.Rectangular, RedTuberias.NormalizarForma("Cajón"));
            Assert.Equal(RedTuberias.Rectangular, RedTuberias.NormalizarForma("marco"));
            Assert.Throws<ArgumentException>(() => RedTuberias.NormalizarForma("ovalado"));
            Assert.Equal("tmc", RedTuberias.NormalizarMaterial("TMC"));
            Assert.Equal("concreto", RedTuberias.NormalizarMaterial("Hormigón"));
            Assert.Null(RedTuberias.NormalizarMaterial(""));
            Assert.True(RedTuberias.EsDelMaterial("Corrugated Metal Pipe", "tmc"));
            Assert.False(RedTuberias.EsDelMaterial("Corrugated Metal Pipe", "concreto"));
            Assert.True(RedTuberias.EsDelMaterial("Tubería circular de hormigón", "concreto"));
        }

        [Fact]
        public void UnidadesDelCatalogo()
        {
            Assert.Equal(0.001, RedTuberias.FactorAMetros("mm"));
            Assert.Equal(1.0, RedTuberias.FactorAMetros(""));
            Assert.Equal(0.0254, RedTuberias.FactorAMetros("in"));
            Assert.Throws<ArgumentException>(() => RedTuberias.FactorAMetros("furlong"));
        }

        [Fact]
        public void EligeLaMedidaExactaSinInventar()
        {
            var e = RedTuberias.ElegirTubo(Lista(), Obra(RedTuberias.Rectangular, b: 4.0, h: 3.25));
            Assert.Null(e.Error);
            Assert.Equal("4000 x 3250", e.Medida.Tamano);

            // 4,00 × 0,90 no está: error claro con las medidas que sí hay
            e = RedTuberias.ElegirTubo(Lista(), Obra(RedTuberias.Rectangular, b: 4.0, h: 0.9));
            Assert.Null(e.Medida);
            Assert.Contains("no está en la lista de piezas", e.Error);
            Assert.Contains("4 × 3.25", e.Error);
            Assert.Contains("No se inventa", e.Error);

            // Ø 0,90 sin material: dos familias, hay que elegir
            e = RedTuberias.ElegirTubo(Lista(), Obra(RedTuberias.Circular, d: 0.9));
            Assert.Null(e.Medida);
            Assert.Contains("Varias familias", e.Error);
            Assert.Equal("900 mm CMP", RedTuberias.ElegirTubo(Lista(), Obra(RedTuberias.Circular, d: 0.9, material: "tmc")).Medida.Tamano);
            Assert.Equal("900 mm Concrete Pipe", RedTuberias.ElegirTubo(Lista(), Obra(RedTuberias.Circular, d: 0.9, material: "concreto")).Medida.Tamano);
            Assert.Equal("900 mm Concrete Pipe", RedTuberias.ElegirTubo(Lista(), Obra(RedTuberias.Circular, d: 0.9, familia: "concrete")).Medida.Tamano);

            // tolerancia de 1 mm, y no más
            Assert.Null(RedTuberias.ElegirTubo(Lista(), Obra(RedTuberias.Circular, d: 0.9004, material: "tmc")).Error);
            Assert.NotNull(RedTuberias.ElegirTubo(Lista(), Obra(RedTuberias.Circular, d: 0.902, material: "tmc")).Error);

            // sin familias rectangulares
            e = RedTuberias.ElegirTubo(Lista().Where(p => p.Forma == "Circular").ToList(), Obra(RedTuberias.Rectangular, b: 4.0, h: 3.25));
            Assert.Contains("no tiene ninguna familia rectangular", e.Error);
        }

        [Fact]
        public void CotaDeFondoYEjeDelTubo()
        {
            Assert.Equal(10.45, RedTuberias.EjeDesdeFondo(10.0, 0.9), 10);
            Assert.Equal(11.625, RedTuberias.EjeDesdeFondo(10.0, 3.25), 10);
            Assert.Equal(10.0, RedTuberias.FondoDesdeEje(RedTuberias.EjeDesdeFondo(10.0, 3.25), 3.25), 10);
            var o = Obra(RedTuberias.Circular, d: 0.9);
            Assert.Equal(50.0, RedTuberias.Longitud2D(o), 10);
            Assert.Equal(0.01, RedTuberias.Pendiente(o), 10);
            Assert.Equal(3.25, Obra(RedTuberias.Rectangular, b: 4, h: 3.25).AltoInterior);
            Assert.Equal(0.9, o.AltoInterior);
        }

        [Fact]
        public void GiroDeLosCabezalesMiraHaciaFuera()
        {
            // tubo de oeste a este: la entrada mira al oeste (π) y la salida al este (0)
            Assert.Equal(Math.PI, RedTuberias.GiroCabezal(0, 0, 10, 0, true), 10);
            Assert.Equal(0.0, RedTuberias.GiroCabezal(0, 0, 10, 0, false), 10);
            // de norte a sur: la entrada mira al norte (π/2) y la salida al sur (3π/2)
            Assert.Equal(Math.PI / 2, RedTuberias.GiroCabezal(0, 10, 0, 0, true), 10);
            Assert.Equal(3 * Math.PI / 2, RedTuberias.GiroCabezal(0, 10, 0, 0, false), 10);
        }

        [Fact]
        public void ExtremosYEstructuras()
        {
            Assert.True(RedTuberias.EsInicio("entrada"));
            Assert.False(RedTuberias.EsInicio("Salida"));
            Assert.Throws<ArgumentException>(() => RedTuberias.EsInicio("medio"));
            Assert.Equal("nula", RedTuberias.NormalizarEstructuras(null, "nula"));
            Assert.Equal("cabezal", RedTuberias.NormalizarEstructuras("Cabezales", "nula"));
            Assert.Equal("ninguna", RedTuberias.NormalizarEstructuras("ninguna", "nula"));
            Assert.Throws<ArgumentException>(() => RedTuberias.NormalizarEstructuras("pozo", "nula"));
            Assert.Equal("C1-ENT", RedTuberias.NombreEstructura("C1", true));
            Assert.Equal("C1-SAL", RedTuberias.NombreEstructura("C1", false));
        }

        [Fact]
        public void ValidaLasObras()
        {
            Assert.Null(RedTuberias.Validar(Obra(RedTuberias.Circular, d: 0.9)));
            Assert.Contains("diametro", RedTuberias.Validar(Obra(RedTuberias.Circular)));
            Assert.Contains("ancho", RedTuberias.Validar(Obra(RedTuberias.Rectangular, b: 4)));
            var o = Obra(RedTuberias.Circular, d: 0.9); o.XSal = 0; o.YSal = 0;
            Assert.Contains("mismo punto", RedTuberias.Validar(o));
        }

        [Fact]
        public void LeeElCsvConPuntoYComa()
        {
            string csv = "﻿id;forma;ancho;alto;diámetro;x_ent;y_ent;z_ent;x_sal;y_sal;z_sal\r\n"
                + "0+320;tubo;;;0,90;528178.687;9401772.711;11.917;528173.27;9401760.893;11.80\r\n"
                + "D1;marco;4.00;3.25;;528000;9401000;10.5;528010;9400990;10.3\r\n"
                + "MAL;marco;4.00;;;528000;9401000;10.5;528010;9400990;10.3\r\n"
                + "X;tmc;;;0.9;1;1;1;1;1;1\r\n"
                + "D1;marco;4;3.25;;0;0;1;5;5;1\r\n"
                + "\r\n";
            var (obras, errores) = RedTuberias.LeerCsv(csv);
            Assert.Equal(2, obras.Count);
            Assert.Equal("0+320", obras[0].Id);
            Assert.Equal(RedTuberias.Circular, obras[0].Forma);
            Assert.Equal(0.9, obras[0].Diametro);
            Assert.Equal(11.917, obras[0].ZEnt);
            Assert.Equal(528173.27, obras[0].XSal);
            Assert.Equal(RedTuberias.Rectangular, obras[1].Forma);
            Assert.Equal(3.25, obras[1].Alto);
            Assert.Equal(3, errores.Count);
            Assert.Contains("Fila 3 (MAL)", errores[0]);
            Assert.Contains("Fila 4 (X)", errores[1]);
            Assert.Contains("mismo punto", errores[1]);
            Assert.Contains("repetido", errores[2]);
        }

        [Fact]
        public void LeeElCsvConComasYMaterial()
        {
            string csv = "id,forma,ancho,alto,diametro,x_ent,y_ent,z_ent,x_sal,y_sal,z_sal,material\n"
                + "A,tubo,,,0.9,0,0,5,10,0,4.9,TMC\n"
                + "B,tubo,,,0.9,0,0,5,10,0,4.9,\n"
                + "C,tmc,,,0.9,0,0,5,10,0,4.9,\n";
            var (obras, errores) = RedTuberias.LeerCsv(csv, "concreto");
            Assert.Empty(errores);
            Assert.Equal("tmc", obras[0].Material);
            Assert.Equal("concreto", obras[1].Material);   // el de la herramienta, si la fila no lo trae
            Assert.Equal("tmc", obras[2].Material);        // forma TMC
        }

        [Fact]
        public void CsvSinColumnasNecesariasFalla()
        {
            Assert.Throws<ArgumentException>(() => RedTuberias.LeerCsv("id;forma;x_ent\n1;tubo;3\n"));
            Assert.Throws<ArgumentException>(() => RedTuberias.LeerCsv("id;forma;x_ent;y_ent;z_ent;x_sal;y_sal;z_sal\n1;tubo;0;0;0;1;1;1\n"));
            Assert.Throws<ArgumentException>(() => RedTuberias.LeerCsv("id;forma\n"));
            Assert.Throws<ArgumentException>(() => RedTuberias.LeerCsv(""));
        }

        [Fact]
        public void PartirCsvRespetaComillas()
        {
            var c = RedTuberias.PartirCsv("a;\"b;c\";\"d \"\"e\"\"\";", ';');
            Assert.Equal(new[] { "a", "b;c", "d \"e\"", "" }, c);
        }

        [Fact]
        public void ComparaLoLeidoConLoPedido()
        {
            var o = Obra(RedTuberias.Circular, d: 0.9);
            var c = RedTuberias.Comparar(o, 0, 0, 10.0, 30, 40, 9.5);
            Assert.True(c.Ok);
            Assert.Equal(0.0, c.DzEnt);
            c = RedTuberias.Comparar(o, 0, 0, 10.001, 30, 40, 9.5);
            Assert.False(c.Ok);
            Assert.Equal(0.001, c.DzEnt);
            c = RedTuberias.Comparar(o, null, null, null, null, null, null);
            Assert.False(c.Encontrada);
            Assert.False(c.Ok);
        }
    }
}
