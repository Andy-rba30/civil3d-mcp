using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace ArbaMcp.Nucleo
{
    /// <summary>
    /// Comprobación estructural de una DefinicionPkt antes de escribir nada (1.24.0, capa 1 del diseño). No ejecuta la
    /// geometría (eso lo hace comprobar_pkt con el motor de Composer): revisa nombres, referencias en el orden del flujo,
    /// formas cerradas, bifurcaciones y los nombres que usan las expresiones.
    /// </summary>
    public static class PktValidacion
    {
        /// <summary>Palabras que Composer y VB entienden en una expresión (sin distinguir mayúsculas).</summary>
        public static readonly HashSet<string> Palabras = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Side", "Left", "Right", "SE", "IF", "IIF", "Not", "And", "Or", "AndAlso", "OrElse", "Xor", "Mod", "True", "False",
            "Math", "CDbl", "CInt", "CBool", "CStr", "ABS", "MIN", "MAX", "SQRT", "POW", "ROUND", "SIN", "COS", "TAN", "ASIN", "ACOS", "ATAN", "ATAN2", "PI",
            "Yes", "No", "None", "Supported", "Unsupported", "TowardsCrown", "AwayFromCrown",
            "LeftInsideLane", "LeftInsideShoulder", "LeftOutsideLane", "LeftOutsideShoulder",
            "RightInsideLane", "RightInsideShoulder", "RightOutsideLane", "RightOutsideShoulder"
        };

        private static readonly Regex Identificador = new Regex(@"(?<![\p{L}\p{Nd}_.])\p{L}[\p{L}\p{Nd}_]*");
        private static readonly Regex Cadena = new Regex("\"[^\"]*\"");

        /// <summary>Errores encontrados (vacía si la definición está bien).</summary>
        public static List<string> Comprobar(DefinicionPkt def)
        {
            var errores = new List<string>();
            var parametros = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in def.Parametros)
            {
                if (string.Equals(p.Nombre, "Side", StringComparison.OrdinalIgnoreCase)) errores.Add("El parámetro 'Side' lo añade el generador: no lo declares.");
                else if (!parametros.Add(p.Nombre)) errores.Add("El parámetro '" + p.Nombre + "' está repetido.");
                if (Palabras.Contains(p.Nombre)) errores.Add("El parámetro '" + p.Nombre + "' usa una palabra reservada de Composer.");
            }
            var opciones = new HashSet<string>(def.Parametros.SelectMany(p => p.Opciones).Select(o => o.Nombre), StringComparer.OrdinalIgnoreCase);
            var variables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Recolectar(def.Pasos, variables);
            var todos = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);   // nombre de geometría → tipo, para repetidos
            var enlaces = new Dictionary<string, (string a, string b)>(StringComparer.OrdinalIgnoreCase);
            var ctx = new Contexto { Def = def, Errores = errores, Parametros = parametros, Opciones = opciones, Variables = variables, Todos = todos, Enlaces = enlaces };
            Recorrer(def.Pasos, new HashSet<string>(StringComparer.OrdinalIgnoreCase), ctx, "pasos");
            if (!def.Pasos.Any()) errores.Add("No hay pasos: la pieza no tendría geometría.");
            return errores;
        }

        private sealed class Contexto
        {
            public DefinicionPkt Def;
            public List<string> Errores;
            public HashSet<string> Parametros, Opciones, Variables;
            public Dictionary<string, string> Todos;
            public Dictionary<string, (string a, string b)> Enlaces;
        }

        private static void Recolectar(IEnumerable<PasoPkt> pasos, HashSet<string> variables)
        {
            foreach (var p in pasos)
            {
                if (p is PasoVariable v && v.Nombre != null) variables.Add(v.Nombre);
                if (p is PasoSi s) { Recolectar(s.Entonces, variables); Recolectar(s.SiNo, variables); }
                if (p is PasoSegun g) foreach (var c in g.Casos.Values) Recolectar(c, variables);
            }
        }

        /// <summary>Recorre una rama con lo definido hasta aquí; devuelve lo definido al terminarla.</summary>
        private static HashSet<string> Recorrer(List<PasoPkt> pasos, HashSet<string> definidos, Contexto c, string donde)
        {
            var d = new HashSet<string>(definidos, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < pasos.Count; i++)
            {
                var p = pasos[i];
                string aqui = donde + "[" + i + "]" + (p.Nombre != null ? " ('" + p.Nombre + "')" : "");
                switch (p)
                {
                    case PasoVariable v:
                        Nombre(v, "variable", aqui, c, d, enGeometria: false);
                        Expresion(v.Valor, aqui, c, d);
                        break;
                    case PasoPunto pt:
                        if (pt.Desde != null) Usa(pt.Desde, "punto", aqui, c, d);
                        if (pt.Modo == "dxdy") { Expresion(pt.Dx, aqui, c, d); Expresion(pt.Dy, aqui, c, d); }
                        if (pt.Modo == "angulo") { Expresion(pt.Angulo, aqui, c, d); Expresion(pt.Distancia, aqui, c, d); if (pt.ReferenciaAngulo != null) Usa(pt.ReferenciaAngulo, "punto", aqui, c, d); }
                        if (pt.Modo == "interpolar") { Usa(pt.Hacia, "punto", aqui, c, d); Expresion(pt.Fraccion, aqui, c, d); }
                        Nombre(pt, "punto", aqui, c, d);
                        break;
                    case PasoInterseccion ix:
                        Usa(ix.Punto1, "punto", aqui, c, d); Usa(ix.Punto2, "punto", aqui, c, d);
                        Expresion(ix.Pendiente1, aqui, c, d); Expresion(ix.Pendiente2, aqui, c, d);
                        Nombre(ix, "punto", aqui, c, d);
                        break;
                    case PasoEnlace en:
                        Usa(en.De, "punto", aqui, c, d); Usa(en.A, "punto", aqui, c, d);
                        if (string.Equals(en.De, en.A, StringComparison.OrdinalIgnoreCase)) c.Errores.Add(aqui + ": el enlace empieza y termina en el mismo punto.");
                        if (Nombre(en, "enlace", aqui, c, d)) c.Enlaces[en.Nombre] = (en.De, en.A);
                        break;
                    case PasoCurva cu:
                        Usa(cu.De, "punto", aqui, c, d); Usa(cu.Medio, "punto", aqui, c, d); Usa(cu.A, "punto", aqui, c, d);
                        if (Nombre(cu, "enlace", aqui, c, d)) c.Enlaces[cu.Nombre] = (cu.De, cu.A);
                        break;
                    case PasoForma f:
                        foreach (var l in f.Enlaces) Usa(l, "enlace", aqui, c, d);
                        if (f.Enlaces.All(l => c.Enlaces.ContainsKey(l) && d.Contains(l)))
                        {
                            string motivo = MotivoNoCerrada(f.Enlaces.Select(l => c.Enlaces[l]).ToList());
                            if (motivo != null) c.Errores.Add(aqui + ": la forma no cierra (" + motivo + ").");
                        }
                        Nombre(f, "forma", aqui, c, d);
                        break;
                    case PasoSi s:
                        Expresion(s.Condicion, aqui, c, d);
                        if (s.Condicion == null) c.Errores.Add(aqui + ": 'si' necesita una condición.");
                        var a = Recorrer(s.Entonces, d, c, donde + "[" + i + "].entonces");
                        var b = Recorrer(s.SiNo, d, c, donde + "[" + i + "].si_no");
                        d = new HashSet<string>(a.Where(b.Contains), StringComparer.OrdinalIgnoreCase);   // después, solo lo que existe en las dos ramas
                        break;
                    case PasoSegun g:
                        var par = c.Def.Parametros.FirstOrDefault(x => string.Equals(x.Nombre, g.Parametro, StringComparison.OrdinalIgnoreCase));
                        if (par == null || par.Tipo != "lista") { c.Errores.Add(aqui + ": 'segun' debe nombrar un parámetro de lista (recibido: '" + g.Parametro + "')."); break; }
                        foreach (var k in g.Casos.Keys.Where(k => !par.Opciones.Any(o => string.Equals(o.Nombre, k, StringComparison.OrdinalIgnoreCase))))
                            c.Errores.Add(aqui + ": el caso '" + k + "' no es una opción de '" + par.Nombre + "' (" + string.Join(", ", par.Opciones.Select(o => o.Nombre)) + ").");
                        HashSet<string> comun = null;
                        foreach (var kv in g.Casos)
                        {
                            var r = Recorrer(kv.Value, d, c, donde + "[" + i + "].casos." + kv.Key);
                            comun = comun == null ? r : new HashSet<string>(comun.Where(r.Contains), StringComparer.OrdinalIgnoreCase);
                        }
                        if (g.Casos.Count < par.Opciones.Count) comun = comun == null ? d : new HashSet<string>(comun.Where(d.Contains), StringComparer.OrdinalIgnoreCase);
                        d = comun ?? d;
                        break;
                    case PasoError e:
                        if (string.IsNullOrWhiteSpace(e.Mensaje)) c.Errores.Add(aqui + ": 'error' necesita un mensaje.");
                        break;
                }
            }
            return d;
        }

        /// <summary>Registra el nombre del elemento; false si no es válido o está repetido en otro tipo.</summary>
        private static bool Nombre(PasoPkt p, string tipo, string aqui, Contexto c, HashSet<string> d, bool enGeometria = true)
        {
            if (!PktModelo.EsNombreValido(p.Nombre)) { c.Errores.Add(aqui + ": el " + tipo + " necesita un nombre válido (letra inicial, letras, números y '_')."); return false; }
            if (c.Parametros.Contains(p.Nombre) || Palabras.Contains(p.Nombre)) { c.Errores.Add(aqui + ": el nombre '" + p.Nombre + "' ya es un parámetro o una palabra de Composer."); return false; }
            if (c.Todos.TryGetValue(p.Nombre, out string previo) && (previo != tipo || d.Contains(p.Nombre)))
            {
                c.Errores.Add(aqui + ": el nombre '" + p.Nombre + "' ya se usó" + (previo != tipo ? " para un " + previo : "") + "."); return false;
            }
            c.Todos[p.Nombre] = tipo;
            d.Add(p.Nombre);
            return true;
        }

        private static void Usa(string nombre, string tipo, string aqui, Contexto c, HashSet<string> d)
        {
            if (nombre == null) { c.Errores.Add(aqui + ": falta el " + tipo + "."); return; }
            if (!d.Contains(nombre))
                c.Errores.Add(aqui + ": usa el " + tipo + " '" + nombre + "', que no existe antes en este camino del flujo.");
            else if (c.Todos.TryGetValue(nombre, out string t) && t != tipo && !(tipo == "punto" && t == "punto"))
                c.Errores.Add(aqui + ": '" + nombre + "' es un " + t + ", no un " + tipo + ".");
        }

        /// <summary>Cada identificador de la expresión debe ser un parámetro, una variable, una opción, un punto o enlace ya definido o una palabra de Composer.</summary>
        private static void Expresion(string expr, string aqui, Contexto c, HashSet<string> d)
        {
            if (string.IsNullOrWhiteSpace(expr)) return;
            if (expr.Count(ch => ch == '(') != expr.Count(ch => ch == ')')) c.Errores.Add(aqui + ": paréntesis sin cerrar en '" + expr + "'.");
            string sinCadenas = Cadena.Replace(expr, "\"\"");
            foreach (Match m in Identificador.Matches(sinCadenas))
            {
                string n = m.Value;
                if (c.Parametros.Contains(n) || c.Variables.Contains(n) || c.Opciones.Contains(n) || Palabras.Contains(n) || d.Contains(n)) continue;
                if (n.Length > 1 && (n[0] == 'E' || n[0] == 'e') && m.Index > 0 && char.IsDigit(sinCadenas[m.Index - 1])) continue;   // 1E-3
                c.Errores.Add(aqui + ": la expresión '" + expr + "' usa '" + n + "', que no es un parámetro, una variable ni un punto definido antes.");
            }
        }

        /// <summary>Null si los enlaces forman un único contorno cerrado; si no, el motivo.</summary>
        public static string MotivoNoCerrada(IList<(string a, string b)> enlaces)
        {
            var grado = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var (a, b) in enlaces) { grado[a] = grado.TryGetValue(a, out int x) ? x + 1 : 1; grado[b] = grado.TryGetValue(b, out int y) ? y + 1 : 1; }
            var sueltos = grado.Where(kv => kv.Value != 2).Select(kv => kv.Key).ToList();
            if (sueltos.Count > 0) return "los puntos " + string.Join(", ", sueltos) + " no tienen exactamente dos enlaces de la forma";
            // conexo
            var vecinos = grado.Keys.ToDictionary(k => k, k => new List<string>(), StringComparer.OrdinalIgnoreCase);
            foreach (var (a, b) in enlaces) { vecinos[a].Add(b); vecinos[b].Add(a); }
            var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var pila = new Stack<string>(); pila.Push(grado.Keys.First());
            while (pila.Count > 0) { var n = pila.Pop(); if (vistos.Add(n)) foreach (var v in vecinos[n]) pila.Push(v); }
            return vistos.Count == grado.Count ? null : "los enlaces forman más de un contorno";
        }
    }
}
