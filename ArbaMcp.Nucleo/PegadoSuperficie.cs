using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace ArbaMcp.Nucleo
{
    /// <summary>
    /// 1.25.0 (bloque A1, P§6 ter): cómo sabe pegar_superficie (y la acción 'pegar' de 'superficie') que una superficie
    /// ya está pegada en otra. Hasta la 1.24.1 solo miraba una operación cuyo tipo tuviera «Paste» y una propiedad
    /// 'SurfaceId', 'PastedSurfaceId' o 'PasteSurfaceId' igual al origen; en obra (29/11/2026) la superficie sí quedaba
    /// pegada (cota_superficie lo confirmó) y la herramienta respondía «origen_pegado: se pidió True y tiene False».
    /// Ahora se lee cada operación entera (todas sus propiedades de tipo ObjectId y de texto) y cuenta como pegado del
    /// origen si alguna propiedad de id coincide con el id del origen o alguna de texto con su nombre. Si las operaciones
    /// se leen pero ninguna se reconoce, el número de operaciones antes y después decide (una más tras PasteSurface), con
    /// un aviso. Pura lógica: el plugin le pasa lo leído con reflexión.
    /// </summary>
    public static class PegadoSuperficie
    {
        /// <summary>Lo leído de una operación de la superficie: el tipo, los ids (como texto) y los textos de sus propiedades.</summary>
        public sealed class Operacion
        {
            public string Tipo;
            public Dictionary<string, string> Ids = new Dictionary<string, string>();
            public Dictionary<string, string> Textos = new Dictionary<string, string>();
        }

        /// <summary>True si el tipo de la operación es un pegado («SurfaceOperationPasteSurface» y parecidos).</summary>
        public static bool EsPegado(string tipo) => (tipo ?? "").IndexOf("Paste", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>True si la operación nombra el origen: un id igual a 'idOrigen' o un texto igual a 'nombreOrigen'.</summary>
        public static bool NombraOrigen(Operacion op, string idOrigen, string nombreOrigen)
        {
            if (op == null) return false;
            if (!string.IsNullOrEmpty(idOrigen) && op.Ids.Values.Any(v => string.Equals(v, idOrigen, StringComparison.OrdinalIgnoreCase))) return true;
            if (!string.IsNullOrWhiteSpace(nombreOrigen) && op.Textos.Values.Any(v => string.Equals((v ?? "").Trim(), nombreOrigen.Trim(), StringComparison.OrdinalIgnoreCase))) return true;
            return false;
        }

        /// <summary>
        /// True si alguna operación es el pegado del origen. Primero las de tipo «Paste»; si ninguna lo nombra, cualquier
        /// operación que lo nombre (por si la colección devuelve el tipo base, SurfaceOperation).
        /// </summary>
        public static bool EstaPegada(IEnumerable<Operacion> operaciones, string idOrigen, string nombreOrigen)
        {
            var l = (operaciones ?? Enumerable.Empty<Operacion>()).Where(o => o != null).ToList();
            // Por nombre solo cuentan las operaciones de pegado (una de otro tipo con ese texto sería un falso positivo); por id, cualquiera
            return l.Where(o => EsPegado(o.Tipo)).Any(o => NombraOrigen(o, idOrigen, nombreOrigen))
                || l.Any(o => NombraOrigen(o, idOrigen, null));
        }

        /// <summary>
        /// Decisión tras pegar: 'reconocido' si una operación nombra el origen; si no, una operación más que antes (o un
        /// pegado más) también cuenta, con 'aviso'. Devuelve null en 'pegada' si no se puede saber (operaciones ilegibles).
        /// </summary>
        public static (bool? pegada, string aviso) Decidir(bool legibles, bool reconocido, int nAntes, int nDespues, int pegadosAntes, int pegadosDespues)
        {
            if (!legibles) return (null, "La API no permite leer las operaciones de la superficie; no se verifica el pegado. Compruébalo con cota_superficie en un punto del origen.");
            if (reconocido) return (true, null);
            if (pegadosDespues > pegadosAntes || nDespues > nAntes)
                return (true, "Se reconoce el pegado porque la superficie tiene una operación más que antes (" + nAntes + " → " + nDespues + "), pero ninguna propiedad de la operación nombra el origen. Compruébalo con cota_superficie en un punto del origen.");
            return (false, null);
        }

        /// <summary>
        /// Lee por reflexión una operación de la API: tipo, propiedades de tipo 'tipoId' (ObjectId en el plugin; se guardan
        /// con 'textoId', normalmente el handle) y propiedades de texto. Lo que lanza al leerse se ignora.
        /// </summary>
        public static Operacion Leer(object op, Type tipoId, Func<object, string> textoId)
        {
            var r = new Operacion { Tipo = op?.GetType().Name };
            if (op == null) return r;
            foreach (var p in op.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!p.CanRead || p.GetIndexParameters().Length > 0) continue;
                object v;
                try { v = p.GetValue(op); } catch { continue; }
                if (v == null) continue;
                if (tipoId != null && tipoId.IsInstanceOfType(v)) { try { r.Ids[p.Name] = textoId(v); } catch { } }
                else if (v is string s) r.Textos[p.Name] = s;
            }
            return r;
        }

        /// <summary>Resumen de una operación para el diagnóstico de la respuesta: «Tipo (Prop=valor, ...)».</summary>
        public static string Resumen(Operacion op)
            => op == null ? null : op.Tipo + " (" + string.Join(", ", op.Ids.Select(kv => kv.Key + "=" + kv.Value).Concat(op.Textos.Select(kv => kv.Key + "='" + kv.Value + "'"))) + ")";
    }
}
