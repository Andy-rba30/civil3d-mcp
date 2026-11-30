using System.Text;
using System.Windows.Automation;
using InspectorUia;

// Inspector de UI Automation de Civil 3D (1.26). Uso: InspectorUia <orden> [argumentos]. Ver LEEME.md.
Console.OutputEncoding = Encoding.UTF8;
var orden = args.Length > 0 ? args[0] : "ayuda";
string Arg(int i, string porDefecto = null) => args.Length > i ? args[i] : porDefecto ?? throw new ArgumentException($"Falta el argumento {i} de '{orden}'. Usa: InspectorUia ayuda");

try
{
    switch (orden)
    {
        case "ventanas":
            foreach (var v in Uia.Ventanas()) Console.WriteLine(Uia.Describir(v));
            break;

        case "arbol":
            {
                var sb = new StringBuilder();
                Uia.Volcar(Uia.Ventana(Arg(1)), 0, int.Parse(Arg(2, "30")), sb);
                var salida = Arg(3, "");
                if (salida != "") { File.WriteAllText(salida, sb.ToString(), new UTF8Encoding(false)); Console.WriteLine($"escrito {salida}"); }
                else Console.Write(sb);
                break;
            }

        case "vigilar":
            {
                // Vuelca cada ventana nueva de acad en cuanto aparece, durante N segundos
                var vistas = new HashSet<int>(Uia.Ventanas().Select(v => v.Current.NativeWindowHandle));
                var fin = DateTime.Now.AddSeconds(int.Parse(Arg(1, "30")));
                var salida = Arg(2, "");
                while (DateTime.Now < fin)
                {
                    foreach (var v in Uia.Ventanas())
                    {
                        int h;
                        try { h = v.Current.NativeWindowHandle; } catch (ElementNotAvailableException) { continue; }
                        if (!vistas.Add(h)) continue;
                        var sb = new StringBuilder($"--- {DateTime.Now:HH:mm:ss.fff} ventana nueva\n");
                        Uia.Volcar(v, 0, 30, sb);
                        Console.Write(sb);
                        if (salida != "") File.AppendAllText(salida, sb.ToString(), new UTF8Encoding(false));
                    }
                    Thread.Sleep(250);
                }
                break;
            }

        case "linea":
            Console.WriteLine(Uia.LeerLineaComandos());
            break;

        case "historial":
            Console.WriteLine(Uia.LeerHistorial(int.Parse(Arg(1, "20"))));
            break;

        case "pulsar":
            {
                var e = Uia.Buscar(Uia.Ventana(Arg(1)), Arg(2));
                Console.WriteLine("pulsar: " + Uia.Describir(e));
                Uia.Pulsar(e);
                break;
            }

        case "expandir":
            {
                var e = Uia.Buscar(Uia.Ventana(Arg(1)), Arg(2));
                Uia.Expandir(e);
                Console.WriteLine("expandido: " + Uia.Describir(e));
                break;
            }

        case "elegir":
            {
                var e = Uia.Buscar(Uia.Ventana(Arg(1)), Arg(2));
                Uia.Elegir(e);
                Console.WriteLine("elegido: " + Uia.Describir(e));
                break;
            }

        case "escribir":
            {
                var e = Uia.Buscar(Uia.Ventana(Arg(1)), Arg(2));
                var valor = Arg(3, "");  // sin valor: vacía el campo (PowerShell no pasa "" a los programas)
                var queda = Uia.Escribir(e, valor);
                Console.WriteLine($"escrito: {Uia.Describir(e)}" + (queda != valor ? $"  (el cuadro dejó '{queda}')" : ""));
                break;
            }

        case "marcar":
            {
                var e = Uia.Buscar(Uia.Ventana(Arg(1)), Arg(2));
                Uia.Marcar(e, Arg(3) == "si");
                Console.WriteLine("marcado: " + Uia.Describir(e));
                break;
            }

        case "teclear":
            {
                // \n = Enter, \e = ESC (escritos tal cual en el argumento)
                var texto = Arg(1).Replace("\\n", "\n").Replace("\\e", "\x1B");
                Console.WriteLine($"vista: {Win32.VistaActiva()}");
                Win32.Teclear(texto);
                Thread.Sleep(500);
                Console.WriteLine("línea de comandos: " + Uia.LeerLineaComandos());
                break;
            }

        case "glorieta":
            return await Glorieta.Ejecutar(Arg(1), args.Contains("--simular"));

        default:
            Console.WriteLine("""
                InspectorUia: UI Automation de las ventanas de Civil 3D (acad.exe). Órdenes:
                  ventanas                               ventanas de acad y diálogos abiertos
                  arbol <ventana> [prof] [archivo]       vuelca el árbol de controles (ventana = parte del título o hwnd)
                  vigilar [segundos] [archivo]           vuelca cada ventana nueva en cuanto aparece
                  linea                                  lee la línea de comandos (comando y petición)
                  pulsar|expandir|elegir <ventana> <control>
                  escribir <ventana> <control> <valor>
                  marcar <ventana> <control> si|no
                  teclear <texto>                        teclea en la línea de comandos (\n = Enter, \e = ESC)
                  glorieta <json> [--simular]            prototipo: glorieta de Vehicle Tracking desde un JSON
                <control> = AutomationId (número de control), nombre, o ruta con '/' («Oeste (Oeste)/Niveles e inclinación»).
                """);
            break;
    }
    return 0;
}
catch (Exception ex)
{
    Console.WriteLine("ERROR: " + ex.Message);
    return 1;
}
