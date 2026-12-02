using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace ArbaMcp.Nucleo
{
    /// <summary>Lo que pide la acción 'vertices' de la herramienta polilinea (1.26.0).</summary>
    public sealed class OpcionesVertices
    {
        public List<Punto3> Puntos = new List<Punto3>();
        /// <summary>True si los vértices traían z ([x, y, z]); todos la traen o ninguno.</summary>
        public bool ConZ;
        public bool Cerrada;
        /// <summary>"2d", "3d" o null (sin pedir: 3d si los vértices traen z).</summary>
        public string Tipo;
        public double? Elevacion;
        public string Capa;
    }

    /// <summary>Lo que pide la acción 'desde_eje' de la herramienta polilinea (1.26.0).</summary>
    public sealed class OpcionesDesdeEje
    {
        public string Eje;
        /// <summary>Desplazamiento en m: negativo a la izquierda, positivo a la derecha (como pk_a_punto).</summary>
        public double Desplazamiento;
        /// <summary>Null: el inicio (o el final) del eje.</summary>
        public double? Desde, Hasta;
        public double Paso = PolilineaEje.PasoPorDefecto;
        public List<double> ProgresivasExtra = new List<double>();
        /// <summary>superficie, rasante o constante.</summary>
        public string Cota;
        public string Superficie;
        public string Perfil;
        public bool Peralte;
        /// <summary>Segmento del peralte (nombre del enumerado que da listar_peralte); null: se elige por el lado.</summary>
        public string Segmento;
        /// <summary>Pendiente transversal constante en % (alternativa al peralte).</summary>
        public double? PendienteTransversal;
        public double? ValorCota;
        public bool OmitirSinCota;
        public string Capa;
    }

    /// <summary>La polilínea que se va a crear: tipo, vértices finales (con su z), cerrada y la elevación de la 2D.</summary>
    public sealed class PolilineaPrevista
    {
        public string Tipo;
        public List<Punto3> Puntos = new List<Punto3>();
        /// <summary>Progresiva de cada vértice (solo desde_eje; vacía en vertices).</summary>
        public List<double> Progresivas = new List<double>();
        public bool Cerrada;
        /// <summary>Elevación de la polilínea 2D (la z de todos sus vértices).</summary>
        public double Elevacion;
        public bool EsTresD => Tipo == PolilineaEje.Tipo3d;
        public double Longitud => PolilineaEje.Longitud(Puntos, Cerrada, EsTresD);
    }

    /// <summary>
    /// Pendiente transversal (%) de un segmento del peralte a lo largo del eje, interpolada linealmente entre las
    /// progresivas críticas que tienen ese segmento; antes de la primera y después de la última vale la del extremo.
    /// </summary>
    public sealed class TablaPendientes
    {
        private readonly double[] pks;
        private readonly double[] valores;
        public string Segmento { get; }
        public int Count => pks.Length;

        public TablaPendientes(string segmento, IEnumerable<KeyValuePair<double, double>> puntos)
        {
            Segmento = segmento;
            var l = puntos.OrderBy(p => p.Key).ToList();
            pks = l.Select(p => p.Key).ToArray();
            valores = l.Select(p => p.Value).ToArray();
        }

        /// <summary>Pendiente en % en el pk; null si la tabla está vacía.</summary>
        public double? En(double pk)
        {
            int n = pks.Length;
            if (n == 0) return null;
            if (pk <= pks[0]) return valores[0];
            if (pk >= pks[n - 1]) return valores[n - 1];
            int i = Array.BinarySearch(pks, pk);
            if (i >= 0) return valores[i];
            int sig = ~i, ant = sig - 1;   // pks[ant] < pk < pks[sig]
            double tramo = pks[sig] - pks[ant];
            if (tramo <= PolilineaEje.ToleranciaProgresiva) return valores[ant];
            return valores[ant] + (valores[sig] - valores[ant]) * (pk - pks[ant]) / tramo;
        }
    }

    /// <summary>
    /// Lógica sin Civil 3D de la herramienta polilinea (1.26.0, brecha B-5.1): lectura y validación de los argumentos,
    /// vértices de la acción 'vertices' (2D → Polyline, 3D → Polyline3d), progresivas de 'desde_eje' (cada 'paso', los
    /// dos extremos, las extra y, con peralte, las progresivas críticas del eje dentro del rango, sin repetir y en orden),
    /// pendiente del peralte interpolada linealmente entre progresivas críticas, cota de cada vértice, longitud prevista
    /// y comprobación de la relectura. El plugin (ArbaMcp/Herramientas.Polilinea.cs) lee el eje, el perfil, la
    /// superficie y el peralte y crea la entidad con Escritura.CrearObjeto.
    /// </summary>
    public static class PolilineaEje
    {
        public const string AccionVertices = "vertices";
        public const string AccionDesdeEje = "desde_eje";
        public const string Tipo2d = "2d";
        public const string Tipo3d = "3d";
        public const string CotaSuperficie = "superficie";
        public const string CotaRasante = "rasante";
        public const string CotaConstante = "constante";
        /// <summary>Capa por defecto de las polilíneas que crea la herramienta (se crea si no existe).</summary>
        public const string CapaPorDefecto = "MCP_POLILINEAS";
        public const double PasoPorDefecto = 1.0;
        public const double PasoMinimo = 0.1;
        /// <summary>Vértices como máximo en una polilínea (10 km cada 0,1 m).</summary>
        public const int MaximoVertices = 100000;
        /// <summary>Dos progresivas a menos de esto (m) son la misma; también el margen de desde/hasta sobre el eje.</summary>
        public const double ToleranciaProgresiva = 0.001;
        /// <summary>Tolerancia (m) de la relectura: primer y último punto y longitud.</summary>
        public const double ToleranciaRelectura = 0.001;
        /// <summary>Dos vértices seguidos a menos de esto (m) son el mismo punto.</summary>
        public const double DistanciaMinima = 1e-6;
        /// <summary>Tolerancia (%) entre dos pendientes de la misma progresiva crítica leídas de dos colecciones.</summary>
        public const double ToleranciaPendiente = 0.001;
        /// <summary>Progresivas sin cota que se citan en el error o el aviso.</summary>
        public const int PkCitados = 10;
        /// <summary>Vértices de la muestra de la respuesta.</summary>
        public const int VerticesMuestra = 10;
        /// <summary>Puntos donde se compara el peralte interpolado con el que da Civil 3D (Alignment.GetCrossSlopeAtStation).</summary>
        public const int PuntosComparacionPeralte = 10;
        private const double PorCiento = 100.0;
        private const string CaracteresProhibidosCapa = "<>/\\\":;?*|,=`";
        private const int LargoMaximoCapa = 255;
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // ------------------------------------------------------------------ argumentos
        public static string Accion(string accion)
        {
            string a = (accion ?? "").Trim().ToLowerInvariant().Replace('-', '_').Replace(' ', '_');
            if (a == AccionVertices || a == AccionDesdeEje) return a;
            throw new ArgumentException("accion '" + accion + "' no existe en polilinea. Acciones: " + AccionVertices + " (lista de puntos) y " + AccionDesdeEje + " (a lo largo de un eje con desplazamiento y cota).");
        }

        /// <summary>"2d", "3d" o null si no se pidió.</summary>
        public static string Tipo(string tipo)
        {
            if (string.IsNullOrWhiteSpace(tipo)) return null;
            string t = tipo.Trim().ToLowerInvariant();
            if (t == Tipo2d || t == Tipo3d) return t;
            throw new ArgumentException("tipo '" + tipo + "' no existe: usa '2d' (LWPOLYLINE, una sola elevación) o '3d' (POLYLINE 3D, una z por vértice).");
        }

        public static string ModoCota(string cota)
        {
            string c = (cota ?? "").Trim().ToLowerInvariant();
            if (c == CotaSuperficie || c == CotaRasante || c == CotaConstante) return c;
            if (c.Length == 0) throw new ArgumentException("desde_eje necesita 'cota': superficie (con 'superficie'), rasante (con 'perfil'; opcional 'peralte' o 'pendiente_transversal') o constante (con 'valor_cota').");
            throw new ArgumentException("cota '" + cota + "' no existe: usa superficie, rasante o constante.");
        }

        /// <summary>Nombre de la capa (por defecto MCP_POLILINEAS), con los caracteres que AutoCAD no admite en un nombre rechazados.</summary>
        public static string Capa(string capa)
        {
            if (capa == null || capa.Trim().Length == 0) return CapaPorDefecto;
            string c = capa.Trim();
            if (c.Length > LargoMaximoCapa) throw new ArgumentException("El nombre de la capa tiene " + c.Length + " caracteres; AutoCAD admite " + LargoMaximoCapa + " como máximo.");
            int malo = c.IndexOfAny(CaracteresProhibidosCapa.ToCharArray());
            if (malo >= 0) throw new ArgumentException("El nombre de la capa '" + c + "' lleva '" + c[malo] + "', que AutoCAD no admite (" + CaracteresProhibidosCapa + ").");
            return c;
        }

        private static double? NumOpt(JsonElement a, string n) => Argumentos.Tiene(a, n) ? Argumentos.Num(a, n, 0) : (double?)null;

        private static void Finito(double? v, string n)
        {
            if (v.HasValue && (double.IsNaN(v.Value) || double.IsInfinity(v.Value))) throw new ArgumentException("'" + n + "' no es un número válido.");
        }

        /// <summary>Argumentos de la acción 'vertices'.</summary>
        public static OpcionesVertices LeerOpcionesVertices(JsonElement a)
        {
            if (!Argumentos.Tiene(a, "vertices")) throw new ArgumentException("vertices necesita 'vertices': [[x, y], ...] o [[x, y, z], ...].");
            var o = new OpcionesVertices
            {
                Cerrada = Argumentos.Bool(a, "cerrada", false),
                Tipo = Tipo(Argumentos.Str(a, "tipo")),
                Elevacion = NumOpt(a, "elevacion"),
                Capa = Capa(Argumentos.Str(a, "capa"))
            };
            Finito(o.Elevacion, "elevacion");
            LeerVertices(Argumentos.Json(a, "vertices"), o);
            foreach (var n in new[] { "eje", "desplazamiento", "cota", "paso" })
                if (Argumentos.Tiene(a, n)) throw new ArgumentException("'" + n + "' es de la acción desde_eje; con vertices no se usa.");
            return o;
        }

        /// <summary>
        /// 'vertices': [[x, y], ...] o [[x, y, z], ...] (también {"x":..,"y":..,"z":..}); todos con z o ninguno, finitos y
        /// sin dos seguidos iguales.
        /// </summary>
        public static void LeerVertices(JsonElement v, OpcionesVertices o)
        {
            if (v.ValueKind != JsonValueKind.Array) throw new ArgumentException("'vertices' debe ser una lista [[x, y], ...] o [[x, y, z], ...].");
            bool? conZ = null;
            int i = 0;
            foreach (var e in v.EnumerateArray())
            {
                i++;
                double x, y, z = 0;
                bool tieneZ;
                if (e.ValueKind == JsonValueKind.Array && (e.GetArrayLength() == 2 || e.GetArrayLength() == 3) && e.EnumerateArray().All(c => c.ValueKind == JsonValueKind.Number))
                {
                    x = e[0].GetDouble(); y = e[1].GetDouble();
                    tieneZ = e.GetArrayLength() == 3;
                    if (tieneZ) z = e[2].GetDouble();
                }
                else if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty("x", out var jx) && e.TryGetProperty("y", out var jy)
                         && jx.ValueKind == JsonValueKind.Number && jy.ValueKind == JsonValueKind.Number)
                {
                    x = jx.GetDouble(); y = jy.GetDouble();
                    tieneZ = e.TryGetProperty("z", out var jz) && jz.ValueKind != JsonValueKind.Null;
                    if (tieneZ)
                    {
                        if (jz.ValueKind != JsonValueKind.Number) throw new ArgumentException("La z del vértice " + i + " no es un número: " + e.GetRawText());
                        z = jz.GetDouble();
                    }
                }
                else throw new ArgumentException("El vértice " + i + " de 'vertices' no es [x, y], [x, y, z] ni {\"x\": .., \"y\": .., \"z\": ..}: " + e.GetRawText());
                if (!EsFinito(x) || !EsFinito(y) || !EsFinito(z)) throw new ArgumentException("El vértice " + i + " no es un número válido.");
                if (conZ.HasValue && conZ.Value != tieneZ)
                    throw new ArgumentException("Los vértices mezclan [x, y] y [x, y, z] (el " + i + " es distinto de los anteriores): pon z en todos o en ninguno.");
                conZ = tieneZ;
                o.Puntos.Add(new Punto3(x, y, z));
            }
            o.ConZ = conZ ?? false;
            if (o.Puntos.Count < 2) throw new ArgumentException("'vertices' necesita al menos 2 puntos.");
        }

        /// <summary>
        /// La polilínea de la acción 'vertices'. Tipo: el pedido o, si falta, 3d con z y 2d sin z. En 2d la elevación es
        /// 'elevacion', o la z común de los vértices, o 0 (z distintas sin 'elevacion': error). En 3d sin z, todos a
        /// 'elevacion' (o 0), con aviso. Cerrada con el último vértice igual al primero: se quita el último (aviso).
        /// </summary>
        public static PolilineaPrevista PlanificarVertices(OpcionesVertices o, List<string> avisos)
        {
            string tipo = o.Tipo ?? (o.ConZ ? Tipo3d : Tipo2d);
            var p = new PolilineaPrevista { Tipo = tipo, Cerrada = o.Cerrada };
            var pts = o.Puntos.ToList();
            bool tresD = tipo == Tipo3d;
            if (tresD)
            {
                if (!o.ConZ)
                {
                    double z = o.Elevacion ?? 0;
                    pts = pts.Select(q => new Punto3(q.X, q.Y, z)).ToList();
                    avisos.Add("Los vértices no traen z: la polilínea 3D va entera a la cota " + Texto(z) + (o.Elevacion.HasValue ? " ('elevacion')." : " (falta 'elevacion')."));
                }
                else if (o.Elevacion.HasValue) avisos.Add("'elevacion' no se usa en una polilínea 3D con z en los vértices.");
            }
            else
            {
                double elev;
                if (o.Elevacion.HasValue)
                {
                    elev = o.Elevacion.Value;
                    if (o.ConZ && pts.Any(q => Math.Abs(q.Z - elev) > DistanciaMinima))
                        avisos.Add("Polilínea 2D: se ignoran las z de los vértices; toda la polilínea va a la elevación " + Texto(elev) + ".");
                }
                else if (o.ConZ)
                {
                    elev = pts[0].Z;
                    if (pts.Any(q => Math.Abs(q.Z - elev) > DistanciaMinima))
                        throw new ArgumentException("Los vértices tienen z distintas y una polilínea 2D tiene una sola elevación: usa tipo '3d' o pasa 'elevacion'.");
                }
                else elev = 0;
                p.Elevacion = elev;
                pts = pts.Select(q => new Punto3(q.X, q.Y, elev)).ToList();
            }
            if (o.Cerrada && pts.Count >= 2 && Distancia(pts[0], pts[pts.Count - 1], tresD) <= ToleranciaRelectura)
            {
                pts.RemoveAt(pts.Count - 1);
                avisos.Add("El último vértice repite el primero: con cerrada=true se quita (AutoCAD cierra la polilínea solo).");
            }
            for (int i = 1; i < pts.Count; i++)
                if (Distancia(pts[i - 1], pts[i], tresD) < DistanciaMinima)
                    throw new ArgumentException("Los vértices " + i + " y " + (i + 1) + " son el mismo punto" + (tresD ? "" : " en planta") + ".");
            int minimo = o.Cerrada ? 3 : 2;
            if (pts.Count < minimo) throw new ArgumentException("Una polilínea " + (o.Cerrada ? "cerrada" : "abierta") + " necesita al menos " + minimo + " vértices distintos (hay " + pts.Count + ").");
            if (pts.Count > MaximoVertices) throw new ArgumentException("'vertices' trae " + pts.Count + " puntos; el máximo es " + MaximoVertices + ".");
            p.Puntos = pts;
            return p;
        }

        /// <summary>Argumentos de la acción 'desde_eje', con las combinaciones que no tienen sentido rechazadas antes de leer el dibujo.</summary>
        public static OpcionesDesdeEje LeerOpcionesDesdeEje(JsonElement a)
        {
            var o = new OpcionesDesdeEje
            {
                Eje = Argumentos.Requerido(a, "eje").Trim(),
                Desplazamiento = Argumentos.Num(a, "desplazamiento", 0),
                Desde = NumOpt(a, "desde"),
                Hasta = NumOpt(a, "hasta"),
                Paso = Argumentos.Num(a, "paso", PasoPorDefecto),
                ProgresivasExtra = LeerNumeros(a, "progresivas_extra"),
                Cota = ModoCota(Argumentos.Str(a, "cota")),
                Superficie = Argumentos.Str(a, "superficie"),
                Perfil = Argumentos.Str(a, "perfil"),
                Peralte = Argumentos.Bool(a, "peralte", false),
                Segmento = Argumentos.Str(a, "segmento"),
                PendienteTransversal = NumOpt(a, "pendiente_transversal"),
                ValorCota = NumOpt(a, "valor_cota"),
                OmitirSinCota = Argumentos.Bool(a, "omitir_sin_cota", false),
                Capa = Capa(Argumentos.Str(a, "capa"))
            };
            Finito(o.Desplazamiento, "desplazamiento"); Finito(o.Desde, "desde"); Finito(o.Hasta, "hasta"); Finito(o.Paso, "paso");
            Finito(o.PendienteTransversal, "pendiente_transversal"); Finito(o.ValorCota, "valor_cota");
            if (string.IsNullOrWhiteSpace(o.Segmento)) o.Segmento = null; else o.Segmento = o.Segmento.Trim();
            if (o.Paso < PasoMinimo) throw new ArgumentException("'paso' es " + Texto(o.Paso) + " m; el mínimo es " + Texto(PasoMinimo) + " m.");
            if (Argumentos.Tiene(a, "vertices")) throw new ArgumentException("'vertices' es de la acción vertices; desde_eje calcula los vértices a lo largo del eje.");
            if (Argumentos.Tiene(a, "elevacion")) throw new ArgumentException("'elevacion' es de la acción vertices; en desde_eje la cota sale de 'cota'.");
            if (Argumentos.Bool(a, "cerrada", false)) throw new ArgumentException("desde_eje crea una polilínea abierta a lo largo del eje: 'cerrada' no se usa (para un contorno cerrado usa la acción vertices).");
            if (Tipo(Argumentos.Str(a, "tipo")) == Tipo2d) throw new ArgumentException("desde_eje crea una polilínea 3D (una cota por vértice); tipo '2d' no se usa aquí.");
            if (o.Desde.HasValue && o.Hasta.HasValue && o.Hasta.Value - o.Desde.Value <= ToleranciaProgresiva)
                throw new ArgumentException("'hasta' (" + Texto(o.Hasta.Value) + ") debe ser mayor que 'desde' (" + Texto(o.Desde.Value) + ").");
            switch (o.Cota)
            {
                case CotaSuperficie:
                    if (string.IsNullOrWhiteSpace(o.Superficie)) throw new ArgumentException("cota = superficie necesita 'superficie' (nombre; usa listar_superficies).");
                    break;
                case CotaRasante:
                    if (string.IsNullOrWhiteSpace(o.Perfil)) throw new ArgumentException("cota = rasante necesita 'perfil' (nombre de un perfil del eje; usa listar_perfiles).");
                    if (o.Peralte && o.PendienteTransversal.HasValue) throw new ArgumentException("Usa 'peralte' o 'pendiente_transversal', no los dos.");
                    break;
                case CotaConstante:
                    if (!o.ValorCota.HasValue) throw new ArgumentException("cota = constante necesita 'valor_cota' (m).");
                    break;
            }
            if (o.Cota != CotaRasante && (o.Peralte || o.PendienteTransversal.HasValue))
                throw new ArgumentException("'peralte' y 'pendiente_transversal' solo valen con cota = rasante.");
            if (o.Segmento != null && !o.Peralte) throw new ArgumentException("'segmento' solo vale con peralte = true.");
            if (o.Cota != CotaSuperficie && !string.IsNullOrWhiteSpace(o.Superficie)) throw new ArgumentException("'superficie' solo vale con cota = superficie.");
            if (o.Cota != CotaRasante && !string.IsNullOrWhiteSpace(o.Perfil)) throw new ArgumentException("'perfil' solo vale con cota = rasante.");
            if (o.Cota != CotaConstante && o.ValorCota.HasValue) throw new ArgumentException("'valor_cota' solo vale con cota = constante.");
            return o;
        }

        /// <summary>Lista de números: arreglo JSON, texto con un arreglo JSON, un número suelto o "100; 250.5".</summary>
        public static List<double> LeerNumeros(JsonElement a, string n)
        {
            var l = new List<double>();
            if (!Argumentos.Tiene(a, n)) return l;
            var v = a.GetProperty(n);
            if (v.ValueKind == JsonValueKind.String)
            {
                string texto = v.GetString() ?? "";
                if (texto.Trim().Length == 0) return l;
                try { using (var d = JsonDocument.Parse(texto)) v = d.RootElement.Clone(); }
                catch (JsonException)
                {
                    foreach (var parte in texto.Split(';').Select(s => s.Trim()).Where(s => s.Length > 0))
                    {
                        if (!double.TryParse(parte.Replace(',', '.'), NumberStyles.Float, Inv, out double d) || !EsFinito(d))
                            throw new ArgumentException("'" + n + "' debe ser una lista de números, por ejemplo [105.2, 230]: '" + parte + "' no es un número.");
                        l.Add(d);
                    }
                    return l;
                }
            }
            if (v.ValueKind == JsonValueKind.Number) { l.Add(v.GetDouble()); return l; }
            if (v.ValueKind != JsonValueKind.Array) throw new ArgumentException("'" + n + "' debe ser una lista de números, por ejemplo [105.2, 230].");
            foreach (var e in v.EnumerateArray())
            {
                double d;
                if (e.ValueKind == JsonValueKind.Number) d = e.GetDouble();
                else if (e.ValueKind == JsonValueKind.String && double.TryParse((e.GetString() ?? "").Replace(',', '.'), NumberStyles.Float, Inv, out double ds)) d = ds;
                else throw new ArgumentException("'" + n + "' debe ser una lista de números: " + e.GetRawText() + " no lo es.");
                if (!EsFinito(d)) throw new ArgumentException("'" + n + "' tiene un número no válido.");
                l.Add(d);
            }
            return l;
        }

        // ------------------------------------------------------------------ progresivas
        /// <summary>
        /// Rango de la polilínea sobre el eje: desde/hasta pedidos (por defecto el eje entero), ajustados al eje si se
        /// salen menos de 1 mm; si se salen más, error con el rango del eje.
        /// </summary>
        public static (double desde, double hasta) Rango(double? desde, double? hasta, double inicioEje, double finEje, string eje)
        {
            double d = desde ?? inicioEje, h = hasta ?? finEje;
            string rango = " El eje '" + eje + "' va de " + TablaPi.Progresiva(inicioEje) + " a " + TablaPi.Progresiva(finEje) + " (" + Texto(inicioEje) + " a " + Texto(finEje) + ").";
            if (d < inicioEje - ToleranciaProgresiva || d > finEje + ToleranciaProgresiva) throw new ArgumentException("'desde' (" + Texto(d) + ") está fuera del eje." + rango);
            if (h < inicioEje - ToleranciaProgresiva || h > finEje + ToleranciaProgresiva) throw new ArgumentException("'hasta' (" + Texto(h) + ") está fuera del eje." + rango);
            d = Math.Min(Math.Max(d, inicioEje), finEje);
            h = Math.Min(Math.Max(h, inicioEje), finEje);
            if (h - d <= ToleranciaProgresiva) throw new ArgumentException("'hasta' (" + Texto(h) + ") debe ser mayor que 'desde' (" + Texto(d) + ")." + rango);
            return (d, h);
        }

        /// <summary>
        /// Progresivas de los vértices, en orden y sin repetir (dos a menos de 1 mm son la misma): desde + k·paso, los dos
        /// extremos, las 'extra' dentro del rango (las de fuera se avisan) y las 'criticas' dentro del rango. Si dos
        /// coinciden, se queda la del extremo, la extra o la crítica antes que la de la malla.
        /// </summary>
        public static List<double> Progresivas(double desde, double hasta, double paso, IEnumerable<double> extra, IEnumerable<double> criticas, List<string> avisos)
        {
            if (paso < PasoMinimo) throw new ArgumentException("'paso' es " + Texto(paso) + " m; el mínimo es " + Texto(PasoMinimo) + " m.");
            if (hasta - desde <= ToleranciaProgresiva) throw new ArgumentException("'hasta' debe ser mayor que 'desde'.");
            // vértices de la malla (con 'desde'); 'hasta' y las especiales se cuentan al final, ya sin repetir
            double estimado = Math.Floor((hasta - desde) / paso + 1e-9) + 1;   // 1e-9: margen de redondeo de la división
            if (estimado > MaximoVertices)
                throw new ArgumentException("Con paso " + Texto(paso) + " m saldrían unos " + Math.Ceiling(estimado).ToString(Inv) + " vértices; el máximo es " + MaximoVertices
                    + ". Usa un paso mayor (al menos " + Texto(Math.Ceiling((hasta - desde) / (MaximoVertices - 2) * 1000) / 1000) + " m) o acorta desde/hasta.");
            const int Malla = 0, Especial = 1, Extremo = 2;
            var todas = new List<(double pk, int prioridad)> { (desde, Extremo), (hasta, Extremo) };
            for (long k = 1; ; k++)
            {
                double s = desde + k * paso;
                if (s >= hasta - ToleranciaProgresiva) break;
                todas.Add((s, Malla));
            }
            var fuera = new List<double>();
            foreach (var e in extra ?? Enumerable.Empty<double>())
            {
                if (e < desde - ToleranciaProgresiva || e > hasta + ToleranciaProgresiva) { fuera.Add(e); continue; }
                todas.Add((Math.Min(Math.Max(e, desde), hasta), Especial));
            }
            if (fuera.Count > 0)
                avisos.Add("progresivas_extra fuera del rango " + Texto(desde) + "–" + Texto(hasta) + ", no se usan: " + string.Join(", ", fuera.Select(Texto)) + ".");
            foreach (var c in criticas ?? Enumerable.Empty<double>())
                if (c > desde + ToleranciaProgresiva && c < hasta - ToleranciaProgresiva) todas.Add((c, Especial));

            var orden = todas.OrderBy(t => t.pk).ToList();
            var r = new List<double>();
            int i = 0;
            while (i < orden.Count)
            {
                // grupo de progresivas a menos de 1 mm de la primera del grupo: se queda la de más prioridad (la primera si empatan)
                var mejor = orden[i];
                int j = i + 1;
                while (j < orden.Count && orden[j].pk - orden[i].pk <= ToleranciaProgresiva)
                {
                    if (orden[j].prioridad > mejor.prioridad) mejor = orden[j];
                    j++;
                }
                r.Add(mejor.pk);
                i = j;
            }
            if (r.Count > MaximoVertices) throw new ArgumentException("Saldrían " + r.Count + " vértices; el máximo es " + MaximoVertices + ". Usa un paso mayor o acorta desde/hasta.");
            return r;
        }

        // ------------------------------------------------------------------ peralte
        /// <summary>
        /// Progresivas críticas del peralte del eje (las de cada curva de peralte y las de la colección del eje, incluidas
        /// las de contorno BeginAlignment/EndAlignment), en orden y juntando las que caen en la misma progresiva: de cada
        /// segmento vale la primera lectura (las curvas antes que la colección del eje); si otra lectura da otra pendiente,
        /// se avisa.
        /// </summary>
        public static List<EstacionLeida> EstacionesDelPeralte(PeralteLeido p, List<string> avisos)
        {
            var todas = new List<EstacionLeida>();
            if (p != null)
            {
                foreach (var c in p.Curvas) todas.AddRange(c.Estaciones);
                todas.AddRange(p.EstacionesDelEje);
            }
            var orden = todas.Select((e, k) => (e, k)).OrderBy(t => t.e.Progresiva).ThenBy(t => t.k).Select(t => t.e).ToList();
            var r = new List<EstacionLeida>();
            foreach (var e in orden)
            {
                var previa = r.Count > 0 && e.Progresiva - r[r.Count - 1].Progresiva <= ToleranciaProgresiva ? r[r.Count - 1] : null;
                if (previa == null)
                {
                    var nueva = new EstacionLeida { Progresiva = e.Progresiva, Tipo = e.Tipo, Region = e.Region, Curva = e.Curva, Descripcion = e.Descripcion };
                    foreach (var kv in e.Pendientes) nueva.Pendientes[kv.Key] = kv.Value;
                    r.Add(nueva);
                    continue;
                }
                foreach (var kv in e.Pendientes)
                {
                    if (!previa.Pendientes.TryGetValue(kv.Key, out double ya)) { previa.Pendientes[kv.Key] = kv.Value; continue; }
                    if (Math.Abs(ya - kv.Value) > ToleranciaPendiente)
                        avisos.Add("En " + TablaPi.Progresiva(previa.Progresiva) + " hay dos progresivas críticas con distinta pendiente en " + kv.Key + " (" + Texto(ya) + " % y " + Texto(kv.Value) + " %): se usa " + Texto(ya) + " %.");
                }
            }
            return r;
        }

        /// <summary>
        /// Segmento del peralte que se usa: el pedido (nombre exacto del enumerado, sin distinguir mayúsculas) o, si no se
        /// pidió, el del carril exterior del lado del desplazamiento (Left… con desplazamiento negativo, Right… con
        /// positivo; el que tenga "Out" y "Lane", y si no hay, el primer "Lane" de ese lado). Null con desplazamiento 0 y
        /// sin segmento pedido: el peralte no cambia la cota en el eje. 'nombres' son los del enumerado de Civil 3D
        /// (SuperelevationCrossSegmentType), leídos de la DLL; el núcleo no los inventa.
        /// </summary>
        public static string ElegirSegmento(string pedido, double desplazamiento, IEnumerable<string> nombres)
        {
            var lista = (nombres ?? Enumerable.Empty<string>()).Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
            if (!string.IsNullOrWhiteSpace(pedido))
            {
                string real = lista.FirstOrDefault(n => string.Equals(n, pedido.Trim(), StringComparison.OrdinalIgnoreCase));
                if (real != null) return real;
                throw new ArgumentException("'" + pedido + "' no es un segmento del peralte de Civil 3D. Segmentos: " + string.Join(", ", lista) + ". Usa listar_peralte (enumerados.segmento).");
            }
            if (Math.Abs(desplazamiento) < DistanciaMinima) return null;
            string lado = desplazamiento < 0 ? "Left" : "Right";
            var delLado = lista.Where(n => n.StartsWith(lado, StringComparison.OrdinalIgnoreCase)).ToList();
            string elegido = delLado.FirstOrDefault(n => n.IndexOf("Out", StringComparison.OrdinalIgnoreCase) >= 0 && n.IndexOf("Lane", StringComparison.OrdinalIgnoreCase) >= 0)
                             ?? delLado.FirstOrDefault(n => n.IndexOf("Lane", StringComparison.OrdinalIgnoreCase) >= 0);
            if (elegido != null) return elegido;
            throw new ArgumentException("No se pudo elegir el segmento del peralte del lado " + (desplazamiento < 0 ? "izquierdo" : "derecho") + " entre " + string.Join(", ", lista) + ": indica 'segmento' (usa listar_peralte, enumerados.segmento).");
        }

        /// <summary>Aviso si el segmento pedido es del otro lado del desplazamiento (Left… con desplazamiento positivo o Right… con negativo); null si no.</summary>
        public static string AvisoLado(string segmento, double desplazamiento)
        {
            if (segmento == null || Math.Abs(desplazamiento) < DistanciaMinima) return null;
            bool izquierdo = segmento.StartsWith("Left", StringComparison.OrdinalIgnoreCase), derecho = segmento.StartsWith("Right", StringComparison.OrdinalIgnoreCase);
            if ((izquierdo && desplazamiento > 0) || (derecho && desplazamiento < 0))
                return "El segmento " + segmento + " es del lado " + (izquierdo ? "izquierdo" : "derecho") + " y el desplazamiento (" + Texto(desplazamiento) + " m) es a la "
                    + (desplazamiento < 0 ? "izquierda" : "derecha") + ": comprueba que es el peralte que quieres.";
            return null;
        }

        /// <summary>Tabla de la pendiente de un segmento con las progresivas críticas que lo tienen.</summary>
        public static TablaPendientes Tabla(IEnumerable<EstacionLeida> estaciones, string segmento)
            => new TablaPendientes(segmento, (estaciones ?? Enumerable.Empty<EstacionLeida>())
                .Where(e => e.Pendientes.ContainsKey(segmento))
                .Select(e => new KeyValuePair<double, double>(e.Progresiva, e.Pendientes[segmento])));

        /// <summary>Cota de un vértice con rasante: rasante + pendiente (%) / 100 × |desplazamiento| (pendiente negativa: baja hacia fuera).</summary>
        public static double CotaConPendiente(double rasante, double? pendientePct, double desplazamiento)
            => rasante + (pendientePct ?? 0) / PorCiento * Math.Abs(desplazamiento);

        // ------------------------------------------------------------------ puntos sin cota
        /// <summary>Texto de las progresivas sin cota: las primeras PkCitados y cuántas más.</summary>
        public static string ListaPk(IList<double> pks)
        {
            string l = string.Join(", ", pks.Take(PkCitados).Select(p => TablaPi.Progresiva(p)));
            return pks.Count > PkCitados ? l + " y " + (pks.Count - PkCitados) + " más" : l;
        }

        /// <summary>Error (sin omitir_sin_cota) cuando algún vértice no tiene cota.</summary>
        public static string ErrorSinCota(IList<double> pks, string fuente)
            => pks.Count + " vértice(s) sin cota (" + fuente + "), en " + ListaPk(pks) + ". No se crea nada. Acorta desde/hasta o pasa omitir_sin_cota: true para crearla sin esos vértices.";

        public static string AvisoSinCota(IList<double> pks, string fuente)
            => "Se omitieron " + pks.Count + " vértice(s) sin cota (" + fuente + "), en " + ListaPk(pks) + ".";

        // ------------------------------------------------------------------ geometría y relectura
        public static double Longitud(IList<Punto3> pts, bool cerrada, bool tresD)
        {
            double l = 0;
            for (int i = 1; i < pts.Count; i++) l += Distancia(pts[i - 1], pts[i], tresD);
            if (cerrada && pts.Count > 2) l += Distancia(pts[pts.Count - 1], pts[0], tresD);
            return l;
        }

        public static double Distancia(Punto3 a, Punto3 b, bool tresD)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y, dz = tresD ? b.Z - a.Z : 0;
            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        /// <summary>
        /// Diferencias entre la polilínea prevista y la leída del dibujo (primer y último vértice y longitud, ±1 mm). Lista
        /// vacía si coinciden. El número de vértices, el tipo, la capa y si está cerrada los compara Verificacion (campos
        /// 'esperado').
        /// </summary>
        public static List<string> DiferenciasRelectura(PolilineaPrevista prevista, Punto3 primero, Punto3 ultimo, double longitud)
        {
            var d = new List<string>();
            if (prevista.Puntos.Count == 0) { d.Add("la polilínea prevista no tiene vértices"); return d; }
            var p0 = prevista.Puntos[0];
            var pn = prevista.Puntos[prevista.Puntos.Count - 1];
            if (Distancia(p0, primero, true) > ToleranciaRelectura) d.Add("primer vértice: se pidió " + Texto(p0) + " y tiene " + Texto(primero));
            if (Distancia(pn, ultimo, true) > ToleranciaRelectura) d.Add("último vértice: se pidió " + Texto(pn) + " y tiene " + Texto(ultimo));
            double l = prevista.Longitud;
            if (Math.Abs(l - longitud) > ToleranciaRelectura) d.Add("longitud: se pidió " + Texto(l) + " m y tiene " + Texto(longitud) + " m");
            return d;
        }

        /// <summary>Índices de una muestra de 'n' elementos repartida de forma uniforme, con el primero y el último, sin repetir.</summary>
        public static List<int> IndicesMuestra(int n, int maximo)
        {
            var r = new List<int>();
            if (n <= 0 || maximo <= 0) return r;
            if (n <= maximo) { for (int i = 0; i < n; i++) r.Add(i); return r; }
            if (maximo == 1) { r.Add(0); return r; }
            for (int k = 0; k < maximo; k++)
            {
                int i = (int)Math.Round((double)k * (n - 1) / (maximo - 1), MidpointRounding.AwayFromZero);
                if (r.Count == 0 || r[r.Count - 1] != i) r.Add(i);
            }
            return r;
        }

        /// <summary>Vértices de muestra para la respuesta: x, y, z y, en desde_eje, la progresiva.</summary>
        public static List<Dictionary<string, object>> Muestra(PolilineaPrevista p)
        {
            var l = new List<Dictionary<string, object>>();
            foreach (int i in IndicesMuestra(p.Puntos.Count, VerticesMuestra))
            {
                var d = new Dictionary<string, object>();
                d["indice"] = i;
                if (i < p.Progresivas.Count) { d["pk"] = Argumentos.Redondear(p.Progresivas[i]); d["progresiva"] = TablaPi.Progresiva(p.Progresivas[i]); }
                d["x"] = Argumentos.Redondear(p.Puntos[i].X);
                d["y"] = Argumentos.Redondear(p.Puntos[i].Y);
                d["z"] = Argumentos.Redondear(p.Puntos[i].Z);
                l.Add(d);
            }
            return l;
        }

        /// <summary>[x, y, z] redondeado para 'antes'/'despues'.</summary>
        public static List<double?> Lista(Punto3 p) => new List<double?> { Argumentos.Redondear(p.X), Argumentos.Redondear(p.Y), Argumentos.Redondear(p.Z) };

        /// <summary>
        /// Resumen de la comparación del peralte interpolado con el que lee Civil 3D (Alignment.GetCrossSlopeAtStation):
        /// filas (pk, interpolada, civil3d, diferencia o error), la diferencia máxima y un aviso si pasa de la tolerancia
        /// de aplicar_peralte (Peralte.ToleranciaEntreProgresivas). No cambia la polilínea: es un diagnóstico.
        /// </summary>
        public static Dictionary<string, object> ResumenComparacion(IList<(double pk, double interpolada, double? civil3d, string error)> filas, string segmento, List<string> avisos)
        {
            double? maxima = null;
            var l = new List<Dictionary<string, object>>();
            foreach (var f in filas)
            {
                var d = new Dictionary<string, object> { ["pk"] = Argumentos.Redondear(f.pk), ["interpolada"] = Argumentos.Redondear(f.interpolada) };
                if (f.civil3d.HasValue)
                {
                    double dif = Math.Abs(f.civil3d.Value - f.interpolada);
                    d["civil3d"] = Argumentos.Redondear(f.civil3d.Value);
                    d["diferencia"] = Argumentos.Redondear(dif);
                    maxima = Math.Max(maxima ?? 0, dif);
                }
                else d["error"] = f.error;
                l.Add(d);
            }
            if (maxima.HasValue && maxima.Value > Peralte.ToleranciaEntreProgresivas)
                avisos.Add("El peralte interpolado entre progresivas críticas difiere hasta " + Texto(maxima.Value) + " puntos de % del que da Civil 3D (Alignment.GetCrossSlopeAtStation, con suavizado) en " + segmento
                    + ": revisa datos.comprobacion_peralte; la polilínea usa la interpolación lineal.");
            if (filas.Count > 0 && filas.All(f => !f.civil3d.HasValue))
                avisos.Add("No se pudo leer el peralte de Civil 3D para compararlo (Alignment.GetCrossSlopeAtStation): " + filas[0].error);
            return new Dictionary<string, object>
            {
                ["segmento"] = segmento,
                ["tolerancia"] = Peralte.ToleranciaEntreProgresivas,
                ["diferencia_maxima"] = maxima.HasValue ? Argumentos.Redondear(maxima.Value) : null,
                ["puntos"] = l
            };
        }

        private static bool EsFinito(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
        private static string Texto(double v) => Math.Round(v, 4).ToString("0.####", Inv);
        private static string Texto(Punto3 p) => "(" + Texto(p.X) + ", " + Texto(p.Y) + ", " + Texto(p.Z) + ")";
    }
}
