using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using ArbaMcp.Nucleo;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.ApplicationServices;
using CivAlignment = Autodesk.Civil.DatabaseServices.Alignment;
using CivProfile = Autodesk.Civil.DatabaseServices.Profile;
using CivSurface = Autodesk.Civil.DatabaseServices.Surface;
using Civ = Autodesk.Civil.DatabaseServices;

namespace ArbaMcp
{
    /// <summary>
    /// 1.30.0 (B-14.1): inventario_dibujo. Vuelca a un JSON todo lo que hace falta para comparar dos dibujos (el de
    /// referencia y su réplica): ejes con sus PI, peralte, bordes y perfiles (PVI, o muestras de cota en los de
    /// superficie), ensamblajes, corredores con sus regiones y objetivos, superficies con su definición en orden
    /// (OperacionesSuperficie) y, en las de volumen, corte, relleno y neto; líneas de muestreo e intersecciones. Lo que
    /// ya lee una herramienta listar_* se pide a esa herramienta (Herramientas.Buscar(...).Ejecutar), sin copiar su
    /// código; lo nuevo (definición de superficies, volúmenes y muestras de perfil) se lee aquí. Solo lee: contexto de
    /// aplicación, sin copia ni entrada en Deshacer. Lo compara comparar_inventarios, del puente.
    /// </summary>
    public static partial class Herramientas
    {
        private const string HerramientaInventario = "inventario_dibujo";

        private static void RegistrarInventario()
        {
            Registrar(new Herramienta
            {
                Nombre = HerramientaInventario,
                Contexto = ContextoEjecucion.Aplicacion,   // solo lectura: sin entrada en el menú Deshacer
                Descripcion = "Inventario del dibujo activo en un archivo JSON (1.30.0), para comparar dos dibujos con comparar_inventarios (del puente). Secciones: ejes (listar_alineamientos + listar_pis, listar_peralte, listar_bordes_calzada y cada perfil: los de diseño con sus PVI de listar_pvis; los de superficie (EG) con muestras de cota en progresivas repartidas, Profile.ElevationAt), ensamblajes (listar_ensamblajes), corredores (listar_corredores + listar_regiones y listar_objetivos de cada región), superficies (listar_superficies + su definición en orden, Surface.Operations: tipo (dem, archivo_puntos, pegar, rotura, contorno, elevar...), activa, archivo, superficie pegada, delta, nombre; puntos y extensión; en las de volumen, corte, relleno y neto con la convención del plugin), lineas_muestreo e intersecciones. Un objeto que no se puede leer va a 'errores' y no corta el inventario. Devuelve la ruta, el tamaño, el recuento por tipo y los errores. Solo lee: no hace copia ni deja entrada en Deshacer.",
                Parametros =
                {
                    P("ruta_salida", "string", "Ruta del .json (o una carpeta). Por defecto, en la carpeta del dibujo: inventario_<dibujo>_<AAAAMMDD_HHMMSS>.json"),
                    P("secciones", "json", "Lista de secciones (por defecto todas): ejes, ensamblajes, corredores, superficies, lineas_muestreo, intersecciones"),
                    P("muestras_perfil_superficie", "number", "Muestras de cota de cada perfil de superficie (EG), repartidas de inicio a fin (por defecto 20)")
                },
                Ejecutar = Inventariar
            });
        }

        private static object Inventariar(JsonElement a)
        {
            var doc = DocActivo();
            var secciones = Inventario.LeerSecciones(ListaTextos(a, "secciones"));
            int muestras = (int)Math.Max(1, Math.Min(1000, Num(a, "muestras_perfil_superficie", Inventario.MuestrasPerfilSuperficie)));
            var fecha = DateTime.Now;
            string rutaDibujo = Escritura.RutaDibujo(doc);
            string nombreArchivo = Inventario.NombreArchivo(rutaDibujo ?? doc.Name, fecha);
            string ruta = Str(a, "ruta_salida");
            if (string.IsNullOrWhiteSpace(ruta)) ruta = Path.Combine(Escritura.CarpetaDatos(doc), nombreArchivo);
            else
            {
                ruta = Path.GetFullPath(ruta.Trim());
                if (Directory.Exists(ruta)) ruta = Path.Combine(ruta, nombreArchivo);
            }
            if (!ruta.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("ruta_salida debe ser un archivo .json o una carpeta que exista: " + ruta);

            var rec = new RecuentoInventario();
            var inv = Inventario.Cabecera(Servidor.Version, fecha, rutaDibujo ?? doc.Name);
            inv["secciones"] = secciones;
            foreach (var s in secciones)
            {
                switch (s)
                {
                    case Inventario.Ejes: inv[s] = InventarioEjes(doc, rec, muestras); break;
                    case Inventario.Ensamblajes:
                    {
                        var e = LeerParaInventario(rec, s, null, "listar_ensamblajes", null);
                        rec.Sumar("ensamblajes", Largo(e));
                        inv[s] = e;
                        break;
                    }
                    case Inventario.Corredores: inv[s] = InventarioCorredores(rec); break;
                    case Inventario.Superficies: inv[s] = InventarioSuperficies(doc, rec); break;
                    case Inventario.LineasMuestreo:
                    {
                        // Sin 'fuentes': consultar las fuentes abre el grupo para escritura (CONTRATO, listar_lineas_muestreo)
                        var e = LeerParaInventario(rec, s, null, "listar_lineas_muestreo", null);
                        rec.Sumar("grupos_muestreo", Largo(e));
                        if (e.HasValue && e.Value.ValueKind == JsonValueKind.Array)
                            rec.Sumar("lineas_muestreo", e.Value.EnumerateArray().Sum(g => (int)(Numero(g, "n_lineas") ?? 0)));
                        inv[s] = e;
                        break;
                    }
                    case Inventario.Intersecciones:
                    {
                        var e = LeerParaInventario(rec, s, null, "listar_intersecciones", null);
                        rec.Sumar("intersecciones", Largo(e));
                        inv[s] = e;
                        break;
                    }
                }
            }
            inv["recuento"] = rec.ComoDiccionario();
            inv["errores"] = rec.Errores;
            string dir = Path.GetDirectoryName(ruta);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(ruta, Nucleo.Json.Serializar(inv), new UTF8Encoding(false));
            return new
            {
                ruta_salida = ruta,
                bytes = new FileInfo(ruta).Length,
                formato = Inventario.Formato,
                secciones,
                recuento = rec.ComoDiccionario(),
                errores = rec.Errores.Count,
                primeros_errores = rec.Errores.Take(10).ToList(),
                siguiente_paso = "Compara dos inventarios con comparar_inventarios (referencia y replica: rutas de los .json)."
            };
        }

        // ------------------------------------------------------------------ llamar a una herramienta de lectura por dentro
        /// <summary>Ejecuta una herramienta de lectura registrada con estos argumentos y devuelve su respuesta como JSON.</summary>
        private static JsonElement LeerConHerramienta(string herramienta, object args)
        {
            var h = Buscar(herramienta) ?? throw new InvalidOperationException("La herramienta " + herramienta + " no está registrada.");
            JsonElement ea;
            using (var d = JsonDocument.Parse(Nucleo.Json.Serializar(args ?? new Dictionary<string, object>()))) ea = d.RootElement.Clone();
            object r = h.Ejecutar(ea);
            using (var d = JsonDocument.Parse(Nucleo.Json.Serializar(r))) return d.RootElement.Clone();
        }

        /// <summary>LeerConHerramienta sin lanzar: un error queda en el recuento (sección, objeto, herramienta y texto).</summary>
        private static JsonElement? LeerParaInventario(RecuentoInventario rec, string seccion, string objeto, string herramienta, object args)
        {
            try { return LeerConHerramienta(herramienta, args); }
            catch (Exception ex) { rec.Error(seccion, objeto, herramienta + ": " + Raiz(ex).Message); return null; }
        }

        /// <summary>Número de elementos: el arreglo, o el arreglo 'clave' de un objeto; 0 si no hay.</summary>
        private static int Largo(JsonElement? e, string clave = null)
        {
            if (!e.HasValue) return 0;
            var v = e.Value;
            if (clave != null && v.ValueKind == JsonValueKind.Object && v.TryGetProperty(clave, out var hijo)) v = hijo;
            return v.ValueKind == JsonValueKind.Array ? v.GetArrayLength() : 0;
        }

        private static double? Numero(JsonElement e, string clave)
            => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(clave, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : (double?)null;

        private static string Texto(JsonElement e, string clave)
            => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(clave, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        private static bool Verdad(JsonElement e, string clave)
            => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(clave, out var v) && v.ValueKind == JsonValueKind.True;

        /// <summary>Copia de las claves de un objeto JSON en un diccionario (para añadirle claves).</summary>
        private static Dictionary<string, object> Diccionario(JsonElement e)
        {
            var d = new Dictionary<string, object>();
            if (e.ValueKind == JsonValueKind.Object) foreach (var p in e.EnumerateObject()) d[p.Name] = p.Value.Clone();
            return d;
        }

        // ------------------------------------------------------------------ secciones
        private static List<object> InventarioEjes(Autodesk.AutoCAD.ApplicationServices.Document doc, RecuentoInventario rec, int muestras)
        {
            var lista = new List<object>();
            var ejes = LeerParaInventario(rec, Inventario.Ejes, null, "listar_alineamientos", null);
            if (!ejes.HasValue || ejes.Value.ValueKind != JsonValueKind.Array) return lista;
            foreach (var al in ejes.Value.EnumerateArray())
            {
                string nombre = Texto(al, "nombre");
                if (nombre == null) continue;
                rec.Sumar("ejes");
                var d = Diccionario(al);
                var pis = LeerParaInventario(rec, Inventario.Ejes, nombre, "listar_pis", new { alineamiento = nombre });
                if (pis.HasValue) { d["pis"] = pis.Value; rec.Sumar("pis", Largo(pis, "pis")); }
                var peralte = LeerParaInventario(rec, Inventario.Ejes, nombre, "listar_peralte", new { alineamiento = nombre });
                if (peralte.HasValue) { d["peralte"] = peralte.Value; rec.Sumar("estaciones_peralte", (int)(Numero(peralte.Value, "numero_estaciones") ?? 0)); }
                // Un borde devuelve los de su eje (es_borde): se guardan solo una vez, en el eje
                var bordes = LeerParaInventario(rec, Inventario.Ejes, nombre, "listar_bordes_calzada", new { alineamiento = nombre });
                if (bordes.HasValue && !Verdad(bordes.Value, "es_borde") && Largo(bordes, "bordes") > 0)
                {
                    d["bordes"] = bordes.Value;
                    rec.Sumar("bordes", Largo(bordes, "bordes"));
                }
                var perfiles = new List<object>();
                var lp = LeerParaInventario(rec, Inventario.Ejes, nombre, "listar_perfiles", new { alineamiento = nombre });
                if (lp.HasValue && lp.Value.ValueKind == JsonValueKind.Array)
                    foreach (var pr in lp.Value.EnumerateArray())
                    {
                        string np = Texto(pr, "nombre");
                        if (np == null) continue;
                        rec.Sumar("perfiles");
                        var dp = Diccionario(pr);
                        if (Inventario.PerfilConPvis(Texto(pr, "tipo")))
                        {
                            var pv = LeerParaInventario(rec, Inventario.Ejes, nombre + " / " + np, "listar_pvis", new { alineamiento = nombre, perfil = np });
                            if (pv.HasValue) { dp["lista_pvis"] = pv.Value; rec.Sumar("pvis", Largo(pv)); }
                        }
                        else dp["muestras"] = MuestrasPerfil(doc, rec, nombre, np, Numero(pr, "inicio"), Numero(pr, "fin"), muestras);
                        perfiles.Add(dp);
                    }
                d["perfiles"] = perfiles;
                lista.Add(d);
            }
            return lista;
        }

        /// <summary>Cota de un perfil (de superficie) en progresivas repartidas (Profile.ElevationAt); null donde no hay cota.</summary>
        private static List<object> MuestrasPerfil(Autodesk.AutoCAD.ApplicationServices.Document doc, RecuentoInventario rec, string eje, string perfil, double? inicio, double? fin, int n)
        {
            var l = new List<object>();
            if (!inicio.HasValue || !fin.HasValue) return l;
            try
            {
                using (BloquearParaLeer(doc))
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    var pr = (CivProfile)tr.GetObject(BuscarPerfil(tr, BuscarAlineamiento(tr, eje), perfil), OpenMode.ForRead);
                    foreach (double pk in Inventario.ProgresivasMuestra(inicio.Value, fin.Value, n))
                    {
                        double? cota = null;
                        try { cota = N(pr.ElevationAt(pk)); } catch { }
                        l.Add(new Dictionary<string, object> { ["progresiva"] = N(pk), ["cota"] = cota });
                    }
                    tr.Commit();
                }
            }
            catch (Exception ex) { rec.Error(Inventario.Ejes, eje + " / " + perfil, "muestras (Profile.ElevationAt): " + Raiz(ex).Message); }
            return l;
        }

        private static List<object> InventarioCorredores(RecuentoInventario rec)
        {
            var lista = new List<object>();
            var cors = LeerParaInventario(rec, Inventario.Corredores, null, "listar_corredores", null);
            if (!cors.HasValue || cors.Value.ValueKind != JsonValueKind.Array) return lista;
            foreach (var cor in cors.Value.EnumerateArray())
            {
                string nombre = Texto(cor, "nombre");
                if (nombre == null) continue;
                rec.Sumar("corredores");
                rec.Sumar("lineas_base", Largo(cor, "lineas_base"));
                var d = Diccionario(cor);
                var regiones = LeerParaInventario(rec, Inventario.Corredores, nombre, "listar_regiones", new { corredor = nombre });
                d["regiones"] = regiones;
                rec.Sumar("regiones", Largo(regiones));
                var objetivos = new List<object>();
                if (regiones.HasValue && regiones.Value.ValueKind == JsonValueKind.Array)
                    foreach (var reg in regiones.Value.EnumerateArray())
                    {
                        string lb = Texto(reg, "linea_base");
                        double? indice = Numero(reg, "indice");
                        if (lb == null || !indice.HasValue) continue;
                        string idx = ((int)indice.Value).ToString(System.Globalization.CultureInfo.InvariantCulture);
                        var ob = LeerParaInventario(rec, Inventario.Corredores, nombre + " / " + lb + " / " + idx, "listar_objetivos", new { corredor = nombre, linea_base = lb, region = idx });
                        rec.Sumar("objetivos", Largo(ob));
                        objetivos.Add(new Dictionary<string, object> { ["linea_base"] = lb, ["indice"] = (int)indice.Value, ["region"] = Texto(reg, "nombre"), ["objetivos"] = ob });
                    }
                d["objetivos"] = objetivos;
                lista.Add(d);
            }
            return lista;
        }

        private static List<object> InventarioSuperficies(Autodesk.AutoCAD.ApplicationServices.Document doc, RecuentoInventario rec)
        {
            var lista = new List<object>();
            var sups = LeerParaInventario(rec, Inventario.Superficies, null, "listar_superficies", null);
            if (!sups.HasValue || sups.Value.ValueKind != JsonValueKind.Array) return lista;
            using (BloquearParaLeer(doc))
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                foreach (var s in sups.Value.EnumerateArray())
                {
                    string nombre = Texto(s, "nombre");
                    if (nombre == null) continue;
                    rec.Sumar("superficies");
                    var d = Diccionario(s);
                    try
                    {
                        var su = (CivSurface)tr.GetObject(BuscarSuperficie(tr, nombre), OpenMode.ForRead);
                        var ops = LeerOperaciones(tr, su, out bool legibles);
                        d["definicion"] = legibles ? ops.Select(o => (object)o.ComoDiccionario()).ToList() : null;
                        if (!legibles) rec.Error(Inventario.Superficies, nombre, "Surface.Operations no se pudo leer");
                        rec.Sumar("operaciones_superficie", ops.Count);
                        try
                        {
                            d["extension"] = ExtensionDe(su, out long puntos);
                            d["puntos"] = puntos;
                        }
                        catch (Exception ex) { rec.Error(Inventario.Superficies, nombre, "extensión (GetGeneralProperties): " + Raiz(ex).Message); }
                        if (su is Civ.TinVolumeSurface vs)
                        {
                            rec.Sumar("superficies_volumen");
                            d["volumen"] = VolumenParaInventario(tr, vs, rec, nombre);
                        }
                    }
                    catch (Exception ex) { rec.Error(Inventario.Superficies, nombre, Raiz(ex).Message); }
                    lista.Add(d);
                }
                tr.Commit();
            }
            return lista;
        }

        /// <summary>Operaciones de la definición de una superficie (Count + indexador), leídas por OperacionesSuperficie.</summary>
        private static List<OperacionSuperficie> LeerOperaciones(Transaction tr, CivSurface su, out bool legibles)
        {
            var l = new List<OperacionSuperficie>();
            Civ.SurfaceOperationCollection ops;
            int n;
            try { ops = su.Operations; n = ops.Count; }
            catch { legibles = false; return l; }
            legibles = true;
            for (int i = 0; i < n; i++)
            {
                try { l.Add(Nucleo.OperacionesSuperficie.Leer(ops[i], i, id => id is ObjectId oid ? NombreDe(tr, oid) : null)); }
                catch (Exception ex) { l.Add(new OperacionSuperficie { Indice = i, Tipo = "desconocida", Error = Raiz(ex).Message }); }
            }
            return l;
        }

        /// <summary>Corte, relleno y neto de una superficie de volumen (GetVolumeProperties; neto = corte − relleno, como calcular_volumenes).</summary>
        private static Dictionary<string, object> VolumenParaInventario(Transaction tr, Civ.TinVolumeSurface vs, RecuentoInventario rec, string nombre)
        {
            try
            {
                var vp = vs.GetVolumeProperties();
                var civil = new VolumenesCivil
                {
                    CorteSinAjustar = Seguro(() => (double?)vp.UnadjustedCutVolume, null),
                    RellenoSinAjustar = Seguro(() => (double?)vp.UnadjustedFillVolume, null),
                    NetoSinAjustar = Seguro(() => (double?)vp.UnadjustedNetVolume, null),
                    CorteAjustado = Seguro(() => (double?)vp.AdjustedCutVolume, null),
                    RellenoAjustado = Seguro(() => (double?)vp.AdjustedFillVolume, null),
                    NetoAjustado = Seguro(() => (double?)vp.AdjustedNetVolume, null),
                    FactorCorte = Seguro(() => (double?)vs.CutFactor, null),
                    FactorRelleno = Seguro(() => (double?)vs.FillFactor, null)
                };
                var r = Volumenes.Resumir(civil, civil.FactorCorte ?? 1.0, civil.FactorRelleno ?? 1.0);
                return new Dictionary<string, object>
                {
                    ["base"] = NombreDe(tr, Seguro(() => vp.BaseSurface, ObjectId.Null)),
                    ["comparacion"] = NombreDe(tr, Seguro(() => vp.ComparisonSurface, ObjectId.Null)),
                    ["corte_sin_ajustar"] = N(r.CorteSinAjustar),
                    ["relleno_sin_ajustar"] = N(r.RellenoSinAjustar),
                    ["corte"] = N(r.Corte),
                    ["relleno"] = N(r.Relleno),
                    ["neto"] = N(r.Neto),
                    ["factor_corte"] = civil.FactorCorte,
                    ["factor_relleno"] = civil.FactorRelleno
                };
            }
            catch (Exception ex)
            {
                rec.Error(Inventario.Superficies, nombre, "volumen (TinVolumeSurface.GetVolumeProperties): " + Raiz(ex).Message);
                return null;
            }
        }
    }
}
