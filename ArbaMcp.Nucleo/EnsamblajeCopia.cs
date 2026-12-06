using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace ArbaMcp.Nucleo
{
    /// <summary>
    /// 1.25.0 (A3, P§6 bis): 'copiar_de' de una pieza de crear_ensamblaje. Al copiar a mano los parámetros de un ensamblaje
    /// existente se perdieron los de lista por lado (UseSuperelevation = LeftLO/RightLO del carril, UseSuperelevationSlope de
    /// la berma) y los carriles quedaron sin peralte. Con copiar_de: {ensamblaje, pieza} se copian todos los parámetros de la
    /// pieza de origen y, si el lado cambia, las opciones de peralte se pasan al otro lado (LeftLO → RightLO).
    /// </summary>
    public sealed class CopiaDePieza
    {
        public string Ensamblaje, Pieza;
        /// <summary>Validación de la 1.25.0 (F8): grupo de la pieza de origen (AssemblyGroup.Name), opcional; hace falta si el
        /// ensamblaje tiene dos piezas con ese nombre (por ejemplo los dos LaneSuperelevationAOR).</summary>
        public string Grupo;

        public static CopiaDePieza Leer(JsonElement e, string donde)
        {
            if (e.ValueKind != JsonValueKind.Object)
                throw new ArgumentException(donde + ": 'copiar_de' debe ser {\"ensamblaje\": \"...\", \"pieza\": \"...\"} (los nombres de listar_ensamblajes).");
            string asm = e.TryGetProperty("ensamblaje", out var a) && a.ValueKind == JsonValueKind.String ? a.GetString()?.Trim() : null;
            string pieza = e.TryGetProperty("pieza", out var p) && p.ValueKind == JsonValueKind.String ? p.GetString()?.Trim() : null;
            if (string.IsNullOrWhiteSpace(asm) || string.IsNullOrWhiteSpace(pieza))
                throw new ArgumentException(donde + ": 'copiar_de' necesita 'ensamblaje' y 'pieza' (el nombre del subensamblaje, como lo da listar_ensamblajes).");
            string grupo = e.TryGetProperty("grupo", out var g) && g.ValueKind == JsonValueKind.String ? g.GetString()?.Trim() : null;
            return new CopiaDePieza { Ensamblaje = asm, Pieza = pieza, Grupo = string.IsNullOrWhiteSpace(grupo) ? null : grupo };
        }

        /// <summary>
        /// Validación de la 1.25.0 (F8): índice de la pieza de origen entre las del ensamblaje (grupo, nombre), en su orden.
        /// Con 'grupo', la de ese grupo; sin él, la única con ese nombre: si hay varias, error que pide el grupo (antes se
        /// tomaba la primera, la del lado derecho, y se ignoraba 'grupo'). Error con las piezas si no existe.
        /// </summary>
        public int Elegir(IList<(string grupo, string nombre)> piezas, string id)
        {
            string Lista() => string.Join(", ", piezas.Select(x => x.nombre + " (grupo '" + x.grupo + "')"));
            var mismas = Enumerable.Range(0, piezas.Count).Where(i => string.Equals(piezas[i].nombre, Pieza, StringComparison.OrdinalIgnoreCase)).ToList();
            if (mismas.Count == 0)
                throw new ArgumentException("Pieza '" + id + "', copiar_de: el ensamblaje '" + Ensamblaje + "' no tiene la pieza '" + Pieza + "'. Piezas: " + Lista() + ". Usa listar_ensamblajes.");
            if (Grupo != null)
            {
                var delGrupo = mismas.Where(i => string.Equals(piezas[i].grupo, Grupo, StringComparison.OrdinalIgnoreCase)).ToList();
                if (delGrupo.Count == 0)
                    throw new ArgumentException("Pieza '" + id + "', copiar_de: el ensamblaje '" + Ensamblaje + "' no tiene la pieza '" + Pieza + "' en el grupo '" + Grupo + "'. Piezas: " + Lista() + ".");
                return delGrupo[0];
            }
            if (mismas.Count > 1)
                throw new ArgumentException("Pieza '" + id + "', copiar_de: el ensamblaje '" + Ensamblaje + "' tiene " + mismas.Count + " piezas llamadas '" + Pieza + "' (en los grupos "
                    + string.Join(", ", mismas.Select(i => "'" + piezas[i].grupo + "'")) + "): di cuál con \"grupo\" en copiar_de, por ejemplo {\"ensamblaje\": \"" + Ensamblaje + "\", \"pieza\": \"" + Pieza + "\", \"grupo\": \"" + piezas[mismas[0]].grupo + "\"}.");
            return mismas[0];
        }
    }

    public static class EnsamblajeCopia
    {
        /// <summary>
        /// Opción de un parámetro de lista de peralte para el lado de destino: en las claves de peralte (las que contienen
        /// «Superelevation»), «Left…» pasa a «Right…» y al revés si el lado cambia. Lo demás queda igual.
        /// </summary>
        public static string EspejarOpcion(string clave, string opcion, string ladoOrigen, string ladoDestino)
        {
            if (string.IsNullOrEmpty(opcion) || (clave ?? "").IndexOf("Superelevation", StringComparison.OrdinalIgnoreCase) < 0) return opcion;
            if (string.Equals(ladoOrigen, ladoDestino, StringComparison.OrdinalIgnoreCase) || ladoOrigen == null || ladoDestino == null) return opcion;
            if (opcion.StartsWith("Left", StringComparison.OrdinalIgnoreCase)) return "Right" + opcion.Substring(4);
            if (opcion.StartsWith("Right", StringComparison.OrdinalIgnoreCase)) return "Left" + opcion.Substring(5);
            return opcion;
        }

        /// <summary>True si la clave es de peralte y la opción depende del lado (Left…/Right…).</summary>
        public static bool DependeDelLado(string clave, string opcion)
            => (clave ?? "").IndexOf("Superelevation", StringComparison.OrdinalIgnoreCase) >= 0
               && ((opcion ?? "").StartsWith("Left", StringComparison.OrdinalIgnoreCase) || (opcion ?? "").StartsWith("Right", StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Aviso cuando un LaneSuperelevationAOR queda con UseSuperelevation por defecto (ni pedido ni copiado): con la
        /// opción por defecto de la paleta el carril puede no seguir el peralte del lado que toca. Null si no aplica.
        /// </summary>
        public static string AvisoPeraltePorDefecto(PiezaPedida p, PiezaPaleta pp)
        {
            if (p == null || p.CopiarDe != null) return null;
            if ((p.Clase ?? "").IndexOf("LaneSuperelevationAOR", StringComparison.OrdinalIgnoreCase) < 0) return null;
            if (p.Parametros.Keys.Any(k => string.Equals(k, CarrilesPeralte.ClaveUsarPeralte, StringComparison.OrdinalIgnoreCase))) return null;
            var par = pp?.Parametros.FirstOrDefault(x => string.Equals(x.Clave, CarrilesPeralte.ClaveUsarPeralte, StringComparison.OrdinalIgnoreCase));
            string def = par?.PorDefecto == null ? "el de la paleta"
                : par.Opciones.FirstOrDefault(o => Equals((object)o.Valor, par.PorDefecto))?.Nombre ?? par.PorDefecto.ToString();
            string sugerida = p.Lado == "izquierda" ? "LeftLO" : "RightLO";
            return "La pieza '" + p.Id + "' (" + p.Clase + ", " + p.Lado + ") queda con " + CarrilesPeralte.ClaveUsarPeralte + " por defecto (" + def
                + "): comprueba que sigue el peralte del lado que toca; por ejemplo \"parametros\": {\"" + CarrilesPeralte.ClaveUsarPeralte + "\": \"" + sugerida
                + "\"}, o copia la pieza de un ensamblaje bueno con 'copiar_de'.";
        }

        /// <summary>
        /// Validación final de la 1.25.0 (30/11/2026): copiar_de copiaba también los parámetros internos de la pieza de
        /// origen (PaletaSubensamblajes.ParametrosInternos: Side y Version). Con la pieza izquierda como origen y 'lado' derecha, la
        /// pieza nueva quedaba a la izquierda («carril_d: lado izquierda (se pidió derecha)»). El lado lo manda 'lado'.
        /// </summary>
        public static bool SeCopia(string clave)
            => !string.IsNullOrEmpty(clave) && !PaletaSubensamblajes.ParametrosInternos.Contains(clave, StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Validación de la 1.25.0 (F7): error de la construcción del ensamblaje fuera de una pieza (crearlo, releerlo) o de
        /// un paso sin nombre. Si alguna pieza es LinkVertical o el error es «current state of the object», propone el PKT.
        /// Auditoría (H5): la causa de F7 no está confirmada, así que el mensaje dice «puede que», no lo afirma.
        /// </summary>
        public static string MensajeFalloEnsamblaje(string paso, string error, IEnumerable<string> clases)
        {
            string m = "El ensamblaje falló al " + paso + ": " + error + ".";
            var vertical = (clases ?? Enumerable.Empty<string>()).FirstOrDefault(c => (c ?? "").IndexOf("LinkVertical", StringComparison.OrdinalIgnoreCase) >= 0);
            bool estado = (error ?? "").IndexOf("current state of the object", StringComparison.OrdinalIgnoreCase) >= 0;
            if (vertical != null || estado)
                m += " Puede que Civil 3D no deje insertar " + (vertical != null ? "Subassembly.LinkVertical" : "alguna pieza de la paleta") + " desde la API. Si es así, usa en su lugar una pieza PKT de Subassembly Composer con un enlace vertical: genérala con generar_pkt (un punto P2 con dx 0 y dy la altura, y un enlace de P1 a P2) y pásala con 'pkt' en esa pieza.";
            return m + " Nada queda escrito.";
        }

        /// <summary>
        /// Error de un paso de la construcción de una pieza (importar, lado, parámetros, enganche) con el paso y la llamada.
        /// 1.25.0 (A3): Subassembly.LinkVertical falla en obra con «Operation is not valid due to the current state of the
        /// object» aunque esté sola; el mensaje dice en qué paso y propone un PKT de Subassembly Composer con un enlace vertical.
        /// </summary>
        public static string MensajeFalloPieza(string id, string clase, string paso, string error)
        {
            string m = "La pieza '" + id + "' (" + clase + ") falló al " + paso + ": " + error + ".";
            bool vertical = (clase ?? "").IndexOf("LinkVertical", StringComparison.OrdinalIgnoreCase) >= 0;
            bool estado = (error ?? "").IndexOf("current state of the object", StringComparison.OrdinalIgnoreCase) >= 0;
            if (vertical || estado)
                m += " Civil 3D no deja insertar esta pieza de la paleta desde la API" + (vertical ? " (Subassembly.LinkVertical falla así incluso sola, obra del 29/11/2026)" : "")
                   + ". Usa en su lugar una pieza PKT de Subassembly Composer con un enlace vertical: genérala con generar_pkt (un punto P2 con dx 0 y dy la altura, y un enlace de P1 a P2) y pásala con 'pkt' en esta pieza.";
            return m + " Nada queda escrito.";
        }
    }
}
