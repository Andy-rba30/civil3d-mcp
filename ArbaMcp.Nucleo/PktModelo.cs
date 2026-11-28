using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ArbaMcp.Nucleo
{
    /// <summary>
    /// Descripción de un subensamblaje para generar_pkt (1.24.0): parámetros y pasos del flujo de Subassembly Composer.
    /// Se lee de JSON con PktModelo.Leer, se comprueba con PktValidacion y se escribe con PktEscritura.
    /// </summary>
    public sealed class DefinicionPkt
    {
        public string Nombre, Descripcion, Version = "1.0";
        public List<ParametroPkt> Parametros = new List<ParametroPkt>();
        public List<PasoPkt> Pasos = new List<PasoPkt>();
    }

    public sealed class OpcionPkt
    {
        public string Nombre, Etiqueta;
        public int Clave;
    }

    /// <summary>
    /// Parámetro de entrada. Tipo: "double", "pendiente", "lista", "entero", "bool" o "texto"; o un objetivo que se
    /// asigna en el corredor: "objetivo_desfase" (en las expresiones, X.IsValid y X.Offset) u "objetivo_superficie".
    /// Los objetivos no van en el .atc (Composer tampoco los pone) y su 'por_defecto' es el valor de vista previa.
    /// </summary>
    public sealed class ParametroPkt
    {
        public string Nombre, Tipo, Etiqueta;
        /// <summary>double, int, bool o string (en "lista", el nombre de la opción).</summary>
        public object PorDefecto;
        public List<OpcionPkt> Opciones = new List<OpcionPkt>();
    }

    /// <summary>Paso del flujo. Cada clase concreta es una actividad (o una bifurcación) de Composer.</summary>
    public abstract class PasoPkt
    {
        /// <summary>Nombre del elemento que crea (punto, enlace, forma, variable); null si no crea ninguno.</summary>
        public string Nombre;
        public List<string> Codigos = new List<string>();
    }

    public sealed class PasoVariable : PasoPkt { public string Tipo = "double", Valor; }

    /// <summary>Punto o punto auxiliar. Modo: "dxdy" (Dx, Dy desde Desde), "angulo" (Angulo, Distancia, ReferenciaAngulo) o "interpolar" (Hacia, Fraccion).</summary>
    public sealed class PasoPunto : PasoPkt
    {
        public bool Auxiliar;
        public string Desde, Modo = "dxdy", Dx = "0", Dy = "0", Angulo, Distancia, ReferenciaAngulo, Hacia, Fraccion;
        public bool InvertirReferencia;
    }

    public sealed class PasoEnlace : PasoPkt { public string De, A; }

    public sealed class PasoForma : PasoPkt { public List<string> Enlaces = new List<string>(); }

    /// <summary>Punto en la intersección de dos rectas: cada una pasa por un punto con una pendiente.</summary>
    public sealed class PasoInterseccion : PasoPkt
    {
        public string Punto1, Pendiente1, Punto2, Pendiente2;
        public bool Extender1, Extender2 = true;
    }

    /// <summary>Arco por tres puntos (De, Medio, A), dibujado como enlace de Segmentos tramos.</summary>
    public sealed class PasoCurva : PasoPkt
    {
        public string De, Medio, A;
        public int Segmentos = 6;
    }

    public sealed class PasoSi : PasoPkt
    {
        public string Condicion;
        public List<PasoPkt> Entonces = new List<PasoPkt>(), SiNo = new List<PasoPkt>();
    }

    /// <summary>Bifurcación según la opción de un parámetro de lista.</summary>
    public sealed class PasoSegun : PasoPkt
    {
        public string Parametro;
        public Dictionary<string, List<PasoPkt>> Casos = new Dictionary<string, List<PasoPkt>>(StringComparer.Ordinal);
    }

    public sealed class PasoError : PasoPkt { public string Mensaje, Nivel = "Warning"; }

    /// <summary>Lectura del JSON de generar_pkt. Los errores dicen dónde están (pasos[3].si.entonces[0]...).</summary>
    public static class PktModelo
    {
        public static readonly string[] TiposParametro = { "double", "pendiente", "lista", "entero", "bool", "texto", "objetivo_desfase", "objetivo_superficie" };

        public static bool EsObjetivo(string tipo) => tipo != null && tipo.StartsWith("objetivo_", StringComparison.Ordinal);
        public static readonly string[] TiposVariable = { "double", "entero", "bool", "texto" };
        private static readonly Regex NombreValido = new Regex(@"^\p{L}[\p{L}\p{Nd}_]*$");

        public static bool EsNombreValido(string n) => n != null && NombreValido.IsMatch(n);

        public static DefinicionPkt Leer(JsonElement e)
        {
            if (e.ValueKind == JsonValueKind.String)
            {
                try { using (var d = JsonDocument.Parse(e.GetString())) e = d.RootElement.Clone(); }
                catch (JsonException ex) { throw new ArgumentException("La definición debe ser JSON válido: " + ex.Message); }
            }
            if (e.ValueKind != JsonValueKind.Object) throw new ArgumentException("La definición debe ser un objeto JSON con 'nombre', 'parametros' y 'pasos'.");
            var def = new DefinicionPkt
            {
                Nombre = Texto(e, "nombre"),
                Descripcion = Texto(e, "descripcion") ?? "",
                Version = Texto(e, "version") ?? "1.0"
            };
            if (!EsNombreValido(def.Nombre)) throw new ArgumentException("'nombre' debe empezar por una letra y tener solo letras, números y '_' (será la clase Subassembly.<nombre>); recibido: '" + def.Nombre + "'.");
            if (e.TryGetProperty("parametros", out var ps) && ps.ValueKind != JsonValueKind.Null)
            {
                if (ps.ValueKind != JsonValueKind.Array) throw new ArgumentException("'parametros' debe ser una lista.");
                int i = 0;
                foreach (var p in ps.EnumerateArray()) def.Parametros.Add(LeerParametro(p, "parametros[" + i++ + "]"));
            }
            if (!e.TryGetProperty("pasos", out var pasos) || pasos.ValueKind != JsonValueKind.Array)
                throw new ArgumentException("Falta 'pasos' (la lista de puntos, enlaces, formas y condiciones).");
            def.Pasos = LeerPasos(pasos, "pasos");
            return def;
        }

        private static ParametroPkt LeerParametro(JsonElement p, string donde)
        {
            if (p.ValueKind != JsonValueKind.Object) throw new ArgumentException(donde + " debe ser un objeto con 'nombre' y 'tipo'.");
            var par = new ParametroPkt { Nombre = Texto(p, "nombre"), Tipo = (Texto(p, "tipo") ?? "double").Trim().ToLowerInvariant(), Etiqueta = Texto(p, "etiqueta") };
            if (!EsNombreValido(par.Nombre)) throw new ArgumentException(donde + ": 'nombre' no válido ('" + par.Nombre + "').");
            if (!TiposParametro.Contains(par.Tipo)) throw new ArgumentException(donde + " ('" + par.Nombre + "'): 'tipo' debe ser " + string.Join(", ", TiposParametro) + " (recibido: '" + par.Tipo + "').");
            if (par.Tipo == "lista")
            {
                if (!p.TryGetProperty("opciones", out var ops) || ops.ValueKind != JsonValueKind.Array || ops.GetArrayLength() == 0)
                    throw new ArgumentException(donde + " ('" + par.Nombre + "'): un parámetro de lista necesita 'opciones'.");
                int k = 0;
                foreach (var o in ops.EnumerateArray())
                {
                    var op = o.ValueKind == JsonValueKind.String
                        ? new OpcionPkt { Nombre = o.GetString() }
                        : new OpcionPkt { Nombre = Texto(o, "nombre"), Etiqueta = Texto(o, "etiqueta") };
                    if (!EsNombreValido(op.Nombre)) throw new ArgumentException(donde + " ('" + par.Nombre + "'): la opción '" + op.Nombre + "' no es un nombre válido.");
                    op.Clave = 301 + k++;
                    par.Opciones.Add(op);
                }
            }
            if (p.TryGetProperty("por_defecto", out var v) && v.ValueKind != JsonValueKind.Null)
                par.PorDefecto = ValorPorDefecto(v, par, donde);
            else
                par.PorDefecto = par.Tipo == "lista" ? (object)par.Opciones[0].Nombre : par.Tipo == "bool" ? (object)false : par.Tipo == "texto" ? (object)"" : par.Tipo == "entero" ? (object)0 : 0.0;
            return par;
        }

        private static object ValorPorDefecto(JsonElement v, ParametroPkt par, string donde)
        {
            string t = v.ValueKind == JsonValueKind.String ? v.GetString() : v.GetRawText();
            switch (par.Tipo)
            {
                case "double":
                case "pendiente":
                case "objetivo_desfase":
                case "objetivo_superficie":
                    if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double d)) return d;
                    break;
                case "entero":
                    if (int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)) return n;
                    break;
                case "bool":
                    if (bool.TryParse(t, out bool b)) return b;
                    break;
                case "texto":
                    return t;
                case "lista":
                    var o = par.Opciones.FirstOrDefault(x => string.Equals(x.Nombre, t, StringComparison.OrdinalIgnoreCase));
                    if (o != null) return o.Nombre;
                    throw new ArgumentException(donde + " ('" + par.Nombre + "'): 'por_defecto' debe ser una de las opciones: " + string.Join(", ", par.Opciones.Select(x => x.Nombre)) + ".");
            }
            throw new ArgumentException(donde + " ('" + par.Nombre + "'): 'por_defecto' = '" + t + "' no es un valor de tipo " + par.Tipo + ".");
        }

        private static List<PasoPkt> LeerPasos(JsonElement lista, string donde)
        {
            if (lista.ValueKind == JsonValueKind.Null || lista.ValueKind == JsonValueKind.Undefined) return new List<PasoPkt>();
            if (lista.ValueKind != JsonValueKind.Array) throw new ArgumentException(donde + " debe ser una lista de pasos.");
            var r = new List<PasoPkt>();
            int i = 0;
            foreach (var p in lista.EnumerateArray()) r.Add(LeerPaso(p, donde + "[" + i++ + "]"));
            return r;
        }

        private static readonly string[] Claves = { "variable", "punto", "punto_aux", "enlace", "forma", "interseccion", "curva", "si", "segun", "error" };

        private static PasoPkt LeerPaso(JsonElement p, string donde)
        {
            if (p.ValueKind != JsonValueKind.Object) throw new ArgumentException(donde + " debe ser un objeto.");
            var tipos = Claves.Where(k => p.TryGetProperty(k, out _)).ToList();
            if (tipos.Count != 1)
                throw new ArgumentException(donde + " debe tener exactamente una de estas claves: " + string.Join(", ", Claves) + (tipos.Count > 1 ? " (tiene " + string.Join(", ", tipos) + ")" : "") + ".");
            string tipo = tipos[0];
            PasoPkt paso;
            switch (tipo)
            {
                case "variable":
                    var pv = new PasoVariable { Tipo = (Texto(p, "tipo") ?? "double").ToLowerInvariant(), Valor = Expr(p, "valor") };
                    if (!TiposVariable.Contains(pv.Tipo)) throw new ArgumentException(donde + ": 'tipo' de la variable debe ser " + string.Join(", ", TiposVariable) + ".");
                    if (pv.Valor == null) throw new ArgumentException(donde + ": la variable necesita 'valor'.");
                    paso = pv; break;
                case "punto":
                case "punto_aux":
                    var pp = new PasoPunto
                    {
                        Auxiliar = tipo == "punto_aux", Desde = Texto(p, "desde"),
                        Dx = Expr(p, "dx") ?? "0", Dy = Expr(p, "dy") ?? "0",
                        Angulo = Expr(p, "angulo"), Distancia = Expr(p, "distancia"), ReferenciaAngulo = Texto(p, "referencia_angulo"),
                        InvertirReferencia = Bool(p, "invertir_referencia"), Hacia = Texto(p, "hacia"), Fraccion = Expr(p, "fraccion")
                    };
                    pp.Modo = pp.Hacia != null ? "interpolar" : pp.Angulo != null || pp.Distancia != null ? "angulo" : "dxdy";
                    if (pp.Modo == "angulo" && (pp.Angulo == null || pp.Distancia == null || pp.Desde == null))
                        throw new ArgumentException(donde + ": un punto por ángulo y distancia necesita 'desde', 'angulo' y 'distancia'.");
                    if (pp.Modo == "interpolar" && (pp.Desde == null || pp.Fraccion == null))
                        throw new ArgumentException(donde + ": un punto interpolado necesita 'desde', 'hacia' y 'fraccion'.");
                    paso = pp; break;
                case "enlace":
                    paso = new PasoEnlace { De = Texto(p, "de"), A = Texto(p, "a") };
                    if (((PasoEnlace)paso).De == null || ((PasoEnlace)paso).A == null) throw new ArgumentException(donde + ": el enlace necesita 'de' y 'a'.");
                    break;
                case "forma":
                    var pf = new PasoForma { Enlaces = Lista(p, "enlaces") };
                    if (pf.Enlaces.Count < 2) throw new ArgumentException(donde + ": la forma necesita 'enlaces' (al menos 2).");
                    paso = pf; break;
                case "interseccion":
                    paso = new PasoInterseccion
                    {
                        Punto1 = Texto(p, "punto1"), Pendiente1 = Expr(p, "pendiente1"), Punto2 = Texto(p, "punto2"), Pendiente2 = Expr(p, "pendiente2"),
                        Extender1 = Bool(p, "extender1"), Extender2 = !p.TryGetProperty("extender2", out _) || Bool(p, "extender2")
                    };
                    var pi = (PasoInterseccion)paso;
                    if (pi.Punto1 == null || pi.Pendiente1 == null || pi.Punto2 == null || pi.Pendiente2 == null)
                        throw new ArgumentException(donde + ": la intersección necesita 'punto1', 'pendiente1', 'punto2' y 'pendiente2'.");
                    break;
                case "curva":
                    var pc = new PasoCurva { De = Texto(p, "de"), Medio = Texto(p, "medio"), A = Texto(p, "a") };
                    if (p.TryGetProperty("segmentos", out var sg) && sg.TryGetInt32(out int n)) pc.Segmentos = n;
                    if (pc.De == null || pc.Medio == null || pc.A == null) throw new ArgumentException(donde + ": la curva necesita 'de', 'medio' y 'a'.");
                    if (pc.Segmentos < 1 || pc.Segmentos > 100) throw new ArgumentException(donde + ": 'segmentos' debe estar entre 1 y 100.");
                    paso = pc; break;
                case "si":
                    paso = new PasoSi
                    {
                        Condicion = Expr(p, "si"),
                        Entonces = LeerPasos(p.TryGetProperty("entonces", out var en) ? en : default, donde + ".entonces"),
                        SiNo = LeerPasos(p.TryGetProperty("si_no", out var sn) ? sn : default, donde + ".si_no")
                    };
                    return paso;
                case "segun":
                    var ps = new PasoSegun { Parametro = Texto(p, "segun") };
                    if (!p.TryGetProperty("casos", out var cs) || cs.ValueKind != JsonValueKind.Object)
                        throw new ArgumentException(donde + ": 'segun' necesita 'casos' ({\"Opcion\": [pasos], ...}).");
                    foreach (var c in cs.EnumerateObject()) ps.Casos[c.Name] = LeerPasos(c.Value, donde + ".casos." + c.Name);
                    return ps;
                default:
                    var pe = new PasoError { Mensaje = Texto(p, "error"), Nivel = Texto(p, "nivel") ?? "Warning" };
                    if (pe.Nivel != "Warning" && pe.Nivel != "Error") throw new ArgumentException(donde + ": 'nivel' debe ser Warning o Error.");
                    return pe;
            }
            if (tipo != "si" && tipo != "segun" && tipo != "error") paso.Nombre = Texto(p, tipo);
            paso.Codigos = Lista(p, "codigos");
            return paso;
        }

        private static string Texto(JsonElement e, string n)
        {
            if (!e.TryGetProperty(n, out var v) || v.ValueKind == JsonValueKind.Null) return null;
            string s = v.ValueKind == JsonValueKind.String ? v.GetString() : v.GetRawText();
            return string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        }

        /// <summary>Una expresión: número o texto de VB (sin corchetes; si vienen, se quitan).</summary>
        private static string Expr(JsonElement e, string n)
        {
            string s = Texto(e, n);
            if (s != null && s.StartsWith("[") && s.EndsWith("]")) s = s.Substring(1, s.Length - 2).Trim();
            return s;
        }

        private static bool Bool(JsonElement e, string n) => e.TryGetProperty(n, out var v) && (v.ValueKind == JsonValueKind.True || (v.ValueKind == JsonValueKind.String && bool.TryParse(v.GetString(), out bool b) && b));

        private static List<string> Lista(JsonElement e, string n)
        {
            var l = new List<string>();
            if (!e.TryGetProperty(n, out var v) || v.ValueKind == JsonValueKind.Null) return l;
            if (v.ValueKind == JsonValueKind.String) { l.AddRange(v.GetString().Split(',').Select(x => x.Trim()).Where(x => x.Length > 0)); return l; }
            if (v.ValueKind != JsonValueKind.Array) throw new ArgumentException("'" + n + "' debe ser una lista de textos.");
            foreach (var x in v.EnumerateArray()) if (x.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(x.GetString())) l.Add(x.GetString().Trim());
            return l;
        }
    }
}
