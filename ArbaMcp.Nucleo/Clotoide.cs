using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ArbaMcp.Nucleo
{
    /// <summary>
    /// Una clotoide (espiral de transición) que une una recta (radio infinito) con un círculo de radio R, medida desde el
    /// extremo de la recta (TS en la de entrada, ST en la de salida). Xs e Ys son las coordenadas del extremo del círculo
    /// (SC o CS) con el eje x por la tangente y el eje y hacia el centro de la curva.
    /// </summary>
    public sealed class Espiral
    {
        public double Longitud, Radio;
        /// <summary>Parámetro A = √(R·L).</summary>
        public double ParametroA;
        /// <summary>Ángulo de la espiral θs = L/(2R), en radianes.</summary>
        public double Theta;
        public double Xs, Ys;
        /// <summary>Retranqueo del círculo respecto de la recta: p = Ys − R·(1 − cos θs).</summary>
        public double P;
        /// <summary>Abscisa del PC desplazado: k = Xs − R·sen θs.</summary>
        public double K;
        /// <summary>Tangente larga de la espiral (de su extremo recto a su PI): Xs − Ys / tan θs.</summary>
        public double TangenteLarga;
        public bool EsNula => Longitud <= 0;

        public Dictionary<string, object> ComoDiccionario() => new Dictionary<string, object>
        {
            ["longitud"] = Argumentos.Redondear(Longitud),
            ["parametro_a"] = Argumentos.Redondear(ParametroA),
            ["theta_grados"] = Argumentos.Redondear(Alineamiento.Grados(Theta)),
            ["xs"] = Argumentos.Redondear(Xs),
            ["ys"] = Argumentos.Redondear(Ys),
            ["p"] = Argumentos.Redondear(P),
            ["k"] = Argumentos.Redondear(K)
        };
    }

    /// <summary>
    /// Una curva espiral–círculo–espiral en un PI (las dos clotoides pueden ser distintas; una longitud 0 = sin esa
    /// espiral). Con las dos a 0 es la curva circular de siempre: T = R·tan(Δ/2), L = R·Δ.
    /// </summary>
    public sealed class CurvaConEspirales
    {
        /// <summary>Deflexión Δ en el PI, en radianes.</summary>
        public double Deflexion;
        public double Radio;
        public Espiral Entrada, Salida;
        /// <summary>T1 (TS → PI) y T2 (PI → ST).</summary>
        public double TangenteEntrada, TangenteSalida;
        /// <summary>Δc = Δ − θs1 − θs2, en radianes (> 0).</summary>
        public double DeflexionCircular;
        /// <summary>Longitud del arco circular R·Δc.</summary>
        public double LongitudCircular;
        /// <summary>L1 + R·Δc + L2.</summary>
        public double LongitudTotal;
        public bool ConEspirales => !Entrada.EsNula || !Salida.EsNula;
    }

    /// <summary>
    /// 1.26.0 (B-3.1): geometría de la clotoide y de la curva espiral–círculo–espiral, sin Civil 3D.
    /// - θs = L/(2R); A = √(R·L) (y L = A²/R).
    /// - Xs = L·Σ (−1)ⁿ θ²ⁿ / ((4n+1)·(2n)!), Ys = L·Σ (−1)ⁿ θ²ⁿ⁺¹ / ((4n+3)·(2n+1)!) (las integrales de Fresnel en serie).
    /// - p = Ys − R·(1 − cos θs), k = Xs − R·sen θs.
    /// - Tangentes (asimétricas): T1 = (R + p1)·tan(Δ/2) + k1 − (p1 − p2)/sen Δ; T2 = (R + p2)·tan(Δ/2) + k2 + (p1 − p2)/sen Δ.
    /// - Δc = Δ − θs1 − θs2 (> 0 o error); longitud total L1 + R·Δc + L2.
    /// Lo usan crear_alineamiento_desde_polilinea y editar_alineamiento (reemplazar) para ver si cada curva cabe antes de
    /// crearla con AlignmentEntityCollection.AddFreeSCS, y landxml para importar y exportar espirales.
    /// </summary>
    public static class Clotoide
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        /// <summary>Margen al comparar tangentes con tramos (metros), el mismo que el de las curvas circulares.</summary>
        public const double Tolerancia = Alineamiento.Tolerancia;

        public static double ParametroA(double radio, double longitud) => Math.Sqrt(radio * longitud);

        /// <summary>L = A²/R.</summary>
        public static double LongitudDesdeA(double parametroA, double radio)
        {
            if (!(radio > 0)) throw new ArgumentException("El radio debe ser mayor que 0 para pasar del parámetro A a la longitud de la espiral.");
            if (double.IsNaN(parametroA) || double.IsInfinity(parametroA) || parametroA < 0) throw new ArgumentException("El parámetro A de la espiral debe ser un número mayor o igual que 0.");
            return parametroA * parametroA / radio;
        }

        /// <summary>
        /// Coordenadas locales (x por la tangente en el origen, y hacia el lado de la curva) del punto de la clotoide a una
        /// distancia s del origen, con parámetro A: x = ∫ cos(t²/(2A²)) dt, y = ∫ sen(t²/(2A²)) dt, de 0 a s, en serie.
        /// </summary>
        public static void Coordenadas(double s, double parametroA, out double x, out double y)
        {
            x = 0; y = 0;
            if (s <= 0) return;
            if (!(parametroA > 0)) throw new ArgumentException("El parámetro A de la clotoide debe ser mayor que 0.");
            double tau = s * s / (2 * parametroA * parametroA);   // rumbo en s (rad)
            // términos: x_n = (−1)ⁿ τ²ⁿ/((4n+1)(2n)!), y_n = (−1)ⁿ τ²ⁿ⁺¹/((4n+3)(2n+1)!)
            double potencia = 1.0;   // τ^m / m!, con m = 2n (x) y 2n+1 (y)
            double sx = 0, sy = 0;
            for (int n = 0; n < 200; n++)
            {
                double signo = (n % 2 == 0) ? 1.0 : -1.0;
                double tx = signo * potencia / (4 * n + 1);            // m = 2n
                potencia *= tau / (2 * n + 1);                          // → τ^(2n+1)/(2n+1)!
                double ty = signo * potencia / (4 * n + 3);
                potencia *= tau / (2 * n + 2);                          // → τ^(2n+2)/(2n+2)!
                sx += tx; sy += ty;
                if (Math.Abs(tx) < 1e-17 * Math.Max(1.0, Math.Abs(sx)) && Math.Abs(ty) < 1e-17 * Math.Max(1.0, Math.Abs(sy)) && n > 2) break;
            }
            x = s * sx; y = s * sy;
        }

        /// <summary>La clotoide de longitud L que llega a un círculo de radio R (L = 0: espiral nula, todo a 0).</summary>
        public static Espiral Calcular(double radio, double longitud)
        {
            if (double.IsNaN(radio) || double.IsInfinity(radio) || radio <= 0) throw new ArgumentException("El radio de la curva debe ser mayor que 0.");
            if (double.IsNaN(longitud) || double.IsInfinity(longitud) || longitud < 0) throw new ArgumentException("La longitud de una espiral debe ser 0 (sin espiral) o mayor.");
            var e = new Espiral { Radio = radio, Longitud = longitud };
            if (longitud <= 0) return e;
            e.ParametroA = ParametroA(radio, longitud);
            e.Theta = longitud / (2 * radio);
            Coordenadas(longitud, e.ParametroA, out e.Xs, out e.Ys);
            e.P = e.Ys - radio * (1 - Math.Cos(e.Theta));
            e.K = e.Xs - radio * Math.Sin(e.Theta);
            e.TangenteLarga = e.Xs - e.Ys / Math.Tan(e.Theta);
            return e;
        }

        /// <summary>
        /// La curva espiral–círculo–espiral de un PI con deflexión Δ (radianes, entre 0 y π), radio R y espirales L1 y L2.
        /// Error si Δc = Δ − θs1 − θs2 no es mayor que 0 (las espirales ya giran todo: no queda arco circular).
        /// </summary>
        public static CurvaConEspirales Curva(double deflexionRad, double radio, double l1, double l2)
        {
            if (double.IsNaN(deflexionRad) || deflexionRad < Alineamiento.DeflexionMinima || Math.PI - deflexionRad < Alineamiento.DeflexionMinima)
                throw new ArgumentException("La deflexión del PI debe estar entre 0° y 180° (sin incluirlos) para poner una curva (recibida: " + Num(Alineamiento.Grados(deflexionRad)) + "°).");
            var c = new CurvaConEspirales { Deflexion = deflexionRad, Radio = radio, Entrada = Calcular(radio, l1), Salida = Calcular(radio, l2) };
            c.DeflexionCircular = deflexionRad - c.Entrada.Theta - c.Salida.Theta;
            if (!(c.DeflexionCircular > Alineamiento.DeflexionMinima))
                throw new ArgumentException("Las espirales de " + Num(l1) + " y " + Num(l2) + " m con radio " + Num(radio) + " giran θs1 + θs2 = " + Num(Alineamiento.Grados(c.Entrada.Theta + c.Salida.Theta))
                    + "° y la deflexión del PI es " + Num(Alineamiento.Grados(deflexionRad)) + "°: no queda arco circular (Δc = " + Num(Alineamiento.Grados(c.DeflexionCircular)) + "°). Acorta las espirales o aumenta el radio.");
            double tanMitad = Math.Tan(deflexionRad / 2), sen = Math.Sin(deflexionRad);
            double asimetria = (c.Entrada.P - c.Salida.P) / sen;
            c.TangenteEntrada = (radio + c.Entrada.P) * tanMitad + c.Entrada.K - asimetria;
            c.TangenteSalida = (radio + c.Salida.P) * tanMitad + c.Salida.K + asimetria;
            c.LongitudCircular = radio * c.DeflexionCircular;
            c.LongitudTotal = l1 + c.LongitudCircular + l2;
            return c;
        }

        /// <summary>
        /// Null si la curva cabe: T1 en lo que queda del tramo anterior (el tramo menos la tangente de salida de la curva
        /// del PI anterior) y T2 en el tramo siguiente (que la curva del PI siguiente tiene que respetar). Si no, el motivo.
        /// </summary>
        public static string MotivoNoCabe(CurvaConEspirales c, double libreAntes, double libreDespues)
        {
            var motivos = new List<string>();
            if (c.TangenteEntrada > libreAntes + Tolerancia) motivos.Add("tangente de entrada " + Num(c.TangenteEntrada) + " m y quedan " + Num(libreAntes) + " m antes del PI");
            if (c.TangenteSalida > libreDespues + Tolerancia) motivos.Add("tangente de salida " + Num(c.TangenteSalida) + " m y quedan " + Num(libreDespues) + " m después del PI");
            return motivos.Count == 0 ? null : string.Join("; ", motivos);
        }

        /// <summary>
        /// ¿Cabe entre los PI vecinos? 'tramoAntes' y 'tramoDespues' son las distancias al PI anterior y al siguiente (o al
        /// inicio o al fin del eje), y las tangentes de las curvas de al lado (la de salida de la anterior y la de entrada
        /// de la siguiente; 0 si no tienen curva) se descuentan de cada tramo.
        /// </summary>
        public static bool CabeEntre(CurvaConEspirales c, double tramoAntes, double tangenteSalidaAnterior, double tramoDespues, double tangenteEntradaSiguiente)
            => MotivoNoCabe(c, tramoAntes - tangenteSalidaAnterior, tramoDespues - tangenteEntradaSiguiente) == null;

        /// <summary>
        /// Radio máximo (redondeado hacia abajo al milímetro) con el que la curva con espirales cabe en lo libre, o null si
        /// no cabe con ninguno. 'longitudes' da (L1, L2) para cada radio (fijas con longitud_espiral; A²/R con parametro_a).
        /// Busca de mayor a menor en una escala geométrica y afina el borde por bisección.
        /// </summary>
        public static double? RadioMaximo(double deflexionRad, double libreAntes, double libreDespues, Func<double, (double l1, double l2)> longitudes)
        {
            if (!(libreAntes > 0) || !(libreDespues > 0)) return null;
            bool Cabe(double r)
            {
                try
                {
                    var (l1, l2) = longitudes(r);
                    return MotivoNoCabe(Curva(deflexionRad, r, l1, l2), libreAntes, libreDespues) == null;
                }
                catch (ArgumentException) { return false; }
            }
            double tan = Math.Tan(deflexionRad / 2);
            double alto = 4 * Math.Max(libreAntes, libreDespues) / Math.Max(tan, 1e-6) + 1, bajo = 1e-3;
            const int pasos = 400;
            double factor = Math.Pow(bajo / alto, 1.0 / pasos), r0 = alto;
            if (Cabe(alto)) return Math.Floor(alto * 1000) / 1000;   // no debería pasar: el tope supera cualquier tangente que quepa
            for (int i = 1; i <= pasos; i++)
            {
                double r1 = r0 * factor;
                if (Cabe(r1))
                {
                    double ok = r1, no = r0;
                    for (int j = 0; j < 80 && no - ok > 1e-7; j++)
                    {
                        double m = (ok + no) / 2;
                        if (Cabe(m)) ok = m; else no = m;
                    }
                    return Math.Floor(ok * 1000) / 1000;
                }
                r0 = r1;
            }
            return null;
        }

        // ------------------------------------------------------------------ rectas y PI
        /// <summary>
        /// Punto de corte de la recta que pasa por a0 y a1 con la que pasa por b0 y b1 (las dos prolongadas), o null si son
        /// paralelas.
        /// </summary>
        public static Punto2? Corte(Punto2 a0, Punto2 a1, Punto2 b0, Punto2 b1)
        {
            double ux = a1.X - a0.X, uy = a1.Y - a0.Y, vx = b1.X - b0.X, vy = b1.Y - b0.Y;
            double lu = Math.Sqrt(ux * ux + uy * uy), lv = Math.Sqrt(vx * vx + vy * vy);
            if (lu < 1e-12 || lv < 1e-12) return null;
            double cruz = ux * vy - uy * vx;
            if (Math.Abs(cruz) / (lu * lv) < 1e-12) return null;
            double t = ((b0.X - a0.X) * vy - (b0.Y - a0.Y) * vx) / cruz;
            return new Punto2(a0.X + t * ux, a0.Y + t * uy);
        }

        /// <summary>
        /// Los PI de un eje leído del dibujo (las entidades de listar_pis, en orden): el corte de cada tangente con la
        /// siguiente, haya o no una curva (circular o con espirales) entre ellas. Null en la posición de dos tangentes
        /// paralelas (alineadas: el PI no está definido por el corte) o sin puntos.
        /// </summary>
        public static List<Punto2?> PisEntreTangentes(IList<EntidadEje> entidades)
        {
            var tangentes = (entidades ?? new List<EntidadEje>()).Where(e => e != null && e.Tipo == EntidadEje.Tangente).ToList();
            var pis = new List<Punto2?>();
            for (int i = 0; i + 1 < tangentes.Count; i++)
            {
                var a = tangentes[i]; var b = tangentes[i + 1];
                if (!a.PuntoInicio.HasValue || !a.PuntoFin.HasValue || !b.PuntoInicio.HasValue || !b.PuntoFin.HasValue) { pis.Add(null); continue; }
                pis.Add(Corte(a.PuntoInicio.Value, a.PuntoFin.Value, b.PuntoInicio.Value, b.PuntoFin.Value));
            }
            return pis;
        }

        /// <summary>
        /// Relectura: null si los PI del eje creado (cortes de sus tangentes) están en los vértices del plan con la
        /// tolerancia dada; si no, el motivo. Los PI de deflexión 0 (tangentes alineadas) no se comparan.
        /// </summary>
        public static string MotivoPisNoCoinciden(PlanAlineamiento plan, IList<EntidadEje> entidades, double tolerancia)
        {
            var leidos = PisEntreTangentes(entidades);
            if (leidos.Count != plan.NumeroPi)
                return "el eje tiene " + (leidos.Count + 1) + " tangentes y se esperaban " + (plan.NumeroPi + 1) + " (una por tramo de la polilínea)";
            var malos = new List<string>();
            for (int i = 0; i < plan.NumeroPi; i++)
            {
                var pi = plan.Pis[i];
                if (pi.Giro == "ninguno" || !leidos[i].HasValue) continue;
                double d = leidos[i].Value.DistanciaA(new Punto2(pi.X, pi.Y));
                if (d > tolerancia) malos.Add("PI " + pi.Numero + " en (" + Num(leidos[i].Value.X) + ", " + Num(leidos[i].Value.Y) + "), a " + Num(d) + " m de (" + Num(pi.X) + ", " + Num(pi.Y) + ")");
            }
            return malos.Count == 0 ? null : "los PI del eje no están donde se pidieron (±" + Num(tolerancia) + "): " + string.Join("; ", malos);
        }

        /// <summary>
        /// Relectura: null si las curvas leídas (la tabla de listar_pis) son las del plan, en orden: el mismo número, el
        /// radio y la longitud de cada espiral (de entrada y de salida; 0 = sin espiral) con la tolerancia dada. Si no, el motivo.
        /// </summary>
        public static string MotivoCurvasNoCoinciden(PlanAlineamiento plan, ResultadoTablaPi tabla, double tolerancia)
        {
            var previstas = plan.Pis.Where(p => p.RadioAplicado.HasValue).ToList();
            var leidas = tabla.Pis.Where(p => p.TieneCurva).ToList();
            if (leidas.Count != previstas.Count)
                return "se leyeron " + leidas.Count + " curvas y se previeron " + previstas.Count;
            var malos = new List<string>();
            for (int i = 0; i < previstas.Count; i++)
            {
                var p = previstas[i]; var l = leidas[i];
                if (!l.Radio.HasValue || Math.Abs(l.Radio.Value - p.RadioAplicado.Value) > tolerancia)
                    malos.Add("PI " + p.Numero + ": radio " + (l.Radio.HasValue ? Num(l.Radio.Value) : "sin leer") + " y se pidió " + Num(p.RadioAplicado.Value));
                Comparar("de entrada", p.EspiralEntradaAplicada, l.EspiralEntrada);
                Comparar("de salida", p.EspiralSalidaAplicada, l.EspiralSalida);

                void Comparar(string cual, double pedida, EspiralPi leida)
                {
                    double medida = leida?.Longitud ?? 0;
                    if (Math.Abs(medida - pedida) > tolerancia)
                        malos.Add("PI " + p.Numero + ": espiral " + cual + " de " + Num(medida) + " m y se pidió " + Num(pedida) + " m");
                }
            }
            return malos.Count == 0 ? null : string.Join("; ", malos);
        }

        // ------------------------------------------------------------------ geometría en planta de un plan (para LandXML y pruebas)
        /// <summary>
        /// Los elementos en planta del eje que describe el plan (rectas, espirales y arcos con sus puntos), en el orden del
        /// eje, como los escribe LandXML: lo que crearía el plugin con el plan. Una recta de longitud 0 (dos curvas que se
        /// tocan) no se escribe.
        /// </summary>
        public static List<ElementoLandXml> ElementosDelPlan(PlanAlineamiento plan)
        {
            var l = new List<ElementoLandXml>();
            var v = plan.Vertices;
            Punto2 desde = v[0];
            for (int k = 1; k <= plan.NumeroPi; k++)
            {
                var pi = plan.Pis[k - 1];
                var vp = v[k];
                if (!pi.RadioAplicado.HasValue || pi.Curva == null) { Recta(l, desde, vp); desde = vp; continue; }
                var c = pi.Curva;
                var uIn = Unitario(v[k - 1], vp); var uOut = Unitario(vp, v[k + 1]);
                double s = pi.Giro == "izquierda" ? 1 : -1;
                var ts = Mas(vp, uIn, -c.TangenteEntrada);
                var st = Mas(vp, uOut, c.TangenteSalida);
                Recta(l, desde, ts);
                string rot = s > 0 ? "ccw" : "cw";
                Punto2 sc = ts, cs = st;
                if (!c.Entrada.EsNula)
                {
                    sc = Mas(Mas(ts, uIn, c.Entrada.Xs), Normal(uIn), s * c.Entrada.Ys);
                    l.Add(new ElementoLandXml { Tipo = "Spiral", Inicio = ts, Fin = sc, Longitud = c.Entrada.Longitud, RadioInicio = null, RadioFin = c.Radio, Giro = rot, TipoEspiral = "clothoid", Pi = Mas(ts, uIn, c.Entrada.TangenteLarga) });
                }
                if (!c.Salida.EsNula) cs = Mas(Mas(st, uOut, -c.Salida.Xs), Normal(uOut), s * c.Salida.Ys);
                // centro desde el SC: rumbo en el SC = rumbo de entrada + s·θs1
                var hSc = Girar(uIn, s * c.Entrada.Theta);
                var centro = Mas(sc, Normal(hSc), s * c.Radio);
                l.Add(new ElementoLandXml { Tipo = "Curve", Inicio = sc, Fin = cs, Centro = centro, Radio = c.Radio, Giro = rot, Longitud = c.LongitudCircular, Pi = Mas(sc, hSc, c.Radio * Math.Tan(c.DeflexionCircular / 2)) });
                if (!c.Salida.EsNula)
                    l.Add(new ElementoLandXml { Tipo = "Spiral", Inicio = cs, Fin = st, Longitud = c.Salida.Longitud, RadioInicio = c.Radio, RadioFin = null, Giro = rot, TipoEspiral = "clothoid", Pi = Mas(st, uOut, -c.Salida.TangenteLarga) });
                desde = st;
            }
            Recta(l, desde, v[v.Count - 1]);
            return l;
        }

        private static void Recta(List<ElementoLandXml> l, Punto2 a, Punto2 b)
        {
            double d = a.DistanciaA(b);
            if (d > 1e-9) l.Add(new ElementoLandXml { Tipo = "Line", Inicio = a, Fin = b, Longitud = d });
        }

        private static Punto2 Unitario(Punto2 a, Punto2 b)
        {
            double d = a.DistanciaA(b);
            return new Punto2((b.X - a.X) / d, (b.Y - a.Y) / d);
        }

        /// <summary>Normal a la izquierda de un vector unitario.</summary>
        private static Punto2 Normal(Punto2 u) => new Punto2(-u.Y, u.X);

        private static Punto2 Mas(Punto2 p, Punto2 u, double d) => new Punto2(p.X + u.X * d, p.Y + u.Y * d);

        private static Punto2 Girar(Punto2 u, double a) => new Punto2(u.X * Math.Cos(a) - u.Y * Math.Sin(a), u.X * Math.Sin(a) + u.Y * Math.Cos(a));

        internal static string Num(double v) => v.ToString("0.###", Inv);
    }
}
