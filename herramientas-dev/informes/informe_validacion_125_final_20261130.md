# Validación final de la 1.25.0 en Civil 3D 2027 (30/11/2026)

Repetición de la validación de `informe_validacion_125_20261130.md` con las correcciones F1–F14 y los hallazgos H1–H7 de
`auditoria_correcciones_125_20261130.md`. Rama `tarea/9-pendientes-obra` (PR #60).

**Dibujo:** copia nueva de un dibujo de prueba genérico (`dibujos_prueba\PRUEBA_1221.dwg` → `PRUEBA_125b.dwg`),
preparada como dice la tabla del principio del informe anterior (`Corredor Peralte` con su región renombrada a R01 y
dividida en 277 y 554; `Eje 2` recto de 400 m creado con `vertices`; polilínea `74CA` para el paso 3). No se usó ningún
dibujo de obra para probar. Las respuestas completas están en el registro de la sesión; al final van recortadas a 800
caracteres.

## Instalación (H3)

| Comprobación | Resultado |
|---|---|
| Civil 3D antes de cerrarlo | `ping` respondió; `guardar_dibujo` del dibujo activo `ok`; los dos dibujos abiertos con `Saved = :vlax-true`. Cerrado con `_.QUIT`; 0 procesos `acad` |
| Primera instalación | commit `89a741f`; `instalar.ps1` 0 errores (las 2 advertencias CS0618 de siempre); `ArbaMcp.dll` del bundle: 30/11/2026 11:46:46, `ProductVersion` `1.25.0+89a741f…` |
| Puente | proceso del puerto 8001 terminado y `PuenteMcp\.venv\Scripts\python.exe main.py` arrancado de nuevo |
| `ping` (H3) | `"version": "1.25.0", "commit": "89a741f", "compilado": "2026-11-30 11:46:46"` |
| Segunda instalación (tras corregir F8b) | Civil 3D cerrado (solo tenía la copia de prueba, sin guardar); commit `8b5fb75`; `ArbaMcp.dll` 11:58:20; `ping`: `"commit": "8b5fb75", "compilado": "2026-11-30 11:58:20"` |

## Resumen

| Paso | Qué se comprobó | Resultado |
|---|---|---|
| H3 | `ping` con `commit` y `compilado` | **Pasa** |
| 0 | `pegar_superficie` retirada | **Pasa** |
| 1 | `superficie crear` + `pegar` | **Pasa** (`datos.operaciones`: `SurfaceOperationPasteSurface (SurfaceId=746B)`; cotas iguales; repetido, `ya_estaba_pegada: true`) |
| 2 (F4) | `deshacer_objetivos` tras dos objetivos con `mas_cercano` | **Pasa**: `ok`, sin «se pidió 'mas_cercano'», un solo objetivo y `opcion: null` (dos veces) |
| 3 | `regiones verificar` | **Pasa** (R02 `cubre_inicio: false`, `sin_objetivo [[277,277],[554,554]]`, `limites_validos [277.25, 553.75]`; R03 `lado_equivocado [[554, 831.3274]]`; 47 archivos en `backups\` antes y después) |
| 4 (F3) | `regiones renombrar` y `borrar` | **Pasa**: las dos con `ok` y la relectura correcta |
| 4 (F13, H2) | `rehacer` sin R02 | **Pasa**: `despues.nombres` `["R01", "R03"]`; `objetivos_copiados: 4` en los dos tramos, igual que `listar_objetivos` (4 de los 6 parámetros de objetivo con algo asignado; antes de H2 daba 6); un tramo nuevo con `ensamblaje` en medio toma `R02` |
| 14 | `_.UNDO 1` tras `borrar` y `rehacer` | **Pasa con una observación**: deshace `borrar` y, en 4 de 5 intentos, `rehacer` (ver «Observación abierta») |
| 6 (F11) | `crear_bordes_calzada reemplazar` | **Pasa**: `antes` ya no trae `existe_* = false` (ahora es `true` antes y después, y la respuesta solo muestra lo que cambia); `desactualizado: true` tras el peralte y `actualizar` lo deja en `false`; `regiones verificar` `ok: true` en las tres regiones |
| 7 (F2) | `aplicar_peralte` con `velocidad_diseno` y los datos del proyecto | **Pasa**: trae `propuesta_norma`; `pis: [2]` simulado y real escribe solo el PI 2; `pis: [1]`: «El PI 1 ya tiene peralte» |
| 7 (F9) | `curvas` con `region` `In` / `Out` | **Pasa**: se aceptan y `listar_peralte` las devuelve igual (`In` = `BeginingAttainmentRegion`, `Out` = `EndingAttainmentRegion`, confirmado) |
| 7 (F10) | `solo_bombeo` −2 en `Eje 2` | **Pasa**: `cambios: ["bombeo_extremos"]`; −2 % en `BeginAlignment` y `EndAlignment` |
| 7 (H1) | `solo_bombeo` con `bombeo: 2` y con `bombeo_bermas: 4` | **Pasa**: error sin tocar nada («va con signo negativo ... -2, no 2») |
| 7 (H4) | `solo_bombeo` con datos de la norma | **Pasa**: error del puente sin llamar a Civil 3D |
| 8 (F5) | `crear_alineamiento_desde_polilinea` con dos vértices sin `radio` | **Pasa** (`Eje 2`, «una recta, sin curvas»); con tres vértices sin `radio`: «Falta el parámetro 'radio' ... 1 PI intermedio» |
| 8 (F12) | `editar_rasante anadir_pvi` en una rasante de parábolas simétricas | **Pasa**: sin el aviso de curvas asimétricas; la línea base sigue en `Rasante Peralte`; `CMDNAMES` vacío |
| 9 (F1) | `landxml importar` sin `tipo_alineamiento` | **Pasa**: la previsión dice `"tipo_alineamiento": "Utility"` y la escritura crea los 3 ejes (100, 128.5398, 125.6637); repetir da «Ya existe»; `renombrar` y `"eje"` (`Centerline`) también |
| 10 (F6) | LISP de 1695 y de 2087 caracteres | **Pasa**: 1695 → `"valor": 240`; 2087 → error al momento («demasiado larga ... No se envió nada») |
| 11 (F7) | `Subassembly.LinkVertical` | **Pasa** (el mensaje): «falló al releer las piezas importadas ... Puede que Civil 3D no deje insertar Subassembly.LinkVertical ... generar_pkt». La pieza sigue sin poder insertarse |
| 11 (F8) | `copiar_de` con nombre repetido | Sin `grupo`: error que lo pide (**pasa**). Con `grupo`, simulado: pasa. **Real: fallaba (F8b, nuevo)**; se corrigió en `8b5fb75` y, repetido, **pasa** |
| 12 (F14) | `crear_perfil_terreno_y_vista ubicacion: "vistas"` | **Pasa**: `accion` dice «junto a las vistas de perfil del dibujo» |

**Se puede hacer el merge.** Todos los pasos decisivos pasan con `8b5fb75`. Queda una observación sin reproducir (abajo) y
lo que no se miró en pantalla (el menú Deshacer y el tipo «Misceláneo» en Propiedades de alineación).

## Fallo nuevo y su corrección (F8b)

`crear_ensamblaje` con `copiar_de` `{"ensamblaje": "Ensamblaje 1 (3)", "pieza": "LaneSuperelevationAOR", "grupo":
"Izquierda"}` en un carril **derecho**: la simulación salía bien, pero la escritura real respondía «El ensamblaje 'Ens
P11b' se creó pero no coincide con lo pedido: Ens P11b - carril_d: lado izquierda (se pidió derecha). No se reintenta;
deshazlo con Ctrl+Z (_.UNDO 1) si no lo quieres.» (el `_.UNDO 1` lo quitó: `listar_ensamblajes` volvió a tener solo
`Ensamblaje 1 (3)`).

- **Causa**: `CopiarParametros` copiaba todos los parámetros de la pieza de origen, también los internos `Side` y
  `Version` (los que la paleta ya esconde, `PaletaSubensamblajes.ParametrosInternos`). El `Side` de la pieza izquierda
  pisaba el lado pedido. En la validación anterior no salió porque, sin `grupo`, se copiaba siempre la pieza derecha (F8).
- **Corrección** (`8b5fb75`): `EnsamblajeCopia.SeCopia` salta esos dos; prueba `CopiarDeNoCopiaElLadoNiLaVersion`.
- **Repetido** con la instalación nueva: `Ens P11b` (copia de la izquierda) y `Ens P11d` (copia de la derecha) se crean
  con `carril_d` a la derecha y `UseSuperelevation` = `RightLO` (`listar_ensamblajes`); «copiados 15 parámetros ... 1 de
  peralte pasados al lado derecha» (antes 17: los 2 internos ya no se copian).

En el mismo commit, la simulación de `solo_bombeo` dice lo mismo que la escritura («Poner el bombeo normal en
BeginAlignment y EndAlignment del eje 'Eje 2' (solo_bombeo)»; antes «0 curvas de peralte (PI ) con 0 progresivas
críticas»). Comprobado en Civil 3D.

## Observación abierta: un `_.UNDO 1` que no deshizo `rehacer`

Tras el primer `rehacer` (11:49:36) y tres lecturas (`listar_regiones`, `listar_objetivos`, `estado_corredor`), un
`_.UNDO 1` mandado 9 s después desde otra conexión del cliente terminó en 103 ms y **las regiones siguieron siendo R01 y
R03**. `mcp_log.jsonl` no tiene nada entre las dos llamadas. Se intentó reproducir cuatro veces: un `renombrar` +
`_.UNDO 1` y un `rehacer` + `_.UNDO 1` en la misma conexión; un `rehacer` con las mismas tres lecturas; la secuencia
exacta del fallo (`dividir`, `borrar`, `_.UNDO 1`, dos simulaciones de `rehacer`, `rehacer` real, lecturas, `_.UNDO 1`);
y un `rehacer` con el `_.UNDO 1` 10 s después desde otra conexión. **Las cuatro deshicieron el `rehacer`.** La
explicación más probable es la ya conocida del zoom: alguna acción de vista en la ventana de Civil 3D entre las dos
llamadas (encuadre, rueda del ratón, ViewCube) deja su propia entrada (`Zoom`, `Intellizoom`, `Viewcubeaction`) y el
`_.UNDO 1` deshace esa. El dueño dice que puede que fuera él, moviendo la vista en ese momento; no se miró el menú Deshacer para confirmarlo. No cambia el veredicto: el plugin deja una sola
entrada por escritura; conviene mirar el menú Deshacer antes de un `_.UNDO 1` si alguien está tocando la ventana.

## No mirado en pantalla

- El menú Deshacer (paso 14): solo se comprobó que un `_.UNDO 1` deshace cada escritura entera.
- El tipo de `LX Borde 1` en Propiedades de alineación: la previsión dice `Utility`; que la interfaz lo llame
  «Misceláneo» queda por verificar.

## Líneas de `mcp_log.jsonl`

Copiadas con `Get-Content -Encoding UTF8` (las largas, recortadas a 1500 caracteres). `115359-91d558` es F8b;
`114936-981fe7` y `114945-6f628e`, el `rehacer` y el `_.UNDO 1` de la observación abierta; `115303-732918` y
`115303-1a7c49`, los rechazos de H1.

```
{"tipo":"llamada","id":"20261130-114936-981fe7","hora":"2026-11-30 11:49:36","herramienta":"regiones","pedido":null,"args":{"accion":"rehacer","corredor":"Corredor Peralte","plan":"[{\"region_vieja\":\"R01\",\"desde\":0,\"hasta\":277},{\"region_vieja\":\"R03\",\"desde\":554,\"hasta\":831.3274}]","confirmar":"Corredor Peralte","quitar_superficies":true},"ok":true,"ms":290,"error":null,"version":"1.25.0"}
{"tipo":"llamada","id":"20261130-114945-6f628e","hora":"2026-11-30 11:49:45","herramienta":"ejecutar_comando","pedido":null,"args":{"comando":"_.UNDO 1 "},"ok":true,"ms":103,"error":null,"version":"1.25.0"}
{"tipo":"llamada","id":"20261130-115303-732918","hora":"2026-11-30 11:53:03","herramienta":"aplicar_peralte","pedido":null,"args":{"alineamiento":"Eje 2","solo_bombeo":true,"bombeo":2.0,"simular":true},"ok":false,"ms":0,"error":"Con solo_bombeo, 'bombeo' va con signo negativo: la pendiente baja del eje hacia el borde (por ejemplo -2, no 2). Con 2 el agua iría hacia el eje. No se toca nada.","version":"1.25.0"}
{"tipo":"llamada","id":"20261130-115303-1a7c49","hora":"2026-11-30 11:53:03","herramienta":"aplicar_peralte","pedido":null,"args":{"alineamiento":"Eje 2","solo_bombeo":true,"bombeo":-2.0,"bombeo_bermas":4.0,"simular":true},"ok":false,"ms":0,"error":"Con solo_bombeo, 'bombeo_bermas' va con signo negativo: la pendiente baja hacia el borde (por ejemplo -4, no 4). No se toca nada.","version":"1.25.0"}
{"tipo":"llamada","id":"20261130-115359-91d558","hora":"2026-11-30 11:53:59","herramienta":"crear_ensamblaje","pedido":null,"args":{"nombre":"Ens P11b","piezas":"[{\"id\": \"carril_i\", \"clase\": \"Subassembly.LaneSuperelevationAOR\", \"lado\": \"izquierda\", \"engancha_en\": \"eje\", \"parametros\": {\"Width\": 3.6, \"UseSuperelevation\": \"LeftLO\"}}, {\"id\": \"carril_d\", \"clase\": \"Subassembly.LaneSuperelevationAOR\", \"lado\": \"derecha\", \"engancha_en\": \"eje\", \"copiar_de\": {\"ensamblaje\": \"Ensamblaje 1 (3)\", \"pieza\": \"LaneSuperelevationAOR\", \"grupo\": \"Izquierda\"}}]"},"ok":false,"ms":39,"error":"El ensamblaje 'Ens P11b' se creó pero no coincide con lo pedido: Ens P11b - carril_d: lado izquierda (se pidió derecha). No se reintenta; deshazlo con Ctrl+Z (_.UNDO 1) si no lo quieres.","version":"1.25.0"}
```

## Correcciones de esta sesión

| Commit | Qué |
|---|---|
| `89a741f` | H1: `solo_bombeo` rechaza `bombeo` y `bombeo_bermas` > 0 (`PeralteParcial.ComprobarSignoBombeo`) y el texto de `bombeo` dice el signo. H2: `objetivos_copiados` cuenta los parámetros con objetivo (`PlanRegiones.ConObjetivo`) y, tras escribir, lo que copió `PonerObjetivosCopiados`. H3: `ping` con `commit` y `compilado`. H4: el puente rechaza `solo_bombeo` con datos de la norma. H5: el mensaje de F7 dice «Puede que» y cada resumen está en su función. H6: `CreateConTipo` exige `CivilDocument` en el primer parámetro. H7: el lector de parámetros de las pruebas falla si no lee todos los `P(...)` |
| `8b5fb75` | F8b: `copiar_de` no copia `Side` ni `Version`. Texto de la simulación de `solo_bombeo` |

Pruebas antes de cada commit: `dotnet test ArbaMcp.Pruebas` (896 y luego 897 correctas), puente (463), evaluador (21),
`CompilarSinCivil` y el plugin contra las DLL reales de Civil 3D 2027, todo con 0 errores.

## Respuestas literales (recortadas)

### H3 ping (ping 11:48:47)

Args: `{}`

```
{"plugin": "ArbaMcp", "version": "1.25.0", "commit": "89a741f", "compilado": "2026-11-30 11:46:46", "puerto": 8765, "dibujo": "C:\\Proyectos\\dibujos_prueba\\PRUEBA_125b.dwg", "hay_dibujo": true, "hora": "2026-11-30 11:48:47", "ms": 9, "ms_espera": 0, "ms_ejecucion": 7, "id_log": "20261130-114847-81ef46", "ms_puente": 29}
```

### paso0 retirada (pegar_superficie 11:48:47)

Args: `{"superficie": "X", "origen": "Terreno"}`

```
La herramienta 'pegar_superficie' se retiró en 1.25.0. Usa en su lugar: superficie(accion="pegar", superficie=<destino>, origen=...). Consulta la lista de herramientas del servidor (tools/list).
```

### p1 pegar (superficie 11:48:47)

Args: `{"accion": "pegar", "superficie": "Compuesta", "origen": "Terreno"}`

```
{"simulado": false, "herramienta": "superficie", "mensaje": "Pegar la superficie 'Terreno' en 'Compuesta' y reconstruir (si ya estaba pegada, solo reconstruir)", "cambios": ["origen_pegado", "n_operaciones"], "antes": {"origen_pegado": false, "n_operaciones": 0}, "despues": {"origen_pegado": true, "n_operaciones": 1}, "copia": {"ruta": "C:\\Proyectos\\dibujos_prueba\\backups\\PRUEBA_125b_20261130_114847_superficie.dwg", "metodo": "copia_de_disco", "reutilizada": true, "ms": 0, "espera_ms": 0, "refleja_guardado_de": "2026-11-20 17:27:47", "bytes": 1474210, "estado": "terminada", "nota": "La copia refleja el último guardado en disco, no el estado en memoria."}, "datos": {"ya_estaba_pegada": false, "operaciones": ["SurfaceOperationPasteSurface (SurfaceId=746B)"], "comprobar": "cota_superficie [...]
```

### F5 Eje2 sin radio (crear_alineamiento_desde_polilinea 11:48:47)

Args: `{"nombre": "Eje 2", "vertices": "[[1000,1950],[1400,1950]]"}`

```
{"simulado": false, "herramienta": "crear_alineamiento_desde_polilinea", "mensaje": "Crear el alineamiento 'Eje 2' desde 2 vértices (una recta, sin curvas)", "cambios": ["existe", "longitud", "progresiva_inicial", "progresiva_final", "numero_pi", "estilo", "conjunto_etiquetas", "capa", "pis"], "antes": {"existe": false, "longitud": 0}, "despues": {"existe": true, "longitud": 400, "progresiva_inicial": 0, "progresiva_final": 400, "numero_pi": 0, "estilo": "Proposed", "conjunto_etiquetas": "All Labels", "capa": "C-ROAD", "pis": []}, "copia": {"ruta": "C:\\Proyectos\\dibujos_prueba\\backups\\PRUEBA_125b_20261130_114847_superficie.dwg", "metodo": "copia_de_disco", "reutilizada": true, "ms": 0, "espera_ms": 0, "refleja_guardado_de": "2026-11-20 17:27:47", "bytes": 1474210, "estado": "terminada" [...]
```

### F5 tres vertices sin radio (crear_alineamiento_desde_polilinea 11:48:47)

Args: `{"nombre": "Eje 9", "vertices": "[[1000,1900],[1100,1900],[1200,1850]]", "simular": true}`

```
{"ok": false, "error": "Error de Civil 3D: ArgumentException: Falta el parámetro 'radio' (radio por defecto de las curvas, > 0): la polilínea tiene 1 PI intermedio. Solo con dos vértices (una recta) se puede omitir.", "ms_puente": 24, "id_log": "20261130-114847-63b5dd"}
```

### F3 renombrar (regiones 11:48:48)

Args: `{"accion": "renombrar", "corredor": "Corredor Peralte", "region": "0", "nombre": "R01"}`

```
{"simulado": false, "herramienta": "regiones", "mensaje": "Renombrar la región '0' a 'R01'", "cambios": ["regiones"], "antes": {"regiones": ["Región 1 [0-831.3274] Ensamblaje 1 (3)"]}, "despues": {"regiones": ["R01 [0-831.3274] Ensamblaje 1 (3)"]}, "copia": {"ruta": "C:\\Proyectos\\dibujos_prueba\\backups\\PRUEBA_125b_20261130_114847_superficie.dwg", "metodo": "copia_de_disco", "reutilizada": true, "ms": 0, "espera_ms": 0, "refleja_guardado_de": "2026-11-20 17:27:47", "bytes": 1474210, "estado": "terminada", "nota": "La copia refleja el último guardado en disco, no el estado en memoria."}, "datos": null, "avisos": null, "ms": 43, "ms_espera": 23, "ms_ejecucion": 19, "id_log": "20261130-114848-0ca824", "ms_puente": 52}
```

### p4 dividir R01 (regiones 11:48:48)

Args: `{"accion": "dividir", "corredor": "Corredor Peralte", "region": "R01", "pk": 277}`

```
{"simulado": false, "herramienta": "regiones", "mensaje": "Dividir la región 'R01' en la progresiva 277", "cambios": ["n_regiones", "regiones"], "antes": {"n_regiones": 1, "regiones": ["R01 [0-831.3274] Ensamblaje 1 (3)"]}, "despues": {"n_regiones": 2, "regiones": ["R01 [0-277] Ensamblaje 1 (3)", "R02 [277-831.3274] Ensamblaje 1 (3)"]}, "copia": {"ruta": "C:\\Proyectos\\dibujos_prueba\\backups\\PRUEBA_125b_20261130_114847_superficie.dwg", "metodo": "copia_de_disco", "reutilizada": true, "ms": 0, "espera_ms": 0, "refleja_guardado_de": "2026-11-20 17:27:47", "bytes": 1474210, "estado": "terminada", "nota": "La copia refleja el último guardado en disco, no el estado en memoria."}, "datos": {"region_nueva": "R02"}, "avisos": null, "ms": 42, "ms_espera": 12, "ms_ejecucion": 29, "id_log": "20261 [...]
```

### F4 deshacer 1 (deshacer_objetivos 11:48:55)

Args: `{}`

```
{"simulado": false, "herramienta": "deshacer_objetivos", "mensaje": "1 objetivos aplicadas, 0 fallidas (de 1)", "cambios": ["0.objetivos", "0.opcion"], "antes": [{"objetivos": ["eje:Eje Peralte - Borde izq", "eje:Eje 2"], "opcion": "mas_cercano"}], "despues": [{"objetivos": ["eje:Eje Peralte - Borde izq"], "opcion": null}], "copia": {"ruta": "C:\\Proyectos\\dibujos_prueba\\backups\\PRUEBA_125b_20261130_114847_superficie.dwg", "metodo": "copia_de_disco", "reutilizada": true, "ms": 0, "espera_ms": 0, "refleja_guardado_de": "2026-11-20 17:27:47", "bytes": 1474210, "estado": "terminada", "nota": "La copia refleja el último guardado en disco, no el estado en memoria."}, "datos": {"total": 1, "aplicadas": 1, "fallidas": 0}, "fallidos": [], "avisos": null, "deshacer": {"entrada": {"id": 2, "hora" [...]
```

### F4 deshacer 2 (deshacer_objetivos 11:48:56)

Args: `{}`

```
{"simulado": false, "herramienta": "deshacer_objetivos", "mensaje": "1 objetivos aplicadas, 0 fallidas (de 1)", "cambios": ["0.objetivos", "0.opcion"], "antes": [{"objetivos": ["eje:Eje Peralte - Borde izq", "eje:Eje 2"], "opcion": "mas_cercano"}], "despues": [{"objetivos": ["eje:Eje Peralte - Borde izq"], "opcion": null}], "copia": {"ruta": "C:\\Proyectos\\dibujos_prueba\\backups\\PRUEBA_125b_20261130_114847_superficie.dwg", "metodo": "copia_de_disco", "reutilizada": true, "ms": 0, "espera_ms": 0, "refleja_guardado_de": "2026-11-20 17:27:47", "bytes": 1474210, "estado": "terminada", "nota": "La copia refleja el último guardado en disco, no el estado en memoria."}, "datos": {"total": 1, "aplicadas": 1, "fallidas": 0}, "fallidos": [], "avisos": null, "deshacer": {"entrada": {"id": 3, "hora" [...]
```

### p3 verificar (regiones 11:49:13)

Args: `{"accion": "verificar", "corredor": "Corredor Peralte"}`

```
{"corredor": "Corredor Peralte", "linea_base": "Línea base 1", "paso": 0.25, "alcance": 60, "ok": false, "regiones": [{"region": "R01", "inicio": 0, "fin": 277, "paso": 0.25, "ok": true, "piezas": [{"subensamblaje": "LaneSuperelevationAOR", "grupo": "Derecha", "lado": "derecha", "parametro": "Width", "objetivos": ["eje:Eje Peralte - Borde der"], "cubre_inicio": true, "cubre_fin": true, "sin_objetivo": [], "lado_equivocado": [], "ancho_menor_1cm": [], "encadenada_con": null, "ok": true}, {"subensamblaje": "LaneSuperelevationAOR", "grupo": "Izquierda", "lado": "izquierda", "parametro": "Width", "objetivos": ["eje:Eje Peralte - Borde izq"], "cubre_inicio": true, "cubre_fin": true, "sin_objetivo": [], "lado_equivocado": [], "ancho_menor_1cm": [], "encadenada_con": null, "ok": true}], "limites_ [...]
```

### F3 borrar (regiones 11:49:33)

Args: `{"accion": "borrar", "corredor": "Corredor Peralte", "region": "R02", "confirmar": "R02"}`

```
{"simulado": false, "herramienta": "regiones", "mensaje": "Borrar la región 'R02'", "cambios": ["n_regiones", "regiones"], "antes": {"n_regiones": 3, "regiones": ["R01 [0-277] Ensamblaje 1 (3)", "R02 [277-554] Ensamblaje 1 (3)", "R03 [554-831.3274] Ensamblaje 1 (3)"]}, "despues": {"n_regiones": 2, "regiones": ["R01 [0-277] Ensamblaje 1 (3)", "R03 [554-831.3274] Ensamblaje 1 (3)"]}, "copia": {"ruta": "C:\\Proyectos\\dibujos_prueba\\backups\\PRUEBA_125b_20261130_114847_superficie.dwg", "metodo": "copia_de_disco", "reutilizada": true, "ms": 0, "espera_ms": 0, "refleja_guardado_de": "2026-11-20 17:27:47", "bytes": 1474210, "estado": "terminada", "nota": "La copia refleja el último guardado en disco, no el estado en memoria."}, "datos": null, "avisos": null, "ms": 36, "ms_espera": 15, "ms_ejecu [...]
```

### F13 rehacer tramo nuevo en medio sim (regiones 11:49:36)

Args: `{"accion": "rehacer", "corredor": "Corredor Peralte", "confirmar": "Corredor Peralte", "quitar_superficies": true, "plan": "[{\"region_vieja\": \"R01\", \"desde\": 0, \"hasta\": 277}, {\"desde\": 277, \"hasta\": 554, \"ensamblaje\": \"Ensamblaje 1 (3)\"}, {\"region_vieja\": \"R03\", \"desde\": 554,  [...]`

```
{"simulado": true, "herramienta": "regiones", "accion": "Rehacer el corredor 'Corredor Peralte' con un plan de 3 regiones", "cambios": [], "antes": {"linea_base": "Línea base 1", "n_regiones": 3, "nombres": ["R01", "R02", "R03"], "regiones": ["R01 [0-277] Ensamblaje 1 (3)", "R02 [277-554] Ensamblaje 1 (3)", "R03 [554-831.3274] Ensamblaje 1 (3)"]}, "despues": {"linea_base": "Línea base 1", "n_regiones": 3, "nombres": ["R01", "R02", "R03"], "regiones": ["R01 [0-277] Ensamblaje 1 (3)", "R02 [277-554] Ensamblaje 1 (3)", "R03 [554-831.3274] Ensamblaje 1 (3)"]}, "avisos": ["rehacer borra el corredor y crea otro: lo que dependa de él (superficies de volumen con su Datum, superficies con las suyas pegadas, grupos de líneas de muestreo que lo muestrean) hay que revisarlo después."], "ms": 14, "ms_e [...]
```

### F13/H2 rehacer (regiones 11:49:36)

Args: `{"accion": "rehacer", "corredor": "Corredor Peralte", "confirmar": "Corredor Peralte", "quitar_superficies": true, "plan": "[{\"region_vieja\":\"R01\",\"desde\":0,\"hasta\":277},{\"region_vieja\":\"R03\",\"desde\":554,\"hasta\":831.3274}]"}`

```
{"simulado": false, "herramienta": "regiones", "mensaje": "Rehacer el corredor 'Corredor Peralte' con un plan de 2 regiones", "cambios": ["n_regiones", "nombres", "regiones"], "antes": {"n_regiones": 3, "nombres": ["R01", "R02", "R03"], "regiones": ["R01 [0-277] Ensamblaje 1 (3)", "R02 [277-554] Ensamblaje 1 (3)", "R03 [554-831.3274] Ensamblaje 1 (3)"]}, "despues": {"n_regiones": 2, "nombres": ["R01", "R03"], "regiones": ["R01 [0-277] Ensamblaje 1 (3)", "R03 [554-831.3274] Ensamblaje 1 (3)"]}, "copia": {"ruta": "C:\\Proyectos\\dibujos_prueba\\backups\\PRUEBA_125b_20261130_114847_superficie.dwg", "metodo": "copia_de_disco", "reutilizada": true, "ms": 0, "espera_ms": 0, "refleja_guardado_de": "2026-11-20 17:27:47", "bytes": 1474210, "estado": "terminada", "nota": "La copia refleja el último  [...]
```

### p14 undo rehacer (ejecutar_comando 11:49:45)

Args: `{"comando": "_.UNDO 1 "}`

```
{"result": "terminado", "ms": 106, "ms_espera": null, "ms_ejecucion": null, "id_log": "20261130-114945-6f628e", "ms_puente": 115}
```

### U2 regiones tras undo (listar_regiones 11:50:54)

Args: `{"corredor": "Corredor Peralte"}`

```
{"result": [{"linea_base": "Línea base 1", "indice": 0, "nombre": "R01", "inicio": 0, "fin": 277, "ensamblaje": "Ensamblaje 1 (3)", "frecuencia_tangentes": 5, "frecuencia_curvas": 5, "frecuencia_espirales": 5, "frecuencia_perfil": 5, "estaciones_adicionales": []}, {"linea_base": "Línea base 1", "indice": 1, "nombre": "R03", "inicio": 554, "fin": 831.3274, "ensamblaje": "Ensamblaje 1 (3)", "frecuencia_tangentes": 5, "frecuencia_curvas": 5, "frecuencia_espirales": 5, "frecuencia_perfil": 5, "estaciones_adicionales": []}], "ms": 24, "ms_espera": 21, "ms_ejecucion": 2, "id_log": "20261130-115054-d93d08", "ms_puente": 32}
```

### U4 regiones tras undo (listar_regiones 11:51:22)

Args: `{"corredor": "Corredor Peralte"}`

```
{"result": [{"linea_base": "Línea base 1", "indice": 0, "nombre": "R01", "inicio": 0, "fin": 150, "ensamblaje": "Ensamblaje 1 (3)", "frecuencia_tangentes": 5, "frecuencia_curvas": 5, "frecuencia_espirales": 5, "frecuencia_perfil": 5, "estaciones_adicionales": []}, {"linea_base": "Línea base 1", "indice": 1, "nombre": "R02", "inicio": 150, "fin": 277, "ensamblaje": "Ensamblaje 1 (3)", "frecuencia_tangentes": 5, "frecuencia_curvas": 5, "frecuencia_espirales": 5, "frecuencia_perfil": 5, "estaciones_adicionales": []}, {"linea_base": "Línea base 1", "indice": 2, "nombre": "R03", "inicio": 554, "fin": 831.3274, "ensamblaje": "Ensamblaje 1 (3)", "frecuencia_tangentes": 5, "frecuencia_curvas": 5, "frecuencia_espirales": 5, "frecuencia_perfil": 5, "estaciones_adicionales": []}], "ms": 6, "ms_espera [...]
```

### U5 regiones tras undo (listar_regiones 11:51:56)

Args: `{"corredor": "Corredor Peralte"}`

```
{"result": [{"linea_base": "Línea base 1", "indice": 0, "nombre": "R01", "inicio": 0, "fin": 150, "ensamblaje": "Ensamblaje 1 (3)", "frecuencia_tangentes": 5, "frecuencia_curvas": 5, "frecuencia_espirales": 5, "frecuencia_perfil": 5, "estaciones_adicionales": []}, {"linea_base": "Línea base 1", "indice": 1, "nombre": "R02", "inicio": 150, "fin": 277, "ensamblaje": "Ensamblaje 1 (3)", "frecuencia_tangentes": 5, "frecuencia_curvas": 5, "frecuencia_espirales": 5, "frecuencia_perfil": 5, "estaciones_adicionales": []}, {"linea_base": "Línea base 1", "indice": 2, "nombre": "R03", "inicio": 554, "fin": 831.3274, "ensamblaje": "Ensamblaje 1 (3)", "frecuencia_tangentes": 5, "frecuencia_curvas": 5, "frecuencia_espirales": 5, "frecuencia_perfil": 5, "estaciones_adicionales": []}], "ms": 3, "ms_espera [...]
```

### F11 bordes (crear_bordes_calzada 11:49:46)

Args: `{"eje": "Eje Peralte", "velocidad_diseno": 60, "numero_carriles": 2, "ancho_calzada": 7.2, "vehiculo_diseno": "B2", "reemplazar": true}`

```
{"simulado": false, "herramienta": "crear_bordes_calzada", "mensaje": "Crear los bordes de calzada 'Eje Peralte - Borde izq' y 'Eje Peralte - Borde der' del eje 'Eje Peralte' a 3.6 de cada lado con ensanchamientos", "cambios": ["izquierdo", "derecho"], "antes": {}, "despues": {"izquierdo": {"nombre": "Eje Peralte - Borde izq", "es_desplazado": true, "eje": "Eje Peralte", "desplazamiento_nominal": -3.6, "lado_civil3d": "Left", "lado": "izquierdo", "estilo": "Proposed", "capa": "C-ROAD", "longitud": 828.3439, "progresiva_inicial": 0, "progresiva_final": 828.3439, "medicion": {"lado_medido": "izquierdo", "desplazamiento_medido": 3.6, "muestreo": {"desde": 0, "hasta": 831.3274, "paso": 1, "muestras": 833, "fallidas": 0}, "ensanchamientos_medidos": [{"inicio_transicion": 202.0915, "inicio_pleno [...]
```

### p6 listar tras peralte (listar_bordes_calzada 11:53:16)

Args: `{"alineamiento": "Eje Peralte"}`

```
{"eje": "Eje Peralte", "consultado": "Eje Peralte", "es_borde": false, "numero_bordes": 2, "bordes": [{"nombre": "Eje Peralte - Borde izq", "es_desplazado": true, "eje": "Eje Peralte", "desplazamiento_nominal": -3.6, "lado_civil3d": "Left", "lado": "izquierdo", "estilo": "Proposed", "capa": "C-ROAD", "longitud": 828.3439, "progresiva_inicial": 0, "progresiva_final": 828.3439, "medicion": {"lado_medido": "izquierdo", "desplazamiento_medido": 3.6, "muestreo": {"desde": 0, "hasta": 831.3274, "paso": 1, "muestras": 833, "fallidas": 0}, "ensanchamientos_medidos": [{"inicio_transicion": 202.0915, "inicio_pleno": 231.186, "fin_pleno": 334.4778, "fin_transicion": 363.5724, "longitud_entrada": 29.0945, "longitud_salida": 29.0945, "sobreancho_maximo": 2.0682, "sobreancho_medio": 2.0681, "cortada_al_ [...]
```

### p6 verificar (regiones 11:53:17)

Args: `{"accion": "verificar", "corredor": "Corredor Peralte"}`

```
{"corredor": "Corredor Peralte", "linea_base": "Línea base 1", "paso": 0.25, "alcance": 60, "ok": true, "regiones": [{"region": "R01", "inicio": 0, "fin": 150, "paso": 0.25, "ok": true, "piezas": [{"subensamblaje": "LaneSuperelevationAOR", "grupo": "Derecha", "lado": "derecha", "parametro": "Width", "objetivos": ["eje:Eje Peralte - Borde der"], "cubre_inicio": true, "cubre_fin": true, "sin_objetivo": [], "lado_equivocado": [], "ancho_menor_1cm": [], "encadenada_con": null, "ok": true}, {"subensamblaje": "LaneSuperelevationAOR", "grupo": "Izquierda", "lado": "izquierda", "parametro": "Width", "objetivos": ["eje:Eje Peralte - Borde izq"], "cubre_inicio": true, "cubre_fin": true, "sin_objetivo": [], "lado_equivocado": [], "ancho_menor_1cm": [], "encadenada_con": null, "ok": true}], "limites_v [...]
```

### F9 reemplazar In/Out (aplicar_peralte 11:52:46)

Args: `{"alineamiento": "Eje Peralte", "curvas": "[{\"pi\": 1, \"estaciones\": [{\"progresiva\": 192, \"tipo\": \"EndNormalCrown\", \"region\": \"In\", \"pendientes\": {\"LeftOutLaneCrossSlope\": -2, \"RightOutLaneCrossSlope\": -2}}, {\"progresiva\": 202, \"tipo\": \"LevelCrown\", \"region\": \"In\", \"pen [...]`

```
{"simulado": false, "herramienta": "aplicar_peralte", "mensaje": "Vaciar y reescribir el peralte. Aplicar peralte en el eje 'Eje Peralte': 1 curva de peralte (PI 1) con 8 progresivas críticas", "cambios": ["numero_estaciones", "curvas"], "antes": {"numero_estaciones": 16, "curvas": [{"nombre": "Curva.1", "progresiva_inicio": 220, "progresiva_fin": 345.6637, "numero_estaciones": 8, "estaciones": [{"progresiva": 192, "progresiva_texto": "0+192.000", "tipo": "EndNormalCrown", "region": "In", "descripcion": "", "pendientes": {"LeftOutShoulderCrossSlope": 0, "LeftOutLaneCrossSlope": -2, "LeftInShoulderCrossSlope": 0, "LeftInLaneCrossSlope": 0, "RightOutShoulderCrossSlope": 0, "RightOutLaneCrossSlope": -2, "RightInShoulderCrossSlope": 0, "RightInLaneCrossSlope": 0}}, {"progresiva": 202, "progres [...]
```

### F2 norma reemplazar sim (aplicar_peralte 11:52:35)

Args: `{"alineamiento": "Eje Peralte", "reemplazar": true, "confirmar_reemplazo": "Eje Peralte", "simular": true, "velocidad_diseno": 40, "clasificacion": "Carretera de tercera clase", "orografia": "Ondulado", "tipo_superficie": "Pavimento asfáltico y/o concreto Portland", "precipitacion": ">500 mm/año", " [...]`

```
{"simulado": true, "herramienta": "aplicar_peralte", "accion": "Aplicar peralte en el eje 'Eje Peralte': 2 curvas de peralte (PI 1, 2) con 16 progresivas críticas", "cambios": ["curvas", "bombeo_extremos", "bombeo_en_extremos", "vaciado"], "antes": {"curvas": [{"nombre": "Curva.1", "progresiva_inicio": 220, "progresiva_fin": 345.6637, "numero_estaciones": 8, "estaciones": [{"progresiva": 192, "progresiva_texto": "0+192.000", "tipo": "EndNormalCrown", "region": "In", "descripcion": "", "pendientes": {"LeftOutShoulderCrossSlope": 0, "LeftOutLaneCrossSlope": -2, "LeftInShoulderCrossSlope": 0, "LeftInLaneCrossSlope": 0, "RightOutShoulderCrossSlope": 0, "RightOutLaneCrossSlope": -2, "RightInShoulderCrossSlope": 0, "RightInLaneCrossSlope": 0}}, {"progresiva": 202, "progresiva_texto": "0+202.000" [...]
```

### F2 pis2 (aplicar_peralte 11:53:03)

Args: `{"alineamiento": "Eje Peralte", "pis": "[2]", "velocidad_diseno": 40, "clasificacion": "Carretera de tercera clase", "orografia": "Ondulado", "tipo_superficie": "Pavimento asfáltico y/o concreto Portland", "precipitacion": ">500 mm/año", "ancho_carril": 3.6, "ubicacion": "rural", "pavimentada": fals [...]`

```
{"simulado": false, "herramienta": "aplicar_peralte", "mensaje": "Solo en los PI 2. Aplicar peralte en el eje 'Eje Peralte': 1 curva de peralte (PI 2) con 8 progresivas críticas", "cambios": ["numero_estaciones", "curvas", "bombeo_extremos"], "antes": {"numero_estaciones": 8, "curvas": [{"nombre": "Curva.1", "progresiva_inicio": 220, "progresiva_fin": 345.6637, "numero_estaciones": 8, "estaciones": [{"progresiva": 192, "progresiva_texto": "0+192.000", "tipo": "EndNormalCrown", "region": "In", "descripcion": "", "pendientes": {"LeftOutShoulderCrossSlope": 0, "LeftOutLaneCrossSlope": -2, "LeftInShoulderCrossSlope": 0, "LeftInLaneCrossSlope": 0, "RightOutShoulderCrossSlope": 0, "RightOutLaneCrossSlope": -2, "RightInShoulderCrossSlope": 0, "RightInLaneCrossSlope": 0}}, {"progresiva": 202, "pro [...]
```

### F2 pis1 ya tiene (aplicar_peralte 11:53:03)

Args: `{"alineamiento": "Eje Peralte", "pis": "[1]", "simular": true, "velocidad_diseno": 40, "clasificacion": "Carretera de tercera clase", "orografia": "Ondulado", "tipo_superficie": "Pavimento asfáltico y/o concreto Portland", "precipitacion": ">500 mm/año", "ancho_carril": 3.6, "ubicacion": "rural", "p [...]`

```
{"ok": false, "error": "Error de Civil 3D: ArgumentException: El PI 1 ya tiene peralte (curva de peralte 'Curva.1', con progresivas críticas que cubren su arco, del PC 0+220.000 al PT 0+345.664). Quítalo de 'pis' o usa reemplazar=true con confirmar_reemplazo para vaciar el peralte del eje y escribirlo de nuevo. Míralo con listar_peralte.", "ms_puente": 59, "id_log": "20261130-115303-44553d", "propuesta_norma": {"norma": "DG-2018", "velocidad_diseno": 40, "proyecto": {"velocidad": 40, "clasificacion": "Carretera de tercera clase", "orografia": "Ondulado", "orografia_tipo": 2, "zona": "rural", "pavimentada": false, "peralte_maximo": 8, "altitud_msnm": null, "cotas_msnm": null, "clase_declarada": "Tercera clase", "clase": "Tercera clase", "tipo_via": "Carretera", "demanda_veh_dia": "< 400", " [...]
```

### p7 reemplazar sin confirmar (aplicar_peralte 11:53:03)

Args: `{"alineamiento": "Eje Peralte", "reemplazar": true, "simular": true, "velocidad_diseno": 40, "clasificacion": "Carretera de tercera clase", "orografia": "Ondulado", "tipo_superficie": "Pavimento asfáltico y/o concreto Portland", "precipitacion": ">500 mm/año", "ancho_carril": 3.6, "ubicacion": "rura [...]`

```
{"ok": false, "error": "Error de Civil 3D: ArgumentException: reemplazar=true vacía TODO el peralte del eje 'Eje Peralte' antes de escribir: pide la confirmación al usuario y pásala con confirmar_reemplazo = \"Eje Peralte\" (el nombre del eje). Sin ella no se toca nada. Simula primero.", "ms_puente": 39, "id_log": "20261130-115303-650751", "propuesta_norma": {"norma": "DG-2018", "velocidad_diseno": 40, "proyecto": {"velocidad": 40, "clasificacion": "Carretera de tercera clase", "orografia": "Ondulado", "orografia_tipo": 2, "zona": "rural", "pavimentada": false, "peralte_maximo": 8, "altitud_msnm": null, "cotas_msnm": null, "clase_declarada": "Tercera clase", "clase": "Tercera clase", "tipo_via": "Carretera", "demanda_veh_dia": "< 400", "grupo_relacion_radios": 2, "ubicacion_radios": "Área  [...]
```

### H1 bombeo +2 (aplicar_peralte 11:53:03)

Args: `{"alineamiento": "Eje 2", "solo_bombeo": true, "bombeo": 2, "simular": true}`

```
{"ok": false, "error": "Error de Civil 3D: ArgumentException: Con solo_bombeo, 'bombeo' va con signo negativo: la pendiente baja del eje hacia el borde (por ejemplo -2, no 2). Con 2 el agua iría hacia el eje. No se toca nada.", "ms_puente": 10, "id_log": "20261130-115303-732918"}
```

### H1 bermas +4 (aplicar_peralte 11:53:03)

Args: `{"alineamiento": "Eje 2", "solo_bombeo": true, "bombeo": -2, "bombeo_bermas": 4, "simular": true}`

```
{"ok": false, "error": "Error de Civil 3D: ArgumentException: Con solo_bombeo, 'bombeo_bermas' va con signo negativo: la pendiente baja hacia el borde (por ejemplo -4, no 4). No se toca nada.", "ms_puente": 10, "id_log": "20261130-115303-1a7c49"}
```

### H4 solo_bombeo con norma (aplicar_peralte 11:53:03)

Args: `{"alineamiento": "Eje 2", "solo_bombeo": true, "bombeo": -2, "simular": true, "velocidad_diseno": 40, "clasificacion": "Carretera de tercera clase", "orografia": "Ondulado", "tipo_superficie": "Pavimento asfáltico y/o concreto Portland", "precipitacion": ">500 mm/año", "ancho_carril": 3.6, "ubicacio [...]`

```
{"ok": false, "error": "solo_bombeo no usa la norma: pasa solo 'bombeo' con signo negativo (por ejemplo -2) y quita velocidad_diseno y los demás datos del proyecto. No se llamó a Civil 3D.", "ms_puente": 0}
```

### F10 bombeo (aplicar_peralte 11:53:03)

Args: `{"alineamiento": "Eje 2", "solo_bombeo": true, "bombeo": -2}`

```
{"simulado": false, "herramienta": "aplicar_peralte", "mensaje": "Poner el bombeo normal en BeginAlignment y EndAlignment del eje 'Eje 2' (solo_bombeo)", "cambios": ["bombeo_extremos"], "antes": {"bombeo_extremos": {"BeginAlignment.LeftInLaneCrossSlope": 0, "BeginAlignment.LeftInShoulderCrossSlope": 0, "BeginAlignment.LeftOutLaneCrossSlope": 0, "BeginAlignment.LeftOutShoulderCrossSlope": 0, "BeginAlignment.RightInLaneCrossSlope": 0, "BeginAlignment.RightInShoulderCrossSlope": 0, "BeginAlignment.RightOutLaneCrossSlope": 0, "BeginAlignment.RightOutShoulderCrossSlope": 0, "EndAlignment.LeftInLaneCrossSlope": 0, "EndAlignment.LeftInShoulderCrossSlope": 0, "EndAlignment.LeftOutLaneCrossSlope": 0, "EndAlignment.LeftOutShoulderCrossSlope": 0, "EndAlignment.RightInLaneCrossSlope": 0, "EndAlignment [...]
```

### F12 anadir pvi (editar_rasante 11:53:27)

Args: `{"accion": "anadir_pvi", "alineamiento": "Eje Peralte", "perfil": "Rasante Peralte", "progresiva": 700, "cota": 106.0}`

```
{"simulado": false, "herramienta": "editar_rasante", "mensaje": "Editar la rasante 'Rasante Peralte' del eje 'Eje Peralte' (anadir_pvi) creando otra con la lista de PVI nueva", "cambios": ["numero_pvis", "pvis", "existe", "numero_curvas", "lineas_base"], "antes": {"numero_pvis": 3, "pvis": [{"progresiva": 0, "cota": 100, "longitud_curva": 0}, {"progresiva": 400, "cota": 110, "longitud_curva": 120}, {"progresiva": 831.3274, "cota": 105, "longitud_curva": 0}]}, "despues": {"numero_pvis": 4, "pvis": [{"progresiva": 0, "cota": 100, "longitud_curva": 0}, {"progresiva": 400, "cota": 110, "longitud_curva": 120}, {"progresiva": 700, "cota": 106, "longitud_curva": 0}, {"progresiva": 831.3274, "cota": 105, "longitud_curva": 0}], "existe": true, "numero_curvas": 1, "lineas_base": ["Corredor Peralte / [...]
```

### F1 importar sim (landxml 11:53:38)

Args: `{"accion": "importar", "ruta": "C:/Proyectos/prueba/landxml_3_alineamientos.xml", "simular": true}`

```
{"simulado": true, "herramienta": "landxml", "accion": "Importar 3 alineamientos de landxml_3_alineamientos.xml", "cambios": ["alineamientos", "lista", "superficies_del_archivo", "tipo_alineamiento"], "antes": {"alineamientos": 0}, "despues": {"alineamientos": 3, "lista": [{"nombre": "LX Borde 1", "descripcion": null, "progresiva_inicial": 0, "longitud": 100, "elementos": {"Line": 1}, "extension": [1000, 2000, 1100, 2000], "perfiles": [], "avisos": null, "nombre_en_dibujo": "LX Borde 1"}, {"nombre": "LX Isleta 1", "descripcion": null, "progresiva_inicial": 0, "longitud": 128.5398, "elementos": {"Line": 1, "Curve": 1}, "extension": [1100, 2010, 1200, 2060], "perfiles": [{"nombre": "LX Rasante isleta", "pvis": 3}], "avisos": null, "nombre_en_dibujo": "LX Isleta 1"}, {"nombre": "LX Anillo 1", [...]
```

### F1 importar (landxml 11:53:38)

Args: `{"accion": "importar", "ruta": "C:/Proyectos/prueba/landxml_3_alineamientos.xml"}`

```
{"simulado": false, "herramienta": "landxml", "mensaje": "Importar 3 alineamientos de landxml_3_alineamientos.xml", "cambios": ["alineamientos", "lista"], "antes": {"alineamientos": 0}, "despues": {"alineamientos": 3, "lista": [{"nombre": "LX Borde 1", "longitud": 100, "longitud_archivo": 100, "progresiva_inicial": 0, "entidades": 1, "perfiles": []}, {"nombre": "LX Isleta 1", "longitud": 128.5398, "longitud_archivo": 128.5398, "progresiva_inicial": 0, "entidades": 2, "perfiles": ["LX Rasante isleta"]}, {"nombre": "LX Anillo 1", "longitud": 125.6637, "longitud_archivo": 125.6637, "progresiva_inicial": 0, "entidades": 2, "perfiles": []}]}, "copia": {"ruta": "C:\\Proyectos\\dibujos_prueba\\backups\\PRUEBA_125b_20261130_114847_superficie.dwg", "metodo": "copia_de_disco", "reutilizada": true, " [...]
```

### F1 repetir (landxml 11:53:38)

Args: `{"accion": "importar", "ruta": "C:/Proyectos/prueba/landxml_3_alineamientos.xml"}`

```
{"ok": false, "error": "Error de Civil 3D: ArgumentException: Ya existe el alineamiento 'LX Borde 1'. Pasa si_existe = 'renombrar' u 'omitir', o filtra los nombres con 'filtro'.", "ms_puente": 33, "id_log": "20261130-115338-051d69"}
```

### F1 eje real (landxml 11:53:38)

Args: `{"accion": "importar", "ruta": "C:/Proyectos/prueba/landxml_3_alineamientos.xml", "tipo_alineamiento": "eje", "si_existe": "renombrar", "filtro": "Borde"}`

```
{"simulado": false, "herramienta": "landxml", "mensaje": "Importar 1 alineamientos de landxml_3_alineamientos.xml", "cambios": ["alineamientos", "lista"], "antes": {"alineamientos": 0}, "despues": {"alineamientos": 1, "lista": [{"nombre": "LX Borde 1 (LandXML 2)", "longitud": 100, "longitud_archivo": 100, "progresiva_inicial": 0, "entidades": 1, "perfiles": []}]}, "copia": {"ruta": "C:\\Proyectos\\dibujos_prueba\\backups\\PRUEBA_125b_20261130_114847_superficie.dwg", "metodo": "copia_de_disco", "reutilizada": true, "ms": 0, "espera_ms": 0, "refleja_guardado_de": "2026-11-20 17:27:47", "bytes": 1474210, "estado": "terminada", "nota": "La copia refleja el último guardado en disco, no el estado en memoria."}, "datos": {"superficies_del_archivo": [], "nota_superficies": null}, "avisos": ["Ya ex [...]
```

### p10 suma (ejecutar_comando 11:53:49)

Args: `{"comando": "(+ 1 2)", "lisp": true}`

```
{"resultado": "terminado", "valor": 3, "texto": "3", "error_lisp": null, "fuente": "Document.GetLispSymbol", "ms": 17, "ms_espera": null, "ms_ejecucion": null, "id_log": "20261130-115349-11090a", "ms_puente": 26}
```

### p10 error (ejecutar_comando 11:53:49)

Args: `{"comando": "(car nil nil)", "lisp": true}`

```
{"resultado": "terminado", "valor": null, "texto": "ERROR LISP: demasiados argumentos", "error_lisp": "demasiados argumentos", "fuente": "Document.GetLispSymbol", "ms": 16, "ms_espera": null, "ms_ejecucion": null, "id_log": "20261130-115349-3b40eb", "ms_puente": 27}
```

### F6 lisp 1695 (ejecutar_comando 11:53:49)

Args: `{"comando": "(length (list 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345  [...]`

```
{"resultado": "terminado", "valor": 240, "texto": "240", "error_lisp": null, "fuente": "Document.GetLispSymbol", "ms": 27, "ms_espera": null, "ms_ejecucion": null, "id_log": "20261130-115349-d5b234", "ms_puente": 37}
```

### F6 lisp 2087 (ejecutar_comando 11:53:49)

Args: `{"comando": "(length (list 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345 1.2345  [...]`

```
{"ok": false, "error": "Error de Civil 3D: ArgumentException: La expresión LISP es demasiado larga para la línea de comandos: 2087 caracteres (2355 con el envoltorio que lee su valor; el límite es 2048, así que la expresión puede tener unos 1780). Civil 3D no la terminaría y la llamada esperaría hasta el tiempo límite sin error. Pártela en varias llamadas (por ejemplo, guarda partes de una lista con setq y júntalas en la última) o usa una herramienta de la API. No se envió nada.", "ms_puente": 9, "id_log": "20261130-115349-1703f8"}
```

### F7 LinkVertical sim (crear_ensamblaje 11:53:59)

Args: `{"nombre": "Ens P11c", "piezas": "[{\"id\": \"vert\", \"clase\": \"Subassembly.LinkVertical\", \"lado\": \"derecha\", \"engancha_en\": \"eje\", \"parametros\": {}}]", "simular": true}`

```
{"ok": false, "error": "Error de Civil 3D: InvalidOperationException: El ensamblaje falló al releer las piezas importadas (Assembly.Groups, Subassembly.ParamsDouble...): Operation is not valid due to the current state of the object.. Puede que Civil 3D no deje insertar Subassembly.LinkVertical desde la API. Si es así, usa en su lugar una pieza PKT de Subassembly Composer con un enlace vertical: genérala con generar_pkt (un punto P2 con dx 0 y dy la altura, y un enlace de P1 a P2) y pásala con 'pkt' en esa pieza. Nada queda escrito.", "ms_puente": 176, "id_log": "20261130-115359-6167ba"}
```

### F8 copiar_de sin grupo (crear_ensamblaje 11:53:59)

Args: `{"nombre": "Ens P11b", "piezas": "[{\"id\": \"carril_i\", \"clase\": \"Subassembly.LaneSuperelevationAOR\", \"lado\": \"izquierda\", \"engancha_en\": \"eje\", \"parametros\": {\"Width\": 3.6, \"UseSuperelevation\": \"LeftLO\"}}, {\"id\": \"carril_d\", \"clase\": \"Subassembly.LaneSuperelevationAOR\" [...]`

```
{"ok": false, "error": "Error de Civil 3D: ArgumentException: Pieza 'carril_d', copiar_de: el ensamblaje 'Ensamblaje 1 (3)' tiene 2 piezas llamadas 'LaneSuperelevationAOR' (en los grupos 'Derecha', 'Izquierda'): di cuál con \"grupo\" en copiar_de, por ejemplo {\"ensamblaje\": \"Ensamblaje 1 (3)\", \"pieza\": \"LaneSuperelevationAOR\", \"grupo\": \"Derecha\"}.", "ms_puente": 25, "id_log": "20261130-115359-a0588c"}
```

### F8 copiar_de grupo Izquierda (crear_ensamblaje 11:53:59)

Args: `{"nombre": "Ens P11b", "piezas": "[{\"id\": \"carril_i\", \"clase\": \"Subassembly.LaneSuperelevationAOR\", \"lado\": \"izquierda\", \"engancha_en\": \"eje\", \"parametros\": {\"Width\": 3.6, \"UseSuperelevation\": \"LeftLO\"}}, {\"id\": \"carril_d\", \"clase\": \"Subassembly.LaneSuperelevationAOR\" [...]`

```
{"ok": false, "error": "Error de Civil 3D: InvalidOperationException: El ensamblaje 'Ens P11b' se creó pero no coincide con lo pedido: Ens P11b - carril_d: lado izquierda (se pidió derecha). No se reintenta; deshazlo con Ctrl+Z (_.UNDO 1) si no lo quieres.", "ms_puente": 62, "id_log": "20261130-115359-91d558"}
```

### F14 ubicacion vistas (crear_perfil_terreno_y_vista 11:54:30)

Args: `{"alineamiento": "LX Isleta 1", "superficie": "Terreno", "nombre_perfil": "LX Isleta 1 - Terreno", "ubicacion": "vistas", "simular": true}`

```
{"simulado": true, "herramienta": "crear_perfil_terreno_y_vista", "accion": "Crear el perfil de terreno 'LX Isleta 1 - Terreno' del alineamiento 'LX Isleta 1' sobre la superficie 'Terreno' y su vista de perfil 'LX Isleta 1 - Vista' junto a las vistas de perfil del dibujo (a la derecha del eje si no hay ninguna)", "cambios": ["perfil_existe", "vista_existe", "perfil", "vista", "punto_insercion_automatico", "capa_perfil"], "antes": {"perfil_existe": false, "vista_existe": false}, "despues": {"perfil_existe": true, "vista_existe": true, "perfil": {"nombre": "LX Isleta 1 - Terreno", "tipo": "EG", "progresiva_inicial": 0, "progresiva_final": 128.5398, "cota_minima": null, "cota_maxima": null, "estilo": "Perfil del terreno existente", "conjunto_etiquetas": "_No Labels"}, "vista": {"nombre": "LX  [...]
```

### ping 2 (ping 11:58:52)

Args: `{}`

```
{"plugin": "ArbaMcp", "version": "1.25.0", "commit": "8b5fb75", "compilado": "2026-11-30 11:58:20", "puerto": 8765, "dibujo": "C:\\Proyectos\\dibujos_prueba\\PRUEBA_125b.dwg", "hay_dibujo": true, "hora": "2026-11-30 11:58:52", "ms": 8, "ms_espera": 1, "ms_ejecucion": 6, "id_log": "20261130-115852-63b0da", "ms_puente": 28}
```

### F8b grupo Izquierda (crear_ensamblaje 11:58:57)

Args: `{"nombre": "Ens P11b", "piezas": "[{\"id\": \"carril_i\", \"clase\": \"Subassembly.LaneSuperelevationAOR\", \"lado\": \"izquierda\", \"engancha_en\": \"eje\", \"parametros\": {\"Width\": 3.6, \"UseSuperelevation\": \"LeftLO\"}}, {\"id\": \"carril_d\", \"clase\": \"Subassembly.LaneSuperelevationAOR\" [...]`

```
{"simulado": false, "herramienta": "crear_ensamblaje", "mensaje": "Crear el ensamblaje 'Ens P11b' con 2 piezas de la paleta (carril_i: Subassembly.LaneSuperelevationAOR izquierda, carril_d: Subassembly.LaneSuperelevationAOR derecha)", "cambios": ["existe", "numero_piezas", "piezas"], "antes": {"existe": false, "numero_piezas": 0}, "despues": {"existe": true, "numero_piezas": 2, "piezas": [{"nombre": "Ens P11b - carril_i", "clase": "Subassembly.LaneSuperelevationAOR", "lado": "izquierda", "engancha_en": "eje"}, {"nombre": "Ens P11b - carril_d", "clase": "Subassembly.LaneSuperelevationAOR", "lado": "derecha", "engancha_en": "eje"}]}, "copia": {"ruta": "C:\\Proyectos\\dibujos_prueba\\backups\\PRUEBA_125b_20261130_115856_crear_ensamblaje.dwg", "metodo": "copia_de_disco", "reutilizada": true, " [...]
```

### F8b grupo Derecha (crear_ensamblaje 11:58:58)

Args: `{"nombre": "Ens P11d", "piezas": "[{\"id\": \"carril_i\", \"clase\": \"Subassembly.LaneSuperelevationAOR\", \"lado\": \"izquierda\", \"engancha_en\": \"eje\", \"parametros\": {\"Width\": 3.6, \"UseSuperelevation\": \"LeftLO\"}}, {\"id\": \"carril_d\", \"clase\": \"Subassembly.LaneSuperelevationAOR\" [...]`

```
{"simulado": false, "herramienta": "crear_ensamblaje", "mensaje": "Crear el ensamblaje 'Ens P11d' con 2 piezas de la paleta (carril_i: Subassembly.LaneSuperelevationAOR izquierda, carril_d: Subassembly.LaneSuperelevationAOR derecha)", "cambios": ["existe", "numero_piezas", "piezas"], "antes": {"existe": false, "numero_piezas": 0}, "despues": {"existe": true, "numero_piezas": 2, "piezas": [{"nombre": "Ens P11d - carril_i", "clase": "Subassembly.LaneSuperelevationAOR", "lado": "izquierda", "engancha_en": "eje"}, {"nombre": "Ens P11d - carril_d", "clase": "Subassembly.LaneSuperelevationAOR", "lado": "derecha", "engancha_en": "eje"}]}, "copia": {"ruta": "C:\\Proyectos\\dibujos_prueba\\backups\\PRUEBA_125b_20261130_115856_crear_ensamblaje.dwg", "metodo": "copia_de_disco", "reutilizada": true, " [...]
```

### F10 bombeo sim (texto) (aplicar_peralte 11:58:58)

Args: `{"alineamiento": "Eje 2", "solo_bombeo": true, "bombeo": -2, "simular": true}`

```
{"simulado": true, "herramienta": "aplicar_peralte", "accion": "Poner el bombeo normal en BeginAlignment y EndAlignment del eje 'Eje 2' (solo_bombeo)", "cambios": ["bombeo_extremos", "bombeo_en_extremos"], "antes": {"bombeo_extremos": {"BeginAlignment.LeftInLaneCrossSlope": 0, "BeginAlignment.LeftInShoulderCrossSlope": 0, "BeginAlignment.LeftOutLaneCrossSlope": 0, "BeginAlignment.LeftOutShoulderCrossSlope": 0, "BeginAlignment.RightInLaneCrossSlope": 0, "BeginAlignment.RightInShoulderCrossSlope": 0, "BeginAlignment.RightOutLaneCrossSlope": 0, "BeginAlignment.RightOutShoulderCrossSlope": 0, "EndAlignment.LeftInLaneCrossSlope": 0, "EndAlignment.LeftInShoulderCrossSlope": 0, "EndAlignment.LeftOutLaneCrossSlope": 0, "EndAlignment.LeftOutShoulderCrossSlope": 0, "EndAlignment.RightInLaneCrossSlop [...]
```
