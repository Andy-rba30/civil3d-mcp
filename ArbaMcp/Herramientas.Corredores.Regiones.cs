using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using ArbaMcp.Nucleo;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.ApplicationServices;
using CivAlignment = Autodesk.Civil.DatabaseServices.Alignment;
using Civ = Autodesk.Civil.DatabaseServices;

namespace ArbaMcp
{
    /// <summary>
    /// 1.25.0 (bloque B, P§6 bis): herramienta 'regiones' con acciones sobre las regiones de una línea base de corredor:
    /// dividir (absorbe dividir_region; nombra «R02», «R03»...), rango (absorbe establecer_rango_region), renombrar, borrar
    /// (BaselineRegionCollection.Remove/RemoveAt por reflexión: la API COM no lo tiene), rehacer (rehace el corredor con un
    /// plan, copiando ensamblajes, frecuencias y objetivos de las regiones que se conservan), estilo_codigos (estilo de
    /// códigos del corredor) y verificar (lectura: la normal al eje cada 0,25 m contra los objetivos de desplazamiento; la
    /// geometría está en ArbaMcp.Nucleo.VerificacionRegiones). Borrar y rehacer son excepciones a «ninguna herramienta borra
    /// ni recrea regiones», aprobadas por el dueño en PLAN_1.25.md; las dos exigen 'confirmar'.
    /// </summary>
    public static partial class Herramientas
    {
        private const string HerramientaRegiones = "regiones";
        private static readonly string[] AccionesRegiones = { "dividir", "rango", "renombrar", "borrar", "rehacer", "estilo_codigos", "verificar" };

        /// <summary>La línea base pedida o, si falta, la única del corredor (error con la lista si hay varias).</summary>
        private static Civ.Baseline LineaBaseOUnica(Civ.Corridor cor, string nombre)
        {
            if (!string.IsNullOrWhiteSpace(nombre)) return BuscarLineaBase(cor, nombre);
            var l = cor.Baselines.Cast<Civ.Baseline>().ToList();
            if (l.Count == 1) return l[0];
            throw new ArgumentException("El corredor '" + cor.Name + "' tiene " + l.Count + " líneas base: indica 'linea_base' (" + string.Join(", ", l.Select(b => b.Name)) + "). Usa listar_corredores.");
        }

        private static List<Civ.BaselineRegion> RegionesDe(Civ.Baseline bl) => bl.BaselineRegions.Cast<Civ.BaselineRegion>().ToList();

        /// <summary>
        /// Validación de la 1.25.0 (F3): posición de 'reg' en RegionesDe(bl), por nombre y rango. Cada recorrido de
        /// BaselineRegions devuelve objetos nuevos: con ReferenceEquals la previsión de renombrar y borrar nunca reconocía
        /// la región y respondía un falso «El dibujo no refleja el cambio».
        /// </summary>
        private static int IndiceRegion(List<Civ.BaselineRegion> regiones, Civ.BaselineRegion reg)
            => PlanRegiones.IndiceRegion(regiones.Select(r => (r.Name, r.StartStation, r.EndStation)).ToList(), reg.Name, reg.StartStation, reg.EndStation);

        private static Dictionary<string, object> EstadoRegiones(Transaction tr, Civ.Baseline bl) => new Dictionary<string, object>
        {
            ["linea_base"] = bl.Name,
            ["n_regiones"] = bl.BaselineRegions.Count,
            ["regiones"] = RegionesDe(bl).Select(r => r.Name + " [" + N(r.StartStation) + "-" + N(r.EndStation) + "] " + NombreDe(tr, r.AssemblyId)).ToList()
        };

        /// <summary>
        /// Una asignación de objetivos (los argumentos de un elemento de asignar_objetivos, sin región ni línea base) sobre
        /// una región: lo usan crear_corredor con 'regiones' y regiones (rehacer).
        /// </summary>
        private static void AplicarAsignacionEnRegion(Transaction tr, Database db, Civ.Corridor cor, Civ.BaselineRegion reg, JsonElement e, string donde)
        {
            try
            {
                string sub = Requerido(e, "subensamblaje"), tipo = NormalizarTipoObjetivo(Requerido(e, "tipo"));
                Requerido(e, "objetivo");
                var (col, info) = BuscarObjetivoInfo(tr, reg, sub, tipo, Str(e, "grupo"), Str(e, "parametro"));
                var ids = ResolverObjetivos(tr, db, tipo, ObjetivosMultiples.LeerNombres(e, "objetivo"), Str(e, "alineamiento_del_perfil"), Bool(e, "agregar", false), IdsObjetivo(info));
                ComprobarNoSuperficieDelCorredor(tr, cor, tipo, ids);
                info.TargetIds = ids;
                string opcion = Str(e, "opcion");
                if (!string.IsNullOrWhiteSpace(opcion) && OpcionDeObjetivo.Aplicable(ids.Count) && Enum.TryParse<Civ.SubassemblyTargetToOption>(OpcionApi(opcion), true, out var opt)) info.TargetToOption = opt;
                if (Tiene(e, "mismo_lado")) info.UseSameSideTarget = Bool(e, "mismo_lado", false);
                reg.SetTargets(col);
            }
            catch (ArgumentException ex) { throw new ArgumentException(donde + ": " + ex.Message); }
        }

        // ------------------------------------------------------------------ verificar (lectura)
        /// <summary>Puntos en planta de un objetivo de desplazamiento cada 'paso' m (eje, polilínea o línea característica); null si no se sabe leer.</summary>
        private static List<Punto2> PuntosObjetivo(Transaction tr, ObjectId id, double paso)
        {
            var o = tr.GetObject(id, OpenMode.ForRead);
            var l = new List<Punto2>();
            if (o is CivAlignment al)
            {
                double ini = al.StartingStation, fin = al.EndingStation;
                for (double s = ini; ; s += paso)
                {
                    double t = Math.Min(s, fin), x = 0, y = 0;
                    al.PointLocation(t, 0, ref x, ref y);
                    l.Add(new Punto2(x, y));
                    if (t >= fin) break;
                }
                return l;
            }
            if (o is Civ.FeatureLine fl)
            {
                foreach (Autodesk.AutoCAD.Geometry.Point3d p in fl.GetPoints(Autodesk.Civil.FeatureLinePointType.AllPoints)) l.Add(new Punto2(p.X, p.Y));
                return l;
            }
            if (o is Curve c)
            {
                double largo = c.GetDistanceAtParameter(c.EndParam);
                for (double d = 0; ; d += paso)
                {
                    var p = c.GetPointAtDist(Math.Min(d, largo));
                    l.Add(new Punto2(p.X, p.Y));
                    if (d >= largo) break;
                }
                return l;
            }
            return null;
        }

        /// <summary>Orden de un subensamblaje en su grupo (por nombre), para encadenar las piezas del mismo lado.</summary>
        private static int OrdenEnGrupo(Transaction tr, ObjectId idAsm, string grupo, string sub)
        {
            try
            {
                var asm = (Civ.Assembly)tr.GetObject(idAsm, OpenMode.ForRead);
                foreach (Civ.AssemblyGroup g in asm.Groups)
                {
                    if (grupo != null && !string.Equals(g.Name, grupo, StringComparison.OrdinalIgnoreCase)) continue;
                    int k = 0;
                    foreach (ObjectId id in g.GetSubassemblyIds())
                    {
                        if (tr.GetObject(id, OpenMode.ForRead) is Civ.Subassembly s && string.Equals(s.Name, sub, StringComparison.OrdinalIgnoreCase)) return k;
                        k++;
                    }
                }
            }
            catch { }
            return int.MaxValue;
        }

        private static object VerificarRegiones(JsonElement a)
        {
            var doc = DocActivo();
            string corredor = Requerido(a, "corredor");
            double paso = Tiene(a, "paso") ? Num(a, "paso", VerificacionRegiones.PasoPorDefecto) : VerificacionRegiones.PasoPorDefecto;
            double alcance = Tiene(a, "alcance") ? Num(a, "alcance", 60) : 60;
            var resultados = new List<object>();
            var avisos = new List<string>();
            using (BloquearParaLeer(doc))
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var cor = (Civ.Corridor)tr.GetObject(BuscarCorredor(tr, corredor), OpenMode.ForRead);
                var bl = LineaBaseOUnica(cor, Str(a, "linea_base"));
                var eje = (CivAlignment)tr.GetObject(bl.AlignmentId, OpenMode.ForRead);
                var regiones = string.IsNullOrWhiteSpace(Str(a, "region")) ? RegionesDe(bl) : new List<Civ.BaselineRegion> { BuscarRegion(bl, Str(a, "region")) };
                var cache = new Dictionary<ObjectId, List<Punto2>>();
                foreach (var reg in regiones)
                {
                    var pks = VerificacionRegiones.Progresivas(reg.StartStation, reg.EndStation, paso);
                    // La normal al eje (hacia la derecha) en cada progresiva
                    var normales = new List<(double pk, Punto2 p, Punto2 n)>();
                    foreach (var pk in pks)
                    {
                        try
                        {
                            double x0 = 0, y0 = 0, x1 = 0, y1 = 0;
                            eje.PointLocation(pk, 0, ref x0, ref y0);
                            eje.PointLocation(pk, 1, ref x1, ref y1);
                            double dx = x1 - x0, dy = y1 - y0, m = Math.Sqrt(dx * dx + dy * dy);
                            if (m > 1e-9) normales.Add((pk, new Punto2(x0, y0), new Punto2(dx / m, dy / m)));
                        }
                        catch { }
                    }
                    var objs = new List<ObjetivoMuestreado>();
                    foreach (Civ.SubassemblyTargetInfo info in reg.GetTargets())
                    {
                        if (TipoObjetivo(info) != "desplazamiento") continue;
                        var ids = IdsObjetivo(info);
                        string grupo = info.AssemblyGroupName ?? GrupoDeSubensamblaje(tr, reg.AssemblyId, info.SubassemblyName);
                        var o = new ObjetivoMuestreado
                        {
                            Subensamblaje = info.SubassemblyName, Grupo = grupo, Parametro = info.LogicalName,
                            Lado = LadoDeSubensamblaje(tr, reg.AssemblyId, grupo, info.SubassemblyName, info.LogicalName) ?? "ninguno",
                            Orden = OrdenEnGrupo(tr, reg.AssemblyId, grupo, info.SubassemblyName),
                            Objetivos = ids.Select(id => TextoObjeto(tr, id)).ToList()
                        };
                        var geom = new List<List<Punto2>>();
                        foreach (var id in ids)
                        {
                            if (!cache.TryGetValue(id, out var pts))
                            {
                                try { pts = PuntosObjetivo(tr, id, Math.Min(0.5, paso)); }
                                catch (Exception ex) { pts = null; avisos.Add("No se pudo leer la geometría del objetivo " + TextoObjeto(tr, id) + ": " + Raiz(ex).Message); }
                                if (pts == null) avisos.Add("El objetivo " + TextoObjeto(tr, id) + " de '" + info.SubassemblyName + "' no es un eje, una polilínea ni una línea característica: no se verifica.");
                                cache[id] = pts;
                            }
                            if (pts != null) geom.Add(pts);
                        }
                        if (ids.Count == 0) { foreach (var nm in normales) o.Desplazamientos[nm.pk] = null; objs.Add(o); continue; }
                        if (geom.Count == 0) continue;
                        foreach (var nm in normales)
                            o.Desplazamientos[nm.pk] = VerificacionRegiones.Elegir(geom.SelectMany(g => VerificacionRegiones.CortesNormal(nm.p, nm.n, g, alcance)), o.Lado);
                        objs.Add(o);
                    }
                    if (objs.Count == 0) avisos.Add("La región '" + reg.Name + "' no tiene objetivos de desplazamiento: nada que verificar.");
                    resultados.Add(VerificacionRegiones.Analizar(reg.Name, reg.StartStation, reg.EndStation, paso, objs));
                }
                tr.Commit();
                return new
                {
                    corredor = cor.Name,
                    linea_base = bl.Name,
                    paso,
                    alcance,
                    ok = resultados.All(r => (bool)((Dictionary<string, object>)r)["ok"]),
                    regiones = resultados,
                    criterio = "Normal al eje cada " + paso.ToString(CultureInfo.InvariantCulture) + " m contra los objetivos de desplazamiento: sin objetivo (la normal no lo corta), lado equivocado (del otro lado del eje o a menos de 1 mm) y ancho menor de " + VerificacionRegiones.AnchoMinimo.ToString(CultureInfo.InvariantCulture) + " m con la pieza anterior del mismo lado. Solo lee: no reconstruye ni cambia nada.",
                    avisos = avisos.Count > 0 ? avisos : null
                };
            }
        }

        // ------------------------------------------------------------------ rehacer
        private sealed class ObjetivoCopiado
        {
            public string Sub, Grupo, Parametro, Tipo, OpcionApi; public bool? MismoLado; public List<ObjectId> Ids;
        }

        private sealed class RegionCopiada
        {
            public string Nombre; public double Inicio, Fin; public ObjectId Ensamblaje;
            public Dictionary<string, object> Frecuencias; public List<ObjetivoCopiado> Objetivos = new List<ObjetivoCopiado>();
            public List<double> Estaciones = new List<double>();
        }

        private static RegionCopiada CopiarRegion(Transaction tr, Civ.BaselineRegion r)
        {
            var c = new RegionCopiada { Nombre = r.Name, Inicio = r.StartStation, Fin = r.EndStation, Ensamblaje = r.AssemblyId, Frecuencias = EstadoFrecuencias(r) };
            c.Estaciones = Seguro(() => r.AdditionalStations().ToList(), new List<double>());
            foreach (Civ.SubassemblyTargetInfo info in r.GetTargets())
                c.Objetivos.Add(new ObjetivoCopiado
                {
                    Sub = info.SubassemblyName, Grupo = info.AssemblyGroupName, Parametro = info.LogicalName, Tipo = TipoObjetivo(info),
                    OpcionApi = Seguro(() => info.TargetToOption.ToString(), null), MismoLado = Seguro(() => (bool?)info.UseSameSideTarget, null), Ids = IdsObjetivo(info)
                });
            return c;
        }

        private static object JsonDeCopia(Transaction tr, RegionCopiada c) => new
        {
            nombre = c.Nombre, inicio = N(c.Inicio), fin = N(c.Fin), ensamblaje = NombreDe(tr, c.Ensamblaje), frecuencias = c.Frecuencias,
            objetivos = c.Objetivos.Select(o => new { subensamblaje = o.Sub, grupo = o.Grupo, parametro = o.Parametro, tipo = o.Tipo, opcion = o.OpcionApi, mismo_lado = o.MismoLado, objetivos = o.Ids.Select(id => TextoObjeto(tr, id)).ToList(), handles = o.Ids.Select(id => id.Handle.ToString()).ToList() }).ToList()
        };

        /// <summary>Pone en la región nueva los objetivos de la vieja, por subensamblaje, parámetro y tipo.</summary>
        private static int PonerObjetivosCopiados(Transaction tr, Civ.BaselineRegion reg, RegionCopiada vieja, List<string> avisos)
        {
            var col = reg.GetTargets();
            int n = 0;
            foreach (Civ.SubassemblyTargetInfo info in col)
            {
                var o = vieja.Objetivos.FirstOrDefault(x => string.Equals(x.Sub, info.SubassemblyName, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(x.Parametro, info.LogicalName, StringComparison.OrdinalIgnoreCase) && x.Tipo == TipoObjetivo(info)
                    && (x.Grupo == null || info.AssemblyGroupName == null || string.Equals(x.Grupo, info.AssemblyGroupName, StringComparison.OrdinalIgnoreCase)));
                if (o == null) continue;
                var ids = new ObjectIdCollection();
                foreach (var id in o.Ids.Where(x => !Seguro(() => x.IsErased, true))) ids.Add(id);
                info.TargetIds = ids;
                if (o.OpcionApi != null && OpcionDeObjetivo.Aplicable(ids.Count) && Enum.TryParse<Civ.SubassemblyTargetToOption>(o.OpcionApi, true, out var opt)) info.TargetToOption = opt;
                if (o.MismoLado.HasValue) info.UseSameSideTarget = o.MismoLado.Value;
                if (ids.Count > 0) n++;   // auditoría de la 1.25.0 (H2): solo cuentan los parámetros con algún objetivo
            }
            reg.SetTargets(col);
            int conObjetivo = PlanRegiones.ConObjetivo(vieja.Objetivos.Select(x => x.Ids.Count));
            if (n < conObjetivo)
                avisos.Add("La región '" + reg.Name + "' recibió " + n + " de los " + conObjetivo + " objetivos de '" + vieja.Nombre + "' (los demás no tienen la misma pieza en el ensamblaje o su objetivo ya no existe): revísala con listar_objetivos.");
            return n;
        }

        // ------------------------------------------------------------------ registro
        private static void RegistrarRegiones()
        {
            Registrar(new Herramienta
            {
                Nombre = HerramientaRegiones,
                EsLectura = a => string.Equals((Argumentos.Str(a, "accion") ?? "").Trim(), "verificar", StringComparison.OrdinalIgnoreCase),
                Descripcion = "Acciones sobre las regiones de una línea base de corredor (1.25.0; absorbe dividir_region y establecer_rango_region). accion = 'dividir' (region, pk; la nueva se llama como la siguiente libre: R01 → R02, nunca «[Copiar]», o 'nombre'), 'rango' (region, inicio y/o fin; falla si solapa o sale de la línea base), 'renombrar' (region, nombre), 'borrar' (region, confirmar = el nombre de la región; BaselineRegionCollection.Remove por la API .NET: si no existe, error que propone 'rehacer'), 'rehacer' (plan, confirmar = el nombre del corredor: rehace el corredor con el plan [{\"region_vieja\": \"R01\" | null, \"desde\": 0, \"hasta\": 120, \"ensamblaje\": opcional, \"frecuencias\": opcional, \"objetivos\": opcional}] copiando ensamblajes, frecuencias y objetivos de las regiones viejas, guarda una copia JSON de las regiones en backups\\ y reconstruye; si el corredor tiene superficies se pierden: exige quitar_superficies=true), 'estilo_codigos' (estilo_codigos: estilo de códigos del corredor; con «Basic» el corredor no se ve en el estilo visual realista) y 'verificar' (solo lee, sin entrada en Deshacer: traza la normal al eje cada 'paso' m, 0,25 por defecto, y da por región y pieza los tramos sin objetivo, con el lado equivocado o con un ancho menor de 1 cm con la pieza anterior del mismo lado, y los límites de región válidos). Las escrituras: simular, copia, una entrada de Deshacer, relectura y verificación. 'linea_base' por defecto la única del corredor.",
                Parametros =
                {
                    P("accion", "string", "dividir, rango, renombrar, borrar, rehacer, estilo_codigos o verificar", true),
                    P("corredor", "string", "Nombre del corredor (ver listar_corredores)", true),
                    P("linea_base", "string", "Línea base; por defecto la única del corredor"),
                    P("region", "string", "Nombre o índice de la región (listar_regiones). En verificar, sin ella se verifican todas"),
                    P("pk", "number", "dividir: progresiva de corte, dentro de la región"),
                    P("inicio", "number", "rango: nueva progresiva inicial (si se omite, no cambia)"),
                    P("fin", "number", "rango: nueva progresiva final (si se omite, no cambia)"),
                    P("nombre", "string", "renombrar: nombre nuevo; dividir: nombre de la región nueva (por defecto el siguiente libre: R02...)"),
                    P("plan", "json", "rehacer: lista de tramos en orden [{\"region_vieja\": \"R01\", \"desde\": 0, \"hasta\": 120}, {\"region_vieja\": null, \"desde\": 125, \"hasta\": 300, \"ensamblaje\": \"Seccion B\"}]. 'region_vieja' (nombre o índice) copia su ensamblaje, frecuencias y objetivos; sin ella, 'ensamblaje' es obligatorio; ensamblaje null = tramo sin región"),
                    P("confirmar", "string", "borrar: el nombre de la región; rehacer: el nombre del corredor. Confirmación explícita del usuario"),
                    P("quitar_superficies", "boolean", "rehacer: con true acepta que las superficies del corredor se pierdan (habrá que crearlas otra vez con crear_superficies_corredor)"),
                    P("estilo_codigos", "string", "estilo_codigos: nombre del estilo de conjunto de códigos (Styles.CodeSetStyles)"),
                    P("paso", "number", "verificar: separación de las normales en m (por defecto 0.25)"),
                    P("alcance", "number", "verificar: hasta cuántos metros a cada lado del eje se buscan los objetivos (por defecto 60)"),
                    P("simular", "boolean", "Con true devuelve lo que haría sin tocar nada")
                },
                Ejecutar = a =>
                {
                    string accion = (Requerido(a, "accion") ?? "").Trim().ToLowerInvariant();
                    if (!AccionesRegiones.Contains(accion)) throw new ArgumentException("accion '" + accion + "' no existe. Acciones: " + string.Join(", ", AccionesRegiones) + ".");
                    if (accion == "verificar") return VerificarRegiones(a);
                    return Escritura.Ejecutar(HerramientaRegiones, a, ctx => EjecutarAccionRegiones(ctx, a, accion));
                }
            });
        }

        private static object EjecutarAccionRegiones(Escritura.Contexto ctx, JsonElement a, string accion)
        {
            string corredor = Requerido(a, "corredor"), lineaBase = Str(a, "linea_base");
            switch (accion)
            {
                case "dividir":
                {
                    string region = Requerido(a, "region");
                    double pk = Num(a, "pk", double.NaN);
                    if (double.IsNaN(pk)) throw new ArgumentException("Falta el parámetro obligatorio 'pk'.");
                    string nombreNueva = null;
                    return CambiarCorredor(ctx, corredor, (tr, cor) => EstadoRegiones(tr, LineaBaseOUnica(cor, lineaBase)),
                        (tr, cor) =>
                        {
                            var bl = LineaBaseOUnica(cor, lineaBase);
                            var reg = BuscarRegion(bl, region);
                            if (pk <= reg.StartStation + 1e-6 || pk >= reg.EndStation - 1e-6)
                                throw new ArgumentException("La progresiva " + pk + " debe estar estrictamente dentro de la región '" + reg.Name + "' (" + N(reg.StartStation) + "-" + N(reg.EndStation) + ").");
                            var nombres = RegionesDe(bl).Select(r => r.Name).ToList();
                            nombreNueva = string.IsNullOrWhiteSpace(Str(a, "nombre")) ? PlanRegiones.Siguiente(reg.Name, nombres) : Str(a, "nombre").Trim();
                            if (nombres.Contains(nombreNueva, StringComparer.OrdinalIgnoreCase)) throw new ArgumentException("Ya hay una región '" + nombreNueva + "' en la línea base '" + bl.Name + "'. Pasa otro 'nombre'.");
                            var e = EstadoRegiones(tr, bl);
                            e["n_regiones"] = bl.BaselineRegions.Count + 1;
                            e.Remove("regiones");
                            return e;
                        },
                        (tr, cor) =>
                        {
                            var bl = LineaBaseOUnica(cor, lineaBase);
                            var reg = BuscarRegion(bl, region);
                            double finAntiguo = reg.EndStation;
                            // revisión: el éxito de Split se mide por el número de regiones, y la nueva es la que no estaba antes
                            var antesSplit = RegionesDe(bl).Select(r => (r.Name, r.StartStation, r.EndStation)).ToList();
                            Civ.BaselineRegion nueva = null;
                            bool partida = false;
                            try { reg.Split(pk); partida = bl.BaselineRegions.Count > antesSplit.Count; }
                            catch (MissingMethodException) { partida = false; }
                            catch (NotImplementedException) { partida = false; }
                            if (partida)
                                nueva = RegionesDe(bl).FirstOrDefault(r => !antesSplit.Any(x => x.Name == r.Name && Math.Abs(x.StartStation - r.StartStation) < 1e-6 && Math.Abs(x.EndStation - r.EndStation) < 1e-6)
                                                                         && !string.Equals(r.Name, reg.Name, StringComparison.Ordinal));
                            else
                            {
                                reg.EndStation = pk;
                                nueva = bl.BaselineRegions.Add(nombreNueva, reg.AssemblyId, pk, finAntiguo);
                                var sReg = reg.AppliedAssemblySetting; var sNueva = nueva.AppliedAssemblySetting;
                                if (sReg != null && sNueva != null)
                                {
                                    sNueva.FrequencyAlongTangents = sReg.FrequencyAlongTangents; sNueva.FrequencyAlongCurves = sReg.FrequencyAlongCurves;
                                    sNueva.FrequencyAlongSpirals = sReg.FrequencyAlongSpirals; sNueva.FrequencyAlongProfileCurves = sReg.FrequencyAlongProfileCurves;
                                }
                                try { nueva.SetTargets(reg.GetTargets()); }
                                catch (Exception ex) { ctx.Avisos.Add("No se copiaron los objetivos a la región nueva: " + ex.Message + ". Asígnalos con asignar_objetivo."); }
                            }
                            // 1.25.0: Split la llama «R01 [Copiar]»; se le pone el nombre siguiente
                            if (nueva == null) ctx.Avisos.Add("Split partió la región pero no se reconoció cuál es la nueva: renómbrala con regiones accion=renombrar (mira listar_regiones).");
                            else if (!string.Equals(nueva.Name, nombreNueva, StringComparison.Ordinal))
                            {
                                try { nueva.Name = nombreNueva; }
                                catch (Exception ex) { ctx.Avisos.Add("No se pudo llamar '" + nombreNueva + "' a la región nueva (BaselineRegion.Name): " + Raiz(ex).Message + "; queda '" + nueva.Name + "'."); nombreNueva = nueva.Name; }
                            }
                        },
                        "Dividir la región '" + region + "' en la progresiva " + pk.ToString(CultureInfo.InvariantCulture),
                        () => new { region_nueva = nombreNueva });
                }
                case "rango":
                {
                    string region = Requerido(a, "region");
                    if (!Tiene(a, "inicio") && !Tiene(a, "fin")) throw new ArgumentException("Indica 'inicio', 'fin' o ambos.");
                    double? inicio = Tiene(a, "inicio") ? Num(a, "inicio", 0) : (double?)null;
                    double? fin = Tiene(a, "fin") ? Num(a, "fin", 0) : (double?)null;
                    return CambiarCorredor(ctx, corredor,
                        (tr, cor) => { var reg = BuscarRegion(LineaBaseOUnica(cor, lineaBase), region); return new Dictionary<string, object> { ["region"] = reg.Name, ["inicio"] = N(reg.StartStation), ["fin"] = N(reg.EndStation) }; },
                        (tr, cor) =>
                        {
                            var bl = LineaBaseOUnica(cor, lineaBase);
                            var reg = BuscarRegion(bl, region);
                            double i = inicio ?? reg.StartStation, f = fin ?? reg.EndStation;
                            ComprobarSolape(bl, reg, i, f);
                            return new Dictionary<string, object> { ["inicio"] = N(i), ["fin"] = N(f) };
                        },
                        (tr, cor) =>
                        {
                            var reg = BuscarRegion(LineaBaseOUnica(cor, lineaBase), region);
                            if (inicio.HasValue && inicio.Value >= reg.EndStation && fin.HasValue) { reg.EndStation = fin.Value; reg.StartStation = inicio.Value; }
                            else { if (inicio.HasValue) reg.StartStation = inicio.Value; if (fin.HasValue) reg.EndStation = fin.Value; }
                        },
                        "Cambiar el rango de la región '" + region + "' a " + (inicio?.ToString(CultureInfo.InvariantCulture) ?? "(igual)") + "-" + (fin?.ToString(CultureInfo.InvariantCulture) ?? "(igual)"));
                }
                case "renombrar":
                {
                    string region = Requerido(a, "region"), nombre = Requerido(a, "nombre").Trim();
                    return CambiarCorredor(ctx, corredor,
                        (tr, cor) => EstadoRegiones(tr, LineaBaseOUnica(cor, lineaBase)),
                        (tr, cor) =>
                        {
                            var bl = LineaBaseOUnica(cor, lineaBase);
                            var reg = BuscarRegion(bl, region);
                            var lista = RegionesDe(bl);
                            int k = IndiceRegion(lista, reg);
                            if (lista.Where((r, i) => i != k).Any(r => string.Equals(r.Name, nombre, StringComparison.OrdinalIgnoreCase)))
                                throw new ArgumentException("Ya hay una región '" + nombre + "' en la línea base '" + bl.Name + "'.");
                            var e = EstadoRegiones(tr, bl);
                            e["regiones"] = lista.Select((r, i) => (i == k ? nombre : r.Name) + " [" + N(r.StartStation) + "-" + N(r.EndStation) + "] " + NombreDe(tr, r.AssemblyId)).ToList();
                            return e;
                        },
                        (tr, cor) => BuscarRegion(LineaBaseOUnica(cor, lineaBase), region).Name = nombre,
                        "Renombrar la región '" + region + "' a '" + nombre + "'");
                }
                case "borrar":
                {
                    string region = Requerido(a, "region");
                    string nombreReal = null;
                    return CambiarCorredor(ctx, corredor,
                        (tr, cor) => EstadoRegiones(tr, LineaBaseOUnica(cor, lineaBase)),
                        (tr, cor) =>
                        {
                            var bl = LineaBaseOUnica(cor, lineaBase);
                            var reg = BuscarRegion(bl, region);
                            nombreReal = reg.Name;
                            if (!string.Equals((Str(a, "confirmar") ?? "").Trim(), reg.Name, StringComparison.OrdinalIgnoreCase))
                                throw new ArgumentException("borrar quita la región '" + reg.Name + "' con su ensamblaje, frecuencias y objetivos: pide la confirmación al usuario y pásala con confirmar = \"" + reg.Name + "\". Sin ella no se toca nada.");
                            if (bl.BaselineRegions.Count < 2) throw new ArgumentException("La línea base '" + bl.Name + "' solo tiene la región '" + reg.Name + "': no se borra la última (borra el corredor a mano si no lo quieres).");
                            var e = EstadoRegiones(tr, bl);
                            e["n_regiones"] = bl.BaselineRegions.Count - 1;
                            var lista = RegionesDe(bl);
                            int k = IndiceRegion(lista, reg);
                            e["regiones"] = lista.Where((r, i) => i != k).Select(r => r.Name + " [" + N(r.StartStation) + "-" + N(r.EndStation) + "] " + NombreDe(tr, r.AssemblyId)).ToList();
                            return e;
                        },
                        (tr, cor) =>
                        {
                            var bl = LineaBaseOUnica(cor, lineaBase);
                            var reg = BuscarRegion(bl, region);
                            int indice = IndiceRegion(RegionesDe(bl), reg);
                            // La API COM no tiene Remove; la .NET se prueba por reflexión (por verificar en Civil 3D)
                            bool hecho = Api.IntentarInvocar(bl.BaselineRegions, out _, new[] { "Remove" }, reg)
                                      || Api.IntentarInvocar(bl.BaselineRegions, out _, new[] { "RemoveAt" }, indice);
                            if (!hecho)
                                throw new InvalidOperationException("La API de Civil 3D cargada no expone el borrado de regiones (BaselineRegionCollection.Remove / RemoveAt; miembros: "
                                    + string.Join(", ", Api.Miembros(bl.BaselineRegions)) + "). Usa regiones con accion=rehacer y un plan sin la región '" + reg.Name + "'. Nada queda escrito.");
                        },
                        "Borrar la región '" + region + "'");
                }
                case "estilo_codigos":
                {
                    string estilo = Requerido(a, "estilo_codigos").Trim();
                    ObjectId idEstilo = ObjectId.Null;
                    return CambiarCorredor(ctx, corredor,
                        (tr, cor) =>
                        {
                            // El nombre de un estilo no se lee por reflexión (validado el 28/11/2026): NombreDeEstilo
                            var idLeido = Api.Leer<ObjectId>(cor, ObjectId.Null, "CodeSetStyleId");
                            return new Dictionary<string, object> { ["estilo_codigos"] = idLeido.IsNull ? Api.Leer<string>(cor, null, "CodeSetStyleName") : NombreDeEstilo(tr, idLeido) };
                        },
                        (tr, cor) => { idEstilo = EstiloPorNombre(tr, "CodeSetStyles", estilo, "estilo_codigos"); return new Dictionary<string, object> { ["estilo_codigos"] = NombreDeEstilo(tr, idEstilo) }; },
                        (tr, cor) =>
                        {
                            if (Api.Tiene(cor, "CodeSetStyleId")) Api.Asignar(cor, idEstilo, "CodeSetStyleId");
                            else Api.Asignar(cor, NombreDeEstilo(tr, idEstilo), "CodeSetStyleName");
                        },
                        "Poner el estilo de códigos '" + estilo + "' al corredor '" + corredor + "'");
                }
                case "rehacer":
                    return RehacerCorredor(ctx, a, corredor, lineaBase);
            }
            throw new ArgumentException("accion '" + accion + "' no existe.");
        }

        private static object RehacerCorredor(Escritura.Contexto ctx, JsonElement a, string corredor, string lineaBase)
        {
            if (!Tiene(a, "plan")) throw new ArgumentException("rehacer necesita 'plan': la lista de tramos con region_vieja, desde, hasta y, en los nuevos, ensamblaje.");
            var plan = PlanRegiones.Leer(JsonArg(a, "plan"), true);
            bool quitarSuperficies = Bool(a, "quitar_superficies", false);
            var db = ctx.Db;
            string rutaJson = null;
            // revisión: se comparan el número de regiones y sus nombres; los rangos se comprueban aparte con ±0,01
            Dictionary<string, object> Leer(Transaction tr, Civ.Corridor cor)
            {
                var bl = LineaBaseOUnica(cor, lineaBase);
                return new Dictionary<string, object> { ["linea_base"] = bl.Name, ["n_regiones"] = bl.BaselineRegions.Count, ["nombres"] = RegionesDe(bl).Select(r => r.Name).ToList(), ["regiones"] = EstadoRegiones(tr, bl)["regiones"] };
            }
            return CambiarCorredor(ctx, corredor, Leer,
                (tr, cor) =>
                {
                    if (!string.Equals((Str(a, "confirmar") ?? "").Trim(), cor.Name, StringComparison.OrdinalIgnoreCase))
                        throw new ArgumentException("rehacer borra el corredor '" + cor.Name + "' y lo crea de nuevo con el plan: pide la confirmación al usuario y pásala con confirmar = \"" + cor.Name + "\". Sin ella no se toca nada.");
                    if (cor.Baselines.Count != 1) throw new ArgumentException("rehacer solo vale con corredores de una línea base ('" + cor.Name + "' tiene " + cor.Baselines.Count + ").");
                    var superficies = cor.CorridorSurfaces.Cast<Civ.CorridorSurface>().Select(s => s.Name).ToList();
                    if (superficies.Count > 0 && !quitarSuperficies)
                        throw new ArgumentException("El corredor '" + cor.Name + "' tiene superficies (" + string.Join(", ", superficies) + ") que se perderían al rehacerlo. Pasa quitar_superficies=true si el usuario lo acepta y créalas después con crear_superficies_corredor.");
                    if (superficies.Count > 0) ctx.Avisos.Add("Se pierden las superficies del corredor: " + string.Join(", ", superficies) + ". Créalas otra vez con crear_superficies_corredor.");
                    var bl = LineaBaseOUnica(cor, lineaBase);
                    PlanRegiones.Validar(plan, bl.StartStation, bl.EndStation);
                    foreach (var t in plan.Where(x => !x.Hueco))
                    {
                        if (t.RegionVieja != null)
                        {
                            // validación de la 1.25.0 (F13): cuántos objetivos se copian de la región vieja (antes se daba 0).
                            // Auditoría (H2): solo los parámetros con algún objetivo; tras escribir, lo que copió PonerObjetivosCopiados
                            var vieja = BuscarRegion(bl, t.RegionVieja);
                            t.ObjetivosCopiados = Seguro(() => (int?)PlanRegiones.ConObjetivo(CopiarRegion(tr, vieja).Objetivos.Select(x => x.Ids.Count)), (int?)null);
                        }
                        else if (t.Ensamblaje == null) throw new ArgumentException("Tramo " + t.Indice + ": una región nueva (sin region_vieja) necesita 'ensamblaje'.");
                        if (t.Ensamblaje != null) BuscarEnsamblaje(tr, t.Ensamblaje);
                    }
                    // validación de la 1.25.0 (F13): sin 'nombre', el tramo conserva el de su región vieja (R03 sigue siendo R03)
                    PlanRegiones.ConservarNombresViejos(plan, rv => BuscarRegion(bl, rv).Name);
                    ctx.Avisos.Add("rehacer borra el corredor y crea otro: lo que dependa de él (superficies de volumen con su Datum, superficies con las suyas pegadas, grupos de líneas de muestreo que lo muestrean) hay que revisarlo después.");
                    return new Dictionary<string, object>
                    {
                        ["linea_base"] = bl.Name,
                        ["n_regiones"] = plan.Count(x => !x.Hueco),
                        ["nombres"] = plan.Where(x => !x.Hueco).Select(t => t.Nombre).ToList()
                    };
                },
                (tr, cor) =>
                {
                    var bl = LineaBaseOUnica(cor, lineaBase);
                    var viejas = RegionesDe(bl).Select(r => CopiarRegion(tr, r)).ToList();
                    // Copia de seguridad en JSON de las regiones (además de la del .dwg)
                    try
                    {
                        string dir = Path.Combine(Escritura.CarpetaDatos(ctx.Doc), "backups");
                        Directory.CreateDirectory(dir);
                        rutaJson = Path.Combine(dir, Copias.NombreCopia(cor.Name, DateTime.Now, "regiones").Replace(".dwg", ".json"));
                        File.WriteAllText(rutaJson, Nucleo.Json.Serializar(new { corredor = cor.Name, linea_base = bl.Name, regiones = viejas.Select(v => JsonDeCopia(tr, v)).ToList() }));
                    }
                    catch (Exception ex) { throw new InvalidOperationException("No se pudo guardar la copia JSON de las regiones (" + Raiz(ex).Message + "): no se rehace nada."); }
                    RegionCopiada Vieja(string nombre) { var r = BuscarRegion(bl, nombre); return viejas.First(v => v.Nombre == r.Name); }
                    string nombre = cor.Name, nombreLb = bl.Name;
                    ObjectId idAl = bl.AlignmentId, idPr = bl.ProfileId, capa = Seguro(() => cor.LayerId, ObjectId.Null);
                    ObjectId estiloCodigos = Api.Leer<ObjectId>(cor, ObjectId.Null, "CodeSetStyleId");
                    var tramos = plan.Where(x => !x.Hueco).ToList();
                    ObjectId AsmDe(TramoPlan t) => t.Ensamblaje != null ? BuscarEnsamblaje(tr, t.Ensamblaje) : Vieja(t.RegionVieja).Ensamblaje;
                    string temporal = nombre + " (rehecho " + DateTime.Now.ToString("HHmmss") + ")";
                    var idNuevo = CivilApplication.ActiveDocument.CorridorCollection.Add(temporal, nombreLb, idAl, idPr, tramos[0].Nombre, AsmDe(tramos[0]));
                    if (idNuevo.IsNull) throw new InvalidOperationException("CorridorCollection.Add no devolvió el corredor nuevo. Nada queda escrito.");
                    var nuevo = (Civ.Corridor)tr.GetObject(idNuevo, OpenMode.ForWrite);
                    var blN = nuevo.Baselines.Cast<Civ.Baseline>().First();
                    var r0 = RegionesDe(blN).FirstOrDefault();
                    if (r0 == null) r0 = blN.BaselineRegions.Add(tramos[0].Nombre, AsmDe(tramos[0]), tramos[0].Desde, tramos[0].Hasta);
                    if (tramos[0].Desde >= r0.EndStation) { r0.EndStation = tramos[0].Hasta; r0.StartStation = tramos[0].Desde; }
                    else { r0.StartStation = tramos[0].Desde; r0.EndStation = tramos[0].Hasta; }
                    var nuevas = new List<Civ.BaselineRegion> { r0 };
                    foreach (var t in tramos.Skip(1)) nuevas.Add(blN.BaselineRegions.Add(t.Nombre, AsmDe(t), t.Desde, t.Hasta));
                    for (int i = 0; i < tramos.Count; i++)
                    {
                        var t = tramos[i]; var reg = nuevas[i];
                        var origen = t.RegionVieja != null ? Vieja(t.RegionVieja) : viejas.FirstOrDefault();
                        var frec = t.Frecuencias.Count > 0 ? t.Frecuencias : origen?.Frecuencias.Where(kv => kv.Value is double).ToDictionary(kv => kv.Key, kv => (double)kv.Value) ?? new Dictionary<string, double>();
                        if (frec.Count > 0 && reg.AppliedAssemblySetting != null) AplicarFrecuencias(reg, frec);
                        if (t.RegionVieja != null)
                        {
                            t.ObjetivosCopiados = PonerObjetivosCopiados(tr, reg, Vieja(t.RegionVieja), ctx.Avisos);   // auditoría de la 1.25.0 (H2)
                            // revisión: las estaciones adicionales de la región vieja que caen en el tramo nuevo
                            foreach (var st in Vieja(t.RegionVieja).Estaciones.Where(s => s > t.Desde + 1e-6 && s < t.Hasta - 1e-6))
                            {
                                try { reg.AddStation(st, "MCP regiones rehacer"); }
                                catch (Exception ex) { ctx.Avisos.Add("No se pudo copiar la estación adicional " + N(st) + " a '" + t.Nombre + "': " + Raiz(ex).Message); }
                            }
                        }
                        foreach (var e in t.Objetivos) AplicarAsignacionEnRegion(tr, db, nuevo, reg, e, "Tramo " + t.Indice + " (" + t.Nombre + ")");
                    }
                    if (!capa.IsNull) { try { nuevo.LayerId = capa; } catch (Exception ex) { ctx.Avisos.Add("No se pudo poner la capa del corredor viejo: " + Raiz(ex).Message); } }
                    if (!estiloCodigos.IsNull) { try { Api.Asignar(nuevo, estiloCodigos, "CodeSetStyleId"); } catch (Exception ex) { ctx.Avisos.Add("No se pudo copiar el estilo de códigos: " + Raiz(ex).Message); } }
                    // revisión: el viejo cambia de nombre antes de borrarse, por si Civil 3D lo cuenta hasta confirmar
                    cor.Name = nombre + " (viejo " + DateTime.Now.ToString("HHmmss") + ")";
                    cor.Erase();
                    nuevo.Name = nombre;
                    try { nuevo.Rebuild(); }
                    catch (Exception ex) { throw new InvalidOperationException("El corredor rehecho no se pudo reconstruir (Corridor.Rebuild: " + Raiz(ex).Message + "). Nada queda escrito."); }
                    lock (UltimaReconstruccion) UltimaReconstruccion[nombre] = DateTime.Now;
                    // revisión: los rangos, con ±0,01 (Civil 3D puede recortarlos al de la línea base)
                    var leidas = RegionesDe(nuevo.Baselines.Cast<Civ.Baseline>().First());
                    foreach (var t in tramos)
                    {
                        var r = leidas.FirstOrDefault(x => string.Equals(x.Name, t.Nombre, StringComparison.OrdinalIgnoreCase));
                        if (r == null || Math.Abs(r.StartStation - t.Desde) > 0.01 || Math.Abs(r.EndStation - t.Hasta) > 0.01)
                            throw new InvalidOperationException("La región '" + t.Nombre + "' del corredor rehecho no quedó de " + N(t.Desde) + " a " + N(t.Hasta) + (r == null ? " (no está)" : " (quedó de " + N(r.StartStation) + " a " + N(r.EndStation) + ")") + ". Nada queda escrito.");
                    }
                },
                "Rehacer el corredor '" + corredor + "' con un plan de " + plan.Count(x => !x.Hueco) + " regiones",
                () => new { copia_regiones = rutaJson, plan = plan.Select(t => t.ComoDiccionario()).ToList(), siguiente_paso = "Comprueba con listar_regiones, listar_objetivos y estado_corredor (y regiones accion=verificar)." });
        }
    }
}
