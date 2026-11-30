using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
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
    /// alineamiento con Alignment.Create + AddFixedLine/AddFixedCurve (las espirales no, con aviso) y, si se pide, sus
    /// perfiles como rasantes (como crear_rasante), en una sola entrada de Deshacer; relee la longitud de cada eje contra la
    /// del archivo (±0,01). Las superficies solo se listan (crear_superficie_tin o LANDXMLIN).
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
                Descripcion = "LandXML (1.25.0; absorbe exportar_landxml). accion = 'exportar' (ruta: envía LANDXMLOUT, no hay API .NET; el usuario completa el cuadro en Civil 3D; devuelve si el archivo apareció) o 'importar' (ruta de un .xml LandXML: crea sus alineamientos con Alignment.Create + AddFixedLine/AddFixedCurve, sin el cuadro de LANDXMLIN; filtro de nombres (contiene, o comodines * ?), tipo_alineamiento (miscelaneo por defecto, eje, desplazado, acuerdo), estilo, capa, sitio, si_existe (error por defecto, renombrar u omitir) y perfiles (true: sus ProfAlign como rasantes, como crear_rasante). Las espirales no se importan (aviso: usa LANDXMLIN). simular=true lista lo que traería (alineamientos con longitud, extensión, elementos y perfiles; superficies) sin tocar el dibujo. Una entrada de Deshacer; relee la longitud de cada eje contra la del archivo (±0,01).",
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
                    P("perfiles", "boolean", "importar: crear también sus perfiles (ProfAlign) como rasantes (por defecto true)"),
                    P("alineamientos", "string", "exportar: nombres separados por ';' (informativo, para el cuadro)"),
                    P("superficies", "string", "exportar: nombres separados por ';' (informativo)"),
                    P("timeout_s", "number", "exportar: segundos máximos de espera (por defecto 300)"),
                    P("simular", "boolean", "Con true devuelve lo que haría sin tocar nada")
                },
                EjecutarAsync = async a =>
                {
                    string accion = (Requerido(a, "accion") ?? "").Trim().ToLowerInvariant();
                    if (accion == "exportar") return await ExportarPorComando(HerramientaLandXml, a, "LANDXMLOUT");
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
            var plan = new List<(AlineamientoLandXml al, string nombre)>();
            ObjectId idEstilo = ObjectId.Null, idEtiquetas = ObjectId.Null, idSitio = ObjectId.Null, idCapa = ObjectId.Null, idEtiquetasPerfil = ObjectId.Null, idEstiloPerfil = ObjectId.Null, idCapaPerfil = ObjectId.Null;
            var creados = new List<(string nombre, ObjectId id, double longitud)>();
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
                        if (x.Elementos.Any(e => e.Tipo != "Line" && e.Tipo != "Curve")) { ctx.Avisos.AddRange(x.Avisos); continue; }
                        if (x.Elementos.Count == 0) { ctx.Avisos.Add("'" + x.Nombre + "' no tiene geometría (CoordGeom): no se importa."); continue; }
                        string n = LandXml.NombreLibre(x.Nombre, existentes.Concat(plan.Select(p => p.nombre)).ToList(), siExiste);
                        if (n == null) { ctx.Avisos.Add("Ya existe '" + x.Nombre + "': se omite (si_existe = omitir)."); continue; }
                        if (n != x.Nombre) ctx.Avisos.Add("Ya existe '" + x.Nombre + "': se importa como '" + n + "'.");
                        ctx.Avisos.AddRange(x.Avisos);
                        plan.Add((x, n));
                    }
                    if (plan.Count == 0) throw new ArgumentException("No queda ningún alineamiento que importar (mira 'avisos').");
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
                    ["lista"] = plan.Select(p => { var d = p.al.ComoDiccionario(); d["nombre_en_dibujo"] = p.nombre; return (object)d; }).ToList(),
                    ["superficies_del_archivo"] = archivo.Superficies,
                    ["tipo_alineamiento"] = tipoApi
                },
                Esperado = esperado,
                Crear = tr =>
                {
                    ObjectId primero = ObjectId.Null;
                    foreach (var (x, nombre) in plan)
                    {
                        var id = CrearAlineamientoVacio(nombre, tipo, idSitio, idCapa, idEstilo, idEtiquetas, ctx.Avisos);
                        if (id.IsNull) throw new InvalidOperationException("Alignment.Create no devolvió '" + nombre + "'. Nada queda escrito.");
                        var al = (CivAlignment)tr.GetObject(id, OpenMode.ForWrite);
                        foreach (var e in x.Elementos)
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
                        creados.Add((nombre, id, x.Longitud));
                        if (primero.IsNull) primero = id;
                    }
                    return primero;
                },
                Despues = (tr, id) =>
                {
                    var lista = new List<object>();
                    foreach (var c in creados)
                    {
                        var al = (CivAlignment)tr.GetObject(c.id, OpenMode.ForRead);
                        lista.Add(new Dictionary<string, object>
                        {
                            ["nombre"] = al.Name, ["longitud"] = N(al.Length), ["longitud_archivo"] = N(c.longitud), ["progresiva_inicial"] = N(al.StartingStation),
                            ["entidades"] = al.Entities.Count, ["perfiles"] = al.GetProfileIds().Cast<ObjectId>().Select(p => NombreDe(tr, p)).ToList()
                        });
                    }
                    return new Dictionary<string, object> { ["archivo"] = Path.GetFileName(ruta), ["alineamientos"] = lista.Count, ["lista"] = lista };
                },
                Verificar = d =>
                {
                    var malos = new List<string>();
                    foreach (Dictionary<string, object> x in (List<object>)d["lista"])
                        if (x["longitud"] is double l && x["longitud_archivo"] is double f && Math.Abs(l - f) > LandXml.Tolerancia) malos.Add(x["nombre"] + " (" + l + " en el dibujo y " + f + " en el archivo)");
                    if (malos.Count > 0) throw new InvalidOperationException("Los alineamientos se crearon pero su longitud no coincide con la del archivo (±" + LandXml.Tolerancia + "): " + string.Join("; ", malos) + ". No se reintenta; deshaz con Ctrl+Z (_.UNDO 1).");
                },
                Extra = () => new { superficies_del_archivo = archivo.Superficies, nota_superficies = archivo.Superficies.Count > 0 ? "Las superficies del archivo no se importan: créalas con crear_superficie_tin o con LANDXMLIN." : null }
            });
        }
    }
}
