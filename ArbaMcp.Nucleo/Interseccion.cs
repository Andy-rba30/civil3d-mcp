using System;
using System.Collections.Generic;
using System.Linq;

namespace ArbaMcp.Nucleo
{
    /// <summary>
    /// 1.29.0: geometría de una intersección a nivel de dos ejes, para la herramienta 'interseccion' (PLAN_1.29.md). Pura
    /// lógica en el plano, sin AutoCAD: el plugin le pasa el punto de cruce, la dirección de cada eje en el cruce (la de
    /// avance de sus progresivas), la progresiva del cruce en cada eje, qué ramas existen y la media calzada de cada vía, y
    /// recibe las esquinas: entre cada par de ramas vecinas, el ángulo de giro, el punto donde se cortan los bordes del
    /// pavimento y, para el radio (circular) o los tres centros pedidos, la tangente, los puntos de conexión con cada eje
    /// (progresiva aproximada y desplazamiento) y la longitud del acuerdo. Cerca del cruce los ejes se toman rectos: el
    /// plugin afina las progresivas con Alignment.StationOffset sobre el eje real.
    ///
    /// Convenciones: ángulos en grados; desplazamiento con signo de Civil 3D (negativo a la izquierda del eje, positivo a
    /// la derecha, como CreateOffsetAlignment, validado el 20/11/2026); el ángulo de giro es el de la DG-2018 (Tabla
    /// 502.02): el que gira un vehículo que llega por una rama y sale por la vecina (90° en un cruce en ángulo recto).
    /// </summary>
    public static class Interseccion
    {
        public struct V2
        {
            public double X, Y;
            public V2(double x, double y) { X = x; Y = y; }
            public static V2 operator +(V2 a, V2 b) => new V2(a.X + b.X, a.Y + b.Y);
            public static V2 operator -(V2 a, V2 b) => new V2(a.X - b.X, a.Y - b.Y);
            public static V2 operator *(double k, V2 a) => new V2(k * a.X, k * a.Y);
            public double Dot(V2 b) => X * b.X + Y * b.Y;
            public double Cross(V2 b) => X * b.Y - Y * b.X;
            public double Norma => Math.Sqrt(X * X + Y * Y);
            public V2 Unitario { get { double n = Norma; return n > 0 ? new V2(X / n, Y / n) : this; } }
            public V2 Izquierda => new V2(-Y, X);
            public V2 Derecha => new V2(Y, -X);
            public double Angulo => Math.Atan2(Y, X);
        }

        /// <summary>Una vía del cruce: dirección de avance en el cruce, progresiva del cruce, media calzada (al borde del
        /// pavimento) y si tiene rama hacia delante y hacia atrás (en una T, una de las dos no existe).</summary>
        public sealed class Via
        {
            public string Nombre;
            public V2 Direccion;
            public double ProgresivaCruce;
            public double MediaCalzada;
            public bool RamaAdelante = true, RamaAtras = true;
        }

        public sealed class Rama
        {
            public string Eje;          // nombre de la vía
            public int Sentido;         // +1 hacia delante (progresivas crecientes), −1 hacia atrás
            public V2 Direccion;        // saliendo del cruce
            public Via Via;
        }

        /// <summary>Radios de una esquina: circular (Radio) o tres centros simétrica (RadioExtremo, RadioCentral,
        /// Desplazamiento; Tabla 502.02 de la DG-2018).</summary>
        public sealed class Radios
        {
            public double? Radio, RadioExtremo, RadioCentral, Desplazamiento;
            public bool TresCentros => RadioExtremo.HasValue;
        }

        public sealed class Conexion
        {
            public string Eje;
            public double Progresiva;      // aproximada (ejes rectos cerca del cruce)
            public double Desplazamiento;  // con signo de Civil 3D
            public V2 Punto;
        }

        public sealed class Esquina
        {
            public int Numero;
            public Rama Entrada, Salida;
            public double AnguloEntreRamas;   // el de la esquina (φ)
            public double AnguloGiro;         // 180 − φ (DG-2018, Tabla 502.02)
            public string Giro;               // "izquierda" o "derecha" para quien va de la entrada a la salida
            public V2 CruceBordes;            // donde se cortan los bordes del pavimento (el PI del acuerdo)
            // con radios:
            public Radios Radios;
            public double Tangente, Longitud, LongitudExtremo, LongitudCentral, AnguloExtremo;
            public Conexion ConexionEntrada, ConexionSalida;
        }

        /// <summary>Las ramas que salen del cruce, ordenadas por ángulo (sentido antihorario).</summary>
        public static List<Rama> Ramas(Via principal, Via secundaria)
        {
            var l = new List<Rama>();
            foreach (var v in new[] { principal, secundaria })
            {
                var d = v.Direccion.Unitario;
                if (d.Norma < 1e-12) throw new ArgumentException("La dirección del eje '" + v.Nombre + "' en el cruce no es válida.");
                if (v.RamaAdelante) l.Add(new Rama { Eje = v.Nombre, Sentido = +1, Direccion = d, Via = v });
                if (v.RamaAtras) l.Add(new Rama { Eje = v.Nombre, Sentido = -1, Direccion = -1 * d, Via = v });
            }
            if (Math.Abs(principal.Direccion.Unitario.Cross(secundaria.Direccion.Unitario)) < Math.Sin(5 * Math.PI / 180))
                throw new ArgumentException("Los ejes '" + principal.Nombre + "' y '" + secundaria.Nombre + "' se cruzan casi paralelos (menos de 5°): no es una intersección.");
            if (l.Count < 3) throw new ArgumentException("En el cruce solo hay " + l.Count + " ramas: una intersección necesita al menos tres (una T).");
            return l.OrderBy(r => Normalizar(r.Direccion.Angulo)).ToList();
        }

        /// <summary>Ángulo del cruce entre los dos ejes (0 a 90°): 90° es un cruce en ángulo recto.</summary>
        public static double AnguloCruce(Via a, Via b)
        {
            double c = Math.Abs(a.Direccion.Unitario.Dot(b.Direccion.Unitario));
            return Math.Acos(Math.Min(1.0, c)) * 180 / Math.PI;
        }

        /// <summary>Las esquinas: cada par de ramas vecinas (en sentido antihorario) que no forma un ángulo llano (el lado
        /// recto de una T no lleva acuerdo).</summary>
        public static List<Esquina> Esquinas(V2 cruce, List<Rama> ramas)
        {
            var salida = new List<Esquina>();
            int n = ramas.Count;
            for (int i = 0; i < n; i++)
            {
                var a = ramas[i];
                var b = ramas[(i + 1) % n];
                double phi = Normalizar(b.Direccion.Angulo - a.Direccion.Angulo) * 180 / Math.PI;
                if (phi >= 179.0) continue;                         // lado recto de una T: no hay esquina
                if (a.Eje == b.Eje) continue;                        // dos ramas del mismo eje (no pasa si hay más de 5° de cruce)
                // bordes del pavimento del lado de la esquina: a la izquierda de 'a' y a la derecha de 'b'
                var pa = cruce + a.Via.MediaCalzada * a.Direccion.Izquierda;
                var pb = cruce + b.Via.MediaCalzada * b.Direccion.Derecha;
                var pi = CortarRectas(pa, a.Direccion, pb, b.Direccion);
                salida.Add(new Esquina
                {
                    Numero = salida.Count + 1, Entrada = a, Salida = b, AnguloEntreRamas = phi, AnguloGiro = 180.0 - phi,
                    // quien llega por 'a' (yendo hacia el cruce, −a) y sale por 'b' gira a la derecha: 'b' está a la izquierda
                    // de 'a' mirando desde fuera, es decir, a la derecha de quien entra
                    Giro = "derecha", CruceBordes = pi
                });
            }
            return salida;
        }

        /// <summary>
        /// Completa una esquina con sus radios: tangente desde el cruce de bordes, puntos de conexión con cada eje
        /// (progresiva aproximada y desplazamiento) y longitudes. Tres centros simétrica: los arcos extremos de radio R1
        /// giran α con (R1 − R2)(1 − cos α) = desplazamiento, y el central de radio R2 gira Δ − 2α.
        /// </summary>
        public static void AplicarRadios(Esquina e, V2 cruce, Radios r)
        {
            double delta = e.AnguloGiro * Math.PI / 180;
            if (delta <= 1e-6 || e.AnguloGiro >= 179.0) throw new ArgumentException("La esquina " + e.Numero + " tiene un ángulo de giro de " + Math.Round(e.AnguloGiro, 2) + "°: no admite acuerdo.");
            double r1, r2, alfa;
            if (r.TresCentros)
            {
                r1 = r.RadioExtremo.Value; r2 = r.RadioCentral ?? throw new ArgumentException("Esquina " + e.Numero + ": tres centros sin 'radio_central'.");
                double p = r.Desplazamiento ?? throw new ArgumentException("Esquina " + e.Numero + ": tres centros sin 'desplazamiento'.");
                if (r1 <= 0 || r2 <= 0 || p <= 0) throw new ArgumentException("Esquina " + e.Numero + ": radios y desplazamiento deben ser > 0.");
                if (r1 <= r2) throw new ArgumentException("Esquina " + e.Numero + ": en tres centros simétrica el radio de los extremos (" + r1 + ") debe ser mayor que el central (" + r2 + ").");
                double c = 1 - p / (r1 - r2);
                if (c < -1) throw new ArgumentException("Esquina " + e.Numero + ": el desplazamiento " + p + " m no cabe con radios " + r1 + " y " + r2 + ".");
                alfa = Math.Acos(c);
                if (2 * alfa >= delta) throw new ArgumentException("Esquina " + e.Numero + ": con un giro de " + Math.Round(e.AnguloGiro, 2) + "° no caben los dos arcos extremos de " + Math.Round(alfa * 180 / Math.PI, 2) + "° de los tres centros " + r1 + "–" + r2 + "–" + r1 + " con " + p + " m de desplazamiento: usa una curva circular o otros radios.");
            }
            else
            {
                r1 = r2 = r.Radio ?? throw new ArgumentException("Esquina " + e.Numero + ": falta el radio.");
                if (r1 <= 0) throw new ArgumentException("Esquina " + e.Numero + ": el radio debe ser > 0.");
                alfa = 0;
            }
            double t = TangenteCurvaCompuesta(r1, r2, alfa, delta);
            e.Radios = r;
            e.AnguloExtremo = alfa * 180 / Math.PI;
            e.Tangente = t;
            e.LongitudExtremo = r1 * alfa;
            e.LongitudCentral = r2 * (delta - 2 * alfa);
            e.Longitud = 2 * e.LongitudExtremo + e.LongitudCentral;
            var ta = e.CruceBordes + t * e.Entrada.Direccion;
            var tb = e.CruceBordes + t * e.Salida.Direccion;
            e.ConexionEntrada = Conectar(e.Entrada, cruce, ta);
            e.ConexionSalida = Conectar(e.Salida, cruce, tb);
        }

        /// <summary>Tangente (del PI al punto de tangencia) de una curva simétrica: arco R1 de α, arco R2 de Δ − 2α y arco R1
        /// de α (circular: α = 0). Se recorre la curva desde (0, 0) con rumbo 0 y se corta su tangente final con el eje X.</summary>
        public static double TangenteCurvaCompuesta(double r1, double r2, double alfa, double delta)
        {
            double x = 0, y = 0, rumbo = 0;
            void Arco(double radio, double ang)
            {
                if (ang <= 0) return;
                // giro a la izquierda: centro a la izquierda del rumbo
                double cx = x - radio * Math.Sin(rumbo), cy = y + radio * Math.Cos(rumbo);
                double nuevo = rumbo + ang;
                x = cx + radio * Math.Sin(nuevo);
                y = cy - radio * Math.Cos(nuevo);
                rumbo = nuevo;
            }
            Arco(r1, alfa);
            Arco(r2, delta - 2 * alfa);
            Arco(r1, alfa);
            double s = Math.Sin(delta);
            if (Math.Abs(s) < 1e-12) throw new ArgumentException("Giro de 180°: la tangente no está definida.");
            return x - y * Math.Cos(delta) / s;
        }

        /// <summary>Progresiva (aproximada) y desplazamiento con signo de Civil 3D de un punto respecto de un eje recto.</summary>
        public static Conexion Conectar(Rama rama, V2 cruce, V2 punto)
        {
            var u = rama.Via.Direccion.Unitario;
            var d = punto - cruce;
            return new Conexion
            {
                Eje = rama.Eje, Punto = punto,
                Progresiva = rama.Via.ProgresivaCruce + d.Dot(u),
                Desplazamiento = d.Dot(u.Derecha)
            };
        }

        /// <summary>
        /// DG-2018, 502.12: la pendiente, a lo largo de una rama de la vía secundaria, del carril prolongado de la principal
        /// (su pendiente longitudinal proyectada más el bombeo, que baja hacia el borde) y la de la propia secundaria al
        /// salir del cruce por esa rama. Pendientes en tanto por uno; bombeo positivo (lo que baja hacia el borde).
        /// </summary>
        public static (double carril, double secundaria) Pendientes502_12(Via principal, double pendientePrincipal, double bombeo,
                                                                          Rama ramaSecundaria, double pendienteSecundaria)
        {
            var u1 = principal.Direccion.Unitario;
            var d = ramaSecundaria.Direccion;
            double carril = pendientePrincipal * d.Dot(u1) - bombeo * Math.Abs(d.Dot(u1.Derecha));
            double sec = pendienteSecundaria * ramaSecundaria.Sentido;
            return (carril, sec);
        }

        /// <summary>Vértices del triángulo de visibilidad de una esquina (DG-2018, 502.03.02): el cruce y un punto en cada
        /// rama a la distancia de visibilidad de parada de su vía.</summary>
        public static (V2 a, V2 b) Triangulo(Esquina e, V2 cruce, double dpEntrada, double dpSalida)
            => (cruce + dpEntrada * e.Entrada.Direccion, cruce + dpSalida * e.Salida.Direccion);

        /// <summary>
        /// Nombre del valor de Autodesk.Civil.CurbReturnCurveGroupType para una curva simple o de tres centros. El catálogo
        /// no trae los valores (por verificar, VALIDACION_129 paso 0): se elige por el nombre (ConnectedAlignmentInfo tiene
        /// las subclases Arc, SCS y CCC). 'forzado' (el parámetro tipo_curva_api) manda si es uno de los nombres. Si no se
        /// reconoce ninguno, error con la lista literal.
        /// </summary>
        public static string ElegirTipoCurva(IEnumerable<string> nombres, bool tresCentros, string forzado = null)
        {
            var l = (nombres ?? Enumerable.Empty<string>()).Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
            string lista = l.Count == 0 ? "ninguno" : string.Join(", ", l);
            if (!string.IsNullOrWhiteSpace(forzado))
            {
                var f = l.FirstOrDefault(n => string.Equals(n, forzado.Trim(), StringComparison.OrdinalIgnoreCase));
                if (f == null) throw new ArgumentException("tipo_curva_api '" + forzado + "' no es un valor de CurbReturnCurveGroupType. Valores: " + lista + ".");
                return f;
            }
            // auditoría 1.27.0, I3: también tres «Curve» seguidas (CurveCurveCurve)
            Func<string, bool> esTres = n => n.IndexOf("CCC", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Compound", StringComparison.OrdinalIgnoreCase) >= 0
                                          || n.IndexOf("Three", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Tres", StringComparison.OrdinalIgnoreCase) >= 0
                                          || System.Text.RegularExpressions.Regex.Matches(n, "Curve", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Count >= 3;
            Func<string, bool> esEspiral = n => n.IndexOf("Spiral", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("SCS", StringComparison.OrdinalIgnoreCase) >= 0;
            var candidatos = tresCentros
                ? l.Where(esTres).ToList()
                : l.Where(n => !esTres(n) && !esEspiral(n) && (n.IndexOf("Arc", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Circular", StringComparison.OrdinalIgnoreCase) >= 0
                                                             || n.IndexOf("Simple", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Curve", StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
            if (candidatos.Count == 1) return candidatos[0];
            throw new ArgumentException("No se pudo elegir el tipo de curva " + (tresCentros ? "de tres centros" : "simple") + " de CurbReturnCurveGroupType ("
                + (candidatos.Count == 0 ? "ninguno encaja" : "encajan " + string.Join(", ", candidatos)) + "). Valores: " + lista + ". Pasa tipo_curva_api con el que corresponda.");
        }

        /// <summary>Convenciones posibles del signo de OffsetIn/OffsetOut (VALIDACION_129, paso 0).</summary>
        public static readonly string[] Convenciones = { "progresivas", "circulacion", "sin_signo" };

        /// <summary>
        /// La convención por defecto: 'sin_signo'. Validado en Civil 3D 2027 el 06/12/2026 (VALIDACION_129, pasos 0.c y 0.d):
        /// con 'progresivas' el acuerdo sale del lado contrario del eje y cruza la calzada; con los dos desplazamientos sin
        /// signo queda en su esquina, tangente a los dos bordes, en una esquina con entrada «adelante» y en otra «atrás».
        /// Civil 3D los mide a la derecha del sentido en que el vehículo recorre el acuerdo, y en un acuerdo de esquina el
        /// bordillo siempre queda a esa derecha, así que 'circulacion' da los mismos valores.
        /// </summary>
        public const string ConvencionPorDefecto = "sin_signo";

        /// <summary>
        /// ConnectionOverlapLengthIn/Out de ConnectedAlignmentParams, en metros. Civil 3D 2027 rechaza 0 («ConnectionOverlapLengthIn
        /// should be greater than 0.0.», VALIDACION_129, paso 0.c, 06/12/2026). Es un tramo recto sobre el borde antes de la curva
        /// (en la entrada, alejándose del cruce) y otro después (en la salida): la curva sigue empezando y acabando en las
        /// conexiones, y el acuerdo mide la longitud de la curva más dos veces el solape.
        /// </summary>
        public const double SolapeConexion = 1.0;

        /// <summary>
        /// OffsetIn y OffsetOut para ConnectedAlignmentParams según la convención (auditoría 1.27.0, I5): 'progresivas' =
        /// negativo a la izquierda del sentido de avance de las progresivas del eje padre, como CreateOffsetAlignment;
        /// 'circulacion' = negativo a la izquierda del sentido en que el vehículo recorre el padre (la entrada se recorre hacia
        /// el cruce, la salida alejándose); 'sin_signo' (por defecto, ConvencionPorDefecto) = la distancia sin signo, como
        /// AddWidening.
        /// </summary>
        public static (double entrada, double salida) DesplazamientosApi(Esquina e, string convencion)
        {
            double dIn = e.ConexionEntrada.Desplazamiento, dOut = e.ConexionSalida.Desplazamiento;
            switch ((convencion ?? ConvencionPorDefecto).Trim().ToLowerInvariant())
            {
                case "progresivas": return (dIn, dOut);
                // entrada: el vehículo va hacia el cruce, es decir, contra la rama; si la rama va hacia delante, al revés de las progresivas
                case "circulacion": return (e.Entrada.Sentido > 0 ? -dIn : dIn, e.Salida.Sentido > 0 ? dOut : -dOut);
                case "sin_signo": return (Math.Abs(dIn), Math.Abs(dOut));
                default: throw new ArgumentException("convencion_desplazamiento '" + convencion + "' no existe: " + string.Join(", ", Convenciones) + ".");
            }
        }

        /// <summary>Ángulo de giro (DG-2018, Tabla 502.02) entre dos ramas dadas por su dirección saliendo del cruce: 180° menos
        /// el ángulo entre ellas. Con las direcciones reales de los ejes en los puntos de conexión da el giro real de un acuerdo
        /// en ejes curvos (auditoría 1.27.0, C1).</summary>
        public static double AnguloGiro(V2 ramaEntrada, V2 ramaSalida)
        {
            double c = Math.Max(-1.0, Math.Min(1.0, ramaEntrada.Unitario.Dot(ramaSalida.Unitario)));
            return 180.0 - Math.Acos(c) * 180 / Math.PI;
        }

        private static V2 CortarRectas(V2 p, V2 u, V2 q, V2 v)
        {
            double den = u.Cross(v);
            if (Math.Abs(den) < 1e-12) throw new ArgumentException("Los bordes de la esquina son paralelos.");
            double t = (q - p).Cross(v) / den;
            return p + t * u;
        }

        private static double Normalizar(double a)
        {
            double dos = 2 * Math.PI;
            a %= dos;
            return a < 0 ? a + dos : a;
        }
    }
}
