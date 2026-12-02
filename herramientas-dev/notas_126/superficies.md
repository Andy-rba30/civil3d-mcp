# Notas 1.26.0: acciones nuevas de `superficie` (B-1.1, B-1.2, B-8.1, B-8.2, B-8.3 y B-5.2)

Rama `tmp/126-superficies`. Estas notas sustituyen, para esta rama, a los cambios en los documentos compartidos
(`CONTRATO.md`, `INSTRUCCIONES_AGENTE.md`, `miembros_por_verificar_civil3d.md`, `VALIDACION_*`), que se hacen al juntar
las ramas de la 1.26. Nada de esto se ha probado en Civil 3D: solo las pruebas del núcleo, la compilación contra
sustitutos y las del puente.

Código: `ArbaMcp/Herramientas.Superficies.Accion.cs` (la herramienta), `ArbaMcp.Nucleo/SuperficieAcciones.cs`
(nombres de acción y `EsLectura`), `ArbaMcp.Nucleo/DatosSuperficie.cs` (archivo, sobrecarga de `AddDEMFile`, método de
reemplazo, `MoveUp`, delta y cotas de elevar, operaciones que no se quitan), `ArbaMcp.Nucleo/ContornoVertices.cs`
(vértices de un contorno), `ArbaMcp.Pruebas/SuperficieDefinicionPruebas.cs` y los sustitutos de
`herramientas-dev/CompilarSinCivil/Stubs/Civil3D.cs`. Reutiliza `OperacionesSuperficie` (`Leer`, `Resolver`,
`SinOperacion`, `Firma`, `TieneArchivo`, `Describir`), `LeerOperaciones` y `ExtensionDe`.

---

## 1. Texto nuevo de la fila de `superficie` en `CONTRATO.md`

Sustituye la fila actual (la de la 1.25.0) por esta:

| `superficie` (1.25.0; ampliada en 1.26.0) | accion* (crear, pegar, rotura, contorno, quitar_contorno, dem, reemplazar_datos, elevar, operaciones, quitar_operacion, activar_operacion), superficie*, origen, estilo, polilineas (json), lineas_caracteristicas (json), corredor, codigo, superficie_corredor, poligono, vertices (json), tipo, nombre, contorno, archivo, sistema_coordenadas, cota_nula (number), operacion, metodo, delta (number), activa (boolean), simular | Acciones sobre superficies. **crear**: TIN **vacía** (`TinSurface.Create(db, nombre)` o con estilo), sin archivo de puntos; error si el nombre existe; `datos.siguiente_paso` dice que un terreno desde un DEM es `crear` y luego `dem`. **pegar** (superficie = destino TIN, origen): `TinSurface.PasteSurface` + `Rebuild`; si ya estaba pegada, solo reconstruye; el pegado se reconoce leyendo cada operación entera; `datos.operaciones`. **rotura** (TIN): `polilineas` y/o `lineas_caracteristicas`, con `BreaklinesDefinition.AddStandardBreaklines(ids, 1, 0, 0, 0)`, o `corredor` con `codigo` / `superficie_corredor`. **contorno**: en una **TIN o una superficie de volumen TIN** (1.26.0, B-8.1: `Surface.BoundariesDefinition`), `poligono` (handle de polilínea cerrada o nombre de línea característica) **o** `vertices` `[[x, y], ...]` (1.26.0, B-5.2: al menos 3 puntos distintos y finitos, área no nula; el plugin quita los repetidos y el de cierre y pasa el polígono cerrado a `SurfaceDefinitionBoundaries.AddBoundaries(Point2dCollection, 1.0, SurfaceBoundaryType, true)`; no hace falta dibujar la polilínea y no hay aviso de «no borres la polilínea»), excluyentes; `tipo` exterior (por defecto), ocultar o mostrar; `nombre` opcional; `datos.vertices` y `datos.area` con vértices. En una **superficie de corredor** (se detecta sola), `tipo` extension_corredor (por defecto), talud_por_linea_base o exterior_poligono, como antes (`vertices` da error). **quitar_contorno** (TIN o volumen TIN): `contorno` = nombre o índice; `BoundariesDefinition.RemoveAt`. **dem** (1.26.0, B-1.1; TIN): `archivo` (ruta completa; debe existir y no estar vacío; una extensión que no sea .tif, .tiff, .dem, .asc, .adf, .flt, .dt0, .dt1 o .dt2 solo avisa), `sistema_coordenadas` y `cota_nula` opcionales: `TinSurface.DEMFilesDefinition.AddDEMFile(archivo)`, `(archivo, true, cota_nula)` o `(archivo, sistema_coordenadas, hay cota_nula, cota_nula)`, y `Rebuild`. Relee `n_dem` (+1), `ultimo_dem` (nombre del archivo), `puntos` y `extension` (aviso si no ganó puntos). La simulación comprueba el archivo (devuelve `archivo` con ruta, nombre, extensión, bytes y megabytes) y que la superficie sea TIN, y avisa que los puntos solo se saben al construir. Si la superficie no existe, el error dice que son dos llamadas (`crear` y `dem`). **reemplazar_datos** (1.26.0, B-1.2; TIN): `archivo` (ruta nueva, debe existir), `operacion` (índice o nombre del archivo actual; opcional si solo hay una operación DEM o de archivo de puntos) y `metodo`: `nombre` (por defecto: escribe `SurfaceOperationAddDEMFile.DEMFileName` o `SurfaceOperationAddPointFile.PointFileName` y reconstruye; si al releer sigue el archivo viejo, error que propone `metodo=quitar_y_anadir`) o `quitar_y_anadir` (`Surface.Operations.RemoveAt(i)`, la añade con `AddDEMFile` (con el sistema de coordenadas y la cota nula de la vieja) o `PointFilesDefinition.AddPointFile(ruta, formato, ...)` (con el formato `FileFormat` y las opciones de la vieja), conserva `Enabled` y la devuelve a su índice con `SurfaceOperation.MoveUp()`). Sin recrear la superficie: los corredores y superficies de volumen que la usan no se rompen. Relee la operación del mismo índice (`ruta`, `archivo`), `firma` (los tipos en orden, igual que antes), `n_operaciones` y `handle` (el mismo); `datos.handle` y `datos.mismo_objeto`. **elevar** (1.26.0, B-8.2; TIN construida y al día, con puntos): `delta` (m, distinto de 0; negativo baja): `TinSurface.RaiseSurface(delta)` + `Rebuild`; verifica `n_elevar` (+1), `ultimo_delta` = delta y `cotas_desplazadas` = true (cota mínima y máxima de `GetGeneralProperties` desplazadas delta ±0,001); la simulación da `cota_minima` y `cota_maxima` previstas. **operaciones** (1.26.0, B-8.3): **solo lectura**, sin copia ni entrada de Deshacer (contexto de aplicación, como `regiones verificar`): `superficie`, `tipo`, `handle`, `n_operaciones`, `firma`, `operaciones` (cada una con `indice`, `tipo`, `clase`, `activa` y, según el tipo, `archivo`/`ruta`, `superficie`, `delta`, `nombre`, `tipo_contorno`, `error`), `puntos`, `extension`, `esta_desactualizada`. **quitar_operacion** (1.26.0, B-8.3; cualquier superficie): `operacion` = índice, tipo (si solo hay una de ese tipo), nombre del archivo, de la superficie pegada o del contorno: `Surface.Operations.RemoveAt(i)` + `Rebuild`; relee `operaciones` (textos «índice: tipo 'detalle'»), `firma` y `n_operaciones`, que deben ser los de antes sin esa operación; `datos.quitada`; aviso si aportaba puntos; la operación `desde_corredor` de una superficie de corredor no se quita. **activar_operacion** (1.26.0): `operacion` y `activa`* (boolean): `SurfaceOperation.Enabled = activa` + `Rebuild`; relee `activa` y `descripcion`; aviso si ya estaba así; la operación `desde_corredor` no se desactiva. Las escrituras: simular, copia, una entrada de Deshacer, relectura y verificación. Sustituye a `pegar_superficie`, `agregar_linea_rotura_superficie` y `agregar_contorno_superficie_corredor` (retiradas, con su sustituta en el puente). |

Ejemplos `curl` nuevos (debajo de los de `superficie` de la 1.25.0):

```powershell
# 1.26.0: superficie (dem, reemplazar_datos, elevar, operaciones, quitar_operacion, activar_operacion, contorno con vértices o en un VOL)
curl.exe -X POST $u @h -d '{"tool":"superficie","args":{"accion":"crear","superficie":"Terreno DEM"}}'
curl.exe -X POST $u @h -d '{"tool":"superficie","args":{"accion":"dem","superficie":"Terreno DEM","archivo":"C:\\Proyectos\\prueba\\dem_a.tif","simular":true}}'
curl.exe -X POST $u @h -d '{"tool":"superficie","args":{"accion":"dem","superficie":"Terreno DEM","archivo":"C:\\Proyectos\\prueba\\dem_a.tif","cota_nula":-9999},"timeout_s":600}'
curl.exe -X POST $u @h -d '{"tool":"superficie","args":{"accion":"operaciones","superficie":"Terreno DEM"}}'
curl.exe -X POST $u @h -d '{"tool":"superficie","args":{"accion":"reemplazar_datos","superficie":"Terreno DEM","archivo":"C:\\Proyectos\\prueba\\dem_b.tif","simular":true}}'
curl.exe -X POST $u @h -d '{"tool":"superficie","args":{"accion":"reemplazar_datos","superficie":"Terreno DEM","operacion":"0","archivo":"C:\\Proyectos\\prueba\\dem_a.tif","metodo":"quitar_y_anadir"},"timeout_s":600}'
curl.exe -X POST $u @h -d '{"tool":"superficie","args":{"accion":"elevar","superficie":"Terreno","delta":-0.08,"simular":true}}'
curl.exe -X POST $u @h -d '{"tool":"superficie","args":{"accion":"quitar_operacion","superficie":"Terreno","operacion":"elevar"}}'
curl.exe -X POST $u @h -d '{"tool":"superficie","args":{"accion":"activar_operacion","superficie":"Terreno","operacion":"1","activa":false}}'
curl.exe -X POST $u @h -d '{"tool":"superficie","args":{"accion":"contorno","superficie":"Terreno","vertices":[[1000,1950],[1300,1950],[1300,2050],[1000,2050]],"tipo":"exterior","nombre":"Recorte prueba","simular":true}}'
curl.exe -X POST $u @h -d '{"tool":"superficie","args":{"accion":"contorno","superficie":"Corredor 1 - Volumen","vertices":[[1100,1990],[1150,1990],[1150,2010],[1100,2010]],"tipo":"ocultar","nombre":"Puente"}}'
```

---

## 2. Líneas para `INSTRUCCIONES_AGENTE.md`

- Terreno desde un DEM: `superficie accion=crear` y después `accion=dem` con `archivo` (simular primero; con un DEM grande, `timeout_s` 600). Para cambiar los datos de un terreno que usan corredores o VOL, `accion=reemplazar_datos`: nunca borrar y recrear la superficie.
- La definición de una superficie se lee con `superficie accion=operaciones` (no deja Deshacer); se cambia con `elevar`, `quitar_operacion` y `activar_operacion` usando el `indice` de esa lectura.
- Un contorno sin polilínea: `superficie accion=contorno` con `vertices` `[[x, y], ...]` (no dibujar con `_.PLINE`); también vale en una superficie de volumen.

---

## 3. Miembros de la API nuevos

Todos confirmados en el catálogo de `memoria-firma` (`catalogo_c3d2027.sqlite`, consultado el 02/12/2026) y añadidos a
los sustitutos; todos **por verificar** en Civil 3D. Para `miembros_por_verificar_civil3d.md`, sección 1.26.0.

| Miembro | Firma (catálogo) | En el catálogo | Estado | Usado en |
|---|---|---|---|---|
| `TinSurface.DEMFilesDefinition` | `SurfaceDefinitionDEMFiles { get; }` | sí | por verificar | dem, reemplazar_datos |
| `SurfaceDefinitionDEMFiles.AddDEMFile` | `(string filename)` → `SurfaceOperationAddDEMFile` | sí | por verificar | dem, reemplazar_datos (quitar_y_anadir) |
| `SurfaceDefinitionDEMFiles.AddDEMFile` | `(string filename, bool useCustomNullElevation, double customeNullElevation)` | sí | por verificar | dem con `cota_nula` |
| `SurfaceDefinitionDEMFiles.AddDEMFile` | `(string filename, string coordinateSystemCode, bool useCustomNullElevation, double customeNullElevation)` | sí | por verificar | dem con `sistema_coordenadas` |
| `SurfaceDefinitionBase<T>.Count` / `Item[int]` | `int Count { get; }`, `T this[int]` | sí | por verificar (ya validado en `BoundariesDefinition`, 1.25.0) | dem (`n_dem`, `ultimo_dem`) |
| `SurfaceOperationAddDEMFile.DEMFileName` | `string { get; set; }` | sí (rw) | por verificar (sobre todo el `set`) | reemplazar_datos (nombre) |
| `SurfaceOperationAddDEMFile.CoordinateSystemCode`, `UseCustomNullElevation`, `CustomeNullElevation` | `string`, `bool`, `double` (solo lectura) | sí | por verificar | reemplazar_datos (quitar_y_anadir) |
| `SurfaceOperationAddPointFile.PointFileName` | `string { get; set; }` | sí (rw) | por verificar (sobre todo el `set`) | reemplazar_datos (nombre) |
| `SurfaceOperationAddPointFile.FileFormat`, `UseAdjustedElevation`, `ShouldTransformPointCoordinates`, `ShouldExpandCoordinateData` | `PointFileFormat`, `bool`, `bool`, `bool` (solo lectura) | sí | por verificar | reemplazar_datos (quitar_y_anadir) |
| `SurfaceDefinitionPointFiles.AddPointFile` | `(string pointFilename, PointFileFormat pointFileFormat, bool useAdjustedElevation, bool shouldTransformPointCoordinate, bool shouldExpandCoordinateData)` | sí | por verificar (la de dos argumentos está validada desde 1.7.0) | reemplazar_datos (quitar_y_anadir) |
| `PointFileFormat.Name` + `PointFileFormatCollection.GetPointFileFormats(db)` | `string`; `static (Database)` | sí | validados en 1.7.0 | reemplazar_datos (formato por nombre) |
| `SurfaceOperationCollection.RemoveAt` | `void RemoveAt(int index)` | sí | por verificar | quitar_operacion, reemplazar_datos (quitar_y_anadir) |
| `SurfaceOperationCollection.Item[int]` | `SurfaceOperation this[int]` | sí | validado en 1.25.0 (lectura) | reemplazar_datos, activar_operacion |
| `SurfaceOperation.Enabled` | `bool { get; set; }` | sí (rw) | por verificar el `set` (la lectura sale en `inventario_dibujo`) | activar_operacion, reemplazar_datos |
| `SurfaceOperation.MoveUp` | `void MoveUp()` | sí | por verificar (¿«arriba» = hacia el índice 0?) | reemplazar_datos (quitar_y_anadir) |
| `TinSurface.RaiseSurface` | `SurfaceOperationRaise RaiseSurface(double deltaElevation)` | sí | por verificar | elevar |
| `SurfaceOperationRaise.DeltaElevation` | `double { get; }` | sí | por verificar (se lee por reflexión en `OperacionesSuperficie`) | elevar (`ultimo_delta`) |
| `Surface.BoundariesDefinition` | `SurfaceDefinitionBoundaries { get; }` (en `Surface`, no solo en `TinSurface`) | sí | por verificar en `TinVolumeSurface` | contorno, quitar_contorno en VOL |
| `SurfaceDefinitionBoundaries.AddBoundaries` | `(Point2dCollection points, double midOrdinateDistance, SurfaceBoundaryType boundaryType, bool useNonDestructiveBreakline)` → `SurfaceOperationAddBoundary` | sí | por verificar (se llama por reflexión, como la de `ObjectIdCollection`) | contorno con `vertices` |
| `GeneralSurfaceProperties.MinimumElevation` / `MaximumElevation` | `double` | sí | validado (`extension_superficie`) | elevar |

Valores de enumerados: no se usa ninguno nuevo (`SurfaceBoundaryType` sigue con `Outer`, `Hide` y `Show`, por nombre).

---

## 4. Pasos de validación en Civil 3D

**Qué abrir:** Civil 3D 2027 con una **copia** del dibujo de prueba del flujo vial (`C:\Proyectos\prueba\prueba_superficies.dwg`:
TIN `Terreno` creada con `crear_superficie_tin` desde `puntos_prueba.csv`, `Corredor 1` con su Datum y el VOL
`Corredor 1 - Volumen` de `calcular_volumenes`), guardado en disco; el plugin de esta rama con `ARBAMCP`; el agente con
el MCP `civil3d`. Preparar en `C:\Proyectos\prueba\` dos DEM GeoTIFF de la misma zona: `dem_a.tif` (por ejemplo, exportado
de `Terreno` con «Exportar superficie a DEM» de Civil 3D) y `dem_b.tif` (el mismo con las cotas 1 m más altas), y
`puntos_prueba_2.csv` (copia de `puntos_prueba.csv` con todas las cotas +1). Tras cada escritura real, mirar el menú
Deshacer (**una** entrada «Grupo de comandos») y `backups\` (un archivo `prueba_superficies_<AAAAMMDD_HHMMSS>_superficie.dwg`
o la copia reutilizada, con `copia.reutilizada: true`). Las lecturas y simulaciones no dejan ni entrada ni archivo.
Los decisivos van con ★.

### Paso 1 ★ — `operaciones` (solo lectura)
- **Qué escribir:** `superficie` con `{"accion":"operaciones","superficie":"Terreno"}`.
- **Qué debería ver:** `ok: true`; `result.superficie: "Terreno"`, `tipo: "TIN"`, `handle` (anotarlo), `n_operaciones: 1`,
  `firma: "archivo_puntos"`, `operaciones: [{"indice": 0, "tipo": "archivo_puntos", "clase": "SurfaceOperationAddPointFile",
  "activa": true, "archivo": "puntos_prueba.csv", "ruta": "C:\\Proyectos\\prueba\\puntos_prueba.csv"}]`, `puntos` > 0 y
  `extension`. **Ninguna** entrada nueva en Deshacer, **ningún** archivo nuevo en `backups\`, una línea `ok: true` en
  `mcp_log.jsonl`. Si deja entrada en Deshacer, `EsLectura` no llegó al servidor.

### Paso 2 — `crear` y `dem` simulado
- **Qué escribir:** `{"accion":"crear","superficie":"Terreno DEM"}`; después
  `{"accion":"dem","superficie":"Terreno DEM","archivo":"C:\\Proyectos\\prueba\\dem_a.tif","simular":true}`.
- **Qué debería ver:** `crear`: `datos.siguiente_paso` empieza por «Para un terreno desde un DEM (GeoTIFF de dron...), llama
  ahora a superficie accion=dem». `dem` simulado: `simulado: true`, `cambios` con `n_dem` y `ultimo_dem`; `antes.n_dem: 0`,
  `antes.ultimo_dem: null`, `despues.n_dem: 1`, `despues.ultimo_dem: "dem_a.tif"`; `archivo` con `nombre: "dem_a.tif"`,
  `extension: ".tif"`, `bytes` = tamaño del archivo; `avisos` con «El número de puntos y la extensión solo se saben al
  construir la superficie». Sin entrada en Deshacer ni copia.

### Paso 3 ★ — `dem` real
- **Qué escribir:** `{"accion":"dem","superficie":"Terreno DEM","archivo":"C:\\Proyectos\\prueba\\dem_a.tif"}` (con
  `timeout_s` 600 si el DEM es grande).
- **Qué debería ver:** `simulado: false`, `mensaje: "Añadir el archivo DEM 'C:\Proyectos\prueba\dem_a.tif' a la superficie TIN
  'Terreno DEM' y reconstruirla"`, `cambios` con `n_dem` (0 → 1), `ultimo_dem` (null → "dem_a.tif"), `puntos` (0 → N > 0) y
  `extension`; **sin** el aviso «La superficie no ganó puntos». `copia.ruta` en `backups\`; una entrada en Deshacer. Después
  `extension_superficie` de `Terreno DEM` parecida a la de `Terreno`, y `cota_superficie` en un punto interior parecida en las dos.
  `_.UNDO 1` debe dejar `Terreno DEM` sin el DEM (`operaciones` con `n_operaciones: 0`); rehacer la llamada para seguir.

### Paso 4 — errores de `dem`
- **Qué escribir:** (a) `{"accion":"dem","superficie":"Terreno DEM","archivo":"C:\\Proyectos\\prueba\\no_existe.tif"}`;
  (b) `{"accion":"dem","superficie":"Terreno X","archivo":"C:\\Proyectos\\prueba\\dem_a.tif"}`;
  (c) `{"accion":"dem","superficie":"Corredor 1 - Volumen","archivo":"C:\\Proyectos\\prueba\\dem_a.tif","simular":true}`.
- **Qué debería ver:** (a) «No existe el archivo 'C:\Proyectos\prueba\no_existe.tif' en la PC de Civil 3D...»; (b) «No existe la
  superficie 'Terreno X'. Un terreno nuevo desde un DEM son dos llamadas: superficie accion=crear con superficie='Terreno X' y
  después accion=dem con 'archivo'. Usa listar_superficies...»; (c) «... es TinVolume: los archivos DEM se añaden a superficies
  TIN...». Ninguno deja entrada en Deshacer ni archivo en `backups\` (comprobación previa).

### Paso 5 — `dem` con `cota_nula`
- **Qué escribir:** `crear` `Terreno DEM 2` y `{"accion":"dem","superficie":"Terreno DEM 2","archivo":"C:\\Proyectos\\prueba\\dem_a.tif","cota_nula":-9999}`.
- **Qué debería ver:** `mensaje` con «(cota nula -9999)», `n_dem` 0 → 1 y `puntos` > 0. En Prospector, la definición de
  `Terreno DEM 2` muestra el DEM. (Opcional: lo mismo con `sistema_coordenadas` = el código del dibujo, que da
  `extension_superficie` en `sistema_coordenadas.codigo`.)

### Paso 6 ★ — `reemplazar_datos` por nombre (B-1.2)
- **Qué escribir:** primero `{"accion":"reemplazar_datos","superficie":"Terreno DEM","archivo":"C:\\Proyectos\\prueba\\dem_b.tif","simular":true}`
  y después lo mismo sin `simular`. Antes, anotar `cota_superficie` de `Terreno DEM` en un punto interior y el `handle` del paso 1 de
  `Terreno DEM` (`operaciones`).
- **Qué debería ver:** simulación: `cambios` con `ruta` y `archivo` (`dem_a.tif` → `dem_b.tif`). Real: `simulado: false`,
  `cambios` con `ruta` (`C:\Proyectos\prueba\dem_a.tif` → `C:\Proyectos\prueba\dem_b.tif`) y `archivo`; `datos.metodo: "nombre"`,
  `datos.handle` = el anotado, `datos.mismo_objeto: true`; una entrada en Deshacer y la copia. `cota_superficie` en el mismo
  punto ≈ 1 m más. `operaciones` sigue con `n_operaciones: 1` y `archivo: "dem_b.tif"`. **Si responde «sigue con el archivo
  ...: Civil 3D no aceptó el cambio de nombre. Repite con metodo=quitar_y_anadir»**, anotarlo (DEMFileName no se puede escribir)
  y seguir con el paso 7.

### Paso 7 ★ — `reemplazar_datos` con `quitar_y_anadir` y orden de la definición
- **Qué escribir:** `{"accion":"elevar","superficie":"Terreno DEM","delta":0.5}` (para tener dos operaciones), `operaciones`
  (debe dar `firma: "dem, elevar"`), y `{"accion":"reemplazar_datos","superficie":"Terreno DEM","operacion":"0","archivo":"C:\\Proyectos\\prueba\\dem_a.tif","metodo":"quitar_y_anadir"}`.
- **Qué debería ver:** `simulado: false`, `cambios` con `ruta` y `archivo` (→ `dem_a.tif`), **sin** `firma` ni `handle` en
  `cambios` (no cambiaron); `datos.metodo: "quitar_y_anadir"`, `datos.mismo_objeto: true`. `operaciones`: `0: dem 'dem_a.tif'`,
  `1: elevar '0.5'` (la operación nueva volvió al índice 0: `MoveUp` sube hacia el índice 0). **Si sale «El dibujo no refleja el
  cambio pedido en 'firma': se pidió 'dem, elevar' y ... tiene 'elevar, dem'»**, `MoveUp` va al revés: anotarlo (se corrige con
  `MoveDown` o `SwapAt`). Una entrada en Deshacer; `_.UNDO 1` deja otra vez `dem_b.tif`.

### Paso 8 — `reemplazar_datos` en un archivo de puntos
- **Qué escribir:** `{"accion":"reemplazar_datos","superficie":"Terreno","archivo":"C:\\Proyectos\\prueba\\puntos_prueba_2.csv"}`.
- **Qué debería ver:** `cambios` con `ruta` y `archivo` (`puntos_prueba.csv` → `puntos_prueba_2.csv`), `datos.mismo_objeto: true`;
  `cota_superficie` en un punto ≈ +1. `listar_corredores` / `estado_corredor` de `Corredor 1` sin objetivos rotos (siguen en
  `Terreno`). Deshacer con `_.UNDO 1` antes del paso 9.

### Paso 9 ★ — `elevar`
- **Qué escribir:** `{"accion":"elevar","superficie":"Terreno","delta":-0.08,"simular":true}` y después sin `simular`.
  Antes, `cota_superficie` en un punto interior.
- **Qué debería ver:** simulación: `cambios` con `n_elevar` (0 → 1), `ultimo_delta` (null → -0.08), `cota_minima` y `cota_maxima`
  (las de antes − 0.08). Real: `mensaje: "Bajar la superficie 'Terreno' -0.08 m (TinSurface.RaiseSurface) y reconstruirla"`,
  `cambios` con `n_elevar`, `ultimo_delta`, `cota_minima`, `cota_maxima` y `cotas_desplazadas` (→ true); `datos.delta: -0.08`,
  `datos.tolerancia_cotas: 0.001`. `cota_superficie` en el mismo punto: 0.08 menos. `operaciones`: `firma: "archivo_puntos, elevar"`
  y la operación 1 con `delta: -0.08`. Una entrada en Deshacer.
- Error: `{"accion":"elevar","superficie":"Terreno","delta":0}` → «'delta' debe ser distinto de 0 ...», sin copia ni Deshacer.

### Paso 10 ★ — `activar_operacion`
- **Qué escribir:** `{"accion":"activar_operacion","superficie":"Terreno","operacion":"elevar","activa":false}`; después
  `{"accion":"activar_operacion","superficie":"Terreno","operacion":"1","activa":true}`; y sin `activa`.
- **Qué debería ver:** la primera: `cambios` con `descripcion` (`1: elevar '-0.08'` → `1: elevar '-0.08' (desactivada)`) y
  `activa` (true → false); `cota_superficie` vuelve a la de antes del paso 9. La segunda: `activa` false → true y la cota vuelve
  a bajar 0.08. Sin `activa`: «Falta el parámetro obligatorio 'activa': true para activar la operación, false para
  desactivarla.» sin copia ni Deshacer.

### Paso 11 ★ — `quitar_operacion`
- **Qué escribir:** `{"accion":"quitar_operacion","superficie":"Terreno","operacion":"elevar","simular":true}` y después sin
  `simular`. Y `{"accion":"quitar_operacion","superficie":"Corredor 1 - Top","operacion":"0","simular":true}` (si `Corredor 1 - Top`
  existe).
- **Qué debería ver:** real: `cambios` con `n_operaciones` (2 → 1), `firma` (`archivo_puntos, elevar` → `archivo_puntos`) y
  `operaciones` (`["0: archivo_puntos 'puntos_prueba.csv'", "1: elevar '-0.08'"]` → `["0: archivo_puntos 'puntos_prueba.csv'"]`);
  `datos.quitada: "1: elevar '-0.08'"`; `cota_superficie` como antes del paso 9; una entrada en Deshacer. La de la superficie de
  corredor: si su operación 0 es `desde_corredor`, «La operación 0 es la que une la superficie a su corredor
  (SurfaceOperationCreatedFromCorridor): no se quita...»; anotar los tipos que da `operaciones` en una superficie de corredor.

### Paso 12 ★ — `contorno` con `vertices` en una TIN (B-5.2)
- **Qué escribir:** `{"accion":"contorno","superficie":"Terreno","vertices":[[1000,1950],[1300,1950],[1300,2050],[1000,2050],[1000,1950]],"tipo":"exterior","nombre":"Recorte prueba"}`
  (las coordenadas deben caer dentro de `Terreno`: ajustarlas con `extension_superficie`).
- **Qué debería ver:** `cambios` con `n_contornos` (+1) y `contornos` (con `"Recorte prueba [Outer]"` al final); `datos.vertices: 4`,
  `datos.area: 30000`; `avisos` con «Se quitaron 1 vértices de 'vertices' repetidos o de cierre» y **sin** «No borres la
  polilínea». `cota_superficie` en (1150, 2000) da cota y en un punto fuera del rectángulo, error de fuera de la superficie.
  En pantalla, la superficie recortada al rectángulo; **ninguna polilínea nueva** en el dibujo. Una entrada en Deshacer.
  **Si responde «Civil 3D no pudo añadir el contorno (...)»**, anotar el mensaje literal: puede que la sobrecarga de
  `Point2dCollection` no quiera el vértice de cierre repetido (ver riesgos).
- Errores (sin copia ni Deshacer): con `vertices` y `poligono` a la vez → «'vertices' y 'poligono' son excluyentes...»;
  `[[0,0],[1,1],[2,2]]` → «... están alineados: el contorno tendría área nula...»; `[[0,0],[1,1]]` → «'vertices' necesita al
  menos 3 puntos distintos...».

### Paso 13 ★ — `contorno` y `quitar_contorno` en una superficie de volumen (B-8.1)
- **Qué escribir:** `inventario_dibujo` (o el volumen de `calcular_volumenes`) para anotar corte y relleno de
  `Corredor 1 - Volumen`; `{"accion":"contorno","superficie":"Corredor 1 - Volumen","vertices":[[1100,1990],[1150,1990],[1150,2010],[1100,2010]],"tipo":"ocultar","nombre":"Puente"}`;
  `{"accion":"operaciones","superficie":"Corredor 1 - Volumen"}`; y `{"accion":"quitar_contorno","superficie":"Corredor 1 - Volumen","contorno":"Puente"}`.
- **Qué debería ver:** `contorno`: `ok: true` (en la 1.25.0 respondía «es TinVolumeSurface»), `cambios` con `n_contornos` (0 → 1)
  y `contornos: ["Puente [Hide]"]`; en pantalla, el hueco del rectángulo en el VOL; corte y relleno algo menores. `operaciones`:
  una operación `contorno` con `nombre: "Puente"` y `tipo_contorno: "Hide"`. `quitar_contorno`: `n_contornos` 1 → 0 y los
  volúmenes de antes. Una entrada en Deshacer por cada escritura.

---

## 5. Riesgos y dudas

1. **`DEMFileName` / `PointFileName` escribibles** según el catálogo, pero no se sabe si Civil 3D vuelve a leer el archivo al
   reconstruir o si el `set` se ignora. Si al releer sigue el viejo, la herramienta da error y propone `metodo=quitar_y_anadir`;
   si el `set` no hace efecto ni en la misma transacción, el error sale antes de confirmar y no cambia nada.
2. **`MoveUp`**: se supone que «arriba» es hacia el índice 0 (el orden de la definición en Propiedades de superficie). Si es al
   revés, la relectura falla por `firma` (paso 7) con el dibujo ya cambiado (hay copia y `_.UNDO 1`); la corrección sería
   `MoveDown` o `SwapAt`.
3. **Polígono de `vertices` cerrado**: se pasa a `AddBoundaries(Point2dCollection, ...)` con el primer vértice repetido al final.
   No se sabe si Civil 3D lo quiere abierto; si lo rechaza, quitar el vértice de cierre en `PoligonoContorno.Cerrado`. No se
   comprueba si el polígono se corta a sí mismo.
4. **Formato del archivo de puntos** en `quitar_y_anadir`: se busca por el nombre del `FileFormat` de la operación vieja entre
   los formatos del dibujo; si no aparece, se usa el objeto leído de la operación vieja después de quitarla (podría no ser válido).
5. **DEM grandes**: `Rebuild` de un DEM de millones de puntos puede pasar de los 120 s; `superficie` ya está en
   `HERRAMIENTAS_LARGAS` del puente, pero por `curl` hay que pasar `timeout_s`. La simulación no lee el DEM (no hay número de
   puntos previsto).
6. **Extensiones de DEM** (.tif, .tiff, .dem, .asc, .adf, .flt, .dt0–.dt2): sacadas de la ayuda de Civil 3D, sin confirmar en la
   2027; fuera de la lista solo hay aviso.
7. **`elevar`** exige una TIN al día y con puntos (si está desactualizada, error que pide `reconstruir_superficie`), porque la
   comprobación compara la cota mínima y máxima antes y después. En superficies con contornos que recortan, el desplazamiento
   de las dos cotas debería seguir siendo exacto; si no, la herramienta responde error tras escribir (deshacer con `_.UNDO 1`).
8. **`quitar_operacion`** admite cualquier superficie y cualquier operación salvo `desde_corredor`; quitar el pegado o el único
   DEM deja la superficie sin esos puntos (hay aviso). En una superficie de corredor, solo se ha protegido esa operación.
9. **`n_dem` y `ultimo_dem`** se leen de `DEMFilesDefinition` (Count e indexador) suponiendo que el último índice es el DEM
   recién añadido.
10. `listar_superficies` sigue dando `n_contornos: null` en las superficies de volumen (está en `Herramientas.cs`, que esta rama
    no toca): para ver sus contornos, `superficie accion=operaciones` o la respuesta de `contorno`.
