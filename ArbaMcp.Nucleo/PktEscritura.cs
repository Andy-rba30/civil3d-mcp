using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security;
using System.Text;

namespace ArbaMcp.Nucleo
{
    /// <summary>
    /// Escribe un .pkt de Subassembly Composer a partir de una DefinicionPkt ya comprobada (1.24.0). El paquete lleva lo
    /// mismo que uno de Composer sin la DLL ni la imagen (Civil 3D interpreta el XAML): [Content_Types].xml, .atc
    /// (catálogo), .xaml (flujo), .cfg, .pvd (peralte de vista previa), .emd (listas y variables) y .cdmd (códigos).
    /// Los atributos de cada actividad son los que escribe Composer 2027 (copiados de dos PKT que funcionan en Civil 3D).
    /// El flujo se escribe plano: cada paso es un nodo del Flowchart y apunta al siguiente con x:Reference.
    /// </summary>
    public static class PktEscritura
    {
        public const string VersionComposer = "13.9.628.0";

        /// <summary>Nombres de las opciones fijas de Composer que el flujo declara como variables de solo lectura.</summary>
        private static readonly (int clave, string nombre)[] EnumeradosFijos =
        {
            (41, "AwayFromCrown"), (1, "Left"), (20, "LeftInsideLane"), (21, "LeftInsideShoulder"), (22, "LeftOutsideLane"),
            (23, "LeftOutsideShoulder"), (11, "No"), (-1, "None"), (0, "Right"), (24, "RightInsideLane"), (25, "RightInsideShoulder"),
            (26, "RightOutsideLane"), (27, "RightOutsideShoulder"), (30, "Supported"), (40, "TowardsCrown"), (31, "Unsupported"), (10, "Yes")
        };

        /// <summary>Escribe el paquete en 'ruta' (lo sobrescribe si existe; quien llama decide). Devuelve el guid usado.</summary>
        public static string Escribir(DefinicionPkt def, string ruta, string guid = null)
        {
            guid = guid ?? Guid.NewGuid().ToString("N");
            var archivos = Archivos(def, guid);
            string dir = Path.GetDirectoryName(Path.GetFullPath(ruta));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = ruta + ".tmp";
            if (File.Exists(tmp)) File.Delete(tmp);
            using (var zip = ZipFile.Open(tmp, ZipArchiveMode.Create))
                foreach (var kv in archivos)
                {
                    var e = zip.CreateEntry(kv.Key, CompressionLevel.Optimal);
                    using (var s = e.Open())
                    {
                        var bytes = new UTF8Encoding(kv.Key.EndsWith(".xaml") || kv.Key.StartsWith("[")).GetBytes(kv.Value);   // con BOM, como Composer
                        s.Write(bytes, 0, bytes.Length);
                    }
                }
            if (File.Exists(ruta)) File.Delete(ruta);
            File.Move(tmp, ruta);
            return guid;
        }

        /// <summary>Contenido de cada archivo del paquete (nombre → texto).</summary>
        public static Dictionary<string, string> Archivos(DefinicionPkt def, string guid) => new Dictionary<string, string>
        {
            ["[Content_Types].xml"] = "<?xml version=\"1.0\" encoding=\"utf-8\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"atc\" ContentType=\"\" /><Default Extension=\"cfg\" ContentType=\"\" /><Default Extension=\"xaml\" ContentType=\"\" /><Default Extension=\"pvd\" ContentType=\"\" /><Default Extension=\"emd\" ContentType=\"\" /><Default Extension=\"cdmd\" ContentType=\"\" /></Types>",
            [guid + ".atc"] = Atc(def, guid),
            [guid + ".cfg"] = "<?xml version=\"1.0\"?>\r\n<Configuration xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\">\r\n  <CreatedWith>\r\n    <ProductName>Autodesk Subassembly Composer</ProductName>\r\n    <Version>ForVail</Version>\r\n    <VersionNumber>" + VersionComposer + "</VersionNumber>\r\n  </CreatedWith>\r\n</Configuration>",
            [guid + ".xaml"] = Xaml(def),
            [guid + ".pvd"] = Pvd(),
            [guid + ".emd"] = Emd(def),
            [guid + ".cdmd"] = Cdmd(def)
        };

        private static string E(string s) => SecurityElement.Escape(s ?? "");
        private static string N(double d) => d.ToString("R", CultureInfo.InvariantCulture);

        /// <summary>Una expresión como valor de InArgument: el número tal cual o [expresión] de VB.</summary>
        public static string Valor(string expr)
        {
            string s = (expr ?? "0").Trim();
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double d)) return N(d);
            return "[" + s + "]";
        }

        // ------------------------------------------------------------------ catálogo
        private static string Atc(DefinicionPkt def, string guid)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\"?>\r\n<Category xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\">\r\n");
            sb.Append("  <ItemID idValue=\"{" + Guid.NewGuid() + "}\" />\r\n  <Properties>\r\n    <ItemName>Category1</ItemName>\r\n    <Images>\r\n      <Image cx=\"93\" cy=\"123\" />\r\n    </Images>\r\n  </Properties>\r\n  <CustomData />\r\n  <Source />\r\n  <Palettes />\r\n  <Packages />\r\n  <Tools>\r\n");
            sb.Append("    <Tool Name=\"" + E(def.Nombre) + "\">\r\n      <ItemID idValue=\"{" + Guid.NewGuid() + "}\" />\r\n      <Properties>\r\n        <ItemName>" + E(def.Nombre) + "</ItemName>\r\n        <Images>\r\n          <Image cx=\"64\" cy=\"64\" />\r\n        </Images>\r\n");
            sb.Append("        <Description>" + E(def.Descripcion) + "</Description>\r\n        <ToolTip>" + E(def.Descripcion) + "\\nVersion: " + E(def.Version) + "</ToolTip>\r\n        <Help>\r\n          <HelpFile />\r\n          <HelpCommand />\r\n          <HelpData />\r\n        </Help>\r\n      </Properties>\r\n      <Source />\r\n");
            sb.Append("      <StockToolRef idValue=\"{7F55AAC0-0256-48D7-BFA5-914702663FDE}\" />\r\n      <Data>\r\n        <AeccDbSubassembly>\r\n          <GeometryGenerateMode>UseDotNet</GeometryGenerateMode>\r\n");
            sb.Append("          <DotNetClass Assembly=\"" + guid + ".xaml\">Subassembly." + E(def.Nombre) + "</DotNetClass>\r\n          <Version>" + E(def.Version) + "</Version>\r\n          <Params>\r\n");
            sb.Append("            <Side DataType=\"long\" TypeInfo=\"16\" DisplayName=\"Side\" Description=\"Side\">0<Enum><Left DisplayName=\"Left\">1</Left><Right DisplayName=\"Right\">0</Right></Enum></Side>\r\n");
            foreach (var p in def.Parametros.Where(x => !PktModelo.EsObjetivo(x.Tipo)))
            {
                string tipo = p.Tipo == "lista" || p.Tipo == "entero" ? "long" : p.Tipo == "bool" ? "bool" : p.Tipo == "texto" ? "string" : "double";
                string info = p.Tipo == "pendiente" ? "10" : "16";
                string etiqueta = E(p.Etiqueta ?? p.Nombre);
                sb.Append("            <" + p.Nombre + " DataType=\"" + tipo + "\" TypeInfo=\"" + info + "\" DisplayName=\"" + etiqueta + "\" Description=\"" + E(p.Nombre) + "\">");
                if (p.Tipo == "lista")
                {
                    var op = p.Opciones.First(o => o.Nombre == (string)p.PorDefecto);
                    sb.Append(op.Clave.ToString(CultureInfo.InvariantCulture) + "<Enum>");
                    foreach (var o in p.Opciones) sb.Append("<" + o.Nombre + " DisplayName=\"" + E(o.Etiqueta ?? o.Nombre) + "\">" + o.Clave.ToString(CultureInfo.InvariantCulture) + "</" + o.Nombre + ">");
                    sb.Append("</Enum>");
                }
                else sb.Append(E(TextoDefecto(p)));
                sb.Append("</" + p.Nombre + ">\r\n");
            }
            sb.Append("          </Params>\r\n        </AeccDbSubassembly>\r\n        <Units>m</Units>\r\n      </Data>\r\n    </Tool>\r\n  </Tools>\r\n  <StockTools />\r\n</Category>");
            return sb.ToString();
        }

        private static string TextoDefecto(ParametroPkt p)
        {
            switch (p.PorDefecto)
            {
                case double d: return N(d);
                case int i: return i.ToString(CultureInfo.InvariantCulture);
                case bool b: return b ? "true" : "false";
                default: return Convert.ToString(p.PorDefecto, CultureInfo.InvariantCulture) ?? "";
            }
        }

        // ------------------------------------------------------------------ archivos auxiliares
        private static string Pvd()
        {
            var sb = new StringBuilder("<?xml version=\"1.0\"?>\r\n<PreviewData xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\">\r\n  <Superelevation>\r\n    <CrossSlopes>\r\n");
            foreach (var lado in new[] { "Left", "Right" })
                foreach (var seg in new[] { "InsideLane", "InsideShoulder", "OutsideLane", "OutsideShoulder" })
                    sb.Append("      <PreviewCrossSlope CrossSegmentType=\"" + lado + seg + "\" Slope=\"" + (seg.EndsWith("Lane") ? "-0.02" : "-0.04") + "\" IsDefined=\"true\" />\r\n");
            sb.Append("    </CrossSlopes>\r\n  </Superelevation>\r\n  <Cant>\r\n    <CantParams>\r\n      <PreviewCantParam Name=\"CantPivotType\" Value=\"CenterLine\" />\r\n      <PreviewCantParam Name=\"LeftRail\" Value=\"\" />\r\n      <PreviewCantParam Name=\"LeftRailDeltaElevation\" Value=\"0\" />\r\n      <PreviewCantParam Name=\"RightRail\" Value=\"\" />\r\n      <PreviewCantParam Name=\"RightRailDeltaElevation\" Value=\"0\" />\r\n    </CantParams>\r\n  </Cant>\r\n</PreviewData>");
            return sb.ToString();
        }

        private static string Emd(DefinicionPkt def)
        {
            var sb = new StringBuilder("<?xml version=\"1.0\"?>\r\n<EnumData xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\">\r\n  <EnumDatas>\r\n    <Groups>\r\n");
            foreach (var p in def.Parametros.Where(x => x.Tipo == "lista"))
            {
                sb.Append("      <EnumGroup Name=\"" + E(p.Nombre) + "\">\r\n        <Items>\r\n");
                foreach (var o in p.Opciones) sb.Append("          <EnumItem Name=\"" + E(o.Nombre) + "\" DisplayName=\"" + E(o.Etiqueta ?? o.Nombre) + "\" Key=\"" + o.Clave + "\" />\r\n");
                sb.Append("        </Items>\r\n      </EnumGroup>\r\n");
            }
            sb.Append("    </Groups>\r\n    <DefinedVariables>\r\n");
            foreach (var v in Variables(def.Pasos).Select(x => x.Nombre).Distinct(StringComparer.OrdinalIgnoreCase)) sb.Append("      <string>" + E(v) + "</string>\r\n");
            sb.Append("    </DefinedVariables>\r\n  </EnumDatas>\r\n</EnumData>");
            return sb.ToString();
        }

        private static string Cdmd(DefinicionPkt def)
        {
            var codigos = new Dictionary<string, (bool p, bool l, bool s)>(StringComparer.Ordinal);
            void Sumar(IEnumerable<PasoPkt> pasos)
            {
                foreach (var x in pasos)
                {
                    foreach (var c in x.Codigos)
                    {
                        codigos.TryGetValue(c, out var f);
                        codigos[c] = (f.p || x is PasoPunto || x is PasoInterseccion, f.l || x is PasoEnlace || x is PasoCurva, f.s || x is PasoForma);
                    }
                    if (x is PasoSi si) { Sumar(si.Entonces); Sumar(si.SiNo); }
                    if (x is PasoSegun sg) foreach (var c in sg.Casos.Values) Sumar(c);
                }
            }
            Sumar(def.Pasos);
            var sb = new StringBuilder("<?xml version=\"1.0\"?>\r\n<CodeData xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\">\r\n  <CodeItems>\r\n");
            foreach (var kv in codigos)
            {
                string b(bool v) => v ? "true" : "false";
                sb.Append("    <CodeItem Name=\"" + E(kv.Key) + "\" Point=\"" + b(kv.Value.p) + "\" Link=\"" + b(kv.Value.l) + "\" Shape=\"" + b(kv.Value.s) + "\" Category=\"" + E(def.Nombre) + "\">\r\n");
                sb.Append("      <OldName>" + E(kv.Key) + "</OldName>\r\n      <OldPoint>" + b(kv.Value.p) + "</OldPoint>\r\n      <OldLink>" + b(kv.Value.l) + "</OldLink>\r\n      <OldShape>" + b(kv.Value.s) + "</OldShape>\r\n    </CodeItem>\r\n");
            }
            sb.Append("  </CodeItems>\r\n</CodeData>");
            return sb.ToString();
        }

        private static IEnumerable<PasoVariable> Variables(IEnumerable<PasoPkt> pasos)
        {
            foreach (var p in pasos)
            {
                if (p is PasoVariable v) yield return v;
                if (p is PasoSi s) foreach (var x in Variables(s.Entonces.Concat(s.SiNo))) yield return x;
                if (p is PasoSegun g) foreach (var x in Variables(g.Casos.Values.SelectMany(c => c))) yield return x;
            }
        }

        // ------------------------------------------------------------------ XAML
        private sealed class Escritor
        {
            public readonly List<string> Nodos = new List<string>();
            /// <summary>ActivityId de cada paso, en el orden en que aparecen (como los numera Composer).</summary>
            public readonly Dictionary<PasoPkt, int> Actividades = new Dictionary<PasoPkt, int>();
            public int Id;
            public string NuevoNodo() => "__ReferenceID" + (Id++);
        }

        private const string Comunes = " ShowErrors=\"True\" SubassemblyErrorCenter=\"[SubassemblyErrorCenter]\" SubassemblyRunMode=\"[SubassemblyRunMode]\"";

        public static string Xaml(DefinicionPkt def)
        {
            var sb = new StringBuilder();
            sb.Append("<Activity mc:Ignorable=\"sads sap\" x:Class=\"Subassembly\" this:Subassembly.Side=\"[new EnumType(0, &quot;Right&quot;, &quot;Side&quot;)]\"");
            foreach (var p in def.Parametros) sb.Append(" this:Subassembly." + p.Nombre + "=\"" + DefectoXaml(p) + "\"");
            sb.Append("\r\n xmlns=\"http://schemas.microsoft.com/netfx/2009/xaml/activities\"\r\n xmlns:asa=\"clr-namespace:Autodesk.SubassemblyComposer.API;assembly=Subassembly.API\"\r\n xmlns:asa1=\"clr-namespace:Autodesk.SubassemblyComposer.API;assembly=Subassembly.WorkflowEngine\"\r\n xmlns:asa2=\"clr-namespace:Autodesk.SubassemblyComposer.ActivityLibrary;assembly=Subassembly.ActivityLibrary\"\r\n xmlns:asw=\"clr-namespace:Autodesk.SubassemblyComposer.WorkflowEngine;assembly=Subassembly.WorkflowEngine\"\r\n xmlns:av=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"\r\n xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"\r\n xmlns:mva=\"clr-namespace:Microsoft.VisualBasic.Activities;assembly=System.Activities\"\r\n xmlns:s=\"clr-namespace:System;assembly=mscorlib\"\r\n xmlns:sa=\"clr-namespace:System.Activities;assembly=System.Activities\"\r\n xmlns:sads=\"http://schemas.microsoft.com/netfx/2010/xaml/activities/debugger\"\r\n xmlns:sap=\"http://schemas.microsoft.com/netfx/2009/xaml/activities/presentation\"\r\n xmlns:scg=\"clr-namespace:System.Collections.Generic;assembly=mscorlib\"\r\n xmlns:this=\"clr-namespace:\"\r\n xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">\r\n");
            sb.Append("  <x:Members>\r\n    <x:Property Name=\"Geometry\" Type=\"InOutArgument(asw:Geometry)\" />\r\n    <x:Property Name=\"SubassemblyErrorCenter\" Type=\"InOutArgument(asw:SubassemblyErrorCenter)\" />\r\n    <x:Property Name=\"SubassemblyRunMode\" Type=\"InOutArgument(asw:SubassemblyRunMode)\" />\r\n");
            sb.Append(Propiedad("Side", "asw:EnumType", null));
            foreach (var p in def.Parametros) sb.Append(Propiedad(p.Nombre, TipoXaml(p), p.Etiqueta, !PktModelo.EsObjetivo(p.Tipo)));
            sb.Append("  </x:Members>\r\n  <mva:VisualBasic.Settings>Assembly references and imported namespaces serialized as XML namespaces</mva:VisualBasic.Settings>\r\n");
            sb.Append("  <Flowchart mva:VisualBasic.Settings=\"Assembly references and imported namespaces serialized as XML namespaces\">\r\n    <Flowchart.Variables>\r\n");
            var enumerados = EnumeradosFijos.Select(x => (x.clave, x.nombre)).ToList();
            foreach (var p in def.Parametros.Where(x => x.Tipo == "lista")) foreach (var o in p.Opciones) enumerados.Add((o.Clave, o.Nombre));
            foreach (var (clave, nombre) in enumerados.GroupBy(x => x.nombre, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).OrderBy(x => x.nombre, StringComparer.Ordinal))
                sb.Append("      <Variable x:TypeArguments=\"asw:EnumType\" Default=\"[new EnumType(" + clave + ", &quot;" + E(nombre) + "&quot;)]\" Modifiers=\"ReadOnly\" Name=\"" + E(nombre) + "\" />\r\n");
            foreach (var v in Variables(def.Pasos).GroupBy(x => x.Nombre, StringComparer.OrdinalIgnoreCase).Select(g => g.First()))
                sb.Append("      <Variable x:TypeArguments=\"" + TipoVariableXaml(v.Tipo) + "\" Name=\"" + E(v.Nombre) + "\" />\r\n");
            sb.Append("    </Flowchart.Variables>\r\n");
            var w = new Escritor();
            int siguienteId = 1;
            void Numerar(IEnumerable<PasoPkt> pasos)
            {
                foreach (var x in pasos)
                {
                    if (x is PasoSi si) { Numerar(si.Entonces); Numerar(si.SiNo); }
                    else if (x is PasoSegun sg) foreach (var c in sg.Casos.Values) Numerar(c);
                    else w.Actividades[x] = siguienteId++;
                }
            }
            Numerar(def.Pasos);
            string inicio = Cadena(def.Pasos, null, w, def);
            if (inicio != null) sb.Append("    <Flowchart.StartNode>\r\n      <x:Reference>" + inicio + "</x:Reference>\r\n    </Flowchart.StartNode>\r\n");
            foreach (var n in w.Nodos) sb.Append(n);
            sb.Append("  </Flowchart>\r\n</Activity>");
            return sb.ToString();
        }

        private static string Propiedad(string nombre, string tipo, string etiqueta, bool habilitado = true)
            => "    <x:Property Name=\"" + E(nombre) + "\" Type=\"InArgument(" + tipo + ")\">\r\n      <x:Property.Attributes>\r\n        <asw:EnabledFlag2Attribute EnabledFlag=\"" + (habilitado ? "True" : "False") + "\" />\r\n"
               + (etiqueta == null ? "" : "        <asw:DisplayName2Attribute DisplayName=\"" + E(etiqueta) + "\" />\r\n") + "      </x:Property.Attributes>\r\n    </x:Property>\r\n";

        private static string TipoXaml(ParametroPkt p)
        {
            switch (p.Tipo)
            {
                case "pendiente": return "asw:Slope";
                case "lista": return "asw:EnumType";
                case "entero": return "x:Int32";
                case "bool": return "x:Boolean";
                case "texto": return "x:String";
                case "objetivo_desfase": return "asw:OffsetTarget";
                case "objetivo_superficie": return "asw:SurfaceTarget";
                default: return "x:Double";
            }
        }

        private static string TipoVariableXaml(string t) => t == "entero" ? "x:Int32" : t == "bool" ? "x:Boolean" : t == "texto" ? "x:String" : "x:Double";
        private static string TipoVariableComposer(string t) => t == "entero" ? "Integer" : t == "bool" ? "Boolean" : t == "texto" ? "String" : "Double";

        private static string DefectoXaml(ParametroPkt p)
        {
            switch (p.Tipo)
            {
                case "pendiente": return "[new Slope(" + N(Convert.ToDouble(p.PorDefecto, CultureInfo.InvariantCulture)) + ")]";
                case "lista":
                    var o = p.Opciones.First(x => x.Nombre == (string)p.PorDefecto);
                    return "[new EnumType(" + o.Clave + ", &quot;" + E(o.Nombre) + "&quot;, &quot;" + E(p.Nombre) + "&quot;)]";
                case "bool": return (bool)p.PorDefecto ? "True" : "False";
                case "objetivo_desfase": return "[new PreviewOffsetTarget(&quot;" + E(p.Nombre) + "&quot;, False, " + N(Convert.ToDouble(p.PorDefecto, CultureInfo.InvariantCulture)) + ")]";
                case "objetivo_superficie": return "[new PreviewSurfaceTarget(&quot;" + E(p.Nombre) + "&quot;, True, 1000, -3, -1000, -3)]";
                default: return E(TextoDefecto(p));
            }
        }

        /// <summary>Escribe los nodos de una lista de pasos que termina en 'siguiente' (null = fin); devuelve el primero.</summary>
        private static string Cadena(List<PasoPkt> pasos, string siguiente, Escritor w, DefinicionPkt def)
        {
            string next = siguiente;
            for (int i = pasos.Count - 1; i >= 0; i--) next = Nodo(pasos[i], next, w, def);
            return next;
        }

        private static string Ref(string id) => id == null ? "" : "<x:Reference>" + id + "</x:Reference>";

        private static string Nodo(PasoPkt p, string siguiente, Escritor w, DefinicionPkt def)
        {
            string id = w.NuevoNodo();
            var sb = new StringBuilder();
            switch (p)
            {
                case PasoSi s:
                    string verdadero = Cadena(s.Entonces, siguiente, w, def), falso = Cadena(s.SiNo, siguiente, w, def);
                    sb.Append("    <FlowDecision x:Name=\"" + id + "\" Condition=\"" + E(Valor(s.Condicion)) + "\">\r\n");
                    if (verdadero != null) sb.Append("      <FlowDecision.True>" + Ref(verdadero) + "</FlowDecision.True>\r\n");
                    if (falso != null) sb.Append("      <FlowDecision.False>" + Ref(falso) + "</FlowDecision.False>\r\n");
                    sb.Append("    </FlowDecision>\r\n");
                    break;
                case PasoSegun g:
                    var par = def.Parametros.First(x => string.Equals(x.Nombre, g.Parametro, StringComparison.OrdinalIgnoreCase));
                    var casos = g.Casos.Select(kv => (op: par.Opciones.First(o => string.Equals(o.Nombre, kv.Key, StringComparison.OrdinalIgnoreCase)).Nombre, inicio: Cadena(kv.Value, siguiente, w, def))).ToList();
                    sb.Append("    <FlowSwitch x:TypeArguments=\"x:String\" x:Name=\"" + id + "\" Expression=\"[" + E(par.Nombre) + ".value]\">\r\n");
                    if (siguiente != null) sb.Append("      <FlowSwitch.Default>" + Ref(siguiente) + "</FlowSwitch.Default>\r\n");
                    foreach (var (op, inicio) in casos.Where(c => c.inicio != null))
                        sb.Append("      <x:Reference x:Key=\"" + E(op) + "\">" + inicio + "</x:Reference>\r\n");
                    sb.Append("    </FlowSwitch>\r\n");
                    break;
                default:
                    sb.Append("    <FlowStep x:Name=\"" + id + "\">\r\n");
                    sb.Append(Actividad(p, w));
                    if (siguiente != null) sb.Append("      <FlowStep.Next>" + Ref(siguiente) + "</FlowStep.Next>\r\n");
                    sb.Append("    </FlowStep>\r\n");
                    break;
            }
            w.Nodos.Add(sb.ToString());
            return id;
        }

        private static string Codigos(string elemento, List<string> codigos)
        {
            if (codigos.Count == 0) return "";
            var sb = new StringBuilder("        <asa2:" + elemento + ">\r\n          <scg:List x:TypeArguments=\"InArgument(x:String)\" Capacity=\"" + Math.Max(4, codigos.Count) + "\">\r\n");
            foreach (var c in codigos) sb.Append("            <InArgument x:TypeArguments=\"x:String\">" + E(c) + "</InArgument>\r\n");
            return sb.Append("          </scg:List>\r\n        </asa2:" + elemento + ">\r\n").ToString();
        }

        private static string Arg(string tipo, string clave, string valor) => "          <InArgument x:TypeArguments=\"" + tipo + "\" x:Key=\"" + clave + "\">" + valor + "</InArgument>\r\n";

        private static string Actividad(PasoPkt p, Escritor w)
        {
            int act = w.Actividades[p];
            var sb = new StringBuilder();
            switch (p)
            {
                case PasoVariable v:
                    sb.Append("      <asa2:InternalVariableDefine ActivityId=\"" + act + "\" DisplayName=\"" + E(v.Nombre) + " &lt;" + TipoVariableComposer(v.Tipo) + "&gt;\" OldVariableName=\"\"" + Comunes + " VariableName=\"" + E(v.Nombre) + "\" VariableType=\"" + TipoVariableComposer(v.Tipo) + "\">\r\n");
                    sb.Append("        <asa2:InternalVariableDefine.DefaultValue>\r\n          <InArgument x:TypeArguments=\"" + TipoVariableXaml(v.Tipo) + "\">" + E(Valor(v.Valor)) + "</InArgument>\r\n        </asa2:InternalVariableDefine.DefaultValue>\r\n");
                    sb.Append("        <asa2:InternalVariableDefine.Variable>\r\n          <OutArgument x:TypeArguments=\"" + TipoVariableXaml(v.Tipo) + "\">[" + E(v.Nombre) + "]</OutArgument>\r\n        </asa2:InternalVariableDefine.Variable>\r\n      </asa2:InternalVariableDefine>\r\n");
                    break;
                case PasoPunto pt:
                    string el = pt.Auxiliar ? "CreateAuxPoint" : "CreatePoint";
                    string modo = pt.Modo == "angulo" ? "AngleAndDistance" : pt.Modo == "interpolar" ? "InterpolatePoint" : "DeltaXAndDeltaY";
                    sb.Append("      <asa2:" + el + " AutoLinkCodes=\"{x:Null}\" AutoLinkGeometryName=\"{x:Null}\"" + (pt.Auxiliar ? " PointCodes=\"{x:Null}\"" : "") + (pt.Desde == null ? " FromPoint=\"{x:Null}\"" : "")
                        + " ActivityId=\"" + act + "\" ApplyAOR=\"False\" AutoLink=\"False\" DisplayName=\"" + E(pt.Nombre) + "\"" + (pt.Desde != null ? " FromPoint=\"" + E(pt.Desde) + "\"" : "")
                        + " Geometry=\"[Geometry]\" PointNumber=\"" + E(pt.Nombre) + "\" Positioning=\"" + modo + "\"" + Comunes.Replace(" SubassemblyErrorCenter", " Side=\"[Side]\" SubassemblyErrorCenter") + ">\r\n");
                    sb.Append("        <asa2:" + el + ".Arguments>\r\n");
                    if (pt.Modo == "angulo")
                    {
                        sb.Append(Arg("x:String", "AngleReferencePoint8", E(pt.ReferenciaAngulo ?? "")));
                        sb.Append(Arg("x:Boolean", "ReverseAngleReference8", pt.InvertirReferencia ? "True" : "False"));
                        sb.Append(Arg("x:Double", "Angle8", E(Valor(pt.Angulo))));
                        sb.Append(Arg("x:Double", "Distance8", E(Valor(pt.Distancia))));
                    }
                    else if (pt.Modo == "interpolar")
                    {
                        sb.Append(Arg("x:String", "DestPoint", E(pt.Hacia)));
                        sb.Append(Arg("x:Double", "InterpolateParam", E(Valor(pt.Fraccion))));
                    }
                    else
                    {
                        sb.Append(Arg("x:Double", "DeltaX1", E(Valor(pt.Dx))));
                        sb.Append(Arg("x:Double", "DeltaY1", E(Valor(pt.Dy))));
                    }
                    sb.Append("        </asa2:" + el + ".Arguments>\r\n");
                    if (!pt.Auxiliar) sb.Append(Codigos(el + ".PointCodes", pt.Codigos));
                    sb.Append("      </asa2:" + el + ">\r\n");
                    break;
                case PasoInterseccion ix:
                    sb.Append("      <asa2:LinkIntersection ActivityId=\"" + act + "\" CreationType=\"IntersectionTwoPointsSlope\" DisplayName=\"" + E(ix.Nombre) + "\" Geometry=\"[Geometry]\" Index=\"0\" PointNumber=\"" + E(ix.Nombre) + "\"" + Comunes.Replace(" SubassemblyErrorCenter", " Side=\"[Side]\" SubassemblyErrorCenter") + ">\r\n");
                    sb.Append("        <asa2:LinkIntersection.Arguments>\r\n");
                    sb.Append(Arg("x:String", "IntersectionTwoPointsSlope_Point1", E(ix.Punto1)));
                    sb.Append(Arg("x:Double", "IntersectionTwoPointsSlope_Slope1", E(Valor(ix.Pendiente1))));
                    sb.Append(Arg("x:String", "IntersectionTwoPointsSlope_Point2", E(ix.Punto2)));
                    sb.Append(Arg("x:Double", "IntersectionTwoPointsSlope_Slope2", E(Valor(ix.Pendiente2))));
                    sb.Append(Arg("x:Boolean", "IntersectionTwoPointsSlope_ExtendSlope1", ix.Extender1 ? "True" : "False"));
                    sb.Append(Arg("x:Boolean", "IntersectionTwoPointsSlope_ExtendSlope2", ix.Extender2 ? "True" : "False"));
                    sb.Append(Arg("x:Boolean", "IntersectionTwoPointsSlope_ReverseSlope1", "False"));
                    sb.Append(Arg("x:Boolean", "IntersectionTwoPointsSlope_ReverseSlope2", "False"));
                    sb.Append("        </asa2:LinkIntersection.Arguments>\r\n");
                    sb.Append(Codigos("LinkIntersection.PointCodes", ix.Codigos));
                    sb.Append("      </asa2:LinkIntersection>\r\n");
                    break;
                case PasoEnlace en:
                    sb.Append("      <asa2:CreateLink ActivityId=\"" + act + "\" ApplyAOR=\"False\" DisplayName=\"" + E(en.Nombre) + "\" EndPoint=\"" + E(en.A) + "\" Geometry=\"[Geometry]\" IsEnabled=\"True\" LinkNumber=\"" + E(en.Nombre) + "\"" + Comunes.Replace(" SubassemblyErrorCenter", " StartPoint=\"" + E(en.De) + "\" SubassemblyErrorCenter") + ">\r\n");
                    sb.Append(Codigos("CreateLink.LinkCodes", en.Codigos));
                    sb.Append("      </asa2:CreateLink>\r\n");
                    break;
                case PasoCurva cu:
                    sb.Append("      <asa2:CreateCurve ActivityId=\"" + act + "\" CreationType=\"Arc3Points\" DisplayName=\"" + E(cu.Nombre) + "\" EndPoint=\"" + E(cu.A) + "\" Geometry=\"[Geometry]\" LinkNumber=\"" + E(cu.Nombre) + "\" NoIncrements=\"" + cu.Segmentos + "\"" + Comunes.Replace(" SubassemblyErrorCenter", " Side=\"[Side]\" StartPoint=\"" + E(cu.De) + "\" SubassemblyErrorCenter") + ">\r\n");
                    sb.Append("        <asa2:CreateCurve.Arguments>\r\n" + Arg("x:String", "ArcPoint2", E(cu.Medio)) + "        </asa2:CreateCurve.Arguments>\r\n");
                    sb.Append(Codigos("CreateCurve.LinkCodes", cu.Codigos));
                    sb.Append("      </asa2:CreateCurve>\r\n");
                    break;
                case PasoForma f:
                    sb.Append("      <asa2:CreateShape ActivityId=\"" + act + "\" DisplayName=\"" + E(f.Nombre) + "\" Geometry=\"[Geometry]\" Links=\"" + E(string.Join(",", f.Enlaces)) + "\" ShapeNumber=\"" + E(f.Nombre) + "\"" + Comunes + ">\r\n");
                    sb.Append("        <asa2:CreateShape.ComponentNames>\r\n");
                    foreach (var l in f.Enlaces) sb.Append("          <x:String>" + E(l) + "</x:String>\r\n");
                    sb.Append("        </asa2:CreateShape.ComponentNames>\r\n");
                    sb.Append(Codigos("CreateShape.ShapeCodes", f.Codigos));
                    sb.Append("      </asa2:CreateShape>\r\n");
                    break;
                case PasoError er:
                    sb.Append("      <asa2:CustomErrorReportActivity ActivityId=\"" + act + "\" DisplayName=\"Report Error\" ErrorLevel=\"" + E(er.Nivel) + "\" Message=\"" + E(er.Mensaje) + "\"" + Comunes + " />\r\n");
                    break;
            }
            return sb.ToString();
        }
    }
}
