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
using V2 = ArbaMcp.Nucleo.Interseccion.V2;

namespace ArbaMcp
{
    /// <summary>
    /// 1.27.0: herramienta 'interseccion' (PLAN_1.27.md). Intersección a nivel de dos ejes: 'proponer' (lee: cruce, ángulo,
    /// ramas, esquinas con su ángulo de giro y, con radios, tangentes, longitudes y conexiones con cada eje; triángulos de
    /// visibilidad con 'dp_principal'/'dp_secundaria'; pendientes de 502.12 con las rasantes), 'crear' (escritura: un acuerdo
    /// de esquina por esquina pedida con Alignment.CreateConnectedAlignment y, con las dos rasantes, su perfil de dos PVI con
    /// Profile.CreateByLayout, todo en una entrada de Deshacer por Escritura.CrearObjeto) y 'listar' (lee: los acuerdos del
    /// dibujo, Alignment.IsConnectedAlignment). La API del objeto Intersection de Civil 3D no tiene método de creación: por
    /// eso se crean los acuerdos (alineamientos conectados) y no la intersección. Los miembros de los acuerdos están «por
    /// verificar» (VALIDACION_127, paso 0): el valor de CurbReturnCurveGroupType se elige por su nombre al ejecutarse
    /// (Interseccion.ElegirTipoCurva) y, antes de confirmar, se MIDE cada acuerdo contra sus dos ejes; si sale en otra
    /// esquina o con otro radio, la transacción se descarta (nada queda escrito) y el error dice qué cambiar. Los valores
    /// de la norma (radios de la Tabla 502.02/502.04, Dp) los pone el puente; el plugin no lleva números de la norma.
    /// </summary>
    public static partial class Herramientas
    {
        private const string HerramientaInterseccion = "interseccion";
        private static readonly string[] AccionesInterseccion = { "proponer", "crear", "listar" };
        private const double ToleranciaAcuerdo = 0.05;   // m: posición de los extremos del acuerdo sobre los bordes

        private static string F3(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        /// <summary>Datos de la intersección leídos del dibujo y calculados con el núcleo.</summary>
        private sealed class DatosInterseccion
        {
            public CivAlignment Principal, Secundaria;
            public Interseccion.Via ViaP, ViaS;
            public V2 Cruce;
            public List<Interseccion.Rama> Ramas;
            public List<Interseccion.Esquina> Esquinas;
            public double AnguloCruce;
            public int NumeroCruce, NCruces;
        }

        /// <summary>Cruces de dos ejes (IntersectWith; si no da nada, muestreo cada 0.5 m), como interseccion_ejes.</summary>
        private static List<Point2d> CrucesDeEjes(CivAlignment a, CivAlignment b)
        {
            var puntos = new List<Point2d>();
            try
            {
                var pts = new Point3dCollection();
                a.IntersectWith(b, Intersect.OnBothOperands, pts, IntPtr.Zero, IntPtr.Zero);
                foreach (Point3d p in pts) puntos.Add(new Point2d(p.X, p.Y));
            }
            catch (Exception ex) { Historial.Registrar(HerramientaInterseccion + ": IntersectWith falló (" + ex.Message + "); se muestrea"); puntos.Clear(); }
            if (puntos.Count == 0) puntos = CrucesPorMuestreo(a, b, 0.5);
            return puntos;
        }

        /// <summary>Dirección de avance del eje en la progresiva pk (diferencia de PointLocation a ±0.5 m, dentro del eje).</summary>
        private static V2 DireccionEn(CivAlignment al, double pk)
        {
            double s0 = Math.Max(al.StartingStation, pk - 0.5), s1 = Math.Min(al.EndingStation, pk + 0.5);
            double x0 = 0, y0 = 0, x1 = 0, y1 = 0;
            al.PointLocation(s0, 0, ref x0, ref y0);
            al.PointLocation(s1, 0, ref x1, ref y1);
            return new V2(x1 - x0, y1 - y0).Unitario;
        }

        private static DatosInterseccion LeerInterseccion(Transaction tr, JsonElement a)
        {
            string nP = Requerido(a, "principal").Trim(), nS = Requerido(a, "secundaria").Trim();
            var alP = (CivAlignment)tr.GetObject(BuscarAlineamiento(tr, nP), OpenMode.ForRead);
            var alS = (CivAlignment)tr.GetObject(BuscarAlineamiento(tr, nS), OpenMode.ForRead);
            if (alP.ObjectId == alS.ObjectId) throw new ArgumentException("'principal' y 'secundaria' son el mismo eje: indica dos ejes distintos.");
            if (!Tiene(a, "media_calzada_principal") || !Tiene(a, "media_calzada_secundaria"))
                throw new ArgumentException("Faltan 'media_calzada_principal' y/o 'media_calzada_secundaria' (distancia del eje al borde del pavimento, > 0).");
            double mP = Num(a, "media_calzada_principal", double.NaN), mS = Num(a, "media_calzada_secundaria", double.NaN);
            if (!(mP > 0) || !(mS > 0)) throw new ArgumentException("'media_calzada_principal' y 'media_calzada_secundaria' deben ser > 0.");

            var cruces = CrucesDeEjes(alP, alS);
            if (cruces.Count == 0) throw new ArgumentException("Los ejes '" + alP.Name + "' y '" + alS.Name + "' no se cruzan (interseccion_ejes no da ningún punto). Una intersección a nivel necesita un cruce.");
            var lista = new List<(Point2d p, double pkP, double pkS)>();
            foreach (var p in cruces)
            {
                double pkP = 0, oP = 0, pkS = 0, oS = 0;
                alP.StationOffset(p.X, p.Y, ref pkP, ref oP);
                alS.StationOffset(p.X, p.Y, ref pkS, ref oS);
                lista.Add((p, pkP, pkS));
            }
            lista = lista.OrderBy(c => c.pkP).ToList();
            int n;
            if (Tiene(a, "cruce"))
            {
                n = (int)Math.Round(Num(a, "cruce", 1));
                if (n < 1 || n > lista.Count) throw new ArgumentException("'cruce' = " + n + " no existe: los ejes se cruzan " + lista.Count + " vez/veces (1 a " + lista.Count + ", por progresiva de la principal).");
            }
            else if (lista.Count == 1) n = 1;
            else throw new ArgumentException("Los ejes se cruzan " + lista.Count + " veces, en las progresivas de '" + alP.Name + "' " + string.Join(", ", lista.Select(c => F3(c.pkP))) + ". Pasa 'cruce' (1 a " + lista.Count + ").");
            var c0 = lista[n - 1];

            // una rama existe si el eje sigue más allá del borde de la otra vía y de 1 m (en una T, uno de los dos lados no)
            Func<CivAlignment, double, double, (bool adelante, bool atras)> ramas = (al, pk, otraMedia) =>
                (al.EndingStation - pk > otraMedia + 1.0, pk - al.StartingStation > otraMedia + 1.0);
            var rP = ramas(alP, c0.pkP, mS);
            var rS = ramas(alS, c0.pkS, mP);
            var viaP = new Interseccion.Via { Nombre = alP.Name, Direccion = DireccionEn(alP, c0.pkP), ProgresivaCruce = c0.pkP, MediaCalzada = mP, RamaAdelante = rP.adelante, RamaAtras = rP.atras };
            var viaS = new Interseccion.Via { Nombre = alS.Name, Direccion = DireccionEn(alS, c0.pkS), ProgresivaCruce = c0.pkS, MediaCalzada = mS, RamaAdelante = rS.adelante, RamaAtras = rS.atras };
            var cruce = new V2(c0.p.X, c0.p.Y);
            var listaRamas = Interseccion.Ramas(viaP, viaS);
            return new DatosInterseccion
            {
                Principal = alP, Secundaria = alS, ViaP = viaP, ViaS = viaS, Cruce = cruce, Ramas = listaRamas,
                Esquinas = Interseccion.Esquinas(cruce, listaRamas), AnguloCruce = Interseccion.AnguloCruce(viaP, viaS),
                NumeroCruce = n, NCruces = lista.Count
            };
        }

        /// <summary>Radios pedidos por esquina: 'esquinas' [{esquina, radio | radio_extremo, radio_central, desplazamiento}] o 'radio' para todas.</summary>
        private static Dictionary<int, Interseccion.Radios> LeerRadios(JsonElement a, List<Interseccion.Esquina> esquinas)
        {
            var r = new Dictionary<int, Interseccion.Radios>();
            if (Tiene(a, "esquinas"))
            {
                var j = JsonArg(a, "esquinas");
                if (j.ValueKind != JsonValueKind.Array || j.GetArrayLength() == 0) throw new ArgumentException("'esquinas' debe ser una lista: [{\"esquina\": 1, \"radio\": 15}, {\"esquina\": 2, \"radio_extremo\": 36, \"radio_central\": 12, \"desplazamiento\": 0.6}].");
                foreach (var e in j.EnumerateArray())
                {
                    if (e.ValueKind != JsonValueKind.Object || !Tiene(e, "esquina")) throw new ArgumentException("Cada elemento de 'esquinas' necesita 'esquina' (número de proponer).");
                    int k = (int)Math.Round(Num(e, "esquina", 0));
                    if (!esquinas.Any(x => x.Numero == k)) throw new ArgumentException("La esquina " + k + " no existe: la intersección tiene las esquinas " + string.Join(", ", esquinas.Select(x => x.Numero)) + " (ver accion=proponer).");
                    if (r.ContainsKey(k)) throw new ArgumentException("La esquina " + k + " está dos veces en 'esquinas'.");
                    Func<string, double?> num = n2 => Tiene(e, n2) ? Num(e, n2, double.NaN) : (double?)null;
                    var rad = new Interseccion.Radios { Radio = num("radio"), RadioExtremo = num("radio_extremo"), RadioCentral = num("radio_central"), Desplazamiento = num("desplazamiento") };
                    if (rad.Radio.HasValue == rad.RadioExtremo.HasValue) throw new ArgumentException("Esquina " + k + ": da 'radio' (curva simple) o 'radio_extremo', 'radio_central' y 'desplazamiento' (tres centros), no las dos cosas ni ninguna.");
                    r[k] = rad;
                }
            }
            else if (Tiene(a, "radio"))
            {
                double rr = Num(a, "radio", double.NaN);
                foreach (var e in esquinas) r[e.Numero] = new Interseccion.Radios { Radio = rr };
            }
            return r;
        }

        /// <summary>Afina una conexión con el eje real (StationOffset del punto calculado con el eje recto) y dice si cae dentro del eje.</summary>
        private static Dictionary<string, object> ConexionReal(Interseccion.Conexion c, CivAlignment al, List<string> avisos, int esquina)
        {
            double pk = 0, off = 0;
            bool ok = true;
            try { al.StationOffset(c.Punto.X, c.Punto.Y, ref pk, ref off); } catch { ok = false; }
            bool dentro = ok && pk >= al.StartingStation - 1e-6 && pk <= al.EndingStation + 1e-6;
            if (!dentro) avisos.Add("Esquina " + esquina + ": la conexión con '" + al.Name + "' (" + F3(c.Progresiva) + ") cae fuera del eje (" + F3(al.StartingStation) + "-" + F3(al.EndingStation) + "): el acuerdo no cabe con ese radio.");
            else if (Math.Abs(pk - c.Progresiva) > 0.5 || Math.Abs(Math.Abs(off) - Math.Abs(c.Desplazamiento)) > 0.25)
                avisos.Add("Esquina " + esquina + ": el eje '" + al.Name + "' es curvo cerca del cruce (conexión a " + F3(pk) + " frente a " + F3(c.Progresiva) + " con el eje recto); Civil 3D ajusta el acuerdo al eje real.");
            return new Dictionary<string, object>
            {
                ["eje"] = c.Eje, ["pk"] = N(dentro ? pk : c.Progresiva), ["pk_eje_recto"] = N(c.Progresiva),
                ["desplazamiento"] = N(c.Desplazamiento), ["x"] = N(c.Punto.X), ["y"] = N(c.Punto.Y), ["dentro_del_eje"] = dentro
            };
        }

        /// <summary>Cota de la rasante en pk o null (fuera de rango o sin rasante).</summary>
        private static double? CotaRasante(CivProfile pr, double pk)
        {
            if (pr == null || pk < pr.StartingStation - 1e-6 || pk > pr.EndingStation + 1e-6) return null;
            try { return pr.ElevationAt(Math.Min(Math.Max(pk, pr.StartingStation), pr.EndingStation)); } catch { return null; }
        }

        /// <summary>Pendiente (tanto por uno) de la rasante en pk por diferencia de cotas a ±1 m, dentro del perfil.</summary>
        private static double? PendienteRasante(CivProfile pr, double pk)
        {
            if (pr == null) return null;
            double s0 = Math.Max(pr.StartingStation, pk - 1), s1 = Math.Min(pr.EndingStation, pk + 1);
            if (s1 - s0 < 0.1) return null;
            var z0 = CotaRasante(pr, s0); var z1 = CotaRasante(pr, s1);
            return z0.HasValue && z1.HasValue ? (z1 - z0) / (s1 - s0) : null;
        }

        private static CivProfile RasanteOpcional(Transaction tr, JsonElement a, string param, CivAlignment al)
        {
            string n = Str(a, param);
            if (string.IsNullOrWhiteSpace(n)) return null;
            return (CivProfile)tr.GetObject(BuscarPerfil(tr, al.ObjectId, n.Trim()), OpenMode.ForRead);
        }

        private static object DirTexto(Interseccion.Rama r) => new { eje = r.Eje, sentido = r.Sentido > 0 ? "adelante" : "atras", rumbo_grados = N(Normalizar360(r.Direccion.Angulo * 180 / Math.PI)) };
        private static double Normalizar360(double g) { g %= 360; return g < 0 ? g + 360 : g; }

        /// <summary>La propuesta completa (proponer; y lo previsto de crear).</summary>
        private static Dictionary<string, object> Propuesta(Transaction tr, JsonElement a, DatosInterseccion d, Dictionary<int, Interseccion.Radios> radios, List<string> avisos)
        {
            var prP = RasanteOpcional(tr, a, "rasante_principal", d.Principal);
            var prS = RasanteOpcional(tr, a, "rasante_secundaria", d.Secundaria);
            double bombeo = Num(a, "bombeo", 2.0) / 100.0;
            double? dpP = Tiene(a, "dp_principal") ? Num(a, "dp_principal", double.NaN) : (double?)null;
            double? dpS = Tiene(a, "dp_secundaria") ? Num(a, "dp_secundaria", double.NaN) : (double?)null;
            // DG-2018, 502.02.01: «Las Intersecciones en ángulo recto, por lo general son las que proporcionan mayor seguridad»
            // (sin un ángulo mínimo). El límite de 60° es del Green Book (2011, 9.4: ramas con PARE), no de la DG-2018.
            if (d.AnguloCruce < 85) avisos.Add("Los ejes se cruzan a " + F3(d.AnguloCruce) + "°: la DG-2018 (502.02.01) dice que las intersecciones en ángulo recto son por lo general las más seguras (no da un ángulo mínimo)"
                + (d.AnguloCruce < 60 ? "; el Green Book (AASHTO 2011, 9.4) pide no bajar de 60° en las ramas con PARE: conviene corregir el trazado de la secundaria cerca del cruce." : "."));

            var esquinas = new List<object>();
            foreach (var e in d.Esquinas)
            {
                var fila = new Dictionary<string, object>
                {
                    ["esquina"] = e.Numero,
                    ["entrada"] = DirTexto(e.Entrada), ["salida"] = DirTexto(e.Salida),
                    ["etiqueta"] = e.Entrada.Eje + " (" + (e.Entrada.Sentido > 0 ? "adelante" : "atrás") + ") → " + e.Salida.Eje + " (" + (e.Salida.Sentido > 0 ? "adelante" : "atrás") + ")",
                    ["angulo_giro"] = N(e.AnguloGiro),
                    ["cruce_bordes"] = new { x = N(e.CruceBordes.X), y = N(e.CruceBordes.Y) }
                };
                if (radios.TryGetValue(e.Numero, out var r))
                {
                    Interseccion.AplicarRadios(e, d.Cruce, r);
                    var alIn = e.Entrada.Eje == d.Principal.Name ? d.Principal : d.Secundaria;
                    var alOut = e.Salida.Eje == d.Principal.Name ? d.Principal : d.Secundaria;
                    var cIn = ConexionReal(e.ConexionEntrada, alIn, avisos, e.Numero);
                    var cOut = ConexionReal(e.ConexionSalida, alOut, avisos, e.Numero);
                    fila["tipo"] = r.TresCentros ? "tres_centros" : "simple";
                    if (r.TresCentros) { fila["radio_extremo"] = N(r.RadioExtremo.Value); fila["radio_central"] = N(r.RadioCentral.Value); fila["desplazamiento"] = N(r.Desplazamiento.Value); fila["angulo_extremo"] = N(e.AnguloExtremo); fila["longitud_extremo"] = N(e.LongitudExtremo); fila["longitud_central"] = N(e.LongitudCentral); }
                    else fila["radio"] = N(r.Radio.Value);
                    fila["tangente"] = N(e.Tangente);
                    fila["longitud"] = N(e.Longitud);
                    fila["conexion_entrada"] = cIn;
                    fila["conexion_salida"] = cOut;
                    var prIn = alIn == d.Principal ? prP : prS; var prOut = alOut == d.Principal ? prP : prS;
                    if (prIn != null && prOut != null)
                    {
                        var zIn = CotaRasante(prIn, (double)cIn["pk"]); var zOut = CotaRasante(prOut, (double)cOut["pk"]);
                        if (zIn.HasValue && zOut.HasValue)
                        {
                            double z1 = zIn.Value - bombeo * Math.Abs(e.ConexionEntrada.Desplazamiento), z2 = zOut.Value - bombeo * Math.Abs(e.ConexionSalida.Desplazamiento);
                            fila["perfil"] = new { cota_inicio = N(z1), cota_fin = N(z2), pendiente_pct = N((z2 - z1) / Math.Max(e.Longitud, 1e-6) * 100) };
                        }
                        else avisos.Add("Esquina " + e.Numero + ": una conexión cae fuera de la rasante de su eje; el acuerdo se crearía sin perfil.");
                    }
                }
                if (dpP.HasValue || dpS.HasValue)
                {
                    double dIn = (e.Entrada.Eje == d.Principal.Name ? dpP : dpS) ?? double.NaN, dOut = (e.Salida.Eje == d.Principal.Name ? dpP : dpS) ?? double.NaN;
                    if (!double.IsNaN(dIn) && !double.IsNaN(dOut))
                    {
                        var (ta, tb) = Interseccion.Triangulo(e, d.Cruce, dIn, dOut);
                        fila["triangulo_visibilidad"] = new { cruce = new { x = N(d.Cruce.X), y = N(d.Cruce.Y) }, en_entrada = new { x = N(ta.X), y = N(ta.Y), distancia = N(dIn) }, en_salida = new { x = N(tb.X), y = N(tb.Y), distancia = N(dOut) } };
                    }
                }
                esquinas.Add(fila);
            }

            // 502.12: pendiente inicial de la secundaria frente al carril prolongado de la principal
            var p502 = new List<object>();
            if (prP != null && prS != null)
            {
                var gP = PendienteRasante(prP, d.ViaP.ProgresivaCruce);
                foreach (var rama in d.Ramas.Where(x => x.Eje == d.Secundaria.Name))
                {
                    double pkR = d.ViaS.ProgresivaCruce + rama.Sentido * (d.ViaP.MediaCalzada + 5);
                    var gS = PendienteRasante(prS, pkR);
                    if (!gP.HasValue || !gS.HasValue) { avisos.Add("502.12: no se pudo leer la pendiente de las rasantes en la rama " + (rama.Sentido > 0 ? "adelante" : "atrás") + " de la secundaria."); continue; }
                    var (carril, sec) = Interseccion.Pendientes502_12(d.ViaP, gP.Value, bombeo, rama, gS.Value);
                    p502.Add(new { rama = rama.Sentido > 0 ? "adelante" : "atras", pendiente_carril_prolongado_pct = N(carril * 100), pendiente_secundaria_pct = N(sec * 100), diferencia_pct = N(Math.Abs(sec - carril) * 100) });
                }
            }
            else if (prP != null || prS != null) avisos.Add("502.12: pasa las dos rasantes ('rasante_principal' y 'rasante_secundaria') para comparar las pendientes.");

            return new Dictionary<string, object>
            {
                ["principal"] = d.Principal.Name, ["secundaria"] = d.Secundaria.Name,
                ["cruce"] = new { numero = d.NumeroCruce, de = d.NCruces, x = N(d.Cruce.X), y = N(d.Cruce.Y), pk_principal = N(d.ViaP.ProgresivaCruce), pk_secundaria = N(d.ViaS.ProgresivaCruce) },
                ["angulo_cruce"] = N(d.AnguloCruce),
                ["tipo"] = d.Ramas.Count == 4 ? "cruce" : "T",
                ["ramas"] = d.Ramas.Select(DirTexto).ToList(),
                ["esquinas"] = esquinas,
                ["pendientes_502_12"] = p502,
                ["bombeo_pct"] = N(bombeo * 100)
            };
        }

        private static string[] NombresTipoCurva()
        {
            try { return Enum.GetNames(typeof(Autodesk.Civil.CurbReturnCurveGroupType)); }
            catch (Exception ex) { Historial.Registrar(HerramientaInterseccion + ": no se pudieron leer los valores de CurbReturnCurveGroupType: " + ex.Message); return new string[0]; }
        }

        /// <summary>Estado de un acuerdo (listar y relectura): padres, desplazamientos, radios, progresivas y su perfil.</summary>
        private static Dictionary<string, object> EstadoAcuerdo(Transaction tr, CivAlignment al)
        {
            var e = new Dictionary<string, object> { ["nombre"] = al.Name, ["longitud"] = N(al.Length), ["pk_inicial"] = N(al.StartingStation), ["pk_final"] = N(al.EndingStation) };
            bool conectado = false;
            try { conectado = al.IsConnectedAlignment; } catch (Exception ex) { e["error_is_connected"] = ex.Message; }
            e["conectado"] = conectado;
            try
            {
                var info = al.ConnectedAlignmentInfo;
                if (info != null)
                {
                    e["tipo_curva"] = info.CurveGroupType.ToString();
                    e["eje_entrada"] = NombreAlineamiento(tr, info.IncomingParentAlignmentId);
                    e["eje_salida"] = NombreAlineamiento(tr, info.OutgoingParentAlignmentId);
                    e["desplazamiento_entrada"] = N(info.OffsetIn);
                    e["desplazamiento_salida"] = N(info.OffsetOut);
                    if (info is Civ.ConnectedAlignmentArcInfo arco) e["radio"] = N(arco.CurveRadius);
                    if (info is Civ.ConnectedAlignmentCCCInfo ccc) { e["radio_extremo_entrada"] = N(ccc.ArcInRadius); e["radio_central"] = N(ccc.ArcMiddleRadius); e["radio_extremo_salida"] = N(ccc.ArcOutRadius); e["longitud_extremo_entrada"] = N(ccc.ArcInLength); e["longitud_extremo_salida"] = N(ccc.ArcOutLength); }
                    e["clase_info"] = info.GetType().Name;
                }
            }
            catch (Exception ex) { e["error_info"] = ex.Message; }
            // radios medidos en las curvas del propio acuerdo (no depende de las clases de info)
            try { e["curvas"] = CurvasDelAlineamiento(al).Select(c => c.TryGetValue("radio", out var r) ? r : null).ToList(); } catch { }
            var perfiles = new List<object>();
            foreach (ObjectId id in al.GetProfileIds())
                if (tr.GetObject(id, OpenMode.ForRead) is CivProfile pr)
                {
                    int n = 0; foreach (Civ.ProfilePVI _ in pr.PVIs) n++;
                    perfiles.Add(new { nombre = pr.Name, pvis = n, cota_inicio = N(CotaRasante(pr, pr.StartingStation) ?? double.NaN), cota_fin = N(CotaRasante(pr, pr.EndingStation) ?? double.NaN) });
                }
            e["perfiles"] = perfiles;
            if (!string.IsNullOrWhiteSpace(al.Description)) e["descripcion"] = al.Description;
            return e;
        }

        /// <summary>Desplazamiento con signo de un punto respecto de un eje y su progresiva; null si cae fuera.</summary>
        private static (double pk, double off)? Medir(CivAlignment eje, double x, double y)
        {
            try { double pk = 0, off = 0; eje.StationOffset(x, y, ref pk, ref off); return (pk, off); } catch { return null; }
        }

        /// <summary>
        /// Mide un acuerdo recién creado (en la misma transacción, antes de confirmar): su inicio debe caer sobre el borde de
        /// la entrada y su final sobre el de la salida, con el desplazamiento pedido y su signo. Devuelve el error o null.
        /// </summary>
        private static string ComprobarAcuerdo(CivAlignment ac, CivAlignment alIn, CivAlignment alOut, Interseccion.Esquina e)
        {
            double xi = 0, yi = 0, xf = 0, yf = 0;
            ac.PointLocation(ac.StartingStation, 0, ref xi, ref yi);
            ac.PointLocation(ac.EndingStation, 0, ref xf, ref yf);
            var mi = Medir(alIn, xi, yi); var mf = Medir(alOut, xf, yf);
            double esperadoIn = e.ConexionEntrada.Desplazamiento, esperadoOut = e.ConexionSalida.Desplazamiento;
            if (mi == null || mf == null) return "no se pudo medir el acuerdo sobre sus ejes (StationOffset)";
            string que = null;
            if (Math.Abs(mi.Value.off - esperadoIn) > ToleranciaAcuerdo)
                que = "su inicio queda a " + F3(mi.Value.off) + " m de '" + alIn.Name + "' y se pidió " + F3(esperadoIn);
            else if (Math.Abs(mf.Value.off - esperadoOut) > ToleranciaAcuerdo)
                que = "su final queda a " + F3(mf.Value.off) + " m de '" + alOut.Name + "' y se pidió " + F3(esperadoOut);
            if (que == null) return null;
            bool alReves = Math.Abs(mi.Value.off + esperadoIn) <= ToleranciaAcuerdo || Math.Abs(mf.Value.off + esperadoOut) <= ToleranciaAcuerdo;
            return que + (alReves ? " (salió en el lado contrario: repite con signo_desplazamiento = -1 y anótalo en el informe)" : "");
        }

        private static void RegistrarIntersecciones()
        {
            Registrar(new Herramienta
            {
                Nombre = HerramientaInterseccion,
                EsLectura = a => { string ac = (Argumentos.Str(a, "accion") ?? "").Trim().ToLowerInvariant(); return ac == "proponer" || ac == "listar"; },
                Descripcion = "Intersección a nivel de dos ejes (1.27.0; DG-2018, 502). La API de Civil 3D no crea el objeto Intersección: esta herramienta crea los ACUERDOS DE ESQUINA (alineamientos conectados, Alignment.CreateConnectedAlignment) y su perfil. accion = 'proponer' (solo lee, sin Deshacer: cruce, ángulo, ramas, esquinas numeradas con su ángulo de giro, y con 'radio' o 'esquinas' la tangente, la longitud y la conexión con cada eje; con 'dp_principal'/'dp_secundaria' el triángulo de visibilidad, 502.03.02; con las dos rasantes, el perfil de cada acuerdo y las pendientes de 502.12), 'crear' (escritura: un acuerdo '<nombre> - Esquina <n>' por esquina con radio y, con las dos rasantes, su perfil de dos PVI, cota de la rasante del eje menos bombeo × desplazamiento; todo en UNA entrada de Deshacer; antes de confirmar mide cada acuerdo sobre sus ejes y, si sale en otra esquina, no escribe nada) y 'listar' (solo lee: los acuerdos del dibujo). Los radios de la norma (Tabla 502.02 por vehículo VL/VP/VA y ángulo de giro; Tabla 502.04 con velocidad de giro) los propone el puente con velocidad_diseno o vehiculo_diseno; aquí se dan en metros.",
                Parametros =
                {
                    P("accion", "string", "proponer, crear o listar", true),
                    P("principal", "string", "proponer/crear: eje de la vía principal (listar_alineamientos)"),
                    P("secundaria", "string", "proponer/crear: eje de la vía secundaria"),
                    P("media_calzada_principal", "number", "proponer/crear: distancia del eje principal al borde del pavimento (m, > 0)"),
                    P("media_calzada_secundaria", "number", "proponer/crear: distancia del eje secundario al borde del pavimento (m, > 0)"),
                    P("cruce", "number", "Si los ejes se cruzan varias veces, cuál (1, 2... por progresiva de la principal)"),
                    P("radio", "number", "Radio (m) de una curva simple para todas las esquinas"),
                    P("esquinas", "json", "Radios por esquina (número de proponer): [{\"esquina\": 1, \"radio\": 15}, {\"esquina\": 2, \"radio_extremo\": 36, \"radio_central\": 12, \"desplazamiento\": 0.6}]. En crear solo se crean las esquinas de la lista (con 'radio', todas)"),
                    P("rasante_principal", "string", "Rasante de la principal (para el perfil de los acuerdos y 502.12)"),
                    P("rasante_secundaria", "string", "Rasante de la secundaria"),
                    P("bombeo", "number", "Bombeo de las calzadas en % (por defecto 2): baja la cota del borde respecto del eje"),
                    P("dp_principal", "number", "proponer: distancia de visibilidad de parada en la principal (m) para el triángulo de visibilidad"),
                    P("dp_secundaria", "number", "proponer: distancia de visibilidad de parada en la secundaria (m)"),
                    P("nombre", "string", "crear: nombre base de los acuerdos (por defecto '<principal> x <secundaria>'); cada uno se llama '<nombre> - Esquina <n>'"),
                    P("estilo", "string", "crear: estilo de alineamiento de los acuerdos (por defecto el de la principal)"),
                    P("parametros_norma", "json", "Lo pasa el puente: con qué datos de la DG-2018 se eligieron los radios; se guarda en la descripción de cada acuerdo"),
                    P("tipo_curva_api", "string", "Solo si el plugin no reconoce el valor de CurbReturnCurveGroupType: el nombre literal (paso 0 de VALIDACION_127)"),
                    P("signo_desplazamiento", "number", "Solo para la validación: 1 (por defecto) o -1 si Civil 3D toma OffsetIn/OffsetOut con el signo contrario"),
                    P("simular", "boolean", "crear: con true devuelve los acuerdos previstos sin tocar el dibujo (ni copia)")
                },
                Ejecutar = a =>
                {
                    string accion = (Requerido(a, "accion") ?? "").Trim().ToLowerInvariant();
                    if (!AccionesInterseccion.Contains(accion)) throw new ArgumentException("accion '" + accion + "' no existe. Acciones: " + string.Join(", ", AccionesInterseccion) + ".");
                    if (accion == "listar") return ListarAcuerdos();
                    if (accion == "proponer") return ProponerInterseccion(a);
                    return Escritura.Ejecutar(HerramientaInterseccion, a, ctx => CrearAcuerdos(ctx, a));
                }
            });
        }

        private static object ListarAcuerdos()
        {
            var doc = DocActivo();
            var lista = new List<object>();
            using (BloquearParaLeer(doc))
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                foreach (ObjectId id in CivilApplication.ActiveDocument.GetAlignmentIds())
                {
                    if (!(tr.GetObject(id, OpenMode.ForRead) is CivAlignment al)) continue;
                    bool c = false;
                    try { c = al.IsConnectedAlignment; } catch { }
                    if (c) lista.Add(EstadoAcuerdo(tr, al));
                }
                tr.Commit();
            }
            return new { n = lista.Count, acuerdos = lista, tipos_curva_api = NombresTipoCurva() };
        }

        private static object ProponerInterseccion(JsonElement a)
        {
            var doc = DocActivo();
            var avisos = new List<string>();
            Dictionary<string, object> r;
            using (BloquearParaLeer(doc))
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var d = LeerInterseccion(tr, a);
                r = Propuesta(tr, a, d, LeerRadios(a, d.Esquinas), avisos);
                tr.Commit();
            }
            r["tipos_curva_api"] = NombresTipoCurva();
            r["avisos"] = avisos;
            return r;
        }

        private static object CrearAcuerdos(Escritura.Contexto ctx, JsonElement a)
        {
            var doc = ctx.Doc;
            string nombreBase = null, accionTxt = "Crear los acuerdos de esquina de la intersección";
            List<(Interseccion.Esquina e, string nombre)> plan = null;
            DatosInterseccion d = null;
            Dictionary<string, object> propuesta = null;
            var creados = new List<ObjectId>();
            string[] tipos = NombresTipoCurva();
            double signo = Num(a, "signo_desplazamiento", 1) < 0 ? -1 : 1;
            string forzado = Str(a, "tipo_curva_api");
            string notaNorma = Tiene(a, "parametros_norma") ? JsonArg(a, "parametros_norma").GetRawText() : null;

            Func<Transaction, Dictionary<string, object>> preparar = tr =>
            {
                d = LeerInterseccion(tr, a);
                var radios = LeerRadios(a, d.Esquinas);
                if (radios.Count == 0) throw new ArgumentException("crear necesita los radios: 'radio' (todas las esquinas) o 'esquinas'. Usa accion=proponer para ver las esquinas, o el puente con velocidad_diseno o vehiculo_diseno para los radios de la DG-2018.");
                propuesta = Propuesta(tr, a, d, radios, ctx.Avisos);
                nombreBase = (Str(a, "nombre") ?? "").Trim();
                if (nombreBase.Length == 0) nombreBase = d.Principal.Name + " x " + d.Secundaria.Name;
                var existentes = NombresAlineamientos(tr);
                plan = new List<(Interseccion.Esquina, string)>();
                foreach (var e in d.Esquinas.Where(x => radios.ContainsKey(x.Numero)))
                {
                    string n = nombreBase + " - Esquina " + e.Numero;
                    if (existentes.Contains(n, StringComparer.OrdinalIgnoreCase)) throw new ArgumentException("Ya existe el alineamiento '" + n + "'. Pasa otro 'nombre' o usa interseccion accion=listar.");
                    var alIn = e.Entrada.Eje == d.Principal.Name ? d.Principal : d.Secundaria; var alOut = e.Salida.Eje == d.Principal.Name ? d.Principal : d.Secundaria;
                    foreach (var (c, al) in new[] { (e.ConexionEntrada, alIn), (e.ConexionSalida, alOut) })
                    {
                        var m = Medir(al, c.Punto.X, c.Punto.Y);
                        if (m == null || m.Value.pk < al.StartingStation - 1e-6 || m.Value.pk > al.EndingStation + 1e-6)
                            throw new ArgumentException("Esquina " + e.Numero + ": la conexión con '" + al.Name + "' cae fuera del eje; con ese radio el acuerdo no cabe. Usa un radio menor o alarga el eje.");
                    }
                    Interseccion.ElegirTipoCurva(tipos, e.Radios.TresCentros, forzado);   // falla aquí, sin tocar nada, si no se reconoce
                    plan.Add((e, n));
                }
                return new Dictionary<string, object> { ["acuerdos"] = plan.Select(p => p.nombre).ToList(), ["existen"] = false };
            };

            return Escritura.CrearObjeto(ctx, new Escritura.Creacion
            {
                Accion = accionTxt,
                Antes = preparar,
                Prevision = tr =>
                {
                    var p = new Dictionary<string, object> { ["acuerdos"] = plan.Select(x => x.nombre).ToList(), ["existen"] = true, ["n_acuerdos"] = plan.Count, ["propuesta"] = propuesta };
                    return p;
                },
                Esperado = new Dictionary<string, object> { ["existen"] = true },
                Crear = tr =>
                {
                    var db = doc.Database;
                    var alP = (CivAlignment)tr.GetObject(d.Principal.ObjectId, OpenMode.ForRead);
                    string estilo = Str(a, "estilo");
                    ObjectId idEstilo = string.IsNullOrWhiteSpace(estilo) ? alP.StyleId : BuscarEstiloAlineamiento(tr, estilo.Trim());
                    ObjectId idCapa = alP.LayerId, idSitio = alP.SiteId;
                    var prP = RasanteOpcional(tr, a, "rasante_principal", d.Principal);
                    var prS = RasanteOpcional(tr, a, "rasante_secundaria", d.Secundaria);
                    double bombeo = Num(a, "bombeo", 2.0) / 100.0;
                    ObjectId idEstiloPr = ObjectId.Null, idEtiqPr = ObjectId.Null, idCapaPr = ObjectId.Null;
                    if (prP != null && prS != null)
                    {
                        idEstiloPr = EstiloPerfilPorDefecto(tr, ctx.Avisos, out _);
                        idEtiqPr = ConjuntoEtiquetasPerfilPorDefecto(tr, ctx.Avisos, out _);
                        idCapaPr = CapaParaPerfiles(tr, db, ctx.Avisos);
                    }
                    else ctx.Avisos.Add("Sin 'rasante_principal' y 'rasante_secundaria' los acuerdos se crean sin perfil.");

                    foreach (var (e, nombre) in plan)
                    {
                        var alIn = e.Entrada.Eje == d.Principal.Name ? d.Principal : d.Secundaria; var alOut = e.Salida.Eje == d.Principal.Name ? d.Principal : d.Secundaria;
                        var mIn = Medir(alIn, e.ConexionEntrada.Punto.X, e.ConexionEntrada.Punto.Y).Value;
                        var mOut = Medir(alOut, e.ConexionSalida.Punto.X, e.ConexionSalida.Punto.Y).Value;
                        var p = new Civ.ConnectedAlignmentParams();
                        p.IncomingParentAlignmentId = alIn.ObjectId;
                        p.IncomingParentAlignmentStation = mIn.pk;
                        p.OutgoingParentAlignmentId = alOut.ObjectId;
                        p.OutgoingParentAlignmentStation = mOut.pk;
                        p.OffsetIn = signo * e.ConexionEntrada.Desplazamiento;
                        p.OffsetOut = signo * e.ConexionSalida.Desplazamiento;
                        string tipo = Interseccion.ElegirTipoCurva(tipos, e.Radios.TresCentros, forzado);
                        p.CurveGroupType = (Autodesk.Civil.CurbReturnCurveGroupType)Enum.Parse(typeof(Autodesk.Civil.CurbReturnCurveGroupType), tipo);
                        if (e.Radios.TresCentros)
                        {
                            p.ArcInRadius = e.Radios.RadioExtremo.Value; p.ArcMiddleRadius = e.Radios.RadioCentral.Value; p.ArcOutRadius = e.Radios.RadioExtremo.Value;
                            p.ArcInLength = e.LongitudExtremo; p.ArcOutLength = e.LongitudExtremo;
                        }
                        else p.CurveRadius = e.Radios.Radio.Value;
                        string que = "Alignment.CreateConnectedAlignment('" + nombre + "', entrada '" + alIn.Name + "' pk " + F3(mIn.pk) + " desplazamiento " + F3(p.OffsetIn) + ", salida '" + alOut.Name + "' pk " + F3(mOut.pk) + " desplazamiento " + F3(p.OffsetOut) + ", tipo " + tipo + ")";
                        ObjectId id;
                        try { id = CivAlignment.CreateConnectedAlignment(nombre, idSitio, idCapa, idEstilo, ObjectId.Null, p); }
                        catch (Exception ex) { throw ErrorDeCivil3d(ex, "Civil 3D no dejó crear el acuerdo de la esquina " + e.Numero + " con " + que); }
                        if (id.IsNull) throw new InvalidOperationException(que + " no devolvió el acuerdo. Nada queda escrito (la transacción se descarta) y no se reintenta.");
                        var ac = (CivAlignment)tr.GetObject(id, OpenMode.ForWrite);
                        string error = ComprobarAcuerdo(ac, alIn, alOut, e);
                        if (error != null) throw new InvalidOperationException("El acuerdo de la esquina " + e.Numero + " no quedó donde se pidió: " + error + ". Llamada: " + que + ". Nada queda escrito (la transacción se descarta) y no se reintenta.");
                        ac.Description = "Acuerdo de esquina " + e.Numero + " de " + d.Principal.Name + " x " + d.Secundaria.Name + " (interseccion 1.27.0)" + (notaNorma != null ? "; norma: " + notaNorma : "");
                        creados.Add(id);

                        if (prP != null && prS != null)
                        {
                            var prIn = alIn == d.Principal ? prP : prS; var prOut = alOut == d.Principal ? prP : prS;
                            double xi = 0, yi = 0, xf = 0, yf = 0;
                            ac.PointLocation(ac.StartingStation, 0, ref xi, ref yi);
                            ac.PointLocation(ac.EndingStation, 0, ref xf, ref yf);
                            var si = Medir(alIn, xi, yi); var sf = Medir(alOut, xf, yf);
                            var z1 = si.HasValue ? CotaRasante(prIn, si.Value.pk) : null; var z2 = sf.HasValue ? CotaRasante(prOut, sf.Value.pk) : null;
                            if (!z1.HasValue || !z2.HasValue) { ctx.Avisos.Add("Esquina " + e.Numero + ": un extremo del acuerdo cae fuera de la rasante de su eje; se crea sin perfil."); continue; }
                            double c1 = z1.Value - bombeo * Math.Abs(si.Value.off), c2 = z2.Value - bombeo * Math.Abs(sf.Value.off);
                            ObjectId idPr;
                            try { idPr = CivProfile.CreateByLayout(nombre + " - Rasante", id, idCapaPr, idEstiloPr, idEtiqPr); }
                            catch (Exception ex) { throw ErrorDeCivil3d(ex, "Civil 3D no dejó crear el perfil del acuerdo '" + nombre + "' (Profile.CreateByLayout)"); }
                            var pr = (CivProfile)tr.GetObject(idPr, OpenMode.ForWrite);
                            pr.PVIs.AddPVI(ac.StartingStation, c1);
                            pr.PVIs.AddPVI(ac.EndingStation, c2);
                        }
                    }
                    return creados[0];
                },
                Despues = (tr, id) =>
                {
                    var estados = creados.Select(x => EstadoAcuerdo(tr, (CivAlignment)tr.GetObject(x, OpenMode.ForRead))).ToList();
                    return new Dictionary<string, object> { ["acuerdos"] = estados.Select(x => x["nombre"]).ToList(), ["existen"] = estados.Count == plan.Count && estados.All(x => Equals(x["conectado"], true)), ["n_acuerdos"] = estados.Count, ["detalle"] = estados };
                },
                Verificar = despues =>
                {
                    var det = (List<Dictionary<string, object>>)despues["detalle"];
                    for (int i = 0; i < det.Count; i++)
                    {
                        var (e, nombre) = plan[i];
                        if (!Equals(det[i]["conectado"], true)) throw new InvalidOperationException("El acuerdo '" + nombre + "' se creó pero Civil 3D no lo da como conectado (IsConnectedAlignment). No se reintenta.");
                        double largo = Convert.ToDouble(det[i]["longitud"] ?? 0.0, CultureInfo.InvariantCulture);
                        if (largo < e.Longitud - 0.05) throw new InvalidOperationException("El acuerdo '" + nombre + "' mide " + F3(largo) + " m y la curva pedida " + F3(e.Longitud) + " m. No se reintenta.");
                        if (!e.Radios.TresCentros && det[i].TryGetValue("radio", out var r) && r is double rr && Math.Abs(rr - e.Radios.Radio.Value) > 0.01)
                            throw new InvalidOperationException("El acuerdo '" + nombre + "' tiene radio " + F3(rr) + " (ConnectedAlignmentInfo) y se pidió " + F3(e.Radios.Radio.Value) + ". No se reintenta.");
                        // radios medidos en las curvas del acuerdo: deben estar los pedidos (simple: R; tres centros: R1 y R2)
                        var medidos = det[i].TryGetValue("curvas", out var cv) && cv is List<object> lc ? lc.OfType<double>().ToList() : new List<double>();
                        var pedidos = e.Radios.TresCentros ? new[] { e.Radios.RadioExtremo.Value, e.Radios.RadioCentral.Value } : new[] { e.Radios.Radio.Value };
                        foreach (double rp in pedidos)
                            if (!medidos.Any(m => Math.Abs(m - rp) <= 0.01))
                                throw new InvalidOperationException("El acuerdo '" + nombre + "' no tiene ninguna curva de radio " + F3(rp) + " (curvas medidas: " + (medidos.Count == 0 ? "ninguna" : string.Join(", ", medidos.Select(F3))) + "). No se reintenta.");
                    }
                },
                Extra = () => new { propuesta, tipos_curva_api = tipos }
            });
        }
    }
}
