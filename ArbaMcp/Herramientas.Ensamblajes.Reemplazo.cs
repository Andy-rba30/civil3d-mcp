using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using ArbaMcp.Nucleo;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.ApplicationServices;
using Civ = Autodesk.Civil.DatabaseServices;

namespace ArbaMcp
{
    /// <summary>
    /// B-7.1 (1.26.0): crear_ensamblaje con accion=reemplazar_pieza. Cambia piezas de ensamblajes que ya existen por otra de
    /// la paleta (ImportStockSubassembly) o de un PKT (ImportSACSubassembly), sin cuadros de diálogo: en obra se usó
    /// _AECCCHANGESUBASSEMBLY 17 veces con sus cuadros manejados por mensajes de Windows. Por cada pieza sustituida se
    /// importa una nueva ('&lt;ensamblaje&gt; - &lt;clase corta&gt;'), con el lado de la vieja (Subassembly.Side) y sus parámetros
    /// (Param*.Value: pedidos, copiados de la vieja o por defecto, ArbaMcp.Nucleo.ReemplazoPieza), y se pone en su sitio con
    /// Assembly.ReplaceSubassembly(nueva, vieja). La simulación corre en contexto Documento, como la de crear: importa y
    /// reemplaza en una transacción que se aborta. Fuera de alcance: reenlazar rutas de PKT (rutas_pkt).
    /// </summary>
    public static partial class Herramientas
    {
        private sealed class ReemplazoPlan
        {
            public string Ensamblaje;
            public ObjectId IdEnsamblaje;
            public PiezaEnsamblaje Vieja;
            public ObjectId IdVieja;
            public string NombreNueva;
            public ObjectId IdNueva = ObjectId.Null;
            public ReemplazoEsperado Esperado;
            /// <summary>Lo que hubo que volver a escribir en la pieza nueva después de ReplaceSubassembly.</summary>
            public List<string> AjustesTrasReemplazar = new List<string>();
        }

        private static string IdTexto(ObjectId id) => id.Handle.ToString();

        private static ParamLeido Leido(ParamVivo v) => new ParamLeido { Clave = v.Clave, Nombre = v.Nombre, Tipo = v.Tipo, Valor = v.Valor, Opciones = v.Opciones };

        /// <summary>Piezas del ensamblaje, en orden de grupo, con su posición, madre y parámetros; 'ids' recibe el ObjectId de cada una.</summary>
        private static List<PiezaEnsamblaje> PiezasParaReemplazo(Transaction tr, Civ.Assembly asm, Dictionary<string, ObjectId> ids = null)
        {
            var l = new List<PiezaEnsamblaje>();
            int gi = 0;
            foreach (Civ.AssemblyGroup g in asm.Groups)
            {
                int oi = 0;
                foreach (ObjectId idSub in g.GetSubassemblyIds())
                {
                    if (idSub.IsNull || !(tr.GetObject(idSub, OpenMode.ForRead) is Civ.Subassembly sub)) { oi++; continue; }
                    ObjectId madre = Seguro(() => sub.SubassemblyHookTo, ObjectId.Null);
                    var p = new PiezaEnsamblaje
                    {
                        Id = IdTexto(idSub),
                        Nombre = sub.Name,
                        Clase = Seguro(() => sub.GeometryGenerator?.MacroOrClassName),
                        Proyecto = Seguro(() => sub.GeometryGenerator?.ProjectOrAssemblyName),   // 1.26.0: la ruta del .pkt en las de Composer (por verificar)
                        DeComposer = Seguro(() => sub.IsFromSubassemblyComposer, false),         // 1.26.0
                        Lado = Lado(Seguro<object>(() => sub.Side)),
                        Grupo = Seguro(() => g.Name, ""),
                        GrupoIndice = gi,
                        Orden = oi,
                        MadreId = madre.IsNull ? null : IdTexto(madre)
                    };
                    foreach (var v in ParamsVivos(sub)) p.Parametros[v.Clave] = v.Valor;
                    l.Add(p);
                    if (ids != null) ids[p.Id] = idSub;
                    oi++;
                }
                gi++;
            }
            return l;
        }

        /// <summary>Escribe en la pieza los valores del plan (los 'por_defecto' sin valor de la paleta se dejan). 'reescritos' recibe las claves que no tenían ya ese valor.</summary>
        private static void EscribirPlan(Civ.Subassembly sub, PlanParametros plan, string pieza, List<string> reescritos)
        {
            var vivos = ParamsVivos(sub);
            foreach (var d in plan.Decisiones.Where(x => x.Valor != null))
            {
                var v = vivos.FirstOrDefault(x => string.Equals(x.Clave, d.Clave, StringComparison.OrdinalIgnoreCase));
                if (v == null) continue;   // la relectura lo informa ("no se pudo releer")
                if (reescritos != null && !Ensamblaje.Iguales(d.Valor, v.Valor)) reescritos.Add(d.Clave);
                Escribir(v, d.Valor, pieza);
            }
        }

        private static object ReemplazarPieza(Escritura.Contexto ctx, JsonElement a, bool enDocumento)
        {
            var pedido = PedidoReemplazo.Leer(a);
            // Pieza nueva: de la paleta ('clase') o de un PKT ('pkt'; si trae varias, 'clase' elige)
            PiezaPaleta nueva;
            if (pedido.Pkt == null)
            {
                var paleta = Paleta(out var avisosPaleta);
                ctx.Avisos.AddRange(avisosPaleta);
                nueva = PaletaSubensamblajes.Resolver(paleta, pedido.Clase);
            }
            else
            {
                var dePkt = PaquetePkt.Leer(pedido.Pkt);
                if (pedido.Clase == null && dePkt.Count > 1)
                    throw new ArgumentException("El PKT '" + pedido.Pkt + "' trae " + dePkt.Count + " piezas (" + string.Join(", ", dePkt.Select(x => x.Clase)) + "): indica cuál con 'clase'.");
                nueva = pedido.Clase == null ? dePkt[0] : PaletaSubensamblajes.Resolver(dePkt, pedido.Clase);
            }
            ReemplazoPieza.ValidarPedidos(pedido.Parametros, nueva);   // también en la comprobación previa, sin importar nada
            string origenNueva = nueva.Clase + (pedido.Pkt == null ? "" : " (PKT " + Path.GetFileName(nueva.Archivo) + ")");
            string via = pedido.Pkt == null ? "SubassemblyCollection.ImportStockSubassembly" : "SubassemblyCollection.ImportSACSubassembly";

            var doc = ctx.Doc;
            var plan = new List<ReemplazoPlan>();
            var antesPorEnsamblaje = new Dictionary<string, List<PiezaEnsamblaje>>(StringComparer.OrdinalIgnoreCase);
            var usos = new List<Dictionary<string, object>>();

            // Lee los ensamblajes, elige las piezas (error con la lista si una pedida no existe: no se toca nada), nombra las
            // nuevas y busca los corredores que usan esos ensamblajes
            Dictionary<string, object> Antes(Transaction tr)
            {
                var ensamblajes = new List<(string nombre, ObjectId id)>();
                if (pedido.EnTodos)
                {
                    foreach (ObjectId id in CivilApplication.ActiveDocument.AssemblyCollection)
                        if (!id.IsNull && tr.GetObject(id, OpenMode.ForRead) is Civ.Assembly x) ensamblajes.Add((x.Name, id));
                }
                else
                    foreach (var n in pedido.Ensamblajes)
                    {
                        var id = BuscarEnsamblaje(tr, n);   // error con los ensamblajes del dibujo
                        ensamblajes.Add((((Civ.Assembly)tr.GetObject(id, OpenMode.ForRead)).Name, id));
                    }
                var leidos = new List<(string ensamblaje, List<PiezaEnsamblaje> piezas)>();
                var ids = new Dictionary<string, (ObjectId asm, Dictionary<string, ObjectId> subs)>(StringComparer.OrdinalIgnoreCase);
                foreach (var (n, id) in ensamblajes)
                {
                    var subs = new Dictionary<string, ObjectId>();
                    var piezas = PiezasParaReemplazo(tr, (Civ.Assembly)tr.GetObject(id, OpenMode.ForRead), subs);
                    leidos.Add((n, piezas));
                    antesPorEnsamblaje[n] = piezas;
                    ids[n] = (id, subs);
                }
                var elegidas = ReemplazoPieza.Seleccionar(pedido, leidos);
                var planeados = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                bool Ocupado(string nombre) => planeados.Contains(nombre)
                    || Seguro(() => CivilApplication.ActiveDocument.SubassemblyCollection.GetSubassemblyIdsByName(nombre)?.Count ?? 0, 0) > 0;
                var antes = new Dictionary<string, object>();
                foreach (var (n, piezas) in elegidas)
                {
                    var (idAsm, subs) = ids[n];
                    foreach (var p in piezas)
                    {
                        string nombre = ReemplazoPieza.NombreNuevo(n, nueva.Clase, p.Lado, Ocupado);
                        planeados.Add(nombre);
                        plan.Add(new ReemplazoPlan { Ensamblaje = n, IdEnsamblaje = idAsm, Vieja = p, IdVieja = subs[p.Id], NombreNueva = nombre });
                        antes[ReemplazoPieza.Posicion(n, p)] = p.Nombre;
                    }
                    foreach (var u in UsosDeEnsamblaje(tr, idAsm)) { u["ensamblaje"] = n; usos.Add(u); }
                }
                if (usos.Count > 0)
                    ctx.Avisos.Add("Los ensamblajes cambiados los usan " + usos.Count + " región(es) de corredor (" + string.Join(", ", usos.Select(u => u["corredor"] + " / " + u["region"])) + "): quedarán desactualizadas. Después: reconstruir_corredor y estado_corredor en cada corredor, y revisa con listar_objetivos los objetivos de las piezas cambiadas (puede que los de la pieza vieja no pasen a la nueva).");
                return antes;
            }
            Dictionary<string, object> Prevision() => plan.ToDictionary(r => ReemplazoPieza.Posicion(r.Ensamblaje, r.Vieja), r => (object)r.NombreNueva);
            string Accion() => "Reemplazar " + pedido.DescribirSeleccion() + " por " + origenNueva + " en " + plan.Count + " pieza" + (plan.Count == 1 ? "" : "s") + " de "
                + plan.Select(r => r.Ensamblaje).Distinct(StringComparer.OrdinalIgnoreCase).Count() + " ensamblaje(s): "
                + string.Join("; ", plan.Select(r => r.Ensamblaje + ": " + r.Vieja.Nombre + " → " + r.NombreNueva));

            // Importa cada pieza nueva, le pone el lado y los parámetros y la cambia por la vieja (la copia ya está terminada)
            void Aplicar(Transaction tr)
            {
                var civ = CivilApplication.ActiveDocument;
                foreach (var r in plan)
                {
                    void Paso(string nombrePaso, Action accion)
                    {
                        try { accion(); }
                        catch (ArgumentException) { throw; }
                        catch (InvalidOperationException ex) when (ex.Message.Contains("Nada queda escrito")) { throw; }
                        catch (Exception ex) { throw new InvalidOperationException(EnsamblajeCopia.MensajeFalloPieza(r.NombreNueva, pedido.Pkt ?? nueva.Clase, nombrePaso + " en el ensamblaje '" + r.Ensamblaje + "'", Raiz(ex).Message)); }
                    }
                    var asm = (Civ.Assembly)tr.GetObject(r.IdEnsamblaje, OpenMode.ForWrite);
                    var vieja = (Civ.Subassembly)tr.GetObject(r.IdVieja, OpenMode.ForRead);
                    var ladoVieja = vieja.Side;
                    var viejos = ParamsVivos(vieja).Select(Leido).ToList();
                    ObjectId idNueva = ObjectId.Null;
                    Paso("importarla (" + via + ")", () => idNueva = pedido.Pkt == null
                        ? civ.SubassemblyCollection.ImportStockSubassembly(r.NombreNueva, nueva.Clase, asm.Location)
                        : civ.SubassemblyCollection.ImportSACSubassembly(r.NombreNueva, nueva.Archivo, asm.Location));
                    if (idNueva.IsNull) throw new InvalidOperationException(via + " no devolvió la pieza '" + r.NombreNueva + "' (" + origenNueva + "). Nada queda escrito.");
                    r.IdNueva = idNueva;
                    var sub = (Civ.Subassembly)tr.GetObject(idNueva, OpenMode.ForWrite);
                    bool conLado = r.Vieja.Lado != "ninguno" && Seguro(() => sub.HasSide, true);
                    if (conLado) Paso("ponerle el lado de la vieja (Subassembly.Side)", () => sub.Side = ladoVieja);
                    else if (r.Vieja.Lado != "ninguno")
                        ctx.Avisos.Add("La pieza nueva '" + r.NombreNueva + "' (" + nueva.Clase + ") no tiene lado (Subassembly.HasSide = false): no se le pone el de la vieja (" + r.Vieja.Lado + ").");
                    PlanParametros pars;
                    try { pars = ReemplazoPieza.PlanificarParametros(viejos, ParamsVivos(sub).Select(Leido).ToList(), nueva.Parametros, pedido.Parametros, pedido.ConservarParametros); }
                    catch (ArgumentException ex) { throw new ArgumentException("Ensamblaje '" + r.Ensamblaje + "', pieza '" + r.Vieja.Nombre + "': " + ex.Message + " Nada queda escrito."); }
                    Paso("escribir sus parámetros (Param*.Value)", () => EscribirPlan(sub, pars, r.NombreNueva, null));
                    r.Esperado = new ReemplazoEsperado
                    {
                        Vieja = r.Vieja,
                        IdNueva = IdTexto(idNueva),
                        NombreNueva = r.NombreNueva,
                        ClaseNueva = pedido.Pkt == null ? nueva.Clase : null,   // en un PKT, MacroOrClassName puede no ser la DotNetClass del .atc
                        Lado = conLado ? r.Vieja.Lado : null,
                        Parametros = pars
                    };
                    // ReplaceSubassembly(subassemblyId = la nueva, targetSubassemblyId = la que se sustituye): orden por los
                    // nombres del catálogo, como InsertSubassemblyBefore (por verificar en Civil 3D)
                    Paso("cambiarla por '" + r.Vieja.Nombre + "' (Assembly.ReplaceSubassembly)", () => asm.ReplaceSubassembly(idNueva, r.IdVieja));
                    // Si ReplaceSubassembly cambió el lado o algún parámetro de la nueva (no se sabe: por verificar), se vuelve a
                    // poner en la misma transacción y la respuesta lo dice en 'ajustes_tras_reemplazar'
                    var tras = (Civ.Subassembly)tr.GetObject(idNueva, OpenMode.ForWrite);
                    if (conLado && Lado(Seguro<object>(() => tras.Side)) != r.Vieja.Lado)
                    {
                        r.AjustesTrasReemplazar.Add("Side");
                        Paso("volver a ponerle el lado tras el reemplazo (Subassembly.Side)", () => tras.Side = ladoVieja);
                    }
                    Paso("volver a escribir sus parámetros tras el reemplazo (Param*.Value)", () => EscribirPlan(tras, pars, r.NombreNueva, r.AjustesTrasReemplazar));
                }
            }

            // Relee cada ensamblaje y lo compara con lo pedido (ArbaMcp.Nucleo.ReemplazoPieza.Comprobar)
            Dictionary<string, object> Detalle(Transaction tr, Dictionary<string, object> despues, List<string> errores)
            {
                var items = new List<object>();
                foreach (var grupo in plan.GroupBy(r => r.Ensamblaje, StringComparer.OrdinalIgnoreCase))
                {
                    var asm = (Civ.Assembly)tr.GetObject(grupo.First().IdEnsamblaje, OpenMode.ForRead);
                    var leidas = PiezasParaReemplazo(tr, asm);
                    var antesL = antesPorEnsamblaje[grupo.Key];
                    foreach (var e in ReemplazoPieza.Comprobar(antesL, leidas, grupo.Select(r => r.Esperado).ToList())) errores.Add(grupo.Key + ": " + e);
                    string Madre(string id) => id == null ? Ensamblaje.Eje : leidas.FirstOrDefault(x => x.Id == id)?.Nombre ?? antesL.FirstOrDefault(x => x.Id == id)?.Nombre;
                    foreach (var r in grupo)
                    {
                        string clave = ReemplazoPieza.Posicion(grupo.Key, r.Vieja);
                        despues[clave] = leidas.FirstOrDefault(x => x.GrupoIndice == r.Vieja.GrupoIndice && x.Orden == r.Vieja.Orden)?.Nombre;
                        var n = leidas.FirstOrDefault(x => x.Id == r.Esperado.IdNueva);
                        Dictionary<string, object> nuevaD = null;
                        if (n != null)
                        {
                            var (madre, punto) = EngancheDe(tr, asm, (Civ.Subassembly)tr.GetObject(r.IdNueva, OpenMode.ForRead));
                            Dictionary<string, object> Valores(string origen) => r.Esperado.Parametros.Decisiones.Where(d => d.Origen == origen)
                                .ToDictionary(d => d.Clave, d => n.Parametros.TryGetValue(d.Clave, out var v) ? ValorRespuesta(v) : null);
                            nuevaD = new Dictionary<string, object>
                            {
                                ["nombre"] = n.Nombre,
                                ["clase"] = n.Clase,
                                ["lado"] = n.Lado,
                                ["grupo"] = n.Grupo,
                                ["orden"] = n.Orden + 1,
                                ["engancha_en"] = madre,
                                ["punto_enganche"] = punto,
                                ["parametros_pedidos"] = Valores(DecisionParametro.Pedido),
                                ["parametros_copiados"] = Valores(DecisionParametro.Copiado),
                                ["por_defecto"] = Valores(DecisionParametro.PorDefecto)
                            };
                        }
                        // La pieza vieja tras el reemplazo: si Civil 3D la borra o la deja suelta en el dibujo (por verificar)
                        bool borrada = Seguro(() => r.IdVieja.IsErased, false);
                        object enEnsamblaje = borrada ? null : Seguro<object>(() => ((Civ.Subassembly)tr.GetObject(r.IdVieja, OpenMode.ForRead)).HasParentAssembly);
                        items.Add(new Dictionary<string, object>
                        {
                            ["ensamblaje"] = grupo.Key,
                            ["posicion"] = clave,
                            ["pieza_vieja"] = new Dictionary<string, object>
                            {
                                ["nombre"] = r.Vieja.Nombre,
                                ["clase"] = r.Vieja.Clase,
                                ["lado"] = r.Vieja.Lado,
                                ["engancha_en"] = Madre(r.Vieja.MadreId),
                                ["parametros"] = r.Vieja.Parametros.ToDictionary(kv => kv.Key, kv => ValorRespuesta(kv.Value)),
                                ["borrada_del_dibujo"] = borrada,
                                ["en_un_ensamblaje"] = enEnsamblaje
                            },
                            ["pieza_nueva"] = nuevaD,
                            ["perdidos"] = r.Esperado.Parametros.Perdidos.Select(p => (object)new Dictionary<string, object> { ["clave"] = p.Clave, ["tipo"] = p.Tipo, ["valor_vieja"] = ValorRespuesta(p.Valor), ["motivo"] = p.Motivo }).ToList(),
                            ["motivos_por_defecto"] = r.Esperado.Parametros.Decisiones.Where(d => d.Origen == DecisionParametro.PorDefecto && d.ValorAnterior != null).ToDictionary(d => d.Clave, d => (object)d.Motivo),
                            ["piezas_enganchadas"] = leidas.Where(x => x.MadreId == r.Esperado.IdNueva).Select(x => x.Nombre).ToList(),
                            ["ajustes_tras_reemplazar"] = r.AjustesTrasReemplazar
                        });
                    }
                }
                return new Dictionary<string, object>
                {
                    ["pieza_nueva"] = origenNueva,
                    ["conservar_parametros"] = pedido.ConservarParametros,
                    ["reemplazos"] = items,
                    ["no_coincide"] = errores,
                    ["nota_parametros"] = "'parametros_pedidos' son los de 'parametros'; 'parametros_copiados', los de la pieza vieja con la misma clave interna y un tipo compatible; 'por_defecto', los demás (valor de la paleta); 'perdidos', los valores de la vieja que no pasaron. Muéstraselos al usuario y pregúntale si cambia alguno (cambiar_parametros_subensamblaje)."
                };
            }

            // --- comprobación previa (simular=true en contexto Aplicación): solo lee, no importa nada
            if (ctx.Simular && !enDocumento)
            {
                Dictionary<string, object> antesPrevia;
                using (BloquearParaLeer(doc))
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    antesPrevia = Antes(tr);
                    tr.Commit();
                }
                ctx.Avisos.Add("Simulación sin importar la pieza nueva (comprobación previa): qué parámetros se conservan se sabe al simular en el dibujo o al reemplazar.");
                return ConExtras(Escritura.Simulacion(ctx, antesPrevia, Prevision(), Accion()), new Dictionary<string, object> { ["corredores_afectados"] = usos });
            }

            Dictionary<string, object> antes, detalle;
            var despuesLeido = new Dictionary<string, object>();
            var errores = new List<string>();
            // --- simulación en contexto Documento: se importa, se reemplaza, se relee y se aborta
            if (ctx.Simular)
            {
                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    antes = Antes(tr);
                    ctx.EsperarCopia();
                    Aplicar(tr);
                    detalle = Detalle(tr, despuesLeido, errores);
                    tr.Abort();
                }
                if (errores.Count > 0)
                    ctx.Avisos.Add("La simulación no coincide con lo pedido (" + string.Join("; ", errores) + "): el reemplazo real daría error. Revísalo antes de reemplazar.");
                var sim = Escritura.Simulacion(ctx, antes, Prevision(), Accion());
                detalle["copia"] = ctx.Copia;
                detalle["nota"] = "Simulación con la pieza nueva importada y ReplaceSubassembly de verdad en una transacción abortada: no queda nada en el dibujo, pero hay copia de seguridad y una entrada en el menú Deshacer (sin efectos).";
                return ConExtras(sim, new Dictionary<string, object> { ["datos"] = detalle, ["corredores_afectados"] = usos });
            }

            // --- escritura real: una transacción; después se relee en otra
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                antes = Antes(tr);
                ctx.EsperarCopia();
                Aplicar(tr);
                tr.Commit();
            }
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                detalle = Detalle(tr, despuesLeido, errores);
                tr.Commit();
            }
            if (errores.Count > 0)
                throw new InvalidOperationException("Se reemplazaron las piezas pero el dibujo no coincide con lo pedido: " + string.Join("; ", errores) + ". No se reintenta; deshazlo con Ctrl+Z (_.UNDO 1) si no lo quieres.");
            var resp = Escritura.Resultado(ctx, antes, despuesLeido, Prevision(), Accion(), detalle);
            return ConExtras(resp, new Dictionary<string, object> { ["corredores_afectados"] = usos });
        }
    }
}
