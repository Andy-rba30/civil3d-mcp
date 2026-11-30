using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ArbaMcp.Nucleo
{
    /// <summary>Tipo de contorno de una TIN: el valor de SurfaceBoundaryType y su texto.</summary>
    public sealed class TipoContorno
    {
        public string Api, Texto;
    }

    /// <summary>
    /// 1.25.0 (bloque C): acciones de la herramienta 'superficie' y lo que se decide sin Civil 3D (nombres de acción, tipos
    /// de contorno de una TIN y de una superficie de corredor, el contorno que se quita).
    /// </summary>
    public static class SuperficieAcciones
    {
        public const string Crear = "crear", Pegar = "pegar", Rotura = "rotura", Contorno = "contorno", QuitarContorno = "quitar_contorno";
        public static readonly string[] Acciones = { Crear, Pegar, Rotura, Contorno, QuitarContorno };

        public static string Normalizar(string accion)
        {
            string a = (accion ?? "").Trim().ToLowerInvariant().Replace(' ', '_');
            if (a == "rotura_linea" || a == "lineas_rotura" || a == "linea_rotura") a = Rotura;
            if (a == "quitar" || a == "borrar_contorno") a = QuitarContorno;
            if (!Acciones.Contains(a)) throw new ArgumentException("accion '" + accion + "' no existe. Acciones de superficie: " + string.Join(", ", Acciones) + ".");
            return a;
        }

        /// <summary>exterior (por defecto) → Outer, ocultar → Hide, mostrar → Show (SurfaceBoundaryType).</summary>
        public static TipoContorno TipoContornoTin(string tipo)
        {
            switch ((tipo ?? "exterior").Trim().ToLowerInvariant())
            {
                case "": case "exterior": case "outer": case "envolvente": return new TipoContorno { Api = "Outer", Texto = "exterior" };
                case "ocultar": case "hide": case "interior": return new TipoContorno { Api = "Hide", Texto = "de ocultar" };
                case "mostrar": case "show": return new TipoContorno { Api = "Show", Texto = "de mostrar" };
                default: throw new ArgumentException("El tipo de contorno de una TIN debe ser 'exterior', 'ocultar' o 'mostrar' (recibido: '" + tipo + "').");
            }
        }

        /// <summary>Tipos de contorno de una superficie de corredor (los de agregar_contorno_superficie_corredor), con extension_corredor como alias del automático.</summary>
        public static string TipoContornoCorredor(string tipo)
        {
            switch ((tipo ?? "extension_corredor").Trim().ToLowerInvariant())
            {
                case "": case "extension_corredor": case "extension": case "talud_automatico": return "talud_automatico";
                case "talud_por_linea_base": return "talud_por_linea_base";
                case "exterior_poligono": case "poligono": case "exterior": return "exterior_poligono";
                default: throw new ArgumentException("El tipo de contorno de una superficie de corredor debe ser 'extension_corredor', 'talud_por_linea_base' o 'exterior_poligono' (recibido: '" + tipo + "').");
            }
        }

        /// <summary>Índice del contorno por su índice («0») o por su nombre (el texto antes de « [»); error con la lista.</summary>
        public static int IndiceContorno(IList<string> contornos, string cual)
        {
            string c = (cual ?? "").Trim();
            if (int.TryParse(c, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i) && i >= 0 && i < contornos.Count) return i;
            for (int k = 0; k < contornos.Count; k++)
            {
                string n = contornos[k]; int p = n.IndexOf(" [", StringComparison.Ordinal);
                if (string.Equals(p >= 0 ? n.Substring(0, p) : n, c, StringComparison.OrdinalIgnoreCase)) return k;
            }
            throw new ArgumentException("La superficie no tiene el contorno '" + cual + "'. Contornos (índice: nombre): "
                + (contornos.Count == 0 ? "ninguno" : string.Join(", ", contornos.Select((x, k) => k + ": " + x))) + ".");
        }
    }
}
