using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Automation;

namespace InspectorUia;

/// <summary>
/// Prototipo (1.26): crea una glorieta de Vehicle Tracking desde un JSON, sin puntero. Reparto del trabajo:
///  - ejecutar_comando del plugin lanza el comando con su nombre global (AECCROUNDABOUT...) y deja en la cola de entrada,
///    detrás del nombre, todo lo que pedirá la línea de comandos: el centro, el punto de la línea de cada brazo y el
///    Enter final. Vehicle Tracking toma cada entrada de la cola cuando se cierra el cuadro anterior;
///  - UI Automation rellena y pulsa los cuadros de Vehicle Tracking por el número de cada control;
///  - al final se verifica con el plugin (listar_alineamientos, listar_pvis).
/// No se teclea en la vista (Win32.Teclear): con WM_CHAR el primer brazo a veces no llegaba y el comando terminaba sin
/// brazos; con la cola, los tres brazos entraron a la primera (30/11/2026).
/// Seguridad: no hace nada si el dibujo activo no se llama como dice "dibujo" en el JSON, si hay un comando activo o
/// si ya hay un cuadro abierto. Con --simular solo hace esas comprobaciones y dice qué haría.
/// </summary>
static class Glorieta
{
    // Números de control (AutomationId) leídos con el inspector en Vehicle Tracking 2027 (30/11/2026)
    const string ArbolNormas = "3440", Continuar = "2073";
    const string Nombre = "1027", Diametro = "3112", Isla = "2721", Delantal = "2724";
    const string RamalNombre = "3181", AnchoEntrada = "3323", AnchoSalida = "3570";
    const string Aceptar = "1", Cancelar = "2", Aplicar = "12321", CerrarPropiedades = "2", No = "7";
    const string OrigenCota = "3563";
    const string AnilloCota = "3535", AnilloPlano = "3527", AnilloHaciaIcd = "3526", AnilloPeralte = "3536", AnilloWcb = "3537";
    const string BrazoCota = "3557", BrazoInclinacion = "3552", BrazoUsarArco = "3691", BrazoRadioArco = "3686";

    const string TExplorador = "Explorador de normas de rotonda", TDetalles = "Detalles de la nueva rotonda";
    const string TRamal = "Ramal nuevo", TPropiedades = "Propiedades de la rotonda";
    const string NoSePuedeUsar = "No se puede usar la entidad seleccionada para definir un ramal de acceso";

    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly List<object> Pasos = new();
    static readonly List<string> Avisos = new();
    static readonly Stopwatch Reloj = new();

    static void Paso(string que, object datos = null)
    {
        Pasos.Add(new { ms = Reloj.ElapsedMilliseconds, paso = que, datos });
        Console.Error.WriteLine($"[{Reloj.ElapsedMilliseconds,6} ms] {que}");
    }

    static string N(double v) => v.ToString("0.###", Inv);

    public static async Task<int> Ejecutar(string rutaJson, bool simular)
    {
        Reloj.Start();
        var p = Parametros.Leer(rutaJson);
        using var plugin = new Plugin();

        // ---------------------------------------------------------------- comprobaciones previas (no tocan nada)
        var ping = await plugin.Llamar("ping", new { });
        var activo = Path.GetFileName(ping?["dibujo"]?.ToString() ?? "");
        if (!string.Equals(activo, p.Dibujo, StringComparison.OrdinalIgnoreCase))
            return Fallo($"El dibujo activo es '{activo}' y el JSON pide '{p.Dibujo}': no se toca nada. Activa el dibujo de prueba con abrir_dibujo.");
        if (await plugin.Variable("CMDACTIVE") != "0")
            return Fallo("Hay un comando activo en Civil 3D: termínalo o cancélalo antes.");
        var abiertos = Uia.Dialogos();
        if (abiertos.Count > 0)
            return Fallo("Ya hay un cuadro de diálogo abierto en Civil 3D: " + string.Join(", ", abiertos.Select(d => "'" + d.Current.Name + "'")));
        Paso("comprobaciones previas", new { dibujo = activo });
        if (!simular)
        {
            var resto = Uia.VaciarCuadroComandos();
            if (!string.IsNullOrEmpty(resto)) Avisos.Add($"El cuadro de la línea de comandos tenía «{resto}» y se vació antes de empezar.");
        }

        if (simular)
        {
            Salida(new
            {
                ok = true, simulado = true, dibujo = activo,
                haria = new List<string>
                {
                    $"ejecutar_comando: AECCROUNDABOUTCREATE con el centro {N(p.Centro[0])},{N(p.Centro[1])} en la cola",
                    $"{TExplorador}: {p.NormaGrupo} → {p.NormaNombre}, Continuar (y «No» si pregunta por la norma por defecto)",
                    $"{TDetalles}: nombre '{p.Nombre}'" + (p.Delantal is double d ? $", delantal {N(d)}" : "") +
                        (p.IslaCentral is double i ? $", isla {N(i)}" : "") + (p.DiametroInscrito is double icd ? $", diámetro inscrito {N(icd)}" : "") + ", Aceptar",
                    $"{p.Brazos.Count} brazos: " + string.Join("; ", p.Brazos.Select(b => $"'{b.Nombre}' por el punto {N(b.Punto[0])},{N(b.Punto[1])}")),
                    p.Anillo != null || p.Brazos.Any(b => b.Niveles != null)
                        ? "ROUNDABOUTEDIT: Niveles e inclinación del anillo y de los brazos que los traen, Aplicar y Cerrar"
                        : "sin ROUNDABOUTEDIT (no hay niveles en el JSON)",
                    "verificar con listar_alineamientos y listar_pvis",
                },
                pasos = Pasos,
            });
            return 0;
        }

        try
        {
            var creada = await Crear(plugin, p);
            if (p.Anillo != null || p.Brazos.Any(b => b.Niveles != null))
                await Editar(plugin, p, creada.Diametro);
            var verificacion = await Verificar(plugin, p);
            bool ok = verificacion.Item1;
            Salida(new { ok, glorieta = p.Nombre, detalles = creada.Leidos, verificacion = verificacion.Item2, avisos = Avisos, pasos = Pasos, ms = Reloj.ElapsedMilliseconds });
            return ok ? 0 : 3;
        }
        catch (Exception ex)
        {
            var volcado = VolcarAbiertos();
            var rescate = await Rescatar(plugin);
            Salida(new
            {
                ok = false, error = ex.Message, tipo = ex.GetType().Name,
                linea_comandos = Seguro(Uia.LeerLineaComandos),
                historial = Seguro(() => Uia.LeerHistorial(8))?.Split('\n'),
                volcado_ventanas = volcado, rescate, avisos = Avisos, pasos = Pasos,
                nota = "Lo que Vehicle Tracking llegó a crear sigue en el dibujo: quítalo con _.UNDO 1 (una entrada por comando) o revisa el dibujo.",
            });
            return 2;
        }
    }

    // ---------------------------------------------------------------- ROUNDABOUTCREATE

    record Creada(double Diametro, object Leidos);

    static async Task<Creada> Crear(Plugin plugin, Parametros p)
    {
        // Toda la entrada de la línea de comandos va en la cola: centro, el punto de la línea de cada brazo y un Enter
        // vacío que termina los brazos. Vehicle Tracking la toma después de cada cuadro.
        var comando = $"AECCROUNDABOUTCREATE\n{N(p.Centro[0])},{N(p.Centro[1])}\n" +
            string.Concat(p.Brazos.Select(b => $"{N(b.Punto[0])},{N(b.Punto[1])}\n")) + "\n";
        var historialAntes = Uia.LeerHistorial(400);
        var tarea = plugin.Llamar("ejecutar_comando", new { comando, timeout_s = 300 });
        Paso("ejecutar_comando enviado", new { comando = comando.Replace("\n", "⏎") });

        var primera = Uia.Esperar(() => Uia.BuscarVentana(TExplorador) ?? Uia.BuscarVentana(TDetalles), 30000,
            $"el cuadro '{TExplorador}' o '{TDetalles}'");
        if (primera.Current.Name.Contains(TExplorador))
        {
            var norma = Uia.Buscar(Uia.Buscar(primera, ArbolNormas), $"{p.NormaGrupo}/{p.NormaNombre}");
            Uia.Elegir(norma);
            var continuar = Uia.Buscar(primera, Continuar);
            Uia.EsperarQue(() => continuar.Current.IsEnabled, 5000, "que se active «Continuar»");
            Paso("norma elegida", new { grupo = p.NormaGrupo, norma = p.NormaNombre });
            Uia.Pulsar(continuar);

            var siguiente = Uia.Esperar(() => Uia.BuscarVentana(TDetalles) ?? MensajeNormaPorDefecto(), 20000,
                $"el cuadro '{TDetalles}'");
            if (!siguiente.Current.Name.Contains(TDetalles))
            {
                // Primera vez en esta instalación: pregunta si la norma debe ser la norma por defecto. «No», para no
                // cambiar la configuración del usuario.
                Paso("mensaje de norma por defecto: No");
                Uia.Pulsar(Uia.Buscar(siguiente, No));
            }
        }

        var det = Uia.Esperar(() => Uia.BuscarVentana(TDetalles), 20000, $"el cuadro '{TDetalles}'");
        Uia.Escribir(Uia.Buscar(det, Nombre), p.Nombre);
        // Diámetro inscrito, isla y delantal dependen entre sí: el último que se escribe manda y el cuadro recalcula
        // el otro (ICD 40 tras isla 20 dejó la isla en 19,0). Se escriben delantal, isla y diámetro, en ese orden.
        if (p.Delantal is double del) Uia.Escribir(Uia.Buscar(det, Delantal), N(del));
        if (p.IslaCentral is double isla) Uia.Escribir(Uia.Buscar(det, Isla), N(isla));
        if (p.DiametroInscrito is double icd) Uia.Escribir(Uia.Buscar(det, Diametro), N(icd));
        var leidos = new
        {
            nombre = Uia.LeerValor(Uia.Buscar(det, Nombre)),
            diametro_inscrito = Uia.LeerValor(Uia.Buscar(det, Diametro)),
            isla_central = Uia.LeerValor(Uia.Buscar(det, Isla)),
            delantal = Uia.LeerValor(Uia.Buscar(det, Delantal)),
        };
        Comparar("diametro_inscrito", p.DiametroInscrito, leidos.diametro_inscrito);
        Comparar("isla_central", p.IslaCentral, leidos.isla_central);
        Comparar("delantal", p.Delantal, leidos.delantal);
        Paso("detalles rellenados", leidos);
        Uia.Pulsar(Uia.Buscar(det, Aceptar));
        Uia.EsperarQue(() => Uia.BuscarVentana(TDetalles) == null, 10000, $"que se cierre '{TDetalles}'");

        foreach (var b in p.Brazos)
        {
            // O se abre «Ramal nuevo», o Civil 3D rechaza lo que eligió el punto (otro objeto en ese mismo punto: el
            // eje, o una etiqueta de PK del eje, se elige antes que la línea; validado el 30/11/2026). Con la cola, un
            // rechazo haría que el punto siguiente se tomara para este brazo: se para en cuanto aparece.
            var ramal = Uia.Esperar(() =>
            {
                var r = Uia.BuscarVentana(TRamal);
                if (r != null) return r;
                if (Nuevo(historialAntes).Contains(NoSePuedeUsar))
                    throw new ArgumentException(
                        $"El punto {N(b.Punto[0])},{N(b.Punto[1])} del brazo '{b.Nombre}' no elige su línea: Civil 3D dice «{NoSePuedeUsar}». " +
                        "Hay otro objeto en ese punto (el eje o una etiqueta de PK): usa otro punto de la línea, lejos de las marcas de PK, o apaga las demás capas.");
                return null;
            }, 20000, $"el cuadro '{TRamal}' del brazo '{b.Nombre}' (¿hay una línea en {N(b.Punto[0])},{N(b.Punto[1])} y se ve en pantalla?)");
            Uia.Escribir(Uia.Buscar(ramal, RamalNombre), b.Nombre);
            if (b.AnchoEntrada is double ae) Uia.Escribir(Uia.Buscar(ramal, AnchoEntrada), N(ae));
            if (b.AnchoSalida is double asal) Uia.Escribir(Uia.Buscar(ramal, AnchoSalida), N(asal));
            Paso($"brazo '{b.Nombre}'", new
            {
                nombre = Uia.LeerValor(Uia.Buscar(ramal, RamalNombre)),
                ancho_carril_entrada = Uia.LeerValor(Uia.Buscar(ramal, AnchoEntrada)),
                ancho_carril_salida = Uia.LeerValor(Uia.Buscar(ramal, AnchoSalida)),
            });
            var h = ramal.Current.NativeWindowHandle;
            Uia.Pulsar(Uia.Buscar(ramal, Aceptar));
            Uia.EsperarQue(() => Uia.Dialogos().All(d => d.Current.NativeWindowHandle != h), 10000, $"que se cierre '{TRamal}'");
        }

        // El Enter vacío de la cola termina los brazos y el comando
        await EsperarFinComando(plugin, "ROUNDABOUTCREATE", 60000);
        if (Nuevo(historialAntes).Contains(NoSePuedeUsar))
            throw new InvalidOperationException($"Civil 3D rechazó la línea de algún brazo («{NoSePuedeUsar}»): los brazos pueden haber quedado cambiados. Quita la glorieta con _.UNDO 1 y revisa los puntos.");
        Paso("ROUNDABOUTCREATE terminado", new { resultado = await Resultado(tarea) });
        return new Creada(double.TryParse(leidos.diametro_inscrito, NumberStyles.Float, Inv, out var d) ? d : p.DiametroInscrito ?? 40, leidos);
    }

    /// <summary>Lo que el historial de la línea de comandos tiene de más respecto a una lectura anterior.</summary>
    static string Nuevo(string antes)
    {
        var ahora = Uia.LeerHistorial(400);
        return ahora.Length > antes.Length && ahora.StartsWith(antes[..Math.Min(antes.Length, 200)], StringComparison.Ordinal)
            ? ahora[antes.Length..]
            : ahora;  // el historial se recortó: se mira entero (en el peor caso, un aviso de más)
    }

    static AutomationElement MensajeNormaPorDefecto() =>
        Uia.Dialogos().FirstOrDefault(d =>
        {
            try { return d.Current.Name == "Civil 3D" && Uia.Buscar(d, No) != null; }
            catch (InvalidOperationException) { return false; }
        });

    // ---------------------------------------------------------------- ROUNDABOUTEDIT: Niveles e inclinación

    static async Task Editar(Plugin plugin, Parametros p, double diametro)
    {
        // Se elige la glorieta por un punto de su círculo inscrito, en medio del mayor hueco entre brazos.
        var angulos = p.Brazos.Select(b => Math.Atan2(b.Punto[1] - p.Centro[1], b.Punto[0] - p.Centro[0])).OrderBy(a => a).ToList();
        double mejor = 0, hueco = -1;
        for (int i = 0; i < angulos.Count; i++)
        {
            var a1 = angulos[i];
            var a2 = i + 1 < angulos.Count ? angulos[i + 1] : angulos[0] + 2 * Math.PI;
            if (a2 - a1 > hueco) { hueco = a2 - a1; mejor = (a1 + a2) / 2; }
        }
        var r = diametro / 2;
        var px = p.Centro[0] + r * Math.Cos(mejor);
        var py = p.Centro[1] + r * Math.Sin(mejor);
        // Al terminar ROUNDABOUTCREATE la glorieta nueva queda seleccionada y ROUNDABOUTEDIT la toma sin pedir objeto:
        // el punto de la cola sobraba y caía en «Comando:», donde el autocompletado lo convirtió en EXPORTTOAUTOCAD2000
        // (contiene «2000»; 30/11/2026). Se vacía la selección antes, para que el punto se use para elegir.
        await plugin.Llamar("ejecutar_comando", new { comando = "(progn (sssetfirst nil nil) T)", lisp = true });
        var comando = $"AECCROUNDABOUTEDIT\n{px.ToString("0.###", Inv)},{py.ToString("0.###", Inv)}\n";
        var tarea = plugin.Llamar("ejecutar_comando", new { comando, timeout_s = 300 });
        Paso("ejecutar_comando enviado", new { comando = comando.Replace("\n", "⏎") });

        var win = Uia.Esperar(() => Uia.BuscarVentana(TPropiedades), 30000, $"el cuadro '{TPropiedades}'");
        if (!win.Current.Name.Contains(p.Nombre))
            throw new InvalidOperationException($"Se abrieron las propiedades de otra glorieta: '{win.Current.Name}'.");

        if (p.Anillo is NivelesAnillo a)
        {
            Uia.Elegir(Uia.Buscar(win, "Isla central/Niveles e inclinación"));
            Uia.Esperar(() => Uia.Buscar(win, AnilloCota), 5000, "la página Niveles e inclinación del anillo");
            Uia.Elegir(Uia.Buscar(win, $"{OrigenCota}/Elevación definida por el usuario"));
            Uia.Escribir(Uia.Buscar(win, AnilloCota), N(a.CotaCentro));
            if (a.PlanoInclinado)
            {
                Uia.Marcar(Uia.Buscar(win, AnilloPlano), true);
                if (a.PeraltePct is double pe) Uia.Escribir(Uia.Buscar(win, AnilloPeralte), N(pe));
                if (a.DireccionWcb is double wcb)
                {
                    // La dirección solo se puede escribir sin «Pendiente hacia el punto más bajo en ICD»
                    Uia.Marcar(Uia.Buscar(win, AnilloHaciaIcd), false);
                    Uia.Escribir(Uia.Buscar(win, AnilloWcb), N(wcb));
                }
            }
            else Uia.Marcar(Uia.Buscar(win, AnilloPlano), false);
            Paso("anillo: niveles e inclinación", new
            {
                cota_centro = Uia.LeerValor(Uia.Buscar(win, AnilloCota)),
                peralte_pct = Uia.LeerValor(Uia.Buscar(win, AnilloPeralte)),
                direccion_wcb = Uia.LeerValor(Uia.Buscar(win, AnilloWcb)),
            });
            AplicarCambios(win);
        }

        foreach (var b in p.Brazos.Where(b => b.Niveles != null))
        {
            var n = b.Niveles;
            Uia.Elegir(Uia.Buscar(win, $"{b.Nombre} ({b.Nombre})/Niveles e inclinación"));
            Uia.Esperar(() => Uia.Buscar(win, BrazoCota), 5000, $"la página Niveles e inclinación del brazo '{b.Nombre}'");
            Uia.Elegir(Uia.Buscar(win, $"{OrigenCota}/Elevación e inclinación definidas por el usuario"));
            Uia.Escribir(Uia.Buscar(win, BrazoCota), N(n.Cota));
            Uia.Escribir(Uia.Buscar(win, BrazoInclinacion), N(n.InclinacionPct));
            if (n.RadioArco is double ra)
            {
                Uia.Marcar(Uia.Buscar(win, BrazoUsarArco), true);
                Uia.Escribir(Uia.Buscar(win, BrazoRadioArco), N(ra));
            }
            else Uia.Marcar(Uia.Buscar(win, BrazoUsarArco), false);
            Paso($"brazo '{b.Nombre}': niveles e inclinación", new
            {
                cota = Uia.LeerValor(Uia.Buscar(win, BrazoCota)),
                inclinacion_pct = Uia.LeerValor(Uia.Buscar(win, BrazoInclinacion)),
                radio_arco = Uia.LeerValor(Uia.Buscar(win, BrazoRadioArco)),
            });
            AplicarCambios(win);
        }

        Uia.Pulsar(Uia.Buscar(win, CerrarPropiedades));
        await EsperarFinComando(plugin, "ROUNDABOUTEDIT", 60000);
        // Nada más debe quedar en marcha: si aparece un comando o un cuadro que no pedimos, se para aquí
        await Task.Delay(1500);
        var otro = await plugin.Variable("CMDNAMES");
        var cuadros = Uia.Dialogos().Select(x => x.Current.Name).ToList();
        if (otro.Length > 0 || cuadros.Count > 0)
            throw new InvalidOperationException($"Después de ROUNDABOUTEDIT quedó activo '{otro}' con los cuadros [{string.Join(", ", cuadros)}], que no se pidieron.");
        Paso("ROUNDABOUTEDIT terminado", new { resultado = await Resultado(tarea) });
    }

    static void AplicarCambios(AutomationElement win)
    {
        var aplicar = Uia.Buscar(win, Aplicar);
        if (!aplicar.Current.IsEnabled) { Avisos.Add("«Aplicar» estaba desactivado: el cuadro no vio cambios en esta página."); return; }
        Uia.Pulsar(aplicar);
        // Al aplicar, Vehicle Tracking recalcula la glorieta y vuelve a desactivar «Aplicar»
        Uia.EsperarQue(() => !aplicar.Current.IsEnabled, 60000, "que termine «Aplicar»");
    }

    // ---------------------------------------------------------------- verificación con el plugin

    static async Task<(bool, object)> Verificar(Plugin plugin, Parametros p)
    {
        var lista = await plugin.Llamar("listar_alineamientos", new { });
        var nombres = lista!.AsArray().Select(x => x?["nombre"]?.ToString()).ToHashSet();
        var brazos = new List<object>();
        bool ok = true;
        foreach (var b in p.Brazos)
        {
            var eje = $"Alineación central {p.Nombre} {b.Nombre}";
            bool existe = nombres.Contains(eje);
            double? cota0 = null;
            string error = null;
            if (existe && b.Niveles != null)
            {
                try
                {
                    var pvis = await plugin.Llamar("listar_pvis", new { alineamiento = eje, perfil = eje + " Niveles ajustados" });
                    cota0 = pvis!.AsArray()[0]?["cota"]?.GetValue<double>();
                }
                catch (Exception ex) { error = ex.Message; }
            }
            bool cumple = existe && (b.Niveles == null || (cota0 is double c && Math.Abs(c - b.Niveles.Cota) <= 0.001));
            ok &= cumple;
            brazos.Add(new { brazo = b.Nombre, eje, existe, cota_pedida = b.Niveles?.Cota, cota_pk0 = cota0, cumple, error });
        }
        Paso("verificación", new { ok });
        return (ok, new { brazos });
    }

    // ---------------------------------------------------------------- esperas, errores y rescate

    static async Task EsperarFinComando(Plugin plugin, string nombre, int ms)
    {
        var reloj = Stopwatch.StartNew();
        while (reloj.ElapsedMilliseconds < ms)
        {
            if (!(await plugin.Variable("CMDNAMES")).Contains(nombre, StringComparison.OrdinalIgnoreCase)) return;
            await Task.Delay(300);
        }
        throw new TimeoutException($"{nombre} seguía activo a los {ms / 1000} s. Línea de comandos: {Seguro(Uia.LeerLineaComandos)}");
    }

    static async Task<string> Resultado(Task<JsonNode> tarea)
    {
        // El servidor del plugin corta la respuesta a los 120 s aunque el comando siga: no es un fallo del comando
        var listo = await Task.WhenAny(tarea, Task.Delay(15000));
        if (listo != tarea) return "sin respuesta todavía";
        try { return tarea.Result?.ToString(); }
        catch (Exception ex) { return "error: " + ex.InnerException?.Message; }
    }

    static void Comparar(string campo, double? pedido, string leido)
    {
        if (pedido is not double v) return;
        if (!double.TryParse(leido, NumberStyles.Float, Inv, out var l) || Math.Abs(l - v) > 0.001)
            Avisos.Add($"{campo}: se pidió {N(v)} y el cuadro tiene {leido} (los campos dependen entre sí; manda el último escrito).");
    }

    static string VolcarAbiertos()
    {
        try
        {
            var sb = new StringBuilder();
            foreach (var d in Uia.Dialogos()) Uia.Volcar(d, 0, 30, sb);
            if (sb.Length == 0) return null;
            var ruta = Path.Combine(Path.GetTempPath(), $"glorieta_error_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
            File.WriteAllText(ruta, sb.ToString(), new UTF8Encoding(false));
            return ruta;
        }
        catch (Exception ex) { return "no se pudo volcar: " + ex.Message; }
    }

    /// <summary>Cierra los cuadros que hayan quedado abiertos (Cancelar o Cerrar) y, si sigue el comando, dos ESC.</summary>
    static async Task<List<string>> Rescatar(Plugin plugin)
    {
        var hecho = new List<string>();
        for (int vuelta = 0; vuelta < 5; vuelta++)
        {
            var d = Seguro(() => Uia.Dialogos().LastOrDefault());
            if (d == null) break;
            var titulo = Seguro(() => d.Current.Name);
            var boton = new[] { Cancelar, "1502", No }.Select(id => Seguro(() => Uia.Buscar(d, id))).FirstOrDefault(x => x != null);
            if (boton == null) { hecho.Add($"'{titulo}' sin botón para cerrar"); break; }
            hecho.Add($"'{titulo}': {Seguro(() => boton.Current.Name)}");
            Seguro(() => { Uia.Pulsar(boton); return ""; });
            Thread.Sleep(1000);
        }
        try
        {
            if ((await plugin.Variable("CMDNAMES")).Length > 0) { Win32.Teclear("\x1B\x1B"); hecho.Add("ESC ESC"); }
        }
        catch (Exception ex) { hecho.Add("no se pudo comprobar el comando: " + ex.Message); }
        return hecho;
    }

    static T Seguro<T>(Func<T> f) where T : class
    {
        try { return f(); } catch (Exception) { return null; }
    }

    static int Fallo(string mensaje)
    {
        Salida(new { ok = false, error = mensaje, pasos = Pasos });
        return 1;
    }

    static void Salida(object o) =>
        Console.WriteLine(JsonSerializer.Serialize(o, new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        }));
}

// ---------------------------------------------------------------- parámetros del JSON

sealed record NivelesBrazo(double Cota, double InclinacionPct, double? RadioArco);
sealed record NivelesAnillo(double CotaCentro, bool PlanoInclinado, double? PeraltePct, double? DireccionWcb);
sealed record Brazo(string Nombre, double[] Punto, double? AnchoEntrada, double? AnchoSalida, NivelesBrazo Niveles);

sealed class Parametros
{
    public string Dibujo, Nombre, NormaGrupo, NormaNombre;
    public double[] Centro;
    public double? DiametroInscrito, IslaCentral, Delantal;
    public List<Brazo> Brazos = new();
    public NivelesAnillo Anillo;

    public static Parametros Leer(string ruta)
    {
        var j = JsonNode.Parse(File.ReadAllText(ruta)) ?? throw new ArgumentException("JSON vacío.");
        var p = new Parametros
        {
            Dibujo = Texto(j, "dibujo"),
            Nombre = Texto(j, "nombre"),
            NormaGrupo = j["norma"]?["grupo"]?.ToString() ?? "Generic Roundabout Standard",
            NormaNombre = j["norma"]?["nombre"]?.ToString() ?? "Single Lane Roundabout",
            Centro = Punto(j["centro"], "centro"),
            DiametroInscrito = Numero(j["diametro_inscrito"], "diametro_inscrito"),
            IslaCentral = Numero(j["isla_central"], "isla_central"),
            Delantal = Numero(j["delantal"], "delantal"),
        };
        var brazos = j["brazos"]?.AsArray() ?? throw new ArgumentException("Falta 'brazos'.");
        if (brazos.Count < 1) throw new ArgumentException("'brazos' debe traer al menos un brazo.");
        foreach (var b in brazos)
        {
            NivelesBrazo n = null;
            if (b?["niveles"] is JsonNode nv)
                n = new NivelesBrazo(Numero(nv["cota"], "niveles.cota") ?? throw new ArgumentException("Falta niveles.cota."),
                    Numero(nv["inclinacion_pct"], "niveles.inclinacion_pct") ?? 0, Numero(nv["radio_arco"], "niveles.radio_arco"));
            var nombre = Texto(b, "nombre");
            if (p.Brazos.Any(x => x.Nombre.Equals(nombre, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException($"Brazo repetido: '{nombre}'.");
            p.Brazos.Add(new Brazo(nombre, Punto(b?["punto"], "brazos.punto"),
                Numero(b?["ancho_carril_entrada"], "ancho_carril_entrada"), Numero(b?["ancho_carril_salida"], "ancho_carril_salida"), n));
        }
        if (j["anillo"] is JsonNode a)
            p.Anillo = new NivelesAnillo(Numero(a["cota_centro"], "anillo.cota_centro") ?? throw new ArgumentException("Falta anillo.cota_centro."),
                a["plano_inclinado"]?.GetValue<bool>() ?? false, Numero(a["peralte_pct"], "anillo.peralte_pct"), Numero(a["direccion_wcb"], "anillo.direccion_wcb"));
        return p;
    }

    static string Texto(JsonNode j, string campo)
    {
        var s = j?[campo]?.ToString();
        if (string.IsNullOrWhiteSpace(s)) throw new ArgumentException($"Falta '{campo}'.");
        return s;
    }

    static double? Numero(JsonNode j, string campo)
    {
        if (j == null) return null;
        var v = j.GetValue<double>();
        if (!double.IsFinite(v)) throw new ArgumentException($"'{campo}' no es un número válido.");
        return v;
    }

    static double[] Punto(JsonNode j, string campo)
    {
        var a = j?.AsArray() ?? throw new ArgumentException($"Falta '{campo}' ([x, y]).");
        if (a.Count != 2) throw new ArgumentException($"'{campo}' debe ser [x, y].");
        return new[] { Numero(a[0], campo) ?? 0, Numero(a[1], campo) ?? 0 };
    }
}
