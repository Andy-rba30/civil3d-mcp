using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using ArbaMcp.Nucleo;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.Settings;
using Civ = Autodesk.Civil.DatabaseServices;
using CivRt = Autodesk.Civil.Runtime;

namespace ArbaMcp
{
    /// <summary>
    /// Ensamblajes (1.23.0): listar_paleta_subensamblajes (lee los catálogos .atc de la paleta instalada),
    /// crear_ensamblaje (AssemblyCollection.Add, SubassemblyCollection.ImportStockSubassembly, Subassembly.Side,
    /// Param*.Value y Assembly.AddSubassembly en una transacción) y cambiar_parametros_subensamblaje (Param*.Value de un
    /// ensamblaje que ya existe). La lógica sin Civil 3D está en ArbaMcp.Nucleo.Ensamblaje. Diseño en
    /// docs/superpowers/specs/2026-11-28-crear-ensamblaje-design.md.
    ///
    /// Simulación de crear_ensamblaje (decisión del dueño, 28/11/2026): para dar los parámetros reales de cada pieza hay
    /// que importarla, y eso no se puede con el bloqueo de lectura de las simulaciones normales. Por eso la herramienta
    /// declara SimularEnDocumento: el servidor deja su simulación en contexto Documento, donde importa las piezas en una
    /// transacción que se aborta, con copia de seguridad y su propia entrada en Deshacer (como ejecutar_codigo). La
    /// comprobación previa de 1.10.1 (simular=true en contexto Aplicación, sin HiloPrincipal.EnTrabajoDeDocumento) solo
    /// valida nombres, sin importar nada.
    /// </summary>
    public static partial class Herramientas
    {
        private const string HerramientaPaleta = "listar_paleta_subensamblajes";
        private const string HerramientaCrearEnsamblaje = "crear_ensamblaje";
        private const string HerramientaParametros = "cambiar_parametros_subensamblaje";

        // ------------------------------------------------------------------ paleta
        private static readonly object CerrojoPaleta = new object();
        private static List<PiezaPaleta> _paleta;
        private static List<string> _avisosPaleta;

        /// <summary>Carpetas «Road Catalog» de la paleta instalada (una por idioma) en %ProgramData%\Autodesk\C3D 2027.</summary>
        private static List<string> CarpetasPaleta()
        {
            string raiz = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Autodesk", "C3D 2027");
            var l = new List<string>();
            if (!Directory.Exists(raiz)) return l;
            foreach (var idioma in Directory.GetDirectories(raiz))
            {
                string c = Path.Combine(idioma, "Tool Catalogs", "Road Catalog");
                if (Directory.Exists(c)) l.Add(c);
            }
            return l;
        }

        /// <summary>Piezas de la paleta (se leen una vez por sesión de Civil 3D); las clases repetidas entre idiomas, una vez.</summary>
        private static List<PiezaPaleta> Paleta(out List<string> avisos)
        {
            lock (CerrojoPaleta)
            {
                if (_paleta == null)
                {
                    var lista = new List<PiezaPaleta>();
                    var av = new List<string>();
                    var carpetas = CarpetasPaleta();
                    foreach (var carpeta in carpetas)
                        foreach (var f in Directory.GetFiles(carpeta, "*.atc").Where(PaletaSubensamblajes.EsCatalogoDeSubensamblajes).OrderBy(x => x))
                        {
                            try
                            {
                                foreach (var p in PaletaSubensamblajes.Leer(File.ReadAllText(f), f))
                                    if (!lista.Any(x => string.Equals(x.Clase, p.Clase, StringComparison.OrdinalIgnoreCase))) lista.Add(p);
                            }
                            catch (Exception ex) { av.Add(ex.Message); }
                        }
                    if (lista.Count == 0)
                        throw new InvalidOperationException("No se encontró la paleta de subensamblajes de Civil 3D 2027 (catálogos «C3D Metric * Subassembly Catalog.atc» en " +
                            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Autodesk", "C3D 2027", "<idioma>", "Tool Catalogs", "Road Catalog") +
                            "; carpetas encontradas: " + (carpetas.Count == 0 ? "ninguna" : string.Join("; ", carpetas)) + ")." + (av.Count > 0 ? " " + string.Join(" ", av) : ""));
                    _paleta = lista;
                    _avisosPaleta = av;
                }
                avisos = new List<string>(_avisosPaleta);
                return _paleta;
            }
        }

        // ------------------------------------------------------------------ parámetros vivos de una pieza
        private sealed class ParamVivo
        {
            public string Clave, Nombre, Tipo;
            public object Valor;
            public List<OpcionPaleta> Opciones = new List<OpcionPaleta>();
            public Action<object> Escribir;
        }

        private static List<ParamVivo> ParamsVivos(Civ.Subassembly sub)
        {
            var l = new List<ParamVivo>();
            ParamVivo Base(object p, string tipo) => new ParamVivo
            {
                Clave = Seguro(() => Api.Leer<string>(p, null, "Key")),
                Nombre = Seguro(() => Api.Leer<string>(p, null, "DisplayName")),
                Tipo = tipo
            };
            foreach (CivRt.ParamDouble p in Seguro(() => sub.ParamsDouble.Cast<CivRt.ParamDouble>().ToList(), new List<CivRt.ParamDouble>()))
            {
                var v = Base(p, "double"); var q = p;
                v.Valor = Seguro<object>(() => q.Value); v.Escribir = x => q.Value = Convert.ToDouble(x, System.Globalization.CultureInfo.InvariantCulture);
                l.Add(v);
            }
            foreach (CivRt.ParamLong p in Seguro(() => sub.ParamsLong.Cast<CivRt.ParamLong>().ToList(), new List<CivRt.ParamLong>()))
            {
                var v = Base(p, "long"); var q = p;
                v.Valor = Seguro<object>(() => q.Value); v.Escribir = x => q.Value = Convert.ToInt32(x, System.Globalization.CultureInfo.InvariantCulture);
                uint n = Seguro(() => q.EnumCount(), 0u);
                for (uint i = 0; i < n; i++)
                {
                    try { string nombre = null, visible = null; int valor = 0; q.GetEnumData(i, ref nombre, ref visible, ref valor); v.Opciones.Add(new OpcionPaleta { Nombre = nombre, Valor = valor }); }
                    catch { }
                }
                l.Add(v);
            }
            foreach (CivRt.ParamString p in Seguro(() => sub.ParamsString.Cast<CivRt.ParamString>().ToList(), new List<CivRt.ParamString>()))
            {
                var v = Base(p, "string"); var q = p;
                v.Valor = Seguro<object>(() => q.Value); v.Escribir = x => q.Value = Convert.ToString(x, System.Globalization.CultureInfo.InvariantCulture);
                l.Add(v);
            }
            foreach (CivRt.ParamBool p in Seguro(() => sub.ParamsBool.Cast<CivRt.ParamBool>().ToList(), new List<CivRt.ParamBool>()))
            {
                var v = Base(p, "bool"); var q = p;
                v.Valor = Seguro<object>(() => q.Value); v.Escribir = x => q.Value = (bool)x;
                l.Add(v);
            }
            return l.Where(x => !string.IsNullOrEmpty(x.Clave)).ToList();
        }

        private static object ValorRespuesta(object v) => v is double d ? N(d) : v;

        private static List<PuntoPieza> PuntosDe(Civ.Subassembly sub)
        {
            var l = new List<PuntoPieza>();
            foreach (Civ.Point p in Seguro(() => sub.Points.Cast<Civ.Point>().ToList(), new List<Civ.Point>()))
                l.Add(new PuntoPieza
                {
                    Indice = p.Index,
                    Desplazamiento = p.Offset,
                    Cota = p.Elevation,
                    Codigos = Seguro(() => Api.Lista(p.Codes).Select(c => c?.ToString()).Where(c => !string.IsNullOrEmpty(c)).ToArray(), new string[0])
                });
            return l;
        }

        private static ObjectId BuscarEnsamblajeONull(Transaction tr, string nombre)
        {
            foreach (ObjectId id in CivilApplication.ActiveDocument.AssemblyCollection)
                if (!id.IsNull && tr.GetObject(id, OpenMode.ForRead) is Civ.Assembly asm && string.Equals(asm.Name, nombre, StringComparison.OrdinalIgnoreCase)) return id;
            return ObjectId.Null;
        }

        /// <summary>Corredores (y región) que usan el ensamblaje.</summary>
        private static List<Dictionary<string, object>> UsosDeEnsamblaje(Transaction tr, ObjectId idAsm)
        {
            var l = new List<Dictionary<string, object>>();
            foreach (ObjectId idCor in CivilApplication.ActiveDocument.CorridorCollection)
            {
                if (!(tr.GetObject(idCor, OpenMode.ForRead) is Civ.Corridor cor)) continue;
                foreach (Civ.Baseline bl in cor.Baselines)
                    foreach (Civ.BaselineRegion reg in bl.BaselineRegions)
                        if (reg.AssemblyId == idAsm) l.Add(new Dictionary<string, object> { ["corredor"] = cor.Name, ["linea_base"] = bl.Name, ["region"] = reg.Name });
            }
            return l;
        }

        /// <summary>
        /// Pieza madre y punto de enganche de una pieza (1.23.0): la madre es Subassembly.SubassemblyHookTo; el punto, el de
        /// la madre con el desplazamiento y la cota del origen de la hija (Subassembly.Origin), probados primero relativos
        /// al ensamblaje (Assembly.Location) y luego al origen de la madre. Sin coincidencia, punto null.
        /// </summary>
        private static (string madre, Dictionary<string, object> punto) EngancheDe(Transaction tr, Civ.Assembly asm, Civ.Subassembly sub)
            => EngancheDe(tr, asm, sub, out _);

        /// <summary>Igual, y 'posicionMadre' = grupo y orden (desde 0) de la madre en su grupo: varias piezas pueden llamarse igual.</summary>
        private static (string madre, Dictionary<string, object> punto) EngancheDe(Transaction tr, Civ.Assembly asm, Civ.Subassembly sub, out Dictionary<string, object> posicionMadre)
        {
            posicionMadre = null;
            ObjectId idPadre = Seguro(() => sub.SubassemblyHookTo, ObjectId.Null);
            if (idPadre.IsNull) return (Ensamblaje.Eje, null);
            string madre = NombreDe(tr, idPadre);
            try
            {
                foreach (Civ.AssemblyGroup g in asm.Groups)
                {
                    int i = 0;
                    foreach (ObjectId id in g.GetSubassemblyIds())
                    {
                        if (id == idPadre) { posicionMadre = new Dictionary<string, object> { ["grupo"] = g.Name, ["orden"] = i }; break; }
                        i++;
                    }
                    if (posicionMadre != null) break;
                }
            }
            catch { }
            try
            {
                if (!(tr.GetObject(idPadre, OpenMode.ForRead) is Civ.Subassembly padre)) return (madre, null);
                var puntos = PuntosDe(padre);
                var o = sub.Origin;
                var refs = new List<(Point3d p, string base_)> { (asm.Location, "ensamblaje"), (padre.Origin, "pieza_madre") };
                foreach (var (r, base_) in refs)
                {
                    var pt = Ensamblaje.PuntoEnganchado(puntos, o.X - r.X, o.Y - r.Y);
                    if (pt != null)
                        return (madre, new Dictionary<string, object> { ["indice"] = pt.Indice, ["codigos"] = pt.Codigos, ["desplazamiento"] = N(pt.Desplazamiento), ["cota"] = N(pt.Cota), ["referencia"] = base_ });
                }
            }
            catch (Exception ex) { Historial.Registrar("No se pudo leer el punto de enganche de " + sub.Name + ": " + Raiz(ex).Message); }
            return (madre, null);
        }

        /// <summary>Lado, padre, punto de enganche, grupo y parámetros de cada pieza del ensamblaje, en orden de grupo.</summary>
        private static List<Dictionary<string, object>> LeerPiezasEnsamblaje(Transaction tr, Civ.Assembly asm)
        {
            var l = new List<Dictionary<string, object>>();
            foreach (Civ.AssemblyGroup g in asm.Groups)
                foreach (ObjectId idSub in g.GetSubassemblyIds())
                {
                    if (idSub.IsNull || !(tr.GetObject(idSub, OpenMode.ForRead) is Civ.Subassembly sub)) continue;
                    var (madre, punto) = EngancheDe(tr, asm, sub);
                    var vivos = ParamsVivos(sub);
                    l.Add(new Dictionary<string, object>
                    {
                        ["nombre"] = sub.Name,
                        ["clase"] = Seguro(() => sub.GeometryGenerator?.MacroOrClassName),
                        ["lado"] = Lado(sub.Side),
                        ["grupo"] = g.Name,
                        ["engancha_en"] = madre,
                        ["punto_enganche"] = punto,
                        ["parametros"] = vivos.ToDictionary(p => p.Clave, p => ValorRespuesta(p.Valor)),
                        // Para mostrar: las opciones de lista con su nombre ("RightLO (2)")
                        ["parametros_texto"] = vivos.ToDictionary(p => p.Clave, p =>
                        {
                            var op = p.Opciones.FirstOrDefault(o => Ensamblaje.Iguales(o.Valor, p.Valor));
                            return op != null ? (object)(op.Nombre + " (" + op.Valor + ")") : ValorRespuesta(p.Valor);
                        })
                    });
                }
            return l;
        }

        // ------------------------------------------------------------------ estilos del ensamblaje
        /// <summary>Estilo por nombre en una colección de estilos (StylesRoot.CodeSetStyles / AssemblyStyles); error con la lista.</summary>
        private static ObjectId EstiloPorNombre(Transaction tr, string coleccion, string nombre, string parametro)
        {
            var col = Api.Leer<object>(CivilApplication.ActiveDocument.Styles, null, coleccion);
            var nombres = new List<string>();
            foreach (var o in Api.Lista(col))
            {
                if (!(o is ObjectId id)) continue;
                // NombreDeEstilo (DBObject.Name tipado): por reflexión el nombre de un estilo no se lee (validado 28/11/2026)
                string n = NombreDeEstilo(tr, id);
                if (n == null) continue;
                if (string.Equals(n, nombre, StringComparison.OrdinalIgnoreCase)) return id;
                nombres.Add(n);
            }
            throw new ArgumentException("No existe el estilo '" + nombre + "' para '" + parametro + "'. Estilos del dibujo: " + (nombres.Count == 0 ? "ninguno" : string.Join(", ", nombres)) + ".");
        }

        /// <summary>
        /// Estilo por defecto del comando Crear ensamblaje (SettingsCmdCreateAssembly → StyleSettings → AssemblyStyleId o
        /// CodeSetStyleId), el que usa Civil 3D al crear un ensamblaje desde la cinta. Null si no se puede leer.
        /// </summary>
        private static ObjectId EstiloPorDefectoEnsamblaje(string propiedad, List<string> avisos)
        {
            try
            {
                var ajustes = CivilApplication.ActiveDocument.Settings.GetSettings<SettingsCmdCreateAssembly>();
                var estilos = Api.Leer<object>(ajustes, null, "StyleSettings");
                var prop = Api.Leer<object>(estilos, null, propiedad);
                var id = Api.Leer<ObjectId>(prop, ObjectId.Null, "Value");
                if (id.IsNull)
                    avisos.Add("No se encontró el estilo por defecto de Crear ensamblaje (" + propiedad + "): el ensamblaje queda con el que ponga Civil 3D. Pasa 'estilo' o 'estilo_codigos' para elegirlo.");
                return id;
            }
            catch (Exception ex)
            {
                avisos.Add("No se pudo leer el estilo por defecto de Crear ensamblaje (" + propiedad + "): " + Raiz(ex).Message + ". El ensamblaje queda con el que ponga Civil 3D.");
                return ObjectId.Null;
            }
        }

        // ------------------------------------------------------------------ registro
        private static void RegistrarEnsamblajes()
        {
            Registrar(new Herramienta
            {
                Nombre = HerramientaPaleta,
                Contexto = ContextoEjecucion.Aplicacion,
                Descripcion = "Lista las piezas (subensamblajes .NET) de la paleta de herramientas instalada de Civil 3D 2027, de los catálogos métricos «C3D Metric <categoría> Subassembly Catalog.atc» (sin los VBA): nombre corto, clase (la que recibe crear_ensamblaje en 'clase', como Subassembly.BasicLane), categoría (Basic, Lanes, Shoulders, Daylight, Generic...) y palabras clave. Con 'parametros'=true añade los parámetros de cada pieza tal como los trae la paleta: clave interna, tipo, valor por defecto métrico (el que Civil 3D pone al insertarla desde la paleta y el que usa crear_ensamblaje si no se da otro) y, en los de lista, sus opciones. El lado no figura: va en 'lado' de crear_ensamblaje. Solo lee archivos: no toca el dibujo.",
                Parametros =
                {
                    P("categoria", "string", "Categoría (Basic, Lanes, Shoulders, Daylight, Generic, CurbAndGutters, Medians...); sin ella, todas"),
                    P("buscar", "string", "Texto a buscar en la clase, la categoría o las palabras clave (por ejemplo 'Lane' o 'Daylight')"),
                    P("parametros", "boolean", "Con true añade los parámetros de cada pieza (por defecto false; conviene filtrar antes con 'categoria' o 'buscar')")
                },
                Ejecutar = a =>
                {
                    var todas = Paleta(out var avisos);
                    var lista = PaletaSubensamblajes.Filtrar(todas, Str(a, "categoria"), Str(a, "buscar"));
                    bool conParametros = Bool(a, "parametros", false);
                    return new
                    {
                        total = lista.Count,
                        categorias = todas.Select(p => p.Categoria).Distinct().OrderBy(x => x).ToList(),
                        piezas = lista.Select(p => p.ComoDiccionario(conParametros)).ToList(),
                        avisos = avisos.Count > 0 ? avisos : null
                    };
                }
            });

            Registrar(new Herramienta
            {
                Nombre = "leer_pkt",
                Contexto = ContextoEjecucion.Aplicacion,
                Descripcion = "Lee un subensamblaje de Subassembly Composer (.pkt) sin insertarlo: su clase y sus parámetros (clave, tipo, valor por defecto y opciones de lista), del catálogo .atc que trae el paquete. Sirve para usarlo en crear_ensamblaje con 'pkt'. Solo lee el archivo: no toca el dibujo.",
                Parametros = { P("ruta", "string", "Ruta completa del archivo .pkt", true) },
                Ejecutar = a =>
                {
                    var piezas = PaquetePkt.Leer(Requerido(a, "ruta").Trim());
                    return new { ruta = piezas[0].Archivo, piezas = piezas.Select(p => p.ComoDiccionario(true)).ToList() };
                }
            });

            Registrar(new Herramienta
            {
                Nombre = "generar_pkt",
                Contexto = ContextoEjecucion.Aplicacion,
                Descripcion = "Genera un subensamblaje de Subassembly Composer (.pkt) a partir de una descripción JSON: parámetros (double, pendiente, lista, entero, bool, texto) y pasos del flujo (variable, punto, punto_aux, enlace, forma, interseccion, curva, si, segun, error). Antes de escribir comprueba la estructura: nombres únicos, que cada paso use puntos y enlaces definidos antes en su camino del flujo, que las formas cierren y que las expresiones solo usen parámetros, variables, puntos y palabras de Composer; si algo falla, error con la lista y no escribe nada. Después, comprueba la geometría con comprobar_pkt (motor de Composer) y úsalo en crear_ensamblaje con 'pkt'. Solo escribe el archivo: no toca el dibujo.",
                Parametros =
                {
                    P("definicion", "json", "Descripción de la pieza: {\"nombre\":\"CunetaX\",\"descripcion\":\"...\",\"parametros\":[{\"nombre\":\"Ancho\",\"tipo\":\"double\",\"por_defecto\":0.95}],\"pasos\":[{\"punto\":\"P1\",\"codigos\":[\"EPS\"]},{\"punto\":\"P2\",\"desde\":\"P1\",\"dx\":\"Ancho\",\"dy\":\"-0.3\"},{\"enlace\":\"L1\",\"de\":\"P1\",\"a\":\"P2\",\"codigos\":[\"Top\"]}]}. Puntos: dx/dy desde 'desde'; o 'angulo' (grados), 'distancia' y 'referencia_angulo'; o 'hacia' y 'fraccion'. 'interseccion': punto1, pendiente1, punto2, pendiente2. 'curva': de, medio, a, segmentos. 'si': condición con 'entonces' y 'si_no'. 'segun': parámetro de lista con 'casos'. Expresiones en VB de Composer (IF(Side=Left, a, b), SE.LeftSO...)", true),
                    P("ruta", "string", "Ruta completa del .pkt que se escribe", true),
                    P("sobrescribir", "boolean", "Con true reemplaza un .pkt que ya existe (por defecto false: error si existe)")
                },
                Ejecutar = a =>
                {
                    string ruta = Requerido(a, "ruta").Trim();
                    if (!ruta.EndsWith(".pkt", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("'ruta' debe terminar en .pkt.");
                    if (File.Exists(ruta) && !Bool(a, "sobrescribir", false)) throw new ArgumentException("Ya existe '" + ruta + "'. Pasa sobrescribir=true para reemplazarlo u otra 'ruta'.");
                    if (!Tiene(a, "definicion")) throw new ArgumentException("Falta el parámetro obligatorio 'definicion'.");
                    var def = PktModelo.Leer(a.GetProperty("definicion"));
                    var errores = PktValidacion.Comprobar(def);
                    if (errores.Count > 0) throw new ArgumentException("La definición tiene " + errores.Count + " problema(s); no se escribió nada: " + string.Join(" | ", errores));
                    string guid = PktEscritura.Escribir(def, ruta);
                    var piezas = PaquetePkt.Leer(ruta);
                    return new
                    {
                        ruta = piezas[0].Archivo,
                        clase = piezas[0].Clase,
                        guid,
                        parametros = piezas[0].Parametros.Select(p => p.ComoDiccionario()).ToList(),
                        siguiente = "comprobar_pkt con esta ruta (geometría con el motor de Composer) y, si está bien, crear_ensamblaje con 'pkt'."
                    };
                }
            });

            RegistrarCrearEnsamblaje();
            RegistrarCambiarParametros();
            RegistrarEstiloCodigos();
        }

        // ------------------------------------------------------------------ crear_ensamblaje
        private static void RegistrarCrearEnsamblaje()
        {
            Registrar(new Herramienta
            {
                Nombre = HerramientaCrearEnsamblaje,
                SimularEnDocumento = true,
                Descripcion = "Crea un ensamblaje nuevo (sección tipo; accion=crear, por defecto) o cambia piezas de ensamblajes que ya existen por otra (accion=reemplazar_pieza). Crear: piezas de la paleta de Civil 3D, a izquierda y derecha, cada una enganchada al eje o a una pieza anterior, con sus parámetros, en una sola entrada de Deshacer. Vía: AssemblyCollection.Add, SubassemblyCollection.ImportStockSubassembly (la clase de listar_paleta_subensamblajes), Subassembly.Side, Param*.Value y Assembly.AddSubassembly. Cada pieza se llama '<ensamblaje> - <id>'. Los parámetros que no se dan toman el valor por defecto de la paleta; la respuesta los separa de los pedidos ('por_defecto') para que el usuario los revise. Relee el ensamblaje y comprueba clase, lado, pieza madre (Subassembly.SubassemblyHookTo) y cada parámetro (±0,0001); si algo no coincide, error y no queda nada. Reemplazar (sin cuadros de diálogo, en vez de _AECCCHANGESUBASSEMBLY): en 'ensamblaje' (uno, una lista o todos), cada pieza elegida con 'pieza', 'clase_actual' o 'pkt_actual' se cambia por una nueva de la paleta ('clase') o de un PKT ('pkt') llamada '<ensamblaje> - <clase corta>', con el lado de la vieja, en su mismo grupo, posición y enganche (Assembly.ReplaceSubassembly); con conservar_parametros (por defecto true) copia los valores de la vieja con la misma clave interna y un tipo compatible, y 'parametros' manda. La respuesta separa pedidos, copiados, por defecto y perdidos, y da 'corredores_afectados': quedan desactualizados (reconstruir_corredor después). Relee y comprueba grupo, posición, lado, enganche y parámetros (±0,0001); si no coincide, error sin reintentar. Si una pieza pedida no existe, error con la lista sin tocar nada. Con simular=true (por defecto en el flujo del agente) importa las piezas (y reemplaza) en una transacción que se aborta para devolver el resultado con TODOS sus parámetros sin cambiar nada; esa simulación, como la de ejecutar_codigo, hace copia de seguridad y deja su propia entrada en Deshacer. Avisa de los taludes (necesitarán objetivo de superficie en el corredor).",
                Parametros =
                {
                    P("accion", "string", "crear (por defecto): ensamblaje nuevo con 'nombre' y 'piezas'. reemplazar_pieza: cambia piezas de ensamblajes que ya existen (con 'ensamblaje', uno de 'pieza'/'clase_actual'/'pkt_actual' y uno de 'clase'/'pkt')"),
                    P("nombre", "string", "Con accion=crear (obligatorio): nombre del ensamblaje nuevo (no debe existir; ver listar_ensamblajes)"),
                    P("piezas", "json", "Con accion=crear (obligatorio). Lista ordenada de piezas: [{\"id\":\"carril_d\",\"clase\":\"Subassembly.BasicLane\",\"lado\":\"derecha\",\"engancha_en\":\"eje\",\"parametros\":{\"Width\":3.6}}, ...]. 'id': nombre corto único. 'clase': de listar_paleta_subensamblajes; o 'pkt': ruta completa de un .pkt de Subassembly Composer (ver leer_pkt), con 'clase' solo si el PKT trae varias piezas. 'lado': izquierda o derecha. 'engancha_en': \"eje\" o el id de una pieza anterior (por defecto la anterior del mismo lado, o el eje si es la primera). 'punto' (opcional): índice o código del punto de la pieza madre (por defecto el más exterior y, a igualdad, el más alto; para copiar un ensamblaje, el 'punto_enganche' que da listar_ensamblajes). 'grupo' (opcional, solo en la pieza que engancha en el eje): nombre del grupo que empieza, como \"Derecha\". 'copiar_de' (opcional): {\"ensamblaje\": \"...\", \"pieza\": \"...\", \"grupo\": \"...\"} copia todos los parámetros de esa pieza del dibujo; 'grupo' hace falta si el ensamblaje tiene dos piezas con ese nombre.'parametros': por clave interna o nombre visible; las listas aceptan la opción por nombre o por valor"),
                    P("punto_insercion", "json", "Punto [x, y] donde se dibuja el ensamblaje; por defecto, a la derecha de lo dibujado"),
                    P("tipo", "string", "Tipo de ensamblaje (AssemblyType): UndividedCrownedRoad (por defecto), DividedCrownedRoad u Other"),
                    P("estilo", "string", "Estilo del ensamblaje; por defecto el del comando Crear ensamblaje del dibujo"),
                    P("estilo_codigos", "string", "Estilo de conjunto de códigos (colores y rellenos de las piezas); por defecto el del comando Crear ensamblaje del dibujo. Para copiar un ensamblaje, el 'estilo_codigos' que da listar_ensamblajes"),
                    // 1.30.0 (B-7.1): accion=reemplazar_pieza
                    P("ensamblaje", "string", "Con accion=reemplazar_pieza (obligatorio): ensamblaje donde se cambia la pieza (ver listar_ensamblajes), una lista JSON [\"Ensamblaje 1\", \"Ensamblaje 2\"] o todos (los del dibujo que tengan esa pieza)"),
                    P("pieza", "string", "Con accion=reemplazar_pieza: la pieza que se cambia, por su nombre de subensamblaje (el 'nombre' de listar_ensamblajes). Pasa solo uno de pieza, clase_actual o pkt_actual"),
                    P("clase_actual", "string", "Con accion=reemplazar_pieza: cambia todas las piezas de esta clase (la 'clase' de listar_ensamblajes, como Subassembly.BasicCurb)"),
                    P("pkt_actual", "string", "Con accion=reemplazar_pieza: cambia todas las piezas de este PKT de Subassembly Composer (nombre del archivo, como Bordillo.pkt, o ruta completa)"),
                    P("clase", "string", "Con accion=reemplazar_pieza: pieza nueva de la paleta (de listar_paleta_subensamblajes, como Subassembly.BasicCurbAndGutter). Junto con 'pkt', elige la pieza si el PKT trae varias"),
                    P("pkt", "string", "Con accion=reemplazar_pieza: ruta completa del .pkt de la pieza nueva (ver leer_pkt), en vez de una pieza de la paleta"),
                    P("parametros", "json", "Con accion=reemplazar_pieza: parámetros de la pieza nueva por clave interna o nombre visible, por ejemplo {\"Width\": 0.15}; mandan sobre los conservados. Las listas aceptan la opción por nombre o por valor"),
                    P("conservar_parametros", "boolean", "Con accion=reemplazar_pieza: con true (por defecto) copia a la pieza nueva los valores de la vieja con la misma clave interna y un tipo compatible (las listas, por el nombre de la opción); con false, la nueva queda con los de la paleta"),
                    P("simular", "boolean", "Con true importa las piezas (y con reemplazar_pieza las cambia) en una transacción que se aborta y devuelve el resultado previsto con todos sus parámetros, sin cambiar nada (con copia y una entrada en Deshacer)")
                },
                Ejecutar = a =>
                {
                    bool enDocumento = HiloPrincipal.EnTrabajoDeDocumento;
                    if (PedidoReemplazo.LeerAccion(a) == PedidoReemplazo.AccionReemplazar)
                        return Escritura.Ejecutar(HerramientaCrearEnsamblaje, a, ctx => ReemplazarPieza(ctx, a, enDocumento), copiaAlSimular: enDocumento);
                    PedidoReemplazo.ComprobarCrear(a);   // 1.30.0: un parámetro de reemplazar_pieza sin accion=reemplazar_pieza es error
                    return Escritura.Ejecutar(HerramientaCrearEnsamblaje, a, ctx => CrearEnsamblaje(ctx, a, enDocumento), copiaAlSimular: enDocumento);
                }
            });
        }

        private sealed class PlanEnsamblaje
        {
            public string Nombre;
            public List<PiezaPedida> Piezas;
            public List<PiezaPaleta> DePaleta;
            public Point3d Punto;
            public bool PuntoPedido;
            public string Tipo;
            public string EstiloPedido, EstiloCodigosPedido;
            public ObjectId Estilo = ObjectId.Null, EstiloCodigos = ObjectId.Null;
        }

        private static object CrearEnsamblaje(Escritura.Contexto ctx, JsonElement a, bool enDocumento)
        {
            var plan = new PlanEnsamblaje { Nombre = Requerido(a, "nombre").Trim() };
            if (plan.Nombre.Length == 0) throw new ArgumentException("El parámetro 'nombre' no puede estar vacío.");
            if (!Tiene(a, "piezas")) throw new ArgumentException("Falta el parámetro obligatorio 'piezas'.");
            plan.Piezas = Ensamblaje.LeerPiezas(a.GetProperty("piezas"));
            var paleta = Paleta(out var avisosPaleta);
            ctx.Avisos.AddRange(avisosPaleta);
            // Pieza de la paleta (clase) o de un PKT de Subassembly Composer (pkt; si el PKT trae varias, 'clase' elige)
            plan.DePaleta = plan.Piezas.Select(p =>
            {
                if (p.Pkt == null) return PaletaSubensamblajes.Resolver(paleta, p.Clase);
                var dePkt = PaquetePkt.Leer(p.Pkt);
                if (p.Clase == null)
                {
                    if (dePkt.Count > 1) throw new ArgumentException("El PKT '" + p.Pkt + "' trae " + dePkt.Count + " piezas (" + string.Join(", ", dePkt.Select(x => x.Clase)) + "): indica cuál con 'clase' en la pieza '" + p.Id + "'.");
                    return dePkt[0];
                }
                return PaletaSubensamblajes.Resolver(dePkt, p.Clase);
            }).ToList();
            for (int i = 0; i < plan.Piezas.Count; i++) plan.Piezas[i].Clase = plan.DePaleta[i].Clase;
            plan.EstiloPedido = string.IsNullOrWhiteSpace(Str(a, "estilo")) ? null : Str(a, "estilo").Trim();
            plan.EstiloCodigosPedido = string.IsNullOrWhiteSpace(Str(a, "estilo_codigos")) ? null : Str(a, "estilo_codigos").Trim();
            plan.Tipo = string.IsNullOrWhiteSpace(Str(a, "tipo")) ? "UndividedCrownedRoad" : Str(a, "tipo").Trim();
            ValorEnum<Civ.AssemblyType>(plan.Tipo);   // error con los valores válidos si no existe
            // Parámetros pedidos por clave de la paleta: su valor se valida ya aquí (también en la comprobación previa,
            // sin importar nada). Un nombre que no es clave de la paleta puede ser un nombre visible, que solo se conoce
            // al importar la pieza: se resuelve (o da error con la lista) en AplicarParametros.
            for (int i = 0; i < plan.Piezas.Count; i++)
                foreach (var kv in plan.Piezas[i].Parametros)
                {
                    var par = plan.DePaleta[i].Parametros.FirstOrDefault(x => string.Equals(x.Clave, kv.Key, StringComparison.OrdinalIgnoreCase) && x.Tipo != "desconocido");
                    if (par == null) continue;
                    try { Ensamblaje.ConvertirValor(kv.Value, par.Tipo, par.Opciones); }
                    catch (ArgumentException ex) { throw new ArgumentException("Pieza '" + plan.Piezas[i].Id + "', parámetro '" + par.Clave + "': " + ex.Message); }
                }
            var pt = JsonArg(a, "punto_insercion");
            if (pt.ValueKind == JsonValueKind.Array && pt.GetArrayLength() >= 2)
            {
                plan.Punto = new Point3d(pt[0].GetDouble(), pt[1].GetDouble(), 0);
                plan.PuntoPedido = true;
            }
            else if (pt.ValueKind != JsonValueKind.Undefined && pt.ValueKind != JsonValueKind.Null)
                throw new ArgumentException("El parámetro 'punto_insercion' debe ser [x, y].");

            string accion = "Crear el ensamblaje '" + plan.Nombre + "' con " + plan.Piezas.Count + " pieza" + (plan.Piezas.Count == 1 ? "" : "s") + " de la paleta ("
                + string.Join(", ", plan.Piezas.Select(p => p.Id + ": " + p.Clase + (p.Pkt == null ? "" : " (PKT " + System.IO.Path.GetFileName(p.Pkt) + ")") + " " + p.Lado)) + ")";
            foreach (var p in plan.DePaleta.Where(p => p.Clase.IndexOf("Daylight", StringComparison.OrdinalIgnoreCase) >= 0 || p.Clase.IndexOf("SideSlope", StringComparison.OrdinalIgnoreCase) >= 0 || p.Clase.IndexOf("Surface", StringComparison.OrdinalIgnoreCase) >= 0).Select(p => p.Clase).Distinct())
                ctx.Avisos.Add("La pieza " + p + " necesita un objetivo de superficie en el corredor (crear_corredor con 'superficie_objetivo' lo asigna); sin él, «TargetDTM not found».");

            // 1.25.0 (A3): carriles LaneSuperelevationAOR con UseSuperelevation por defecto (ni pedido ni copiado)
            for (int i = 0; i < plan.Piezas.Count; i++)
            {
                string av = EnsamblajeCopia.AvisoPeraltePorDefecto(plan.Piezas[i], plan.DePaleta[i]);
                if (av != null) ctx.Avisos.Add(av);
            }

            var doc = ctx.Doc;
            Dictionary<string, object> Antes(Transaction tr)
            {
                foreach (var p in plan.Piezas.Where(x => x.CopiarDe != null)) PiezaOrigen(tr, p);   // 1.25.0: el origen de copiar_de existe
                if (!BuscarEnsamblajeONull(tr, plan.Nombre).IsNull)
                    throw new ArgumentException("Ya existe el ensamblaje '" + plan.Nombre + "'. Usa listar_ensamblajes o pasa otro 'nombre'.");
                foreach (var p in plan.Piezas)
                {
                    string n = Ensamblaje.NombrePieza(plan.Nombre, p.Id);
                    var ids = Seguro(() => CivilApplication.ActiveDocument.SubassemblyCollection.GetSubassemblyIdsByName(n), null);
                    if (ids != null && ids.Count > 0) throw new ArgumentException("Ya existe un subensamblaje llamado '" + n + "' en el dibujo. Usa otro 'nombre' de ensamblaje u otro 'id' de pieza.");
                }
                if (!plan.PuntoPedido) plan.Punto = PuntoLibre(ctx.Db);
                // Estilos (1.23.0, validación): los pedidos o los del comando Crear ensamblaje del dibujo. Sin estilo de
                // códigos, las piezas se dibujan con relleno negro
                var avisosEstilo = new List<string>();
                plan.Estilo = plan.EstiloPedido != null ? EstiloPorNombre(tr, "AssemblyStyles", plan.EstiloPedido, "estilo") : EstiloPorDefectoEnsamblaje("AssemblyStyleId", avisosEstilo);
                plan.EstiloCodigos = plan.EstiloCodigosPedido != null ? EstiloPorNombre(tr, "CodeSetStyles", plan.EstiloCodigosPedido, "estilo_codigos") : EstiloPorDefectoEnsamblaje("CodeSetStyleId", avisosEstilo);
                foreach (var av in avisosEstilo) if (!ctx.Avisos.Contains(av)) ctx.Avisos.Add(av);
                return new Dictionary<string, object> { ["nombre"] = plan.Nombre, ["existe"] = false, ["numero_piezas"] = 0 };
            }
            Dictionary<string, object> Prevision() => new Dictionary<string, object>
            {
                ["nombre"] = plan.Nombre,
                ["existe"] = true,
                ["numero_piezas"] = plan.Piezas.Count,
                ["piezas"] = plan.Piezas.Select(p => (object)new Dictionary<string, object> { ["nombre"] = Ensamblaje.NombrePieza(plan.Nombre, p.Id), ["clase"] = p.Clase, ["lado"] = p.Lado, ["engancha_en"] = p.EnganchaEn == Ensamblaje.Eje ? Ensamblaje.Eje : Ensamblaje.NombrePieza(plan.Nombre, p.EnganchaEn) }).ToList()
            };

            // --- simulación en contexto Documento: se importa todo y se aborta
            if (ctx.Simular && enDocumento)
            {
                Dictionary<string, object> antes, prevista;
                Dictionary<string, object> detalle;
                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    antes = Antes(tr);
                    ctx.EsperarCopia();
                    var construido = ConstruirEnsamblaje(tr, plan, ctx.Avisos);
                    // Validación de la 1.25.0 (F7): la relectura también dice su paso si falla
                    try { detalle = DetalleEnsamblaje(tr, construido, plan); }
                    catch (Exception ex) when (!(ex is ArgumentException))
                    {
                        throw new InvalidOperationException(EnsamblajeCopia.MensajeFalloEnsamblaje("releer las piezas importadas (Assembly.Groups, Subassembly.ParamsDouble...)", Raiz(ex).Message, plan.Piezas.Select(x => x.Clase)));
                    }
                    prevista = Prevision();
                    tr.Abort();
                }
                var sim = Escritura.Simulacion(ctx, antes, prevista, accion);
                detalle["copia"] = ctx.Copia;
                detalle["nota"] = "Simulación con las piezas importadas de verdad en una transacción abortada: no queda nada en el dibujo, pero hay copia de seguridad y una entrada en el menú Deshacer (sin efectos).";
                return ConExtras(sim, new Dictionary<string, object> { ["datos"] = detalle });
            }

            ObjectId creado = ObjectId.Null;
            Dictionary<string, object> detalleReal = null;
            var esperado = new Dictionary<string, object> { ["existe"] = true, ["numero_piezas"] = plan.Piezas.Count };
            var creacion = new Escritura.Creacion
            {
                Accion = accion,
                Antes = tr => Antes(tr),
                Prevision = tr =>
                {
                    if (ctx.Simular) ctx.Avisos.Add("Simulación sin importar las piezas (comprobación previa): los parámetros por defecto se conocen al simular en el dibujo o al crear.");
                    return Prevision();
                },
                Esperado = esperado,
                Crear = tr => (creado = ConstruirEnsamblaje(tr, plan, ctx.Avisos)),
                Despues = (tr, id) =>
                {
                    var asm = (Civ.Assembly)tr.GetObject(id, OpenMode.ForRead);
                    detalleReal = DetalleEnsamblaje(tr, id, plan);
                    var leidas = LeerPiezasEnsamblaje(tr, asm);
                    return new Dictionary<string, object>
                    {
                        ["nombre"] = asm.Name,
                        ["existe"] = !BuscarEnsamblajeONull(tr, plan.Nombre).IsNull,
                        ["numero_piezas"] = leidas.Count,
                        ["piezas"] = leidas.Select(p => (object)new Dictionary<string, object> { ["nombre"] = p["nombre"], ["clase"] = p["clase"], ["lado"] = p["lado"], ["engancha_en"] = p["engancha_en"] }).ToList()
                    };
                },
                Verificar = d =>
                {
                    var errores = (List<string>)detalleReal["no_coincide"];
                    string pedido = plan.EstiloCodigos.IsNull ? null : detalleReal["estilo_codigos_pedido"] as string;
                    string real = detalleReal["estilo_codigos"] as string;
                    if (pedido != null && !string.Equals(pedido, real, StringComparison.OrdinalIgnoreCase))
                        ctx.Avisos.Add("El ensamblaje quedó con el estilo de códigos '" + real + "' y se pidió '" + pedido + "': las piezas pueden verse distintas. Cámbialo en Propiedades del ensamblaje.");
                    if (errores.Count > 0)
                        throw new InvalidOperationException("El ensamblaje '" + plan.Nombre + "' se creó pero no coincide con lo pedido: " + string.Join("; ", errores) + ". No se reintenta; deshazlo con Ctrl+Z (_.UNDO 1) si no lo quieres.");
                },
                Extra = () => detalleReal
            };
            return Escritura.CrearObjeto(ctx, creacion);
        }

        /// <summary>Punto a la derecha de lo dibujado (como la vista de perfil); en un dibujo vacío, el origen.</summary>
        private static Point3d PuntoLibre(Database db)
        {
            try
            {
                var min = db.Extmin; var max = db.Extmax;
                if (max.X > min.X && max.Y >= min.Y && max.X < 1e15) return new Point3d(max.X + 50, min.Y, 0);
            }
            catch { }
            return new Point3d(0, 0, 0);
        }

        /// <summary>
        /// Crea el ensamblaje y sus piezas en la transacción (la copia ya está terminada). Por pieza: importar, lado,
        /// parámetros (los pedidos y, de los demás, el valor de la paleta si Civil 3D dejó otro) y enganche.
        /// </summary>
        private static ObjectId ConstruirEnsamblaje(Transaction tr, PlanEnsamblaje plan, List<string> avisos)
        {
            // Validación de la 1.25.0 (F7): LinkVertical (simular) falló con «Operation is not valid due to the current state
            // of the object» FUERA de los pasos con nombre, y el error salió sin paso ni sugerencia. Ahora todo el armado
            // lleva el paso en curso (pasoActual/piezaActual) y cualquier excepción sale con él.
            string pasoActual = "crear el ensamblaje (AssemblyCollection.Add)";
            PiezaPedida piezaActual = null;
            try
            {
                return ArmarEnsamblaje(tr, plan, avisos, (paso, pieza) => { pasoActual = paso; piezaActual = pieza; });
            }
            catch (ArgumentException) { throw; }
            catch (InvalidOperationException ex) when (ex.Message.Contains("Nada queda escrito")) { throw; }
            catch (Exception ex)
            {
                string error = Raiz(ex).Message;
                throw new InvalidOperationException(piezaActual != null
                    ? EnsamblajeCopia.MensajeFalloPieza(piezaActual.Id, piezaActual.Pkt ?? piezaActual.Clase, pasoActual, error)
                    : EnsamblajeCopia.MensajeFalloEnsamblaje(pasoActual, error, plan.Piezas.Select(x => x.Clase)));
            }
        }

        /// <summary>Lo que hace ConstruirEnsamblaje; 'paso' avisa del paso en curso (y de la pieza, o null) para el error.</summary>
        private static ObjectId ArmarEnsamblaje(Transaction tr, PlanEnsamblaje plan, List<string> avisos, Action<string, PiezaPedida> paso)
        {
            var civ = CivilApplication.ActiveDocument;
            ObjectId idAsm = civ.AssemblyCollection.Add(plan.Nombre, ValorEnum<Civ.AssemblyType>(plan.Tipo), plan.Punto);
            if (idAsm.IsNull) throw new InvalidOperationException("AssemblyCollection.Add no devolvió el ensamblaje '" + plan.Nombre + "'.");
            var asm = (Civ.Assembly)tr.GetObject(idAsm, OpenMode.ForWrite);
            if (!plan.Estilo.IsNull)
            {
                try { asm.StyleId = plan.Estilo; }
                catch (Exception ex) { avisos.Add("No se pudo poner el estilo del ensamblaje (Assembly.StyleId): " + Raiz(ex).Message); }
            }
            var ids = new Dictionary<string, ObjectId>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < plan.Piezas.Count; i++)
            {
                var p = plan.Piezas[i];
                var pp = plan.DePaleta[i];
                string nombre = Ensamblaje.NombrePieza(plan.Nombre, p.Id);
                ObjectId idSub;
                string via = p.Pkt == null ? "SubassemblyCollection.ImportStockSubassembly" : "SubassemblyCollection.ImportSACSubassembly";
                // 1.25.0 (A3): cada paso con su nombre en el error (en obra, LinkVertical fallaba sin decir dónde)
                void Paso(string nombrePaso, Action accion)
                {
                    paso(nombrePaso, p);
                    try { accion(); }
                    catch (ArgumentException) { throw; }
                    catch (InvalidOperationException ex) when (ex.Message.Contains("Nada queda escrito")) { throw; }
                    catch (Exception ex) { throw new InvalidOperationException(EnsamblajeCopia.MensajeFalloPieza(p.Id, p.Pkt ?? p.Clase, nombrePaso, Raiz(ex).Message)); }
                }
                idSub = ObjectId.Null;
                Paso("importarla (" + via + ")", () => idSub = p.Pkt == null
                        ? civ.SubassemblyCollection.ImportStockSubassembly(nombre, p.Clase, plan.Punto)
                        : civ.SubassemblyCollection.ImportSACSubassembly(nombre, pp.Archivo, plan.Punto));
                if (idSub.IsNull) throw new InvalidOperationException("ImportStockSubassembly no devolvió la pieza '" + p.Id + "' (" + p.Clase + "). Nada queda escrito.");
                paso("abrirla para escribir (Transaction.GetObject) y leer si tiene lado (Subassembly.HasSide)", p);
                var sub = (Civ.Subassembly)tr.GetObject(idSub, OpenMode.ForWrite);
                ids[p.Id] = idSub;

                if (p.Lado != "ninguno")
                {
                    if (Seguro(() => sub.HasSide, true)) Paso("ponerle el lado (Subassembly.Side)", () => sub.Side = ValorEnum<Civ.SubassemblySideType>(p.Lado == "izquierda" ? "Left" : "Right"));
                    else avisos.Add("La pieza '" + p.Id + "' (" + p.Clase + ") no tiene lado (Subassembly.HasSide = false): se ignora 'lado'.");
                }

                Paso("escribir sus parámetros (Param*.Value)", () => AplicarParametros(sub, p, pp, p.CopiarDe == null ? null : PiezaOrigen(tr, p), avisos));

                if (p.EnganchaEn == Ensamblaje.Eje)
                {
                    Civ.AssemblyGroup grupo = null;
                    Paso("engancharla en el eje (Assembly.AddSubassembly)", () => grupo = asm.AddSubassembly(idSub));
                    if (p.Grupo != null)
                    {
                        if (grupo == null) avisos.Add("Assembly.AddSubassembly no devolvió el grupo de '" + p.Id + "': no se pudo llamar '" + p.Grupo + "'.");
                        else try { grupo.Name = p.Grupo; }
                            catch (Exception ex) { avisos.Add("No se pudo llamar '" + p.Grupo + "' al grupo de '" + p.Id + "' (AssemblyGroup.Name): " + Raiz(ex).Message); }
                    }
                }
                else
                {
                    paso("leer los puntos de enganche de '" + p.EnganchaEn + "' (Subassembly.Points)", p);
                    var madre = (Civ.Subassembly)tr.GetObject(ids[p.EnganchaEn], OpenMode.ForRead);
                    var puntos = PuntosDe(madre);
                    int indice;
                    try { indice = Ensamblaje.ElegirPuntoEnganche(puntos, p.Punto); }
                    catch (Exception ex) { throw new InvalidOperationException("Pieza '" + p.Id + "': " + ex.Message + " Nada queda escrito."); }
                    var punto = madre.Points.Cast<Civ.Point>().First(x => x.Index == indice);
                    Paso("engancharla en '" + p.EnganchaEn + "' (Assembly.AddSubassembly)", () => asm.AddSubassembly(idSub, punto));
                }
            }
            paso("ponerle el estilo de códigos (Assembly.CodeSetStyleId)", null);
            PonerEstiloCodigos(tr, asm, ids.Values, plan.EstiloCodigos, avisos);
            return idAsm;
        }

        /// <summary>
        /// Estilo de conjunto de códigos del ensamblaje y de cada pieza. Va DESPUÉS de insertar las piezas: en la validación
        /// del 28/11/2026, puesto solo en el ensamblaje vacío, quedó el 'Basic' del dibujo en el ensamblaje y en las piezas.
        /// </summary>
        private static void PonerEstiloCodigos(Transaction tr, Civ.Assembly asm, IEnumerable<ObjectId> piezas, ObjectId idEstilo, List<string> avisos)
        {
            if (idEstilo.IsNull) return;
            string nombre = NombreDeEstilo(tr, idEstilo);
            try { asm.CodeSetStyleId = idEstilo; }
            catch (Exception ex) { avisos.Add("No se pudo poner el estilo de códigos al ensamblaje (Assembly.CodeSetStyleId): " + Raiz(ex).Message + "."); }
            foreach (var id in piezas)
            {
                var sub = (Civ.Subassembly)tr.GetObject(id, OpenMode.ForWrite);
                try { sub.CodeSetStyleName = nombre; }
                catch (Exception ex) { avisos.Add("No se pudo poner el estilo de códigos '" + nombre + "' a '" + sub.Name + "' (Subassembly.CodeSetStyleName): " + Raiz(ex).Message + "."); }
            }
        }

        /// <summary>1.25.0 (A3): la pieza de origen de 'copiar_de' (ensamblaje y pieza del dibujo); error con las piezas si no existe.</summary>
        private static Civ.Subassembly PiezaOrigen(Transaction tr, PiezaPedida p)
        {
            var c = p.CopiarDe;
            var asm = (Civ.Assembly)tr.GetObject(BuscarEnsamblaje(tr, c.Ensamblaje), OpenMode.ForRead);
            // Validación de la 1.25.0 (F8): con dos piezas del mismo nombre se tomaba la primera y se ignoraba 'grupo'
            var piezas = new List<(string grupo, string nombre)>();
            var subs = new List<Civ.Subassembly>();
            foreach (Civ.AssemblyGroup g in asm.Groups)
                foreach (ObjectId id in g.GetSubassemblyIds())
                    if (tr.GetObject(id, OpenMode.ForRead) is Civ.Subassembly s)
                    {
                        piezas.Add((Seguro(() => g.Name, ""), s.Name));
                        subs.Add(s);
                    }
            return subs[c.Elegir(piezas, p.Id)];
        }

        /// <summary>
        /// 1.25.0 (A3): copia a 'sub' los parámetros de 'origen' que no se piden. En las listas de peralte (UseSuperelevation,
        /// UseSuperelevationSlope...) la opción se pasa al otro lado si el lado cambia (ArbaMcp.Nucleo.EnsamblajeCopia).
        /// Devuelve las claves copiadas.
        /// </summary>
        private static HashSet<string> CopiarParametros(List<ParamVivo> vivos, Civ.Subassembly origen, PiezaPedida p, List<string> avisos)
        {
            var copiadas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (origen == null) return copiadas;
            string ladoOrigen = Lado(Seguro<object>(() => origen.Side));
            string ladoDestino = p.Lado;
            int espejados = 0;
            foreach (var o in ParamsVivos(origen))
            {
                if (p.Parametros.Keys.Any(k => string.Equals(k, o.Clave, StringComparison.OrdinalIgnoreCase))) continue;
                if (!EnsamblajeCopia.SeCopia(o.Clave)) continue;   // validación final de la 1.25.0: el lado lo manda 'lado', no la pieza de origen
                var v = vivos.FirstOrDefault(x => string.Equals(x.Clave, o.Clave, StringComparison.OrdinalIgnoreCase) && x.Tipo == o.Tipo);
                if (v == null || o.Valor == null) continue;
                object valor = o.Valor;
                if (o.Opciones.Count > 0)
                {
                    string nombreOp = o.Opciones.FirstOrDefault(x => Equals((object)x.Valor, o.Valor))?.Nombre;
                    string destino = EnsamblajeCopia.EspejarOpcion(o.Clave, nombreOp, ladoOrigen, ladoDestino);
                    if (destino != nombreOp)
                    {
                        var op = v.Opciones.FirstOrDefault(x => string.Equals(x.Nombre, destino, StringComparison.OrdinalIgnoreCase));
                        if (op == null) { avisos.Add("Pieza '" + p.Id + "': no se encontró la opción '" + destino + "' de " + o.Clave + " para el otro lado; queda '" + nombreOp + "'."); }
                        else { valor = op.Valor; espejados++; }
                    }
                }
                Escribir(v, valor, p.Id);
                copiadas.Add(v.Clave);
            }
            avisos.Add("Pieza '" + p.Id + "': copiados " + copiadas.Count + " parámetros de '" + origen.Name + "' (" + ladoOrigen + ")" + (espejados > 0 ? "; " + espejados + " de peralte pasados al lado " + ladoDestino : "") + ".");
            return copiadas;
        }

        private static void AplicarParametros(Civ.Subassembly sub, PiezaPedida p, PiezaPaleta pp, Civ.Subassembly origen = null, List<string> avisos = null)
        {
            var vivos = ParamsVivos(sub);
            var disponibles = vivos.Select(v => (v.Clave, v.Nombre)).ToList();
            var pedidos = CopiarParametros(vivos, origen, p, avisos ?? new List<string>());
            foreach (var kv in p.Parametros)
            {
                string clave;
                try { clave = Ensamblaje.ResolverParametro(kv.Key, disponibles); }
                catch (ArgumentException ex) { throw new ArgumentException("Pieza '" + p.Id + "': " + ex.Message); }
                var v = vivos.First(x => x.Clave == clave);
                var opciones = v.Opciones.Count > 0 ? v.Opciones : pp.Parametros.FirstOrDefault(x => x.Clave == clave)?.Opciones;
                object valor;
                try { valor = Ensamblaje.ConvertirValor(kv.Value, v.Tipo, opciones); }
                catch (ArgumentException ex) { throw new ArgumentException("Pieza '" + p.Id + "', parámetro '" + clave + "': " + ex.Message); }
                Escribir(v, valor, p.Id);
                pedidos.Add(clave);
            }
            // Los que no se piden: el valor de la paleta (lo que Civil 3D pone al insertar desde la paleta)
            foreach (var par in pp.Parametros.Where(x => x.PorDefecto != null && !pedidos.Contains(x.Clave)))
            {
                var v = vivos.FirstOrDefault(x => string.Equals(x.Clave, par.Clave, StringComparison.OrdinalIgnoreCase));
                if (v == null || v.Tipo != par.Tipo || Ensamblaje.Iguales(par.PorDefecto, v.Valor)) continue;
                Escribir(v, par.PorDefecto, p.Id);
            }
        }

        private static void Escribir(ParamVivo v, object valor, string pieza)
        {
            // Si ya tiene ese valor no se escribe: hay parámetros que Civil 3D no deja escribir aunque sea el mismo valor
            // (SE_AOR_Behavior de LaneSuperelevationAOR: «Fail to set the value.», validación del 28/11/2026)
            if (Ensamblaje.Iguales(valor, v.Valor)) return;
            try { v.Escribir(valor); v.Valor = valor; }
            catch (Exception ex) { throw new InvalidOperationException("Pieza '" + pieza + "': Civil 3D no aceptó " + v.Clave + " = " + valor + " (" + Raiz(ex).Message + "). Nada queda escrito."); }
        }

        /// <summary>
        /// Detalle de lo construido, leído del dibujo: por pieza, clase, lado, pieza madre, parámetros pedidos y los que
        /// quedaron por defecto (con el valor de la paleta si lo hay), y 'no_coincide' con las diferencias.
        /// </summary>
        private static Dictionary<string, object> DetalleEnsamblaje(Transaction tr, ObjectId idAsm, PlanEnsamblaje plan)
        {
            var asm = (Civ.Assembly)tr.GetObject(idAsm, OpenMode.ForRead);
            var leidas = LeerPiezasEnsamblaje(tr, asm);
            var errores = new List<string>();
            var piezas = new List<object>();
            if (leidas.Count != plan.Piezas.Count) errores.Add("tiene " + leidas.Count + " piezas y se pidieron " + plan.Piezas.Count);
            for (int i = 0; i < plan.Piezas.Count; i++)
            {
                var p = plan.Piezas[i];
                var pp = plan.DePaleta[i];
                string nombre = Ensamblaje.NombrePieza(plan.Nombre, p.Id);
                var l = leidas.FirstOrDefault(x => string.Equals(x["nombre"] as string, nombre, StringComparison.OrdinalIgnoreCase));
                if (l == null) { errores.Add("falta la pieza '" + nombre + "'"); continue; }
                string clase = l["clase"] as string;
                if (p.Pkt == null && clase != null && !string.Equals(clase, p.Clase, StringComparison.OrdinalIgnoreCase) && !clase.EndsWith("." + pp.Nombre, StringComparison.OrdinalIgnoreCase))
                    errores.Add(nombre + ": clase " + clase + " (se pidió " + p.Clase + ")");
                if (p.Lado != "ninguno" && !string.Equals(l["lado"] as string, p.Lado, StringComparison.OrdinalIgnoreCase))
                    errores.Add(nombre + ": lado " + l["lado"] + " (se pidió " + p.Lado + ")");
                string madre = p.EnganchaEn == Ensamblaje.Eje ? Ensamblaje.Eje : Ensamblaje.NombrePieza(plan.Nombre, p.EnganchaEn);
                if (!string.Equals(l["engancha_en"] as string, madre, StringComparison.OrdinalIgnoreCase))
                    errores.Add(nombre + ": enganchada en " + (l["engancha_en"] ?? "(desconocido)") + " (se pidió " + madre + ")");

                var valores = (Dictionary<string, object>)l["parametros"];
                var pedidos = new Dictionary<string, object>();
                foreach (var kv in p.Parametros)
                {
                    // Clave real: la que coincide por clave o por nombre visible (se resolvió al escribir)
                    string clave = valores.Keys.FirstOrDefault(k => string.Equals(k, kv.Key, StringComparison.OrdinalIgnoreCase));
                    if (clave == null)
                    {
                        var sub = (Civ.Subassembly)tr.GetObject((ObjectId)CivilApplication.ActiveDocument.SubassemblyCollection.GetSubassemblyIdsByName(nombre)[0], OpenMode.ForRead);
                        clave = ParamsVivos(sub).FirstOrDefault(v => string.Equals(v.Nombre, kv.Key, StringComparison.OrdinalIgnoreCase))?.Clave;
                    }
                    if (clave == null || !valores.ContainsKey(clave)) { errores.Add(nombre + ": no se pudo releer el parámetro '" + kv.Key + "'"); continue; }
                    var par = pp.Parametros.FirstOrDefault(x => x.Clave == clave);
                    object esperadoValor = Seguro(() => Ensamblaje.ConvertirValor(kv.Value, par?.Tipo ?? TipoDe(valores[clave]), par?.Opciones));
                    if (!Ensamblaje.Iguales(esperadoValor, valores[clave])) errores.Add(nombre + ": " + clave + " = " + valores[clave] + " (se pidió " + esperadoValor + ")");
                    pedidos[clave] = valores[clave];
                }
                // Solo los parámetros de la paleta (los que tienen espacio en la clave son valores que calcula la pieza),
                // con las opciones de lista por su nombre
                var texto = (Dictionary<string, object>)l["parametros_texto"];
                var porDefecto = valores.Where(kv => !pedidos.ContainsKey(kv.Key) && pp.Parametros.Any(x => string.Equals(x.Clave, kv.Key, StringComparison.OrdinalIgnoreCase)))
                    .ToDictionary(kv => kv.Key, kv => texto.TryGetValue(kv.Key, out var t) ? t : kv.Value);
                piezas.Add(new Dictionary<string, object>
                {
                    ["id"] = p.Id,
                    ["nombre"] = nombre,
                    ["clase"] = clase ?? p.Clase,
                    ["lado"] = l["lado"],
                    ["grupo"] = l["grupo"],
                    ["engancha_en"] = l["engancha_en"],
                    ["punto_enganche"] = l["punto_enganche"],
                    // 1.24.0: los puntos de la pieza (índice, códigos, desplazamiento y cota respecto al ensamblaje), para
                    // revisar la sección sin dibujarla y elegir 'punto' en las piezas siguientes
                    ["puntos"] = PuntosRespectoAlEnsamblaje(tr, asm, nombre),
                    ["parametros_pedidos"] = pedidos,
                    ["por_defecto"] = porDefecto,
                    // 1.25.0 (A3): con copiar_de, 'por_defecto' trae los copiados de esa pieza
                    ["copiado_de"] = p.CopiarDe == null ? null : p.CopiarDe.Ensamblaje + " / " + p.CopiarDe.Pieza
                });
            }
            return new Dictionary<string, object>
            {
                ["nombre"] = plan.Nombre,
                ["tipo"] = Seguro(() => asm.Type.ToString()),
                ["estilo"] = Seguro(() => Api.Leer<string>(asm, null, "StyleName")),
                ["estilo_codigos"] = Seguro(() => Api.Leer<string>(asm, null, "CodeSetStyleName")),
                ["estilo_codigos_pedido"] = plan.EstiloCodigos.IsNull ? null : NombreDeEstilo(tr, plan.EstiloCodigos),
                ["grupos"] = Seguro(() => asm.Groups.Cast<Civ.AssemblyGroup>().Select(g => g.Name).ToList()),
                ["punto_insercion"] = new[] { N(plan.Punto.X), N(plan.Punto.Y) },
                ["numero_grupos"] = Seguro(() => asm.Groups.Cast<Civ.AssemblyGroup>().Count(), 0),
                ["piezas"] = piezas,
                ["no_coincide"] = errores,
                ["nota_por_defecto"] = "'por_defecto' son los parámetros que el usuario no dio, con el valor de la paleta de Civil 3D: muéstraselos y pregúntale si los cambia."
            };
        }

        private static List<object> PuntosRespectoAlEnsamblaje(Transaction tr, Civ.Assembly asm, string nombrePieza)
        {
            var ids = Seguro(() => CivilApplication.ActiveDocument.SubassemblyCollection.GetSubassemblyIdsByName(nombrePieza), null);
            if (ids == null || ids.Count == 0 || !(tr.GetObject(ids[0], OpenMode.ForRead) is Civ.Subassembly sub)) return new List<object>();
            return PuntosDe(sub).Select(p => (object)new Dictionary<string, object>
            {
                ["indice"] = p.Indice, ["codigos"] = p.Codigos, ["desplazamiento"] = N(p.Desplazamiento), ["cota"] = N(p.Cota)
            }).ToList();
        }

        private static string TipoDe(object v) => v is double ? "double" : v is int || v is long ? "long" : v is bool ? "bool" : "string";

        // ------------------------------------------------------------------ cambiar_parametros_subensamblaje
        private static void RegistrarCambiarParametros()
        {
            Registrar(new Herramienta
            {
                Nombre = HerramientaParametros,
                Descripcion = "Cambia parámetros de una o varias piezas (subensamblajes) de un ensamblaje que ya existe, también uno hecho a mano, en una sola entrada de Deshacer. Vía: Param*.Value (ParamDouble, ParamLong, ParamString, ParamBool). Parámetros por clave interna o nombre visible (los de listar_ensamblajes → parametros_detalle); las listas aceptan la opción por nombre o por valor. No cambia lado, enganche ni clase. Devuelve antes/después de cada parámetro y 'corredores_afectados' (los que usan el ensamblaje): quedan desactualizados; sigue el flujo de cambios en corredores (reconstruir_corredor y estado_corredor). No reconstruye por su cuenta. Con simular=true comprueba y devuelve lo previsto sin tocar nada.",
                Parametros =
                {
                    P("ensamblaje", "string", "Nombre del ensamblaje (ver listar_ensamblajes)", true),
                    P("cambios", "json", "Lista: [{\"subensamblaje\":\"Sección 1 - carril_d\",\"grupo\":\"(opcional)\",\"parametros\":{\"Width\":3.5}}, ...]", true),
                    P("simular", "boolean", "Con true devuelve los valores actuales y los previstos sin tocar el dibujo (ni copia)")
                },
                Ejecutar = a => Escritura.Ejecutar(HerramientaParametros, a, ctx => CambiarParametros(ctx, a))
            });
        }

        private static List<(string sub, string grupo, Dictionary<string, JsonElement> pars)> LeerCambios(JsonElement a)
        {
            var c = JsonArg(a, "cambios");
            if (c.ValueKind != JsonValueKind.Array || c.GetArrayLength() == 0)
                throw new ArgumentException("El parámetro 'cambios' debe ser una lista no vacía: [{\"subensamblaje\":..., \"parametros\":{...}}].");
            var l = new List<(string, string, Dictionary<string, JsonElement>)>();
            int i = 0;
            foreach (var e in c.EnumerateArray())
            {
                i++;
                if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty("subensamblaje", out var s) || s.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(s.GetString()))
                    throw new ArgumentException("El cambio " + i + " necesita 'subensamblaje' (el nombre de listar_ensamblajes).");
                if (!e.TryGetProperty("parametros", out var ps) || ps.ValueKind != JsonValueKind.Object || !ps.EnumerateObject().Any())
                    throw new ArgumentException("El cambio " + i + " ('" + s.GetString() + "') necesita 'parametros' con al menos un valor.");
                string g = e.TryGetProperty("grupo", out var gg) && gg.ValueKind == JsonValueKind.String ? gg.GetString() : null;
                l.Add((s.GetString().Trim(), g, ps.EnumerateObject().ToDictionary(x => x.Name, x => x.Value.Clone(), StringComparer.OrdinalIgnoreCase)));
            }
            return l;
        }

        private static object CambiarParametros(Escritura.Contexto ctx, JsonElement a)
        {
            string nombreAsm = Requerido(a, "ensamblaje").Trim();
            var cambios = LeerCambios(a);
            var doc = ctx.Doc;
            var antes = new Dictionary<string, object>();
            var esperado = new Dictionary<string, object>();
            List<Dictionary<string, object>> usos;
            ObjectId idAsm;
            string accion = "Cambiar parámetros del ensamblaje '" + nombreAsm + "'";

            using (ctx.Simular ? BloquearParaLeer(doc) : doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                idAsm = BuscarEnsamblaje(tr, nombreAsm);
                usos = UsosDeEnsamblaje(tr, idAsm);
                var plan = new List<(ObjectId id, ParamVivo v, object valor, string pieza)>();
                foreach (var (subNombre, grupo, pars) in cambios)
                {
                    var sub = BuscarSubensamblaje(tr, idAsm, grupo, subNombre);
                    if (sub == null)
                    {
                        var asm = (Civ.Assembly)tr.GetObject(idAsm, OpenMode.ForRead);
                        throw new ArgumentException("El ensamblaje '" + nombreAsm + "' no tiene el subensamblaje '" + subNombre + "'" + (grupo == null ? "" : " en el grupo '" + grupo + "'")
                            + ". Subensamblajes: " + string.Join(", ", LeerPiezasEnsamblaje(tr, asm).Select(x => x["nombre"] + " (" + x["grupo"] + ")")) + ". Usa listar_ensamblajes.");
                    }
                    var vivos = ParamsVivos(sub);
                    var disponibles = vivos.Select(v => (v.Clave, v.Nombre)).ToList();
                    foreach (var kv in pars)
                    {
                        string clave;
                        try { clave = Ensamblaje.ResolverParametro(kv.Key, disponibles); }
                        catch (ArgumentException ex) { throw new ArgumentException("Subensamblaje '" + sub.Name + "': " + ex.Message); }
                        var v = vivos.First(x => x.Clave == clave);
                        object valor;
                        try { valor = Ensamblaje.ConvertirValor(kv.Value, v.Tipo, v.Opciones); }
                        catch (ArgumentException ex) { throw new ArgumentException("Subensamblaje '" + sub.Name + "', parámetro '" + clave + "': " + ex.Message); }
                        string k = sub.Name + "." + clave;
                        antes[k] = ValorRespuesta(v.Valor);
                        esperado[k] = ValorRespuesta(valor);
                        plan.Add((sub.ObjectId, v, valor, sub.Name));
                    }
                }
                if (usos.Count > 0)
                    ctx.Avisos.Add("El ensamblaje lo usan " + usos.Count + " región(es) de corredor (" + string.Join(", ", usos.Select(u => u["corredor"] + " / " + u["region"])) + "): quedarán desactualizadas. Después: reconstruir_corredor y estado_corredor en cada corredor.");
                if (ctx.Simular)
                {
                    tr.Commit();
                    var sim = Escritura.Simulacion(ctx, antes, esperado, accion);
                    return ConExtras(sim, new Dictionary<string, object> { ["corredores_afectados"] = usos });
                }
                ctx.EsperarCopia();
                foreach (var (id, v, valor, pieza) in plan)
                {
                    var sub = (Civ.Subassembly)tr.GetObject(id, OpenMode.ForWrite);
                    var vivo = ParamsVivos(sub).First(x => x.Clave == v.Clave);
                    Escribir(vivo, valor, pieza);
                }
                tr.Commit();
            }

            var despues = new Dictionary<string, object>();
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var asm = (Civ.Assembly)tr.GetObject(idAsm, OpenMode.ForRead);
                foreach (var p in LeerPiezasEnsamblaje(tr, asm))
                    foreach (var kv in (Dictionary<string, object>)p["parametros"])
                    {
                        string k = p["nombre"] + "." + kv.Key;
                        if (esperado.ContainsKey(k)) despues[k] = kv.Value;
                    }
                tr.Commit();
            }
            var resp = Escritura.Resultado(ctx, antes, despues, esperado, accion);
            return ConExtras(resp, new Dictionary<string, object> { ["corredores_afectados"] = usos });
        }
    
        // ------------------------------------------------------------------ crear_estilo_codigos (1.24.0)
        /// <summary>
        /// Estilo de conjunto de códigos con un color por código (pedido del dueño, 28/11/2026: que los ensamblajes se vean
        /// con colores coherentes con lo que representan). Copia un estilo de códigos existente (StyleBase.CopyAsSibling) y,
        /// por cada código pedido, copia su estilo de forma o de enlace, le pone el color en planta, modelo y sección
        /// (GetDisplayStylePlan/Model/Section de cada componente) y lo asigna al código (CodeSetStyle.GetItemBy y
        /// CodeSetStyleItem.CodeStyleId, o CodeSetStyle.Add si el código no estaba).
        /// </summary>
        private static void RegistrarEstiloCodigos()
        {
            Registrar(new Herramienta
            {
                Nombre = "crear_estilo_codigos",
                Descripcion = "Crea un estilo de conjunto de códigos con un color por código, copiando uno existente ('base', por defecto 'All Codes'): por cada código de 'formas' copia su estilo de forma y le pone el color (borde y relleno) y por cada código de 'enlaces' copia su estilo de enlace con ese color. Úsalo después en crear_ensamblaje con 'estilo_codigos'. Colores en '#RRGGBB' o índice de color de AutoCAD (1 a 255). Si el estilo ya existe, error (pasa otro 'nombre'). Con simular=true dice qué códigos cambiarían sin tocar nada.",
                Parametros =
                {
                    P("nombre", "string", "Nombre del estilo de códigos nuevo", true),
                    P("base", "string", "Estilo de códigos que se copia (por defecto 'All Codes')"),
                    P("formas", "json", "Código de forma → color, por ejemplo {\"Pave1\":\"#2b2b2b\",\"Base\":\"#c8a464\",\"SubBase\":\"#8c6a46\"}"),
                    P("enlaces", "json", "Código de enlace → color, por ejemplo {\"Top\":\"#000000\"}"),
                    P("simular", "boolean", "Con true informa sin escribir")
                },
                Ejecutar = a => Escritura.Ejecutar("crear_estilo_codigos", a, ctx => CrearEstiloCodigos(ctx, a))
            });

            Registrar(new Herramienta
            {
                Nombre = "cambiar_colores_estilo_codigos",
                Descripcion = "Cambia el color de códigos de un estilo de códigos que ya existe (por ejemplo el de crear_estilo_codigos). Si el código ya tiene su estilo propio '<estilo> - <código>', lo vuelve a pintar; si no, copia el que tenga y se lo asigna con el color. El cambio se ve en todos los ensamblajes y corredores que usan ese estilo. Colores en '#RRGGBB' o índice de AutoCAD (1 a 255). Con simular=true dice qué códigos cambiarían.",
                Parametros =
                {
                    P("estilo_codigos", "string", "Nombre del estilo de códigos que se modifica", true),
                    P("formas", "json", "Código de forma → color, por ejemplo {\"Base\":\"#d2aa5a\"}"),
                    P("enlaces", "json", "Código de enlace → color"),
                    P("simular", "boolean", "Con true informa sin escribir")
                },
                Ejecutar = a => Escritura.Ejecutar("cambiar_colores_estilo_codigos", a, ctx => CrearEstiloCodigos(ctx, a, modificar: true))
            });

            Registrar(new Herramienta
            {
                Nombre = "asignar_estilo_ensamblaje",
                Descripcion = "Pone un estilo de códigos (colores de las piezas) a un ensamblaje que ya existe y a todas sus piezas (Assembly.CodeSetStyleId y Subassembly.CodeSetStyleName). Relee y comprueba el estilo. No cambia la geometría ni los corredores (el corredor tiene su propio estilo de códigos). Con simular=true dice el estilo actual y el previsto.",
                Parametros =
                {
                    P("ensamblaje", "string", "Nombre del ensamblaje (ver listar_ensamblajes)", true),
                    P("estilo_codigos", "string", "Nombre del estilo de códigos", true),
                    P("simular", "boolean", "Con true informa sin escribir")
                },
                Ejecutar = a => Escritura.Ejecutar("asignar_estilo_ensamblaje", a, ctx => AsignarEstiloEnsamblaje(ctx, a))
            });
        }

        private static object AsignarEstiloEnsamblaje(Escritura.Contexto ctx, JsonElement a)
        {
            string nombreAsm = Requerido(a, "ensamblaje").Trim(), nombreEst = Requerido(a, "estilo_codigos").Trim();
            string accion = "Poner el estilo de códigos '" + nombreEst + "' al ensamblaje '" + nombreAsm + "' y a sus piezas";
            var doc = ctx.Doc;
            Dictionary<string, object> antes;
            List<ObjectId> Piezas(Civ.Assembly asm) => asm.Groups.Cast<Civ.AssemblyGroup>().SelectMany(g => g.GetSubassemblyIds().Cast<ObjectId>()).Where(x => !x.IsNull).ToList();
            using (ctx.Simular ? BloquearParaLeer(doc) : doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var idAsm = BuscarEnsamblaje(tr, nombreAsm);
                var idEst = EstiloPorNombre(tr, "CodeSetStyles", nombreEst, "estilo_codigos");
                var asm = (Civ.Assembly)tr.GetObject(idAsm, ctx.Simular ? OpenMode.ForRead : OpenMode.ForWrite);
                antes = new Dictionary<string, object> { ["ensamblaje"] = asm.Name, ["estilo_codigos"] = Seguro(() => Api.Leer<string>(asm, null, "CodeSetStyleName")) };
                if (ctx.Simular)
                {
                    tr.Commit();
                    return Escritura.Simulacion(ctx, antes, new Dictionary<string, object> { ["estilo_codigos"] = nombreEst }, accion);
                }
                ctx.EsperarCopia();
                PonerEstiloCodigos(tr, asm, Piezas(asm), idEst, ctx.Avisos);
                tr.Commit();
            }
            Dictionary<string, object> despues;
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var asm = (Civ.Assembly)tr.GetObject(BuscarEnsamblaje(tr, nombreAsm), OpenMode.ForRead);
                var subs = Piezas(asm).Select(x => tr.GetObject(x, OpenMode.ForRead)).OfType<Civ.Subassembly>().ToList();
                despues = new Dictionary<string, object>
                {
                    ["ensamblaje"] = asm.Name,
                    ["estilo_codigos"] = Seguro(() => Api.Leer<string>(asm, null, "CodeSetStyleName")),
                    ["piezas_con_otro_estilo"] = subs.Count(s => !string.Equals(Seguro(() => Api.Leer<string>(s, null, "CodeSetStyleName")), nombreEst, StringComparison.OrdinalIgnoreCase))
                };
                tr.Commit();
            }
            antes["piezas_con_otro_estilo"] = null;
            return Escritura.Resultado(ctx, antes, despues, new Dictionary<string, object> { ["estilo_codigos"] = nombreEst, ["piezas_con_otro_estilo"] = 0 }, accion);
        }

        private static Autodesk.AutoCAD.Colors.Color ColorDe(JsonElement v, string codigo)
        {
            string s = v.ValueKind == JsonValueKind.String ? v.GetString().Trim() : v.GetRawText();
            if (s.StartsWith("#") && s.Length == 7 && int.TryParse(s.Substring(1), System.Globalization.NumberStyles.HexNumber, null, out int rgb))
                return Autodesk.AutoCAD.Colors.Color.FromRgb((byte)(rgb >> 16), (byte)((rgb >> 8) & 255), (byte)(rgb & 255));
            if (short.TryParse(s, out short aci) && aci >= 1 && aci <= 255)
                return Autodesk.AutoCAD.Colors.Color.FromColorIndex(Autodesk.AutoCAD.Colors.ColorMethod.ByAci, aci);
            throw new ArgumentException("El color del código '" + codigo + "' debe ser '#RRGGBB' o un índice de 1 a 255 (recibido: '" + s + "').");
        }

        private static Dictionary<string, Autodesk.AutoCAD.Colors.Color> Colores(JsonElement a, string n)
        {
            var r = new Dictionary<string, Autodesk.AutoCAD.Colors.Color>(StringComparer.Ordinal);
            var j = JsonArg(a, n);
            if (j.ValueKind == JsonValueKind.Undefined || j.ValueKind == JsonValueKind.Null) return r;
            if (j.ValueKind != JsonValueKind.Object) throw new ArgumentException("'" + n + "' debe ser un objeto código → color.");
            foreach (var kv in j.EnumerateObject()) r[kv.Name] = ColorDe(kv.Value, kv.Name);
            return r;
        }

        /// <summary>Pone el color en todos los componentes de planta, modelo y sección de un estilo de forma o de enlace.</summary>
        private static int PintarEstilo(DBObject estilo, Autodesk.AutoCAD.Colors.Color color)
        {
            int n = 0;
            void Pintar(object ds) { if (ds is Civ.Styles.DisplayStyle d) { d.Color = color; d.Visible = true; n++; } }
            if (estilo is Civ.Styles.ShapeStyle sh)
            {
                foreach (Civ.Styles.ShapeDisplayStyleType t in Enum.GetValues(typeof(Civ.Styles.ShapeDisplayStyleType)))
                {
                    try { Pintar(sh.GetDisplayStylePlan(t)); } catch { }
                    try { Pintar(sh.GetDisplayStyleModel(t)); } catch { }
                    try { Pintar(sh.GetDisplayStyleSection(t)); } catch { }
                }
            }
            else if (estilo is Civ.Styles.LinkStyle ln)
            {
                try { Pintar(ln.GetDisplayStylePlan()); } catch { }
                try { Pintar(ln.GetDisplayStyleModel()); } catch { }
                try { Pintar(ln.GetDisplayStyleSection()); } catch { }
            }
            return n;
        }

        /// <summary>
        /// crear_estilo_codigos (modificar=false: copia 'base' con otro nombre) y cambiar_colores_estilo_codigos
        /// (modificar=true: el estilo ya existe). Si un código ya tiene su estilo propio '&lt;estilo&gt; - &lt;código&gt;', se vuelve
        /// a pintar; si no, se copia el que tenga y se le asigna.
        /// </summary>
        private static object CrearEstiloCodigos(Escritura.Contexto ctx, JsonElement a, bool modificar = false)
        {
            string nombre = Requerido(a, modificar ? "estilo_codigos" : "nombre").Trim();
            string nombreBase = string.IsNullOrWhiteSpace(Str(a, "base")) ? "All Codes" : Str(a, "base").Trim();
            var formas = Colores(a, "formas");
            var enlaces = Colores(a, "enlaces");
            if (formas.Count + enlaces.Count == 0) throw new ArgumentException("Pasa al menos un código en 'formas' o 'enlaces'.");
            var doc = ctx.Doc;
            var antes = new Dictionary<string, object> { ["nombre"] = nombre, ["existe"] = modificar };
            var esperado = new Dictionary<string, object> { ["existe"] = true, ["codigos_con_color"] = formas.Count + enlaces.Count };
            if (modificar) esperado.Remove("existe");
            string accion = modificar
                ? "Cambiar el color de " + (formas.Count + enlaces.Count) + " código(s) del estilo de códigos '" + nombre + "'"
                : "Crear el estilo de códigos '" + nombre + "' copiando '" + nombreBase + "', con color en " + (formas.Count + enlaces.Count) + " código(s)";
            var detalle = new List<object>();
            // El estilo de códigos muestra los elementos de un tipo a la vez (SubentityStyleType: puntos, enlaces o
            // formas); CodeSetStyleItemType solo distingue Normal/Default/NoCode (validado el 28/11/2026)
            object TipoSub(string parte)
            {
                var t = typeof(Civ.Styles.CodeSetStyle).GetProperty("SubentityStyleType").PropertyType;
                var n = Enum.GetNames(t).FirstOrDefault(x => x.IndexOf(parte, StringComparison.OrdinalIgnoreCase) >= 0)
                    ?? throw new InvalidOperationException("SubassemblySubentityStyleType no tiene un valor con '" + parte + "'. Valores: " + string.Join(", ", Enum.GetNames(t)));
                return Enum.Parse(t, n);
            }
            var tipoForma = TipoSub("Shape");
            var tipoEnlace = TipoSub("Link");
            Civ.Styles.CodeSetStyleItem Item(Civ.Styles.CodeSetStyle cs, object tipo, string codigo)
            {
                Api.Asignar(cs, tipo, "SubentityStyleType");
                foreach (var it in Api.Lista(cs).OfType<Civ.Styles.CodeSetStyleItem>())
                    if (string.Equals(it.Code, codigo, StringComparison.Ordinal)) return it;
                return null;
            }
            using (ctx.Simular ? BloquearParaLeer(doc) : doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                ObjectId idExistente = ObjectId.Null;
                try { idExistente = EstiloPorNombre(tr, "CodeSetStyles", nombre, "estilo_codigos"); } catch (ArgumentException) { if (modificar) throw; }
                if (!modificar && !idExistente.IsNull) throw new ArgumentException("Ya existe el estilo de códigos '" + nombre + "'. Usa otro 'nombre' o cambia sus colores con cambiar_colores_estilo_codigos.");
                var idBase = modificar ? idExistente : EstiloPorNombre(tr, "CodeSetStyles", nombreBase, "base");
                if (ctx.Simular)
                {
                    tr.Commit();
                    var sim = Escritura.Simulacion(ctx, antes, esperado, accion);
                    return ConExtras(sim, new Dictionary<string, object> { ["formas"] = formas.Keys.ToList(), ["enlaces"] = enlaces.Keys.ToList() });
                }
                ctx.EsperarCopia();
                var baseSet = (Civ.Styles.StyleBase)tr.GetObject(idBase, OpenMode.ForWrite);
                ObjectId idNuevo = modificar ? idBase : baseSet.CopyAsSibling(nombre);
                var nuevo = (Civ.Styles.CodeSetStyle)tr.GetObject(idNuevo, OpenMode.ForWrite);
                var raiz = CivilApplication.ActiveDocument.Styles;
                void Aplicar(Dictionary<string, Autodesk.AutoCAD.Colors.Color> cods, object tipo, List<ObjectId> coleccion)
                {
                    foreach (var kv in cods)
                    {
                        Civ.Styles.CodeSetStyleItem item = Item(nuevo, tipo, kv.Key);
                        ObjectId idEstiloBase = item != null && !item.CodeStyleId.IsNull ? item.CodeStyleId : coleccion.FirstOrDefault();
                        if (idEstiloBase.IsNull) throw new InvalidOperationException("El dibujo no tiene ningún estilo de " + tipo + " que copiar para el código '" + kv.Key + "'.");
                        string nombreEstilo = nombre + " - " + kv.Key;
                        bool propio = string.Equals(NombreDeEstilo(tr, idEstiloBase), nombreEstilo, StringComparison.Ordinal);
                        ObjectId idEstilo = idEstiloBase;
                        if (!propio)
                        {
                            // Si ya hay un estilo con ese nombre (de una vez anterior), se reutiliza en vez de copiar
                            idEstilo = coleccion.FirstOrDefault(x => string.Equals(NombreDeEstilo(tr, x), nombreEstilo, StringComparison.Ordinal));
                            if (idEstilo.IsNull) idEstilo = ((Civ.Styles.StyleBase)tr.GetObject(idEstiloBase, OpenMode.ForWrite)).CopyAsSibling(nombreEstilo);
                        }
                        var est = tr.GetObject(idEstilo, OpenMode.ForWrite);
                        int pintados = PintarEstilo(est, kv.Value);
                        if (item != null) { if (item.CodeStyleId != idEstilo) item.CodeStyleId = idEstilo; } else nuevo.Add(kv.Key, idEstilo);
                        detalle.Add(new Dictionary<string, object> { ["codigo"] = kv.Key, ["tipo"] = tipo.ToString(), ["estilo"] = nombreEstilo, ["copiado_de"] = propio ? null : NombreDeEstilo(tr, idEstiloBase), ["vuelto_a_pintar"] = propio, ["componentes_pintados"] = pintados, ["estaba_en_el_estilo"] = item != null });
                    }
                }
                Aplicar(formas, tipoForma, Api.Lista(raiz.ShapeStyles).OfType<ObjectId>().ToList());
                Aplicar(enlaces, tipoEnlace, Api.Lista(raiz.LinkStyles).OfType<ObjectId>().ToList());
                tr.Commit();
            }
            int leidos = 0;
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var id = EstiloPorNombre(tr, "CodeSetStyles", nombre, "nombre");
                var cs = (Civ.Styles.CodeSetStyle)tr.GetObject(id, OpenMode.ForWrite);   // cambiar SubentityStyleType para leer cada tipo
                foreach (var (cods, tipo) in new[] { (formas.Keys, tipoForma), (enlaces.Keys, tipoEnlace) })
                    foreach (var c in cods)
                    {
                        try { var it = Item(cs, tipo, c); if (it != null && NombreDeEstilo(tr, it.CodeStyleId) == nombre + " - " + c) leidos++; } catch { }
                    }
                tr.Commit();
            }
            var despues = new Dictionary<string, object> { ["nombre"] = nombre, ["existe"] = true, ["codigos_con_color"] = leidos };
            if (modificar) { despues.Remove("existe"); antes["codigos_con_color"] = null; }
            return Escritura.Resultado(ctx, antes, despues, esperado, accion, new { codigos = detalle });
        }
    }
}
