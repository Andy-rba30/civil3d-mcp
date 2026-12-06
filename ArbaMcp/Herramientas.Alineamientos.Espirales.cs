using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using ArbaMcp.Nucleo;
using Autodesk.AutoCAD.DatabaseServices;
using CivAlignment = Autodesk.Civil.DatabaseServices.Alignment;
using Civ = Autodesk.Civil.DatabaseServices;

namespace ArbaMcp
{
    /// <summary>
    /// 1.30.0 (B-3.1 y B-3.2): ejes con clotoides. Lo común de crear_alineamiento_desde_polilinea, editar_alineamiento
    /// (reemplazar) y landxml (importar): leer las espirales pedidas, añadir la curva de cada PI del plan entre sus dos
    /// tangentes (AddFreeCurve si es circular, como desde la 1.8.0; AddFreeSCS si lleva espirales) y releer las curvas
    /// como listar_pis (radio y longitud de cada espiral ±0,001) y los PI como corte de las tangentes (±0,001). La
    /// geometría está en ArbaMcp.Nucleo.Clotoide. AddFreeSCS, SpiralParamType y SpiralType están confirmados en el
    /// catálogo de la API y quedan por verificar en Civil 3D; los valores de los dos enumerados se eligen al ejecutar.
    /// </summary>
    public static partial class Herramientas
    {
        /// <summary>Nombres posibles (en orden) del valor de SpiralParamType con el que los parámetros de AddFreeSCS son longitudes.</summary>
        private static readonly string[] TipoParametroEspiralLongitud = { "Length", "SpiralLength", "LengthValue" };
        /// <summary>Nombres posibles (en orden) del valor de SpiralType de la clotoide.</summary>
        private static readonly string[] DefinicionEspiralClotoide = { "Clothoid", "Clotoid", "Euler" };

        /// <summary>
        /// Valor de un enumerado de la API elegido entre nombres posibles (el catálogo no registra los valores). Error con
        /// los valores reales si no está ninguno, para corregir miembros_por_verificar_civil3d.md sin adivinar.
        /// </summary>
        private static T ValorEnumPorNombres<T>(string[] posibles, string que) where T : struct, Enum
        {
            var nombres = Enum.GetNames(typeof(T));
            string real = LandXml.ElegirNombreEnum(nombres, posibles);
            if (real == null)
                throw new InvalidOperationException("El enumerado " + typeof(T).FullName + " de esta versión de Civil 3D no tiene " + que + " (se buscó " + string.Join(" o ", posibles)
                    + "; valores: " + (nombres.Length == 0 ? "ninguno" : string.Join(", ", nombres)) + "). No se crea nada. Anótalo en herramientas-dev/miembros_por_verificar_civil3d.md.");
            return (T)Enum.Parse(typeof(T), real, false);
        }

        /// <summary>Espirales pedidas en los argumentos (longitud_espiral, parametro_a y radios_por_pi), o null si no hay ninguna.</summary>
        private static List<EspiralesPedidas> EspiralesDeArgumentos(JsonElement a, JsonElement jsonRadios, int numeroPi)
            => Alineamiento.EspiralesPorPi(jsonRadios, numeroPi,
                Tiene(a, "longitud_espiral") ? Num(a, "longitud_espiral", double.NaN) : (double?)null,
                Tiene(a, "parametro_a") ? Num(a, "parametro_a", double.NaN) : (double?)null);

        /// <summary>
        /// Si el plan tiene alguna curva con espirales, comprueba ya (también al simular, sin tocar el dibujo) que los
        /// enumerados de AddFreeSCS tienen los valores que se van a usar.
        /// </summary>
        private static void ComprobarEnumeradosDeEspirales(PlanAlineamiento plan)
        {
            if (plan == null || !plan.Pis.Any(p => p.RadioAplicado.HasValue && p.ConEspirales)) return;
            ValorEnumPorNombres<Civ.SpiralParamType>(TipoParametroEspiralLongitud, "el tipo de parámetro «longitud» de la espiral");
            ValorEnumPorNombres<Autodesk.Civil.SpiralType>(DefinicionEspiralClotoide, "la clotoide");
        }

        /// <summary>
        /// Añade la curva de cada PI del plan entre su tangente de entrada y la de salida (idsTangentes[n − 1] e
        /// idsTangentes[n] para el PI n): AddFreeCurve(anterior, siguiente, radio, Radius, false, Compound) si es circular
        /// (validado en 1.8.0) o AddFreeSCS(anterior, siguiente, L1, L2, Length, radio, false, Clothoid) si lleva
        /// espirales (1.30.0, por verificar). Si Civil 3D rechaza una curva, error sin reintentar: la transacción se
        /// descarta y nada queda escrito.
        /// </summary>
        private static void AnadirCurvasDelPlan(Civ.AlignmentEntityCollection entidades, List<int> idsTangentes, PlanAlineamiento plan)
        {
            var tipoParametro = ValorEnum<Civ.CurveParamType>("Radius");
            var tipoCurva = ValorEnum<Civ.CurveType>("Compound");
            bool conEspirales = plan.Pis.Any(p => p.RadioAplicado.HasValue && p.ConEspirales);
            var parametroEspiral = conEspirales ? ValorEnumPorNombres<Civ.SpiralParamType>(TipoParametroEspiralLongitud, "el tipo de parámetro «longitud» de la espiral") : default;
            var clotoide = conEspirales ? ValorEnumPorNombres<Autodesk.Civil.SpiralType>(DefinicionEspiralClotoide, "la clotoide") : default;
            foreach (var pi in plan.Pis)
            {
                if (!pi.RadioAplicado.HasValue) continue;
                double r = pi.RadioAplicado.Value;
                if (pi.ConEspirales)
                {
                    try { entidades.AddFreeSCS(idsTangentes[pi.Numero - 1], idsTangentes[pi.Numero], pi.EspiralEntradaAplicada, pi.EspiralSalidaAplicada, parametroEspiral, r, false, clotoide); }
                    catch (Exception ex)
                    {
                        throw new InvalidOperationException("No se pudo crear la curva con espirales del PI " + pi.Numero + " (radio " + r + ", espirales de " + Math.Round(pi.EspiralEntradaAplicada, 4) + " y " + Math.Round(pi.EspiralSalidaAplicada, 4)
                            + " m, deflexión " + Math.Round(pi.DeflexionGrados, 3) + "°; AlignmentEntityCollection.AddFreeSCS: " + Raiz(ex).Message + "). Nada queda escrito y no se reintenta."
                            + (pi.EspiralEntradaAplicada <= 0 || pi.EspiralSalidaAplicada <= 0 ? " Civil 3D puede no aceptar una espiral de longitud 0: prueba con las dos espirales mayores que 0 o con 0 en las dos." : " Prueba con espirales más cortas o pon 0 en ese PI con 'radios_por_pi'."));
                    }
                }
                else
                {
                    try { entidades.AddFreeCurve(idsTangentes[pi.Numero - 1], idsTangentes[pi.Numero], r, tipoParametro, false, tipoCurva); }
                    catch (Exception ex) { throw new InvalidOperationException("No se pudo crear la curva del PI " + pi.Numero + " (radio " + r + ", deflexión " + Math.Round(pi.DeflexionGrados, 3) + "°): " + Raiz(ex).Message + ". Nada queda escrito y no se reintenta; prueba con 'radios_por_pi' poniendo 0 en ese PI."); }
                }
            }
        }

        /// <summary>
        /// Relectura de un eje recién creado contra su plan, con lo mismo que lee listar_pis (EntidadesDelEje y
        /// TablaPi): 'curvas' = motivo si el número de curvas, un radio o una espiral no coinciden (±0,001); 'pis' = motivo
        /// si un PI (corte de las tangentes) no está donde se pidió (±0,001). Null en cada uno si coincide.
        /// </summary>
        private static (string curvas, string pis) ReleerCurvasDelPlan(CivAlignment al, PlanAlineamiento plan)
        {
            var entidades = EntidadesDelEje(al);
            var tabla = TablaPi.Calcular(al.Name, entidades, al.StartingStation, al.EndingStation, PuntoDelEje(al, al.StartingStation), PuntoDelEje(al, al.EndingStation), null, al.Length);
            return (Clotoide.MotivoCurvasNoCoinciden(plan, tabla, TablaPi.Tolerancia), Clotoide.MotivoPisNoCoinciden(plan, entidades, TablaPi.Tolerancia));
        }

        /// <summary>
        /// 1.30.0: una curva con espirales del eje (AlignmentSCS u otra entidad con un único arco entre espirales), leída
        /// por sus subentidades (AlignmentEntity.SubEntityCount y su índice, validados en 1.15.0), como las curvas de
        /// CurvasDelAlineamiento; null si la entidad no es eso o no se puede leer.
        /// </summary>
        private static Dictionary<string, object> CurvaConEspiralesDelEje(Civ.AlignmentEntity e, int orden)
        {
            try
            {
                int n = e.SubEntityCount;
                if (n < 2) return null;
                var subs = new List<Civ.AlignmentSubEntity>();
                for (int j = 0; j < n; j++) subs.Add(e[j]);
                int k = -1, arcos = 0;
                for (int j = 0; j < n; j++) if (subs[j] is Civ.AlignmentSubEntityArc) { arcos++; k = j; }
                if (arcos != 1) return null;
                var arco = (Civ.AlignmentSubEntityArc)subs[k];
                double? l1 = k > 0 && subs[k - 1] is Civ.AlignmentSubEntitySpiral s1 ? s1.EndStation - s1.StartStation : (double?)null;
                double? l2 = k < n - 1 && subs[k + 1] is Civ.AlignmentSubEntitySpiral s2 ? s2.EndStation - s2.StartStation : (double?)null;
                if (!l1.HasValue && !l2.HasValue) return null;
                double deflexion = arco.Delta + ((l1 ?? 0) + (l2 ?? 0)) / (2 * arco.Radius);
                return new Dictionary<string, object>
                {
                    ["orden"] = orden,
                    ["radio"] = N(arco.Radius),
                    ["longitud"] = N(subs[n - 1].EndStation - subs[0].StartStation),
                    ["deflexion_grados"] = N(Alineamiento.Grados(deflexion)),
                    ["progresiva_pi"] = null,
                    ["progresiva_pc"] = N(subs[0].StartStation),
                    ["progresiva_pt"] = N(subs[n - 1].EndStation),
                    ["horario"] = arco.Clockwise,
                    ["espiral_entrada"] = l1.HasValue ? N(l1.Value) : null,
                    ["espiral_salida"] = l2.HasValue ? N(l2.Value) : null
                };
            }
            catch (Exception ex)
            {
                Historial.Registrar("curvas del eje: no se pudieron leer las subentidades de " + (e?.GetType().Name ?? "una entidad") + " (orden " + orden + "): " + ex.Message);
                return null;
            }
        }
    }
}
