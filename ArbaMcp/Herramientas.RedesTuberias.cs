using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using ArbaMcp.Nucleo;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.ApplicationServices;
using Civ = Autodesk.Civil.DatabaseServices;
using CivStyles = Autodesk.Civil.DatabaseServices.Styles;

namespace ArbaMcp
{
    /// <summary>
    /// 1.27.0: herramienta 'red_tuberias' (redes de tuberías por gravedad, pensada para modelar alcantarillas). Una sola
    /// herramienta con acciones, como pide el criterio del dueño (PENDIENTES_PROXIMA_VERSION.md: «no llenar el MCP de
    /// herramientas»): crear (crea la red o la reutiliza), agregar_tubo (un tubo circular o un marco rectangular entre dos
    /// bocas con su cota de fondo; la medida tiene que estar en la lista de piezas: nunca se inventa), agregar_estructura
    /// (estructura nula o cabezal en una boca, conectada al tubo), crear_obras_desde_csv (lote con informe por obra), leer y
    /// listar_piezas (solo leen). API: Network.Create, Network.AddLinePipe / AddStructure con applyRules = false (las reglas de
    /// la red no mueven las cotas), Pipe.ConnectToStructure, PartsList / PartFamily / PartSize (Count y el indexador: no se
    /// recorren con foreach, L-029). Los puntos de un tubo son los de su eje: eje = fondo + alto interior / 2. La lógica sin
    /// Civil 3D está en ArbaMcp.Nucleo.RedTuberias.
    /// </summary>
    public static partial class Herramientas
    {
        private const string HerramientaRedTuberias = "red_tuberias";

        /// <summary>Una medida de la lista de piezas con los ObjectId de su familia y de su tamaño.</summary>
        private sealed class PiezaLista
        {
            public MedidaPieza Medida;
            public ObjectId Familia, Tamano;
        }

        private static void RegistrarRedesTuberias()
        {
            Registrar(new Herramienta
            {
                Nombre = HerramientaRedTuberias,
                EsLectura = a => RedTuberias.EsLectura(Argumentos.Str(a, "accion")),
                Descripcion = "Redes de tuberías por gravedad (1.27.0), pensada para modelar alcantarillas. accion = 'crear' (red, lista_piezas, capa, superficie y alineamiento de referencia opcionales: Network.Create; si la red ya existe se reutiliza sin cambios), 'agregar_tubo' (red, nombre, forma circular o rectangular, diametro o ancho y alto interiores en m, material concreto o tmc y familia opcionales, x_ent, y_ent, z_ent, x_sal, y_sal, z_sal con las cotas de FONDO; la medida debe estar en la lista de piezas de la red, si no, error con las disponibles: nunca se inventa; estructuras ninguna (por defecto), nula o cabezal en las dos bocas), 'agregar_estructura' (red, tubo, extremo entrada o salida, tipo nula o cabezal, familia_estructura y tamano_estructura opcionales, nombre, rotacion en grados: la estructura queda conectada al tubo), 'crear_obras_desde_csv' (red, ruta del CSV con id, forma, ancho, alto, diametro, x_ent, y_ent, z_ent, x_sal, y_sal, z_sal y opcionales material y familia; crea la red si falta, un tubo por obra llamado como su id y estructuras <id>-ENT y <id>-SAL; informe por obra; si una obra falla no se crea nada, salvo omitir_errores=true) y, solo de lectura, 'leer' (red: cada tubo con cotas de fondo, eje, largo 2D y 3D, pendiente, familia, tamaño y estructuras; cada estructura con sus tubos; con ruta, compara cada obra del CSV con el dibujo: diferencia de fondo y de posición) y 'listar_piezas' (lista_piezas o red: familias y medidas en m). Las escrituras: simular, copia, una entrada de Deshacer y relectura de las cotas (diferencia ≤ 0,0005 m o error).",
                Parametros =
                {
                    P("accion", "string", "crear, agregar_tubo, agregar_estructura, crear_obras_desde_csv, leer o listar_piezas", true),
                    P("red", "string", "Nombre de la red de tuberías (en leer, sin ella se resumen todas las redes)"),
                    P("lista_piezas", "string", "crear, crear_obras_desde_csv (si la red no existe) y listar_piezas: lista de piezas (por defecto la única del dibujo)"),
                    P("capa", "string", "crear: capa de la red, sus tubos y estructuras (se crea si no existe)"),
                    P("superficie", "string", "crear: superficie de referencia de la red"),
                    P("alineamiento", "string", "crear: alineamiento de referencia de la red"),
                    P("nombre", "string", "agregar_tubo: nombre del tubo (por ejemplo el id de la obra); agregar_estructura: nombre de la estructura"),
                    P("forma", "string", "agregar_tubo: circular (tubo, tmc) o rectangular (marco, cajón)"),
                    P("diametro", "number", "agregar_tubo circular: diámetro interior en m (0.9)"),
                    P("ancho", "number", "agregar_tubo rectangular: ancho interior en m"),
                    P("alto", "number", "agregar_tubo rectangular: alto interior en m"),
                    P("material", "string", "agregar_tubo y crear_obras_desde_csv: concreto o tmc, para elegir la familia si hay varias con la medida (en el CSV, el de las filas sin columna material)"),
                    P("familia", "string", "agregar_tubo: texto que debe contener la descripción de la familia del tubo (por ejemplo Rectangular Culvert)"),
                    P("x_ent", "number", "agregar_tubo: X de la boca de entrada"), P("y_ent", "number", "agregar_tubo: Y de la boca de entrada"), P("z_ent", "number", "agregar_tubo: cota de FONDO en la entrada"),
                    P("x_sal", "number", "agregar_tubo: X de la boca de salida"), P("y_sal", "number", "agregar_tubo: Y de la boca de salida"), P("z_sal", "number", "agregar_tubo: cota de FONDO en la salida"),
                    P("estructuras", "string", "agregar_tubo (por defecto ninguna) y crear_obras_desde_csv (por defecto nula): ninguna, nula o cabezal en las dos bocas"),
                    P("tubo", "string", "agregar_estructura: nombre del tubo"),
                    P("extremo", "string", "agregar_estructura: entrada (inicio) o salida (fin)"),
                    P("tipo", "string", "agregar_estructura: nula (por defecto) o cabezal"),
                    P("familia_estructura", "string", "agregar_estructura, agregar_tubo y crear_obras_desde_csv: texto de la familia de la estructura (por ejemplo Headwall); sin él, la única nula o de cabezal de la lista"),
                    P("tamano_estructura", "string", "agregar_estructura, agregar_tubo y crear_obras_desde_csv: nombre del tamaño de la estructura (por defecto el primero de la familia)"),
                    P("rotacion", "number", "agregar_estructura: giro en grados (por defecto, mirando hacia fuera del tubo)"),
                    P("ruta", "string", "crear_obras_desde_csv: ruta del CSV de obras; leer: CSV con el que comparar"),
                    P("si_existe", "string", "crear_obras_desde_csv: si ya hay un tubo con el id: error (por defecto) u omitir"),
                    P("omitir_errores", "boolean", "crear_obras_desde_csv: con true crea las obras buenas y solo informa de las que fallan (por defecto false: si una falla, no se crea ninguna)"),
                    P("comprobar_solido", "boolean", "leer: con true añade el fondo del tramo más bajo medido en el sólido 3D del tubo (comprobación independiente de la cota)"),
                    P("simular", "boolean", "Con true devuelve lo que haría sin tocar nada")
                },
                Ejecutar = a =>
                {
                    string accion = RedTuberias.NormalizarAccion(Requerido(a, "accion"));
                    if (accion == RedTuberias.Leer) return LeerRedTuberias(a);
                    if (accion == RedTuberias.ListarPiezas) return ListarPiezasRed(a);
                    return Escritura.Ejecutar(HerramientaRedTuberias, a, ctx => EjecutarAccionRed(ctx, a, accion));
                }
            });
        }

        private static object EjecutarAccionRed(Escritura.Contexto ctx, JsonElement a, string accion)
        {
            switch (accion)
            {
                case RedTuberias.Crear: return CrearRedTuberias(ctx, a);
                case RedTuberias.AgregarTubo: return AgregarTuboRed(ctx, a);
                case RedTuberias.AgregarEstructura: return AgregarEstructuraRed(ctx, a);
                case RedTuberias.ObrasDesdeCsv: return CrearObrasDesdeCsv(ctx, a);
                default: throw new ArgumentException("accion '" + accion + "' no es de escritura.");
            }
        }

        // ------------------------------------------------------------------ búsquedas
        /// <summary>Ids de una colección de Civil 3D: con foreach si es enumerable; si no (L-029), con Count y el indexador.</summary>
        private static List<ObjectId> IdsDe(object coleccion)
        {
            var l = new List<ObjectId>();
            if (coleccion == null) return l;
            if (coleccion is IEnumerable e)
            {
                foreach (object o in e) if (o is ObjectId id && !id.IsNull) l.Add(id);
                return l;
            }
            int n = Api.Leer<int>(coleccion, 0, "Count");
            var item = coleccion.GetType().GetProperty("Item", new[] { typeof(int) });
            for (int i = 0; item != null && i < n; i++) if (item.GetValue(coleccion, new object[] { i }) is ObjectId id && !id.IsNull) l.Add(id);
            return l;
        }

        private static ObjectId BuscarRed(Transaction tr, string nombre, bool obligatoria = true)
        {
            var nombres = new List<string>();
            foreach (ObjectId id in CivilApplication.ActiveDocument.GetPipeNetworkIds())
            {
                if (!(tr.GetObject(id, OpenMode.ForRead) is Civ.Network net)) continue;
                if (string.Equals(net.Name, nombre, StringComparison.OrdinalIgnoreCase)) return id;
                nombres.Add(net.Name);
            }
            if (!obligatoria) return ObjectId.Null;
            throw new ArgumentException("No existe la red de tuberías '" + nombre + "'. Redes del dibujo: " + (nombres.Count == 0 ? "ninguna" : string.Join(", ", nombres)) + ". Usa red_tuberias accion=crear o accion=leer.");
        }

        /// <summary>La lista de piezas por nombre o, sin nombre, la única del dibujo.</summary>
        private static ObjectId BuscarListaPiezas(Transaction tr, string nombre)
        {
            var listas = IdsDe(CivilApplication.ActiveDocument.Styles.PartsListSet).Select(id => (id, nombre: NombreDeEstilo(tr, id))).ToList();
            if (listas.Count == 0) throw new ArgumentException("El dibujo no tiene ninguna lista de piezas de redes de tuberías. Créala en Civil 3D (Configuración > Red de tuberías > Listas de piezas).");
            if (string.IsNullOrWhiteSpace(nombre))
            {
                if (listas.Count == 1) return listas[0].id;
                throw new ArgumentException("El dibujo tiene varias listas de piezas: " + string.Join(", ", listas.Select(l => l.nombre)) + ". Pasa 'lista_piezas'.");
            }
            var hallada = listas.FirstOrDefault(l => string.Equals(l.nombre, nombre.Trim(), StringComparison.OrdinalIgnoreCase));
            if (hallada.id.IsNull) throw new ArgumentException("No existe la lista de piezas '" + nombre + "'. Listas del dibujo: " + string.Join(", ", listas.Select(l => l.nombre)) + ".");
            return hallada.id;
        }

        /// <summary>Valor de un campo de tamaño en metros (o null si el tamaño no lo tiene).</summary>
        private static double? CampoEnMetros(Civ.PartDataRecord registro, Civ.PartContextType contexto)
        {
            try
            {
                var campo = registro.GetDataFieldBy(contexto);
                if (campo == null || campo.Value == null) return null;
                double v = Convert.ToDouble(campo.Value, System.Globalization.CultureInfo.InvariantCulture);
                return v * RedTuberias.FactorAMetros(campo.Units);
            }
            catch { return null; }
        }

        /// <summary>
        /// Las medidas de una lista de piezas de un dominio (tubos o estructuras), en metros. PartsList y PartFamily se leen con
        /// Count y el indexador (L-029). Las unidades salen de PartDataField.Units (el catálogo métrico está en mm).
        /// </summary>
        private static List<PiezaLista> LeerPiezas(Transaction tr, ObjectId idLista, Civ.DomainType dominio)
        {
            var r = new List<PiezaLista>();
            var lista = (CivStyles.PartsList)tr.GetObject(idLista, OpenMode.ForRead);
            for (int i = 0; i < lista.PartFamilyCount; i++)
            {
                ObjectId idFam = lista[i];
                if (!(tr.GetObject(idFam, OpenMode.ForRead) is CivStyles.PartFamily fam) || fam.Domain != dominio) continue;
                string nombreFam = Seguro(() => fam.Description, null);
                if (string.IsNullOrWhiteSpace(nombreFam)) nombreFam = Seguro(() => ((Civ.DBObject)fam).Name, "familia " + i);
                for (int j = 0; j < fam.PartSizeCount; j++)
                {
                    ObjectId idTam = fam[j];
                    if (!(tr.GetObject(idTam, OpenMode.ForRead) is CivStyles.PartSize tam)) continue;
                    var m = new MedidaPieza
                    {
                        Familia = nombreFam, Tamano = Seguro(() => ((Civ.DBObject)tam).Name, "tamaño " + j),
                        Forma = Seguro(() => fam.SweptShape.ToString(), null), TipoPieza = Seguro(() => fam.PartType.ToString(), null),
                        IndiceFamilia = i, IndiceTamano = j
                    };
                    if (dominio == Civ.DomainType.Pipe)
                    {
                        var reg = tam.SizeDataRecord;
                        m.Diametro = CampoEnMetros(reg, Civ.PartContextType.PipeInnerDiameter);
                        m.Ancho = CampoEnMetros(reg, Civ.PartContextType.PipeInnerWidth);
                        m.Alto = CampoEnMetros(reg, Civ.PartContextType.PipeInnerHeight);
                        if (m.Forma == "Rectangular") m.Diametro = null;
                    }
                    r.Add(new PiezaLista { Medida = m, Familia = idFam, Tamano = idTam });
                }
            }
            return r;
        }

        /// <summary>Familia y tamaño de la estructura de una boca: nula o cabezal (de entrada y salida), con filtro opcional.</summary>
        private static PiezaLista ElegirEstructura(Transaction tr, ObjectId idLista, string tipo, string familia, string tamano)
        {
            var todas = LeerPiezas(tr, idLista, Civ.DomainType.Structure);
            bool nula = tipo == "nula";
            var deTipo = todas.Where(p => string.IsNullOrWhiteSpace(familia)
                ? (nula ? p.Medida.TipoPieza == Civ.PartType.StructNull.ToString() : p.Medida.TipoPieza == Civ.PartType.StructInletOutlet.ToString())
                : RedTuberias.PasaFamilia(p.Medida.Familia, familia)).ToList();
            string familias = string.Join("; ", todas.GroupBy(p => p.Medida.Familia).Select(g => g.Key + " [" + g.First().Medida.TipoPieza + "]"));
            if (deTipo.Count == 0)
                throw new ArgumentException("La lista de piezas no tiene ninguna estructura " + (string.IsNullOrWhiteSpace(familia) ? (nula ? "nula (StructNull)" : "de cabezal (StructInletOutlet)") : "de la familia '" + familia + "'")
                    + ". Familias de estructuras: " + (familias == "" ? "ninguna" : familias) + ". Añádela a la lista de piezas o pasa familia_estructura.");
            var fams = deTipo.Select(p => p.Medida.Familia).Distinct().ToList();
            if (fams.Count > 1)
                throw new ArgumentException("Varias familias de estructuras sirven (" + string.Join(", ", fams) + "). Pasa 'familia_estructura' para elegir una.");
            if (string.IsNullOrWhiteSpace(tamano)) return deTipo[0];
            var t = deTipo.FirstOrDefault(p => string.Equals(p.Medida.Tamano, tamano.Trim(), StringComparison.OrdinalIgnoreCase));
            if (t == null) throw new ArgumentException("La familia '" + fams[0] + "' no tiene el tamaño '" + tamano + "'. Tamaños: " + string.Join(", ", deTipo.Select(p => p.Medida.Tamano)) + ".");
            return t;
        }

        private static ObjectId BuscarParte(Transaction tr, ObjectIdCollection ids, string nombre)
        {
            foreach (ObjectId id in ids)
                if (tr.GetObject(id, OpenMode.ForRead) is Civ.Part p && string.Equals(p.Name, nombre, StringComparison.OrdinalIgnoreCase)) return id;
            return ObjectId.Null;
        }

        /// <summary>Pone el nombre a una pieza (Part vuelve a declarar Name solo de lectura: se escribe por Civil.Entity.Name).</summary>
        private static void Nombrar(Civ.Part parte, string nombre, List<string> avisos)
        {
            try { ((Civ.Entity)parte).Name = nombre; }
            catch (Exception ex) { avisos.Add("No se pudo poner el nombre '" + nombre + "' (Entity.Name: " + Raiz(ex).Message + "); queda '" + Seguro(() => parte.Name, "?") + "'."); }
        }

        // ------------------------------------------------------------------ escritura de un tubo y sus estructuras
        /// <summary>
        /// Crea el tubo de una obra en la red (eje = fondo + alto interior / 2, AddLinePipe sin reglas), le pone el nombre,
        /// comprueba la medida interior real y, si se piden, añade y conecta las estructuras de las bocas. Antes de confirmar,
        /// vuelve a leer las cotas de fondo y la posición de las bocas: si difieren más de 0,5 mm, lanza (la transacción se
        /// aborta y no queda nada escrito).
        /// </summary>
        private static ObjectId CrearTuboObra(Transaction tr, Civ.Network net, ObraTubo o, PiezaLista medida, string estructuras, PiezaLista estructura, List<string> avisos)
        {
            double h = o.AltoInterior;
            var ini = new Point3d(o.XEnt, o.YEnt, RedTuberias.EjeDesdeFondo(o.ZEnt, h));
            var fin = new Point3d(o.XSal, o.YSal, RedTuberias.EjeDesdeFondo(o.ZSal, h));
            ObjectId idTubo = ObjectId.Null;
            try { net.AddLinePipe(medida.Familia, medida.Tamano, new LineSegment3d(ini, fin), ref idTubo, false); }
            catch (Exception ex) { throw new InvalidOperationException("Network.AddLinePipe falló en '" + o.Id + "': " + Raiz(ex).Message + ". No queda nada escrito."); }
            if (idTubo.IsNull) throw new InvalidOperationException("Network.AddLinePipe no devolvió el tubo de '" + o.Id + "'. No queda nada escrito.");
            var tubo = (Civ.Pipe)tr.GetObject(idTubo, OpenMode.ForWrite);
            Nombrar(tubo, o.Id, avisos);

            // la medida interior real del tubo creado debe ser la pedida
            double anchoReal = tubo.InnerDiameterOrWidth, altoReal = o.Forma == RedTuberias.Circular ? tubo.InnerDiameterOrWidth : tubo.InnerHeight;
            double anchoPedido = o.Forma == RedTuberias.Circular ? o.Diametro.Value : o.Ancho.Value;
            if (Math.Abs(anchoReal - anchoPedido) > RedTuberias.ToleranciaMedida || Math.Abs(altoReal - h) > RedTuberias.ToleranciaMedida)
                throw new InvalidOperationException("El tubo de '" + o.Id + "' salió con " + RedTuberias.Texto(anchoReal) + " × " + RedTuberias.Texto(altoReal) + " interiores y se pidió " + o.DescribirMedida()
                    + " (tamaño '" + medida.Medida.Tamano + "'). Revisa las unidades de la lista de piezas. No queda nada escrito.");

            if (estructuras != "ninguna")
            {
                AgregarEstructuraATubo(tr, net, tubo, true, estructura, RedTuberias.NombreEstructura(o.Id, true), null, avisos);
                AgregarEstructuraATubo(tr, net, tubo, false, estructura, RedTuberias.NombreEstructura(o.Id, false), null, avisos);
            }

            var c = RedTuberias.Comparar(o, tubo.StartPoint.X, tubo.StartPoint.Y, RedTuberias.FondoDesdeEje(tubo.StartPoint.Z, altoReal),
                tubo.EndPoint.X, tubo.EndPoint.Y, RedTuberias.FondoDesdeEje(tubo.EndPoint.Z, altoReal));
            if (!c.Ok)
                throw new InvalidOperationException("El tubo de '" + o.Id + "' no quedó donde se pidió: fondo entrada " + c.DzEnt + " m, fondo salida " + c.DzSal + " m, entrada " + c.DxyEnt + " m y salida " + c.DxySal
                    + " m de diferencia (tolerancia " + RedTuberias.ToleranciaCota + "). No queda nada escrito.");
            return idTubo;
        }

        /// <summary>
        /// Añade una estructura en una boca del tubo (en el punto del eje de esa boca, AddStructure sin reglas) y la conecta
        /// (ConnectToStructure). Comprueba que el tubo no se movió al conectar.
        /// </summary>
        private static ObjectId AgregarEstructuraATubo(Transaction tr, Civ.Network net, Civ.Pipe tubo, bool enInicio, PiezaLista pieza, string nombre, double? rotacionGrados, List<string> avisos)
        {
            var ini = tubo.StartPoint; var fin = tubo.EndPoint;
            var punto = enInicio ? ini : fin;
            double giro = rotacionGrados.HasValue ? rotacionGrados.Value * Math.PI / 180.0 : RedTuberias.GiroCabezal(ini.X, ini.Y, fin.X, fin.Y, enInicio);
            ObjectId idEst = ObjectId.Null;
            try { net.AddStructure(pieza.Familia, pieza.Tamano, punto, giro, ref idEst, false); }
            catch (Exception ex) { throw new InvalidOperationException("Network.AddStructure falló en '" + nombre + "': " + Raiz(ex).Message + ". No queda nada escrito."); }
            if (idEst.IsNull) throw new InvalidOperationException("Network.AddStructure no devolvió la estructura '" + nombre + "'. No queda nada escrito.");
            var est = (Civ.Structure)tr.GetObject(idEst, OpenMode.ForWrite);
            Nombrar(est, nombre, avisos);
            var pos = enInicio ? Civ.ConnectorPositionType.Start : Civ.ConnectorPositionType.End;
            try { tubo.ConnectToStructure(pos, idEst, false); }
            catch (Exception ex1)
            {
                try { tubo.ConnectToStructure(pos, idEst, true); avisos.Add("'" + nombre + "': ConnectToStructure sin forzar falló (" + Raiz(ex1).Message + "); se conectó forzando."); }
                catch (Exception ex2) { throw new InvalidOperationException("No se pudo conectar '" + nombre + "' al tubo '" + tubo.Name + "' (Pipe.ConnectToStructure: " + Raiz(ex2).Message + "). No queda nada escrito."); }
            }
            var despues = enInicio ? tubo.StartPoint : tubo.EndPoint;
            if (despues.DistanceTo(punto) > RedTuberias.ToleranciaCota)
                throw new InvalidOperationException("Al conectar '" + nombre + "', Civil 3D movió la boca del tubo '" + tubo.Name + "' " + Math.Round(despues.DistanceTo(punto), 4) + " m. No queda nada escrito.");
            return idEst;
        }

        // ------------------------------------------------------------------ crear
        /// <summary>Estado de una red para antes/después.</summary>
        private static Dictionary<string, object> EstadoRed(Transaction tr, ObjectId id)
        {
            var net = (Civ.Network)tr.GetObject(id, OpenMode.ForRead);
            return new Dictionary<string, object>
            {
                ["existe"] = true, ["red"] = net.Name, ["lista_piezas"] = NombreDeEstilo(tr, Seguro(() => net.PartsListId, ObjectId.Null)),
                ["capa"] = Seguro(() => net.Layer, null), ["superficie"] = NombreDe(tr, Seguro(() => net.ReferenceSurfaceId, ObjectId.Null)),
                ["alineamiento"] = NombreDe(tr, Seguro(() => net.ReferenceAlignmentId, ObjectId.Null)),
                ["tubos"] = net.GetPipeIds().Count, ["estructuras"] = net.GetStructureIds().Count
            };
        }

        /// <summary>Crea la red (la transacción ya está abierta para escribir) con su lista de piezas, capa y referencias.</summary>
        private static ObjectId CrearRedEn(Transaction tr, Database db, string nombre, ObjectId idLista, string capa, ObjectId idSup, ObjectId idAl, List<string> avisos)
        {
            string n = nombre;
            ObjectId id = Civ.Network.Create(CivilApplication.ActiveDocument, ref n);
            if (id.IsNull) throw new InvalidOperationException("Network.Create no devolvió la red '" + nombre + "'. No queda nada escrito.");
            if (!string.Equals(n, nombre, StringComparison.Ordinal)) avisos.Add("Civil 3D llamó a la red '" + n + "' en lugar de '" + nombre + "'.");
            var net = (Civ.Network)tr.GetObject(id, OpenMode.ForWrite);
            net.PartsListId = idLista;
            if (!string.IsNullOrWhiteSpace(capa))
            {
                var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                if (!lt.Has(capa)) avisos.Add("La capa '" + capa + "' no existía: se creó.");
                ObjectId idCapa = AsegurarCapa(tr, db, capa);
                net.LayerId = idCapa;
                try { net.PipePlanLayerId = idCapa; } catch (Exception ex) { avisos.Add("No se pudo poner la capa de los tubos (Network.PipePlanLayerId: " + Raiz(ex).Message + ")."); }
                try { net.StructurePlanLayerId = idCapa; } catch (Exception ex) { avisos.Add("No se pudo poner la capa de las estructuras (Network.StructurePlanLayerId: " + Raiz(ex).Message + ")."); }
            }
            if (!idSup.IsNull) net.ReferenceSurfaceId = idSup;
            if (!idAl.IsNull) net.ReferenceAlignmentId = idAl;
            return id;
        }

        private static object CrearRedTuberias(Escritura.Contexto ctx, JsonElement a)
        {
            string nombre = Requerido(a, "red").Trim(), capa = Str(a, "capa");
            ObjectId idLista = ObjectId.Null, idSup = ObjectId.Null, idAl = ObjectId.Null;
            // si ya existe, se reutiliza sin escribir nada
            using (ctx.Simular ? ctx.Doc.LockDocument(DocumentLockMode.Read, null, null, false) : ctx.Doc.LockDocument())
            using (var tr = ctx.Db.TransactionManager.StartTransaction())
            {
                var idExiste = BuscarRed(tr, nombre, false);
                if (!idExiste.IsNull)
                {
                    var estado = EstadoRed(tr, idExiste);
                    tr.Commit();
                    if (!string.IsNullOrWhiteSpace(Str(a, "lista_piezas")) && !string.Equals(Str(a, "lista_piezas").Trim(), estado["lista_piezas"] as string, StringComparison.OrdinalIgnoreCase))
                        ctx.Avisos.Add("La red ya usa la lista de piezas '" + estado["lista_piezas"] + "', no '" + Str(a, "lista_piezas") + "': no se cambia.");
                    ctx.Avisos.Add("La red '" + nombre + "' ya existía: se reutiliza sin cambios.");
                    return ctx.Simular ? Escritura.Simulacion(ctx, estado, estado, "Reutilizar la red '" + nombre + "'")
                        : Escritura.Resultado(ctx, estado, estado, new Dictionary<string, object>(), "La red '" + nombre + "' ya existía: se reutiliza sin cambios.");
                }
                tr.Commit();
            }
            return Escritura.CrearObjeto(ctx, new Escritura.Creacion
            {
                Accion = "Crear la red de tuberías '" + nombre + "'",
                Antes = tr =>
                {
                    idLista = BuscarListaPiezas(tr, Str(a, "lista_piezas"));
                    if (!string.IsNullOrWhiteSpace(Str(a, "superficie"))) idSup = BuscarSuperficie(tr, Str(a, "superficie").Trim());
                    if (!string.IsNullOrWhiteSpace(Str(a, "alineamiento"))) idAl = BuscarAlineamiento(tr, Str(a, "alineamiento").Trim());
                    return new Dictionary<string, object> { ["existe"] = false, ["red"] = nombre };
                },
                Prevision = tr => new Dictionary<string, object>
                {
                    ["existe"] = true, ["red"] = nombre, ["lista_piezas"] = NombreDeEstilo(tr, idLista), ["capa"] = capa,
                    ["superficie"] = idSup.IsNull ? null : NombreDe(tr, idSup), ["alineamiento"] = idAl.IsNull ? null : NombreDe(tr, idAl), ["tubos"] = 0, ["estructuras"] = 0
                },
                Esperado = new Dictionary<string, object> { ["existe"] = true },
                Crear = tr => CrearRedEn(tr, ctx.Db, nombre, idLista, capa, idSup, idAl, ctx.Avisos),
                Despues = (tr, id) => EstadoRed(tr, id)
            });
        }

        // ------------------------------------------------------------------ agregar_tubo
        private static ObraTubo ObraDeArgumentos(JsonElement a)
        {
            double Req(string n)
            {
                if (!Tiene(a, n)) throw new ArgumentException("Falta '" + n + "' (número).");
                return Num(a, n, double.NaN);
            }
            var o = new ObraTubo
            {
                Id = Requerido(a, "nombre").Trim(), Forma = RedTuberias.NormalizarForma(Requerido(a, "forma")),
                Material = RedTuberias.NormalizarMaterial(Str(a, "material")), Familia = Str(a, "familia"),
                Diametro = Tiene(a, "diametro") ? Num(a, "diametro", 0) : (double?)null,
                Ancho = Tiene(a, "ancho") ? Num(a, "ancho", 0) : (double?)null, Alto = Tiene(a, "alto") ? Num(a, "alto", 0) : (double?)null,
                XEnt = Req("x_ent"), YEnt = Req("y_ent"), ZEnt = Req("z_ent"), XSal = Req("x_sal"), YSal = Req("y_sal"), ZSal = Req("z_sal")
            };
            if (o.Material == null && string.Equals((Str(a, "forma") ?? "").Trim(), "tmc", StringComparison.OrdinalIgnoreCase)) o.Material = "tmc";
            string error = RedTuberias.Validar(o);
            if (error != null) throw new ArgumentException("agregar_tubo: " + error + ".");
            return o;
        }

        /// <summary>Datos de un tubo leído (para despues, leer y la comparación).</summary>
        private static Dictionary<string, object> DatosTubo(Transaction tr, Civ.Pipe t, bool comprobarSolido = false)
        {
            string forma = Seguro(() => t.CrossSectionalShape.ToString(), null);
            double ancho = t.InnerDiameterOrWidth, alto = forma == "Circular" ? ancho : t.InnerHeight;
            var ini = t.StartPoint; var fin = t.EndPoint;
            double fondoIni = RedTuberias.FondoDesdeEje(ini.Z, alto), fondoFin = RedTuberias.FondoDesdeEje(fin.Z, alto);
            double l2d = Seguro(() => t.Length2D, double.NaN);
            var d = new Dictionary<string, object>
            {
                ["nombre"] = t.Name, ["familia"] = Seguro(() => t.PartFamilyName, null), ["tamano"] = Seguro(() => t.PartSizeName, null), ["forma"] = forma,
                ["diametro_o_ancho_interior"] = N(ancho), ["alto_interior"] = N(alto), ["espesor_pared"] = N(Seguro(() => t.WallThickness, double.NaN)),
                ["entrada"] = new Dictionary<string, object> { ["x"] = N(ini.X), ["y"] = N(ini.Y), ["cota_eje"] = N(ini.Z), ["cota_fondo"] = N(fondoIni) },
                ["salida"] = new Dictionary<string, object> { ["x"] = N(fin.X), ["y"] = N(fin.Y), ["cota_eje"] = N(fin.Z), ["cota_fondo"] = N(fondoFin) },
                ["largo_2d"] = N(l2d), ["largo_3d"] = N(Seguro(() => t.Length3D, double.NaN)), ["largo_2d_centros"] = N(Seguro(() => t.Length2DCenterToCenter, double.NaN)),
                ["pendiente"] = N(Seguro(() => t.Slope, double.NaN)),
                ["pendiente_fondo"] = l2d > 0 ? N((fondoIni - fondoFin) / l2d) : null,
                ["estructura_entrada"] = NombreDe(tr, Seguro(() => t.StartStructureId, ObjectId.Null)),
                ["estructura_salida"] = NombreDe(tr, Seguro(() => t.EndStructureId, ObjectId.Null)),
                ["capa"] = Seguro(() => t.Layer, null)
            };
            if (comprobarSolido)
            {
                try
                {
                    using (var s = t.Solid3dBody)
                    {
                        var e = s.GeometricExtents;
                        d["fondo_minimo_por_solido"] = N(e.MinPoint.Z + t.WallThickness);
                        d["fondo_minimo_por_eje"] = N(Math.Min(fondoIni, fondoFin));
                    }
                }
                catch (Exception ex) { d["fondo_minimo_por_solido"] = null; d["error_solido"] = Raiz(ex).Message; }
            }
            return d;
        }

        private static object AgregarTuboRed(Escritura.Contexto ctx, JsonElement a)
        {
            string red = Requerido(a, "red").Trim();
            var o = ObraDeArgumentos(a);
            string estructuras = RedTuberias.NormalizarEstructuras(Str(a, "estructuras"), "ninguna");
            ObjectId idRed = ObjectId.Null;
            PiezaLista medida = null, estructura = null;
            return Escritura.CrearObjeto(ctx, new Escritura.Creacion
            {
                Accion = "Añadir el tubo '" + o.Id + "' (" + o.DescribirMedida() + ") a la red '" + red + "'",
                Antes = tr =>
                {
                    idRed = BuscarRed(tr, red);
                    var net = (Civ.Network)tr.GetObject(idRed, OpenMode.ForRead);
                    if (!BuscarParte(tr, net.GetPipeIds(), o.Id).IsNull) throw new ArgumentException("La red '" + red + "' ya tiene un tubo llamado '" + o.Id + "'. Usa red_tuberias accion=leer.");
                    var e = RedTuberias.ElegirTubo(LeerPiezas(tr, net.PartsListId, Civ.DomainType.Pipe).Select(p => p.Medida).ToList(), o);
                    if (e.Error != null) throw new ArgumentException(e.Error);
                    medida = LeerPiezas(tr, net.PartsListId, Civ.DomainType.Pipe).First(p => p.Medida.IndiceFamilia == e.Medida.IndiceFamilia && p.Medida.IndiceTamano == e.Medida.IndiceTamano);
                    if (estructuras != "ninguna") estructura = ElegirEstructura(tr, net.PartsListId, estructuras, Str(a, "familia_estructura"), Str(a, "tamano_estructura"));
                    return new Dictionary<string, object> { ["red"] = red, ["tubo"] = null, ["tubos"] = net.GetPipeIds().Count };
                },
                Prevision = tr => new Dictionary<string, object>
                {
                    ["red"] = red, ["tubo"] = o.Id, ["familia"] = medida.Medida.Familia, ["tamano"] = medida.Medida.Tamano,
                    ["entrada"] = new { x = o.XEnt, y = o.YEnt, cota_fondo = o.ZEnt, cota_eje = N(RedTuberias.EjeDesdeFondo(o.ZEnt, o.AltoInterior)) },
                    ["salida"] = new { x = o.XSal, y = o.YSal, cota_fondo = o.ZSal, cota_eje = N(RedTuberias.EjeDesdeFondo(o.ZSal, o.AltoInterior)) },
                    ["largo_2d"] = N(RedTuberias.Longitud2D(o)), ["pendiente_fondo"] = N(RedTuberias.Pendiente(o)),
                    ["estructuras"] = estructuras == "ninguna" ? null : new[] { RedTuberias.NombreEstructura(o.Id, true) + " (" + estructura.Medida.Familia + ")", RedTuberias.NombreEstructura(o.Id, false) + " (" + estructura.Medida.Familia + ")" }
                },
                Esperado = new Dictionary<string, object> { ["tubo"] = o.Id },
                Crear = tr => CrearTuboObra(tr, (Civ.Network)tr.GetObject(idRed, OpenMode.ForWrite), o, medida, estructuras, estructura, ctx.Avisos),
                Despues = (tr, id) =>
                {
                    var d = DatosTubo(tr, (Civ.Pipe)tr.GetObject(id, OpenMode.ForRead));
                    d["red"] = red; d["tubo"] = d["nombre"];
                    return d;
                },
                Verificar = d =>
                {
                    var ent = (Dictionary<string, object>)d["entrada"]; var sal = (Dictionary<string, object>)d["salida"];
                    var c = RedTuberias.Comparar(o, (double?)ent["x"], (double?)ent["y"], (double?)ent["cota_fondo"], (double?)sal["x"], (double?)sal["y"], (double?)sal["cota_fondo"]);
                    d["diferencia_fondo_entrada"] = c.DzEnt; d["diferencia_fondo_salida"] = c.DzSal;
                    if (!c.Ok) throw new InvalidOperationException("El tubo '" + o.Id + "' releído no coincide con lo pedido (fondo entrada " + c.DzEnt + ", salida " + c.DzSal + "). Deshaz con _.UNDO 1.");
                }
            });
        }

        // ------------------------------------------------------------------ agregar_estructura
        private static object AgregarEstructuraRed(Escritura.Contexto ctx, JsonElement a)
        {
            string red = Requerido(a, "red").Trim(), nombreTubo = Requerido(a, "tubo").Trim();
            bool enInicio = RedTuberias.EsInicio(Requerido(a, "extremo"));
            string tipo = RedTuberias.NormalizarEstructuras(Str(a, "tipo"), "nula");
            if (tipo == "ninguna") throw new ArgumentException("tipo debe ser nula o cabezal.");
            string nombre = string.IsNullOrWhiteSpace(Str(a, "nombre")) ? RedTuberias.NombreEstructura(nombreTubo, enInicio) : Str(a, "nombre").Trim();
            double? rot = Tiene(a, "rotacion") ? Num(a, "rotacion", 0) : (double?)null;
            ObjectId idRed = ObjectId.Null, idTubo = ObjectId.Null;
            PiezaLista pieza = null;
            Point3d punto = Point3d.Origin;
            return Escritura.CrearObjeto(ctx, new Escritura.Creacion
            {
                Accion = "Añadir la estructura '" + nombre + "' (" + tipo + ") en la " + (enInicio ? "entrada" : "salida") + " del tubo '" + nombreTubo + "'",
                Antes = tr =>
                {
                    idRed = BuscarRed(tr, red);
                    var net = (Civ.Network)tr.GetObject(idRed, OpenMode.ForRead);
                    idTubo = BuscarParte(tr, net.GetPipeIds(), nombreTubo);
                    if (idTubo.IsNull) throw new ArgumentException("La red '" + red + "' no tiene el tubo '" + nombreTubo + "'. Usa red_tuberias accion=leer.");
                    if (!BuscarParte(tr, net.GetStructureIds(), nombre).IsNull) throw new ArgumentException("La red '" + red + "' ya tiene una estructura llamada '" + nombre + "'.");
                    var t = (Civ.Pipe)tr.GetObject(idTubo, OpenMode.ForRead);
                    var yaConectada = enInicio ? t.StartStructureId : t.EndStructureId;
                    if (!yaConectada.IsNull) throw new ArgumentException("La " + (enInicio ? "entrada" : "salida") + " del tubo '" + nombreTubo + "' ya está conectada a '" + NombreDe(tr, yaConectada) + "'.");
                    punto = enInicio ? t.StartPoint : t.EndPoint;
                    pieza = ElegirEstructura(tr, net.PartsListId, tipo, Str(a, "familia_estructura"), Str(a, "tamano_estructura"));
                    return new Dictionary<string, object> { ["estructura"] = null, ["tubo"] = nombreTubo, ["conectada_a"] = null };
                },
                Prevision = tr => new Dictionary<string, object>
                {
                    ["estructura"] = nombre, ["tubo"] = nombreTubo, ["conectada_a"] = nombreTubo, ["familia"] = pieza.Medida.Familia, ["tamano"] = pieza.Medida.Tamano,
                    ["ubicacion"] = new[] { N(punto.X), N(punto.Y), N(punto.Z) }
                },
                Esperado = new Dictionary<string, object> { ["estructura"] = nombre, ["conectada_a"] = nombreTubo },
                Crear = tr =>
                {
                    var net = (Civ.Network)tr.GetObject(idRed, OpenMode.ForWrite);
                    var t = (Civ.Pipe)tr.GetObject(idTubo, OpenMode.ForWrite);
                    return AgregarEstructuraATubo(tr, net, t, enInicio, pieza, nombre, rot, ctx.Avisos);
                },
                Despues = (tr, id) =>
                {
                    var d = DatosEstructura(tr, (Civ.Structure)tr.GetObject(id, OpenMode.ForRead));
                    var t = (Civ.Pipe)tr.GetObject(idTubo, OpenMode.ForRead);
                    d["estructura"] = d["nombre"]; d["tubo"] = nombreTubo;
                    d["conectada_a"] = (enInicio ? t.StartStructureId : t.EndStructureId) == id ? nombreTubo : null;
                    return d;
                }
            });
        }

        private static Dictionary<string, object> DatosEstructura(Transaction tr, Civ.Structure s)
        {
            var p = s.Location;
            return new Dictionary<string, object>
            {
                ["nombre"] = s.Name, ["familia"] = Seguro(() => s.PartFamilyName, null), ["tamano"] = Seguro(() => s.PartSizeName, null),
                ["tipo"] = Seguro(() => s.PartType.ToString(), null), ["ubicacion"] = new[] { N(p.X), N(p.Y), N(p.Z) },
                ["rotacion_grados"] = N(Seguro(() => s.Rotation, double.NaN) * 180.0 / Math.PI),
                ["cota_borde"] = N(Seguro(() => s.RimElevation, double.NaN)), ["cota_fondo_pozo"] = N(Seguro(() => s.SumpElevation, double.NaN)),
                ["tubos"] = Seguro(() => s.GetConnectedPipeNames()?.ToList(), new List<string>()), ["capa"] = Seguro(() => s.Layer, null)
            };
        }

        // ------------------------------------------------------------------ crear_obras_desde_csv
        private static object CrearObrasDesdeCsv(Escritura.Contexto ctx, JsonElement a)
        {
            string red = Requerido(a, "red").Trim(), ruta = Requerido(a, "ruta");
            if (!File.Exists(ruta)) throw new FileNotFoundException("No existe el CSV de obras: " + ruta);
            var (obras, erroresCsv) = RedTuberias.LeerCsv(File.ReadAllText(ruta, Encoding.UTF8), Str(a, "material"));
            string estructuras = RedTuberias.NormalizarEstructuras(Str(a, "estructuras"), "nula");
            bool omitirErrores = Bool(a, "omitir_errores", false);
            string siExiste = (Str(a, "si_existe", "error") ?? "error").Trim().ToLowerInvariant();
            if (siExiste != "error" && siExiste != "omitir") throw new ArgumentException("si_existe debe ser error u omitir.");
            ObjectId idRed = ObjectId.Null, idLista = ObjectId.Null;
            bool redNueva = false;
            var plan = new List<(ObraTubo o, PiezaLista medida)>();
            var informe = new List<Dictionary<string, object>>();
            PiezaLista estructura = null;
            var creados = new List<(ObraTubo o, ObjectId id)>();
            var esperado = new Dictionary<string, object>();   // se rellena en Antes, cuando ya se sabe cuántas obras se crean
            return Escritura.CrearObjeto(ctx, new Escritura.Creacion
            {
                Accion = "Crear las obras de " + Path.GetFileName(ruta) + " en la red '" + red + "'",
                Antes = tr =>
                {
                    plan.Clear(); informe.Clear();
                    idRed = BuscarRed(tr, red, false);
                    redNueva = idRed.IsNull;
                    var existentes = new List<string>();
                    if (redNueva) idLista = BuscarListaPiezas(tr, Str(a, "lista_piezas"));
                    else
                    {
                        var net = (Civ.Network)tr.GetObject(idRed, OpenMode.ForRead);
                        idLista = net.PartsListId;
                        foreach (ObjectId id in net.GetPipeIds()) existentes.Add(((Civ.Part)tr.GetObject(id, OpenMode.ForRead)).Name);
                    }
                    var piezas = LeerPiezas(tr, idLista, Civ.DomainType.Pipe);
                    if (estructuras != "ninguna") estructura = ElegirEstructura(tr, idLista, estructuras, Str(a, "familia_estructura"), Str(a, "tamano_estructura"));
                    var errores = new List<string>(erroresCsv);
                    foreach (var e in erroresCsv) informe.Add(new Dictionary<string, object> { ["obra"] = null, ["estado"] = "error", ["detalle"] = e });
                    foreach (var o in obras)
                    {
                        if (existentes.Any(n => string.Equals(n, o.Id, StringComparison.OrdinalIgnoreCase)))
                        {
                            if (siExiste == "omitir") { informe.Add(new Dictionary<string, object> { ["obra"] = o.Id, ["estado"] = "omitida", ["detalle"] = "ya existe en la red" }); continue; }
                            errores.Add(o.Id + ": ya existe un tubo con ese nombre en la red (si_existe = omitir para saltarla)");
                            informe.Add(new Dictionary<string, object> { ["obra"] = o.Id, ["estado"] = "error", ["detalle"] = "ya existe en la red" });
                            continue;
                        }
                        var el = RedTuberias.ElegirTubo(piezas.Select(p => p.Medida).ToList(), o);
                        if (el.Error != null)
                        {
                            errores.Add(o.Id + ": " + el.Error);
                            informe.Add(new Dictionary<string, object> { ["obra"] = o.Id, ["estado"] = "error", ["detalle"] = el.Error });
                            continue;
                        }
                        plan.Add((o, piezas.First(p => p.Medida.IndiceFamilia == el.Medida.IndiceFamilia && p.Medida.IndiceTamano == el.Medida.IndiceTamano)));
                    }
                    if (errores.Count > 0 && !omitirErrores)
                        throw new ArgumentException("No se crea ninguna obra: " + errores.Count + " con error. " + string.Join(" | ", errores) + " (omitir_errores=true crea las demás).");
                    if (errores.Count > 0) ctx.Avisos.Add(errores.Count + " obras con error no se crean (omitir_errores): " + string.Join(" | ", errores));
                    if (plan.Count == 0) throw new ArgumentException("No queda ninguna obra que crear (mira el informe).");
                    esperado["tubos_creados"] = plan.Count;
                    return new Dictionary<string, object> { ["red"] = red, ["red_existe"] = !redNueva, ["tubos_creados"] = 0 };
                },
                Prevision = tr => new Dictionary<string, object>
                {
                    ["red"] = red, ["red_existe"] = true, ["red_nueva"] = redNueva, ["lista_piezas"] = NombreDeEstilo(tr, idLista), ["tubos_creados"] = plan.Count,
                    ["estructuras"] = estructuras == "ninguna" ? "ninguna" : estructuras + " (" + estructura.Medida.Familia + ", " + estructura.Medida.Tamano + ")",
                    ["obras"] = plan.Select(p => (object)new Dictionary<string, object>
                    {
                        ["obra"] = p.o.Id, ["medida"] = p.o.DescribirMedida(), ["familia"] = p.medida.Medida.Familia, ["tamano"] = p.medida.Medida.Tamano,
                        ["fondo_entrada"] = p.o.ZEnt, ["fondo_salida"] = p.o.ZSal, ["largo_2d"] = N(RedTuberias.Longitud2D(p.o)), ["pendiente_fondo"] = N(RedTuberias.Pendiente(p.o))
                    }).ToList(),
                    ["no_se_crean"] = informe
                },
                Esperado = esperado,
                Crear = tr =>
                {
                    creados.Clear();
                    if (redNueva) idRed = CrearRedEn(tr, ctx.Db, red, idLista, Str(a, "capa"), ObjectId.Null, ObjectId.Null, ctx.Avisos);
                    var net = (Civ.Network)tr.GetObject(idRed, OpenMode.ForWrite);
                    foreach (var (o, medida) in plan) creados.Add((o, CrearTuboObra(tr, net, o, medida, estructuras, estructura, ctx.Avisos)));
                    return idRed;
                },
                Despues = (tr, id) =>
                {
                    var lista = new List<object>();
                    int ok = 0;
                    double maxDz = 0;
                    foreach (var (o, idTubo) in creados)
                    {
                        var d = DatosTubo(tr, (Civ.Pipe)tr.GetObject(idTubo, OpenMode.ForRead));
                        var ent = (Dictionary<string, object>)d["entrada"]; var sal = (Dictionary<string, object>)d["salida"];
                        var c = RedTuberias.Comparar(o, (double?)ent["x"], (double?)ent["y"], (double?)ent["cota_fondo"], (double?)sal["x"], (double?)sal["y"], (double?)sal["cota_fondo"]);
                        if (c.Ok) ok++;
                        maxDz = Math.Max(maxDz, Math.Max(Math.Abs(c.DzEnt ?? 0), Math.Abs(c.DzSal ?? 0)));
                        lista.Add(new Dictionary<string, object>
                        {
                            ["obra"] = o.Id, ["estado"] = c.Ok ? "creada" : "creada con diferencias", ["tubo"] = d["nombre"], ["familia"] = d["familia"], ["tamano"] = d["tamano"],
                            ["fondo_entrada"] = ent["cota_fondo"], ["fondo_salida"] = sal["cota_fondo"], ["diferencia_fondo_entrada"] = c.DzEnt, ["diferencia_fondo_salida"] = c.DzSal,
                            ["largo_2d"] = d["largo_2d"], ["pendiente_fondo"] = d["pendiente_fondo"], ["estructura_entrada"] = d["estructura_entrada"], ["estructura_salida"] = d["estructura_salida"]
                        });
                    }
                    lista.AddRange(informe);
                    return new Dictionary<string, object>
                    {
                        ["red"] = ((Civ.Network)tr.GetObject(id, OpenMode.ForRead)).Name, ["red_existe"] = true, ["tubos_creados"] = creados.Count,
                        ["obras_exactas"] = ok, ["maxima_diferencia_fondo"] = N(maxDz), ["informe"] = lista
                    };
                },
                Verificar = d =>
                {
                    if (!(d["obras_exactas"] is int ok) || ok != creados.Count)
                        throw new InvalidOperationException("Solo " + d["obras_exactas"] + " de " + creados.Count + " obras quedaron con las cotas pedidas (máxima diferencia " + d["maxima_diferencia_fondo"] + " m). Mira el informe; deshaz con _.UNDO 1.");
                }
            });
        }

        // ------------------------------------------------------------------ lecturas
        private static object LeerRedTuberias(JsonElement a)
        {
            var doc = DocActivo();
            string red = Str(a, "red"), ruta = Str(a, "ruta");
            bool solido = Bool(a, "comprobar_solido", false);
            List<ObraTubo> obras = null; List<string> erroresCsv = null;
            if (!string.IsNullOrWhiteSpace(ruta))
            {
                if (!File.Exists(ruta)) throw new FileNotFoundException("No existe el CSV con el que comparar: " + ruta);
                (obras, erroresCsv) = RedTuberias.LeerCsv(File.ReadAllText(ruta, Encoding.UTF8));
            }
            using (BloquearParaLeer(doc))
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                if (string.IsNullOrWhiteSpace(red))
                {
                    var redes = new List<object>();
                    foreach (ObjectId id in CivilApplication.ActiveDocument.GetPipeNetworkIds()) redes.Add(EstadoRed(tr, id));
                    tr.Commit();
                    return new { redes };
                }
                var idRed = BuscarRed(tr, red.Trim());
                var estado = EstadoRed(tr, idRed);
                var net = (Civ.Network)tr.GetObject(idRed, OpenMode.ForRead);
                var tubos = new List<Dictionary<string, object>>();
                foreach (ObjectId id in net.GetPipeIds())
                    if (tr.GetObject(id, OpenMode.ForRead) is Civ.Pipe t) tubos.Add(DatosTubo(tr, t, solido));
                var estructuras = new List<object>();
                foreach (ObjectId id in net.GetStructureIds())
                    if (tr.GetObject(id, OpenMode.ForRead) is Civ.Structure s) estructuras.Add(DatosEstructura(tr, s));
                object comparacion = null;
                if (obras != null)
                {
                    var filas = new List<object>();
                    int ok = 0; double maxDz = 0;
                    foreach (var o in obras)
                    {
                        var t = tubos.FirstOrDefault(x => string.Equals(x["nombre"] as string, o.Id, StringComparison.OrdinalIgnoreCase));
                        var ent = t?["entrada"] as Dictionary<string, object>; var sal = t?["salida"] as Dictionary<string, object>;
                        var c = RedTuberias.Comparar(o, (double?)ent?["x"], (double?)ent?["y"], (double?)ent?["cota_fondo"], (double?)sal?["x"], (double?)sal?["y"], (double?)sal?["cota_fondo"]);
                        if (c.Ok) ok++;
                        if (c.Encontrada) maxDz = Math.Max(maxDz, Math.Max(Math.Abs(c.DzEnt.Value), Math.Abs(c.DzSal.Value)));
                        filas.Add(new { obra = o.Id, encontrada = c.Encontrada, ok = c.Ok, diferencia_fondo_entrada = c.DzEnt, diferencia_fondo_salida = c.DzSal, diferencia_xy_entrada = c.DxyEnt, diferencia_xy_salida = c.DxySal });
                    }
                    comparacion = new { csv = Path.GetFileName(ruta), obras = obras.Count, exactas = ok, maxima_diferencia_fondo = N(maxDz), tolerancia = RedTuberias.ToleranciaCota, errores_csv = erroresCsv, filas };
                }
                tr.Commit();
                return new { red = estado, tubos, estructuras, comparacion, nota = "cota_fondo = cota_eje − alto interior / 2 (los puntos de un tubo de Civil 3D son los de su eje). pendiente: Pipe.Slope de Civil 3D; pendiente_fondo: (fondo entrada − fondo salida) / largo_2d, en tanto por uno." };
            }
        }

        private static object ListarPiezasRed(JsonElement a)
        {
            var doc = DocActivo();
            using (BloquearParaLeer(doc))
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                ObjectId idLista = !string.IsNullOrWhiteSpace(Str(a, "red")) && string.IsNullOrWhiteSpace(Str(a, "lista_piezas"))
                    ? ((Civ.Network)tr.GetObject(BuscarRed(tr, Str(a, "red").Trim()), OpenMode.ForRead)).PartsListId
                    : BuscarListaPiezas(tr, Str(a, "lista_piezas"));
                object Familias(Civ.DomainType dominio) => LeerPiezas(tr, idLista, dominio).GroupBy(p => p.Medida.Familia).Select(g => (object)new
                {
                    familia = g.Key, forma = g.First().Medida.Forma, tipo = g.First().Medida.TipoPieza,
                    tamanos = g.Select(p => (object)new { nombre = p.Medida.Tamano, medida = dominio == Civ.DomainType.Pipe ? RedTuberias.DescribirMedida(p.Medida) : null, diametro = N(p.Medida.Diametro ?? double.NaN), ancho = N(p.Medida.Ancho ?? double.NaN), alto = N(p.Medida.Alto ?? double.NaN) }).ToList()
                }).ToList();
                var r = new { lista_piezas = NombreDeEstilo(tr, idLista), tubos = Familias(Civ.DomainType.Pipe), estructuras = Familias(Civ.DomainType.Structure), unidades = "m (convertidas desde las del catálogo)" };
                tr.Commit();
                return r;
            }
        }
    }
}
