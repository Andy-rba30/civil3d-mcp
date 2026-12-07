using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using ArbaMcp.Nucleo;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.ApplicationServices;
using CivSurface = Autodesk.Civil.DatabaseServices.Surface;
using Civ = Autodesk.Civil.DatabaseServices;

namespace ArbaMcp
{
    /// <summary>
    /// 1.25.0 (bloque C, P§6 ter): herramienta 'superficie' con acciones sobre superficies: crear (TIN vacía, sin archivo
    /// de puntos: en obra se usaba un archivo «semilla»), pegar (absorbe pegar_superficie, con la corrección de A1), rotura
    /// (líneas de rotura desde polilíneas 3D, líneas características o códigos de corredor; absorbe
    /// agregar_linea_rotura_superficie), contorno (exterior, ocultar o mostrar en una TIN cualquiera desde una polilínea,
    /// con SurfaceDefinitionBoundaries.AddBoundaries de la API .NET: por COM, Boundaries.Add con un safearray dio un error de
    /// tipo; en una superficie de corredor, absorbe agregar_contorno_superficie_corredor) y quitar_contorno. La lógica sin
    /// Civil 3D (tipos de contorno, nombres) está en ArbaMcp.Nucleo.SuperficieAcciones.
    /// 1.30.0 (BRECHAS_REPLICA_DISENO_126): dem (B-1.1, TinSurface.DEMFilesDefinition.AddDEMFile), reemplazar_datos (B-1.2,
    /// cambia el archivo de una operación DEM o de puntos sin recrear la superficie), elevar (B-8.2, TinSurface.RaiseSurface),
    /// operaciones (B-8.3, solo lectura), quitar_operacion y activar_operacion (B-8.3, Surface.Operations), contorno y
    /// quitar_contorno también en superficies de volumen TIN (B-8.1: BoundariesDefinition está en Surface) y contorno con
    /// 'vertices' sin dibujar la polilínea (B-5.2, AddBoundaries con Point2dCollection). Lo que se decide sin Civil 3D está
    /// en ArbaMcp.Nucleo.DatosSuperficie y ContornoVertices.
    /// </summary>
    public static partial class Herramientas
    {
        private const string HerramientaSuperficie = "superficie";

        /// <summary>
        /// 1.30.0 (B-8.1): superficies cuyos contornos cambia esta herramienta: TIN y de volumen TIN. Las dos heredan
        /// Surface.BoundariesDefinition (catálogo de memoria-firma).
        /// </summary>
        private static bool AdmiteContornos(CivSurface su) => su is Civ.TinSurface || su is Civ.TinVolumeSurface;

        /// <summary>
        /// Contornos de la definición de una superficie (Surface.BoundariesDefinition; desde la 1.30.0 cualquier Surface,
        /// antes solo TIN), con su nombre, tipo y vértices (cada lectura en su try). En Civil 3D 2027 BoundariesDefinition
        /// (SurfaceDefinitionBase&lt;SurfaceOperationAddBoundary&gt;) no es enumerable: recorrerla con foreach daba una lista
        /// vacía (uso real de la 1.25.0, 30/11/2026). Se lee con Count y el indexador, como listar_superficies. Un contorno
        /// cuya lectura falla o sin vértices se marca como posiblemente roto.
        /// </summary>
        private static List<ContornoLeido> LeerContornos(CivSurface su)
        {
            var l = new List<ContornoLeido>();
            var defs = su.BoundariesDefinition;
            int n = defs.Count;
            for (int i = 0; i < n; i++)
            {
                var c = new ContornoLeido();
                try
                {
                    var op = defs[i];
                    c.Nombre = Seguro(() => op.Name, null);
                    c.Tipo = Seguro(() => op.BoundaryType.ToString(), null);
                    int v = 0;
                    for (int k = 0; k < op.Count; k++) v += op[k].Vertices.Count;
                    c.Vertices = v;
                }
                catch (Exception ex) { c.Error = Raiz(ex).GetType().Name + ": " + Raiz(ex).Message; }
                l.Add(c);
            }
            return l;
        }

        /// <summary>Textos de los contornos de una superficie («Nombre [Tipo]», con la marca de posiblemente roto).</summary>
        private static List<string> Contornos(CivSurface su) => LeerContornos(su).Select(SuperficieAcciones.Describir).ToList();

        /// <summary>La superficie de corredor con ese nombre: (corredor, superficie del corredor) o (null, null).</summary>
        private static (string corredor, string superficie) SuperficieDeCorredor(Transaction tr, string nombre, ObjectId idSu)
        {
            foreach (ObjectId idCor in CivilApplication.ActiveDocument.CorridorCollection)
            {
                if (!(tr.GetObject(idCor, OpenMode.ForRead) is Civ.Corridor cor)) continue;
                foreach (Civ.CorridorSurface cs in cor.CorridorSurfaces)
                {
                    var id = Api.Leer<ObjectId>(cs, ObjectId.Null, "SurfaceId");
                    if ((!id.IsNull && id == idSu) || string.Equals(cs.Name, nombre, StringComparison.OrdinalIgnoreCase)) return (cor.Name, cs.Name);
                }
            }
            return (null, null);
        }

        /// <summary>Entidades de las líneas de rotura: polilíneas 3D (o 2D) por handle y líneas características por nombre o handle.</summary>
        private static ObjectIdCollection EntidadesRotura(Transaction tr, Database db, List<string> polilineas, List<string> lineas)
        {
            var ids = new ObjectIdCollection();
            foreach (var h in polilineas)
            {
                if (!IntentarHandle(db, h, out ObjectId id)) throw new ArgumentException("No existe ninguna entidad con el handle '" + h + "' (las polilíneas se pasan por su handle hexadecimal, por ejemplo 2A3F).");
                var o = tr.GetObject(id, OpenMode.ForRead);
                if (!(o is Polyline3d) && !(o is Polyline) && !(o is Polyline2d) && !(o is Civ.FeatureLine))
                    throw new ArgumentException("La entidad '" + h + "' es " + o.GetType().Name + ": las líneas de rotura son polilíneas 3D (o 2D) o líneas características.");
                if (o is Polyline || o is Polyline2d) { }   // 2D: vale (cota constante); el aviso lo pone la acción
                ids.Add(id);
            }
            foreach (var n in lineas)
            {
                var id = BuscarLineaCaracteristica(tr, db, n);
                if (id.IsNull && IntentarHandle(db, n, out ObjectId idH)) id = idH;
                if (id.IsNull) throw new ArgumentException("No existe la línea característica '" + n + "' (por nombre o handle).");
                ids.Add(id);
            }
            return ids;
        }

        private static void RegistrarSuperficie()
        {
            Registrar(new Herramienta
            {
                Nombre = HerramientaSuperficie,
                // 1.30.0: 'operaciones' solo lee: va al contexto de aplicación, sin copia ni entrada de Deshacer (como regiones verificar)
                EsLectura = a => SuperficieAcciones.EsLectura(Argumentos.Str(a, "accion")),
                Descripcion = "Acciones sobre superficies (1.25.0, ampliada en 1.30.0; absorbe pegar_superficie, agregar_linea_rotura_superficie y agregar_contorno_superficie_corredor). accion = 'crear' (superficie, estilo: TIN VACÍA, TinSurface.Create sin datos, para pegarle otras, añadirle roturas o un DEM con accion=dem; error si el nombre existe), 'pegar' (superficie = destino TIN, origen: TinSurface.PasteSurface y reconstruir; si ya estaba pegada, solo reconstruye; el pegado se reconoce leyendo cada operación entera; confirma con cota_superficie), 'rotura' (superficie TIN; polilineas: handles de polilíneas 3D, o lineas_caracteristicas: nombres; o corredor con codigo o superficie_corredor, como antes: BreaklinesDefinition.AddStandardBreaklines), 'contorno' (superficie; en una TIN o una superficie de volumen TIN: poligono = handle de una polilínea cerrada o nombre de una línea característica, o vertices = [[x, y], ...] sin dibujar nada (excluyentes), tipo exterior (por defecto), ocultar o mostrar, BoundariesDefinition.AddBoundaries; en una superficie de corredor: tipo extension_corredor, talud_por_linea_base o exterior_poligono), 'quitar_contorno' (superficie TIN o de volumen, contorno = nombre o índice de la lista), 'dem' (superficie TIN, archivo = ruta del DEM (GeoTIFF...), sistema_coordenadas y cota_nula opcionales: DEMFilesDefinition.AddDEMFile y reconstruir; relee el número de DEM, los puntos y la extensión; un terreno nuevo desde un DEM son dos llamadas: crear y luego dem), 'reemplazar_datos' (superficie TIN, archivo nuevo, operacion = índice o nombre del archivo actual (opcional si solo hay una con archivo), metodo nombre (por defecto) o quitar_y_anadir: cambia el archivo de una operación DEM o de puntos sin recrear la superficie, así los corredores y superficies de volumen que la usan no se rompen), 'elevar' (superficie TIN, delta en m distinto de 0, negativo baja: TinSurface.RaiseSurface; verifica la operación nueva y las cotas mínima y máxima desplazadas ±0,001), 'operaciones' (solo lee, sin copia ni Deshacer: la definición en orden con índice, tipo, activa y archivo), 'quitar_operacion' (operacion = índice, tipo, nombre o archivo: Surface.Operations.RemoveAt) y 'activar_operacion' (operacion y activa = true o false: SurfaceOperation.Enabled). Las escrituras: simular, copia, una entrada de Deshacer, relectura y reconstrucción.",
                Parametros =
                {
                    P("accion", "string", "crear, pegar, rotura, contorno, quitar_contorno, dem, reemplazar_datos, elevar, operaciones, quitar_operacion o activar_operacion", true),
                    P("superficie", "string", "Superficie sobre la que se actúa (en crear, el nombre de la nueva; en pegar, la de destino)", true),
                    P("origen", "string", "pegar: superficie que se pega"),
                    P("estilo", "string", "crear: estilo de superficie (por defecto el del dibujo)"),
                    P("polilineas", "json", "rotura: lista de handles de polilíneas 3D, por ejemplo [\"2A3F\", \"2A40\"]"),
                    P("lineas_caracteristicas", "json", "rotura: lista de nombres (o handles) de líneas características"),
                    P("corredor", "string", "rotura: corredor del que tomar las líneas características por código"),
                    P("codigo", "string", "rotura con corredor: código(s) de punto separados por ';' (Crown;ETW...)"),
                    P("superficie_corredor", "string", "rotura con corredor: superficie del corredor cuyos códigos de punto se usan (si no se da 'codigo')"),
                    P("poligono", "string", "contorno: handle de la polilínea cerrada o nombre de una línea característica. Excluyente con 'vertices'"),
                    P("vertices", "json", "contorno (TIN o volumen): vértices del contorno en orden, [[x, y], [x, y], ...]: al menos 3 distintos y área no nula; el plugin lo cierra. No hace falta dibujar la polilínea. Excluyente con 'poligono'"),
                    P("tipo", "string", "contorno: en una TIN o de volumen, exterior (por defecto), ocultar o mostrar; en una superficie de corredor, extension_corredor (por defecto), talud_por_linea_base o exterior_poligono"),
                    P("nombre", "string", "contorno: nombre del contorno"),
                    P("contorno", "string", "quitar_contorno: nombre o índice del contorno (ver la respuesta de contorno o listar_superficies)"),
                    P("archivo", "string", "dem y reemplazar_datos: ruta completa, en la PC de Civil 3D, del archivo DEM (GeoTIFF .tif, .dem, .asc...) o del archivo de puntos nuevo; debe existir"),
                    P("sistema_coordenadas", "string", "dem: código del sistema de coordenadas del DEM (opcional)"),
                    P("cota_nula", "number", "dem: cota que el DEM usa para «sin dato», por ejemplo -9999 (opcional)"),
                    P("operacion", "string", "reemplazar_datos, quitar_operacion y activar_operacion: índice de la operación (ver accion=operaciones), su tipo si solo hay una de ese tipo, o el nombre de su archivo, de la superficie pegada o del contorno. En reemplazar_datos, opcional si solo hay una operación con archivo"),
                    P("metodo", "string", "reemplazar_datos: nombre (por defecto: escribe el archivo nuevo en la operación) o quitar_y_anadir (quita la operación, la añade con el archivo nuevo y la devuelve a su índice)"),
                    P("delta", "number", "elevar: metros que sube la superficie; negativo, baja (por ejemplo -0.08). Distinto de 0"),
                    P("activa", "boolean", "activar_operacion (obligatorio): true activa la operación, false la desactiva"),
                    P("simular", "boolean", "Con true devuelve lo que haría sin tocar nada")
                },
                Ejecutar = a =>
                {
                    string accion = SuperficieAcciones.Normalizar(Requerido(a, "accion"));
                    if (accion == SuperficieAcciones.Operaciones) return LeerDefinicionSuperficie(a);
                    return Escritura.Ejecutar(HerramientaSuperficie, a, ctx => EjecutarAccionSuperficie(ctx, a, accion));
                }
            });
        }

        private static object EjecutarAccionSuperficie(Escritura.Contexto ctx, JsonElement a, string accion)
        {
            string nombre = Requerido(a, "superficie").Trim();
            var db = ctx.Db;
            switch (accion)
            {
                case SuperficieAcciones.Pegar:
                    return PegarSuperficie(ctx, nombre, Requerido(a, "origen"));

                case SuperficieAcciones.Crear:
                {
                    string estilo = Str(a, "estilo");
                    ObjectId idEstilo = ObjectId.Null;
                    return Escritura.CrearObjeto(ctx, new Escritura.Creacion
                    {
                        Accion = "Crear la superficie TIN vacía '" + nombre + "'",
                        Antes = tr =>
                        {
                            if (!BuscarSuperficieONull(tr, nombre).IsNull) throw new ArgumentException("Ya existe la superficie '" + nombre + "'. Usa listar_superficies o pasa otro nombre.");
                            if (!string.IsNullOrWhiteSpace(estilo)) idEstilo = BuscarEstiloSuperficie(tr, estilo.Trim());
                            return new Dictionary<string, object> { ["superficie"] = nombre, ["existe"] = false };
                        },
                        Prevision = tr => new Dictionary<string, object> { ["superficie"] = nombre, ["existe"] = true, ["tipo"] = "TIN", ["puntos"] = 0 },
                        Esperado = new Dictionary<string, object> { ["existe"] = true },
                        Crear = tr => idEstilo.IsNull ? Civ.TinSurface.Create(db, nombre) : Civ.TinSurface.Create(nombre, idEstilo),
                        Despues = (tr, id) =>
                        {
                            var su = (CivSurface)tr.GetObject(id, OpenMode.ForRead);
                            return new Dictionary<string, object> { ["superficie"] = su.Name, ["existe"] = !BuscarSuperficieONull(tr, nombre).IsNull, ["tipo"] = TipoSuperficie(su), ["estilo"] = Seguro(() => ((Civ.Entity)su).StyleName, null) };
                        },
                        Extra = () => new { siguiente_paso = "Para un terreno desde un DEM (GeoTIFF de dron...), llama ahora a superficie accion=dem con superficie='" + nombre + "' y archivo = la ruta del DEM. Si no, pégale superficies con accion=pegar, añade roturas con accion=rotura y un contorno exterior con accion=contorno." }
                    });
                }

                case SuperficieAcciones.Rotura:
                {
                    var polilineas = ObjetivosMultiples.LeerNombres(a, "polilineas");   // lista JSON o su texto
                    var lineas = ObjetivosMultiples.LeerNombres(a, "lineas_caracteristicas");
                    if (Tiene(a, "corredor"))
                    {
                        if (polilineas.Count > 0 || lineas.Count > 0) throw new ArgumentException("Con 'corredor' no se pasan 'polilineas' ni 'lineas_caracteristicas': haz dos llamadas.");
                        return RoturasDeCorredor(ctx, a, nombre);
                    }
                    if (polilineas.Count == 0 && lineas.Count == 0)
                        throw new ArgumentException("rotura necesita 'polilineas' (handles de polilíneas 3D), 'lineas_caracteristicas' (nombres) o 'corredor' con 'codigo'.");
                    int n = 0;
                    return CambiarSuperficie(ctx, nombre,
                        (tr, su) =>
                        {
                            if (!(su is Civ.TinSurface tin)) throw new ArgumentException("La superficie '" + su.Name + "' no es TIN (" + su.GetType().Name + "); las líneas de rotura solo se añaden a superficies TIN.");
                            return new Dictionary<string, object> { ["superficie"] = su.Name, ["n_lineas_rotura"] = tin.BreaklinesDefinition.Count, ["esta_desactualizada"] = Desactualizada(su) };
                        },
                        (tr, su) =>
                        {
                            var ids = EntidadesRotura(tr, db, polilineas, lineas);
                            n = ids.Count;
                            foreach (ObjectId id in ids)
                                if (tr.GetObject(id, OpenMode.ForRead) is Polyline || tr.GetObject(id, OpenMode.ForRead) is Polyline2d)
                                    ctx.Avisos.Add("La entidad " + id.Handle + " es una polilínea 2D: como línea de rotura tiene la cota de su elevación, la misma en todos sus vértices.");
                            var e = new Dictionary<string, object> { ["n_lineas_rotura"] = ((Civ.TinSurface)su).BreaklinesDefinition.Count + 1 };
                            if (Desactualizada(su).HasValue) e["esta_desactualizada"] = false;
                            return e;
                        },
                        (tr, su) =>
                        {
                            var tin = (Civ.TinSurface)su;
                            tin.BreaklinesDefinition.AddStandardBreaklines(EntidadesRotura(tr, db, polilineas, lineas), 1.0, 0.0, 0.0, 0.0);
                            tin.Rebuild();
                        },
                        "Añadir " + (polilineas.Count + lineas.Count) + " líneas de rotura estándar a '" + nombre + "' y reconstruir",
                        () => new { entidades = n, comprobar = "cota_superficie en un punto de la rotura: debe dar la cota de la polilínea" });
                }

                case SuperficieAcciones.Contorno:
                {
                    string poligono = Str(a, "poligono"), nombreContorno = Str(a, "nombre");
                    string tipoPedido = Str(a, "tipo");
                    bool conVertices = Tiene(a, "vertices");
                    if (conVertices && !string.IsNullOrWhiteSpace(poligono))
                        throw new ArgumentException("'vertices' y 'poligono' son excluyentes: pasa los vértices del contorno o el handle de una polilínea cerrada, no los dos.");
                    // Una superficie de corredor va por su corredor (lo que hacía agregar_contorno_superficie_corredor)
                    string corredor = null, supCor = null;
                    using (ctx.Simular ? BloquearParaLeer(ctx.Doc) : ctx.Doc.LockDocument())
                    using (var tr = db.TransactionManager.StartTransaction())
                    {
                        var idSu = BuscarSuperficieONull(tr, nombre);
                        (corredor, supCor) = SuperficieDeCorredor(tr, nombre, idSu);
                        tr.Commit();
                    }
                    if (corredor != null)
                    {
                        if (conVertices) throw new ArgumentException("En una superficie de corredor el contorno se elige con 'tipo' (y 'poligono' con exterior_poligono); 'vertices' es para superficies TIN y de volumen TIN.");
                        string tipoCor = SuperficieAcciones.TipoContornoCorredor(tipoPedido);
                        return ContornoSuperficieCorredor(ctx, corredor, supCor, tipoCor, true, poligono, nombreContorno);
                    }
                    var tipo = SuperficieAcciones.TipoContornoTin(tipoPedido);
                    // 1.30.0 (B-5.2): los vértices se validan en el núcleo (3 distintos, área no nula) antes de tocar nada
                    PoligonoContorno vertices = conVertices ? ContornoVertices.Leer(JsonArg(a, "vertices")) : null;
                    if (vertices == null && string.IsNullOrWhiteSpace(poligono))
                        throw new ArgumentException("contorno en una TIN o en una superficie de volumen necesita 'poligono' (el handle de una polilínea cerrada o el nombre de una línea característica) o 'vertices' ([[x, y], ...]).");
                    string desde = vertices != null ? vertices.Puntos.Count + " vértices (área " + N(vertices.Area) + " m²)" : "'" + poligono + "'";
                    ObjectId Poligono(Transaction tr)
                    {
                        if (IntentarHandle(db, poligono, out ObjectId id)) return id;
                        var idFl = BuscarLineaCaracteristica(tr, db, poligono);
                        if (!idFl.IsNull) return idFl;
                        throw new ArgumentException("No se encontró la polilínea '" + poligono + "' (usa el handle hexadecimal o el nombre de una línea característica).");
                    }
                    return CambiarSuperficie(ctx, nombre,
                        (tr, su) =>
                        {
                            if (!AdmiteContornos(su)) throw new ArgumentException("La superficie '" + su.Name + "' es " + su.GetType().Name + ": el contorno por polilínea o por vértices es para superficies TIN y de volumen TIN (o superficies de corredor).");
                            var c = Contornos(su);
                            return new Dictionary<string, object> { ["superficie"] = su.Name, ["n_contornos"] = c.Count, ["contornos"] = c };
                        },
                        (tr, su) =>
                        {
                            if (vertices == null)
                            {
                                var o = tr.GetObject(Poligono(tr), OpenMode.ForRead);
                                if (o is Curve cu && !Seguro(() => cu.Closed, true))
                                    ctx.Avisos.Add("La polilínea " + poligono + " no está cerrada: Civil 3D cierra el contorno uniendo su último vértice con el primero.");
                            }
                            else if (vertices.Quitados > 0)
                                ctx.Avisos.Add("Se quitaron " + vertices.Quitados + " vértices de 'vertices' repetidos o de cierre; el plugin cierra el contorno uniendo el último vértice con el primero.");
                            var actuales = LeerContornos(su);
                            var rotos = SuperficieAcciones.AvisoContornosRotos(actuales);
                            if (rotos != null) ctx.Avisos.Add(rotos);
                            if (vertices == null) ctx.Avisos.Add(SuperficieAcciones.AvisoNoBorrarPoligono(poligono));
                            return new Dictionary<string, object> { ["n_contornos"] = actuales.Count + 1 };
                        },
                        (tr, su) =>
                        {
                            // API .NET: AddBoundaries(entidades | Point2dCollection, mid-ordinate, tipo, no destructivo), por reflexión
                            // como desde la 1.25.0 (por COM falló con un error de tipo). Con 'vertices' se pasa el polígono cerrado
                            // (el primer vértice repetido al final): la sobrecarga de Point2dCollection está en el catálogo (1.30.0).
                            object fuente;
                            if (vertices != null)
                            {
                                var pts = new Autodesk.AutoCAD.Geometry.Point2dCollection();
                                foreach (var p in vertices.Cerrado()) pts.Add(new Autodesk.AutoCAD.Geometry.Point2d(p.X, p.Y));
                                fuente = pts;
                            }
                            else fuente = new ObjectIdCollection { Poligono(tr) };
                            var tipoApi = Enum.Parse(typeof(Autodesk.Civil.SurfaceBoundaryType), tipo.Api, true);
                            // Si una operación anterior está rota (su polilínea se borró), Civil 3D responde «SurfaceException: Failure»:
                            // el error se explica con los contornos que parecen rotos. Se lanza sin InnerException para que el servidor
                            // informe este texto (el servidor da la excepción más interna).
                            object op;
                            try { op = Api.Invocar(su.BoundariesDefinition, new[] { "AddBoundaries" }, fuente, 1.0, tipoApi, true); }
                            catch (Exception ex) when (!(ex is ArgumentException) && !(ex is MissingMethodException))
                            {
                                var r = Raiz(ex);
                                Historial.Registrar("superficie contorno: AddBoundaries falló: " + r);
                                throw new InvalidOperationException(SuperficieAcciones.ErrorContornoRechazado(r.GetType().Name + ": " + r.Message, Seguro(() => LeerContornos(su), new List<ContornoLeido>())));
                            }
                            if (!string.IsNullOrWhiteSpace(nombreContorno) && op != null)
                            {
                                try { Api.Asignar(op, nombreContorno.Trim(), "Name"); }
                                catch (Exception ex) { ctx.Avisos.Add("No se pudo poner el nombre '" + nombreContorno + "' al contorno: " + Raiz(ex).Message); }
                            }
                            su.Rebuild();
                        },
                        "Añadir a '" + nombre + "' un contorno " + tipo.Texto + " desde " + desde + " y reconstruir",
                        () => new
                        {
                            tipo = tipo.Texto,
                            vertices = vertices?.Puntos.Count,
                            area = vertices == null ? null : N(vertices.Area),
                            comprobar = tipo.Api == "Outer" ? "cota_superficie fuera del contorno: no debe haber superficie" : "cota_superficie dentro del contorno"
                        });
                }

                case SuperficieAcciones.QuitarContorno:
                {
                    string cual = Requerido(a, "contorno");
                    int indice = -1;
                    return CambiarSuperficie(ctx, nombre,
                        (tr, su) =>
                        {
                            if (!AdmiteContornos(su)) throw new ArgumentException("quitar_contorno es para superficies TIN y de volumen TIN; '" + su.Name + "' es " + su.GetType().Name + ".");
                            var c = Contornos(su);
                            return new Dictionary<string, object> { ["superficie"] = su.Name, ["n_contornos"] = c.Count, ["contornos"] = c };
                        },
                        (tr, su) =>
                        {
                            var c = Contornos(su);
                            indice = SuperficieAcciones.IndiceContorno(c, cual);
                            var resto = c.Where((x, k) => k != indice).ToList();
                            return new Dictionary<string, object> { ["n_contornos"] = resto.Count, ["contornos"] = resto };
                        },
                        (tr, su) =>
                        {
                            // SurfaceDefinitionBase<T>.RemoveAt(int) (catálogo e InspectC3D, 30/11/2026); el índice es el de Count + indexador
                            su.BoundariesDefinition.RemoveAt(indice);
                            su.Rebuild();
                        },
                        "Quitar el contorno '" + cual + "' de '" + nombre + "' y reconstruir");
                }

                case SuperficieAcciones.Dem:
                    return AnadirDem(ctx, a, nombre);

                case SuperficieAcciones.ReemplazarDatos:
                    return ReemplazarDatosSuperficie(ctx, a, nombre);

                case SuperficieAcciones.Elevar:
                    return ElevarSuperficie(ctx, a, nombre);

                case SuperficieAcciones.QuitarOperacion:
                    return QuitarOperacionSuperficie(ctx, a, nombre);

                case SuperficieAcciones.ActivarOperacion:
                    return ActivarOperacionSuperficie(ctx, a, nombre);
            }
            throw new ArgumentException("accion '" + accion + "' no existe.");
        }

        // ================================================================== 1.30.0: definición de la superficie (B-1.x, B-8.2, B-8.3)

        /// <summary>Las operaciones de la definición o error si no se pueden leer (las acciones que eligen una operación las necesitan).</summary>
        private static List<OperacionSuperficie> OperacionesLegibles(Transaction tr, CivSurface su)
        {
            var ops = LeerOperaciones(tr, su, out bool legibles);
            if (!legibles) throw new InvalidOperationException("No se pueden leer las operaciones de la superficie '" + su.Name + "' (Surface.Operations): no se toca nada.");
            return ops;
        }

        /// <summary>La definición como textos «índice: tipo 'detalle'», lo que se compara antes y después de quitar una operación.</summary>
        private static List<string> TextosOperaciones(IEnumerable<OperacionSuperficie> ops) => ops.Select(Nucleo.OperacionesSuperficie.Describir).ToList();

        /// <summary>Error con una pista si la superficie no existe (dem: el terreno nuevo se crea antes con accion=crear).</summary>
        private static void ExigirSuperficie(Escritura.Contexto ctx, string nombre, string pista)
        {
            bool existe;
            using (ctx.Simular ? BloquearParaLeer(ctx.Doc) : ctx.Doc.LockDocument())
            using (var tr = ctx.Db.TransactionManager.StartTransaction())
            {
                existe = !BuscarSuperficieONull(tr, nombre).IsNull;
                tr.Commit();
            }
            if (!existe) throw new ArgumentException("No existe la superficie '" + nombre + "'. " + pista + " Usa listar_superficies para ver las que hay.");
        }

        /// <summary>
        /// accion=operaciones (B-8.3): la definición de la superficie en orden (Surface.Operations por Count e indexador,
        /// leída con ArbaMcp.Nucleo.OperacionesSuperficie), con los puntos y la extensión. Solo lee: contexto de aplicación
        /// con bloqueo de lectura, sin copia ni entrada de Deshacer.
        /// </summary>
        private static object LeerDefinicionSuperficie(JsonElement a)
        {
            var doc = DocActivo();
            string nombre = Requerido(a, "superficie").Trim();
            using (BloquearParaLeer(doc))
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var su = (CivSurface)tr.GetObject(BuscarSuperficie(tr, nombre), OpenMode.ForRead);
                var ops = LeerOperaciones(tr, su, out bool legibles);
                var avisos = new List<string>();
                if (!legibles) avisos.Add("No se pudieron leer las operaciones de la superficie (Surface.Operations).");
                int ilegibles = ops.Count(o => o.Error != null);
                if (ilegibles > 0) avisos.Add(ilegibles + " operaciones no se pudieron leer enteras: solo se sabe su índice (ver 'error').");
                Dictionary<string, object> extension = null;
                long? puntos = null;
                try { extension = ExtensionDe(su, out long p); puntos = p; }
                catch (Exception ex) { avisos.Add("No se pudo leer la extensión (GetGeneralProperties): " + Raiz(ex).Message); }
                var r = new
                {
                    superficie = su.Name,
                    tipo = TipoSuperficie(su),
                    handle = su.ObjectId.Handle.ToString(),
                    n_operaciones = legibles ? (int?)ops.Count : null,
                    firma = Nucleo.OperacionesSuperficie.Firma(ops),
                    operaciones = ops.Select(o => o.ComoDiccionario()).ToList(),
                    puntos,
                    extension,
                    esta_desactualizada = Seguro(() => Desactualizada(su), null),
                    siguiente_paso = "Para quitar o desactivar una operación usa superficie accion=quitar_operacion o activar_operacion con operacion = su índice; para cambiar el archivo de un DEM o de puntos, accion=reemplazar_datos.",
                    avisos = avisos.Count > 0 ? avisos : null
                };
                tr.Commit();
                return r;
            }
        }

        /// <summary>
        /// accion=dem (B-1.1): añade un archivo DEM a una TIN con TinSurface.DEMFilesDefinition.AddDEMFile (la sobrecarga
        /// según sistema_coordenadas y cota_nula) y la reconstruye. Relee el número de DEM, el último DEM, los puntos y la
        /// extensión. La simulación comprueba el archivo (existe, tamaño, extensión) y que la superficie sea TIN; el número
        /// de puntos solo se sabe al construir.
        /// </summary>
        private static object AnadirDem(Escritura.Contexto ctx, JsonElement a, string nombre)
        {
            var archivo = DatosSuperficie.Comprobar(Requerido(a, "archivo"), Nucleo.OperacionesSuperficie.Dem);
            if (archivo.Aviso != null) ctx.Avisos.Add(archivo.Aviso);
            string sistema = Str(a, "sistema_coordenadas");
            sistema = string.IsNullOrWhiteSpace(sistema) ? null : sistema.Trim();
            double? cotaNula = Tiene(a, "cota_nula") ? Num(a, "cota_nula", double.NaN) : (double?)null;
            var sobrecarga = DatosSuperficie.ElegirSobrecargaDem(sistema, cotaNula);
            ExigirSuperficie(ctx, nombre, "Un terreno nuevo desde un DEM son dos llamadas: superficie accion=crear con superficie='" + nombre + "' y después accion=dem con 'archivo'.");
            long? puntosAntes = null;
            bool primera = true;
            Dictionary<string, object> Leer(Transaction tr, CivSurface su)
            {
                if (!(su is Civ.TinSurface tin)) throw new ArgumentException("La superficie '" + su.Name + "' es " + TipoSuperficie(su) + ": los archivos DEM se añaden a superficies TIN (TinSurface.DEMFilesDefinition). Crea una TIN con superficie accion=crear.");
                var dems = tin.DEMFilesDefinition;
                int n = dems.Count;
                string ultimo = n > 0 ? Seguro(() => Nucleo.OperacionesSuperficie.NombreArchivo(dems[n - 1].DEMFileName), null) : null;
                var d = new Dictionary<string, object> { ["superficie"] = su.Name, ["n_dem"] = n, ["ultimo_dem"] = ultimo };
                long? puntos = null;
                try { d["extension"] = ExtensionDe(su, out long p); puntos = p; }
                catch (Exception ex) { d["extension"] = null; if (!primera) ctx.Avisos.Add("No se pudo leer la extensión después de añadir el DEM (GetGeneralProperties): " + Raiz(ex).Message); }
                d["puntos"] = puntos;
                d["esta_desactualizada"] = Desactualizada(su);
                if (primera) puntosAntes = puntos;
                else if (puntos.HasValue && puntosAntes.HasValue && puntos.Value <= puntosAntes.Value)
                    ctx.Avisos.Add("La superficie no ganó puntos con el DEM (" + puntosAntes + " → " + puntos + "): comprueba que el DEM cubre la zona del dibujo, su sistema de coordenadas ('sistema_coordenadas') y la cota nula ('cota_nula').");
                primera = false;
                return d;
            }
            var respuesta = CambiarSuperficie(ctx, nombre, Leer,
                (tr, su) =>
                {
                    var e = new Dictionary<string, object> { ["n_dem"] = ((Civ.TinSurface)su).DEMFilesDefinition.Count + 1, ["ultimo_dem"] = archivo.Nombre };
                    if (Desactualizada(su).HasValue) e["esta_desactualizada"] = false;
                    if (ctx.Simular) ctx.Avisos.Add("El número de puntos y la extensión solo se saben al construir la superficie: la simulación no lee el DEM (ver 'archivo').");
                    return e;
                },
                (tr, su) =>
                {
                    var defs = ((Civ.TinSurface)su).DEMFilesDefinition;
                    switch (sobrecarga)
                    {
                        case SobrecargaDem.SistemaCoordenadas: defs.AddDEMFile(archivo.Ruta, sistema, cotaNula.HasValue, cotaNula ?? 0.0); break;
                        case SobrecargaDem.CotaNula: defs.AddDEMFile(archivo.Ruta, true, cotaNula.Value); break;
                        default: defs.AddDEMFile(archivo.Ruta); break;
                    }
                    su.Rebuild();
                },
                "Añadir el archivo DEM '" + archivo.Ruta + "' a la superficie TIN '" + nombre + "'"
                    + (sistema != null ? " (sistema de coordenadas " + sistema + ")" : "") + (cotaNula.HasValue ? " (cota nula " + cotaNula.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")" : "") + " y reconstruirla",
                () => new { archivo = archivo.ComoDiccionario(), sistema_coordenadas = sistema, cota_nula = cotaNula, comprobar = "extension_superficie, y cota_superficie en un punto dentro del DEM" });
            return ctx.Simular ? ConExtras(respuesta, new Dictionary<string, object> { ["archivo"] = archivo.ComoDiccionario() }) : respuesta;
        }

        /// <summary>
        /// accion=reemplazar_datos (B-1.2): cambia el archivo de una operación DEM o de archivo de puntos sin recrear la
        /// superficie (los corredores y superficies de volumen que la usan siguen apuntando al mismo objeto). Por defecto
        /// (metodo=nombre) escribe SurfaceOperationAddDEMFile.DEMFileName o SurfaceOperationAddPointFile.PointFileName y
        /// reconstruye; con metodo=quitar_y_anadir quita la operación (Surface.Operations.RemoveAt), la añade con el archivo
        /// nuevo y la configuración de la vieja y la devuelve a su índice con SurfaceOperation.MoveUp. Relectura: la operación
        /// del mismo índice tiene el archivo nuevo, la lista conserva sus tipos y la superficie conserva su handle.
        /// </summary>
        private static object ReemplazarDatosSuperficie(Escritura.Contexto ctx, JsonElement a, string nombre)
        {
            string rutaPedida = Requerido(a, "archivo"), cual = Str(a, "operacion");
            string metodo = DatosSuperficie.Metodo(Str(a, "metodo"));
            var db = ctx.Db;
            ArchivoDatos archivo = null;
            int indice = -1, nAntes = 0;
            string tipoOp = null, handle = null, firmaAntes = null, rutaRelectura = null;
            bool primera = true, nombreNoCambio = false;
            Civ.PointFileFormatCollection formatos = null;

            Dictionary<string, object> Leer(Transaction tr, CivSurface su)
            {
                if (!(su is Civ.TinSurface)) throw new ArgumentException("reemplazar_datos es para superficies TIN; '" + su.Name + "' es " + TipoSuperficie(su) + ".");
                var ops = OperacionesLegibles(tr, su);
                if (primera)
                {
                    indice = Nucleo.OperacionesSuperficie.Resolver(ops, cual, Nucleo.OperacionesSuperficie.TieneArchivo, "la operación con archivo (DEM o archivo de puntos)");
                    tipoOp = ops[indice].Tipo;
                    handle = su.ObjectId.Handle.ToString();
                    nAntes = ops.Count;
                    firmaAntes = Nucleo.OperacionesSuperficie.Firma(ops);
                    archivo = DatosSuperficie.Comprobar(rutaPedida, tipoOp);
                    if (archivo.Aviso != null) ctx.Avisos.Add(archivo.Aviso);
                    if (DatosSuperficie.MismaRuta(ops[indice].Ruta, archivo.Ruta))
                        throw new ArgumentException("La operación " + indice + " ya usa '" + archivo.Ruta + "': no hay nada que reemplazar. Si el archivo cambió en disco, usa reconstruir_superficie.");
                }
                var op = indice < ops.Count ? ops[indice] : null;
                string ruta = DatosSuperficie.NormalizarRuta(op?.Ruta);
                if (!primera) { rutaRelectura = op?.Ruta; if (metodo == DatosSuperficie.MetodoNombre && !DatosSuperficie.MismaRuta(ruta, archivo.Ruta)) nombreNoCambio = true; }
                var d = new Dictionary<string, object>
                {
                    ["superficie"] = su.Name, ["handle"] = su.ObjectId.Handle.ToString(), ["n_operaciones"] = ops.Count,
                    ["firma"] = Nucleo.OperacionesSuperficie.Firma(ops), ["operacion"] = indice, ["tipo_operacion"] = op?.Tipo,
                    ["ruta"] = ruta, ["archivo"] = op?.Archivo
                };
                try { ExtensionDe(su, out long p); d["puntos"] = p; } catch { d["puntos"] = null; }
                d["esta_desactualizada"] = Desactualizada(su);
                primera = false;
                return d;
            }

            try
            {
                return CambiarSuperficie(ctx, nombre, Leer,
                    (tr, su) =>
                    {
                        var e = new Dictionary<string, object>
                        {
                            ["handle"] = handle, ["n_operaciones"] = nAntes, ["firma"] = firmaAntes, ["operacion"] = indice,
                            ["tipo_operacion"] = tipoOp, ["ruta"] = DatosSuperficie.NormalizarRuta(archivo.Ruta), ["archivo"] = archivo.Nombre
                        };
                        if (Desactualizada(su).HasValue) e["esta_desactualizada"] = false;
                        if (ctx.Simular) ctx.Avisos.Add("Los puntos del archivo nuevo solo se saben al reconstruir: la simulación no lo lee (" + archivo.Nombre + ", " + archivo.ComoDiccionario()["megabytes"] + " MB).");
                        return e;
                    },
                    (tr, su) =>
                    {
                        var tin = (Civ.TinSurface)su;
                        var opApi = su.Operations[indice];
                        if (metodo == DatosSuperficie.MetodoNombre)
                        {
                            // DEMFileName y PointFileName son de lectura y escritura en el catálogo; si no toma el valor, error sin cambiar nada
                            string leido;
                            if (opApi is Civ.SurfaceOperationAddDEMFile dem) { dem.DEMFileName = archivo.Ruta; leido = dem.DEMFileName; }
                            else if (opApi is Civ.SurfaceOperationAddPointFile pf) { pf.PointFileName = archivo.Ruta; leido = pf.PointFileName; }
                            else throw new InvalidOperationException("La operación " + indice + " es " + opApi.GetType().Name + ": no es un DEM ni un archivo de puntos. No se toca nada.");
                            if (!DatosSuperficie.MismaRuta(leido, archivo.Ruta))
                            {
                                nombreNoCambio = true;
                                throw new InvalidOperationException(DatosSuperficie.PropuestaQuitarYAnadir(indice, leido, archivo.Ruta) + " La superficie no cambia.");
                            }
                        }
                        else
                        {
                            bool activa = Seguro(() => opApi.Enabled, true);
                            Civ.SurfaceOperation nueva;
                            if (opApi is Civ.SurfaceOperationAddDEMFile dem)
                            {
                                // La configuración de la vieja (sistema de coordenadas y cota nula) se lee antes de quitarla
                                string cs = Seguro(() => dem.CoordinateSystemCode, null);
                                bool usaNula = Seguro(() => dem.UseCustomNullElevation, false);
                                double nula = Seguro(() => dem.CustomeNullElevation, 0.0);
                                su.Operations.RemoveAt(indice);
                                nueva = !string.IsNullOrWhiteSpace(cs) ? tin.DEMFilesDefinition.AddDEMFile(archivo.Ruta, cs, usaNula, nula)
                                      : usaNula ? tin.DEMFilesDefinition.AddDEMFile(archivo.Ruta, true, nula)
                                      : tin.DEMFilesDefinition.AddDEMFile(archivo.Ruta);
                            }
                            else if (opApi is Civ.SurfaceOperationAddPointFile pf)
                            {
                                // El mismo formato que la vieja (FileFormat), buscado por nombre entre los del dibujo; si no aparece, el leído
                                var formatoViejo = pf.FileFormat;
                                string nombreFormato = Seguro(() => formatoViejo?.Name, null);
                                bool ajustada = Seguro(() => pf.UseAdjustedElevation, false);
                                bool transformar = Seguro(() => pf.ShouldTransformPointCoordinates, false);
                                bool expandir = Seguro(() => pf.ShouldExpandCoordinateData, false);
                                formatos = Civ.PointFileFormatCollection.GetPointFileFormats(db);
                                Civ.PointFileFormat formato = null;
                                foreach (Civ.PointFileFormat f in formatos)
                                    if (nombreFormato != null && string.Equals((f.Name ?? "").Trim(), nombreFormato.Trim(), StringComparison.OrdinalIgnoreCase)) { formato = f; break; }
                                formato = formato ?? formatoViejo;
                                if (formato == null) throw new InvalidOperationException("No se pudo leer el formato del archivo de puntos de la operación " + indice + " (SurfaceOperationAddPointFile.FileFormat). No se toca nada.");
                                su.Operations.RemoveAt(indice);
                                nueva = tin.PointFilesDefinition.AddPointFile(archivo.Ruta, formato, ajustada, transformar, expandir);
                            }
                            else throw new InvalidOperationException("La operación " + indice + " es " + opApi.GetType().Name + ": no es un DEM ni un archivo de puntos. No se toca nada.");
                            if (!activa) nueva.Enabled = false;
                            // La añadida queda la última: se sube hasta el índice de la quitada (por verificar en Civil 3D: MoveUp hacia el índice 0)
                            int subidas = DatosSuperficie.SubidasParaVolver(su.Operations.Count, indice);
                            for (int k = 0; k < subidas; k++) nueva.MoveUp();
                        }
                        su.Rebuild();
                    },
                    "Reemplazar el archivo de la operación '" + (string.IsNullOrWhiteSpace(cual) ? "con archivo" : cual) + "' de '" + nombre + "' por '" + rutaPedida + "' ("
                        + (metodo == DatosSuperficie.MetodoNombre ? "cambiando el nombre del archivo en la operación" : "quitando la operación y añadiéndola con el archivo nuevo en el mismo índice") + ") y reconstruir, sin recrear la superficie",
                    () => new { metodo, archivo = archivo.ComoDiccionario(), operacion = indice, handle, mismo_objeto = true, comprobar ="extension_superficie y cota_superficie en un punto: deben salir del archivo nuevo; los corredores que usan la superficie siguen apuntando a ella" });
            }
            catch (InvalidOperationException ex) when (nombreNoCambio && !ex.Message.Contains("metodo=quitar_y_anadir"))
            {
                // La relectura (ya confirmado) sigue con el archivo viejo: se propone el otro método, sin reintentar
                throw new InvalidOperationException(ex.Message + " " + DatosSuperficie.PropuestaQuitarYAnadir(indice, rutaRelectura, archivo?.Ruta ?? rutaPedida));
            }
            finally { try { formatos?.Dispose(); } catch { } }
        }

        /// <summary>
        /// accion=elevar (B-8.2): TinSurface.RaiseSurface(delta) y Rebuild. Verifica una operación «elevar» más con ese delta
        /// (si las operaciones se pueden leer) y la cota mínima y máxima de la superficie desplazadas en delta (±0,001 m).
        /// </summary>
        private static object ElevarSuperficie(Escritura.Contexto ctx, JsonElement a, string nombre)
        {
            double delta = DatosSuperficie.LeerDelta(Tiene(a, "delta") ? Num(a, "delta", double.NaN) : (double?)null);
            double? zMinAntes = null, zMaxAntes = null;
            int? nElevarAntes = null;
            bool primera = true;
            Dictionary<string, object> Leer(Transaction tr, CivSurface su)
            {
                if (!(su is Civ.TinSurface)) throw new ArgumentException("elevar es para superficies TIN (TinSurface.RaiseSurface); '" + su.Name + "' es " + TipoSuperficie(su) + ".");
                var ops = LeerOperaciones(tr, su, out bool legibles);
                var elevaciones = ops.Where(o => o.Tipo == Nucleo.OperacionesSuperficie.Elevar).ToList();
                var p = su.GetGeneralProperties();
                long puntos = Convert.ToInt64(p.NumberOfPoints);
                double zMin = p.MinimumElevation, zMax = p.MaximumElevation;
                var d = new Dictionary<string, object>
                {
                    ["superficie"] = su.Name,
                    ["n_elevar"] = legibles ? (int?)elevaciones.Count : null,
                    ["ultimo_delta"] = elevaciones.LastOrDefault()?.Delta,
                    ["puntos"] = puntos,
                    ["cota_minima"] = N(zMin),
                    ["cota_maxima"] = N(zMax),
                    ["esta_desactualizada"] = Desactualizada(su)
                };
                if (primera)
                {
                    if (puntos == 0) throw new ArgumentException("La superficie '" + su.Name + "' no tiene puntos (¿sin construir? usa reconstruir_superficie): no hay nada que elevar.");
                    // Desactualizada, sus cotas de ahora no son las de la definición y la comprobación de después fallaría sin motivo
                    if (Desactualizada(su) == true) throw new ArgumentException("La superficie '" + su.Name + "' está desactualizada: reconstrúyela antes con reconstruir_superficie para que la comprobación de las cotas sea válida. No se toca nada.");
                    zMinAntes = zMin; zMaxAntes = zMax;
                    nElevarAntes = legibles ? elevaciones.Count : (int?)null;
                    if (!legibles) ctx.Avisos.Add("No se pueden leer las operaciones de la superficie (Surface.Operations): solo se comprueban las cotas.");
                }
                else d["cotas_desplazadas"] = DatosSuperficie.CotasDesplazadas(zMinAntes, zMaxAntes, zMin, zMax, delta);
                primera = false;
                return d;
            }
            return CambiarSuperficie(ctx, nombre, Leer,
                (tr, su) =>
                {
                    var e = new Dictionary<string, object>();
                    if (nElevarAntes.HasValue) { e["n_elevar"] = nElevarAntes.Value + 1; e["ultimo_delta"] = delta; }
                    // En la simulación, las cotas previstas; en la escritura, la comprobación con tolerancia (Verificacion compara con 1e-6)
                    if (ctx.Simular) { e["cota_minima"] = N(zMinAntes.Value + delta); e["cota_maxima"] = N(zMaxAntes.Value + delta); }
                    else e["cotas_desplazadas"] = true;
                    if (Desactualizada(su).HasValue) e["esta_desactualizada"] = false;
                    return e;
                },
                (tr, su) => { ((Civ.TinSurface)su).RaiseSurface(delta); su.Rebuild(); },
                (delta > 0 ? "Elevar" : "Bajar") + " la superficie '" + nombre + "' " + DatosSuperficie.TextoDelta(delta) + " (TinSurface.RaiseSurface) y reconstruirla",
                () => new { delta, tolerancia_cotas = DatosSuperficie.ToleranciaCotas, comprobar = "cota_superficie en un punto: debe dar " + DatosSuperficie.TextoDelta(delta) + " respecto a antes" });
        }

        /// <summary>
        /// accion=quitar_operacion (B-8.3): quita una operación de la definición (Surface.Operations.RemoveAt) y reconstruye.
        /// La relectura debe dar la lista de antes sin esa operación (OperacionesSuperficie.SinOperacion). La operación que une
        /// una superficie a su corredor no se quita.
        /// </summary>
        private static object QuitarOperacionSuperficie(Escritura.Contexto ctx, JsonElement a, string nombre)
        {
            string cual = Requerido(a, "operacion");
            int indice = -1;
            string quitada = null;
            List<OperacionSuperficie> previstas = null;
            bool primera = true;
            Dictionary<string, object> Leer(Transaction tr, CivSurface su)
            {
                var ops = OperacionesLegibles(tr, su);
                if (primera)
                {
                    indice = Nucleo.OperacionesSuperficie.Resolver(ops, cual);
                    DatosSuperficie.ComprobarQuitable(ops[indice]);
                    quitada = Nucleo.OperacionesSuperficie.Describir(ops[indice]);
                    previstas = Nucleo.OperacionesSuperficie.SinOperacion(ops, indice);
                    string aviso = DatosSuperficie.AvisoQuitar(ops[indice]);
                    if (aviso != null) ctx.Avisos.Add(aviso);
                    primera = false;
                }
                return new Dictionary<string, object>
                {
                    ["superficie"] = su.Name, ["n_operaciones"] = ops.Count, ["firma"] = Nucleo.OperacionesSuperficie.Firma(ops),
                    ["operaciones"] = TextosOperaciones(ops), ["esta_desactualizada"] = Desactualizada(su)
                };
            }
            return CambiarSuperficie(ctx, nombre, Leer,
                (tr, su) =>
                {
                    var e = new Dictionary<string, object>
                    {
                        ["n_operaciones"] = previstas.Count, ["firma"] = Nucleo.OperacionesSuperficie.Firma(previstas), ["operaciones"] = TextosOperaciones(previstas)
                    };
                    if (Desactualizada(su).HasValue) e["esta_desactualizada"] = false;
                    return e;
                },
                (tr, su) => { su.Operations.RemoveAt(indice); su.Rebuild(); },
                "Quitar la operación '" + cual + "' de la definición de '" + nombre + "' y reconstruir",
                () => new { quitada, comprobar = "superficie accion=operaciones y extension_superficie" });
        }

        /// <summary>
        /// accion=activar_operacion: SurfaceOperation.Enabled = activa en la operación elegida y Rebuild; verifica que se lee
        /// el valor nuevo. La operación que une una superficie a su corredor no se desactiva.
        /// </summary>
        private static object ActivarOperacionSuperficie(Escritura.Contexto ctx, JsonElement a, string nombre)
        {
            string cual = Requerido(a, "operacion");
            if (!Tiene(a, "activa")) throw new ArgumentException("Falta el parámetro obligatorio 'activa': true para activar la operación, false para desactivarla.");
            bool activa = Bool(a, "activa", true);
            int indice = -1;
            bool primera = true;
            Dictionary<string, object> Leer(Transaction tr, CivSurface su)
            {
                var ops = OperacionesLegibles(tr, su);
                if (primera)
                {
                    indice = Nucleo.OperacionesSuperficie.Resolver(ops, cual);
                    if (!activa) DatosSuperficie.ComprobarQuitable(ops[indice], desactivar: true);
                    if (ops[indice].Activa == activa) ctx.Avisos.Add("La operación " + indice + " ya estaba " + (activa ? "activa" : "desactivada") + ": solo se reconstruye la superficie.");
                    primera = false;
                }
                var op = indice < ops.Count ? ops[indice] : null;
                return new Dictionary<string, object>
                {
                    ["superficie"] = su.Name, ["n_operaciones"] = ops.Count, ["operacion"] = indice,
                    ["descripcion"] = Nucleo.OperacionesSuperficie.Describir(op), ["activa"] = op?.Activa, ["esta_desactualizada"] = Desactualizada(su)
                };
            }
            int nOps = 0;
            return CambiarSuperficie(ctx, nombre,
                (tr, su) => { var d = Leer(tr, su); nOps = (int)d["n_operaciones"]; return d; },
                (tr, su) =>
                {
                    var e = new Dictionary<string, object> { ["activa"] = activa, ["n_operaciones"] = nOps, ["operacion"] = indice };
                    if (Desactualizada(su).HasValue) e["esta_desactualizada"] = false;
                    return e;
                },
                (tr, su) => { su.Operations[indice].Enabled = activa; su.Rebuild(); },
                (activa ? "Activar" : "Desactivar") + " la operación '" + cual + "' de '" + nombre + "' y reconstruir",
                () => new { comprobar = "superficie accion=operaciones: la operación debe salir con activa = " + (activa ? "true" : "false") });
        }
    }
}
