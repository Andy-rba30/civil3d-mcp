using System;
using System.Collections.Generic;
using System.Linq;
using ArbaMcp.Nucleo;
using Xunit;

namespace ArbaMcp.Pruebas
{
    /// <summary>1.25.0, bloque E: LISP de ejecutar_comando, LandXML, ubicación de la vista de perfil y verificar_cotas.</summary>
    public class BloqueEPruebas
    {
        [Fact]
        public void LispSeEnvuelveYSuValorSeLee()
        {
            string e = Comando.EnvolverLisp("(+ 1 2)");
            Assert.Contains("(vl-catch-all-apply (function (lambda () (+ 1 2))) nil)", e);   // la lista de argumentos es obligatoria
            Assert.Contains(Comando.SimboloLisp, e);
            Assert.EndsWith("(princ))\n", e);
            Assert.Equal(e.Count(c => c == '('), e.Count(c => c == ')'));
            Assert.Throws<ArgumentException>(() => Comando.EnvolverLisp("+ 1 2"));
            Assert.Throws<ArgumentException>(() => Comando.EnvolverLisp("(+ 1 2"));
            Assert.Throws<ArgumentException>(() => Comando.EnvolverLisp("(+ 1 2) ; suma"));
            Comando.EnvolverLisp("(strcat \"(\" \"a\")");   // los paréntesis dentro de un texto no cuentan
            Assert.Equal((object)3L, Comando.ValorLisp("3").valor);
            Assert.Equal((object)2.5, Comando.ValorLisp("2.5").valor);
            Assert.Null(Comando.ValorLisp("nil").valor);
            Assert.Equal("hola", Comando.ValorLisp("\"hola\"").valor);
            Assert.Equal("(1 2 3)", Comando.ValorLisp("(1 2 3)").valor);
            Assert.Equal("no function definition: FOO", Comando.ValorLisp(Comando.PrefijoErrorLisp + "no function definition: FOO").error);
        }

        [Fact]
        public void UnaExpresionLispDemasiadoLargaSeRechazaAntesDeEnviarla()
        {
            // Validación de la 1.25.0 (F6): 2066 caracteres esperaron 60 s y «La expresión no terminó (tiempo agotado)»
            string Lista(int n) => "(list " + string.Join(" ", Enumerable.Repeat("1.2345", n)) + ")";
            string larga = Lista(295);   // unos 2070 caracteres
            Assert.True(larga.Length > 2000);
            var ex = Assert.Throws<ArgumentException>(() => Comando.EnvolverLisp(larga));
            Assert.Contains("demasiado larga", ex.Message); Assert.Contains("No se envió nada", ex.Message);
            Assert.Contains(larga.Length + " caracteres", ex.Message);
            // Una de unos 800 caracteres (las partes que funcionaron) cabe con su envoltorio
            string media = Lista(112);
            Assert.InRange(media.Length, 780, 820);
            Assert.True(Comando.EnvolverLisp(media).Length <= Comando.LimiteLineaLisp);
        }

        private const string Xml3 = @"<?xml version=""1.0""?>
<LandXML xmlns=""http://www.landxml.org/schema/LandXML-1.2"" version=""1.2"">
  <Alignments name=""Prueba"">
    <Alignment name=""Borde 1"" length=""100"" staStart=""0"">
      <CoordGeom><Line length=""100""><Start>2000 1000</Start><End>2000 1100</End></Line></CoordGeom>
    </Alignment>
    <Alignment name=""Isleta 1"" staStart=""10"">
      <CoordGeom>
        <Line><Start>2000 1100</Start><End>2000 1150</End></Line>
        <Curve rot=""ccw"" radius=""50""><Start>2000 1150</Start><Center>2050 1150</Center><End>2050 1200</End></Curve>
      </CoordGeom>
      <Profile><ProfAlign name=""Rasante isleta""><PVI>10 100</PVI><ParaCurve length=""20"">60 102</ParaCurve><PVI>128.54 101</PVI></ProfAlign></Profile>
    </Alignment>
    <Alignment name=""Anillo 1"">
      <CoordGeom><Spiral length=""30""><Start>0 0</Start><End>30 0</End></Spiral></CoordGeom>
    </Alignment>
  </Alignments>
  <Surfaces><Surface name=""Terreno""><Definition><Pnts><P id=""1"">0 0 0</P><P id=""2"">1 0 0</P><P id=""3"">0 1 0</P></Pnts><Faces><F>1 2 3</F></Faces></Definition></Surface></Surfaces>
</LandXML>";

        [Fact]
        public void LandXmlConTresAlineamientos()
        {
            var a = LandXml.Leer(Xml3);
            Assert.Equal(3, a.Alineamientos.Count);
            var b = a.Alineamientos[0];
            Assert.Equal("Borde 1", b.Nombre); Assert.Equal(100, b.Longitud);
            Assert.Equal(1000, b.Elementos[0].Inicio.X); Assert.Equal(2000, b.Elementos[0].Inicio.Y);   // «norte este» → (este, norte)
            var i = a.Alineamientos[1];
            Assert.Equal(10, i.ProgresivaInicial);
            Assert.Equal(50 + 50 * Math.PI / 2, i.Longitud, 6);
            var m = LandXml.PuntoMedio(i.Elementos[1]);
            // centro (1150, 2050), de −90° a 0° en sentido antihorario: el medio en −45°
            Assert.Equal(1150 + 50 * Math.Cos(Math.PI / 4), m.X, 6); Assert.Equal(2050 - 50 * Math.Sin(Math.PI / 4), m.Y, 6);
            Assert.Equal(50, Math.Sqrt(Math.Pow(m.X - 1150, 2) + Math.Pow(m.Y - 2050, 2)), 6);
            Assert.Single(i.Perfiles); Assert.Equal(3, i.Perfiles[0].Pvis.Count); Assert.Equal(20, i.Perfiles[0].Pvis[1].LongitudCurva);
            Assert.Contains(a.Alineamientos[2].Avisos, x => x.Contains("espirales"));
            Assert.Equal(3, a.Superficies[0]["puntos"]); Assert.Equal(1, a.Superficies[0]["caras"]);
            Assert.Throws<ArgumentException>(() => LandXml.Leer("<no/>"));
            Assert.Throws<ArgumentException>(() => LandXml.Leer("<LandXML"));
        }

        [Fact]
        public void FiltroNombresYTipos()
        {
            Assert.True(LandXml.PasaFiltro("Isleta 1", "isleta"));
            Assert.True(LandXml.PasaFiltro("Borde 12", "Borde*"));
            Assert.False(LandXml.PasaFiltro("Anillo", "Borde*"));
            Assert.True(LandXml.PasaFiltro("x", null));
            var ex = new List<string> { "Eje 1", "Eje 1 (LandXML)" };
            Assert.Equal("Eje 1 (LandXML 2)", LandXml.NombreLibre("Eje 1", ex, "renombrar"));
            Assert.Null(LandXml.NombreLibre("Eje 1", ex, "omitir"));
            Assert.Throws<ArgumentException>(() => LandXml.NombreLibre("Eje 1", ex, null));
            Assert.Equal("Eje 2", LandXml.NombreLibre("Eje 2", ex, null));
            // Validación de la 1.25.0 (30/11/2026): en 2027 el «Misceláneo» de la interfaz es AlignmentType.Utility
            Assert.Equal("Utility", LandXml.TipoAlineamiento(null));
            Assert.Equal("CurbReturn", LandXml.TipoAlineamiento("acuerdo"));
            Assert.Throws<ArgumentException>(() => LandXml.TipoAlineamiento("rampa"));
        }

        [Fact]
        public void ElTipoMiscelaneoUsaElValorQueTieneElEnumerado()
        {
            // Los nombres de AlignmentType en AeccDbMgd.dll de Civil 3D 2027 (InspectC3D, 30/11/2026)
            var enum2027 = new[] { "Centerline", "Offset", "CurbReturn", "Utility", "Rail" };
            Assert.Equal("Utility", LandXml.ElegirNombreEnum(enum2027, LandXml.TiposAlineamientoPosibles(null)));
            Assert.Equal("Utility", LandXml.ElegirNombreEnum(enum2027, LandXml.TiposAlineamientoPosibles("misceláneo")));
            Assert.Equal("Centerline", LandXml.ElegirNombreEnum(enum2027, LandXml.TiposAlineamientoPosibles("eje")));
            // Una versión que solo tuviera Miscellaneous también vale
            Assert.Equal("Miscellaneous", LandXml.ElegirNombreEnum(new[] { "Centerline", "Miscellaneous" }, LandXml.TiposAlineamientoPosibles("")));
            Assert.Null(LandXml.ElegirNombreEnum(new[] { "Centerline" }, LandXml.TiposAlineamientoPosibles("acuerdo")));
            Assert.Equal("Offset", LandXml.ElegirNombreEnum(new[] { "Offset" }, new[] { "offset" }));   // con la grafía del enumerado
        }

        [Fact]
        public void LaAccionDiceDondeVaLaVista()
        {
            // Validación de la 1.25.0 (F14): con ubicacion=vistas decía «a la derecha del eje»
            Assert.StartsWith(" junto a las vistas de perfil del dibujo", PerfilVista.TextoUbicacion(true, "vistas", null));
            Assert.Equal(" a la derecha de la vista 'Eje 2 - Vista'", PerfilVista.TextoUbicacion(true, null, "Eje 2 - Vista"));
            Assert.Equal(" a la derecha del eje", PerfilVista.TextoUbicacion(true, "eje", null));
            Assert.Equal(" a la derecha del eje", PerfilVista.TextoUbicacion(true, null, null));
            Assert.Equal(" en el punto pedido", PerfilVista.TextoUbicacion(false, "vistas", null));
        }

        [Fact]
        public void SoloLasCurvasCircularesOAsimetricasSeAvisan()
        {
            // Validación de la 1.25.0 (F12): «ParabolaSymmetric» contiene «aSymmetric» (ProfileEntityType de 2027)
            Assert.False(Rasante.CurvaQueSeRehace("ParabolaSymmetric"));
            Assert.False(Rasante.CurvaQueSeRehace("Tangent"));
            Assert.False(Rasante.CurvaQueSeRehace(null));
            Assert.True(Rasante.CurvaQueSeRehace("ParabolaAsymmetric"));
            Assert.True(Rasante.CurvaQueSeRehace("Circular"));
        }

        [Fact]
        public void LaVistaVaJuntoALasVistasDelDibujo()
        {
            var vistas = new Extension2?[] { new Extension2(0, 0, 500, 100), new Extension2(600, 10, 900, 120), new Extension2(0, 300, 2000, 400), null };
            var p = PerfilVista.PuntoJuntoAVistas(vistas, null).Value;
            Assert.Equal(900 + PerfilVista.Margen(300), p.X); Assert.Equal(0, p.Y);
            var r = PerfilVista.PuntoJuntoAVistas(vistas, new Extension2(0, 300, 2000, 400)).Value;
            Assert.Equal(2000 + 200, r.X); Assert.Equal(300, r.Y);
            Assert.Null(PerfilVista.PuntoJuntoAVistas(new Extension2?[0], null));
        }

        [Fact]
        public void VerificarCotasResumeLasDiferencias()
        {
            var m = new List<VerificacionCotas.Muestra>
            {
                new VerificacionCotas.Muestra { Pk = 0, Cota = 100, CotaOtra = 100.05, Desplazamiento = 0.5 },
                new VerificacionCotas.Muestra { Pk = 5, Cota = 100.2, CotaOtra = 100.0, Desplazamiento = 0.4 },
                new VerificacionCotas.Muestra { Pk = 10, Cota = 101, CotaOtra = null, Desplazamiento = 0.4 },
                new VerificacionCotas.Muestra { Pk = 15, Cota = 101, CotaOtra = 90, Desplazamiento = 30 }
            };
            var r = VerificacionCotas.Resumen(m, 0.12, 15);
            Assert.Equal(2, r["comparadas"]); Assert.Equal(2, r["sin_comparar"]);
            Assert.Equal(0.2, (double)r["diferencia_maxima"], 6); Assert.Equal(5.0, r["pk_diferencia_maxima"]);
            Assert.False((bool)r["cumple"]);
            Assert.Single((System.Collections.IList)r["fuera_de_tolerancia"]);
        }
    }
}
