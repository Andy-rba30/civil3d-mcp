using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace ArbaMcp.Nucleo
{
    /// <summary>Una medida de la lista de piezas, ya en metros: la familia y el tamaño de un tubo o de una estructura.</summary>
    public sealed class MedidaPieza
    {
        /// <summary>Descripción de la familia (PartFamily.Description) y nombre del tamaño (PartSize.Name).</summary>
        public string Familia, Tamano;
        /// <summary>Forma de la sección (SweptShapeType: Circular, Rectangular...).</summary>
        public string Forma;
        /// <summary>Tipo de pieza (PartType: Pipe, StructNull, StructInletOutlet...).</summary>
        public string TipoPieza;
        /// <summary>Diámetro interior (circular) o ancho y alto interiores (rectangular), en metros; null si no se leyó.</summary>
        public double? Diametro, Ancho, Alto;
        /// <summary>Índices de la familia en la lista de piezas y del tamaño en la familia (para volver a abrirlos).</summary>
        public int IndiceFamilia, IndiceTamano;
    }

    /// <summary>Una obra (alcantarilla) pedida: un tubo de la boca de entrada a la de salida, con las cotas de fondo.</summary>
    public sealed class ObraTubo
    {
        public string Id;
        /// <summary>circular o rectangular (ya normalizada).</summary>
        public string Forma;
        /// <summary>Diámetro interior (circular) o ancho y alto interiores (rectangular), en metros.</summary>
        public double? Diametro, Ancho, Alto;
        /// <summary>Opcional: material (concreto o tmc) y texto que debe contener la descripción de la familia.</summary>
        public string Material, Familia;
        /// <summary>Boca de entrada y de salida: X, Y y cota de fondo (invert) en metros.</summary>
        public double XEnt, YEnt, ZEnt, XSal, YSal, ZSal;
        /// <summary>Fila del CSV (1 = la primera después de la cabecera), para los mensajes; 0 si no viene de un CSV.</summary>
        public int Fila;

        /// <summary>Alto interior: el diámetro en un tubo circular; el alto en un marco.</summary>
        public double AltoInterior => Forma == RedTuberias.Circular ? Diametro ?? 0 : Alto ?? 0;

        public string DescribirMedida() => Forma == RedTuberias.Circular
            ? "Ø " + RedTuberias.Texto(Diametro)
            : RedTuberias.Texto(Ancho) + " × " + RedTuberias.Texto(Alto);
    }

    /// <summary>Resultado de elegir una medida en la lista de piezas: la medida o el error (sin inventar ninguna).</summary>
    public sealed class EleccionMedida
    {
        public MedidaPieza Medida;
        public string Error;
    }

    /// <summary>Comparación de una obra pedida con el tubo leído del dibujo (cotas de fondo y posición de las bocas).</summary>
    public sealed class ComparacionObra
    {
        public string Id;
        public bool Encontrada;
        public double? DzEnt, DzSal, DxyEnt, DxySal;
        public bool Ok;
    }

    /// <summary>
    /// 1.27.0: lógica sin Civil 3D de la herramienta 'red_tuberias' (redes de tuberías por gravedad para las alcantarillas):
    /// acciones, lectura del CSV de obras, conversión de unidades del catálogo, elección de la medida en la lista de piezas
    /// (nunca se inventa una medida: si no está, error con las disponibles), paso de la cota de fondo al eje del tubo (los
    /// puntos de un tubo de Civil 3D son los de su eje: fondo = eje − alto interior / 2), giro de los cabezales y comparación
    /// de lo leído con lo pedido.
    /// </summary>
    public static class RedTuberias
    {
        public const string Crear = "crear", AgregarTubo = "agregar_tubo", AgregarEstructura = "agregar_estructura",
            ObrasDesdeCsv = "crear_obras_desde_csv", Leer = "leer", ListarPiezas = "listar_piezas";
        public static readonly string[] Acciones = { Crear, AgregarTubo, AgregarEstructura, ObrasDesdeCsv, Leer, ListarPiezas };
        public const string Circular = "circular", Rectangular = "rectangular";
        /// <summary>Tolerancia para dar por igual una medida del catálogo y la pedida (1 mm).</summary>
        public const double ToleranciaMedida = 0.0005;
        /// <summary>Tolerancia de la relectura de cotas y posiciones (0,5 mm: la respuesta redondea a 4 decimales).</summary>
        public const double ToleranciaCota = 0.0005;

        /// <summary>Normaliza la acción (con alias) o lanza con la lista de acciones.</summary>
        public static string NormalizarAccion(string accion)
        {
            string a = SinAcentos((accion ?? "").Trim().ToLowerInvariant()).Replace(' ', '_').Replace('-', '_');
            if (a == "crear_red" || a == "crear_red_tuberias") a = Crear;
            else if (a == "tubo" || a == "agregar_tuberia") a = AgregarTubo;
            else if (a == "estructura") a = AgregarEstructura;
            else if (a == "csv" || a == "obras_desde_csv" || a == "obras") a = ObrasDesdeCsv;
            else if (a == "leer_red" || a == "leer_red_tuberias") a = Leer;
            else if (a == "piezas" || a == "lista_piezas") a = ListarPiezas;
            if (!Acciones.Contains(a)) throw new ArgumentException("accion '" + accion + "' no existe. Acciones de red_tuberias: " + string.Join(", ", Acciones) + ".");
            return a;
        }

        /// <summary>Las acciones que solo leen (sin entrada en Deshacer ni copia).</summary>
        public static bool EsLectura(string accion)
        {
            try { string a = NormalizarAccion(accion); return a == Leer || a == ListarPiezas; }
            catch { return false; }
        }

        /// <summary>Forma pedida → circular o rectangular. Acepta tubo, tmc, marco, cajón, box...</summary>
        public static string NormalizarForma(string forma)
        {
            string f = SinAcentos((forma ?? "").Trim().ToLowerInvariant());
            if (f == "circular" || f == "tubo" || f == "tuberia" || f == "tmc" || f == "cmp" || f == "redondo" || f == "circulo") return Circular;
            if (f == "rectangular" || f == "marco" || f == "cajon" || f == "box" || f == "box culvert" || f == "rectangulo") return Rectangular;
            throw new ArgumentException("forma '" + forma + "' no existe: circular (tubo, tmc) o rectangular (marco, cajón).");
        }

        /// <summary>Material pedido → concreto, tmc o null (sin filtro).</summary>
        public static string NormalizarMaterial(string material)
        {
            string m = SinAcentos((material ?? "").Trim().ToLowerInvariant());
            if (m == "") return null;
            if (m.Contains("tmc") || m.Contains("cmp") || m.Contains("corrug") || m.Contains("metal") || m.Contains("acero")) return "tmc";
            if (m.Contains("concret") || m.Contains("hormig") || m == "tc" || m.Contains("tubo de concreto")) return "concreto";
            throw new ArgumentException("material '" + material + "' no existe: concreto o tmc (tubo metálico corrugado).");
        }

        /// <summary>
        /// Si la descripción de una familia del catálogo es de ese material (bilingüe: el catálogo puede estar en inglés o
        /// en español). Sin material, cualquiera.
        /// </summary>
        public static bool EsDelMaterial(string descripcionFamilia, string material)
        {
            if (material == null) return true;
            string d = SinAcentos((descripcionFamilia ?? "").ToLowerInvariant());
            bool tmc = d.Contains("cmp") || d.Contains("corrugated metal") || d.Contains("corrugad") || d.Contains("metal") || d.Contains("tmc");
            if (material == "tmc") return tmc;
            return !tmc && (d.Contains("concrete") || d.Contains("concreto") || d.Contains("hormigon"));
        }

        /// <summary>Si la descripción de la familia contiene el texto pedido (sin mayúsculas ni acentos). Sin texto, cualquiera.</summary>
        public static bool PasaFamilia(string descripcionFamilia, string filtro)
        {
            if (string.IsNullOrWhiteSpace(filtro)) return true;
            return SinAcentos((descripcionFamilia ?? "").ToLowerInvariant()).Contains(SinAcentos(filtro.Trim().ToLowerInvariant()));
        }

        /// <summary>
        /// Factor a metros de la unidad de un campo del catálogo (PartDataField.Units): mm, cm, m, in, ft. Sin unidad, 1 (se
        /// supone que ya viene en unidades del dibujo, metros). Una unidad desconocida lanza: mejor un error que una medida
        /// mal convertida.
        /// </summary>
        public static double FactorAMetros(string unidad)
        {
            string u = (unidad ?? "").Trim().ToLowerInvariant();
            switch (u)
            {
                case "": case "m": case "meter": case "meters": case "metro": case "metros": return 1;
                case "mm": case "millimeter": case "millimeters": case "milimetro": case "milimetros": return 0.001;
                case "cm": case "centimeter": case "centimeters": return 0.01;
                case "in": case "inch": case "inches": case "\"": return 0.0254;
                case "ft": case "foot": case "feet": case "'": return 0.3048;
                default: throw new ArgumentException("Unidad del catálogo desconocida: '" + unidad + "'.");
            }
        }

        /// <summary>
        /// Elige la medida de un tubo en la lista de piezas: forma igual, material y familia si se piden, y diámetro (o ancho
        /// y alto) a menos de 1 mm. Si no hay ninguna, error con las medidas de esa forma que sí hay; si hay varias familias
        /// con la medida, error que pide 'material' o 'familia'. Nunca se inventa una medida.
        /// </summary>
        public static EleccionMedida ElegirTubo(IList<MedidaPieza> piezas, ObraTubo o)
        {
            var deForma = piezas.Where(p => p.Forma != null && string.Equals(p.Forma, o.Forma, StringComparison.OrdinalIgnoreCase)).ToList();
            var filtradas = deForma.Where(p => EsDelMaterial(p.Familia, o.Material) && PasaFamilia(p.Familia, o.Familia)).ToList();
            var iguales = filtradas.Where(p => Coincide(p, o)).ToList();
            string pedido = (o.Forma == Circular ? "tubo circular " : "marco rectangular ") + o.DescribirMedida()
                + (o.Material != null ? " de " + o.Material : "") + (string.IsNullOrWhiteSpace(o.Familia) ? "" : " de la familia '" + o.Familia + "'");
            if (iguales.Count == 0)
            {
                string disponibles = filtradas.Count == 0
                    ? "la lista de piezas no tiene ninguna familia " + o.Forma + (o.Material != null ? " de " + o.Material : "") + (string.IsNullOrWhiteSpace(o.Familia) ? "" : " que contenga '" + o.Familia + "'")
                        + (deForma.Count > 0 ? " (familias " + o.Forma + ": " + string.Join(", ", deForma.Select(p => p.Familia).Distinct()) + ")" : "")
                    : "medidas " + o.Forma + " disponibles: " + string.Join("; ", filtradas.GroupBy(p => p.Familia).Select(g => g.Key + ": " + string.Join(", ", g.Select(DescribirMedida).Distinct())));
                return new EleccionMedida
                {
                    Error = "La medida " + pedido + " no está en la lista de piezas de la red: " + disponibles
                        + ". No se inventa: añádela a la lista de piezas (con Part Builder si falta en el catálogo) o usa red_tuberias accion=listar_piezas."
                };
            }
            var familias = iguales.Select(p => p.Familia).Distinct().ToList();
            if (familias.Count > 1)
                return new EleccionMedida { Error = "Varias familias de la lista de piezas tienen el " + pedido + ": " + string.Join(", ", familias) + ". Pasa 'material' (concreto o tmc) o 'familia' para elegir una." };
            return new EleccionMedida { Medida = iguales[0] };
        }

        private static bool Coincide(MedidaPieza p, ObraTubo o)
        {
            if (o.Forma == Circular)
            {
                double? d = p.Diametro ?? (p.Ancho.HasValue && p.Alto.HasValue && Math.Abs(p.Ancho.Value - p.Alto.Value) < ToleranciaMedida ? p.Ancho : null);
                return d.HasValue && o.Diametro.HasValue && Math.Abs(d.Value - o.Diametro.Value) <= ToleranciaMedida;
            }
            return p.Ancho.HasValue && p.Alto.HasValue && o.Ancho.HasValue && o.Alto.HasValue
                && Math.Abs(p.Ancho.Value - o.Ancho.Value) <= ToleranciaMedida && Math.Abs(p.Alto.Value - o.Alto.Value) <= ToleranciaMedida;
        }

        /// <summary>Texto de una medida: «Ø 0.9» o «4 × 3.25».</summary>
        public static string DescribirMedida(MedidaPieza p)
            => p.Diametro.HasValue ? "Ø " + Texto(p.Diametro) : p.Ancho.HasValue || p.Alto.HasValue ? Texto(p.Ancho) + " × " + Texto(p.Alto) : (p.Tamano ?? "?");

        /// <summary>Un número con hasta 4 decimales y punto decimal ("?" si falta).</summary>
        public static string Texto(double? v) => v.HasValue ? Math.Round(v.Value, 4).ToString("0.####", CultureInfo.InvariantCulture) : "?";

        /// <summary>
        /// Valida una obra: id, forma, medidas positivas según la forma y coordenadas finitas; bocas distintas en planta.
        /// Devuelve null si está bien o el texto del error.
        /// </summary>
        public static string Validar(ObraTubo o)
        {
            if (string.IsNullOrWhiteSpace(o.Id)) return "falta el id";
            if (o.Forma == Circular && !(o.Diametro > 0)) return "un tubo circular necesita 'diametro' (m) mayor que 0";
            if (o.Forma == Rectangular && (!(o.Ancho > 0) || !(o.Alto > 0))) return "un marco rectangular necesita 'ancho' y 'alto' interiores (m) mayores que 0";
            foreach (var v in new[] { o.XEnt, o.YEnt, o.ZEnt, o.XSal, o.YSal, o.ZSal })
                if (double.IsNaN(v) || double.IsInfinity(v)) return "las coordenadas de entrada y salida deben ser números";
            if (Math.Sqrt(Math.Pow(o.XSal - o.XEnt, 2) + Math.Pow(o.YSal - o.YEnt, 2)) < 0.01) return "la entrada y la salida están en el mismo punto en planta";
            return null;
        }

        /// <summary>Cota del eje del tubo a partir de la cota de fondo (invert): fondo + alto interior / 2.</summary>
        public static double EjeDesdeFondo(double fondo, double altoInterior) => fondo + altoInterior / 2.0;

        /// <summary>Cota de fondo (invert) a partir de la cota del eje del tubo: eje − alto interior / 2.</summary>
        public static double FondoDesdeEje(double eje, double altoInterior) => eje - altoInterior / 2.0;

        /// <summary>Longitud en planta entre las bocas.</summary>
        public static double Longitud2D(ObraTubo o) => Math.Sqrt(Math.Pow(o.XSal - o.XEnt, 2) + Math.Pow(o.YSal - o.YEnt, 2));

        /// <summary>Pendiente de fondo de la entrada a la salida, en tanto por uno (positiva si baja hacia la salida).</summary>
        public static double Pendiente(ObraTubo o) => (o.ZEnt - o.ZSal) / Longitud2D(o);

        /// <summary>
        /// Giro (radianes, desde el eje X, antihorario) de un cabezal en una boca: mira hacia fuera del tubo. En la entrada,
        /// hacia aguas arriba (de la salida a la entrada); en la salida, hacia aguas abajo.
        /// </summary>
        public static double GiroCabezal(double xIni, double yIni, double xFin, double yFin, bool enInicio)
        {
            double ang = enInicio ? Math.Atan2(yIni - yFin, xIni - xFin) : Math.Atan2(yFin - yIni, xFin - xIni);
            if (ang < 0) ang += 2 * Math.PI;
            return ang;
        }

        /// <summary>Extremo de un tubo pedido para una estructura: inicio (entrada) o fin (salida).</summary>
        public static bool EsInicio(string extremo)
        {
            string e = SinAcentos((extremo ?? "").Trim().ToLowerInvariant());
            if (e == "inicio" || e == "entrada" || e == "ent" || e == "start") return true;
            if (e == "fin" || e == "salida" || e == "sal" || e == "end") return false;
            throw new ArgumentException("extremo '" + extremo + "' no existe: entrada (inicio) o salida (fin).");
        }

        /// <summary>Estructuras de las bocas en un lote: ninguna, nula (por defecto) o cabezal.</summary>
        public static string NormalizarEstructuras(string estructuras, string porDefecto)
        {
            string e = SinAcentos((estructuras ?? porDefecto ?? "").Trim().ToLowerInvariant());
            if (e == "" ) e = porDefecto;
            if (e == "ninguna" || e == "no" || e == "sin") return "ninguna";
            if (e == "nula" || e == "null" || e == "estructura nula") return "nula";
            if (e == "cabezal" || e == "cabezales" || e == "headwall") return "cabezal";
            throw new ArgumentException("estructuras '" + estructuras + "' no existe: ninguna, nula o cabezal.");
        }

        /// <summary>Nombres de las estructuras de una obra: «&lt;id&gt;-ENT» y «&lt;id&gt;-SAL».</summary>
        public static string NombreEstructura(string idObra, bool enInicio) => idObra + (enInicio ? "-ENT" : "-SAL");

        // ------------------------------------------------------------------ CSV de obras
        /// <summary>
        /// Lee el CSV de obras. Columnas (sin mayúsculas ni acentos; el orden da igual): id, forma, ancho, alto, diametro,
        /// x_ent, y_ent, z_ent, x_sal, y_sal, z_sal; opcionales material y familia. Separador ';' o ',' (el de la cabecera);
        /// con ';', la coma decimal también vale. Las medidas en metros; las cotas son de fondo (invert). Una fila con error
        /// no detiene la lectura: va a 'errores' con su número de fila.
        /// </summary>
        public static (List<ObraTubo> obras, List<string> errores) LeerCsv(string texto, string materialPorDefecto = null)
        {
            var obras = new List<ObraTubo>();
            var errores = new List<string>();
            if (string.IsNullOrWhiteSpace(texto)) throw new ArgumentException("El CSV de obras está vacío.");
            var lineas = texto.TrimStart('﻿').Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').Where(l => l.Trim().Length > 0).ToList();
            if (lineas.Count < 2) throw new ArgumentException("El CSV de obras no tiene filas debajo de la cabecera.");
            char sep = lineas[0].Contains(';') ? ';' : ',';
            var cab = PartirCsv(lineas[0], sep).Select(c => SinAcentos(c.Trim().ToLowerInvariant()).Replace(' ', '_')).ToList();
            int Col(params string[] nombres) { foreach (var n in nombres) { int i = cab.IndexOf(n); if (i >= 0) return i; } return -1; }
            var cols = new Dictionary<string, int>
            {
                ["id"] = Col("id", "obra"), ["forma"] = Col("forma", "tipo"), ["ancho"] = Col("ancho", "b"), ["alto"] = Col("alto", "h"),
                ["diametro"] = Col("diametro", "d", "dn"), ["x_ent"] = Col("x_ent", "x_entrada"), ["y_ent"] = Col("y_ent", "y_entrada"),
                ["z_ent"] = Col("z_ent", "z_entrada", "fondo_ent", "cota_fondo_ent"), ["x_sal"] = Col("x_sal", "x_salida"), ["y_sal"] = Col("y_sal", "y_salida"),
                ["z_sal"] = Col("z_sal", "z_salida", "fondo_sal", "cota_fondo_sal"), ["material"] = Col("material"), ["familia"] = Col("familia")
            };
            var faltan = new[] { "id", "forma", "x_ent", "y_ent", "z_ent", "x_sal", "y_sal", "z_sal" }.Where(c => cols[c] < 0).ToList();
            if (faltan.Count > 0) throw new ArgumentException("Al CSV de obras le faltan las columnas: " + string.Join(", ", faltan) + ". Cabecera leída: " + string.Join(", ", cab) + ".");
            if (cols["diametro"] < 0 && (cols["ancho"] < 0 || cols["alto"] < 0)) throw new ArgumentException("El CSV de obras necesita la columna 'diametro' o las columnas 'ancho' y 'alto'.");
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int k = 1; k < lineas.Count; k++)
            {
                var c = PartirCsv(lineas[k], sep);
                string Celda(string nombre) => cols[nombre] >= 0 && cols[nombre] < c.Count ? c[cols[nombre]].Trim() : "";
                try
                {
                    var o = new ObraTubo { Fila = k, Id = Celda("id") };
                    o.Forma = NormalizarForma(Celda("forma"));
                    string mat = Celda("material");
                    if (mat == "" && SinAcentos(Celda("forma").ToLowerInvariant()) == "tmc") mat = "tmc";
                    o.Material = NormalizarMaterial(mat == "" ? materialPorDefecto : mat);
                    o.Familia = Celda("familia");
                    if (o.Familia == "") o.Familia = null;
                    o.Diametro = NumeroOpcional(Celda("diametro"), sep, "diametro");
                    o.Ancho = NumeroOpcional(Celda("ancho"), sep, "ancho");
                    o.Alto = NumeroOpcional(Celda("alto"), sep, "alto");
                    o.XEnt = Numero(Celda("x_ent"), sep, "x_ent"); o.YEnt = Numero(Celda("y_ent"), sep, "y_ent"); o.ZEnt = Numero(Celda("z_ent"), sep, "z_ent");
                    o.XSal = Numero(Celda("x_sal"), sep, "x_sal"); o.YSal = Numero(Celda("y_sal"), sep, "y_sal"); o.ZSal = Numero(Celda("z_sal"), sep, "z_sal");
                    string error = Validar(o);
                    if (error == null && !ids.Add(o.Id)) error = "el id '" + o.Id + "' está repetido";
                    if (error != null) { errores.Add("Fila " + k + " (" + (o.Id == "" ? "sin id" : o.Id) + "): " + error + "."); continue; }
                    obras.Add(o);
                }
                catch (ArgumentException ex) { errores.Add("Fila " + k + " (" + (Celda("id") == "" ? "sin id" : Celda("id")) + "): " + ex.Message); }
            }
            return (obras, errores);
        }

        private static double Numero(string s, char sep, string columna)
        {
            var v = NumeroOpcional(s, sep, columna);
            if (!v.HasValue) throw new ArgumentException("falta '" + columna + "'.");
            return v.Value;
        }

        private static double? NumeroOpcional(string s, char sep, string columna)
        {
            s = (s ?? "").Trim();
            if (s == "") return null;
            if (sep == ';') s = s.Replace(',', '.');
            if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || double.IsNaN(v) || double.IsInfinity(v))
                throw new ArgumentException("'" + columna + "' no es un número: '" + s + "'.");
            return v;
        }

        /// <summary>Parte una línea de CSV respetando las comillas dobles ("" dentro de comillas es una comilla).</summary>
        public static List<string> PartirCsv(string linea, char sep)
        {
            var r = new List<string>();
            var sb = new StringBuilder();
            bool comillas = false;
            for (int i = 0; i < linea.Length; i++)
            {
                char ch = linea[i];
                if (comillas)
                {
                    if (ch == '"' && i + 1 < linea.Length && linea[i + 1] == '"') { sb.Append('"'); i++; }
                    else if (ch == '"') comillas = false;
                    else sb.Append(ch);
                }
                else if (ch == '"') comillas = true;
                else if (ch == sep) { r.Add(sb.ToString()); sb.Clear(); }
                else sb.Append(ch);
            }
            r.Add(sb.ToString());
            return r;
        }

        /// <summary>
        /// Compara una obra pedida con lo leído del tubo del dibujo (fondo y posición en planta de cada boca). Ok si todo está
        /// dentro de la tolerancia (0,5 mm).
        /// </summary>
        public static ComparacionObra Comparar(ObraTubo o, double? xIni, double? yIni, double? fondoIni, double? xFin, double? yFin, double? fondoFin)
        {
            var c = new ComparacionObra { Id = o.Id, Encontrada = fondoIni.HasValue && fondoFin.HasValue };
            if (!c.Encontrada) return c;
            c.DzEnt = Math.Round(fondoIni.Value - o.ZEnt, 4);
            c.DzSal = Math.Round(fondoFin.Value - o.ZSal, 4);
            c.DxyEnt = xIni.HasValue && yIni.HasValue ? Math.Round(Math.Sqrt(Math.Pow(xIni.Value - o.XEnt, 2) + Math.Pow(yIni.Value - o.YEnt, 2)), 4) : (double?)null;
            c.DxySal = xFin.HasValue && yFin.HasValue ? Math.Round(Math.Sqrt(Math.Pow(xFin.Value - o.XSal, 2) + Math.Pow(yFin.Value - o.YSal, 2)), 4) : (double?)null;
            c.Ok = Math.Abs(c.DzEnt.Value) <= ToleranciaCota && Math.Abs(c.DzSal.Value) <= ToleranciaCota
                && (c.DxyEnt ?? 0) <= ToleranciaCota && (c.DxySal ?? 0) <= ToleranciaCota;
            return c;
        }

        /// <summary>Quita acentos y la ñ conserva su letra base (para comparar nombres de columnas, familias y acciones).</summary>
        public static string SinAcentos(string s)
        {
            if (string.IsNullOrEmpty(s)) return s ?? "";
            var d = s.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(d.Length);
            foreach (char ch in d)
                if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(ch);
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }
    }
}
