using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using ArbaMcp.Nucleo;
using Autodesk.AutoCAD.DatabaseServices;
using CivAlignment = Autodesk.Civil.DatabaseServices.Alignment;
using CivProfile = Autodesk.Civil.DatabaseServices.Profile;
using Civ = Autodesk.Civil.DatabaseServices;

namespace ArbaMcp
{
    /// <summary>
    /// 1.30.0 (B-4.1): editar_rasante con mismo_objeto. Las acciones que calculan una lista de PVI nueva (reemplazar,
    /// anadir_pvi, quitar_pvi, mover_pvi, longitud_curva) reescriben el MISMO perfil en vez de crear otro: vacían sus
    /// entidades (ProfileEntityCollection.Clear o, con metodo = 'remove_at', RemoveAt desde la última) y vuelven a poner los
    /// PVI y las curvas con RellenarRasante, el mismo relleno que ConstruirRasante (crear una rasante nueva). El ObjectId y
    /// el handle no cambian, así que los objetivos de elevación y las líneas base que apuntan al perfil siguen con él, y sirve
    /// para perfiles de diseño que no son FG (bordillo de retorno de una intersección, «Niveles ajustados» de una glorieta);
    /// los de superficie (EG) se rechazan. En obra se hizo lo mismo con COM por LISP (borrar las entidades y crear tangentes
    /// cada 1 m en el mismo objeto). La lógica sin Civil 3D (qué camino, qué tipos, relectura) está en
    /// ArbaMcp.Nucleo.RasanteMismoObjeto. Toda la escritura va por Escritura.CrearObjeto: simular, copia, una entrada de
    /// Deshacer y relectura (mismo handle, PVI ±0,001, curvas ±0,01, objetivos que siguen apuntando al perfil).
    /// </summary>
    public static partial class Herramientas
    {
        /// <summary>
        /// Pone en un perfil vacío los PVI del plan (ProfilePVICollection.AddPVI, en orden de progresiva; los tramos entre PVI
        /// son las tangentes) y, en cada PVI con curva, ProfileEntityCollection.AddFreeSymmetricParabolaByPVIAndCurveLength (o
        /// AddFreeCircularCurveByPVIAndLength con tipo_curva = circular), como crear_rasante. Lo usan ConstruirRasante (perfil
        /// nuevo de Profile.CreateByLayout) y editar_rasante con mismo_objeto (el mismo perfil, vaciado antes). Si un PVI o una
        /// curva falla, lanza: la transacción se descarta y nada queda escrito.
        /// Con <paramref name="vaciado"/> (mismo_objeto, 1.30.0): en un perfil vaciado con Clear o RemoveAt, Civil 3D 2027
        /// rechaza AddPVI en la progresiva inicial del eje («Value does not fall within the expected range», validación 1.30,
        /// R.2), pero acepta una tangente que empiece ahí. Por eso el primer tramo va con
        /// ProfileEntityCollection.AddFixedTangent (PVI 1 a PVI 2) y el resto con AddPVI.
        /// </summary>
        private static void RellenarRasante(CivProfile pr, PlanRasante plan, string tipoCurva, bool vaciado = false)
        {
            var pvisApi = new List<Civ.ProfilePVI>();
            int desde = 0;
            if (vaciado && plan.Pvis.Count >= 2)
            {
                var p0 = plan.Pvis[0]; var p1 = plan.Pvis[1];
                try { pr.Entities.AddFixedTangent(new Autodesk.AutoCAD.Geometry.Point2d(p0.Progresiva, p0.Cota), new Autodesk.AutoCAD.Geometry.Point2d(p1.Progresiva, p1.Cota)); }
                catch (Exception ex) { throw new InvalidOperationException("No se pudo poner la primera tangente (PVI " + p0.Numero + " a " + p1.Numero + ", ProfileEntityCollection.AddFixedTangent): " + Raiz(ex).Message + ". Nada queda escrito."); }
                pvisApi.Add(PviEn(pr, p0.Progresiva, p0.Numero));
                pvisApi.Add(PviEn(pr, p1.Progresiva, p1.Numero));
                desde = 2;
            }
            for (int k = desde; k < plan.Pvis.Count; k++)
            {
                var p = plan.Pvis[k];
                try { pvisApi.Add(pr.PVIs.AddPVI(p.Progresiva, p.Cota)); }
                catch (Exception ex) { throw new InvalidOperationException("No se pudo añadir el PVI " + p.Numero + " (progresiva " + Math.Round(p.Progresiva, 4) + "): " + Raiz(ex).Message + ". Nada queda escrito."); }
            }
            // Con la tangente inicial, los PVI se vuelven a buscar por progresiva cuando ya están todos (las referencias
            // de los dos primeros pueden cambiar al añadir los demás)
            if (desde > 0) pvisApi = plan.Pvis.Select(p => PviEn(pr, p.Progresiva, p.Numero)).ToList();
            for (int i = 0; i < plan.Pvis.Count; i++)
            {
                var p = plan.Pvis[i];
                if (!p.LongitudAplicada.HasValue) continue;
                try
                {
                    if (tipoCurva == Rasante.Circular) pr.Entities.AddFreeCircularCurveByPVIAndLength(pvisApi[i], p.LongitudAplicada.Value);
                    else pr.Entities.AddFreeSymmetricParabolaByPVIAndCurveLength(pvisApi[i], p.LongitudAplicada.Value);
                }
                catch (Exception ex) { throw new InvalidOperationException("No se pudo crear la curva vertical del PVI " + p.Numero + ": " + Raiz(ex).Message + ". Nada queda escrito."); }
            }
        }

        /// <summary>El PVI del perfil en esa progresiva (±0,001 m); lanza si no está (nada queda escrito).</summary>
        private static Civ.ProfilePVI PviEn(CivProfile pr, double progresiva, int numero)
        {
            Civ.ProfilePVI mejor = null; double dmin = double.MaxValue;
            foreach (Civ.ProfilePVI v in pr.PVIs)
            {
                double d = Math.Abs(v.RawStation - progresiva);
                if (d < dmin) { dmin = d; mejor = v; }
            }
            if (mejor == null || dmin > 0.001)
                throw new InvalidOperationException("Después de poner la primera tangente no aparece el PVI " + numero + " (progresiva " + Math.Round(progresiva, 4) + ") en el perfil '" + pr.Name + "'. Nada queda escrito.");
            return mejor;
        }

        /// <summary>Una entidad de perfil es curva vertical si su tipo no es tangente (el mismo criterio que PvisEditables).</summary>
        private static bool EsCurvaVertical(Civ.ProfileEntity ent) => ent.EntityType.ToString().IndexOf("Tangent", StringComparison.OrdinalIgnoreCase) < 0;

        /// <summary>Curvas verticales releídas de un perfil (ProfileEntity.StartStation y EndStation de cada entidad que no es tangente).</summary>
        private static List<(double inicio, double fin)> CurvasVerticales(CivProfile pr)
        {
            var l = new List<(double inicio, double fin)>();
            foreach (Civ.ProfileEntity ent in pr.Entities)
                if (EsCurvaVertical(ent)) l.Add((ent.StartStation, ent.EndStation));
            return l;
        }

        /// <summary>
        /// Vacía el perfil antes de reescribirlo en el mismo objeto y devuelve qué miembros de la API usó. 'clear':
        /// ProfileEntityCollection.Clear(). 'remove_at' (plan B, por si Clear no funciona en Civil 3D): quita primero las
        /// curvas (ProfileEntityCollection.Remove, porque cuelgan de las tangentes) y después las tangentes con RemoveAt desde la
        /// última; si aún quedan PVI, ProfilePVICollection.RemoveAt desde el último. Lanza (nada queda escrito) si Civil 3D lo
        /// rechaza o si después quedan entidades o PVI: nunca se mezclan los PVI viejos con los nuevos.
        /// </summary>
        private static string VaciarPerfil(CivProfile pr, string metodo)
        {
            bool planB = metodo == RasanteMismoObjeto.VaciadoRemoveAt;
            string api = planB ? "ProfileEntityCollection.Remove/RemoveAt" : "ProfileEntityCollection.Clear";
            string pista = planB ? "" : " Prueba con metodo: 'remove_at' (quita las entidades una a una desde la última).";
            try
            {
                if (planB)
                {
                    var entidades = pr.Entities;
                    var curvas = new List<Civ.ProfileEntity>();
                    foreach (Civ.ProfileEntity ent in entidades) if (EsCurvaVertical(ent)) curvas.Add(ent);
                    for (int i = curvas.Count - 1; i >= 0; i--) entidades.Remove(curvas[i]);
                    int guarda = entidades.Count + 1;
                    while (entidades.Count > 0 && guarda-- > 0) entidades.RemoveAt(entidades.Count - 1);
                    var pvis = pr.PVIs;
                    if (pvis.Count > 0)
                    {
                        api += " + ProfilePVICollection.RemoveAt";
                        guarda = pvis.Count + 1;
                        while (pvis.Count > 0 && guarda-- > 0) pvis.RemoveAt(pvis.Count - 1);
                    }
                }
                else pr.Entities.Clear();
            }
            catch (Exception ex) { throw new InvalidOperationException("Civil 3D no dejó vaciar el perfil '" + pr.Name + "' (" + api + ": " + Raiz(ex).Message + "). Nada queda escrito." + pista); }
            int quedanEntidades = Seguro(() => pr.Entities.Count, -1), quedanPvis = Seguro(() => pr.PVIs.Count, -1);
            if (quedanEntidades != 0 || quedanPvis != 0)
                throw new InvalidOperationException("Después de vaciar el perfil '" + pr.Name + "' (" + api + ") quedan " + quedanEntidades + " entidades y " + quedanPvis + " PVI (-1 = no se pudo leer): no se reescribe para no mezclar los PVI viejos con los nuevos. Nada queda escrito." + pista);
            return api;
        }

        /// <summary>Estado de un perfil para 'antes' y 'despues' de editar_rasante con mismo_objeto.</summary>
        private static Dictionary<string, object> EstadoPerfilMismoObjeto(string eje, string perfil, bool existe, string handle, string tipo, List<PviEditable> pvis, int curvas, List<string> objetivoEn, List<string> lineasBase)
            => new Dictionary<string, object>
            {
                ["eje"] = eje, ["perfil"] = perfil, ["existe"] = existe, ["handle"] = handle, ["tipo"] = tipo,
                ["numero_pvis"] = pvis.Count, ["numero_curvas"] = curvas, ["pvis"] = pvis.Select(p => p.ComoDiccionario()).ToList(),
                ["objetivo_en"] = objetivoEn, ["lineas_base"] = lineasBase
            };

        /// <summary>
        /// editar_rasante con mismo_objeto = true (acciones con lista de PVI nueva). 'metodo' ya viene normalizado por
        /// RasanteMismoObjeto.ValidarParametros ('clear' o 'remove_at').
        /// </summary>
        private static object EditarRasanteMismoObjeto(Escritura.Contexto ctx, JsonElement a, string accion, string metodo)
        {
            string nombreAl = Requerido(a, "alineamiento").Trim(), nombrePerfil = Requerido(a, "perfil").Trim();
            string tipoCurva = Rasante.TipoCurvaNormalizado(Str(a, "tipo_curva"));
            ObjectId idAl = ObjectId.Null, idPerfil = ObjectId.Null;
            string handleAntes = null, handleDespues = null, tipoAntes = null, tipoDespues = null, apiVaciado = null;
            int entidadesAntes = 0;
            PlanRasante plan = null;
            List<string> lineasBase = null, objetivoAntes = null, objetivoDespues = null;
            List<(double progresiva, double cota)> leidos = null;
            List<(double inicio, double fin)> curvasLeidas = null;
            var esperado = new Dictionary<string, object> { ["existe"] = true };
            string vaciado = metodo == RasanteMismoObjeto.VaciadoRemoveAt ? "ProfileEntityCollection.RemoveAt desde la última" : "ProfileEntityCollection.Clear";

            Escritura.Creacion creacion = null;
            creacion = new Escritura.Creacion
            {
                // El texto definitivo (con handle, tipo y números) se completa en Antes
                Accion = "Reescribir en el mismo objeto el perfil '" + nombrePerfil + "' del eje '" + nombreAl + "' (" + accion + ")",
                Antes = tr =>
                {
                    idAl = BuscarAlineamiento(tr, nombreAl);
                    idPerfil = BuscarPerfil(tr, idAl, nombrePerfil);
                    var al = (CivAlignment)tr.GetObject(idAl, OpenMode.ForRead);
                    var pr = (CivProfile)tr.GetObject(idPerfil, OpenMode.ForRead);
                    tipoAntes = Seguro(() => pr.ProfileType.ToString(), null);
                    RasanteMismoObjeto.ComprobarTipo(accion, tipoAntes, pr.Name, true);
                    handleAntes = idPerfil.Handle.ToString();
                    var antesPvis = PvisEditables(pr);
                    entidadesAntes = Seguro(() => pr.Entities.Count, 0);
                    int curvasAntes = Seguro(() => CurvasVerticales(pr).Count, 0);
                    var nuevos = accion == "reemplazar"
                        ? Rasante.LeerPvis(JsonArg(a, "pvis"), null).Select(p => new PviEditable { Progresiva = p.Progresiva, Cota = p.Cota, LongitudCurva = p.LongitudPedida }).ToList()
                        : EdicionEjes.Editar(antesPvis, accion, a);
                    plan = Rasante.Planificar(Rasante.LeerPvis(EdicionEjes.ComoJson(nuevos), null), al.StartingStation, al.EndingStation);
                    lineasBase = LineasBaseQueUsan(tr, idAl, idPerfil);
                    objetivoAntes = CorredoresQueApuntanA(tr, new List<ObjectId> { idPerfil });
                    if (!string.IsNullOrWhiteSpace(tipoAntes) && !string.Equals(tipoAntes, RasanteMismoObjeto.TipoRasante, StringComparison.OrdinalIgnoreCase))
                        ctx.Avisos.Add("El perfil es de tipo " + tipoAntes + " (no FG): se reescribe en el mismo objeto, sin crear otro. Reescribir un perfil de ese tipo está por verificar en Civil 3D; si una intersección o una glorieta lo vuelve a generar, puede cambiarlo otra vez.");
                    if (Seguro(() => pr.Entities.Cast<Civ.ProfileEntity>().Any(x => Rasante.CurvaQueSeRehace(x.EntityType.ToString())), false) && string.IsNullOrWhiteSpace(Str(a, "tipo_curva")))
                        ctx.Avisos.Add("El perfil tiene curvas circulares o asimétricas: se rehacen todas como parábola simétrica (pasa tipo_curva para cambiarlo).");
                    if (objetivoAntes.Count > 0) ctx.Avisos.Add("El perfil es objetivo en los corredores " + string.Join(", ", objetivoAntes) + ": como se reescribe en el mismo objeto, esos objetivos siguen apuntando a él. Reconstruye esos corredores después.");
                    if (lineasBase.Count > 0) ctx.Avisos.Add("Las líneas base " + string.Join(", ", lineasBase) + " usan este perfil y siguen con él (mismo objeto). Reconstruye esos corredores después.");
                    esperado["handle"] = handleAntes;
                    esperado["numero_pvis"] = plan.NumeroPvis;
                    esperado["numero_curvas"] = plan.NumeroCurvas;
                    creacion.Accion = "Reescribir en el mismo objeto (handle " + handleAntes + ", tipo " + (tipoAntes ?? "no legible") + ") el perfil '" + pr.Name + "' del eje '" + al.Name + "' (" + accion + "): vaciar sus "
                        + entidadesAntes + " entidades con " + vaciado + " y poner " + plan.NumeroPvis + " PVI y " + plan.NumeroCurvas + " curvas verticales (" + Rasante.TextoTipoCurva(tipoCurva) + "), de " + Math.Round(plan.ProgresivaInicial, 4).ToString(CultureInfo.InvariantCulture) + " a " + Math.Round(plan.ProgresivaFinal, 4).ToString(CultureInfo.InvariantCulture);
                    return EstadoPerfilMismoObjeto(al.Name, pr.Name, true, handleAntes, tipoAntes, antesPvis, curvasAntes, objetivoAntes, lineasBase);
                },
                Prevision = tr =>
                {
                    ctx.Avisos.AddRange(plan.Avisos);
                    var previstos = plan.Pvis.Select(p => new PviEditable { Progresiva = p.Progresiva, Cota = p.Cota, LongitudCurva = p.LongitudAplicada ?? 0 }).ToList();
                    var d = EstadoPerfilMismoObjeto(NombreDe(tr, idAl), NombreDe(tr, idPerfil), true, handleAntes, tipoAntes, previstos, plan.NumeroCurvas, objetivoAntes, lineasBase);
                    d["tramos"] = plan.TramosComoDiccionarios();
                    d["curvas"] = plan.CurvasComoDiccionarios();
                    return d;
                },
                Esperado = esperado,
                Crear = tr =>
                {
                    var pr = (CivProfile)tr.GetObject(idPerfil, OpenMode.ForWrite);
                    apiVaciado = VaciarPerfil(pr, metodo);
                    RellenarRasante(pr, plan, tipoCurva, vaciado: true);
                    return idPerfil;
                },
                Despues = (tr, id) =>
                {
                    // El perfil se vuelve a buscar por su nombre en el eje: tiene que ser el mismo objeto (mismo handle)
                    var al = (CivAlignment)tr.GetObject(idAl, OpenMode.ForRead);
                    ObjectId idPorNombre = BuscarPerfilONull(tr, al, nombrePerfil);
                    handleDespues = idPorNombre.IsNull ? null : idPorNombre.Handle.ToString();
                    var pr = (CivProfile)tr.GetObject(idPorNombre.IsNull ? id : idPorNombre, OpenMode.ForRead);
                    tipoDespues = Seguro(() => pr.ProfileType.ToString(), null);
                    PvisDelPerfil(pr, out leidos);
                    curvasLeidas = CurvasVerticales(pr);
                    objetivoDespues = CorredoresQueApuntanA(tr, new List<ObjectId> { pr.ObjectId });
                    return EstadoPerfilMismoObjeto(al.Name, pr.Name, !idPorNombre.IsNull, handleDespues, tipoDespues, PvisEditables(pr), curvasLeidas.Count, objetivoDespues, LineasBaseQueUsan(tr, idAl, pr.ObjectId));
                },
                Verificar = d =>
                {
                    string motivo = RasanteMismoObjeto.MotivoNoCoincide(handleAntes, handleDespues, plan.Pvis, leidos, curvasLeidas)
                        ?? RasanteMismoObjeto.MotivoObjetivosPerdidos(objetivoAntes, objetivoDespues);
                    if (motivo != null) throw new InvalidOperationException("El perfil '" + nombrePerfil + "' se reescribió en el mismo objeto pero " + motivo + ". No se reintenta; deshaz con Ctrl+Z (_.UNDO 1).");
                    if (tipoAntes != null && tipoDespues != null && !string.Equals(tipoAntes, tipoDespues, StringComparison.OrdinalIgnoreCase))
                        ctx.Avisos.Add("El perfil era de tipo " + tipoAntes + " y después de reescribirlo Civil 3D dice " + tipoDespues + ": anótalo en el informe (por verificar).");
                },
                Extra = () =>
                {
                    var reconstruir = (lineasBase ?? new List<string>()).Select(x => x.Split('/')[0].Trim()).Concat(objetivoAntes ?? new List<string>()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                    return new
                    {
                        mismo_objeto = true,
                        handle_antes = handleAntes,
                        handle_despues = handleDespues,
                        tipo = tipoAntes,
                        tipo_despues = tipoDespues,
                        vaciado = apiVaciado,
                        entidades_quitadas = entidadesAntes,
                        tramos = plan.TramosComoDiccionarios(),
                        curvas = plan.CurvasComoDiccionarios(),
                        objetivo_en_antes = objetivoAntes,
                        objetivo_en_despues = objetivoDespues,
                        siguiente_paso = reconstruir.Count > 0 ? "reconstruir_corredor en " + string.Join(", ", reconstruir) : null
                    };
                }
            };
            return Escritura.CrearObjeto(ctx, creacion);
        }
    }
}
