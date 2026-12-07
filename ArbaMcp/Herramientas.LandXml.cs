using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using ArbaMcp.Nucleo;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.ApplicationServices;
using CivAlignment = Autodesk.Civil.DatabaseServices.Alignment;
using CivProfile = Autodesk.Civil.DatabaseServices.Profile;
using Civ = Autodesk.Civil.DatabaseServices;

namespace ArbaMcp
{
    /// <summary>
    /// 1.25.0 (bloque E, P§7): herramienta 'landxml'. exportar = lo que hacía exportar_landxml (comando LANDXMLOUT; no hay
    /// API .NET de exportación). importar = sin el cuadro de LANDXMLIN: lee el archivo (ArbaMcp.Nucleo.LandXml) y crea cada
    /// alineamiento con Alignment.Create + AddFixedLine/AddFixedCurve y, si se pide, sus perfiles como rasantes (como
    /// crear_rasante), en una sola entrada de Deshacer; relee la longitud de cada eje contra la del archivo (±0,01). Las
    /// superficies solo se listan (crear_superficie_tin o LANDXMLIN).
    /// 1.30.0 (B-3.2 y B-3.3): importar crea los ejes con espirales pasándolos a PI + radio + espirales (núcleo:
    /// LandXml.ConvertirAPis y PlanDesdePis) con las curvas de crear_alineamiento_desde_polilinea (AnadirCurvasDelPlan:
    /// AddFreeSCS o AddFreeCurve) y relee radios, espirales y PI (±0,001); exportar con metodo=api escribe el LandXML desde
    /// las lecturas del dibujo (LandXml.Escribir), sin el cuadro de LANDXMLOUT, que queda como metodo=cuadro.
    /// </summary>
    public static partial class Herramientas
    {
        private const string HerramientaLandXml = "landxml";

        /// <summary>Alignment.Create(doc, nombre, sitio, capa, estilo, etiquetas, AlignmentType) por reflexión; null si la API no la tiene.</summary>
        private static MethodInfo CreateConTipo() => typeof(CivAlignment).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .FirstOrDefault(m => m.Name == "Create" && m.GetParameters().Length == 7 && m.GetParameters()[0].ParameterType == typeof(CivilDocument)   // auditoría de la 1.25.0 (H6): no la de CorridorFeatureLine
                && m.GetParameters()[1].ParameterType == typeof(string) && m.GetParameters()[6].ParameterType.IsEnum);

        /// <summary>
        /// Valor del AlignmentType real para 'tipo_alineamiento' (el primero de LandXml.TiposAlineamientoPosibles que existe en
        /// el enumerado; validación de la 1.25.0: «Miscellaneous» no existe en 2027, es «Utility»). Error con los valores
        /// reales si no hay ninguno. Se llama ya en la simulación, para que falle sin tocar el dibujo.
        /// </summary>
        private static object ValorTipoAlineamiento(Type tipoEnum, string tipoPedido)
        {
            var posibles = LandXml.TiposAlineamientoPosibles(tipoPedido);
            string real = LandXml.ElegirNombreEnum(Enum.GetNames(tipoEnum), posibles);
            if (real == null)
                throw new ArgumentException("El tipo de alineamiento '" + (tipoPedido ?? "miscelaneo") + "' no está en " + tipoEnum.Name + " de esta versión de Civil 3D (se buscó "
                    + string.Join(" o ", posibles) + "; valores: " + string.Join(", ", Enum.GetNames(tipoEnum)) + "). Pasa otro tipo_alineamiento: eje, desplazado o acuerdo.");
            return Enum.Parse(tipoEnum, real, false);
        }

        /// <summary>Alignment.Create(doc, nombre, sitio, capa, estilo, etiquetas) y, si existe la sobrecarga con AlignmentType, con el tipo (por reflexión).</summary>
        private static ObjectId CrearAlineamientoVacio(string nombre, string tipo, ObjectId idSitio, ObjectId idCapa, ObjectId idEstilo, ObjectId idEtiquetas, List<string> avisos)
        {
            var doc = CivilApplication.ActiveDocument;
            var conTipo = CreateConTipo();
            if (conTipo != null)
            {
                var valor = ValorTipoAlineamiento(conTipo.GetParameters()[6].ParameterType, tipo);
                try { return (ObjectId)conTipo.Invoke(null, new object[] { doc, nombre, idSitio, idCapa, idEstilo, idEtiquetas, valor }); }
                catch (TargetInvocationException ex) { throw ex.InnerException ?? ex; }
            }
            avisos.Add("La API no tiene Alignment.Create con tipo de alineamiento: '" + nombre + "' queda con el tipo por defecto (pedido: " + tipo + ").");
            return CivAlignment.Create(doc, nombre, idSitio, idCapa, idEstilo, idEtiquetas);
        }

        private static void RegistrarLandXml()
        {
            Registrar(new Herramienta
            {
                Nombre = HerramientaLandXml,
                Descripcion = "LandXML (1.25.0; absorbe exportar_landxml). accion = 'exportar' o 'importar'. exportar (1.30.0): con metodo='api' (por defecto) lee del dibujo los ejes pedidos ('alineamientos', por defecto todos) recorriendo sus entidades y subentidades (rectas, arcos y espirales con sus puntos, radio, longitud y giro) y sus perfiles de diseño (PVI con RawStation, cota y curva) y escribe un LandXML 1.2 (CoordGeom con Line, Curve y Spiral spiType=\"clothoid\"; Profile/ProfAlign con PVI, ParaCurve, CircCurve y UnsymParaCurve) sin ningún cuadro de diálogo; lo relee con el lector de importar y compara los elementos; las superficies no se exportan (aviso); es lectura del dibujo más un archivo: sin copia ni entrada de Deshacer; error si el archivo ya existe salvo sobrescribir=true; simular=true devuelve lo que escribiría sin escribirlo. Con metodo='cuadro', lo de la 1.25 (envía LANDXMLOUT; el usuario completa el cuadro en Civil 3D; devuelve si el archivo apareció). importar (ruta de un .xml LandXML): crea sus alineamientos sin el cuadro de LANDXMLIN: los que no tienen espirales con Alignment.Create + AddFixedLine/AddFixedCurve (como en la 1.25) y, desde 1.30.0, los que tienen espirales (recta–espiral–curva–espiral–recta o recta–curva–recta) pasándolos a PI + radio + espirales (el PI es el corte de las dos rectas) y creándolos como crear_alineamiento_desde_polilinea (rectas PI a PI con AddFixedLine y AddFreeSCS o AddFreeCurve en cada PI); un eje con curvas compuestas o inversas sin recta entre ellas, espirales que no son clotoides o una geometría que no cuadra no se crea (aviso); filtro de nombres (contiene, o comodines * ?), tipo_alineamiento (miscelaneo por defecto, eje, desplazado, acuerdo), estilo, capa, sitio, si_existe (error por defecto, renombrar u omitir) y perfiles (true: sus ProfAlign como rasantes, como crear_rasante). simular=true lista lo que traería (alineamientos con longitud, extensión, elementos, perfiles y, con espirales, sus PI; superficies) sin tocar el dibujo. Una entrada de Deshacer; relee la longitud de cada eje contra la del archivo (±0,01) y, en los de espirales, el radio y las espirales de cada curva y la posición de cada PI (±0,001).",
                Parametros =
                {
                    P("accion", "string", "importar o exportar", true),
                    P("ruta", "string", "Ruta completa del .xml (de entrada o de salida)", true),
                    P("filtro", "string", "importar: solo los alineamientos cuyo nombre contiene este texto (o con comodines * ?)"),
                    P("tipo_alineamiento", "string", "importar: miscelaneo (por defecto), eje, desplazado o acuerdo"),
                    P("estilo", "string", "importar: estilo de alineamiento (por defecto el de la configuración del dibujo)"),
                    P("capa", "string", "importar: capa de los alineamientos (por defecto la de la configuración)"),
                    P("sitio", "string", "importar: sitio (por defecto sin sitio)"),
                    P("si_existe", "string", "importar: si ya hay un alineamiento con ese nombre: error (por defecto), renombrar u omitir"),
                    P("perfiles", "boolean", "importar: crear también sus perfiles (ProfAlign) como rasantes (por defecto true); exportar con metodo=api: escribir los perfiles de diseño de cada eje (por defecto true)"),
                    P("metodo", "string", "exportar (1.30.0): 'api' (por defecto: el plugin escribe el LandXML, sin cuadro) o 'cuadro' (LANDXMLOUT con su cuadro de diálogo, como en la 1.25)"),
                    P("alineamientos", "string", "exportar: nombres separados por ';'. Con metodo=api son los que se exportan (por defecto todos); con metodo=cuadro, informativo"),
                    P("superficies", "string", "exportar: nombres separados por ';' (informativo; con metodo=api las superficies no se exportan y se avisa)"),
                    P("sobrescribir", "boolean", "exportar con metodo=api (1.30.0): con true reemplaza el archivo si ya existe (por defecto false: error)"),
                    P("timeout_s", "number", "exportar con metodo=cuadro: segundos máximos de espera (por defecto 300)"),
                    P("simular", "boolean", "Con true devuelve lo que haría sin tocar nada")
                },
                EjecutarAsync = async a =>
                {
                    string accion = (Requerido(a, "accion") ?? "").Trim().ToLowerInvariant();
                    if (accion == "exportar")
                    {
                        // 1.30.0 (B-3.3): por defecto sin cuadro de diálogo; 'cuadro' es lo de la 1.25 (LANDXMLOUT)
                        string metodo = (Str(a, "metodo", "api") ?? "api").Trim().ToLowerInvariant();
                        if (metodo == "cuadro" || metodo == "comando") return await ExportarPorComando(HerramientaLandXml, a, "LANDXMLOUT");
                        if (metodo != "api") throw new ArgumentException("'metodo' debe ser 'api' (por defecto: sin cuadro de diálogo) o 'cuadro' (LANDXMLOUT).");
                        return await HiloPrincipal.Ejecutar(() => ExportarLandXmlPorApi(a), ContextoEjecucion.Aplicacion, HerramientaLandXml + " (exportar)");
                    }
                    if (accion != "importar") throw new ArgumentException("accion '" + accion + "' no existe: importar o exportar.");
                    // Sin el cuadro: se lee el archivo y se crea por API, en el hilo principal (simulación: lectura; real: contexto Documento)
                    var contexto = Argumentos.LeerSimular(a) ? ContextoEjecucion.Aplicacion : ContextoEjecucion.Documento;
                    return await HiloPrincipal.Ejecutar(() => Escritura.Ejecutar(HerramientaLandXml, a, ctx => ImportarLandXml(ctx, a)), contexto, HerramientaLandXml + " (importar)");
                }
            });
        }

        private static object ImportarLandXml(Escritura.Contexto ctx, JsonElement a)
        {
            string ruta = Requerido(a, "ruta");
            if (!File.Exists(ruta)) throw new FileNotFoundException("No existe el archivo LandXML: " + ruta);
            var archivo = LandXml.Leer(File.ReadAllText(ruta));
            string filtro = Str(a, "filtro"), siExiste = Str(a, "si_existe", "error"), tipo = Str(a, "tipo_alineamiento");
            LandXml.TiposAlineamientoPosibles(tipo);   // un tipo desconocido falla ya, sin tocar el dibujo
            // 1.25.0 (validación): el valor del enumerado real se resuelve ya, también al simular
            var metodoConTipo = CreateConTipo();
            string tipoApi = metodoConTipo == null ? LandXml.TipoAlineamiento(tipo) : ValorTipoAlineamiento(metodoConTipo.GetParameters()[6].ParameterType, tipo).ToString();
            bool conPerfiles = Bool(a, "perfiles", true);
            var db = ctx.Db;
            var elegidos = archivo.Alineamientos.Where(x => LandXml.PasaFiltro(x.Nombre, filtro)).ToList();
            if (elegidos.Count == 0) throw new ArgumentException("El archivo no tiene alineamientos" + (string.IsNullOrWhiteSpace(filtro) ? "" : " que pasen el filtro '" + filtro + "'") + ". Alineamientos del archivo: " + string.Join(", ", archivo.Alineamientos.Select(x => x.Nombre)) + ".");
            // 1.30.0 (B-3.2): 'pis' es el plan de crear_alineamiento_desde_polilinea de los ejes con espirales (null en los demás)
            var plan = new List<(AlineamientoLandXml al, string nombre, PlanAlineamiento pis)>();
            ObjectId idEstilo = ObjectId.Null, idEtiquetas = ObjectId.Null, idSitio = ObjectId.Null, idCapa = ObjectId.Null, idEtiquetasPerfil = ObjectId.Null, idEstiloPerfil = ObjectId.Null, idCapaPerfil = ObjectId.Null;
            var creados = new List<(string nombre, ObjectId id, double longitud, PlanAlineamiento pis)>();
            var malosEspirales = new List<string>();
            var esperado = new Dictionary<string, object>();
            return Escritura.CrearObjeto(ctx, new Escritura.Creacion
            {
                Accion = "Importar " + elegidos.Count + " alineamientos de " + Path.GetFileName(ruta),
                Antes = tr =>
                {
                    var existentes = NombresAlineamientos(tr);
                    plan.Clear();
                    foreach (var x in elegidos)
                    {
                        PlanAlineamiento pis = null;
                        if (x.TieneEspirales)
                        {
                            // 1.30.0 (B-3.2): a PI + radio + espirales y el plan de crear_alineamiento_desde_polilinea
                            if (x.Elementos.Any(e => e.Tipo != "Line" && e.Tipo != "Curve" && e.Tipo != "Spiral") || x.EnPis == null || x.EnPis.Motivo != null) { ctx.Avisos.AddRange(x.Avisos); continue; }
                            pis = LandXml.PlanDesdePis(x, out string motivo);
                            if (pis == null) { ctx.Avisos.AddRange(x.Avisos); ctx.Avisos.Add("'" + x.Nombre + "' no se importa: " + motivo + "."); continue; }
                            ComprobarEnumeradosDeEspirales(pis);
                        }
                        else if (x.Elementos.Any(e => e.Tipo != "Line" && e.Tipo != "Curve")) { ctx.Avisos.AddRange(x.Avisos); continue; }
                        if (x.Elementos.Count == 0) { ctx.Avisos.Add("'" + x.Nombre + "' no tiene geometría (CoordGeom): no se importa."); continue; }
                        string n = LandXml.NombreLibre(x.Nombre, existentes.Concat(plan.Select(p => p.nombre)).ToList(), siExiste);
                        if (n == null) { ctx.Avisos.Add("Ya existe '" + x.Nombre + "': se omite (si_existe = omitir)."); continue; }
                        if (n != x.Nombre) ctx.Avisos.Add("Ya existe '" + x.Nombre + "': se importa como '" + n + "'.");
                        ctx.Avisos.AddRange(x.Avisos);
                        plan.Add((x, n, pis));
                    }
                    // 1.30.0: una respuesta de error no lleva 'avisos', así que van en el propio mensaje (validación 1.30, E.14)
                    if (plan.Count == 0) throw new ArgumentException("No queda ningún alineamiento que importar (mira 'avisos')."
                        + (ctx.Avisos.Count > 0 ? " Avisos: " + string.Join(" ", ctx.Avisos) : ""));
                    idEstilo = string.IsNullOrWhiteSpace(Str(a, "estilo")) ? EstiloAlineamientoPorDefecto(tr, ctx.Avisos, out _) : BuscarEstiloAlineamiento(tr, Str(a, "estilo").Trim());
                    idEtiquetas = ConjuntoEtiquetasPorDefecto(tr, ctx.Avisos, out _);
                    if (!string.IsNullOrWhiteSpace(Str(a, "sitio"))) idSitio = BuscarSitio(tr, Str(a, "sitio").Trim());
                    if (!string.IsNullOrWhiteSpace(Str(a, "capa")))
                    {
                        var capas = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                        if (!capas.Has(Str(a, "capa").Trim())) throw new ArgumentException("No existe la capa '" + Str(a, "capa") + "'.");
                        idCapa = capas[Str(a, "capa").Trim()];
                    }
                    else idCapa = CapaParaAlineamientos(tr, db, ctx.Avisos);
                    if (conPerfiles)
                    {
                        idEstiloPerfil = EstiloPerfilPorDefecto(tr, ctx.Avisos, out _);
                        idEtiquetasPerfil = ConjuntoEtiquetasPerfilPorDefecto(tr, ctx.Avisos, out _);
                        idCapaPerfil = CapaParaPerfiles(tr, db, ctx.Avisos);
                    }
                    esperado["alineamientos"] = plan.Count;
                    return new Dictionary<string, object> { ["archivo"] = Path.GetFileName(ruta), ["alineamientos"] = 0 };
                },
                Prevision = tr => new Dictionary<string, object>
                {
                    ["archivo"] = Path.GetFileName(ruta),
                    ["alineamientos"] = plan.Count,
                    ["lista"] = plan.Select(p =>
                    {
                        var d = p.al.ComoDiccionario();
                        d["nombre_en_dibujo"] = p.nombre;
                        if (p.pis != null) { d["pis"] = p.pis.PisComoDiccionarios(); d["longitud_calculada"] = N(p.pis.LongitudTotal); d["como_se_crea"] = "PI + radio + espirales (AddFixedLine PI a PI y AddFreeSCS/AddFreeCurve)"; }
                        return (object)d;
                    }).ToList(),
                    ["superficies_del_archivo"] = archivo.Superficies,
                    ["tipo_alineamiento"] = tipoApi
                },
                Esperado = esperado,
                Crear = tr =>
                {
                    ObjectId primero = ObjectId.Null;
                    foreach (var (x, nombre, pis) in plan)
                    {
                        var id = CrearAlineamientoVacio(nombre, tipo, idSitio, idCapa, idEstilo, idEtiquetas, ctx.Avisos);
                        if (id.IsNull) throw new InvalidOperationException("Alignment.Create no devolvió '" + nombre + "'. Nada queda escrito.");
                        var al = (CivAlignment)tr.GetObject(id, OpenMode.ForWrite);
                        if (pis != null)
                        {
                            // 1.30.0 (B-3.2): las rectas de PI a PI y la curva de cada PI, como crear_alineamiento_desde_polilinea
                            var idsTangentes = new List<int>();
                            for (int k = 0; k + 1 < pis.Vertices.Count; k++)
                            {
                                try { idsTangentes.Add(al.Entities.AddFixedLine(new Point3d(pis.Vertices[k].X, pis.Vertices[k].Y, 0), new Point3d(pis.Vertices[k + 1].X, pis.Vertices[k + 1].Y, 0)).EntityId); }
                                catch (Exception ex) { throw new InvalidOperationException("No se pudo crear la recta " + (k + 1) + " de '" + nombre + "' (AddFixedLine: " + Raiz(ex).Message + "). Nada queda escrito."); }
                            }
                            AnadirCurvasDelPlan(al.Entities, idsTangentes, pis);
                        }
                        else foreach (var e in x.Elementos)
                        {
                            try
                            {
                                if (e.Tipo == "Line") al.Entities.AddFixedLine(new Point3d(e.Inicio.X, e.Inicio.Y, 0), new Point3d(e.Fin.X, e.Fin.Y, 0));
                                else
                                {
                                    // No hay AddFixedCurve por tres puntos: (inicio, fin, radio, horario). Un arco de más de 180° se parte en el punto medio.
                                    bool horario = string.Equals(e.Giro, "cw", StringComparison.OrdinalIgnoreCase);
                                    double r = e.Radio.Value;
                                    if (LandXml.LongitudArco(e) / r > Math.PI)
                                    {
                                        var m = LandXml.PuntoMedio(e);
                                        al.Entities.AddFixedCurve(new Point3d(e.Inicio.X, e.Inicio.Y, 0), new Point3d(m.X, m.Y, 0), r, horario);
                                        al.Entities.AddFixedCurve(new Point3d(m.X, m.Y, 0), new Point3d(e.Fin.X, e.Fin.Y, 0), r, horario);
                                    }
                                    else al.Entities.AddFixedCurve(new Point3d(e.Inicio.X, e.Inicio.Y, 0), new Point3d(e.Fin.X, e.Fin.Y, 0), r, horario);
                                }
                            }
                            catch (Exception ex) { throw new InvalidOperationException("No se pudo crear un elemento " + e.Tipo + " de '" + nombre + "' (AddFixed" + (e.Tipo == "Line" ? "Line" : "Curve") + ": " + Raiz(ex).Message + "). Nada queda escrito."); }
                        }
                        if (Math.Abs(x.ProgresivaInicial) > 1e-9)
                        {
                            try { Api.Asignar(al, x.ProgresivaInicial, "ReferencePointStation"); }
                            catch (Exception ex) { ctx.Avisos.Add("'" + nombre + "' empieza en " + x.ProgresivaInicial + " en el archivo, pero no se pudo poner (Alignment.ReferencePointStation: " + Raiz(ex).Message + "): queda en 0."); }
                        }
                        if (!string.IsNullOrWhiteSpace(x.Descripcion)) { try { al.Description = x.Descripcion; } catch { } }
                        if (conPerfiles)
                            foreach (var pr in x.Perfiles)
                            {
                                var planR = Rasante.Planificar(Rasante.LeerPvis(EdicionEjes.ComoJson(pr.Pvis), null), al.StartingStation, al.EndingStation);
                                ctx.Avisos.AddRange(planR.Avisos.Select(v => "Perfil '" + pr.Nombre + "' de '" + nombre + "': " + v));
                                ConstruirRasante(tr, pr.Nombre, id, idCapaPerfil, idEstiloPerfil, idEtiquetasPerfil, planR, Rasante.ParabolaSimetrica);
                            }
                        creados.Add((nombre, id, x.Longitud, pis));
                        if (primero.IsNull) primero = id;
                    }
                    return primero;
                },
                Despues = (tr, id) =>
                {
                    var lista = new List<object>();
                    malosEspirales.Clear();
                    foreach (var c in creados)
                    {
                        var al = (CivAlignment)tr.GetObject(c.id, OpenMode.ForRead);
                        var d = new Dictionary<string, object>
                        {
                            ["nombre"] = al.Name, ["longitud"] = N(al.Length), ["longitud_archivo"] = N(c.longitud), ["progresiva_inicial"] = N(al.StartingStation),
                            ["entidades"] = al.Entities.Count, ["perfiles"] = al.GetProfileIds().Cast<ObjectId>().Select(p => NombreDe(tr, p)).ToList()
                        };
                        if (c.pis != null)
                        {
                            // 1.30.0 (B-3.2): radio y espirales de cada curva y posición de cada PI ±0,001, como listar_pis
                            var (motivoCurvas, motivoPis) = ReleerCurvasDelPlan(al, c.pis);
                            d["curvas"] = CurvasDelAlineamiento(al);
                            d["curvas_y_pis_coinciden"] = motivoCurvas == null && motivoPis == null;
                            if (motivoCurvas != null) malosEspirales.Add(al.Name + ": " + motivoCurvas);
                            if (motivoPis != null) malosEspirales.Add(al.Name + ": " + motivoPis);
                        }
                        lista.Add(d);
                    }
                    return new Dictionary<string, object> { ["archivo"] = Path.GetFileName(ruta), ["alineamientos"] = lista.Count, ["lista"] = lista };
                },
                Verificar = d =>
                {
                    var malos = new List<string>();
                    foreach (Dictionary<string, object> x in (List<object>)d["lista"])
                        if (x["longitud"] is double l && x["longitud_archivo"] is double f && Math.Abs(l - f) > LandXml.Tolerancia) malos.Add(x["nombre"] + " (" + l + " en el dibujo y " + f + " en el archivo)");
                    if (malos.Count > 0) throw new InvalidOperationException("Los alineamientos se crearon pero su longitud no coincide con la del archivo (±" + LandXml.Tolerancia + "): " + string.Join("; ", malos) + ". No se reintenta; deshaz con Ctrl+Z (_.UNDO 1).");
                    if (malosEspirales.Count > 0) throw new InvalidOperationException("Los alineamientos se crearon pero sus curvas o sus PI no son los del archivo (±" + TablaPi.Tolerancia + "): " + string.Join("; ", malosEspirales) + ". No se reintenta; deshaz con Ctrl+Z (_.UNDO 1).");
                },
                Extra = () => new { superficies_del_archivo = archivo.Superficies, nota_superficies = archivo.Superficies.Count > 0 ? "Las superficies del archivo no se importan: créalas con crear_superficie_tin o con LANDXMLIN." : null }
            });
        }

        // ------------------------------------------------------------------ 1.30.0 (B-3.3): exportar sin cuadro de diálogo
        /// <summary>
        /// landxml exportar con metodo=api: lee los ejes y sus perfiles de diseño (contexto de aplicación con bloqueo de
        /// lectura: sin copia ni entrada de Deshacer), escribe el LandXML 1.2 con ArbaMcp.Nucleo.LandXml.Escribir y lo
        /// vuelve a leer con LandXml.Leer (el lector de importar) para comprobar que trae los mismos ejes, elementos y PVI.
        /// Las superficies no se exportan (aviso). Con simular=true no escribe el archivo.
        /// </summary>
        private static object ExportarLandXmlPorApi(JsonElement a)
        {
            var doc = DocActivo();
            string ruta = Path.GetFullPath(Requerido(a, "ruta").Trim());
            if (!ruta.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("'ruta' debe ser un archivo .xml: " + ruta);
            bool simular = Argumentos.LeerSimular(a), sobrescribir = Bool(a, "sobrescribir", false), conPerfiles = Bool(a, "perfiles", true);
            if (!simular && File.Exists(ruta) && !sobrescribir) throw new ArgumentException("Ya existe el archivo " + ruta + ". Pasa sobrescribir=true para reemplazarlo o usa otra ruta. No se escribió nada.");
            var pedidos = ListaTextos(a, "alineamientos");
            var avisos = new List<string>();
            var ejes = new List<AlineamientoLandXml>();
            string unidades = null;
            int superficiesDelDibujo = 0;
            using (BloquearParaLeer(doc))
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                try { unidades = CivilApplication.ActiveDocument.Settings.DrawingSettings.UnitZoneSettings.DrawingUnits.ToString(); }
                catch (Exception ex) { avisos.Add("No se pudieron leer las unidades del dibujo (" + ex.Message + "): el archivo va en metros."); }
                try { superficiesDelDibujo = CivilApplication.ActiveDocument.GetSurfaceIds().Count; } catch { }
                var porNombre = new Dictionary<string, ObjectId>(StringComparer.OrdinalIgnoreCase);
                var orden = new List<string>();
                foreach (ObjectId id in CivilApplication.ActiveDocument.GetAlignmentIds())
                {
                    if (!(tr.GetObject(id, OpenMode.ForRead) is CivAlignment al) || porNombre.ContainsKey(al.Name)) continue;
                    porNombre[al.Name] = id; orden.Add(al.Name);
                }
                var faltan = pedidos.Where(n => !porNombre.ContainsKey(n)).ToList();
                if (faltan.Count > 0) throw new ArgumentException("No existen los alineamientos " + string.Join(", ", faltan.Select(n => "'" + n + "'")) + ". Alineamientos del dibujo: " + (orden.Count == 0 ? "ninguno" : string.Join(", ", orden)) + ". Usa listar_alineamientos.");
                foreach (string n in pedidos.Count > 0 ? pedidos : orden)
                {
                    var al = (CivAlignment)tr.GetObject(porNombre[n], OpenMode.ForRead);
                    var x = EjeParaLandXml(tr, al, conPerfiles, avisos);
                    if (x != null) ejes.Add(x);
                }
                tr.Commit();
            }
            if (ejes.Count == 0) throw new ArgumentException("No hay ningún alineamiento que exportar" + (avisos.Count > 0 ? " (mira: " + string.Join(" | ", avisos) + ")" : "") + ". No se escribió nada.");
            if (superficiesDelDibujo > 0 || ListaTextos(a, "superficies").Count > 0)
                avisos.Add("Las superficies no se exportan con metodo=api (el dibujo tiene " + superficiesDelDibujo + "): para ellas usa metodo=cuadro (LANDXMLOUT).");

            string proyecto = Path.GetFileNameWithoutExtension(doc.Name);
            string xml = LandXml.Escribir(ejes, unidades, DateTime.Now, Servidor.Version, proyecto);
            string diferencia = DiferenciaLandXml(ejes, LandXml.Leer(xml));
            if (diferencia != null) throw new InvalidOperationException("El LandXML generado no se lee igual que lo leído del dibujo: " + diferencia + ". No se escribió nada; avisa con este mensaje.");
            var resumen = ejes.Select(ResumenEjeLandXml).ToList();
            var bytesXml = new UTF8Encoding(false).GetBytes(xml);
            if (simular)
                return new { simulado = true, herramienta = HerramientaLandXml, accion = "Escribir el LandXML de " + ejes.Count + " alineamientos en " + ruta + " sin cuadro de diálogo", ruta, metodo = "api", existe_ya = File.Exists(ruta), bytes_previstos = bytesXml.Length, unidades, alineamientos = resumen, avisos };

            string dir = Path.GetDirectoryName(ruta);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllBytes(ruta, bytesXml);
            // Relectura del archivo escrito, del disco, con el lector de importar
            string enDisco = DiferenciaLandXml(ejes, LandXml.Leer(File.ReadAllText(ruta)));
            if (enDisco != null) throw new InvalidOperationException("El archivo " + ruta + " se escribió pero al releerlo " + enDisco + ". No se reintenta.");
            return new
            {
                ruta,
                metodo = "api",
                existe = true,
                bytes = new FileInfo(ruta).Length,
                unidades,
                alineamientos = resumen,
                superficies_exportadas = 0,
                avisos,
                siguiente_paso = "Para comprobarlo en otro dibujo: landxml accion=importar con esta ruta y simular=true."
            };
        }

        /// <summary>Resumen de un eje exportado: nombre, longitud, progresiva inicial, elementos por tipo, extensión y perfiles con su número de PVI.</summary>
        private static object ResumenEjeLandXml(AlineamientoLandXml x)
        {
            var d = x.ComoDiccionario();
            d.Remove("avisos");
            if (x.TieneEspirales) { var enPis = LandXml.ConvertirAPis(x.Elementos); d["pis"] = enPis.Motivo == null ? enPis.PisComoDiccionarios() : null; }
            return d;
        }

        /// <summary>Null si el archivo releído trae los mismos ejes (nombre y longitud ±0,01), elementos (tipo y longitud ±0,01) y perfiles (número de PVI) que lo leído del dibujo; si no, qué difiere.</summary>
        private static string DiferenciaLandXml(List<AlineamientoLandXml> escritos, ArchivoLandXml releido)
        {
            if (releido.Alineamientos.Count != escritos.Count) return "trae " + releido.Alineamientos.Count + " alineamientos y se escribieron " + escritos.Count;
            for (int i = 0; i < escritos.Count; i++)
            {
                var e = escritos[i]; var r = releido.Alineamientos[i];
                if (e.Nombre != r.Nombre) return "el alineamiento " + (i + 1) + " se llama '" + r.Nombre + "' y no '" + e.Nombre + "'";
                if (Math.Abs(e.Longitud - r.Longitud) > LandXml.Tolerancia) return "'" + e.Nombre + "' mide " + r.Longitud + " y no " + e.Longitud;
                if (e.Elementos.Count != r.Elementos.Count) return "'" + e.Nombre + "' trae " + r.Elementos.Count + " elementos y no " + e.Elementos.Count;
                for (int k = 0; k < e.Elementos.Count; k++)
                    if (e.Elementos[k].Tipo != r.Elementos[k].Tipo || Math.Abs(e.Elementos[k].Longitud - r.Elementos[k].Longitud) > LandXml.Tolerancia)
                        return "'" + e.Nombre + "', elemento " + (k + 1) + ": " + r.Elementos[k].Tipo + " de " + r.Elementos[k].Longitud + " y no " + e.Elementos[k].Tipo + " de " + e.Elementos[k].Longitud;
                if (e.Perfiles.Count != r.Perfiles.Count) return "'" + e.Nombre + "' trae " + r.Perfiles.Count + " perfiles y no " + e.Perfiles.Count;
                for (int k = 0; k < e.Perfiles.Count; k++)
                    if (e.Perfiles[k].Elementos.Count != r.Perfiles[k].Elementos.Count) return "el perfil '" + e.Perfiles[k].Nombre + "' trae " + r.Perfiles[k].Elementos.Count + " PVI y no " + e.Perfiles[k].Elementos.Count;
            }
            return null;
        }

        private static Punto2 P2(Point2d p) => new Punto2(p.X, p.Y);

        /// <summary>
        /// Un eje del dibujo como LandXML: sus entidades en orden y, de cada una, sus subentidades
        /// (AlignmentEntity.SubEntityCount y su índice, validados en 1.15.0): AlignmentSubEntityLine → Line,
        /// AlignmentSubEntityArc → Curve (CenterPoint, Radius, Clockwise, PIPoint), AlignmentSubEntitySpiral → Spiral
        /// (RadiusIn/RadiusOut, SPIPoint, SpiralDefinition); puntos con StartPoint/EndPoint y longitud con
        /// EndStation − StartStation. Una entidad sin subentidades se lee entera (AlignmentLine, AlignmentArc o
        /// AlignmentSpiral). Null con aviso si hay algo que no se reconoce (ese eje no se exporta).
        /// </summary>
        private static AlineamientoLandXml EjeParaLandXml(Transaction tr, CivAlignment al, bool conPerfiles, List<string> avisos)
        {
            var x = new AlineamientoLandXml { Nombre = al.Name, ProgresivaInicial = al.StartingStation, Longitud = al.Length };
            try { x.Descripcion = string.IsNullOrWhiteSpace(al.Description) ? null : al.Description; } catch { }
            var entidades = al.Entities;
            for (int i = 0; i < entidades.Count; i++)
            {
                var e = entidades.GetEntityByOrder(i);
                List<ElementoLandXml> partes;
                try { partes = ElementosDeEntidad(e, avisos, al.Name); }
                catch (Exception ex) { partes = null; avisos.Add("'" + al.Name + "': no se pudo leer la entidad " + (i + 1) + " (" + (e?.GetType().Name ?? "?") + "): " + Raiz(ex).Message); }
                if (partes == null) { avisos.Add("'" + al.Name + "' no se exporta: la entidad " + (i + 1) + " (" + (e?.GetType().Name ?? "?") + ") no es una recta, un arco ni una espiral legible."); return null; }
                x.Elementos.AddRange(partes);
            }
            int sinGiro = LandXml.CompletarGiroDeEspirales(x.Elementos);
            if (sinGiro > 0) avisos.Add("'" + al.Name + "': " + sinGiro + " espiral(es) sin sentido de giro legible (SPIPoint ni arco al lado): se escriben como «ccw»; revísalas.");
            foreach (var el in x.Elementos)
                foreach (var p in new[] { el.Inicio, el.Fin }) { x.MinX = Math.Min(x.MinX, p.X); x.MinY = Math.Min(x.MinY, p.Y); x.MaxX = Math.Max(x.MaxX, p.X); x.MaxY = Math.Max(x.MaxY, p.Y); }
            if (!conPerfiles) return x;
            var otros = new List<string>();
            foreach (ObjectId idPr in al.GetProfileIds())
            {
                if (!(tr.GetObject(idPr, OpenMode.ForRead) is CivProfile pr)) continue;
                if (Seguro(() => pr.ProfileType.ToString(), "") != "FG") { otros.Add(pr.Name); continue; }
                try { x.Perfiles.Add(PerfilParaLandXml(pr, avisos, al.Name)); }
                catch (Exception ex) { avisos.Add("'" + al.Name + "': el perfil '" + pr.Name + "' no se pudo leer (" + Raiz(ex).Message + ") y no se exporta."); }
            }
            if (otros.Count > 0) avisos.Add("'" + al.Name + "': solo se exportan los perfiles de diseño (FG); no van " + string.Join(", ", otros) + ".");
            return x;
        }

        private static List<ElementoLandXml> ElementosDeEntidad(Civ.AlignmentEntity e, List<string> avisos, string eje)
        {
            int n = 0;
            try { n = e.SubEntityCount; } catch { n = 0; }
            var l = new List<ElementoLandXml>();
            if (n > 0)
            {
                for (int j = 0; j < n; j++)
                {
                    var el = ElementoDeSubentidad(e[j], avisos, eje);
                    if (el == null) return null;
                    l.Add(el);
                }
                return l;
            }
            // Sin subentidades: la entidad entera
            if (e is Civ.AlignmentLine linea)
                l.Add(new ElementoLandXml { Tipo = "Line", Inicio = P2(linea.StartPoint), Fin = P2(linea.EndPoint), Longitud = linea.EndStation - linea.StartStation });
            else if (e is Civ.AlignmentArc arco)
                l.Add(new ElementoLandXml { Tipo = "Curve", Inicio = P2(arco.StartPoint), Fin = P2(arco.EndPoint), Centro = P2(arco.CenterPoint), Radio = arco.Radius, Giro = arco.Clockwise ? "cw" : "ccw", Longitud = arco.EndStation - arco.StartStation });
            else if (e is Civ.AlignmentSpiral espiral)
            {
                Punto2 ini = P2(espiral.StartPoint), fin = P2(espiral.EndPoint);
                Punto2? spi = Seguro(() => (Punto2?)P2(espiral.SPIPoint), null);
                l.Add(new ElementoLandXml
                {
                    Tipo = "Spiral", Inicio = ini, Fin = fin, Longitud = espiral.EndStation - espiral.StartStation,
                    RadioInicio = TablaPi.EsRecta(espiral.RadiusIn) ? (double?)null : espiral.RadiusIn, RadioFin = TablaPi.EsRecta(espiral.RadiusOut) ? (double?)null : espiral.RadiusOut,
                    Pi = spi, Giro = LandXml.GiroDeEspiral(ini, spi, fin), TipoEspiral = TipoEspiralLandXml(Seguro(() => espiral.SpiralDefinition.ToString(), ""), avisos, eje)
                });
            }
            else return null;
            return l;
        }

        private static ElementoLandXml ElementoDeSubentidad(Civ.AlignmentSubEntity sub, List<string> avisos, string eje)
        {
            Punto2 ini = P2(sub.StartPoint), fin = P2(sub.EndPoint);
            double longitud = sub.EndStation - sub.StartStation;
            if (sub is Civ.AlignmentSubEntityArc arco)
                return new ElementoLandXml
                {
                    Tipo = "Curve", Inicio = ini, Fin = fin, Centro = P2(arco.CenterPoint), Radio = arco.Radius, Giro = arco.Clockwise ? "cw" : "ccw", Longitud = longitud,
                    Pi = Seguro(() => (Punto2?)P2(arco.PIPoint), null)
                };
            if (sub is Civ.AlignmentSubEntitySpiral espiral)
            {
                Punto2? spi = Seguro(() => (Punto2?)P2(espiral.SPIPoint), null);
                return new ElementoLandXml
                {
                    Tipo = "Spiral", Inicio = ini, Fin = fin, Longitud = longitud,
                    RadioInicio = TablaPi.EsRecta(espiral.RadiusIn) ? (double?)null : espiral.RadiusIn, RadioFin = TablaPi.EsRecta(espiral.RadiusOut) ? (double?)null : espiral.RadiusOut,
                    Pi = spi, Giro = LandXml.GiroDeEspiral(ini, spi, fin), TipoEspiral = TipoEspiralLandXml(Seguro(() => espiral.SpiralDefinition.ToString(), ""), avisos, eje)
                };
            }
            if (sub is Civ.AlignmentSubEntityLine)
                return new ElementoLandXml { Tipo = "Line", Inicio = ini, Fin = fin, Longitud = longitud };
            return null;
        }

        /// <summary>spiType de LandXML desde SpiralDefinition: Clothoid → clothoid; otro tipo, su nombre con aviso (landxml importar solo acepta clotoides).</summary>
        private static string TipoEspiralLandXml(string definicion, List<string> avisos, string eje)
        {
            if (string.IsNullOrWhiteSpace(definicion) || definicion.IndexOf("clothoid", StringComparison.OrdinalIgnoreCase) >= 0) return "clothoid";
            string t = char.ToLowerInvariant(definicion[0]) + definicion.Substring(1);
            avisos.Add("'" + eje + "': una espiral es de tipo " + definicion + " y se escribe como spiType=\"" + t + "\"; landxml importar solo crea clotoides.");
            return t;
        }

        /// <summary>
        /// Un perfil de diseño como ProfAlign: sus PVI (RawStation y Elevation, ordenados) y, en cada uno, la curva vertical
        /// que lo contiene (como listar_pvis): ParabolaSymmetric → ParaCurve, Circular → CircCurve (con su radio,
        /// ProfileCircular.Radius), ParabolaAsymmetric → UnsymParaCurve (las dos ramas hasta el PVI); sin curva, PVI.
        /// </summary>
        private static PerfilLandXml PerfilParaLandXml(CivProfile pr, List<string> avisos, string eje)
        {
            var curvas = new List<(double ini, double fin, string tipo, double? radio)>();
            foreach (Civ.ProfileEntity ent in pr.Entities)
            {
                string t = ent.EntityType.ToString();
                if (string.Equals(t, "Tangent", StringComparison.OrdinalIgnoreCase)) continue;
                double? radio = ent is Civ.ProfileCircular c ? Seguro(() => (double?)c.Radius, null) : null;
                curvas.Add((ent.StartStation, ent.EndStation, t, radio));
            }
            var pvis = new List<(double s, double z)>();
            foreach (Civ.ProfilePVI p in pr.PVIs) pvis.Add((p.RawStation, p.Elevation));
            pvis.Sort((u, v) => u.s.CompareTo(v.s));
            var perfil = new PerfilLandXml { Nombre = pr.Name };
            foreach (var (s, z) in pvis)
            {
                var v = new PviLandXml { Tipo = PviLandXml.Pvi, Progresiva = s, Cota = z };
                foreach (var c in curvas)
                {
                    if (!(s > c.ini + 1e-4 && s < c.fin - 1e-4)) continue;
                    v.Longitud = c.fin - c.ini;
                    if (string.Equals(c.tipo, "Circular", StringComparison.OrdinalIgnoreCase)) { v.Tipo = PviLandXml.Circular; v.Radio = c.radio; }
                    else if (string.Equals(c.tipo, "ParabolaAsymmetric", StringComparison.OrdinalIgnoreCase)) { v.Tipo = PviLandXml.Asimetrica; v.LongitudEntrada = s - c.ini; v.LongitudSalida = c.fin - s; }
                    else
                    {
                        v.Tipo = PviLandXml.Parabola;
                        if (!string.Equals(c.tipo, "ParabolaSymmetric", StringComparison.OrdinalIgnoreCase)) avisos.Add("'" + eje + "', perfil '" + pr.Name + "': curva vertical de tipo " + c.tipo + " en " + Math.Round(s, 3) + " escrita como parábola simétrica.");
                    }
                    break;
                }
                perfil.Elementos.Add(v);
                perfil.Pvis.Add(new PviEditable { Progresiva = s, Cota = z, LongitudCurva = v.Longitud });
            }
            return perfil;
        }
    }
}
