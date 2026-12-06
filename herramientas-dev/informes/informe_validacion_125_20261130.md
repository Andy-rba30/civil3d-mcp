# Validación de la 1.25.0 en Civil 3D 2027 (30/11/2026)

Rama `tarea/9-pendientes-obra` con fa07318 (correcciones de `superficie`), instalada con `ArbaMcp\instalar.ps1`
(0 errores) y puente reiniciado. `ping`: `"version": "1.25.0"`.

**Dibujo:** copia de un dibujo genérico de prueba (`dibujos_prueba\PRUEBA_1221.dwg` → `PRUEBA_125.dwg`). No se usó
ningún dibujo de obra. La copia no traía todo lo que pide `VALIDACION_125.md`, así que se preparó con el MCP:

| En la guía | En la copia |
|---|---|
| `Eje 1` (dos curvas) con `Rasante 1` | `Eje Peralte` (R 80 m en dos PI) con `Rasante Peralte` |
| `Eje 1 - Borde izq` / `der` | `Eje Peralte - Borde izq` / `der` |
| `Corredor 1` con R01–R03 | `Corredor Peralte`: su única región se renombró `R01` y se dividió en 277 y 554 (R01, R02, R03) |
| `Eje 2` recto | `Eje 2` creado con `crear_alineamiento_desde_polilinea` y `vertices` (400 m) |
| polilíneas 3D | `74CC` abierta (cotas 120–122) y `74D1` cerrada, dibujadas con `ejecutar_comando lisp` |
| `Terreno` | `Terreno` (TIN de 9 puntos) |

Las respuestas completas de cada llamada están en el registro de la sesión; abajo van las de los pasos decisivos
(recortadas a 900 caracteres) y las líneas de `mcp_log.jsonl` de los fallos.

## Resumen

| Paso | Resultado |
|---|---|
| 0. Herramientas retiradas | **Pasa** |
| 1. (D) Pegar sin error | **Pasa** |
| 2. (D) Varios objetivos en un parámetro | **Pasa**; `deshacer_objetivos` restaura bien pero responde un **falso error** |
| 3. (D) `regiones verificar` | **Pasa** |
| 4. (D) Quitar el tramo central | **Pasa a medias**: `borrar` borra (la API sí tiene `Remove`) pero responde un **falso error**; `rehacer`, `dividir` y `_.UNDO 1` pasan |
| 5. (D) Superficie compuesta | **Pasa** (también el contorno roto) |
| 6. (D) Bordes: reemplazar y actualizar | **Pasa** |
| 7. (D) Peralte parcial y solo bombeo | **Pasa** con `curvas` a mano; con `velocidad_diseno` **falla** (regresión del puente, ver F2) |
| 8. (D) Prolongar y reproyectar | **Pasa** (un aviso falso en `anadir_pvi`) |
| 9. (D) Importar LandXML | **Falla** con el tipo por defecto (F1); pasa con `tipo_alineamiento: "eje"` |
| 10. (D) LISP con valor | **Pasa**; una expresión de más de ~2000 caracteres se queda sin respuesta 60 s |
| 11. Ensamblajes | Aviso y `copiar_de` pasan; `LinkVertical` da un error genérico |
| 12. Vistas y cotas | **Pasa** |
| 13. Ortofoto | **Pasa** con un mosaico sintético (no de obra) |
| 14. Deshacer | `_.UNDO 1` deshizo `borrar` y `rehacer` enteros; el menú Deshacer no se miró en pantalla |

**No se puede hacer el merge todavía:** F1 y F2 rompen dos flujos (importar LandXML con los valores por defecto y el
peralte con la norma) y F3–F4 son falsos errores que confunden al agente.

## Fallos para corregir en la misma rama

### Decisivos

**F1. `landxml importar` con el tipo por defecto falla.** `simular` lista bien los 3 alineamientos, pero la escritura
responde «ArgumentException: Requested value 'Miscellaneous' was not found.». `LandXml.TipoAlineamiento`
(`ArbaMcp.Nucleo/LandXml.cs:215`) traduce `miscelaneo` → `"Miscellaneous"` y `Herramientas.LandXml.cs:37` hace
`Enum.Parse` sobre el tipo del parámetro 6 de `Alignment.Create`. En la API .NET de 2027 el tipo «Misceláneo» de la
interfaz no se llama `Miscellaneous`: lo más probable es `AlignmentType.Utility` (en `AeccDbMgd.dll` existen los dos
textos, `Utility` y `Miscellaneous`; no se pudo leer el enumerado por reflexión desde fuera de Civil 3D). Propuesta:
probar `Enum.IsDefined` con `Miscellaneous` y, si no, `Utility`, y anotar el miembro en
`miembros_por_verificar_civil3d.md`. Con `tipo_alineamiento: "eje"` todo lo demás funciona: 3 ejes con su longitud
exacta (100, 128.5398 y 125.6637; el arco de más de 180° de `LX Anillo 1` sale en dos curvas), `LX Isleta 1` con
`LX Rasante isleta` (3 PVI), error «Ya existe el alineamiento 'LX Borde 1'» al repetir y `LX Borde 1 (LandXML)` con
`si_existe: "renombrar"`.

**F2. `aplicar_peralte` perdió la norma DG-2018 (regresión del puente).** El plugin 1.25 publica el parámetro `bombeo`
(para `solo_bombeo`) y el puente tiene un campo de norma con el mismo nombre (`norma_peralte.CAMPOS_PERALTE`).
`campos_que_chocan` deja de estar vacío, `se_puede_ampliar` da `false` y el puente **no amplía** `aplicar_peralte`:
su esquema ya no tiene `velocidad_diseno` ni los demás datos del proyecto, y pydantic los descarta sin aviso. La
llamada llega al plugin sin ellos y sin `curvas` (línea de log `20261130-104530-a7fce2`: `args` sin
`velocidad_diseno`) y responde «Falta el parámetro obligatorio 'curvas'». Las pruebas del puente no lo ven porque
usan la lista de parámetros vieja. Propuesta: que el `bombeo` del plugin y el de la norma sean el mismo dato (excluir
`bombeo` de los campos que chocan y pasarlo a los dos), o renombrar uno; añadir una prueba con la lista de parámetros
que publica la 1.25.

### Falsos errores (escriben bien y responden error)

**F3. `regiones renombrar` y `regiones borrar`.** Las dos cambian el dibujo (relectura correcta) y responden «El
dibujo no refleja el cambio pedido en 'regiones': se pidió [la lista de antes] y después de escribir tiene [la lista
nueva]». Causa: la previsión (`Herramientas.Corredores.Regiones.cs`, casos `renombrar` y `borrar`) reconoce la región
con `ReferenceEquals(r, reg)`, pero cada recorrido de `BaselineRegions` devuelve objetos nuevos, así que nunca
coincide y la lista prevista es la de antes. La escritura de `borrar` ya usa `|| r.Name == reg.Name`; la previsión
debe comparar igual (por nombre o por índice). **`BaselineRegionCollection.Remove` existe en 2027**: `borrar`
funcionó (de 3 a 2 regiones).

**F4. `deshacer_objetivos`.** Devuelve el objetivo a lo de antes (un solo eje, opción `null`, comprobado con
`listar_objetivos`), pero responde «se pidió 'mas_cercano' y después de escribir tiene null» en `[0].opcion`. La
previsión toma como «sin cambio» la opción `null` de antes; al reasignar los objetivos Civil 3D la deja en `null`.

### Menores

- **F5.** `crear_alineamiento_desde_polilinea` con `vertices` de dos puntos (sin PI intermedio) exige `radio`.
- **F6.** `ejecutar_comando lisp` con una expresión de 2066 caracteres: 60 s y «La expresión no terminó (tiempo
  agotado)», `fuente: USERS5`. Por partes de menos de ~800 caracteres funciona. Avisar antes de enviar si la expresión
  pasa del límite de la línea de comandos.
- **F7.** `crear_ensamblaje` con `Subassembly.LinkVertical` (simular): «InvalidOperationException: Operation is not
  valid due to the current state of the object.». No dice en qué paso falló ni propone `generar_pkt`, como pedía A3.
- **F8.** `copiar_de` con un nombre de pieza repetido (las dos `LaneSuperelevationAOR` del ensamblaje) toma la
  primera (la derecha) y no atiende `grupo`. Debería pedir que se desambigüe o aceptar el grupo.
- **F9.** `listar_peralte` da las regiones como `In` / `Out`, pero `aplicar_peralte` solo acepta
  `BeginingAttainmentRegion` / `EndingAttainmentRegion`. Copiar lo que lista no sirve para escribir.
- **F10.** `aplicar_peralte solo_bombeo` real: escribe (`listar_peralte` da −2 % en `BeginAlignment` y
  `EndAlignment`), pero la respuesta trae `cambios: []` y `despues` sin el bombeo.
- **F11.** `crear_bordes_calzada reemplazar`: `antes` dice `existe_izquierdo: false` y `existe_derecho: false` aunque
  existían.
- **F12.** `editar_rasante anadir_pvi` avisa «La rasante tiene curvas circulares o asimétricas» en una rasante de
  parábola simétrica.
- **F13.** `regiones rehacer`: `datos.plan[].objetivos` dice `0` aunque los objetivos sí se copian; y la región que
  era `R03` pasa a llamarse `R02`.
- **F14.** `crear_perfil_terreno_y_vista ubicacion: "vistas"`: el texto de `accion` sigue diciendo «a la derecha del
  eje» (el aviso y el punto sí son los de las vistas).

## Detalle por paso

**0.** `tools/list` tiene `regiones`, `superficie`, `editar_alineamiento`, `editar_rasante`, `landxml` y
`comparar_con_ortofoto`, y no tiene ninguna de las seis retiradas. `pegar_superficie`: «La herramienta
'pegar_superficie' se retiró en 1.25.0. Usa en su lugar: superficie(accion="pegar", superficie=<destino>, origen=...)».

**1.** `crear` (simular y real) y `pegar` (simular y real): `ok`, `antes.origen_pegado: false` →
`despues.origen_pegado: true`, `n_operaciones` 0 → 1. **`datos.operaciones`:
`["SurfaceOperationPasteSurface (SurfaceId=746B)"]`** (746B es `Terreno`: el pegado se reconoce por `SurfaceId`).
Sin el aviso «Se reconoce el pegado porque la superficie tiene una operación más». Cotas de `Compuesta` y `Terreno`
iguales en (1100, 2000) 100.5, (1300, 2150) 104.5 y (1550, 2350) 109.75. Repetido: `ya_estaba_pegada: true`.

**2.** `objetivo: ["Eje Peralte - Borde izq", "Eje 2"]` con `mas_cercano`: `listar_objetivos` de R01 muestra los dos
y `opcion_objetivo: "mas_cercano"`. Lote con el segundo elemento `agregar: true`: aviso «asignaciones[1] es del mismo
parámetro que asignaciones[0] (LaneSuperelevationAOR, región 'R01'): se suma; se escribe una vez con el resultado
final.» y los dos objetivos. `deshacer_objetivos` lo devuelve a un solo objetivo (F4).

**3.** Fallos preparados: en R02 el carril izquierdo apunta a una polilínea `74CA` que empieza en 277.01 (1 cm
después de la región) y en R03 el carril derecho apunta al borde izquierdo. Respuesta: `ok: false`; R01 `ok: true`;
R02, pieza izquierda `cubre_inicio: false`, `sin_objetivo: [[277, 277], [554, 554]]`, `limites_validos:
[277.25, 553.75]` y propuesta de `rango`; R03, pieza derecha `lado_equivocado: [[554, 831.3274]]`. La carpeta
`backups\` tenía 45 archivos antes y después (sin copia).

**4.** `dividir` R01 en 277 → la nueva se llama **R02** (luego R02 en 554 → **R03**), con los objetivos copiados.
`borrar` R02 simular: 3 → 2 regiones. Real: borra (quedan R01 y R03) y responde el falso error F3; el corredor queda
desactualizado. `_.UNDO 1` vuelve a las tres regiones. `rehacer` sin R02 (`quitar_superficies: true`): `ok`,
`datos.copia_regiones` = JSON en `backups\`, dos regiones con el ensamblaje y frecuencias de antes, objetivos
copiados, `esta_desactualizado: false`. `_.UNDO 1` vuelve a las tres regiones.

**5.** `rotura` con `74CC` (simular y real): `n_lineas_rotura` 0 → 1; cota en el vértice (1250, 2100): 103.25 antes y
**121** después (la de la polilínea). `contorno` con `74D1` (simular y real): `n_contornos` 0 → 1 y el aviso «No
borres la polilínea...»; en (1600, 2380), fuera del contorno: «El punto (1600, 2380) está fuera de la superficie
'Compuesta'». `quitar_contorno` `"0"`: `n_contornos` 1 → 0 y vuelve a haber cota en (1600, 2380).
**Contorno roto** (prueba 4 de fa07318): contorno con una polilínea que luego se borra; el siguiente `contorno` lo
lista como «Explanación2 [Outer] (posiblemente roto: sin vértices)» con el aviso nuevo, y esta vez Civil 3D aceptó el
contorno nuevo (no hubo `SurfaceException`). Tras reconstruir, el contorno roto desapareció solo de la lista.

**6.** `crear_bordes_calzada` V 60, 2 carriles, 7.2, B2, `reemplazar: true`: aviso «reemplazar=true: se borran y se
crean de nuevo ... Los corredores Corredor Peralte los tienen como objetivo: tras crearlos, reasígnalos...»; bordes
con sobreancho 2.0682 en las dos curvas y transición de 30 m (la del peralte); `listar_bordes_calzada` con
`parametros_creacion.norma` y `desactualizado: false`. Tras cambiar el peralte (paso 7): `desactualizado: true`,
«el peralte del eje cambió después de crear el borde: rehazlo con crear_bordes_calzada actualizar=true...».
`actualizar: true` (simular y real): los rehace con los datos guardados y `desactualizado: false`. Objetivos
reasignados, corredor reconstruido y `regiones verificar` `ok: true` en las tres regiones. T3S3: `l_m` 13.068,
`l_origen` «√(5.4² + 11.9²) = 13.07 m, criterio AASHTO para articulados...»; T2S1: 13.865. `Eje 3` con el PC a
25.84 m del inicio: transición recortada a 24.836 m (empieza a 1 m) con el aviso «el desarrollo de 40 m no cabe entre
el extremo del eje y la curva con un margen de 1 m».

**7.** Sin `confirmar_reemplazo`: «reemplazar=true vacía TODO el peralte del eje ... Sin ella no se toca nada.» Con
`velocidad_diseno`: F2. Con `curvas` a mano (y las regiones de F9): `reemplazar` deja solo el PI 1 al 8 %; `pis: [2]`
(simular y real) escribe el PI 2 sin tocar el 1; `pis: [1]`: «El PI 1 ya tiene peralte (curva de peralte 'Curva.1'
...)». `solo_bombeo` −2 en `Eje 2`: `BeginAlignment` y `EndAlignment` a −2 % en los carriles (F10 en la respuesta).
`Corredor 2` sobre `Eje 2` sin el aviso «no tiene progresivas críticas de peralte»; sección en 200: borde del carril
izquierdo a −3.6 con −0.072 (−2 %).

**8.** `prolongar` `Eje 2` 43.2 (simular y real): 400 → 443.2 y aviso «AddFixedLine deja la prolongación como una
tangente aparte, colineal: el eje tiene un PI más con deflexión 0». `Eje 1b` con `vertices` desplazados 2 m a la
izquierda (radio 80 en los dos PI): ninguna polilínea nueva en el dibujo. `reproyectar` `Rasante Peralte` a `Eje 1b`:
PVI 400 → 396 (la curva interior es más corta), sin avisos. `anadir_pvi` en 700 (cota 106): la línea base de `Corredor
Peralte` pasa a la rasante nueva con el mismo nombre (`listar_corredores`) y `CMDNAMES` vacío (sin cuadro de diálogo).

**9.** F1. Con `"eje"`, todo lo pedido (arriba). `exportar` simulado: «Enviar el comando LANDXMLOUT y responder con
la ruta ... (FILEDIA=0 durante la orden)», como el antiguo `exportar_landxml` (no se ejecutó).

**10.** `(+ 1 2)`: `"valor": 3`, `"texto": "3"`, `"error_lisp": null`, **`fuente: "Document.GetLispSymbol"`**.
`(car nil nil)`: `"error_lisp": "demasiados argumentos"` y Civil 3D siguió respondiendo.

**11.** `LaneSuperelevationAOR` sin `UseSuperelevation`: «queda con UseSuperelevation por defecto (None): comprueba
que sigue el peralte del lado que toca...». `copiar_de` en un carril derecho: `copiado_de: "Ensamblaje 1 (3) /
LaneSuperelevationAOR"`, 17 parámetros copiados y `UseSuperelevation` = `RightLO` (F8). `LinkVertical`: F7.

**12.** `listar_alineamientos vistas_perfil: true`: `Eje 2 - Vista` con su extensión. Vista de `Eje 1b` con
`ubicacion: "vistas"` (simular): «Vista junto a las 1 vistas de perfil del dibujo, a la derecha de la fila de abajo:
(2000, 1950).» `listar_pvis` con `comparar_con` `Eje 1b`: 168 muestras, `diferencia_maxima` 0.0543 en el PK 220 (las
curvas de `Eje 1b` no son concéntricas: radio 80 en vez de 78/82), `cumple: true`.

**13.** Mosaico sintético (JPG + `.jgw`, 0,1 m/píxel, calzada de 7,2 m sobre `Eje 2`), no de obra. `verificar` cada
20 m: 23 filas válidas, ancho 7,2, `desviacion_media` 0. `trazar`: `vertices` [[1000, 1950], [1440, 1950]],
`radios_por_pi` [].

## Respuestas literales (recortadas)

### p1 pegar (superficie 10:41:11)
```json
{"simulado": false, "herramienta": "superficie", "mensaje": "Pegar la superficie 'Terreno' en 'Compuesta' y reconstruir (si ya estaba pegada, solo reconstruir)", "cambios": ["origen_pegado", "n_operaciones"], "antes": {"origen_pegado": false, "n_operaciones": 0}, "despues": {"origen_pegado": true, "n_operaciones": 1}, "datos": {"ya_estaba_pegada": false, "operaciones": ["SurfaceOperationPasteSurface (SurfaceId=746B)"], "comprobar": "cota_superficie en un punto del origen"}, "avisos": null, "ms": 42, "ms_espera": 15, "ms_ejecucion": 26, "id_log": "20261130-104111-b53da7", "ms_puente": 52}
```

### p1 pegar repetido (superficie 10:41:11)
```json
{"simulado": false, "herramienta": "superficie", "mensaje": "Pegar la superficie 'Terreno' en 'Compuesta' y reconstruir (si ya estaba pegada, solo reconstruir)", "cambios": [], "antes": {"destino": "Compuesta", "origen_pegado": true, "n_operaciones": 1, "esta_desactualizada": false}, "despues": {"destino": "Compuesta", "origen_pegado": true, "n_operaciones": 1, "esta_desactualizada": false}, "datos": {"ya_estaba_pegada": true, "operaciones": ["SurfaceOperationPasteSurface (SurfaceId=746B)"], "comprobar": "cota_superficie en un punto del origen"}, "avisos": null, "ms": 30, "ms_espera": 15, "ms_ejecucion": 14, "id_log": "20261130-104111-184825", "ms_puente": 38}
```

### p2 lista (asignar_objetivos 10:41:42)
```json
{"simulado": false, "herramienta": "asignar_objetivos", "mensaje": "1 asignaciones aplicadas, 0 fallidas (de 1)", "cambios": ["0.objetivos", "0.opcion"], "antes": [{"objetivos": ["eje:Eje Peralte - Borde izq"], "opcion": null}], "despues": [{"objetivos": ["eje:Eje Peralte - Borde izq", "eje:Eje 2"], "opcion": "mas_cercano"}], "datos": {"total": 1, "aplicadas": 1, "fallidas": 0}, "fallidos": [], "avisos": null, "restaurar": {"nota": "Civil 3D no revierte los objetivos con _.UNDO ni con Ctrl+Z (validado el 28/09/2026): para volver atrás usa deshacer_objetivos, que reaplica lo que había antes. La pila vive en memoria hasta cerrar Civil 3D; 'antes' sirve para reasignar a mano con asignar_objetivos si hiciera falta.", "herramienta": "deshacer_objetivos", "args": {"id": 2}, "antes": [{"linea_base": "Línea base 1", "region": "R01", "subensamblaje": "LaneSuperelevationAOR", "grupo": "Izquierda", …
```

### p2 lote agregar (asignar_objetivos 10:41:42)
```json
{"simulado": false, "herramienta": "asignar_objetivos", "mensaje": "2 asignaciones aplicadas, 0 fallidas (de 2)", "cambios": ["0.objetivos", "0.opcion", "1.objetivos", "1.opcion"], "antes": [{"objetivos": ["eje:Eje Peralte - Borde izq"], "opcion": null}, {"objetivos": ["eje:Eje Peralte - Borde izq"], "opcion": null}], "despues": [{"objetivos": ["eje:Eje Peralte - Borde izq", "eje:Eje 2"], "opcion": "mas_cercano"}, {"objetivos": ["eje:Eje Peralte - Borde izq", "eje:Eje 2"], "opcion": "mas_cercano"}], "datos": {"total": 2, "aplicadas": 2, "fallidas": 0}, "fallidos": [], "avisos": ["asignaciones[1] es del mismo parámetro que asignaciones[0] (LaneSuperelevationAOR, región 'R01'): se suma; se escribe una vez con el resultado final."], "restaurar": {"nota": "Civil 3D no revierte los objetivos con _.UNDO ni con Ctrl+Z (validado el 28/09/2026): para volver atrás usa deshacer_objetivos, que reapl …
```

### p2 deshacer 1 (deshacer_objetivos 10:41:42)
```json
{"ok": false, "error": "Error de Civil 3D: InvalidOperationException: El dibujo no refleja el cambio pedido en '[0].opcion': se pidió 'mas_cercano' y después de escribir tiene null. No se reintenta. antes={\"subensamblaje\":\"LaneSuperelevationAOR\",\"tipo\":\"desplazamiento\",\"parametro\":\"Width\",\"objetivos\":[\"eje:Eje Peralte - Borde izq\",\"eje:Eje 2\"],\"opcion\":\"mas_cercano\"} despues={\"subensamblaje\":\"LaneSuperelevationAOR\",\"tipo\":\"desplazamiento\",\"parametro\":\"Width\",\"objetivos\":[\"eje:Eje Peralte - Borde izq\"],\"opcion\":null} copia=C:\\Proyectos\\dibujos_prueba\\backups\\PRUEBA_125_20261130_104111_superficie.dwg", "ms_puente": 37, "id_log": "20261130-104142-bae761"}
```

### p3 verificar (regiones 10:43:44)
```json
{"corredor": "Corredor Peralte", "linea_base": "Línea base 1", "paso": 0.25, "alcance": 60, "ok": false, "regiones": [{"region": "R01", "inicio": 0, "fin": 277, "paso": 0.25, "ok": true, "piezas": [{"subensamblaje": "LaneSuperelevationAOR", "grupo": "Derecha", "lado": "derecha", "parametro": "Width", "objetivos": ["eje:Eje Peralte - Borde der"], "cubre_inicio": true, "cubre_fin": true, "sin_objetivo": [], "lado_equivocado": [], "ancho_menor_1cm": [], "encadenada_con": null, "ok": true}, {"subensamblaje": "LaneSuperelevationAOR", "grupo": "Izquierda", "lado": "izquierda", "parametro": "Width", "objetivos": ["eje:Eje Peralte - Borde izq"], "cubre_inicio": true, "cubre_fin": true, "sin_objetivo": [], "lado_equivocado": [], "ancho_menor_1cm": [], "encadenada_con": null, "ok": true}], "limites_validos": null, "propuesta": null}, {"region": "R02", "inicio": 277, "fin": 554, "paso": 0.25, "ok": …
```

### p4 dividir R01 (regiones 10:41:27)
```json
{"simulado": false, "herramienta": "regiones", "mensaje": "Dividir la región 'R01' en la progresiva 277", "cambios": ["n_regiones", "regiones"], "antes": {"n_regiones": 1, "regiones": ["R01 [0-831.3274] Ensamblaje 1 (3)"]}, "despues": {"n_regiones": 2, "regiones": ["R01 [0-277] Ensamblaje 1 (3)", "R02 [277-831.3274] Ensamblaje 1 (3)"]}, "datos": {"region_nueva": "R02"}, "avisos": null, "ms": 45, "ms_espera": 14, "ms_ejecucion": 31, "id_log": "20261130-104127-77f6bb", "ms_puente": 54}
```

### p4 borrar (regiones 10:43:55)
```json
{"ok": false, "error": "Error de Civil 3D: InvalidOperationException: El dibujo no refleja el cambio pedido en 'regiones': se pidió ['R01 [0-277] Ensamblaje 1 (3)', 'R02 [277-554] Ensamblaje 1 (3)', 'R03 [554-831.3274] Ensamblaje 1 (3)'] y después de escribir tiene ['R01 [0-277] Ensamblaje 1 (3)', 'R03 [554-831.3274] Ensamblaje 1 (3)']. No se reintenta. antes={\"linea_base\":\"Línea base 1\",\"n_regiones\":3,\"regiones\":[\"R01 [0-277] Ensamblaje 1 (3)\",\"R02 [277-554] Ensamblaje 1 (3)\",\"R03 [554-831.3274] Ensamblaje 1 (3)\"]} despues={\"linea_base\":\"Línea base 1\",\"n_regiones\":2,\"regiones\":[\"R01 [0-277] Ensamblaje 1 (3)\",\"R03 [554-831.3274] Ensamblaje 1 (3)\"]} copia=C:\\Proyectos\\dibujos_prueba\\backups\\PRUEBA_125_20261130_104111_superficie.dwg", "ms_puente": 43, "id_log": "20261130-104355-ff4c19"}
```

### p4 rehacer (regiones 10:44:09)
```json
{"simulado": false, "herramienta": "regiones", "mensaje": "Rehacer el corredor 'Corredor Peralte' con un plan de 2 regiones", "cambios": ["n_regiones", "nombres", "regiones"], "antes": {"n_regiones": 3, "nombres": ["R01", "R02", "R03"], "regiones": ["R01 [0-277] Ensamblaje 1 (3)", "R02 [277-554] Ensamblaje 1 (3)", "R03 [554-831.3274] Ensamblaje 1 (3)"]}, "despues": {"n_regiones": 2, "nombres": ["R01", "R02"], "regiones": ["R01 [0-277] Ensamblaje 1 (3)", "R02 [554-831.3274] Ensamblaje 1 (3)"]}, "datos": {"copia_regiones": "C:\\Proyectos\\dibujos_prueba\\backups\\Corredor Peralte_20261130_104409_regiones.json", "plan": [{"indice": 0, "nombre": "R01", "desde": 0, "hasta": 277, "ensamblaje": null, "hueco": false, "region_vieja": "R01", "frecuencias": null, "objetivos": 0}, {"indice": 1, "nombre": "R02", "desde": 554, "hasta": 831.3274, "ensamblaje": null, "hueco": false, "region_vieja": "R03 …
```

### p5 rotura (superficie 10:44:37)
```json
{"simulado": false, "herramienta": "superficie", "mensaje": "Añadir 1 líneas de rotura estándar a 'Compuesta' y reconstruir", "cambios": ["n_lineas_rotura"], "antes": {"n_lineas_rotura": 0}, "despues": {"n_lineas_rotura": 1}, "datos": {"entidades": 1, "comprobar": "cota_superficie en un punto de la rotura: debe dar la cota de la polilínea"}, "avisos": null, "ms": 39, "ms_espera": 14, "ms_ejecucion": 25, "id_log": "20261130-104437-e6ccab", "ms_puente": 47}
```

### p5 contorno (superficie 10:44:37)
```json
{"simulado": false, "herramienta": "superficie", "mensaje": "Añadir a 'Compuesta' un contorno exterior desde '74D1' y reconstruir", "cambios": ["n_contornos", "contornos"], "antes": {"n_contornos": 0, "contornos": []}, "despues": {"n_contornos": 1, "contornos": ["Explanación1 [Outer]"]}, "datos": {"tipo": "exterior", "comprobar": "cota_superficie fuera del contorno: no debe haber superficie"}, "avisos": ["No borres la polilínea o línea característica '74D1' del contorno: si se borra, la superficie queda con una operación rota y Civil 3D rechaza los contornos siguientes («SurfaceException: Failure»). Para cambiar el contorno, quítalo antes con superficie accion=quitar_contorno."], "ms": 39, "ms_espera": 17, "ms_ejecucion": 22, "id_log": "20261130-104437-b16bac", "ms_puente": 49}
```

### p5 quitar (superficie 10:44:37)
```json
{"simulado": false, "herramienta": "superficie", "mensaje": "Quitar el contorno '0' de 'Compuesta' y reconstruir", "cambios": ["n_contornos", "contornos"], "antes": {"n_contornos": 1, "contornos": ["Explanación1 [Outer]"]}, "despues": {"n_contornos": 0, "contornos": []}, "datos": null, "avisos": null, "ms": 34, "ms_espera": 14, "ms_ejecucion": 20, "id_log": "20261130-104437-010829", "ms_puente": 43}
```

### p5b contorno con roto (superficie 10:44:54)
```json
{"simulado": false, "herramienta": "superficie", "mensaje": "Añadir a 'Compuesta' un contorno exterior desde '74D1' y reconstruir", "cambios": ["n_contornos", "contornos"], "antes": {"n_contornos": 1, "contornos": ["Explanación2 [Outer] (posiblemente roto: sin vértices)"]}, "despues": {"n_contornos": 2, "contornos": ["Explanación2 [Outer] (posiblemente roto: sin vértices)", "Explanación3 [Outer]"]}, "datos": {"tipo": "exterior", "comprobar": "cota_superficie fuera del contorno: no debe haber superficie"}, "avisos": ["La superficie tiene un contorno que parece roto: 0: Explanación2 [Outer] (posiblemente roto: sin vértices). Suele pasar cuando se borró su polilínea. Si el contorno nuevo falla, quita antes ese contorno con superficie accion=quitar_contorno (contorno = el índice).", "No borres la polilínea o línea característica '74D1' del contorno: si se borra, la superficie queda con una o …
```

### p6 actualizar (crear_bordes_calzada 10:46:48)
```json
{"simulado": false, "herramienta": "crear_bordes_calzada", "mensaje": "Crear los bordes de calzada 'Eje Peralte - Borde izq' y 'Eje Peralte - Borde der' del eje 'Eje Peralte' a 3.6 de cada lado con ensanchamientos", "cambios": ["existe_izquierdo", "existe_derecho", "izquierdo", "derecho"], "antes": {"existe_izquierdo": false, "existe_derecho": false}, "despues": {"existe_izquierdo": true, "existe_derecho": true, "izquierdo": {"nombre": "Eje Peralte - Borde izq", "es_desplazado": true, "eje": "Eje Peralte", "desplazamiento_nominal": -3.6, "lado_civil3d": "Left", "lado": "izquierdo", "estilo": "Proposed", "capa": "C-ROAD", "longitud": 828.3439, "progresiva_inicial": 0, "progresiva_final": 828.3439, "medicion": {"lado_medido": "izquierdo", "desplazamiento_medido": 3.6, "muestreo": {"desde": 0, "hasta": 831.3274, "paso": 1, "muestras": 833, "fallidas": 0}, "ensanchamientos_medidos": [{"inici …
```

### p7 pis 2 (aplicar_peralte 10:46:26)
```json
{"simulado": false, "herramienta": "aplicar_peralte", "mensaje": "Solo en los PI 2. Aplicar peralte en el eje 'Eje Peralte': 1 curva de peralte (PI 2) con 8 progresivas críticas", "cambios": ["numero_estaciones", "curvas"], "antes": "(curvas, recortado)", "despues": {"numero_estaciones": 16, "curvas": [{"nombre": "Curva.1", "progresiva_inicio": 220, "progresiva_fin": 345.6637, "numero_estaciones": 8, "estaciones": [{"progresiva": 192, "progresiva_texto": "0+192.000", "tipo": "EndNormalCrown", "region": "In", "descripcion": "", "pendientes": {"LeftOutShoulderCrossSlope": 0, "LeftOutLaneCrossSlope": -2, "LeftInShoulderCrossSlope": 0, "LeftInLaneCrossSlope": 0, "RightOutShoulderCrossSlope": 0, "RightOutLaneCrossSlope": -2, "RightInShoulderCrossSlope": 0, "RightInLaneCrossSlope": 0}}, {"progresiva": 202, "progresiva_texto": "0+202.000", "tipo": "LevelCrown", "region": "In", "descripcion": "" …
```

### p7 pis 1 ya tiene (aplicar_peralte 10:46:26)
```json
{"ok": false, "error": "Error de Civil 3D: ArgumentException: El PI 1 ya tiene peralte (curva de peralte 'Curva.1', con progresivas críticas que cubren su arco, del PC 0+220.000 al PT 0+345.664). Quítalo de 'pis' o usa reemplazar=true con confirmar_reemplazo para vaciar el peralte del eje y escribirlo de nuevo. Míralo con listar_peralte.", "ms_puente": 15, "id_log": "20261130-104626-8bd1bc"}
```

### p7 bombeo (aplicar_peralte 10:47:30)
```json
{"simulado": false, "herramienta": "aplicar_peralte", "mensaje": "Poner el bombeo normal en BeginAlignment y EndAlignment del eje 'Eje 2' (solo_bombeo)", "cambios": [], "antes": "(curvas, recortado)", "despues": {"alineamiento": "Eje 2", "tiene_peralte": false, "numero_curvas": 0, "numero_estaciones": 0, "curvas": []}, "datos": {"estaciones_del_eje": 2, "bombeo_en_extremos": [{"extremo": "inicio", "tipo": "BeginAlignment", "progresiva": 0, "progresiva_texto": "0+000.000", "desde": null, "pendientes": {"LeftOutLaneCrossSlope": -2, "LeftInLaneCrossSlope": -2, "RightOutLaneCrossSlope": -2, "RightInLaneCrossSlope": -2}, "se_escribe": true, "escrito": true, "motivo": null, "leido": {"LeftOutShoulderCrossSlope": 0, "LeftOutLaneCrossSlope": -2, "LeftInShoulderCrossSlope": 0, "LeftInLaneCrossSlope": -2, "RightOutShoulderCrossSlope": 0, "RightOutLaneCrossSlope": -2, "RightInShoulderCrossSlope": 0 …
```

### p8 prolongar (editar_alineamiento 10:47:59)
```json
{"simulado": false, "herramienta": "editar_alineamiento", "mensaje": "Editar el eje 'Eje 2' (prolongar)", "cambios": ["longitud", "progresiva_final", "numero_entidades"], "antes": {"longitud": 400, "progresiva_final": 400, "numero_entidades": 1}, "despues": {"longitud": 443.2, "progresiva_final": 443.2, "numero_entidades": 2}, "datos": {"pis": null, "siguiente_paso": "Revisa el eje con listar_pis y sus rasantes con listar_pvis; los bordes y las vistas de perfil hay que rehacerlos si cambió la geometría."}, "avisos": ["AddFixedLine deja la prolongación como una tangente aparte, colineal: el eje tiene un PI más con deflexión 0 (míralo con listar_pis)."], "ms": 28, "ms_espera": 13, "ms_ejecucion": 14, "id_log": "20261130-104759-8b70cf", "ms_puente": 36}
```

### p8 reproyectar (editar_rasante 10:47:59)
```json
{"simulado": false, "herramienta": "editar_rasante", "mensaje": "Reproyectar la rasante 'Rasante Peralte' del eje 'Eje Peralte' en 'Eje 1b' creando otra con la lista de PVI nueva", "cambios": ["eje", "pvis", "existe", "numero_curvas", "lineas_base"], "antes": {"eje": "Eje Peralte", "pvis": [{"progresiva": 0, "cota": 100, "longitud_curva": 0}, {"progresiva": 400, "cota": 110, "longitud_curva": 120}, {"progresiva": 831.3274, "cota": 105, "longitud_curva": 0}]}, "despues": {"eje": "Eje 1b", "pvis": [{"progresiva": 0, "cota": 100, "longitud_curva": 0}, {"progresiva": 396, "cota": 110, "longitud_curva": 120}, {"progresiva": 831.3274, "cota": 105, "longitud_curva": 0}], "existe": true, "numero_curvas": 1, "lineas_base": []}, "datos": {"tramos": [{"numero": 1, "progresiva_inicio": 0, "progresiva_fin": 396, "longitud": 396, "cota_inicio": 100, "cota_fin": 110, "desnivel": 10, "pendiente_pct": 2. …
```

### p8 anadir pvi (editar_rasante 10:48:21)
```json
{"simulado": false, "herramienta": "editar_rasante", "mensaje": "Editar la rasante 'Rasante Peralte' del eje 'Eje Peralte' (anadir_pvi) creando otra con la lista de PVI nueva", "cambios": ["numero_pvis", "pvis", "existe", "numero_curvas", "lineas_base"], "antes": {"numero_pvis": 3, "pvis": [{"progresiva": 0, "cota": 100, "longitud_curva": 0}, {"progresiva": 400, "cota": 110, "longitud_curva": 120}, {"progresiva": 831.3274, "cota": 105, "longitud_curva": 0}]}, "despues": {"numero_pvis": 4, "pvis": [{"progresiva": 0, "cota": 100, "longitud_curva": 0}, {"progresiva": 400, "cota": 110, "longitud_curva": 120}, {"progresiva": 700, "cota": 106, "longitud_curva": 0}, {"progresiva": 831.3274, "cota": 105, "longitud_curva": 0}], "existe": true, "numero_curvas": 1, "lineas_base": ["Corredor Peralte / Línea base 1"]}, "datos": {"tramos": [{"numero": 1, "progresiva_inicio": 0, "progresiva_fin": 400,  …
```

### p9 importar (landxml 10:48:48)
```json
{"ok": false, "error": "Error de Civil 3D: ArgumentException: Requested value 'Miscellaneous' was not found.", "ms_puente": 32, "id_log": "20261130-104848-a7d92e"}
```

### p9 importar (eje) (landxml 10:49:58)
```json
{"simulado": false, "herramienta": "landxml", "mensaje": "Importar 3 alineamientos de landxml_3_alineamientos.xml", "cambios": ["alineamientos", "lista"], "antes": {"alineamientos": 0}, "despues": {"alineamientos": 3, "lista": [{"nombre": "LX Borde 1", "longitud": 100, "longitud_archivo": 100, "progresiva_inicial": 0, "entidades": 1, "perfiles": []}, {"nombre": "LX Isleta 1", "longitud": 128.5398, "longitud_archivo": 128.5398, "progresiva_inicial": 0, "entidades": 2, "perfiles": ["LX Rasante isleta"]}, {"nombre": "LX Anillo 1", "longitud": 125.6637, "longitud_archivo": 125.6637, "progresiva_inicial": 0, "entidades": 2, "perfiles": []}]}, "datos": {"superficies_del_archivo": [], "nota_superficies": null}, "avisos": null, "ms": 69, "ms_espera": null, "ms_ejecucion": null, "id_log": "20261130-104958-d2c417", "ms_puente": 78}
```

### p9 repetir (landxml 10:49:58)
```json
{"ok": false, "error": "Error de Civil 3D: ArgumentException: Ya existe el alineamiento 'LX Borde 1'. Pasa si_existe = 'renombrar' u 'omitir', o filtra los nombres con 'filtro'.", "ms_puente": 25, "id_log": "20261130-104958-ac5361"}
```

### p9 renombrar (landxml 10:49:58)
```json
{"simulado": false, "herramienta": "landxml", "mensaje": "Importar 1 alineamientos de landxml_3_alineamientos.xml", "cambios": ["alineamientos", "lista"], "antes": {"alineamientos": 0}, "despues": {"alineamientos": 1, "lista": [{"nombre": "LX Borde 1 (LandXML)", "longitud": 100, "longitud_archivo": 100, "progresiva_inicial": 0, "entidades": 1, "perfiles": []}]}, "datos": {"superficies_del_archivo": [], "nota_superficies": null}, "avisos": ["Ya existe 'LX Borde 1': se importa como 'LX Borde 1 (LandXML)'."], "ms": 24, "ms_espera": null, "ms_ejecucion": null, "id_log": "20261130-104958-cd2bf1", "ms_puente": 32}
```

### p10 suma (ejecutar_comando 10:43:26)
```json
{"resultado": "terminado", "valor": 3, "texto": "3", "error_lisp": null, "fuente": "Document.GetLispSymbol", "ms": 19, "ms_espera": null, "ms_ejecucion": null, "id_log": "20261130-104326-6cc4e0", "ms_puente": 30}
```

### p10 error (ejecutar_comando 10:43:26)
```json
{"resultado": "terminado", "valor": null, "texto": "ERROR LISP: demasiados argumentos", "error_lisp": "demasiados argumentos", "fuente": "Document.GetLispSymbol", "ms": 21, "ms_espera": null, "ms_ejecucion": null, "id_log": "20261130-104326-8198e5", "ms_puente": 31}
```

### p11 copiar_de (crear_ensamblaje 10:50:32)
```json
{"simulado": false, "herramienta": "crear_ensamblaje", "mensaje": "Crear el ensamblaje 'Ens P11b' con 2 piezas de la paleta (carril_i: Subassembly.LaneSuperelevationAOR izquierda, carril_d: Subassembly.LaneSuperelevationAOR derecha)", "cambios": ["existe", "numero_piezas", "piezas"], "antes": {"existe": false, "numero_piezas": 0}, "despues": {"existe": true, "numero_piezas": 2, "piezas": [{"nombre": "Ens P11b - carril_i", "clase": "Subassembly.LaneSuperelevationAOR", "lado": "izquierda", "engancha_en": "eje"}, {"nombre": "Ens P11b - carril_d", "clase": "Subassembly.LaneSuperelevationAOR", "lado": "derecha", "engancha_en": "eje"}]}, "datos": {"nombre": "Ens P11b", "tipo": "UndividedCrownedRoad", "estilo": null, "estilo_codigos": "Basic", "estilo_codigos_pedido": null, "grupos": ["Group - (3)", "Group - (4)"], "punto_insercion": [2027.0717, 1900], "numero_grupos": 2, "piezas": [{"id": "car …
```

### p11 LinkVertical (sim) (crear_ensamblaje 10:50:22)
```json
{"ok": false, "error": "Error de Civil 3D: InvalidOperationException: Operation is not valid due to the current state of the object.", "ms_puente": 36, "id_log": "20261130-105022-6bbf11"}
```

### p12 ubicacion vistas (crear_perfil_terreno_y_vista 10:50:43)
```json
{"simulado": true, "herramienta": "crear_perfil_terreno_y_vista", "accion": "Crear el perfil de terreno 'Eje 1b - Terreno' del alineamiento 'Eje 1b' sobre la superficie 'Terreno' y su vista de perfil 'Eje 1b - Vista' a la derecha del eje", "cambios": ["perfil_existe", "vista_existe", "perfil", "vista", "punto_insercion_automatico", "capa_perfil"], "antes": {"perfil_existe": false, "vista_existe": false}, "despues": {"perfil_existe": true, "vista_existe": true, "perfil": {"nombre": "Eje 1b - Terreno", "tipo": "EG", "progresiva_inicial": 0, "progresiva_final": 831.3274, "cota_minima": null, "cota_maxima": null, "estilo": "Perfil del terreno existente", "conjunto_etiquetas": "_No Labels"}, "vista": {"nombre": "Eje 1b - Vista", "punto_insercion": {"x": 2000, "y": 1950}, "estilo": "Profile View", "conjunto_bandas": "EG-FG Elevations and Stations", "progresiva_inicial": 0, "progresiva_final":  …
```

### p13 verificar (comparar_con_ortofoto 10:51:09)
```json
{"filas": [{"pk": 0.0, "borde_izq": -3.6, "borde_der": 3.6, "centro": 0.0, "ancho": 7.2, "valido": true, "motivo": null, "diseno_dentro": true}, {"pk": 20.0, "borde_izq": -3.6, "borde_der": 3.6, "centro": 0.0, "ancho": 7.2, "valido": true, "motivo": null, "diseno_dentro": true}, {"pk": 40.0, "borde_izq": -3.6, "borde_der": 3.6, "centro": 0.0, "ancho": 7.2, "valido": true, "motivo": null, "diseno_dentro": true}, {"pk": 60.0, "borde_izq": -3.6, "borde_der": 3.6, "centro": 0.0, "ancho": 7.2, "valido": true, "motivo": null, "diseno_dentro": true}, {"pk": 80.0, "borde_izq": -3.6, "borde_der": 3.6, "centro": 0.0, "ancho": 7.2, "valido": true, "motivo": null, "diseno_dentro": true}, {"pk": 100.0, "borde_izq": -3.6, "borde_der": 3.6, "centro": 0.0, "ancho": 7.2, "valido": true, "motivo": null, "diseno_dentro": true}, {"pk": 120.0, "borde_izq": -3.6, "borde_der": 3.6, "centro": 0.0, "ancho": 7.2, …
```

### prep renombrar (regiones 10:41:27)
```json
{"ok": false, "error": "Error de Civil 3D: InvalidOperationException: El dibujo no refleja el cambio pedido en 'regiones': se pidió ['Región 1 [0-831.3274] Ensamblaje 1 (3)'] y después de escribir tiene ['R01 [0-831.3274] Ensamblaje 1 (3)']. No se reintenta. antes={\"linea_base\":\"Línea base 1\",\"n_regiones\":1,\"regiones\":[\"Región 1 [0-831.3274] Ensamblaje 1 (3)\"]} despues={\"linea_base\":\"Línea base 1\",\"n_regiones\":1,\"regiones\":[\"R01 [0-831.3274] Ensamblaje 1 (3)\"]} copia=C:\\Proyectos\\dibujos_prueba\\backups\\PRUEBA_125_20261130_104111_superficie.dwg", "ms_puente": 50, "id_log": "20261130-104127-82c183"}
```

### p7 reemplazar sim (aplicar_peralte 10:45:30)
```json
{"ok": false, "error": "Error de Civil 3D: ArgumentException: Falta el parámetro obligatorio 'curvas' (o solo_bombeo=true con 'bombeo' para un eje sin curvas).", "ms_puente": 9, "id_log": "20261130-104530-a7fce2"}
```

### paso0 retirada (pegar_superficie 10:40:55)
```json
La herramienta 'pegar_superficie' se retiró en 1.25.0. Usa en su lugar: superficie(accion="pegar", superficie=<destino>, origen=...). Consulta la lista de herramientas del servidor (tools/list).
```

## Líneas de `mcp_log.jsonl` de los fallos

```
{"tipo":"llamada","id":"20261130-104127-62626e","hora":"2026-11-30 10:41:27","herramienta":"crear_alineamiento_desde_polilinea","pedido":null,"args":{"nombre":"Eje 2","vertices":"[[1000,1950],[1400,1950]]","simular":true},"ok":false,"ms":8,"error":"Falta el parámetro obligatorio 'radio' (radio por defecto de las curvas, > 0).","version":"1.25.0"}
{"tipo":"llamada","id":"20261130-104127-82c183","hora":"2026-11-30 10:41:27","herramienta":"regiones","pedido":null,"args":{"accion":"renombrar","corredor":"Corredor Peralte","region":"0","nombre":"R01"},"ok":false,"ms":18,"error":"El dibujo no refleja el cambio pedido en 'regiones': se pidió ['Región 1 [0-831.3274] Ensamblaje 1 (3)'] y después de escribir tiene ['R01 [0-831.3274] Ensamblaje 1 (3)']. No se reintenta. antes={\"linea_base\":\"Línea base 1\",\"n_regiones\":1,\"regiones\":[\"Región 1 [0-831.3274] Ensamblaje 1 (3)\"]} despues={\"linea_base\":\"Línea base 1\",\"n_regiones\":1,\"regiones\":[\"R01 [0-831.3274] Ensamblaje 1 (3)\"]} copia=C:\\Proyectos\\dibujos_prueba\\backups\\PRUEBA_125_20261130_104111_superficie.dwg","version":"1.25.0"}
{"tipo":"llamada","id":"20261130-104142-bae761","hora":"2026-11-30 10:41:42","herramienta":"deshacer_objetivos","pedido":null,"args":{},"ok":false,"ms":6,"error":"El dibujo no refleja el cambio pedido en '[0].opcion': se pidió 'mas_cercano' y después de escribir tiene null. No se reintenta. antes={\"subensamblaje\":\"LaneSuperelevationAOR\",\"tipo\":\"desplazamiento\",\"parametro\":\"Width\",\"objetivos\":[\"eje:Eje Peralte - Borde izq\",\"eje:Eje 2\"],\"opcion\":\"mas_cercano\"} despues={\"subensamblaje\":\"LaneSuperelevationAOR\",\"tipo\":\"desplazamiento\",\"parametro\":\"Width\",\"objetivos\":[\"eje:Eje Peralte - Borde izq\"],\"opcion\":null} copia=C:\\Proyectos\\dibujos_prueba\\backups\\PRUEBA_125_20261130_104111_superficie.dwg","version":"1.25.0"}
{"tipo":"llamada","id":"20261130-104218-62e7ac","hora":"2026-11-30 10:43:18","herramienta":"ejecutar_comando","pedido":null,"args":{"comando":"(progn (entmake (append (list (cons 0 \"LWPOLYLINE\") (cons 100 \"AcDbEntity\") (cons 8 \"0\") (cons 100 \"AcDbPolyline\") (cons 90 57) (cons 70 0)) (list (cons 10 '(1269.9520 2022.1921)) (cons 10 '(1272.0772 2024.0990)) (cons 10 '(1275.4671 2027.4608)) (cons 10 '(1278.6403 2031.0278)) (cons 10 '(1281.5846 2034.7861)) (cons 10 '(1284.2884 2038.7209)) (cons 10 '(1286.7411 2042.8169)) (cons 10 '(1288.9332 2047.0581)) (cons 10 '(1290.8562 2051.4280)) (cons 10 '(1292.5024 2055.9094)) (cons 10 '(1293.8655 2060.4849)) (cons 10 '(1294.9402 2065.1366)) (cons 10 '(1295.7223 2069.8463)) (cons 10 '(1296.2086 2074.5957)) (cons 10 '(1296.3974 2079.3662)) (cons 10 '(1296.4000 2084.3363)) (cons 10 '(1296.4000 2089.3363)) (cons 10 '(1296.4000 2094.3363)) (cons 10
{"tipo":"llamada","id":"20261130-104355-ff4c19","hora":"2026-11-30 10:43:55","herramienta":"regiones","pedido":null,"args":{"accion":"borrar","corredor":"Corredor Peralte","region":"R02","confirmar":"R02"},"ok":false,"ms":19,"error":"El dibujo no refleja el cambio pedido en 'regiones': se pidió ['R01 [0-277] Ensamblaje 1 (3)', 'R02 [277-554] Ensamblaje 1 (3)', 'R03 [554-831.3274] Ensamblaje 1 (3)'] y después de escribir tiene ['R01 [0-277] Ensamblaje 1 (3)', 'R03 [554-831.3274] Ensamblaje 1 (3)']. No se reintenta. antes={\"linea_base\":\"Línea base 1\",\"n_regiones\":3,\"regiones\":[\"R01 [0-277] Ensamblaje 1 (3)\",\"R02 [277-554] Ensamblaje 1 (3)\",\"R03 [554-831.3274] Ensamblaje 1 (3)\"]} despues={\"linea_base\":\"Línea base 1\",\"n_regiones\":2,\"regiones\":[\"R01 [0-277] Ensamblaje 1 (3)\",\"R03 [554-831.3274] Ensamblaje 1 (3)\"]} copia=C:\\Proyectos\\dibujos_prueba\\backups\\PRU
{"tipo":"llamada","id":"20261130-104530-a7fce2","hora":"2026-11-30 10:45:30","herramienta":"aplicar_peralte","pedido":null,"args":{"alineamiento":"Eje Peralte","reemplazar":true,"confirmar_reemplazo":"Eje Peralte","simular":true},"ok":false,"ms":0,"error":"Falta el parámetro obligatorio 'curvas' (o solo_bombeo=true con 'bombeo' para un eje sin curvas).","version":"1.25.0"}
{"tipo":"llamada","id":"20261130-104848-a7d92e","hora":"2026-11-30 10:48:48","herramienta":"landxml","pedido":null,"args":{"accion":"importar","ruta":"C:/Proyectos/prueba/landxml_3_alineamientos.xml"},"ok":false,"ms":16,"error":"Requested value 'Miscellaneous' was not found.","version":"1.25.0"}
{"tipo":"llamada","id":"20261130-104111-b53da7","hora":"2026-11-30 10:41:11","herramienta":"superficie","pedido":null,"args":{"accion":"pegar","superficie":"Compuesta","origen":"Terreno"},"ok":true,"ms":24,"error":null,"version":"1.25.0"}
```

## Correcciones (validación)

Hechas el 30/11/2026 en la misma rama, **sin Civil 3D**: el plugin compila contra las DLL reales de Civil 3D 2027 sin
errores nuevos (las 2 advertencias CS0618 ya estaban) y pasan `dotnet test ArbaMcp.Pruebas` (895),
`CompilarSinCivil`, las pruebas del puente (461) y las del evaluador (21). Nada de esto está probado en Civil 3D. Los
valores de los enumerados se leyeron en `AeccDbMgd.dll` con `InspectC3D`. Hay un commit por grupo.

| Fallo | Causa | Cambio | Commit |
|---|---|---|---|
| F1 | En 2027 `AlignmentType` es `Centerline, Offset, CurbReturn, Utility, Rail`: **no existe `Miscellaneous`**, y `Enum.Parse` fallaba al escribir (la simulación no resolvía el tipo). | `LandXml.TiposAlineamientoPosibles`: «miscelaneo» → `Utility` y, si no, `Miscellaneous`. Se usa el primero que existe en el enumerado real, ya al simular. Si no hay ninguno, error con los valores reales. | 97be070 |
| F2 | El plugin 1.25 publica `bombeo` (solo_bombeo) y `norma_peralte.CAMPOS` también lo tenía. `campos_que_chocan` no salía vacío, el puente no ampliaba `aplicar_peralte` y pydantic descartaba `velocidad_diseno`. Las pruebas usaban una lista de parámetros vieja. | `bombeo` pasa a ser campo compartido (`CAMPOS_COMPARTIDOS`): no cuenta como choque y, solo, no activa la norma (solo_bombeo va directo al plugin). En el esquema queda el del plugin con el texto de la norma; con la norma se usa su valor absoluto, con aviso. Pruebas nuevas: `tests/parametros_plugin.py` lee del código C# los parámetros que publica el plugin, y `test_parametros_plugin.py` comprueba en `crear_alineamiento_desde_polilinea`, `aplicar_peralte` y `crear_bordes_calzada` que no hay choques y que se amplían. Sin la corrección fallan 4. `crear_alineamiento_desde_polilinea` y `crear_bordes_calzada` no tenían choques. | 506baa1 |
| F3 | La previsión de `renombrar` y `borrar` buscaba la región con `ReferenceEquals`, pero cada recorrido de `BaselineRegions` da objetos nuevos. | La región se reconoce por nombre y rango (`PlanRegiones.IndiceRegion`), también para el índice de `RemoveAt`. No hay más `ReferenceEquals` en el archivo; `ComprobarSolape` ya comparaba también el nombre. | b23877d |
| F4 | Al devolver a un solo objetivo, la previsión ponía la opción actual (`mas_cercano`) y Civil 3D la deja en `null`. | Con menos de 2 objetivos la opción no se prevé, como en `asignar_objetivos`. | b23877d |
| F5 | `radio` era obligatorio siempre. | Solo con algún PI intermedio (`Alineamiento.RadioParaPlan`); con dos vértices se puede omitir y `accion` dice «una recta, sin curvas». | 5b3309e |
| F6 | La línea de comandos no admite una expresión tan larga y no da error. | Si la expresión envuelta pasa de 2048 caracteres (`Comando.LimiteLineaLisp`, **por verificar**), error antes de enviarla con la longitud que cabe y cómo partirla. | 5b3309e |
| F7 | La excepción salió fuera de los pasos con nombre (no hay traza que diga dónde: puede ser al abrir la pieza, al leer sus puntos o al releerla en la simulación). | Todo el armado lleva el paso en curso y cualquier excepción sale con él y con la sugerencia de `generar_pkt` (`EnsamblajeCopia.MensajeFalloEnsamblaje`), también la relectura de la simulación. **No arregla LinkVertical**: solo dice dónde falla. | 7cedf8e |
| F8 | `PiezaOrigen` tomaba la primera pieza con ese nombre y `CopiaDePieza` no leía `grupo`. | `copiar_de` acepta `grupo`. Con dos piezas del mismo nombre y sin grupo, error que lo pide con los grupos. La descripción de `piezas` explica `copiar_de`. | 7cedf8e |
| F9 | `listar_peralte` da `TransitionRegionType` (`In`, `Out`) y `aplicar_peralte` escribe `SuperelevationAttainmentRegionType` (`BeginingAttainmentRegion`, `EndingAttainmentRegion`): son enumerados distintos. | `Peralte.RegionDeTransicion`: `In` → `BeginingAttainmentRegion`, `Out` → `EndingAttainmentRegion` (equivalencia **por verificar**). | 000e618 |
| F10 | `antes`/`despues` solo traían las curvas; el bombeo de los extremos estaba en `datos`. | `antes`, la previsión y `despues` traen `bombeo_extremos` («BeginAlignment.LeftOutLaneCrossSlope» → %, claves planas para que se comparen por valor). | 000e618 |
| F11 | `antes` ponía `existe_*: false` fijo. | Lee si existe cada borde. | 5b3309e |
| F12 | `"ParabolaSymmetric"` contiene «aSymmetric» y se buscaba «Asymmetric» sin distinguir mayúsculas. | Nombre exacto (`Rasante.CurvaQueSeRehace`: `Circular`, `ParabolaAsymmetric`). | 5b3309e |
| F13 | El plan renumeraba R01, R02... y `objetivos` contaba solo los del plan. | Un tramo con `region_vieja` y sin `nombre` conserva el de su región vieja (R03 sigue siendo R03). El plan trae `objetivos_copiados`. | b23877d |
| F14 | El texto de `accion` solo distinguía «a la derecha del eje» o «en el punto pedido». | `PerfilVista.TextoUbicacion`: «junto a las vistas de perfil del dibujo» o «a la derecha de la vista 'X'». | 5b3309e |

Documentación: filas de `CONTRATO.md` y sección «1.25.0, correcciones de la validación» en
`miembros_por_verificar_civil3d.md`. Versión sin cambio (1.25.0, sin merge).

### Pasos de `VALIDACION_125.md` que hay que repetir en Civil 3D

Con la rama reinstalada (`ArbaMcp\instalar.ps1` con Civil 3D cerrado), el **puente reiniciado** (F2 es del puente) y
una **copia del dibujo de prueba genérico** (`PRUEBA_125.dwg` o una copia nueva de `PRUEBA_1221.dwg`), nunca uno de
obra. `ping`: `"version": "1.25.0"`.

1. **Paso 2** (F4): asignar dos objetivos con `mas_cercano` y `deshacer_objetivos`. Debe dar `ok: true` (sin «se pidió
   'mas_cercano'») y `listar_objetivos`, un solo objetivo.
2. **Preparación y paso 4** (F3, F13):
   - `regiones renombrar` (`"region": "0"`, `"nombre": "R01"`) y `regiones borrar` R02 con `confirmar`: las dos con
     `ok: true` y `despues.regiones` sin R02.
   - `_.UNDO 1`: vuelven las tres regiones.
   - `rehacer` sin R02: `despues.nombres` = `["R01", "R03"]` y `datos.plan[].objetivos_copiados` mayor que 0.
3. **Paso 6** (F11): `crear_bordes_calzada` con `reemplazar: true`: `antes.existe_izquierdo` y `existe_derecho` en `true`.
4. **Paso 7** (F2, F9, F10), lo decisivo:
   - `aplicar_peralte` con `velocidad_diseno` y los datos del proyecto, `reemplazar: true` y `confirmar_reemplazo`
     (simular). Debe traer `propuesta_norma`, no «Falta el parámetro obligatorio 'curvas'».
   - Lo mismo con `"pis": [2]` (simular y real).
   - `curvas` a mano con `"region": "In"` y `"Out"` (copiadas de `listar_peralte`): se aceptan, y `listar_peralte`
     las devuelve con la misma región (si sale al revés, la equivalencia In/Out es la contraria: anotarlo).
   - `solo_bombeo` −2 en `Eje 2`: `cambios` incluye `bombeo_extremos`.
5. **Paso 8** (F5, F12):
   - `crear_alineamiento_desde_polilinea` con `"vertices": [[1000,1950],[1400,1950]]` **sin `radio`**: crea el eje.
   - `editar_rasante anadir_pvi` en una rasante de parábolas simétricas: sin el aviso «curvas circulares o asimétricas».
6. **Paso 9** (F1): `landxml importar` **sin `tipo_alineamiento`** (simular y real): `ok: true` y la previsión con
   `"tipo_alineamiento": "Utility"`. En Propiedades de alineación de `LX Borde 1`, el tipo: debe ser «Misceláneo»
   (anotar el texto literal).
7. **Paso 10** (F6):
   - Una expresión LISP de unos 1700 caracteres (por ejemplo `(list 1.2345 ...)`): debe terminar con su `valor`.
   - Una de unos 2100: error «demasiado larga» al momento, sin esperar 60 s.
   - Si la de 1700 se queda sin respuesta, el límite real es menor: anotarlo.
8. **Paso 11** (F7, F8):
   - `crear_ensamblaje` con `Subassembly.LinkVertical` (simular): el error dice el paso («falló al ...») y propone
     `generar_pkt` (copiar el mensaje literal).
   - `copiar_de` con el nombre repetido `LaneSuperelevationAOR` sin `grupo`: error que pide el grupo. Con
     `"grupo": "<el grupo izquierdo>"`: `copiado_de` es la pieza izquierda.
9. **Paso 12** (F14): `crear_perfil_terreno_y_vista` con `ubicacion: "vistas"` (simular): `accion` dice «junto a las
   vistas de perfil del dibujo».
10. **Paso 14**: tras `borrar` y `rehacer`, sin zoom, una sola entrada «Grupo de comandos» en el menú Deshacer, y
    `_.UNDO 1` los deshace enteros.
