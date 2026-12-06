using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace ArbaMcp.Nucleo
{
    /// <summary>Parámetro leído de una pieza del dibujo (Param*.Value): clave interna, nombre visible, tipo, valor y opciones.</summary>
    public sealed class ParamLeido
    {
        public string Clave, Nombre;
        /// <summary>"double", "long", "string" o "bool".</summary>
        public string Tipo;
        public object Valor;
        public List<OpcionPaleta> Opciones = new List<OpcionPaleta>();
    }

    /// <summary>Pieza de un ensamblaje leída del dibujo: para elegir las que se reemplazan y comprobar el resultado.</summary>
    public sealed class PiezaEnsamblaje
    {
        /// <summary>Identificador del subensamblaje en el dibujo (el handle, como texto).</summary>
        public string Id;
        public string Nombre;
        /// <summary>SubassemblyGenerator.MacroOrClassName (la 'clase' de listar_ensamblajes).</summary>
        public string Clase;
        /// <summary>SubassemblyGenerator.ProjectOrAssemblyName: en las piezas de Subassembly Composer, la ruta del .pkt (por verificar).</summary>
        public string Proyecto;
        /// <summary>Subassembly.IsFromSubassemblyComposer.</summary>
        public bool DeComposer;
        /// <summary>"izquierda", "derecha" o "ninguno".</summary>
        public string Lado;
        public string Grupo;
        /// <summary>Posición del grupo en Assembly.Groups y de la pieza en su grupo (desde 0).</summary>
        public int GrupoIndice, Orden;
        /// <summary>Id de la pieza madre (Subassembly.SubassemblyHookTo); null = enganchada en el eje.</summary>
        public string MadreId;
        public Dictionary<string, object> Parametros = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Para los errores: nombre, clase, lado y grupo; con 'conOrigen' (búsqueda por PKT), también ProjectOrAssemblyName tal cual.</summary>
        public string Describir(bool conOrigen = false) => Nombre + " (" + (Clase ?? "clase desconocida") + ", " + Lado + ", grupo '" + Grupo + "'"
            + (conOrigen ? ", origen: " + (string.IsNullOrWhiteSpace(Proyecto) ? "vacío" : Proyecto.Trim()) + (DeComposer ? ", de Subassembly Composer" : "")
               : DeComposer || EsPkt(Proyecto) ? ", PKT " + (string.IsNullOrWhiteSpace(Proyecto) ? "sin ruta" : ReemplazoPieza.NombreArchivo(Proyecto)) : "")
            + ")";

        internal static bool EsPkt(string ruta) => (ruta ?? "").Trim().EndsWith(".pkt", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Qué piezas se buscan para reemplazar: por nombre, por clase o por PKT.</summary>
    public enum SeleccionPieza { Pieza, Clase, Pkt }

    /// <summary>
    /// B-7.1 (1.30.0): crear_ensamblaje con accion=reemplazar_pieza. Lectura y validación de los argumentos y elección de las
    /// piezas. En obra se usó _AECCCHANGESUBASSEMBLY 17 veces con sus cuadros de diálogo para cambiar el bordillo por su
    /// versión nueva en todos los ensamblajes que lo usaban.
    /// </summary>
    public sealed class PedidoReemplazo
    {
        public const string AccionCrear = "crear";
        public const string AccionReemplazar = "reemplazar_pieza";
        public const string Todos = "todos";

        /// <summary>Parámetros que solo tienen sentido con accion=reemplazar_pieza.</summary>
        public static readonly string[] ParametrosDeReemplazo = { "ensamblaje", "pieza", "clase_actual", "pkt_actual", "clase", "pkt", "parametros", "conservar_parametros" };
        /// <summary>Parámetros que solo tienen sentido con accion=crear.</summary>
        public static readonly string[] ParametrosDeCrear = { "nombre", "piezas", "punto_insercion", "tipo", "estilo", "estilo_codigos" };

        /// <summary>True = todos los ensamblajes del dibujo que tengan la pieza; si no, los de 'Ensamblajes'.</summary>
        public bool EnTodos;
        public List<string> Ensamblajes = new List<string>();
        public SeleccionPieza Seleccion;
        /// <summary>El valor de 'pieza', 'clase_actual' o 'pkt_actual'.</summary>
        public string Actual;
        /// <summary>Pieza nueva: 'clase' de la paleta o 'pkt' (con 'clase' opcional para elegir dentro del PKT).</summary>
        public string Clase, Pkt;
        public Dictionary<string, JsonElement> Parametros = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        public bool ConservarParametros = true;

        /// <summary>'accion' de crear_ensamblaje: crear (por defecto) o reemplazar_pieza; error con los valores válidos.</summary>
        public static string LeerAccion(JsonElement a)
        {
            string s = Argumentos.Str(a, "accion");
            if (string.IsNullOrWhiteSpace(s)) return AccionCrear;
            string t = s.Trim().ToLowerInvariant();
            if (t == AccionCrear) return AccionCrear;
            if (t == AccionReemplazar) return AccionReemplazar;
            throw new ArgumentException("El parámetro 'accion' debe ser '" + AccionCrear + "' (por defecto) o '" + AccionReemplazar + "' (recibido: '" + s + "').");
        }

        /// <summary>Con accion=crear, error si llega algún parámetro de reemplazar_pieza (probablemente falta accion=reemplazar_pieza).</summary>
        public static void ComprobarCrear(JsonElement a)
        {
            var sobran = ParametrosDeReemplazo.Where(n => Argumentos.Tiene(a, n)).ToList();
            if (sobran.Count > 0)
                throw new ArgumentException("Los parámetros " + string.Join(", ", sobran.Select(x => "'" + x + "'")) + " son de accion=" + AccionReemplazar
                    + ". Para cambiar una pieza de un ensamblaje que ya existe pasa accion=" + AccionReemplazar + "; para crear un ensamblaje nuevo usa 'nombre' y 'piezas' y quítalos.");
        }

        /// <summary>Lee y valida los argumentos de accion=reemplazar_pieza.</summary>
        public static PedidoReemplazo Leer(JsonElement a)
        {
            var sobran = ParametrosDeCrear.Where(n => Argumentos.Tiene(a, n)).ToList();
            if (sobran.Count > 0)
                throw new ArgumentException("Con accion=" + AccionReemplazar + " no se usan " + string.Join(", ", sobran.Select(x => "'" + x + "'"))
                    + " (son de accion=crear). El ensamblaje va en 'ensamblaje' y la pieza nueva en 'clase' o 'pkt'.");
            var p = new PedidoReemplazo();
            LeerEnsamblajes(a, p);

            var selectores = new[] { ("pieza", SeleccionPieza.Pieza), ("clase_actual", SeleccionPieza.Clase), ("pkt_actual", SeleccionPieza.Pkt) }
                .Where(x => !string.IsNullOrWhiteSpace(Argumentos.Str(a, x.Item1))).ToList();
            if (selectores.Count != 1)
                throw new ArgumentException("Con accion=" + AccionReemplazar + " pasa exactamente uno de 'pieza' (el nombre del subensamblaje, de listar_ensamblajes), 'clase_actual' (su clase, como Subassembly.BasicCurb) o 'pkt_actual' (el .pkt de Subassembly Composer)"
                    + (selectores.Count == 0 ? "; no llegó ninguno." : "; llegaron " + string.Join(", ", selectores.Select(x => "'" + x.Item1 + "'")) + "."));
            p.Seleccion = selectores[0].Item2;
            p.Actual = Argumentos.Str(a, selectores[0].Item1).Trim();

            string clase = Argumentos.Str(a, "clase"), pkt = Argumentos.Str(a, "pkt");
            p.Clase = string.IsNullOrWhiteSpace(clase) ? null : clase.Trim();
            p.Pkt = string.IsNullOrWhiteSpace(pkt) ? null : pkt.Trim();
            if (p.Clase == null && p.Pkt == null)
                throw new ArgumentException("Falta la pieza nueva: pasa 'clase' (de listar_paleta_subensamblajes, como Subassembly.BasicCurb) o 'pkt' (la ruta completa de un .pkt de Subassembly Composer, ver leer_pkt).");

            var ps = Argumentos.Json(a, "parametros");
            if (ps.ValueKind != JsonValueKind.Undefined && ps.ValueKind != JsonValueKind.Null)
            {
                if (ps.ValueKind != JsonValueKind.Object) throw new ArgumentException("El parámetro 'parametros' debe ser un objeto ({\"Width\": 0.15, ...}).");
                foreach (var kv in ps.EnumerateObject())
                {
                    if (!EnsamblajeCopia.SeCopia(kv.Name))
                        throw new ArgumentException("'parametros' no admite '" + kv.Name + "': el lado de la pieza nueva es el de la pieza que reemplaza.");
                    p.Parametros[kv.Name] = kv.Value.Clone();
                }
            }
            p.ConservarParametros = Argumentos.Bool(a, "conservar_parametros", true);
            return p;
        }

        private static void LeerEnsamblajes(JsonElement a, PedidoReemplazo p)
        {
            if (!Argumentos.Tiene(a, "ensamblaje"))
                throw new ArgumentException("Falta el parámetro obligatorio 'ensamblaje' (un nombre de listar_ensamblajes, una lista JSON [\"Ensamblaje 1\", \"Ensamblaje 2\"] o \"todos\").");
            var v = a.GetProperty("ensamblaje");
            JsonElement lista = default;
            if (v.ValueKind == JsonValueKind.Array) lista = v;
            else if (v.ValueKind == JsonValueKind.String)
            {
                string s = v.GetString().Trim();
                if (string.Equals(s, Todos, StringComparison.OrdinalIgnoreCase)) { p.EnTodos = true; return; }
                if (s.StartsWith("["))
                {
                    try { using (var d = JsonDocument.Parse(s)) lista = d.RootElement.Clone(); }
                    catch (JsonException ex) { throw new ArgumentException("El parámetro 'ensamblaje' parece una lista JSON pero no es válida: " + ex.Message); }
                }
                else if (s.Length > 0) p.Ensamblajes.Add(s);
            }
            else throw new ArgumentException("El parámetro 'ensamblaje' debe ser un nombre, una lista JSON de nombres o \"todos\".");
            if (lista.ValueKind == JsonValueKind.Array)
                foreach (var e in lista.EnumerateArray())
                {
                    if (e.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(e.GetString()))
                        throw new ArgumentException("La lista de 'ensamblaje' solo admite nombres de ensamblaje (textos no vacíos).");
                    string n = e.GetString().Trim();
                    if (string.Equals(n, Todos, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("\"todos\" va solo, no dentro de la lista de 'ensamblaje'.");
                    if (!p.Ensamblajes.Contains(n, StringComparer.OrdinalIgnoreCase)) p.Ensamblajes.Add(n);
                }
            if (p.Ensamblajes.Count == 0) throw new ArgumentException("El parámetro 'ensamblaje' está vacío: pasa un nombre de listar_ensamblajes, una lista o \"todos\".");
        }

        /// <summary>True si la pieza es una de las que se piden.</summary>
        public bool Coincide(PiezaEnsamblaje p)
        {
            switch (Seleccion)
            {
                case SeleccionPieza.Pieza: return string.Equals((p.Nombre ?? "").Trim(), Actual, StringComparison.OrdinalIgnoreCase);
                case SeleccionPieza.Clase: return ReemplazoPieza.MismaClase(p.Clase, Actual);
                default: return ReemplazoPieza.MismoPkt(p.Proyecto, Actual);
            }
        }

        public string DescribirSeleccion()
        {
            switch (Seleccion)
            {
                case SeleccionPieza.Pieza: return "la pieza '" + Actual + "'";
                case SeleccionPieza.Clase: return "piezas de la clase '" + Actual + "'";
                default: return "piezas del PKT '" + Actual + "'";
            }
        }
    }

    /// <summary>Por qué un parámetro de la pieza nueva tiene su valor: lo pidió el usuario, se copió de la vieja o es el de por defecto.</summary>
    public sealed class DecisionParametro
    {
        public const string Pedido = "pedido", Copiado = "copiado", PorDefecto = "por_defecto";
        public string Clave, Tipo, Origen;
        /// <summary>Valor que se escribe; null en un 'por_defecto' sin valor de la paleta (queda el que pone Civil 3D).</summary>
        public object Valor;
        /// <summary>Valor de la pieza vieja con esa clave (null si no lo tenía).</summary>
        public object ValorAnterior;
        /// <summary>Por qué es 'por_defecto' (null en los pedidos y copiados).</summary>
        public string Motivo;
        /// <summary>Los pedidos y los copiados se comprueban al releer (±0,0001); los de por defecto solo se informan.</summary>
        public bool SeComprueba => Origen != PorDefecto;
    }

    /// <summary>Parámetro de la pieza vieja que no pasa a la nueva.</summary>
    public sealed class ParametroPerdido
    {
        public string Clave, Tipo, Motivo;
        public object Valor;
        public Dictionary<string, object> ComoDiccionario() => new Dictionary<string, object> { ["clave"] = Clave, ["tipo"] = Tipo, ["valor"] = Valor, ["motivo"] = Motivo };
    }

    /// <summary>Decisión de cada parámetro de la pieza nueva y lista de los de la vieja que se pierden.</summary>
    public sealed class PlanParametros
    {
        public List<DecisionParametro> Decisiones = new List<DecisionParametro>();
        public List<ParametroPerdido> Perdidos = new List<ParametroPerdido>();

        public Dictionary<string, object> De(string origen) => Decisiones.Where(d => d.Origen == origen).ToDictionary(d => d.Clave, d => d.Valor, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Lo que se espera de un reemplazo, para comprobarlo al releer el ensamblaje.</summary>
    public sealed class ReemplazoEsperado
    {
        /// <summary>La pieza vieja como estaba antes (grupo, orden, lado, madre).</summary>
        public PiezaEnsamblaje Vieja;
        public string IdNueva, NombreNueva;
        /// <summary>Clase de la paleta pedida; null = no se comprueba (en los PKT MacroOrClassName puede no ser la DotNetClass).</summary>
        public string ClaseNueva;
        /// <summary>Lado que debe tener la nueva; null = no se comprueba (la vieja o la nueva no tienen lado).</summary>
        public string Lado;
        public PlanParametros Parametros = new PlanParametros();
    }

    /// <summary>
    /// B-7.1 (1.30.0): lógica de accion=reemplazar_pieza que no depende de Civil 3D: elegir las piezas, nombrar la nueva,
    /// decidir qué parámetros de la vieja se conservan y comprobar el ensamblaje releído.
    /// </summary>
    public static class ReemplazoPieza
    {
        public static string Corta(string clase)
        {
            string c = (clase ?? "").Trim();
            int k = c.LastIndexOf('.');
            return k >= 0 ? c.Substring(k + 1) : c;
        }

        /// <summary>Misma clase: igual completa, o igual la corta si una de las dos viene sin espacio de nombres.</summary>
        public static bool MismaClase(string leida, string pedida)
        {
            if (string.IsNullOrWhiteSpace(leida) || string.IsNullOrWhiteSpace(pedida)) return false;
            string l = leida.Trim(), p = pedida.Trim();
            if (string.Equals(l, p, StringComparison.OrdinalIgnoreCase)) return true;
            if (l.Contains('.') && p.Contains('.')) return false;
            return string.Equals(Corta(l), Corta(p), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Nombre del archivo con separadores de Windows y de Linux (las pruebas corren en Linux).</summary>
        public static string NombreArchivo(string ruta)
        {
            string r = (ruta ?? "").Trim();
            int k = Math.Max(r.LastIndexOf('\\'), r.LastIndexOf('/'));
            return k >= 0 ? r.Substring(k + 1) : r;
        }

        private static string Normalizar(string ruta) => (ruta ?? "").Trim().Replace('/', '\\').TrimEnd('\\');

        /// <summary>
        /// La pieza viene del PKT pedido: con una ruta (lleva '\' o '/'), la misma ruta; con un nombre, el mismo nombre de
        /// archivo, con o sin «.pkt». 'proyecto' es SubassemblyGenerator.ProjectOrAssemblyName (por verificar).
        /// </summary>
        public static bool MismoPkt(string proyecto, string pedido)
        {
            if (string.IsNullOrWhiteSpace(proyecto) || string.IsNullOrWhiteSpace(pedido)) return false;
            string p = pedido.Trim();
            if (p.IndexOf('\\') >= 0 || p.IndexOf('/') >= 0) return string.Equals(Normalizar(proyecto), Normalizar(p), StringComparison.OrdinalIgnoreCase);
            string archivo = NombreArchivo(proyecto);
            if (string.Equals(archivo, p, StringComparison.OrdinalIgnoreCase)) return true;
            return archivo.EndsWith(".pkt", StringComparison.OrdinalIgnoreCase) && !p.EndsWith(".pkt", StringComparison.OrdinalIgnoreCase)
                && string.Equals(archivo.Substring(0, archivo.Length - 4), p, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Piezas que se reemplazan en cada ensamblaje. Con ensamblajes nombrados, cada uno debe tener alguna; con "todos",
        /// se saltan los que no tienen ninguna y es error si ninguno la tiene. El error lista las piezas para corregir.
        /// </summary>
        public static List<(string ensamblaje, List<PiezaEnsamblaje> piezas)> Seleccionar(PedidoReemplazo pedido, IList<(string ensamblaje, List<PiezaEnsamblaje> piezas)> ensamblajes)
        {
            var r = new List<(string, List<PiezaEnsamblaje>)>();
            var sin = new List<(string ensamblaje, List<PiezaEnsamblaje> piezas)>();
            foreach (var (nombre, piezas) in ensamblajes)
            {
                var elegidas = piezas.Where(pedido.Coincide).ToList();
                if (elegidas.Count > 0) r.Add((nombre, elegidas));
                else sin.Add((nombre, piezas));
            }
            bool porPkt = pedido.Seleccion == SeleccionPieza.Pkt;
            string Piezas(List<PiezaEnsamblaje> l) => l.Count == 0 ? "ninguna" : string.Join("; ", l.Select(x => x.Describir(porPkt)));
            string ayuda = pedido.Seleccion == SeleccionPieza.Pkt
                ? " Usa listar_ensamblajes ('nombre' y 'clase' de cada pieza) o elige la pieza con 'pieza' o 'clase_actual'."
                : " Usa listar_ensamblajes.";
            if (!pedido.EnTodos && sin.Count > 0)
                throw new ArgumentException(string.Join(" ", sin.Select(s => "El ensamblaje '" + s.ensamblaje + "' no tiene " + pedido.DescribirSeleccion() + ". Sus piezas: " + Piezas(s.piezas) + "."))
                    + " No se cambió nada." + ayuda);
            if (r.Count == 0)
                throw new ArgumentException("Ningún ensamblaje del dibujo tiene " + pedido.DescribirSeleccion() + "."
                    + (ensamblajes.Count == 0 ? " El dibujo no tiene ensamblajes." : " Piezas por ensamblaje: " + string.Join(" | ", ensamblajes.Select(e => e.ensamblaje + ": " + Piezas(e.piezas))) + ".")
                    + " No se cambió nada." + ayuda);
            return r;
        }

        /// <summary>
        /// Nombre de la pieza nueva, el de siempre «&lt;ensamblaje&gt; - &lt;id&gt;» con el id = la clase corta de la pieza nueva;
        /// si ya existe en el dibujo, con el lado (_d / _i) y después _2, _3...
        /// </summary>
        public static string NombreNuevo(string ensamblaje, string claseNueva, string lado, Func<string, bool> ocupado)
        {
            string id = Corta(claseNueva);
            if (id.Length == 0) id = "pieza";
            string n = Ensamblaje.NombrePieza(ensamblaje, id);
            if (!ocupado(n)) return n;
            string sufijo = lado == "izquierda" ? "_i" : lado == "derecha" ? "_d" : "";
            if (sufijo.Length > 0)
            {
                n = Ensamblaje.NombrePieza(ensamblaje, id + sufijo);
                if (!ocupado(n)) return n;
            }
            for (int k = 2; ; k++)
            {
                n = Ensamblaje.NombrePieza(ensamblaje, id + sufijo + "_" + k.ToString(CultureInfo.InvariantCulture));
                if (!ocupado(n)) return n;
            }
        }

        /// <summary>
        /// Valores pedidos en 'parametros' con una clave de la paleta (o del PKT): se validan antes de importar nada, también
        /// en la comprobación previa. Los que no son clave pueden ser un nombre visible y se resuelven al importar.
        /// </summary>
        public static void ValidarPedidos(IDictionary<string, JsonElement> pedidos, PiezaPaleta nueva)
        {
            foreach (var kv in pedidos)
            {
                var par = nueva.Parametros.FirstOrDefault(x => string.Equals(x.Clave, kv.Key, StringComparison.OrdinalIgnoreCase) && x.Tipo != "desconocido");
                if (par == null) continue;
                try { Ensamblaje.ConvertirValor(kv.Value, par.Tipo, par.Opciones); }
                catch (ArgumentException ex) { throw new ArgumentException("Pieza nueva (" + nueva.Clase + "), parámetro '" + par.Clave + "': " + ex.Message); }
            }
        }

        /// <summary>
        /// Qué valor toma cada parámetro de la pieza nueva. Por orden: 'pedido' (en 'parametros', por clave o nombre visible;
        /// error con la lista si no existe o el valor no vale), 'copiado' (con 'conservar', la vieja tiene la misma clave
        /// interna y un tipo compatible) y 'por_defecto' (el valor de la paleta, o el que ponga Civil 3D si la paleta no
        /// trae). Los internos (Side, Version) no se tocan. 'Perdidos': los valores de la vieja que no pasan a la nueva (la
        /// nueva no tiene esa clave, el tipo o la opción no valen, o conservar_parametros=false), con el motivo.
        /// </summary>
        public static PlanParametros PlanificarParametros(IList<ParamLeido> viejos, IList<ParamLeido> nuevos, IList<ParametroPaleta> paleta,
            IDictionary<string, JsonElement> pedidos, bool conservar)
        {
            var plan = new PlanParametros();
            viejos = viejos ?? new List<ParamLeido>();
            paleta = paleta ?? new List<ParametroPaleta>();
            var disponibles = nuevos.Select(n => (n.Clave, n.Nombre)).ToList();
            ParamLeido Viejo(string clave) => viejos.FirstOrDefault(v => string.Equals(v.Clave, clave, StringComparison.OrdinalIgnoreCase));

            var pedidas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in pedidos ?? new Dictionary<string, JsonElement>())
            {
                string clave;
                try { clave = Ensamblaje.ResolverParametro(kv.Key, disponibles); }
                catch (ArgumentException ex) { throw new ArgumentException("Pieza nueva: " + ex.Message); }
                if (!EnsamblajeCopia.SeCopia(clave))
                    throw new ArgumentException("'parametros' no admite '" + kv.Key + "' (" + clave + "): el lado de la pieza nueva es el de la pieza que reemplaza.");
                if (!pedidas.Add(clave)) throw new ArgumentException("El parámetro '" + clave + "' está pedido dos veces en 'parametros' (por clave y por nombre visible).");
                var n = nuevos.First(x => x.Clave == clave);
                var opciones = n.Opciones.Count > 0 ? n.Opciones : paleta.FirstOrDefault(x => string.Equals(x.Clave, clave, StringComparison.OrdinalIgnoreCase))?.Opciones;
                object valor;
                try { valor = Ensamblaje.ConvertirValor(kv.Value, n.Tipo, opciones); }
                catch (ArgumentException ex) { throw new ArgumentException("Pieza nueva, parámetro '" + clave + "': " + ex.Message); }
                plan.Decisiones.Add(new DecisionParametro { Clave = clave, Tipo = n.Tipo, Origen = DecisionParametro.Pedido, Valor = valor, ValorAnterior = Viejo(clave)?.Valor });
            }

            foreach (var n in nuevos)
            {
                if (pedidas.Contains(n.Clave) || !EnsamblajeCopia.SeCopia(n.Clave)) continue;
                var v = Viejo(n.Clave);
                string motivo;
                if (v == null) motivo = "la pieza vieja no lo tiene";
                else if (!conservar)
                {
                    motivo = "conservar_parametros=false";
                    plan.Perdidos.Add(new ParametroPerdido { Clave = v.Clave, Tipo = v.Tipo, Valor = v.Valor, Motivo = motivo });
                }
                else
                {
                    var opcionesNuevas = n.Opciones.Count > 0 ? n.Opciones : paleta.FirstOrDefault(x => string.Equals(x.Clave, n.Clave, StringComparison.OrdinalIgnoreCase))?.Opciones;
                    if (Compatible(v, n, opcionesNuevas, out object valor, out motivo))
                    {
                        plan.Decisiones.Add(new DecisionParametro { Clave = n.Clave, Tipo = n.Tipo, Origen = DecisionParametro.Copiado, Valor = valor, ValorAnterior = v.Valor });
                        continue;
                    }
                    plan.Perdidos.Add(new ParametroPerdido { Clave = v.Clave, Tipo = v.Tipo, Valor = v.Valor, Motivo = motivo });
                }
                var pd = paleta.FirstOrDefault(x => string.Equals(x.Clave, n.Clave, StringComparison.OrdinalIgnoreCase) && x.Tipo == n.Tipo)?.PorDefecto;
                plan.Decisiones.Add(new DecisionParametro { Clave = n.Clave, Tipo = n.Tipo, Origen = DecisionParametro.PorDefecto, Valor = pd, ValorAnterior = v?.Valor, Motivo = motivo });
            }

            foreach (var v in viejos)
            {
                if (!EnsamblajeCopia.SeCopia(v.Clave) || pedidas.Contains(v.Clave)) continue;
                if (nuevos.Any(n => string.Equals(n.Clave, v.Clave, StringComparison.OrdinalIgnoreCase))) continue;
                plan.Perdidos.Add(new ParametroPerdido { Clave = v.Clave, Tipo = v.Tipo, Valor = v.Valor, Motivo = "la pieza nueva no tiene este parámetro" });
            }
            return plan;
        }

        /// <summary>
        /// Si el valor de la pieza vieja vale para el parámetro de la nueva con la misma clave. Mismo tipo: sí; en las listas,
        /// la opción se busca por su nombre (el número puede cambiar entre versiones de la pieza) o, si la vieja no trae
        /// nombres, por su valor. Entero sin lista → número: sí. Número entero (±0,0001) → entero sin lista: sí. Lo demás, no.
        /// </summary>
        public static bool Compatible(ParamLeido viejo, ParamLeido nuevo, IList<OpcionPaleta> opcionesNuevas, out object valor, out string motivo)
        {
            valor = null; motivo = null;
            if (viejo.Valor == null) { motivo = "la pieza vieja no tiene valor"; return false; }
            opcionesNuevas = opcionesNuevas ?? new List<OpcionPaleta>();
            if (viejo.Tipo == nuevo.Tipo)
            {
                if (viejo.Tipo != "long" || opcionesNuevas.Count == 0)
                {
                    valor = viejo.Tipo == "long" ? (object)Convert.ToInt32(viejo.Valor, CultureInfo.InvariantCulture) : viejo.Valor;
                    return true;
                }
                int v = Convert.ToInt32(viejo.Valor, CultureInfo.InvariantCulture);
                string nombre = viejo.Opciones.FirstOrDefault(o => o.Valor == v)?.Nombre;
                OpcionPaleta op = nombre != null
                    ? opcionesNuevas.FirstOrDefault(o => string.Equals(o.Nombre, nombre, StringComparison.OrdinalIgnoreCase))
                    : opcionesNuevas.FirstOrDefault(o => o.Valor == v);
                if (op != null) { valor = op.Valor; return true; }
                motivo = (nombre != null ? "la opción '" + nombre + "'" : "el valor " + v) + " no es una opción de la pieza nueva ("
                    + string.Join(", ", opcionesNuevas.Select(o => o.Nombre + " (" + o.Valor + ")")) + ")";
                return false;
            }
            if (viejo.Tipo == "long" && nuevo.Tipo == "double" && viejo.Opciones.Count == 0)
            {
                valor = Convert.ToDouble(viejo.Valor, CultureInfo.InvariantCulture);
                return true;
            }
            if (viejo.Tipo == "double" && nuevo.Tipo == "long" && opcionesNuevas.Count == 0)
            {
                double d = Convert.ToDouble(viejo.Valor, CultureInfo.InvariantCulture);
                if (Math.Abs(d - Math.Round(d)) <= Ensamblaje.Tolerancia && Math.Abs(d) <= int.MaxValue)
                {
                    valor = (int)Math.Round(d);
                    return true;
                }
                motivo = "el valor " + d.ToString(CultureInfo.InvariantCulture) + " no es entero y la pieza nueva lo pide entero";
                return false;
            }
            motivo = "tipo distinto (" + viejo.Tipo + " en la vieja, " + nuevo.Tipo + " en la nueva)";
            return false;
        }

        /// <summary>
        /// Comprueba un ensamblaje releído ('despues') frente a cómo estaba ('antes') y lo pedido: cada pieza nueva en el
        /// grupo y la posición de la vieja, con su lado, su madre (la de la vieja, o su sustituta si también se reemplazó),
        /// su clase y los parámetros pedidos y copiados (±0,0001); la vieja fuera del ensamblaje; las piezas que colgaban de
        /// la vieja, ahora de la nueva; y el mismo número de piezas. Devuelve las diferencias (vacía si todo coincide).
        /// </summary>
        public static List<string> Comprobar(IList<PiezaEnsamblaje> antes, IList<PiezaEnsamblaje> despues, IList<ReemplazoEsperado> reemplazos)
        {
            var errores = new List<string>();
            var sustituta = reemplazos.Where(r => r.Vieja?.Id != null && r.IdNueva != null).ToDictionary(r => r.Vieja.Id, r => r.IdNueva);
            string Esperada(string madreVieja) => madreVieja != null && sustituta.TryGetValue(madreVieja, out var n) ? n : madreVieja;
            string NombreDe(string id)
            {
                if (id == null) return Ensamblaje.Eje;
                return despues.FirstOrDefault(x => x.Id == id)?.Nombre ?? antes.FirstOrDefault(x => x.Id == id)?.Nombre ?? reemplazos.FirstOrDefault(r => r.IdNueva == id)?.NombreNueva ?? "(pieza " + id + ")";
            }
            string Posicion(PiezaEnsamblaje p) => "grupo '" + p.Grupo + "' (" + (p.GrupoIndice + 1) + "), posición " + (p.Orden + 1);

            if (despues.Count != antes.Count) errores.Add("el ensamblaje tenía " + antes.Count + " piezas y ahora tiene " + despues.Count);
            foreach (var r in reemplazos)
            {
                if (despues.Any(x => x.Id == r.Vieja.Id)) errores.Add("la pieza vieja '" + r.Vieja.Nombre + "' sigue en el ensamblaje");
                var n = despues.FirstOrDefault(x => x.Id == r.IdNueva);
                if (n == null) { errores.Add("la pieza nueva '" + r.NombreNueva + "' no está en el ensamblaje"); continue; }
                if (n.GrupoIndice != r.Vieja.GrupoIndice || n.Orden != r.Vieja.Orden)
                    errores.Add(n.Nombre + ": está en " + Posicion(n) + " y la vieja estaba en " + Posicion(r.Vieja));
                if (r.Lado != null && !string.Equals(n.Lado, r.Lado, StringComparison.OrdinalIgnoreCase))
                    errores.Add(n.Nombre + ": lado " + n.Lado + " (la vieja era " + r.Lado + ")");
                string madre = Esperada(r.Vieja.MadreId);
                if (n.MadreId != madre)
                    errores.Add(n.Nombre + ": enganchada en " + NombreDe(n.MadreId) + " (la vieja lo estaba en " + NombreDe(madre) + ")");
                if (r.ClaseNueva != null && !MismaClase(n.Clase, r.ClaseNueva))
                    errores.Add(n.Nombre + ": clase " + (n.Clase ?? "(desconocida)") + " (se pidió " + r.ClaseNueva + ")");
                foreach (var d in r.Parametros.Decisiones.Where(x => x.SeComprueba))
                {
                    if (!n.Parametros.TryGetValue(d.Clave, out var leido)) { errores.Add(n.Nombre + ": no se pudo releer el parámetro '" + d.Clave + "'"); continue; }
                    if (!Ensamblaje.Iguales(d.Valor, leido))
                        errores.Add(n.Nombre + ": " + d.Clave + " = " + Verificacion.Texto(leido) + " (" + (d.Origen == DecisionParametro.Pedido ? "se pidió " : "se copió ") + Verificacion.Texto(d.Valor) + ")");
                }
            }
            // Las piezas que colgaban de una vieja (y no se reemplazaron) deben colgar ahora de su sustituta
            foreach (var h in antes.Where(p => p.MadreId != null && sustituta.ContainsKey(p.MadreId) && !sustituta.ContainsKey(p.Id)))
            {
                var hd = despues.FirstOrDefault(x => x.Id == h.Id);
                if (hd == null) { errores.Add("la pieza '" + h.Nombre + "', que colgaba de '" + NombreDe(h.MadreId) + "', ya no está en el ensamblaje"); continue; }
                string madre = Esperada(h.MadreId);
                if (hd.MadreId != madre)
                    errores.Add("la pieza '" + h.Nombre + "' quedó enganchada en " + NombreDe(hd.MadreId) + " (debía seguir en " + NombreDe(madre) + ", la sustituta de '" + NombreDe(h.MadreId) + "')");
            }
            return errores;
        }

        /// <summary>Clave de una posición del ensamblaje para 'antes'/'despues' de la respuesta.</summary>
        public static string Posicion(string ensamblaje, PiezaEnsamblaje p)
            => ensamblaje + " / grupo " + (p.GrupoIndice + 1) + " '" + p.Grupo + "' / pieza " + (p.Orden + 1);
    }
}
