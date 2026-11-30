using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ArbaMcp.Nucleo
{
    /// <summary>
    /// 1.25.0 (bloque A4, P§4): bordes de calzada que se pueden actualizar.
    ///  - Margen en los extremos del eje: si la transición de entrada empieza en la progresiva inicial del eje (o la de
    ///    salida acaba en la final), Civil 3D funde el ensanchamiento con la primera región, no hay transición de entrada y
    ///    la de salida queda en 0 m: un escalón en el PT (obra, 29/11/2026: ramal con el PC en 0+030,67 y 30,67 m de
    ///    transición). Se deja un margen de MargenExtremo y se avisa.
    ///  - Parámetros guardados en el borde (Alignment.Description): con qué se creó (desplazamiento, ensanchamientos, datos
    ///    de la norma) y la firma del eje y de su peralte en ese momento. listar_bordes_calzada marca como desactualizado el
    ///    borde cuyo eje o peralte cambió después; la acción 'actualizar' del puente los rehace con los mismos datos.
    /// </summary>
    public static class BordesMetadatos
    {
        /// <summary>Margen (m) entre el extremo del eje y el principio de la transición de entrada o el final de la de salida.</summary>
        public const double MargenExtremo = 1.0;
        /// <summary>Marca del principio de la descripción del borde.</summary>
        public const string Marca = "[MCP crear_bordes_calzada] ";

        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>
        /// Recorta la transición de los ensanchamientos que empiezan (o acaban) a menos de MargenExtremo del extremo del eje,
        /// para que queden a MargenExtremo. Devuelve los avisos. Si el tramo pleno ya toca el extremo, no hay sitio: aviso.
        /// </summary>
        public static List<string> AplicarMargen(IList<Ensanchamiento> lista, double inicioEje, double finEje)
        {
            var avisos = new List<string>();
            foreach (var x in lista)
            {
                double lt = x.LongitudTransicion ?? 0;
                if (lt > 0 && x.InicioOcupado < inicioEje + MargenExtremo - 1e-9)
                {
                    double nueva = Math.Max(0, x.ProgresivaInicial - inicioEje - MargenExtremo);
                    avisos.Add("El ensanchamiento " + x.Numero + " (borde " + x.Borde + ") empezaba su transición en " + BordesCalzada.Texto(x.InicioOcupado)
                        + ", a menos de " + BordesCalzada.Texto(MargenExtremo) + " m del inicio del eje (" + BordesCalzada.Texto(inicioEje) + "): Civil 3D lo funde con la primera región y deja un escalón en el PT. "
                        + "La transición se recorta de " + BordesCalzada.Texto(lt) + " a " + BordesCalzada.Texto(nueva) + " m para dejar ese margen.");
                    x.LongitudTransicion = nueva;
                    lt = nueva;
                }
                if (lt > 0 && x.FinOcupado > finEje - MargenExtremo + 1e-9)
                {
                    double nueva = Math.Max(0, finEje - MargenExtremo - x.ProgresivaFinal);
                    avisos.Add("El ensanchamiento " + x.Numero + " (borde " + x.Borde + ") acababa su transición en " + BordesCalzada.Texto(x.FinOcupado)
                        + ", a menos de " + BordesCalzada.Texto(MargenExtremo) + " m del final del eje (" + BordesCalzada.Texto(finEje) + "). La transición se recorta de "
                        + BordesCalzada.Texto(lt) + " a " + BordesCalzada.Texto(nueva) + " m para dejar ese margen.");
                    x.LongitudTransicion = nueva;
                }
            }
            return avisos;
        }

        /// <summary>Firma corta (12 caracteres hexadecimales) de una lista de números redondeados a 3 decimales.</summary>
        public static string Firma(IEnumerable<double> valores)
        {
            string texto = string.Join(";", (valores ?? Enumerable.Empty<double>()).Select(v => Math.Round(v, 3).ToString("0.###", Inv)));
            using (var sha = SHA256.Create())
            {
                var h = sha.ComputeHash(Encoding.UTF8.GetBytes(texto));
                return string.Concat(h.Take(6).Select(b => b.ToString("x2")));
            }
        }

        /// <summary>Texto de la descripción del borde: la marca y un JSON con los parámetros y las firmas.</summary>
        public static string Texto(Dictionary<string, object> parametros)
            => Marca + JsonSerializer.Serialize(parametros);

        /// <summary>Los parámetros guardados en la descripción de un borde, o null si no es un borde del MCP o el JSON no se lee.</summary>
        public static JsonElement? Leer(string descripcion)
        {
            if (string.IsNullOrEmpty(descripcion) || !descripcion.StartsWith(Marca, StringComparison.Ordinal)) return null;
            try { using (var d = JsonDocument.Parse(descripcion.Substring(Marca.Length))) return d.RootElement.Clone(); }
            catch (JsonException) { return null; }
        }

        /// <summary>
        /// Si el borde está desactualizado: compara las firmas guardadas del eje y del peralte con las actuales. Devuelve
        /// (null, null) si no hay datos guardados; si no, (desactualizado, motivo).
        /// </summary>
        public static (bool? desactualizado, string motivo) Comparar(JsonElement? guardado, string firmaEje, string firmaPeralte)
        {
            if (guardado == null || guardado.Value.ValueKind != JsonValueKind.Object) return (null, null);
            var g = guardado.Value;
            string eje = g.TryGetProperty("firma_eje", out var fe) && fe.ValueKind == JsonValueKind.String ? fe.GetString() : null;
            string per = g.TryGetProperty("firma_peralte", out var fp) && fp.ValueKind == JsonValueKind.String ? fp.GetString() : null;
            var motivos = new List<string>();
            if (eje != null && firmaEje != null && eje != firmaEje) motivos.Add("la geometría del eje cambió después de crear el borde");
            if (per != null && firmaPeralte != null && per != firmaPeralte) motivos.Add("el peralte del eje cambió después de crear el borde");
            if (motivos.Count == 0) return (false, null);
            return (true, string.Join(" y ", motivos) + ": rehazlo con crear_bordes_calzada actualizar=true (o reemplazar=true con los datos nuevos).");
        }
    }
}
