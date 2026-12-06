using System;
using System.Linq;

namespace ArbaMcp.Nucleo
{
    /// <summary>
    /// Texto que ejecutar_comando envía a la línea de comandos de Civil 3D (desde 1.10.1). En la línea de comandos un
    /// espacio o un salto de línea equivalen a Enter (salvo dentro de un texto), así que los espacios finales cierran
    /// las entradas de una orden interactiva: "_.PLINE 1000,2000 1300,2000  " termina la polilínea con el segundo
    /// espacio. Hasta 1.10.0 se recortaban (Trim) y la orden se quedaba esperando (informes 1.8.0 y 1.10.0, paso 0).
    /// Aquí no se toca AutoCAD: lo envía Herramientas.EjecutarComando con SendStringToExecute.
    /// </summary>
    public static class Comando
    {
        /// <summary>Separadores de la primera palabra (el nombre del comando), los mismos que hasta 1.10.0.</summary>
        private static readonly char[] Separadores = { ' ', '\n', '\r' };

        /// <summary>
        /// Prepara el texto del parámetro 'comando': quita los espacios y saltos de línea del principio (en la línea
        /// de comandos vacía, un espacio o un Enter repiten la última orden) y conserva los del final. Vacío, nulo o
        /// solo espacios: ArgumentException con el mismo texto que Argumentos.Requerido.
        /// </summary>
        public static string Preparar(string texto)
        {
            string t = (texto ?? "").TrimStart();
            if (t.Length == 0) throw new ArgumentException("Falta el parámetro obligatorio 'comando'.");
            return t;
        }

        /// <summary>
        /// Nombre global del comando, para reconocer sus eventos CommandWillStart/CommandEnded: la primera palabra sin
        /// '_' ni '.' iniciales y en mayúsculas ("_.PLINE 1000,2000  " → "PLINE"). Igual que hasta 1.10.0.
        /// </summary>
        public static string Nombre(string comando)
        {
            string primera = (comando ?? "").Split(Separadores, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
            return primera.TrimStart('_', '.').ToUpperInvariant();
        }

        /// <summary>True si el texto ya termina en espacio o salto de línea, es decir, si ya trae su Enter final.</summary>
        public static bool TerminaConEnter(string comando)
        {
            if (string.IsNullOrEmpty(comando)) return false;
            char ultimo = comando[comando.Length - 1];
            return ultimo == ' ' || ultimo == '\n' || ultimo == '\r';
        }

        /// <summary>
        /// Texto completo para SendStringToExecute: "_.UNDO _BE\n" delante si undo, el comando tal cual y un "\n" final
        /// solo si no lo trae ya. Si el texto termina en espacio o salto de línea ya está cerrado: un Enter de más en la
        /// línea de comandos vacía repetiría la orden (con _.PLINE quedaría otra polilínea esperando su primer punto).
        /// Un comando sin espacios finales ("REGEN", "_.ZOOM E", "_.UNDO 1") se envía igual que hasta 1.10.0.
        /// </summary>
        public static string TextoAEnviar(string comando, bool undo)
        {
            string c = comando ?? "";
            return (undo ? "_.UNDO _BE\n" : "") + c + (TerminaConEnter(c) ? "" : "\n");
        }

        // ------------------------------------------------------------------ 1.25.0 (E, P§5): modo LISP
        /// <summary>Símbolo LISP donde el envoltorio deja el valor como texto (Document.GetLispSymbol).</summary>
        public const string SimboloLisp = "MCP:TXT";
        /// <summary>Variable de sistema de respaldo (texto de hasta 255 caracteres) por si GetLispSymbol no está.</summary>
        public const string VariableRespaldo = "USERS5";
        public const string PrefijoErrorLisp = "ERROR LISP: ";
        /// <summary>
        /// Validación de la 1.25.0 (F6): caracteres que se envían como mucho a la línea de comandos en modo LISP (la
        /// expresión ya envuelta). Con una expresión de 2066 caracteres (unos 2370 envuelta) Civil 3D no terminó en 60 s
        /// (tiempo agotado, sin error útil); por partes de menos de ~800 funcionó. 2048 es el límite de una línea de la
        /// línea de comandos de AutoCAD que se suele citar: por verificar en Civil 3D (VALIDACION_125, paso 10).
        /// </summary>
        public const int LimiteLineaLisp = 2048;

        /// <summary>
        /// Envuelve una expresión LISP para que su valor quede como texto en MCP:TXT (vl-prin1-to-string) y, recortado a 255
        /// caracteres, en USERS5; un error de la expresión queda como «ERROR LISP: mensaje» (vl-catch-all-apply), sin cortar
        /// nada. Así no hace falta añadir (command "_.REGEN") ni escribir archivos en %TEMP% para leer el resultado.
        /// Error si la expresión no empieza por '(' o sus paréntesis no cuadran (fuera de los textos entre comillas).
        /// </summary>
        public static string EnvolverLisp(string expresion)
        {
            string e = (expresion ?? "").Trim();
            if (e.Length == 0) throw new ArgumentException("Falta el parámetro obligatorio 'comando' (la expresión LISP, por ejemplo (+ 1 2)).");
            if (e[0] != '(') throw new ArgumentException("Con lisp=true, 'comando' debe ser una expresión LISP que empiece por '(' (por ejemplo (+ 1 2)); recibido: " + e);
            int nivel = 0; bool enTexto = false;
            for (int i = 0; i < e.Length; i++)
            {
                char c = e[i];
                if (enTexto) { if (c == '\\') i++; else if (c == '"') enTexto = false; continue; }
                if (c == '"') enTexto = true;
                else if (c == ';') throw new ArgumentException("Quita los comentarios (;) de la expresión LISP: se envía en una sola línea.");
                else if (c == '(') nivel++;
                else if (c == ')') { nivel--; if (nivel < 0) break; }
            }
            if (nivel != 0 || enTexto) throw new ArgumentException("Los paréntesis (o las comillas) de la expresión LISP no cuadran: revísala antes de enviarla.");
            string envuelta = Envolver(e);
            if (envuelta.Length > LimiteLineaLisp)
                throw new ArgumentException("La expresión LISP es demasiado larga para la línea de comandos: " + e.Length + " caracteres (" + envuelta.Length
                    + " con el envoltorio que lee su valor; el límite es " + LimiteLineaLisp + ", así que la expresión puede tener unos "
                    + (LimiteLineaLisp - (envuelta.Length - e.Length)) + "). Civil 3D no la terminaría y la llamada esperaría hasta el tiempo límite sin error. "
                    + "Pártela en varias llamadas (por ejemplo, guarda partes de una lista con setq y júntalas en la última) o usa una herramienta de la API. No se envió nada.");
            return envuelta;
        }

        private static string Envolver(string e)
        {
            return "(progn (vl-load-com) (setq " + SimboloLisp + " (if (vl-catch-all-error-p (setq mcp:res (vl-catch-all-apply (function (lambda () " + e.Replace("\r", " ").Replace("\n", " ")
                + ")) nil))) (strcat \"" + PrefijoErrorLisp + "\" (vl-catch-all-error-message mcp:res)) (vl-prin1-to-string mcp:res))) (setvar \"" + VariableRespaldo + "\" (substr " + SimboloLisp + " 1 255)) (princ))\n";
        }

        /// <summary>
        /// El valor leído como texto LISP: número (entero o real), nil → null, texto entre comillas sin ellas; lo demás, el
        /// texto tal cual (listas, entidades). 'error' trae el mensaje si la expresión falló.
        /// </summary>
        public static (object valor, string error) ValorLisp(string texto)
        {
            if (texto == null) return (null, null);
            string t = texto.Trim();
            if (t.StartsWith(PrefijoErrorLisp, StringComparison.Ordinal)) return (null, t.Substring(PrefijoErrorLisp.Length));
            if (string.Equals(t, "nil", StringComparison.OrdinalIgnoreCase)) return (null, null);
            if (long.TryParse(t, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out long l)) return (l, null);
            if (double.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double d)) return (d, null);
            if (t.Length >= 2 && t[0] == '"' && t[t.Length - 1] == '"') return (t.Substring(1, t.Length - 2).Replace("\\\"", "\"").Replace("\\\\", "\\"), null);
            return (t, null);
        }
    }
}
