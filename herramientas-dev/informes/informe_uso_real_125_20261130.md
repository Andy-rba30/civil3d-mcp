# Informe de uso real de la 1.25.0 (30/11/2026)

Rama `tarea/9-pendientes-obra`. Instalada en la PC con `ArbaMcp\instalar.ps1` y probada en un dibujo de obra, con
copias de seguridad, para terminar trabajos reales: superficie de diseño combinada y glorietas. No es la validación
completa de `VALIDACION_125.md`, que sigue pendiente con un dibujo genérico de prueba.

## 1. Compilación con las DLL reales (corregido en f2904e1)

La rama no compilaba contra Civil 3D 2027 (los sustitutos de `CompilarSinCivil` no coincidían con la API real):

| Archivo | Error | Corrección |
|---|---|---|
| `Herramientas.LandXml.cs` | `AddFixedCurve(Point3d, Point3d, Point3d)` no existe | `AddFixedCurve(inicio, fin, radio, horario)`; arcos de más de 180° partidos en el punto medio |
| `Herramientas.Superficies.Accion.cs` | `SurfaceBoundaryType` no está en `DatabaseServices` | `Autodesk.Civil.SurfaceBoundaryType` |
| `Herramientas.Alineamientos.Bordes.cs` | `new SubassemblyTargetInfoCollection()` no tiene constructor público | Si `GetTargets()` es nulo, se salta la región |

Sustitutos alineados con la API real. Tras la corrección: `CompilarSinCivil` sin errores, xUnit 881/881, pytest del
puente 446/446 y del evaluador 21/21. `ping` responde `"version": "1.25.0"` y `tools/list` muestra `regiones`,
`superficie`, `editar_alineamiento`, `editar_rasante`, `landxml` y `comparar_con_ortofoto`.

## 2. Fallos encontrados al usarla (para corregir en la nube)

1. **`superficie pegar`: sigue el falso error del bloque A1.** Pega (comprobado con `cota_superficie`), pero responde
   «origen_pegado: se pidió True y después de escribir tiene False». La lectura de operaciones de
   `Herramientas.Superficies.cs` (líneas 100–112) no reconoce el pegado en Civil 3D 2027.
2. **`superficie contorno`: falso error.** El contorno se aplica (`listar_superficies` da `n_contornos: 1` y
   `cota_superficie` no devuelve nada fuera del polígono), pero responde «n_contornos: se pidió 1 y después de
   escribir tiene 0». `ContornosTin` recorre `Api.Lista(tin.BoundariesDefinition)` y en 2027 esa enumeración sale
   vacía. Hay que usar `Count` + indexador, como `listar_superficies`.
3. **`superficie quitar_contorno`: no ve los contornos** («Contornos: ninguno» cuando hay uno), por el mismo
   `ContornosTin`. Sin esta corrección no se puede quitar un contorno.
4. **Contorno cuya polilínea se borró:** al borrar la polilínea de un contorno no destructivo, la TIN queda con una
   operación rota y `superficie contorno` responde «SurfaceException: Failure». Hubo que borrar la superficie y
   crearla de nuevo. Propuesta: avisar en `contorno` de que la polilínea no se debe borrar, o detectar la operación
   rota y ofrecer quitarla.

## 3. Lo que hizo falta fuera del MCP (candidatos a herramienta)

- **Superficie de una glorieta de Vehicle Tracking.** Su corredor no genera líneas características (`superficie
  rotura` con `corredor`: «Códigos disponibles: (vacío)») y su superficie de corredor solo cubre un brazo. Se
  resolvió con un script: secciones de las 44 líneas base cada 2 m con `seccion_corredor`, coordenadas con
  `pk_a_punto` del eje y cota de la rasante («Niveles ajustados») + la cota relativa de la sección, el plano del
  anillo ajustado por mínimos cuadrados, un archivo PNEZD → `crear_superficie_tin`, y el contorno exterior
  calculado como la unión de las franjas entre secciones (cierre morfológico de 2,5 m) → `superficie contorno`.
  Propuesta: acción `desde_corredor` en `superficie` (secciones → puntos → TIN con contorno) para corredores sin
  líneas características.
- **`seccion_corredor` da la cota relativa** a la línea base, no la absoluta. Añadir la cota absoluta (o la de la
  rasante en esa progresiva) evitaría una llamada por sección.
- **Isla elevada dentro de un pavimento:** una TIN propia de la isla pegada encima de la superficie de diseño. Las
  líneas de rotura solas no bastan porque quedan puntos del pavimento dentro de la isla.

## 4. ¿Sirve la 1.25 para repetir el flujo de obra?

| Paso del flujo (28–30/11) | Antes | Con la 1.25 |
|---|---|---|
| Rehacer ejes y rasantes sobre la vía existente | `ejecutar_codigo`, LISP, scripts | `editar_alineamiento`, `editar_rasante reproyectar`, `vertices` (sin probar en Civil 3D) |
| Peralte en algunas curvas | `ejecutar_codigo` | `aplicar_peralte pis` / `reemplazar` (sin probar) |
| Bordes con sobreancho rehechos | LISP para borrar | `crear_bordes_calzada reemplazar` / `actualizar` (sin probar) |
| Importar objetivos LandXML | `LANDXMLIN` a mano | `landxml importar` (sin probar; la curva por tres puntos ya se corrigió) |
| Corredores con muchas regiones | ~40 llamadas por corredor + scripts `cor.py`, `rangos.py`, `rehacer.py` | `crear_corredor` con `regiones`, `regiones dividir/rango/borrar/rehacer` (sin probar) |
| Errores de objetivos (lado, cobertura, berma negativa) | script `diag.py` | `regiones verificar` (sin probar) |
| Varios objetivos en un parámetro | polilínea 3D en «L» | `asignar_objetivos` con lista (sin probar) |
| Estilo de códigos del corredor | paleta de propiedades | `crear_corredor estilo_codigos` / `regiones` (sin probar) |
| Superficie de diseño combinada | archivo «semilla» + COM | `superficie crear/pegar/rotura/contorno`: **funciona**, con los falsos errores del punto 2 |
| Glorietas y T (asistentes nativos) | puntero | sigue con el puntero; receta en `docs/receta_glorietas.md` |
| Superficie de las glorietas | — | script externo (punto 3) |
| Ortofoto | script `grad.py` | `comparar_con_ortofoto` (sin probar) |

**Conclusión:** la 1.25 cubre casi todo lo que en obra se hizo con código o a mano, salvo los asistentes nativos
(glorietas y T, sin API) y la superficie de las glorietas. Lo usado hoy funciona, pero `superficie` informa errores
falsos que confunden al agente y hay que corregirlos antes del merge. El resto está sin probar en Civil 3D: falta
correr `VALIDACION_125.md` con un dibujo genérico.

## 5. Correcciones (30/11/2026, commit fa07318)

Hechas en local, compilando contra las DLL reales de Civil 3D 2027, sin instalar el plugin ni tocar el dibujo de obra.

**Causa común de los fallos 1 a 3.** En Civil 3D 2027 la lista de operaciones de una superficie
(`Surface.Operations`, `SurfaceOperationCollection`) y la de contornos (`BoundariesDefinition`,
`SurfaceDefinitionBase<SurfaceOperationAddBoundary>`) **no se pueden recorrer** como una lista (no implementan
`IEnumerable`): solo tienen `Count` y un índice `[i]`. El plugin las recorría con `Api.Lista` (un `foreach`), que
devolvía una lista vacía sin dar error. Comprobado con `buscar_api` y con `InspectC3D`. Los sustitutos de
`CompilarSinCivil` sí se podían recorrer, por eso no se vio antes.

| Fallo | Corrección |
|---|---|
| 1. `pegar`: «origen_pegado: se pidió True y tiene False» | Las operaciones se leen con `Count` + índice (`Herramientas.Superficies.cs`, `OperacionesSuperficie`). El pegado se reconoce por la operación `SurfaceOperationPasteSurface` con `SurfaceId` = origen; si no se reconociera, por una operación más que antes (con aviso), como ya estaba previsto |
| 2. `contorno`: «n_contornos: se pidió 1 y tiene 0» | Los contornos se leen con `Count` + índice (`LeerContornosTin` en `Herramientas.Superficies.Accion.cs`), igual que `listar_superficies`; nombre y tipo salen de cada operación de contorno |
| 3. `quitar_contorno` no veía los contornos | Misma lectura; el contorno se quita con `BoundariesDefinition.RemoveAt(índice)` llamado directamente (antes, por reflexión sobre una lista vacía) |
| 4. Contorno con la polilínea borrada: «SurfaceException: Failure» | `contorno` avisa siempre de que la polilínea no se debe borrar. Un contorno ilegible o sin vértices sale en la lista como «(posiblemente roto: ...)» y genera un aviso. Si Civil 3D rechaza el contorno nuevo, el error dice «Civil 3D no pudo añadir el contorno (...). La superficie no cambia.», nombra el contorno roto y pide quitarlo con `superficie accion=quitar_contorno` (contorno = su índice) |

Lógica nueva en el núcleo (`ArbaMcp.Nucleo/SuperficieAcciones.cs`: `ContornoLeido`, `Describir`, `PareceRoto`,
`AvisoNoBorrarPoligono`, `AvisoContornosRotos`, `ErrorContornoRechazado`) con 3 pruebas xUnit nuevas. Sustitutos
alineados con la API real (sin `IEnumerable`). Miembros anotados en `miembros_por_verificar_civil3d.md`, sección
«1.25.0, correcciones del uso real».

**Pruebas:** compilación contra las DLL reales sin errores (2 advertencias anteriores, de otros archivos); xUnit
884/884; `CompilarSinCivil` sin errores; pytest del puente 446/446 y del evaluador 21/21.

**Queda por verificar en Civil 3D** (con un dibujo genérico, dentro de `VALIDACION_125.md`):

1. `superficie pegar` sobre una TIN vacía: `ok: true`, `despues.origen_pegado: true` y, en `datos.operaciones`, una
   `SurfaceOperationPasteSurface (SurfaceId=<handle del origen>)`. Repetirlo: `ya_estaba_pegada: true`.
2. `superficie contorno` con una polilínea cerrada: `ok: true`, `antes.n_contornos: 0`, `despues.n_contornos: 1` y el
   aviso «No borres la polilínea...»; `listar_superficies` da `n_contornos: 1`.
3. `superficie quitar_contorno` con `contorno: "0"`: `despues.n_contornos: 0` y la superficie vuelve a cubrir la zona.
4. En una **copia**: crear un contorno, borrar su polilínea, `superficie contorno` con otra polilínea. Anotar si el
   contorno viejo sale como «(posiblemente roto: ...)» (la detección es una suposición: no se sabe qué devuelve Civil 3D
   para una operación rota) y si el error trae la explicación nueva. Luego `quitar_contorno` del roto y repetir el
   contorno nuevo: debe dar `ok: true`.
