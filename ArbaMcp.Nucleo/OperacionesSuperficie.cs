using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;

namespace ArbaMcp.Nucleo
{
    /// <summary>
    /// 1.30.0: una operación de la definición de una superficie (Surface.Operations), leída y con un tipo en español.
    /// La usan inventario_dibujo (B-14.1), las acciones 'operaciones', 'quitar_operacion' y 'activar_operacion' de
    /// 'superficie' (B-8.3) y 'reemplazar_datos' (B-1.2).
    /// </summary>
    public sealed class OperacionSuperficie
    {
        /// <summary>Posición en la lista de operaciones (desde 0, la de Surface.Operations[i]).</summary>
        public int Indice;
        /// <summary>Clase de la API, por ejemplo SurfaceOperationAddDEMFile.</summary>
        public string Clase;
        /// <summary>Tipo en español (OperacionesSuperficie.Normalizar): dem, archivo_puntos, pegar, rotura, contorno, elevar...</summary>
        public string Tipo;
        /// <summary>SurfaceOperation.Enabled; null si no se pudo leer.</summary>
        public bool? Activa;
        /// <summary>dem y archivo_puntos: el nombre del archivo, sin carpeta (lo que se compara entre dibujos).</summary>
        public string Archivo;
        /// <summary>dem y archivo_puntos: la ruta tal como la guarda Civil 3D.</summary>
        public string Ruta;
        /// <summary>pegar: el nombre de la superficie pegada.</summary>
        public string Superficie;
        /// <summary>elevar: la diferencia de cota (SurfaceOperationRaise.DeltaElevation).</summary>
        public double? Delta;
        /// <summary>Nombre de la operación (contornos y otras que lo tienen).</summary>
        public string Nombre;
        /// <summary>contorno: SurfaceBoundaryType (Outer, Hide, Show...).</summary>
        public string TipoContorno;
        /// <summary>Error al leer la operación (entonces solo se sabe su índice).</summary>
        public string Error;

        public Dictionary<string, object> ComoDiccionario()
        {
            var d = new Dictionary<string, object> { ["indice"] = Indice, ["tipo"] = Tipo, ["clase"] = Clase, ["activa"] = Activa };
            if (Archivo != null) d["archivo"] = Archivo;
            if (Ruta != null) d["ruta"] = Ruta;
            if (Superficie != null) d["superficie"] = Superficie;
            if (Delta.HasValue) d["delta"] = Argumentos.Redondear(Delta.Value);
            if (Nombre != null) d["nombre"] = Nombre;
            if (TipoContorno != null) d["tipo_contorno"] = TipoContorno;
            if (Error != null) d["error"] = Error;
            return d;
        }
    }

    /// <summary>
    /// 1.30.0: lectura de la definición de una superficie sin Civil 3D. El plugin pasa cada objeto de Surface.Operations
    /// (por Count y el indexador: la colección no es enumerable en 2027) y este código lee por reflexión las propiedades
    /// confirmadas en el catálogo de memoria-firma: SurfaceOperation.Enabled, SurfaceOperationAddDEMFile.DEMFileName,
    /// SurfaceOperationAddPointFile.PointFileName, SurfaceOperationPasteSurface.SurfaceId,
    /// SurfaceOperationRaise.DeltaElevation y SurfaceOperationAddBoundary.Name/BoundaryType.
    /// </summary>
    public static class OperacionesSuperficie
    {
        public const string Dem = "dem";
        public const string ArchivoPuntos = "archivo_puntos";
        public const string Pegar = "pegar";
        public const string Contorno = "contorno";
        public const string Elevar = "elevar";

        private static readonly Dictionary<string, string> TiposPorClase = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["SurfaceOperationAddDEMFile"] = Dem,
            ["SurfaceOperationAddPointFile"] = ArchivoPuntos,
            ["SurfaceOperationAddPointGroup"] = "grupo_puntos",
            ["SurfaceOperationPasteSurface"] = Pegar,
            ["SurfaceOperationAddBreakline"] = "rotura",
            ["SurfaceOperationAddBreaklineFromFile"] = "rotura_archivo",
            ["SurfaceOperationAddBoundary"] = Contorno,
            ["SurfaceOperationRaise"] = Elevar,
            ["SurfaceOperationAddContour"] = "curvas_nivel",
            ["SurfaceOperationAddDrawingObject"] = "objetos_dibujo",
            ["SurfaceOperationAddTinFile"] = "archivo_tin",
            ["SurfaceOperationAddXmlFile"] = "archivo_landxml",
            ["SurfaceOperationAddImxFile"] = "archivo_imx",
            ["SurfaceOperationCreatedFromCorridor"] = "desde_corredor",
            ["SurfaceOperationCreateByCropping"] = "recorte",
            ["SurfaceOperationSimplify"] = "simplificar",
            ["SurfaceOperationSmooth"] = "suavizar",
            ["SurfaceOperationMinimizeFlatAreas"] = "minimizar_zonas_planas",
            ["SurfaceOperationTransformBy"] = "transformar"
        };

        /// <summary>
        /// Tipo en español de una clase de operación. Las que no están en la tabla (ediciones de la TIN: AddLine,
        /// DeleteLine, SwapEdge...) quedan con el nombre de la clase sin «SurfaceOperation» (por ejemplo «DeleteLine»).
        /// </summary>
        public static string Normalizar(string clase)
        {
            if (string.IsNullOrWhiteSpace(clase)) return "desconocida";
            if (TiposPorClase.TryGetValue(clase, out string t)) return t;
            return clase.StartsWith("SurfaceOperation", StringComparison.Ordinal) && clase.Length > "SurfaceOperation".Length
                ? clase.Substring("SurfaceOperation".Length) : clase;
        }

        /// <summary>True si la operación carga un archivo que se puede cambiar con reemplazar_datos (DEM o archivo de puntos).</summary>
        public static bool TieneArchivo(OperacionSuperficie op) => op != null && (op.Tipo == Dem || op.Tipo == ArchivoPuntos);

        /// <summary>Nombre del archivo de una ruta (con '\' o '/'), sin lanzar con rutas raras; null si no hay ruta.</summary>
        public static string NombreArchivo(string ruta)
        {
            if (string.IsNullOrWhiteSpace(ruta)) return null;
            string r = ruta.Trim();
            int i = Math.Max(r.LastIndexOf('\\'), r.LastIndexOf('/'));
            return i >= 0 ? r.Substring(i + 1) : r;
        }

        /// <summary>
        /// Lee una operación por reflexión. 'nombreDeId' convierte el valor de SurfaceId (un ObjectId en el plugin) en el
        /// nombre de la superficie pegada. Lo que lanza al leerse se deja vacío; si el objeto es null, solo el error.
        /// </summary>
        public static OperacionSuperficie Leer(object op, int indice, Func<object, string> nombreDeId)
        {
            var r = new OperacionSuperficie { Indice = indice };
            if (op == null) { r.Error = "operación vacía"; r.Tipo = "desconocida"; return r; }
            r.Clase = op.GetType().Name;
            r.Tipo = Normalizar(r.Clase);
            r.Activa = Propiedad(op, "Enabled") as bool?;
            string ruta = Propiedad(op, "DEMFileName") as string ?? Propiedad(op, "PointFileName") as string;
            if (ruta != null) { r.Ruta = ruta; r.Archivo = NombreArchivo(ruta); }
            if (r.Tipo == Pegar)
            {
                object id = Propiedad(op, "SurfaceId");
                if (id != null && nombreDeId != null) { try { r.Superficie = nombreDeId(id); } catch { } }
            }
            if (Propiedad(op, "DeltaElevation") is double delta) r.Delta = delta;
            r.Nombre = Propiedad(op, "Name") as string;
            if (r.Tipo == Contorno) r.TipoContorno = Propiedad(op, "BoundaryType")?.ToString();
            return r;
        }

        private static object Propiedad(object o, string nombre)
        {
            try
            {
                var p = o.GetType().GetProperty(nombre, BindingFlags.Public | BindingFlags.Instance);
                if (p == null || !p.CanRead || p.GetIndexParameters().Length > 0) return null;
                return p.GetValue(o);
            }
            catch { return null; }
        }

        /// <summary>«3: dem 'terreno.tif'» y parecidos, para listas en errores y avisos.</summary>
        public static string Describir(OperacionSuperficie op)
        {
            if (op == null) return null;
            string detalle = op.Archivo ?? op.Superficie ?? op.Nombre ?? (op.Delta.HasValue ? op.Delta.Value.ToString("0.###", CultureInfo.InvariantCulture) : null);
            return op.Indice + ": " + op.Tipo + (detalle == null ? "" : " '" + detalle + "'") + (op.Activa == false ? " (desactivada)" : "") + (op.Error != null ? " (ilegible: " + op.Error + ")" : "");
        }

        /// <summary>
        /// Índice de la operación pedida en 'cual': su índice (desde 0), su tipo si solo hay una de ese tipo, o el nombre de
        /// su archivo, de la superficie pegada o del contorno (sin distinguir mayúsculas). 'filtro' limita las candidatas
        /// (reemplazar_datos: solo DEM y archivos de puntos). Error con la lista si no hay ninguna o hay varias.
        /// </summary>
        public static int Resolver(IList<OperacionSuperficie> ops, string cual, Func<OperacionSuperficie, bool> filtro = null, string queSeBusca = "la operación")
        {
            ops = ops ?? new List<OperacionSuperficie>();
            var candidatas = ops.Where(o => filtro == null || filtro(o)).ToList();
            string c = (cual ?? "").Trim();
            string lista = ops.Count == 0 ? "ninguna" : string.Join("; ", ops.Select(Describir));
            if (c.Length == 0)
            {
                if (candidatas.Count == 1) return candidatas[0].Indice;
                throw new ArgumentException("Indica " + queSeBusca + " por su índice, tipo o nombre de archivo (hay " + candidatas.Count + " posibles). Operaciones de la superficie: " + lista + ".");
            }
            if (int.TryParse(c, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i))
            {
                var porIndice = candidatas.FirstOrDefault(o => o.Indice == i);
                if (porIndice != null) return porIndice.Indice;
                throw new ArgumentException("No hay " + queSeBusca + " con índice " + i + ". Operaciones de la superficie (índice: tipo): " + lista + ".");
            }
            bool Igual(string a) => a != null && string.Equals(a.Trim(), c, StringComparison.OrdinalIgnoreCase);
            var encontradas = candidatas.Where(o => Igual(o.Archivo) || Igual(o.Ruta) || Igual(o.Superficie) || Igual(o.Nombre)).ToList();
            if (encontradas.Count == 0) encontradas = candidatas.Where(o => Igual(o.Tipo) || Igual(o.Clase)).ToList();
            if (encontradas.Count == 1) return encontradas[0].Indice;
            if (encontradas.Count == 0)
                throw new ArgumentException("No hay " + queSeBusca + " '" + cual + "'. Operaciones de la superficie (índice: tipo): " + lista + ".");
            throw new ArgumentException("'" + cual + "' coincide con " + encontradas.Count + " operaciones (" + string.Join("; ", encontradas.Select(Describir)) + "): indica el índice.");
        }

        /// <summary>
        /// Lista prevista tras quitar la operación 'indice': las demás, con sus índices corridos (lo que debe dar la relectura).
        /// </summary>
        public static List<OperacionSuperficie> SinOperacion(IList<OperacionSuperficie> ops, int indice)
        {
            var l = new List<OperacionSuperficie>();
            foreach (var o in ops.Where(x => x.Indice != indice))
                l.Add(new OperacionSuperficie
                {
                    Indice = l.Count, Clase = o.Clase, Tipo = o.Tipo, Activa = o.Activa, Archivo = o.Archivo, Ruta = o.Ruta,
                    Superficie = o.Superficie, Delta = o.Delta, Nombre = o.Nombre, TipoContorno = o.TipoContorno, Error = o.Error
                });
            return l;
        }

        /// <summary>Tipos de la lista en orden («dem, pegar, contorno»): lo que se compara antes y después de una acción.</summary>
        public static string Firma(IEnumerable<OperacionSuperficie> ops)
            => string.Join(", ", (ops ?? Enumerable.Empty<OperacionSuperficie>()).Select(o => o.Tipo + (o.Activa == false ? "(off)" : "")));
    }
}
