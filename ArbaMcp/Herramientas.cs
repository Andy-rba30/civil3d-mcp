using System.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using ArbaMcp.Nucleo;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.ApplicationServices;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using CivAlignment = Autodesk.Civil.DatabaseServices.Alignment;
using CivProfile = Autodesk.Civil.DatabaseServices.Profile;
using CivSurface = Autodesk.Civil.DatabaseServices.Surface;
using Civ = Autodesk.Civil.DatabaseServices;

namespace ArbaMcp
{
    /// <summary>Parámetro de una herramienta (string | number | boolean | json). Se mantiene como alias de ArbaMcp.Nucleo.Parametro para los plugins que ya lo usaban.</summary>
    public class Parametro : Nucleo.Parametro { }

    /// <summary>Herramienta expuesta por MCP: la descripción (nombre, texto, parámetros) es la del núcleo; aquí se añade cómo se ejecuta.</summary>
    public class Herramienta : DescripcionHerramienta
    {
        public Func<JsonElement, object> Ejecutar;
        public Func<JsonElement, Task<object>> EjecutarAsync;
        /// <summary>
        /// Dónde corre 'Ejecutar' (siempre en el hilo principal). Por defecto, en el contexto de comando del dibujo
        /// activo esperando a que Civil 3D esté libre; ver ContextoEjecucion en HiloPrincipal.cs.
        /// </summary>
        public ContextoEjecucion Contexto = ContextoEjecucion.Documento;
        /// <summary>
        /// Desde 1.23.0 (crear_ensamblaje): su simulación (simular=true) también corre en contexto Documento, porque
        /// necesita crear objetos en una transacción que se aborta (importar piezas para conocer sus parámetros). Deja
        /// su propia entrada en Deshacer y hace copia, como ejecutar_codigo. Las demás herramientas simulan en contexto
        /// Aplicación con bloqueo de lectura.
        /// </summary>
        public bool SimularEnDocumento;
        /// <summary>
        /// Desde 1.25.0: en una herramienta con acciones, true para las llamadas que solo leen (regiones: verificar). El
        /// servidor las lleva al contexto de aplicación, como una lectura: sin entrada en Deshacer ni comprobación previa.
        /// </summary>
        public Func<JsonElement, bool> EsLectura;
    }

    /// <summary>
    /// Registro de herramientas expuestas por MCP. Otros plugins de la pestaña ARBA pueden llamar a
    /// Herramientas.Registrar(...) desde su Initialize para añadir las suyas.
    /// </summary>
    public static partial class Herramientas
    {
        private static readonly List<Herramienta> Lista = new List<Herramienta>();

        /// <summary>
        /// Registra (o sustituye por nombre) una herramienta. Valida el nombre y los tipos de sus parámetros y le añade
        /// el parámetro general 'pedido' (desde 1.6.0) si no lo declara: así lo aceptan todas sin repetirlo en cada una.
        /// </summary>
        public static void Registrar(Herramienta h)
        {
            Catalogo.AsegurarPedido(h);
            Catalogo.Validar(h);
            lock (Lista)
            {
                Lista.RemoveAll(x => x.Nombre == h.Nombre);
                Lista.Add(h);
            }
        }

        // ------------------------------------------------------------------ punto común de ejecución (desde 1.6.0)
        /// <summary>
        /// Ejecuta una herramienta síncrona en el hilo principal (lo llama el servidor dentro del trabajo encolado) y deja
        /// su línea en mcp_log.jsonl: id (el servidor lo devuelve como 'id_log'), hora, herramienta, pedido, args, ok, ms,
        /// error y versión. Vale para lecturas y escrituras; 'pedido' solo se guarda, no cambia nada. El registro nunca
        /// rompe la herramienta: si el archivo no se puede escribir, queda anotado en el historial.
        /// </summary>
        internal static object EjecutarRegistrando(Herramienta h, JsonElement args, string idLog)
        {
            var reloj = System.Diagnostics.Stopwatch.StartNew();
            string error = null;
            try { return h.Ejecutar(args); }
            catch (Exception ex) { error = Raiz(ex).Message; throw; }
            finally { Escritura.RegistrarLog(DocActivoONulo(), idLog, h.Nombre, args, error == null, reloj.ElapsedMilliseconds, error); }
        }

        /// <summary>
        /// Comprobación previa de una escritura real (desde 1.10.1; ArbaMcp.Nucleo.ComprobacionPrevia): null si la llamada
        /// no la lleva; si la lleva, una función que el hilo principal corre en contexto de aplicación justo antes de
        /// entregar la escritura al contexto de comando. La función ejecuta la misma herramienta con simular=true (bloqueo
        /// de lectura, sin copia ni entrada de Deshacer) y descarta su resultado: si pasa, no escribe nada en el historial
        /// ni en mcp_log.jsonl (la línea de la llamada la escribe EjecutarRegistrando al hacer la escritura). Si falla,
        /// anota en el historial que el contexto de comando no se abrió, escribe la única línea de mcp_log.jsonl de esta
        /// llamada (mismo id_log, args originales, ok=false) y relanza: el servidor responde ese error como siempre.
        /// Se construye en el hilo del servidor sin tocar AutoCAD.
        /// </summary>
        internal static Func<object> CrearComprobacionPrevia(Herramienta h, JsonElement args, string idLog, ContextoEjecucion contexto)
        {
            if (!Nucleo.ComprobacionPrevia.Aplica(h, contexto, h.EjecutarAsync != null, args)) return null;
            JsonElement simulada = Argumentos.ConSimular(args);
            return () =>
            {
                var reloj = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    h.Ejecutar(simulada);
                    return null;
                }
                catch (Exception ex)
                {
                    string error = Raiz(ex).Message;
                    Historial.Registrar("MCP ✗ " + h.Nombre + " no se ejecutó: falló la comprobación previa (simulación); sin contexto de comando, sin copia y sin entrada en Deshacer: " + error);
                    Escritura.RegistrarLog(DocActivoONulo(), idLog, h.Nombre, args, false, reloj.ElapsedMilliseconds, error);
                    throw;
                }
            };
        }

        /// <summary>
        /// Igual que EjecutarRegistrando para las herramientas asíncronas (ejecutar_comando): la línea del log se escribe
        /// al terminar, por la cola Inmediato del hilo principal, porque leer la ruta del dibujo toca la API de AutoCAD.
        /// </summary>
        internal static async Task<object> EjecutarAsyncRegistrando(Herramienta h, JsonElement args, string idLog)
        {
            var reloj = System.Diagnostics.Stopwatch.StartNew();
            string error = null;
            try { return await h.EjecutarAsync(args); }
            catch (Exception ex) { error = Raiz(ex).Message; throw; }
            finally
            {
                long ms = reloj.ElapsedMilliseconds;
                try { await HiloPrincipal.EjecutarInmediato(() => Escritura.RegistrarLog(DocActivoONulo(), idLog, h.Nombre, args, error == null, ms, error)); }
                catch (Exception ex) { Historial.Registrar("No se pudo registrar " + h.Nombre + " en mcp_log.jsonl: " + ex.Message); }
            }
        }

        private static Exception Raiz(Exception ex)
        {
            while (ex.InnerException != null) ex = ex.InnerException;
            return ex;
        }

        /// <summary>Dibujo activo o null (sin dibujo, el log va a %LOCALAPPDATA%\ArbaMcp). Solo desde el hilo principal.</summary>
        private static Document DocActivoONulo()
        {
            try { return AcApp.DocumentManager.MdiActiveDocument; } catch { return null; }
        }

        public static Herramienta Buscar(string nombre)
        {
            lock (Lista) return Lista.FirstOrDefault(h => string.Equals(h.Nombre, nombre, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Copia de las descripciones registradas, en orden, para GET /tools.</summary>
        public static List<DescripcionHerramienta> Descripciones()
        {
            lock (Lista) return Lista.Cast<DescripcionHerramienta>().ToList();
        }

        public static object Describir() => Catalogo.Describir(Descripciones());

        private static Parametro P(string nombre, string tipo, string desc, bool req = false)
            => new Parametro { name = nombre, type = tipo, description = desc, required = req };

        // ------------------------------------------------------------------ lectura de argumentos (ArbaMcp.Nucleo.Argumentos)
        private static bool Tiene(JsonElement a, string n) => Argumentos.Tiene(a, n);
        private static string Str(JsonElement a, string n, string def = null) => Argumentos.Str(a, n, def);
        private static double Num(JsonElement a, string n, double def) => Argumentos.Num(a, n, def);
        private static bool Bool(JsonElement a, string n, bool def) => Argumentos.Bool(a, n, def);
        private static string Requerido(JsonElement a, string n) => Argumentos.Requerido(a, n);
        private static List<string> ListaTextos(JsonElement a, string n) => Argumentos.Lista(a, n);
        private static JsonElement JsonArg(JsonElement a, string n) => Argumentos.Json(a, n);
        private static double? N(double v) => Argumentos.Redondear(v);

        // ------------------------------------------------------------------ acceso al dibujo
        /// <summary>
        /// Bloqueo de solo lectura del dibujo (DocumentLockMode.Read) para las lecturas y las simulaciones, que corren en
        /// contexto de aplicación. Un bloqueo de escritura fuera de un comando hace que AutoCAD anote un "Grupo de
        /// comandos" en el menú Deshacer aunque no se cambie nada (validado el 28/09/2026); el de lectura no.
        /// </summary>
        private static DocumentLock BloquearParaLeer(Document doc) => doc.LockDocument(DocumentLockMode.Read, null, null, false);

        /// <summary>
        /// Añade claves de primer nivel a una respuesta ya construida (objeto anónimo o diccionario) sin tocar el núcleo:
        /// la serializa y la vuelve a leer como diccionario de JsonElement. Lo usan las escrituras de objetivos ('restaurar')
        /// y deshacer_objetivos ('deshacer').
        /// </summary>
        private static Dictionary<string, object> ConExtras(object respuesta, IDictionary<string, object> extras)
        {
            var d = new Dictionary<string, object>();
            using (var doc = JsonDocument.Parse(Nucleo.Json.Serializar(respuesta)))
                foreach (var p in doc.RootElement.EnumerateObject()) d[p.Name] = p.Value.Clone();
            foreach (var kv in extras) d[kv.Key] = kv.Value;
            return d;
        }

        private static Document DocActivo()
        {
            var doc = AcApp.DocumentManager.MdiActiveDocument;
            if (doc == null) throw new InvalidOperationException("No hay ningún dibujo abierto en Civil 3D.");
            return doc;
        }

        private static ObjectId BuscarAlineamiento(Transaction tr, string nombre)
        {
            foreach (ObjectId id in CivilApplication.ActiveDocument.GetAlignmentIds())
                if (tr.GetObject(id, OpenMode.ForRead) is CivAlignment al && string.Equals(al.Name, nombre, StringComparison.OrdinalIgnoreCase))
                    return id;
            throw new ArgumentException("No existe el alineamiento '" + nombre + "'. Usa listar_alineamientos.");
        }

        private static ObjectId BuscarPerfil(Transaction tr, ObjectId idAl, string nombre)
        {
            var al = (CivAlignment)tr.GetObject(idAl, OpenMode.ForRead);
            foreach (ObjectId id in al.GetProfileIds())
                if (tr.GetObject(id, OpenMode.ForRead) is CivProfile pr && string.Equals(pr.Name, nombre, StringComparison.OrdinalIgnoreCase))
                    return id;
            throw new ArgumentException("El alineamiento '" + al.Name + "' no tiene un perfil llamado '" + nombre + "'. Usa listar_perfiles.");
        }

        private static ObjectId BuscarSuperficie(Transaction tr, string nombre)
        {
            foreach (ObjectId id in CivilApplication.ActiveDocument.GetSurfaceIds())
                if (tr.GetObject(id, OpenMode.ForRead) is CivSurface su && string.Equals(su.Name, nombre, StringComparison.OrdinalIgnoreCase))
                    return id;
            throw new ArgumentException("No existe la superficie '" + nombre + "'. Usa listar_superficies.");
        }

        // ------------------------------------------------------------------ registro inicial
        static Herramientas()
        {
            Registrar(new Herramienta
            {
                Nombre = "ping",
                Contexto = ContextoEjecucion.Inmediato,
                Descripcion = "Comprueba que el plugin responde. Devuelve versión, commit y fecha de la compilación instalada, dibujo activo y hora. Responde aunque Civil 3D esté ocupado.",
                Ejecutar = a =>
                {
                    var doc = AcApp.DocumentManager.MdiActiveDocument;
                    string nombre = null;
                    try { nombre = doc?.Database?.Filename; } catch { }
                    return new
                    {
                        plugin = "ArbaMcp",
                        version = Servidor.Version,   // tres números ("1.10.1"), como GET /ping (hasta 1.10.0 daba "1.10.0.0")
                        commit = Servidor.Commit,                 // auditoría de la 1.25.0 (H3): qué compilación está instalada
                        compilado = Servidor.FechaCompilacion,
                        puerto = Servidor.Puerto,
                        dibujo = nombre,
                        hay_dibujo = doc != null,
                        hora = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
                    };
                }
            });

            Registrar(new Herramienta
            {
                Nombre = "listar_alineamientos",
                Contexto = ContextoEjecucion.Aplicacion,   // lectura: sin entrada en el menú Deshacer (ver CONTRATO, Contextos)
                Descripcion = "Lista los alineamientos del dibujo activo con sus progresivas inicial y final y sus perfiles. Desde 1.25.0, con vistas_perfil=true, también sus vistas de perfil (nombre y extensión en planta), lo que antes se hacía con LISP.",
                Parametros = { P("vistas_perfil", "boolean", "Con true, cada eje trae 'vistas_perfil': [{nombre, extension: [minx, miny, maxx, maxy]}] (por defecto false)") },
                Ejecutar = a =>
                {
                    bool conVistas = Bool(a, "vistas_perfil", false);
                    var doc = DocActivo();
                    var lista = new List<object>();
                    using (BloquearParaLeer(doc))
                    using (var tr = doc.Database.TransactionManager.StartTransaction())
                    {
                        foreach (ObjectId id in CivilApplication.ActiveDocument.GetAlignmentIds())
                        {
                            if (!(tr.GetObject(id, OpenMode.ForRead) is CivAlignment al)) continue;
                            var perfiles = new List<string>();
                            foreach (ObjectId pid in al.GetProfileIds())
                                if (tr.GetObject(pid, OpenMode.ForRead) is CivProfile pr) perfiles.Add(pr.Name);
                            List<object> vistas = null;
                            if (conVistas)
                            {
                                vistas = new List<object>();
                                try
                                {
                                    foreach (ObjectId vid in al.GetProfileViewIds())
                                    {
                                        if (!(tr.GetObject(vid, OpenMode.ForRead) is Civ.ProfileView v)) continue;
                                        double?[] ext = null;
                                        try { var e = v.GeometricExtents; ext = new[] { N(e.MinPoint.X), N(e.MinPoint.Y), N(e.MaxPoint.X), N(e.MaxPoint.Y) }; } catch { }
                                        vistas.Add(new { nombre = v.Name, extension = ext });
                                    }
                                }
                                catch (Exception ex) { vistas.Add(new { nombre = (string)null, extension = (double?[])null, error = ex.Message }); }
                            }
                            lista.Add(new
                            {
                                nombre = al.Name,
                                inicio = N(al.StartingStation),
                                fin = N(al.EndingStation),
                                longitud = N(al.Length),
                                perfiles,
                                vistas_perfil = vistas
                            });
                        }
                        tr.Commit();
                    }
                    return lista;
                }
            });

            Registrar(new Herramienta
            {
                Nombre = "listar_perfiles",
                Contexto = ContextoEjecucion.Aplicacion,   // lectura: sin entrada en el menú Deshacer (ver CONTRATO, Contextos)
                Descripcion = "Lista los perfiles de un alineamiento: nombre, tipo (EG terreno, FG rasante), progresivas y número de PVI.",
                Parametros = { P("alineamiento", "string", "Nombre del alineamiento", true) },
                Ejecutar = a =>
                {
                    var doc = DocActivo();
                    string nombreAl = Requerido(a, "alineamiento");
                    var lista = new List<object>();
                    using (BloquearParaLeer(doc))
                    using (var tr = doc.Database.TransactionManager.StartTransaction())
                    {
                        var idAl = BuscarAlineamiento(tr, nombreAl);
                        var al = (CivAlignment)tr.GetObject(idAl, OpenMode.ForRead);
                        foreach (ObjectId pid in al.GetProfileIds())
                        {
                            if (!(tr.GetObject(pid, OpenMode.ForRead) is CivProfile pr)) continue;
                            int nPvi = 0;
                            try { nPvi = pr.PVIs.Count; } catch { }
                            lista.Add(new
                            {
                                nombre = pr.Name,
                                tipo = pr.ProfileType.ToString(),
                                inicio = N(pr.StartingStation),
                                fin = N(pr.EndingStation),
                                pvis = nPvi
                            });
                        }
                        tr.Commit();
                    }
                    return lista;
                }
            });

            Registrar(new Herramienta
            {
                Nombre = "listar_superficies",
                Contexto = ContextoEjecucion.Aplicacion,   // lectura: sin entrada en el menú Deshacer (ver CONTRATO, Contextos)
                Descripcion = "Lista las superficies del dibujo activo: tipo (TIN, Grid, TinVolume, GridVolume o Corridor), si está desactualizada, número de líneas de rotura y de contornos de la definición y, en superficies de corredor, el corredor que la genera.",
                Ejecutar = a =>
                {
                    var doc = DocActivo();
                    var lista = new List<object>();
                    using (BloquearParaLeer(doc))
                    using (var tr = doc.Database.TransactionManager.StartTransaction())
                    {
                        // Superficies generadas por corredores: nombre de superficie → corredor
                        var deCorredor = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        var idsDeCorredor = new Dictionary<ObjectId, string>();
                        foreach (ObjectId idCor in CivilApplication.ActiveDocument.CorridorCollection)
                        {
                            if (!(tr.GetObject(idCor, OpenMode.ForRead) is Civ.Corridor cor)) continue;
                            try
                            {
                                foreach (Civ.CorridorSurface cs in cor.CorridorSurfaces)
                                {
                                    deCorredor[cs.Name] = cor.Name;
                                    var idSu = Api.Leer<ObjectId>(cs, ObjectId.Null, "SurfaceId");
                                    if (!idSu.IsNull) idsDeCorredor[idSu] = cor.Name;
                                }
                            }
                            catch (System.Exception ex) { Historial.Registrar("listar_superficies: no se pudieron leer las superficies del corredor " + cor.Name + ": " + ex.Message); }
                        }

                        foreach (ObjectId id in CivilApplication.ActiveDocument.GetSurfaceIds())
                        {
                            if (!(tr.GetObject(id, OpenMode.ForRead) is CivSurface su)) continue;
                            string corredor = idsDeCorredor.TryGetValue(id, out string c1) ? c1 : deCorredor.TryGetValue(su.Name, out string c2) ? c2 : null;
                            lista.Add(new
                            {
                                nombre = su.Name,
                                tipo = su.GetType().Name,
                                tipo_superficie = corredor != null ? "Corridor" : TipoSuperficie(su),
                                esta_desactualizada = Api.Leer<bool?>(su, null, "IsOutOfDate", "OutOfDate"),
                                n_lineas_rotura = su is Civ.TinSurface tin ? (int?)tin.BreaklinesDefinition.Count : null,
                                n_contornos = Seguro(() => (int?)su.BoundariesDefinition.Count, null),   // 1.30.0 (B-8.1): BoundariesDefinition está en Surface: también las de volumen
                                corredor
                            });
                        }
                        tr.Commit();
                    }
                    return lista;
                }
            });

            Registrar(new Herramienta
            {
                Nombre = "abrir_dibujo",
                Contexto = ContextoEjecucion.Aplicacion,
                Descripcion = "Abre un archivo DWG en Civil 3D y lo deja como dibujo activo. Si ya estaba abierto, activa esa pestaña en vez de abrirlo otra vez. Espera a que Civil 3D esté libre (sin comando ni cuadro de diálogo).",
                Parametros = { P("ruta", "string", "Ruta completa del DWG", true) },
                Ejecutar = a =>
                {
                    string ruta = Requerido(a, "ruta");
                    if (!File.Exists(ruta)) throw new FileNotFoundException("No existe el archivo: " + ruta);
                    ruta = Path.GetFullPath(ruta);
                    foreach (Document d in AcApp.DocumentManager)
                    {
                        if (!string.Equals(Escritura.RutaDibujo(d), ruta, StringComparison.OrdinalIgnoreCase)) continue;
                        AcApp.DocumentManager.MdiActiveDocument = d;
                        return new { abierto = d.Name, ya_estaba_abierto = true };
                    }
                    var doc = AcApp.DocumentManager.Open(ruta, false);
                    AcApp.DocumentManager.MdiActiveDocument = doc;
                    return new { abierto = doc.Name, ya_estaba_abierto = false };
                }
            });

            Registrar(new Herramienta
            {
                Nombre = "ejecutar_comando",
                Descripcion = "Último recurso; usa primero las herramientas de API. Con lisp=true (1.25.0) evalúa una expresión LISP y devuelve su valor. Envía un comando a la línea de comandos del dibujo activo y espera a que termine. Devuelve 'terminado', 'cancelado', 'fallido', 'el comando no se inició en N s' o 'timeout con ESC'. Solo con undo=true la orden va en un grupo de UNDO (un solo Ctrl+Z la revierte). Los espacios finales se conservan (un espacio equivale a Enter): '_.PLINE 1000,2000 1300,2000  ' cierra la polilínea con el segundo espacio; si el texto no termina en espacio ni salto de línea se añade un Enter.",
                Parametros =
                {
                    P("comando", "string", "Texto del comando, por ejemplo 'REGEN', '_.ZOOM E' o '_.PLINE 1000,2000 1300,2000  ' (los espacios finales equivalen a Enter y se conservan)", true),
                    P("timeout_s", "number", "Segundos máximos de espera (por defecto 60). Si se agota, se envían dos ESC para cancelar"),
                    P("undo", "boolean", "Con true envuelve la orden en _.UNDO _BE / _.UNDO _E (por defecto false)"),
                    P("lisp", "boolean", "Desde 1.25.0: con true, 'comando' es una expresión LISP, por ejemplo (+ 1 2): no espera a que empiece un comando y devuelve su valor en 'valor' (y en 'texto' como lo imprime LISP); un error de la expresión vuelve en 'error_lisp'. Sin (command \"_.REGEN\") ni archivos en %TEMP%")
                },
                EjecutarAsync = a =>
                {
                    if (Bool(a, "lisp", false))
                    {
                        string envuelta = Comando.EnvolverLisp(Requerido(a, "comando"));
                        return EvaluarLisp(envuelta, (int)(Math.Max(1, Num(a, "timeout_s", 60)) * 1000));
                    }
                    // 1.10.1: sin Trim. Los espacios finales cierran las entradas de una orden interactiva (ArbaMcp.Nucleo.Comando)
                    string comando = Comando.Preparar(Requerido(a, "comando"));
                    int timeoutMs = (int)(Math.Max(1, Num(a, "timeout_s", 60)) * 1000);
                    return EjecutarComando(comando, timeoutMs, Bool(a, "undo", false));
                }
            });

            Registrar(new Herramienta
            {
                Nombre = "leer_historial",
                Contexto = ContextoEjecucion.Inmediato,
                Descripcion = "Devuelve las últimas líneas del historial del plugin: comandos iniciados y terminados, llamadas MCP y mensajes.",
                Parametros = { P("ultimas_n", "number", "Cantidad de líneas (por defecto 50)") },
                Ejecutar = a => Historial.Ultimas((int)Num(a, "ultimas_n", 50))
            });

            Registrar(new Herramienta
            {
                Nombre = "capturar_pantalla",
                Contexto = ContextoEjecucion.Inmediato,
                Descripcion = "Guarda una captura PNG de la ventana principal de Civil 3D (incluye cuadros de diálogo abiertos) y devuelve la ruta.",
                Parametros = { P("ruta", "string", "Ruta del PNG a crear (por defecto en la carpeta temporal)") },
                Ejecutar = a =>
                {
                    string ruta = Str(a, "ruta");
                    if (string.IsNullOrWhiteSpace(ruta))
                        ruta = Path.Combine(Path.GetTempPath(), "arba_captura_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png");
                    var h = AcApp.MainWindow.Handle;
                    if (!GetWindowRect(h, out RECT r)) throw new InvalidOperationException("No se pudo obtener el rectángulo de la ventana.");
                    int w = Math.Max(1, r.Right - r.Left), alto = Math.Max(1, r.Bottom - r.Top);
                    using (var bmp = new Bitmap(w, alto))
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.CopyFromScreen(r.Left, r.Top, 0, 0, new Size(w, alto));
                        Directory.CreateDirectory(Path.GetDirectoryName(ruta) ?? ".");
                        bmp.Save(ruta, ImageFormat.Png);
                    }
                    return new { ruta, ancho = w, alto };
                }
            });

            RegistrarAdicionales();
            RegistrarSeguridad();
            RegistrarCorredores();
            RegistrarSuperficies();
            RegistrarAlineamientos();   // 1.8.0: crear_alineamiento_desde_polilinea (Herramientas.Alineamientos.cs)
            RegistrarPerfiles();        // 1.9.0: crear_perfil_terreno_y_vista (Herramientas.Perfiles.cs)
            RegistrarRasantes();        // 1.10.0: crear_rasante (Herramientas.Rasantes.cs)
            RegistrarCrearCorredor();   // 1.11.0: crear_corredor (Herramientas.Corredores.Crear.cs)
            RegistrarSuperficiesCorredor();   // 1.12.0: crear_superficies_corredor (Herramientas.Corredores.Superficies.cs)
            RegistrarSecciones();       // 1.13.0: crear_secciones (Herramientas.Secciones.cs)
            RegistrarVolumenes();       // 1.14.0: calcular_volumenes (Herramientas.Volumenes.cs)
            RegistrarPis();             // 1.15.0: listar_pis (Herramientas.Alineamientos.Pis.cs)
            RegistrarCodigo();          // 1.16.0: ejecutar_codigo (Herramientas.Codigo.cs y Fachada.cs)
            RegistrarPeralte();         // 1.20.0: listar_peralte y aplicar_peralte (Herramientas.Alineamientos.Peralte.cs)
            RegistrarSeccionCorredor(); // ronda E (tarea 7.3): seccion_corredor (Herramientas.Corredores.Seccion.cs)
            RegistrarRegiones();        // 1.25.0: regiones (Herramientas.Corredores.Regiones.cs)
            RegistrarSuperficie();      // 1.25.0: superficie (Herramientas.Superficies.Accion.cs)
            RegistrarEdicionEjes();     // 1.25.0: editar_alineamiento y editar_rasante (Herramientas.Alineamientos.Editar.cs)
            RegistrarLandXml();         // 1.25.0: landxml (Herramientas.LandXml.cs)
            RegistrarRedesTuberias();   // 1.27.0: red_tuberias (Herramientas.RedesTuberias.cs)
            RegistrarEnsamblajes();     // 1.23.0: listar_paleta_subensamblajes, crear_ensamblaje y cambiar_parametros_subensamblaje (Herramientas.Ensamblajes.cs)
            RegistrarIntersecciones();  // 1.29.0: interseccion (Herramientas.Intersecciones.cs)
            RegistrarInventario();      // 1.30.0: inventario_dibujo (Herramientas.Inventario.cs)
            RegistrarPolilinea();      // 1.30.0: polilinea (Herramientas.Polilinea.cs)
        }

        // ------------------------------------------------------------------ herramientas genéricas adicionales
        private static void RegistrarAdicionales()
        {
            Registrar(new Herramienta
            {
                Nombre = "listar_pvis",
                Contexto = ContextoEjecucion.Aplicacion,   // lectura: sin entrada en el menú Deshacer (ver CONTRATO, Contextos)
                Descripcion = "Devuelve la geometría vertical de un perfil: cada PVI con progresiva, cota, pendientes de entrada y salida, y la curva vertical que lo contiene (tipo y longitud) si existe. Desde 1.25.0, con 'comparar_con' ({\"alineamiento\": .., \"perfil\": ..}) compara cada 'paso' m la cota de este perfil con la del otro en el mismo punto en planta (verificar_cotas de las glorietas: los «Niveles ajustados» de un brazo contra la rasante de la vía) y devuelve {pvis, verificar_cotas}.",
                Parametros =
                {
                    P("alineamiento", "string", "Nombre del alineamiento", true),
                    P("perfil", "string", "Nombre del perfil", true),
                    P("comparar_con", "json", "Desde 1.25.0: {\"alineamiento\": \"Via 1\", \"perfil\": \"Rasante 1\"}: compara las cotas con ese perfil"),
                    P("paso", "number", "Con comparar_con: separación de las muestras en m (por defecto 5)"),
                    P("tolerancia", "number", "Con comparar_con: diferencia admitida en m (por defecto 0.12, la de la obra)"),
                    P("desplazamiento_maximo", "number", "Con comparar_con: una muestra a más de estos m del otro eje no se compara (por defecto 15)")
                },
                Ejecutar = a =>
                {
                    var doc = DocActivo();
                    var lista = new List<object>();
                    object comparacion = null;
                    using (BloquearParaLeer(doc))
                    using (var tr = doc.Database.TransactionManager.StartTransaction())
                    {
                        var idAl = BuscarAlineamiento(tr, Requerido(a, "alineamiento"));
                        var idPr = BuscarPerfil(tr, idAl, Requerido(a, "perfil"));
                        var pr = (CivProfile)tr.GetObject(idPr, OpenMode.ForRead);

                        var curvas = new List<(double ini, double fin, string tipo)>();
                        foreach (Autodesk.Civil.DatabaseServices.ProfileEntity ent in pr.Entities)
                        {
                            string tipo = ent.EntityType.ToString();
                            if (tipo.IndexOf("Tangent", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                            curvas.Add((ent.StartStation, ent.EndStation, tipo));
                        }

                        var pvis = new List<(double s, double z)>();
                        foreach (Autodesk.Civil.DatabaseServices.ProfilePVI pvi in pr.PVIs) pvis.Add((pvi.RawStation, pvi.Elevation));
                        pvis.Sort((x, y) => x.s.CompareTo(y.s));

                        for (int i = 0; i < pvis.Count; i++)
                        {
                            double? pe = i > 0 && pvis[i].s - pvis[i - 1].s > 1e-6 ? (pvis[i].z - pvis[i - 1].z) / (pvis[i].s - pvis[i - 1].s) * 100 : (double?)null;
                            double? ps = i < pvis.Count - 1 && pvis[i + 1].s - pvis[i].s > 1e-6 ? (pvis[i + 1].z - pvis[i].z) / (pvis[i + 1].s - pvis[i].s) * 100 : (double?)null;
                            string tipoCurva = null; double? lCurva = null;
                            foreach (var c in curvas)
                                if (pvis[i].s > c.ini + 1e-4 && pvis[i].s < c.fin - 1e-4) { tipoCurva = c.tipo; lCurva = c.fin - c.ini; break; }
                            lista.Add(new
                            {
                                n = i + 1,
                                progresiva = N(pvis[i].s),
                                cota = N(pvis[i].z),
                                pe_pct = pe.HasValue ? N(pe.Value) : null,
                                ps_pct = ps.HasValue ? N(ps.Value) : null,
                                a_pct = pe.HasValue && ps.HasValue ? N(Math.Abs(ps.Value - pe.Value)) : null,
                                tiene_curva = tipoCurva != null,
                                tipo_curva = tipoCurva,
                                longitud_curva = lCurva.HasValue ? N(lCurva.Value) : null
                            });
                        }
                        // 1.25.0 (E): verificar_cotas contra otro perfil en el mismo punto en planta
                        var otro = JsonArg(a, "comparar_con");
                        if (otro.ValueKind == System.Text.Json.JsonValueKind.Object)
                        {
                            var al = (CivAlignment)tr.GetObject(idAl, OpenMode.ForRead);
                            var idAl2 = BuscarAlineamiento(tr, Requerido(otro, "alineamiento"));
                            var al2 = (CivAlignment)tr.GetObject(idAl2, OpenMode.ForRead);
                            var pr2 = (CivProfile)tr.GetObject(BuscarPerfil(tr, idAl2, Requerido(otro, "perfil")), OpenMode.ForRead);
                            double paso = Math.Max(0.1, Num(a, "paso", 5));
                            var muestras = new List<VerificacionCotas.Muestra>();
                            for (double s = pr.StartingStation; ; s += paso)
                            {
                                double pk = Math.Min(s, pr.EndingStation);
                                var m = new VerificacionCotas.Muestra { Pk = pk };
                                try { m.Cota = pr.ElevationAt(pk); } catch { }
                                try
                                {
                                    double x = 0, y = 0, s2 = 0, o2 = 0;
                                    al.PointLocation(pk, 0, ref x, ref y);
                                    al2.StationOffset(x, y, ref s2, ref o2);
                                    m.PkOtra = s2; m.Desplazamiento = o2;
                                    if (s2 >= pr2.StartingStation - 1e-6 && s2 <= pr2.EndingStation + 1e-6) m.CotaOtra = pr2.ElevationAt(s2);
                                }
                                catch { }
                                muestras.Add(m);
                                if (pk >= pr.EndingStation) break;
                            }
                            comparacion = new
                            {
                                con = al2.Name + " / " + pr2.Name,
                                resumen = VerificacionCotas.Resumen(muestras, Num(a, "tolerancia", 0.12), Num(a, "desplazamiento_maximo", 15)),
                                muestras = muestras.Select(m => new { pk = N(m.Pk), cota = m.Cota.HasValue ? N(m.Cota.Value) : null, pk_otra = m.PkOtra.HasValue ? N(m.PkOtra.Value) : null, desplazamiento = m.Desplazamiento.HasValue ? N(m.Desplazamiento.Value) : null, cota_otra = m.CotaOtra.HasValue ? N(m.CotaOtra.Value) : null, diferencia = m.Diferencia.HasValue ? N(m.Diferencia.Value) : null }).ToList()
                            };
                        }
                        tr.Commit();
                    }
                    if (comparacion != null) return new { pvis = lista, verificar_cotas = comparacion };
                    return lista;
                }
            });

            Registrar(new Herramienta
            {
                Nombre = "leer_variable",
                Contexto = ContextoEjecucion.Inmediato,
                Descripcion = "Lee una variable de sistema de AutoCAD (por ejemplo DWGNAME, CMDACTIVE, INSUNITS, SECURELOAD).",
                Parametros = { P("nombre", "string", "Nombre de la variable de sistema", true) },
                Ejecutar = a =>
                {
                    string n = Requerido(a, "nombre");
                    object v = AcApp.GetSystemVariable(n);
                    return new { variable = n.ToUpperInvariant(), valor = v?.ToString(), tipo = v?.GetType().Name };
                }
            });
        }

        // ------------------------------------------------------------------ envío de comandos (núcleo de ejecutar_comando y de las exportaciones)
        /// <summary>
        /// Envía un comando a la línea de comandos y espera a que termine, se cancele, falle o se agote el tiempo.
        /// Con undo=true lo envuelve en _.UNDO _BE / _.UNDO _E. Corre desde el hilo del servidor y toca AutoCAD solo
        /// a través de HiloPrincipal: el envío espera a que Civil 3D esté libre (contexto Aplicacion) y los ESC y el
        /// cierre del grupo van por la cola Inmediato, que el hilo principal atiende incluso mientras un comando
        /// espera entrada. Nada de la API de AutoCAD se llama desde el hilo del servidor.
        /// </summary>
        internal static async Task<object> EjecutarComando(string comando, int timeoutMs, bool undo)
        {
            var tcs = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);

            string cmdParse = Comando.Nombre(comando);   // "_.PLINE 1000,2000  " → "PLINE"

            Document doc = null;  // lo asigna el hilo principal al enviar; el servidor lo lee solo después de esperar ese envío
            int iniciado = 0;     // se escribe en el hilo principal y se lee en el del servidor
            int grupoCerrado = 0;
            Historial.Registrar("ejecutar_comando: '" + comando + "' con tiempo máximo " + (timeoutMs / 1000) + " s" + (undo ? " (con grupo de UNDO)" : ""));

            // Cierra el grupo de UNDO (si lo hay) una sola vez, venga de donde venga (fin, cancelación, fallo o tiempo
            // agotado). Siempre en el hilo principal: en línea desde los eventos de comando, por la cola Inmediato desde el servidor.
            void CerrarGrupo(string prefijo)
            {
                if (System.Threading.Interlocked.Exchange(ref grupoCerrado, 1) != 0) return;
                string texto = prefijo + (undo ? "_.UNDO _E\n" : "");
                var d = doc;
                if (texto.Length == 0 || d == null) return;
                HiloPrincipal.EjecutarInmediato(() => d.SendStringToExecute(texto, false, false, false));
            }

            void OnCommandWillStart(object s, CommandEventArgs e)
            {
                if (e.GlobalCommandName.ToUpperInvariant() == cmdParse) System.Threading.Interlocked.Exchange(ref iniciado, 1);
            }
            void OnCommandEnded(object s, CommandEventArgs e)
            {
                if (e.GlobalCommandName.ToUpperInvariant() == cmdParse) { CerrarGrupo(""); tcs.TrySetResult("terminado"); }
            }
            void OnCommandCancelled(object s, CommandEventArgs e)
            {
                if (e.GlobalCommandName.ToUpperInvariant() == cmdParse) { CerrarGrupo(""); tcs.TrySetResult("cancelado"); }
            }
            void OnCommandFailed(object s, CommandEventArgs e)
            {
                if (e.GlobalCommandName.ToUpperInvariant() == cmdParse) { CerrarGrupo(""); tcs.TrySetResult("fallido"); }
            }

            // El envío espera a que Civil 3D esté libre (sin comando activo ni cuadro de diálogo). Si no se libera en el
            // tiempo máximo se descarta: así el comando no entra a destiempo cuando el usuario termine lo suyo.
            var reloj = System.Diagnostics.Stopwatch.StartNew();
            var envio = HiloPrincipal.Encolar(() =>
            {
                var d = DocActivo();
                if (Convert.ToInt32(AcApp.GetSystemVariable("CMDACTIVE")) > 0)
                    throw new InvalidOperationException("Hay un comando activo en Civil 3D; termínalo o cancélalo antes de enviar otro.");

                d.CommandWillStart += OnCommandWillStart;
                d.CommandEnded += OnCommandEnded;
                d.CommandCancelled += OnCommandCancelled;
                d.CommandFailed += OnCommandFailed;
                try
                {
                    // Enter final solo si el texto no lo trae ya (1.10.1): uno de más repetiría la orden en la línea vacía
                    d.SendStringToExecute(Comando.TextoAEnviar(comando, undo), true, false, false);
                }
                catch
                {
                    d.CommandWillStart -= OnCommandWillStart;
                    d.CommandEnded -= OnCommandEnded;
                    d.CommandCancelled -= OnCommandCancelled;
                    d.CommandFailed -= OnCommandFailed;
                    throw;
                }
                doc = d;
                return true;
            }, ContextoEjecucion.Aplicacion, "ejecutar_comando");

            if (await Task.WhenAny(envio.Tarea, Task.Delay(timeoutMs)) != envio.Tarea && envio.Descartar())
            {
                Historial.Registrar("ejecutar_comando: '" + comando + "' no se envió; Civil 3D siguió ocupado " + (timeoutMs / 1000) + " s");
                return "no se envió: Civil 3D siguió ocupado (comando activo o cuadro de diálogo) durante " + (timeoutMs / 1000) + " s";
            }
            await envio.Tarea; // si no hay dibujo o el envío falló, la excepción llega al servidor como error

            // Espera a que el comando arranque (o termine) dentro del tiempo máximo. Civil 3D puede tardar
            // varios segundos en procesar la cola de entrada si está ocupado con el dibujo.
            while (!tcs.Task.IsCompleted && System.Threading.Volatile.Read(ref iniciado) == 0 && reloj.ElapsedMilliseconds < timeoutMs)
                await Task.Delay(100);

            if (!tcs.Task.IsCompleted && System.Threading.Volatile.Read(ref iniciado) == 0)
            {
                // No arrancó en todo el tiempo. Los ESC van delante del cierre por si arranca tarde:
                // así el UNDO _E nunca entra como respuesta a un comando que acaba de empezar.
                Historial.Registrar("ejecutar_comando: '" + comando + "' no se inició en " + (timeoutMs / 1000) + " s");
                CerrarGrupo("\x1B\x1B");
                tcs.TrySetResult("el comando no se inició en " + (timeoutMs / 1000) + " s (¿nombre incorrecto o Civil 3D ocupado?)");
            }

            int restante = Math.Max(0, timeoutMs - (int)reloj.ElapsedMilliseconds);
            var completada = await Task.WhenAny(tcs.Task, Task.Delay(restante));

            if (completada != tcs.Task && !tcs.Task.IsCompleted)
            {
                // Los ESC y el cierre del grupo van por la cola Inmediato: el hilo principal la atiende por el
                // despachador aunque el comando esté esperando entrada del usuario.
                Historial.Registrar("ejecutar_comando: tiempo agotado a los " + (timeoutMs / 1000) + " s, se envían ESC");
                CerrarGrupo("\x1B\x1B");
                tcs.TrySetResult("timeout con ESC");
            }

            // Los manejadores se desenganchan en el hilo principal (cola Inmediato); no hace falta esperar
            _ = HiloPrincipal.EjecutarInmediato(() =>
            {
                doc.CommandWillStart -= OnCommandWillStart;
                doc.CommandEnded -= OnCommandEnded;
                doc.CommandCancelled -= OnCommandCancelled;
                doc.CommandFailed -= OnCommandFailed;
            });

            return await tcs.Task;
        }

        // ------------------------------------------------------------------ 1.25.0 (E, P§5): ejecutar_comando con lisp=true
        /// <summary>
        /// Envía la expresión LISP ya envuelta (Comando.EnvolverLisp), espera al evento Document.LispEnded (o LispCancelled)
        /// y lee el valor del símbolo MCP:TXT con Document.GetLispSymbol; si no se puede, de la variable USERS5 (255
        /// caracteres). Como ejecutar_comando, todo lo de AutoCAD va por HiloPrincipal.
        /// </summary>
        internal static async Task<object> EvaluarLisp(string envuelta, int timeoutMs)
        {
            var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            Document doc = null;
            void Fin(object s, EventArgs e) => tcs.TrySetResult("terminado");
            void Cancelado(object s, EventArgs e) => tcs.TrySetResult("cancelado");
            var reloj = System.Diagnostics.Stopwatch.StartNew();
            await HiloPrincipal.Encolar(() =>
            {
                var d = DocActivo();
                if (Convert.ToInt32(AcApp.GetSystemVariable("CMDACTIVE")) > 0)
                    throw new InvalidOperationException("Hay un comando activo en Civil 3D; termínalo o cancélalo antes de evaluar LISP.");
                // revisión: se vacían antes el símbolo y la variable de respaldo, para no leer el valor de una llamada anterior
                try { d.SetLispSymbol(Comando.SimboloLisp, null); } catch (Exception ex) { Historial.Registrar("ejecutar_comando (lisp): SetLispSymbol falló: " + ex.Message); }
                try { AcApp.SetSystemVariable(Comando.VariableRespaldo, ""); } catch { }
                d.LispEnded += Fin;
                d.LispCancelled += Cancelado;
                doc = d;
                d.SendStringToExecute(envuelta, true, false, false);
                return true;
            }, ContextoEjecucion.Aplicacion, "ejecutar_comando (lisp)").Tarea;
            string estado = await Task.WhenAny(tcs.Task, Task.Delay(timeoutMs)) == tcs.Task ? tcs.Task.Result : "tiempo agotado";
            if (estado == "tiempo agotado")
            {
                // Como ejecutar_comando: dos ESC para que la línea de comandos no se quede esperando (por ejemplo un getpoint)
                Historial.Registrar("ejecutar_comando (lisp): tiempo agotado a los " + (timeoutMs / 1000) + " s, se envían ESC");
                await HiloPrincipal.EjecutarInmediato(() => doc.SendStringToExecute("\x1B\x1B", false, false, false));
            }
            var leido = await HiloPrincipal.Ejecutar(() =>
            {
                doc.LispEnded -= Fin;
                doc.LispCancelled -= Cancelado;
                string texto = null, fuente = null;
                try { texto = doc.GetLispSymbol(Comando.SimboloLisp) as string; fuente = "Document.GetLispSymbol"; }
                catch (Exception ex) { Historial.Registrar("ejecutar_comando (lisp): GetLispSymbol falló, se lee " + Comando.VariableRespaldo + ": " + ex.Message); }
                if (texto == null) { texto = Convert.ToString(AcApp.GetSystemVariable(Comando.VariableRespaldo)); fuente = Comando.VariableRespaldo + " (recortado a 255 caracteres)"; }
                return new[] { texto, fuente };
            }, ContextoEjecucion.Inmediato, "ejecutar_comando (lisp, leer)");
            var arr = (string[])leido;
            if (estado != "terminado" || string.IsNullOrEmpty(arr[0]))
                return new { resultado = estado, valor = (object)null, texto = arr[0], error_lisp = estado == "terminado" ? "La expresión no dejó valor (MCP:TXT vacío)." : "La expresión no terminó (" + estado + "): no se lee ningún valor.", fuente = arr[1], ms = reloj.ElapsedMilliseconds };
            var (valor, error) = Comando.ValorLisp(arr[0]);
            return new { resultado = estado, valor, texto = arr[0], error_lisp = error, fuente = arr[1], ms = reloj.ElapsedMilliseconds };
        }

        private static string TipoSuperficie(CivSurface su)
        {
            if (su is Civ.TinVolumeSurface) return "TinVolume";
            if (su is Civ.GridVolumeSurface) return "GridVolume";
            if (su is Civ.TinSurface) return "TIN";
            if (su is Civ.GridSurface) return "Grid";
            return su.GetType().Name;
        }

        // ------------------------------------------------------------------ Win32
        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    }
}


