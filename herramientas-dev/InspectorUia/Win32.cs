using System.Runtime.InteropServices;
using System.Text;

namespace InspectorUia;

/// <summary>
/// Entrada de teclado para la línea de comandos de Civil 3D sin puntero ni foco: caracteres (WM_CHAR) enviados con
/// PostMessage a la ventana de la vista del dibujo activo. AutoCAD pasa lo que se escribe en la vista a la línea de
/// comandos, igual que cuando el usuario teclea con el dibujo delante. Validado el 30/11/2026 con
/// ROUNDABOUTCREATE y ROUNDABOUTADDAPPROACH (elegir líneas y la glorieta por un punto, y Enter para terminar).
/// </summary>
static class Win32
{
    const uint WM_CHAR = 0x0102;
    const uint WM_MDIGETACTIVE = 0x0229;

    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr padre, IntPtr despues, string clase, string titulo);
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h, EnumProc p, IntPtr l);

    static string Clase(IntPtr h)
    {
        var s = new StringBuilder(256);
        GetClassName(h, s, 256);
        return s.ToString();
    }

    /// <summary>
    /// Ventana de la vista del dibujo activo: el hijo MDI activo del marco principal y, dentro, la ventana padre de
    /// la superficie de dibujo (clase ACADDM_CHILD_...).
    /// </summary>
    public static IntPtr VistaActiva()
    {
        var marco = new IntPtr(Uia.MarcoPrincipal().Current.NativeWindowHandle);
        var mdi = FindWindowEx(marco, IntPtr.Zero, "MDIClient", null);
        if (mdi == IntPtr.Zero) throw new InvalidOperationException("No encuentro el área de dibujos (MDIClient) de Civil 3D.");
        var hijo = SendMessage(mdi, WM_MDIGETACTIVE, IntPtr.Zero, IntPtr.Zero);
        if (hijo == IntPtr.Zero) throw new InvalidOperationException("No hay ningún dibujo activo en Civil 3D.");
        IntPtr vista = IntPtr.Zero;
        EnumChildWindows(hijo, (h, _) =>
        {
            if (Clase(h).StartsWith("ACADDM_CHILD", StringComparison.Ordinal)) { vista = GetParent(h); return false; }
            return true;
        }, IntPtr.Zero);
        if (vista == IntPtr.Zero) throw new InvalidOperationException("No encuentro la ventana de la vista del dibujo activo.");
        return vista;
    }

    /// <summary>
    /// Teclea un texto en la línea de comandos. '\n' es Enter y '\x1B' es ESC. Cada línea va seguida de una pausa
    /// corta para que AutoCAD la procese antes de la siguiente.
    /// </summary>
    public static void Teclear(string texto)
    {
        var vista = VistaActiva();
        foreach (var ch in texto)
        {
            var c = ch == '\n' ? '\r' : ch;
            PostMessage(vista, WM_CHAR, new IntPtr(c), new IntPtr(1));
            if (c == '\r' || c == '\x1B') Thread.Sleep(150);
        }
    }
}
