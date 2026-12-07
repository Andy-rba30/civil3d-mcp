using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using ArbaMcp.Nucleo;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.ApplicationServices;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using CivAlignment = Autodesk.Civil.DatabaseServices.Alignment;
using CivProfile = Autodesk.Civil.DatabaseServices.Profile;
using CivSurface = Autodesk.Civil.DatabaseServices.Surface;
using Civ = Autodesk.Civil.DatabaseServices;

namespace ArbaMcp
{
    /// <summary>Herramientas de geometría de ejes, superficies y exportación.</summary>
    public static partial class Herramientas
    {
        private const string CapaLineasRotura = "MCP_LINEAS_ROTURA";

        // ------------------------------------------------------------------ patrón de escritura sobre una superficie
        private static object CambiarSuperficie(Escritura.Contexto ctx, string nombre,
            Func<Transaction, CivSurface, Dictionary<string, object>> leer,
            Func<Transaction, CivSurface, Dictionary<string, object>> esperar,
            Action<Transaction, CivSurface> cambiar,
            string accion, Func<object> extra = null)
        {
            var doc = ctx.Doc;
            Dictionary<string, object> antes, esperado;
            using (ctx.Simular ? BloquearParaLeer(doc) : doc.LockDocument())   // simulación: contexto de aplicación y solo lectura, sin entrada de Deshacer
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var su = (CivSurface)tr.GetObject(BuscarSuperficie(tr, nombre), ctx.Simular ? OpenMode.ForRead : OpenMode.ForWrite);
                antes = leer(tr, su);
                esperado = esperar(tr, su);
                if (ctx.Simular) { tr.Commit(); return Escritura.Simulacion(ctx, antes, esperado, accion); }
                ctx.EsperarCopia();   // nunca se escribe sin copia terminada
                cambiar(tr, su);
                tr.Commit();
            }
            Dictionary<string, object> despues;
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var su = (CivSurface)tr.GetObject(BuscarSuperficie(tr, nombre), OpenMode.ForRead);
                despues = leer(tr, su);
                tr.Commit();
            }
            return Escritura.Resultado(ctx, antes, despues, esperado, accion, extra?.Invoke());
        }

        // ------------------------------------------------------------------ pegado de superficies (1.25.0, bloque A1)
        /// <summary>
        /// Operaciones de la superficie leídas enteras (ArbaMcp.Nucleo.PegadoSuperficie): todas sus propiedades ObjectId
        /// (como handle) y de texto. 'legibles' es false si no se pueden leer las operaciones (Surface.Operations).
        /// En Civil 3D 2027 SurfaceOperationCollection no es enumerable: recorrerla con foreach daba una lista vacía y el
        /// pegado salía «se pidió True y tiene False» aunque sí pegaba (uso real de la 1.25.0, 30/11/2026). Se lee con
        /// Count y el indexador Item[int] (catálogo e InspectC3D).
        /// </summary>
        private static List<PegadoSuperficie.Operacion> OperacionesSuperficie(CivSurface su, out bool legibles)
        {
            var l = new List<PegadoSuperficie.Operacion>();
            Civ.SurfaceOperationCollection ops;
            int n;
            try { ops = su.Operations; n = ops.Count; }
            catch { legibles = false; return l; }
            legibles = true;
            for (int i = 0; i < n; i++)
            {
                object op;
                try { op = ops[i]; } catch (Exception ex) { l.Add(new PegadoSuperficie.Operacion { Tipo = "(ilegible: " + Raiz(ex).Message + ")" }); continue; }
                l.Add(PegadoSuperficie.Leer(op, typeof(ObjectId), v => ((ObjectId)v).IsNull ? "" : ((ObjectId)v).Handle.ToString()));
            }
            return l;
        }

        /// <summary>
        /// Pega 'origen' en la TIN 'destino' (TinSurface.PasteSurface) y la reconstruye; si ya estaba pegada, solo
        /// reconstruye. Desde la 1.25.0 el pegado se reconoce leyendo cada operación entera (por id o por nombre del origen)
        /// y, si ninguna lo nombra, por una operación más que antes, con aviso; la respuesta trae en datos.operaciones lo
        /// leído, para corregir el nombre del miembro si hiciera falta. Lo usan pegar_superficie y superficie (pegar).
        /// </summary>
        private static object PegarSuperficie(Escritura.Contexto ctx, string destino, string origen)
        {
            ObjectId idOrigen = ObjectId.Null;
            string hOrigen = null, nombreOrigen = origen;
            bool yaPegada = false;
            int nAntes = 0, pegadosAntes = 0;
            List<string> resumen = null;
            Dictionary<string, object> Leer(Transaction tr, CivSurface su, bool primera)
            {
                idOrigen = BuscarSuperficie(tr, origen);
                hOrigen = idOrigen.Handle.ToString();
                nombreOrigen = ((CivSurface)tr.GetObject(idOrigen, OpenMode.ForRead)).Name;
                if (idOrigen == su.ObjectId) throw new ArgumentException("La superficie de origen y la de destino son la misma.");
                if (!(su is Civ.TinSurface)) throw new ArgumentException("La superficie de destino '" + su.Name + "' no es TIN (" + su.GetType().Name + "). Usa listar_superficies.");
                var ops = OperacionesSuperficie(su, out bool legibles);
                bool reconocido = PegadoSuperficie.EstaPegada(ops, hOrigen, nombreOrigen);
                int pegados = ops.Count(o => PegadoSuperficie.EsPegado(o.Tipo));
                bool? pegada;
                if (primera) { nAntes = ops.Count; pegadosAntes = pegados; pegada = legibles ? reconocido : (bool?)null; yaPegada = reconocido; }
                else
                {
                    var (p, aviso) = PegadoSuperficie.Decidir(legibles, reconocido, nAntes, ops.Count, pegadosAntes, pegados);
                    pegada = yaPegada ? true : p;
                    if (aviso != null) ctx.Avisos.Add(aviso);
                }
                resumen = ops.Select(PegadoSuperficie.Resumen).ToList();
                return new Dictionary<string, object> { ["destino"] = su.Name, ["origen_pegado"] = pegada, ["n_operaciones"] = legibles ? (int?)ops.Count : null, ["esta_desactualizada"] = Desactualizada(su) };
            }
            bool leido = false;
            return CambiarSuperficie(ctx, destino,
                (tr, su) => { var r = Leer(tr, su, !leido); leido = true; return r; },
                (tr, su) =>
                {
                    var e = new Dictionary<string, object>();
                    if (Seguro(() => su.Operations != null, false)) e["origen_pegado"] = true;
                    else ctx.Avisos.Add("La API no permite leer las operaciones de la superficie; no se verifica el pegado, solo se ejecuta. Compruébalo con cota_superficie.");
                    if (Desactualizada(su).HasValue) e["esta_desactualizada"] = false;
                    return e;
                },
                (tr, su) =>
                {
                    var tin = (Civ.TinSurface)su;
                    if (!yaPegada) tin.PasteSurface(idOrigen);
                    tin.Rebuild();
                },
                "Pegar la superficie '" + origen + "' en '" + destino + "' y reconstruir (si ya estaba pegada, solo reconstruir)",
                () => new { ya_estaba_pegada = yaPegada, operaciones = resumen, comprobar = "cota_superficie en un punto del origen" });
        }

        /// <summary>
        /// Líneas características de un corredor (por código de punto o por los códigos de una superficie del corredor) como
        /// líneas de rotura estándar de una TIN: crea polilíneas 3D en MCP_LINEAS_ROTURA y las añade con AddStandardBreaklines.
        /// Era agregar_linea_rotura_superficie; desde 1.25.0 es la acción 'rotura' de superficie con 'corredor'.
        /// </summary>
        private static object RoturasDeCorredor(Escritura.Contexto ctx, JsonElement a, string superficieDestino)
        {
            string corredor = Requerido(a, "corredor"), supCor = Str(a, "superficie_corredor"), codigo = Str(a, "codigo");
            if (string.IsNullOrWhiteSpace(supCor) && string.IsNullOrWhiteSpace(codigo)) throw new ArgumentException("Indica 'codigo' o 'superficie_corredor'.");
            var db = ctx.Db;
            int nLineas = 0;

            List<string> CodigosPedidos(Transaction tr)
            {
                if (!string.IsNullOrWhiteSpace(codigo)) return ListaTextos(a, "codigo");
                var cor = (Civ.Corridor)tr.GetObject(BuscarCorredor(tr, corredor), OpenMode.ForRead);
                var l = Codigos(BuscarSuperficieCorredor(cor, supCor), "punto") ?? new List<string>();
                if (l.Count == 0) throw new ArgumentException("La superficie '" + supCor + "' del corredor no tiene códigos de punto; indica 'codigo' con los códigos de línea característica (por ejemplo Crown;ETW;Daylight).");
                return l;
            }
            List<(string codigo, Point3dCollection puntos)> Lineas(Transaction tr)
            {
                var cor = (Civ.Corridor)tr.GetObject(BuscarCorredor(tr, corredor), OpenMode.ForRead);
                var pedidos = new HashSet<string>(CodigosPedidos(tr), StringComparer.OrdinalIgnoreCase);
                var todas = LineasCaracteristicasCorredor(cor);
                var mias = todas.Where(l => pedidos.Contains(l.codigo)).ToList();
                if (mias.Count == 0)
                    throw new ArgumentException("El corredor '" + cor.Name + "' no tiene líneas características con los códigos " + string.Join(";", pedidos) + ". Códigos disponibles: " + string.Join(", ", todas.Select(l => l.codigo).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x)) + ". ¿Está reconstruido el corredor?");
                return mias;
            }

            return CambiarSuperficie(ctx, superficieDestino,
                (tr, su) =>
                {
                    if (!(su is Civ.TinSurface tin)) throw new ArgumentException("La superficie '" + su.Name + "' no es TIN (" + su.GetType().Name + "); las líneas de rotura solo se añaden a superficies TIN.");
                    return new Dictionary<string, object> { ["superficie"] = su.Name, ["n_lineas_rotura"] = tin.BreaklinesDefinition.Count, ["esta_desactualizada"] = Desactualizada(su) };
                },
                (tr, su) => { nLineas = Lineas(tr).Count; return new Dictionary<string, object>(); },
                (tr, su) =>
                {
                    var tin = (Civ.TinSurface)su;
                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                    var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
                    var capa = AsegurarCapa(tr, db, CapaLineasRotura);
                    var ids = new ObjectIdCollection();
                    foreach (var (cod, pts) in Lineas(tr))
                    {
                        var pl = new Polyline3d(Poly3dType.SimplePoly, pts, false) { LayerId = capa };
                        ids.Add(ms.AppendEntity(pl));
                        tr.AddNewlyCreatedDBObject(pl, true);
                    }
                    int antes = tin.BreaklinesDefinition.Count;
                    tin.BreaklinesDefinition.AddStandardBreaklines(ids, 1.0, 0.0, 0.0, 0.0);
                    if (tin.BreaklinesDefinition.Count <= antes)
                        throw new InvalidOperationException("La definición de la superficie no aumentó tras AddStandardBreaklines (" + antes + " → " + tin.BreaklinesDefinition.Count + "); no se reintenta.");
                },
                "Añadir las líneas características del corredor '" + corredor + "' (" + (codigo ?? "códigos de punto de " + supCor) + ") como líneas de rotura",
                () => new { polilineas_creadas = nLineas, capa = CapaLineasRotura });
        }

        private static bool? Desactualizada(CivSurface su) => su.IsOutOfDate;

        // ------------------------------------------------------------------ búsquedas para crear_superficie_tin (1.7.0)
        /// <summary>Id de la superficie con ese nombre o ObjectId.Null si no existe (para comprobar que un nombre está libre).</summary>
        private static ObjectId BuscarSuperficieONull(Transaction tr, string nombre)
        {
            foreach (ObjectId id in CivilApplication.ActiveDocument.GetSurfaceIds())
                if (tr.GetObject(id, OpenMode.ForRead) is CivSurface su && string.Equals(su.Name, nombre, StringComparison.OrdinalIgnoreCase))
                    return id;
            return ObjectId.Null;
        }

        /// <summary>Grupo de puntos del dibujo por nombre (CivilDocument.PointGroups); error con la lista de grupos si no existe.</summary>
        private static ObjectId BuscarGrupoPuntos(Transaction tr, string nombre)
        {
            var grupos = CivilApplication.ActiveDocument.PointGroups;
            var nombres = new List<string>();
            foreach (ObjectId id in grupos)
            {
                if (!(tr.GetObject(id, OpenMode.ForRead) is Civ.PointGroup pg)) continue;
                if (string.Equals(pg.Name, nombre, StringComparison.OrdinalIgnoreCase)) return id;
                nombres.Add(pg.Name);
            }
            throw new ArgumentException("No existe el grupo de puntos '" + nombre + "'. Grupos de puntos del dibujo: " + (nombres.Count == 0 ? "ninguno" : string.Join(", ", nombres))
                + ". En Civil 3D se ven en Espacio de herramientas → Prospector → Grupos de puntos.");
        }

        /// <summary>Estilo de superficie del dibujo por nombre (Styles.SurfaceStyles); error con la lista de estilos si no existe.</summary>
        private static ObjectId BuscarEstiloSuperficie(Transaction tr, string nombre)
        {
            var estilos = CivilApplication.ActiveDocument.Styles.SurfaceStyles;
            if (estilos.Contains(nombre)) return estilos[nombre];
            // 1.10.1: nombres con el ayudante de crear_rasante (DBObject.Name); la reflexión por "Name" daba "ninguno legible"
            var nombres = NombresDeEstilos(tr, estilos);
            throw new ArgumentException("No existe el estilo de superficie '" + nombre + "' en el dibujo. Estilos disponibles: " + (nombres.Count == 0 ? "ninguno legible" : string.Join(", ", nombres))
                + ". En Civil 3D se ven en Espacio de herramientas → Configuración → Superficie → Estilos de superficie.");
        }

        /// <summary>
        /// Lo que se lee de un estilo de superficie para elegirlo por sus curvas (1.17.2): nombre (DBObject.Name, validado
        /// en 1.10.1), intervalos (SurfaceStyle.ContourStyle, validado en 1.7.0) y si dibuja en planta las curvas menores y
        /// mayores. Solo lectura: nunca se modifica un estilo. Null si el id está vacío; lo que no se pueda leer queda en null.
        /// 'errores' recoge el primer fallo de lectura para anotarlo una sola vez en el historial.
        /// </summary>
        private static EstiloCurvas LeerEstiloCurvas(Transaction tr, ObjectId idEstilo, List<string> errores = null)
        {
            if (idEstilo.IsNull) return null;
            var e = new EstiloCurvas { Nombre = NombreDeEstilo(tr, idEstilo) };
            Civ.Styles.SurfaceStyle st = null;
            try { st = tr.GetObject(idEstilo, OpenMode.ForRead) as Civ.Styles.SurfaceStyle; }
            catch (Exception ex) { errores?.Add("abrir el estilo '" + e.Nombre + "': " + ex.Message); }
            if (st == null) return e;
            try { var cs = st.ContourStyle; e.Menor = cs.MinorContourInterval; e.Mayor = cs.MajorContourInterval; }
            catch (Exception ex) { errores?.Add("intervalos del estilo '" + e.Nombre + "' (ContourStyle): " + ex.Message); }
            e.MenorVisible = CurvasEnPlanta(st, "MinorContour", e.Nombre, errores);
            e.MayorVisible = CurvasEnPlanta(st, "MajorContour", e.Nombre, errores);
            return e;
        }

        /// <summary>
        /// Si el estilo dibuja en planta ese componente (1.17.2): SurfaceStyle.GetDisplayStylePlan(SurfaceDisplayStyleType)
        /// → DisplayStyle.Visible. El catálogo no da los valores del enumerado, así que el valor se resuelve por su nombre
        /// ("MinorContour", "MajorContour") con Api.IntentarInvocar. Null (visibilidad desconocida) si el método, el valor
        /// o Visible no se pueden leer: la elección sigue y el aviso pide comprobarlo en pantalla.
        /// </summary>
        private static bool? CurvasEnPlanta(Civ.Styles.SurfaceStyle st, string componente, string nombreEstilo, List<string> errores)
        {
            try
            {
                if (!Api.IntentarInvocar(st, out object ds, new[] { "GetDisplayStylePlan" }, componente) || ds == null)
                {
                    errores?.Add("GetDisplayStylePlan(" + componente + ") no existe o no admite ese valor (estilo '" + nombreEstilo + "')");
                    return null;
                }
                if (Api.IntentarLeer(ds, out object v, "Visible") && v is bool b) return b;
                errores?.Add("DisplayStyle.Visible no legible (" + componente + ", estilo '" + nombreEstilo + "')");
                return null;
            }
            catch (Exception ex) { errores?.Add("visibilidad de " + componente + " del estilo '" + nombreEstilo + "': " + ex.Message); return null; }
        }

        /// <summary>Todos los estilos de superficie del dibujo (Styles.SurfaceStyles) leídos con LeerEstiloCurvas, y su id por nombre (1.17.2).</summary>
        private static List<EstiloCurvas> LeerEstilosCurvas(Transaction tr, Dictionary<string, ObjectId> idsPorNombre)
        {
            var lista = new List<EstiloCurvas>();
            var errores = new List<string>();
            foreach (object o in (System.Collections.IEnumerable)CivilApplication.ActiveDocument.Styles.SurfaceStyles)
            {
                if (!(o is ObjectId id) || id.IsNull) continue;
                var e = LeerEstiloCurvas(tr, id, errores);
                if (e == null || string.IsNullOrWhiteSpace(e.Nombre)) continue;
                lista.Add(e);
                if (!idsPorNombre.ContainsKey(e.Nombre)) idsPorNombre[e.Nombre] = id;
            }
            if (errores.Count > 0)
                Historial.Registrar("crear_superficie_tin: lectura parcial de los estilos de superficie (" + errores.Count + " fallos; el primero: " + errores[0] + "). Lo que no se pudo leer cuenta como desconocido.");
            return lista;
        }

        /// <summary>
        /// Nombre del estilo de superficie por defecto del dibujo (1.17.2): GetSettings&lt;SettingsSurface&gt;().Styles
        /// (ojo: Styles, no StyleSettings) → SurfaceStyleId.Value con DBObject.Name, o Surface.Value si el id no da nombre.
        /// Null si no se puede leer: la regla de la familia no se aplica y se elige por orden alfabético.
        /// </summary>
        private static string EstiloSuperficiePorDefecto(Transaction tr)
        {
            try
            {
                var ajustes = CivilApplication.ActiveDocument.Settings.GetSettings<Autodesk.Civil.Settings.SettingsSurface>().Styles;
                string nombre = null;
                ObjectId id = ajustes.SurfaceStyleId.Value;
                if (!id.IsNull) nombre = NombreDeEstilo(tr, id);
                if (string.IsNullOrWhiteSpace(nombre)) nombre = ajustes.Surface.Value;
                return string.IsNullOrWhiteSpace(nombre) ? null : nombre.Trim();
            }
            catch (Exception ex) { Historial.Registrar("crear_superficie_tin: no se pudo leer el estilo de superficie por defecto (SettingsSurface.Styles): " + ex.Message); return null; }
        }

        /// <summary>Extensión y número de puntos de una superficie (Surface.GetGeneralProperties), con los mismos nombres que extension_superficie.</summary>
        private static Dictionary<string, object> ExtensionDe(CivSurface su, out long nPuntos)
        {
            var p = su.GetGeneralProperties();
            nPuntos = Convert.ToInt64(p.NumberOfPoints);
            return ExtensionPuntos.Diccionario(p.MinimumCoordinateX, p.MaximumCoordinateX, p.MinimumCoordinateY, p.MaximumCoordinateY, p.MinimumElevation, p.MaximumElevation);
        }

        /// <summary>Líneas características del corredor (líneas base principales y desplazadas) como (código, puntos).</summary>
        private static List<(string codigo, Point3dCollection puntos)> LineasCaracteristicasCorredor(Civ.Corridor cor)
        {
            var lista = new List<(string, Point3dCollection)>();
            foreach (Civ.Baseline bl in cor.Baselines)
            {
                var contenedores = new List<object> { Api.Leer<object>(bl, null, "MainBaselineFeatureLines") };
                contenedores.AddRange(Api.Lista(Api.Leer<object>(bl, null, "OffsetBaselineFeatureLinesCol", "OffsetBaselineFeatureLines")));
                foreach (var bfl in contenedores)
                {
                    if (bfl == null) continue;
                    foreach (var flc in Api.Lista(Api.Leer<object>(bfl, null, "FeatureLineCollectionMap")))
                    {
                        string codigo = Api.Leer<string>(flc, null, "CodeName");
                        foreach (var fl in Api.Lista(flc))
                        {
                            var pts = Api.Leer<Point3dCollection>(fl, null, "FeatureLinePoints");
                            if (pts != null && pts.Count >= 2) lista.Add((codigo ?? Api.Leer<string>(fl, "?", "CodeName"), pts));
                        }
                    }
                }
            }
            return lista;
        }

        private static ObjectId AsegurarCapa(Transaction tr, Database db, string nombre)
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (lt.Has(nombre)) return lt[nombre];
            lt.UpgradeOpen();
            var ltr = new LayerTableRecord { Name = nombre };
            var id = lt.Add(ltr);
            tr.AddNewlyCreatedDBObject(ltr, true);
            return id;
        }

        // ------------------------------------------------------------------ intersección de ejes por muestreo
        private static List<Point2d> MuestrearEje(CivAlignment al, double paso)
        {
            var pts = new List<Point2d>();
            double ini = al.StartingStation, fin = al.EndingStation;
            for (double s = ini; s < fin; s += paso)
            {
                double x = 0, y = 0;
                try { al.PointLocation(s, 0, ref x, ref y); pts.Add(new Point2d(x, y)); } catch { }
            }
            { double x = 0, y = 0; try { al.PointLocation(fin, 0, ref x, ref y); pts.Add(new Point2d(x, y)); } catch { } }
            return pts;
        }

        private static bool CruceSegmentos(Point2d p1, Point2d p2, Point2d q1, Point2d q2, out Point2d cruce)
        {
            cruce = default;
            double rx = p2.X - p1.X, ry = p2.Y - p1.Y, sx = q2.X - q1.X, sy = q2.Y - q1.Y;
            double den = rx * sy - ry * sx;
            if (Math.Abs(den) < 1e-12) return false;
            double qpx = q1.X - p1.X, qpy = q1.Y - p1.Y;
            double t = (qpx * sy - qpy * sx) / den, u = (qpx * ry - qpy * rx) / den;
            if (t < -1e-9 || t > 1 + 1e-9 || u < -1e-9 || u > 1 + 1e-9) return false;
            cruce = new Point2d(p1.X + t * rx, p1.Y + t * ry);
            return true;
        }

        private static List<Point2d> CrucesPorMuestreo(CivAlignment a, CivAlignment b, double paso)
        {
            var pa = MuestrearEje(a, paso); var pb = MuestrearEje(b, paso);
            const double celda = 25.0;
            var rejilla = new Dictionary<(long, long), List<int>>();
            (long, long) Celda(double x, double y) => ((long)Math.Floor(x / celda), (long)Math.Floor(y / celda));
            for (int j = 0; j + 1 < pb.Count; j++)
            {
                var (c1x, c1y) = Celda(Math.Min(pb[j].X, pb[j + 1].X), Math.Min(pb[j].Y, pb[j + 1].Y));
                var (c2x, c2y) = Celda(Math.Max(pb[j].X, pb[j + 1].X), Math.Max(pb[j].Y, pb[j + 1].Y));
                for (long cx = c1x; cx <= c2x; cx++)
                    for (long cy = c1y; cy <= c2y; cy++)
                    {
                        if (!rejilla.TryGetValue((cx, cy), out var l)) rejilla[(cx, cy)] = l = new List<int>();
                        l.Add(j);
                    }
            }
            var cruces = new List<Point2d>();
            for (int i = 0; i + 1 < pa.Count; i++)
            {
                var (c1x, c1y) = Celda(Math.Min(pa[i].X, pa[i + 1].X), Math.Min(pa[i].Y, pa[i + 1].Y));
                var (c2x, c2y) = Celda(Math.Max(pa[i].X, pa[i + 1].X), Math.Max(pa[i].Y, pa[i + 1].Y));
                var vistos = new HashSet<int>();
                for (long cx = c1x; cx <= c2x; cx++)
                    for (long cy = c1y; cy <= c2y; cy++)
                    {
                        if (!rejilla.TryGetValue((cx, cy), out var l)) continue;
                        foreach (int j in l)
                        {
                            if (!vistos.Add(j)) continue;
                            if (CruceSegmentos(pa[i], pa[i + 1], pb[j], pb[j + 1], out var c) && !cruces.Any(x => x.GetDistanceTo(c) < paso)) cruces.Add(c);
                        }
                    }
            }
            return cruces;
        }

        // ------------------------------------------------------------------ exportación por comando (excepción documentada en CONTRATO.md)
        private static async Task<object> ExportarPorComando(string herramienta, JsonElement a, string comandoPorDefecto)
        {
            string ruta = Path.GetFullPath(Requerido(a, "ruta"));
            string comando = Str(a, "comando", comandoPorDefecto).Trim();
            int timeoutMs = (int)(Math.Max(1, Num(a, "timeout_s", 300)) * 1000);
            // La línea de mcp_log.jsonl (resultado, tiempo, id_log) la escribe Herramientas.EjecutarAsyncRegistrando (1.6.0)
            var ctx = (Escritura.Contexto)await HiloPrincipal.Ejecutar(() => Escritura.Preparar(herramienta, a, conCopia: false), ContextoEjecucion.Aplicacion, herramienta);
            if (ctx.Simular)
                return new { simulado = true, herramienta, accion = "Enviar el comando " + comando + " y responder con la ruta " + ruta + " en la línea de comandos (FILEDIA=0 durante la orden)", ruta };

            Directory.CreateDirectory(Path.GetDirectoryName(ruta));
            var inicio = DateTime.Now.AddSeconds(-2);
            object filediaAnterior = await HiloPrincipal.Ejecutar(() =>
            {
                object v = AcApp.GetSystemVariable("FILEDIA");
                AcApp.SetSystemVariable("FILEDIA", (short)0);
                return v;
            }, ContextoEjecucion.Aplicacion, herramienta);
            object estado;
            try { estado = await EjecutarComando("_." + comando.TrimStart('_', '.') + "\n" + ruta, timeoutMs, false); }
            // Se restaura cuando Civil 3D vuelva a estar libre, es decir, cuando el comando de exportación haya terminado
            finally { _ = HiloPrincipal.Ejecutar(() => { try { AcApp.SetSystemVariable("FILEDIA", filediaAnterior); } catch { } return true; }, ContextoEjecucion.Aplicacion, herramienta + " (restaurar FILEDIA)"); }

            bool existe = File.Exists(ruta) && File.GetLastWriteTime(ruta) >= inicio;
            return new
            {
                estado,
                ruta,
                existe,
                bytes = existe ? new FileInfo(ruta).Length : 0,
                nota = existe ? null : "El archivo no apareció. Este comando abre cuadros de diálogo que el usuario debe completar en Civil 3D; usa capturar_pantalla para ver el diálogo. Es la excepción documentada en CONTRATO.md (sin API .NET de exportación)."
            };
        }

        // ------------------------------------------------------------------ registro
        private static void RegistrarSuperficies()
        {
            // ============================================================== lectura
            Registrar(new Herramienta
            {
                Nombre = "punto_a_pk",
                Contexto = ContextoEjecucion.Aplicacion,   // lectura: sin entrada en el menú Deshacer (ver CONTRATO, Contextos)
                Descripcion = "Proyecta un punto (x, y) sobre un alineamiento y devuelve progresiva, desplazamiento y lado (Alignment.StationOffset).",
                Parametros =
                {
                    P("alineamiento", "string", "Nombre del alineamiento", true),
                    P("x", "number", "Coordenada X (este)", true),
                    P("y", "number", "Coordenada Y (norte)", true)
                },
                Ejecutar = a =>
                {
                    var doc = DocActivo();
                    double x = Num(a, "x", double.NaN), y = Num(a, "y", double.NaN);
                    if (double.IsNaN(x) || double.IsNaN(y)) throw new ArgumentException("Faltan los parámetros obligatorios 'x' e 'y'.");
                    using (BloquearParaLeer(doc))
                    using (var tr = doc.Database.TransactionManager.StartTransaction())
                    {
                        var al = (CivAlignment)tr.GetObject(BuscarAlineamiento(tr, Requerido(a, "alineamiento")), OpenMode.ForRead);
                        double pk = 0, off = 0;
                        try { al.StationOffset(x, y, ref pk, ref off); }
                        catch (Exception ex) { throw new InvalidOperationException("El punto (" + x + ", " + y + ") no proyecta perpendicularmente sobre el alineamiento '" + al.Name + "': " + ex.Message); }
                        tr.Commit();
                        return new { alineamiento = al.Name, pk = N(pk), desplazamiento = N(off), lado = Math.Abs(off) < 1e-6 ? "eje" : off > 0 ? "derecha" : "izquierda" };
                    }
                }
            });

            Registrar(new Herramienta
            {
                Nombre = "pk_a_punto",
                Contexto = ContextoEjecucion.Aplicacion,   // lectura: sin entrada en el menú Deshacer (ver CONTRATO, Contextos)
                Descripcion = "Devuelve las coordenadas (x, y) de una progresiva y desplazamiento de un alineamiento (Alignment.PointLocation) y, si se indica 'perfil', la cota (Profile.ElevationAt).",
                Parametros =
                {
                    P("alineamiento", "string", "Nombre del alineamiento", true),
                    P("pk", "number", "Progresiva", true),
                    P("desplazamiento", "number", "Desplazamiento (positivo a la derecha; por defecto 0)"),
                    P("perfil", "string", "Nombre del perfil del que leer la cota")
                },
                Ejecutar = a =>
                {
                    var doc = DocActivo();
                    double pk = Num(a, "pk", double.NaN), off = Num(a, "desplazamiento", 0);
                    if (double.IsNaN(pk)) throw new ArgumentException("Falta el parámetro obligatorio 'pk'.");
                    string perfil = Str(a, "perfil");
                    using (BloquearParaLeer(doc))
                    using (var tr = doc.Database.TransactionManager.StartTransaction())
                    {
                        var idAl = BuscarAlineamiento(tr, Requerido(a, "alineamiento"));
                        var al = (CivAlignment)tr.GetObject(idAl, OpenMode.ForRead);
                        double x = 0, y = 0;
                        try { al.PointLocation(pk, off, ref x, ref y); }
                        catch (Exception ex) { throw new InvalidOperationException("La progresiva " + pk + " no está en el alineamiento '" + al.Name + "' (" + N(al.StartingStation) + "-" + N(al.EndingStation) + "): " + ex.Message); }
                        double? cota = null;
                        if (!string.IsNullOrWhiteSpace(perfil))
                        {
                            var pr = (CivProfile)tr.GetObject(BuscarPerfil(tr, idAl, perfil), OpenMode.ForRead);
                            try { cota = N(pr.ElevationAt(pk)); }
                            catch (Exception ex) { throw new InvalidOperationException("El perfil '" + pr.Name + "' no cubre la progresiva " + pk + " (" + N(pr.StartingStation) + "-" + N(pr.EndingStation) + "): " + ex.Message); }
                        }
                        tr.Commit();
                        return new { alineamiento = al.Name, pk = N(pk), desplazamiento = N(off), x = N(x), y = N(y), perfil, cota };
                    }
                }
            });

            Registrar(new Herramienta
            {
                Nombre = "cota_superficie",
                Contexto = ContextoEjecucion.Aplicacion,   // lectura: sin entrada en el menú Deshacer (ver CONTRATO, Contextos)
                Descripcion = "Cota de una superficie (Surface.FindElevationAtXY). Un punto con 'x' e 'y' (error si queda fuera de la superficie, como siempre) o, desde 1.28.0, muchos en una llamada, sin error por los que quedan fuera (cota null): 'puntos' (lista de [x, y]), 'malla' ({xmin, ymin, xmax, ymax, paso}: cotas por filas de y, de ymin hacia arriba, y en cada fila de xmin a xmax) o 'alineamiento' con 'paso' (cada 'paso' m de progresiva, con 'desde', 'hasta' y 'desplazamientos' opcionales; Alignment.PointLocation). Como mucho 250000 puntos. Pensado para optimizar_geometria: para mirar unos pocos puntos usa 'puntos'.",
                Parametros =
                {
                    P("superficie", "string", "Nombre de la superficie", true),
                    P("x", "number", "Coordenada X (un punto, con 'y')"),
                    P("y", "number", "Coordenada Y (un punto, con 'x')"),
                    P("puntos", "json", "Desde 1.28.0: lista de [x, y] o de {x, y}; devuelve 'cotas' en el mismo orden (null fuera de la superficie)"),
                    P("malla", "json", "Desde 1.28.0: {xmin, ymin, xmax, ymax, paso} en unidades del dibujo; devuelve nx, ny y 'cotas' por filas de y"),
                    P("alineamiento", "string", "Desde 1.28.0: eje a lo largo del que se leen las cotas (con 'paso')"),
                    P("paso", "number", "Desde 1.28.0, con 'alineamiento': separación entre progresivas (m)"),
                    P("desde", "number", "Desde 1.28.0, con 'alineamiento': progresiva inicial (por defecto, la del eje)"),
                    P("hasta", "number", "Desde 1.28.0, con 'alineamiento': progresiva final (por defecto, la del eje)"),
                    P("desplazamientos", "json", "Desde 1.28.0, con 'alineamiento': lista de desplazamientos (m, negativo a la izquierda); por defecto [0]")
                },
                Ejecutar = a =>
                {
                    var doc = DocActivo();
                    var modo = MuestreoCotas.ElegirModo(a);
                    using (BloquearParaLeer(doc))
                    using (var tr = doc.Database.TransactionManager.StartTransaction())
                    {
                        var su = (CivSurface)tr.GetObject(BuscarSuperficie(tr, Requerido(a, "superficie")), OpenMode.ForRead);
                        if (modo == MuestreoCotas.Modo.Punto)
                        {
                            double x = Num(a, "x", double.NaN), y = Num(a, "y", double.NaN);
                            if (double.IsNaN(x) || double.IsNaN(y)) throw new ArgumentException("Faltan los parámetros obligatorios 'x' e 'y'.");
                            double z;
                            try { z = su.FindElevationAtXY(x, y); }
                            catch (Exception ex) { throw new InvalidOperationException("El punto (" + x + ", " + y + ") está fuera de la superficie '" + su.Name + "': " + ex.Message); }
                            tr.Commit();
                            return new { superficie = su.Name, x = N(x), y = N(y), cota = N(z) };
                        }

                        // Varios puntos: los que caen fuera de la extensión ni se preguntan; los demás, con FindElevationAtXY
                        var gp = su.GetGeneralProperties();
                        double minX = gp.MinimumCoordinateX, minY = gp.MinimumCoordinateY, maxX = gp.MaximumCoordinateX, maxY = gp.MaximumCoordinateY;
                        int fuera = 0;
                        string primerError = null;   // 1.26.0 (auditoría, M2): el texto de la primera excepción, en la respuesta
                        double? Cota(double x, double y)
                        {
                            if (!MuestreoCotas.EnExtension(x, y, minX, minY, maxX, maxY)) { fuera++; return null; }
                            try { return N(su.FindElevationAtXY(x, y)); }
                            catch (Exception ex) { fuera++; if (primerError == null) primerError = "(" + x + ", " + y + "): " + ex.Message; return null; }
                        }
                        var reloj = System.Diagnostics.Stopwatch.StartNew();
                        object r;
                        if (modo == MuestreoCotas.Modo.Puntos)
                        {
                            var pts = MuestreoCotas.LeerPuntos(JsonArg(a, "puntos"));
                            var cotas = pts.Select(p => Cota(p.X, p.Y)).ToList();
                            r = new { superficie = su.Name, modo = "puntos", n = pts.Count, fuera, cotas, primer_error_fuera = primerError, ms_lectura = reloj.ElapsedMilliseconds };
                        }
                        else if (modo == MuestreoCotas.Modo.Malla)
                        {
                            var m = MuestreoCotas.LeerMalla(JsonArg(a, "malla"));
                            var filas = new List<double?[]>(m.Ny);
                            for (int j = 0; j < m.Ny; j++)
                            {
                                var fila = new double?[m.Nx];
                                for (int i = 0; i < m.Nx; i++) fila[i] = Cota(m.X(i), m.Y(j));
                                filas.Add(fila);
                            }
                            r = new { superficie = su.Name, modo = "malla", xmin = N(m.Xmin), ymin = N(m.Ymin), paso = N(m.Paso), nx = m.Nx, ny = m.Ny, n = m.Nx * m.Ny, fuera, cotas = filas, primer_error_fuera = primerError, ms_lectura = reloj.ElapsedMilliseconds };
                        }
                        else
                        {
                            var al = (CivAlignment)tr.GetObject(BuscarAlineamiento(tr, Requerido(a, "alineamiento")), OpenMode.ForRead);
                            var desp = MuestreoCotas.LeerDesplazamientos(JsonArg(a, "desplazamientos"));
                            double paso = Num(a, "paso", double.NaN);
                            if (double.IsNaN(paso)) throw new ArgumentException("Con 'alineamiento' falta 'paso' (m entre progresivas).");
                            double? desde = Tiene(a, "desde") ? Num(a, "desde", 0) : (double?)null, hasta = Tiene(a, "hasta") ? Num(a, "hasta", 0) : (double?)null;
                            var pks = MuestreoCotas.Progresivas(al.StartingStation, al.EndingStation, paso, desde, hasta, MuestreoCotas.MaxPuntos / desp.Count);
                            var filas = new List<object>(pks.Count);
                            foreach (double pk in pks)
                            {
                                double x0 = 0, y0 = 0;
                                al.PointLocation(pk, 0, ref x0, ref y0);
                                var cotas = new double?[desp.Count];
                                for (int k = 0; k < desp.Count; k++)
                                {
                                    double x = x0, y = y0;
                                    if (desp[k] != 0) al.PointLocation(pk, desp[k], ref x, ref y);
                                    cotas[k] = Cota(x, y);
                                }
                                filas.Add(new { pk = N(pk), x = N(x0), y = N(y0), cotas });
                            }
                            r = new { superficie = su.Name, modo = "alineamiento", alineamiento = al.Name, paso = N(paso), desplazamientos = desp.Select(N).ToList(), n = pks.Count * desp.Count, fuera, filas, primer_error_fuera = primerError, ms_lectura = reloj.ElapsedMilliseconds };
                        }
                        tr.Commit();
                        return r;
                    }
                }
            });

            Registrar(new Herramienta
            {
                Nombre = "extension_superficie",
                Contexto = ContextoEjecucion.Aplicacion,   // lectura: sin entrada en el menú Deshacer (ver CONTRATO, Contextos)
                Descripcion = "Extensión de una superficie (Surface.GetGeneralProperties): mínimos y máximos de X (este), Y (norte) y cota, centro, número de puntos y el sistema de coordenadas del dibujo (UnitZoneSettings.CoordinateSystemCode). Para llevar la superficie a Revit por coordenadas compartidas: pasa 'origen_sugerido' (centro redondeado) a set_project_coordinates del MCP de Revit y vincula el DWG con link_file placement='shared'. Avisa si la superficie supera los 16 km recomendados o los 33 km que admite Revit.",
                Parametros = { P("superficie", "string", "Nombre de la superficie", true) },
                Ejecutar = a =>
                {
                    var doc = DocActivo();
                    string nombre, tipo;
                    double minX, maxX, minY, maxY, minZ, maxZ;
                    long nPuntos;
                    using (BloquearParaLeer(doc))
                    using (var tr = doc.Database.TransactionManager.StartTransaction())
                    {
                        var su = (CivSurface)tr.GetObject(BuscarSuperficie(tr, Requerido(a, "superficie")), OpenMode.ForRead);
                        var p = su.GetGeneralProperties();
                        nombre = su.Name;
                        tipo = TipoSuperficie(su);
                        minX = p.MinimumCoordinateX; maxX = p.MaximumCoordinateX;
                        minY = p.MinimumCoordinateY; maxY = p.MaximumCoordinateY;
                        minZ = p.MinimumElevation; maxZ = p.MaximumElevation;
                        nPuntos = Convert.ToInt64(p.NumberOfPoints);
                        tr.Commit();
                    }

                    // Sistema de coordenadas y unidades del dibujo (Configuración del dibujo → Unidades y zona)
                    string codigo = null, unidades = null, nota = null;
                    try
                    {
                        var uz = CivilApplication.ActiveDocument.Settings.DrawingSettings.UnitZoneSettings;
                        codigo = uz.CoordinateSystemCode;
                        unidades = uz.DrawingUnits.ToString();
                    }
                    catch (Exception ex) { nota = "No se pudo leer el sistema de coordenadas del dibujo: " + ex.Message; }
                    if (string.IsNullOrWhiteSpace(codigo))
                    {
                        codigo = null;
                        nota = nota ?? "El dibujo no tiene sistema de coordenadas asignado; las coordenadas son las del WCS tal cual.";
                    }

                    // Límites de Revit: 16 km (10 millas) recomendados por Autodesk, 33 km (20 millas) de aviso y cambio de posición
                    double aMetros = string.Equals(unidades, "Feet", StringComparison.OrdinalIgnoreCase) ? 0.3048 : 1.0;
                    double anchoX = maxX - minX, altoY = maxY - minY;
                    double diagonal = Math.Sqrt(anchoX * anchoX + altoY * altoY);
                    double diagonalKm = diagonal * aMetros / 1000.0;
                    var avisos = new List<string>();
                    if (diagonalKm > 32.187)
                        avisos.Add("La superficie mide " + N(diagonalKm) + " km en diagonal: supera los 33 km (20 millas) que Revit admite; aunque se centre, Revit avisará y forzará 'centro con centro'. Recorta la superficie o el DWG antes de vincular.");
                    else if (diagonalKm > 16.093)
                        avisos.Add("La superficie mide " + N(diagonalKm) + " km en diagonal: supera los 16 km (10 millas) recomendados por Autodesk; puede perderse precisión en los bordes.");

                    double centroX = (minX + maxX) / 2, centroY = (minY + maxY) / 2, centroZ = (minZ + maxZ) / 2;
                    return new
                    {
                        superficie = nombre,
                        tipo_superficie = tipo,
                        n_puntos = nPuntos,
                        min_x = N(minX), max_x = N(maxX), min_y = N(minY), max_y = N(maxY), min_z = N(minZ), max_z = N(maxZ),
                        ancho_x = N(anchoX), alto_y = N(altoY), diagonal = N(diagonal),
                        centro = new { x = N(centroX), y = N(centroY), z = N(centroZ) },
                        origen_sugerido = new { este = Math.Round(centroX / 100) * 100, norte = Math.Round(centroY / 100) * 100, cota = Math.Round(centroZ / 10) * 10 },
                        sistema_coordenadas = new { codigo, unidades, nota },
                        avisos
                    };
                }
            });

            Registrar(new Herramienta
            {
                Nombre = "interseccion_ejes",
                Contexto = ContextoEjecucion.Aplicacion,   // lectura: sin entrada en el menú Deshacer (ver CONTRATO, Contextos)
                Descripcion = "Puntos de cruce entre dos alineamientos con sus progresivas en cada uno (Entity.IntersectWith; si no devuelve nada, muestreo cada 0.5 m).",
                Parametros =
                {
                    P("alineamiento_a", "string", "Nombre del primer alineamiento", true),
                    P("alineamiento_b", "string", "Nombre del segundo alineamiento", true)
                },
                Ejecutar = a =>
                {
                    var doc = DocActivo();
                    var lista = new List<object>();
                    string metodo;
                    using (BloquearParaLeer(doc))
                    using (var tr = doc.Database.TransactionManager.StartTransaction())
                    {
                        var alA = (CivAlignment)tr.GetObject(BuscarAlineamiento(tr, Requerido(a, "alineamiento_a")), OpenMode.ForRead);
                        var alB = (CivAlignment)tr.GetObject(BuscarAlineamiento(tr, Requerido(a, "alineamiento_b")), OpenMode.ForRead);
                        if (alA.ObjectId == alB.ObjectId) throw new ArgumentException("Indica dos alineamientos distintos.");

                        var puntos = new List<Point2d>();
                        metodo = "IntersectWith";
                        try
                        {
                            var pts = new Point3dCollection();
                            alA.IntersectWith(alB, Intersect.OnBothOperands, pts, IntPtr.Zero, IntPtr.Zero);
                            foreach (Point3d p in pts) puntos.Add(new Point2d(p.X, p.Y));
                        }
                        catch (Exception ex) { Historial.Registrar("interseccion_ejes: IntersectWith falló (" + ex.Message + "); se muestrea"); puntos.Clear(); }
                        if (puntos.Count == 0) { metodo = "muestreo 0.5 m"; puntos = CrucesPorMuestreo(alA, alB, 0.5); }

                        foreach (var p in puntos)
                        {
                            double pkA = 0, offA = 0, pkB = 0, offB = 0;
                            try { alA.StationOffset(p.X, p.Y, ref pkA, ref offA); } catch { pkA = double.NaN; }
                            try { alB.StationOffset(p.X, p.Y, ref pkB, ref offB); } catch { pkB = double.NaN; }
                            lista.Add(new { x = N(p.X), y = N(p.Y), pk_a = N(pkA), pk_b = N(pkB) });
                        }
                        tr.Commit();
                    }
                    return new { metodo, n = lista.Count, cruces = lista };
                }
            });

            // ============================================================== escritura
            // 1.25.0: agregar_linea_rotura_superficie y pegar_superficie pasan a ser las acciones 'rotura' y 'pegar' de la
            // herramienta superficie (Herramientas.Superficies.Accion.cs); el puente responde con la sustituta.

            Registrar(new Herramienta
            {
                Nombre = "reconstruir_superficie",
                Descripcion = "Reconstruye una superficie (surface.Rebuild()) y devuelve si sigue desactualizada.",
                Parametros =
                {
                    P("superficie", "string", "Nombre de la superficie", true),
                    P("simular", "boolean", "Con true devuelve lo que haría sin tocar nada")
                },
                Ejecutar = a => Escritura.Ejecutar("reconstruir_superficie", a, ctx =>
                {
                    long ms = 0;
                    string nombre = Requerido(a, "superficie");
                    return CambiarSuperficie(ctx, nombre,
                        (tr, su) => new Dictionary<string, object> { ["superficie"] = su.Name, ["esta_desactualizada"] = Desactualizada(su) },
                        (tr, su) => Desactualizada(su).HasValue ? new Dictionary<string, object> { ["esta_desactualizada"] = false } : new Dictionary<string, object>(),
                        (tr, su) => { var reloj = System.Diagnostics.Stopwatch.StartNew(); su.Rebuild(); ms = reloj.ElapsedMilliseconds; },
                        "Reconstruir la superficie '" + nombre + "'",
                        () => new { ms });
                })
            });

            Registrar(new Herramienta
            {
                Nombre = "crear_superficie_tin",
                Descripcion = "Crea una superficie TIN nueva (TinSurface.Create) a partir de un grupo de puntos del dibujo (PointGroupsDefinition.AddPointGroup) o de un archivo de puntos de texto (PointFilesDefinition.AddPointFile con un formato de archivo de puntos del dibujo, por ejemplo 'PENZD (comma delimited)'), la reconstruye y devuelve puntos, triángulos y extensión. Indica exactamente uno: 'grupo_puntos' o 'archivo'. Si ya existe una superficie con ese nombre responde error sin tocar nada. Los intervalos de curvas de nivel viven en el estilo de superficie (no en la superficie) y no se modifica ni se crea ningún estilo: si se piden sin 'estilo', se usa un estilo del dibujo que ya tenga esos intervalos (±0,001) y dibuje esas curvas en planta (si hay varios: el estilo por defecto si coincide, luego su misma familia, luego orden alfabético); con 'estilo' se respeta siempre y solo se avisa si no coincide. La respuesta lo explica en 'intervalos_curvas' y en 'avisos'.",
                Parametros =
                {
                    P("nombre", "string", "Nombre de la superficie nueva (no debe existir)", true),
                    P("grupo_puntos", "string", "Nombre de un grupo de puntos del dibujo (Prospector → Grupos de puntos). Excluyente con 'archivo'"),
                    P("archivo", "string", "Ruta completa, en la PC de Civil 3D, de un archivo de puntos de texto (PENZD, ENZ...). Excluyente con 'grupo_puntos'"),
                    P("formato_archivo", "string", "Nombre de un formato de archivo de puntos del dibujo, por ejemplo 'PENZD (comma delimited)'. Si falta, se elige uno por las columnas y el separador del archivo y se dice cuál"),
                    P("estilo", "string", "Estilo de superficie del dibujo; se respeta siempre. Si falta y se piden intervalos, un estilo del dibujo con esos intervalos; si no, el estilo por defecto del dibujo"),
                    P("intervalo_curvas_menor", "number", "Intervalo de curvas menores pedido, por ejemplo 1. Sin 'estilo', se elige un estilo del dibujo que ya lo tenga (no se modifica ningún estilo; ver intervalos_curvas)"),
                    P("intervalo_curvas_mayor", "number", "Intervalo de curvas mayores pedido, por ejemplo 5. Sin 'estilo', se elige un estilo del dibujo que ya lo tenga (no se modifica ningún estilo; ver intervalos_curvas)"),
                    P("simular", "boolean", "Con true devuelve lo que haría sin tocar nada (ni copia): antes/despues previstos con el número de puntos del archivo o del grupo")
                },
                Ejecutar = a => Escritura.Ejecutar("crear_superficie_tin", a, ctx =>
                {
                    string nombre = Requerido(a, "nombre");
                    string grupo = Str(a, "grupo_puntos"), archivo = Str(a, "archivo"), formatoPedido = Str(a, "formato_archivo"), estilo = Str(a, "estilo");
                    string origen = SuperficieTin.Origen(grupo, archivo);
                    bool esArchivo = origen == SuperficieTin.OrigenArchivo;
                    double? menor = Tiene(a, "intervalo_curvas_menor") ? Num(a, "intervalo_curvas_menor", 0) : (double?)null;
                    double? mayor = Tiene(a, "intervalo_curvas_mayor") ? Num(a, "intervalo_curvas_mayor", 0) : (double?)null;
                    SuperficieTin.ValidarIntervalos(menor, mayor);
                    var db = ctx.Db;

                    // El archivo se lee aquí (ArbaMcp.Nucleo, sin Civil 3D): líneas de puntos, separador y extensión prevista
                    ResumenArchivoPuntos resumen = null;
                    if (esArchivo)
                    {
                        archivo = Path.GetFullPath(archivo);
                        resumen = ArchivoPuntos.Leer(archivo, formatoPedido);
                        if (resumen.LineasPuntos == 0)
                            throw new ArgumentException("El archivo '" + archivo + "' no tiene ninguna línea con coordenadas legibles (" + resumen.Lineas + " líneas, separador " + (resumen.SeparadorNombre ?? "no detectado") + "). Se esperan columnas como PENZD (punto, este, norte, cota, descripción) separadas por coma, punto y coma, tabulador o espacio.");
                    }

                    ObjectId idEstilo = ObjectId.Null, idGrupo = ObjectId.Null;
                    long puntosGrupo = 0, puntos = 0;
                    int triangulos = -1;
                    string formatoUsado = null, motivoFormato = null, estiloUsado = null;
                    Civ.PointFileFormatCollection formatos = null;
                    Civ.PointFileFormat formato = null;
                    Dictionary<string, object> extension = null;
                    (double? menor, double? mayor) delEstilo = (null, null);
                    string textoOrigen = esArchivo ? "el archivo '" + archivo + "'" : "el grupo de puntos '" + grupo + "'";
                    // 1.17.2: con intervalos pedidos se recorren los estilos del dibujo (solo lectura) para elegir o avisar
                    bool hayIntervalos = menor.HasValue || mayor.HasValue;
                    EleccionEstilo eleccion = null;
                    Dictionary<string, object> resumenIntervalos = null;
                    var esperado = new Dictionary<string, object> { ["existe"] = true };
                    string accionBase = "Crear la superficie TIN '" + nombre + "' desde " + textoOrigen;
                    Escritura.Creacion creacion = null;

                    try
                    {
                        creacion = new Escritura.Creacion
                        {
                            Accion = accionBase + (!string.IsNullOrWhiteSpace(estilo) ? " con el estilo '" + estilo + "'"
                                : hayIntervalos ? " con un estilo del dibujo que tenga las curvas pedidas (o el estilo por defecto si no hay ninguno)"
                                : " con el estilo por defecto del dibujo") + " y reconstruirla",
                            Antes = tr =>
                            {
                                if (!BuscarSuperficieONull(tr, nombre).IsNull) throw new ArgumentException("Ya existe la superficie '" + nombre + "'. Usa listar_superficies.");
                                if (!string.IsNullOrWhiteSpace(estilo))
                                {
                                    idEstilo = BuscarEstiloSuperficie(tr, estilo); estiloUsado = estilo;
                                    var info = LeerEstiloCurvas(tr, idEstilo);
                                    delEstilo = (info?.Menor, info?.Mayor);
                                }
                                if (hayIntervalos)
                                {
                                    var idsPorNombre = new Dictionary<string, ObjectId>(StringComparer.OrdinalIgnoreCase);
                                    var estilos = LeerEstilosCurvas(tr, idsPorNombre);
                                    eleccion = SuperficieTin.ElegirEstilo(estilos, menor, mayor, estiloUsado, EstiloSuperficiePorDefecto(tr));
                                    if (eleccion.Eleccion == EleccionEstilo.Automatica && idsPorNombre.TryGetValue(eleccion.Estilo, out ObjectId idElegido))
                                    {
                                        // Se crea con el estilo elegido; la relectura debe dar ese estilo (regla 4: si no, error sin reintentar)
                                        idEstilo = idElegido; estiloUsado = eleccion.Estilo;
                                        delEstilo = (eleccion.Usado?.Menor, eleccion.Usado?.Mayor);
                                        esperado["estilo"] = estiloUsado;
                                        creacion.Accion = accionBase + " con el estilo '" + estiloUsado + "' (elegido por sus curvas de nivel) y reconstruirla";
                                    }
                                }
                                if (esArchivo)
                                {
                                    formatos = Civ.PointFileFormatCollection.GetPointFileFormats(db);
                                    var disponibles = new List<FormatoPuntos>();
                                    var porNombre = new Dictionary<string, Civ.PointFileFormat>(StringComparer.OrdinalIgnoreCase);
                                    foreach (Civ.PointFileFormat f in formatos)
                                    {
                                        disponibles.Add(new FormatoPuntos { Nombre = f.Name, Delimitador = Api.Leer<string>(f, null, "Delimiter") });
                                        if (!string.IsNullOrEmpty(f.Name)) porNombre[f.Name.Trim()] = f;
                                    }
                                    var elegido = SuperficieTin.ElegirFormato(disponibles, formatoPedido, resumen.Separador, resumen.Columnas, out motivoFormato);
                                    if (elegido == null) throw new ArgumentException(SuperficieTin.MensajeSinFormato(disponibles, resumen.Separador, resumen.Columnas));
                                    formato = porNombre[elegido.Nombre.Trim()];
                                    formatoUsado = elegido.Nombre;
                                    if (string.IsNullOrWhiteSpace(formatoPedido)) ctx.Avisos.Add("Formato de archivo de puntos '" + formatoUsado + "' " + motivoFormato + "; pasa 'formato_archivo' si el archivo usa otro orden de columnas.");
                                }
                                else
                                {
                                    idGrupo = BuscarGrupoPuntos(tr, grupo);
                                    var pg = (Civ.PointGroup)tr.GetObject(idGrupo, OpenMode.ForRead);
                                    puntosGrupo = Convert.ToInt64(pg.PointsCount);
                                    if (puntosGrupo == 0) throw new ArgumentException("El grupo de puntos '" + pg.Name + "' no tiene puntos; una superficie sin puntos no se puede construir. Revisa el grupo en Espacio de herramientas → Prospector → Grupos de puntos.");
                                }
                                return new Dictionary<string, object> { ["superficie"] = nombre, ["existe"] = false, ["puntos"] = 0L };
                            },
                            Prevision = tr =>
                            {
                                var p = new Dictionary<string, object>
                                {
                                    ["existe"] = true,
                                    ["puntos"] = esArchivo ? (long)resumen.LineasPuntos : puntosGrupo,
                                    ["origen"] = origen,
                                    ["estilo"] = estiloUsado ?? "(estilo por defecto del dibujo)"
                                };
                                if (esArchivo) { p["formato_archivo"] = formatoUsado; if (resumen.Extension != null) p["extension"] = resumen.Extension.ComoDiccionario(); }
                                if (eleccion != null)
                                {
                                    // La simulación no devuelve 'datos': la elección del estilo va en 'despues' y en 'avisos'
                                    p["intervalos_curvas"] = SuperficieTin.ResumenIntervalos(menor, mayor, eleccion, eleccion.Usado);
                                    if (eleccion.Motivo != null) ctx.Avisos.Add(eleccion.Motivo);
                                }
                                return p;
                            },
                            Esperado = esperado,
                            Crear = tr =>
                            {
                                var id = idEstilo.IsNull ? Civ.TinSurface.Create(db, nombre) : Civ.TinSurface.Create(nombre, idEstilo);
                                var tin = (Civ.TinSurface)tr.GetObject(id, OpenMode.ForWrite);
                                if (esArchivo) tin.PointFilesDefinition.AddPointFile(archivo, formato);
                                else tin.PointGroupsDefinition.AddPointGroup(idGrupo);
                                tin.Rebuild();
                                return id;
                            },
                            Despues = (tr, id) =>
                            {
                                var su = (CivSurface)tr.GetObject(id, OpenMode.ForRead);
                                extension = ExtensionDe(su, out puntos);
                                try { triangulos = ((Civ.TinSurface)su).GetTinProperties().NumberOfTriangles; }
                                catch (Exception ex) { ctx.Avisos.Add("No se pudo leer el número de triángulos (TinSurface.GetTinProperties): " + ex.Message); }
                                // El estilo se relee de la superficie creada, con sus intervalos y su visibilidad. Desde 1.17.6 con
                                // enlace directo a Autodesk.Civil.DatabaseServices.Entity.StyleId/StyleName (lectura y escritura),
                                // como crear_secciones con SectionView desde 1.13.0. Por reflexión (Api.Leer "StyleId") daba
                                // ObjectId.Null sin error: Autodesk.Civil.DatabaseServices.Surface vuelve a declarar StyleId solo de
                                // escritura y GetProperty encuentra esa (catálogo, consulta de la orquestadora del 17/11/2026;
                                // informe 1.17.2, pasos 2 y 4). El nombre, con DBObject.Name del id (validado en 1.10.1).
                                ObjectId idEstiloLeido = ObjectId.Null;
                                string falloId = null;
                                try { idEstiloLeido = ((Civ.Entity)su).StyleId; if (idEstiloLeido.IsNull) falloId = "id vacío"; }
                                catch (Exception ex) { falloId = ex.GetType().Name + ": " + ex.Message; }
                                var erroresEstilo = new List<string>();
                                var releido = LeerEstiloCurvas(tr, idEstiloLeido, erroresEstilo);
                                string nombreLeido = releido?.Nombre;
                                if (string.IsNullOrWhiteSpace(nombreLeido)) nombreLeido = Seguro(() => ((Civ.Entity)su).StyleName, null);
                                if (!string.IsNullOrWhiteSpace(nombreLeido)) estiloUsado = nombreLeido;
                                if (releido != null) delEstilo = (releido.Menor, releido.Mayor);
                                string avisoRelectura = SuperficieTin.AvisoRelecturaEstilo(eleccion != null, falloId, releido, menor, mayor, erroresEstilo.FirstOrDefault());
                                if (avisoRelectura != null) ctx.Avisos.Add(avisoRelectura);
                                if (falloId != null || erroresEstilo.Count > 0)
                                    Historial.Registrar("crear_superficie_tin: relectura del estilo de '" + nombre + "': " + (falloId != null ? "Entity.StyleId: " + falloId : "id leído")
                                        + (erroresEstilo.Count > 0 ? "; " + erroresEstilo.Count + " fallo(s) al leer el estilo, el primero: " + erroresEstilo[0] : "") + ".");
                                resumenIntervalos = SuperficieTin.ResumenIntervalos(menor, mayor, eleccion, releido ?? eleccion?.Usado);
                                if (eleccion != null && eleccion.Eleccion == EleccionEstilo.PorDefecto)
                                {
                                    // Estilo por defecto: ahora sí se sabe cuál es, y el aviso se rehace con sus intervalos releídos
                                    string aviso = SuperficieTin.AvisoIntervalos(menor, mayor, estiloUsado ?? "por defecto", delEstilo.menor, delEstilo.mayor, new List<string>(), eleccion.DescartadosSinCurvasVisibles);
                                    ctx.Avisos.RemoveAll(x => x.StartsWith("Intervalos de curvas pedidos"));
                                    if (aviso != null) ctx.Avisos.Add(aviso);
                                }
                                var d = new Dictionary<string, object>
                                {
                                    ["superficie"] = su.Name,
                                    ["existe"] = true,
                                    ["puntos"] = puntos,
                                    ["triangulos"] = triangulos < 0 ? (object)null : triangulos,
                                    ["origen"] = origen,
                                    ["estilo"] = estiloUsado,
                                    ["esta_desactualizada"] = Desactualizada(su),
                                    ["extension"] = extension
                                };
                                if (esArchivo) d["formato_archivo"] = formatoUsado;
                                return d;
                            },
                            Verificar = d =>
                            {
                                if (puntos <= 0)
                                    throw new InvalidOperationException("La superficie '" + nombre + "' se creó pero quedó sin puntos (0) tras añadir " + textoOrigen + " y reconstruir; no se reintenta. Revisa el formato del archivo o el grupo de puntos y deshaz con Ctrl+Z si no la quieres. despues=" + Nucleo.Json.Serializar(d));
                            },
                            Extra = () => new
                            {
                                nombre,
                                origen,
                                grupo_puntos = esArchivo ? null : grupo,
                                archivo = esArchivo ? archivo : null,
                                formato_archivo = formatoUsado,
                                formato_elegido_automaticamente = esArchivo && string.IsNullOrWhiteSpace(formatoPedido),
                                estilo = estiloUsado ?? "(estilo por defecto del dibujo)",
                                puntos,
                                triangulos = triangulos < 0 ? (object)null : triangulos,
                                extension,
                                intervalos_curvas = resumenIntervalos,
                                archivo_resumen = resumen?.ComoDiccionario()
                            }
                        };
                        return Escritura.CrearObjeto(ctx, creacion);
                    }
                    finally { try { formatos?.Dispose(); } catch { } }
                })
            });

            // ============================================================== exportación (por comando: no hay API .NET de exportación)
            // 1.25.0: exportar_landxml pasa a ser la acción 'exportar' de la herramienta landxml (Herramientas.LandXml.cs).

            Registrar(new Herramienta
            {
                Nombre = "exportar_imx",
                Descripcion = "Exporta a IMX enviando el comando de exportación (por defecto EXPORTIMX; no hay API .NET directa). Si el comando abre un cuadro de diálogo, el usuario debe completarlo. Devuelve si el archivo apareció.",
                Parametros =
                {
                    P("ruta", "string", "Ruta completa del .imx de salida", true),
                    P("timeout_s", "number", "Segundos máximos de espera (por defecto 300)"),
                    P("comando", "string", "Comando a enviar (por defecto EXPORTIMX)"),
                    P("simular", "boolean", "Con true devuelve lo que haría sin tocar nada")
                },
                EjecutarAsync = a => ExportarPorComando("exportar_imx", a, "EXPORTIMX")
            });
        }
    }
}
