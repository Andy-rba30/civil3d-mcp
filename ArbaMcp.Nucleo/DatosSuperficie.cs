using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace ArbaMcp.Nucleo
{
    /// <summary>Lo comprobado de un archivo de datos de superficie (DEM o archivo de puntos) antes de tocar el dibujo.</summary>
    public sealed class ArchivoDatos
    {
        /// <summary>Ruta completa (Path.GetFullPath), la que se pasa a Civil 3D.</summary>
        public string Ruta;
        /// <summary>Nombre del archivo, sin carpeta.</summary>
        public string Nombre;
        /// <summary>Extensión en minúsculas, con el punto (".tif"); "" si no tiene.</summary>
        public string Extension;
        public long Bytes;
        /// <summary>Aviso si la extensión no es una conocida para ese tipo de operación (no es un error); null si lo es.</summary>
        public string Aviso;

        public Dictionary<string, object> ComoDiccionario() => new Dictionary<string, object>
        {
            ["ruta"] = Ruta, ["nombre"] = Nombre, ["extension"] = Extension, ["bytes"] = Bytes,
            ["megabytes"] = Math.Round(Bytes / 1048576.0, 2)
        };
    }

    /// <summary>Sobrecarga de SurfaceDefinitionDEMFiles.AddDEMFile que corresponde a los parámetros pedidos.</summary>
    public enum SobrecargaDem
    {
        /// <summary>AddDEMFile(filename)</summary>
        SoloArchivo,
        /// <summary>AddDEMFile(filename, useCustomNullElevation, customeNullElevation)</summary>
        CotaNula,
        /// <summary>AddDEMFile(filename, coordinateSystemCode, useCustomNullElevation, customeNullElevation)</summary>
        SistemaCoordenadas
    }

    /// <summary>
    /// 1.26.0 (B-1.1, B-1.2, B-8.2 y B-8.3): lo que se decide sin Civil 3D en las acciones dem, reemplazar_datos, elevar,
    /// quitar_operacion y activar_operacion de la herramienta 'superficie': el archivo (existe, tamaño, extensión), la
    /// sobrecarga de AddDEMFile, el método de reemplazo, cuántas veces subir la operación añadida, el delta de elevar y la
    /// comprobación de las cotas tras elevar.
    /// </summary>
    public static class DatosSuperficie
    {
        /// <summary>Método de reemplazar_datos: escribir el nombre del archivo en la operación (por defecto).</summary>
        public const string MetodoNombre = "nombre";
        /// <summary>Método de reemplazar_datos: quitar la operación, añadirla con el archivo nuevo y devolverla a su índice.</summary>
        public const string MetodoQuitarYAnadir = "quitar_y_anadir";

        /// <summary>Tolerancia de la comprobación de cotas de elevar (m).</summary>
        public const double ToleranciaCotas = 0.001;

        /// <summary>
        /// Extensiones de DEM que admite Civil 3D según su ayuda (GeoTIFF, USGS DEM, ESRI ASCII, binaria y de coma
        /// flotante, DTED). Por verificar en la 2027: una extensión fuera de la lista solo produce un aviso.
        /// </summary>
        public static readonly string[] ExtensionesDem = { ".tif", ".tiff", ".dem", ".asc", ".adf", ".flt", ".dt0", ".dt1", ".dt2" };

        /// <summary>Extensiones habituales de los archivos de puntos de texto (PENZD, ENZ...). Fuera de la lista, solo aviso.</summary>
        public static readonly string[] ExtensionesPuntos = { ".txt", ".csv", ".xyz", ".pnt", ".pts", ".nez", ".prn" };

        /// <summary>
        /// Comprueba el archivo pedido para una operación de tipo 'tipo' (OperacionesSuperficie.Dem o ArchivoPuntos): ruta
        /// completa, que exista, que no sea una carpeta y que no esté vacío (lanza ArgumentException si no). Si la extensión
        /// no es una conocida para ese tipo, deja un aviso y sigue.
        /// </summary>
        public static ArchivoDatos Comprobar(string ruta, string tipo)
        {
            string r = (ruta ?? "").Trim().Trim('"').Trim();
            if (r.Length == 0) throw new ArgumentException("Falta el parámetro obligatorio 'archivo': la ruta completa, en la PC de Civil 3D, del " + Que(tipo) + ".");
            if (!Path.IsPathRooted(r))
                throw new ArgumentException("'archivo' debe ser la ruta completa, en la PC de Civil 3D, del " + Que(tipo) + " (por ejemplo C:\\Proyectos\\" + (tipo == OperacionesSuperficie.ArchivoPuntos ? "puntos.csv" : "terreno.tif") + "); se recibió '" + ruta + "'.");
            string completa;
            try { completa = Path.GetFullPath(r); }
            catch (Exception ex) { throw new ArgumentException("La ruta '" + ruta + "' no es válida: " + ex.Message); }
            if (Directory.Exists(completa)) throw new ArgumentException("'" + completa + "' es una carpeta: indica el archivo del " + Que(tipo) + ".");
            if (!File.Exists(completa)) throw new ArgumentException("No existe el archivo '" + completa + "' en la PC de Civil 3D. Comprueba la ruta (la que ve Civil 3D, no la del agente).");
            var fi = new FileInfo(completa);
            if (fi.Length == 0) throw new ArgumentException("El archivo '" + completa + "' está vacío (0 bytes).");
            var info = new ArchivoDatos { Ruta = completa, Nombre = fi.Name, Extension = (fi.Extension ?? "").ToLowerInvariant(), Bytes = fi.Length };
            var conocidas = tipo == OperacionesSuperficie.ArchivoPuntos ? ExtensionesPuntos : ExtensionesDem;
            if (!conocidas.Contains(info.Extension))
                info.Aviso = "La extensión '" + (info.Extension.Length == 0 ? "(ninguna)" : info.Extension) + "' no es una de las conocidas para un " + Que(tipo) + " ("
                    + string.Join(", ", conocidas) + "). Se intenta igual; si Civil 3D no lo lee, la superficie no ganará puntos.";
            return info;
        }

        private static string Que(string tipo) => tipo == OperacionesSuperficie.ArchivoPuntos ? "archivo de puntos" : "archivo DEM";

        /// <summary>
        /// Sobrecarga de AddDEMFile: con sistema de coordenadas, la de cuatro argumentos (con o sin cota nula); solo con cota
        /// nula, la de tres; sin ninguno, la de uno. La cota nula debe ser finita.
        /// </summary>
        public static SobrecargaDem ElegirSobrecargaDem(string sistemaCoordenadas, double? cotaNula)
        {
            if (cotaNula.HasValue && (double.IsNaN(cotaNula.Value) || double.IsInfinity(cotaNula.Value)))
                throw new ArgumentException("'cota_nula' debe ser un número finito (la cota que el DEM usa para «sin dato», por ejemplo -9999).");
            if (!string.IsNullOrWhiteSpace(sistemaCoordenadas)) return SobrecargaDem.SistemaCoordenadas;
            return cotaNula.HasValue ? SobrecargaDem.CotaNula : SobrecargaDem.SoloArchivo;
        }

        /// <summary>Método de reemplazar_datos: nombre (por defecto) o quitar_y_anadir; error con los dos si es otro.</summary>
        public static string Metodo(string metodo)
        {
            string m = (metodo ?? "").Trim().ToLowerInvariant().Replace(' ', '_').Replace('ñ', 'n');
            switch (m)
            {
                case "": case MetodoNombre: case "ruta": case "renombrar": return MetodoNombre;
                case MetodoQuitarYAnadir: case "quitar_anadir": case "recrear_operacion": return MetodoQuitarYAnadir;
                default: throw new ArgumentException("'metodo' debe ser 'nombre' (por defecto: cambia el archivo de la operación) o 'quitar_y_anadir' (quita la operación y la añade con el archivo nuevo en el mismo índice); se recibió '" + metodo + "'.");
            }
        }

        /// <summary>Ruta para comparar: sin comillas ni espacios en los extremos y con '\' como separador. Null si no hay ruta.</summary>
        public static string NormalizarRuta(string ruta)
        {
            if (string.IsNullOrWhiteSpace(ruta)) return null;
            return ruta.Trim().Trim('"').Trim().Replace('/', '\\');
        }

        /// <summary>True si las dos rutas son la misma (NormalizarRuta, sin distinguir mayúsculas, como en Windows).</summary>
        public static bool MismaRuta(string a, string b)
        {
            string na = NormalizarRuta(a), nb = NormalizarRuta(b);
            return na != null && nb != null && string.Equals(na, nb, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// reemplazar_datos con quitar_y_anadir: la operación añadida queda la última de 'total' (ya contada) y hay que
        /// subirla (SurfaceOperation.MoveUp) hasta 'indice', el que tenía la quitada: total − 1 − indice veces.
        /// </summary>
        public static int SubidasParaVolver(int total, int indice)
        {
            if (total < 1 || indice < 0 || indice >= total)
                throw new ArgumentException("Índice " + indice + " fuera de la definición (" + total + " operaciones).");
            return total - 1 - indice;
        }

        /// <summary>Texto que se añade al error de reemplazar_datos con metodo=nombre cuando la operación sigue con el archivo viejo.</summary>
        public static string PropuestaQuitarYAnadir(int indice, string rutaLeida, string rutaPedida)
            => "La operación " + indice + " sigue con el archivo '" + (rutaLeida ?? "(ilegible)") + "' después de escribir '" + rutaPedida
             + "' en su nombre: Civil 3D no aceptó el cambio de nombre. Repite con metodo=quitar_y_anadir (quita la operación, la añade con el archivo nuevo y la devuelve a su índice; la superficie sigue siendo el mismo objeto). No se reintenta.";

        /// <summary>'delta' de elevar: obligatorio, finito y distinto de 0 (positivo sube, negativo baja).</summary>
        public static double LeerDelta(double? delta)
        {
            if (!delta.HasValue) throw new ArgumentException("Falta el parámetro obligatorio 'delta': cuántos metros sube la superficie (negativo, baja; por ejemplo -0.08).");
            double d = delta.Value;
            if (double.IsNaN(d) || double.IsInfinity(d)) throw new ArgumentException("'delta' debe ser un número finito.");
            if (Math.Abs(d) < 1e-9) throw new ArgumentException("'delta' debe ser distinto de 0 (positivo sube la superficie, negativo la baja).");
            return d;
        }

        /// <summary>
        /// True si la cota mínima y la máxima de la superficie se desplazaron 'delta' (± tolerancia, 0,001 m por defecto).
        /// False si falta alguna cota o no es finita.
        /// </summary>
        public static bool CotasDesplazadas(double? minAntes, double? maxAntes, double? minDespues, double? maxDespues, double delta, double tolerancia = ToleranciaCotas)
        {
            if (!Finito(minAntes) || !Finito(maxAntes) || !Finito(minDespues) || !Finito(maxDespues)) return false;
            return Math.Abs(minDespues.Value - minAntes.Value - delta) <= tolerancia && Math.Abs(maxDespues.Value - maxAntes.Value - delta) <= tolerancia;
        }

        private static bool Finito(double? v) => v.HasValue && !double.IsNaN(v.Value) && !double.IsInfinity(v.Value);

        /// <summary>
        /// quitar_operacion y activar_operacion con activa=false: lanza si la operación no se debe quitar ni desactivar. La de
        /// una superficie de corredor («desde_corredor») es la que la une al corredor: sin ella la superficie deja de serlo.
        /// </summary>
        public static void ComprobarQuitable(OperacionSuperficie op, bool desactivar = false)
        {
            if (op == null) throw new ArgumentException("No hay operación que " + (desactivar ? "desactivar." : "quitar."));
            if (op.Tipo == "desde_corredor")
                throw new ArgumentException("La operación " + op.Indice + " es la que une la superficie a su corredor (SurfaceOperationCreatedFromCorridor): no se "
                    + (desactivar ? "desactiva" : "quita") + ". Para cambiar una superficie de corredor usa las herramientas de corredor.");
        }

        /// <summary>Aviso de quitar_operacion cuando la operación aportaba datos a la superficie (puntos, otra superficie); null si no.</summary>
        public static string AvisoQuitar(OperacionSuperficie op)
        {
            if (op == null) return null;
            switch (op.Tipo)
            {
                case OperacionesSuperficie.Dem:
                case OperacionesSuperficie.ArchivoPuntos:
                case "grupo_puntos":
                case OperacionesSuperficie.Pegar:
                case "curvas_nivel":
                case "objetos_dibujo":
                    return "La operación quitada (" + OperacionesSuperficie.Describir(op) + ") aportaba datos: la superficie pierde los puntos que venían de ella. Comprueba la extensión con extension_superficie.";
                default:
                    return null;
            }
        }

        /// <summary>Texto del delta para las respuestas («+0.25 m», «-0.08 m»).</summary>
        public static string TextoDelta(double delta) => (delta > 0 ? "+" : "") + delta.ToString("0.###", CultureInfo.InvariantCulture) + " m";
    }
}
