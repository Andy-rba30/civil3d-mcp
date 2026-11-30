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
    /// </summary>
    public static partial class Herramientas
    {
        private const string HerramientaSuperficie = "superficie";

        /// <summary>
        /// Contornos de la definición de una TIN, con su nombre, tipo y vértices (cada lectura en su try). En Civil 3D 2027
        /// BoundariesDefinition (SurfaceDefinitionBase&lt;SurfaceOperationAddBoundary&gt;) no es enumerable: recorrerla con
        /// foreach daba una lista vacía (uso real de la 1.25.0, 30/11/2026). Se lee con Count y el indexador, como
        /// listar_superficies. Un contorno cuya lectura falla o sin vértices se marca como posiblemente roto.
        /// </summary>
        private static List<ContornoLeido> LeerContornosTin(Civ.TinSurface tin)
        {
            var l = new List<ContornoLeido>();
            var defs = tin.BoundariesDefinition;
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

        /// <summary>Textos de los contornos de una TIN («Nombre [Tipo]», con la marca de posiblemente roto).</summary>
        private static List<string> ContornosTin(Civ.TinSurface tin) => LeerContornosTin(tin).Select(SuperficieAcciones.Describir).ToList();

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
                Descripcion = "Acciones sobre superficies (1.25.0; absorbe pegar_superficie, agregar_linea_rotura_superficie y agregar_contorno_superficie_corredor). accion = 'crear' (superficie, estilo: TIN VACÍA, TinSurface.Create sin datos, para pegarle otras o añadirle roturas; error si el nombre existe), 'pegar' (superficie = destino TIN, origen: TinSurface.PasteSurface y reconstruir; si ya estaba pegada, solo reconstruye; el pegado se reconoce leyendo cada operación entera; confirma con cota_superficie), 'rotura' (superficie TIN; polilineas: handles de polilíneas 3D, o lineas_caracteristicas: nombres; o corredor con codigo o superficie_corredor, como antes: BreaklinesDefinition.AddStandardBreaklines), 'contorno' (superficie; en una TIN: poligono = handle de una polilínea cerrada o nombre de una línea característica, tipo exterior (por defecto), ocultar o mostrar, BoundariesDefinition.AddBoundaries; en una superficie de corredor: tipo extension_corredor, talud_por_linea_base o exterior_poligono) y 'quitar_contorno' (superficie TIN, contorno = nombre o índice de la lista). Todas: simular, copia, una entrada de Deshacer, relectura (número de roturas o de contornos) y reconstrucción.",
                Parametros =
                {
                    P("accion", "string", "crear, pegar, rotura, contorno o quitar_contorno", true),
                    P("superficie", "string", "Superficie sobre la que se actúa (en crear, el nombre de la nueva; en pegar, la de destino)", true),
                    P("origen", "string", "pegar: superficie que se pega"),
                    P("estilo", "string", "crear: estilo de superficie (por defecto el del dibujo)"),
                    P("polilineas", "json", "rotura: lista de handles de polilíneas 3D, por ejemplo [\"2A3F\", \"2A40\"]"),
                    P("lineas_caracteristicas", "json", "rotura: lista de nombres (o handles) de líneas características"),
                    P("corredor", "string", "rotura: corredor del que tomar las líneas características por código"),
                    P("codigo", "string", "rotura con corredor: código(s) de punto separados por ';' (Crown;ETW...)"),
                    P("superficie_corredor", "string", "rotura con corredor: superficie del corredor cuyos códigos de punto se usan (si no se da 'codigo')"),
                    P("poligono", "string", "contorno: handle de la polilínea cerrada o nombre de una línea característica"),
                    P("tipo", "string", "contorno: en una TIN, exterior (por defecto), ocultar o mostrar; en una superficie de corredor, extension_corredor (por defecto), talud_por_linea_base o exterior_poligono"),
                    P("nombre", "string", "contorno: nombre del contorno"),
                    P("contorno", "string", "quitar_contorno: nombre o índice del contorno (ver la respuesta de contorno o listar_superficies)"),
                    P("simular", "boolean", "Con true devuelve lo que haría sin tocar nada")
                },
                Ejecutar = a =>
                {
                    string accion = SuperficieAcciones.Normalizar(Requerido(a, "accion"));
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
                        Extra = () => new { siguiente_paso = "Pégale superficies con superficie accion=pegar, añade roturas con accion=rotura y un contorno exterior con accion=contorno." }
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
                        string tipoCor = SuperficieAcciones.TipoContornoCorredor(tipoPedido);
                        return ContornoSuperficieCorredor(ctx, corredor, supCor, tipoCor, true, poligono, nombreContorno);
                    }
                    var tipo = SuperficieAcciones.TipoContornoTin(tipoPedido);
                    if (string.IsNullOrWhiteSpace(poligono)) throw new ArgumentException("contorno en una TIN necesita 'poligono': el handle de una polilínea cerrada o el nombre de una línea característica.");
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
                            if (!(su is Civ.TinSurface tin)) throw new ArgumentException("La superficie '" + su.Name + "' es " + su.GetType().Name + ": el contorno por polilínea es para TIN (o superficies de corredor).");
                            var c = ContornosTin(tin);
                            return new Dictionary<string, object> { ["superficie"] = su.Name, ["n_contornos"] = c.Count, ["contornos"] = c };
                        },
                        (tr, su) =>
                        {
                            var o = tr.GetObject(Poligono(tr), OpenMode.ForRead);
                            if (o is Curve cu && !Seguro(() => cu.Closed, true))
                                ctx.Avisos.Add("La polilínea " + poligono + " no está cerrada: Civil 3D cierra el contorno uniendo su último vértice con el primero.");
                            var actuales = LeerContornosTin((Civ.TinSurface)su);
                            var rotos = SuperficieAcciones.AvisoContornosRotos(actuales);
                            if (rotos != null) ctx.Avisos.Add(rotos);
                            ctx.Avisos.Add(SuperficieAcciones.AvisoNoBorrarPoligono(poligono));
                            return new Dictionary<string, object> { ["n_contornos"] = actuales.Count + 1 };
                        },
                        (tr, su) =>
                        {
                            var tin = (Civ.TinSurface)su;
                            var ids = new ObjectIdCollection { Poligono(tr) };
                            var tipoApi = Enum.Parse(typeof(Autodesk.Civil.SurfaceBoundaryType), tipo.Api, true);
                            // API .NET: AddBoundaries(entidades, mid-ordinate, tipo, no destructivo). Por COM falló con un error de tipo.
                            // Si una operación anterior está rota (su polilínea se borró), Civil 3D responde «SurfaceException: Failure»:
                            // el error se explica con los contornos que parecen rotos. Se lanza sin InnerException para que el servidor
                            // informe este texto (el servidor da la excepción más interna).
                            object op;
                            try { op = Api.Invocar(tin.BoundariesDefinition, new[] { "AddBoundaries" }, ids, 1.0, tipoApi, true); }
                            catch (Exception ex) when (!(ex is ArgumentException) && !(ex is MissingMethodException))
                            {
                                var r = Raiz(ex);
                                Historial.Registrar("superficie contorno: AddBoundaries falló: " + r);
                                throw new InvalidOperationException(SuperficieAcciones.ErrorContornoRechazado(r.GetType().Name + ": " + r.Message, Seguro(() => LeerContornosTin(tin), new List<ContornoLeido>())));
                            }
                            if (!string.IsNullOrWhiteSpace(nombreContorno) && op != null)
                            {
                                try { Api.Asignar(op, nombreContorno.Trim(), "Name"); }
                                catch (Exception ex) { ctx.Avisos.Add("No se pudo poner el nombre '" + nombreContorno + "' al contorno: " + Raiz(ex).Message); }
                            }
                            tin.Rebuild();
                        },
                        "Añadir a '" + nombre + "' un contorno " + tipo.Texto + " desde '" + poligono + "' y reconstruir",
                        () => new { tipo = tipo.Texto, comprobar = tipo.Api == "Outer" ? "cota_superficie fuera del contorno: no debe haber superficie" : "cota_superficie dentro del contorno" });
                }

                case SuperficieAcciones.QuitarContorno:
                {
                    string cual = Requerido(a, "contorno");
                    int indice = -1;
                    return CambiarSuperficie(ctx, nombre,
                        (tr, su) =>
                        {
                            if (!(su is Civ.TinSurface tin)) throw new ArgumentException("quitar_contorno es para superficies TIN; '" + su.Name + "' es " + su.GetType().Name + ".");
                            var c = ContornosTin(tin);
                            return new Dictionary<string, object> { ["superficie"] = su.Name, ["n_contornos"] = c.Count, ["contornos"] = c };
                        },
                        (tr, su) =>
                        {
                            var c = ContornosTin((Civ.TinSurface)su);
                            indice = SuperficieAcciones.IndiceContorno(c, cual);
                            var resto = c.Where((x, k) => k != indice).ToList();
                            return new Dictionary<string, object> { ["n_contornos"] = resto.Count, ["contornos"] = resto };
                        },
                        (tr, su) =>
                        {
                            // SurfaceDefinitionBase<T>.RemoveAt(int) (catálogo e InspectC3D, 30/11/2026); el índice es el de Count + indexador
                            ((Civ.TinSurface)su).BoundariesDefinition.RemoveAt(indice);
                            su.Rebuild();
                        },
                        "Quitar el contorno '" + cual + "' de '" + nombre + "' y reconstruir");
                }
            }
            throw new ArgumentException("accion '" + accion + "' no existe.");
        }
    }
}
