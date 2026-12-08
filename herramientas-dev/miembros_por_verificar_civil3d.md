# Miembros de la API de Civil 3D por verificar

Registro de los miembros de la API de AutoCAD y Civil 3D 2027 (.NET 10) que usa el plugin `ArbaMcp` y de en qué
grado se han comprobado. Se actualiza en cada entrega: todo miembro nuevo entra como `por verificar` y cambia de
estado con la validación en un Civil 3D real (`ArbaMcp/pruebas/probar_servidor.py` o un paso manual anotado en el
informe de `VALIDACION_*.md`). Un miembro `no existe` se retira del código o se deja detrás de `Api.Invocar` con una
ruta alternativa.

Estados:

- `existe en la DLL`: comprobado **solo por metadatos** (`herramientas-dev/InspectC3D` sobre `AeccDbMgd.dll` y
  `acdbmgd.dll` con `MetadataLoadContext`). Dice que el nombre y la firma existen; no dice que funcione.
- `ejecutado en Civil 3D 2027`: una herramienta lo ejecutó en Civil 3D y devolvió lo esperado (se anota versión del
  plugin, fecha y prueba). Vacío hasta la primera validación completa.
- `por verificar`: se usa en el código y nadie lo ha ejecutado aún (ni siquiera comprobado en metadatos).
- `no existe`: no está en la DLL de 2027; se anota la alternativa usada.

Referencia de proceso: `revit-mcp/herramientas-dev/miembros_por_verificar_revit.md`.

Validación de la 1.2.2 (28/09/2026, Civil 3D 2027 en español, `herramientas-dev/informes/informe_validacion_122_20260928.md`):
`probar_servidor.py` 13/13 (segunda ejecución; la primera corrió con el cuadro de diálogo de `ARBAMCP` abierto y el
plugin esperó y descartó como debía) y `--dwg` 31/31 sobre `PRUEBA_AISLAMIENTO_validacion122.dwg` (corredor
`Interseccion 3`, 68 alineamientos). Hallazgo: cada herramienta en contexto de comando deja una entrada
`Executefunction` en el menú Deshacer, también las lecturas; una escritura es una sola entrada. Por eso en 1.3.0 las
lecturas pasan a contexto de aplicación y se retiran las marcas de deshacer. La escritura real tardó 4252 ms (el
`SaveAs` de la copia de 70 MB) frente a 6 ms la siguiente.

## Estado de partida (1.2.1): comprobados por metadatos con InspectC3D

Copiado de `miembros_verificados_2027.md`. Lo que el paso 8 de la validación de la 1.2.2 ejecutó pasa a
`ejecutado en Civil 3D 2027`; el resto sigue comprobado solo por metadatos.

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| propiedad | `SubassemblyTargetInfo.SubassemblyId` | — | `asignar_objetivo` (identificación) | no existe (se identifica por `AssemblyGroupName` + `SubassemblyName` + `LogicalName` recorriendo `Assembly.Groups → GetSubassemblyIds()`) |
| propiedad | `SubassemblyTargetInfo.AssemblyGroupName`, `.SubassemblyName`, `.LogicalName` | 2027 | `listar_objetivos`, `asignar_objetivo`, `asignar_objetivos_superficie` | ejecutado en Civil 3D 2027 (1.2.2, 28/09/2026, `listar_objetivos` y `asignar_objetivo` con grupo `Derecha` y parametro `TargetDTM`) |
| propiedad | `SubassemblyTargetInfo.TargetIds` (get/set), `.UseSameSideTarget`, `.TargetToOption`, `.TargetType` | 2027 | `asignar_objetivo`, `asignar_objetivos_superficie`, `dividir_region` | ejecutado en Civil 3D 2027 (1.2.2, 28/09/2026, `TargetIds` y `TargetType`: `asignar_objetivo` Topografia → Interseccion 3 → Topografia, verificado con `listar_objetivos`; los setters de `UseSameSideTarget` y `TargetToOption` no se pasaron: existe en la DLL). **`TargetToOption` con un solo objetivo**: escribir `Nearest` con un `TargetIds` de 1 objetivo de desplazamiento (un borde de calzada) falló al escribir con `InvalidOperationException: The count of TargetIds should be greater or equal to 2.`; sin opción, la misma asignación funcionó (20/11/2026, `VALIDACION_121`, paso 7d, con la 1.21.4). Desde la 1.21.5 solo se escribe con 2 o más objetivos |
| método | `BaselineRegion.GetTargets()` / `SetTargets(SubassemblyTargetInfoCollection)` | 2027 | `asignar_objetivo`, `asignar_objetivos_superficie`, `listar_objetivos` | ejecutado en Civil 3D 2027 (1.2.2, 28/09/2026, dos escrituras reales de `asignar_objetivo`; 1.3.1: el cambio se aplica y se lee, **pero `_.UNDO 1` no lo revierte** aunque retire la entrada `Executefunction`, pasos 9, 14, 17 y 18; ver `RegistrarDeshacer` en la sección 1.3.x) |
| método | `CorridorSurface.AddPointCode` | — | `agregar_codigo_superficie_corredor` | no existe (se usa `AddFeatureLineCode`; `tipo=punto` se acepta como alias con aviso) |
| método | `CorridorSurface.AddLinkCode(string, bool)`, `AddFeatureLineCode(string)` | 2027 | `agregar_superficie_corredor`, `agregar_codigo_superficie_corredor` | existe en la DLL |
| método | `CorridorSurface.LinkCodes()`, `PointCodes()`, `FeatureLineCodes()` | 2027 | `estado_corredor`, `agregar_linea_rotura_superficie` | existe en la DLL (`estado_corredor` OK en 0,07 s; el informe no dice si el corredor tenía superficies) |
| propiedad | `CorridorSurface.Boundaries`, `CorridorSurface.SurfaceId` | 2027 | `estado_corredor`, `listar_superficies`, `agregar_contorno_superficie_corredor` | ejecutado en Civil 3D 2027 (1.2.2, 28/09/2026, `listar_superficies` y `estado_corredor` OK; misma reserva sobre las superficies de corredor) |
| método | `CorridorSurfaceBoundaryCollection.AddCorridorExtentsBoundary(string)`, `Add(string, ObjectId)` | 2027 | `agregar_contorno_superficie_corredor` | existe en la DLL |
| método | `CorridorSurfaceCollection.Add(string)` | 2027 | `agregar_superficie_corredor` | existe en la DLL |
| propiedad | `BaselineRegion.AppliedAssemblySetting.FrequencyAlongTangents`, `.FrequencyAlongCurves`, `.FrequencyAlongSpirals`, `.FrequencyAlongProfileCurves` | 2027 | `listar_regiones`, `establecer_frecuencia`, `establecer_frecuencias` | ejecutado en Civil 3D 2027 (1.2.2, 28/09/2026, lectura en `listar_regiones` OK; 1.3.1: asignación individual y en lote aplicada y `_.UNDO 1` la revierte, pasos 10 y 11 y fase 13) |
| método | `BaselineRegion.AdditionalStations()`, `AddStation(double, string)` | 2027 | `listar_regiones`, `agregar_estacion_region` | ejecutado en Civil 3D 2027 (1.2.2, 28/09/2026, `AdditionalStations()` en `listar_regiones` OK; `AddStation`, existe en la DLL) |
| método | `BaselineRegion.Split(double)` | 2027 | `dividir_region` | existe en la DLL (con reserva: recorte + `BaselineRegions.Add`) |
| método | `BaselineRegionCollection.Add(string, ObjectId, double, double)` | 2027 | `dividir_region` (reserva) | existe en la DLL |
| propiedad | `BaselineRegion.StartStation`, `.EndStation`, `.AssemblyId`, `.Name` | 2027 | `listar_regiones`, `establecer_rango_region`, `asignar_ensamblaje_region` | ejecutado en Civil 3D 2027 (1.2.2, 28/09/2026, lectura en `listar_regiones` OK; la asignación de rango y de ensamblaje, existe en la DLL) |
| propiedad | `ProfilePVI.Station` | — | `listar_pvis` | obsoleto (CS0618); se usa `RawStation` |
| propiedad | `ProfilePVI.RawStation`, `.Elevation`; `Profile.PVIs`, `.Entities`, `.ProfileType`; `ProfileEntity.EntityType`, `.StartStation`, `.EndStation` | 2027 | `listar_pvis`, `listar_perfiles` | ejecutado en Civil 3D 2027 (1.2.2, 28/09/2026, `listar_perfiles` y `listar_pvis` OK) |
| propiedad/método | `Surface.IsOutOfDate`, `Surface.Rebuild()`, `Surface.FindElevationAtXY` | 2027 | `listar_superficies`, `reconstruir_superficie`, `cota_superficie` | ejecutado en Civil 3D 2027 (1.2.2, 28/09/2026, `IsOutOfDate` en `listar_superficies` y `FindElevationAtXY` en `cota_superficie` OK; `Rebuild()`, existe en la DLL) |
| método | `TinSurface.PasteSurface(ObjectId)` | 2027 | `pegar_superficie` | existe en la DLL |
| método | `TinSurface.BreaklinesDefinition.AddStandardBreaklines(ObjectIdCollection, double, double, double, double)` | 2027 | `agregar_linea_rotura_superficie` | existe en la DLL |
| método | `SampleLineGroup.GetSectionSources()` (exige el grupo abierto para escritura) | 2027 | `listar_lineas_muestreo` (`fuentes=true`) | existe en la DLL |
| propiedad | `Assembly.Type`, `Assembly.Groups`, `AssemblyGroup.GetSubassemblyIds()`, `Subassembly.Side`, `Subassembly.ParamsString/Double/Long/Bool` | 2027 | `listar_ensamblajes`, `listar_objetivos` | ejecutado en Civil 3D 2027 (1.2.2, 28/09/2026, `listar_ensamblajes` OK en 0,15 s) |
| propiedad | `Intersection.Location`, `.CorridorId`, `.IntersectionRoads[i].CenterlineAlignmentId`, `.GradeRuleType` | 2027 | `listar_intersecciones` | ejecutado en Civil 3D 2027 (1.2.2, 28/09/2026, `listar_intersecciones` OK; el dibujo tiene el corredor `Interseccion 3`) |
| propiedad | `Baseline.MainBaselineFeatureLines.FeatureLineCollectionMap` → `CorridorFeatureLine.CodeName`, `.FeatureLinePoints` | 2027 | `agregar_linea_rotura_superficie` | existe en la DLL |
| método | `Alignment.StationOffset`, `Alignment.PointLocation`, `Profile.ElevationAt`, `Entity.IntersectWith` | 2027 | `punto_a_pk`, `pk_a_punto`, `interseccion_ejes` | ejecutado en Civil 3D 2027 (1.2.2, 28/09/2026, `punto_a_pk`, `pk_a_punto`, `cota_superficie` e `interseccion_ejes` OK) |
| método | `Corridor.Rebuild()`, `Corridor.IsOutOfDate`, `Corridor.RebuildAutomatic`, `Corridor.Baselines`, `Corridor.CorridorSurfaces` | 2027 | `reconstruir_corredor`, `estado_corredor`, `listar_corredores` | ejecutado en Civil 3D 2027 (1.2.2, 28/09/2026, `listar_corredores` y `estado_corredor` OK; `Rebuild()`, existe en la DLL) |
| método | `Database.SaveAs(string, bool, DwgVersion, SecurityParameters)` | 2027 | `guardar_dibujo`, `guardar_copia`, copia de un dibujo sin guardar | ejecutado en Civil 3D 2027 (1.2.2, 28/09/2026, copia de seguridad de 70 972 777 bytes con `bBakAndRename=false`, unos 4,2 s en el hilo principal) |
| método | `DocumentCollection.Open(string, bool)`, `Document.LockDocument()`, `TransactionManager.StartTransaction()` | 2027 | `abrir_dibujo`, todas las de lectura y escritura | ejecutado en Civil 3D 2027 (1.2.2, 28/09/2026, `abrir_dibujo` y las 21 lecturas del paso 8) |

## 1.2.2 (contextos de ejecución y Dispatcher): escrita sin compilar

Validadas el 28/09/2026 con `herramientas-dev/VALIDACION_122.md` (pasos 5, 7 y 8; informe en `informes/`).

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| método | `DocumentCollection.ExecuteInCommandContextAsync(Func<object, Task>, object)` (en 2027 devuelve `ExecutionResult`, no `Task`; el plugin no depende del tipo devuelto) | 2015+ | todas las de contexto `Documento` (`HiloPrincipal.EntregarAlDocumento`) | ejecutado en Civil 3D 2027 (1.2.2, 28/09/2026, paso 8: 21 lecturas y 2 escrituras; cada trabajo deja una entrada `Executefunction` en Deshacer) |
| propiedad | `System.Windows.Threading.Dispatcher.CurrentDispatcher` capturado en el hilo principal de AutoCAD y `BeginInvoke` desde el hilo del servidor | .NET 10 | `HiloPrincipal.Despertar` (historial `HiloPrincipal listo: despachador sí`) | ejecutado en Civil 3D 2027 (1.2.2, 28/09/2026, `HiloPrincipal listo: despachador sí, ventana principal sí`; `ping` en 0,02 s con `_.LINE` activo) |
| propiedad | `Application.MainWindow.Handle` + `user32.IsWindowEnabled` (detección de cuadro de diálogo modal) | 2027 | `HiloPrincipal.CivilLibre` (`ventana principal sí`) | ejecutado en Civil 3D 2027 (1.2.2, 28/09/2026, con el cuadro de `ARBAMCP` abierto el historial anotó `espera: hay un cuadro de diálogo abierto en Civil 3D`) |
| método | `Application.GetSystemVariable("CMDACTIVE")` desde el hilo principal para decidir si Civil 3D está libre | 2027 | `HiloPrincipal.CivilLibre`, `Escritura.Preparar` | ejecutado en Civil 3D 2027 (1.2.2, 28/09/2026, `leer_variable CMDACTIVE` = 1 durante `_.LINE`; `listar_alineamientos` esperó y se descartó) |
| método | `Document.SendStringToExecute` de los ESC y de `_.UNDO _E` por la cola `Inmediato` con un comando esperando entrada | 2027 | `ejecutar_comando` (prueba "Civil 3D ocupado": `_.LINE` termina con `timeout con ESC`) | ejecutado en Civil 3D 2027 (1.2.2, 28/09/2026, `_.LINE` canceló a los 12 s y `listar_alineamientos` respondió 0,07 s después) |
| evento | `Application.Idle` como respaldo del despachador | 2027 | `HiloPrincipal` | existe en la DLL (respaldo; la validación no lo necesitó porque el despachador funcionó) |
| evento | `Document.CommandWillStart/CommandEnded/CommandCancelled/CommandFailed` y `DocumentCollection.DocumentCreated/DocumentToBeDestroyed` | 2027 | `Historial`, `ejecutar_comando` | ejecutado en Civil 3D 2027 (1.2.2, 28/09/2026, `REGEN terminado`, `comando inexistente: no se inició`, líneas `Comando inicia/termina` en el historial) |

## 1.3.x (proceso: copia de disco, deshacer, lotes): escrita sin compilar el plugin

Se validan con `herramientas-dev/VALIDACION_13.md` (el informe dice qué pasa a `ejecutado en Civil 3D 2027`). El
código propio compila contra los sustitutos de `herramientas-dev/CompilarSinCivil`, que no demuestran nada sobre la API.
La 1.3.1 se validó el 28/09/2026 (`herramientas-dev/informes/informe_validacion_131_20260928.md`): todo lo de abajo
pasó a `ejecutado` salvo el deshacer de los objetivos, que motivó la 1.3.2. La 1.3.2 demostró (9b) que Civil 3D no deshace
los objetivos ni desde su propia interfaz, y que `SetTargets` acepta la superficie del propio corredor: de ahí el deshacer
propio y el rechazo de la 1.3.3, validados el 28/09/2026 (`informe_validacion_133_20260928.md`: todos los pasos OK y las dos
suites de `probar_servidor.py` en `TODO OK`).

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| hallazgo | Menú Deshacer: cada trabajo de contexto `Documento` es una entrada `Executefunction` (el pseudocomando de `ExecuteInCommandContextAsync`), con todas sus transacciones; una escritura = una entrada. No hacen falta `StartUndoMark`/`EndUndoMark` (retirados de la 1.3.0) | 2027 | todas las de escritura | ejecutado en Civil 3D 2027 (1.2.2, 28/09/2026, paso 9: dos `asignar_objetivo` = dos `Executefunction`) |
| contexto | Lecturas (`listar_*`, `estado_corredor`, `punto_a_pk`, `pk_a_punto`, `cota_superficie`, `interseccion_ejes`) en contexto `Aplicacion` con `Document.LockDocument()` (bloqueo de escritura) y transacción | 2027 | todas las de lectura salvo `listar_lineas_muestreo` | ejecutado en Civil 3D 2027 (1.3.0, 28/09/2026: las lecturas responden, pero **cada una deja una entrada `Grupo de comandos` en Deshacer**: el bloqueo de escritura fuera de un comando abre un grupo de deshacer aunque no se cambie nada) |
| método | `Document.LockDocument(DocumentLockMode.Read, null, null, false)` para las lecturas y las simulaciones en contexto `Aplicacion`, con `StartTransaction` y `GetObject(ForRead)` bajo ese bloqueo | 2027 | las 14 lecturas, y las simulaciones de todas las escrituras (1.3.1); pasos 8 y 21 de `VALIDACION_13.md` | ejecutado en Civil 3D 2027 (1.3.1, 28/09/2026: las 14 lecturas y las simulaciones responden bajo el bloqueo de lectura y no dejan entrada en Deshacer; `VALIDACION_13` pasos 6, 8 y 21 sin `Grupo de comandos`) |
| contexto | Simulaciones (`simular=true`) de las herramientas de escritura en contexto `Aplicacion` (`Servidor.Ejecutar` cambia el contexto) con bloqueo de lectura | 2027 | todas las de escritura con `simular=true`; paso 6 de `VALIDACION_13.md` | ejecutado en Civil 3D 2027 (1.3.1, 28/09/2026, paso 6: la simulación no añadió ninguna entrada al menú Deshacer) |
| método | `System.IO.File.Copy` del `.dwg` abierto en Civil 3D desde un hilo aparte (`Task.Run`) mientras el dibujo sigue abierto (AutoCAD abre el archivo con compartición de lectura) | .NET 10 | copia de seguridad de todas las escrituras (`ArbaMcp.Nucleo.CopiaSeguridad`); pasos 7 y 10 | ejecutado en Civil 3D 2027 (1.3.1, 28/09/2026, paso 7: copia de 70,9 MB en 33 ms con el dibujo abierto, `estado: terminada`, `espera_ms: 0`) |
| propiedad | `FileInfo.LastWriteTimeUtc` y `FileInfo.Length` del `.dwg` abierto para decidir si la copia se reutiliza | .NET 10 | `CopiaSeguridad.Planificar` (`copia.reutilizada`, `copia.refleja_guardado_de`); paso 10 | ejecutado en Civil 3D 2027 (1.3.1, 28/09/2026, pasos 10 y 14 y fase 13: `reutilizada: true`, `ms: 0`, `espera_ms: 0`, `refleja_guardado_de` con la fecha del último guardado) |
| propiedad | `Database.Filename` como ruta del `.dwg` guardado (null o sin ruta en un dibujo nuevo → `SaveAs` en `%LOCALAPPDATA%`) | 2027 | `Escritura.RutaDibujo`; paso 16 | existe en la DLL (ya lo usaba 1.2.x); la rama SaveAs de un dibujo sin guardar con corredor no se cubre en la validación |
| método | `BaselineRegion.GetTargets()` / `SetTargets()` repetidos en la misma transacción (varias asignaciones sobre la misma región) | 2027 | `asignar_objetivos`; pasos 6 a 9 | ejecutado en Civil 3D 2027 (1.3.1, 28/09/2026, paso 7 y fase 13: el lote se aplica, `listar_objetivos` lo refleja y queda como una sola entrada `Executefunction`). **Pero `_.UNDO 1` no lo revierte**: la entrada desaparece y los objetivos siguen en el valor nuevo (pasos 9, 14, 17 y 18; un `reconstruir_corredor` posterior tampoco cambió el valor leído). Ver la fila de `RegistrarDeshacer` (1.3.2) |
| propiedad | `AppliedAssemblySetting.FrequencyAlong*` asignadas a varias regiones en la misma transacción | 2027 | `establecer_frecuencias`; pasos 10 y 11 | ejecutado en Civil 3D 2027 (1.3.1, 28/09/2026, pasos 10 y 11 y fase 13: las dos regiones cambian y `_.UNDO 1` las devuelve al valor anterior) |
| comando | `_.UNDO 1` enviado por `ejecutar_comando` tras una escritura (revierte la herramienta entera) | 2027 | `probar_servidor.py --dwg` prueba 6 y `--fase 13`; pasos 9, 11 y 14 | ejecutado en Civil 3D 2027 (1.3.1 y 1.3.2, 28/09/2026): revierte `establecer_frecuencias` (paso 11, fase 13) pero **no** los objetivos (pasos 9 y 14, prueba 6 de `--dwg`, fase 13), y tampoco los cambiados desde la interfaz (9b). Desde 1.3.3 los objetivos se deshacen con `deshacer_objetivos` |
| método | `Autodesk.Civil.DatabaseServices.Entity.Description` escrita y restaurada en el corredor abierto ForWrite, antes de `cambiar` (`Herramientas.RegistrarDeshacer`, llamado por `CambiarCorredor` y `LoteCorredor`), para que AutoCAD grabe el estado del corredor en la pila de deshacer | 2027 | todas las escrituras de corredor (1.3.2); `VALIDACION_13` pasos 9 y 14 | ejecutado en Civil 3D 2027 (1.3.2, 28/09/2026, paso 9: **sin efecto**, `_.UNDO 1` retiró la entrada y los objetivos siguieron en el valor nuevo). Retirado en 1.3.3 |
| hallazgo | Deshacer de objetivos cambiados desde la interfaz de Civil 3D (Propiedades de corredor → Parámetros → Asignación de objetivos) frente a `_.UNDO 1` enviado por `ejecutar_comando` | 2027 | diagnóstico 9b de `VALIDACION_13` (solo si el paso 9 falla) | ejecutado en Civil 3D 2027 (1.3.2, 28/09/2026, 9b: un cambio hecho desde Propiedades de corredor (Topografia → Subrasante, superficie válida) no volvió ni con `_.UNDO 1` ni con varios Ctrl+Z, aunque la entrada `Editcorridorproperties` sí se retira del menú). **Civil 3D no deshace los objetivos**: de ahí el deshacer propio de la 1.3.3 |
| hallazgo | `BaselineRegion.SetTargets` acepta como objetivo la superficie generada por el propio corredor (Civil 3D no la ofrece en Propiedades de corredor: sería circular) | 2027 | validación de la 1.3.2 (paso 9b: `OTRA` era 'Interseccion 3', la superficie del corredor 'Interseccion 3') | ejecutado en Civil 3D 2027 (1.3.2, 28/09/2026): la asignación se aplicó sin error; desde 1.3.3 `ComprobarNoSuperficieDelCorredor` la rechaza |
| método | `Corridor.CorridorSurfaces` → `CorridorSurface.SurfaceId` / `Name` comparados con el objetivo para rechazar la superficie del propio corredor (`ComprobarNoSuperficieDelCorredor`) | 2027 | `asignar_objetivo`, `asignar_objetivos` (elemento a `fallidos`), `asignar_objetivos_superficie`; `VALIDACION_13` paso 9b y fase 13 | ejecutado en Civil 3D 2027 (1.3.3, 28/09/2026, paso 9b: 'Interseccion 3' rechazada con `simular` y sin él, sin tocar el dibujo; en el lote va a `fallidos`; fase 13 OK) |
| método | Pila `Restauraciones` en memoria (handles de los `TargetIds` anteriores, `TargetToOption`, `UseSameSideTarget`) y `deshacer_objetivos`: `Database.TryGetObjectId(Handle)` para volver a los objetos anteriores y `SetTargets` con ellos, comprobando antes que los handles actuales son los que dejó la escritura | 2027 | `deshacer_objetivos` (1.3.3); `VALIDACION_13` pasos 9 y 14, prueba 6 de `--dwg` y fase 13 | ejecutado en Civil 3D 2027 (1.3.3, 28/09/2026, `VALIDACION_13` pasos 9 y 14, prueba 6 de `--dwg` y fase 13 `TODO OK`): devuelve el lote y la escritura individual, detecta el cambio posterior (`fallidos` con "ya no está como lo dejó la escritura"), deshace por `id`, y la entrada consumida desaparece de `pendientes` |
| propiedad | `Pendiente.MsEspera` / `MsEjecucion` medidos alrededor de `ExecuteInCommandContextAsync` (`ms_espera`, `ms_ejecucion` del envoltorio) | — | todas; paso 2 | ejecutado en Civil 3D 2027 (1.3.1, 28/09/2026: `ms_espera` y `ms_ejecucion` enteros y coherentes en todas las respuestas, por ejemplo 16 y 7 ms en `asignar_objetivo`; con Civil 3D ocupado la llamada se descarta antes de responder, así que la espera larga no se midió) |

## 1.4.0 (`extension_superficie`, superficies a Revit): escrita sin compilar

Herramienta de lectura `extension_superficie` (`Herramientas.Superficies.cs`, contexto `Aplicacion`, bloqueo de lectura)
para georreferenciar un modelo de Revit antes de vincular el DWG por coordenadas compartidas (flujo en
`PuenteMcp/INSTRUCCIONES_AGENTE.md`, sección 7; herramientas `get_project_coordinates`, `set_project_coordinates` y
`link_file` con `placement` en el MCP de Revit, rama `feature/coordenadas-compartidas`). Escrita el 12/10/2026 sin
Civil 3D: el código compila contra los sustitutos de `CompilarSinCivil`, los miembros nuevos entran como `por verificar`
y se validan con `herramientas-dev/VALIDACION_14.md`. Validada el 12/10/2026 (`informes/informe_validacion_14_20261012.md`): pasos 0 a 7 y 9 en OK, paso 8 omitido; el vínculo por coordenadas compartidas en Revit quedó a 1,3 km del origen interno sin aviso y la cota cruzada coincidió (263,80 m en ambos).

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| método | `Surface.GetGeneralProperties()` → `GeneralSurfaceProperties` | 2027 | `extension_superficie` | ejecutado en Civil 3D 2027 (1.4.0, 12/10/2026, `VALIDACION_14` paso 2 sobre `260716VC_SUP_HARTRE`, 23 355 puntos, 46 ms; informe `informes/informe_validacion_14_20261012.md`) |
| propiedad | `GeneralSurfaceProperties.MinimumCoordinateX`, `.MaximumCoordinateX`, `.MinimumCoordinateY`, `.MaximumCoordinateY`, `.MinimumElevation`, `.MaximumElevation`, `.NumberOfPoints` (uint; se lee con `Convert.ToInt64`) | 2027 | `extension_superficie` | ejecutado en Civil 3D 2027 (1.4.0, 12/10/2026, paso 2: mínimos, máximos y número de puntos iguales a Propiedades de superficie → Estadísticas) |
| propiedad | `CivilDocument.Settings.DrawingSettings.UnitZoneSettings` (`Autodesk.Civil.Settings.SettingsUnitZone`): `.CoordinateSystemCode` (string; vacío sin sistema asignado), `.DrawingUnits` (`Autodesk.Civil.DrawingUnitType`, `Meters`/`Feet`) | 2027 | `extension_superficie` (`sistema_coordenadas`; con `Feet` convierte la diagonal a metros para los avisos) | ejecutado en Civil 3D 2027 (1.4.0, 12/10/2026, paso 2: `UTM84-18S` y `Meters`, iguales a Configuración del dibujo → Unidades y zona) |

## 1.6.0 (registro como dataset: `pedido`, `id_log`, `aprobar_resultado`): escrita sin compilar

Escrita el 31/10/2026 sin Civil 3D. **No usa ningún miembro nuevo de la API de AutoCAD ni de Civil 3D**: el punto
común de registro (`Herramientas.EjecutarRegistrando`) y `aprobar_resultado` (`Herramientas.Seguridad.cs`, contexto
`Inmediato`, como `leer_log`) solo usan `DocumentManager.MdiActiveDocument` y `Database.Filename`, ya en la tabla de
partida, y archivos de disco. Lo que sí hay que confirmar en Civil 3D (`herramientas-dev/VALIDACION_16.md`): que
una lectura registrada en contexto `Aplicacion` y una llamada `Inmediato` siguen **sin dejar entrada en Deshacer**
(el registro es solo escritura de archivo), y que `ejecutar_comando` y las exportaciones (asíncronas) dejan su línea
por la cola `Inmediato` al terminar.

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| — | ninguno nuevo | — | `aprobar_resultado`, `Herramientas.EjecutarRegistrando` | sin miembros nuevos; comportamiento (Deshacer, línea de las asíncronas) por verificar en `VALIDACION_16` |

## 1.7.0 (`crear_superficie_tin`: superficie TIN desde grupo de puntos o archivo): escrita sin compilar

Escrita el 31/10/2026 sin Civil 3D. Todos los miembros de esta sección se **confirmaron en el catálogo de la memoria
técnica** (`buscar_api`, catálogo de Civil 3D 2027 extraído por metadatos) antes de usarlos: existen en la DLL con esa
firma, pero nadie los había ejecutado. Decide la validación `herramientas-dev/VALIDACION_17.md`. **Validada el 31/10/2026**
(`informes/informe_validacion_17_20261031.md`): pasos 0 a 11 en OK, los decisivos 2, 3, 4 y 6 incluidos; `Terreno` creada
desde `puntos_prueba.csv` con 8 puntos y 7 triángulos. Dos hallazgos: `_.UNDO 1` **no elimina** la superficie creada (paso 10; **corregido el 17/11/2026**: sin zoom de por medio sí la quita, ver la sección «Ronda C» al final)
y la lista de estilos de los errores sale como "ninguno legible" (paso 8). Hallazgo del catálogo:
los **intervalos de curvas de nivel** no son propiedades de la superficie sino del estilo
(`SurfaceStyle.ContourStyle.MinorContourInterval` / `MajorContourInterval`, lectura/escritura); como el plugin no
modifica ni crea estilos, la herramienta solo los **lee** para el aviso. No está en el catálogo ninguna propiedad de
`TinSurface`/`Surface` con intervalos de curvas, ni `PointFileFormatCollection` con un método `Contains` o indexador
por nombre confirmado (se recorre con `foreach` y se compara `PointFileFormat.Name`).

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| método estático | `TinSurface.Create(Database, string)` y `TinSurface.Create(string, ObjectId styleId)` | 2027 | `crear_superficie_tin` (`Escritura.CrearObjeto`) | `Create(Database, string)` ejecutado en Civil 3D 2027 (1.7.0, 31/10/2026, paso 3: crea `Terreno` con el estilo por defecto `Contours 5m and 25m (Background)`, 8 puntos y 7 triángulos; informe `informes/informe_validacion_17_20261031.md`); `Create(string, ObjectId styleId)` por verificar (paso 8 solo simuló con un estilo elegido, y la simulación no crea) |
| propiedad | `TinSurface.PointFilesDefinition` (`SurfaceDefinitionPointFiles`) y método `AddPointFile(string, PointFileFormat)` | 2027 | `crear_superficie_tin` con `archivo` | ejecutado en Civil 3D 2027 (1.7.0, 31/10/2026, paso 3: `puntos_prueba.csv` con formato `PENZD (comma delimited)`, 8 líneas de puntos y 1 ignorada) |
| método estático | `PointFileFormatCollection.GetPointFileFormats(Database)`; enumeración (`GetEnumerator`), `Count`, `Dispose` | 2027 | `crear_superficie_tin` con `archivo` (elección del formato) | ejecutado en Civil 3D 2027 (1.7.0, 31/10/2026, pasos 2, 3 y 7: el error por formato inexistente listó los 23 formatos del dibujo) |
| propiedad | `PointFileFormat.Name`, `PointFileFormat.Delimiter` | 2027 | `crear_superficie_tin` (elección del formato por nombre y separador) | ejecutado en Civil 3D 2027 (1.7.0, 31/10/2026, pasos 2 y 3: `PENZD (comma delimited)` elegido automáticamente con separador coma; el informe no dice si `Delimiter` se leyó por reflexión o se decidió por el nombre) |
| propiedad | `CivilDocument.PointGroups` (`PointGroupCollection`): enumeración de `ObjectId`, `Contains(string)`, indexador | 2027 | `crear_superficie_tin` con `grupo_puntos` | ejecutado en Civil 3D 2027 (1.7.0, 31/10/2026, paso 9: el error por grupo inexistente listó `_All Points`) |
| propiedad | `PointGroup.Name`, `PointGroup.PointsCount` (UInt32) | 2027 | `crear_superficie_tin` (comprobar que el grupo existe y tiene puntos; `puntos` previsto en `simular`) | ejecutado en Civil 3D 2027 (1.7.0, 31/10/2026, paso 9: `_All Points` con `puntos: 2` en la simulación) |
| propiedad | `TinSurface.PointGroupsDefinition` (`SurfaceDefinitionPointGroups`) y método `AddPointGroup(ObjectId)` | 2027 | `crear_superficie_tin` con `grupo_puntos` | ejecutado en Civil 3D 2027 (1.7.0, 31/10/2026, paso 9: el miembro se ejecutó, pero la creación terminó en el error controlado `InvalidOperationException: The surface has no point or triangle` porque el grupo solo tenía 2 puntos, sin triángulos posibles); la vía completa con un grupo de 3 o más puntos queda **por verificar** |
| método | `TinSurface.GetTinProperties()` → `TinSurfaceProperties.NumberOfTriangles` (Int32) | 2027 | `crear_superficie_tin` (`triangulos`) | ejecutado en Civil 3D 2027 (1.7.0, 31/10/2026, paso 3: `triangulos: 7`) |
| método | `Surface.GetGeneralProperties()` → `NumberOfPoints`, `Minimum/MaximumCoordinateX/Y`, `Minimum/MaximumElevation` | 2027 | `crear_superficie_tin` (`puntos`, `extension`) | ejecutado en Civil 3D 2027 (1.7.0, 31/10/2026, pasos 3 y 4 sobre `Terreno` recién creada: 8 puntos y extensión 1000..1020 / 2000..2020 / 100..102, igual que `extension_superficie`) |
| método | `Surface.Rebuild()` | 2027 | `crear_superficie_tin` (tras añadir el origen) | ejecutado en Civil 3D 2027 (1.7.0, 31/10/2026, paso 3 sobre la superficie nueva: `esta_desactualizada: false`; ya lo ejecutaba `reconstruir_superficie`) |
| propiedad | `CivilDocument.Styles.SurfaceStyles` (`SurfaceStyleCollection`): `Contains(string)`, indexador por nombre, enumeración de `ObjectId` | 2027 | `crear_superficie_tin` con `estilo` | ejecutado en Civil 3D 2027 (1.7.0, 31/10/2026, paso 8: `Contains` rechazó `NoExiste` y resolvió `Contours 5m and 25m (Background)` por nombre en la simulación) |
| propiedad | `Styles.StyleBase.Name` (lectura) | 2027 | `crear_superficie_tin` (lista de estilos en el error) | ejecutado en Civil 3D 2027 pero **no legible** (1.7.0, 31/10/2026, paso 8: la lista salió "ninguno legible"; igual en 1.8.0 paso 8 con estilos y conjuntos de etiquetas de alineamiento y en 1.9.0 paso 3 con los de perfil y vista). Pendiente: corregir la lectura del nombre del estilo en otra sesión |
| propiedad | `Entity.StyleName` (lectura), `Entity.StyleId` (lectura) de `Autodesk.Civil.DatabaseServices.Entity` | 2027 | `crear_superficie_tin` (`estilo` usado y lectura de los intervalos del estilo por defecto) | ejecutado en Civil 3D 2027 (1.7.0, 31/10/2026, paso 3: `estilo: "Contours 5m and 25m (Background)"` releído de la superficie) |
| propiedad | `Styles.SurfaceStyle.ContourStyle` → `SurfaceContourStyle.MinorContourInterval`, `MajorContourInterval` (lectura) | 2027 | `crear_superficie_tin` (aviso de intervalos; **solo lectura**, nunca se asignan) | ejecutado en Civil 3D 2027 (1.7.0, 31/10/2026, pasos 2 y 3: el aviso de intervalos sin aplicar se devolvió sin error) |
| — | intervalos de curvas en la superficie | — | `crear_superficie_tin` | **no existe** en el catálogo de 2027: viven en el estilo; la herramienta devuelve aviso y `intervalos_curvas.aplicados = false` |


## 1.8.0 (`crear_alineamiento_desde_polilinea`: eje desde polilínea de tangentes con una curva por PI): escrita sin compilar

Escrita el 31/10/2026 sin Civil 3D. Todos los tipos, métodos y propiedades de esta sección se **confirmaron en el
catálogo de la memoria técnica** (`buscar_api`, catálogo de Civil 3D 2027 extraído por metadatos) antes de usarlos:
existen en la DLL con esa firma, pero nadie los había ejecutado. Decide la validación `herramientas-dev/VALIDACION_18.md`.
**Validada el 31/10/2026** (`informes/informe_validacion_18_20261031.md`): pasos 0 a 8 y 11 en OK, los decisivos 2, 4, 5 y 7
incluidos; pasos 9 (polilínea con arcos) y 10 (deshacer) omitidos, el eje `Eje 1` se conservó para la 1.9.0. Hallazgo del paso 0:
`ejecutar_comando` recorta los espacios finales del texto (`Trim`), así que un comando interactivo que se cierra con un espacio
doble final no termina; el agente lo resolvió con un archivo `.scr` (pendiente de corregir en el plugin).
**El catálogo no registra los valores de los enumerados**: `CurveParamType.Radius`, `CurveType.Compound` y
`SettingsObjectLayerType.Alignment` se resuelven en tiempo de ejecución por su nombre (`Herramientas.ValorEnum<T>`,
`Enum.TryParse`), así el plugin compila aunque el nombre cambie y, si no existe, el error lista los valores reales.
Vía de creación elegida: `Alignment.Create` con `PolylineOptions` **sin** curvas automáticas
(`AddCurvesBetweenTangents=false`: con `true` el radio lo decide la configuración de comandos del dibujo, no la API, y
el número de curvas creadas sería imprevisible) y después `AlignmentEntityCollection.AddFreeCurve` por PI con el radio
exacto. La alternativa si `AddFreeCurve` fallara con el radio: la sobrecarga `AddFreeCurve(int, int, Point3d
passThroughPoint)` con el punto medio de la curva (E = R·(sec(Δ/2) − 1) desde el PI sobre la bisectriz), confirmada en
el catálogo y sin enumerados.

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| método estático | `Alignment.Create(CivilDocument, PolylineOptions, string alignmentName, ObjectId siteId, ObjectId layerId, ObjectId styleId, ObjectId labelSetId)` | 2027 | `crear_alineamiento_desde_polilinea` (`Escritura.CrearObjeto`) | ejecutado en Civil 3D 2027 (1.8.0, 31/10/2026, paso 4: `Eje 1` de 831,3274 m con `siteId = ObjectId.Null`, `SiteName` devolvió nulo; informe `informes/informe_validacion_18_20261031.md`); `labelSetId = ObjectId.Null` sigue **por confirmar** (el dibujo tenía el conjunto `All Labels`) |
| struct | `PolylineOptions` con `PlineId`, `AddCurvesBetweenTangents`, `EraseExistingEntities` (lectura/escritura) | 2027 | `crear_alineamiento_desde_polilinea` (siempre `AddCurvesBetweenTangents=false`, `EraseExistingEntities=false`) | ejecutado en Civil 3D 2027 (1.8.0, 31/10/2026, paso 4: polilínea con handle `21B84`, 4 vértices, sin curvas automáticas y sin borrar la polilínea) |
| propiedad | `Alignment.Entities` (`AlignmentEntityCollection`): `Count`, `GetEntityByOrder(int)` | 2027 | `crear_alineamiento_desde_polilinea` (tangentes creadas desde la polilínea, en orden; curvas releídas) | ejecutado en Civil 3D 2027 (1.8.0, 31/10/2026, paso 4: 3 tangentes releídas en orden y 2 curvas añadidas) |
| método | `AlignmentEntityCollection.AddFreeCurve(int previousEntityId, int nextEntityId, double paramValue, CurveParamType paramType, bool isGreaterThan180, CurveType curveType)` | 2027 | `crear_alineamiento_desde_polilinea` (una curva libre por PI con `paramValue = radio`) | ejecutado en Civil 3D 2027 (1.8.0, 31/10/2026, paso 4: dos curvas libres con radio 80 exacto, longitud 125,6637 cada una); los valores `CurveParamType.Radius` y `CurveType.Compound` resueltos por nombre en tiempo de ejecución **quedan confirmados** por la ejecución |
| propiedad | `AlignmentEntity.EntityId` (Int32), `AlignmentEntity.EntityType` | 2027 | `crear_alineamiento_desde_polilinea` (ids de las tangentes para `AddFreeCurve`; el tipo se decide con `is AlignmentLine` / `is AlignmentArc`, sin el enumerado) | ejecutado en Civil 3D 2027 (1.8.0, 31/10/2026, paso 4: ids de las tangentes usados en `AddFreeCurve`; tipos `AlignmentLine` y `AlignmentArc` distinguidos) |
| clase | `AlignmentLine`, `AlignmentArc` (ambas derivan de `AlignmentCurve` → `AlignmentEntity`) | 2027 | `crear_alineamiento_desde_polilinea` | ejecutado en Civil 3D 2027 (1.8.0, 31/10/2026, paso 4) |
| propiedad | `AlignmentCurve.StartStation`, `AlignmentCurve.EndStation` (lectura) | 2027 | `crear_alineamiento_desde_polilinea` (`progresiva_pc`, `progresiva_pt` y longitud de cada curva como `EndStation − StartStation`) | ejecutado en Civil 3D 2027 (1.8.0, 31/10/2026, paso 4: PC 220 y PT 345,6637 en el PI 1, PC 485,6637 y PT 611,3274 en el PI 2, iguales a la simulación) |
| propiedad | `AlignmentArc.Radius`, `AlignmentArc.Delta`, `AlignmentArc.PIStation`, `AlignmentArc.Clockwise` (lectura) | 2027 | `crear_alineamiento_desde_polilinea` (`curvas` leídas y verificación del radio ±0,01) | ejecutado en Civil 3D 2027 (1.8.0, 31/10/2026, paso 4: radio 80, `deflexion_grados: 90` en ambos PI, así que `Delta` **sí viene en radianes** y la conversión es correcta; `Clockwise` false/true coherente con giro izquierda/derecha; `PIStation` 300 y 565,6637) |
| propiedad | `Alignment.Length`, `Alignment.StartingStation`, `Alignment.EndingStation` | 2027 | `crear_alineamiento_desde_polilinea` (relectura) | ejecutado en Civil 3D 2027 (1.8.0, 31/10/2026, pasos 4 y 5: 0 a 831,3274, igual en `listar_alineamientos`) |
| propiedad | `Alignment.SiteName` (lectura), `Entity.StyleName` (lectura, por reflexión con `Api.Leer`), `Entity.Layer` | 2027 | `crear_alineamiento_desde_polilinea` (`sitio`, `estilo`, `capa` releídos) | ejecutado en Civil 3D 2027 (1.8.0, 31/10/2026, paso 4: `sitio` nulo, `estilo: "Proposed"`, `capa: "C-ROAD"`) |
| propiedad | `CivilDocument.Styles.AlignmentStyles` (`AlignmentStyleCollection`): `Contains(string)`, indexador por nombre, enumeración de `ObjectId` | 2027 | `crear_alineamiento_desde_polilinea` con `estilo` y estilo por defecto de reserva | ejecutado en Civil 3D 2027 (1.8.0, 31/10/2026, paso 8: `Contains` rechazó un estilo inexistente con la lista "ninguno legible"); el indexador con un estilo existente pasado en `estilo` no se ejercitó, **por verificar** |
| propiedad | `CivilDocument.Styles.LabelSetStyles.AlignmentLabelSetStyles` (`AlignmentLabelSetStyleCollection`): `Contains(string)`, indexador, enumeración | 2027 | `crear_alineamiento_desde_polilinea` con `conjunto_etiquetas` | ejecutado en Civil 3D 2027 (1.8.0, 31/10/2026, paso 8: `Contains` rechazó un conjunto inexistente con la lista "ninguno legible"); el indexador con un conjunto existente pasado en `conjunto_etiquetas` no se ejercitó, **por verificar** |
| método | `CivilDocument.Settings.GetSettings<SettingsAlignment>()` → `StyleSettings.AlignmentStyleId.Value`, `AlignmentStyle.Value`, `AlignmentLabelSetId.Value`, `AlignmentLabelSet.Value` (`PropertyObjectId`/`PropertyString`) | 2027 | `crear_alineamiento_desde_polilinea` (estilo y conjunto de etiquetas **por defecto** del dibujo) | ejecutado en Civil 3D 2027 (1.8.0, 31/10/2026, pasos 2 y 4: estilo por defecto `Proposed` y conjunto `All Labels`, sin aviso de reserva) |
| método | `CivilDocument.Settings.DrawingSettings.ObjectLayerSettings.GetObjectLayerSetting(SettingsObjectLayerType)` → `SettingsObjectLayer.LayerId`, `LayerName` | 2027 | `crear_alineamiento_desde_polilinea` (capa de objetos de las alineaciones) | ejecutado en Civil 3D 2027 (1.8.0, 31/10/2026, paso 4: capa `C-ROAD`); el valor `SettingsObjectLayerType.Alignment` resuelto por nombre **queda confirmado** por la ejecución |
| método | `CivilDocument.GetSiteIds()` → `Site.Name` | 2027 | `crear_alineamiento_desde_polilinea` con `sitio` | ejecutado en Civil 3D 2027 (1.8.0, 31/10/2026, paso 8: el error por sitio inexistente listó `Sitio 1`, `Km 3+740` y `Km 2+600`) |
| método / propiedad | `Polyline.NumberOfVertices`, `GetPoint2dAt(int)`, `GetBulgeAt(int)`, `Closed`, `Normal`, `Layer`; `Database.TryGetObjectId(Handle)`; `LayerTable.Has(string)` e indexador | AutoCAD 2027 | `crear_alineamiento_desde_polilinea` (lectura de la polilínea por handle o capa) | ejecutado en Civil 3D 2027 (1.8.0, 31/10/2026, pasos 2, 4 y 8: polilínea leída por handle `21B84` con 4 vértices y bulge 0 en todos, `LayerTable.Has` rechazó una capa inexistente); el rechazo de una polilínea **con arcos** (paso 9) se omitió, solo lo cubren las pruebas de `ArbaMcp.Nucleo` |
| — | `CivilDocument.GetSitelessAlignmentIds()` | 2027 | — | confirmado en el catálogo pero **no se usa**: el nombre se comprueba con `GetAlignmentIds()` (todos los ejes, con y sin sitio), como `listar_alineamientos` |
| — | `AlignmentType.Centerline` | 2027 | — | **no se usa**: la sobrecarga de `Create` con `PolylineOptions` no lleva tipo (el eje queda del tipo por defecto, eje central); el valor del enumerado no está en el catálogo |

## 1.9.0 (`crear_perfil_terreno_y_vista`: perfil de terreno de un eje sobre una superficie y su vista de perfil): escrita sin compilar

Escrita el 31/10/2026 sin Civil 3D. Todos los tipos, métodos y propiedades de esta sección se **confirmaron en el
catálogo de la memoria técnica** (`buscar_api`, catálogo de Civil 3D 2027 extraído por metadatos) antes de usarlos:
existen en la DLL con esa firma, pero nadie los había ejecutado. Decide la validación `herramientas-dev/VALIDACION_19.md`.
**Validada el 31/10/2026** (`informes/informe_validacion_19_20261031.md`): pasos 0 a 8 y 10 en OK, los decisivos 2, 4, 5, 6 y 8
incluidos; paso 9 (deshacer) omitido, los objetos se conservaron. Hallazgo del paso 2: el punto de inserción automático usa la
extensión del dibujo entera (`Extmin`/`Extmax`), así que con contenido lejano la vista quedó en x ≈ 602 712 con un eje en x ≈ 1000..1600.
**El catálogo no registra los valores de los enumerados**: `SettingsObjectLayerType.Profile` se resuelve por nombre en
tiempo de ejecución (`Herramientas.ValorEnum<T>`); si no existe, el perfil va a la capa actual con aviso (no es error).
El tipo del perfil (`ProfileType.EG`) **no se pasa**: lo decide `CreateFromSurface`; se relee con `Profile.ProfileType`
y se compara como texto con `"EG"` (si sale otro, aviso). Los dos objetos se crean en la **misma transacción** de
`Escritura.CrearObjeto` (`Crear` devuelve el id del perfil; la vista se crea dentro y, si lanza, la transacción se
descarta y el perfil desaparece con ella).

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| método estático | `Profile.CreateFromSurface(string profileName, ObjectId alignmentId, ObjectId surfaceId, ObjectId layerId, ObjectId styleId, ObjectId labelSetId)` | 2027 | `crear_perfil_terreno_y_vista` (`Escritura.CrearObjeto`, paso 1 de `Crear`) | ejecutado en Civil 3D 2027 (1.9.0, 31/10/2026, pasos 4 y 8: perfiles `Terreno - Terreno` y `EG 2`, tipo `EG`, de 0 a 20 porque la superficie no cubre todo el eje; informe `informes/informe_validacion_19_20261031.md`); `labelSetId = ObjectId.Null` sigue **por confirmar** (el dibujo tenía el conjunto `_No Labels`) |
| propiedad | `Profile.ElevationMin`, `Profile.ElevationMax` (lectura) | 2027 | `crear_perfil_terreno_y_vista` (`cota_minima`, `cota_maxima` releídas; verificación `cota_maxima ≥ cota_minima`) | ejecutado en Civil 3D 2027 (1.9.0, 31/10/2026, paso 4: cotas 100 y 101 m) |
| propiedad | `Profile.StartingStation`, `Profile.EndingStation`, `Profile.ProfileType`, `Profile.Name` | 2027 | `crear_perfil_terreno_y_vista` (relectura) | ejecutado en Civil 3D 2027 (1.9.0, 31/10/2026, pasos 4 y 5 sobre el perfil nuevo: 0 a 20, tipo `EG`, igual en `listar_perfiles`) |
| método | `Alignment.GetProfileViewIds()` | 2027 | `crear_perfil_terreno_y_vista` (comprobar que el nombre de la vista está libre y releer la vista) | ejecutado en Civil 3D 2027 (1.9.0, 31/10/2026, pasos 4 y 7: relectura de la vista y rechazo del nombre repetido `Eje 1 - Vista`) |
| método estático | `ProfileView.Create(ObjectId alignmentId, Point3d insertPosition, string profileViewName, ObjectId profileViewBandSetId, ObjectId profileViewStyleId)` → `ObjectId` | 2027 | `crear_perfil_terreno_y_vista` (paso 2 de `Crear`, misma transacción que el perfil) | ejecutado en Civil 3D 2027 (1.9.0, 31/10/2026, pasos 4 y 8: vistas `Eje 1 - Vista` y `Vista 2`, en la misma transacción que el perfil y con una sola entrada de Deshacer, paso 6); `profileViewBandSetId = ObjectId.Null` sigue **por confirmar** (el dibujo tenía el conjunto `EG-FG Elevations and Stations`) |
| propiedad | `ProfileView.Name`, `ProfileView.Location` (`Graph.Location`, Point3d), `ProfileView.StationStart`, `ProfileView.StationEnd`, `ProfileView.AlignmentName`, `Entity.StyleName` (por reflexión con `Api.Leer`) | 2027 | `crear_perfil_terreno_y_vista` (relectura de la vista: nombre, punto de inserción, progresivas, estilo) | ejecutado en Civil 3D 2027 (1.9.0, 31/10/2026, pasos 4 y 8: `Location` devolvió exactamente el punto pasado a `Create`, (602711,7935; 1999,25) y (602711,794; 1499,25); progresivas 0 a 831,3274; estilo `trujillo`) |
| propiedad / método | `ProfileView.Bands` (`ProfileViewBandSet`): `GetBottomBandItems()`, `GetTopBandItems()` → `ProfileViewBandItemCollection` (enumerable, `Count`); `SetBottomBandItems(col)`, `SetTopBandItems(col)` | 2027 | `crear_perfil_terreno_y_vista` (asignar el perfil a las bandas y contar `bandas`) | ejecutado en Civil 3D 2027 (1.9.0, 31/10/2026, paso 4: `bandas: 1`, `bandas_asignadas: 1`, sin aviso) |
| propiedad | `ProfileViewBandItem.Profile1Id`, `ProfileViewBandItem.Profile2Id` (lectura/escritura) | 2027 | `crear_perfil_terreno_y_vista` (los dos = el perfil de terreno, el único que existe) | ejecutado en Civil 3D 2027 (1.9.0, 31/10/2026, pasos 4 y 6: el perfil quedó como `Profile1` y `Profile2` de la banda tras `SetBottomBandItems`, "Perfil asignado como fuente (Profile1 y Profile2) de 1 banda de la vista"); que la banda **muestre** las cotas en pantalla no consta en el informe |
| propiedad | `CivilDocument.Styles.ProfileStyles`, `Styles.ProfileViewStyles`, `Styles.ProfileViewBandSetStyles`, `Styles.LabelSetStyles.ProfileLabelSetStyles` (`Contains(string)`, indexador por nombre, enumeración de `ObjectId`, de `TreeNodeCollectionBase`) | 2027 | `crear_perfil_terreno_y_vista` con `estilo_perfil`, `estilo_vista`, `conjunto_bandas`, `conjunto_etiquetas_perfil` y como reserva de los valores por defecto | ejecutado en Civil 3D 2027 (1.9.0, 31/10/2026, paso 3: `Contains` rechazó estilos y conjuntos inexistentes con la lista "ninguno legible", sin abortar); el indexador con nombres existentes pasados como parámetro no se ejercitó, **por verificar** |
| clase | `Autodesk.Civil.DatabaseServices.Styles.ProfileViewBandSetStyle` (comprobación `is` sobre el objeto de la configuración) | 2027 | `crear_perfil_terreno_y_vista` (conjunto de bandas por defecto) | ejecutado en Civil 3D 2027 (1.9.0, 31/10/2026, pasos 2 y 4: el conjunto por defecto `EG-FG Elevations and Stations` pasó la comprobación, sin aviso de reserva) |
| método | `CivilDocument.Settings.GetSettings<SettingsProfile>()` → `StyleSettings.ProfileStyleId.Value`, `ProfileStyle.Value`, `ProfileLabelSetId.Value`, `ProfileLabelSet.Value` | 2027 | `crear_perfil_terreno_y_vista` (estilo y conjunto de etiquetas de perfil **por defecto**) | ejecutado en Civil 3D 2027 (1.9.0, 31/10/2026, pasos 2 y 4: estilo `Existing Ground Profile` y conjunto `_No Labels`) |
| método | `CivilDocument.Settings.GetSettings<SettingsProfileView>()` → `Styles.ProfileViewStyleId.Value`, `ProfileViewStyle.Value`, `ProfileViewBandStyleId.Value`, `ProfileViewBandStyle.Value` (ojo: la propiedad se llama `Styles`, no `StyleSettings`) | 2027 | `crear_perfil_terreno_y_vista` (estilo de vista y conjunto de bandas **por defecto**) | ejecutado en Civil 3D 2027 (1.9.0, 31/10/2026, pasos 2 y 4: estilo `trujillo` y conjunto `EG-FG Elevations and Stations`; `ProfileViewBandStyleId` **sí** fue un conjunto de bandas, no hizo falta la reserva) |
| método | `ObjectLayerSettings.GetObjectLayerSetting(SettingsObjectLayerType.Profile)` → `LayerId`, `LayerName` | 2027 | `crear_perfil_terreno_y_vista` (capa de objetos de los perfiles) | ejecutado en Civil 3D 2027 (1.9.0, 31/10/2026, paso 4: capa `C-ROAD-PROF`); el valor `SettingsObjectLayerType.Profile` resuelto por nombre **queda confirmado** por la ejecución |
| propiedad | `Entity.GeometricExtents` (`Extents3d.MinPoint`/`MaxPoint`) sobre `Alignment` y `Surface`; `Database.Extmin`, `Database.Extmax` (lectura, sin `UpdateExt`) | AutoCAD 2027 | `crear_perfil_terreno_y_vista` (punto de inserción automático a la derecha de lo dibujado) | ejecutado en Civil 3D 2027 (1.9.0, 31/10/2026, pasos 2 y 4: el punto automático previsto y el leído coinciden, x = 602711,7935). **Hallazgo**: `Extmin`/`Extmax` abarcan todo el dibujo, así que con contenido lejano la vista quedó en x ≈ 602 712 aunque el eje está en x ≈ 1000..1600; pendiente decidir si usar solo la extensión del eje |
| — | `ProfileView.ElevationMin/ElevationMax`, `StationRangeMode`, `ElevationRangeMode` | 2027 | — | confirmados en el catálogo pero **no se usan**: la vista se crea con los rangos automáticos de Civil 3D (todo el eje y toda la cota del perfil) |
| — | `Alignment.GetProfileViewIds()` como lectura general | 2027 | — | **no hay herramienta de lectura de vistas de perfil** (`listar_vistas_perfil`): propuesta para otra sesión; el error por nombre repetido explica dónde verlas en el Prospector |

## 1.10.0 (`crear_rasante`: rasante o perfil de diseño FG desde una lista de PVI con curvas verticales): escrita sin compilar

Escrita el 31/10/2026 sin Civil 3D. Todos los tipos, métodos y propiedades de esta sección se **confirmaron en el
catálogo de la memoria técnica** (`buscar_api` y consulta directa al catálogo de Civil 3D 2027 extraído por metadatos)
antes de usarlos: existen en la DLL con esa firma, pero nadie los había ejecutado. Decide la validación
`herramientas-dev/VALIDACION_110.md`. **Validada el 13/11/2026** (`informes/informe_validacion_110_20261113.md`): pasos 0 a 11
en OK, los decisivos 2, 3, 5, 6, 7 y 9 incluidos; `Rasante 1` (3 PVI y una parábola simétrica de 120 m) y `Rasante 2` (4 PVI y
dos curvas circulares de 60 m, estilo `Design Profile`) creadas sobre `Eje 1`, cada una con una sola entrada de Deshacer, y
`_.UNDO 1` **sí** las quitó del dibujo (paso 10), a diferencia de la superficie TIN de 1.7.0. Hallazgos: `ping` da
`"version": "1.10.0.0"` en vez de `"1.10.0"` (paso 0); la polilínea del eje se dibujó a mano porque `ejecutar_comando` recorta
los espacios finales (paso 0); el error por nombre repetido del paso 8 dejó una entrada `EXECUTEFUNCTION` vacía en la pila de
Deshacer, así que quitar `Rasante 1` pidió tres `_.UNDO 1` en vez de dos (paso 10). El dibujo no tenía vista de perfil: cómo se
dibuja la rasante en una vista no se comprobó (pregunta 6). **Textos de los enumerados** (el catálogo no los registra; pregunta 2
del informe): `VerticalCurveType` da `Crest` (cresta) y `Sag` (valle); `ProfilePVI.PVIType` da `None` en los PVI extremos,
`ParabolaSymmetric` y `Circular`; `ProfileEntityType` (en `listar_pvis` y en `ProfileEntity.EntityType`) da `Tangent`,
`ParabolaSymmetric` y `Circular`. **Vía de creación elegida**: `Profile.CreateByLayout` (perfil de composición vacío) +
un `ProfilePVICollection.AddPVI` por PVI en orden de progresiva (las tangentes las pone Civil 3D entre PVI consecutivos) +
`ProfileEntityCollection.AddFreeSymmetricParabolaByPVIAndCurveLength` por PVI intermedio con curva (o
`AddFreeCircularCurveByPVIAndLength` con `tipo_curva=circular`). Se eligió la vía **apoyada en el PVI** y no la de
`AddFreeSymmetricParabolaByLength(previousEntityId, nextEntityId, VerticalCurveType, length, preferFlat)` porque esta
exige los ids de las tangentes y un valor de `VerticalCurveType` (cresta/valle) y **el catálogo no registra los valores
de los enumerados**; la vía por PVI no necesita ninguno. El tipo del perfil (`ProfileType.FG`) **no se pasa**: lo decide
`CreateByLayout`; se relee con `Profile.ProfileType` y se compara como texto con `"FG"` (si sale otro, aviso). Todo el
perfil (PVI y curvas) se crea en la **misma transacción** de `Escritura.CrearObjeto`: si un PVI o una curva lanza, nada queda.
**Nombres de estilos en los errores**: el catálogo dice que `Styles.StyleBase.Name` es **solo de escritura** y que la
lectura está en su clase base `Autodesk.Civil.DatabaseServices.DBObject.Name` (lectura/escritura); eso explica el
"ninguno legible" de 1.7.0 a 1.9.0 (`Type.GetProperty("Name")` encuentra dos propiedades y falla). `crear_rasante` lee
el nombre con un cast a esa clase base y, si falla, con la clave del diccionario de AutoCAD (`DBDictionary.NameAt`).
**Confirmado el 13/11/2026** (paso 4): la primera vía devolvió todos los nombres reales, así que la segunda no llegó a ejecutarse;
falta aplicarla a las herramientas de 1.7.0 a 1.9.0 (1.10.1).

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| método estático | `Profile.CreateByLayout(string profileName, ObjectId alignmentId, ObjectId layerId, ObjectId styleId, ObjectId labelSetId)` → `ObjectId` | 2027 | `crear_rasante` (`Escritura.CrearObjeto`, primer paso de `Crear`) | ejecutado en Civil 3D 2027 (1.10.0, 13/11/2026, pasos 5 y 9: rasantes `Rasante 1` y `Rasante 2` sobre `Eje 1`, tipo `FG`; informe `informes/informe_validacion_110_20261113.md`); la otra sobrecarga por nombres con `CivilDocument` no se usa |
| método | `ProfilePVICollection.AddPVI(double station, double elevation)` → `ProfilePVI` (sobre `Profile.PVIs`) | 2027 | `crear_rasante` (un PVI por elemento de `pvis`, en orden de progresiva; el objeto devuelto se pasa después a la curva) | ejecutado en Civil 3D 2027 (1.10.0, 13/11/2026, pasos 5 y 9: 3 y 4 PVI en orden de progresiva sobre el perfil vacío, releídos igual en `listar_pvis`). Las dos dudas quedan resueltas: el primer `AddPVI` sobre un perfil vacío se acepta, y el `ProfilePVI` devuelto sigue sirviendo para la curva después de añadir los demás PVI (curvas en el PVI 2, paso 5, y en los PVI 2 y 3, paso 9) |
| método | `ProfileEntityCollection.AddFreeSymmetricParabolaByPVIAndCurveLength(ProfilePVI attachProfilePVI, double curveLength)` → `ProfileParabolaSymmetric` (sobre `Profile.Entities`) | 2027 | `crear_rasante` (una parábola simétrica por PVI intermedio con curva; `tipo_curva` por defecto) | ejecutado en Civil 3D 2027 (1.10.0, 13/11/2026, paso 5: parábola de 120 m en el PVI 2, de 340 a 460, `K = 32.7939`) |
| método | `ProfileEntityCollection.AddFreeCircularCurveByPVIAndLength(ProfilePVI attachProfilePVI, double length)` → `ProfileCircular` | 2027 | `crear_rasante` solo con `tipo_curva=circular` | ejecutado en Civil 3D 2027 (1.10.0, 13/11/2026, paso 9: curvas circulares de 60 m en los PVI 2 y 3; la del PVI 3 se lee de 370.0015 a 430.0015, 1,5 mm corrida por la geometría circular) |
| propiedad | `ProfilePVI.RawStation`, `ProfilePVI.Elevation` (lectura) | 2027 | `crear_rasante` (relectura de los PVI y verificación ±0,01 contra lo pedido); ya los usa `listar_pvis` | ejecutado en Civil 3D 2027 (1.10.0, 13/11/2026, pasos 5, 6 y 9, sobre perfiles creados por API: PVI en 0/100, 400/110 y 831.3274/105 en `Rasante 1`, iguales en `listar_pvis` del paso 6); ya los ejecutaba `listar_pvis` |
| propiedad | `ProfilePVI.GradeIn`, `ProfilePVI.GradeOut` (lectura/escritura), `ProfilePVI.PVIType` (`ProfileEntityType`), `ProfilePVI.VerticalCurve` (`ProfileEntity`) | 2027 | `crear_rasante` (`pvis_creados`: pendientes tal cual las da la API; `VerticalCurve` solo en el sustituto) | ejecutado en Civil 3D 2027 (1.10.0, 13/11/2026, pasos 5 y 9: `GradeIn`, `GradeOut` y `PVIType`). **Unidad resuelta: tanto por uno** (PVI 2 del paso 5: `GradeIn = 0.025`, `GradeOut = -0.011592122034365104`). `PVIType` da `None` en los PVI extremos, `ParabolaSymmetric` (paso 5) y `Circular` (paso 9). `VerticalCurve` no se usa (solo está en el sustituto) |
| propiedad | `ProfileEntity.EntityType`, `StartStation`, `EndStation`, `Length` (lectura/escritura), `StartElevation`, `EndElevation` | 2027 | `crear_rasante` (`entidades` releídas; `Length` de cada curva se compara con la pedida ±0,01, solo aviso) | ejecutado en Civil 3D 2027 (1.10.0, 13/11/2026, pasos 5, 6 y 9: `EntityType` da `Tangent`, `ParabolaSymmetric` y `Circular`; en el paso 5, primera tangente de 0 a 340, longitud 340, cotas 100 a 108.5, y parábola de 340 a 460 con `Length = 120`, igual a la pedida) |
| clase / propiedad | `ProfileTangent` (deriva de `ProfileEntity`): `Grade` (lectura) | 2027 | `crear_rasante` (`pendiente_api` de cada tangente; decide la unidad de las pendientes) | ejecutado en Civil 3D 2027 (1.10.0, 13/11/2026, pasos 5 y 9: **tanto por uno**, `Grade = 0.025` en la primera tangente del paso 5 y `-0.01159212203436526` en la segunda) |
| clase / propiedad | `ProfileParabolaSymmetric` (deriva de `ProfileEntity`): `K`, `PVIStation`, `PVIElevation`, `CurveType` (`VerticalCurveType`), `GradeIn`, `GradeOut`, `HighLowPointStation`, `HighLowPointElevation` | 2027 | `crear_rasante` (curvas releídas; `K` se compara con L/\|A\| con A en %, solo aviso) | ejecutado en Civil 3D 2027 (1.10.0, 13/11/2026, paso 5: `K = 32.7939`, igual a L/\|A\| con A en %; `PVIStation = 400`, `PVIElevation = 110`; `CurveType` da `Crest` en cresta; punto alto `HighLowPointStation = 421.9849`, `HighLowPointElevation = 109.5248`) |
| clase / propiedad | `ProfileCircular` (deriva de `ProfileEntity`): `K`, `Radius`, `PVIStation`, `PVIElevation`, `CurveType`, `GradeIn`, `GradeOut` | 2027 | `crear_rasante` con `tipo_curva=circular` | ejecutado en Civil 3D 2027 (1.10.0, 13/11/2026, paso 9: `K = 15` y `17.6936`, `Radius = 1500.3` y `1769.6399`; `CurveType` da `Crest` en el PVI 2 y `Sag` en el PVI 3) |
| propiedad | `Profile.StartingStation`, `EndingStation`, `ElevationMin`, `ElevationMax`, `ProfileType`, `Name`, `StyleName` (por reflexión), `Layer` | 2027 | `crear_rasante` (relectura; rango verificado ±0,01; cotas extremas solo aviso) | ejecutado en Civil 3D 2027 (1.10.0, 13/11/2026, pasos 5 y 9, sobre perfiles de composición: de 0 a 831.3274, `ProfileType = "FG"`, `Layer = "C-ROAD-PROF"`, `StyleName` `Perfil del terreno existente` y `Design Profile`). Duda resuelta: `ElevationMax` da la cota del **vértice de la parábola** (109.5248 en la progresiva 421.9849), no la del PVI (110) |
| propiedad | `Autodesk.Civil.DatabaseServices.DBObject.Name` (lectura/escritura; clase base de `Styles.StyleBase`, cuya propia `Name` es **solo de escritura** según el catálogo) | 2027 | `crear_rasante` (nombres de los estilos y conjuntos en los errores "No existe el estilo..." y en `estilo`/`conjunto_etiquetas` cuando la configuración no da el nombre) | ejecutado en Civil 3D 2027 (1.10.0, 13/11/2026, paso 4: los errores listaron los 7 estilos de perfil, de `Perfil del terreno existente` a `Left Sample Profile`, y los 2 conjuntos de etiquetas, `Complete Label Set` y `_No Labels`; ya no sale "ninguno legible"). Pendiente: aplicarlo también a las herramientas de 1.7.0 a 1.9.0 (1.10.1) |
| método / propiedad | `DBObject.OwnerId` (lectura), `DBDictionary.Contains(ObjectId)`, `DBDictionary.NameAt(ObjectId)` | AutoCAD 2027 | `crear_rasante` (segunda vía para el nombre de un estilo: la clave con que está guardado en su diccionario) | por verificar (1.10.0, 13/11/2026: no se ejecutó porque la primera vía, `DBObject.Name`, ya devolvió todos los nombres) |
| método | `Alignment.GetProfileViewIds()` → `ProfileView.Name` | 2027 | `crear_rasante` con `vista_perfil` (solo comprobar que existe) | ejecutado en Civil 3D 2027 (1.9.0); en 1.10.0 (13/11/2026, paso 4) rechazó la vista inexistente `NoExiste` en un dibujo sin vistas |
| método | `Alignment.StartingStation`, `EndingStation`, `GetProfileIds()` → `Profile.Name` | 2027 | `crear_rasante` (rango del eje para los PVI; nombre libre) | ejecutado en Civil 3D 2027 (1.8.0 y 1.9.0); en 1.10.0 (13/11/2026) rechazó un PVI fuera del eje, de 0 a 831.327 (paso 4), y el nombre repetido `Rasante 1` (paso 8) |
| — | `ProfilePVICollection.AddPVISymParabola(station, elevation, curveLength)`, `AddPVIArc(station, elevation, radius)`, `GetPVIAt(station, elevation)` | 2027 | — | confirmados en el catálogo pero **no se usan**: alternativas si `AddPVI` + curva por PVI fallara (`AddPVISymParabola` crea el PVI con su parábola en una llamada; `GetPVIAt` recupera un PVI ya añadido) |
| — | `ProfileEntityCollection.AddFreeSymmetricParabolaByLength(uint previousEntityId, uint nextEntityId, VerticalCurveType curveType, double length, bool preferFlat)`, `AddFreeSymmetricParabolaByK(...)`, `AddFreeSymmetricParabolaByRadius(...)`, `AddFixedTangent(Point2d, Point2d)` | 2027 | — | confirmados en el catálogo pero **no se usan**: exigen los ids de las tangentes y un valor de `VerticalCurveType`, que el catálogo no registra |
| — | `ProfileEntityCollection.AddFreeAsymmetricParabolaByPVIAndLengths(ProfilePVI, double length1, double length2)` | 2027 | — | confirmado en el catálogo, **no se usa**: `tipo_curva` solo admite parábola simétrica y circular en 1.10.0 (propuesta: parábola asimétrica en otra sesión) |
| — | `ProfileType.FG` (valor del enumerado) | 2027 | — | el catálogo no registra los valores; `crear_rasante` no lo nombra: compara `Profile.ProfileType.ToString()` con `"FG"` tras crear. En la validación 1.10.0 (13/11/2026, pasos 5 y 9) salió `"FG"` en las dos rasantes, sin aviso |

## 1.10.1 (correcciones: espacios finales de `ejecutar_comando`, comprobación previa, `ping`, nombres de estilos): escrita sin compilar

Escrita el 13/11/2026 sin Civil 3D. En la sesión de desarrollo no se pudo adjuntar `memoria-firma`; la herencia de los
estilos la confirmó en el catálogo la sesión orquestadora (consulta del 13/11/2026): `SurfaceStyle`, `AlignmentStyle` y
`ProfileViewStyle` → `Styles.StyleBase` → `Autodesk.Civil.DatabaseServices.DBObject`; `AlignmentLabelSetStyle` →
`BaseLabelSetStyle` → `StyleBase`; `ProfileViewBandSetStyle` → `BandSetStyle` → `StyleBase`. `DBObject.Name` es de lectura y
escritura; `StyleBase.Name`, solo de escritura. No usa ningún miembro nuevo de la API: amplía a otras clases o a otro uso miembros que ya estaban en el plugin. Decide
la validación `herramientas-dev/VALIDACION_1101.md`. **Validada el 13/11/2026** (`informes/informe_validacion_1101_20261113.md`,
en una sola instalación de la 1.11.0, que incluye la 1.10.1): pasos 0 a 12 en OK, los decisivos 0, 3, 4, 7, 8, 10 y 11
incluidos. `ping` y `GET /ping` dan `"version": "1.11.0"`, con tres cifras (paso 0);
`_.PLINE 1000,2000 1300,2000 1300,2300 1600,2300  ` con dos espacios finales terminó con `terminado` y `CMDACTIVE` en `"0"`,
y `_.-LAYER _M EJE_PRUEBA\n\n` cerró sin `timeout con ESC` (pasos 3 y 2); las siete listas de estilos y conjuntos de los
errores del paso 7 salieron con los nombres reales, ninguna con "ninguno legible"; la regresión de `reconstruir_superficie` dejó una sola pareja `EXECUTEFUNCTION` y
`MCP ✓` (paso 8); repetir `Rasante 1` (paso 10) respondió el error desde la comprobación previa, sin `EXECUTEFUNCTION`, sin
archivo nuevo en `backups\` y con una sola línea en `mcp_log.jsonl`, y después bastó **un** `_.UNDO 1` para quitar la rasante
(paso 11). La **comprobación previa** (una escritura real se ensaya antes con
`simular=true` en contexto de aplicación) no llama a nada nuevo: reutiliza los mismos miembros que cada herramienta usa
al simular. Se apoya en un comportamiento de AutoCAD visto en el informe 1.10.0 (pasos 8 y 10): el pseudocomando de
`DocumentCollection.ExecuteInCommandContextAsync` deja una entrada `EXECUTEFUNCTION` en Deshacer aunque la herramienta
falle sin tocar nada.

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| propiedad | `Autodesk.Civil.DatabaseServices.DBObject.Name` (lectura) sobre `Styles.SurfaceStyle` | 2027 | `crear_superficie_tin` (lista de estilos del error "No existe el estilo de superficie...") | ejecutado en Civil 3D 2027 (1.10.1, 13/11/2026, paso 7: el error listó los 14 estilos de superficie, de `Contours 5m and 25m (Background)` a `Contours 1m and 5m (Design)`; informe `informes/informe_validacion_1101_20261113.md`); confirmado en el catálogo (consulta de la orquestadora, 13/11/2026) |
| propiedad | `Autodesk.Civil.DatabaseServices.DBObject.Name` (lectura) sobre `Styles.AlignmentStyle` y `Styles.AlignmentLabelSetStyle` | 2027 | `crear_alineamiento_desde_polilinea` (listas de los errores y nombre del estilo y del conjunto por defecto) | ejecutado en Civil 3D 2027 (1.10.1, 13/11/2026, paso 7: los errores listaron los 6 estilos de alineamiento, de `Intersection Basic` a `Offsets`, y los 6 conjuntos de etiquetas, de `Major and Minor only` a `_No Labels`); confirmado en el catálogo (consulta de la orquestadora, 13/11/2026) |
| propiedad | `Autodesk.Civil.DatabaseServices.DBObject.Name` (lectura) sobre `Styles.ProfileStyle`, `Styles.ProfileLabelSetStyle`, `Styles.ProfileViewStyle` y `Styles.ProfileViewBandSetStyle` | 2027 | `crear_perfil_terreno_y_vista` (listas de los errores y nombres por defecto) | ejecutado en Civil 3D 2027 (1.10.1, 13/11/2026, paso 7: los errores listaron los 7 estilos de perfil, los 2 conjuntos de etiquetas, los 10 estilos de vista, de `First View` a `Bottom Stacked View`, y los 10 conjuntos de bandas, de `Plan Profile Sheets - Elevations and Stations` a `Profile Data with Geometry and Superelevation`); `ProfileStyle` y `ProfileLabelSetStyle` ya se habían ejecutado en 1.10.0 (paso 4); `ProfileViewStyle` y `ProfileViewBandSetStyle` confirmados en el catálogo (consulta de la orquestadora, 13/11/2026) |
| método / propiedad | `DBObject.OwnerId`, `DBDictionary.Contains(ObjectId)`, `DBDictionary.NameAt(ObjectId)` | AutoCAD 2027 | las tres herramientas anteriores (segunda vía del nombre, solo si `DBObject.Name` falla) | por verificar (en 1.10.0 no hizo falta; en 1.10.1, 13/11/2026, tampoco: `DBObject.Name` devolvió todos los nombres en el paso 7) |
| método | `Document.SendStringToExecute(string, bool, bool, bool)` con un texto que **termina en espacios** (cada espacio, un Enter) y sin `"\n"` añadido | AutoCAD 2027 | `ejecutar_comando` (`_.PLINE 1000,2000 1300,2000 1300,2300 1600,2300  ` debe terminar con `terminado` y `CMDACTIVE` en 0) | ejecutado en Civil 3D 2027 (1.10.1, 13/11/2026, paso 3: `_.PLINE 1000,2000 1300,2000 1300,2300 1600,2300  ` terminó con `"result": "terminado"` en 105 ms, `CMDACTIVE` en `"0"` y una sola `PLINE` en el historial); hasta 1.10.0 el texto se recortaba y siempre se añadía `"\n"` |

## 1.11.0 (`crear_corredor`: corredor nuevo con línea base, región, frecuencia, objetivos de superficie y reconstrucción): escrita sin compilar

Escrita el 13/11/2026 sin Civil 3D y **sin el catálogo en la sesión de desarrollo**: los miembros nuevos de esta sección
los confirmó en el catálogo de Civil 3D 2027 (`catalogo_c3d2027.sqlite` de la memoria técnica) la **sesión orquestadora**
el 13/11/2026, a petición de esta tarea; los que ya usaba el plugin se reutilizan con el estado que tenían. Decide la
validación `herramientas-dev/VALIDACION_111.md`. **Validada el 13/11/2026** (`informes/informe_validacion_111_20261113.md`,
en la misma instalación que la 1.10.1): pasos 0 a 13 en OK, los decisivos 3, 5, 6, 7 y 9 incluidos. `Corredor 1` (sobre
`Eje 1`, `Rasante 1` y `Ensamblaje 1`, de 0 a 831.3274 cada 10 m, taludes a `Terreno`) y `Corredor 2` (región `Tramo 1`
ajustada a 100..600 cada 20 m) se crearon; las lecturas de `Corredor 1` (`listar_regiones`, `listar_objetivos`,
`estado_corredor`, paso 6) y la de `Tramo 1` (`listar_regiones`, paso 9) coinciden con la respuesta de la creación. Las
tres dudas quedan resueltas: `CorridorCollection.Add` deja la región con el **rango completo de la línea base**
(`region_creada_por_add` de 0 a 831.3274 en los pasos 5 y 9, `region_anadida_aparte` en `false`); `GetTargets` ya da los
objetivos de superficie **antes de la primera reconstrucción** (`camino_objetivos: "antes_de_reconstruir"`); y `Corridor.Rebuild()` funciona dentro de la transacción de creación
(`reconstrucciones: 1`, `ms_reconstruccion` 136 en el paso 5 y 57 en el 9). Un `_.UNDO 1` **quitó `Corredor 2` entero**
del dibujo (paso 10) y después `deshacer_objetivos` respondió "No existe el corredor 'Corredor 2'. Corredores del dibujo:
Corredor 1."; repetir `Corredor 1` (paso 11) respondió el error desde la comprobación previa, sin `EXECUTEFUNCTION` ni
copia. El corredor queda en la capa `0`. Hallazgos: el ensamblaje de prueba se montó con `LaneSuperelevationAOR` y
`DaylightBench` (derecha e izquierda) en vez de `BasicLane` y `BasicSideSlopeCutDitch`, con 2 carriles y 2 taludes con
objetivo de superficie igualmente (nota 2 del informe); el caso sin `frecuencia` del paso 4 lo rechazó la validación del
puente (`args.frecuencia Field required`) antes de llegar al plugin; en la captura del paso 5 las paletas tapaban el dibujo
y los taludes no se inspeccionaron en la imagen (pregunta 6). **Vía de creación elegida**: `CorridorCollection.Add` de 6
argumentos (corredor, línea base y región en una llamada) y, en la misma transacción, ajuste del rango de la región,
frecuencias,
objetivos de superficie y `Corridor.Rebuild()`. No se usan `BaselineCollection.Add` ni `BaselineRegionCollection.AddRegion`
(**obsoleto** según el catálogo). Dudas que decide la validación: qué rango deja `CorridorCollection.Add` en la región
(`datos.region_creada_por_add`), si `GetTargets` devuelve los objetivos de superficie antes de la primera reconstrucción
(`datos.camino_objetivos`) y si `Corridor.Rebuild()` funciona antes de confirmar la transacción que creó el corredor.

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| método | `CorridorCollection.Add(string corridorName, string baselineName, ObjectId alignmentId, ObjectId profileId, string baselineRegionName, ObjectId assemblyId)` → `ObjectId` (sobre `CivilDocument.CorridorCollection`) | 2027 | `crear_corredor` (`Escritura.CrearObjeto`, primer paso de `Crear`) | ejecutado en Civil 3D 2027 (1.11.0, 13/11/2026, pasos 5 y 9: creó `Corredor 1` y `Corredor 2`, cada uno con su línea base y una región de 0 a 831.3274, el rango completo de la línea base, según `datos.region_creada_por_add`; informe `informes/informe_validacion_111_20261113.md`); confirmado en el catálogo (consulta de la orquestadora, 13/11/2026). Otras sobrecargas confirmadas que **no se usan**: `Add(string corridorName)`, `Add(name, baselineName, alignmentId, profileId)` y dos con `featureLineId`; tampoco `CorridorCollection.RebuildAll()` |
| propiedad | `CivilDocument.CorridorCollection` (recorrido de `ObjectId`), `CivilDocument.AssemblyCollection` (`Count`, `Item[int]`/`Item[string]` → `ObjectId`, enumerador de `ObjectId`) | 2027 | `crear_corredor` (nombre libre, búsqueda del ensamblaje); ya los usan `listar_corredores` y `listar_ensamblajes` | ejecutado en Civil 3D 2027 (recorrido, validaciones 1.2.2 y 1.3.x; en `crear_corredor`, 1.11.0, 13/11/2026, pasos 3, 4, 5, 9, 11 y 12: búsqueda de `Ensamblaje 1` y nombre repetido `Corredor 1` rechazado); confirmado en el catálogo (consulta de la orquestadora, 13/11/2026) |
| método | `BaselineRegionCollection.Add(string regionName, ObjectId assemblyId, double startStation, double endStation)` → `BaselineRegion` | 2027 | `crear_corredor` solo como **respaldo**, si la línea base que deja `CorridorCollection.Add` no tiene región (aviso; `datos.region_anadida_aparte = true`) | existe en la DLL (1.2.1, reserva de `dividir_region`); confirmado en el catálogo (consulta de la orquestadora, 13/11/2026); por verificar en Civil 3D (nunca ejecutado: en 1.11.0, 13/11/2026, pasos 5 y 9, no hizo falta porque `CorridorCollection.Add` ya creó la región, `region_anadida_aparte = false`) |
| propiedad | `BaselineRegion.StartStation`, `.EndStation` (lectura y escritura), `.AssemblyId`, `.Name` | 2027 | `crear_corredor` (ajuste del rango de la región recién creada al `inicio`/`fin` pedidos, en el orden de `establecer_rango_region`; relectura ±0,01) | ejecutado en Civil 3D 2027 sobre regiones existentes (`establecer_rango_region`) y sobre regiones recién creadas por API (1.11.0, 13/11/2026, pasos 5 y 9: en `Corredor 2` el ajuste llevó `Tramo 1` de 0..831.3274 a 100..600, confirmado con `listar_regiones`) |
| propiedad | `BaselineRegion.AppliedAssemblySetting` (solo lectura) → `FrequencyAlongTangents`, `FrequencyAlongCurves`, `FrequencyAlongSpirals`, `FrequencyAlongProfileCurves` (lectura y escritura) | 2027 | `crear_corredor` (las cuatro con el valor de `frecuencia`, con `AplicarFrecuencias`/`EstadoFrecuencias` de `establecer_frecuencia`) | ejecutado en Civil 3D 2027 sobre regiones existentes (1.3.1) y sobre regiones recién creadas (1.11.0, 13/11/2026, pasos 5 y 9: las cuatro en 10 en `Corredor 1` y en 20 en `Corredor 2`, releídas con `listar_regiones`). No se usan `FrequencyAlongTargetCurves`, `CorridorAlongCurvesOption`, `AppliedAt*` ni `MODAlongCurves` (confirmados en el catálogo) |
| método | `BaselineRegion.GetTargets()` / `SetTargets(SubassemblyTargetInfoCollection)`, `SubassemblyTargetInfo.TargetIds` (set), `.TargetType` | 2027 | `crear_corredor` (la superficie en cada objetivo de tipo superficie, como `asignar_objetivos_superficie`; si no hay ninguno antes de reconstruir, se reconstruye y se vuelven a leer) | ejecutado en Civil 3D 2027 sobre corredores existentes (1.2.2 y 1.3.x) y sobre regiones recién creadas antes de la primera reconstrucción (1.11.0, 13/11/2026, pasos 5 y 9: `datos.camino_objetivos = "antes_de_reconstruir"`; la región tenía 6 objetivos: 2 de superficie `TargetDTM` de `DaylightBench`, asignados a `Terreno`, y 2 de elevación `Outside Elevation` y 2 de desplazamiento `Width` de `LaneSuperelevationAOR`, vacíos; `listar_objetivos` del paso 6 coincide) |
| método | `Corridor.Rebuild()` | 2027 | `crear_corredor` (una o dos veces dentro de la transacción que crea el corredor, antes de confirmarla) | `Rebuild()` ejecutado por `reconstruir_corredor` dentro de una transacción sobre un corredor existente, y ejecutado en Civil 3D 2027 sobre un corredor creado en la misma transacción (1.11.0, 13/11/2026, pasos 5 y 9: `reconstrucciones = 1`, `ms_reconstruccion` 136 y 57, `esta_desactualizado = false`) |
| propiedad | `Corridor.Baselines`, `Corridor.CorridorSurfaces`, `Corridor.IsOutOfDate`, `Corridor.RebuildAutomatic`, `Baseline.Name`, `Baseline.AlignmentId`, `Baseline.ProfileId` (solo lectura), `Baseline.BaselineRegions` | 2027 | `crear_corredor` (relectura y `estado_corredor`) | ejecutado en Civil 3D 2027 (`listar_corredores`, `estado_corredor`; en `crear_corredor`, 1.11.0, 13/11/2026, pasos 5, 6 y 9: línea base `BL Eje 1` en `Corredor 2`); confirmado en el catálogo (consulta de la orquestadora, 13/11/2026) |
| propiedad | `Corridor.StyleId`, `Corridor.StyleName` | 2027 | — | **no se usan**: el catálogo los da solo de escritura; `crear_corredor` no lee ni cambia el estilo del corredor (lo pone Civil 3D por defecto) |
| propiedad | `Entity.Layer` (AutoCAD) sobre el corredor | AutoCAD 2027 | `crear_corredor` (`datos.capa`) | ejecutado en Civil 3D 2027 sobre un corredor (1.11.0, 13/11/2026, pasos 5 y 9: `datos.capa = "0"`, el corredor queda en la capa `0`); en otros objetos, ya ejecutado |
| propiedad | `Assembly.Groups`, `AssemblyGroup.Name`, `AssemblyGroup.GetSubassemblyIds()`, `Subassembly.Name`, `Subassembly.Side` | 2027 | `crear_corredor` (`datos.subensamblajes`) | ejecutado en Civil 3D 2027 (`listar_ensamblajes`; en `crear_corredor`, 1.11.0, 13/11/2026, pasos 1, 5 y 9: `LaneSuperelevationAOR` y `DaylightBench` en `Derecha` e `Izquierda`) |
| propiedad | `Alignment.StartingStation`, `EndingStation`; `Profile.StartingStation`, `EndingStation`, `ProfileType` | 2027 | `crear_corredor` (tramo común del eje y la rasante; aviso si el perfil no es `FG`) | ejecutado en Civil 3D 2027 (1.8.0 a 1.10.0; en `crear_corredor`, 1.11.0, 13/11/2026, pasos 3, 4, 5, 9 y 12: tramo común de 0 a 831.3274 y errores del paso 4 con el texto esperado) |

## 1.12.0 (`crear_superficies_corredor`: superficies Top y Datum de un corredor con voladizo, contorno y reconstrucción): escrita sin compilar

**Validada el 14/11/2026** (`informes/informe_validacion_112_20261114.md`, con la 1.14.1 instalada, sobre
`PRUEBA_112.dwg`): pasos 0 a 9, 11 y 12 en OK, los decisivos 3, 5, 6, 7 y 8 incluidos. `Corredor 1 - Top` (`TopLinks`) y
`Corredor 1 - Datum` (`BottomLinks`) se crearon con el contorno `Extensión del corredor` y una reconstrucción de 9 ms
(paso 5). Las cuatro dudas quedan resueltas: `OverhangCorrectionType` tiene los valores `None`, `TopLinks` y
`BottomLinks` (pregunta 1); `IsBuild` sale `true` en las dos superficies (pregunta 3); `AddCorridorExtentsBoundary`
funciona **antes** de `Rebuild()` y el contorno queda `OutsideBoundary` (pregunta 4); y tras `Rebuild()` cada superficie
de corredor tiene su superficie del dibujo con el mismo nombre, con cotas y puntos (pregunta 5). Hallazgos: `_.UNDO 1`
**no** quitó las dos superficies (paso 10), pero entre la creación y el `_.UNDO 1` se ejecutó un `_.ZOOM` (paso 5), que
pudo ser lo deshecho: no es concluyente; `guardar_dibujo` guardó el dibujo sin Ctrl+S (paso 11, pregunta 7); lo que se
ve en pantalla tras el `_.ZOOM` no se evaluó (pregunta 8). Las tres `agregar_*_superficie_corredor` se ejecutaron por
primera vez en la validación 1.14.1 (sección 1.14.1).

Escrita el 13/11/2026 sin Civil 3D y **sin el catálogo en la sesión de desarrollo**: los miembros de esta sección los
confirmó en el catálogo de Civil 3D 2027 la **sesión orquestadora** el 13/11/2026, a petición de esta tarea («confirmado en
el catálogo (consulta de la orquestadora, 13/11/2026)»); los que ya usaba el plugin se reutilizan con el estado que
tenían. Decide la validación `herramientas-dev/VALIDACION_112.md`. Las tres herramientas `agregar_*_superficie_corredor`
usan varios de estos miembros pero **nunca se ejecutaron** en Civil 3D (`AUDITORIA_FLUJO_VIAL.md`), así que su estado
"existe en la DLL" de la 1.2.1 solo dice que el nombre existe. Que el plugin compile con las DLL reales (lo hace el
agente instalador) confirma además los nombres usados directamente, como `CorridorSurfaceBoundaryType.OutsideBoundary`.
**Dudas que decide la validación**: los valores reales de `OverhangCorrectionType` (`datos.valores_voladizo`; el plugin
busca `TopLinks` y `BottomLinks` por nombre y, si no están, da error con la lista sin crear nada), el valor por defecto de
`IsBuild` (solo se lee), si `AddCorridorExtentsBoundary` funciona antes de la primera reconstrucción y si
`Corridor.Rebuild()` deja cada superficie de corredor con su superficie del dibujo (`SurfaceId`).

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| método | `Corridor.GetLinkCodes()` → `string[]` | 2027 | `crear_superficies_corredor` (comprueba que el corredor tiene `Top` y `Datum` antes de crear nada, también al simular) | ejecutado en Civil 3D 2027 (informe 1.12.0, paso 5, 14/11/2026: `datos.codigos_corredor` dio 12 códigos, de `Base` a `Top`, con `Datum` y `Top`; informe `informes/informe_validacion_112_20261114.md`); confirmado en el catálogo (consulta de la orquestadora, 13/11/2026) |
| método | `CorridorSurfaceCollection.Add(string corridorSurfaceName)` → `CorridorSurface` (sobre `Corridor.CorridorSurfaces`) | 2027 | `crear_superficies_corredor` (una vez por superficie, en la transacción de escritura); ya la usaba `agregar_superficie_corredor` | ejecutado en Civil 3D 2027 (informe 1.12.0, pasos 5 y 6, 14/11/2026: creó `Corredor 1 - Top` y `Corredor 1 - Datum`, que salen en `listar_superficies` con `tipo_superficie: "Corridor"` y `esta_desactualizada: false`); existe en la DLL (1.2.1); confirmado en el catálogo (consulta de la orquestadora, 13/11/2026). No se usa `Add(string, ObjectId styleId)`: la superficie toma el estilo por defecto |
| método | `CorridorSurface.AddLinkCode(string codeName, bool addAsBreakLine)` con `true` | 2027 | `crear_superficies_corredor` (`Top` en la Top y `Datum` en la Datum, con la grafía de `GetLinkCodes`) | ejecutado en Civil 3D 2027 (informe 1.12.0, pasos 5 y 6, 14/11/2026: `Top` en la Top y `Datum` en la Datum; en (1150, 2000) la Top da 103.75 y la Datum 103.3, 0,45 m por debajo); existe en la DLL (1.2.1); confirmado en el catálogo (consulta de la orquestadora, 13/11/2026) |
| método | `CorridorSurface.LinkCodes()` → `string[]`, `CorridorSurface.IsLinkCodeAsBreakLine(string)` → `bool` | 2027 | `crear_superficies_corredor` (relectura: `top_codigos_enlace`, `top_codigos_rotura`...); `estado_corredor` (campo nuevo `codigos_enlace_rotura`) | ejecutados en Civil 3D 2027 (informe 1.12.0, paso 5, 14/11/2026: el informe los da por verificados y la verificación de la creación pasó sin error ni avisos, lo que exige `codigos_enlace_rotura` distinto de `null`; el informe no copia los valores de `top_codigos_rotura`). `LinkCodes()` también en `estado_corredor` (informe 1.14.1, paso 12: `["Datum", "Top"]`). `LinkCodes()` existe en la DLL (1.2.1); los dos confirmados en el catálogo (consulta de la orquestadora, 13/11/2026). `IsLinkCodeAsBreakLine` se llama por reflexión (`Api.IntentarInvocar`): si no existiera, `codigos_enlace_rotura` sale `null` y la verificación de `crear_superficies_corredor` falla diciendo el campo |
| propiedad | `CorridorSurface.OverhangCorrection` (`OverhangCorrectionType`, lectura y escritura) | 2027 | `crear_superficies_corredor` (escritura directa con el valor resuelto por nombre); `estado_corredor` (campo nuevo `correccion_voladizo`, lectura por reflexión) | ejecutado en Civil 3D 2027 (informe 1.12.0, paso 5 y pregunta 1, 14/11/2026: escrito `TopLinks` en la Top y `BottomLinks` en la Datum, y releído igual en `estado_corredor`, campo `correccion_voladizo`); confirmado en el catálogo (consulta de la orquestadora, 13/11/2026) |
| enumerado | `OverhangCorrectionType`: valores `TopLinks` (superficie Top, vínculos superiores) y `BottomLinks` (superficie Datum, vínculos inferiores), buscados por nombre con `Enum.GetNames` | 2027 | `crear_superficies_corredor` (`datos.valores_voladizo` devuelve la lista real) | **ejecutado en Civil 3D 2027** (informe 1.12.0, paso 5 y pregunta 1, 14/11/2026): `datos.valores_voladizo` = `["None", "TopLinks", "BottomLinks"]`, así que existen los dos que busca el plugin (ya en la simulación del paso 3: `top_voladizo: "TopLinks"`, `datum_voladizo: "BottomLinks"`). El tipo estaba confirmado en el catálogo (consulta de la orquestadora, 13/11/2026), sus valores no. El código no escribe el valor literal (si no existiera, el plugin no compilaría) |
| propiedad | `CorridorSurface.IsBuild` (lectura y escritura en el catálogo) | 2027 | `crear_superficies_corredor` (**solo se lee**: aviso si es `false`; `datos.top.construir`); `estado_corredor` (campo nuevo `construir`) | ejecutado en Civil 3D 2027 (informe 1.12.0, pregunta 3, 14/11/2026: `true` en `datos.top.construir`, `datos.datum.construir` y `estado_corredor`, sin aviso): en una superficie nueva vale `true` por defecto, así que no hace falta la 1.12.1. Qué significa exactamente sigue sin descripción en el catálogo (consulta de la orquestadora, 13/11/2026). Se lee por reflexión |
| propiedad | `CorridorSurface.Name`, `CorridorSurface.SurfaceId` (solo lectura), `CorridorSurface.Boundaries` | 2027 | `crear_superficies_corredor` (relectura, nombres ocupados y `datos.top.superficie_dibujo`) | ejecutado en Civil 3D 2027 (`listar_superficies`, `estado_corredor`, sobre corredores sin superficies o con superficies hechas a mano); confirmado en el catálogo (consulta de la orquestadora, 13/11/2026); sobre una superficie recién creada por API, ejecutado (informe 1.12.0, pregunta 5, 14/11/2026: `datos.top.superficie_dibujo = "Corredor 1 - Top"` y `datos.datum.superficie_dibujo = "Corredor 1 - Datum"`; en el paso 8 rechazó repetir `Corredor 1 - Top`) |
| método | `CorridorSurfaceBoundaryCollection.AddCorridorExtentsBoundary(string boundaryName)` → `CorridorSurfaceBoundary`, `BoundaryNames()` → `string[]` | 2027 | `crear_superficies_corredor` (contorno "Extensión del corredor" en cada superficie, antes de reconstruir); ya los usaba `agregar_contorno_superficie_corredor` | ejecutado en Civil 3D 2027 (informe 1.12.0, paso 5 y pregunta 4, 14/11/2026: contorno `Extensión del corredor` en las dos superficies, añadido **antes** de `Rebuild()`, sin avisos); existe en la DLL (1.2.1); confirmado en el catálogo (consulta de la orquestadora, 13/11/2026) |
| propiedad | `CorridorSurfaceBoundary.Name` (lectura, heredada de `CorridorSurfaceBaseMask`), `.BoundaryType` (`CorridorSurfaceBoundaryType`, lectura y escritura), `.IsCorridorExtents` (solo lectura); valor `CorridorSurfaceBoundaryType.OutsideBoundary` | 2027 | `crear_superficies_corredor` (pone `OutsideBoundary` si el contorno no lo trae; aviso si no queda así; `datos.top.tipo_contorno` y `contorno_es_extension`) | `Name`, `BoundaryType` e `IsCorridorExtents` confirmados en el catálogo (consulta de la orquestadora, 13/11/2026); `OutsideBoundary` no está en el catálogo, pero el plugin ya lo usa escrito tal cual en `agregar_contorno_superficie_corredor` y compila con las DLL reales. Ejecutados en Civil 3D 2027 (informe 1.12.0, pregunta 4, 14/11/2026: `tipo_contorno: "OutsideBoundary"`, `contorno_es_extension: true`, sin aviso; el nombre `Extensión del corredor` sale en `estado_corredor`, informe 1.14.1, paso 2) |
| método | `Corridor.Rebuild()` después de añadir superficies, dentro de la misma transacción | 2027 | `crear_superficies_corredor` (una reconstrucción; `datos.ms_reconstruccion`) | ejecutado en Civil 3D 2027 dentro de la transacción que crea el corredor (1.11.0, 13/11/2026) y con superficies de corredor nuevas (informe 1.12.0, pasos 5 y 6, 14/11/2026: `reconstrucciones: 1`, `ms_reconstruccion: 9`; las dos superficies con `esta_desactualizada: false`, 587 puntos la Top y 756 la Datum) |
| propiedad | `CivilDocument.GetSurfaceIds()`, `Surface.Name` | 2027 | `crear_superficies_corredor` (nombres ocupados por superficies del dibujo) | ejecutado en Civil 3D 2027 (`listar_superficies`; en `crear_superficies_corredor`, informe 1.12.0, pasos 4c y 4d, 14/11/2026: rechazó `Terreno` como `nombre_top` y como `nombre_datum`) |
| — | `CorridorSurface.Description`, `SurfaceStyleId`, `Masks`, `CorridorId`, `SetLinkCodeAsBreakLine`, `RemoveLinkCode`, `AddFeatureLineCode`; obsoletos `IsDraw`, `SectionStyleId`, `FeatureLineCodeIsBreak` | 2027 | — | **no se usan** en `crear_superficies_corredor` (su bloque `estado_corredor` sigue leyendo `PointCodes()` y `FeatureLineCodes()` como antes; confirmados en el catálogo, consulta de la orquestadora, 13/11/2026; los tres últimos, obsoletos) |

## 1.13.0 (`crear_secciones`: grupo de líneas de muestreo, fuentes muestreadas y vistas de sección en cuadrícula): escrita sin compilar

**Validada el 14/11/2026** (`informes/informe_validacion_113_20261114.md`, con la 1.14.1 instalada, sobre
`PRUEBA_112.dwg`; el segundo grupo, en `informes/informe_validacion_1142_20261114.md` con la 1.15.0): pasos 0 a 8, 11 y
12 en OK, los decisivos 3, 5, 6 y 7 incluidos; el decisivo 9 (segundo grupo `Muestreo 100`) **falló** con `Sample line
name should not duplicate.` y el 10 no se pudo evaluar, porque ese grupo no llegó a crearse. `Eje 1 - Muestreo` se creó
con 43 líneas de 0 a 831.3274 y 43 vistas en 9 columnas de 5 filas desde (1660, 2000), con las cinco fuentes muestreadas
(pasos 3 y 5). Las dudas quedan así: las secciones **sí** se crean en la misma transacción (`lineas_sin_secciones: 0`, 5
secciones por línea, pregunta 2); `GeometricExtents` da el tamaño real de cada vista nueva (`extensiones_leidas: 43`,
`solapes: 0`, pregunta 3); `SectionView.Create` deja las vistas como **individuales**, fuera de cualquier grupo de
vistas (pregunta 4); y lo que quita `_.UNDO 1` sigue sin probarse. El fallo del paso 9 lo corrigió la 1.14.2 (sección
1.14.2): con el prefijo del grupo, `Muestreo 100` se creó con 10 líneas de 10 m a la izquierda y 25 m a la derecha y el
estilo `Land Desktop Sections` (informe 1.14.2, paso 6), lo que responde a las preguntas 6 y 7.

Escrita el 13/11/2026 sin Civil 3D y **sin el catálogo en la sesión de desarrollo**: los miembros nuevos de esta sección
los confirmó en el catálogo de Civil 3D 2027 (`catalogo_c3d2027.sqlite` de la memoria técnica) la **sesión orquestadora**
el 13/11/2026, a petición de esta tarea; los que ya usaba el plugin se reutilizan con el estado que tenían. Decide la
validación `herramientas-dev/VALIDACION_113.md`. **Vía elegida**: en una transacción, `SampleLineGroup.Create`,
`GetSectionSources()` + `IsSampled` con el grupo abierto para escritura, una `SampleLine.Create` con dos puntos por
progresiva y una `SectionView.Create` por línea colocada por el plugin. **Alternativa no usada**:
`SectionViewGroupCollection.Add(Point3d, inicio, fin, SectionViewGroupCreationRangeOptions,
SectionViewGroupCreationPlacementOptions, SectionDisplayOptionCollection, estilo, bandas)` (confirmada en el catálogo):
recibe estilo y conjunto de bandas, pero con `UseDraftPlacement()` la cuadrícula la manda el estilo de grupo del dibujo y
el catálogo no da cómo fijar las filas por columna (el plugin no modifica estilos). Dudas que decide la validación: si las
secciones se crean dentro de la misma transacción al marcar las fuentes antes de crear las líneas (`datos.lineas[].secciones`,
`lineas_sin_secciones`), si `Entity.GeometricExtents` de una vista recién creada da su tamaño real
(`datos.extensiones_leidas`), en qué grupo de vistas deja `SectionView.Create` cada vista (`datos.grupos_vistas`) y si
`_.UNDO 1` quita el grupo, las líneas y las vistas.

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| método | `SampleLineGroup.Create(string groupName, ObjectId alignmentId)` (estático) → `ObjectId` | 2027 | `crear_secciones` (`Escritura.CrearObjeto`, primer paso de `Crear`) | ejecutado en Civil 3D 2027 (informe 1.13.0, pasos 5 y 8, 14/11/2026: `Eje 1 - Muestreo` en `Eje 1`, releído con `listar_lineas_muestreo`; también `Muestreo 100`, informe 1.14.2, paso 6; informe `informes/informe_validacion_113_20261114.md`); confirmado en el catálogo (consulta de la orquestadora, 13/11/2026) |
| método | `SampleLineGroup.GetSectionSources()` → `SectionSourceCollection` (enumerable) con el grupo **recién creado** y abierto para escritura | 2027 | `crear_secciones` (elección de fuentes en `Crear`, relectura en `Despues`) | existe en la DLL (1.2.1; `listar_lineas_muestreo` con `fuentes=true`, que exige el grupo abierto para escritura); sobre un grupo nuevo, ejecutado en Civil 3D 2027 (informe 1.13.0, paso 5 y pregunta 1, 14/11/2026: `datos.fuentes` dio las cinco fuentes del dibujo, `Terreno`, `Terreno 2`, `Corredor 1`, `Corredor 1 - Top` y `Corredor 1 - Datum`, las mismas que `fuentes_previstas` en otro orden) |
| propiedad | `SectionSource.IsSampled` (lectura y escritura), `SourceId`, `SourceName`, `SourceType` (`SectionSourceType`: el catálogo no da sus valores; se informa con `ToString()` y la clase se decide por el tipo del objeto de `SourceId`) | 2027 | `crear_secciones` (`datos.fuentes`) | ejecutado en Civil 3D 2027 (informe 1.13.0, pasos 5 y 8 y pregunta 1, 14/11/2026): `IsSampled` escrito por API quedó `true` en las cinco fuentes, también en `listar_lineas_muestreo`. **Textos de `SourceType`** (`datos.fuentes[].tipo`): `TinSurface` (`Terreno` y `Terreno 2`), `Corridor` (`Corredor 1`) y `CorridorSurface` (`Corredor 1 - Top` y `Corredor 1 - Datum`). `SourceId` de una superficie de corredor abre su superficie TIN del dibujo (sección 1.14.2). Confirmado en el catálogo (consulta de la orquestadora, 13/11/2026) |
| método | `SampleLine.Create(string sampleLineName, ObjectId sampleLineGroupId, Point2dCollection points)` (estático) → `ObjectId` | 2027 | `crear_secciones` (una por progresiva, con los dos extremos) | ejecutado en Civil 3D 2027 (informe 1.13.0, paso 5, 14/11/2026: 43 líneas de dos puntos, de `0+000.00` a `0+831.33`); con un nombre que ya existe en el dibujo lanza `Sample line name should not duplicate.` (paso 9; sección 1.14.2). Confirmado en el catálogo (consulta de la orquestadora, 13/11/2026). No se usa la sobrecarga `Create(string, ObjectId, double station)` (el ancho lo pondría Civil 3D) |
| constructor | `Point2dCollection()`, `Point2dCollection.Add(Point2d)` (AutoCAD) | AutoCAD 2027 | `crear_secciones` (vértices de cada línea) | ejecutado en Civil 3D 2027 (informe 1.13.0, paso 5, 14/11/2026: los dos extremos de cada una de las 43 líneas); confirmado en el catálogo (consulta de la orquestadora, 13/11/2026) |
| método | `Alignment.PointLocation(pk, desplazamiento, ref x, ref y)` con desplazamiento negativo a la izquierda y positivo a la derecha | 2027 | `crear_secciones` (extremos de cada línea a −`ancho_izquierdo` y +`ancho_derecho`) | ejecutado en Civil 3D 2027 (1.2.2, `pk_a_punto`). **Signo confirmado: izquierda negativa.** El paso 9 de VALIDACION_113 falló antes de crear las líneas (nombre repetido), pero `Muestreo 100` se creó después con 10 m a la izquierda y 25 m a la derecha, como se pidió (informe 1.14.2, paso 6, 14/11/2026), y en las secciones los puntos de la izquierda salen con X negativa (informe 1.14.3, pregunta 2) |
| propiedad | `SampleLine.Station`, `SampleLine.Name`, `SampleLine.Number`, `SampleLine.GetSectionIds()`, `SampleLine.GetSectionViewIds()`, `SampleLineGroup.Name`, `SampleLineGroup.GetSampleLineIds()` | 2027 | `crear_secciones` (relectura: progresivas, nombres, secciones y vistas de cada línea) | `Station` y `GetSampleLineIds` ejecutados en Civil 3D 2027 (`listar_lineas_muestreo`); `Name`, `GetSectionIds()`, `GetSectionViewIds()` y `SampleLineGroup.Name`, ejecutados en `crear_secciones` (informe 1.13.0, paso 5 y pregunta 2, 14/11/2026: nombres `0+000.00` a `0+831.33`, 5 secciones y una vista por línea, `numero_vistas: 43`); `Number`, por verificar (se lee sin bloquear si falla y el informe no copia su valor). Confirmados en el catálogo (consulta de la orquestadora, 13/11/2026) |
| propiedad | `SampleLine.Vertices` → `SampleLineVertexCollection` de `SampleLineVertex` (`Location` Point3d, `OffsetIndex`, `Side` `SampleLineVertexSideType` sin valores en el catálogo); `Alignment.StationOffset(x, y, ref pk, ref desplazamiento)` | 2027 | `crear_secciones` (anchos izquierdo y derecho releídos: el mayor desplazamiento de los vértices a cada lado) | `StationOffset` ejecutado (1.2.2, `punto_a_pk`); `Vertices` ejecutado en Civil 3D 2027 (informe 1.13.0, paso 5, 14/11/2026: anchos releídos 30 / 30; informe 1.14.2, paso 6: 10 / 25 en `Muestreo 100`); confirmado en el catálogo (consulta de la orquestadora, 13/11/2026). Los valores de `SampleLineVertexSideType` no salen en los informes |
| propiedad | `Section.SourceName`, `Section.SourceId` (solo lectura; lo que devuelve `SampleLine.GetSectionIds()`) | 2027 | `crear_secciones` (`datos.lineas[].secciones`: de qué fuente es cada sección) | ejecutado en Civil 3D 2027 (informe 1.13.0, pregunta 2, 14/11/2026): `SourceName` da `Terreno`, `Terreno 2`, `Corredor 1`, `Corredor 1 Corredor 1 - Top` y `Corredor 1 Corredor 1 - Datum`, o sea `"<corredor> <superficie>"` en las superficies de corredor; el `SourceId` de esas secciones **no** es la superficie TIN del dibujo (informe 1.14.0, paso 6). Detalle y vía que funciona (`SampleLine.GetSectionId`) en la sección 1.14.2. Confirmado en el catálogo (consulta de la orquestadora, 13/11/2026) |
| método | `SectionView.Create(string name, ObjectId sampleLineId, Point3d location)` (estático) → `ObjectId` (única sobrecarga: sin estilo ni bandas) | 2027 | `crear_secciones` (una vista por línea, en la posición que calcula `ArbaMcp.Nucleo.CuadriculaVistas`) | ejecutado en Civil 3D 2027 (informe 1.13.0, pasos 5 y 6, 14/11/2026: 43 vistas, una por línea, en 9 columnas de 5 filas, sin solapes; informe 1.14.2, paso 6: 10 vistas de `Muestreo 100`); confirmado en el catálogo (consulta de la orquestadora, 13/11/2026) |
| propiedad | `SectionView.StyleId` (propio, solo escritura); `Autodesk.Civil.DatabaseServices.Entity.StyleId`/`StyleName` heredados (lectura y escritura); `SectionView.Name`; `Graph.Location` (Point3d, lectura y escritura); `SectionView.SampleLineId`; `SectionView.OffsetLeft`/`OffsetRight` (no se usan) | 2027 | `crear_secciones` (estilo pedido tras crear; relectura del estilo con `((Entity)vista).StyleId` + `DBObject.Name`, del nombre y del punto) | ejecutado en Civil 3D 2027 (informe 1.13.0, pasos 5 y 6, 14/11/2026: estilo releído `Road Section`, el de la configuración, y posiciones de `vistas_colocadas` sin solapes; informe 1.14.2, pasos 5b y 6: el estilo pedido `Land Desktop Sections` se aplicó); confirmado en el catálogo (consulta de la orquestadora, 13/11/2026). `OffsetLeft`/`OffsetRight` siguen sin usarse |
| propiedad | `Entity.GeometricExtents` (AutoCAD) sobre una `SectionView` recién creada en la misma transacción | AutoCAD 2027 | `crear_secciones` (tamaño real de cada vista para colocar la siguiente; solapes en la relectura) | ejecutado sobre alineamientos y superficies (1.9.0) y sobre vistas de sección recién creadas en la misma transacción (informe 1.13.0, pregunta 3, 14/11/2026: `extensiones_leidas: 43`, `solapes: 0`, vistas de 60 × 60 y la última de 60 × 50) |
| propiedad | `StylesRoot.SectionViewStyles` → `SectionViewStyleCollection` (`Contains(string)`, indexador por nombre → `ObjectId`, enumerador de `ObjectId`) | 2027 | `crear_secciones` (`estilo_vista`; error con la lista leída con `DBObject.Name`) | ejecutado en Civil 3D 2027 (informe 1.13.0, paso 4.8, 14/11/2026: el error listó `Land Desktop Sections` y `Road Section`; informe 1.14.2, paso 5b: el estilo pedido se encontró por nombre); confirmado en el catálogo (consulta de la orquestadora, 13/11/2026) |
| propiedad | `SettingsSectionView.Styles.SectionViewStyleId` (`PropertyObjectId.Value`) vía `CivilDocument.Settings.GetSettings<SettingsSectionView>()` | 2027 | `crear_secciones` (nombre del estilo por defecto en la respuesta; sin `estilo_vista` no se toca el estilo de las vistas) | ejecutado en Civil 3D 2027 (informe 1.13.0, pasos 3 y 5, 14/11/2026: estilo por defecto `Road Section`); confirmado en el catálogo (consulta de la orquestadora, 13/11/2026) |
| propiedad | `SampleLineGroup.SectionViewGroups` → `SectionViewGroupCollection` (`Count`, enumerador de `SectionViewGroup`); `SampleLineGroup.IndividualSectionViewGroup`; `SectionViewGroup.Name`, `GetSectionViewIds()` | 2027 | `crear_secciones` (`datos.grupos_vistas`: dónde quedan las vistas de `SectionView.Create`) | `SectionViewGroups` (`Count`, enumerador) e `IndividualSectionViewGroup.GetSectionViewIds()` ejecutados en Civil 3D 2027 (informe 1.13.0, pregunta 4, 14/11/2026: `grupos_vistas` = `{"numero": 0, "grupos": [], "individuales": 43}`: `SectionView.Create` no mete las vistas en ningún grupo de vistas); `SectionViewGroup.Name` y `GetSectionViewIds()` de un grupo, por verificar (no había ninguno que recorrer). Confirmado en el catálogo (consulta de la orquestadora, 13/11/2026) |
| propiedad | `Alignment.GetSampleLineGroupIds()`, `CivilDocument.GetSurfaceIds()`, `CivilDocument.CorridorCollection`, `Baseline.AlignmentId`, `Corridor.CorridorSurfaces` → `CorridorSurface.SurfaceId` | 2027 | `crear_secciones` (nombre libre del grupo; fuentes previstas en la simulación: superficies del dibujo y corredores con línea base en el eje) | ejecutado en Civil 3D 2027 (`listar_lineas_muestreo`, `listar_superficies`, `listar_corredores`, `crear_corredor`) |

## 1.14.0 (`calcular_volumenes`: superficie de volumen TIN terreno-Datum con factores y tabla por progresivas): escrita sin compilar

**Validada el 14/11/2026** (`informes/informe_validacion_114_20261114.md`, con la 1.14.1 instalada, sobre
`PRUEBA_112.dwg`; la tabla por progresivas, en `informes/informe_validacion_1143_20261114.md` con la 1.15.1): la
superficie de volumen funcionó a la primera y la tabla necesitó dos correcciones. Pasos 0 a 7, 9 a 11 y 13 en OK (en el
decisivo 6, la superficie); el decisivo 8 quedó parcial y la tabla salió vacía (`falta: "falta la sección de 'Corredor
1 - Datum'"` en todas las filas, paso 6) porque `Section.SourceName` de una superficie de corredor es `"Corredor 1
Corredor 1 - Datum"`: lo corrigió la 1.14.2 (sección 1.14.2) y, al aparecer el supuesto de ejes, la 1.14.3 (sección
1.14.3), validada con la tabla con números (informe 1.14.3, paso 4). Las dudas quedan resueltas: `SectionPoint.Location`
da X = desplazamiento (negativo a la izquierda) e Y = cota (informe 1.14.3, pregunta 2); `UnadjustedNetVolume` es
**relleno − corte** (`convencion_neto_civil3d: "relleno_menos_corte"`), mientras el plugin da `neto` = corte − relleno
(pregunta 1); los volúmenes ajustados son exactamente sin ajustar × factor, sin aviso (pregunta 2); y `_.UNDO 1` **no**
quita la superficie de volumen (paso 12: `Volumen sin factores` siguió en `listar_superficies`), como la TIN de la
1.7.0. En el flujo completo del 14/11/2026 (`informes/informe_validacion_flujo_completo_20261114.md`, paso 11) dio corte
7211.3428 y relleno 29907.859 sin factores, y en la evaluación automática de ese día (tarea 8, con la 1.15.0) corte
7420.8346 y relleno 32065.2314; el cálculo manual de esa tarea no se hizo.

Escrita el 13/11/2026 sin Civil 3D y **sin el catálogo en la sesión de desarrollo**: los miembros nuevos de esta sección
los confirmó en el catálogo de Civil 3D 2027 la **sesión orquestadora** el 13/11/2026, a petición de esta tarea
(«confirmado en el catálogo (consulta de la orquestadora, 13/11/2026); por verificar en Civil 3D»); los que ya usaba el
plugin se reutilizan con el estado que tenían. Decide la validación `herramientas-dev/VALIDACION_114.md`. **Vía
elegida**: totales con una superficie de volumen TIN (`TinVolumeSurface.Create`, `CutFactor`, `FillFactor`,
`Rebuild`, `GetVolumeProperties`) y tabla por progresivas **calculada por el plugin** leyendo las secciones que ya tiene
el grupo de líneas de muestreo (`Section.SectionPoints`) con el método de las áreas medias (`ArbaMcp.Nucleo.Volumenes`);
solo lectura, sin `ejecutar_comando`. **Dudas que decide la validación**: que `SectionPoint.Location` dé X =
desplazamiento e Y = cota (el catálogo no lo dice: el plugin lo comprueba con los desplazamientos y cotas de la sección y
con la cota del terreno en el eje frente a `FindElevationAtXY`; si no cuadra, `tabla_progresivas.numeros` sale `false`),
el signo de `UnadjustedNetVolume` (`datos.convencion_neto_civil3d`), que `AdjustedCutVolume`/`AdjustedFillVolume` sean
sin ajustar × factor (si no, aviso) y si `_.UNDO 1` quita la superficie de volumen (la TIN de la 1.7.0 no se quitaba).

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| método estático | `TinVolumeSurface.Create(string surfaceName, ObjectId baseSurfaceId, ObjectId comparisonSurfaceId)` y `Create(string, ObjectId, ObjectId, ObjectId styleId)` → `ObjectId` | 2027 | `calcular_volumenes` (`Escritura.CrearObjeto`; la de cuatro argumentos solo si se pasa `estilo`) | la de tres argumentos, ejecutada en Civil 3D 2027 (informe 1.14.0, pasos 6 y 11, 14/11/2026: `Corredor 1 - Volumen` y `Volumen sin factores`, `tipo: "TinVolume"`; informe 1.14.3, paso 4: `Volumen 1143`; informe `informes/informe_validacion_114_20261114.md`); la de cuatro (con `estilo`), por verificar (el paso 5.7 solo probó el error de un estilo que no existe). Confirmado en el catálogo (consulta de la orquestadora, 13/11/2026) |
| propiedad | `TinVolumeSurface.CutFactor`, `TinVolumeSurface.FillFactor` (double, lectura y escritura) | 2027 | `calcular_volumenes` (`factor_esponjamiento` → `CutFactor`, `factor_compactacion` → `FillFactor`; releídos en `despues.factor_corte`/`factor_relleno`) | ejecutado en Civil 3D 2027 (informe 1.14.0, pasos 6 y 11, 14/11/2026: releídos `1.25`/`1.1` y `1`/`1`); confirmado en el catálogo (consulta de la orquestadora, 13/11/2026) |
| método | `Surface.Rebuild()` sobre una `TinVolumeSurface` recién creada (heredado de `Surface`) | 2027 | `calcular_volumenes` (tras poner los factores, en la transacción de creación) | `Rebuild()` ejecutado en Civil 3D 2027 sobre TIN (1.7.0) y sobre una superficie de volumen recién creada (informe 1.14.0, pasos 6 y 7, 14/11/2026: 1516 triángulos y `esta_desactualizada: false`); confirmado en el catálogo que se hereda (consulta de la orquestadora, 13/11/2026) |
| método | `TinVolumeSurface.GetVolumeProperties()` → `VolumeSurfaceProperties` (solo lectura): `UnadjustedCutVolume`, `UnadjustedFillVolume`, `UnadjustedNetVolume`, `AdjustedCutVolume`, `AdjustedFillVolume`, `AdjustedNetVolume`, `CutFactor`, `FillFactor`, `BaseSurface` y `ComparisonSurface` (`ObjectId`) | 2027 | `calcular_volumenes` (`datos.civil3d`, `sin_ajustar`, `corte`/`relleno`/`neto`, comprobación de base y comparación) | ejecutado en Civil 3D 2027 (informe 1.14.0, paso 6 y preguntas 1 y 2, 14/11/2026): sin ajustar, 7211.3428 de corte y 29907.859 de relleno; ajustados, 9014.1785 y 32898.6449 con factores 1.25 y 1.1, exactamente sin ajustar × factor (sin aviso). **Signo del neto**: `UnadjustedNetVolume` = 22696.5162 y `AdjustedNetVolume` = 23884.4664, positivos con más relleno que corte, o sea **relleno − corte** (`convencion_neto_civil3d: "relleno_menos_corte"`); el plugin da `neto` = corte − relleno (−23884.4664). `BaseSurface` y `ComparisonSurface` cuadraron (`superficie_base: "Terreno"`, `superficie_comparacion: "Corredor 1 - Datum"`). Confirmado en el catálogo (consulta de la orquestadora, 13/11/2026) |
| método | `TinVolumeSurface.GetTinProperties()` → `TinSurfaceProperties.NumberOfTriangles` | 2027 | `calcular_volumenes` (`datos.triangulos`; aviso si es 0) | ejecutado en Civil 3D 2027 sobre la superficie de volumen (informe 1.14.0, paso 6, 14/11/2026: `triangulos: 1516`); en `TinSurface`, ejecutado (1.7.0); confirmado en el catálogo (consulta de la orquestadora, 13/11/2026) |
| propiedad | `Surface.GetGeneralProperties()`, `Entity.StyleName`, `Surface.IsOutOfDate` sobre la superficie de volumen y las de base y comparación | 2027 | `calcular_volumenes` (`datos.extension`, `estilo`, avisos de superficies desactualizadas) | ejecutados en Civil 3D 2027 sobre TIN (1.7.0, 1.2.2) y sobre la superficie de volumen (informe 1.14.0, pasos 6 y 7, 14/11/2026: `estilo: "Contours 5m and 25m (Background)"`, el de la configuración, y `esta_desactualizada: false`). `GetGeneralProperties` no dio el aviso «No se pudo leer la extensión…» (informe 1.14.0, paso 11, `avisos: null`; informe 1.14.3, paso 4), aunque los informes no copian `datos.extension` |
| propiedad | `Section.SectionPoints` → `SectionPointCollection` (`Count`, `Item[int]` → `SectionPoint`); `SectionPoint.Location` (`Point3d`) | 2027 | `calcular_volumenes` (puntos de las secciones del terreno y del Datum de cada línea) | ejecutado en Civil 3D 2027 (informe 1.14.3, paso 4 y preguntas 1 y 2, 14/11/2026: 3 puntos en la sección del terreno y 9 en la de la Datum de la línea `0+000.00`, de X = −30 a X = 30). **Supuesto confirmado**: X = desplazamiento (negativo a la izquierda), Y = cota (`supuesto_ejes.comprobado: true`; `cotas_comparadas` con diferencia 0). Confirmado en el catálogo (consulta de la orquestadora, 13/11/2026); `SectionPoint.SegmentTo` existe y no se usa |
| propiedad | `Section.LeftOffset`, `Section.RightOffset`, `Section.MaximumElevation`, `Section.MinmumElevation` (sic, con la errata del catálogo) | 2027 | `calcular_volumenes` (comprobación del supuesto de ejes: cada punto dentro de los desplazamientos y cotas de su sección, ±0,01) | ejecutados en Civil 3D 2027 (informe 1.14.3, pregunta 1, 14/11/2026). `LeftOffset` viene **con signo** (−30 en el terreno). En la sección del terreno coinciden con sus puntos (−30 / 30 y cotas 99.4 / 100.6); en la de una superficie de corredor **no** (−3.9 / 3.6 y 99.478 / 100.078, con puntos de −30 a 30 y uno en Y = 100.7066): desde la 1.14.3 solo son diagnóstico (sección 1.14.3). Confirmado en el catálogo (consulta de la orquestadora, 13/11/2026) |
| propiedad | `Section.SourceId`, `Section.SourceName` (lo que devuelve `SampleLine.GetSectionIds()`), `SampleLine.Station`, `SampleLine.Name`, `SampleLineGroup.GetSampleLineIds()`, `Alignment.GetSampleLineGroupIds()`, `Baseline.AlignmentId` | 2027 | `calcular_volumenes` (qué sección es del terreno y cuál del Datum; grupo del eje del corredor) | con los estados de la sección 1.13.0 (`crear_secciones`, ejecutados el 14/11/2026); `Station`, `GetSampleLineIds` y `GetSampleLineGroupIds` ejecutados (`listar_lineas_muestreo`). En `calcular_volumenes`, `SourceName` y `SourceId` no sirvieron para reconocer la sección de la Datum (informe 1.14.0, paso 6); desde la 1.14.2 se usa `SampleLine.GetSectionId` (sección 1.14.2) |
| método | `Alignment.PointLocation(pk, 0, ref x, ref y)` + `Surface.FindElevationAtXY(x, y)` | 2027 | `calcular_volumenes` (cota del terreno en el eje para comprobar la sección del terreno de la primera línea) | ejecutados en Civil 3D 2027 (1.2.2, `pk_a_punto` y `cota_superficie`); dentro de `calcular_volumenes`, ejecutados (informe 1.14.3, pregunta 2, 14/11/2026: cota del terreno en el eje de la línea `0+000.00`, 100, igual que la sección, diferencia 0) |
| propiedad | `Corridor.CorridorSurfaces` → `CorridorSurface.Name`, `SurfaceId`, `LinkCodes()`; `CivilDocument.GetSurfaceIds()`, `CivilDocument.CorridorCollection`, `Corridor.IsOutOfDate`, `Corridor.Baselines` | 2027 | `calcular_volumenes` (elección del Datum por nombre o por el código `Datum`, nombres ocupados, aviso de corredor desactualizado) | con los estados de las secciones 1.12.0 y 1.13.0 (ejecutados el 14/11/2026); en `calcular_volumenes`, el paso 5.6 del informe 1.14.0 rechazó `Terreno` como Datum («no la genera ningún corredor») |
| propiedad | `StylesRoot.SurfaceStyles` (`Contains`, indexador) + `DBObject.Name` | 2027 | `calcular_volumenes` (`estilo`; error con la lista) | ejecutado en Civil 3D 2027 (1.10.1, `crear_superficie_tin`; en `calcular_volumenes`, informe 1.14.0, paso 5.7, 14/11/2026: el error listó los 14 estilos de superficie); con `TinVolumeSurface.Create` de cuatro argumentos, por verificar |
| — | `Section.Station`, `Section.CorridorSurfaceId`, `LeftSwathWidth`, `RightSwathWidth`, `UpdateMode`, `SourceType`, `SampleLineId` | 2027 | — | **no se usan** (confirmados en el catálogo, consulta de la orquestadora, 13/11/2026). `CorridorSurfaceId` no se usa para reconocer la sección del Datum para no confundirla con la de un corredor; basta `SourceId`/`SourceName`. **No existe** `Section.GetElevationAt` |

**Vía alternativa, no usada (propuesta para una 1.14.x): listas de materiales de la API.** Según el catálogo (consulta de
la orquestadora, 13/11/2026) la API está completa: `SampleLineGroup.MaterialLists` → `QTOMaterialListCollection.Add(string)`
→ `QTOMaterialList.Add(string)` → `QTOMaterial` (`QuantityType` de tipo `MaterialQuantityType`; `Add(ObjectId surfaceId)` →
`QTOMaterialItem` con `Condition` de tipo `MaterialConditionType`; `SetFactor`/`GetFactor(MaterialFactorType)`); los
criterios con `QTOCriteriaNameMapping` e `ImportCriteria`; y los resultados con
`SampleLineGroup.GetTotalVolumeResultDataForMaterialList(Guid)` → `QuantityTakeoffResult.GetResultsAlongSampleLines()` /
`GetResult(...)` → `QTOSectionalResult` y `QTOVolumeResult` (`Incremental`/`Cumulative` `Cut`/`Fill`/`UsableVolume`), más
`GetQTOMappingNames()`, `GetMappingGuid(string)` y `GetMaterialGuid(Guid, string)`. **Los valores de los enumerados
(`MaterialQuantityType`, `MaterialConditionType`, `MaterialFactorType`) no están en el catálogo.** La 1.14.0 no la usa
porque crea objetos nuevos en el grupo (lista de materiales) con enumerados sin confirmar; la tabla por áreas medias del
plugin es solo lectura y se prueba aquí. Si la validación 1.14.0 da la tabla con números, servirá de referencia para
comparar con la de materiales cuando se haga.

## 1.14.1 (correcciones: capa del corredor, `es_extension_corredor`, punto de inserción automático, `buscar_api` en cp1252): escrita sin compilar

**Validada el 14/11/2026** (`informes/informe_validacion_1141_20261114.md`, sobre `PRUEBA_112.dwg` tras la validación
1.14.0): resultado global OK, con los pasos decisivos 0, 2, 5, 6, 7, 9, 10, 11 y 12 en OK. `crear_corredor` deja el
corredor en la capa de la configuración, `C-ROAD-CORR`, sin avisos (paso 5). Con un punto en x = 600000 en el dibujo, el
punto de inserción automático de la vista de perfil quedó en (1660, 2000), junto al eje (paso 6), y el de las secciones
en (2694, 2000), a la derecha del eje, de su vista de perfil y de sus 43 vistas de sección (paso 7). Las tres
`agregar_*_superficie_corredor` se ejecutaron por primera vez y funcionaron (pasos 9 a 12), y `buscar_api.py` terminó
con código 0 en `chcp 1252` (paso 15). **Qué quitó `_.UNDO 1`**: el corredor `Corredor 3` entero (paso 5) y el contorno
`Talud automático` (paso 11), sí; el perfil `Terreno - 1141` de la vista de prueba, no (paso 8), pero entre la creación
y el `_.UNDO 1` hubo un `_.ZOOM _W` (paso 6), que pudo ser lo deshecho: no es concluyente.

Escrita el 13/11/2026 sin Civil 3D y **sin el catálogo en la sesión de desarrollo**: lo que dice el catálogo lo consultó
la **sesión orquestadora** el 13/11/2026 a petición de esta tarea. Ninguna herramienta nueva. Decide la validación
`herramientas-dev/VALIDACION_1141.md` (después de `VALIDACION_114.md`, sobre la copia de `PRUEBA_112.dwg`). Lo que
cambia de la API: `crear_corredor` pone la capa al corredor después de `CorridorCollection.Add` (que no recibe capa:
el catálogo no tiene ninguna sobrecarga con `layerId`); el punto de inserción automático de las vistas usa la extensión
de las vistas de perfil y de sección ya existentes del eje, no la del dibujo; y la validación ejecuta por primera vez
`agregar_superficie_corredor`, `agregar_codigo_superficie_corredor` y `agregar_contorno_superficie_corredor`, que
estaban escritas desde la 1.2.x y nunca se habían ejecutado (`AUDITORIA_FLUJO_VIAL.md`).

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| valor de enumerado | `Autodesk.Civil.Settings.SettingsObjectLayerType.Corridor`, resuelto por nombre (`Herramientas.ValorEnum<T>`) en `ObjectLayerSettings.GetObjectLayerSetting(...)` → `SettingsObjectLayer.LayerId`, `LayerName` | 2027 | `crear_corredor` (capa de objetos de los corredores, `CapaParaCorredores`) | **ejecutado en Civil 3D 2027** (informe 1.14.1, paso 5 y pregunta 3, 14/11/2026): el valor `Corridor` existe y da la capa `C-ROAD-CORR` (`datos.capa_configuracion`), sin aviso; igual en el flujo completo (`informes/informe_validacion_flujo_completo_20261114.md`, paso 8). El catálogo no guarda los valores del tipo (consulta de la orquestadora, 13/11/2026); `Alignment` y `Profile` ya se habían ejecutado por nombre (1.8.0 y 1.9.0) |
| — | `SettingsObjectLayer.Modifier`, `ModifierValue` (prefijo o sufijo con el nombre del objeto) | 2027 | — | **no se usan**: como en el eje y el perfil, se usa la capa configurada tal cual (decisión de la orquestadora, 13/11/2026). Propuesta para otra sesión: aplicar el modificador en las tres herramientas |
| propiedad | `Autodesk.AutoCAD.DatabaseServices.Entity.LayerId` (escritura) sobre el corredor recién creado por `CorridorCollection.Add`, en la misma transacción | AutoCAD 2027 | `crear_corredor` (en `try/catch`: si lanza, aviso y el corredor se crea igual en la capa que le pone Civil 3D) | ejecutado en Civil 3D 2027 sobre un corredor recién creado (informe 1.14.1, paso 5, 14/11/2026: `despues.capa` y `datos.capa`, releídos con `Entity.Layer`, dan `C-ROAD-CORR`, la de la configuración, sin aviso); confirmado en el catálogo (lectura y escritura; consulta de la orquestadora, 13/11/2026) |
| propiedad | `Entity.GeometricExtents` (AutoCAD) sobre las `ProfileView` ya existentes del eje (`Alignment.GetProfileViewIds()`) | AutoCAD 2027 | `crear_perfil_terreno_y_vista` y `crear_secciones` (punto de inserción automático: extensión del eje y de sus vistas) | `GetProfileViewIds` ejecutado (1.9.0); `GeometricExtents` sobre una vista de perfil ya existente, ejecutado desde `crear_secciones` (informe 1.14.1, paso 7, 14/11/2026: el aviso cuenta «su vista de perfil», creada en el paso 6). Desde `crear_perfil_terreno_y_vista` con vistas previas, por verificar: en el paso 6 el eje aún no tenía vista (el aviso solo nombra el eje) y el punto quedó en (1660, 2000), sin hacer caso del punto lejano en x = 600000 |
| propiedad | `Entity.GeometricExtents` sobre las `SectionView` de los grupos ya existentes del eje (`Alignment.GetSampleLineGroupIds()` → `SampleLineGroup.GetSampleLineIds()` → `SampleLine.GetSectionViewIds()`) | AutoCAD 2027 | `crear_secciones` (punto de inserción automático) | ejecutado en Civil 3D 2027 (informe 1.14.1, paso 7, 14/11/2026: las 43 vistas de sección de `Eje 1 - Muestreo` entraron en el punto, x = 2540 + 154 de margen = 2694); los tres métodos, ejecutados en `crear_secciones` (sección 1.13.0) |
| método | `CorridorSurfaceCollection.Add(string)` desde `agregar_superficie_corredor` (camino `CambiarCorredor`, sin reconstruir) | 2027 | `agregar_superficie_corredor` | existe en la DLL; ejecutado por `crear_superficies_corredor` (sección 1.12.0) y por este camino (informe 1.14.1, pasos 9 y 12, 14/11/2026: `Corredor 1 - Prueba 1141` con `codigos_enlace: ["Top"]` y copia terminada; tras `reconstruir_corredor` sale en `listar_superficies`) |
| método | `CorridorSurface.AddLinkCode(string, bool)` sobre una superficie que ya tiene otro código | 2027 | `agregar_superficie_corredor` (código inicial), `agregar_codigo_superficie_corredor` (segundo código) | existe en la DLL; ejecutado en Civil 3D 2027 (informe 1.14.1, paso 10, 14/11/2026: `codigos_enlace` quedó `["Datum", "Top"]`) |
| método | `CorridorSurfaceBoundaryCollection.AddCorridorExtentsBoundary(string)` y `BoundaryNames()` desde `agregar_contorno_superficie_corredor`; `CorridorSurfaceBoundary.BoundaryType = OutsideBoundary` (en `try/catch` silencioso) | 2027 | `agregar_contorno_superficie_corredor` (`tipo` `talud_automatico`) | existe en la DLL; ejecutado por `crear_superficies_corredor` (sección 1.12.0) y por este camino (informe 1.14.1, paso 11, 14/11/2026: contorno `Talud automático`, `OutsideBoundary`, `es_extension_corredor: true`; un `_.UNDO 1` lo quitó y se volvió a añadir). `Add(string, ObjectId)` (`exterior_poligono`) e `InsideBoundary` (`usar_como_exterior=false`) no los ejecutó esta validación: por verificar |
| propiedad | `CorridorSurfaceBoundary.IsCorridorExtents` en el campo nuevo `es_extension_corredor` de `estado_corredor` (y, con el mismo valor, en el obsoleto `usar_como_exterior`) | 2027 | `estado_corredor`, `datos.estado_corredor` de `crear_corredor` y `crear_superficies_corredor` | ejecutado en Civil 3D 2027 (informe 1.14.1, paso 2, 14/11/2026: `es_extension_corredor: true` y `usar_como_exterior: true` en el contorno `Extensión del corredor` de la Top y de la Datum); confirmado en el catálogo (consulta de la orquestadora, 13/11/2026); ya se leía como `usar_como_exterior` |

## 1.14.2 (correcciones: nombres de línea únicos en `crear_secciones`, sección de la Datum en `calcular_volumenes`): escrita sin Civil 3D

**Validada el 14/11/2026** (`informes/informe_validacion_1142_20261114.md`, transcripción del informe corto, con la
1.15.0 instalada, sobre `PRUEBA_1142.dwg`): pasos 0 a 7 y 9 a 12 en OK; el decisivo 8 quedó a medias: la superficie de
volumen y la identificación de secciones, OK, pero la tabla salió sin números por el supuesto de ejes, que corrigió la
1.14.3 (sección 1.14.3). Los dos hallazgos de partida quedan resueltos: con el prefijo del grupo, el segundo grupo
`Muestreo 100` se creó sin el error de nombre repetido (paso 6), y `SampleLine.GetSectionId` con el id de la superficie
del dibujo encontró la sección del terreno y la de la Datum en las 43 líneas (pasos 7 y 8). Las líneas de muestreo y las
vistas de sección **son entidades del espacio modelo** (paso 6, `datos.nombres.leidos`).

Escrita el 14/11/2026 sin Civil 3D y **sin el catálogo en la sesión de desarrollo** (compilada contra los sustitutos de
`CompilarSinCivil`): los miembros nuevos de esta sección los confirmó en el catálogo de Civil 3D 2027 la **sesión
orquestadora** el 14/11/2026 («confirmado en el catálogo (consulta de la orquestadora, 14/11/2026)»). Decide la
validación `herramientas-dev/VALIDACION_1142.md`. Ninguna herramienta nueva. Sale de dos hallazgos de la ronda del
14/11/2026:

- **Nombres de línea de muestreo.** `SampleLine.Create` rechaza un nombre que ya usa otra línea del dibujo:
  `ArgumentException: Sample line name should not duplicate.` (informe 1.13.0, paso 9: el segundo grupo `Muestreo 100`
  en `Eje 1` repetía `0+000.00`, `0+100.00`… de `Eje 1 - Muestreo`). En la evaluación de esa ronda falló igual con un
  eje sin grupos, así que se toma como unicidad **en todo el dibujo** y **sin distinguir mayúsculas** (por verificar).
  Desde 1.14.2, `crear_secciones` lee antes todos los nombres y, si alguno choca, las líneas llevan delante el nombre
  del grupo. Nota del plugin (no de la API): el servidor devuelve el mensaje de la excepción **más interna**
  (`Servidor.cs`), por eso el error crudo llegaba al agente aunque el código lo envolvía; el error de nombre repetido se
  lanza ahora sin la excepción de Civil 3D dentro (su texto va a `leer_historial`).
- **Sección de una superficie de corredor.** En las secciones de `Corredor 1 - Datum`, `Section.SourceId` **no** es la
  superficie del dibujo y `Section.SourceName` es `"Corredor 1 Corredor 1 - Datum"` (informe 1.14.0, paso 6: la tabla
  salió con `falta: "falta la sección de 'Corredor 1 - Datum'"` en las 43 líneas). En cambio `SectionSource.SourceId`
  de esa fuente sí abrió la superficie TIN `Corredor 1 - Datum` (informe 1.13.0, paso 5). Desde 1.14.2 la sección se
  busca por intentos (`ArbaMcp.Nucleo.IdentificacionSecciones`) y `datos.identificacion_secciones` deja escrito qué
  devuelve Civil 3D: anótalo aquí al validar.

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| propiedad | `Section.SourceName`: formato real | 2027 | `calcular_volumenes` (intentos 4 y 5), `crear_secciones` (`datos.lineas[].secciones`) | **ejecutado en Civil 3D 2027** (informe 1.13.0, pregunta 2, y 1.14.0, paso 6, 14/11/2026): en una línea con las cinco fuentes, `Terreno`, `Terreno 2` (superficies: su nombre), `Corredor 1` (el corredor: su nombre), `Corredor 1 Corredor 1 - Top` y `Corredor 1 Corredor 1 - Datum` (superficies de corredor: `"<corredor> <superficie>"`, con un espacio) |
| propiedad | `Section.SourceId` en la sección de una superficie de corredor | 2027 | `calcular_volumenes` (intento 3) | **ejecutado** (informe 1.14.0, paso 6, 14/11/2026): **no** es el id de la superficie TIN del dibujo (la comparación con `CorridorSurface.SurfaceId` falló en las 43 líneas); qué objeto es, por verificar (`datos.identificacion_secciones.primera_linea.secciones[].source_id`: el informe 1.14.2, transcripción del informe corto, no lo copia) |
| propiedad | `SectionSource.SourceId` de una fuente de superficie de corredor | 2027 | `crear_secciones` (`datos.fuentes`) | **ejecutado** (informe 1.13.0, paso 5, 14/11/2026): abre la superficie TIN del dibujo (`Corredor 1 - Datum`, clase `superficie_corredor`) |
| método | `SampleLine.GetSectionId(ObjectId sampledSourceId)` → `ObjectId` (instancia) | 2027 | `calcular_volumenes` (intento 1: con el id de la superficie del dibujo, el mismo que da `SectionSource.SourceId`; solo cuenta si devuelve una sección de la línea; si lanza, se pasa al intento siguiente sin aviso) | **ejecutado en Civil 3D 2027** (informe 1.14.2, pasos 7 y 8, 14/11/2026): con el id de la superficie del dibujo devuelve la sección de esa superficie en la línea, 43 de 43 para `Terreno` y para `Corredor 1 - Datum` (`lineas_sin_seccion: 0`), así que los demás intentos no hicieron falta; informe `informes/informe_validacion_1142_20261114.md`. Si lanza con una superficie que no es fuente muestreada, por verificar. Confirmado en el catálogo (consulta de la orquestadora, 14/11/2026) |
| propiedad | `Section.CorridorSurfaceId` (`ObjectId`, solo lectura) | 2027 | `calcular_volumenes` (intento 2: comparado **solo** con el id de la superficie del dibujo, así que no se confunde con la sección del corredor) | confirmado en el catálogo (consulta de la orquestadora, 14/11/2026); por verificar qué objeto es (`corridor_surface_id` del diagnóstico): no hizo falta, porque el intento 1 encontró las 43 secciones (informe 1.14.2, pasos 7 y 8). Hasta la 1.14.1 no se usaba (sección 1.14.0) |
| propiedad | `Section.SourceType` (`SectionSourceType`; el catálogo no da sus valores) | 2027 | `calcular_volumenes` (`identificacion_secciones.primera_linea.secciones[].source_type`, solo diagnóstico) | confirmado en el catálogo (consulta de la orquestadora, 14/11/2026); por verificar: el informe 1.14.2 (transcripción del informe corto) no da sus textos. Los de `SectionSource.SourceType` sí se conocen (sección 1.13.0) |
| — | `SectionSource.GetSectionIds()` → `ObjectIdCollection`, `SectionSource.SourceName`, `SourceType`, `IsSampled` por la vía del grupo | 2027 | — | **no se usa** para identificar secciones: llegar a él exige `SampleLineGroup.GetSectionSources()` con el grupo **abierto para escritura**, imposible con el bloqueo de lectura de la simulación (con el grupo en lectura Civil 3D 2027 aborta con `eNotOpenForWrite`, ver `listar_lineas_muestreo`). Confirmado en el catálogo (consulta de la orquestadora, 14/11/2026) |
| método | `SampleLine.Create(string, ObjectId, Point2dCollection)` con un nombre que ya existe en el dibujo | 2027 | `crear_secciones` | **ejecutado** (informe 1.13.0, paso 9, 14/11/2026): lanza `ArgumentException: Sample line name should not duplicate.` y la transacción se descarta (no quedó nada). La unicidad es **en todo el dibujo**, no solo en el eje: en la evaluación automática del 14/11/2026 falló igual en un eje sin grupos. Con el prefijo del grupo (1.14.2) el segundo grupo se creó (informe 1.14.2, paso 6). Sin distinguir mayúsculas: **por verificar** |
| propiedad | Recorrido de **todos** los ejes: `CivilDocument.GetAlignmentIds()` → `Alignment.GetSampleLineGroupIds()` → `SampleLineGroup.GetSampleLineIds()` → `SampleLine.Name`, y `SampleLine.GetSectionViewIds()` → `SectionView.Name` | 2027 | `crear_secciones` (nombres que ya existen, también con `simular=true`) | cada miembro, ejecutado (1.13.0: `listar_lineas_muestreo` y `crear_secciones`, paso 5); el recorrido de todos los ejes para los nombres, ejecutado (informe 1.14.2, pasos 4 y 6, 14/11/2026: `lineas_por_ejes` y `vistas_por_ejes` en 0 antes del primer grupo y en 43 antes del segundo) |
| método | `Autodesk.AutoCAD.Runtime.RXObject.GetClass(typeof(SampleLine))` y `(typeof(SectionView))` + `ObjectId.ObjectClass.IsDerivedFrom` sobre las entidades del espacio modelo | AutoCAD 2027 | `crear_secciones` (nombres de líneas y vistas que no cuelgan de ningún eje) | **ejecutado en Civil 3D 2027** (informe 1.14.2, paso 6, 14/11/2026): las líneas de muestreo y las vistas de sección **son entidades del espacio modelo** (`lineas_en_espacio_modelo: 43`, `vistas_en_espacio_modelo: 43`, y 0 que estén solo en el espacio modelo sin colgar de un eje); el patrón ya lo usaba `crear_alineamiento_desde_polilinea` para buscar polilíneas por capa (1.8.0) |

## 1.14.3 (corrección: supuesto de ejes de la tabla por progresivas de `calcular_volumenes`): escrita sin Civil 3D

**Validada el 14/11/2026** (`informes/informe_validacion_1143_20261114.md`, con la 1.15.1 instalada, sobre
`PRUEBA_1142.dwg`): resultado global OK, con los pasos decisivos 0, 3, 4 y 5 en OK. La tabla por progresivas sale **con
números** (`numeros: true`, `supuesto_ejes.comprobado: true`, 42 tramos, ninguno sin volumen, paso 4) y el supuesto
queda confirmado: X = desplazamiento (negativo a la izquierda), Y = cota (pregunta 2). La tabla da 8407.0288 de corte y
31144.4647 de relleno sin ajustar, frente a 7211.3428 y 29907.859 de la superficie de volumen: un 16,6 % más de corte y
un 4,1 % más de relleno (`diferencia_con_superficie_pct`, paso 4). Es lo observado, no un fallo: la tabla se calcula por
áreas medias entre las 43 líneas y **manda la superficie de volumen**, como dice el aviso. En la progresiva 400 la fila
da relleno (`area_relleno: 95.2254`), igual que las cotas (Terreno 104.1867 y Datum 109.0011, paso 5).

Escrita el 14/11/2026 sin Civil 3D y **sin el catálogo en la sesión de desarrollo** (compilada contra los sustitutos de
`CompilarSinCivil`). Decide la validación `herramientas-dev/VALIDACION_1143.md`, sobre `PRUEBA_1142.dwg` tal como lo
dejó guardado la 1.14.2. Ninguna herramienta nueva. Sale del informe 1.14.2 del 14/11/2026 (rama integrada
`tarea/2.9-tabla-pi`, 1.15.0), paso 8: con la sección de la Datum ya encontrada, la tabla salió con `numeros: false` y
`motivo: "un punto de la sección de 'Corredor 1 - Datum' tiene X = -30, fuera de los desplazamientos de la sección (-3.9
a 3.6)"`. X = −30 es justo el ancho izquierdo de la línea (30/30): todo apunta a que X **sí** es el desplazamiento y a que
`Section.LeftOffset`/`RightOffset` **no** son los extremos de los puntos de la sección de una superficie de corredor (en el
terreno no saltó). Desde 1.14.3 bloquean la tabla solo el ancho real de la línea (sus vértices con
`Alignment.StationOffset`) y la comparación de cotas de las dos secciones con sus superficies (`FindElevationAtXY` en
`PointLocation`, en el eje y a cada lado); `LeftOffset`/`RightOffset` y las cotas mínima y máxima quedan como diagnóstico
en `datos.puntos_secciones`: anota aquí lo que salga.

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| propiedad | `Section.LeftOffset`, `Section.RightOffset` en la sección de una superficie de corredor | 2027 | `calcular_volumenes` (solo diagnóstico desde 1.14.3: `puntos_secciones.datum.left_offset`/`right_offset` y aviso) | **ejecutado en Civil 3D 2027** (informe 1.14.2, paso 8, e informe 1.14.3, pregunta 1, 14/11/2026): en `Corredor 1 - Datum` valen `-3.9` y `3.6` con puntos de la sección de X = −30 a X = 30 en una línea de 30/30, así que **no** son los extremos de los puntos; en `Terreno` valen `-30` y `30`, igual que sus puntos. Qué miden en la superficie de corredor, **por verificar**: el informe 1.14.3 lo interpreta como el ancho del corredor o de la calzada en esa progresiva, sin comprobarlo |
| propiedad | `Section.LeftSwathWidth`, `Section.RightSwathWidth` (`double`) | 2027 | `calcular_volumenes` (solo diagnóstico: `puntos_secciones.terreno`/`datum.left_swath_width`/`right_swath_width`) | **ejecutado en Civil 3D 2027** (informe 1.14.3, pregunta 1, 14/11/2026): `30` y `30` en las dos secciones de la línea `0+000.00`, el ancho de la línea de muestreo (30/30); confirmados en el catálogo (consulta de la orquestadora, 13/11/2026; sección 1.14.0, entonces sin usar) |
| propiedad | `Section.MinmumElevation`, `Section.MaximumElevation` | 2027 | `calcular_volumenes` (solo diagnóstico desde 1.14.3) | **ejecutado en Civil 3D 2027** (informe 1.14.3, pregunta 1, 14/11/2026): en `Terreno`, `99.4` y `100.6`, las cotas extremas de sus 3 puntos; en `Corredor 1 - Datum`, `99.478` y `100.078`, que **no** acotan los puntos (el de X = −30 tiene Y = 100.7066) |
| método | `SampleLine.GetSectionId(ObjectId)` con el id de la superficie del dibujo (el de `CivilDocument.GetSurfaceIds` o `CorridorSurface.SurfaceId`) | 2027 | `calcular_volumenes` (intento 1 de la identificación de secciones) | **ejecutado en Civil 3D 2027** (informe 1.14.2, pasos 7 y 8, 14/11/2026): devuelve la sección de esa superficie en la línea, **43 de 43** para `Terreno` y **43 de 43** para `Corredor 1 - Datum` (`identificacion_secciones.*.metodos`), también para la superficie de corredor; los demás intentos no hicieron falta |
| propiedad | `SampleLine.Vertices` + `Alignment.StationOffset` como ancho real de la línea en `calcular_volumenes` | 2027 | `calcular_volumenes` (límite de X de los puntos de sección, `puntos_secciones.ancho_linea`) | ejecutados en Civil 3D 2027 (1.13.0, `crear_secciones`: 30/30 y 10/25 releídos); en `calcular_volumenes`, ejecutados (informe 1.14.3, pregunta 1, 14/11/2026: `ancho_linea` = 30 / 30) |
| método | `Surface.FindElevationAtXY` sobre la superficie TIN de una superficie de corredor (`Corredor 1 - Datum`) en `Alignment.PointLocation(pk, desplazamiento)` | 2027 | `calcular_volumenes` (comparación de cotas de la sección de la Datum, `puntos_secciones.cotas_comparadas`) | ejecutado en Civil 3D 2027 por `cota_superficie` (informe 1.14.0, paso 8: `109.0011` en el PK 400); dentro de `calcular_volumenes`, ejecutado (informe 1.14.3, pregunta 2, 14/11/2026: en el eje de la línea `0+000.00` la Datum da 99.55, igual que la sección, diferencia 0; a −5 y +5 m no dio cota, `null`, que el informe atribuye a que la superficie del corredor termina antes, y la comprobación siguió con el resto, `comprobacion_completa: true`) |
| supuesto | `SectionPoint.Location`: X = desplazamiento (negativo a la izquierda), Y = cota | 2027 | `calcular_volumenes` (tabla por progresivas) | **ejecutado en Civil 3D 2027** (informe 1.14.3, paso 4 y pregunta 2, 14/11/2026): **confirmado**, `supuesto_ejes.comprobado: true` y `cotas_comparadas` con diferencia 0 en todos los puntos comparables (`Terreno` en 0, −5 y 5; `Corredor 1 - Datum` en 0); los puntos de la izquierda tienen X negativa (−30 en una línea de 30 m a la izquierda) |

## 1.15.0 (`listar_pis`: tabla de PI de un alineamiento existente): escrita sin compilar

**Validada el 14/11/2026** (`informes/informe_validacion_115_20261114.md`, transcripción del informe corto, con la
1.15.0 instalada, sobre `PRUEBA_1142.dwg`): OK en todos los pasos, los decisivos 0, 2, 3, 4 y 6 incluidos. La tabla de
`Eje 1` (2 PI con curvas de radio 80 y Δ 90°) coincide fila a fila con la polilínea y con la 1.8.0, y el PI que da Civil
3D coincide con el calculado (`diferencia_pi_civil3d: 0`) en las dos curvas de `Eje 1` y en la de `Eje 115`, cuyo primer
PI sin curva sale como `sin_curva` (pasos 2 a 4). La evaluación automática de ese día (tarea 9) también dio
`diferencia_pi_civil3d: 0`. El paso 7, manual (informe de alineamiento de Civil 3D), no consta en el informe corto.

Escrita el 14/11/2026 sin Civil 3D y **sin el catálogo en la sesión de desarrollo** (`buscar_api` respondió `Falta la
variable de entorno MEMORIA_FIRMA_DIR`): lo que dice el catálogo lo consultó la **sesión orquestadora** el 14/11/2026.
Es una herramienta de **lectura** (contexto de aplicación, bloqueo de lectura, sin copia ni entrada en Deshacer). Casi
todo lo que usa ya se ejecutó en Civil 3D 2027; lo nuevo es solo la **comprobación** del PI con el punto que da Civil 3D,
dentro de un `try` (si falla, la tabla sale igual y `diferencia_pi_civil3d` queda `null`). El cálculo de la tabla está en
`ArbaMcp.Nucleo.TablaPi` y se prueba sin Civil 3D. Decide la validación `herramientas-dev/VALIDACION_115.md` (después de
`VALIDACION_1142.md`, sobre `PRUEBA_1142.dwg`).

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| propiedad | `Alignment.Entities` (`AlignmentEntityCollection`): `Count`, `GetEntityByOrder(int)`; tipos distinguidos con `is AlignmentArc` / `is AlignmentLine` | 2027 | `listar_pis` (entidades del eje en orden) | ejecutado en Civil 3D 2027 (1.8.0, `crear_alineamiento_desde_polilinea`); en esta herramienta, ejecutado (informe 1.15.0, pasos 2 y 4.3, 14/11/2026: `Eje 1` con dos curvas, y `Eje 115` con un PI `sin_curva` y otro con curva; informe `informes/informe_validacion_115_20261114.md`) |
| propiedad | `AlignmentArc.Radius`, `.Delta` (radianes), `.PIStation`, `.Clockwise`; `AlignmentCurve.StartStation`, `.EndStation` | 2027 | `listar_pis` (radio, deflexión, giro, progresiva del PI, PC, PT y longitud = PT − PC) | ejecutado en Civil 3D 2027 (1.8.0, 31/10/2026, paso 4: radio 80, Δ 90°, `PIStation` 300 y 565,6637, PC/PT 220/345,6637 y 485,6637/611,3274); en `listar_pis`, lo mismo (informe 1.15.0, paso 2, 14/11/2026: R = 80, Δ = 90°00'00.00" a la izquierda en el PI 1 y a la derecha en el PI 2, L = 125.6637) |
| método | `Alignment.PointLocation(pk, 0, ref x, ref y)` en las progresivas de inicio y fin de cada entidad y del eje | 2027 | `listar_pis` (PC, PT, extremos de las tangentes; el PI de una curva se calcula desde PC y PT) | ejecutado en Civil 3D 2027 (1.2.2, `pk_a_punto`); en el **final exacto** de cada entidad, ejecutado (informe 1.15.0, paso 2, 14/11/2026: PC/PT 220/345.6637 y 485.6637/611.3274, y PI en (1300, 2000) y (1300, 2300), calculados desde PC y PT). El informe corto no copia las coordenadas del `fin` del eje (1600, 2300), aunque el contraste fila a fila del paso 3 dio OK |
| propiedad | `Alignment.Length`, `StartingStation`, `EndingStation` | 2027 | `listar_pis` (`longitud`, `inicio`, `fin`) | ejecutado en Civil 3D 2027 (1.8.0) |
| propiedad | `CivilDocument.Settings.DrawingSettings.UnitZoneSettings.DrawingUnits` | 2027 | `listar_pis` (`unidades`) | ejecutado en Civil 3D 2027 (1.4.0, `extension_superficie`: `Meters`) |
| propiedad | `AlignmentEntity.SubEntityCount` (int) | 2027 | `listar_pis` (comprobación del PI) | **ejecutado en Civil 3D 2027** (informe 1.15.0, pasos 2 y 4.3, 14/11/2026: la comprobación del PI se hizo en las 3 curvas, `diferencia_pi_civil3d` = 0 y no `null`); confirmado en el catálogo (consulta de la orquestadora, 14/11/2026) |
| indexador | `AlignmentEntity[int]` → `AlignmentSubEntity` | 2027 | `listar_pis` (primera subentidad de cada curva) | **ejecutado en Civil 3D 2027** (informe 1.15.0, pasos 2 y 4.3, 14/11/2026, junto con `SubEntityCount`); confirmado en el catálogo |
| propiedad | `AlignmentSubEntityArc.PIPoint` (`Point2d`), sobre la subentidad 0 de un `AlignmentArc` | 2027 | `listar_pis` (`diferencia_pi_civil3d`: distancia entre el PI calculado y este punto; aviso si pasa de 0,001) | **ejecutado en Civil 3D 2027** (informe 1.15.0, pasos 2 y 4.3, 14/11/2026): `diferencia_pi_civil3d: 0` en los dos PI de `Eje 1` y en el PI 2 de `Eje 115`, sin avisos; confirmado en el catálogo (está en la subentidad, **no** en `AlignmentArc`) |
| propiedad | `StartStation`, `EndStation` **por reflexión** (`Api.Leer`) en entidades que no son tangente ni curva (espirales, `AlignmentSCS`, `AlignmentSTS`...) | 2027 | `listar_pis` (rango del aviso `tipo no soportado todavía`) | sin miembro fijado al compilar; **por verificar** cuando haya un eje con espirales (el dibujo de prueba no tiene) |
| — | `AlignmentCurve.StartPoint`, `EndPoint`, `AlignmentLine.Direction`, `AlignmentArc.ExternalTangent`, `.ExternalSecant`, `.ChordLength`, `.CenterPoint`, `.StartDirection`, `.EndDirection`, `AlignmentEntity.EntityBefore`/`EntityAfter`, `AlignmentSubEntityArc.PIStation`, `AlignmentSCS` | 2027 | — | en el catálogo pero **no se usan**: los puntos salen de `PointLocation` (ya ejecutado) y la progresiva del PI de `AlignmentArc.PIStation` (ya ejecutado). Las espirales no se tratan todavía: propuesta para otra sesión |

## 1.16.0 (`ejecutar_codigo`: compilar y ejecutar un fragmento de C# con Roslyn): escrita sin compilar

**Validada el 14/11/2026** (`informes/informe_validacion_116_20261114.md`, con la 1.17.4 instalada, sobre
`PRUEBA_116.dwg`, `ARBA_MCP_CODIGO=1`): los pasos decisivos 0, 4, 6, 8 y 9 dieron OK. Antes hubo dos intentos que se
detuvieron en el paso 4a (`herramientas-dev/REGISTRO_AVANCE.md`, sección «Ronda B en la PC», que escribe la sesión
orquestadora). Con la 1.17.2 salieron 282 **CS0009** «La imagen PE no contiene metadatos administrados»
(`slidelib.exe`, `QtWebEngineProcess.exe`, `w3dtk_wt.dll`...). En acad.exe, `TRUSTED_PLATFORM_ASSEMBLIES` trae todos los `.dll` y `.exe` de la carpeta de
AutoCAD, también los nativos, y se pasaban todos a Roslyn: la 1.17.3 lo corrige. Con la 1.17.3 salió un solo
**CS0234** «'Civil' no existe en el espacio de nombres 'Autodesk'». El nombre de ensamblado de `acdbmgd.dll` es
`Acdbmgd` (y el de `acmgd.dll`, `Acmgd`), así que la búsqueda de la carpeta de AutoCAD por `"acdbmgd"`, que distingue
mayúsculas, nunca la encontraba, y `AeccDbMgd` (`C3D\`) y `AecBaseMgd` (`ACA\`) no entraban: esas subcarpetas no están
en el TPA. Lo corrige la 1.17.4.

Con la 1.17.4, la primera compilación tardó 2541 ms y la repetida salió de la caché (pasos 4a y 4c). La simulación no
deja nada: tras 4b, el 4c vuelve a contar N0. La escritura real deja la línea (5a). La lista blanca para red, hilos,
procesos y archivos funciona (pasos 6 y 7). El tiempo límite corta a los 60 s con Civil 3D estable (paso 9). Un error
del script aborta sin aplicar nada (paso 10).

Había dos **hallazgos**, que la corrección 1.17.5 resolvió (validada el 16/11/2026, sección 1.17.5):
- la detección de objetos creados da **0** con una línea creada (pasos 4b y 5a, filas de `GetAllObjects`, `IsNewObject`
  y eventos);
- un `_.UNDO 1` después de la escritura real **no** quitó la línea (5c: el conteo da N0 + 1). El informe lo atribuye,
  sin comprobarlo, a la `Executefunction` de la simulación o al contexto de comando.

La simulación hace copia de seguridad, que es una de las dos excepciones de esta herramienta: el 4a creó una copia
nueva (`reutilizada: false`) y los pasos siguientes la reutilizaron. Los pasos que no compilan (6, 7a, 7b y 8) no
hicieron copia.

Escrita el 14/11/2026 sin Civil 3D y **sin el catálogo en la sesión de desarrollo**: lo que dice el catálogo lo
consultó la **sesión orquestadora** el 14/11/2026 (18:12). La compilación, la lista blanca, el tiempo límite y la
ejecución en un `AssemblyLoadContext` coleccionable están en `ArbaMcp.Nucleo` (`Codigo*.cs`) y se prueban sin Civil 3D;
lo que toca la API de AutoCAD está en `ArbaMcp/Herramientas.Codigo.cs` y `ArbaMcp/Fachada.cs`. Decide la validación
`herramientas-dev/VALIDACION_116.md` (antes de la de la 3.2, en la misma instalación).

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| paquete | `Microsoft.CodeAnalysis.CSharp` **5.0.0** (NuGet, noviembre de 2025, compilador de .NET 10 y C# 14; para .NET 10 usa su `lib/net9.0`), cargado dentro de Civil 3D en el contexto propio `ArbaMcp.Compilador` desde `Contents\roslyn` | — | `ejecutar_codigo` (compilación y lista blanca) | probado en la nube (517 pruebas xUnit, también la carga en un contexto aislado con una segunda copia de `ArbaMcp.Nucleo`); **ejecutado en Civil 3D 2027** con las referencias de la 1.17.4 (informe 1.16.0, pasos 0, 4a y 4c, 14/11/2026: `Contents\roslyn\` con `Microsoft.CodeAnalysis.dll` y `Microsoft.CodeAnalysis.CSharp.dll` `5.0.25.56712` y ninguna `Microsoft.CodeAnalysis*.dll` suelta en `Contents\`; `datos.compilacion` = `{ms: 2541, de_cache: false, roslyn: "5.0.0.0"}` la primera vez y `{ms: 0, de_cache: true}` al repetir). Con la 1.17.2 fallaba con 282 CS0009 y con la 1.17.3 con un CS0234 (párrafo de arriba). Si la carpeta de AutoCAD trae otras `Microsoft.CodeAnalysis*.dll`, el informe no lo dice: **por verificar** |
| método | `Transaction.GetAllObjects()` (`DBObjectCollection`) de la transacción del plugin, después de confirmar en ella la del script | 2027 | `ejecutar_codigo` (qué creó, modificó o borró el script: camino principal) | confirmado en el catálogo (orquestadora, 14/11/2026); **falló en Civil 3D 2027** (informe 1.16.0, pasos 4b y 5a, 14/11/2026): con la línea creada, `despues.objetos_creados: 0` y `datos.objetos.creados: []` en la simulación y en la escritura real (se esperaba 1; el mensaje de 5a dice `0 objeto(s) creado(s)`). La línea sí se creó: tras 5a y un `_.UNDO 1`, el conteo da N0 + 1 (5c). No lanzó excepción: si la hubiera lanzado, `datos.eventos_bd` diría `no disponibles: Transaction.GetAllObjects: ...`, y dijo `vigilados`. Por qué no sale la línea (la colección no la trae, o la trae con `IsNewObject` en `false`), **por verificar** con la corrección 1.17.5 |
| propiedad | `DBObject.IsNewObject`, `.IsModified`, `.IsErased` | 2027 | `ejecutar_codigo` (clasificación de cada objeto de la transacción) | confirmado en el catálogo; **falló en Civil 3D 2027** junto con `GetAllObjects` (informe 1.16.0, pasos 4b y 5a, 14/11/2026: ningún objeto clasificado como creado con una línea creada); si el fallo está en esta clasificación o en la colección, **por verificar** (1.17.5) |
| propiedad | `ObjectId.IsValid`, `ObjectId.IsErased` | 2027 | `ejecutar_codigo` (tras abortar, comprobar que lo creado ya no está; tras confirmar, que existe) | confirmado en el catálogo; **por verificar**: en la validación 1.16.0 (pasos 4b y 5a, 14/11/2026) la lista de creados salió vacía, así que no hubo nada que comprobar. Que el aborto de la simulación quita la línea sí está comprobado por el conteo (4c da N0), sin estos miembros |
| propiedad | `TransactionManager.TopTransaction` | 2027 | `ejecutar_codigo` (cerrar las transacciones que el script deja abiertas y confirmar `F.Tr` dentro de la del plugin) | confirmado en el catálogo; **ejecutado en Civil 3D 2027** (informe 1.16.0, pasos 4, 5, 9 y 10, 14/11/2026): la simulación de la línea (4b) se abortó y el conteo siguiente da N0 (4c); la escritura real (5a) se confirmó y la línea quedó; el tiempo límite (9) y el error del script (10) abortaron «No se aplicó nada: la transacción se abortó (era una simulación)». Ninguna respuesta dijo «La transacción de ejecutar_codigo ya no está activa ...» |
| propiedad | `TransactionManager.NumberOfActiveTransactions` **por reflexión** (`Api.Leer`) | 2027 | `ejecutar_codigo` (respaldo si `TopTransaction` no se puede comparar con la transacción del script) | sin miembro fijado al compilar; **por verificar**: el informe 1.16.0 no dice si hizo falta el respaldo |
| propiedad | `DisposableWrapper.UnmanagedObject` **por reflexión** (`Api.Leer<IntPtr>`), y `Equals` del envoltorio | 2027 | `ejecutar_codigo` (`TopTransaction` puede devolver otro envoltorio .NET de la misma transacción) | `IsDisposed` está en `Autodesk.AutoCAD.Runtime.DisposableWrapper`, que se supone la base de `Transaction` (catálogo); **por verificar**: el informe 1.16.0 no dice si hizo falta (las transacciones se cerraron bien, fila de `TopTransaction`) |
| evento | `Database.ObjectAppended`, `ObjectModified` (`ObjectEventHandler`, `ObjectEventArgs.DBObject`) y `ObjectErased` (`ObjectErasedEventHandler`, `ObjectErasedEventArgs.DBObject` y `.Erased`) | 2027 | `ejecutar_codigo` (apoyo para lo que Civil 3D cree fuera de la transacción; y la regla del proyecto: borrar una superficie, un corredor o un ensamblaje detiene el script) | los tipos de los manejadores y de los argumentos están confirmados en el catálogo; **los eventos no constan** (el catálogo no registra eventos). **Enganche ejecutado en Civil 3D 2027** (informe 1.16.0, pasos 4a, 4b y 4c, 14/11/2026: `datos.eventos_bd: "vigilados"`, ninguno falló al engancharse); la **detección falló**: tampoco aportaron la línea creada en 4b y 5a (fila de `GetAllObjects`). Si llegan a dispararse dentro de la transacción del script, **por verificar** (1.17.5). Cada uno se engancha en su `try` y se suelta en un `finally`; si fallan, `datos.eventos_bd` dice «no disponibles: ...» y la herramienta sigue |
| propiedad | `BlockTableRecord.ModelSpace`, `BlockTable[...]`, `BlockTableRecord.AppendEntity`, `Transaction.AddNewlyCreatedDBObject`, `LayerTable.Has`/indexador, `Database.LayerTableId`/`BlockTableId`, `Entity.Layer`, `SymbolTableRecord.Name` | 2027 | `ejecutar_codigo` (Fachada: `F.Agregar`, `F.EspacioModelo`, `F.Capa`, `F.Bloque`; detalle de los objetos) | ya usados por otras herramientas (`crear_alineamiento_desde_polilinea`, `crear_corredor`...); en la Fachada, **ejecutados en Civil 3D 2027** (informe 1.16.0, pasos 4 y 5, 14/11/2026: `F.EspacioModelo` cuenta las líneas, `F.Agregar` añade la de prueba con `resultado: {"largo": 100, "capa": "0"}` y `F.Escribir` da `mensajes: ["línea de prueba"]`; informe 1.17.0, paso 2: un script con `LayerTable.Has`, `LayerTable.Add` y `F.Tr.AddNewlyCreatedDBObject` creó la capa `MCP Receta A`, color 3). El detalle de los objetos (`Entity.Layer`, nombre) no salió porque la lista de creados estaba vacía |
| nombres | Lista de bloqueo, que **no se llama** (se compara el nombre): `Document.SendStringToExecute`; `Editor.Command`, `CommandAsync`, `GetPoint`, `GetEntity`, `GetSelection`, `GetString`, `GetKeywords` y el resto de `Get*` salvo `GetCurrentView`, `Drag`; `DocumentCollection.ExecuteInApplicationContext`, `ExecuteInCommandContextAsync`, `Open`, `MdiActiveDocument` (asignación); `DocumentExtension.CloseAndDiscard`/`CloseAndSave`/`GetAcadDocument` y `DocumentCollectionExtension.CloseAll`/`Add` (métodos de extensión); `Database.Save`, `SaveAs`, `ReadDwgFile`, `DxfOut`, `DxfIn`, `Dispose`; `TransactionManager.StartOpenCloseTransaction`, `TopTransaction`; `ObjectId.Open`; `HostApplicationServices.WorkingDatabase` (asignación), `GetRemoteFile`, `PutRemoteFile`; `SystemObjects.DynamicLinker`; `Autodesk.AutoCAD.ApplicationServices.Core.Application.Quit`, `SetSystemVariable`, `ShowAlertDialog`; `BaselineCollection` y `BaselineRegionCollection` `.Remove`/`.RemoveAt`; además, sin consultar el catálogo (mismo criterio): `Document.Dispose`, `DocumentCollection.Dispose`, `Editor.Dispose`, `Application.UserConfigurationManager`, cualquier **asignación** a una propiedad de `Database` (`Clayer`, `Insunits`...: abortar la transacción no la deshace) y la asignación de una propiedad de texto con nombre de archivo o ruta (`RasterImageDef.SourceFileName`, `BlockTableRecord.PathName`) | 2027 | `ejecutar_codigo` (lista blanca: si el script nombra uno, no compila) | confirmados en el catálogo (orquestadora, 14/11/2026). **No constan** en el catálogo y se bloquean igual por nombre (inofensivo si no existen): `ShowModalDialog`, `ShowModelessDialog`, `Application.Invoke`, `AcadDocument`, `AcadApplication`, `DocumentCollection.Add`. Por espacio de nombres se bloquean además `Autodesk.AutoCAD.Interop*`, `Autodesk.AutoCAD.Windows`, `Autodesk.Windows`, `Autodesk.AutoCAD.GraphicsInterface`/`GraphicsSystem`, `Internal`, `PlottingServices`, `Publishing` y `System.Windows*`. Paso 6 de `VALIDACION_116.md` (un script con `System.Net` no compila). **Ejecutado en Civil 3D 2027** (informe 1.16.0, 14/11/2026) para red, hilos, procesos y archivos: paso 6, `3 usos no permitidos` (`[bloqueado: red]` dos veces y `[bloqueado: hilos]` una); 7a, `[bloqueado: procesos] System.Diagnostics.Process`; 7b, `[bloqueado: archivos] System.IO.File` y `C:\Proyectos\fuera.txt` no existe; 7c, en simulación el archivo de la carpeta permitida no se escribe (`no_escritos_por_simulacion`); 7d, en real sí (`escritos: ["prueba116.txt"]`). Ninguno de los pasos que no compilan hizo copia. Los nombres de la API de esta lista no se probaron uno a uno en Civil 3D: es una comparación de nombres, cubierta por las pruebas xUnit |

## 1.17.1 (tabla por progresivas dentro de la Datum): escrita sin Civil 3D

**Validada el 14/11/2026** (`informes/informe_validacion_1171_20261114.md`, con la 1.17.4 instalada, sobre
`PRUEBA_1142.dwg`): todos los pasos (0 a 6) dieron OK. Con el recorte, la tabla por progresivas queda a **0,3058 %** en
corte y **0,0496 %** en relleno de la superficie de volumen `Volumen 1171` (paso 4). Antes eran 16,58 % y 4,13 %. En
números: tabla 7233.3954 y 29922.7012 m³ frente a 7211.3428 y 29907.859 m³ de la superficie, sin ajustar. Se
recortaron las 43 líneas, ninguna quedó sin tramo válido y ninguna tiene varios tramos. El ancho medio descartado es
39.7228 m y el máximo 52.5 m (pregunta 1). En la línea `0+000.00` el único tramo válido va de −3.9 a 3.6 m
(`ancho_valido: 7.5`), igual en la simulación y en la escritura (pregunta 2), y su área pasa a `area_corte: 3.5208` y
`area_relleno: 0`; antes eran 5.1339 y 7.521 (pregunta 4). **Observación**: ese tramo coincide con
`Section.LeftOffset`/`RightOffset` de la sección de la Datum en esa línea (−3.9 y 3.6, sección 1.14.3). Apunta a que,
en una superficie de corredor, esos dos valores dan el ancho donde existe la superficie; no se comprobó en más líneas.
En la evaluación automática del mismo día, sobre otro dibujo, la tabla quedó a 0,2061 % y 0,0642 %
(`informes/informe_evaluacion_20261114_2252.yaml`, tarea 8).

Escrita el 14/11/2026 sin Civil 3D y **sin el catálogo en la sesión de desarrollo** (compilada contra los sustitutos de
`CompilarSinCivil`). Ninguna herramienta nueva y **ningún miembro nuevo de la API**: `calcular_volumenes` usa los mismos
que la comprobación del supuesto de ejes de la 1.14.3, ahora también para decidir **dónde existe** cada superficie. Sale
del informe 1.14.3 del 14/11/2026 (`informe_validacion_1143_20261114.md`): la tabla por progresivas salió con números,
pero con corte `8407.0288` frente a `7211.3428` de la superficie de volumen sin ajustar (+16,58 %) y relleno `31144.4647`
frente a `29907.859` (+4,13 %). En la línea 0+000.00 la sección de `Corredor 1 - Datum` tiene puntos de X = −30 a 30
mientras su TIN no existe a ±5 m (`cota_superficie: null`): la superficie de volumen solo cuenta donde existen las dos
superficies, y la tabla contaba todo el tramo común de las secciones. Desde 1.17.1 el área de cada línea se cuenta solo
en los tramos en que existen la Datum y el terreno (`ArbaMcp.Nucleo.Volumenes.Recortar`, bordes por bisección hasta
0,01 m). Con los 9 puntos de la Datum reconstruidos (los 6 del informe más un bombeo del 2 %: 99.55 en el eje y 99.478 a
±3.6), las áreas sin recorte de esa línea salen las del informe (`5.1339` y `7.521`, prueba `CasoRealDeLaLinea0`). Decide
la validación `herramientas-dev/VALIDACION_1171.md`, sobre `PRUEBA_1142.dwg` tal como está guardado.

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| método | `Surface.FindElevationAtXY` **fuera de la TIN**: lanza (o da un valor no finito), y el plugin lo toma como «la superficie no existe ahí» | 2027 | `calcular_volumenes` (recorte de la tabla: `tabla_progresivas.recorte`, `puntos_secciones.tramo_valido`) | **ejecutado en Civil 3D 2027** (informe 1.14.3, paso 4, 14/11/2026): `cota_superficie: null` en la Datum a ±5 m de la línea 0+000.00 y `99.55` en el eje; como límite de existencia en todo el ancho de la línea (hasta ±30 m), **ejecutado** (informe 1.17.1, pasos 3 y 4, 14/11/2026: `recorte.lineas_recortadas: 43` de 43, `lineas_sin_tramo_valido: 0`, y en la Datum y el terreno de la línea `0+000.00` el tramo válido es −3.9 a 3.6 m dentro del común −30 a 30) |
| método | `Alignment.PointLocation(pk, desplazamiento, ref x, ref y)` con desplazamientos hasta el ancho de la línea (±30 m en `Eje 1 - Muestreo`) | 2027 | `calcular_volumenes` (punto de cada desplazamiento probado) | ejecutado en Civil 3D 2027 (1.2.2 `pk_a_punto`; 1.14.3 a 0 y ±5 m dentro de `calcular_volumenes`); hasta ±30 m, **ejecutado** (informe 1.17.1, pasos 3 y 4, 14/11/2026: `desde_comun: -30`, `hasta_comun: 30`, 41 desplazamientos probados en la línea `0+000.00` y 2192 en las 43) |
| supuesto | Las líneas de muestreo son perpendiculares al eje: la X de cada punto de sección es el desplazamiento de `PointLocation` en la progresiva de la línea | 2027 | `calcular_volumenes` (recorte) | comprobado a 0 y ±5 m (informe 1.14.3, `cotas_comparadas` con diferencia 0); en todo el ancho, **confirmado de forma indirecta** (informe 1.17.1, paso 4, 14/11/2026): con el recorte hecho así, la tabla queda a 0,31 % y 0,05 % de la superficie de volumen. Con una línea girada a mano, sin probar (las líneas de `crear_secciones` son perpendiculares; una girada recortaría en el sitio equivocado) |
| supuesto | La superficie de volumen TIN solo cuenta volumen donde existen la base y la comparación, así que el exceso de la tabla era el área fuera de la TIN de la Datum | 2027 | `calcular_volumenes` (`diferencia_con_superficie_pct`) | **confirmado en Civil 3D 2027** (informe 1.17.1, paso 4 y pregunta 3, 14/11/2026): la diferencia baja de 16,58 % a **0,3058 %** en corte y de 4,13 % a **0,0496 %** en relleno; el neto de la tabla es −22689.3058 frente a −22696.5162 de la superficie. El porcentaje no depende de los factores |
| tiempo | Unos 40 desplazamientos probados por línea (unos 1.700 en las 43 líneas de `Eje 1 - Muestreo`), cada uno con un `PointLocation` y uno o dos `FindElevationAtXY`, muchos fuera de la TIN (excepción) | 2027 | `calcular_volumenes` (`recorte.puntos_probados`, `ms`) | **ejecutado en Civil 3D 2027** (informe 1.17.1, pregunta 5, 14/11/2026): `recorte.puntos_probados: 2192` (más de los unos 1.700 previstos), y aun así **más rápido**: `ms: 350` en la escritura frente a 421 de la 1.14.3, y `ms: 76` en la simulación frente a 108 |

## 1.17.2 (estilo con las curvas pedidas): escrita sin compilar

**Validada el 14/11/2026** (`informes/informe_validacion_1172_20261114.md`, con la 1.17.4 instalada, sobre
`PRUEBA_1172.dwg`, una copia nueva de `PRUEBA_EVALUACION_BASE.dwg`): todos los pasos (0 a 6) dieron OK. Con 1 y 5 m
y sin `estilo`, la herramienta elige `Contours 1m and 5m (Background)` (`eleccion: "automatica"`, `aplicados: true`,
`curvas_visibles: true`) y crea `Terreno` con ese estilo, 9 puntos y 8 triángulos (pasos 1 y 2). Había otro estilo con
esos intervalos, `Contours 1m and 5m (Design)` (`otros_que_coinciden`), y ganó el de la familia del estilo por defecto
(`Background`). En este dibujo el estilo por defecto es `Contours 2m and 10m (Background)`, **no**
`Contours 5m and 25m (Background)` como suponía el guion. Con `estilo` indicado lo respeta: `Terreno 2` queda con
`Contours 5m and 25m (Background)` y `aplicados: false` (paso 4). Con 0.37 y 3.7, que ningún estilo tiene, usa el estilo
por defecto (`eleccion: "por_defecto"`, paso 5). `leer_historial` no trae ninguna lectura parcial (paso 6). **Hallazgo
menor** (pasos 2 y 4): el aviso `No se pudo releer el estilo de la superficie creada (Entity.StyleId):
'intervalos_curvas' usa el estilo previsto.` (fila de `CivilDocument.Styles.SurfaceStyles`). La confirmación visual de
las curvas en pantalla (paso 3) quedó pendiente de Jose.

Escrita el 14/11/2026 sin Civil 3D y **sin el catálogo en la sesión de desarrollo**: lo que dice el catálogo lo consultó
la **sesión orquestadora** el 14/11/2026 (18:16). `crear_superficie_tin`, con `intervalo_curvas_menor`/`intervalo_curvas_mayor`
y **sin** `estilo`, recorre los estilos de superficie del dibujo y crea la superficie con uno cuyos intervalos coincidan
(±0,001) y que dibuje esas curvas en planta; con `estilo`, lo respeta siempre y solo avisa. Todo es **lectura** de
estilos: ningún estilo se modifica ni se crea. La elección (tolerancia, familia, desempate y textos) está en
`ArbaMcp.Nucleo.SuperficieTin.ElegirEstilo` y se prueba sin Civil 3D. Cada lectura nueva va dentro de un `try`: si falla,
la herramienta sigue con una regla más simple y lo anota en el historial (`leer_historial`). Decide la validación
`herramientas-dev/VALIDACION_1172.md`.

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| método | `CivilDocument.Settings.GetSettings<SettingsSurface>()` → `Styles` (`SettingsSurface+SettingsStyles`; ojo: `Styles`, **no** `StyleSettings`) → `SurfaceStyleId.Value` (`PropertyObjectId`) y `Surface.Value` (`PropertyString`, el nombre) | 2027 | `crear_superficie_tin` (estilo por defecto del dibujo para la regla de la familia; el nombre se lee del id con `DBObject.Name` y, si no sale, de `Surface.Value`) | confirmado en el catálogo (consulta de la orquestadora, 14/11/2026); **ejecutado en Civil 3D 2027** (informe 1.17.2, pasos 1, 5 y 6, 14/11/2026): lee `Contours 2m and 10m (Background)` como estilo por defecto (el de ese dibujo, no el `5m and 25m` que suponía el guion), lo usa en el paso 5 (`eleccion: "por_defecto"`) y su familia decide el desempate del paso 1; `leer_historial` sin `no se pudo leer el estilo de superficie por defecto` |
| método | `SurfaceStyle.GetDisplayStylePlan(SurfaceDisplayStyleType)` → `DisplayStyle`; `DisplayStyle.Visible` (bool) | 2027 | `crear_superficie_tin` (si el estilo dibuja en planta las curvas menores y mayores; los que se sabe que las ocultan se descartan). Se llama **por reflexión** (`Api.IntentarInvocar`) con el valor del enumerado por nombre, para no depender de su espacio de nombres | confirmado en el catálogo (consulta de la orquestadora, 14/11/2026); **ejecutado en Civil 3D 2027** (informe 1.17.2, pasos 1 y 6, 14/11/2026: `curvas_visibles: true` y ninguna `lectura parcial` en `leer_historial`). `descartados_sin_curvas_visibles` salió `[]`: ningún estilo con 1 y 5 m oculta las curvas en ese dibujo, así que el caso `Visible = false` sigue **por verificar** |
| enumerado | `SurfaceDisplayStyleType.MinorContour`, `SurfaceDisplayStyleType.MajorContour` | 2027 | `crear_superficie_tin` (componentes cuya visibilidad se lee) | el catálogo **no da los valores** del enumerado; se resuelven por nombre (sin distinguir mayúsculas). **Ejecutado en Civil 3D 2027** (informe 1.17.2, paso 1, 14/11/2026): los dos valores existen, porque `curvas_visibles` sale `true` y no `null` |
| método estático | `TinSurface.Create(string, ObjectId styleId)` | 2027 | `crear_superficie_tin` (desde 1.17.2 es el camino principal cuando se piden intervalos sin `estilo` y algún estilo coincide) | ya estaba en 1.7.0 como **por verificar** (nunca se había ejecutado: la validación 1.7.0 solo lo simuló); **ejecutado en Civil 3D 2027** (informe 1.17.2, pasos 2 y 4, 14/11/2026): `Terreno` con `Contours 1m and 5m (Background)` (9 puntos, 8 triángulos, copia `terminada`) y `Terreno 2` con el estilo indicado `Contours 5m and 25m (Background)` |
| propiedad | `CivilDocument.Styles.SurfaceStyles` (enumeración de `ObjectId`), `Autodesk.Civil.DatabaseServices.DBObject.Name`, `SurfaceStyle.ContourStyle` → `MinorContourInterval`/`MajorContourInterval` (lectura), `Entity.StyleId`/`StyleName` (por reflexión) | 2027 | `crear_superficie_tin` (ahora sobre **todos** los estilos del dibujo, y sobre el estilo releído de la superficie creada para calcular `aplicados`) | ejecutados en Civil 3D 2027 (1.7.0 y 1.10.1); sobre todos los estilos, **ejecutado** (informe 1.17.2, paso 1, 14/11/2026: encuentra los dos estilos de 1 y 5 m, `Contours 1m and 5m (Background)` y `(Design)`, con `estilo_menor: 1` y `estilo_mayor: 5`). **La relectura del estilo de la superficie creada falló** (pasos 2 y 4): aviso `No se pudo releer el estilo de la superficie creada (Entity.StyleId): 'intervalos_curvas' usa el estilo previsto.` Falla `Entity.StyleId` por reflexión (`Api.Leer<ObjectId>(superficie, ..., "StyleId")`) o la lectura de los intervalos de ese id: cuál de los dos, **por verificar**. `despues.estilo` dio el estilo esperado, pero sale de `StyleName` por reflexión o, si no, del estilo previsto, y el informe no permite distinguirlo |
| — | `SurfaceStyle.GetDisplayStyleModel(...)`, `GetDisplayStyleSection()`; asignar `MinorContourInterval`/`MajorContourInterval` | 2027 | — | **no se usan**: solo cuenta la vista en planta, y el plugin **nunca** cambia un estilo (cambiaría todas las superficies que lo usan) |

## 1.17.5 (correcciones de `ejecutar_codigo`: qué creó el script, diagnóstico de Deshacer y alias `TransactionManager`): escrita sin compilar

Escrita el 15/11/2026 sin Civil 3D, **sin el catálogo en la sesión de desarrollo** (lo consultó la **sesión
orquestadora** el 15/11/2026) y **sin poder compilar** (el contenedor no tenía red para .NET: lo compila la integración
continua). Sale del informe de `VALIDACION_116.md` con la 1.17.4 (`informe_validacion_116_20261114.md`): en los pasos
4b (simulación) y 5a (escritura real) la línea de `F.Agregar` salió con `objetos_creados: 0` y `datos.objetos.creados:
[]`, aunque existía (el paso 5c contó N0 + 1), y un `_.UNDO 1` después de 5a no la quitó. **Ningún miembro nuevo de la
API sin sustituto**: `Transaction.GetAllObjects()`, `DBObject.IsNewObject`/`IsModified`/`IsErased`,
`ObjectId.IsValid`/`IsErased`/`ObjectClass` y los tres eventos ya estaban en uso; cambia **dónde y cuándo** se leen. La
combinación de las fuentes está en `ArbaMcp.Nucleo.CodigoCambios` y se prueba sin Civil 3D. Decide la validación
`herramientas-dev/VALIDACION_1175.md`.

**Validada el 16/11/2026** (`informes/informe_validacion_1175_20261116.md`, con `main` en `ae1edfb`, la 1.17.5, sobre
`PRUEBA_1175.dwg`, una copia nueva de `PRUEBA_EVALUACION_BASE.dwg`, `ARBA_MCP_CODIGO=1`): los pasos decisivos 0, 4, 5,
6, 8 y 10 dieron OK. La línea de `F.Agregar` sale con `despues.objetos_creados: 1` en la simulación (paso 4, handle
`746B`) y en la escritura real (paso 6, `746C`, `mensaje` «... 1 objeto(s) creado(s), 1 modificado(s) y 0
borrado(s).»), y en los dos casos **solo la ve la fuente `fachada`** (`creados_por: "fachada"`). Sin tocar la vista, **un
solo `_.UNDO 1` quita la línea** (paso 8: el conteo vuelve a N0 = 0). El paso 9 confirma la hipótesis del zoom: un
`_.ZOOM _E` deja su entrada `Zoom` encima de la `Executefunction` y el primer `_.UNDO 1` deshace el zoom, no la línea.
El «hallazgo» del 9d es del guion, no del plugin: el conteo del 9c es otra llamada a `ejecutar_codigo` y su simulación
deja su propia `Executefunction` (la excepción de esta herramienta, sección 1.16.0), así que hizo falta `_.UNDO 2`.
El alias `TransactionManager` compila sin CS0104 (paso 10). `backups\`: una copia nueva en el paso 3 y reutilizada
después.

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| comportamiento | `Transaction.GetAllObjects()` de la transacción del plugin **después** de confirmar en ella `F.Tr`: no lista lo que se abrió o creó en `F.Tr`, o `IsNewObject` falla en esos objetos | 2027 | `ejecutar_codigo` (fuente `transaccion_plugin`, el camino de la 1.16.0) | **confirmado en Civil 3D 2027** (informe 1.17.5, pasos 3, 4 y 6, 16/11/2026): `transaccion_plugin` da `objetos: 0`, `creados: 0`, `errores: 0` en los tres pasos. La colección viene **vacía**: no lista nada de lo abierto o creado en `F.Tr`. Por eso falló la 1.16.0 |
| método | `Transaction.GetAllObjects()` de `F.Tr` **antes** de confirmarla, con `IsNewObject`, `IsModified` e `IsErased` de cada objeto | 2027 | `ejecutar_codigo` (fuente `transaccion_script`, desde 1.17.5) | **ejecutado en Civil 3D 2027** (informe 1.17.5, pasos 3, 4 y 6, 16/11/2026), pero **no detecta lo creado**: con la línea, `objetos: 3`, `creados: 0`, `modificados: 2`, `errores: 0` (en el paso 3, solo lectura, `objetos: 7` y todo en 0). La colección trae objetos, pero `IsNewObject` no marca la línea: ninguna fuente salvo `fachada` la ve. Por qué, sin aclarar (no bloquea: `fachada` basta para lo que añade `F.Agregar`) |
| comportamiento | Eventos `Database.ObjectAppended`, `ObjectModified` y `ObjectErased` de objetos abiertos en una transacción: AutoCAD los manda al **terminar la transacción exterior** (al cerrar los objetos), no durante el script | 2027 | `ejecutar_codigo` (fuentes `eventos` y `eventos_al_cerrar`) | **confirmado en Civil 3D 2027** (informe 1.17.5, pasos 4 y 6, 16/11/2026): durante el script `eventos` da todo 0; al cerrar la transacción llegan. Paso 6, `momento: "al confirmar"`: `creados: 1`, `modificados: 2`, `borrados: 0`. Paso 4, `momento: "al abortar"`: `creados: 1`, `modificados: 1`, `borrados: 1` (al abortar, la línea se borra) |
| comportamiento | Manejadores enganchados **durante** `Transaction.Commit()`/`Abort()` de la transacción del plugin que solo leen `ObjectEventArgs.DBObject.ObjectId` (ni abren ni cambian nada) | 2027 | `ejecutar_codigo` (`eventos_al_cerrar`; se desactivan con `VigilarEventosAlCerrar = false` en `Herramientas.Codigo.cs`) | **ejecutado en Civil 3D 2027** (informe 1.17.5, pasos 4 y 6, 16/11/2026): `eventos_al_cerrar.errores: 0` y Civil 3D estable durante toda la validación |
| método | `DBObjectCollection.Dispose()` (de `DisposableWrapper`) sobre la colección de `Transaction.GetAllObjects()`, después de copiar los `ObjectId` (libera la colección, no los objetos, que siguen en su transacción) | 2027 | `ejecutar_codigo` (dos colecciones por ejecución: `F.Tr` y la del plugin) | **ejecutado en Civil 3D 2027** (informe 1.17.5, pasos 3, 4 y 6, 16/11/2026): sin error y Civil 3D estable (un fallo de `Dispose` se ignora, así que esto solo dice que no hubo problemas visibles) |
| propiedad | `ObjectId.ObjectClass` → `RXClass.Name` (clase sin abrir el objeto) | 2027 | `ejecutar_codigo` (aviso de objetos que solo vieron los eventos al cerrar) | `ObjectClass` ya en uso en otras herramientas (búsqueda de alineamientos y corredores, con `IsDerivedFrom`); `Name`, por verificar (solo sale en ese aviso, que no salió en la validación 1.17.5: `fachada` ya veía la línea) |
| comportamiento | `ObjectId` de un objeto creado en una transacción **abortada**: `IsValid`/`IsErased` y `Transaction.GetObject` en una transacción nueva | 2027 | `ejecutar_codigo` (desde 1.17.5 la simulación relee lo creado para el aviso «ATENCIÓN: ... siguen en el dibujo») | **ejecutado en Civil 3D 2027** (informe 1.17.5, pasos 4 y 5, 16/11/2026): sin aviso `ATENCIÓN` tras abortar y la cuenta siguiente da N0 = 0 (`de_cache: true`) |
| variable del sistema | `CMDNAMES` (texto), `UNDOCTL` (suma de 1 activado, 2 un solo comando, 4 Auto, 8 grupo activo, 16 zoom y encuadre agrupados, 32 propiedades de capa agrupadas) y `DBMOD`, leídas con `Application.GetSystemVariable` dentro del pseudocomando | 2027 | `ejecutar_codigo` (`datos.deshacer`; aviso si el deshacer está desactivado o limitado a un comando) | `GetSystemVariable` ejecutado en Civil 3D 2027 (`CMDACTIVE`, desde 1.2.2); estas tres variables, **ejecutadas en Civil 3D 2027** (informe 1.17.5, pasos 3, 4 y 6, 16/11/2026): `CMDNAMES` = `EXECUTEFUNCTION`, `UNDOCTL` = `53` (1 + 4 + 16 + 32: «deshacer activado; Auto; zoom y encuadre agrupados; propiedades de capa agrupadas») antes y después, y `DBMOD` de 0 a 1 en la primera escritura (paso 4) y 1 → 1 en el paso 6 |
| tipo | `Autodesk.AutoCAD.ApplicationServices.TransactionManager` (accoremgd), derivada de `Autodesk.AutoCAD.DatabaseServices.TransactionManager` (acdbmgd) | 2027 | `ejecutar_codigo` (alias `TransactionManager` de los using por defecto, `CodigoCompilador.UsingsPorDefecto`) | confirmado en el catálogo (orquestadora, 15/11/2026: tabla `tipos`, la de `DatabaseServices` con base `RXObject`); **ejecutado en Civil 3D 2027** (informe 1.17.5, paso 10, 16/11/2026): el script con `TransactionManager a = F.Db.TransactionManager;` y `F.Doc.TransactionManager` compila sin CS0104 y da `resultado: true`, `cambios: []` |
| comportamiento | Qué deshizo el `_.UNDO 1` del paso 5b de `VALIDACION_116.md` (la línea de 5a siguió en el dibujo). Hipótesis: el `ZOOM` → `Extensión` que el paso 5a pedía a Jose entre 5a y 5b, que deja su propia entrada en Deshacer (como el `_.ZOOM` de los informes 1.12.0 y 1.14.1). El código no deja ninguna entrada después de la escritura: la relectura va dentro del mismo pseudocomando y `leer_log` no toca AutoCAD | 2027 | `ejecutar_codigo` (regla 4.5: una sola entrada `Executefunction`) | **confirmado en Civil 3D 2027** (informe 1.17.5, pasos 6 a 9, 16/11/2026): sin zoom, un `_.UNDO 1` deja N0 (paso 8); con `_.ZOOM _E` en medio, el menú Deshacer muestra `Zoom` sobre `Executefunction` y el primer `_.UNDO 1` deshace el zoom (paso 9c: N0 + 1). El paso 5c de la 116 deshizo el zoom. Ojo: cada simulación de `ejecutar_codigo` (también un conteo) deja su propia `Executefunction` |

## 1.17.6 (relectura del estilo en `crear_superficie_tin` y `solo_lectura` en `ejecutar_codigo`): escrita sin Civil 3D

Escrita el 17/11/2026 sin Civil 3D y **sin el catálogo en la sesión de desarrollo** (lo consultó la **sesión
orquestadora** el 17/11/2026); compilada y probada en la nube (`dotnet test ArbaMcp.Pruebas` y `CompilarSinCivil`).
Sale de dos hallazgos: el aviso `No se pudo releer el estilo de la superficie creada (Entity.StyleId)` del informe 1.17.2
(pasos 2 y 4) y, en el informe 1.17.5 (16/11/2026), que cada simulación de `ejecutar_codigo`, también un simple
conteo, deja su entrada `Executefunction` en Deshacer y hace copia de seguridad. **Ningún miembro nuevo de la API en el
plugin sin sustituto**: cambia **cómo** se lee `StyleId` (enlace directo en vez de reflexión) y **dónde** corre un
script de solo lectura (contexto de aplicación con bloqueo de lectura, como las simulaciones de las demás
herramientas). Las reglas y los textos de solo lectura están en `ArbaMcp.Nucleo` (`CodigoReglas`, `CodigoRevisor`,
`CodigoSoloLectura`) y se prueban sin Civil 3D. Después, el dueño aprobó tres propuestas en la misma rama y versión: la
misma relectura del estilo en `crear_alineamiento_desde_polilinea`, `crear_perfil_terreno_y_vista`, `crear_rasante` y
`calcular_volumenes` (`ArbaMcp.Nucleo.RelecturaEstilo`), `solo_lectura` en `ejecutar_receta` (puente) y bloquear en
`ejecutar_codigo`, también sin `solo_lectura`, `Database.AddDBObject` y otros métodos de `Database` que trabajan fuera de
la transacción. Decide la validación `herramientas-dev/VALIDACION_1176.md`.

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| comportamiento | `Api.Leer<ObjectId>(superficie, ..., "StyleId")` por reflexión sobre una `TinSurface`: `Type.GetProperty("StyleId")` encuentra el `StyleId` que `Autodesk.Civil.DatabaseServices.Surface` vuelve a declarar **solo de escritura** (`CanRead = false`) y devuelve `ObjectId.Null` sin error | 2027 | `crear_superficie_tin` hasta la 1.17.5 (relectura del estilo de la superficie creada) | **causa confirmada en el catálogo** (consulta de la orquestadora, 17/11/2026): cadena `TinSurface` → `Surface` → `Civil.DatabaseServices.Entity` → `Aec.DatabaseServices.Entity` → `Curve`; `TinSurface` no declara `StyleId`/`StyleName`; `Surface.StyleId` es de solo escritura; `Civil.DatabaseServices.Entity.StyleId`, `StyleName` y `Name` y `Aec.DatabaseServices.Entity.StyleId` son de lectura y escritura. Es el mismo fallo que `StyleBase.Name` (1.10.1). Ya no se usa en `crear_superficie_tin` |
| propiedad | `Autodesk.Civil.DatabaseServices.Entity.StyleId` y `StyleName` (lectura) con **enlace directo** sobre una `TinSurface` (`((Civ.Entity)superficie).StyleId`), y el nombre del estilo con `Autodesk.Civil.DatabaseServices.DBObject.Name` | 2027 | `crear_superficie_tin` (desde 1.17.6: `despues.estilo`, `intervalos_curvas` con el estilo releído y la verificación «estilo releído = elegido») | getters confirmados en el catálogo (orquestadora, 17/11/2026); el mismo patrón con `SectionView` está ejecutado en Civil 3D (`crear_secciones`, informe 1.13.0). Sobre `TinSurface`, **ejecutado en Civil 3D 2027 el 17/11/2026** (informes 1176 y 1176_b, pasos 3 y 4: `Contours 1m and 5m (Background)` y `Contours 5m and 25m (Background)` releídos, sin el aviso de `Entity.StyleId`) |
| comportamiento | `Entity.StyleName` por reflexión (`Api.Leer<string>(..., "StyleName")`) en `crear_alineamiento_desde_polilinea`, `crear_perfil_terreno_y_vista` (perfil y vista), `crear_rasante` y `calcular_volumenes`, con el estilo previsto como respaldo | 2027 | esas cuatro herramientas hasta la 1.17.5 | **causa confirmada en el catálogo** (orquestadora, 17/11/2026): `Alignment`, `Profile` y `ProfileView` vuelven a declarar `StyleId` y `StyleName` **solo de escritura**; `Surface` solo `StyleId` (`TinVolumeSurface` no redeclara nada). La reflexión caía en esas propiedades y la respuesta repetía el estilo previsto sin decirlo (por eso los informes 1.8.0, 1.9.0, 1.10.0 y 1.14.0 no lo distinguían). Ya no se usa |
| propiedad | `Autodesk.Civil.DatabaseServices.Entity.StyleId` y `StyleName` (lectura) con **enlace directo** (`LeerEstiloDe`: `o is Civ.Entity` → `StyleId` → `DBObject.Name`, o `StyleName`) sobre `Alignment`, `Profile`, `ProfileView` y `TinVolumeSurface` | 2027 | `crear_alineamiento_desde_polilinea`, `crear_perfil_terreno_y_vista`, `crear_rasante` y `calcular_volumenes` (desde 1.17.6: `estilo` releído; aviso si no se puede; error si es otro que el pedido) | herencia confirmada en el catálogo (orquestadora, 17/11/2026): `Alignment` y `Profile` → `Feature` → `Civil.Entity`; `ProfileView` → `Graph` → `GeoEntity` → `Civil.Entity`; `TinVolumeSurface` → `Surface` → `Civil.Entity`; en `Civil.Entity`, `StyleId` y `StyleName` son de lectura y escritura. Sobre `Alignment`, `Profile` y `ProfileView`, **ejecutado en Civil 3D 2027 el 17/11/2026** (informe 1176_b, pasos 13, 14 y 15: `Proposed`, `Perfil del terreno existente`, `Profile View` y `Design Profile`, sin avisos); sobre `TinVolumeSurface`, por verificar en la próxima validación del flujo completo |
| método | `Document.LockDocument(DocumentLockMode.Read, null, null, false)` en contexto de aplicación, alrededor de las dos transacciones de `ejecutar_codigo` | 2027 | `ejecutar_codigo` con `solo_lectura=true` (desde 1.17.6) | el mismo bloqueo de las simulaciones de `Escritura.CrearObjeto`, ejecutado en Civil 3D (1.3.1: ni las lecturas ni las simulaciones dejan entrada en Deshacer). Con un script: **ejecutado en Civil 3D 2027 el 17/11/2026** (informes 1176 y 1176_b, paso 7: sin entrada nueva en el menú Deshacer, sin archivo nuevo en `backups\` y `copia: null`; paso 10: tras varias llamadas de solo lectura, un solo `_.UNDO 1` quitó la línea del paso 6) |
| comportamiento | Qué hace AutoCAD si un script intenta escribir con el documento bloqueado para lectura: abrir para escritura (se espera `eLockViolation`) o cambiar un objeto abierto para lectura (se espera `eNotOpenForWrite`) | 2027 | `ejecutar_codigo` con `solo_lectura=true` (capa 2; el error se reconoce por el texto: `LockViolation`, `NotOpenForWrite`, `WasOpenedForRead`) | **dos cosas distintas** (auditoría de la ronda C, 17/11/2026): (1) cambiar un objeto abierto para lectura da `eNotOpenForWrite` con **cualquier** bloqueo: lo comprueba `VALIDACION_1176.md`, paso 9, con `Curve.Extend` (texto literal «por anotar»); (2) el **bloqueo de lectura** en sí (`eLockViolation` al abrir para escritura) **no tiene forma conocida de probarse**: todas las maneras conocidas de abrir para escritura las rechazan antes las reglas de compilación, y probarlo exigiría saltárselas. Queda **por verificar sin vector conocido**. **(1) refutado el 17/11/2026**: con `Curve.Extend`, Civil 3D 2027 no dio `eNotOpenForWrite`, se cerró (ver la sección 1.19.1). Desde la 1.19.1 esta capa ya no se prueba a propósito: la capa 1 rechaza todo método que no sea de lectura |
| método | `Curve.Extend(bool extendStart, Point3d toPoint)` y `Curve.Extend(double newParameter)` | 2027 | ninguna herramienta: solo el script del paso (c) de `VALIDACION_1176.md`, como escritura que las reglas de compilación de solo lectura no reconocen | confirmados en el catálogo (orquestadora, 17/11/2026). `Curve.ReverseCurve()` y `Entity.TransformBy(Matrix3d)` también existen y caen en los prefijos `Reverse` y `Transform`; `Line.StartPoint`/`EndPoint` son de lectura y escritura (asignarlas cae en la regla de asignación; está en las pruebas) |
| variable del sistema | `DBMOD` antes y después de un script de solo lectura, en contexto de aplicación | 2027 | `ejecutar_codigo` con `solo_lectura=true` (capa 5: si cambia, error «ATENCIÓN») | `GetSystemVariable("DBMOD")` ejecutado en Civil 3D dentro del pseudocomando (informe 1.17.5: 0 → 0 en un conteo simulado); en contexto de aplicación, **ejecutado en Civil 3D 2027 el 17/11/2026** (informe 1176, paso 7: 17 → 17; informe 1176_b, pasos 7 y 10: 1 → 1) |
| enumerado | `OpenMode.ForRead` (comparado por el campo del enumerado, no por su número) | 2027 | `ejecutar_codigo` con `solo_lectura=true` (capa 1: toda expresión `OpenMode` tiene que ser la constante `ForRead`) | `OpenMode` en uso desde 1.0; la regla no depende de los valores numéricos |
| método | `Database.AddDBObject(DBObject appendIt)` → `ObjectId` (única sobrecarga) | 2027 | `ejecutar_codigo`: **no compila** desde 1.17.6, también sin `solo_lectura` (categoría «transacción»: hace residente un objeto fuera de la transacción; al abortar una simulación quedaría en el dibujo) | nombre confirmado en el catálogo (orquestadora, 17/11/2026). Solo lo usa la lista blanca. Rechazo **comprobado en Civil 3D 2027 el 17/11/2026** (informe 1176_b, paso 17a: `[bloqueado: transacción] ... Database.AddDBObject`) |
| método | `Database.Insert` (3 sobrecargas), `DeepCloneObjects`, `WblockCloneObjects`, `EraseEmptyObjects`, `ReclaimMemoryFromErasedObjects` (categoría «transacción»), `Wblock` (4 sobrecargas) y `BindXrefs` (categoría «documentos») | 2027 | `ejecutar_codigo`: **no compilan** desde 1.17.6 | propuestos por la orquestadora a partir del catálogo (17/11/2026). `Database.AttachXref` ya estaba bloqueado por su parámetro `fileName`; `Database.ReadDwgFile`, `Save` y `SaveAs` también. `Database.Purge` (2 sobrecargas) **sigue permitido**: solo quita de la colección los ids que no se pueden purgar; borrar exige `Erase`, que pasa por la transacción. `Database.Insert` se bloquea por decisión de la orquestadora (añade al dibujo objetos de otra base, como `AddDBObject`); la prueba de la 1.16.0 que lo usaba como ejemplo de parámetro `blockName` que no es un archivo conserva su intención con un método falso de la biblioteca de prueba |
| tipo y método | `LayoutManager` (`Current`, `CreateLayout`, `DeleteLayout`, `CurrentLayout` de escritura), `LayerStateManager` (`SaveLayerState`, `DeleteLayerState`), `ObjectContextManager`, `ObjectContextCollection` y `DataLinkManager` (heredan de `RXObject`, no de `DBObject`) | 2027 | `ejecutar_codigo` con `solo_lectura=true`: desde la auditoría de la ronda C cuentan como tipos del dibujo (prefijos y asignaciones) | existen en el catálogo (auditoría de la ronda C, 17/11/2026); solo los usa la lista blanca. Rechazo de `LayoutManager.Current.DeleteLayout` **comprobado en Civil 3D 2027 el 17/11/2026** (informes 1176 y 1176_b, paso 8d; la presentación sigue en el dibujo) |
| método | `DBObject.DeepClone`, `WblockClone`, `Close`, `Cancel`, `DowngradeOpen`, `CopyFrom` y `DisableUndoRecording`; `Database.XBindXrefs`, `DetachXref`, `ReloadXrefs`, `UnloadXrefs`, `ResolveXrefs`, `RestoreOriginalXrefSymbols`, `RestoreForwardingXrefSymbols`, `EvaluateFields` y `DisableUndoRecording` | 2027 | `ejecutar_codigo`: con `solo_lectura` no compilan (auditoría de la ronda C, I3); en todo modo no compilan las referencias externas de `Database` (documentos; `RestoreOriginalXrefSymbols` y `RestoreForwardingXrefSymbols` desde la segunda revisión, n1) y `DisableUndoRecording` (transacción) (I6); `EvaluateFields`, solo con `solo_lectura` (segunda revisión, n2) | existen en el catálogo (auditoría de la ronda C, 17/11/2026); solo los usa la lista blanca. Rechazo de `XBindXrefs` y `DetachXref` **comprobado en Civil 3D 2027 el 17/11/2026** (informe 1176_b, paso 17b: `[bloqueado: documentos]`) |

## 1.19.1 (`solo_lectura` de `ejecutar_codigo`: solo métodos de lectura en los objetos del dibujo): escrita sin Civil 3D

Escrita el 17/11/2026 sin Civil 3D, **con el catálogo de `memoria-firma` en la sesión** (commit `518fa70`), y probada en
la nube (`dotnet test ArbaMcp.Pruebas`). Sale del informe de la ronda C (`VALIDACION_1176.md`, paso 9, con la 1.19.0): el
script con `solo_lectura=true` que llamaba a `Curve.Extend` sobre una línea abierta para lectura **cerró Civil 3D** (el
puente respondió «Error de conexión» a los 19759 ms y Autodesk generó un informe de error, CER). **Ningún miembro nuevo
de la API en el plugin**: solo cambia la regla de compilación de solo lectura (`CodigoReglas.MetodosDeLectura`,
`PrefijosDeLectura` y `EsMetodoDeLectura`), sin sustitutos nuevos. Decide `VALIDACION_1176.md`, paso 9.

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| comportamiento | `Curve.Extend(bool extendStart, Point3d toPoint)` sobre una `Line` abierta para lectura (`F.Abrir<Entity>`), con el documento bloqueado para lectura en contexto de aplicación | 2027 | `ejecutar_codigo` con `solo_lectura=true` (1.19.0) | **ejecutado en Civil 3D 2027 el 17/11/2026**: **cierra Civil 3D** (no hay `eNotOpenForWrite`; informe `informe_validacion_1176_20261117.md`, paso 9). Desde la 1.19.1 no compila con `solo_lectura`: **comprobado el 17/11/2026** (informe 1176_b, paso 9: `Línea 5, columna 3: [bloqueado: solo lectura] ...Curve.Extend`, Civil 3D sigue abierto) |
| método | Lecturas sin prefijo de lectura permitidas con `solo_lectura` (`CodigoReglas.MetodosDeLectura`): `Alignment.PointLocation`, `StationOffset`, `StationOffsetAcceptOutOfRange`, `DistanceToAlignment`; `Profile.ElevationAt`, `GradeAt`; `AlignmentEntityCollection.EntityAtId`, `EntityAtStation`; `ProfileEntityCollection.EntityAtId`; `AlignmentEntity`/`AlignmentSubEntity`/`ProfileEntity.DesignChecks`; `BaseBaseline.SortedStations`, `StationOffsetElevationToXYZ`; `AppliedAssemblyCollection.Stations`; `AppliedSubassemblyCollection.ObjectIds`; `OffsetBaseline.MainBaselineStationToOffsetBaselineStation`, `OffsetBaselineStationToMainBaselineStation`; `OffsetBaselineCollection.OffsetBaselineNames`; `TinSurface`/`GridSurface`/`ITerrainSurface.SampleElevations`; `TinSurface.IdentifyFeatureTypeAtXY`; `CorridorSurface.LinkCodes`, `PointCodes`, `FeatureLineCodes`, `FeatureLineCodeIsBreak`; `CorridorSurfaceBoundaryCollection.BoundaryNames`; `BaselineFeatureLines.CodeNames`; `CorridorSurfaceCollection.SurfaceNames`; `CorridorSurfaceMaskCollection.MaskNames`; `CorridorSurfaceBaseMask.PolygonPoints`; `SurfacePartialReferenceBoundaryMgr.ReferenceBoundaryIds`; `AutoCorridorFeatureLine.SourceObjectName`; `BaselineRegion.AdditionalStations`; `DBDictionary.NameAt`; `IndexOf` de las colecciones de AutoCAD | 2027 | `ejecutar_codigo` con `solo_lectura=true` (desde 1.19.1) | nombres, tipos y firmas **confirmados en el catálogo** (17/11/2026). Que solo leen: por la firma (devuelven un valor o rellenan parámetros `ref`/`out`); `PointLocation`, `StationOffset`, `ElevationAt` y los códigos de `CorridorSurface`, además, **ejecutados en Civil 3D** por el plugin. El resto, **por verificar** con un script de solo lectura |
| método | `Editor.WriteMessage(string)` | 2027 | `ejecutar_codigo` con `solo_lectura=true`: **permitido** desde 1.19.1 (solo escribe en la línea de comandos) | **no aparece en el catálogo** (la tabla de `Editor` solo trae `Get...`, `Command`, `Drag`, `DrawVector`...), pero el plugin lo usa desde siempre en `Cinta.cs` (comando `ARBAMCP`) y funciona en Civil 3D 2027: el catálogo lo omite. Con `solo_lectura`, **ejecutado en Civil 3D 2027 el 17/11/2026** (informe 1176_b, paso 9b: `Prueba 1.19.1` en la línea de comandos) |

## Ronda C (17/11/2026): qué quita `_.UNDO 1` sin zoom

Validación de la ronda C con la 1.19.1 (`informe_validacion_deshacer_20261117.md`, parte 4 de `VALIDACION_RONDA_C.md`),
sobre `PRUEBA_DESHACER.dwg`. Entre cada creación y su `_.UNDO 1` no hubo zoom, encuadre, regeneración ni otro comando;
antes de cada `_.UNDO 1`, la entrada de arriba del menú Deshacer era `Executefunction`. **Ningún miembro nuevo de la API.**

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| comando | `_.UNDO 1` enviado por `ejecutar_comando` justo después de `crear_superficie_tin`, `crear_alineamiento_desde_polilinea`, `crear_perfil_terreno_y_vista`, `crear_superficies_corredor` y `calcular_volumenes`, sin zoom de por medio | 2027 | esas cinco herramientas | **ejecutado en Civil 3D 2027 el 17/11/2026**: **quita lo creado en los cinco casos** (la TIN `Terreno`; el `Eje 1`; el perfil `Terreno - Terreno` y su vista; las superficies `Corredor 1 - Top` y `Corredor 1 - Datum`; la superficie de volumen), cada uno desaparece de su `listar_*`. Contradice lo anotado para la 1.7.0 (TIN), la 1.12.0 (Top y Datum), la 1.14.0 (volumen) y la 1.14.1 (perfil): en esas pruebas el zoom dejaba su propia entrada y el `_.UNDO 1` deshacía esa. No hace falta un deshacer propio de superficies |

## 1.19.2 (`ejecutar_codigo` sin `solo_lectura`: un cambio sobre un objeto abierto para lectura no compila): escrita sin Civil 3D

Escrita el 17/11/2026 sin Civil 3D y **sin `memoria-firma` en la sesión** (los nombres de la lista de excepciones los
confirmó la orquestadora en el catálogo ese día), y probada en la nube (`dotnet test ArbaMcp.Pruebas`). Sale del mismo
hallazgo que la 1.19.1 (`Curve.Extend` sobre una línea abierta para lectura cerró Civil 3D), ahora **sin**
`solo_lectura`. **Ningún miembro nuevo de la API en el plugin**: solo la revisión al compilar
(`ArbaMcp.Nucleo/CodigoAperturas.cs` y `CodigoReglas.MetodosValidosSobreObjetoDeLectura`, nombres comparados como
texto), sin sustitutos nuevos. Decide `VALIDACION_1192.md`.

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| comportamiento | El análisis con las DLL reales: reconoce como aperturas para lectura `F.Abrir<T>(id)` de la Fachada real y `Transaction.GetObject` / `ObjectId.GetObject` con `OpenMode.ForRead` (todas sus sobrecargas: el método de Autodesk tiene un parámetro `OpenMode` y devuelve un `DBObject`) | 2027 | `ejecutar_codigo` sin `solo_lectura` (1.19.2) | **ejecutado en Civil 3D 2027 el 20/11/2026** con la 1.21.2 (`informe_validacion_1192_20261120.md`, con Civil 3D abierto): sin `solo_lectura` se rechazan al compilar `Curve.Extend` sobre una línea de `F.Abrir<Entity>(id)` (paso 3), la asignación `Entity.Layer` sobre otra de `F.Abrir<Entity>(id)` (paso 4a) y `DBObject.Erase` tras `F.Tr.GetObject(id, OpenMode.ForRead)` (paso 4b). `ObjectId.GetObject` no se probó: **por verificar** |
| comportamiento | `Curve.Extend(bool, Point3d)` sobre una `Line` abierta **para escritura** con `F.Abrir<Entity>(id, true)` en `F.Tr`, en una simulación de `ejecutar_codigo` | 2027 | `ejecutar_codigo` (el script corregido que propone el error nuevo) | **ejecutado en Civil 3D 2027 el 20/11/2026** con la 1.21.2 (`informe_validacion_1192_20261120.md`, paso 7): compila y en la simulación alarga la línea a 150; la transacción se aborta y la línea vuelve a medir 100. Civil 3D sigue abierto |
| método | `DBObject.UpgradeOpen()` sobre una `Line` abierta para lectura con `F.Abrir<Entity>(id)` en la transacción anidada `F.Tr`, antes de `Curve.Extend` | 2027 | `ejecutar_codigo`: la otra corrección que propone el error nuevo | nombre **confirmado en el catálogo**; **ejecutado en Civil 3D 2027 el 20/11/2026** con la 1.21.2 (`informe_validacion_1192_20261120.md`, paso 8): compila y en la simulación alarga la línea a 150 (vuelve a 100 al abortar), sin cerrar Civil 3D |
| método | Los que compilan sobre un objeto abierto para lectura (`CodigoReglas.MetodosValidosSobreObjetoDeLectura`): `DBObject.UpgradeOpen()`, `UpgradeFromNotify()`, `DowngradeOpen()`, `DowngradeToNotify(bool wasWritable)`; `RXObject.Clone()`; `DBObject.DeepClone(DBObject, IdMapping, bool)`, `WblockClone(RXObject, IdMapping, bool)`; `Entity.Explode(DBObjectCollection)`, `Highlight()` / `Highlight(FullSubentityPath, bool)`, `Unhighlight(...)` y `List()` | 2027 | `ejecutar_codigo` sin `solo_lectura` (1.19.2): no se rechazan sobre un objeto abierto para lectura (con `solo_lectura` siguen sin compilar, como en la 1.19.1) | nombres y firmas **confirmados en el catálogo** (orquestadora, 17/11/2026). Que valgan sobre un objeto abierto para lectura (cambian el modo de apertura, o leen el objeto y dejan el resultado en memoria): `UpgradeOpen()` **ejecutado en Civil 3D 2027 el 20/11/2026** (informe 1192, paso 8); los demás, **por verificar** en Civil 3D. `Close()` y `Cancel()` quedan **fuera a propósito** (ajuste de la orquestadora): sobre un objeto abierto por la transacción no deben llamarse, y sobre uno abierto para lectura se rechazan |
| comportamiento | Los subobjetos de Civil 3D que no son `DBObject` (`Corridor.Baselines`, `Baseline.BaselineRegions`, `BaselineRegion`, colecciones y entidades de un eje...) solo se pueden cambiar con su objeto abierto para escritura | 2027 | `ejecutar_codigo` sin `solo_lectura`: un cambio sobre un subobjeto de un objeto abierto para lectura no compila | es lo que hace el plugin desde siempre (abre el corredor para escritura antes de cambiar sus regiones u objetivos); qué hace Civil 3D si se cambia uno abierto para lectura, **por verificar** y **no se prueba a propósito** (podría cerrar Civil 3D, como `Curve.Extend`) |

## 1.19.3 (`crear_secciones`: nombre de grupo en otro eje y superficie del dibujo de cada sección): escrita sin Civil 3D

Escrita el 17/11/2026 sin Civil 3D y sin el catálogo en la sesión de desarrollo; compilada contra los sustitutos de
`CompilarSinCivil` y probada en la nube (`dotnet test ArbaMcp.Pruebas`). Sale de las propuestas pendientes del registro
de avance (propuesta de la hija de la 1.14.2). **Ningún miembro nuevo de la API ni sustituto nuevo**: usa miembros que
el plugin ya tenía, en usos nuevos. Decide `VALIDACION_1193.md` (pasos decisivos 4, 5 y 8).

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| comportamiento | `SampleLineGroup.Create(string, ObjectId)` con un nombre que ya usa un grupo de **otro** eje del dibujo | 2027 | `crear_secciones` (desde 1.19.3: primer intento con el nombre pedido; si lo rechaza por repetido, segundo intento con `<eje> - <nombre>` en la misma transacción) | **ejecutado en Civil 3D 2027 el 20/11/2026** con la 1.21.2 (`informe_validacion_1193_20261120.md`, paso 7): **lo rechaza** con «Sample line group name is duplicate.» y no deja nada; el plugin crea `Eje 2 - Muestreo 100` en la misma transacción. Los **grupos**, como las **líneas** (sección 1.14.2), no pueden repetir nombre en todo el dibujo. Repetir el nombre en el **mismo** eje sigue dando el error del plugin: «Ya existe el grupo de líneas de muestreo 'Muestreo 100' en el alineamiento 'Eje 1'…» (paso 8) |
| comportamiento | Un `SampleLineGroup.Create` rechazado no deja nada en el eje ni estropea la transacción: `Alignment.GetSampleLineGroupIds().Count` igual antes y después del intento, y un segundo `SampleLineGroup.Create` en la misma transacción crea el grupo | 2027 | `crear_secciones` (condición para el segundo intento, desde 1.19.3) | **ejecutado en Civil 3D 2027 el 20/11/2026** con la 1.21.2 (`informe_validacion_1193_20261120.md`): el `Create` rechazado no deja nada y el segundo, en la misma transacción, crea `Eje 2 - Muestreo 100` (paso 7); el grupo del Eje 1 queda intacto (paso 10); tras deshacer la creación, el Eje 2 queda con 0 grupos (pasos 11 y 12). `GetSampleLineGroupIds` ya está ejecutado (sección 1.13.0) |
| método | `SampleLine.GetSectionId(ObjectId)` con el id de cada **superficie muestreada** del grupo (el de `SectionSource.SourceId`: terreno y superficies de corredor; nunca con un corredor) | 2027 | `crear_secciones` (`datos.lineas[].secciones_detalle`, desde 1.19.3) | ejecutado en Civil 3D 2027 en `calcular_volumenes` (sección 1.14.2: 43 de 43 para `Terreno` y para `Corredor 1 - Datum`); en `crear_secciones`, con todas las superficies muestreadas, **ejecutado en Civil 3D 2027 el 20/11/2026** con la 1.21.2 (`informe_validacion_1193_20261120.md`, paso 3): 43 líneas y 215 secciones, 215 de 215 identificadas: 172 con `SampleLine.GetSectionId` (`Terreno`, `Terreno 2`, `Corredor 1 - Top` y `Corredor 1 - Datum`) y 43 con `Section.SourceId` (las del corredor), 0 sin identificar |
| propiedad | `Section.CorridorSurfaceId` | 2027 | `crear_secciones` (`secciones_detalle`, segundo intento de la identificación, desde 1.19.3) | confirmado en el catálogo (consulta de la orquestadora, 14/11/2026) y leído en `calcular_volumenes` (sección 1.14.2); su valor en las secciones de superficie de corredor, por verificar (con `GetSectionId` no hizo falta) |
| propiedad | `SampleLineGroup.Name` de los grupos de **todos** los ejes (`CivilDocument.GetAlignmentIds` → `Alignment.GetSampleLineGroupIds`) | 2027 | `crear_secciones` (nombre del grupo en otro eje, también con `simular=true`, desde 1.19.3; `datos.nombres.leidos.grupos`) | cada miembro, ejecutado (secciones 1.13.0 y 1.14.2); el recorrido ya se hacía para los nombres de las líneas |

## 1.20.0 (`listar_peralte` y `aplicar_peralte`: peralte del eje con valores explícitos): escrita sin Civil 3D

Escrita el 17/11/2026 sin Civil 3D y **sin el catálogo en la sesión de desarrollo** (no estaba `memoria-firma`): las
firmas las consultó la **sesión orquestadora** en el catálogo de Civil 3D 2027 el 17/11/2026. Compilada contra
sustitutos (`CompilarSinCivil`) y con la lógica que no toca Civil 3D probada en `ArbaMcp.Pruebas/PeraltePruebas.cs`.
**El catálogo no trae los valores de ningún enumerado**: el código no escribe ninguno. `listar_peralte` los lee de la DLL
con `Enum.GetNames` (`enumerados`) y `aplicar_peralte` acepta esos nombres y los resuelve en tiempo de ejecución (un
nombre que no existe responde error con la lista real). En los sustitutos van vacíos, como `SampleLineVertexSideType`.
La correspondencia de los conceptos de la DG-2018 con esos nombres (`PuenteMcp/norma_peralte.py`, `CORRESPONDENCIA`)
queda vacía hasta el paso 1 de `VALIDACION_120.md`. Decide `herramientas-dev/VALIDACION_120.md`.

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| enumerado | `Autodesk.Civil.SuperelevationCriticalStationType`, `SuperelevationAttainmentRegionType`, `SuperelevationCrossSegmentType` y `SuperelevationTransitionRegionType`; `Autodesk.Civil.DatabaseServices.SuperelevationType` (espacios de nombres del catálogo) | 2027 | `listar_peralte` (`enumerados`, `Enum.GetNames`), `aplicar_peralte` (nombres → valores) | **ejecutado en Civil 3D 2027 el 20/11/2026** con la 1.21.2 (`informe_validacion_120_20261120.md`, paso 2: `enumerados` completo; los nombres de cada uno están en la sección 1.21.2; `aplicar_peralte` los resolvió en la escritura del paso 4) |
| propiedad | `Alignment.SuperelevationCurves` (`SuperelevationCurveCollection`, solo lectura): enumerable (`IEnumerator<SuperelevationCurve>`), `Count`; dos indexadores `Item` (no se usan) | 2027 | `listar_peralte`, `aplicar_peralte` (lectura, comprobación «ya tiene peralte», relectura) | **ejecutado en Civil 3D 2027 el 20/11/2026** con la 1.21.2 (`informe_validacion_120_20261120.md`: paso 2, 2 curvas de peralte vacías en un eje recién creado; paso 4, las 2 curvas releídas tras escribir) |
| método | `SuperelevationCurveCollection.AddUserDefinedCurve(AlignmentSubEntity startSubEntity, AlignmentSubEntity endSubEntity)` → `SuperelevationCurve`, con la subentidad 0 del `AlignmentArc` del PI como inicio y fin | 2027 | `aplicar_peralte` (una curva de peralte por curva pedida) | por verificar: en la ronda D (20/11/2026, informe 120, pasos 3 y 4) las dos curvas fueron `curva_de_peralte: "existente"` (la curva vacía que crea Civil 3D con el eje, sección 1.21.2), así que **no se llamó**. Solo se usaría en un eje con un arco sin curva de peralte |
| — | `SuperelevationCurveCollection`: **ningún método para quitar curvas** (catálogo, 17/11/2026) | 2027 | — | por eso no hay `deshacer_peralte` en la 1.20.0 y `aplicar_peralte` rechaza un eje con peralte |
| propiedad | `SuperelevationCurve` (hereda de `SECurve`): `Name` (lectura/escritura; solo se lee), `StartStation`, `EndStation`, `CriticalStations` (`SuperelevationCriticalStationCollection`); `ParentAlignmentId` y `CANTCriticalStations` (ferroviario) no se usan | 2027 | `listar_peralte`, `aplicar_peralte` (las estaciones se añaden a `CriticalStations` de la curva que devuelve `AddUserDefinedCurve`) | **ejecutado en Civil 3D 2027 el 20/11/2026** con la 1.21.2 (`informe_validacion_120_20261120.md`, pasos 2 y 4): se leen las curvas y sus `CriticalStations`, y las 16 progresivas se añadieron a `CriticalStations` de las curvas existentes (desde la 1.21.2 no las de `AddUserDefinedCurve`). Los nombres y rangos de las curvas vacías, en la sección 1.21.2 |
| propiedad | `Alignment.SuperelevationCriticalStations` (`SuperelevationCriticalStationCollection`, solo lectura) | 2027 | `listar_peralte` (`estaciones_del_eje`), `aplicar_peralte` (comprobación «ya tiene peralte»; aviso si su número no coincide con la suma de las curvas) | **ejecutado en Civil 3D 2027 el 20/11/2026** con la 1.21.2 (`informe_validacion_120_20261120.md`): 2 estaciones (`BeginAlignment` y `EndAlignment`) en el eje recién creado (paso 2) y **18** tras escribir 16 progresivas (paso 4: las 16 más las dos de contorno), sin avisos; después de un `_.UNDO 1`, 0 (paso 7). Con peralte, una segunda escritura se rechaza (paso 6) |
| método | `SuperelevationCriticalStationCollection`: enumerable (`IEnumerator<SuperelevationCriticalStation>`), `Count`, `Add(double station, SuperelevationCriticalStationType, SuperelevationAttainmentRegionType)` → void, `Add(double station, SuperelevationCriticalStationType)` → void (sin región), `GetCriticalStationAt(double station, double tolerance)` (tolerancia 0,001); `IsCriticalStation`, `RemoveAt` e indexador no se usan | 2027 | `aplicar_peralte` | **ejecutado en Civil 3D 2027 el 20/11/2026** con la 1.21.2 (`informe_validacion_120_20261120.md`, paso 4): `Add` y `GetCriticalStationAt` (tolerancia 0,001) para las 16 progresivas, sin error, en la escritura real; el informe no dice qué sobrecarga de `Add` usó cada una (con región o sin ella) |
| propiedad | `SuperelevationCriticalStation.Station`, `.StationType`, `.TransitionRegionType` (`SuperelevationTransitionRegionType`), `.SuperelevationCurveName`, `.TransitionDescription` (se lee como texto con `Convert.ToString`) | 2027 | `listar_peralte`, relectura de `aplicar_peralte` | `Station`, `StationType` y `TransitionRegionType`: **ejecutado en Civil 3D 2027 el 20/11/2026** con la 1.21.2 (`informe_validacion_120_20261120.md`, paso 2 con las 2 estaciones del eje recién creado y paso 5 con las 18 releídas tras escribir). `SuperelevationCurveName` y `TransitionDescription` se leen en la misma llamada dentro de un `try` sin aviso; sus valores no se anotaron: **por verificar** |
| método | `SuperelevationCriticalStation.GetSlope(SuperelevationCrossSegmentType)` → double y `SetSlope(SuperelevationCrossSegmentType, double)` → void, en **tanto por uno** (−2 % = −0,02, como `ProfileTangent.Grade`) | 2027 | `listar_peralte` (todos los segmentos, cada uno en un `try`), `aplicar_peralte` | **escala** **ejecutado en Civil 3D 2027 el 20/11/2026** con la 1.21.2 (`informe_validacion_120_20261120.md`, paso 5): las 18 estaciones releídas con sus pendientes (±6 % y ±2 %); la API da **tanto por uno** (0.06 = 6.00 %; `FactorApi` del plugin = 100). `SetSlope` escribió los valores del paso 4 y, con la norma, ±7.5 % (paso 10g, verificación 4 de 4 filas). **Signo, por verificar**: en el paso 9 la superficie Top dio bombeo −2 % / −2 % en el pk 100 y en el pk 280 el ensamblaje (`LaneSuperelevationAOR` con su parámetro por defecto) mantuvo el bombeo, así que no se comprobó que el corredor siga el peralte del eje (observación, no fallo) |
| propiedad | `Alignment.SuperelevationType` (`SuperelevationType`), `Alignment.UseDesignCriteriaFile`, `Alignment.CriteriaFileName` (solo se leen, para informar; nada se calcula con el archivo XML de criterios) | 2027 | `listar_peralte`, aviso de `aplicar_peralte` | `SuperelevationType`: **ejecutado en Civil 3D 2027 el 20/11/2026** con la 1.21.2 (`informe_validacion_120_20261120.md`, paso 2: `Superelevation` en el eje de la prueba; los tres valores del enumerado, en la sección 1.21.2). `UseDesignCriteriaFile` y `CriteriaFileName` se leen dentro de un `try`; sus valores no se anotaron: **por verificar** |
| comportamiento | `_.UNDO 1` sin zoom justo después de `aplicar_peralte` | 2027 | `aplicar_peralte` | **ejecutado en Civil 3D 2027 el 20/11/2026** con la 1.21.2 (`informe_validacion_120_20261120.md`, paso 7): **un `_.UNDO 1` quita el peralte** (`tiene_peralte: false`, 0 estaciones) |

## 1.21.0 (`crear_bordes_calzada` y `listar_bordes_calzada`: bordes de calzada con sobreancho): escrita sin Civil 3D

Escrita el 17/11/2026 sin Civil 3D y **sin el catálogo en la sesión de desarrollo** (`MEMORIA_FIRMA_DIR` vacía): los
miembros de esta tabla los **confirmó en el catálogo la sesión orquestadora** el 17/11/2026 (nombre, tipo y firma). Nadie
los ha ejecutado: todos están **por verificar**. Decide `herramientas-dev/VALIDACION_121.md`. El catálogo **no trae los
valores** de `EntitySideType`, `AlignmentRegionType`, `TransitionType` ni `TaperInputType`: el plugin no compara con
ningún nombre de valor, solo devuelve `ToString()`, y el lado de cada borde lo decide el **desplazamiento medido**
(negativo = izquierda, como en `punto_a_pk`). El catálogo tampoco documenta el **signo** de `offset` en
`CreateOffsetAlignment` ni el de `offsetDistance` en `AddWidening`: el plugin supone negativo a la izquierda y pasa a
`AddWidening` el total con el signo del `NominalOffset` releído; la validación lo decide (pasos decisivos). Ningún tipo
nuevo se nombra en el código (se usa `var`), así que un espacio de nombres distinto del de los sustitutos no rompe la
compilación. La verificación **no** depende de las regiones: cada borde se mide con `Alignment.PointLocation(pk,
desplazamiento)` del eje y `Alignment.StationOffset` del borde (miembros ya ejecutados en `pk_a_punto` y `punto_a_pk`).

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| método estático | `Alignment.CreateOffsetAlignment(string alignmentName, ObjectId parentAlignmentId, double offset, ObjectId styleId)` → `ObjectId` | 2027 | `crear_bordes_calzada` (un borde con `−desplazamiento` y otro con `+desplazamiento`, en la misma transacción) | ejecutado en Civil 3D 2027 (20/11/2026, `VALIDACION_121`, paso 3, con la 1.21.3): con −3.6 creó el borde a la **izquierda** (`NominalOffset` −3.6, `Side` `Left`, medido a la izquierda) y con 3.6 a la derecha (`Right`); el borde mide 830.4451 con un eje de 831.3274. **Negativo = izquierda.** No se usan la sobrecarga con `startStation`/`endStation`, las de `Database` y nombres en texto ni la de instancia `CreateOffsetAlignment(double offsetDistance)` |
| propiedad | `Alignment.IsOffsetAlignment` (bool) | 2027 | `crear_bordes_calzada` (rechaza un eje que ya es borde; relectura), `listar_bordes_calzada` | ejecutado en Civil 3D 2027 (20/11/2026, `VALIDACION_121`, paso 3, con la 1.21.3): `true` en los dos bordes |
| propiedad | `Alignment.OffsetAlignmentInfo` (`OffsetAlignmentInfo`) | 2027 | las dos | por verificar (confirmado en el catálogo) |
| método | `Alignment.GetChildOffsetAlignmentIds()` | 2027 | `crear_bordes_calzada` (aviso si el eje ya tiene bordes), `listar_bordes_calzada` (bordes del eje) | por verificar (confirmado en el catálogo; se recorre con `foreach (ObjectId ...)`). No se usa la sobrecarga `(bool onlyDynamicUpdate)` |
| método | `OffsetAlignmentInfo.AddWidening(double startStation, double endStation, double offsetDistance)` → `void` | 2027 | `crear_bordes_calzada` (un ensanchamiento por tramo, con el desplazamiento **total sin signo** desde 1.21.3) | por verificar (confirmado en el catálogo). **Signo**: con `offsetDistance` = −4.2 en el borde izquierdo, Civil 3D 2027 respondió `ArgumentException: The offsetDistance value must greater than 0. Nombre del parámetro: offsetDistance` y no se creó nada (20/11/2026, validación de la ronda D con la 1.21.2, `VALIDACION_121`, paso 3; el nombre del parámetro es el de este miembro, no el de `CreateOffsetAlignment`, que se llama `offset`; la traza que lo confirme se pide en `leer_historial`). Desde la 1.21.3 se pasa positivo en los dos bordes, y Civil 3D lo creó sin error (20/11/2026, con la 1.21.3, paso 3). **Total, no incremento**: con 4.2 (3.6 + 0.6) las regiones quedaron `Specific` con `Offset`/`OffsetDist` = −4.2 en el izquierdo y 4.2 en el derecho; Civil 3D le pone el signo del borde. **Rango** (con `longitud_transicion` = 40 escrita después en `TransitionDescription.Length`): de `AddWidening(220, 345.6637, 4.2)` salieron la transición de entrada de 220 a 260 (**dentro** del rango, al principio), el tramo `Specific` de 260 a 345.6637 y la de salida de 345.6637 a 385.6637 (**fuera**, después del final). Por eso, desde la 1.21.4 se pasa `progresiva_inicial − longitud_transicion`. Dentro de la curva, la transición `Linear` dio un borde deformado (sobreancho medido 0 → 0.48 → 0.75 → 0.46 → 0.84, máximo 1.05); en la recta, una rampa lineal (0.4325 a 11 m de su inicio, 0.43 calculado). **Con la 1.21.4** (20/11/2026, `informe_validacion_1214_20261120.md`, paso 3): con `AddWidening(180, 345.6637, 4.2)` y `Length` = 40, tramo `Specific` de 220 a 345.6637 y transiciones lineales de 180 a 220 y de 345.6637 a 385.6637, las dos en la recta; sobreancho medido 0.6 en los dos bordes (rampa 0 → 0.15 → 0.30 → 0.45 → 0.60). Sin `longitud_transicion` las transiciones miden **0 m** (ronda E, paso 5.2; ver la sección 1.22.1, tarea 7.6) |
| propiedad | `OffsetAlignmentInfo.NominalOffset` (double, lectura/escritura; solo se lee), `.Side` (`EntitySideType`, `ToString()`), `.ParentAlignmentId` (`ObjectId`) | 2027 | las dos (relectura) | ejecutado en Civil 3D 2027 (20/11/2026, `VALIDACION_121`, paso 3, con la 1.21.3): `NominalOffset` −3.6 / 3.6, `Side` da `Left` / `Right`, `ParentAlignmentId` abre el eje |
| propiedad | `OffsetAlignmentInfo.Regions` (`AlignmentRegionCollection`, enumerable de `AlignmentRegion`) | 2027 | las dos (`regiones_civil3d`, solo para comparar con lo medido); `crear_bordes_calzada` (región del ensanchamiento para fijar la transición) | ejecutado en Civil 3D 2027 (20/11/2026, `VALIDACION_121`, paso 3, con la 1.21.3): tres regiones por borde con un ensanchamiento (catálogo: `GetEnumerator()`, `Count`, `Item(int)`, `Remove(int)`; solo se enumera) |
| propiedad | `AlignmentRegion.StartStation`, `.EndStation`, `.Length`, `.Offset`, `.OffsetDist`, `.IncreasedWidth`, `.RegionType` (`ToString()`), `.EntryTransition`, `.ExitTransition` (`AlignmentTransition`) | 2027 | las dos (`regiones_civil3d`); `crear_bordes_calzada` (elige la región por solape con el rango) | ejecutado en Civil 3D 2027 (20/11/2026, `VALIDACION_121`, paso 3, con la 1.21.3): `RegionType` da `Norminal` (sic, con esa errata) en los tramos normales y `Specific` en el ensanchado; `Offset` y `OffsetDist` dan el desplazamiento total con signo (−3.6 / −4.2 en el izquierdo); `IncreasedWidth` sale `null` (no se pudo leer) |
| propiedad | `AlignmentTransition.TransitionType` (`Autodesk.Civil.TransitionType`, `ToString()`), `.TransitionDescription` (`TransitionDescriptionBase`) | 2027 | las dos (`regiones_civil3d`) | ejecutado en Civil 3D 2027 (20/11/2026, `VALIDACION_121`, paso 3, con la 1.21.3): `Linear`, con descripción `LinearTransitionDescription`; la región normal anterior no tiene entrada y la posterior no tiene salida (`null`) |
| propiedad | `TransitionDescriptionBase.StartStation`, `.EndStation`, `.Length` (lectura/escritura) | 2027 | las dos (lectura); `crear_bordes_calzada` con `longitud_transicion` (**escritura** de `Length` en la entrada y la salida, en un `try`: si falla, aviso) | ejecutado en Civil 3D 2027 (20/11/2026, `VALIDACION_121`, paso 3, con la 1.21.3): escribir `Length` = 40 no dio error y las transiciones releídas miden 40 (entrada 220–260, salida 345.6637–385.6637). Sin escribirla miden **0 m** (20/11/2026, ronda E, paso 5.2; ver la sección 1.22.1, tarea 7.6) |
| propiedad | `Entity.LayerId` (escritura) sobre un `Alignment` desplazado | AutoCAD 2027 | `crear_bordes_calzada` (capa de alineaciones de la configuración; si falla, aviso) | por verificar en esta herramienta; `Corridor.LayerId` ya se ejecutó en la 1.14.1 |
| método | `Alignment.PointLocation(pk, desplazamiento, ref x, ref y)` del eje con desplazamiento distinto de 0 y `Alignment.StationOffset(x, y, ref pk, ref desplazamiento)` **de un borde** | 2027 | las dos (medición: hasta 6 iteraciones por progresiva hasta que el punto cae sobre el borde, 1e-5) | ejecutados en Civil 3D 2027 en `pk_a_punto` y `punto_a_pk` (1.2.2) sobre ejes; sobre un alineamiento **desplazado**, por verificar |
| — | `AddAutoWidenings(...)`, `AutoWideningInfo`, `AutoWideningCriteriaInfo`, `OffsetAlignmentInfo.Transitions`, `.LockMode`, `.LockToStartStation`, `.LockToEndStation`, `.UpdateMode`, `AlignmentRegion.WideningCriteria`, `Split()`, `AlignmentTransition.PreviousRegion`, `NextRegion`, `Slim()`, `LinearTransitionDescription` y las demás derivadas | 2027 | — | en el catálogo pero **no se usan**: el sobreancho lo calcula el puente con la DG-2018, no el XML de criterios de Autodesk (`AutoWideningCriteriaInfo`); las transiciones se leen desde cada región |

## 1.21.2 (peralte: un eje recién creado cuenta como sin peralte y se usa su curva vacía): escrita sin Civil 3D

Corrección de la 1.20.0 tras la primera prueba en Civil 3D (17/11/2026, ronda D, `VALIDACION_120` pasos 2 y 3, con la
1.21.1). **No usa ningún miembro nuevo** de la API: los de la tabla de la 1.20.0 de siempre. Lo que se vio:

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| comportamiento | Al crear un eje con curvas circulares (`crear_alineamiento_desde_polilinea`), `Alignment.SuperelevationCurves` ya trae **una curva de peralte vacía por curva horizontal** (`Curva.1` de 220 a 345,6637 y `Curva.2` de 485,6637 a 611,3274: justo de PC a PT de cada PI, 0 progresivas), y `Alignment.SuperelevationCriticalStations` trae `BeginAlignment` en 0 y `EndAlignment` en el final del eje, con `TransitionRegionType` `Out` y las 8 pendientes en 0 | 2027 | `listar_peralte`; `aplicar_peralte` (desde 1.21.2 eso es un eje **sin peralte**, y las progresivas se añaden a la curva vacía de cada arco) | validado el 17/11/2026 (`VALIDACION_120`, paso 2) |
| método | `SuperelevationCriticalStationCollection.Add` sobre `CriticalStations` de una curva de peralte que **creó Civil 3D** (no `AddUserDefinedCurve`) | 2027 | `aplicar_peralte` (1.21.2) | **ejecutado en Civil 3D 2027 el 20/11/2026** con la 1.21.2 (`informe_validacion_120_20261120.md`): simulación (paso 3) y escritura real (paso 4) de 16 progresivas con las 2 curvas `curva_de_peralte: "existente"`; tras escribir, `tiene_peralte: true`, 2 curvas existentes, 18 estaciones del eje y sin avisos |
| enumerado | `SuperelevationCriticalStationType`: `BeginAlignment`, `BeginNormalCrown`, `BeginNormalShoulder`, `BeginFullSuper`, `EndFullSuper`, `EndNormalShoulder`, `EndNormalCrown`, `EndAlignment`, `LevelCrown`, `LowShoulderMatch`, `ReverseCrown`, `Manual`, `ShoulderBreakOver`, `BeginShoulderRollover`, `EndShoulderRollover`, `EndLevelRail`, `BeginLevelRail`, `BeginFullCant`, `EndFullCant` | 2027 | `listar_peralte`, `aplicar_peralte`, `CORRESPONDENCIA` del puente | validado el 17/11/2026 (`VALIDACION_120`, paso 2, con `Enum.GetNames`) |
| enumerado | `SuperelevationAttainmentRegionType`: `AutoAttainmentRegionType`, `BeginingAttainmentRegion` (**con una sola «n»**, errata de Autodesk), `EndingAttainmentRegion` | 2027 | ídem | validado el 17/11/2026 (paso 2) |
| enumerado | `SuperelevationTransitionRegionType`: `In`, `Out` | 2027 | `listar_peralte` (`region` de cada progresiva) | validado el 17/11/2026 (paso 2) |
| enumerado | `SuperelevationCrossSegmentType`: `LeftOutShoulderCrossSlope`, `LeftOutLaneCrossSlope`, `LeftInShoulderCrossSlope`, `LeftInLaneCrossSlope`, `RightOutShoulderCrossSlope`, `RightOutLaneCrossSlope`, `RightInShoulderCrossSlope`, `RightInLaneCrossSlope` | 2027 | ídem | validado el 17/11/2026 (paso 2); **por verificar** que en una calzada de dos carriles sin mediana los carriles sean los `Out` (`VALIDACION_120`, pasos 5b y 9) |
| enumerado | `Autodesk.Civil.DatabaseServices.SuperelevationType`: `NotSupported`, `Superelevation`, `Cant` (el eje de la prueba: `Superelevation`) | 2027 | `listar_peralte` (`tipo_peralte`) | validado el 17/11/2026 (paso 2) |

## Ronda D (20/11/2026): peralte, secciones, `ejecutar_codigo`, bordes y opción de objetivo

Validación de la ronda D con la 1.21.2 en Civil 3D 2027 en español (`informe_validacion_120_20261120.md`,
`informe_validacion_1193_20261120.md` e `informe_validacion_1192_20261120.md`); los bordes de calzada y la opción de
objetivo se probaron después con la 1.21.3 y la 1.21.4 (`VALIDACION_121`). **Ningún miembro nuevo de la API**: el
detalle de cada fila está en su sección (1.19.2, 1.19.3, 1.20.0, 1.21.0 y 1.21.2) y en la fila de
`SubassemblyTargetInfo.TargetToOption` del estado de partida.

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| comportamiento | Revisión al compilar de `ejecutar_codigo` sin `solo_lectura` (1.19.2): `Curve.Extend`, la asignación `Entity.Layer` y `DBObject.Erase` sobre objetos abiertos para lectura con `F.Abrir<Entity>(id)` o `F.Tr.GetObject(id, OpenMode.ForRead)`; las correcciones `F.Abrir<Entity>(id, true)` y `DBObject.UpgradeOpen()` | 2027 | `ejecutar_codigo`, `ejecutar_receta` | **ejecutado en Civil 3D 2027 el 20/11/2026** (informe 1192): los tres cambios se rechazan al compilar con Civil 3D abierto (pasos 3, 4a y 4b); las dos correcciones compilan y en simulación alargan la línea a 150, que vuelve a 100 al abortar (pasos 7 y 8); la receta `crear_capa_con_color` compila con 5 escrituras reconocidas (paso 9). Por verificar: `ObjectId.GetObject` y el resto de `MetodosValidosSobreObjetoDeLectura` |
| comportamiento | `SampleLineGroup.Create` con el nombre de un grupo de **otro** eje, y `SampleLine.GetSectionId` con todas las superficies muestreadas (1.19.3) | 2027 | `crear_secciones` | **ejecutado en Civil 3D 2027 el 20/11/2026** (informe 1193): Civil 3D lo rechaza con «Sample line group name is duplicate.» sin dejar nada y el plugin crea `Eje 2 - Muestreo 100` en la misma transacción (paso 7), con el grupo del Eje 1 intacto (paso 10) y el Eje 2 con 0 grupos tras deshacer (pasos 11 y 12); 215 de 215 secciones identificadas, 172 con `GetSectionId` y 43 con `Section.SourceId` (paso 3). Por verificar: `Section.CorridorSurfaceId` |
| comportamiento | Peralte del eje (1.20.0 y 1.21.2): enumerados, `Alignment.SuperelevationCurves`, `SuperelevationCriticalStations`, `CriticalStations.Add` y `GetCriticalStationAt` sobre la curva vacía que crea Civil 3D, `GetSlope`/`SetSlope` en tanto por uno y `_.UNDO 1` sin zoom | 2027 | `listar_peralte`, `aplicar_peralte` | **ejecutado en Civil 3D 2027 el 20/11/2026** (informe 120): eje recién creado sin peralte con 2 curvas vacías y 2 estaciones, y `enumerados` completo (paso 2); 16 progresivas simuladas y escritas sobre las 2 curvas existentes, 18 estaciones sin avisos (pasos 3 y 4); pendientes releídas ±6 % y ±2 % con escala tanto por uno (paso 5); un eje con peralte se rechaza (paso 6); un `_.UNDO 1` quita el peralte (paso 7); con la norma DG-2018, 16 estaciones y verificación 4 de 4 con ±7.5 % (paso 10g). Por verificar: `AddUserDefinedCurve` (no se llamó), el **signo** de las pendientes en el corredor (paso 9: el ensamblaje mantuvo el bombeo), `SuperelevationCurveName`, `TransitionDescription`, `UseDesignCriteriaFile` y `CriteriaFileName` |
| comportamiento | Bordes de calzada (1.21.0 a 1.21.4): `Alignment.CreateOffsetAlignment`, `OffsetAlignmentInfo` y sus regiones, `AddWidening` con el total sin signo y el rango adelantado una transición | 2027 | `crear_bordes_calzada`, `listar_bordes_calzada` | ver la sección 1.21.0: **negativo = izquierda**; `AddWidening` exige `offsetDistance` > 0 (con −4.2 falló con la 1.21.2) y Civil 3D le pone el signo del borde; la transición de entrada queda dentro del rango y la de salida después (1.21.3). El resultado con la 1.21.4 (sobreancho medido 0.6 en los dos bordes, un `_.UNDO 1` quita los dos) está en los hechos validados de `CLAUDE.md` (informes 1213 y 1214) |
| propiedad | `SubassemblyTargetInfo.TargetToOption` = `Nearest` con **un solo** objetivo de desplazamiento | 2027 | `asignar_objetivo(s)`, `deshacer_objetivos` | ver la fila del estado de partida: falla al escribir con «The count of TargetIds should be greater or equal to 2.» (`VALIDACION_121`, paso 7d, con la 1.21.4; la simulación no lo detecta). Desde la 1.21.5 la opción solo se escribe con dos o más objetivos |

## Ronda E, tarea 7.1 (`ejecutar_codigo`: leer `Bounds` de una entidad): escrita sin Civil 3D

Escrita el 20/11/2026 sin Civil 3D y probada en la nube (`dotnet test ArbaMcp.Pruebas`, con `Drawable` añadido a la
biblioteca falsa de las pruebas). Sale del hallazgo H4, confirmado en Civil 3D en la comprobación C2 del 20/11/2026
(`COMPROBACIONES_RONDA_D.md`): `e.Bounds` se rechazaba al compilar con «[bloqueado: ventanas y diálogos]
Autodesk.AutoCAD.GraphicsInterface.Drawable», porque `Bounds` solo la declara `Drawable` y todo
`Autodesk.AutoCAD.GraphicsInterface` está bloqueado. **Ningún miembro nuevo en el plugin ni sustituto nuevo** en
`CompilarSinCivil`: solo una excepción de la lista blanca (`CodigoReglas.LecturasPermitidasDe`, nombres comparados
como texto) para los scripts de `ejecutar_codigo`. Versión: la que fije la integración de la ronda E.

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| propiedad | `Drawable.Bounds` (lectura; `Nullable<Extents3d>`, heredada por `DBObject` y `Entity` sin volver a declararla) | 2027 | `ejecutar_codigo` (desde la ronda E compila leer `e.Bounds`, con y sin `solo_lectura`; asignarla, `DrawableType` y el resto de `GraphicsInterface` siguen bloqueados como «ventanas y diálogos») | que la declara solo `Drawable`, confirmado en el catálogo (orquestadora, 17/11/2026) y en Civil 3D por el rechazo de la comprobación C2 del 20/11/2026; que compile y devuelva la caja de la entidad sin entrada en Deshacer ni copia con `solo_lectura=true`, **por verificar** |

## Ronda E (1.22.0, tarea 7.4): el peralte del eje entre progresivas críticas

Escrita el 20/11/2026 sin Civil 3D. En la validación de la ronda D pareció que el corredor no seguía el peralte dentro de
la curva; el corredor pide la pendiente al eje en cualquier pk, no solo en las progresivas críticas, y nunca se había
leído en un pk intermedio. `listar_peralte` acepta `progresivas` y `aplicar_peralte` comprueba, tras escribir, el centro
del peralte total de cada curva (aviso, no error). Firma confirmada en el catálogo de Civil 3D 2027 (`buscar_api
"GetCrossSlopeAtStation"`, 20/11/2026); el catálogo no describe el tercer parámetro, solo su nombre.

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| método | `Alignment.GetCrossSlopeAtStation(double station, SuperelevationCrossSegmentType crossSegmentType, bool applySmoothing)` → `double`, con `applySmoothing` = `true` | 2027 | `listar_peralte` con `progresivas` (los 8 segmentos en cada pk, cada lectura en su `try`), `aplicar_peralte` (comprobación en el centro del peralte total, solo en la escritura real) | por verificar (confirmado en el catálogo). **Escala**: se supone tanto por uno, como `GetSlope` (validado: 0.06 = 6 %); **por verificar** que en una recta dé el bombeo, en el centro de la curva el peralte total escrito y entre progresivas críticas un valor interpolado. **`applySmoothing`**: se supone que `true` aplica el suavizado de las transiciones si la curva lo tiene (lo que construye el corredor); `aplicar_peralte` no define suavizado, así que debería dar lo mismo que `false` |


## Ronda E (1.22.0, tarea 7.3): `seccion_corredor` y `parametros_detalle` de `listar_ensamblajes`: escrita sin Civil 3D

Escrita el 20/11/2026 sin Civil 3D. Cada miembro se **confirmó en el catálogo** de `memoria-firma` en la misma sesión
(nombre, tipo, firma y si la colección se puede recorrer con `foreach`). Nadie los ha ejecutado: todos están **por
verificar**. La herramienta los lee cada uno en su `try`: si uno falla, sale en `avisos` con el texto `No se pudo leer
<miembro>: <mensaje>` y la respuesta sigue. Los ya validados que se reutilizan (`CorridorCollection`, `Corridor.Baselines`,
`Baseline.Name`, `AlignmentId`, `ProfileId`, `StartStation`, `EndStation`, `BaselineRegions`, `BaselineRegion.Name`,
`StartStation`, `EndStation`, `AssemblyId`, `Corridor.IsOutOfDate`, `Subassembly.Name`, `Side`, `ParamsDouble/Long/String/Bool`)
no se repiten.

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| método | `Baseline.GetAppliedAssemblyAtStation(double station)` → `AppliedAssembly` | 2027 | `seccion_corredor` (en la progresiva pedida y, si lanza o da `null`, en la calculada más cercana) | por verificar (confirmado en el catálogo). **No se sabe** qué hace en una progresiva que no es de las calculadas por la frecuencia: ¿lanza, da `null` o interpola? Lo dice la validación |
| método | `BaseBaseline.SortedStations()` → `double[]` | 2027 | `seccion_corredor` (`estacion_anterior`, `estacion_siguiente` y la progresiva calculada más cercana) | por verificar (confirmado en el catálogo, declarado en `BaseBaseline`) |
| propiedad | `AppliedAssembly.AssemblyId` (`ObjectId`) | 2027 | `seccion_corredor` (ensamblaje si la progresiva no cae en una región; grupo de cada subensamblaje) | por verificar (confirmado en el catálogo) |
| método | `AppliedAssembly.GetAppliedSubassemblies()` → `AppliedSubassemblyCollection` (`Count`, `Item`, `GetEnumerator()` → `IEnumerator<AppliedSubassembly>`) | 2027 | `seccion_corredor` | por verificar (confirmado en el catálogo; se recorre con `foreach`) |
| propiedad | `AppliedSubassembly.SubassemblyId` (`ObjectId`), `.Parameters` (`IAppliedSubassemblyParam[]`, un arreglo), `.Points` (`CalculatedPointCollection`: `Count`, `Item`, `GetEnumerator()` → `IEnumerator<CalculatedPoint>`) | 2027 | `seccion_corredor` | por verificar (confirmados en el catálogo) |
| propiedad | `IAppliedSubassemblyParam.KeyName`, `.DisplayName` (string), `.ValueAsObject`, `.DesignValueAsObject` (object), `.IsOverriden` (bool, sic: con una sola «d») | 2027 | `seccion_corredor` (`parametros[]`) | por verificar (confirmados en el catálogo; interfaz de `Autodesk.Civil.DatabaseServices`). No se usan `ValueType`, `Comment` ni `ClearOverride()` |
| propiedad | `CalculatedPoint.StationOffsetElevationToBaseline` (`Point3d`) | 2027 | `seccion_corredor` (`puntos[]`, tramos y carriles) | por verificar (confirmado en el catálogo). **Supuesto por verificar**: X = progresiva, Y = desplazamiento (negativo a la izquierda), Z = cota. Si la X de algún punto difiere más de 0,01 de la progresiva usada, la herramienta lo avisa. No se usan `XYZ`, `StationOffsetElevationToSubassembly` ni las normales |
| propiedad | `CalculatedSubentity.CorridorCodes` (`CorridorCodeCollection`: `Count`, `Item` → string, `GetEnumerator()` → `IEnumerator<string>`), heredada por `CalculatedPoint` | 2027 | `seccion_corredor` (`codigos` de cada punto; `Crown` y `ETW` para la pendiente del carril) | por verificar (confirmado en el catálogo) |
| propiedad | `Subassembly.GeometryGenerator` (`SubassemblyGenerator`) → `.MacroOrClassName` (string) | 2027 | `seccion_corredor` (`clase`) | por verificar (confirmados en el catálogo; solo se leen) |
| propiedad | `ParamBase<...>.Key` (string, solo lectura), declarada en la plantilla `ParamBase` de la que derivan `ParamDouble`, `ParamLong`, `ParamString` y `ParamBool` (`Autodesk.Civil.Runtime`) | 2027 | `listar_ensamblajes` (`parametros_detalle[].clave`) | por verificar (confirmado en el catálogo en cada instancia de `ParamBase`; se lee **por reflexión**, como `DisplayName` y `Value`) |
| método | `ParamLong.EnumCount()` → `uint` y `ParamLong.GetEnumData(uint index, ref string name, ref string displayName, ref int value)` (**`ref`, no `out`**: el catálogo da `String&` sin distinguir; con `out` la compilación con las DLL reales dio `CS1620` «El argumento 2 se debe pasar con la palabra clave 'ref'», 20/11/2026) | 2027 | `listar_ensamblajes` (`opciones[]`, `opcion` y `etiqueta` de los parámetros de lista) | por verificar (confirmados en el catálogo; enlace directo a `Autodesk.Civil.Runtime.ParamLong`). `ParamLong.Value` es `int` en el catálogo; la opción actual es la de `GetEnumData` cuyo `value` coincide |

## 1.22.1, tarea 7.6 (`crear_bordes_calzada`: 40 m de transición por defecto): escrita sin Civil 3D

Escrita el 20/11/2026 sin Civil 3D. **Ningún miembro nuevo** de la API ni sustituto nuevo: sale de lo visto en la
validación de la ronda E (paso 5.2). Desde esta corrección, un ensanchamiento sin `longitud_transicion` usa 40 m (DG-2018,
302.09.02: «Normalmente la longitud para desarrollar el sobreancho será de 40 m»), con un aviso, y se pasa a
`AddWidening` y a `TransitionDescription.Length` como si se hubiera pedido.

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| comportamiento | `OffsetAlignmentInfo.AddWidening(startStation, endStation, offsetDistance)` **sin** escribir después `TransitionDescription.Length` | 2027 | `crear_bordes_calzada` (desde la 1.22.1 siempre escribe `Length`: 40 m por defecto) | validado el 20/11/2026 (informe de la ronda E, paso 5.2, con la 1.22.0): `AddWidening(60, 140, …)` en una recta dejó las transiciones `LinearTransitionDescription` de **longitud 0** (entrada 60–60, salida 140–140) y la medición dio `longitud_entrada: 0` y `longitud_salida: 0`: el borde da un **salto**. **No usa `SettingsCmdAddWidening`**: los ajustes del comando (`WideningOptions` en `CurveLineCurve`, 25 m) no se aplicaron. Que con 40 m por defecto la entrada quede de 20 a 60 y la salida de 140 a 180, **por verificar** |
| comportamiento | `OffsetAlignmentInfo.AddWidening` con un extremo a una fracción de milímetro **antes** de un límite de entidad del eje padre (TS, SC, CS, ST, PC o PT redondeado a 4 decimales) | 2027 | `crear_bordes_calzada` (1.24.1: el plugin lleva el extremo al límite exacto si está a menos de 0,5 mm) | validado el 29/11/2026 con `ejecutar_codigo` en una copia (eje de 80 km/h con espirales): inicio 0,003 a 0,036 mm antes del SC → región con la entrada en 0 m y `Length` ignorado (mover `StartStation`/`EndStation` borra la región); fin 0,036 mm antes del SC → no se crea la región; con el SC exacto, o a ±1 mm, transición correcta. Tras la corrección, las 6 regiones de dos bordes con su entrada de 40,00 m |
| método | `SuperelevationCriticalStationCollection.RemoveAt(int)` en `SuperelevationCurve.CriticalStations` y en `Alignment.SuperelevationCriticalStations` (salvo `BeginAlignment` y `EndAlignment`) | 2027 | sólo pruebas (vaciar el peralte de una copia con `ejecutar_codigo`) | validado el 29/11/2026: 20 progresivas quitadas, las curvas de peralte quedan vacías y `aplicar_peralte` vuelve a escribir en el eje |

## 1.22.1, tarea 7.6 (`aplicar_peralte`: bombeo en los extremos del eje; aviso de carriles que ignoran el peralte): escrita sin Civil 3D

Escrita el 20/11/2026 sin Civil 3D, con lo que salió de la validación de la ronda E en Civil 3D ese mismo día (con la
1.22.0). **No usa ningún miembro nuevo**: solo los ya listados (`Alignment.SuperelevationCriticalStations`,
`SuperelevationCriticalStation.StationType`, `Station`, `SetSlope`, `GetSlope`; `CorridorCollection`, `Corridor.Baselines`,
`Baseline.AlignmentId`, `BaselineRegions`, `BaselineRegion.AssemblyId`, `Assembly.Groups`, `AssemblyGroup.GetSubassemblyIds`,
`Subassembly.Name`, `Side`, `ParamsLong`; `ParamBase.Key`, `ParamLong.EnumCount` y `GetEnumData` con `ref`, como en
`parametros_detalle`), así que los sustitutos de `CompilarSinCivil` no cambian. Lo nuevo es **cómo** se usan:

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| método | `SuperelevationCriticalStation.SetSlope(segmento, pendiente)` sobre las progresivas de **contorno** (`BeginAlignment` y `EndAlignment`) de `Alignment.SuperelevationCriticalStations`, buscadas por `StationType` y `Station` | 2027 | `aplicar_peralte` (el bombeo normal de la primera `EndNormalCrown` y de la última `BeginNormalCrown` pedidas, en los mismos segmentos) | por verificar. Hasta ahora `SetSlope` solo se había usado en las progresivas de las curvas de peralte. Si lanza, aviso y el resto del peralte se escribe; si no lanza pero la relectura no da el bombeo, error sin reintentar |

**Validados el 20/11/2026** (validación de la ronda E en Civil 3D 2027, con la 1.22.0; datos de `listar_peralte` con
`progresivas` y de `listar_ensamblajes` → `parametros_detalle`):

- **Progresivas de contorno a 0 %**: Civil 3D crea `BeginAlignment` (pk 0) y `EndAlignment` con las pendientes en **0 %**
  y no las cambia al añadir las progresivas de las curvas. En `Eje Peralte` (831.3274 m, `EndNormalCrown` en el pk 192 a
  −2 %), `listar_peralte` con `progresivas` [100] dio **−1.0417 %** en los dos carriles (= −2 × 100 / 192): el eje
  interpola de 0 a −2 en la recta inicial. Lo corrige la tarea 7.6.
- **`UseSuperelevation`**: es la **clave** (`ParamBase.Key`) del parámetro de lista de los `LaneSuperelevationAOR` que
  decide si el carril sigue el peralte del eje. Su opción **`None`** tiene el **valor 6**: con ella el corredor se quedó a
  −2 % en la curva aunque el eje tenía ±6 %. **`RightLO`** tiene el **valor 2** y **`LeftLO`** el **valor 0**: cambiadas a
  mano en Propiedades del subensamblaje y tras `reconstruir_corredor`, `seccion_corredor` en la curva dio +6 y −6 %. La
  `etiqueta` (el nombre visible de `GetEnumData`) salió como un número («12427»), así que se compara por la clave y por el
  nombre de la opción, nunca por lo visible.

## 1.23.0: ensamblajes (`listar_paleta_subensamblajes`, `crear_ensamblaje`, `cambiar_parametros_subensamblaje`): escrita sin probar en Civil 3D

Miembros confirmados en el catálogo de `memoria-firma` el 28/11/2026 y compilados contra las DLL reales de Civil 3D 2027
(`dotnet build ArbaMcp`, sin errores), pero aún **sin ejecutar** en el programa. Se comprueban con `VALIDACION_123.md`.

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| método | `AssemblyCollection.Add(string, AssemblyType, Point3d)` → `ObjectId` | 2027 | `crear_ensamblaje` | por verificar (confirmado en el catálogo) |
| método | `SubassemblyCollection.ImportStockSubassembly(string nombre, string clase, Point3d)` → `ObjectId`, con la clase del `.atc` (`Subassembly.BasicLane`) | 2027 | `crear_ensamblaje` | por verificar: si la clase necesita otra forma (con el ensamblado, por ejemplo), lo dirá el error |
| método | `SubassemblyCollection.GetSubassemblyIdsByName(string)` | 2027 | `crear_ensamblaje` (nombre de pieza libre) | por verificar |
| propiedad | `CivilDocument.SubassemblyCollection` | 2027 | `crear_ensamblaje` | por verificar |
| método | `Assembly.AddSubassembly(ObjectId)` → `AssemblyGroup` y `AddSubassembly(ObjectId, Point)` | 2027 | `crear_ensamblaje` | por verificar: ¿la primera crea siempre un grupo nuevo? |
| propiedad | `Subassembly.Side` (escritura), `Subassembly.HasSide`, `Subassembly.SubassemblyHookTo` | 2027 | `crear_ensamblaje` | por verificar |
| propiedad | `Subassembly.Points` → `PointCollection` de `Point` (`Index`, `Offset`, `Elevation`, `Codes`) | 2027 | `crear_ensamblaje` (punto de enganche) | por verificar: ¿tiene puntos una pieza recién importada y enganchada, antes de confirmar la transacción? |
| propiedad | `ParamDouble.Value`, `ParamLong.Value`, `ParamString.Value`, `ParamBool.Value` (escritura) | 2027 | `crear_ensamblaje`, `cambiar_parametros_subensamblaje` | por verificar (en lectura, validados en la ronda E) |
| comportamiento | Importar piezas en una transacción que se aborta, dentro del contexto de comando | 2027 | simulación de `crear_ensamblaje` | por verificar: no debe quedar ningún objeto; la entrada de Deshacer que deja se deshace sin efectos |
| comportamiento | `_.UNDO 1` después de `cambiar_parametros_subensamblaje` | 2027 | `cambiar_parametros_subensamblaje` | por verificar: si no revierte los parámetros (como pasa con los objetivos), la respuesta trae `antes` para volver a escribirlos |
| archivo | Catálogos `C3D Metric <categoría> Subassembly Catalog.atc` en `%ProgramData%\Autodesk\C3D 2027\esp\Tool Catalogs\Road Catalog`: `<DotNetClass>` y `<Params>` con `DataType` y el valor métrico | 2027 | `listar_paleta_subensamblajes`, `crear_ensamblaje` | leído en la PC del dueño (28/11/2026); los nombres visibles son recursos de una DLL (`resource="501"`), no texto |

**Validado el 28/11/2026 en Civil 3D 2027** (recrear «SOLO BERMA», 8 piezas, en un dibujo nuevo; 0 diferencias de
parámetros y enganches con el original y visto bueno del dueño en pantalla):

- `AssemblyCollection.Add`, `CivilDocument.SubassemblyCollection`, `ImportStockSubassembly` con la clase del `.atc`,
  `GetSubassemblyIdsByName`, `Subassembly.Side` y `HasSide`, `Assembly.AddSubassembly` (las dos firmas), `Points` de
  una pieza recién enganchada (antes de confirmar), `SubassemblyHookTo`, `Origin`, `AssemblyGroup.Name` (escritura) y
  `Param*.Value` (escritura de Double y Long).
- La simulación (importar y abortar en contexto de comando) no deja objetos.
- `Assembly.CodeSetStyleId` puesto **antes** de insertar piezas no se conserva (quedó `Basic`); puesto después, con
  `Subassembly.CodeSetStyleName` en cada pieza, queda el pedido. Los nombres de estilo solo se leen con `NombreDeEstilo`
  (`DBObject.Name`).
- El estilo por defecto de «Crear ensamblaje» (`SettingsCmdCreateAssembly` → `AssemblyStyleId`) salió vacío en un dibujo
  nuevo (aviso).
- El puente conservaba el esquema de una herramienta ya registrada y descartaba los parámetros nuevos; corregido.

**Siguen por verificar**: `cambiar_parametros_subensamblaje`, el `_.UNDO 1` de la creación y del cambio de parámetros, y
un corredor con un ensamblaje creado por el plugin (pasos 4, 6 y 7 de `VALIDACION_123.md`).

| Tipo | Miembro | Versión | Herramienta que lo usa | Estado |
|---|---|---|---|---|
| método | `SubassemblyCollection.ImportSACSubassembly(string nombre, string rutaPkt, Point3d)` → `ObjectId` | 2027 | `crear_ensamblaje` (piezas con `pkt`) | por verificar (confirmado en el catálogo) |

## 1.24.0: `generar_pkt` y `comprobar_pkt` (validado el 28/11/2026)

- `SubassemblyCollection.ImportSACSubassembly(nombre, rutaPkt, Point3d)`: **validado** (fase 1, 1.23.0): los cuatro
  ensamblajes de prueba con `TiposCunetas` dieron 0 diferencias con los originales.
- Motor de Subassembly Composer 2027 fuera de su ventana (`herramientas-dev/ComprobarPkt`, .NET Framework 4.7.2):
  `new WorkflowHost(rutaXaml, true).Execute(entradas)`; geometría en `salida["Geometry"]` (`Points`, `Links`,
  `Shapes`) y errores en `salida["SubassemblyErrorCenter"].mErrorInfoList`. Las listas se pasan como
  `EnumType(clave, nombre, grupo)` **con `ItemName` = la opción** (sin eso, un `FlowSwitch` sobre `X.value` no entra en
  ningún caso y no sale geometría); el peralte va en la propiedad estática `Superelevation.Data`
  (`PreviewSuperelevationData`). Detecta «End Point 'P99' does not exist», «This shape isn't closed» y, al cargar,
  `InvalidWorkflowException` por un nombre desconocido.
- XAML generado (flujo plano, cada nodo con `x:Reference` al siguiente, sin datos de diseño visual): lo ejecutan el
  motor, **Subassembly Composer 2027** (abre, dibuja la vista previa y lista los parámetros) y **Civil 3D 2027**.
- Prueba de aceptación: la cuneta del dueño convertida a JSON y regenerada con `generar_pkt` dio la misma geometría que
  el original en sus 6 ejecuciones (3 tipos × 2 lados) y, en Civil 3D, «CUNETA AMBOS LADOS» hecha con el PKT generado
  tuvo 0 diferencias de parámetros y enganches con la hecha con el original.
- Argumentos fijos de Composer: `DeltaX1`/`DeltaY1`, `Angle8`/`Distance8`/`AngleReferencePoint8`/`ReverseAngleReference8`,
  `DestPoint`/`InterpolateParam`, `IntersectionTwoPointsSlope_*`, `ArcPoint2` (el número no depende del ActivityId).

## 1.24.1: espirales en `listar_pis` y `aplicar_peralte` (escrita sin probar en Civil 3D)

Confirmados en el catálogo de `memoria-firma` (`buscar_api`); **por verificar** en Civil 3D 2027:

- `AlignmentEntity.SubEntityCount` y su índice `[j]` (ya usados en 1.15.0 con `AlignmentArc`): ahora también con
  `AlignmentSCS`, `AlignmentSpiral` y demás grupos.
- `AlignmentSubEntity.StartStation`; `EndStation` y `Length` se leen por reflexión (`Api.Leer`).
- `AlignmentSubEntityArc.Radius`, `Delta`, `Clockwise`, `PIStation` y `PIPoint`.
- `AlignmentSubEntitySpiral.RadiusIn`, `RadiusOut` y `A`. Por verificar qué valor da un extremo recto (0, infinito o
  muy grande): `TablaPi.EsRecta` acepta los tres.
- `SuperelevationCurveCollection.AddUserDefinedCurve(sub, sub)` con el `AlignmentSubEntityArc` de una SCS (antes, solo
  con el de un `AlignmentArc`).


## 1.25.0, bloque A: correcciones de obra (escrita sin probar en Civil 3D)

`memoria-firma` no estaba en la sesión de la nube: ningún miembro se pudo confirmar con `buscar_api`. Todos **por
verificar** con `VALIDACION_125.md`:

| Tipo | Miembro | Versión | Herramienta | Estado |
|---|---|---|---|---|
| propiedad | `TinSurface.Operations` y cada operación leída entera por reflexión (propiedades `ObjectId` y de texto) | 2027 | `pegar_superficie`, `superficie` (pegar) | por verificar: qué propiedad nombra el origen pegado (`datos.operaciones` lo dice). **Corregido el 30/11/2026**: la colección no es enumerable; ver «1.25.0, correcciones del uso real» |
| propiedad | `SubassemblyTargetInfo.TargetIds` con **dos o más** ids de tipos distintos (eje y alineamiento desplazado) | 2027 | `asignar_objetivo(s)` con lista | por verificar |
| método | `Autodesk.AutoCAD.DatabaseServices.DBObject.Erase()` sobre un alineamiento desplazado | 2027 | `crear_bordes_calzada` (reemplazar) | por verificar (API estable de AutoCAD) |
| propiedad | `Autodesk.Civil.DatabaseServices.Entity.Description` (escritura, en un alineamiento desplazado; texto largo con JSON) | 2027 | `crear_bordes_calzada`, `listar_bordes_calzada` | por verificar: longitud máxima del texto |
| método | `SuperelevationCriticalStationCollection.RemoveAt(int)`, `Count` y el índice `[i]` (en la colección de cada curva y en la del eje) | 2027 | `aplicar_peralte` (reemplazar) | usado en obra con `ejecutar_codigo` (28/11/2026); por verificar desde la herramienta |
| método | `SuperelevationCriticalStation.SetSlope` en BeginAlignment y EndAlignment de un eje **sin curvas** | 2027 | `aplicar_peralte` (solo_bombeo) | por verificar |
| propiedad | `Subassembly.Side` leído en la pieza de origen de `copiar_de` | 2027 | `crear_ensamblaje` | ya usado en `listar_ensamblajes`; por verificar en la copia |

## 1.25.0, bloque B: herramienta `regiones` y `crear_corredor` con plan (escrita sin probar en Civil 3D)

Sin `memoria-firma` en la sesión: todos **por verificar** con `VALIDACION_125.md`.

| Tipo | Miembro | Versión | Herramienta | Estado |
|---|---|---|---|---|
| método | `BaselineRegionCollection.Remove(BaselineRegion)` o `RemoveAt(int)` (por reflexión) | 2027 | `regiones` (borrar) | por verificar: la API COM no los tiene (obra, 29/11/2026); si la .NET tampoco, el error lista los miembros y propone `rehacer` |
| propiedad | `BaselineRegion.Name` (escritura) | 2027 | `regiones` (dividir, renombrar) | por verificar |
| método | `BaselineRegion.Split(double)` y el nombre que pone a la nueva («R01 [Copiar]») | 2027 | `regiones` (dividir) | ya usado en `dividir_region`; la nueva se busca por su progresiva inicial |
| propiedad | `Corridor.CodeSetStyleId` (o `CodeSetStyleName`), por reflexión | 2027 | `regiones` (estilo_codigos), `crear_corredor` | por verificar |
| método | `DBObject.Erase()` sobre un corredor y `Corridor.Name` (escritura) en la misma transacción que `CorridorCollection.Add` | 2027 | `regiones` (rehacer) | por verificar |
| método | `BaselineRegionCollection.Add(nombre, ensamblaje, inicio, fin)` varias veces tras `CorridorCollection.Add` | 2027 | `crear_corredor` (regiones), `regiones` (rehacer) | ya usado en `dividir_region`; por verificar con varias |
| método | `FeatureLine.GetPoints(FeatureLinePointType.AllPoints)` | 2027 | `regiones` (verificar) | por verificar el nombre del valor |
| método | `Curve.GetPointAtDist`, `GetDistanceAtParameter(EndParam)` en polilíneas 2D y 3D | 2027 | `regiones` (verificar) | API estable de AutoCAD |

## 1.25.0, bloque C: herramienta `superficie` (escrita sin probar en Civil 3D)

Sin `memoria-firma` en la sesión: todos **por verificar** con `VALIDACION_125.md`.

| Tipo | Miembro | Versión | Herramienta | Estado |
|---|---|---|---|---|
| método | `TinSurface.Create(Database, string)` y `Create(string, ObjectId)` **sin** añadir datos (TIN vacía) | 2027 | `superficie` (crear) | ya usado en `crear_superficie_tin` con datos; por verificar vacía |
| método | `SurfaceDefinitionBreaklines.AddStandardBreaklines(ids, 1, 0, 0, 0)` con polilíneas 3D y líneas características del dibujo | 2027 | `superficie` (rotura) | ya usado con polilíneas 3D creadas por el plugin; por verificar con las del usuario y con líneas características |
| método | `SurfaceDefinitionBoundaries.AddBoundaries(ObjectIdCollection, double, SurfaceBoundaryType, bool)` (por reflexión) | 2027 | `superficie` (contorno) | por verificar: por COM, `Boundaries.Add` con un safearray dio un error de tipo (obra, 29/11/2026) |
| enumerado | `SurfaceBoundaryType` = `Outer`, `Hide`, `Show` | 2027 | `superficie` (contorno) | por verificar los nombres |
| propiedad | `Name` de la operación que devuelve `AddBoundaries` (por reflexión) | 2027 | `superficie` (contorno con nombre) | por verificar |
| método | `SurfaceDefinitionBoundaries.RemoveAt(int)` o `Remove(op)` (por reflexión) | 2027 | `superficie` (quitar_contorno) | **sustituido el 30/11/2026** por `RemoveAt(int)` con enlace directo; ver «1.25.0, correcciones del uso real» |

## 1.25.0, correcciones del uso real (30/11/2026, compilado contra las DLL reales)

En obra, `superficie pegar` y `superficie contorno` respondían errores falsos y `quitar_contorno` no veía los contornos
(`informes/informe_uso_real_125_20261130.md`, punto 2). Causa, comprobada con `buscar_api` y con `InspectC3D`:
`SurfaceOperationCollection` y `SurfaceDefinitionBase<T>` **no implementan `IEnumerable`**, así que recorrerlas con
`foreach` (`Api.Lista`) daba una lista vacía. Los sustitutos de `CompilarSinCivil` sí eran enumerables y lo escondían; ya
no lo son. Miembros confirmados en el catálogo y en las DLL, **por verificar en Civil 3D** con `VALIDACION_125.md`:

| Tipo | Miembro | Versión | Herramienta | Estado |
|---|---|---|---|---|
| propiedad | `Surface.Operations` → `SurfaceOperationCollection`: `Count` y el indexador `[int]` (también hay `[Guid]`); no enumerable | 2027 | `pegar_superficie`, `superficie` (pegar) | confirmado en el catálogo y en las DLL; por verificar que `origen_pegado` sale `true` |
| propiedad | `SurfaceOperationPasteSurface.SurfaceId` (`ObjectId`) | 2027 | `superficie` (pegar), leída por reflexión | confirmado en el catálogo; por verificar que la operación llega con su tipo derivado |
| propiedad | `SurfaceDefinitionBase<T>.Count`, indexador `[int]` → `T` y `RemoveAt(int)`; `SurfaceDefinitionBoundaries` es `SurfaceDefinitionBase<SurfaceOperationAddBoundary>`; no enumerable | 2027 | `superficie` (contorno, quitar_contorno) | confirmado en el catálogo y en las DLL; por verificar |
| propiedad | `SurfaceOperationAddBoundary.Name` (lectura y escritura), `BoundaryType`, `Count` e indexador `[int]` → `SurfaceBoundary` | 2027 | `superficie` (contorno, quitar_contorno) | confirmado en el catálogo y en las DLL; por verificar |
| propiedad | `SurfaceBoundary.Vertices` (`Point3dCollection`) | 2027 | `superficie` (contorno: un contorno sin vértices o ilegible se marca como posiblemente roto) | confirmado en el catálogo; por verificar qué da un contorno cuya polilínea se borró |

## 1.25.0, bloque D: `editar_alineamiento`, `editar_rasante` y `vertices` (escrita sin probar en Civil 3D)

Sin `memoria-firma` en la sesión: todos **por verificar** con `VALIDACION_125.md`.

| Tipo | Miembro | Versión | Herramienta | Estado |
|---|---|---|---|---|
| método | `AlignmentEntityCollection.AddFixedLine(int previousEntityId, double distance)` | 2027 | `editar_alineamiento` (prolongar) | usado en obra con `ejecutar_codigo` (28/11/2026): colineal, deja un PI de deflexión 0 |
| método | `AlignmentEntityCollection.AddFixedLine(int previousEntityId, Point3d, Point3d)` | 2027 | `editar_alineamiento` (unir) | usado en obra (29/11/2026); por verificar desde la herramienta |
| propiedad | `AlignmentLine.Length` (escritura, por reflexión) | 2027 | `editar_alineamiento` (recortar) | por verificar: si es de solo lectura, error claro |
| propiedad | `Alignment.LabelSetId` y `Alignment.SiteId` (por reflexión) | 2027 | `editar_alineamiento` (reemplazar) | por verificar; sin ellos, el conjunto de etiquetas por defecto y sin sitio |
| método | `Polyline()` + `AddVertexAt(i, Point2d, 0, 0, 0)` temporal y `Erase()` en la misma transacción que `Alignment.Create` | 2027 | `crear_alineamiento_desde_polilinea` (vertices), `editar_alineamiento` (reemplazar) | API estable de AutoCAD; por verificar que `Alignment.Create` acepta una polilínea aún sin confirmar |
| método | `Baseline.SetAlignmentAndProfile(ObjectId, ObjectId)` | 2027 | `editar_rasante` | usado en obra con `ejecutar_codigo` (28/11/2026) |
| propiedad | `Profile.Name` (escritura) y `DBObject.Erase()` de un perfil en la misma transacción | 2027 | `editar_rasante` | usado en obra; por verificar desde la herramienta |
| propiedad | `Profile.LayerId` y `Entity.StyleId` de un perfil leídos para copiarlos | 2027 | `editar_rasante` | por verificar |

## 1.25.0, bloque E: LISP, vistas de perfil, `landxml`, cotas (escrita sin probar en Civil 3D)

Sin `memoria-firma` en la sesión: todos **por verificar** con `VALIDACION_125.md`.

| Tipo | Miembro | Versión | Herramienta | Estado |
|---|---|---|---|---|
| evento | `Document.LispEnded` y `Document.LispCancelled` (EventHandler) | AutoCAD 2027 | `ejecutar_comando` (lisp) | por verificar |
| método | `Document.GetLispSymbol(string)` y `Document.SetLispSymbol(string, object)` (para vaciar MCP:TXT antes) | AutoCAD 2027 | `ejecutar_comando` (lisp) | por verificar; si falla, se lee `USERS5` |
| método | `Alignment.Create(CivilDocument, string, ObjectId sitio, ObjectId capa, ObjectId estilo, ObjectId etiquetas)` y, por reflexión, la sobrecarga con `AlignmentType` | 2027 | `landxml` (importar) | por verificar |
| método | `AlignmentEntityCollection.AddFixedLine(Point3d, Point3d)` y `AddFixedCurve(Point3d inicio, Point3d medio, Point3d fin)` | 2027 | `landxml` (importar) | por verificar |
| propiedad | `Alignment.ReferencePointStation` (escritura, por reflexión) | 2027 | `landxml` (importar) | por verificar; si falla, el eje empieza en 0 con aviso |
| propiedad | `Civil.Entity.Description` (escritura) en un alineamiento | 2027 | `landxml` (importar) | por verificar |
| propiedad | `ProfileView.Name` y `Entity.GeometricExtents` de cada vista de perfil del dibujo | 2027 | `listar_alineamientos` (vistas_perfil), `crear_perfil_terreno_y_vista` (ubicacion) | `GeometricExtents` ya usado desde 1.14.1 en las vistas de un eje |
| método | `Profile.ElevationAt` en otro perfil tras `StationOffset` de otro eje | 2027 | `listar_pvis` (comparar_con) | ya usados por separado |

## 1.25.0, correcciones de la validación (30/11/2026, compilado contra las DLL reales)

Correcciones de `informes/informe_validacion_125_20261130.md` (F1 a F14). Los valores de los enumerados se leyeron en
`AeccDbMgd.dll` de Civil 3D 2027 con `InspectC3D` (metadatos, sin ejecutar Civil 3D). Ningún miembro nuevo de la API:
los sustitutos de `CompilarSinCivil` no cambian.

| Tipo | Miembro | Versión | Herramienta | Estado |
|---|---|---|---|---|
| enumerado | `AlignmentType`: `Centerline` = 1, `Offset` = 2, `CurbReturn` = 3, `Utility` = 4, `Rail` = 5 (**no hay `Miscellaneous`**) | 2027 | `landxml` (importar, `tipo_alineamiento`) | valores leídos en la DLL (InspectC3D, 30/11/2026). `Enum.Parse("Miscellaneous")` falló en Civil 3D («Requested value 'Miscellaneous' was not found», validación 1.25.0, paso 9); «miscelaneo» pasa a `Utility`. **Por verificar** que `Utility` es el «Misceláneo» de la interfaz (Propiedades de alineación) |
| enumerado | `SuperelevationTransitionRegionType`: `In` = 0, `Out` = 1 (lo que lee `SuperelevationCriticalStation.TransitionRegionType`) y `SuperelevationAttainmentRegionType`: `AutoAttainmentRegionType` = 0, `BeginingAttainmentRegion` = 1, `EndingAttainmentRegion` = 2 (lo que escribe `CriticalStations.Add`) | 2027 | `aplicar_peralte` (`region`) | valores leídos en la DLL; son enumerados distintos. **Por verificar** que `In` corresponde a `BeginingAttainmentRegion` y `Out` a `EndingAttainmentRegion` (repetir `listar_peralte` tras escribir con `In`/`Out`) |
| enumerado | `ProfileEntityType`: `Tangent` = 257, `Circular` = 258, `ParabolaSymmetric` = 259, `ParabolaAsymmetric` = 260, `None` = 262 | 2027 | `editar_rasante` (aviso de curvas que se rehacen) | valores leídos en la DLL; se compara el nombre exacto (`ParabolaSymmetric` contiene «aSymmetric») |
| propiedad | `AssemblyGroup.Name` (lectura) del ensamblaje de origen | 2027 | `crear_ensamblaje` (`copiar_de` con `grupo`) | ya se escribía desde 1.23.0; la lectura, por verificar |
| comportamiento | Cada recorrido de `Baseline.BaselineRegions` devuelve objetos `BaselineRegion` nuevos (`ReferenceEquals` nunca coincide) | 2027 | `regiones` (renombrar, borrar) | observado en Civil 3D (validación 1.25.0, pasos 4 y preparación): por eso la región se reconoce por nombre y rango. `BaselineRegionCollection.Remove(BaselineRegion)` **existe y funciona** (borrar pasó de 3 a 2 regiones) |
| comportamiento | Línea de comandos con una expresión LISP larga (`Document.SendStringToExecute`) | AutoCAD 2027 | `ejecutar_comando` (lisp) | 2066 caracteres (unos 2370 envuelta) no terminaron en 60 s; por partes de menos de ~800, bien. El límite de 2048 de `Comando.LimiteLineaLisp` está **por verificar** |


## 1.27.0 (`red_tuberias`: redes de tuberías por gravedad para alcantarillas), compilado contra las DLL reales

Firmas leídas en `AeccDbMgd.dll` de Civil 3D 2027 con `InspectC3D` (metadatos, 05/12/2026). Compila contra las DLL
reales. Verificados en Civil 3D 2027 el 05/12/2026 con la 1.27.0 (`informes/informe_validacion_127_20261205.md`) salvo lo que
se indica.

| Tipo | Miembro | Versión | Herramienta | Estado |
|---|---|---|---|---|
| método | `CivilDocument.GetPipeNetworkIds()` | 2027 | `red_tuberias` | verificado (05/12/2026) |
| método | `Network.Create(CivilDocument, ref string)` (estático) | 2027 | `red_tuberias` (crear, crear_obras_desde_csv) | verificado (05/12/2026): conserva el nombre |
| propiedad | `Network.PartsListId`, `PipePlanLayerId`, `StructurePlanLayerId`, `ReferenceSurfaceId`, `ReferenceAlignmentId` (escritura) | 2027 | `red_tuberias` (crear) | verificado (05/12/2026) |
| método | `Network.AddLinePipe(ObjectId familia, ObjectId tamaño, LineSegment3d, ref ObjectId, bool applyRules)` | 2027 | `red_tuberias` (agregar_tubo) | verificado (05/12/2026): con `applyRules = false` el tubo queda con las cotas pedidas (diferencia 0) |
| método | `Network.AddStructure(ObjectId familia, ObjectId tamaño, Point3d, double giro, ref ObjectId, bool applyRules)` | 2027 | `red_tuberias` (agregar_estructura) | verificado (05/12/2026) |
| método | `Pipe.ConnectToStructure(ConnectorPositionType, ObjectId, bool force)` | 2027 | `red_tuberias` (agregar_estructura) | verificado (05/12/2026): sin forzar, estructura nula y cabezal; el tubo no se mueve |
| propiedad | `Pipe.StartPoint`/`EndPoint` = puntos del **eje** del tubo (fondo = eje − alto interior / 2) | 2027 | `red_tuberias` | verificado (05/12/2026): el fondo medido en `Part.Solid3dBody` + `WallThickness` da 100,375 = 100,375 (Ø 0,90) y 99,5501 frente a 99,55 (marco 4,00 × 3,25 con pendiente 1 %: la cara extrema está inclinada) |
| propiedad | `Pipe.InnerDiameterOrWidth`, `InnerHeight`, `CrossSectionalShape`, `Length2D`, `Length3D`, `Length2DCenterToCenter`, `Slope`, `StartStructureId`, `EndStructureId` | 2027 | `red_tuberias` (leer) | verificado (05/12/2026), en unidades del dibujo (m); `Slope` en tanto por uno |
| propiedad | `Part.Name` (Part la vuelve a declarar **solo de lectura**); se escribe por `Civil.Entity.Name` | 2027 | `red_tuberias` | verificado (05/12/2026): los tubos y estructuras quedan con el nombre pedido |
| propiedad | `PartsList.PartFamilyCount` + `PartsList[int]`, `PartFamily.PartSizeCount` + `PartFamily[int]` (no enumerables, L-029) | 2027 | `red_tuberias` | verificado (05/12/2026) |
| propiedad | `PartFamily.Description`, `Domain`, `PartType`, `SweptShape`; `PartSize.SizeDataRecord` | 2027 | `red_tuberias` | verificado (05/12/2026) |
| método | `PartDataRecord.GetDataFieldBy(PartContextType)` con `PipeInnerDiameter` (401), `PipeInnerHeight` (402), `PipeInnerWidth` (403); `PartDataField.Value` y `Units` | 2027 | `red_tuberias` | verificado (05/12/2026): `Units` = mm en el catálogo métrico; se convierte a m |
| propiedad | `StylesRoot.PartsListSet` (`PartsListCollection`, enumerable como las demás colecciones de estilos; si no, Count e indexador) | 2027 | `red_tuberias` | verificado (05/12/2026) |
| propiedad | `Structure.Location`, `Rotation`, `RimElevation`, `SumpElevation`, `GetConnectedPipeNames()` | 2027 | `red_tuberias` (leer) | verificado (05/12/2026) |
| enumerado | `DomainType`: Pipe = 1, Structure = 2; `PartType`: Pipe = 10, StructNull = 101, StructJunction = 102, StructInletOutlet = 103; `SweptShapeType`: Circular = 2, Rectangular = 3; `ConnectorPositionType`: Start = 1, End = 2 | 2027 | `red_tuberias` | valores leídos en la DLL |
| comportamiento | `PartSize` leído como `Civil.DBObject.Name` da el nombre en inglés («900 mm Concrete Pipe») y `Part.PartSizeName` del tubo creado, el del catálogo en español («900 mm Tubería de hormigón») | 2027 | `red_tuberias` | observado (05/12/2026); por eso la simulación y la escritura pueden nombrar distinto el mismo tamaño |
| comportamiento | `Structure.Location.Z` de una estructura nula o de un cabezal: Civil 3D la recalcula (borde) al conectar; no se usa para las cotas | 2027 | `red_tuberias` | observado (05/12/2026) |


## 1.28.0: `cota_superficie` con muchos puntos (escrita sin probar; validada en Civil 3D el 06/12/2026, `informes/informe_validacion_128_20261206.md`)

No hay miembros nuevos: se reutilizan los que el plugin ya usaba, pero de otra forma (miles de llamadas en una sola
lectura y sin error por los puntos de fuera). Lo que hay que confirmar con `VALIDACION_128.md`:

| Tipo | Miembro | Versión | Herramienta | Estado |
|---|---|---|---|---|
| método | `Surface.FindElevationAtXY(double, double)` llamado hasta 250000 veces en una transacción; fuera de la superficie (dentro de la extensión, en un hueco) lanza y el plugin lo cuenta como `null` | 2027 | `cota_superficie` (puntos, malla, alineamiento) | **validado** (06/12/2026, VALIDACION_128, pasos 2 y 11g): 250000 puntos con `ms_lectura: 31`; los puntos fuera o en un hueco cuentan en `fuera` sin error (63 con 38 fuera; 1066 con 266 fuera en un hueco) |
| método | `Surface.GetGeneralProperties()` (`MinimumCoordinateX/Y`, `MaximumCoordinateX/Y`) como filtro previo: lo que cae fuera no se pregunta | 2027 | `cota_superficie` | ya usado en `extension_superficie` |
| método | `Alignment.PointLocation(estación, desplazamiento, ref x, ref y)` con desplazamientos distintos de 0 en cada progresiva | 2027 | `cota_superficie` (alineamiento) | **validado** (06/12/2026, VALIDACION_128, paso 3): con desplazamiento −10 da el mismo punto y la misma cota (104,5941) que `pk_a_punto` con `desplazamiento: -10` |

## 1.29.0: `interseccion` (escrita sin probar; validada en Civil 3D el 06/12/2026, `informes/informe_validacion_129_20261206.md`)

Firmas confirmadas en el catálogo de `memoria-firma` (consulta con `buscar_api`, 30/11/2026); el comportamiento, **por
verificar** con `VALIDACION_129.md` (paso 0 primero). El catálogo no trae los valores de `CurbReturnCurveGroupType`: el
plugin los elige por su nombre (`Interseccion.ElegirTipoCurva`) y `tipo_curva_api` lo fuerza.

| Tipo | Miembro | Versión | Herramienta | Estado |
|---|---|---|---|---|
| método | `Alignment.CreateConnectedAlignment(string alignmentName, ObjectId siteId, ObjectId layerId, ObjectId styleId, ObjectId labelSetId, ConnectedAlignmentParams p)` (estático, devuelve `ObjectId`) | 2027 | `interseccion` (crear) | **validado** (06/12/2026, VALIDACION_129, paso 0.c): crea el acuerdo y un `_.UNDO 1` lo quita. Con `ObjectId.Null` de conjunto de etiquetas falla: `ArgumentNullException: Value cannot be null. (Parameter 'labelSetId')`; el plugin pasa el de la configuración (`ConjuntoEtiquetasPorDefecto`, auditoría I6) |
| clase | `ConnectedAlignmentParams()`: `IncomingParentAlignmentId`, `IncomingParentAlignmentStation`, `OutgoingParentAlignmentId`, `OutgoingParentAlignmentStation`, `OffsetIn`, `OffsetOut`, `CurveGroupType`, `CurveRadius`, `ArcInRadius`, `ArcMiddleRadius`, `ArcOutRadius`, `ArcInLength`, `ArcOutLength` (lectura y escritura) | 2027 | `interseccion` (crear) | **validado** (06/12/2026, VALIDACION_129, pasos 0.c a 0.e). La progresiva es la del punto de tangencia: con radio 15 a 90°, la curva empieza en la pk pedida. `OffsetIn`/`OffsetOut` van **sin signo** (a la derecha del sentido en que el vehículo recorre el acuerdo): con el signo de las progresivas (−3,6 y 3) el acuerdo salió del lado contrario y cruzaba la calzada; con 3,6 y 3, en su esquina, tangente a los dos bordes, en una esquina con entrada «adelante» y en otra «atrás». Desde entonces `convencion_desplazamiento` = sin_signo por defecto |
| enum | `Autodesk.Civil.CurbReturnCurveGroupType` | 2027 | `interseccion` (crear, listar) | **validado** (06/12/2026, paso 0.a): `Arc`, `CCC`, `SCS`, `SSCS`, `SCSS`, `SSCSS`. La curva simple es `Arc` y la de tres centros `CCC` (los elige `ElegirTipoCurva`) |
| propiedad | `Alignment.IsConnectedAlignment`, `Alignment.ConnectedAlignmentInfo` (`IncomingParentAlignmentId`, `OutgoingParentAlignmentId`, `OffsetIn`, `OffsetOut`, `CurveGroupType`) | 2027 | `interseccion` (crear, listar) | **validado** (06/12/2026, paso 0.c): `IsConnectedAlignment` = `true` y `ConnectedAlignmentInfo` con `OffsetIn`/`OffsetOut` tal como se pasaron (3,6 y 3) |
| clase | `ConnectedAlignmentArcInfo.CurveRadius`; `ConnectedAlignmentCCCInfo.ArcInRadius`, `ArcMiddleRadius`, `ArcOutRadius`, `ArcInLength`, `ArcOutLength` | 2027 | `interseccion` (relectura) | **validado** (06/12/2026, pasos 0.c y 0.e): `ConnectedAlignmentInfo` es `ConnectedAlignmentArcInfo` con `Arc` y `ConnectedAlignmentCCCInfo` con `CCC`. Las entidades del acuerdo son `AlignmentLine`, `AlignmentArc` (o `AlignmentMultipleSegments` con 3 subentidades en el de tres centros) y `AlignmentLine` (los dos solapes) |
| propiedad | `ConnectedAlignmentParams.ConnectionOverlapLengthIn`, `ConnectionOverlapLengthOut` | 2027 | `interseccion` (crear: 1 m, `Interseccion.SolapeConexion`) | **validado** (06/12/2026, paso 0.c): con 0 (el valor por defecto) `CreateConnectedAlignment` falla con `ArgumentException: ConnectionOverlapLengthIn should be greater than 0.0.`; con 1 m, un tramo recto de 1 m sobre el borde antes de la curva (en la entrada) y otro después (en la salida); el acuerdo mide la curva más 2 m. También en `ConnectedAlignmentInfo` (lectura) |
| propiedad | `Alignment.SiteId` | 2027 | `interseccion` (crear: el sitio del eje principal) | confirmado en el catálogo; usado en `crear`, que funcionó (06/12/2026, VALIDACION_129, pasos 0.c y 3); no se comprobó aparte en qué sitio quedó el acuerdo |
| — | `Entity.IntersectWith`, `Alignment.StationOffset`, `Alignment.PointLocation`, `Profile.ElevationAt`, `Profile.CreateByLayout`, `ProfilePVICollection.AddPVI`, `Civil.Entity.Description` | 2027 | `interseccion` | ya ejecutados en otras herramientas |
| propiedad | `Alignment.SuperelevationCurves` (`StartStation`, `EndStation`) para saber si un eje tiene peralte en el cruce | 2027 | `interseccion` (perfil de los acuerdos y 502.12) | ya leído por `listar_peralte` |
| propiedad | `AlignmentEntity.SubEntityCount`, `AlignmentEntity[int]`, `AlignmentSubEntityArc.Radius` y `Delta` en un acuerdo | 2027 | `interseccion` (comprobación antes de confirmar: radios y giro) | **validado** en un alineamiento conectado (06/12/2026, VALIDACION_129, pasos 0.e, 3 y 13): el tres centros llega como una entidad con tres subentidades, y la medida antes de confirmar (radio ±0,01 m, giro ±2°) cuadró en todos los acuerdos |

## 1.30.0, bloque 1 (B-14.1): `inventario_dibujo` (escrita sin probar; validada en Civil 3D el 07/12/2026, `informes/informe_validacion_130_20261207.md`)

Con `memoria-firma` en la sesión (commit `61fb12a`): cada miembro se buscó en `catalogo/catalogo_c3d2027.sqlite` (generado
el 31/10/2026 de las DLL de Civil 3D 2027). Están **en el catálogo**, pero siguen **por verificar** en Civil 3D con
`VALIDACION_130.md`. Las propiedades de las operaciones se leen por reflexión (`ArbaMcp.Nucleo.OperacionesSuperficie`):
si una no existe, el campo queda vacío y no falla. Ningún miembro nuevo con enlace directo: los sustitutos de
`CompilarSinCivil` no cambian.

| Tipo | Miembro | Versión | Herramienta | Estado |
|---|---|---|---|---|
| propiedad | `Surface.Operations` (`SurfaceOperationCollection.Count` e indexador `Item[int]`) en todas las superficies, también de corredor y de volumen | 2027 | `inventario_dibujo` (definición) | **validado** (07/12/2026, VALIDACION_130, I.1, S.11 y S.13): en una TIN, en la Top de un corredor (`0: desde_corredor`) y en una superficie de volumen (el contorno «Puente») |
| propiedad | `SurfaceOperation.Enabled` (lectura) | 2027 | `inventario_dibujo` | **validado** (07/12/2026, VALIDACION_130, I.1 y S.10): `activa` sale `true` y, tras desactivarla, `false` |
| propiedad | `SurfaceOperationAddDEMFile.DEMFileName` y `SurfaceOperationAddPointFile.PointFileName` (lectura) | 2027 | `inventario_dibujo` (`archivo`, `ruta`) | **validado** (07/12/2026, VALIDACION_130, I.1, S.1 y S.6): `puntos_prueba.csv` y `dem_a.tif`/`dem_b.tif` |
| propiedad | `SurfaceOperationPasteSurface.SurfaceId` (lectura; el nombre con `DBObject`) | 2027 | `inventario_dibujo` (`superficie` pegada) | en catálogo; por verificar (la validación 1.30 no tuvo ninguna superficie pegada) |
| propiedad | `SurfaceOperationRaise.DeltaElevation` (lectura) | 2027 | `inventario_dibujo` (`delta`) | **validado** (07/12/2026, VALIDACION_130, S.9): `delta: -0.08` |
| propiedad | `SurfaceOperationAddBoundary.Name` y `BoundaryType` (lectura) | 2027 | `inventario_dibujo` (`nombre`, `tipo_contorno`) | **validado** (07/12/2026, VALIDACION_130, S.12 y S.13): `Recorte prueba [Outer]` y `nombre: "Puente"`, `tipo_contorno: "Hide"` |
| método | `Profile.ElevationAt(double)` en un perfil de superficie (EG), en progresivas repartidas | 2027 | `inventario_dibujo` (`muestras`) | ejecutado en un perfil de terreno (07/12/2026, VALIDACION_130, I.1: 20 `muestras`); los valores no se compararon con otra lectura |
| método | `TinVolumeSurface.GetVolumeProperties()` y `CutFactor`/`FillFactor` (lectura) | 2027 | `inventario_dibujo` (`volumen`) | ya usados en `calcular_volumenes` (validados con la 1.14.0) |

## 1.30.0, bloque 6 (B-4.1): `editar_rasante` con `mismo_objeto` (escrita sin probar; validada en Civil 3D el 07/12/2026, salvo R.8)

Confirmados en el catálogo de `memoria-firma` el 02/12/2026; ninguno probado en Civil 3D (`VALIDACION_130.md`, pasos R).

| Tipo | Firma | En el catálogo | Herramienta | Estado |
|---|---|---|---|---|
| método | `ProfileEntityCollection.Clear() → void` | sí | `editar_rasante` (`mismo_objeto`, `metodo` = `clear`) | **validado** (07/12/2026, R.2, en una rasante FG): deja `Entities.Count` = 0 y `PVIs.Count` = 0. Un `_.UNDO 1` lo deshace (R.4). En un bordillo de retorno, por verificar (R.8 no aplicó: el dibujo no tenía intersección) |
| método | `ProfileEntityCollection.Remove(ProfileEntity entity) → void` | sí | `editar_rasante` (`metodo` = `remove_at`, las curvas) | **validado** (07/12/2026, VALIDACION_130, R.5: `vaciado: "ProfileEntityCollection.Remove/RemoveAt"`, mismo handle, 4 PVI; `_.UNDO 1` vuelve a 3) |
| método | `ProfileEntityCollection.RemoveAt(int index) → void` | sí | `editar_rasante` (`metodo` = `remove_at`, las tangentes desde la última) | **validado** (07/12/2026, VALIDACION_130, R.5, como `Remove`) |
| método | `ProfilePVICollection.RemoveAt(int index) → void` | sí (también hay `RemoveAt(double station, double elevation)`) | `editar_rasante` (`metodo` = `remove_at`, solo si quedan PVI) | por verificar: en R.5 no quedaron PVI tras quitar las entidades, así que no se llamó |
| propiedad | `ProfileEntityCollection.Count`, `ProfilePVICollection.Count` (`int`, lectura) | sí | `editar_rasante` (comprobar que el perfil quedó vacío) | **validado** (07/12/2026, VALIDACION_130, R.2 y R.5: `entidades_quitadas: 3` y el perfil vacío antes de escribir) |
| método | `ProfilePVICollection.AddPVI(double station, double elevation)`, `ProfileEntityCollection.AddFreeSymmetricParabolaByPVIAndCurveLength(ProfilePVI, double)`, `AddFreeCircularCurveByPVIAndLength(ProfilePVI, double)` | sí | `editar_rasante` (`mismo_objeto`) | validados sobre un perfil **nuevo** (1.10.0). Sobre un perfil **vaciado** (07/12/2026, R.2, con `Clear` y con `remove_at`): `AddPVI` en la progresiva inicial del eje (0) lanza «Value does not fall within the expected range», aunque en otra progresiva (10, 400) funciona; las parábolas sí |
| método | `ProfileEntityCollection.AddFixedTangent(Point2d inicio, Point2d fin) → ProfileTangent` | sí | `editar_rasante` (`mismo_objeto`: el primer tramo de un perfil vaciado) | **validado en un script** (07/12/2026, `ejecutar_codigo` simulado): en el perfil vaciado crea los PVI 0 y 400; después `AddPVI(600)`, `AddPVI(814.159)` y dos parábolas dieron 4 PVI, 3 tangentes y 2 curvas con las cotas pedidas. En la herramienta, **validado** (07/12/2026, VALIDACION_130, R.2 a R.5, con la corrección `996c3f6`: mismo handle `755F`, 4 PVI y 2 curvas; un `_.UNDO 1` vuelve al perfil de antes) |
| enumerado | `Autodesk.Civil.DatabaseServices.ProfileType` (texto de `ToString()`) | el tipo sí, los valores no | `editar_rasante` | valores leídos en `AeccDbMgd.dll` con `InspectC3D` (02/12/2026): `EG` = 0, `FG` = 1, `Superimposed` = 2, `File` = 3, `CorridorFeature` = 4, `OffsetProfile` = 6, `CurbReturnProfile` = 7. Se rechazan `EG` y los derivados (`Superimposed`, `CorridorFeature`, `OffsetProfile`); `FG` por el camino de la 1.25.0 o en el mismo objeto; los demás solo con `mismo_objeto`. El tipo de los «Niveles ajustados» de Vehicle Tracking, sin ver |
| propiedad | `ObjectId.Handle` (AutoCAD) | — | `editar_rasante` (relectura del handle) | API estable, ya usada en el plugin |

## 1.30.0, bloque 7 (B-7.1): `crear_ensamblaje` con `accion=reemplazar_pieza` (escrita sin probar; validada en Civil 3D el 07/12/2026)

Confirmados en el catálogo de `memoria-firma` el 02/12/2026; ninguno probado en Civil 3D (`VALIDACION_130.md`, pasos N).

| Miembro | Firma (catálogo `memoria-firma`) | Confirmado en el catálogo | Estado | Qué hay que verificar |
|---|---|---|---|---|
| `Assembly.ReplaceSubassembly` | `void ReplaceSubassembly(ObjectId subassemblyId, ObjectId targetSubassemblyId)` | sí (sin descripción) | **validado** (07/12/2026, VALIDACION_130, N.4, N.5 y N.8): con `(nueva, vieja)` la nueva queda en el sitio de la vieja, la vieja se borra del dibujo (`borrada_del_dibujo: true`), las piezas que colgaban de ella pasan a la nueva, el cambio se descarta al abortar (simulación), deja una entrada de Deshacer y un `_.UNDO 1` lo devuelve todo | Se llama `(nueva, vieja)` por el nombre de los argumentos, como `InsertSubassemblyBefore(subassemblyId, targetSubassemblyId)`. Qué hace con la vieja (¿la borra o la deja suelta?), con las piezas que colgaban de ella, con el lado y los parámetros de la nueva, y si se deshace al abortar la transacción (simulación) y con `_.UNDO 1` |
| `SubassemblyGenerator.ProjectOrAssemblyName` | `string ProjectOrAssemblyName { get; set; }` | sí | **validado** en piezas de Composer (07/12/2026, VALIDACION_130, N.10: la búsqueda con `pkt_actual: "BordilloA.pkt"` encontró la pieza); en las de la paleta, por verificar qué trae | Que en una pieza de Subassembly Composer traiga la ruta del `.pkt` (lo usa `pkt_actual`); en una de la paleta, qué trae |
| `Subassembly.IsFromSubassemblyComposer` | `bool IsFromSubassemblyComposer { get; }` | sí | por verificar (solo informa; la validación no lo leyó aparte) | `true` en las piezas PKT |
| `Subassembly.HasParentAssembly` | `bool HasParentAssembly { get; }` | sí | por verificar (en N.4 la vieja quedó borrada, así que no se leyó) | Solo informa de la pieza vieja tras el reemplazo (`en_un_ensamblaje`) |

Ya usados antes y sin cambios: `SubassemblyCollection.ImportStockSubassembly` / `ImportSACSubassembly` /
`GetSubassemblyIdsByName`, `Subassembly.Side` / `HasSide` / `SubassemblyHookTo` / `GeometryGenerator`,
`Param*.Value`, `AssemblyGroup.GetSubassemblyIds`, `Assembly.Location`, `ObjectId.IsErased` (AutoCAD, estable). Los cuatro
nuevos están en `herramientas-dev/CompilarSinCivil/Stubs/Civil3D.cs`. Ningún valor de enumerado nuevo.

## 1.30.0, bloques 2 y 4 (B-1.1, B-1.2, B-8.1, B-8.2, B-8.3, B-5.2): acciones nuevas de `superficie` (escrita sin probar; validada en Civil 3D el 07/12/2026)

Confirmados en el catálogo de `memoria-firma` el 02/12/2026 y añadidos a los sustitutos; todos **por verificar** en Civil 3D
(`VALIDACION_130.md`, pasos S).

| Miembro | Firma (catálogo) | En el catálogo | Estado | Usado en |
|---|---|---|---|---|
| `TinSurface.DEMFilesDefinition` | `SurfaceDefinitionDEMFiles { get; }` | sí | **validado** (07/12/2026, VALIDACION_130, S.2 y S.3) | dem, reemplazar_datos |
| `SurfaceDefinitionDEMFiles.AddDEMFile` | `(string filename)` → `SurfaceOperationAddDEMFile` | sí | **validado** (07/12/2026, VALIDACION_130, S.3 y S.7: `n_dem` 0 → 1 y 15651 puntos) | dem, reemplazar_datos (quitar_y_anadir) |
| `SurfaceDefinitionDEMFiles.AddDEMFile` | `(string filename, bool useCustomNullElevation, double customeNullElevation)` | sí | **validado** (07/12/2026, VALIDACION_130, S.5: «(cota nula -9999)», 15651 puntos) | dem con `cota_nula` |
| `SurfaceDefinitionDEMFiles.AddDEMFile` | `(string filename, string coordinateSystemCode, bool useCustomNullElevation, double customeNullElevation)` | sí | por verificar (la validación no usó `sistema_coordenadas`) | dem con `sistema_coordenadas` |
| `SurfaceDefinitionBase<T>.Count` / `Item[int]` | `int Count { get; }`, `T this[int]` | sí | **validado** (07/12/2026, VALIDACION_130, S.2 y S.3: `n_dem` y `ultimo_dem`) | dem (`n_dem`, `ultimo_dem`) |
| `SurfaceOperationAddDEMFile.DEMFileName` | `string { get; set; }` | sí (rw) | **validado**, también el `set` (07/12/2026, VALIDACION_130, S.6: `dem_a.tif` → `dem_b.tif` en el mismo objeto, y la cota sube 1 m) | reemplazar_datos (nombre) |
| `SurfaceOperationAddDEMFile.CoordinateSystemCode`, `UseCustomNullElevation`, `CustomeNullElevation` | `string`, `bool`, `double` (solo lectura) | sí | **validado** (07/12/2026, VALIDACION_130, S.7: `quitar_y_anadir` con un DEM) | reemplazar_datos (quitar_y_anadir) |
| `SurfaceOperationAddPointFile.PointFileName` | `string { get; set; }` | sí (rw) | **validado**, también el `set` (07/12/2026, VALIDACION_130, S.8: `puntos_prueba.csv` → `puntos_prueba_2.csv`, la cota sube 1 m) | reemplazar_datos (nombre) |
| `SurfaceOperationAddPointFile.FileFormat`, `UseAdjustedElevation`, `ShouldTransformPointCoordinates`, `ShouldExpandCoordinateData` | `PointFileFormat`, `bool`, `bool`, `bool` (solo lectura) | sí | por verificar (`quitar_y_anadir` solo se probó con un DEM) | reemplazar_datos (quitar_y_anadir) |
| `SurfaceDefinitionPointFiles.AddPointFile` | `(string pointFilename, PointFileFormat pointFileFormat, bool useAdjustedElevation, bool shouldTransformPointCoordinate, bool shouldExpandCoordinateData)` | sí | por verificar (la de dos argumentos está validada desde 1.7.0; `quitar_y_anadir` solo se probó con un DEM) | reemplazar_datos (quitar_y_anadir) |
| `PointFileFormat.Name` + `PointFileFormatCollection.GetPointFileFormats(db)` | `string`; `static (Database)` | sí | validados en 1.7.0 | reemplazar_datos (formato por nombre) |
| `SurfaceOperationCollection.RemoveAt` | `void RemoveAt(int index)` | sí | **validado** (07/12/2026, VALIDACION_130, S.7 y S.11) | quitar_operacion, reemplazar_datos (quitar_y_anadir) |
| `SurfaceOperationCollection.Item[int]` | `SurfaceOperation this[int]` | sí | validado en 1.25.0 (lectura) | reemplazar_datos, activar_operacion |
| `SurfaceOperation.Enabled` | `bool { get; set; }` | sí (rw) | **validado**, también el `set` (07/12/2026, VALIDACION_130, S.10: la cota vuelve a la de antes al desactivar y cambia al activar) | activar_operacion, reemplazar_datos |
| `SurfaceOperation.MoveUp` | `void MoveUp()` | sí | **validado** (07/12/2026, VALIDACION_130, S.7): sube **hacia el índice 0** | reemplazar_datos (quitar_y_anadir) |
| `TinSurface.RaiseSurface` | `SurfaceOperationRaise RaiseSurface(double deltaElevation)` | sí | **validado** (07/12/2026, VALIDACION_130, S.9: −0,08 m, mínimo y máximo −0,08) | elevar |
| `SurfaceOperationRaise.DeltaElevation` | `double { get; }` | sí | **validado** (07/12/2026, VALIDACION_130, S.9: `delta: -0.08`) | elevar (`ultimo_delta`) |
| `Surface.BoundariesDefinition` | `SurfaceDefinitionBoundaries { get; }` (en `Surface`, no solo en `TinSurface`) | sí | **validado** en `TinVolumeSurface` (07/12/2026, VALIDACION_130, S.13: «Puente [Hide]», el corte baja de 8693.5185 a 8451.7826) | contorno, quitar_contorno en VOL |
| `SurfaceDefinitionBoundaries.AddBoundaries` | `(Point2dCollection points, double midOrdinateDistance, SurfaceBoundaryType boundaryType, bool useNonDestructiveBreakline)` → `SurfaceOperationAddBoundary` | sí | **validado** (07/12/2026, VALIDACION_130, S.12: 4 vértices, área 30000, sin polilínea nueva) | contorno con `vertices` |
| `GeneralSurfaceProperties.MinimumElevation` / `MaximumElevation` | `double` | sí | validado (`extension_superficie`) | elevar |

Valores de enumerados: no se usa ninguno nuevo (`SurfaceBoundaryType` sigue con `Outer`, `Hide` y `Show`, por nombre).

## 1.30.0, bloque 5 (B-5.1): herramienta `polilinea` (escrita sin probar; validada en Civil 3D el 07/12/2026)

Confirmados en el catálogo de `memoria-firma` el 02/12/2026; los nuevos, **por verificar** en Civil 3D (`VALIDACION_130.md`, pasos P).

| Firma | Confirmado en el catálogo | Estado |
|---|---|---|
| `Polyline3d(Poly3dType type, Point3dCollection vertices, bool closed)` con `Poly3dType.SimplePoly` | sí (el valor del enumerado no está en el catálogo) | ya usado en `superficie` rotura con corredor (abierta); abierta, **validada** también en `polilinea` (07/12/2026, VALIDACION_130, P.2 a P.6); **cerrada = true, por verificar** |
| `Polyline()`, `Polyline.AddVertexAt(int, Point2d, double, double, double)` | sí | ya usados (`editar_alineamiento`, polilínea temporal); en el dibujo, **validados** (07/12/2026, VALIDACION_130, P.1: `LWPOLYLINE` en la capa `Contornos` con 4 vértices) |
| `Polyline.Elevation` (escritura) | sí (`Double rw`) | **por verificar** (P.1 no pidió `elevacion`) |
| `Polyline.Closed` (escritura) | sí (`Boolean rw`) | **validado** (07/12/2026, VALIDACION_130, P.1: `cerrada: true`, longitud 300) |
| `Polyline.NumberOfVertices` | sí | ejecutado (1.8.0) |
| `Polyline.GetPoint3dAt(int)` | sí | ejecutado (07/12/2026, VALIDACION_130, P.1); **por verificar** que dé la z = `Elevation` con una elevación distinta de 0 |
| `Polyline.Length`, `Polyline3d.Length` | sí | **validado** (07/12/2026, VALIDACION_130, P.1: 300 en 2D; P.2: 200.5237 en 3D) |
| `Polyline3d.Closed` (lectura) | sí | ejecutado sin error (07/12/2026, VALIDACION_130, P.2 a P.6); el valor `true` no se probó |
| `Polyline3d.GetEnumerator()` (recorre los `ObjectId` de los vértices) | sí (devuelve `IEnumerator`; el tipo de cada elemento no está en el catálogo) | ejecutado (07/12/2026, VALIDACION_130, P.2 a P.6); **por verificar** que no salga el aviso «No se pudieron recorrer los vértices» (el informe no lo nombra); si falla, respaldo con `Curve.EndParam` y `Curve.GetPointAtParameter` (catálogo sí; por verificar) y aviso |
| `PolylineVertex3d.Position` (lectura) | sí | **por verificar**, con `GetEnumerator` |
| `Entity.LayerId` (escritura), `Entity.Layer` (lectura), `LayerTable.Has`, `LayerTable.Add`, `BlockTableRecord.AppendEntity`, `Transaction.AddNewlyCreatedDBObject` | sí | ya usados (`AsegurarCapa`, roturas) |
| `Alignment.PointLocation`, `StartingStation`, `EndingStation`; `Profile.ElevationAt`, `StartingStation`, `EndingStation`; `Surface.FindElevationAtXY` | sí | ejecutados (`pk_a_punto`, `cota_superficie`, volúmenes) |
| `Alignment.SuperelevationCurves`, `SuperelevationCriticalStations`, `SuperelevationCriticalStation.Station`/`GetSlope` (lectura de `listar_peralte`) | sí | ejecutados (ronda D) |
| `Alignment.GetCrossSlopeAtStation(double, SuperelevationCrossSegmentType, bool)` | sí | por verificar (tarea 7.4); aquí solo para el diagnóstico |

Sustitutos añadidos en `herramientas-dev/CompilarSinCivil/Stubs/AutoCAD.cs`: `Polyline.Elevation`, `Polyline3d.Length` e
`IEnumerable`, `Vertex` y `PolylineVertex3d.Position`.

## 1.30.0, bloque 3 (B-3.1 a B-3.3): ejes con clotoides y LandXML con espirales y sin cuadro (escrita sin probar; validada en Civil 3D el 07/12/2026, salvo E.15)

Confirmados en el catálogo de `memoria-firma` el 02/12/2026; todos **por verificar** en Civil 3D (`VALIDACION_130.md`, pasos E). Los valores
de los enumerados, que el catálogo no trae, se leyeron en la DLL real con `InspectC3D` (metadatos, sin ejecutar Civil 3D), como en la 1.25.0.

| Tipo | Miembro (firma) | Confirmado en el catálogo | Dónde se usa | Estado |
|---|---|---|---|---|
| método | `AlignmentEntityCollection.AddFreeSCS(int previousEntityId, int nextEntityId, double spiral1Param, double spiral2Param, SpiralParamType spType, double radius, bool isGreaterThan180, SpiralType spiralDefinition) → AlignmentSCS` | sí | `crear_alineamiento_desde_polilinea`, `editar_alineamiento reemplazar`, `landxml importar` (`AnadirCurvasDelPlan`) | **validado** (07/12/2026, VALIDACION_130, E.2, E.5 y E.6): espirales simétricas, asimétricas (50 y 30) y de un solo lado: **acepta una espiral de 0** |
| enumerado | `Autodesk.Civil.DatabaseServices.SpiralParamType`: se busca `Length` (luego `SpiralLength`, `LengthValue`) | sí el tipo; **los valores no** (el catálogo no los trae) | ídem | `Length` = 1 y `AValue` = 0 leídos en `AeccDbMgd.dll` con `InspectC3D` (02/12/2026); `Length` **validado** (07/12/2026, VALIDACION_130, E.2 a E.6) |
| enumerado | `Autodesk.Civil.SpiralType`: se busca `Clothoid` (luego `Clotoid`, `Euler`) | sí el tipo; los valores no | ídem | `Clothoid` = 256 leído en `AeccDbMgd.dll` con `InspectC3D` (02/12/2026; también `SineHalfWave`, `JapaneseCubic`, `Bloss`, `CubicParabola`, `Sinusoidal`, `BiQuadratic`, `NSWCubic` y los `Offset…`); `Clothoid` **validado** (07/12/2026, VALIDACION_130, E.3 y E.11: el LandXML dice `spiType="clothoid"`) |
| clase | `AlignmentSCS` (solo como tipo devuelto por `AddFreeSCS`) | sí | — | **validado** (07/12/2026, VALIDACION_130, E.2) |
| propiedad | `AlignmentSubEntity.StartPoint`, `EndPoint` (`Point2d`), `EndStation` (`double`) | sí | `landxml exportar`; `EndStation` también en `CurvasDelAlineamiento` (SCS) | **validado** (07/12/2026, VALIDACION_130, E.10, E.11 y E.13: el LandXML exportado vuelve a importarse con la misma longitud y los mismos PI) |
| propiedad | `AlignmentSubEntityArc.CenterPoint` (`Point2d`) | sí | `landxml exportar` | **validado** (07/12/2026, VALIDACION_130, E.11 y E.13) |
| propiedad | `AlignmentSubEntitySpiral.SPIPoint` (`Point2d`), `SpiralDefinition` (`SpiralType`) | sí | `landxml exportar` (PI y sentido de la espiral, `spiType`) | **validado** (07/12/2026, VALIDACION_130, E.11: `spiType="clothoid"`, y E.13) |
| clase | `AlignmentSubEntityLine` | sí | `landxml exportar` (antes `listar_pis` la reconocía por el nombre de la clase) | **validado** (07/12/2026, VALIDACION_130, E.10: `"Line": 2`) |
| propiedad | `AlignmentCurve.StartPoint`, `EndPoint`; `AlignmentArc.CenterPoint`; `AlignmentSpiral.RadiusIn`, `RadiusOut`, `SPIPoint`, `SpiralDefinition` | sí | `landxml exportar`, solo si una entidad no tiene subentidades | por verificar (solo se usa si una entidad no tiene subentidades; no pasó en la validación) |
| ya usados | `AddFixedLine(Point3d, Point3d)` (1.25.0), `AddFreeCurve`, `SubEntityCount` e indexador, `ProfilePVI.RawStation`, `ProfileCircular.Radius`, `CivilDocument.GetSurfaceIds` | sí | `landxml importar` con espirales (rectas PI a PI) y `exportar` | los de 1.8.0 y 1.15.0 validados; el resto como estaban |

Sustitutos añadidos en `herramientas-dev/CompilarSinCivil/Stubs/Civil3D.cs`: `AddFreeSCS`, `AlignmentSCS`,
`AlignmentSpiral`, `AlignmentSubEntityLine`, `SpiralParamType` y `Autodesk.Civil.SpiralType` (vacíos), puntos y
`EndStation`/`Length` de `AlignmentSubEntity`, `CenterPoint`, `SPIPoint`, `SpiralDefinition` y `StartPoint`/`EndPoint`
de `AlignmentCurve`.
