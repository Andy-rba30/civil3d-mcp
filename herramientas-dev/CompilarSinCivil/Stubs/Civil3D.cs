// Sustitutos mínimos de la API de Civil 3D (AeccDbMgd) SOLO para compilar el plugin sin Civil 3D. Ver LEEME.md.
using System;
using System.Collections;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace Autodesk.Civil.ApplicationServices
{
    using Autodesk.Civil.DatabaseServices;
    public class CivilDocument
    {
        public ObjectIdCollection GetAlignmentIds() => new ObjectIdCollection();
        public ObjectIdCollection GetSurfaceIds() => new ObjectIdCollection();
        public ObjectIdCollection GetSampleLineGroupIds() => new ObjectIdCollection();
        public ObjectIdCollection GetIntersectionIds() => new ObjectIdCollection();
        public CorridorCollection CorridorCollection => new CorridorCollection();
        public AssemblyCollection AssemblyCollection => new AssemblyCollection();
        public IntersectionCollection IntersectionCollection => new IntersectionCollection();
        public Autodesk.Civil.Settings.SettingsRoot Settings => new Autodesk.Civil.Settings.SettingsRoot();
        // 1.7.0 (crear_superficie_tin): grupos de puntos y estilos del dibujo
        public PointGroupCollection PointGroups => new PointGroupCollection();
        public Autodesk.Civil.DatabaseServices.Styles.StylesRoot Styles => new Autodesk.Civil.DatabaseServices.Styles.StylesRoot();
        // 1.8.0 (crear_alineamiento_desde_polilinea): sitios
        public ObjectIdCollection GetSiteIds() => new ObjectIdCollection();
        public ObjectIdCollection GetSitelessAlignmentIds() => new ObjectIdCollection();
        // 1.23.0 (crear_ensamblaje): subensamblajes del dibujo
        public SubassemblyCollection SubassemblyCollection => new SubassemblyCollection();
        // 1.27.0 (red_tuberias): redes de tuberías
        public ObjectIdCollection GetPipeNetworkIds() => new ObjectIdCollection();
    }
    public static class CivilApplication { public static CivilDocument ActiveDocument => new CivilDocument(); }
}

namespace Autodesk.Civil
{
    // 1.29.0 (interseccion): valores por verificar (VALIDACION_129, paso 0); el plugin los elige por nombre
    public enum CurbReturnCurveGroupType { }

    public enum DrawingUnitType { Feet, Meters }
    // 1.21.0 (crear_bordes_calzada): tipo de transición de una región de ensanchamiento; sin valores (solo ToString())
    public enum TransitionType { }
    // 1.8.0: valores de la configuración (PropertyObjectId.Value, PropertyString.Value)
    public class PropertyObjectId { public ObjectId Value { get; set; } }
    public class PropertyString { public string Value { get; set; } }
    // 1.20.0 (listar_peralte, aplicar_peralte): enumerados del peralte. El catálogo no trae sus valores: van vacíos y el
    // plugin los resuelve por nombre en tiempo de ejecución (Enum.GetNames); por verificar en Civil 3D
    public enum SuperelevationCriticalStationType { }
    public enum SuperelevationAttainmentRegionType { }
    public enum SuperelevationCrossSegmentType { }
    // 1.25.0 (regiones verificar): puntos de una línea característica (por verificar el nombre del valor)
    public enum FeatureLinePointType { AllPoints, PIPoints, ElevationPoints }
    public enum SuperelevationTransitionRegionType { }
    public enum SurfaceBoundaryType { Outer, Hide, Show, DataClip }
    // 1.30.0 (B-3.1, clotoides): definición de la espiral de AddFreeSCS (catálogo: Autodesk.Civil.SpiralType). Sin
    // valores: el plugin elige el nombre real (Clothoid) por reflexión al ejecutar; por verificar en Civil 3D
    public enum SpiralType { }
}

namespace Autodesk.Civil.Settings
{
    // Configuración del dibujo → Unidades y zona (extension_superficie)
    public class SettingsUnitZone { public string CoordinateSystemCode { get; set; } public Autodesk.Civil.DrawingUnitType DrawingUnits { get; set; } }
    // 1.8.0 (crear_alineamiento_desde_polilinea): capa de objetos de las alineaciones y estilos por defecto
    public enum SettingsObjectLayerType { Alignment, Surface, Corridor, Profile, ProfileView }
    public class SettingsObjectLayer { public ObjectId LayerId { get; set; } public string LayerName { get; set; } }
    public class SettingsObjectLayers { public SettingsObjectLayer GetObjectLayerSetting(SettingsObjectLayerType tipo) => new SettingsObjectLayer(); }
    public class SettingsDrawing
    {
        public SettingsUnitZone UnitZoneSettings => new SettingsUnitZone();
        public SettingsObjectLayers ObjectLayerSettings => new SettingsObjectLayers();
    }
    public class SettingsAlignment
    {
        public class SettingsStyles
        {
            public Autodesk.Civil.PropertyObjectId AlignmentStyleId => new Autodesk.Civil.PropertyObjectId();
            public Autodesk.Civil.PropertyString AlignmentStyle => new Autodesk.Civil.PropertyString();
            public Autodesk.Civil.PropertyObjectId AlignmentLabelSetId => new Autodesk.Civil.PropertyObjectId();
            public Autodesk.Civil.PropertyString AlignmentLabelSet => new Autodesk.Civil.PropertyString();
        }
        public SettingsStyles StyleSettings => new SettingsStyles();
    }
    // 1.23.0 (crear_ensamblaje): ajustes del comando Crear ensamblaje (el plugin lee StyleSettings por reflexión)
    public class SettingsCmdCreateAssembly { }
    // 1.9.0 (crear_perfil_terreno_y_vista): estilos por defecto de perfiles y de vistas de perfil
    public class SettingsProfile
    {
        public class SettingsStyles
        {
            public Autodesk.Civil.PropertyObjectId ProfileStyleId => new Autodesk.Civil.PropertyObjectId();
            public Autodesk.Civil.PropertyString ProfileStyle => new Autodesk.Civil.PropertyString();
            public Autodesk.Civil.PropertyObjectId ProfileLabelSetId => new Autodesk.Civil.PropertyObjectId();
            public Autodesk.Civil.PropertyString ProfileLabelSet => new Autodesk.Civil.PropertyString();
        }
        public SettingsStyles StyleSettings => new SettingsStyles();
    }
    public class SettingsProfileView
    {
        public class SettingsStyles
        {
            public Autodesk.Civil.PropertyObjectId ProfileViewStyleId => new Autodesk.Civil.PropertyObjectId();
            public Autodesk.Civil.PropertyString ProfileViewStyle => new Autodesk.Civil.PropertyString();
            public Autodesk.Civil.PropertyObjectId ProfileViewBandStyleId => new Autodesk.Civil.PropertyObjectId();
            public Autodesk.Civil.PropertyString ProfileViewBandStyle => new Autodesk.Civil.PropertyString();
        }
        public SettingsStyles Styles => new SettingsStyles();
    }
    // 1.13.0 (crear_secciones): estilo de vista de sección por defecto
    public class SettingsSectionView
    {
        public class SettingsStyles
        {
            public Autodesk.Civil.PropertyObjectId SectionViewStyleId => new Autodesk.Civil.PropertyObjectId();
        }
        public SettingsStyles Styles => new SettingsStyles();
    }
    // 1.17.2 (crear_superficie_tin): estilo de superficie por defecto (la propiedad se llama Styles, no StyleSettings)
    public class SettingsSurface
    {
        public class SettingsStyles
        {
            public Autodesk.Civil.PropertyObjectId SurfaceStyleId => new Autodesk.Civil.PropertyObjectId();
            public Autodesk.Civil.PropertyString Surface => new Autodesk.Civil.PropertyString();
        }
        public SettingsStyles Styles => new SettingsStyles();
    }
    public class SettingsRoot
    {
        public SettingsDrawing DrawingSettings => new SettingsDrawing();
        public T GetSettings<T>() where T : class, new() => new T();
    }
}

namespace Autodesk.Civil.DatabaseServices
{
    // 1.10.0 (crear_rasante): clase base de los estilos (Autodesk.Civil.DatabaseServices.DBObject.Name se lee; StyleBase.Name la oculta solo con escritura)
    public class DBObject : Autodesk.AutoCAD.DatabaseServices.DBObject { public string Name { get; set; } public string Description { get; set; } }
    public class Entity : Autodesk.AutoCAD.DatabaseServices.Entity { public string Name { get; set; } public string Description { get; set; } public ObjectId StyleId { get; set; } public string StyleName { get; set; } }

    public class ColeccionIds : IEnumerable { public int Count => 0; public IEnumerator GetEnumerator() => new List<ObjectId>().GetEnumerator(); }
    public class CorridorCollection : ColeccionIds
    {
        // 1.11.0 (crear_corredor): corredor con línea base y región en una llamada (confirmado en el catálogo; devuelve ObjectId)
        public ObjectId Add(string corridorName, string baselineName, ObjectId alignmentId, ObjectId profileId, string baselineRegionName, ObjectId assemblyId) => ObjectId.Null;
    }
    public class AssemblyCollection : ColeccionIds
    {
        // 1.23.0 (crear_ensamblaje): confirmado en el catálogo
        public ObjectId Add(string assemblyName, AssemblyType type, Point3d location) => ObjectId.Null;
    }
    // 1.23.0 (crear_ensamblaje): confirmado en el catálogo
    public class SubassemblyCollection : ColeccionIds
    {
        public ObjectId ImportStockSubassembly(string subassemblyName, string className, Point3d location) => ObjectId.Null;
        public ObjectId ImportSACSubassembly(string subassemblyName, string pktFilePath, Point3d location) => ObjectId.Null;
        public ObjectIdCollection GetSubassemblyIdsByName(string subassemblyName) => new ObjectIdCollection();
    }
    public class IntersectionCollection : ColeccionIds { }

    // ---- alineamientos y perfiles
    public enum ProfileType { EG, FG, Other }
    public enum ProfileEntityType { Tangent, Circular, Parabolic, Asymmetric, ParabolaSymmetric, ParabolaAsymmetric }
    // 1.10.0 (crear_rasante): el catálogo no registra los valores de este enumerado; el plugin no los nombra (solo ToString)
    public enum VerticalCurveType { Crest, Sag }
    public class ProfileEntity
    {
        public double StartStation => 0; public double EndStation => 0; public ProfileEntityType EntityType => ProfileEntityType.Tangent;
        // 1.10.0 (crear_rasante): relectura de las entidades
        public uint EntityId => 0; public uint EntityBefore => 0; public uint EntityAfter => 0;
        public double Length { get; set; }
        public double StartElevation => 0; public double EndElevation => 0;
    }
    // 1.10.0 (crear_rasante): tangentes y curvas verticales del perfil
    public class ProfileTangent : ProfileEntity { public double Grade => 0; }
    public class ProfileParabolaSymmetric : ProfileEntity
    {
        public double K { get; set; } public double Radius { get; set; } public double GradeIn => 0; public double GradeOut => 0; public double GradeChange => 0;
        public double PVIStation => 0; public double PVIElevation => 0; public VerticalCurveType CurveType => VerticalCurveType.Crest;
        public double HighLowPointStation => 0; public double HighLowPointElevation => 0; public double TangentOffsetAtPVI => 0;
    }
    public class ProfileCircular : ProfileEntity
    {
        public double K { get; set; } public double Radius { get; set; } public double GradeIn => 0; public double GradeOut => 0; public double GradeChange => 0;
        public double PVIStation => 0; public double PVIElevation => 0; public VerticalCurveType CurveType => VerticalCurveType.Crest;
        public double HighLowPointStation => 0; public double HighLowPointElevation => 0;
    }
    public class ProfileEntityCollection : IEnumerable
    {
        public int Count => 0;
        public ProfileEntity this[int i] => new ProfileEntity();
        public IEnumerator GetEnumerator() => new List<ProfileEntity>().GetEnumerator();
        // 1.10.0 (crear_rasante): curvas libres apoyadas en un PVI
        public ProfileParabolaSymmetric AddFreeSymmetricParabolaByPVIAndCurveLength(ProfilePVI pvi, double longitud) => new ProfileParabolaSymmetric();
        public ProfileParabolaSymmetric AddFreeSymmetricParabolaByPVIAndK(ProfilePVI pvi, double k) => new ProfileParabolaSymmetric();
        public ProfileCircular AddFreeCircularCurveByPVIAndLength(ProfilePVI pvi, double longitud) => new ProfileCircular();
        public ProfileCircular AddFreeCircularCurveByPVIAndRadius(ProfilePVI pvi, double radio) => new ProfileCircular();
        public ProfileEntity EntityAtId(uint id) => new ProfileEntity();
        // 1.30.0 (editar_rasante mismo_objeto, B-4.1): vaciar el perfil antes de reescribirlo; confirmados en el catálogo, por verificar
        public void Clear() { }
        public void Remove(ProfileEntity entity) { }
        public void RemoveAt(int index) { }
        // 1.30.0 (mismo_objeto): en un perfil vaciado, AddPVI en la progresiva inicial falla; la primera tangente va con esto
        public ProfileTangent AddFixedTangent(Autodesk.AutoCAD.Geometry.Point2d inicio, Autodesk.AutoCAD.Geometry.Point2d fin) => new ProfileTangent();
    }
    public class ProfilePVI
    {
        public double RawStation { get; set; } public double Elevation { get; set; } public double Station { get; set; }
        // 1.10.0 (crear_rasante): pendientes y curva del PVI
        public double GradeIn { get; set; } public double GradeOut { get; set; }
        public ProfileEntityType PVIType => ProfileEntityType.Tangent;
        public ProfileEntity VerticalCurve => new ProfileEntity();
    }
    public class ProfilePVICollection : IEnumerable
    {
        public int Count => 0;
        public ProfilePVI this[int i] => new ProfilePVI();
        public IEnumerator GetEnumerator() => new List<ProfilePVI>().GetEnumerator();
        // 1.10.0 (crear_rasante): alta de PVI en un perfil de composición
        public ProfilePVI AddPVI(double progresiva, double cota) => new ProfilePVI();
        public ProfilePVI AddPVISymParabola(double progresiva, double cota, double longitud) => new ProfilePVI();
        public ProfilePVI AddPVIArc(double progresiva, double cota, double radio) => new ProfilePVI();
        public ProfilePVI GetPVIAt(double progresiva, double cota) => new ProfilePVI();
        // 1.30.0 (editar_rasante mismo_objeto, metodo remove_at): PVI que queden tras quitar las entidades; confirmado en el catálogo, por verificar
        public void RemoveAt(int index) { }
    }
    public class Profile : Entity
    {
        public ProfileType ProfileType => ProfileType.FG;
        public double StartingStation => 0; public double EndingStation => 0;
        public ProfilePVICollection PVIs => new ProfilePVICollection();
        public ProfileEntityCollection Entities => new ProfileEntityCollection();
        public ObjectId AlignmentId => ObjectId.Null;
        public double ElevationAt(double pk) => 0;
        // 1.9.0 (crear_perfil_terreno_y_vista)
        public double ElevationMin => 0; public double ElevationMax => 0;
        public static ObjectId CreateFromSurface(string nombre, ObjectId alineamiento, ObjectId superficie, ObjectId capa, ObjectId estilo, ObjectId etiquetas) => ObjectId.Null;
        // 1.10.0 (crear_rasante): perfil de composición (FG) vacío al que se añaden PVI y curvas
        public static ObjectId CreateByLayout(string nombre, ObjectId alineamiento, ObjectId capa, ObjectId estilo, ObjectId etiquetas) => ObjectId.Null;
        public double GradeAt(double pk) => 0;
        public double Length => 0;
    }
    // ---- 1.9.0 (crear_perfil_terreno_y_vista): vista de perfil y sus bandas
    public class ProfileViewBandItem { public ObjectId Profile1Id { get; set; } public ObjectId Profile2Id { get; set; } }
    public class ProfileViewBandItemCollection : IEnumerable<ProfileViewBandItem>
    {
        public int Count => 0;
        public ProfileViewBandItem this[int i] => new ProfileViewBandItem();
        public IEnumerator<ProfileViewBandItem> GetEnumerator() => new List<ProfileViewBandItem>().GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
    public class ProfileViewBandSet
    {
        public ProfileViewBandItemCollection GetBottomBandItems() => new ProfileViewBandItemCollection();
        public ProfileViewBandItemCollection GetTopBandItems() => new ProfileViewBandItemCollection();
        public void SetBottomBandItems(ProfileViewBandItemCollection items) { }
        public void SetTopBandItems(ProfileViewBandItemCollection items) { }
    }
    public class ProfileView : Entity
    {
        public static ObjectId Create(ObjectId alineamiento, Point3d insercion, string nombre, ObjectId conjuntoBandas, ObjectId estilo) => ObjectId.Null;
        public Point3d Location { get; set; }
        public double StationStart { get; set; } public double StationEnd { get; set; }
        public double ElevationMin { get; set; } public double ElevationMax { get; set; }
        public string AlignmentName => "";
        public ProfileViewBandSet Bands => new ProfileViewBandSet();
    }
    public class Alignment : Entity
    {
        public double StartingStation => 0; public double EndingStation => 0; public double Length => 0;
        public ObjectIdCollection GetProfileIds() => new ObjectIdCollection();
        public ObjectIdCollection GetProfileViewIds() => new ObjectIdCollection();   // 1.9.0
        public ObjectIdCollection GetSampleLineGroupIds() => new ObjectIdCollection();
        public void StationOffset(double x, double y, ref double pk, ref double desplazamiento) { }
        public void PointLocation(double pk, double desplazamiento, ref double x, ref double y) { }
        public void PointLocation(double pk, double desplazamiento, double tol, ref double x, ref double y, ref double rumbo) { }
        // 1.8.0 (crear_alineamiento_desde_polilinea)
        public static ObjectId Create(Autodesk.Civil.ApplicationServices.CivilDocument doc, PolylineOptions opciones, string nombre, ObjectId sitio, ObjectId capa, ObjectId estilo, ObjectId etiquetas) => ObjectId.Null;
        // 1.25.0 (landxml importar): eje vacío (por verificar; con AlignmentType se busca por reflexión)
        public static ObjectId Create(Autodesk.Civil.ApplicationServices.CivilDocument doc, string nombre, ObjectId sitio, ObjectId capa, ObjectId estilo, ObjectId etiquetas) => ObjectId.Null;
        public AlignmentEntityCollection Entities => new AlignmentEntityCollection();
        public string SiteName => "";
        // 1.20.0 (listar_peralte, aplicar_peralte): confirmados en el catálogo (consulta de la orquestadora, 17/11/2026); por verificar
        public SuperelevationCurveCollection SuperelevationCurves => new SuperelevationCurveCollection();
        public SuperelevationCriticalStationCollection SuperelevationCriticalStations => new SuperelevationCriticalStationCollection();
        public SuperelevationType SuperelevationType => default;
        public bool UseDesignCriteriaFile { get; set; }
        public string CriteriaFileName { get; set; }
        // Ronda E, tarea 7.4 (listar_peralte con progresivas, comprobación de aplicar_peralte): firma del catálogo (20/11/2026), por verificar
        public double GetCrossSlopeAtStation(double station, Autodesk.Civil.SuperelevationCrossSegmentType crossSegmentType, bool applySmoothing) => 0;
        // 1.21.0 (crear_bordes_calzada, listar_bordes_calzada): alineamientos desplazados (confirmados en el catálogo, por verificar)
        public static ObjectId CreateOffsetAlignment(string alignmentName, ObjectId parentAlignmentId, double offset, ObjectId styleId) => ObjectId.Null;
        public bool IsOffsetAlignment => false;
        public OffsetAlignmentInfo OffsetAlignmentInfo => new OffsetAlignmentInfo();
        public ObjectIdCollection GetChildOffsetAlignmentIds() => new ObjectIdCollection();
        // 1.29.0 (interseccion): acuerdos de esquina (alineamientos conectados); firmas del catálogo, por verificar
        public ObjectId SiteId => ObjectId.Null;
        public static ObjectId CreateConnectedAlignment(string alignmentName, ObjectId siteId, ObjectId layerId, ObjectId styleId, ObjectId labelSetId, ConnectedAlignmentParams connectedAlignmentParams) => ObjectId.Null;
        public bool IsConnectedAlignment => false;
        public ConnectedAlignmentInfo ConnectedAlignmentInfo => null;
    }
    // ---- 1.29.0 (interseccion): firmas del catálogo (consulta del 30/11/2026), por verificar
    public class ConnectedAlignmentParams
    {
        public ObjectId IncomingParentAlignmentId { get; set; } public double IncomingParentAlignmentStation { get; set; }
        public ObjectId OutgoingParentAlignmentId { get; set; } public double OutgoingParentAlignmentStation { get; set; }
        public double OffsetIn { get; set; } public double OffsetOut { get; set; }
        public double ConnectionOverlapLengthIn { get; set; } public double ConnectionOverlapLengthOut { get; set; }
        public Autodesk.Civil.CurbReturnCurveGroupType CurveGroupType { get; set; }
        public double CurveRadius { get; set; }
        public double ArcInRadius { get; set; } public double ArcMiddleRadius { get; set; } public double ArcOutRadius { get; set; }
        public double ArcInLength { get; set; } public double ArcOutLength { get; set; }
    }
    public class ConnectedAlignmentInfo
    {
        public ObjectId IncomingParentAlignmentId => ObjectId.Null; public ObjectId OutgoingParentAlignmentId => ObjectId.Null;
        public double OffsetIn { get; set; } public double OffsetOut { get; set; }
        public Autodesk.Civil.CurbReturnCurveGroupType CurveGroupType => default;
    }
    public class ConnectedAlignmentArcInfo : ConnectedAlignmentInfo { public double CurveRadius { get; set; } }
    public class ConnectedAlignmentCCCInfo : ConnectedAlignmentInfo
    {
        public double ArcInRadius { get; set; } public double ArcMiddleRadius { get; set; } public double ArcOutRadius { get; set; }
        public double ArcInLength { get; set; } public double ArcOutLength { get; set; }
    }
    // ---- 1.20.0 (listar_peralte, aplicar_peralte): peralte del eje; firmas del catálogo (consulta de la orquestadora, 17/11/2026), por verificar
    public enum SuperelevationType { }
    public class SECurve
    {
        public string Name { get; set; }
        public double StartStation => 0; public double EndStation => 0;
        public ObjectId ParentAlignmentId => ObjectId.Null;
        public SuperelevationCriticalStationCollection CriticalStations => new SuperelevationCriticalStationCollection();
    }
    public class SuperelevationCurve : SECurve { }
    public class SuperelevationCurveCollection : IEnumerable<SuperelevationCurve>
    {
        public int Count => 0;
        public SuperelevationCurve AddUserDefinedCurve(AlignmentSubEntity startSubEntity, AlignmentSubEntity endSubEntity) => new SuperelevationCurve();
        public IEnumerator<SuperelevationCurve> GetEnumerator() => new List<SuperelevationCurve>().GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
    public class SuperelevationCriticalStation
    {
        public double Station { get; set; }
        public Autodesk.Civil.SuperelevationCriticalStationType StationType => default;
        public Autodesk.Civil.SuperelevationTransitionRegionType TransitionRegionType => default;
        public string SuperelevationCurveName => "";
        public string TransitionDescription => "";
        public double GetSlope(Autodesk.Civil.SuperelevationCrossSegmentType segmento) => 0;
        public void SetSlope(Autodesk.Civil.SuperelevationCrossSegmentType segmento, double slope) { }
    }
    public class SuperelevationCriticalStationCollection : IEnumerable<SuperelevationCriticalStation>
    {
        public int Count => 0;
        public SuperelevationCriticalStation this[int i] => new SuperelevationCriticalStation();
        public void Add(double station, Autodesk.Civil.SuperelevationCriticalStationType criticalStationType, Autodesk.Civil.SuperelevationAttainmentRegionType attainmentRegionType) { }
        public void Add(double station, Autodesk.Civil.SuperelevationCriticalStationType criticalStationType) { }
        public SuperelevationCriticalStation GetCriticalStationAt(double station, double tolerance) => null;
        public bool IsCriticalStation(double station, double tolerance) => false;
        public void RemoveAt(int index) { }
        public IEnumerator<SuperelevationCriticalStation> GetEnumerator() => new List<SuperelevationCriticalStation>().GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
    // ---- 1.21.0 (crear_bordes_calzada): datos de un alineamiento desplazado, regiones de ensanchamiento y transiciones.
    // Los enumerados van vacíos a propósito: el catálogo no trae sus valores y el plugin solo usa ToString().
    public enum EntitySideType { }
    public enum AlignmentRegionType { }
    public class OffsetAlignmentInfo
    {
        public void AddWidening(double startStation, double endStation, double offsetDistance) { }
        public double NominalOffset { get; set; }
        public EntitySideType Side => default;
        public ObjectId ParentAlignmentId => ObjectId.Null;
        public AlignmentRegionCollection Regions => new AlignmentRegionCollection();
    }
    public class AlignmentRegionCollection : IEnumerable<AlignmentRegion>
    {
        public int Count => 0;
        public AlignmentRegion this[int i] => new AlignmentRegion();
        public IEnumerator<AlignmentRegion> GetEnumerator() => new List<AlignmentRegion>().GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
    public class AlignmentRegion
    {
        public double StartStation { get; set; } public double EndStation { get; set; } public double Length { get; set; }
        public double Offset { get; set; } public double OffsetDist { get; set; } public double IncreasedWidth { get; set; }
        public AlignmentRegionType RegionType { get; set; }
        public AlignmentTransition EntryTransition => new AlignmentTransition();
        public AlignmentTransition ExitTransition => new AlignmentTransition();
    }
    public class AlignmentTransition
    {
        public TransitionDescriptionBase TransitionDescription => new TransitionDescriptionBase();
        public Autodesk.Civil.TransitionType TransitionType { get; set; }
    }
    public class TransitionDescriptionBase { public double StartStation { get; set; } public double EndStation { get; set; } public double Length { get; set; } }
    // ---- 1.8.0 (crear_alineamiento_desde_polilinea): polilínea de origen, entidades del eje y sitios
    public struct PolylineOptions { public ObjectId PlineId { get; set; } public bool AddCurvesBetweenTangents { get; set; } public bool EraseExistingEntities { get; set; } }
    public enum AlignmentEntityType { Line, Arc, Spiral }
    public enum CurveParamType { Radius, Length }
    public enum CurveType { Compound, Reverse }
    public class AlignmentEntity
    {
        public int EntityId => 0; public AlignmentEntityType EntityType => AlignmentEntityType.Line;
        // 1.15.0 (listar_pis): subentidades, para leer el PI que da Civil 3D
        public int SubEntityCount => 0;
        public AlignmentSubEntity this[int i] => new AlignmentSubEntity();
    }
    // 1.24.1 (listar_pis con espirales): progresiva de inicio de cada subentidad, datos del arco y de la espiral
    // 1.30.0 (B-3.1 a B-3.3, clotoides y landxml exportar): progresiva final, longitud y puntos de cada subentidad, centro
    // del arco, PI y definición de la espiral y la subentidad recta (catálogo; por verificar en Civil 3D)
    public class AlignmentSubEntity
    {
        public double StartStation => 0; public double EndStation => 0; public double Length { get; set; }
        public Point2d StartPoint => new Point2d(); public Point2d EndPoint => new Point2d();
    }
    public class AlignmentSubEntityArc : AlignmentSubEntity { public Point2d PIPoint => new Point2d(); public double Radius { get; set; } public double Delta { get; set; } public bool Clockwise => false; public double PIStation => 0; public Point2d CenterPoint { get; set; } }
    public class AlignmentSubEntitySpiral : AlignmentSubEntity { public double RadiusIn => 0; public double RadiusOut => 0; public double A { get; set; } public Point2d SPIPoint => new Point2d(); public Autodesk.Civil.SpiralType SpiralDefinition => default; }
    public class AlignmentSubEntityLine : AlignmentSubEntity { }
    public class AlignmentCurve : AlignmentEntity { public double StartStation => 0; public double EndStation => 0; public double Length { get; set; } public Point2d StartPoint => new Point2d(); public Point2d EndPoint => new Point2d(); }
    public class AlignmentLine : AlignmentCurve { }
    public class AlignmentArc : AlignmentCurve { public double Radius { get; set; } public double Delta { get; set; } public double PIStation => 0; public bool Clockwise => false; public Point2d CenterPoint { get; set; } }
    // 1.30.0 (B-3.1): la curva espiral–círculo–espiral que devuelve AddFreeSCS y el tipo de sus parámetros (Length o A).
    // El enumerado va vacío: el plugin elige el nombre real por reflexión; por verificar en Civil 3D
    public class AlignmentSCS : AlignmentCurve { }
    public class AlignmentSpiral : AlignmentCurve { public double RadiusIn => 0; public double RadiusOut => 0; public Point2d SPIPoint => new Point2d(); public Autodesk.Civil.SpiralType SpiralDefinition => default; }
    public enum SpiralParamType { }
    public class AlignmentEntityCollection
    {
        public int Count => 0;
        public AlignmentEntity GetEntityByOrder(int i) => new AlignmentEntity();
        public AlignmentArc AddFreeCurve(int anterior, int siguiente, double valor, CurveParamType tipoParametro, bool mayorDe180, CurveType tipoCurva) => new AlignmentArc();
        // 1.25.0 (editar_alineamiento): usados en obra con ejecutar_codigo (28 y 29/11/2026); por verificar desde la herramienta
        public AlignmentLine AddFixedLine(int previousEntityId, double distance) => new AlignmentLine();
        // 1.25.0 (landxml importar): entidades fijas por puntos (por verificar)
        public AlignmentLine AddFixedLine(Autodesk.AutoCAD.Geometry.Point3d startPoint, Autodesk.AutoCAD.Geometry.Point3d endPoint) => new AlignmentLine();
        public AlignmentArc AddFixedCurve(Autodesk.AutoCAD.Geometry.Point3d passThroughPoint1, Autodesk.AutoCAD.Geometry.Point3d passThroughPoint2, double radius, bool isClockwise) => new AlignmentArc();
        public AlignmentLine AddFixedLine(int previousEntityId, Autodesk.AutoCAD.Geometry.Point3d startPoint, Autodesk.AutoCAD.Geometry.Point3d endPoint) => new AlignmentLine();
        // 1.30.0 (B-3.1): curva espiral–círculo–espiral libre entre dos entidades (firma del catálogo; por verificar)
        public AlignmentSCS AddFreeSCS(int previousEntityId, int nextEntityId, double spiral1Param, double spiral2Param, SpiralParamType spType, double radius, bool isGreaterThan180, Autodesk.Civil.SpiralType spiralDefinition) => new AlignmentSCS();
    }
    public class Site : Entity { }

    // ---- superficies
    public class GeneralSurfaceProperties
    {
        public double MinimumCoordinateX => 0; public double MaximumCoordinateX => 0;
        public double MinimumCoordinateY => 0; public double MaximumCoordinateY => 0;
        public double MinimumElevation => 0; public double MaximumElevation => 0; public double MeanElevation => 0;
        public uint NumberOfPoints => 0;
    }
    public class Surface : Entity
    {
        public bool IsOutOfDate => false;
        public void Rebuild() { }
        public double FindElevationAtXY(double x, double y) => 0;
        public GeneralSurfaceProperties GetGeneralProperties() => new GeneralSurfaceProperties();
        public SurfaceOperationCollection Operations => new SurfaceOperationCollection();   // en la API real está en Surface
        // 1.30.0 (B-8.1): en la API real BoundariesDefinition está en Surface (catálogo); TinSurface y GridSurface la repiten aquí
        public SurfaceDefinitionBoundaries BoundariesDefinition => new SurfaceDefinitionBoundaries();
    }
    public class DefinicionConCuenta : IEnumerable { public int Count => 0; public IEnumerator GetEnumerator() => new List<object>().GetEnumerator(); }
    public class SurfaceOperationAddBreakline { }
    public class SurfaceOperationPasteSurface : SurfaceOperation { public ObjectId SurfaceId => ObjectId.Null; }
    public class SurfaceDefinitionBreaklines : DefinicionConCuenta
    {
        public SurfaceOperationAddBreakline AddStandardBreaklines(ObjectIdCollection ids, double midOrdinate, double maxDist, double weeding, double weedingAngle) => new SurfaceOperationAddBreakline();
    }
    // 1.25.0 (corrección del uso real, 30/11/2026): como en la API real (catálogo e InspectC3D), SurfaceDefinitionBase<T>
    // y SurfaceOperationCollection NO son enumerables: solo Count, el indexador y RemoveAt. Antes los sustitutos lo eran
    // y foreach compilaba aquí, pero en Civil 3D daba una lista vacía. AddBoundaries se sigue llamando por reflexión.
    public class SurfaceOperation : IDisposable
    {
        public bool Enabled { get; set; } public Guid Guid => Guid.Empty; public void Dispose() { }
        // 1.30.0 (superficie reemplazar_datos con quitar_y_anadir): catálogo, por verificar
        public void MoveUp() { } public void MoveDown() { } public void MoveToTop() { } public void MoveToBottom() { }
    }
    public class SurfaceBoundary { public SurfaceBoundaryType BoundaryType => SurfaceBoundaryType.Outer; public Point3dCollection Vertices => new Point3dCollection(); }
    public class SurfaceOperationAddBoundary : SurfaceOperation, IEnumerable<SurfaceBoundary>
    {
        public string Name { get; set; }
        public SurfaceBoundaryType BoundaryType => SurfaceBoundaryType.Outer;
        public int Count => 0;
        public SurfaceBoundary this[int i] => new SurfaceBoundary();
        public IEnumerator<SurfaceBoundary> GetEnumerator() => new List<SurfaceBoundary>().GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
    public class SurfaceDefinitionBase<T> { public int Count => 0; public T this[int i] => default; public void RemoveAt(int i) { } }
    public class SurfaceDefinitionBoundaries : SurfaceDefinitionBase<SurfaceOperationAddBoundary>
    {
        // Sobrecargas del catálogo; el plugin llama a AddBoundaries por reflexión (1.25.0) y desde 1.30.0 también con Point2dCollection (B-5.2)
        public SurfaceOperationAddBoundary AddBoundaries(ObjectIdCollection boundaryEntities, double midOrdinateDistance, Autodesk.Civil.SurfaceBoundaryType boundaryType, bool useNonDestructiveBreakline) => new SurfaceOperationAddBoundary();
        public SurfaceOperationAddBoundary AddBoundaries(Point2dCollection points, double midOrdinateDistance, Autodesk.Civil.SurfaceBoundaryType boundaryType, bool useNonDestructiveBreakline) => new SurfaceOperationAddBoundary();
        public SurfaceOperationAddBoundary AddBoundaries(Point3dCollection points, double midOrdinateDistance, Autodesk.Civil.SurfaceBoundaryType boundaryType, bool useNonDestructiveBreakline) => new SurfaceOperationAddBoundary();
    }
    // ---- 1.30.0 (superficie dem, reemplazar_datos y elevar; B-1.1, B-1.2 y B-8.2): catálogo de memoria-firma, por verificar en Civil 3D
    public class SurfaceOperationAddDEMFile : SurfaceOperation
    {
        public string DEMFileName { get; set; }
        public string CoordinateSystemCode => "";
        public bool UseCustomNullElevation => false;
        public double CustomeNullElevation => 0;
        public double FileSize => 0;
    }
    public class SurfaceDefinitionDEMFiles : SurfaceDefinitionBase<SurfaceOperationAddDEMFile>
    {
        public SurfaceOperationAddDEMFile AddDEMFile(string filename) => new SurfaceOperationAddDEMFile();
        public SurfaceOperationAddDEMFile AddDEMFile(string filename, bool useCustomNullElevation, double customeNullElevation) => new SurfaceOperationAddDEMFile();
        public SurfaceOperationAddDEMFile AddDEMFile(string filename, string coordinateSystemCode, bool useCustomNullElevation, double customeNullElevation) => new SurfaceOperationAddDEMFile();
    }
    public class SurfaceOperationRaise : SurfaceOperation { public double DeltaElevation => 0; }
    public class SurfaceOperationCollection
    {
        public int Count => 0;
        public SurfaceOperation this[int i] => new SurfaceOperation();
        public SurfaceOperation this[Guid g] => new SurfaceOperation();
        public void RemoveAt(int i) { }
    }
    public class TinSurface : Surface
    {
        public SurfaceDefinitionBreaklines BreaklinesDefinition => new SurfaceDefinitionBreaklines();
        public SurfaceDefinitionBoundaries BoundariesDefinition => new SurfaceDefinitionBoundaries();
        public SurfaceOperationPasteSurface PasteSurface(ObjectId id) => new SurfaceOperationPasteSurface();
        // 1.7.0 (crear_superficie_tin)
        public static ObjectId Create(Database db, string nombre) => ObjectId.Null;
        public static ObjectId Create(string nombre, ObjectId idEstilo) => ObjectId.Null;
        public SurfaceDefinitionPointFiles PointFilesDefinition => new SurfaceDefinitionPointFiles();
        public SurfaceDefinitionPointGroups PointGroupsDefinition => new SurfaceDefinitionPointGroups();
        public TinSurfaceProperties GetTinProperties() => new TinSurfaceProperties();
        // 1.30.0 (superficie dem y elevar)
        public SurfaceDefinitionDEMFiles DEMFilesDefinition => new SurfaceDefinitionDEMFiles();
        public SurfaceOperationRaise RaiseSurface(double deltaElevation) => new SurfaceOperationRaise();
    }
    // ---- 1.7.0 (crear_superficie_tin): archivos de puntos, grupos de puntos y propiedades TIN
    public class TinSurfaceProperties { public int NumberOfTriangles => 0; }
    public class SurfaceOperationAddPointFile : SurfaceOperation
    {
        // 1.30.0 (superficie reemplazar_datos): catálogo, por verificar
        public string PointFileName { get; set; }
        public PointFileFormat FileFormat => new PointFileFormat();
        public bool UseAdjustedElevation => false;
        public bool ShouldTransformPointCoordinates => false;
        public bool ShouldExpandCoordinateData => false;
    }
    public class SurfaceOperationAddPointGroup { }
    public class PointFileFormat : IDisposable
    {
        public string Name => ""; public string Delimiter => ""; public string CommentTag => ""; public string FileExtension => "";
        public void Dispose() { }
    }
    public class PointFileFormatCollection : IEnumerable<PointFileFormat>, IDisposable
    {
        public static PointFileFormatCollection GetPointFileFormats(Database db) => new PointFileFormatCollection();
        public int Count => 0;
        public PointFileFormat this[int i] => new PointFileFormat();
        public PointFileFormat this[string nombre] => new PointFileFormat();
        public IEnumerator<PointFileFormat> GetEnumerator() => new List<PointFileFormat>().GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public void Dispose() { }
    }
    public class SurfaceDefinitionPointFiles : DefinicionConCuenta
    {
        public SurfaceOperationAddPointFile AddPointFile(string ruta, PointFileFormat formato) => new SurfaceOperationAddPointFile();
        // 1.30.0 (superficie reemplazar_datos con quitar_y_anadir): catálogo, por verificar
        public SurfaceOperationAddPointFile AddPointFile(string pointFilename, PointFileFormat pointFileFormat, bool useAdjustedElevation, bool shouldTransformPointCoordinate, bool shouldExpandCoordinateData) => new SurfaceOperationAddPointFile();
    }
    public class SurfaceDefinitionPointGroups : DefinicionConCuenta { public SurfaceOperationAddPointGroup AddPointGroup(ObjectId idGrupo) => new SurfaceOperationAddPointGroup(); }
    public class PointGroup : DBObject { public string Name { get; set; } public uint PointsCount => 0; }
    public class PointGroupCollection : IEnumerable<ObjectId>
    {
        public int Count => 0;
        public ObjectId this[int i] => ObjectId.Null;
        public ObjectId this[string nombre] => ObjectId.Null;
        public bool Contains(string nombre) => false;
        public bool Contains(ObjectId id) => false;
        public IEnumerator<ObjectId> GetEnumerator() => new List<ObjectId>().GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
    public class GridSurface : Surface { public SurfaceDefinitionBoundaries BoundariesDefinition => new SurfaceDefinitionBoundaries(); }
    // ---- 1.14.0 (calcular_volumenes): superficie de volumen TIN (confirmado en el catálogo, consulta de la orquestadora, 13/11/2026)
    public class TinVolumeSurface : Surface
    {
        public static ObjectId Create(string surfaceName, ObjectId baseSurfaceId, ObjectId comparisonSurfaceId) => ObjectId.Null;
        public static ObjectId Create(string surfaceName, ObjectId baseSurfaceId, ObjectId comparisonSurfaceId, ObjectId styleId) => ObjectId.Null;
        public double CutFactor { get; set; }
        public double FillFactor { get; set; }
        public VolumeSurfaceProperties GetVolumeProperties() => new VolumeSurfaceProperties();
        public TinSurfaceProperties GetTinProperties() => new TinSurfaceProperties();
    }
    public class VolumeSurfaceProperties
    {
        public double UnadjustedCutVolume => 0; public double UnadjustedFillVolume => 0; public double UnadjustedNetVolume => 0;
        public double AdjustedCutVolume => 0; public double AdjustedFillVolume => 0; public double AdjustedNetVolume => 0;
        public double CutFactor => 0; public double FillFactor => 0;
        public ObjectId BaseSurface => ObjectId.Null; public ObjectId ComparisonSurface => ObjectId.Null;
    }
    public class GridVolumeSurface : Surface { }

    // ---- corredores
    public enum SubassemblyTargetType { Surface, Elevation, Offset }
    public enum SubassemblyTargetToOption { Nearest, Farthest, Inside, Outside }
    public class SubassemblyTargetInfo
    {
        public string SubassemblyName => ""; public string AssemblyGroupName => ""; public string LogicalName => "";
        public SubassemblyTargetType TargetType => SubassemblyTargetType.Surface;
        public ObjectIdCollection TargetIds { get; set; }
        public SubassemblyTargetToOption TargetToOption { get; set; }
        public bool UseSameSideTarget { get; set; }
    }
    public class SubassemblyTargetInfoCollection : IEnumerable { private SubassemblyTargetInfoCollection() { } internal static SubassemblyTargetInfoCollection Vacia() => new SubassemblyTargetInfoCollection(); public int Count => 0; public SubassemblyTargetInfo this[int i] => new SubassemblyTargetInfo(); public IEnumerator GetEnumerator() => new List<SubassemblyTargetInfo>().GetEnumerator(); }
    public class AppliedAssemblySetting
    {
        public double FrequencyAlongTangents { get; set; } public double FrequencyAlongCurves { get; set; }
        public double FrequencyAlongSpirals { get; set; } public double FrequencyAlongProfileCurves { get; set; }
    }
    public class BaselineRegion
    {
        public string Name { get; set; } public double StartStation { get; set; } public double EndStation { get; set; }
        public ObjectId AssemblyId { get; set; }
        public AppliedAssemblySetting AppliedAssemblySetting => new AppliedAssemblySetting();
        public SubassemblyTargetInfoCollection GetTargets() => SubassemblyTargetInfoCollection.Vacia();
        public void SetTargets(SubassemblyTargetInfoCollection c) { }
        public double[] AdditionalStations() => new double[0];
        public void AddStation(double pk, string descripcion) { }
        public BaselineRegion Split(double pk) => new BaselineRegion();
    }
    public class BaselineRegionCollection : IEnumerable
    {
        public int Count => 0;
        public BaselineRegion this[int i] => new BaselineRegion();
        public BaselineRegion Add(string nombre, ObjectId ensamblaje, double inicio, double fin) => new BaselineRegion();
        public IEnumerator GetEnumerator() => new List<BaselineRegion>().GetEnumerator();
    }
    public class CorridorFeatureLine : IEnumerable { public string CodeName => ""; public Point3dCollection FeatureLinePoints => new Point3dCollection(); public IEnumerator GetEnumerator() => new List<object>().GetEnumerator(); }
    public class FeatureLineCollection : IEnumerable { public string CodeName => ""; public IEnumerator GetEnumerator() => new List<CorridorFeatureLine>().GetEnumerator(); }
    public class BaselineFeatureLines { public IEnumerable FeatureLineCollectionMap => new List<FeatureLineCollection>(); }
    public class Baseline
    {
        public string Name { get; set; } public double StartStation => 0; public double EndStation => 0;
        public ObjectId AlignmentId => ObjectId.Null; public ObjectId ProfileId => ObjectId.Null;
        public BaselineRegionCollection BaselineRegions => new BaselineRegionCollection();
        public BaselineFeatureLines MainBaselineFeatureLines => new BaselineFeatureLines();
        public IEnumerable OffsetBaselineFeatureLinesCol => new List<BaselineFeatureLines>();
        // ronda E (tarea 7.3, seccion_corredor): confirmados en el catálogo (Baseline / BaseBaseline); por verificar
        public AppliedAssembly GetAppliedAssemblyAtStation(double station) => null;
        // 1.25.0 (editar_rasante): cambiar la rasante de una línea base (usado en obra con ejecutar_codigo, 28/11/2026)
        public void SetAlignmentAndProfile(ObjectId alignmentId, ObjectId profileId) { }
        public double[] SortedStations() => new double[0];
    }
    // ronda E (tarea 7.3, seccion_corredor): sección aplicada de un corredor; confirmados en el catálogo, por verificar
    public class AppliedAssembly
    {
        public ObjectId AssemblyId => ObjectId.Null;
        public AppliedSubassemblyCollection GetAppliedSubassemblies() => new AppliedSubassemblyCollection();
    }
    public class AppliedSubassemblyCollection : IEnumerable<AppliedSubassembly>
    {
        public int Count => 0;
        public IEnumerator<AppliedSubassembly> GetEnumerator() => new List<AppliedSubassembly>().GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
    public interface IAppliedSubassemblyParam
    {
        string KeyName { get; } string DisplayName { get; }
        object ValueAsObject { get; } object DesignValueAsObject { get; } bool IsOverriden { get; }
    }
    public class AppliedSubassembly
    {
        public ObjectId SubassemblyId => ObjectId.Null;
        public IAppliedSubassemblyParam[] Parameters => new IAppliedSubassemblyParam[0];
        public CalculatedPointCollection Points => new CalculatedPointCollection();
    }
    public class CorridorCodeCollection : IEnumerable<string>
    {
        public int Count => 0;
        public IEnumerator<string> GetEnumerator() => new List<string>().GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
    public class CalculatedPoint
    {
        public Point3d StationOffsetElevationToBaseline => new Point3d();
        public CorridorCodeCollection CorridorCodes => new CorridorCodeCollection();
    }
    public class CalculatedPointCollection : IEnumerable<CalculatedPoint>
    {
        public int Count => 0;
        public IEnumerator<CalculatedPoint> GetEnumerator() => new List<CalculatedPoint>().GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
    public class BaselineCollection : IEnumerable { public int Count => 0; public IEnumerator GetEnumerator() => new List<Baseline>().GetEnumerator(); }
    public enum CorridorSurfaceBoundaryType { OutsideBoundary, InsideBoundary, RenderOnly }
    public class CorridorSurfaceBoundary { public string Name => ""; public CorridorSurfaceBoundaryType BoundaryType { get; set; } public bool IsCorridorExtents => false; public bool UseAsOuterBoundary { get; set; } }
    public class CorridorSurfaceBoundaryCollection : IEnumerable
    {
        public int Count => 0;
        public CorridorSurfaceBoundary AddCorridorExtentsBoundary(string nombre) => new CorridorSurfaceBoundary();
        public CorridorSurfaceBoundary Add(string nombre, ObjectId polilinea) => new CorridorSurfaceBoundary();
        public string[] BoundaryNames() => new string[0];
        public IEnumerator GetEnumerator() => new List<CorridorSurfaceBoundary>().GetEnumerator();
    }
    // 1.12.0 (crear_superficies_corredor): el catálogo confirma el tipo pero no sus valores; el plugin los busca por nombre (Enum.GetNames)
    public enum OverhangCorrectionType { None, TopLinks, BottomLinks }
    public class CorridorSurface
    {
        public string Name => ""; public ObjectId SurfaceId => ObjectId.Null;
        public string[] LinkCodes() => new string[0]; public string[] PointCodes() => new string[0]; public string[] FeatureLineCodes() => new string[0];
        public void AddLinkCode(string codigo, bool comoLineaRotura) { }
        public void AddFeatureLineCode(string codigo) { }
        public CorridorSurfaceBoundaryCollection Boundaries => new CorridorSurfaceBoundaryCollection();
        // 1.12.0 (crear_superficies_corredor y estado_corredor): IsBuild e IsLinkCodeAsBreakLine se leen por reflexión
        public OverhangCorrectionType OverhangCorrection { get; set; }
        public bool IsBuild { get; set; }
        public bool IsLinkCodeAsBreakLine(string codigo) => false;
    }
    public class CorridorSurfaceCollection : IEnumerable { public int Count => 0; public CorridorSurface Add(string nombre) => new CorridorSurface(); public IEnumerator GetEnumerator() => new List<CorridorSurface>().GetEnumerator(); }
    public class Corridor : Entity
    {
        public bool IsOutOfDate => false; public bool RebuildAutomatic { get; set; }
        public BaselineCollection Baselines => new BaselineCollection();
        public CorridorSurfaceCollection CorridorSurfaces => new CorridorSurfaceCollection();
        public void Rebuild() { }
        public string[] GetLinkCodes() => new string[0];   // 1.12.0 (crear_superficies_corredor)
    }

    // ---- ensamblajes
    public enum AssemblyType { Other, UndividedCrownedRoad, DividedCrownedRoad }
    public enum SubassemblySideType { Left, Right, None }
    public class Subassembly : Entity
    {
        public SubassemblySideType Side { get; set; }   // set desde 1.23.0 (crear_ensamblaje)
        public bool HasSide => true;                     // 1.23.0
        public PointCollection Points => new PointCollection();   // 1.23.0
        public string CodeSetStyleName { get; set; }             // 1.23.0
        public ObjectId SubassemblyHookTo => ObjectId.Null;      // 1.23.0
        public Point3d Origin { get; set; }                       // 1.23.0
        public IEnumerable ParamsString => new List<object>(); public IEnumerable ParamsDouble => new List<object>();
        public IEnumerable ParamsLong => new List<object>(); public IEnumerable ParamsBool => new List<object>();
        public SubassemblyGenerator GeometryGenerator { get; set; }   // ronda E (tarea 7.3, seccion_corredor)
        // 1.30.0 (B-7.1, crear_ensamblaje accion=reemplazar_pieza): confirmados en el catálogo
        public bool IsFromSubassemblyComposer => false;
        public bool HasParentAssembly => false;
    }
    public class SubassemblyGenerator
    {
        public string MacroOrClassName { get; set; }   // ronda E (tarea 7.3)
        public string ProjectOrAssemblyName { get; set; }   // 1.30.0 (B-7.1): confirmado en el catálogo; qué trae en un PKT, por verificar
    }
    public class AssemblyGroup { public string Name { get; set; } public ObjectIdCollection GetSubassemblyIds() => new ObjectIdCollection(); }
    public class AssemblyGroupCollection : IEnumerable { public int Count => 0; public IEnumerator GetEnumerator() => new List<AssemblyGroup>().GetEnumerator(); }
    public class Assembly : Entity
    {
        public AssemblyType Type { get; set; } public AssemblyGroupCollection Groups => new AssemblyGroupCollection();
        // 1.23.0 (crear_ensamblaje): confirmado en el catálogo
        public AssemblyGroup AddSubassembly(ObjectId subassemblyId) => null;
        public void AddSubassembly(ObjectId subassemblyId, Point pointHookTo) { }
        // 1.30.0 (B-7.1): confirmado en el catálogo; subassemblyId = la nueva y targetSubassemblyId = la sustituida, por verificar
        public void ReplaceSubassembly(ObjectId subassemblyId, ObjectId targetSubassemblyId) { }
        public Point3d Location { get; set; }
        public ObjectId CodeSetStyleId { get; set; }
        public ObjectId StyleId { set { } }
    }
    // 1.23.0 (crear_ensamblaje): punto de un subensamblaje
    public class Point { public int Index => 0; public double Offset { get; set; } public double Elevation { get; set; } public IEnumerable Codes => new List<string>(); }
    public class PointCollection : IEnumerable { public IEnumerator GetEnumerator() => new List<Point>().GetEnumerator(); }

    // ---- intersecciones, líneas de muestreo, líneas características
    public enum IntersectionCorridorType { PrimaryRoadCrownMaintained, AllCrownsMaintained }
    public class IntersectionRoad { public ObjectId CenterlineAlignmentId => ObjectId.Null; public double Station => 0; }
    public class IntersectionRoadCollection : IEnumerable { public int Count => 0; public IntersectionRoad this[int i] => new IntersectionRoad(); public IEnumerator GetEnumerator() => new List<IntersectionRoad>().GetEnumerator(); }
    public class Intersection : Entity
    {
        public Point3d Location => new Point3d(); public ObjectId CorridorId => ObjectId.Null;
        public IntersectionCorridorType GradeRuleType => IntersectionCorridorType.PrimaryRoadCrownMaintained;
        public IntersectionRoadCollection IntersectionRoads => new IntersectionRoadCollection();
    }
    public class SectionSource { public string SourceName => ""; public ObjectId SourceId => ObjectId.Null; public bool IsSampled { get; set; } public object SourceType => null; }
    public class SectionSourceCollection : IEnumerable { public int Count => 0; public IEnumerator GetEnumerator() => new List<SectionSource>().GetEnumerator(); }
    // 1.13.0 (crear_secciones): creación de grupos y líneas de muestreo, vértices, secciones y vistas de sección
    public enum SampleLineVertexSideType { }
    public class SampleLineVertex { public Point3d Location => new Point3d(); public int OffsetIndex => 0; public SampleLineVertexSideType Side => default; }
    public class SampleLineVertexCollection : IEnumerable<SampleLineVertex>
    {
        public int Count => 0;
        public SampleLineVertex this[int i] => new SampleLineVertex();
        public IEnumerator<SampleLineVertex> GetEnumerator() => new List<SampleLineVertex>().GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
    public class SampleLine : Entity
    {
        public static ObjectId Create(string sampleLineName, ObjectId sampleLineGroupId, Point2dCollection points) => ObjectId.Null;
        public static ObjectId Create(string sampleLineName, ObjectId sampleLineGroupId, double station) => ObjectId.Null;
        public double Station { get; set; }
        public int Number => 0;
        public ObjectId GroupId => ObjectId.Null;
        public bool LockToStation { get; set; }
        public SampleLineVertexCollection Vertices => new SampleLineVertexCollection();
        public ObjectIdCollection GetSectionIds() => new ObjectIdCollection();
        public ObjectIdCollection GetSectionViewIds() => new ObjectIdCollection();
        // 1.14.2 (calcular_volumenes, identificación de secciones): confirmado en el catálogo (consulta de la orquestadora, 14/11/2026)
        public ObjectId GetSectionId(ObjectId sampledSourceId) => ObjectId.Null;
    }
    public enum SectionSourceType { }
    public class Section : Entity
    {
        public ObjectId SourceId => ObjectId.Null; public string SourceName => ""; public ObjectId SampleLineId => ObjectId.Null;
        // 1.14.2 (calcular_volumenes, identificación de secciones): confirmados en el catálogo (consulta de la orquestadora, 14/11/2026); el catálogo no da los valores de SectionSourceType
        public ObjectId CorridorSurfaceId => ObjectId.Null; public SectionSourceType SourceType => default;
        // 1.14.3 (calcular_volumenes, diagnóstico puntos_secciones): confirmados en el catálogo (consulta de la orquestadora, 13/11/2026); por verificar
        public double LeftSwathWidth => 0; public double RightSwathWidth => 0;
        // 1.14.0 (calcular_volumenes, tabla por progresivas): confirmado en el catálogo (consulta de la orquestadora, 13/11/2026)
        public SectionPointCollection SectionPoints => new SectionPointCollection();
        public double LeftOffset => 0; public double RightOffset => 0;
        public double MaximumElevation => 0; public double MinmumElevation => 0;   // sic: "Minmum", con la errata del catálogo
        public double Station => 0;
    }
    public class SectionPoint { public Point3d Location => new Point3d(0, 0, 0); public int SegmentTo => 0; }
    public class SectionPointCollection { public int Count => 0; public SectionPoint this[int i] => new SectionPoint(); }
    public class Graph : Entity { public Point3d Location { get; set; } }
    public class SectionView : Graph
    {
        public static ObjectId Create(string name, ObjectId sampleLineId, Point3d location) => ObjectId.Null;
        public ObjectId SampleLineId => ObjectId.Null;
        public double OffsetLeft { get; set; }
        public double OffsetRight { get; set; }
        // SectionView declara su propio StyleId solo de escritura; StyleId/StyleName de lectura se heredan de Entity (consulta del catálogo, 13/11/2026)
        public new ObjectId StyleId { set { } }
    }
    public class SectionViewGroup { public string Name { get; set; } public ObjectId SampleLineGroupId => ObjectId.Null; public ObjectIdCollection GetSectionViewIds() => new ObjectIdCollection(); public void UpdateLayout() { } }
    public class SectionViewGroupCollection : IEnumerable<SectionViewGroup>
    {
        public int Count => 0;
        public SectionViewGroup this[int i] => new SectionViewGroup();
        public IEnumerator<SectionViewGroup> GetEnumerator() => new List<SectionViewGroup>().GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
    public class SampleLineGroup : Entity
    {
        public static ObjectId Create(string groupName, ObjectId alignmentId) => ObjectId.Null;
        public ObjectId ParentAlignmentId => ObjectId.Null;
        public ObjectIdCollection GetSampleLineIds() => new ObjectIdCollection();
        public SectionSourceCollection GetSectionSources() => new SectionSourceCollection();
        public SectionViewGroupCollection SectionViewGroups => new SectionViewGroupCollection();
        public SectionViewGroup IndividualSectionViewGroup => new SectionViewGroup();
    }
    public class FeatureLine : Entity { public Point3dCollection GetPoints(object tipo) => new Point3dCollection(); }
}

namespace Autodesk.Civil.DatabaseServices.Styles
{
    // ---- 1.7.0 (crear_superficie_tin): estilos de superficie y sus intervalos de curvas
    // StyleBase hereda Name (lectura/escritura) de Autodesk.Civil.DatabaseServices.DBObject y la oculta con una propiedad solo de escritura (así está en la DLL; 1.10.0)
    public class StyleBase : DBObject { public new string Name { set { } } public ObjectId CopyAsSibling(string styleName) => ObjectId.Null; }
    // 1.24.0 (crear_estilo_codigos): estilos de códigos, de forma y de enlace
    public enum SubassemblySubentityStyleType { PointType, LinkType, ShapeType }
    public enum ShapeDisplayStyleType { Border, AreaFill }
    public class DisplayStyle { public Autodesk.AutoCAD.Colors.Color Color { get; set; } public bool Visible { get; set; } }
    public class CodeSetStyleItem { public string Code { get; set; } public ObjectId CodeStyleId { get; set; } }
    public class CodeSetStyle : StyleBase, System.Collections.IEnumerable
    {
        public SubassemblySubentityStyleType SubentityStyleType { get; set; }
        public CodeSetStyleItem Add(string code, ObjectId styleId) => null;
        public System.Collections.IEnumerator GetEnumerator() => new System.Collections.Generic.List<CodeSetStyleItem>().GetEnumerator();
    }
    public class ShapeStyle : StyleBase
    {
        public DisplayStyle GetDisplayStylePlan(ShapeDisplayStyleType t) => null; public DisplayStyle GetDisplayStyleModel(ShapeDisplayStyleType t) => null;
        public DisplayStyle GetDisplayStyleSection(ShapeDisplayStyleType t) => null;
    }
    public class LinkStyle : StyleBase { public DisplayStyle GetDisplayStylePlan() => null; public DisplayStyle GetDisplayStyleModel() => null; public DisplayStyle GetDisplayStyleSection() => null; }
    public class SurfaceContourStyle { public double MinorContourInterval { get; set; } public double MajorContourInterval { get; set; } }
    // ---- 1.17.2 (crear_superficie_tin): si el estilo dibuja las curvas en planta. El plugin llama a GetDisplayStylePlan por
    // reflexión (Api.IntentarInvocar) con el valor por nombre; el catálogo no da los valores del enumerado (aquí, los dos usados)
    public enum SurfaceDisplayStyleType { MajorContour, MinorContour }
    public class SurfaceStyle : StyleBase
    {
        public SurfaceContourStyle ContourStyle => new SurfaceContourStyle();
        public DisplayStyle GetDisplayStylePlan(SurfaceDisplayStyleType tipo) => new DisplayStyle();
    }
    public class SurfaceStyleCollection : IEnumerable<ObjectId>
    {
        public int Count => 0;
        public ObjectId this[int i] => ObjectId.Null;
        public ObjectId this[string nombre] => ObjectId.Null;
        public bool Contains(string nombre) => false;
        public bool Contains(ObjectId id) => false;
        public IEnumerator<ObjectId> GetEnumerator() => new List<ObjectId>().GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
    // ---- 1.8.0 (crear_alineamiento_desde_polilinea): estilos y conjuntos de etiquetas de alineamiento
    public class AlignmentStyleCollection : SurfaceStyleCollection { }
    public class AlignmentLabelSetStyleCollection : SurfaceStyleCollection { }
    // ---- 1.9.0 (crear_perfil_terreno_y_vista): estilos de perfil, de vista de perfil, conjuntos de bandas y de etiquetas de perfil
    public class ProfileStyleCollection : SurfaceStyleCollection { }
    public class ProfileViewStyleCollection : SurfaceStyleCollection { }
    public class ProfileViewBandSetStyleCollection : SurfaceStyleCollection { }
    public class ProfileLabelSetStyleCollection : SurfaceStyleCollection { }
    public class ProfileViewBandSetStyle : StyleBase { }
    // ---- 1.13.0 (crear_secciones): estilos de vista de sección
    public class SectionViewStyleCollection : SurfaceStyleCollection { }
    public class LabelSetStylesRoot
    {
        public AlignmentLabelSetStyleCollection AlignmentLabelSetStyles => new AlignmentLabelSetStyleCollection();
        public ProfileLabelSetStyleCollection ProfileLabelSetStyles => new ProfileLabelSetStyleCollection();
    }
    public class StylesRoot
    {
        public SurfaceStyleCollection SurfaceStyles => new SurfaceStyleCollection();
        public AlignmentStyleCollection AlignmentStyles => new AlignmentStyleCollection();
        public LabelSetStylesRoot LabelSetStyles => new LabelSetStylesRoot();
        public ProfileStyleCollection ProfileStyles => new ProfileStyleCollection();
        public ProfileViewStyleCollection ProfileViewStyles => new ProfileViewStyleCollection();
        public ProfileViewBandSetStyleCollection ProfileViewBandSetStyles => new ProfileViewBandSetStyleCollection();
        public SectionViewStyleCollection SectionViewStyles => new SectionViewStyleCollection();   // 1.13.0
        public SurfaceStyleCollection ShapeStyles => new SurfaceStyleCollection();   // 1.24.0
        public SurfaceStyleCollection LinkStyles => new SurfaceStyleCollection();    // 1.24.0
        public PartsListCollection PartsListSet => new PartsListCollection();       // 1.27.0
    }
    // ---- 1.27.0 (red_tuberias): listas de piezas de redes de tuberías. PartsList y PartFamily NO son enumerables en la DLL
    // (Count y el indexador): aquí tampoco, para que un foreach no compile (L-029)
    public class PartsListCollection : SurfaceStyleCollection { }
    public class PartsList : StyleBase
    {
        public int PartFamilyCount => 0;
        public ObjectId this[int i] => ObjectId.Null;
        public ObjectId this[string nombre] => ObjectId.Null;
    }
    public class PartFamily : DBObject
    {
        public new string Description => "";
        public Autodesk.Civil.DatabaseServices.DomainType Domain => Autodesk.Civil.DatabaseServices.DomainType.Pipe;
        public Autodesk.Civil.DatabaseServices.PartType PartType => Autodesk.Civil.DatabaseServices.PartType.Pipe;
        public Autodesk.Civil.DatabaseServices.SweptShapeType SweptShape => Autodesk.Civil.DatabaseServices.SweptShapeType.Circular;
        public int PartSizeCount => 0;
        public ObjectId this[int i] => ObjectId.Null;
        public ObjectId this[string nombre] => ObjectId.Null;
    }
    public class PartSize : DBObject { public Autodesk.Civil.DatabaseServices.PartDataRecord SizeDataRecord { get; set; } }
}

namespace Autodesk.Civil.Runtime
{
    // ronda E (tarea 7.3, listar_ensamblajes → parametros_detalle): parámetro de lista de un subensamblaje. En la DLL
    // deriva de ParamBase<2,long,long,...>, que declara Key y DisplayName; el plugin lee Key por reflexión
    public class ParamLong
    {
        public string Key => ""; public string DisplayName { get; set; } public int Value { get; set; }
        public uint EnumCount() => 0;
        public void GetEnumData(uint index, ref string name, ref string displayName, ref int value) { }
    }
    // 1.23.0 (crear_ensamblaje y cambiar_parametros_subensamblaje): Value de lectura/escritura, confirmado en el catálogo
    public class ParamDouble { public string Key => ""; public string DisplayName { get; set; } public double Value { get; set; } }
    public class ParamString { public string Key => ""; public string DisplayName { get; set; } public string Value { get; set; } }
    public class ParamBool { public string Key => ""; public string DisplayName { get; set; } public bool Value { get; set; } }
}

namespace Autodesk.Civil.DatabaseServices
{
    // ---- 1.27.0 (red_tuberias): redes de tuberías por gravedad
    public enum DomainType { Pipe = 1, Structure = 2 }
    public enum PartType { UndefinedPartType = 0, Pipe = 10, StructNull = 101, StructJunction = 102, StructInletOutlet = 103, StructGeneral = 104 }
    public enum SweptShapeType { Undefined = 0, CustomShape = 1, Circular = 2, Rectangular = 3, Elliptical = 4, EggShaped = 5 }
    public enum ConnectorPositionType { Start = 1, End = 2 }
    public enum PartContextType { PipeInnerDiameter = 401, PipeInnerHeight = 402, PipeInnerWidth = 403 }
    public class PartDataField { public object Value { get; set; } public string Units => ""; }
    public class PartDataRecord { public PartDataField GetDataFieldBy(PartContextType contexto) => null; public void Dispose() { } }
    public class GeoEntity : Entity { }
    public class Network : GeoEntity
    {
        public static ObjectId Create(Autodesk.Civil.ApplicationServices.CivilDocument doc, ref string nombre) => ObjectId.Null;
        public ObjectId PartsListId { get; set; }
        public ObjectId PipePlanLayerId { get; set; }
        public ObjectId StructurePlanLayerId { get; set; }
        public ObjectId ReferenceSurfaceId { get; set; }
        public ObjectId ReferenceAlignmentId { get; set; }
        public ObjectIdCollection GetPipeIds() => new ObjectIdCollection();
        public ObjectIdCollection GetStructureIds() => new ObjectIdCollection();
        public void AddLinePipe(ObjectId familia, ObjectId tamano, LineSegment3d linea, ref ObjectId nuevo, bool aplicarReglas) { }
        public void AddStructure(ObjectId familia, ObjectId tamano, Point3d ubicacion, double giro, ref ObjectId nuevo, bool aplicarReglas) { }
    }
    // Part vuelve a declarar Name solo de lectura (así está en la DLL): el nombre se escribe por Civil.Entity.Name
    public class Part : GeoEntity
    {
        public new string Name => "";
        public string PartFamilyName => "";
        public string PartSizeName => "";
        public PartType PartType => PartType.Pipe;
        public double WallThickness => 0;
        public Autodesk.AutoCAD.DatabaseServices.Solid3d Solid3dBody => new Autodesk.AutoCAD.DatabaseServices.Solid3d();
    }
    public class Pipe : Part
    {
        public SweptShapeType CrossSectionalShape => SweptShapeType.Circular;
        public double InnerDiameterOrWidth => 0;
        public double InnerHeight => 0;
        public Point3d StartPoint { get; set; }
        public Point3d EndPoint { get; set; }
        public double Length2D => 0;
        public double Length3D => 0;
        public double Length2DCenterToCenter => 0;
        public double Slope => 0;
        public ObjectId StartStructureId => ObjectId.Null;
        public ObjectId EndStructureId => ObjectId.Null;
        public void ConnectToStructure(ConnectorPositionType posicion, ObjectId estructura, bool forzar) { }
    }
    public class Structure : Part
    {
        public Point3d Location { get; set; }
        public double Rotation { get; set; }
        public double RimElevation { get; set; }
        public double SumpElevation { get; set; }
        public string[] GetConnectedPipeNames() => new string[0];
    }
}
