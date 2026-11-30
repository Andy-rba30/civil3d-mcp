using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace ArbaMcp.Nucleo
{
    /// <summary>Opción de un parámetro de lista de la paleta (elemento de &lt;Enum&gt;): nombre interno y valor.</summary>
    public sealed class OpcionPaleta
    {
        public string Nombre;
        public int Valor;
        public Dictionary<string, object> ComoDiccionario() => new Dictionary<string, object> { ["nombre"] = Nombre, ["valor"] = Valor };
    }

    /// <summary>Parámetro de una pieza de la paleta: clave interna, tipo, valor por defecto (métrico) y opciones.</summary>
    public sealed class ParametroPaleta
    {
        public string Clave;
        /// <summary>"double", "long", "string", "bool" o "desconocido".</summary>
        public string Tipo;
        /// <summary>double, int, string o bool; null si el catálogo no trae valor o el tipo es desconocido.</summary>
        public object PorDefecto;
        public List<OpcionPaleta> Opciones = new List<OpcionPaleta>();

        public Dictionary<string, object> ComoDiccionario()
        {
            var d = new Dictionary<string, object> { ["clave"] = Clave, ["tipo"] = Tipo, ["por_defecto"] = PorDefecto };
            if (Opciones.Count > 0) d["opciones"] = Opciones.Select(o => o.ComoDiccionario()).ToList();
            return d;
        }
    }

    /// <summary>Pieza (subensamblaje .NET) de un catálogo de la paleta de herramientas de Civil 3D.</summary>
    public sealed class PiezaPaleta
    {
        /// <summary>Clase .NET completa, la que recibe SubassemblyCollection.ImportStockSubassembly (Subassembly.BasicLane).</summary>
        public string Clase;
        /// <summary>Nombre corto (la clase sin el espacio de nombres): los nombres visibles del catálogo son recursos de una DLL.</summary>
        public string Nombre;
        /// <summary>Categoría, del nombre del archivo (Basic, Lanes, Daylight...).</summary>
        public string Categoria;
        public string Archivo;
        public string Palabras;
        public List<ParametroPaleta> Parametros = new List<ParametroPaleta>();

        public Dictionary<string, object> ComoDiccionario(bool conParametros)
        {
            var d = new Dictionary<string, object> { ["nombre"] = Nombre, ["clase"] = Clase, ["categoria"] = Categoria, ["palabras_clave"] = Palabras };
            if (conParametros) d["parametros"] = Parametros.Select(p => p.ComoDiccionario()).ToList();
            return d;
        }
    }

    /// <summary>
    /// Lectura de los catálogos de herramientas (.atc) de la paleta de subensamblajes (1.23.0). Cada herramienta trae en
    /// &lt;Data&gt;&lt;AeccDbSubassembly&gt; la clase .NET (&lt;DotNetClass&gt;) y los parámetros con su tipo
    /// (DataType), su valor métrico por defecto (el texto del elemento) y, en los de lista, &lt;Enum&gt;. Es el valor que
    /// Civil 3D pone al insertar la pieza desde la paleta, el que usa crear_ensamblaje para lo que el usuario no da.
    /// </summary>
    public static class PaletaSubensamblajes
    {
        /// <summary>Parámetros que no se ofrecen al usuario: el lado va con 'lado' (Subassembly.Side) y la versión es interna.</summary>
        public static readonly string[] ParametrosInternos = { "Side", "Version" };

        private const string Prefijo = "C3D Metric ";
        private const string Sufijo = " Subassembly Catalog.atc";

        /// <summary>True para «C3D Metric &lt;categoría&gt; Subassembly Catalog.atc» sin VBA (los VBA son de versiones antiguas).</summary>
        public static bool EsCatalogoDeSubensamblajes(string archivo)
        {
            string n = NombreArchivo(archivo);
            return n.StartsWith(Prefijo, StringComparison.OrdinalIgnoreCase) && n.EndsWith(Sufijo, StringComparison.OrdinalIgnoreCase)
                && n.IndexOf(" VBA ", StringComparison.OrdinalIgnoreCase) < 0;
        }

        /// <summary>
        /// Nombre del archivo con separadores de Windows y de Linux (1.25.0): Path.GetFileName en Linux no parte en '\',
        /// y la prueba con «C:\x\...» fallaba en la integración continua, que corre en Ubuntu.
        /// </summary>
        private static string NombreArchivo(string ruta)
        {
            string r = ruta ?? "";
            int k = Math.Max(r.LastIndexOf('\\'), r.LastIndexOf('/'));
            return k >= 0 ? r.Substring(k + 1) : r;
        }

        public static string Categoria(string archivo)
        {
            string n = NombreArchivo(archivo);
            if (!EsCatalogoDeSubensamblajes(n)) return null;
            return n.Substring(Prefijo.Length, n.Length - Prefijo.Length - Sufijo.Length).Trim();
        }

        /// <summary>Piezas .NET de un catálogo; las herramientas sin DotNetClass se ignoran. Un XML roto es error con el archivo.</summary>
        public static List<PiezaPaleta> Leer(string xml, string archivo)
        {
            XDocument doc;
            try { doc = XDocument.Parse(xml); }
            catch (XmlException ex) { throw new ArgumentException("No se pudo leer el catálogo de la paleta '" + Path.GetFileName(archivo) + "': " + ex.Message); }
            var lista = new List<PiezaPaleta>();
            string categoria = Categoria(archivo);
            foreach (var tool in doc.Descendants("Tool"))
            {
                var sa = tool.Element("Data")?.Element("AeccDbSubassembly");
                string clase = sa?.Element("DotNetClass")?.Value?.Trim();
                if (string.IsNullOrEmpty(clase)) continue;
                var pieza = new PiezaPaleta
                {
                    Clase = clase,
                    Nombre = clase.Contains('.') ? clase.Substring(clase.LastIndexOf('.') + 1) : clase,
                    Categoria = categoria,
                    Archivo = Path.GetFileName(archivo),
                    Palabras = tool.Element("Properties")?.Element("Keywords")?.Value?.Trim()
                };
                foreach (var p in sa.Element("Params")?.Elements() ?? Enumerable.Empty<XElement>())
                {
                    string clave = p.Name.LocalName;
                    if (ParametrosInternos.Contains(clave, StringComparer.OrdinalIgnoreCase)) continue;
                    pieza.Parametros.Add(LeerParametro(p));
                }
                lista.Add(pieza);
            }
            return lista;
        }

        private static ParametroPaleta LeerParametro(XElement p)
        {
            string tipoXml = (string)p.Attribute("DataType") ?? "";
            string tipo;
            switch (tipoXml.ToLowerInvariant())
            {
                case "double": tipo = "double"; break;
                case "long": tipo = "long"; break;
                case "string": tipo = "string"; break;
                case "bool": case "boolean": tipo = "bool"; break;
                default: tipo = "desconocido"; break;
            }
            var par = new ParametroPaleta { Clave = p.Name.LocalName, Tipo = tipo };
            // El valor es el texto propio del elemento (sin el de <Enum>)
            string texto = string.Concat(p.Nodes().OfType<XText>().Select(t => t.Value)).Trim();
            var en = p.Element("Enum");
            if (en != null)
                foreach (var o in en.Elements())
                    if (int.TryParse(o.Value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v))
                        par.Opciones.Add(new OpcionPaleta { Nombre = o.Name.LocalName, Valor = v });
            if (texto.Length > 0)
            {
                switch (tipo)
                {
                    case "double": if (double.TryParse(texto, NumberStyles.Float, CultureInfo.InvariantCulture, out double d)) par.PorDefecto = d; break;
                    case "long": if (int.TryParse(texto, NumberStyles.Integer, CultureInfo.InvariantCulture, out int l)) par.PorDefecto = l; break;
                    case "string": par.PorDefecto = texto; break;
                    case "bool":
                        if (bool.TryParse(texto, out bool b)) par.PorDefecto = b;
                        else if (texto == "0" || texto == "1") par.PorDefecto = texto == "1";
                        break;
                }
            }
            return par;
        }

        public static List<PiezaPaleta> Filtrar(IEnumerable<PiezaPaleta> lista, string categoria, string buscar)
        {
            var r = lista;
            if (!string.IsNullOrWhiteSpace(categoria))
                r = r.Where(p => string.Equals(p.Categoria, categoria.Trim(), StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(buscar))
            {
                string b = buscar.Trim();
                r = r.Where(p => Contiene(p.Clase, b) || Contiene(p.Palabras, b) || Contiene(p.Categoria, b));
            }
            return r.ToList();
        }

        private static bool Contiene(string s, string b) => s != null && s.IndexOf(b, StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>La pieza de la paleta por clase completa o corta; error con hasta 5 parecidas.</summary>
        public static PiezaPaleta Resolver(IList<PiezaPaleta> lista, string clase)
        {
            string c = (clase ?? "").Trim();
            var p = lista.FirstOrDefault(x => string.Equals(x.Clase, c, StringComparison.OrdinalIgnoreCase))
                 ?? lista.FirstOrDefault(x => string.Equals(x.Nombre, c, StringComparison.OrdinalIgnoreCase));
            if (p != null) return p;
            var parecidas = lista.Where(x => c.Length > 0 && (Contiene(x.Clase, c) || Contiene(c, x.Nombre))).Select(x => x.Clase).Distinct().Take(5).ToList();
            throw new ArgumentException("No existe la pieza '" + clase + "' en la paleta de subensamblajes." +
                (parecidas.Count > 0 ? " Parecidas: " + string.Join(", ", parecidas) + "." : "") + " Usa listar_paleta_subensamblajes.");
        }
    }

    /// <summary>
    /// Subensamblajes de Subassembly Composer (.pkt, 1.23.0). Un PKT es un paquete ZIP (Open Packaging) con un .atc de la
    /// misma forma que los de la paleta (DotNetClass y Params), el .xaml de la geometría y otros archivos de Composer.
    /// </summary>
    public static class PaquetePkt
    {
        public const string Categoria = "PKT";

        /// <summary>Piezas del .atc del paquete, con Archivo = la ruta completa del .pkt. Error claro si no es un PKT.</summary>
        public static List<PiezaPaleta> Leer(string rutaPkt)
        {
            if (string.IsNullOrWhiteSpace(rutaPkt)) throw new ArgumentException("Falta la ruta del archivo .pkt.");
            if (!File.Exists(rutaPkt)) throw new ArgumentException("No existe el archivo '" + rutaPkt + "'.");
            string atc;
            try
            {
                using (var zip = System.IO.Compression.ZipFile.OpenRead(rutaPkt))
                {
                    var e = zip.Entries.FirstOrDefault(x => x.FullName.EndsWith(".atc", StringComparison.OrdinalIgnoreCase));
                    if (e == null) throw new ArgumentException("El archivo '" + Path.GetFileName(rutaPkt) + "' no tiene catálogo (.atc): no parece un PKT de Subassembly Composer.");
                    using (var r = new StreamReader(e.Open())) atc = r.ReadToEnd();
                }
            }
            catch (InvalidDataException ex) { throw new ArgumentException("El archivo '" + Path.GetFileName(rutaPkt) + "' no es un PKT válido (no es un paquete ZIP): " + ex.Message); }
            var piezas = PaletaSubensamblajes.Leer(atc, rutaPkt);
            if (piezas.Count == 0) throw new ArgumentException("El PKT '" + Path.GetFileName(rutaPkt) + "' no declara ninguna pieza (DotNetClass) en su catálogo.");
            string ruta = Path.GetFullPath(rutaPkt);
            foreach (var p in piezas) { p.Categoria = Categoria; p.Archivo = ruta; }
            return piezas;
        }
    }

    /// <summary>Pieza pedida en crear_ensamblaje → 'piezas'.</summary>
    public sealed class PiezaPedida
    {
        public string Id, Clase;
        /// <summary>Ruta de un .pkt de Subassembly Composer (en vez de una pieza de la paleta); null = de la paleta.</summary>
        public string Pkt;
        /// <summary>"izquierda", "derecha" o "ninguno".</summary>
        public string Lado;
        /// <summary>"eje" o el id de una pieza anterior.</summary>
        public string EnganchaEn;
        /// <summary>Índice o código del punto de la pieza madre; null = el de por defecto.</summary>
        public string Punto;
        /// <summary>Nombre del grupo que empieza esta pieza (solo si engancha en el eje); null = el que ponga Civil 3D.</summary>
        public string Grupo;
        public Dictionary<string, JsonElement> Parametros = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        /// <summary>1.25.0 (A3): pieza existente del dibujo de la que se copian todos los parámetros (los pedidos mandan); null = ninguna.</summary>
        public CopiaDePieza CopiarDe;

        public Dictionary<string, object> ComoDiccionario() => new Dictionary<string, object>
        {
            ["id"] = Id, ["clase"] = Clase, ["lado"] = Lado, ["engancha_en"] = EnganchaEn, ["punto"] = Punto
        };
    }

    /// <summary>Punto de una pieza (Subassembly.Points): índice, desplazamiento, cota y códigos.</summary>
    public sealed class PuntoPieza
    {
        public int Indice;
        public double Desplazamiento, Cota;
        public string[] Codigos = new string[0];
    }

    /// <summary>
    /// Lógica de crear_ensamblaje y cambiar_parametros_subensamblaje (1.23.0) que no depende de Civil 3D: lectura y
    /// validación de 'piezas', nombres de las piezas, resolución de nombres de parámetro, conversión de valores,
    /// comparación con tolerancia y elección del punto de enganche.
    /// </summary>
    public static class Ensamblaje
    {
        public const int MaximoPiezas = 30;
        public const double Tolerancia = 1e-4;
        public const string Eje = "eje";

        public static string NombrePieza(string ensamblaje, string id) => ensamblaje + " - " + id;

        public static string NormalizarLado(string lado)
        {
            switch ((lado ?? "").Trim().ToLowerInvariant())
            {
                case "izquierda": case "izquierdo": case "left": case "i": return "izquierda";
                case "derecha": case "derecho": case "right": case "d": return "derecha";
                case "ninguno": case "none": case "": return "ninguno";
                default: return null;
            }
        }

        /// <summary>Lee y valida la lista 'piezas' (JSON estructurado o texto con JSON).</summary>
        public static List<PiezaPedida> LeerPiezas(JsonElement piezas)
        {
            if (piezas.ValueKind == JsonValueKind.String)
            {
                try { using (var d = JsonDocument.Parse(piezas.GetString())) piezas = d.RootElement.Clone(); }
                catch (JsonException ex) { throw new ArgumentException("El parámetro 'piezas' debe ser JSON válido: " + ex.Message); }
            }
            if (piezas.ValueKind != JsonValueKind.Array)
                throw new ArgumentException("El parámetro 'piezas' debe ser una lista de piezas ([{\"id\":..., \"clase\":..., \"lado\":...}, ...]).");
            int n = piezas.GetArrayLength();
            if (n == 0) throw new ArgumentException("El parámetro 'piezas' debe tener al menos una pieza.");
            if (n > MaximoPiezas) throw new ArgumentException("Un ensamblaje admite como máximo " + MaximoPiezas + " piezas por llamada (llegaron " + n + ").");

            var lista = new List<PiezaPedida>();
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int i = 0;
            foreach (var e in piezas.EnumerateArray())
            {
                string donde = "La pieza " + (i + 1);
                if (e.ValueKind != JsonValueKind.Object) throw new ArgumentException(donde + " debe ser un objeto con 'id', 'clase' y 'lado'.");
                string id = Texto(e, "id");
                if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException(donde + " no tiene 'id' (un nombre corto, único en el ensamblaje, como \"carril_d\").");
                id = id.Trim();
                if (string.Equals(id, Eje, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException(donde + ": 'eje' es un nombre reservado para 'engancha_en'; usa otro 'id'.");
                donde = "La pieza '" + id + "'";
                if (!ids.Add(id)) throw new ArgumentException(donde + ": el id está repetido; cada pieza necesita un 'id' único en todo el ensamblaje.");
                string clase = Texto(e, "clase");
                string pkt = Texto(e, "pkt");
                if (string.IsNullOrWhiteSpace(clase) && string.IsNullOrWhiteSpace(pkt))
                    throw new ArgumentException(donde + " no tiene 'clase' (la de listar_paleta_subensamblajes, como \"Subassembly.BasicLane\") ni 'pkt' (la ruta de un .pkt de Subassembly Composer).");
                string lado = NormalizarLado(Texto(e, "lado"));
                if (lado == null) throw new ArgumentException(donde + ": 'lado' debe ser \"izquierda\" o \"derecha\" (recibido: '" + Texto(e, "lado") + "').");
                string engancha = Texto(e, "engancha_en");
                if (string.IsNullOrWhiteSpace(engancha))
                    engancha = lista.LastOrDefault(p => p.Lado == lado)?.Id ?? Eje;
                else
                {
                    engancha = engancha.Trim();
                    if (string.Equals(engancha, Eje, StringComparison.OrdinalIgnoreCase)) engancha = Eje;
                    else
                    {
                        var madre = lista.FirstOrDefault(p => string.Equals(p.Id, engancha, StringComparison.OrdinalIgnoreCase));
                        if (madre == null)
                            throw new ArgumentException(donde + ": 'engancha_en' debe ser \"eje\" o el id de una pieza anterior de la lista (recibido: '" + engancha + "').");
                        engancha = madre.Id;
                    }
                }
                var pieza = new PiezaPedida { Id = id, Clase = clase?.Trim(), Pkt = string.IsNullOrWhiteSpace(pkt) ? null : pkt.Trim(), Lado = lado, EnganchaEn = engancha };
                string grupo = Texto(e, "grupo");
                if (!string.IsNullOrWhiteSpace(grupo))
                {
                    if (engancha != Eje) throw new ArgumentException(donde + ": 'grupo' solo vale en una pieza que engancha en el eje (la que empieza el grupo).");
                    pieza.Grupo = grupo.Trim();
                }
                if (e.TryGetProperty("punto", out var pt) && pt.ValueKind != JsonValueKind.Null)
                    pieza.Punto = pt.ValueKind == JsonValueKind.String ? pt.GetString() : pt.GetRawText();
                if (e.TryGetProperty("copiar_de", out var cd) && cd.ValueKind != JsonValueKind.Null)
                    pieza.CopiarDe = CopiaDePieza.Leer(cd, donde);
                if (e.TryGetProperty("parametros", out var ps) && ps.ValueKind != JsonValueKind.Null)
                {
                    if (ps.ValueKind != JsonValueKind.Object) throw new ArgumentException(donde + ": 'parametros' debe ser un objeto ({\"Width\": 3.6, ...}).");
                    foreach (var kv in ps.EnumerateObject()) pieza.Parametros[kv.Name] = kv.Value.Clone();
                }
                lista.Add(pieza);
                i++;
            }
            return lista;
        }

        private static string Texto(JsonElement e, string n)
        {
            if (!e.TryGetProperty(n, out var v) || v.ValueKind == JsonValueKind.Null) return null;
            return v.ValueKind == JsonValueKind.String ? v.GetString() : v.GetRawText();
        }

        /// <summary>Clave interna del parámetro pedido por clave o por nombre visible; error con la lista.</summary>
        public static string ResolverParametro(string pedido, IList<(string clave, string nombre)> disponibles)
        {
            string p = (pedido ?? "").Trim();
            foreach (var d in disponibles) if (string.Equals(d.clave, p, StringComparison.OrdinalIgnoreCase)) return d.clave;
            foreach (var d in disponibles) if (!string.IsNullOrEmpty(d.nombre) && string.Equals(d.nombre, p, StringComparison.OrdinalIgnoreCase)) return d.clave;
            throw new ArgumentException("La pieza no tiene el parámetro '" + pedido + "'. Parámetros (clave (nombre visible)): "
                + string.Join(", ", disponibles.Select(d => string.IsNullOrEmpty(d.nombre) ? d.clave : d.clave + " (" + d.nombre + ")")) + ".");
        }

        /// <summary>Convierte el valor pedido al tipo del parámetro. En los de lista acepta el valor o el nombre de la opción.</summary>
        public static object ConvertirValor(JsonElement v, string tipo, IList<OpcionPaleta> opciones)
        {
            string texto = v.ValueKind == JsonValueKind.String ? v.GetString()?.Trim() : v.GetRawText();
            switch (tipo)
            {
                case "double":
                    if (double.TryParse(texto, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) && !double.IsNaN(d) && !double.IsInfinity(d)) return d;
                    throw new ArgumentException("El valor '" + texto + "' no es un número (usa punto decimal, por ejemplo 3.6).");
                case "long":
                    if (opciones != null && opciones.Count > 0)
                    {
                        var o = opciones.FirstOrDefault(x => string.Equals(x.Nombre, texto, StringComparison.OrdinalIgnoreCase));
                        if (o == null && int.TryParse(texto, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)) o = opciones.FirstOrDefault(x => x.Valor == n);
                        if (o != null) return o.Valor;
                        throw new ArgumentException("El valor '" + texto + "' no es una opción válida. Opciones: " + string.Join(", ", opciones.Select(x => x.Nombre + " (" + x.Valor + ")")) + ".");
                    }
                    if (int.TryParse(texto, NumberStyles.Integer, CultureInfo.InvariantCulture, out int l)) return l;
                    throw new ArgumentException("El valor '" + texto + "' no es un número entero.");
                case "bool":
                    if (v.ValueKind == JsonValueKind.True) return true;
                    if (v.ValueKind == JsonValueKind.False) return false;
                    if (bool.TryParse(texto, out bool b)) return b;
                    throw new ArgumentException("El valor '" + texto + "' debe ser true o false.");
                case "string":
                    return v.ValueKind == JsonValueKind.String ? v.GetString() : texto;
                default:
                    throw new ArgumentException("El parámetro es de un tipo que el plugin no sabe escribir (" + tipo + ").");
            }
        }

        /// <summary>Igualdad de valores de parámetro: números con ±0,0001, el resto exacto.</summary>
        public static bool Iguales(object esperado, object leido)
        {
            if (esperado == null || leido == null) return esperado == null && leido == null;
            if (EsNumero(esperado) && EsNumero(leido))
                return Math.Abs(Convert.ToDouble(esperado, CultureInfo.InvariantCulture) - Convert.ToDouble(leido, CultureInfo.InvariantCulture)) <= Tolerancia;
            return Equals(esperado, leido) || string.Equals(Convert.ToString(esperado, CultureInfo.InvariantCulture), Convert.ToString(leido, CultureInfo.InvariantCulture), StringComparison.Ordinal);
        }

        private static bool EsNumero(object o) => o is double || o is float || o is int || o is long || o is short || o is decimal;

        /// <summary>
        /// Punto de la pieza madre en el que está enganchada una pieza: el que tiene el desplazamiento y la cota del origen
        /// de la hija (±'tolerancia'); null si ninguno coincide. Los dos van en el mismo sistema (relativos al ensamblaje).
        /// </summary>
        public static PuntoPieza PuntoEnganchado(IList<PuntoPieza> puntosMadre, double desplazamiento, double cota, double tolerancia = 1e-3)
        {
            if (puntosMadre == null) return null;
            return puntosMadre
                .Where(p => Math.Abs(p.Desplazamiento - desplazamiento) <= tolerancia && Math.Abs(p.Cota - cota) <= tolerancia)
                .OrderBy(p => Math.Abs(p.Desplazamiento - desplazamiento) + Math.Abs(p.Cota - cota))
                .FirstOrDefault();
        }

        /// <summary>
        /// Índice del punto de la pieza madre donde se engancha la siguiente. Con 'punto' (índice o código), ese; sin él,
        /// el de mayor desplazamiento absoluto y, a igualdad (±0,0001), el más alto: el borde exterior superior.
        /// </summary>
        public static int ElegirPuntoEnganche(IList<PuntoPieza> puntos, string punto)
        {
            if (puntos == null || puntos.Count == 0)
                throw new InvalidOperationException("La pieza madre no tiene puntos (Subassembly.Points vacío): no se puede enganchar otra pieza en ella.");
            if (!string.IsNullOrWhiteSpace(punto))
            {
                string p = punto.Trim();
                if (int.TryParse(p, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i))
                {
                    var porIndice = puntos.FirstOrDefault(x => x.Indice == i);
                    if (porIndice != null) return porIndice.Indice;
                }
                var porCodigo = puntos.FirstOrDefault(x => x.Codigos != null && x.Codigos.Any(c => string.Equals(c, p, StringComparison.OrdinalIgnoreCase)));
                if (porCodigo != null) return porCodigo.Indice;
                throw new ArgumentException("La pieza madre no tiene el punto '" + punto + "'. Puntos (índice: códigos): "
                    + string.Join("; ", puntos.Select(x => x.Indice + ": " + (x.Codigos == null || x.Codigos.Length == 0 ? "sin código" : string.Join(", ", x.Codigos)))) + ".");
            }
            double max = puntos.Max(x => Math.Abs(x.Desplazamiento));
            return puntos.Where(x => Math.Abs(Math.Abs(x.Desplazamiento) - max) <= Tolerancia).OrderByDescending(x => x.Cota).First().Indice;
        }
    }
}
