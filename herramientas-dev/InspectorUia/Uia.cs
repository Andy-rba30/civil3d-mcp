using System.Diagnostics;
using System.Text;
using System.Windows.Automation;

namespace InspectorUia;

/// <summary>
/// Lectura y manejo de las ventanas de acad.exe con UI Automation (System.Windows.Automation).
/// Los cuadros de Vehicle Tracking son diálogos Win32 (#32770) que UI Automation cuelga del marco principal de
/// Civil 3D; sus controles se identifican por su AutomationId (el número de control de Windows), que es fijo.
/// </summary>
static class Uia
{
    static readonly TreeWalker Walker = TreeWalker.RawViewWalker;

    public static int AcadPid()
    {
        var p = Process.GetProcessesByName("acad");
        if (p.Length == 0) throw new InvalidOperationException("Civil 3D (acad.exe) no está abierto.");
        if (p.Length > 1) throw new InvalidOperationException("Hay más de un acad.exe abierto; deja solo uno.");
        return p[0].Id;
    }

    public static AutomationElement MarcoPrincipal()
    {
        var pid = AcadPid();
        var tops = AutomationElement.RootElement.FindAll(TreeScope.Children,
            new PropertyCondition(AutomationElement.ProcessIdProperty, pid));
        foreach (AutomationElement t in tops)
            if (Seguro(() => t.Current.ClassName) == "AfxMDIFrame140u") return t;
        throw new InvalidOperationException("No encuentro la ventana principal de Civil 3D.");
    }

    /// <summary>Ventanas de primer nivel de acad y los diálogos (#32770) colgados de ellas, hasta 3 niveles.</summary>
    public static List<AutomationElement> Ventanas()
    {
        var pid = AcadPid();
        var res = new List<AutomationElement>();
        var tops = AutomationElement.RootElement.FindAll(TreeScope.Children,
            new PropertyCondition(AutomationElement.ProcessIdProperty, pid));
        foreach (AutomationElement t in tops)
        {
            res.Add(t);
            Agregar(t, 0);
        }
        return res;

        void Agregar(AutomationElement padre, int n)
        {
            if (n > 2) return;
            for (var k = Siguiente(padre, true); k != null; k = Siguiente(k, false))
            {
                bool esDialogo;
                try
                {
                    var c = k.Current;
                    esDialogo = c.ControlType == ControlType.Window &&
                        (c.ClassName == "#32770" || (c.FrameworkId == "WPF" && !string.IsNullOrEmpty(c.Name)));
                }
                catch (ElementNotAvailableException) { continue; }
                if (esDialogo)
                {
                    res.Add(k);
                    Agregar(k, n + 1);
                }
            }
        }
    }

    /// <summary>Diálogos #32770 abiertos (los de Vehicle Tracking y los mensajes).</summary>
    public static List<AutomationElement> Dialogos() =>
        Ventanas().Where(v => Seguro(() => v.Current.ClassName) == "#32770").ToList();

    /// <summary>Busca una ventana por handle (número) o por una parte de su título; el último diálogo que coincide.</summary>
    public static AutomationElement Ventana(string q)
    {
        if (long.TryParse(q, out var h) && h > 1000) return AutomationElement.FromHandle(new IntPtr(h));
        return Ventanas().LastOrDefault(v => Seguro(() => v.Current.Name)?.Contains(q, StringComparison.OrdinalIgnoreCase) == true)
            ?? throw new InvalidOperationException($"No hay ninguna ventana de Civil 3D con '{q}' en el título.");
    }

    public static AutomationElement BuscarVentana(string q) =>
        Dialogos().LastOrDefault(v => Seguro(() => v.Current.Name)?.Contains(q, StringComparison.OrdinalIgnoreCase) == true);

    /// <summary>
    /// Busca un control dentro de una ventana: primero por AutomationId exacto, luego por nombre exacto (sin '&amp;') y
    /// luego por nombre que contiene el texto. Con '/' recorre una ruta («Oeste (Oeste)/Niveles e inclinación»),
    /// expandiendo cada rama de árbol intermedia.
    /// </summary>
    public static AutomationElement Buscar(AutomationElement raiz, string q)
    {
        if (q.Contains('/'))
        {
            var actual = raiz;
            var partes = q.Split('/');
            for (int i = 0; i < partes.Length; i++)
            {
                actual = Buscar(actual, partes[i]);
                // Solo se expanden ramas de árbol: expandir un desplegable abriría su lista en pantalla
                if (i < partes.Length - 1 && actual.Current.ControlType == ControlType.TreeItem &&
                    actual.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var ec))
                {
                    try
                    {
                        var p = (ExpandCollapsePattern)ec;
                        if (p.Current.ExpandCollapseState == ExpandCollapseState.Collapsed) p.Expand();
                    }
                    catch (InvalidOperationException) { /* hoja: no se expande */ }
                }
            }
            return actual;
        }
        var todos = new List<AutomationElement>();
        Recoger(raiz, 0, todos);
        string Nombre(AutomationElement e) => (Seguro(() => e.Current.Name) ?? "").Replace("&", "");
        return todos.FirstOrDefault(e => Seguro(() => e.Current.AutomationId) == q)
            ?? todos.FirstOrDefault(e => Nombre(e) == q)
            ?? todos.FirstOrDefault(e => Nombre(e).Contains(q, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"No encuentro el control '{q}' en '{Seguro(() => raiz.Current.Name)}'.");
    }

    static void Recoger(AutomationElement x, int n, List<AutomationElement> lista)
    {
        if (n > 15) return;
        for (var k = Siguiente(x, true); k != null; k = Siguiente(k, false))
        {
            lista.Add(k);
            Recoger(k, n + 1, lista);
        }
    }

    // ------------------------------------------------------------------ descripción y volcado

    public static string Describir(AutomationElement x)
    {
        var c = x.Current;
        var patrones = string.Join(",", x.GetSupportedPatterns().Select(q => q.ProgrammaticName.Replace("PatternIdentifiers.Pattern", "")));
        var extra = new StringBuilder();
        if (x.TryGetCurrentPattern(ValuePattern.Pattern, out var v)) extra.Append($" valor='{Seguro(() => ((ValuePattern)v).Current.Value)}'");
        if (x.TryGetCurrentPattern(TogglePattern.Pattern, out var t)) extra.Append($" marcado={Seguro(() => ((TogglePattern)t).Current.ToggleState)}");
        if (x.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var s) && Seguro(() => ((SelectionItemPattern)s).Current.IsSelected)) extra.Append(" [elegido]");
        if (x.TryGetCurrentPattern(SelectionPattern.Pattern, out var s2))
            extra.Append(" eleccion=[" + string.Join("|", Seguro(() => ((SelectionPattern)s2).Current.GetSelection()) ?.Select(e => e.Current.Name) ?? []) + "]");
        var tipo = c.ControlType.ProgrammaticName.Replace("ControlType.", "");
        return $"{tipo} '{c.Name}' id='{c.AutomationId}' clase='{c.ClassName}' marco={c.FrameworkId} activo={c.IsEnabled} hwnd={c.NativeWindowHandle} [{patrones}]{extra}";
    }

    public static void Volcar(AutomationElement x, int nivel, int maximo, StringBuilder sb)
    {
        string linea;
        try { linea = Describir(x); }
        catch (ElementNotAvailableException) { return; }
        sb.AppendLine(new string(' ', nivel * 2) + linea);
        if (nivel >= maximo) return;
        for (var k = Siguiente(x, true); k != null; k = Siguiente(k, false)) Volcar(k, nivel + 1, maximo, sb);
    }

    // ------------------------------------------------------------------ acciones

    /// <summary>Invoke. Un botón que abre otra ventana modal puede no volver: se espera como mucho 5 s.</summary>
    public static void Pulsar(AutomationElement e)
    {
        if (!e.Current.IsEnabled) throw new InvalidOperationException($"El botón '{e.Current.Name}' está desactivado.");
        var p = (InvokePattern)e.GetCurrentPattern(InvokePattern.Pattern);
        var tarea = Task.Run(p.Invoke);
        if (!tarea.Wait(5000)) Console.Error.WriteLine($"(el botón '{e.Current.Name}' no volvió en 5 s: probablemente abrió otra ventana modal)");
    }

    public static string Escribir(AutomationElement e, string valor)
    {
        var p = (ValuePattern)e.GetCurrentPattern(ValuePattern.Pattern);
        p.SetValue(valor);
        return p.Current.Value;
    }

    public static string LeerValor(AutomationElement e) =>
        e.TryGetCurrentPattern(ValuePattern.Pattern, out var v) ? ((ValuePattern)v).Current.Value : e.Current.Name;

    public static void Elegir(AutomationElement e)
    {
        var p = (SelectionItemPattern)e.GetCurrentPattern(SelectionItemPattern.Pattern);
        var tarea = Task.Run(p.Select);
        tarea.Wait(5000);
    }

    public static void Expandir(AutomationElement e) =>
        ((ExpandCollapsePattern)e.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Expand();

    public static ToggleState Marcar(AutomationElement e, bool si)
    {
        var p = (TogglePattern)e.GetCurrentPattern(TogglePattern.Pattern);
        var quiero = si ? ToggleState.On : ToggleState.Off;
        for (int i = 0; i < 3 && p.Current.ToggleState != quiero; i++) p.Toggle();
        return p.Current.ToggleState;
    }

    // ------------------------------------------------------------------ línea de comandos (solo lectura)

    /// <summary>
    /// Texto que muestra la línea de comandos de Civil 3D (nombre del comando y petición). Solo se lee: escribir en su
    /// cuadro con ValuePattern cambia el texto visible pero AutoCAD no lo recibe (validado el 30/11/2026).
    /// </summary>
    public static string LeerLineaComandos()
    {
        var marco = MarcoPrincipal();
        var control = BuscarClase(marco, "CommandLineControl", 0);
        if (control == null) return "";
        var textos = new List<string>();
        for (var k = Siguiente(control, true); k != null; k = Siguiente(k, false))
        {
            try
            {
                var c = k.Current;
                if (c.ControlType == ControlType.Text && !c.IsOffscreen && !string.IsNullOrWhiteSpace(c.Name)) textos.Add(c.Name);
            }
            catch (ElementNotAvailableException) { }
        }
        return string.Join(" | ", textos);
    }

    /// <summary>
    /// Vacía el cuadro de texto de la línea de comandos si tiene algo y devuelve lo que tenía. Un texto puesto ahí con
    /// UI Automation no llega a AutoCAD, pero se queda en el cuadro; en la prueba del 30/11/2026, con
    /// «ROUNDABOUTADDAPPROACH» olvidado ahí, se lanzó un EXPORTTOAUTOCAD2000 que nadie pidió (causa probable, no probada).
    /// </summary>
    public static string VaciarCuadroComandos()
    {
        var control = BuscarClase(MarcoPrincipal(), "CommandLineControl", 0);
        if (control == null) return "";
        var lista = new List<AutomationElement>();
        Recoger(control, 0, lista);
        var cuadro = lista.FirstOrDefault(e => e.Current.ControlType == ControlType.Edit && e.TryGetCurrentPattern(ValuePattern.Pattern, out _));
        if (cuadro == null) return "";
        var vp = (ValuePattern)cuadro.GetCurrentPattern(ValuePattern.Pattern);
        var antes = vp.Current.Value;
        if (!string.IsNullOrEmpty(antes)) vp.SetValue("");
        return antes;
    }

    /// <summary>Últimas líneas del historial de la línea de comandos (TextPattern del visor del historial).</summary>
    public static string LeerHistorial(int lineas)
    {
        var visor = BuscarClase(MarcoPrincipal(), "HistoryViewer", 0);
        if (visor == null) return "";
        var lista = new List<AutomationElement>();
        Recoger(visor, 0, lista);
        var doc = lista.FirstOrDefault(e => e.TryGetCurrentPattern(TextPattern.Pattern, out _) && e.Current.ClassName == "Document")
            ?? lista.FirstOrDefault(e => e.TryGetCurrentPattern(TextPattern.Pattern, out _));
        if (doc == null) return "";
        var texto = ((TextPattern)doc.GetCurrentPattern(TextPattern.Pattern)).DocumentRange.GetText(-1);
        var partes = texto.Split('\n').Select(s => s.TrimEnd('\r')).Where(s => s.Length > 0).ToArray();
        return string.Join("\n", partes.Skip(Math.Max(0, partes.Length - lineas)));
    }

    static AutomationElement BuscarClase(AutomationElement x, string clase, int n)
    {
        if (n > 3) return null;
        for (var k = Siguiente(x, true); k != null; k = Siguiente(k, false))
        {
            if (Seguro(() => k.Current.ClassName) == clase) return k;
            var r = BuscarClase(k, clase, n + 1);
            if (r != null) return r;
        }
        return null;
    }

    // ------------------------------------------------------------------ esperas

    public static T Esperar<T>(Func<T> condicion, int ms, string que) where T : class
    {
        var reloj = Stopwatch.StartNew();
        while (reloj.ElapsedMilliseconds < ms)
        {
            T r = null;
            try { r = condicion(); } catch (ElementNotAvailableException) { } catch (InvalidOperationException) { }
            if (r != null) return r;
            Thread.Sleep(200);
        }
        throw new TimeoutException($"Pasaron {ms / 1000} s esperando {que}.");
    }

    public static void EsperarQue(Func<bool> condicion, int ms, string que) =>
        Esperar(() => condicion() ? "" : null, ms, que);

    // ------------------------------------------------------------------ utilidades

    static AutomationElement Siguiente(AutomationElement e, bool primerHijo)
    {
        try { return primerHijo ? Walker.GetFirstChild(e) : Walker.GetNextSibling(e); }
        catch (ElementNotAvailableException) { return null; }
    }

    static T Seguro<T>(Func<T> f)
    {
        try { return f(); } catch (ElementNotAvailableException) { return default; } catch (InvalidOperationException) { return default; }
    }
}
