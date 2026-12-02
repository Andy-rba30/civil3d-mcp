using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using ArbaMcp.Nucleo;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.ApplicationServices;
using CivAlignment = Autodesk.Civil.DatabaseServices.Alignment;
using CivProfile = Autodesk.Civil.DatabaseServices.Profile;
using Civ = Autodesk.Civil.DatabaseServices;

namespace ArbaMcp
{
    /// <summary>
    /// 1.25.0 (bloque D, P§1 y P§2): editar_alineamiento (prolongar, recortar, unir, borrar, renombrar, reemplazar) y
    /// editar_rasante (añadir, quitar o mover un PVI, cambiar una longitud de curva, reemplazar la lista, reproyectar en
    /// otro eje y renombrar). Una rasante nunca se edita en su sitio (ver ArbaMcp.Nucleo.EdicionEjes): se crea otra con la
    /// lista nueva (el mismo cálculo que crear_rasante), se copian estilo y capa, las líneas base que usaban la vieja pasan a
    /// la nueva (Baseline.SetAlignmentAndProfile), se borra la vieja y la nueva toma su nombre, todo en una entrada de
    /// Deshacer. Nunca se escribe ProfilePVI.Station (abrió un cuadro modal que colgó Civil 3D, obra del 28/11/2026).
    /// </summary>
    public static partial class Herramientas
    {
        private const string HerramientaEditarAlineamiento = "editar_alineamiento";
        private const string HerramientaEditarRasante = "editar_rasante";

        // ------------------------------------------------------------------ comunes
        /// <summary>Corredores cuya línea base usa el eje (o, con idPerfil, ese perfil): "corredor / línea base".</summary>
        private static List<string> LineasBaseQueUsan(Transaction tr, ObjectId idAl, ObjectId idPerfil)
        {
            var l = new List<string>();
            foreach (ObjectId idCor in CivilApplication.ActiveDocument.CorridorCollection)
            {
                if (!(tr.GetObject(idCor, OpenMode.ForRead) is Civ.Corridor cor)) continue;
                foreach (Civ.Baseline bl in cor.Baselines)
                {
                    bool usa = idPerfil.IsNull ? Seguro(() => bl.AlignmentId, ObjectId.Null) == idAl : Seguro(() => bl.ProfileId, ObjectId.Null) == idPerfil;
                    if (usa) l.Add(cor.Name + " / " + bl.Name);
                }
            }
            return l;
        }

        /// <summary>PVI de un perfil con la longitud de la curva vertical que contiene a cada uno (como listar_pvis).</summary>
        private static List<PviEditable> PvisEditables(CivProfile pr)
        {
            var curvas = new List<(double ini, double fin)>();
            foreach (Civ.ProfileEntity ent in pr.Entities)
                if (ent.EntityType.ToString().IndexOf("Tangent", StringComparison.OrdinalIgnoreCase) < 0) curvas.Add((ent.StartStation, ent.EndStation));
            var l = new List<PviEditable>();
            foreach (Civ.ProfilePVI pvi in pr.PVIs)
            {
                double s = pvi.RawStation;
                var c = curvas.FirstOrDefault(x => s > x.ini + 1e-4 && s < x.fin - 1e-4);
                l.Add(new PviEditable { Progresiva = s, Cota = pvi.Elevation, LongitudCurva = c.fin > c.ini ? c.fin - c.ini : 0 });
            }
            return l.OrderBy(p => p.Progresiva).ToList();
        }

        /// <summary>Crea una rasante de composición con el plan (lo mismo que crear_rasante): AddPVI y una curva por PVI con curva.</summary>
        private static ObjectId ConstruirRasante(Transaction tr, string nombre, ObjectId idAl, ObjectId idCapa, ObjectId idEstilo, ObjectId idEtiquetas, PlanRasante plan, string tipoCurva)
        {
            ObjectId id = CivProfile.CreateByLayout(nombre, idAl, idCapa, idEstilo, idEtiquetas);
            if (id.IsNull) throw new InvalidOperationException("Profile.CreateByLayout no devolvió la rasante '" + nombre + "'. Nada queda escrito.");
            RellenarRasante((CivProfile)tr.GetObject(id, OpenMode.ForWrite), plan, tipoCurva);   // 1.26.0: el relleno, común con mismo_objeto
            return id;
        }

        /// <summary>
        /// Crea un eje desde vértices (los PI) con una curva por PI del plan: una polilínea temporal en el espacio modelo,
        /// Alignment.Create con PolylineOptions (el camino validado de crear_alineamiento_desde_polilinea) y AddFreeCurve; la
        /// polilínea temporal se borra en la misma transacción. Desde 1.25.0 lo usan crear_alineamiento_desde_polilinea con
        /// 'vertices' (sin dibujar antes una polilínea con _.PLINE, que con OSNAPCOORD = 2 podía moverse) y editar_alineamiento
        /// (reemplazar).
        /// </summary>
        private static ObjectId CrearEjeDesdeVertices(Transaction tr, Database db, string nombre, PlanAlineamiento plan, ObjectId idSitio, ObjectId idCapa, ObjectId idEstilo, ObjectId idEtiquetas)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
            var pl = new Polyline();
            for (int i = 0; i < plan.Vertices.Count; i++) pl.AddVertexAt(i, new Point2d(plan.Vertices[i].X, plan.Vertices[i].Y), 0, 0, 0);
            ObjectId idPl = ms.AppendEntity(pl);
            tr.AddNewlyCreatedDBObject(pl, true);
            var id = CrearEjeDesdePolilinea(tr, nombre, idPl, plan, idSitio, idCapa, idEstilo, idEtiquetas);
            pl.Erase();
            return id;
        }

        /// <summary>Alignment.Create desde una polilínea de tangentes y una curva libre por PI del plan (el cuerpo de crear_alineamiento_desde_polilinea).</summary>
        private static ObjectId CrearEjeDesdePolilinea(Transaction tr, string nombre, ObjectId idPolilinea, PlanAlineamiento plan, ObjectId idSitio, ObjectId idCapa, ObjectId idEstilo, ObjectId idEtiquetas)
        {
            var opciones = new Civ.PolylineOptions { PlineId = idPolilinea, AddCurvesBetweenTangents = false, EraseExistingEntities = false };
            ObjectId id = CivAlignment.Create(CivilApplication.ActiveDocument, opciones, nombre, idSitio, idCapa, idEstilo, idEtiquetas);
            if (id.IsNull) return id;
            var al = (CivAlignment)tr.GetObject(id, OpenMode.ForWrite);
            var entidades = al.Entities;
            var idsTangentes = new List<int>();
            for (int i = 0; i < entidades.Count; i++)
            {
                var e = entidades.GetEntityByOrder(i);
                if (!(e is Civ.AlignmentLine)) throw new InvalidOperationException("Civil 3D creó una entidad " + e.GetType().Name + " (orden " + i + ") en vez de una tangente; nada queda escrito.");
                idsTangentes.Add(e.EntityId);
            }
            if (idsTangentes.Count != plan.Tramos.Count)
                throw new InvalidOperationException("Civil 3D creó " + idsTangentes.Count + " tangentes y se esperaban " + plan.Tramos.Count + "; nada queda escrito.");
            AnadirCurvasDelPlan(entidades, idsTangentes, plan);   // 1.26.0: AddFreeCurve o, con espirales, AddFreeSCS
            return id;
        }

        /// <summary>Revisión: avisa si el eje o sus perfiles son objetivo de algún corredor (se perderían al borrarlos).</summary>
        private static void AvisarObjetivosQueSePierden(Transaction tr, CivAlignment al, List<string> avisos)
        {
            var ids = new List<ObjectId> { al.ObjectId };
            foreach (ObjectId p in al.GetProfileIds()) ids.Add(p);
            var usan = CorredoresQueApuntanA(tr, ids);
            if (usan.Count > 0) avisos.Add("El eje o sus perfiles son objetivo en los corredores " + string.Join(", ", usan) + ": esos objetivos se pierden. Reasígnalos después con asignar_objetivos y reconstruye.");
        }

        private static Dictionary<string, object> EstadoEje(Transaction tr, CivAlignment al) => new Dictionary<string, object>
        {
            ["alineamiento"] = al.Name,
            ["existe"] = true,
            ["longitud"] = N(al.Length),
            ["progresiva_final"] = N(al.EndingStation),
            ["numero_entidades"] = al.Entities.Count,
            ["numero_curvas"] = CurvasDelAlineamiento(al).Count,
            ["perfiles"] = al.GetProfileIds().Cast<ObjectId>().Select(id => NombreDe(tr, id)).ToList()
        };

        // ------------------------------------------------------------------ registro
        private static void RegistrarEdicionEjes()
        {
            Registrar(new Herramienta
            {
                Nombre = HerramientaEditarAlineamiento,
                Descripcion = "Edita un eje existente (1.25.0). accion = 'prolongar' (longitud: alarga la última tangente con AlignmentEntityCollection.AddFixedLine(última, longitud), colineal; Civil 3D deja un PI de deflexión 0), 'recortar' (longitud: acorta la última tangente, AlignmentLine.Length), 'unir' (punto [x, y] o con = otro eje, cuyo inicio es el punto; radio opcional: una tangente nueva desde el final del eje hasta el punto y, con radio, una curva libre entre la última tangente y la nueva, con el radio exacto), 'borrar' (confirmar = el nombre del eje; borra también sus perfiles y vistas; error si una línea base de corredor lo usa; avisa de sus bordes), 'renombrar' (nombre) y 'reemplazar' (vertices [[x, y], ...] o handle/capa de una polilínea, radio y radios_por_pi y, desde 1.26.0, clotoides con longitud_espiral, parametro_a o espiral_entrada/espiral_salida por PI, como crear_alineamiento_desde_polilinea; confirmar = el nombre: crea el eje nuevo con el mismo estilo, capa y conjunto de etiquetas, reproyecta sus rasantes (reproyectar_rasantes, por defecto true, como editar_rasante reproyectar), borra el viejo y le pone su nombre; error si una línea base lo usa). Todas: simular, copia, una entrada de Deshacer y relectura (longitud, entidades, curvas, perfiles). Después revisa con listar_pis; los bordes y las vistas de perfil del eje viejo hay que rehacerlos.",
                Parametros =
                {
                    P("accion", "string", "prolongar, recortar, unir, borrar, renombrar o reemplazar", true),
                    P("alineamiento", "string", "Nombre del eje (ver listar_alineamientos)", true),
                    P("longitud", "number", "prolongar / recortar: metros que se alarga o se acorta la última tangente"),
                    P("extremo", "string", "prolongar / recortar: por ahora solo 'fin' (por defecto)"),
                    P("punto", "json", "unir: punto [x, y] hasta el que sigue el eje"),
                    P("con", "string", "unir: otro eje; el punto es su inicio"),
                    P("radio", "number", "unir: radio de la curva entre la última tangente y la nueva (sin él, un quiebre); reemplazar: radio por defecto en cada PI"),
                    P("nombre", "string", "renombrar: nombre nuevo"),
                    P("confirmar", "string", "borrar / reemplazar: el nombre del eje, como confirmación explícita del usuario"),
                    P("vertices", "json", "reemplazar: los PI [[x, y], ...] del eje nuevo (o 'handle'/'capa' de una polilínea)"),
                    P("handle", "string", "reemplazar: polilínea de tangentes del eje nuevo"),
                    P("capa", "string", "reemplazar: capa con una sola polilínea de tangentes"),
                    P("radios_por_pi", "json", "reemplazar: radios distintos por PI, como en crear_alineamiento_desde_polilinea (desde 1.26.0 con 'espiral_entrada' y 'espiral_salida' en los objetos)"),
                    P("longitud_espiral", "number", "reemplazar (1.26.0): longitud en m de las clotoides de entrada y de salida de todas las curvas, como en crear_alineamiento_desde_polilinea. Excluyente con 'parametro_a'"),
                    P("parametro_a", "number", "reemplazar (1.26.0): parámetro A de las clotoides de todas las curvas (L = A²/R en cada PI). Excluyente con 'longitud_espiral'"),
                    P("reproyectar_rasantes", "boolean", "reemplazar: pasar las rasantes (FG) del eje viejo al nuevo por su posición en planta (por defecto true)"),
                    P("simular", "boolean", "Con true devuelve lo que haría sin tocar nada")
                },
                Ejecutar = a =>
                {
                    string accion = EdicionEjes.NormalizarAccion(Requerido(a, "accion"), EdicionEjes.AccionesAlineamiento, HerramientaEditarAlineamiento);
                    return Escritura.Ejecutar(HerramientaEditarAlineamiento, a, ctx => EditarAlineamiento(ctx, a, accion));
                }
            });

            Registrar(new Herramienta
            {
                Nombre = HerramientaEditarRasante,
                Descripcion = "Edita una rasante (perfil de diseño) existente (1.25.0) sin tocar sus PVI en su sitio: calcula la lista nueva, crea otra rasante con ella (el mismo cálculo que crear_rasante: pendientes, A, K, si cada curva cabe), copia estilo y capa, pasa a la nueva las líneas base de corredor que usaban la vieja (Baseline.SetAlignmentAndProfile), borra la vieja y la nueva toma su nombre, en UNA entrada de Deshacer (nunca escribe ProfilePVI.Station). accion = 'anadir_pvi' (progresiva, cota, longitud_curva), 'quitar_pvi' (progresiva; no los extremos), 'mover_pvi' (progresiva; nueva_progresiva y/o cota), 'longitud_curva' (progresiva, longitud; 0 = quiebre), 'reemplazar' (pvis: la lista entera, como en crear_rasante), 'reproyectar' (alineamiento_nuevo: pasa los PVI al eje nuevo por su posición en planta; la vieja se queda en su eje; avisa de los PVI que caen fuera y de los tramos nuevos sin PVI) y 'renombrar' (nombre). Con simular=true devuelve los PVI antes y después, tramos y curvas. Desde 1.26.0, mismo_objeto=true (en anadir_pvi, quitar_pvi, mover_pvi, longitud_curva y reemplazar) reescribe el MISMO perfil en vez de crear otro: vacía sus entidades (ProfileEntityCollection.Clear; metodo='remove_at' las quita una a una) y pone los PVI y las curvas como crear_rasante; el handle no cambia, así que los objetivos de elevación y las líneas base siguen apuntando a él. Úsalo cuando el perfil es objetivo de un corredor y para los perfiles de diseño que no son FG (bordillo de retorno de una intersección, niveles ajustados de una glorieta), que sin él dan error; los de terreno (EG) nunca se editan. Admite muchos PVI sin curva (una tangente cada 1 m). La relectura exige el mismo handle, los PVI ±0,001 y las curvas ±0,01.",
                Parametros =
                {
                    P("accion", "string", "anadir_pvi, quitar_pvi, mover_pvi, longitud_curva, reemplazar, reproyectar o renombrar", true),
                    P("alineamiento", "string", "Eje de la rasante", true),
                    P("perfil", "string", "Nombre de la rasante (ver listar_perfiles)", true),
                    P("progresiva", "number", "PVI sobre el que se actúa (±0,01) o, en anadir_pvi, la del PVI nuevo"),
                    P("cota", "number", "anadir_pvi / mover_pvi: cota del PVI"),
                    P("nueva_progresiva", "number", "mover_pvi: progresiva nueva"),
                    P("longitud_curva", "number", "anadir_pvi: longitud de la curva del PVI nuevo (0 o sin ella = quiebre)"),
                    P("longitud", "number", "longitud_curva: longitud nueva de la curva (0 = quiebre)"),
                    P("pvis", "json", "reemplazar: lista entera [{\"progresiva\": n, \"cota\": n, \"longitud_curva\": n}], como en crear_rasante"),
                    P("tipo_curva", "string", "'parabola_simetrica' (por defecto) o 'circular'"),
                    P("alineamiento_nuevo", "string", "reproyectar: eje al que se pasa la rasante (con el mismo nombre; no debe tener ya un perfil así)"),
                    P("desplazamiento_maximo", "number", "reproyectar: aviso si un PVI queda a más de estos metros del eje nuevo (por defecto 10)"),
                    P("nombre", "string", "renombrar: nombre nuevo"),
                    P("mismo_objeto", "boolean", "anadir_pvi, quitar_pvi, mover_pvi, longitud_curva y reemplazar: con true reescribe el mismo perfil (mismo handle; los objetivos y las líneas base siguen apuntando a él) en vez de crear otro. Obligatorio en los perfiles de diseño que no son FG (bordillo de retorno, niveles ajustados). Por defecto false"),
                    P("metodo", "string", "mismo_objeto: cómo se vacía el perfil antes de reescribirlo: 'clear' (ProfileEntityCollection.Clear, por defecto) o 'remove_at' (quita las entidades una a una desde la última; plan B si clear falla)"),
                    P("simular", "boolean", "Con true devuelve lo que haría sin tocar nada")
                },
                Ejecutar = a =>
                {
                    string accion = EdicionEjes.NormalizarAccion(Requerido(a, "accion"), EdicionEjes.AccionesRasante, HerramientaEditarRasante);
                    return Escritura.Ejecutar(HerramientaEditarRasante, a, ctx => EditarRasante(ctx, a, accion));
                }
            });
        }

        // ------------------------------------------------------------------ editar_rasante
        private static object EditarRasante(Escritura.Contexto ctx, JsonElement a, string accion)
        {
            string nombreAl = Requerido(a, "alineamiento").Trim(), nombrePerfil = Requerido(a, "perfil").Trim();
            string tipoCurva = Rasante.TipoCurvaNormalizado(Str(a, "tipo_curva"));
            var db = ctx.Db;
            if (accion == "renombrar")
            {
                string nuevo = Requerido(a, "nombre").Trim();
                ObjectId idPr = ObjectId.Null;
                return Escritura.CrearObjeto(ctx, new Escritura.Creacion
                {
                    Accion = "Renombrar la rasante '" + nombrePerfil + "' del eje '" + nombreAl + "' a '" + nuevo + "'",
                    Antes = tr =>
                    {
                        var idAl = BuscarAlineamiento(tr, nombreAl);
                        idPr = BuscarPerfil(tr, idAl, nombrePerfil);
                        if (!BuscarPerfilONull(tr, (CivAlignment)tr.GetObject(idAl, OpenMode.ForRead), nuevo).IsNull) throw new ArgumentException("Ya hay un perfil '" + nuevo + "' en el eje '" + nombreAl + "'.");
                        return new Dictionary<string, object> { ["nombre"] = nombrePerfil };
                    },
                    Prevision = tr => new Dictionary<string, object> { ["nombre"] = nuevo },
                    Esperado = new Dictionary<string, object> { ["nombre"] = nuevo },
                    Crear = tr => { ((CivProfile)tr.GetObject(idPr, OpenMode.ForWrite)).Name = nuevo; return idPr; },
                    Despues = (tr, id) => new Dictionary<string, object> { ["nombre"] = ((CivProfile)tr.GetObject(id, OpenMode.ForRead)).Name }
                });
            }

            // 1.26.0 (B-4.1): con mismo_objeto se reescribe el mismo perfil (Herramientas.Rasantes.MismoObjeto.cs)
            bool mismoObjeto = Bool(a, "mismo_objeto", false);
            string metodo = RasanteMismoObjeto.ValidarParametros(accion, mismoObjeto, Str(a, "metodo"));
            if (mismoObjeto) return EditarRasanteMismoObjeto(ctx, a, accion, metodo);

            ObjectId idAlOrigen = ObjectId.Null, idAlDestino = ObjectId.Null, idViejo = ObjectId.Null, idCapa = ObjectId.Null, idEstilo = ObjectId.Null, idEtiquetas = ObjectId.Null;
            List<PviEditable> antesPvis = null, nuevosPvis = null;
            PlanRasante plan = null;
            List<string> lineasBase = null;
            bool reproyectar = accion == "reproyectar";
            string ejeDestino = nombreAl;
            List<(double progresiva, double cota)> leidos = null;
            var esperado = new Dictionary<string, object> { ["existe"] = true };
            return Escritura.CrearObjeto(ctx, new Escritura.Creacion
            {
                Accion = (reproyectar ? "Reproyectar la rasante '" + nombrePerfil + "' del eje '" + nombreAl + "' en '" + Str(a, "alineamiento_nuevo") + "'" : "Editar la rasante '" + nombrePerfil + "' del eje '" + nombreAl + "' (" + accion + ")") + " creando otra con la lista de PVI nueva",
                Antes = tr =>
                {
                    idAlOrigen = BuscarAlineamiento(tr, nombreAl);
                    var alO = (CivAlignment)tr.GetObject(idAlOrigen, OpenMode.ForRead);
                    idViejo = BuscarPerfil(tr, idAlOrigen, nombrePerfil);
                    var viejo = (CivProfile)tr.GetObject(idViejo, OpenMode.ForRead);
                    RasanteMismoObjeto.ComprobarTipo(accion, Seguro(() => viejo.ProfileType.ToString(), "FG"), viejo.Name, false);   // 1.26.0: EG nunca; otro tipo pide mismo_objeto
                    antesPvis = PvisEditables(viejo);
                    idCapa = Seguro(() => viejo.LayerId, ObjectId.Null);
                    idEstilo = Seguro(() => ((Civ.Entity)viejo).StyleId, ObjectId.Null);
                    idEtiquetas = ConjuntoEtiquetasPerfilPorDefecto(tr, ctx.Avisos, out _);
                    if (reproyectar)
                    {
                        ejeDestino = Requerido(a, "alineamiento_nuevo").Trim();
                        idAlDestino = BuscarAlineamiento(tr, ejeDestino);
                        var alD = (CivAlignment)tr.GetObject(idAlDestino, OpenMode.ForRead);
                        if (!BuscarPerfilONull(tr, alD, viejo.Name).IsNull) throw new ArgumentException("El eje '" + alD.Name + "' ya tiene un perfil '" + viejo.Name + "': edítalo o bórralo antes.");
                        var proyectados = new List<(double?, double?)>();
                        foreach (var p in antesPvis)
                        {
                            try
                            {
                                double x = 0, y = 0, s = 0, o = 0;
                                alO.PointLocation(p.Progresiva, 0, ref x, ref y);
                                alD.StationOffset(x, y, ref s, ref o);
                                proyectados.Add((s, o));
                            }
                            catch { proyectados.Add((null, null)); }
                        }
                        nuevosPvis = EdicionEjes.Reproyectar(antesPvis, proyectados, alD.StartingStation, alD.EndingStation, Tiene(a, "desplazamiento_maximo") ? Num(a, "desplazamiento_maximo", 10) : 10, ctx.Avisos);
                        lineasBase = new List<string>();
                    }
                    else
                    {
                        idAlDestino = idAlOrigen;
                        nuevosPvis = accion == "reemplazar"
                            ? Rasante.LeerPvis(JsonArg(a, "pvis"), null).Select(p => new PviEditable { Progresiva = p.Progresiva, Cota = p.Cota, LongitudCurva = p.LongitudPedida }).ToList()
                            : EdicionEjes.Editar(antesPvis, accion, a);
                        lineasBase = LineasBaseQueUsan(tr, idAlOrigen, idViejo);
                        // revisión: una rasante usada como objetivo de elevación quedaría apuntando a la borrada
                        var comoObjetivo = CorredoresQueApuntanA(tr, new List<ObjectId> { idViejo });
                        if (comoObjetivo.Count > 0) ctx.Avisos.Add("La rasante es objetivo (de elevación) en los corredores " + string.Join(", ", comoObjetivo) + ": la nueva es otro objeto y esos objetivos se pierden. Repite con mismo_objeto: true para que sigan apuntando a ella (1.26.0), o reasígnalos con asignar_objetivos (tipo elevacion) y reconstruye.");
                        if (Seguro(() => viejo.Entities.Cast<Civ.ProfileEntity>().Any(x => Rasante.CurvaQueSeRehace(x.EntityType.ToString())), false) && string.IsNullOrWhiteSpace(Str(a, "tipo_curva")))
                            ctx.Avisos.Add("La rasante tiene curvas circulares o asimétricas: se rehacen todas como parábola simétrica (pasa tipo_curva para cambiarlo).");
                        if (lineasBase.Count > 0) ctx.Avisos.Add("Las líneas base " + string.Join(", ", lineasBase) + " usan esta rasante: pasan a la nueva (Baseline.SetAlignmentAndProfile). Reconstruye esos corredores después.");
                    }
                    var alDest = (CivAlignment)tr.GetObject(idAlDestino, OpenMode.ForRead);
                    plan = Rasante.Planificar(Rasante.LeerPvis(EdicionEjes.ComoJson(nuevosPvis), null), alDest.StartingStation, alDest.EndingStation);
                    esperado["numero_pvis"] = plan.NumeroPvis;
                    esperado["numero_curvas"] = plan.NumeroCurvas;
                    return new Dictionary<string, object> { ["eje"] = nombreAl, ["perfil"] = nombrePerfil, ["numero_pvis"] = antesPvis.Count, ["pvis"] = antesPvis.Select(p => p.ComoDiccionario()).ToList() };
                },
                Prevision = tr =>
                {
                    ctx.Avisos.AddRange(plan.Avisos);
                    return new Dictionary<string, object>
                    {
                        ["eje"] = ejeDestino, ["perfil"] = nombrePerfil, ["existe"] = true, ["numero_pvis"] = plan.NumeroPvis, ["numero_curvas"] = plan.NumeroCurvas,
                        ["pvis"] = plan.Pvis.Select(p => p.ComoPvi()).ToList(), ["tramos"] = plan.TramosComoDiccionarios(), ["curvas"] = plan.CurvasComoDiccionarios(), ["lineas_base"] = lineasBase
                    };
                },
                Esperado = esperado,
                Crear = tr =>
                {
                    string temporal = nombrePerfil + " (nueva " + DateTime.Now.ToString("HHmmss") + ")";
                    var id = ConstruirRasante(tr, reproyectar ? nombrePerfil : temporal, idAlDestino, idCapa, idEstilo, idEtiquetas, plan, tipoCurva);
                    if (!reproyectar)
                    {
                        // Las líneas base que usaban la vieja pasan a la nueva, y la vieja se borra
                        foreach (ObjectId idCor in CivilApplication.ActiveDocument.CorridorCollection)
                        {
                            var cor = (Civ.Corridor)tr.GetObject(idCor, OpenMode.ForRead);
                            foreach (Civ.Baseline bl in cor.Baselines)
                            {
                                if (Seguro(() => bl.ProfileId, ObjectId.Null) != idViejo) continue;
                                if (!cor.IsWriteEnabled) cor.UpgradeOpen();
                                try { bl.SetAlignmentAndProfile(idAlDestino, id); }
                                catch (Exception ex) { throw new InvalidOperationException("No se pudo pasar la línea base '" + bl.Name + "' del corredor '" + cor.Name + "' a la rasante nueva (Baseline.SetAlignmentAndProfile: " + Raiz(ex).Message + "). Nada queda escrito."); }
                            }
                        }
                        // revisión: la vieja cambia de nombre antes de borrarse (por si Civil 3D la cuenta hasta confirmar)
                        var vieja = (CivProfile)tr.GetObject(idViejo, OpenMode.ForWrite);
                        vieja.Name = nombrePerfil + " (vieja " + DateTime.Now.ToString("HHmmss") + ")";
                        vieja.Erase();
                        ((CivProfile)tr.GetObject(id, OpenMode.ForWrite)).Name = nombrePerfil;
                    }
                    return id;
                },
                Despues = (tr, id) =>
                {
                    var pr = (CivProfile)tr.GetObject(id, OpenMode.ForRead);
                    PvisDelPerfil(pr, out leidos);
                    var pvis = PvisEditables(pr);
                    return new Dictionary<string, object>
                    {
                        ["eje"] = NombreDe(tr, pr.AlignmentId), ["perfil"] = pr.Name, ["existe"] = true, ["numero_pvis"] = pvis.Count,
                        ["numero_curvas"] = pvis.Count(p => p.LongitudCurva > 0), ["pvis"] = pvis.Select(p => p.ComoDiccionario()).ToList(), ["lineas_base"] = lineasBase
                    };
                },
                Verificar = d =>
                {
                    string motivo = Rasante.MotivoPvisNoCoinciden(plan.Pvis, leidos);
                    if (motivo != null) throw new InvalidOperationException("La rasante '" + nombrePerfil + "' se rehízo pero " + motivo + ". No se reintenta; deshaz con Ctrl+Z (_.UNDO 1).");
                },
                Extra = () => new { tramos = plan.TramosComoDiccionarios(), curvas = plan.CurvasComoDiccionarios(), siguiente_paso = lineasBase != null && lineasBase.Count > 0 ? "reconstruir_corredor en " + string.Join(", ", lineasBase.Select(x => x.Split('/')[0].Trim()).Distinct()) : null }
            });
        }

        // ------------------------------------------------------------------ editar_alineamiento
        private static object EditarAlineamiento(Escritura.Contexto ctx, JsonElement a, string accion)
        {
            string nombre = Requerido(a, "alineamiento").Trim();
            var db = ctx.Db;
            ObjectId idAl = ObjectId.Null, idFinal = ObjectId.Null;
            Dictionary<string, object> despuesLeido = null;
            var esperado = new Dictionary<string, object>();
            string accionTexto = "Editar el eje '" + nombre + "' (" + accion + ")";
            // Datos que se preparan en Antes y usa Crear
            double longitud = 0, longitudEsperada = double.NaN; Point3d puntoUnir = default; double? radioUnir = null; string nuevoNombre = null;
            PlanAlineamiento planNuevo = null; ObjectId idPolilinea = ObjectId.Null;
            var avisosEdicion = new List<string>();
            string motivoCurvasNuevo = null, motivoPisNuevo = null;   // 1.26.0: relectura de reemplazar como listar_pis

            return Escritura.CrearObjeto(ctx, new Escritura.Creacion
            {
                Accion = accionTexto,
                Antes = tr =>
                {
                    idAl = BuscarAlineamiento(tr, nombre);
                    var al = (CivAlignment)tr.GetObject(idAl, OpenMode.ForRead);
                    var antes = EstadoEje(tr, al);
                    switch (accion)
                    {
                        case "prolongar":
                        case "recortar":
                        {
                            if ((Str(a, "extremo") ?? "fin").Trim().ToLowerInvariant() != "fin") throw new ArgumentException("Por ahora " + accion + " solo trabaja en el final del eje ('extremo': 'fin').");
                            longitud = Num(a, "longitud", double.NaN);
                            if (!(longitud > 0)) throw new ArgumentException(accion + " necesita 'longitud' (> 0, en m).");
                            var ultima = al.Entities.GetEntityByOrder(al.Entities.Count - 1);
                            if (!(ultima is Civ.AlignmentLine linea)) throw new ArgumentException("La última entidad del eje es " + ultima.GetType().Name + ", no una tangente: " + accion + " solo alarga o acorta una tangente final.");
                            if (accion == "recortar" && longitud >= linea.Length - 0.01) throw new ArgumentException("La última tangente mide " + N(linea.Length) + " m: no se puede recortar " + longitud + " m.");
                            longitudEsperada = al.Length + (accion == "prolongar" ? longitud : -longitud);
                            break;
                        }
                        case "unir":
                        {
                            var jp = JsonArg(a, "punto");
                            if (jp.ValueKind == JsonValueKind.Array && jp.GetArrayLength() >= 2) puntoUnir = new Point3d(jp[0].GetDouble(), jp[1].GetDouble(), 0);
                            else if (Tiene(a, "con"))
                            {
                                var otro = (CivAlignment)tr.GetObject(BuscarAlineamiento(tr, Requerido(a, "con")), OpenMode.ForRead);
                                double x = 0, y = 0; otro.PointLocation(otro.StartingStation, 0, ref x, ref y);
                                puntoUnir = new Point3d(x, y, 0);
                            }
                            else throw new ArgumentException("unir necesita 'punto' [x, y] o 'con' (otro eje: se une a su inicio).");
                            if (Tiene(a, "radio")) { radioUnir = Num(a, "radio", 0); Alineamiento.ValidarRadio(radioUnir.Value); }
                            else avisosEdicion.Add("Sin 'radio' el eje queda con un quiebre (PI sin curva) en el final actual.");
                            var ultima = al.Entities.GetEntityByOrder(al.Entities.Count - 1);
                            if (!(ultima is Civ.AlignmentLine)) throw new ArgumentException("La última entidad del eje es " + ultima.GetType().Name + ": unir necesita que acabe en una tangente.");
                            esperado["numero_entidades"] = al.Entities.Count + (radioUnir.HasValue ? 2 : 1);
                            if (radioUnir.HasValue) esperado["numero_curvas"] = CurvasDelAlineamiento(al).Count + 1;
                            break;
                        }
                        case "borrar":
                        {
                            EdicionEjes.Confirmar("borrar quita el eje '" + al.Name + "' con sus perfiles y sus vistas de perfil", al.Name, Str(a, "confirmar"));
                            var usan = LineasBaseQueUsan(tr, idAl, ObjectId.Null);
                            if (usan.Count > 0) throw new ArgumentException("El eje '" + al.Name + "' es la línea base de " + string.Join(", ", usan) + ": cambia o borra antes esos corredores.");
                            var hijos = Seguro(() => al.GetChildOffsetAlignmentIds().Cast<ObjectId>().Select(x => NombreAlineamiento(tr, x)).ToList(), new List<string>());
                            if (hijos.Count > 0) avisosEdicion.Add("El eje tiene bordes (" + string.Join(", ", hijos) + "): quedarán sin eje; bórralos o rehazlos (por verificar qué hace Civil 3D con ellos).");
                            AvisarObjetivosQueSePierden(tr, al, avisosEdicion);
                            esperado["existe"] = false;
                            break;
                        }
                        case "renombrar":
                        {
                            nuevoNombre = Requerido(a, "nombre").Trim();
                            if (!BuscarAlineamientoONull(tr, nuevoNombre).IsNull) throw new ArgumentException("Ya existe el alineamiento '" + nuevoNombre + "'.");
                            esperado["alineamiento"] = nuevoNombre;
                            break;
                        }
                        case "reemplazar":
                        {
                            EdicionEjes.Confirmar("reemplazar borra el eje '" + al.Name + "' (y sus vistas de perfil) y crea otro con el mismo nombre", al.Name, Str(a, "confirmar"));
                            var usan = LineasBaseQueUsan(tr, idAl, ObjectId.Null);
                            if (usan.Count > 0) throw new ArgumentException("El eje '" + al.Name + "' es la línea base de " + string.Join(", ", usan) + ": reemplazar no cambia corredores. Cámbialos antes o usa otro nombre.");
                            if (!Tiene(a, "radio")) throw new ArgumentException("reemplazar necesita 'radio' (radio por defecto en cada PI, como crear_alineamiento_desde_polilinea).");
                            double radio = Num(a, "radio", 0); Alineamiento.ValidarRadio(radio);
                            List<Punto2> vertices;
                            if (Tiene(a, "vertices")) vertices = EdicionEjes.LeerVertices(JsonArg(a, "vertices"));
                            else
                            {
                                idPolilinea = BuscarPolilinea(tr, db, Str(a, "handle"), Str(a, "capa"), out string referencia);
                                vertices = VerticesDePolilinea((Polyline)tr.GetObject(idPolilinea, OpenMode.ForRead), referencia);
                            }
                            var jsonRadios = JsonArg(a, "radios_por_pi");
                            var espirales = EspiralesDeArgumentos(a, jsonRadios, vertices.Count - 2);   // 1.26.0: clotoides, como crear_alineamiento_desde_polilinea
                            planNuevo = Alineamiento.Planificar(vertices, radio, Alineamiento.RadiosPorPi(jsonRadios, vertices.Count - 2, radio), 0, espirales);
                            ComprobarEnumeradosDeEspirales(planNuevo);
                            avisosEdicion.AddRange(planNuevo.Avisos);
                            var vistas = Seguro(() => al.GetProfileViewIds().Count, 0);
                            if (vistas > 0) avisosEdicion.Add("Las " + vistas + " vistas de perfil del eje viejo se borran con él: créalas otra vez con crear_perfil_terreno_y_vista.");
                            var hijos = Seguro(() => al.GetChildOffsetAlignmentIds().Cast<ObjectId>().Select(x => NombreAlineamiento(tr, x)).ToList(), new List<string>());
                            if (hijos.Count > 0) avisosEdicion.Add("El eje tiene bordes (" + string.Join(", ", hijos) + "): siguen colgados del eje viejo; rehazlos con crear_bordes_calzada (reemplazar) sobre el nuevo.");
                            AvisarObjetivosQueSePierden(tr, al, avisosEdicion);
                            var noFg = al.GetProfileIds().Cast<ObjectId>().Where(x => Seguro(() => ((CivProfile)tr.GetObject(x, OpenMode.ForRead)).ProfileType.ToString(), "") != "FG").Select(x => NombreDe(tr, x)).ToList();
                            if (noFg.Count > 0) avisosEdicion.Add("Los perfiles que no son rasante (" + string.Join(", ", noFg) + ") no se reproyectan y se pierden: crea el de terreno otra vez con crear_perfil_terreno_y_vista.");
                            if (Seguro(() => LeerPeralte(al, new HashSet<string>()).TienePeralte, false)) avisosEdicion.Add("El peralte del eje viejo se pierde: aplícalo otra vez con aplicar_peralte en el nuevo.");
                            esperado["alineamiento"] = al.Name;
                            esperado["numero_curvas"] = planNuevo.NumeroCurvas;
                            break;
                        }
                    }
                    ctx.Avisos.AddRange(avisosEdicion);
                    return antes;
                },
                Prevision = tr =>
                {
                    var al = (CivAlignment)tr.GetObject(idAl, OpenMode.ForRead);
                    var p = EstadoEje(tr, al);
                    foreach (var kv in esperado) p[kv.Key] = kv.Value;
                    if (accion == "reemplazar") { p["longitud"] = N(planNuevo.LongitudTotal); p["pis"] = planNuevo.PisComoDiccionarios(); }
                    if (!double.IsNaN(longitudEsperada)) { p["longitud"] = N(longitudEsperada); p["progresiva_final"] = N(al.StartingStation + longitudEsperada); }
                    if (accion == "borrar") return new Dictionary<string, object> { ["alineamiento"] = nombre, ["existe"] = false };
                    return p;
                },
                Esperado = esperado,
                Crear = tr =>
                {
                    var al = (CivAlignment)tr.GetObject(idAl, OpenMode.ForWrite);
                    switch (accion)
                    {
                        case "prolongar":
                        {
                            var ultima = al.Entities.GetEntityByOrder(al.Entities.Count - 1);
                            try { al.Entities.AddFixedLine(ultima.EntityId, longitud); }
                            catch (Exception ex) { throw new InvalidOperationException("Civil 3D no dejó prolongar la tangente final (AlignmentEntityCollection.AddFixedLine(" + ultima.EntityId + ", " + longitud + "): " + Raiz(ex).Message + "). Nada queda escrito."); }
                            ctx.Avisos.Add("AddFixedLine deja la prolongación como una tangente aparte, colineal: el eje tiene un PI más con deflexión 0 (míralo con listar_pis).");
                            return idAl;
                        }
                        case "recortar":
                        {
                            var linea = (Civ.AlignmentLine)al.Entities.GetEntityByOrder(al.Entities.Count - 1);
                            try { Api.Asignar(linea, linea.Length - longitud, "Length"); }
                            catch (Exception ex) { throw new InvalidOperationException("Civil 3D no dejó acortar la tangente final (AlignmentLine.Length: " + Raiz(ex).Message + "). Nada queda escrito; recórtalo en Civil 3D con los pinzamientos o reemplaza el eje."); }
                            return idAl;
                        }
                        case "unir":
                        {
                            double xf = 0, yf = 0; al.PointLocation(al.EndingStation, 0, ref xf, ref yf);
                            var fin = new Point3d(xf, yf, 0);
                            var ultima = al.Entities.GetEntityByOrder(al.Entities.Count - 1);
                            Civ.AlignmentLine nueva;
                            try { nueva = al.Entities.AddFixedLine(ultima.EntityId, fin, puntoUnir); }
                            catch (Exception ex) { throw new InvalidOperationException("Civil 3D no dejó añadir la tangente hasta el punto (AlignmentEntityCollection.AddFixedLine: " + Raiz(ex).Message + "). Nada queda escrito."); }
                            if (radioUnir.HasValue)
                            {
                                try { al.Entities.AddFreeCurve(ultima.EntityId, nueva.EntityId, radioUnir.Value, ValorEnum<Civ.CurveParamType>("Radius"), false, ValorEnum<Civ.CurveType>("Compound")); }
                                catch (Exception ex) { throw new InvalidOperationException("No cabe la curva de radio " + radioUnir.Value + " entre la última tangente y la nueva (AddFreeCurve: " + Raiz(ex).Message + "). Nada queda escrito; prueba con un radio menor."); }
                            }
                            return idAl;
                        }
                        case "borrar":
                            al.Erase();
                            return idAl;
                        case "renombrar":
                            al.Name = nuevoNombre;
                            return idAl;
                        case "reemplazar":
                        {
                            string temporal = nombre + " (nuevo " + DateTime.Now.ToString("HHmmss") + ")";
                            ObjectId idEstilo = Seguro(() => ((Civ.Entity)al).StyleId, ObjectId.Null);
                            ObjectId idEtiquetas = Api.Leer<ObjectId>(al, ObjectId.Null, "LabelSetId");
                            if (idEtiquetas.IsNull) idEtiquetas = ConjuntoEtiquetasPorDefecto(tr, ctx.Avisos, out _);
                            ObjectId idSitio = Api.Leer<ObjectId>(al, ObjectId.Null, "SiteId");
                            var idNuevo = idPolilinea.IsNull
                                ? CrearEjeDesdeVertices(tr, db, temporal, planNuevo, idSitio, al.LayerId, idEstilo, idEtiquetas)
                                : CrearEjeDesdePolilinea(tr, temporal, idPolilinea, planNuevo, idSitio, al.LayerId, idEstilo, idEtiquetas);
                            if (idNuevo.IsNull) throw new InvalidOperationException("Alignment.Create no devolvió el eje nuevo. Nada queda escrito.");
                            var nuevo = (CivAlignment)tr.GetObject(idNuevo, OpenMode.ForWrite);
                            // Las rasantes (FG) del eje viejo pasan al nuevo por su posición en planta
                            if (Bool(a, "reproyectar_rasantes", true))
                                foreach (ObjectId idPr in al.GetProfileIds())
                                {
                                    var pr = (CivProfile)tr.GetObject(idPr, OpenMode.ForRead);
                                    if (Seguro(() => pr.ProfileType.ToString(), "") != "FG") continue;
                                    var viejos = PvisEditables(pr);
                                    var proyectados = new List<(double?, double?)>();
                                    foreach (var p in viejos)
                                    {
                                        try { double x = 0, y = 0, s = 0, o = 0; al.PointLocation(p.Progresiva, 0, ref x, ref y); nuevo.StationOffset(x, y, ref s, ref o); proyectados.Add((s, o)); }
                                        catch { proyectados.Add((null, null)); }
                                    }
                                    var avisosR = new List<string>();
                                    var lista = EdicionEjes.Reproyectar(viejos, proyectados, nuevo.StartingStation, nuevo.EndingStation, 10, avisosR);
                                    ctx.Avisos.AddRange(avisosR.Select(x => "Rasante '" + pr.Name + "': " + x));
                                    var planR = Rasante.Planificar(Rasante.LeerPvis(EdicionEjes.ComoJson(lista), null), nuevo.StartingStation, nuevo.EndingStation);
                                    ctx.Avisos.AddRange(planR.Avisos.Select(x => "Rasante '" + pr.Name + "': " + x));
                                    ConstruirRasante(tr, pr.Name, idNuevo, pr.LayerId, Seguro(() => ((Civ.Entity)pr).StyleId, ObjectId.Null), ConjuntoEtiquetasPerfilPorDefecto(tr, new List<string>(), out _), planR, Rasante.ParabolaSimetrica);
                                }
                            al.Name = nombre + " (viejo " + DateTime.Now.ToString("HHmmss") + ")";
                            al.Erase();
                            nuevo.Name = nombre;
                            return idNuevo;
                        }
                    }
                    throw new ArgumentException("accion '" + accion + "' no existe.");
                },
                Despues = (tr, id) =>
                {
                    if (accion == "borrar")
                        return despuesLeido = new Dictionary<string, object> { ["alineamiento"] = nombre, ["existe"] = !BuscarAlineamientoONull(tr, nombre).IsNull };
                    var leido = (CivAlignment)tr.GetObject(id, OpenMode.ForRead);
                    if (accion == "reemplazar") (motivoCurvasNuevo, motivoPisNuevo) = ReleerCurvasDelPlan(leido, planNuevo);
                    return despuesLeido = EstadoEje(tr, leido);
                },
                Verificar = d =>
                {
                    if (!double.IsNaN(longitudEsperada) && d.TryGetValue("longitud", out object lr) && lr != null && Math.Abs(Convert.ToDouble(lr, CultureInfo.InvariantCulture) - longitudEsperada) > 0.01)
                        throw new InvalidOperationException("El eje '" + nombre + "' quedó con longitud " + lr + " y se esperaba " + Math.Round(longitudEsperada, 4) + ". No se reintenta; deshaz con Ctrl+Z (_.UNDO 1).");
                    if (motivoCurvasNuevo != null)
                        throw new InvalidOperationException("El eje '" + nombre + "' se reemplazó, pero sus curvas no son las pedidas (±" + TablaPi.Tolerancia + "): " + motivoCurvasNuevo + ". No se reintenta; deshaz con Ctrl+Z (_.UNDO 1).");
                    if (motivoPisNuevo != null) ctx.Avisos.Add("Relectura del eje '" + nombre + "': " + motivoPisNuevo + ". Compáralo con listar_pis.");
                    if (accion == "unir" && radioUnir.HasValue)
                        using (var tr = db.TransactionManager.StartTransaction())
                        {
                            var curvas = CurvasDelAlineamiento((CivAlignment)tr.GetObject(idAl, OpenMode.ForRead));
                            double r = curvas.Count == 0 ? 0 : Convert.ToDouble(curvas.Last()["radio"] ?? 0.0);
                            if (Math.Abs(r - radioUnir.Value) > 0.01) ctx.Avisos.Add("La curva de unión quedó con radio " + r + " (se pidió " + radioUnir.Value + "): revísala en Civil 3D.");
                            tr.Commit();
                        }
                },
                Extra = () => new { pis = planNuevo?.PisComoDiccionarios(), siguiente_paso = "Revisa el eje con listar_pis y sus rasantes con listar_pvis; los bordes y las vistas de perfil hay que rehacerlos si cambió la geometría." }
            });
        }
    }
}
