using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using ArbaMcp.Nucleo;
using Xunit;

namespace ArbaMcp.Pruebas
{
    /// <summary>
    /// B-7.1 (1.26.0): crear_ensamblaje con accion=reemplazar_pieza, la parte sin Civil 3D: argumentos, elección de piezas,
    /// nombre de la pieza nueva, qué parámetros se conservan y comprobación del ensamblaje releído. Nombres y clases
    /// genéricos o inventados (el repositorio es público).
    /// </summary>
    public class EnsamblajeReemplazoPruebas
    {
        private static JsonElement J(string json)
        {
            using (var d = JsonDocument.Parse(json)) return d.RootElement.Clone();
        }

        private static PiezaEnsamblaje Pieza(string id, string nombre, string clase, string lado = "derecha", int grupo = 0, int orden = 0, string madre = null, string proyecto = null)
            => new PiezaEnsamblaje { Id = id, Nombre = nombre, Clase = clase, Lado = lado, Grupo = grupo == 0 ? "Derecha" : "Izquierda", GrupoIndice = grupo, Orden = orden, MadreId = madre, Proyecto = proyecto };

        private static ParamLeido Par(string clave, string tipo, object valor, string nombre = null, params (string n, int v)[] opciones)
            => new ParamLeido { Clave = clave, Nombre = nombre, Tipo = tipo, Valor = valor, Opciones = opciones.Select(o => new OpcionPaleta { Nombre = o.n, Valor = o.v }).ToList() };

        // ---------------------------------------------------------------- accion
        [Fact]
        public void LaAccionPorDefectoEsCrearYSoloAdmiteLasDos()
        {
            Assert.Equal("crear", PedidoReemplazo.LeerAccion(J("{}")));
            Assert.Equal("crear", PedidoReemplazo.LeerAccion(J("{\"accion\":\" Crear \"}")));
            Assert.Equal("reemplazar_pieza", PedidoReemplazo.LeerAccion(J("{\"accion\":\"REEMPLAZAR_PIEZA\"}")));
            var ex = Assert.Throws<ArgumentException>(() => PedidoReemplazo.LeerAccion(J("{\"accion\":\"cambiar\"}")));
            Assert.Contains("'crear'", ex.Message);
            Assert.Contains("'reemplazar_pieza'", ex.Message);
        }

        [Fact]
        public void CrearSinCambiosPeroAvisaSiLleganParametrosDeReemplazo()
        {
            PedidoReemplazo.ComprobarCrear(J("{\"nombre\":\"Ensamblaje 1\",\"piezas\":[],\"simular\":true,\"pedido\":\"x\"}"));
            var ex = Assert.Throws<ArgumentException>(() => PedidoReemplazo.ComprobarCrear(J("{\"nombre\":\"Ensamblaje 1\",\"pieza\":\"Carril\",\"clase\":\"Ejemplo.Bordillo\"}")));
            Assert.Contains("'pieza'", ex.Message);
            Assert.Contains("'clase'", ex.Message);
            Assert.Contains("accion=reemplazar_pieza", ex.Message);
        }

        // ---------------------------------------------------------------- argumentos de reemplazar_pieza
        [Fact]
        public void LeeUnEnsamblajeUnaListaOTodos()
        {
            var p = PedidoReemplazo.Leer(J("{\"ensamblaje\":\" Ensamblaje 1 \",\"pieza\":\"Ensamblaje 1 - bordillo_d\",\"clase\":\"Ejemplo.Bordillo\"}"));
            Assert.False(p.EnTodos);
            Assert.Equal(new[] { "Ensamblaje 1" }, p.Ensamblajes);
            Assert.Equal(SeleccionPieza.Pieza, p.Seleccion);
            Assert.Equal("Ensamblaje 1 - bordillo_d", p.Actual);
            Assert.True(p.ConservarParametros);

            p = PedidoReemplazo.Leer(J("{\"ensamblaje\":\"[\\\"Ensamblaje 1\\\",\\\"Ensamblaje 2\\\",\\\"ensamblaje 1\\\"]\",\"clase_actual\":\"Ejemplo.Bordillo\",\"clase\":\"Ejemplo.BordilloNuevo\"}"));
            Assert.Equal(new[] { "Ensamblaje 1", "Ensamblaje 2" }, p.Ensamblajes);   // repetido (sin distinguir mayúsculas) una vez
            Assert.Equal(SeleccionPieza.Clase, p.Seleccion);

            p = PedidoReemplazo.Leer(J("{\"ensamblaje\":[\"Ensamblaje 2\"],\"pkt_actual\":\"Bordillo.pkt\",\"pkt\":\"C:\\\\Proyectos\\\\BordilloNuevo.pkt\",\"conservar_parametros\":false}"));
            Assert.Equal(new[] { "Ensamblaje 2" }, p.Ensamblajes);
            Assert.Equal(SeleccionPieza.Pkt, p.Seleccion);
            Assert.Null(p.Clase);
            Assert.Equal(@"C:\Proyectos\BordilloNuevo.pkt", p.Pkt);
            Assert.False(p.ConservarParametros);

            p = PedidoReemplazo.Leer(J("{\"ensamblaje\":\"Todos\",\"clase_actual\":\"Bordillo\",\"clase\":\"BordilloNuevo\",\"parametros\":\"{\\\"Width\\\":0.15}\"}"));
            Assert.True(p.EnTodos);
            Assert.Empty(p.Ensamblajes);
            Assert.Equal(0.15, p.Parametros["width"].GetDouble(), 6);
        }

        [Theory]
        [InlineData("{\"pieza\":\"A\",\"clase\":\"X\"}", "Falta el parámetro obligatorio 'ensamblaje'")]
        [InlineData("{\"ensamblaje\":\"[]\",\"pieza\":\"A\",\"clase\":\"X\"}", "está vacío")]
        [InlineData("{\"ensamblaje\":\"[1]\",\"pieza\":\"A\",\"clase\":\"X\"}", "solo admite nombres")]
        [InlineData("{\"ensamblaje\":\"[\\\"todos\\\"]\",\"pieza\":\"A\",\"clase\":\"X\"}", "va solo")]
        [InlineData("{\"ensamblaje\":\"E\",\"clase\":\"X\"}", "no llegó ninguno")]
        [InlineData("{\"ensamblaje\":\"E\",\"pieza\":\"A\",\"clase_actual\":\"B\",\"clase\":\"X\"}", "llegaron 'pieza', 'clase_actual'")]
        [InlineData("{\"ensamblaje\":\"E\",\"pieza\":\"A\"}", "Falta la pieza nueva")]
        [InlineData("{\"ensamblaje\":\"E\",\"pieza\":\"A\",\"clase\":\"X\",\"parametros\":\"[1]\"}", "debe ser un objeto")]
        [InlineData("{\"ensamblaje\":\"E\",\"pieza\":\"A\",\"clase\":\"X\",\"parametros\":{\"Side\":1}}", "el lado de la pieza nueva")]
        [InlineData("{\"ensamblaje\":\"E\",\"pieza\":\"A\",\"clase\":\"X\",\"nombre\":\"E\"}", "no se usan 'nombre'")]
        public void ErroresDeLosArgumentos(string json, string mensaje)
        {
            var ex = Assert.Throws<ArgumentException>(() => PedidoReemplazo.Leer(J(json)));
            Assert.Contains(mensaje, ex.Message);
        }

        // ---------------------------------------------------------------- qué piezas
        [Fact]
        public void CoincidePorNombreClaseOPkt()
        {
            var porNombre = PedidoReemplazo.Leer(J("{\"ensamblaje\":\"E\",\"pieza\":\"ensamblaje 1 - BORDILLO_D\",\"clase\":\"X\"}"));
            Assert.True(porNombre.Coincide(Pieza("1", "Ensamblaje 1 - bordillo_d", "Ejemplo.Bordillo")));
            Assert.False(porNombre.Coincide(Pieza("2", "Ensamblaje 1 - bordillo_i", "Ejemplo.Bordillo")));

            var porClase = PedidoReemplazo.Leer(J("{\"ensamblaje\":\"E\",\"clase_actual\":\"Bordillo\",\"clase\":\"X\"}"));
            Assert.True(porClase.Coincide(Pieza("1", "a", "Ejemplo.Bordillo")));
            Assert.False(porClase.Coincide(Pieza("2", "b", "Ejemplo.BordilloNuevo")));
            Assert.True(ReemplazoPieza.MismaClase("Ejemplo.Bordillo", "ejemplo.bordillo"));
            Assert.True(ReemplazoPieza.MismaClase("Bordillo", "Ejemplo.Bordillo"));
            Assert.False(ReemplazoPieza.MismaClase("Otro.Bordillo", "Ejemplo.Bordillo"));   // las dos con espacio de nombres: completas
            Assert.False(ReemplazoPieza.MismaClase(null, "Ejemplo.Bordillo"));

            var porPkt = PedidoReemplazo.Leer(J("{\"ensamblaje\":\"E\",\"pkt_actual\":\"bordillo\",\"clase\":\"X\"}"));
            Assert.True(porPkt.Coincide(Pieza("1", "a", "Bordillo", proyecto: @"C:\Proyectos\Piezas\Bordillo.pkt")));
            Assert.False(porPkt.Coincide(Pieza("2", "b", "Ejemplo.Bordillo", proyecto: @"C:\Programa\Ejemplo.dll")));
            Assert.False(porPkt.Coincide(Pieza("3", "c", "Bordillo", proyecto: null)));
            Assert.True(ReemplazoPieza.MismoPkt("/datos/Bordillo.pkt", "Bordillo.PKT"));
            Assert.True(ReemplazoPieza.MismoPkt(@"C:\Proyectos\Piezas\Bordillo.pkt", "C:/Proyectos/Piezas/bordillo.pkt"));
            Assert.False(ReemplazoPieza.MismoPkt(@"C:\Proyectos\Viejas\Bordillo.pkt", @"C:\Proyectos\Piezas\Bordillo.pkt"));   // con ruta, la ruta entera

            var dePkt = Pieza("1", "a", "Bordillo", proyecto: @"C:\Proyectos\Piezas\Bordillo.pkt");
            Assert.Equal("a (Bordillo, derecha, grupo 'Derecha', PKT Bordillo.pkt)", dePkt.Describir());
            Assert.Equal(@"a (Bordillo, derecha, grupo 'Derecha', origen: C:\Proyectos\Piezas\Bordillo.pkt)", dePkt.Describir(true));
            Assert.Equal("b (Bordillo, derecha, grupo 'Derecha', PKT sin ruta)", new PiezaEnsamblaje { Nombre = "b", Clase = "Bordillo", Lado = "derecha", Grupo = "Derecha", DeComposer = true }.Describir());
        }

        [Fact]
        public void UnEnsamblajeNombradoSinLaPiezaEsErrorConSusPiezas()
        {
            var pedido = PedidoReemplazo.Leer(J("{\"ensamblaje\":\"[\\\"Ensamblaje 1\\\",\\\"Ensamblaje 2\\\"]\",\"clase_actual\":\"Ejemplo.Bordillo\",\"clase\":\"X\"}"));
            var e1 = ("Ensamblaje 1", new List<PiezaEnsamblaje> { Pieza("1", "Carril", "Ejemplo.Carril"), Pieza("2", "Bordillo", "Ejemplo.Bordillo", madre: "1") });
            var e2 = ("Ensamblaje 2", new List<PiezaEnsamblaje> { Pieza("3", "Carril 2", "Ejemplo.Carril") });
            var ex = Assert.Throws<ArgumentException>(() => ReemplazoPieza.Seleccionar(pedido, new[] { e1, e2 }));
            Assert.Contains("El ensamblaje 'Ensamblaje 2' no tiene piezas de la clase 'Ejemplo.Bordillo'", ex.Message);
            Assert.Contains("Carril 2 (Ejemplo.Carril, derecha, grupo 'Derecha')", ex.Message);
            Assert.Contains("No se cambió nada", ex.Message);
            Assert.Contains("listar_ensamblajes", ex.Message);
            Assert.DoesNotContain("'Ensamblaje 1' no tiene", ex.Message);
        }

        [Fact]
        public void ConTodosSeSaltanLosQueNoLaTienen()
        {
            var pedido = PedidoReemplazo.Leer(J("{\"ensamblaje\":\"todos\",\"clase_actual\":\"Ejemplo.Bordillo\",\"clase\":\"X\"}"));
            var e1 = ("Ensamblaje 1", new List<PiezaEnsamblaje> { Pieza("1", "Carril", "Ejemplo.Carril"), Pieza("2", "Bordillo d", "Ejemplo.Bordillo", madre: "1"), Pieza("4", "Bordillo i", "Ejemplo.Bordillo", "izquierda", 1, 1) });
            var e2 = ("Ensamblaje 2", new List<PiezaEnsamblaje> { Pieza("3", "Carril 2", "Ejemplo.Carril") });
            var r = ReemplazoPieza.Seleccionar(pedido, new[] { e1, e2 });
            Assert.Single(r);
            Assert.Equal("Ensamblaje 1", r[0].ensamblaje);
            Assert.Equal(new[] { "2", "4" }, r[0].piezas.Select(p => p.Id));

            var ninguno = PedidoReemplazo.Leer(J("{\"ensamblaje\":\"todos\",\"pkt_actual\":\"Otro.pkt\",\"clase\":\"X\"}"));
            var ex = Assert.Throws<ArgumentException>(() => ReemplazoPieza.Seleccionar(ninguno, new[] { e1, e2 }));
            Assert.Contains("Ningún ensamblaje del dibujo tiene piezas del PKT 'Otro.pkt'", ex.Message);
            Assert.Contains("Ensamblaje 2: Carril 2 (Ejemplo.Carril, derecha, grupo 'Derecha', origen: vacío)", ex.Message);   // qué trae ProjectOrAssemblyName
            Assert.Contains("'pieza' o 'clase_actual'", ex.Message);
        }

        // ---------------------------------------------------------------- nombre de la pieza nueva
        [Fact]
        public void LaPiezaNuevaSeLlamaComoSiempreYNoRepiteNombres()
        {
            var ocupados = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Assert.Equal("Ensamblaje 1 - BordilloNuevo", ReemplazoPieza.NombreNuevo("Ensamblaje 1", "Ejemplo.BordilloNuevo", "derecha", ocupados.Contains));
            ocupados.Add("Ensamblaje 1 - BordilloNuevo");
            Assert.Equal("Ensamblaje 1 - BordilloNuevo_i", ReemplazoPieza.NombreNuevo("Ensamblaje 1", "Ejemplo.BordilloNuevo", "izquierda", ocupados.Contains));
            ocupados.Add("Ensamblaje 1 - BordilloNuevo_d");
            Assert.Equal("Ensamblaje 1 - BordilloNuevo_d_2", ReemplazoPieza.NombreNuevo("Ensamblaje 1", "Ejemplo.BordilloNuevo", "derecha", ocupados.Contains));
            Assert.Equal("Ensamblaje 1 - BordilloNuevo_2", ReemplazoPieza.NombreNuevo("Ensamblaje 1", "BordilloNuevo", "ninguno", ocupados.Contains));
        }

        // ---------------------------------------------------------------- parámetros
        private static readonly List<ParametroPaleta> PaletaNueva = new List<ParametroPaleta>
        {
            new ParametroPaleta { Clave = "Width", Tipo = "double", PorDefecto = 0.15 },
            new ParametroPaleta { Clave = "Height", Tipo = "double", PorDefecto = 0.2 },
            new ParametroPaleta { Clave = "Depth", Tipo = "double", PorDefecto = 0.3 },
        };

        [Fact]
        public void ConservaLosDeMismaClaveYTipoYLosPedidosMandan()
        {
            var viejos = new List<ParamLeido> { Par("Side", "long", 1), Par("Version", "string", "R1"), Par("Width", "double", 0.12), Par("Height", "double", 0.18), Par("Color", "string", "rojo") };
            var nuevos = new List<ParamLeido> { Par("Side", "long", 0), Par("Version", "string", "R2"), Par("Width", "double", 0.15, "Ancho"), Par("Height", "double", 0.2), Par("Depth", "double", 0.3) };
            var pedidos = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase) { ["ancho"] = J("0.16") };
            var plan = ReemplazoPieza.PlanificarParametros(viejos, nuevos, PaletaNueva, pedidos, true);

            Assert.Equal(new Dictionary<string, object> { ["Width"] = 0.16 }, plan.De(DecisionParametro.Pedido));   // por su nombre visible
            Assert.Equal(new Dictionary<string, object> { ["Height"] = 0.18 }, plan.De(DecisionParametro.Copiado));
            var depth = plan.Decisiones.Single(d => d.Clave == "Depth");
            Assert.Equal(DecisionParametro.PorDefecto, depth.Origen);
            Assert.Equal(0.3, depth.Valor);   // el de la paleta
            Assert.Equal("la pieza vieja no lo tiene", depth.Motivo);
            Assert.DoesNotContain(plan.Decisiones, d => d.Clave == "Side" || d.Clave == "Version");   // los internos no se tocan
            var perdido = Assert.Single(plan.Perdidos);
            Assert.Equal("Color", perdido.Clave);
            Assert.Equal("rojo", perdido.Valor);
            Assert.Equal("la pieza nueva no tiene este parámetro", perdido.Motivo);
            Assert.Equal(0.12, plan.Decisiones.Single(d => d.Clave == "Width").ValorAnterior);
            Assert.True(plan.Decisiones.Single(d => d.Clave == "Height").SeComprueba);
            Assert.False(depth.SeComprueba);
        }

        [Fact]
        public void SinConservarTodoVaPorDefecto()
        {
            var viejos = new List<ParamLeido> { Par("Width", "double", 0.12) };
            var nuevos = new List<ParamLeido> { Par("Width", "double", 0.15), Par("Extra", "bool", true) };
            var plan = ReemplazoPieza.PlanificarParametros(viejos, nuevos, PaletaNueva, null, false);
            var w = plan.Decisiones.Single(d => d.Clave == "Width");
            Assert.Equal(DecisionParametro.PorDefecto, w.Origen);
            Assert.Equal(0.15, w.Valor);
            Assert.Equal(0.12, w.ValorAnterior);
            Assert.Equal("conservar_parametros=false", w.Motivo);
            var extra = plan.Decisiones.Single(d => d.Clave == "Extra");
            Assert.Null(extra.Valor);   // sin valor en la paleta: queda el que ponga Civil 3D
            var perdido = Assert.Single(plan.Perdidos);   // el valor de la vieja no pasa a la nueva
            Assert.Equal("Width", perdido.Clave);
            Assert.Equal(0.12, perdido.Valor);
            Assert.Equal("conservar_parametros=false", perdido.Motivo);
            Assert.Empty(plan.De(DecisionParametro.Copiado));
        }

        [Fact]
        public void LasListasSeCopianPorElNombreDeLaOpcion()
        {
            // En la versión nueva las opciones cambian de número: se copia la misma opción, no el mismo número
            var viejos = new List<ParamLeido> { Par("Modo", "long", 1, null, ("Fijo", 0), ("Variable", 1)), Par("Tipo", "long", 2, null, ("A", 1), ("B", 2)), Par("Cuenta", "long", 3) };
            var nuevos = new List<ParamLeido> { Par("Modo", "long", 0, null, ("Variable", 5), ("Fijo", 6)), Par("Tipo", "long", 1, null, ("A", 1)), Par("Cuenta", "long", 0, null, ("Tres", 3)) };
            var plan = ReemplazoPieza.PlanificarParametros(viejos, nuevos, null, null, true);
            Assert.Equal(5, plan.Decisiones.Single(d => d.Clave == "Modo").Valor);
            Assert.Equal(DecisionParametro.Copiado, plan.Decisiones.Single(d => d.Clave == "Modo").Origen);
            Assert.Equal(3, plan.Decisiones.Single(d => d.Clave == "Cuenta").Valor);   // la vieja sin nombres: por valor
            var tipo = plan.Decisiones.Single(d => d.Clave == "Tipo");
            Assert.Equal(DecisionParametro.PorDefecto, tipo.Origen);
            var perdido = Assert.Single(plan.Perdidos);
            Assert.Equal("Tipo", perdido.Clave);
            Assert.Contains("la opción 'B' no es una opción de la pieza nueva (A (1))", perdido.Motivo);
            Assert.Equal(perdido.Motivo, tipo.Motivo);
        }

        [Fact]
        public void TiposCompatiblesEIncompatibles()
        {
            var viejos = new List<ParamLeido> { Par("Entero", "long", 4), Par("Decimal", "double", 2.0), Par("Roto", "double", 2.5), Par("Texto", "string", "0.3"), Par("Bandera", "bool", true) };
            var nuevos = new List<ParamLeido> { Par("Entero", "double", 0.0), Par("Decimal", "long", 0), Par("Roto", "long", 0), Par("Texto", "double", 0.0), Par("Bandera", "bool", false) };
            var plan = ReemplazoPieza.PlanificarParametros(viejos, nuevos, null, null, true);
            Assert.Equal(4.0, plan.Decisiones.Single(d => d.Clave == "Entero").Valor);
            Assert.Equal(2, plan.Decisiones.Single(d => d.Clave == "Decimal").Valor);
            Assert.Equal(true, plan.Decisiones.Single(d => d.Clave == "Bandera").Valor);
            Assert.Equal(new[] { "Roto", "Texto" }, plan.Perdidos.Select(p => p.Clave));
            Assert.Contains("no es entero", plan.Perdidos[0].Motivo);
            Assert.Equal("tipo distinto (string en la vieja, double en la nueva)", plan.Perdidos[1].Motivo);
            Assert.All(plan.Decisiones.Where(d => d.Clave == "Roto" || d.Clave == "Texto"), d => Assert.Equal(DecisionParametro.PorDefecto, d.Origen));
        }

        [Fact]
        public void UnPedidoQueNoExisteOConValorMaloEsErrorConLaLista()
        {
            var nuevos = new List<ParamLeido> { Par("Width", "double", 0.15, "Ancho"), Par("Modo", "long", 0, null, ("Fijo", 0), ("Variable", 1)) };
            var ex = Assert.Throws<ArgumentException>(() => ReemplazoPieza.PlanificarParametros(null, nuevos, null, new Dictionary<string, JsonElement> { ["Alto"] = J("1") }, true));
            Assert.Contains("no tiene el parámetro 'Alto'", ex.Message);
            Assert.Contains("Width (Ancho)", ex.Message);
            ex = Assert.Throws<ArgumentException>(() => ReemplazoPieza.PlanificarParametros(null, nuevos, null, new Dictionary<string, JsonElement> { ["Modo"] = J("\"Libre\"") }, true));
            Assert.Contains("'Modo'", ex.Message);
            Assert.Contains("Fijo (0), Variable (1)", ex.Message);
            ex = Assert.Throws<ArgumentException>(() => ReemplazoPieza.PlanificarParametros(null, nuevos, null, new Dictionary<string, JsonElement> { ["Width"] = J("0.1"), ["Ancho"] = J("0.2") }, true));
            Assert.Contains("pedido dos veces", ex.Message);
            var plan = ReemplazoPieza.PlanificarParametros(null, nuevos, null, new Dictionary<string, JsonElement> { ["Modo"] = J("\"variable\"") }, true);
            Assert.Equal(1, plan.De(DecisionParametro.Pedido)["Modo"]);
        }

        [Fact]
        public void LosPedidosConClaveDeLaPaletaSeValidanAntesDeImportar()
        {
            var nueva = new PiezaPaleta { Clase = "Ejemplo.BordilloNuevo", Parametros = PaletaNueva };
            ReemplazoPieza.ValidarPedidos(new Dictionary<string, JsonElement> { ["Width"] = J("0.2"), ["Ancho visible"] = J("\"x\"") }, nueva);   // el nombre visible se resuelve al importar
            var ex = Assert.Throws<ArgumentException>(() => ReemplazoPieza.ValidarPedidos(new Dictionary<string, JsonElement> { ["width"] = J("\"ancho\"") }, nueva));
            Assert.Contains("Pieza nueva (Ejemplo.BordilloNuevo), parámetro 'Width'", ex.Message);
        }

        // ---------------------------------------------------------------- relectura
        private static List<PiezaEnsamblaje> Antes() => new List<PiezaEnsamblaje>
        {
            Pieza("1", "Ensamblaje 1 - carril_d", "Ejemplo.Carril", "derecha", 0, 0, null),
            Pieza("2", "Ensamblaje 1 - bordillo_d", "Ejemplo.Bordillo", "derecha", 0, 1, "1"),
            Pieza("3", "Ensamblaje 1 - talud_d", "Ejemplo.Talud", "derecha", 0, 2, "2"),
        };

        private static ReemplazoEsperado Esperado(string clase = "Ejemplo.BordilloNuevo") => new ReemplazoEsperado
        {
            Vieja = Antes()[1], IdNueva = "9", NombreNueva = "Ensamblaje 1 - BordilloNuevo", ClaseNueva = clase, Lado = "derecha",
            Parametros = new PlanParametros { Decisiones = { new DecisionParametro { Clave = "Width", Origen = DecisionParametro.Pedido, Valor = 0.16 }, new DecisionParametro { Clave = "Height", Origen = DecisionParametro.Copiado, Valor = 0.18 }, new DecisionParametro { Clave = "Depth", Origen = DecisionParametro.PorDefecto, Valor = 0.3 } } }
        };

        private static List<PiezaEnsamblaje> DespuesBien()
        {
            var nueva = Pieza("9", "Ensamblaje 1 - BordilloNuevo", "Ejemplo.BordilloNuevo", "derecha", 0, 1, "1");
            nueva.Parametros["Width"] = 0.16004; nueva.Parametros["Height"] = 0.18; nueva.Parametros["Depth"] = 0.5;
            return new List<PiezaEnsamblaje> { Antes()[0], nueva, Pieza("3", "Ensamblaje 1 - talud_d", "Ejemplo.Talud", "derecha", 0, 2, "9") };
        }

        [Fact]
        public void ElReemplazoBienHechoNoTieneDiferencias()
        {
            // Width ±0,0001; Depth es de por defecto: solo se informa
            Assert.Empty(ReemplazoPieza.Comprobar(Antes(), DespuesBien(), new[] { Esperado() }));
            Assert.Empty(ReemplazoPieza.Comprobar(Antes(), DespuesBien(), new[] { Esperado(clase: null) }));
        }

        [Fact]
        public void DetectaCadaDiferencia()
        {
            var d = DespuesBien();
            d[1].Orden = 2; d[2].Orden = 1;          // posición
            d[1].Lado = "izquierda";                 // lado
            d[1].MadreId = null;                     // enganche
            d[1].Clase = "Ejemplo.Otro";             // clase
            d[1].Parametros["Width"] = 0.2;          // pedido
            d[1].Parametros.Remove("Height");        // copiado sin releer
            d[2].MadreId = "1";                      // la hija no siguió a la nueva
            d.Add(Pieza("2", "Ensamblaje 1 - bordillo_d", "Ejemplo.Bordillo"));   // la vieja sigue y hay una pieza más
            var e = ReemplazoPieza.Comprobar(Antes(), d, new[] { Esperado() });
            Assert.Contains("el ensamblaje tenía 3 piezas y ahora tiene 4", e);
            Assert.Contains("la pieza vieja 'Ensamblaje 1 - bordillo_d' sigue en el ensamblaje", e);
            Assert.Contains("Ensamblaje 1 - BordilloNuevo: está en grupo 'Derecha' (1), posición 3 y la vieja estaba en grupo 'Derecha' (1), posición 2", e);
            Assert.Contains("Ensamblaje 1 - BordilloNuevo: lado izquierda (la vieja era derecha)", e);
            Assert.Contains("Ensamblaje 1 - BordilloNuevo: enganchada en eje (la vieja lo estaba en Ensamblaje 1 - carril_d)", e);
            Assert.Contains("Ensamblaje 1 - BordilloNuevo: clase Ejemplo.Otro (se pidió Ejemplo.BordilloNuevo)", e);
            Assert.Contains("Ensamblaje 1 - BordilloNuevo: Width = 0.2 (se pidió 0.16)", e);
            Assert.Contains("Ensamblaje 1 - BordilloNuevo: no se pudo releer el parámetro 'Height'", e);
            Assert.Contains("la pieza 'Ensamblaje 1 - talud_d' quedó enganchada en Ensamblaje 1 - carril_d (debía seguir en Ensamblaje 1 - BordilloNuevo, la sustituta de 'Ensamblaje 1 - bordillo_d')", e);
        }

        [Fact]
        public void FaltanLaNuevaOLaHija()
        {
            var d = new List<PiezaEnsamblaje> { Antes()[0] };
            var e = ReemplazoPieza.Comprobar(Antes(), d, new[] { Esperado() });
            Assert.Contains("la pieza nueva 'Ensamblaje 1 - BordilloNuevo' no está en el ensamblaje", e);
            Assert.Contains("la pieza 'Ensamblaje 1 - talud_d', que colgaba de 'Ensamblaje 1 - bordillo_d', ya no está en el ensamblaje", e);
        }

        [Fact]
        public void SiLaMadreTambienSeReemplazaLaNuevaCuelgaDeSuSustituta()
        {
            // Se reemplazan el carril (1 → 8) y el bordillo (2 → 9): el bordillo nuevo cuelga del carril nuevo
            var antes = Antes();
            var carril = new ReemplazoEsperado { Vieja = antes[0], IdNueva = "8", NombreNueva = "Ensamblaje 1 - CarrilNuevo", Lado = "derecha" };
            var bordillo = Esperado(clase: null);
            var d = new List<PiezaEnsamblaje>
            {
                Pieza("8", "Ensamblaje 1 - CarrilNuevo", "Ejemplo.CarrilNuevo", "derecha", 0, 0, null),
                Pieza("9", "Ensamblaje 1 - BordilloNuevo", "Ejemplo.BordilloNuevo", "derecha", 0, 1, "8"),
                Pieza("3", "Ensamblaje 1 - talud_d", "Ejemplo.Talud", "derecha", 0, 2, "9"),
            };
            d[1].Parametros["Width"] = 0.16; d[1].Parametros["Height"] = 0.18;
            Assert.Empty(ReemplazoPieza.Comprobar(antes, d, new[] { carril, bordillo }));
            d[1].MadreId = "1";
            Assert.Contains("Ensamblaje 1 - BordilloNuevo: enganchada en Ensamblaje 1 - carril_d (la vieja lo estaba en Ensamblaje 1 - CarrilNuevo)", ReemplazoPieza.Comprobar(antes, d, new[] { carril, bordillo }));
        }

        [Fact]
        public void LaPosicionDeLaRespuestaLlevaGrupoYOrden()
        {
            Assert.Equal("Ensamblaje 1 / grupo 2 'Izquierda' / pieza 3", ReemplazoPieza.Posicion("Ensamblaje 1", Pieza("1", "x", "y", "izquierda", 1, 2)));
        }
    }
}
