using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Xml.Linq;
using Autodesk.SubassemblyComposer.WorkflowEngine;

/// <summary>
/// ComprobarPkt.exe &lt;ruta.pkt&gt; [--lado derecha|izquierda|ambos]
/// Ejecuta el XAML del paquete con el motor de Subassembly Composer en cada lado y en cada combinación de opciones de
/// sus listas (máximo 24) y escribe en la salida un JSON con, por ejecución, los puntos, enlaces, formas y errores.
/// Código de salida: 0 sin errores; 1 con errores de Composer en alguna ejecución; 2 si no se pudo cargar o ejecutar.
/// Lo que demostró la prueba del 28/11/2026: new WorkflowHost(xaml, true).Execute(entradas) con los Value de
/// InputParameters; las listas como EnumType con ItemName = la opción; el peralte en Superelevation.Data.
/// </summary>
internal static class Programa
{
    private const int MaximoEjecuciones = 24;

    private static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        string sac = Environment.GetEnvironmentVariable("ARBA_COMPOSER_DIR") ?? @"C:\Program Files\Autodesk\Subassembly Composer 2027";
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
        {
            string p = Path.Combine(sac, new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(p) ? Assembly.LoadFrom(p) : null;
        };
        if (args.Length == 0) { Console.WriteLine(Json.Objeto(("ok", false), ("error", "Uso: ComprobarPkt.exe <ruta.pkt> [--lado derecha|izquierda|ambos]"))); return 2; }
        string lado = "ambos";
        for (int i = 1; i < args.Length - 1; i++) if (args[i] == "--lado") lado = args[i + 1].ToLowerInvariant();
        try { return Comprobar(args[0], lado); }
        catch (Exception ex)
        {
            Console.WriteLine(Json.Objeto(("ok", false), ("ruta", args[0]), ("error", Raiz(ex).GetType().Name + ": " + Raiz(ex).Message)));
            return 2;
        }
    }

    private static Exception Raiz(Exception ex) { while (ex is TargetInvocationException && ex.InnerException != null) ex = ex.InnerException; return ex; }

    private sealed class Lista { public string Nombre, Grupo; public List<(string nombre, int clave)> Opciones = new List<(string, int)>(); }

    private static int Comprobar(string ruta, string lado)
    {
        if (!File.Exists(ruta)) throw new FileNotFoundException("No existe el archivo " + ruta);
        string carpeta = Path.Combine(Path.GetTempPath(), "ComprobarPkt_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(carpeta);
        try
        {
            ZipFile.ExtractToDirectory(ruta, carpeta);
            string xaml = Directory.GetFiles(carpeta, "*.xaml").FirstOrDefault() ?? throw new InvalidDataException("El paquete no trae .xaml.");
            string atc = Directory.GetFiles(carpeta, "*.atc").FirstOrDefault() ?? throw new InvalidDataException("El paquete no trae .atc.");
            string pvd = Directory.GetFiles(carpeta, "*.pvd").FirstOrDefault();
            var listas = Listas(atc);
            Superelevation.Data = Peralte(pvd);

            var lados = lado == "derecha" ? new[] { "derecha" } : lado == "izquierda" ? new[] { "izquierda" } : new[] { "derecha", "izquierda" };
            var combinaciones = Combinaciones(listas).Take(MaximoEjecuciones / lados.Length).ToList();
            var ejecuciones = new List<string>();
            bool hayErrores = false;
            foreach (var l in lados)
                foreach (var combo in combinaciones)
                {
                    var r = Ejecutar(xaml, l, listas, combo, out bool conErrores);
                    hayErrores |= conErrores;
                    ejecuciones.Add(r);
                }
            Console.WriteLine(Json.Objeto(("ok", !hayErrores), ("ruta", ruta), ("ejecuciones", new Json.Crudo("[" + string.Join(",", ejecuciones) + "]"))));
            return hayErrores ? 1 : 0;
        }
        finally { try { Directory.Delete(carpeta, true); } catch { } }
    }

    /// <summary>Parámetros de lista del .atc (sin Side): nombre, grupo (el tercer argumento del EnumType del XAML) y opciones.</summary>
    private static List<Lista> Listas(string atc)
    {
        var doc = XDocument.Load(atc);
        var r = new List<Lista>();
        foreach (var p in doc.Descendants("Params").Elements())
        {
            var en = p.Element("Enum");
            if (en == null || p.Name.LocalName == "Side") continue;
            var l = new Lista { Nombre = p.Name.LocalName, Grupo = p.Name.LocalName };
            foreach (var o in en.Elements()) if (int.TryParse(o.Value.Trim(), out int k)) l.Opciones.Add((o.Name.LocalName, k));
            r.Add(l);
        }
        return r;
    }

    private static IEnumerable<Dictionary<string, (string nombre, int clave)>> Combinaciones(List<Lista> listas)
    {
        IEnumerable<Dictionary<string, (string, int)>> acc = new[] { new Dictionary<string, (string, int)>() };
        foreach (var l in listas)
            acc = acc.SelectMany(d => l.Opciones.Select(o => new Dictionary<string, (string, int)>(d) { [l.Nombre] = o }));
        return acc;
    }

    private static PreviewSuperelevationData Peralte(string pvd)
    {
        var data = new PreviewSuperelevationData();
        data.InitializeDefaultValues();
        if (pvd == null) return data;
        foreach (var e in XDocument.Load(pvd).Descendants("PreviewCrossSlope"))
        {
            var c = data.CrossSlopes.OfType<PreviewCrossSlope>().FirstOrDefault(x => x.CrossSegmentType.ToString() == (string)e.Attribute("CrossSegmentType"));
            if (c != null && double.TryParse((string)e.Attribute("Slope"), NumberStyles.Float, CultureInfo.InvariantCulture, out double s)) { c.Slope = s; c.IsDefined = true; }
        }
        return data;
    }

    private static string Ejecutar(string xaml, string lado, List<Lista> listas, Dictionary<string, (string nombre, int clave)> combo, out bool conErrores)
    {
        var host = new WorkflowHost(xaml, true);
        var entradas = new Dictionary<string, object>();
        foreach (var k in host.InputParameters)
        {
            var v = k.Value.GetType().GetProperty("Value")?.GetValue(k.Value);
            if (v != null) entradas[k.Key] = v;
        }
        entradas["Side"] = Enumerado(lado == "izquierda" ? 1 : 0, lado == "izquierda" ? "Left" : "Right", "Side");
        var grupos = GruposDelXaml(xaml);
        foreach (var kv in combo) entradas[kv.Key] = Enumerado(kv.Value.clave, kv.Value.nombre, grupos.TryGetValue(kv.Key, out string g) ? g : kv.Key);
        var salida = host.Execute(entradas);
        var geo = salida != null && salida.TryGetValue("Geometry", out object go) ? go as Geometry : host.SubassemblyGeometry;
        var centro = salida != null && salida.TryGetValue("SubassemblyErrorCenter", out object eo) ? eo as SubassemblyErrorCenter : host.ErrorInfoCenter;

        var errores = (centro?.mErrorInfoList ?? new List<SubassemblyErrorInfo>()).Select(e => Json.Objeto(
            ("nivel", Leer(e, "mErrorLevel")), ("elemento", Leer(e, "mErrorHost")), ("mensaje", Leer(e, "mErrorDescption")))).ToList();
        conErrores = (centro?.mErrorInfoList ?? new List<SubassemblyErrorInfo>()).Any(e => Leer(e, "mErrorLevel") == "Error");
        var puntos = (geo?.Points ?? new List<Point>()).Select(p => Json.Objeto(
            ("desplazamiento", Math.Round(p.Offset, 6)), ("cota", Math.Round(p.Elevation, 6)), ("codigos", p.Codes ?? new string[0]), ("auxiliar", p.IsAuxiliary), ("actividad", p.ActivityId))).ToList();
        var enlaces = (geo?.Links ?? new List<Link>()).Select(l => Json.Objeto(("codigos", l.Codes ?? new string[0]), ("auxiliar", l.IsAuxiliary), ("actividad", l.ActivityId))).ToList();
        var formas = (geo?.Shapes ?? new List<Shape>()).Select(s => Json.Objeto(("codigos", s.Codes ?? new string[0]), ("actividad", s.ActivityId))).ToList();
        return Json.Objeto(
            ("lado", lado),
            ("opciones", new Json.Crudo("{" + string.Join(",", combo.Select(kv => Json.Texto(kv.Key) + ":" + Json.Texto(kv.Value.nombre))) + "}")),
            ("puntos", new Json.Crudo("[" + string.Join(",", puntos) + "]")),
            ("enlaces", new Json.Crudo("[" + string.Join(",", enlaces) + "]")),
            ("formas", new Json.Crudo("[" + string.Join(",", formas) + "]")),
            ("errores", new Json.Crudo("[" + string.Join(",", errores) + "]")));
    }

    private static string Leer(object o, string campo)
    {
        var t = o.GetType();
        object v = t.GetField(campo)?.GetValue(o) ?? t.GetProperty(campo)?.GetValue(o);
        return v?.ToString();
    }

    private static EnumType Enumerado(int clave, string nombre, string grupo)
    {
        var e = new EnumType(clave, nombre, grupo);
        e.ItemName = nombre;
        return e;
    }

    /// <summary>Grupo de cada lista según el valor por defecto del XAML: this:Subassembly.X="[new EnumType(k, &quot;n&quot;, &quot;Grupo&quot;)]".</summary>
    private static Dictionary<string, string> GruposDelXaml(string xaml)
    {
        var r = new Dictionary<string, string>();
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(xaml),
                     @"this:Subassembly\.(\w+)=""\[new EnumType\(-?\d+, &quot;[^&]*&quot;, &quot;([^&]*)&quot;\)\]"""))
            r[m.Groups[1].Value] = m.Groups[2].Value;
        return r;
    }
}

/// <summary>JSON mínimo (net472 no trae System.Text.Json).</summary>
internal static class Json
{
    public sealed class Crudo { public readonly string Texto; public Crudo(string t) { Texto = t; } }

    public static string Texto(string s)
    {
        if (s == null) return "null";
        var sb = new StringBuilder("\"");
        foreach (char c in s)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default: if (c < 32) sb.Append("\\u").Append(((int)c).ToString("x4")); else sb.Append(c); break;
            }
        }
        return sb.Append('"').ToString();
    }

    public static string Valor(object v)
    {
        switch (v)
        {
            case null: return "null";
            case Crudo c: return c.Texto;
            case bool b: return b ? "true" : "false";
            case string s: return Texto(s);
            case double d: return d.ToString("R", CultureInfo.InvariantCulture);
            case int i: return i.ToString(CultureInfo.InvariantCulture);
            case IEnumerable<string> l: return "[" + string.Join(",", l.Select(Texto)) + "]";
            default: return Texto(Convert.ToString(v, CultureInfo.InvariantCulture));
        }
    }

    public static string Objeto(params (string clave, object valor)[] campos) => "{" + string.Join(",", campos.Select(c => Texto(c.clave) + ":" + Valor(c.valor))) + "}";
}
