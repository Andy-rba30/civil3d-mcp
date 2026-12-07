using System;
using System.Collections.Generic;
using System.Linq;
using ArbaMcp.Nucleo;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using CivAlignment = Autodesk.Civil.DatabaseServices.Alignment;
using CivProfile = Autodesk.Civil.DatabaseServices.Profile;
using CivSurface = Autodesk.Civil.DatabaseServices.Surface;

namespace ArbaMcp
{
    /// <summary>
    /// 1.30.0 (brecha B-5.1): herramienta 'polilinea', que crea una polilínea 2D (LWPOLYLINE) o 3D en el espacio modelo
    /// para usarla como objetivo de corredor (asignar_objetivos, por su handle), línea de rotura (superficie rotura,
    /// 'polilineas') o contorno (superficie contorno, 'poligono'). En obra se hacía con LISP (entmake) y vértices
    /// calculados fuera.
    ///   accion = 'vertices': una lista de puntos [[x, y], ...] o [[x, y, z], ...].
    ///   accion = 'desde_eje': un vértice en cada progresiva del eje (cada 'paso', los extremos, las extra y, con peralte,
    ///   las progresivas críticas) con 'desplazamiento' y la cota de una superficie, de una rasante (más el peralte del
    ///   eje o una pendiente transversal constante por |desplazamiento|) o constante.
    /// Crea con Escritura.CrearObjeto: simulación sin copia ni cambios, copia terminada antes de escribir, una sola
    /// transacción (una entrada de Deshacer) y relectura del número de vértices, el primer y el último punto (±0,001), la
    /// longitud, la capa y si está cerrada; si no coincide, error sin reintentar. La lógica sin Civil 3D (argumentos,
    /// progresivas, interpolación del peralte, cotas, relectura) está en ArbaMcp.Nucleo.PolilineaEje.
    /// Miembros ya comprobados que se reutilizan: Alignment.PointLocation, Profile.ElevationAt, Surface.FindElevationAtXY,
    /// new Polyline3d(Poly3dType.SimplePoly, puntos, cerrada) (superficie rotura con corredor), Polyline() y AddVertexAt
    /// (vertices de editar_alineamiento), la lectura del peralte de listar_peralte (LeerPeralte) y
    /// Alignment.GetCrossSlopeAtStation (PendienteEnPk; solo para comparar). Nuevos, confirmados en el catálogo y por
    /// verificar en Civil 3D: Polyline.Elevation (escritura), Polyline.Closed (escritura), Polyline.GetPoint3dAt,
    /// Polyline.Length, Polyline3d.Length, Polyline3d.Closed, Polyline3d.GetEnumerator (ids de los vértices) y
    /// PolylineVertex3d.Position.
    /// </summary>
    public static partial class Herramientas
    {
        private const string HerramientaPolilinea = "polilinea";

        private static void RegistrarPolilinea()
        {
            Registrar(new Herramienta
            {
                Nombre = HerramientaPolilinea,
                Descripcion = "Crea una polilínea en el espacio modelo (1.30.0) y devuelve su 'handle', para usarla como objetivo en asignar_objetivos (objetivo = handle), como línea de rotura (superficie accion=rotura, polilineas) o como contorno (superficie accion=contorno, poligono). accion = 'vertices' (vertices [[x, y], ...] o [[x, y, z], ...]; cerrada; tipo 2d (LWPOLYLINE, Polyline con 'elevacion') o 3d (Polyline3d); por defecto 3d si los vértices traen z) o 'desde_eje' (polilínea 3D a lo largo de 'eje' con 'desplazamiento' (m, negativo a la izquierda, como pk_a_punto), de 'desde' a 'hasta' (por defecto el eje entero) cada 'paso' m (por defecto 1, mínimo 0.1), más los dos extremos y 'progresivas_extra'; cota = 'superficie' (con superficie: Surface.FindElevationAtXY), 'rasante' (con perfil: Profile.ElevationAt; con peralte=true suma la pendiente del peralte del eje en ese pk y ese lado × |desplazamiento|, interpolada linealmente entre progresivas críticas, que se añaden como vértices; el segmento sale del lado (carril exterior) o de 'segmento', con los nombres de listar_peralte; o pendiente_transversal en % constante) o 'constante' (valor_cota). Un vértice sin cota (fuera de la superficie o del perfil) es error con sus primeros PK, salvo omitir_sin_cota=true (aviso)). capa: por defecto " + PolilineaEje.CapaPorDefecto + " (se crea si no existe). Simular, copia, una entrada de Deshacer y relectura (vértices, primer y último punto ±0.001, longitud, capa, cerrada); si no coincide, error sin reintentar.",
                Parametros =
                {
                    P("accion", "string", "vertices o desde_eje", true),
                    P("vertices", "json", "vertices: lista [[x, y], ...] o [[x, y, z], ...] (todos con z o ninguno)"),
                    P("cerrada", "boolean", "vertices: true para cerrarla (contornos); por defecto false"),
                    P("tipo", "string", "vertices: 2d (LWPOLYLINE, una elevación) o 3d (una z por vértice); por defecto 3d si los vértices traen z, si no 2d. desde_eje siempre crea 3d"),
                    P("elevacion", "number", "vertices: elevación de la polilínea 2D (por defecto la z común de los vértices o 0); en 3d sin z, la cota de todos"),
                    P("capa", "string", "Capa de la polilínea (por defecto " + PolilineaEje.CapaPorDefecto + "; se crea si no existe)"),
                    P("eje", "string", "desde_eje: nombre del alineamiento (listar_alineamientos)"),
                    P("desplazamiento", "number", "desde_eje: desplazamiento en m, negativo a la izquierda y positivo a la derecha (por defecto 0)"),
                    P("desde", "number", "desde_eje: progresiva inicial (por defecto el inicio del eje)"),
                    P("hasta", "number", "desde_eje: progresiva final (por defecto el final del eje)"),
                    P("paso", "number", "desde_eje: distancia entre vértices en m (por defecto 1; mínimo 0.1)"),
                    P("progresivas_extra", "json", "desde_eje: progresivas que deben ser vértice, por ejemplo [105.2, 230]"),
                    P("cota", "string", "desde_eje: superficie, rasante o constante"),
                    P("superficie", "string", "desde_eje con cota=superficie: nombre de la superficie (listar_superficies)"),
                    P("perfil", "string", "desde_eje con cota=rasante: nombre del perfil del eje (listar_perfiles)"),
                    P("peralte", "boolean", "desde_eje con cota=rasante: true suma el peralte del eje (listar_peralte) × |desplazamiento|"),
                    P("segmento", "string", "desde_eje con peralte: segmento del peralte (enumerados.segmento de listar_peralte); por defecto el carril exterior del lado del desplazamiento"),
                    P("pendiente_transversal", "number", "desde_eje con cota=rasante: pendiente transversal constante en % (negativa: baja hacia fuera), en vez del peralte"),
                    P("valor_cota", "number", "desde_eje con cota=constante: cota de todos los vértices (m)"),
                    P("omitir_sin_cota", "boolean", "desde_eje: true quita los vértices sin cota (con aviso) en vez de dar error"),
                    P("simular", "boolean", "Con true devuelve la polilínea prevista (vértices, longitud, muestra) sin tocar nada")
                },
                Ejecutar = a =>
                {
                    // Los argumentos se leen y validan antes de Escritura.Ejecutar: un error aquí no hace copia ni toca nada
                    string accion = PolilineaEje.Accion(Requerido(a, "accion"));
                    if (accion == PolilineaEje.AccionVertices)
                    {
                        var ov = PolilineaEje.LeerOpcionesVertices(a);
                        var avisos = new List<string>();
                        var plan = PolilineaEje.PlanificarVertices(ov, avisos);   // no necesita el dibujo
                        return Escritura.Ejecutar(HerramientaPolilinea, a, ctx => { ctx.Avisos.AddRange(avisos); return PolilineaDeVertices(ctx, ov, plan); });
                    }
                    var oe = PolilineaEje.LeerOpcionesDesdeEje(a);
                    return Escritura.Ejecutar(HerramientaPolilinea, a, ctx => PolilineaDesdeEje(ctx, oe));
                }
            });
        }

        private static object PolilineaDeVertices(Escritura.Contexto ctx, OpcionesVertices o, PolilineaPrevista plan)
        {
            string accion = "Crear una polilínea " + plan.Tipo.ToUpperInvariant() + (plan.Cerrada ? " cerrada" : "") + " de " + plan.Puntos.Count + " vértices en la capa '" + o.Capa + "'";
            return CrearPolilinea(ctx, o.Capa, accion, tr => plan, () => new Dictionary<string, object>());
        }

        private static object PolilineaDesdeEje(Escritura.Contexto ctx, OpcionesDesdeEje o)
        {
            string cota = o.Cota == PolilineaEje.CotaSuperficie ? "la superficie '" + o.Superficie + "'"
                : o.Cota == PolilineaEje.CotaConstante ? "cota constante " + N(o.ValorCota.Value)
                : "la rasante '" + o.Perfil + "'" + (o.Peralte ? " más el peralte" : o.PendienteTransversal.HasValue ? " más " + N(o.PendienteTransversal.Value) + " %" : "");
            string accion = "Crear una polilínea 3D a lo largo del eje '" + o.Eje + "' con desplazamiento " + N(o.Desplazamiento) + " m y cota de " + cota + ", en la capa '" + o.Capa + "'";
            var calculo = new Dictionary<string, object>();
            return CrearPolilinea(ctx, o.Capa, accion, tr => PlanDesdeEje(tr, o, ctx.Avisos, calculo), () => calculo);
        }

        /// <summary>
        /// Vértices de desde_eje: progresivas del núcleo, punto con Alignment.PointLocation(pk, desplazamiento) y cota de la
        /// superficie, de la rasante (con el peralte o la pendiente transversal) o constante. Rellena 'calculo' con lo que
        /// se usó (rango, segmento, progresivas críticas, omitidos y la comparación del peralte con Civil 3D).
        /// </summary>
        private static PolilineaPrevista PlanDesdeEje(Transaction tr, OpcionesDesdeEje o, List<string> avisos, Dictionary<string, object> calculo)
        {
            var idAl = BuscarAlineamiento(tr, o.Eje);
            var al = (CivAlignment)tr.GetObject(idAl, OpenMode.ForRead);
            var (desde, hasta) = PolilineaEje.Rango(o.Desde, o.Hasta, al.StartingStation, al.EndingStation, al.Name);
            CivSurface su = null;
            CivProfile pr = null;
            if (o.Cota == PolilineaEje.CotaSuperficie) su = (CivSurface)tr.GetObject(BuscarSuperficie(tr, o.Superficie.Trim()), OpenMode.ForRead);
            if (o.Cota == PolilineaEje.CotaRasante) pr = (CivProfile)tr.GetObject(BuscarPerfil(tr, idAl, o.Perfil.Trim()), OpenMode.ForRead);

            TablaPendientes tabla = null;
            string segmento = null;
            var criticas = new List<double>();
            if (o.Peralte)
            {
                var avisosLectura = new HashSet<string>();
                var leido = LeerPeralte(al, avisosLectura);
                avisos.AddRange(avisosLectura);
                if (!leido.TienePeralte)
                    throw new ArgumentException("El eje '" + al.Name + "' no tiene peralte (solo las progresivas de contorno o curvas vacías). Míralo con listar_peralte; aplícalo con aplicar_peralte o usa pendiente_transversal.");
                var estaciones = PolilineaEje.EstacionesDelPeralte(leido, avisos);
                segmento = PolilineaEje.ElegirSegmento(o.Segmento, o.Desplazamiento, Enum.GetNames(typeof(Autodesk.Civil.SuperelevationCrossSegmentType)));
                if (segmento == null) avisos.Add("Desplazamiento 0: el peralte no cambia la cota sobre el eje; la cota es la de la rasante.");
                else
                {
                    string lado = PolilineaEje.AvisoLado(segmento, o.Desplazamiento);
                    if (lado != null) avisos.Add(lado);
                    tabla = PolilineaEje.Tabla(estaciones, segmento);
                    if (tabla.Count == 0)
                        throw new InvalidOperationException("Ninguna progresiva crítica del peralte del eje '" + al.Name + "' tiene el segmento " + segmento + " (SuperelevationCriticalStation.GetSlope). Indica otro 'segmento' (listar_peralte).");
                    criticas = estaciones.Where(e => e.Pendientes.ContainsKey(segmento)).Select(e => e.Progresiva).ToList();
                }
                calculo["segmento"] = segmento;
                calculo["estaciones_peralte"] = estaciones.Count;
            }

            var pks = PolilineaEje.Progresivas(desde, hasta, o.Paso, o.ProgresivasExtra, criticas, avisos);
            var plan = new PolilineaPrevista { Tipo = PolilineaEje.Tipo3d, Cerrada = false };
            var sinCota = new List<double>();
            foreach (double pk in pks)
            {
                double x = 0, y = 0;
                try { al.PointLocation(pk, o.Desplazamiento, ref x, ref y); }
                catch (Exception ex)
                {
                    throw new InvalidOperationException("No se pudo calcular el punto del eje '" + al.Name + "' en " + TablaPi.Progresiva(pk) + " con desplazamiento " + N(o.Desplazamiento)
                        + " (Alignment.PointLocation): " + Raiz(ex).Message + ". No se crea nada.");
                }
                double? z = null;
                switch (o.Cota)
                {
                    case PolilineaEje.CotaSuperficie:
                        try { z = su.FindElevationAtXY(x, y); } catch { z = null; }   // fuera de la superficie FindElevationAtXY lanza
                        break;
                    case PolilineaEje.CotaRasante:
                        double? rasante = null;
                        try { rasante = pr.ElevationAt(pk); } catch { rasante = null; }   // fuera del perfil ElevationAt lanza
                        if (rasante.HasValue) z = PolilineaEje.CotaConPendiente(rasante.Value, tabla != null ? tabla.En(pk) : o.PendienteTransversal, o.Desplazamiento);
                        break;
                    default:
                        z = o.ValorCota;
                        break;
                }
                if (!z.HasValue || double.IsNaN(z.Value) || double.IsInfinity(z.Value)) { sinCota.Add(pk); continue; }
                plan.Progresivas.Add(pk);
                plan.Puntos.Add(new Punto3(x, y, z.Value));
            }

            if (sinCota.Count > 0)
            {
                string fuente = o.Cota == PolilineaEje.CotaSuperficie ? "fuera de la superficie '" + su.Name + "'"
                    : "fuera del perfil '" + pr.Name + "', que va de " + Seguro(() => TablaPi.Progresiva(pr.StartingStation), "?") + " a " + Seguro(() => TablaPi.Progresiva(pr.EndingStation), "?");
                if (!o.OmitirSinCota) throw new InvalidOperationException(PolilineaEje.ErrorSinCota(sinCota, fuente));
                avisos.Add(PolilineaEje.AvisoSinCota(sinCota, fuente));
            }
            if (plan.Puntos.Count < 2)
                throw new InvalidOperationException("Solo " + plan.Puntos.Count + " vértice(s) con cota entre " + TablaPi.Progresiva(desde) + " y " + TablaPi.Progresiva(hasta) + ": una polilínea necesita al menos 2. No se crea nada.");

            calculo["eje"] = al.Name;
            calculo["desplazamiento"] = N(o.Desplazamiento);
            calculo["desde"] = N(desde);
            calculo["hasta"] = N(hasta);
            calculo["paso"] = N(o.Paso);
            calculo["cota"] = o.Cota;
            if (su != null) calculo["superficie"] = su.Name;
            if (pr != null) calculo["perfil"] = pr.Name;
            if (o.PendienteTransversal.HasValue) calculo["pendiente_transversal"] = N(o.PendienteTransversal.Value);
            calculo["progresivas"] = pks.Count;
            calculo["progresivas_criticas_en_rango"] = criticas.Count(c => c > desde + PolilineaEje.ToleranciaProgresiva && c < hasta - PolilineaEje.ToleranciaProgresiva);
            calculo["omitidas_sin_cota"] = sinCota.Count;

            if (tabla != null)
            {
                // Diagnóstico: el peralte interpolado frente al que da Civil 3D en unos pocos vértices (no cambia la polilínea)
                var filas = new List<(double pk, double interpolada, double? civil3d, string error)>();
                foreach (int i in PolilineaEje.IndicesMuestra(plan.Progresivas.Count, PolilineaEje.PuntosComparacionPeralte))
                {
                    double pk = plan.Progresivas[i];
                    double interpolada = tabla.En(pk).Value;
                    try { filas.Add((pk, interpolada, Peralte.PendientePct(PendienteEnPk(al, pk, segmento)), null)); }
                    catch (Exception ex) { filas.Add((pk, interpolada, null, Raiz(ex).GetType().Name + ": " + Raiz(ex).Message)); }
                }
                calculo["comprobacion_peralte"] = PolilineaEje.ResumenComparacion(filas, segmento, avisos);
            }
            return plan;
        }

        /// <summary>
        /// Crea la polilínea con Escritura.CrearObjeto: 'planificar' da los vértices (dentro de la transacción, también al
        /// simular); la entidad se añade al espacio modelo en 'capa' (AsegurarCapa la crea si falta) y se relee en otra
        /// transacción.
        /// </summary>
        private static object CrearPolilinea(Escritura.Contexto ctx, string capa, string accion, Func<Transaction, PolilineaPrevista> planificar, Func<Dictionary<string, object>> extra)
        {
            var db = ctx.Db;
            PolilineaPrevista plan = null;
            var esperado = new Dictionary<string, object>();
            Punto3 primero = default, ultimo = default;
            double longitud = double.NaN;
            string handle = null;

            Dictionary<string, object> Estado(PolilineaPrevista p) => new Dictionary<string, object>
            {
                ["existe"] = true,
                ["tipo"] = p.Tipo,
                ["n_vertices"] = p.Puntos.Count,
                ["cerrada"] = p.Cerrada,
                ["capa"] = capa,
                ["capa_existe"] = true,
                ["primer_punto"] = PolilineaEje.Lista(p.Puntos[0]),
                ["ultimo_punto"] = PolilineaEje.Lista(p.Puntos[p.Puntos.Count - 1]),
                ["longitud"] = N(p.Longitud)
            };

            return Escritura.CrearObjeto(ctx, new Escritura.Creacion
            {
                Accion = accion,
                Antes = tr =>
                {
                    var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                    return new Dictionary<string, object> { ["existe"] = false, ["capa"] = capa, ["capa_existe"] = lt.Has(capa) };
                },
                Prevision = tr =>
                {
                    plan = planificar(tr);
                    var e = Estado(plan);
                    foreach (var k in new[] { "existe", "tipo", "n_vertices", "cerrada", "capa", "capa_existe" }) esperado[k] = e[k];
                    var calculo = extra();
                    if (calculo.Count > 0) e["calculo"] = calculo;
                    e["muestra"] = PolilineaEje.Muestra(plan);
                    return e;
                },
                Esperado = esperado,
                Crear = tr =>
                {
                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                    var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
                    var idCapa = AsegurarCapa(tr, db, capa);
                    Entity ent;
                    if (plan.EsTresD)
                    {
                        var pts = new Point3dCollection();
                        foreach (var p in plan.Puntos) pts.Add(new Point3d(p.X, p.Y, p.Z));
                        ent = new Polyline3d(Poly3dType.SimplePoly, pts, plan.Cerrada);
                    }
                    else
                    {
                        var pl = new Polyline();
                        for (int i = 0; i < plan.Puntos.Count; i++) pl.AddVertexAt(i, new Point2d(plan.Puntos[i].X, plan.Puntos[i].Y), 0, 0, 0);
                        pl.Elevation = plan.Elevacion;
                        pl.Closed = plan.Cerrada;
                        ent = pl;
                    }
                    ent.LayerId = idCapa;
                    var id = ms.AppendEntity(ent);
                    tr.AddNewlyCreatedDBObject(ent, true);
                    return id;
                },
                Despues = (tr, id) =>
                {
                    var o = tr.GetObject(id, OpenMode.ForRead);
                    string tipo;
                    int n = 0;
                    bool cerrada;
                    if (o is Polyline3d p3)
                    {
                        tipo = PolilineaEje.Tipo3d;
                        cerrada = p3.Closed;
                        try
                        {
                            // Los vértices de una Polyline3d son objetos aparte: se recorren sus ids (por verificar en Civil 3D)
                            foreach (ObjectId idV in p3)
                            {
                                var v = (PolylineVertex3d)tr.GetObject(idV, OpenMode.ForRead);
                                var q = new Punto3(v.Position.X, v.Position.Y, v.Position.Z);
                                if (n == 0) primero = q;
                                ultimo = q;
                                n++;
                            }
                        }
                        catch (Exception ex)
                        {
                            // Respaldo con miembros de Curve: en una SimplePoly el parámetro i es el vértice i (EndParam = n − 1, o n si está cerrada)
                            ctx.Avisos.Add("No se pudieron recorrer los vértices de la polilínea 3D (Polyline3d.GetEnumerator / PolylineVertex3d.Position: " + Raiz(ex).Message
                                + "); se releyó con Curve.EndParam y GetPointAtParameter.");
                            n = (int)Math.Round(p3.EndParam) + (cerrada ? 0 : 1);
                            var a0 = p3.GetPointAtParameter(0); var an = p3.GetPointAtParameter(n - 1);
                            primero = new Punto3(a0.X, a0.Y, a0.Z);
                            ultimo = new Punto3(an.X, an.Y, an.Z);
                        }
                        longitud = p3.Length;
                    }
                    else if (o is Polyline pl)
                    {
                        tipo = PolilineaEje.Tipo2d;
                        n = pl.NumberOfVertices;
                        if (n > 0)
                        {
                            var a0 = pl.GetPoint3dAt(0); var an = pl.GetPoint3dAt(n - 1);
                            primero = new Punto3(a0.X, a0.Y, a0.Z);
                            ultimo = new Punto3(an.X, an.Y, an.Z);
                        }
                        cerrada = pl.Closed;
                        longitud = pl.Length;
                    }
                    else throw new InvalidOperationException("El objeto creado es " + o.GetType().Name + ", no una polilínea. No se reintenta.");
                    handle = id.Handle.ToString();
                    var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                    return new Dictionary<string, object>
                    {
                        ["existe"] = true,
                        ["handle"] = handle,
                        ["tipo"] = tipo,
                        ["n_vertices"] = n,
                        ["cerrada"] = cerrada,
                        ["capa"] = ((Entity)o).Layer,
                        ["capa_existe"] = lt.Has(capa),
                        ["primer_punto"] = n > 0 ? PolilineaEje.Lista(primero) : null,
                        ["ultimo_punto"] = n > 0 ? PolilineaEje.Lista(ultimo) : null,
                        ["longitud"] = N(longitud)
                    };
                },
                Verificar = despues =>
                {
                    var dif = PolilineaEje.DiferenciasRelectura(plan, primero, ultimo, longitud);
                    if (dif.Count > 0)
                        throw new InvalidOperationException("El dibujo no refleja la polilínea pedida (handle " + handle + "): " + string.Join("; ", dif) + ". No se reintenta; quítala con _.UNDO 1 si hace falta.");
                },
                Extra = () =>
                {
                    var d = new Dictionary<string, object>
                    {
                        ["handle"] = handle,
                        ["tipo"] = plan.Tipo,
                        ["capa"] = capa,
                        ["n_vertices"] = plan.Puntos.Count,
                        ["longitud"] = N(plan.Longitud)
                    };
                    var calculo = extra();
                    if (calculo.Count > 0) d["calculo"] = calculo;
                    d["muestra"] = PolilineaEje.Muestra(plan);
                    d["siguiente_paso"] = "Usa el handle '" + handle + "' como objetivo en asignar_objetivos (objetivo), como línea de rotura en superficie accion=rotura (polilineas) o como contorno en superficie accion=contorno (poligono). No la borres mientras la use un corredor o una superficie.";
                    return d;
                }
            });
        }
    }
}
