using System;
using System.Collections.Generic;
using System.Linq;

namespace ArbaMcp.Nucleo
{
    /// <summary>
    /// 1.25.0 (bloque E, P§6 ter): verificar_cotas de las glorietas. Compara, cada 'paso' m, la cota de un perfil (los
    /// «Niveles ajustados» de un brazo de la glorieta que crea Vehicle Tracking) con la de otro perfil (la rasante de diseño
    /// de la vía) en el mismo punto en planta, como el script chkz de la obra (diferencias de hasta 12 cm). Es la opción
    /// 'comparar_con' de listar_pvis: solo lee. Aquí, el resumen sin Civil 3D.
    /// </summary>
    public static class VerificacionCotas
    {
        public sealed class Muestra
        {
            public double Pk;
            public double? Cota, CotaOtra, PkOtra, Desplazamiento;
            public double? Diferencia => Cota.HasValue && CotaOtra.HasValue ? Cota.Value - CotaOtra.Value : (double?)null;
        }

        public static Dictionary<string, object> Resumen(IList<Muestra> muestras, double tolerancia, double desplazamientoMaximo)
        {
            var validas = muestras.Where(m => m.Diferencia.HasValue && (!m.Desplazamiento.HasValue || Math.Abs(m.Desplazamiento.Value) <= desplazamientoMaximo)).ToList();
            var fuera = muestras.Count - validas.Count;
            Muestra peor = validas.OrderByDescending(m => Math.Abs(m.Diferencia.Value)).FirstOrDefault();
            return new Dictionary<string, object>
            {
                ["muestras"] = muestras.Count,
                ["comparadas"] = validas.Count,
                ["sin_comparar"] = fuera,
                ["diferencia_maxima"] = peor == null ? null : Argumentos.Redondear(Math.Abs(peor.Diferencia.Value)),
                ["pk_diferencia_maxima"] = peor == null ? null : Argumentos.Redondear(peor.Pk),
                ["diferencia_media"] = validas.Count == 0 ? null : Argumentos.Redondear(validas.Average(m => Math.Abs(m.Diferencia.Value))),
                ["tolerancia"] = tolerancia,
                ["cumple"] = validas.Count == 0 ? (bool?)null : validas.All(m => Math.Abs(m.Diferencia.Value) <= tolerancia + 1e-9),
                ["fuera_de_tolerancia"] = validas.Where(m => Math.Abs(m.Diferencia.Value) > tolerancia + 1e-9).Select(m => new Dictionary<string, object>
                {
                    ["pk"] = Argumentos.Redondear(m.Pk), ["cota"] = Argumentos.Redondear(m.Cota.Value), ["cota_otra"] = Argumentos.Redondear(m.CotaOtra.Value),
                    ["diferencia"] = Argumentos.Redondear(m.Diferencia.Value)
                }).ToList(),
                ["nota"] = fuera > 0 ? fuera + " muestras no se compararon: fuera del otro perfil o a más de " + desplazamientoMaximo + " m de su eje." : null
            };
        }
    }
}
