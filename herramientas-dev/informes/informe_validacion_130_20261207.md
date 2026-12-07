# Informe de validación 1.30.0 (parte A), 06–07/12/2026

Guía: `herramientas-dev/VALIDACION_130.md`. Rama `tarea/1.26-replica-diseno` (PR #63), con `main` (1.28.0 y 1.29.0 ya
fusionadas). Civil 3D 2027 en la PC del dueño, plugin instalado con `ArbaMcp\instalar.ps1` con Civil 3D cerrado y el
puente reiniciado. `memoria-firma` en el commit `61fb12a` (dg2018 v1.4).

**Resultado de la parte A: pasa** (ver el final), con cuatro correcciones. E.15 queda para una persona y R.8 no aplica. La parte
B no se hizo: es un diseño de obra.

## Dibujos y datos de prueba (genéricos)

- `C:\Proyectos\prueba\puntos_prueba.csv` y `puntos_prueba_2.csv` (+1 m): un terreno sintético de 3976 puntos cada 10 m,
  con x de 950 a 1650 e y de 1850 a 2400. `dem_a.tif` y `dem_b.tif` (+1 m): el mismo terreno en un GeoTIFF float32 de
  141 × 111 celdas de 5 m. Lo genera un script propio; nada sale de un dibujo de obra.
- `prueba_130.dwg`, copia de `PRUEBA_110_VACIO.dwg` con el flujo vial hecho con el MCP:
  - `Terreno` (TIN desde `puntos_prueba.csv`);
  - `Eje 1` desde los vértices (1000,2000) (1300,2000) (1300,2300) (1600,2300), con R 100 en los dos PI y 814.1593 m;
  - el perfil de terreno y `Rasante 1` (PVI 0/100, 300/104 con L 100, 550/106.5 con L 100 y 814.1593/108);
  - `Ensamblaje vial` (BasicLane y DaylightGeneral a cada lado);
  - `Corredor 1` cada 10 m con `Terreno` de objetivo, sus superficies Top y Datum, 42 líneas de muestreo cada 20 m;
  - `Corredor 1 - Volumen`: corte 8693.5185, relleno 441.613 y neto 8251.9054.
- Copias de ese dibujo: `prueba_superficies.dwg` (sección S), `prueba_130_P.dwg` (P), `prueba_130_R.dwg` y
  `prueba_130_N.dwg`. Para E, `e130\prueba_clotoides.dwg` y `e130\prueba_clotoides_2.dwg`, copias del dibujo vacío.
- Un paso que «no deja entrada en Deshacer» se comprobó con una **línea testigo**: se dibuja una línea con
  `ejecutar_comando`, se hace la llamada y después `_.UNDO 1`. Si la línea desaparece, la llamada no dejó entrada.

## Pruebas de la regla 6 (sobre `996c3f6`)

| Prueba | Resultado |
|---|---|
| `dotnet test ArbaMcp.Pruebas` | 1064 correctas |
| `dotnet build herramientas-dev\CompilarSinCivil` | 0 errores |
| `dotnet build ArbaMcp\ArbaMcp.csproj` (DLL reales, con `instalar.ps1`) | 0 errores |
| `cd PuenteMcp; uv run --frozen pytest -q` | 617 correctas (sobre `8a720ad`; desde entonces `PuenteMcp` no cambió: `git diff 8a720ad` vacío) |
| `cd herramientas-dev\Evaluador; uv run --frozen pytest -q` | 21 correctas |

## Fallos encontrados y corregidos en la rama (commit `4f53f83`)

1. **`inventario_dibujo` dejaba una entrada en el menú Deshacer.**
   - Con `8a720ad`, en el paso I.3, el `_.UNDO 1` después del inventario B no devolvió la cota del PVI (siguió en
     104.01): deshizo la entrada del inventario, no la edición.
   - Con la línea testigo, cada sección por separado salía «sin entrada» salvo `lineas_muestreo`, y
     `listar_lineas_muestreo` sola también la dejaba.
   - Causa: `listar_lineas_muestreo` toma un bloqueo de escritura (`LockDocument()`) aunque solo lea. Fuera de un
     comando, ese bloqueo anota un «Grupo de comandos».
   - Corrección: sin `fuentes`, `listar_lineas_muestreo` va en contexto de aplicación (`EsLectura`) con bloqueo de
     lectura. Con `fuentes=true` sigue como antes (abre el grupo para escritura y deja entrada). `CONTRATO.md` está al día.
   - Probado con `4f53f83`: «sin entrada» con `inventario_dibujo` completo, con la sección `lineas_muestreo` y con
     `listar_lineas_muestreo`, que sigue leyendo bien (`Eje 1 - Muestreo`, 42 líneas, de 0 a 814.1593).
2. **`secciones` de `inventario_dibujo` no aceptaba una lista JSON en texto.**
   - Error con `8a720ad`, con `"secciones": "[\"ejes\"]"`, que es como manda el puente un parámetro `json`: «Secciones
     desconocidas: ["ejes"]. Válidas: ejes, ensamblajes, corredores, superficies, lineas_muestreo, intersecciones.».
   - Corrección: `Argumentos.Lista` lee también un arreglo JSON escrito como texto (prueba `ListaDesdeTextoConArregloJson`).
   - Probado con `4f53f83`: `"[\"ejes\",\"superficies\"]"` da `secciones: ["ejes","superficies"]`.
3. **`landxml importar` sin ningún eje importable respondía «mira 'avisos'», pero un error no trae `avisos`.**
   - Corrección: los avisos van dentro del mensaje del error.
   - Probado en E.14.

## Resultados por paso

### 0. Versión y herramientas: pasa
`ping` responde `"version": "1.30.0", "commit": "4f53f83"`. `tools/list` del puente da 79 herramientas y `GET /tools` del
plugin 71. Están `inventario_dibujo`, `polilinea` (plugin) y `comparar_inventarios` (puente).

### I. Inventario y comparación (con `4f53f83`)
- **I.1 ★ pasa.**
  - Respuesta: `formato: "arbamcp.inventario/1"`, las seis secciones y `errores: 0`.
  - `recuento`: `ejes` 1, `perfiles` 2, `superficies` 4, `superficies_volumen` 1, `regiones` 1 y `lineas_muestreo` 42.
  - El archivo existe. `Terreno.definicion` es `{"indice":0,"tipo":"archivo_puntos","clase":"SurfaceOperationAddPointFile","activa":true,"archivo":"puntos_prueba.csv",...}`.
  - El volumen coincide con `calcular_volumenes` (corte 8693.5185, relleno 441.613, neto 8251.9054).
  - `Rasante 1` trae 4 PVI en `lista_pvis` y el perfil de terreno 20 `muestras`.
  - Sin archivo nuevo en `backups\`, sin entrada en Deshacer (línea testigo) y una línea en `mcp_log.jsonl`:
    `{"tipo":"llamada","id":"20261207-100844-7c32d7",...,"herramienta":"inventario_dibujo",...,"ok":true,"ms":77,...}`.
- **I.2 ★ pasa.** `pasa: true`, todas las filas sin `distintos`, `faltan` ni `sobran`. `mcp_log.jsonl` no suma líneas
  (412 → 412).
- **I.3 ★ pasa** (con `8a720ad` no pasaba, ver el fallo 1).
  - `editar_rasante mover_pvi` 300 → 104.01, primero simulado y después real.
  - El inventario B comparado con A da `pasa: false`, con la fila `ejes` en `distintos: 1` y `diferencia_maxima: 0.01`.
  - La diferencia: `{"ruta":"perfiles[Rasante 1].lista_pvis[2].cota","referencia":104,"replica":104.01,"diferencia":0.01,"tolerancia":0.001,"categoria":"cota"}`.
  - Después **un** `_.UNDO 1`; el inventario C comparado con A da `pasa: true`.
  - Observación: en B también salen distintos `corredores` (`esta_desactualizado` false → true) y tres superficies (Top
    y Datum sin `puntos` ni `extension`, y el VOL desactualizado). Es lo esperable: al cambiar la rasante, el corredor
    queda desactualizado. La guía solo esperaba la fila `ejes`.
- **I.4 pasa.** «No existe el inventario 'C:\Proyectos\prueba\no_existe.json'. Créalo con inventario_dibujo
  (ruta_salida). No se llamó a Civil 3D.».

### S. Superficies (con `8a720ad`, en `prueba_superficies.dwg`): pasan todos

**S.1 ★ `operaciones`**
- `handle: "7345"`, `n_operaciones: 1` y `firma: "archivo_puntos"`.
- Operación 0: `archivo_puntos` (`SurfaceOperationAddPointFile`), con `ruta` `C:\Proyectos\prueba\puntos_prueba.csv`.
- 3976 `puntos`.
- Sin copia y sin entrada en Deshacer (línea testigo).

**S.2 `crear` y `dem` simulado**
- `crear`: `siguiente_paso` empieza por «Para un terreno desde un DEM (GeoTIFF de dron...), llama ahora a superficie
  accion=dem».
- `dem` simulado:
  - `antes`: `n_dem: 0`, `ultimo_dem: null`; `despues`: `n_dem: 1`, `ultimo_dem: "dem_a.tif"`.
  - `archivo.bytes: 62890` y el aviso «El número de puntos y la extensión solo se saben al construir la superficie».

**S.3 ★ `dem` real**
- `cambios`: `n_dem`, `ultimo_dem`, `extension` y `puntos` (null → 15651).
- Sin el aviso «no ganó puntos».
- `cota_superficie` en (1300, 2100): `Terreno` da 105.874 y `Terreno DEM` 105.9922.
- `_.UNDO 1` deja `n_operaciones: 0`; después se repitió la llamada.
- Observación sobre los datos de prueba, no sobre el plugin: la extensión sale con medio píxel menos (de 947.5 a
  1647.5). Civil 3D toma la esquina inferior izquierda de cada celda de este GeoTIFF sintético.

**S.4 errores de `dem`**
- (a) «No existe el archivo 'C:\Proyectos\prueba\no_existe.tif' en la PC de Civil 3D...».
- (b) «No existe la superficie 'Terreno X'. Un terreno nuevo desde un DEM son dos llamadas...».
- (c) «La superficie 'Corredor 1 - Volumen' es TinVolume: los archivos DEM se añaden a superficies TIN...».
- Ninguno deja archivo en `backups\` ni entrada en Deshacer.

**S.5 `dem` con `cota_nula`**: `mensaje` con «(cota nula -9999)», `n_dem` 0 → 1 y 15651 puntos.

**S.6 ★ `reemplazar_datos` por nombre**
- `cambios`: `ruta` y `archivo` (`dem_a.tif` → `dem_b.tif`).
- `datos`: `metodo: "nombre"`, `handle: "7560"` (el de `Terreno DEM`) y `mismo_objeto: true`.
- La cota pasa de 105.9922 a 106.9922. **`DEMFileName` se puede cambiar.**

**S.7 ★ `quitar_y_anadir`**
- Con `elevar` 0.5, la firma queda `dem, elevar`.
- La operación 0 se reemplaza por `dem_a.tif` (`metodo: "quitar_y_anadir"`, `mismo_objeto: true`), sin `firma` ni
  `handle` en `cambios`.
- Orden después: `0: dem dem_a.tif` y `1: elevar 0.5`. **`MoveUp` sube hacia el índice 0.**
- `_.UNDO 1` vuelve a `dem_b.tif` (cota 107.4922).

**S.8 `reemplazar_datos` en un archivo de puntos**
- `cambios`: `puntos_prueba.csv` → `puntos_prueba_2.csv`, `mismo_objeto: true`.
- La cota pasa de 105.874 a 106.874.
- Los taludes de `Corredor 1` siguen con `Terreno` (handle 7345).
- `_.UNDO 1` deja la cota en 105.874.

**S.9 ★ `elevar`**
- Simulación: `n_elevar` 0 → 1, `ultimo_delta` null → -0.08, y las cotas mínima y máxima −0.08
  (98.145 → 98.065 y 110.32 → 110.24).
- Real:
  - `mensaje: "Bajar la superficie 'Terreno' -0.08 m (TinSurface.RaiseSurface) y reconstruirla"`;
  - `cambios` con `cotas_desplazadas: true`;
  - `datos`: `delta: -0.08`, `tolerancia_cotas: 0.001`.
- La cota pasa de 105.874 a 105.794. La operación 1 es `elevar` (`SurfaceOperationRaise`) con `delta: -0.08`.
- Con `delta` 0: «'delta' debe ser distinto de 0 (positivo sube la superficie, negativo la baja).».

**S.10 ★ `activar_operacion`**
- Desactivar: `descripcion` de `1: elevar '-0.08'` a `1: elevar '-0.08' (desactivada)`, `activa` true → false, y la
  cota vuelve a 105.874.
- Activar: la cota vuelve a 105.794.
- Sin `activa`: «Falta el parámetro obligatorio 'activa': true para activar la operación, false para desactivarla.»,
  sin copia.

**S.11 ★ `quitar_operacion`**
- `n_operaciones` 2 → 1, `firma` de `archivo_puntos, elevar` a `archivo_puntos`, y
  `datos.quitada: "1: elevar '-0.08'"`.
- La cota vuelve a 105.874.
- En `Corredor 1 - Top`: «La operación 0 es la que une la superficie a su corredor
  (SurfaceOperationCreatedFromCorridor): no se quita...». Sus operaciones: `0: desde_corredor`.

**S.12 ★ `contorno` con `vertices`**
- `n_contornos` 0 → 1, con `contornos: ["Recorte prueba [Outer]"]`.
- `datos`: `vertices: 4` y `area: 30000`.
- Aviso «Se quitaron 1 vértices de 'vertices' repetidos o de cierre...», sin «No borres la polilínea».
- Cota dentro (1150, 2000): 102.226. Fuera: «El punto (1400, 2200) está fuera de la superficie 'Terreno'».
- Ninguna polilínea nueva (2 → 2).
- Los tres errores salen literales: excluyentes, alineados y menos de 3 puntos.
- Se deshizo con `_.UNDO 1`.

**S.13 ★ contorno en el VOL**
- `contorno` «Puente» de tipo `ocultar`: `contornos: ["Puente [Hide]"]`. El corte baja de 8693.5185 a 8451.7826 y el
  relleno queda igual.
- `operaciones`: `contorno` con `nombre: "Puente"` y `tipo_contorno: "Hide"`.
- `quitar_contorno`: `n_contornos` 1 → 0 y los volúmenes de antes.

### E. Ejes con clotoides y LandXML (con `8a720ad` salvo E.14)

**E.1 ★ simulación** (todos los valores, como en la guía):
- `longitud: 555.8015`, `tangente: 120.6391`, `progresiva_pc: 179.3609`, `progresiva_pt: 376.4406`,
  `radio_maximo: 279.765`, `deflexion_circular_grados: 67.0817`;
- espiral: `parametro_a: 63.2456`, `theta_grados: 11.4592`, `xs: 39.8403`, `ys: 2.6591`, `p: 0.6657`, `k: 19.9734`.

**E.2 ★ creación**
- `longitud: 555.8015`, `numero_curvas: 1`, `curvas_con_espirales: 1`.
- Curva: radio 100, longitud 197.0796, espirales de 40 y 40.
- Sin avisos, con copia en `backups\`.

**E.3 ★ relectura con `listar_pis`**
- Radio 100, `longitud_curva: 117.0796`, `deflexion_grados: 67.0817` y `deflexion_total_grados: 90`.
- PC y PT en 219.3609 y 336.4406.
- Espiral de entrada 179.3609–219.3609 y de salida 336.4406–376.4406, las dos con L 40 y A 63.2456.
- El LandXML de E.11 dice `spiType="clothoid"`.

**E.4 `parametro_a`**: 556.0397 m, espirales de 36 m, A 60 y T 118.52.

**E.5 ★ espirales asimétricas**
- `tangente` 125.3227 y `tangente_salida` 116.0281; PC y PT en 174.6773 y 371.7569; 555.7288 m.
- Entrada de 50 m (A 70.7107) y salida de 30 m (A 54.7723), en ese orden.

**E.6 ★ espiral de un solo lado**
- `ok: true`, T 100.6657, `tangente_salida` 119.9734 y 556.4406 m.
- `listar_pis` solo trae la espiral de salida, de 40 m. **`AddFreeSCS` acepta una espiral de 0.**

**E.7 curva que no cabe**
- El aviso sale literal y `radio_maximo` es 279.765.
- `numero_curvas` no aparece en `despues`, porque `despues` solo trae lo que cambió (0 → 0).

**E.8 errores**
- «Indica solo uno: 'longitud_espiral' ... o 'parametro_a' ...». No crea `Eje 6` ni hace copia.
- Observación sobre la guía: con L 60 y R 50 las espirales giran 68.75°, así que **sí** queda arco (21.2451°) y la
  curva se crea. Con L 80 sale «... giran θs1 + θs2 = 91.673° ... no queda arco circular (Δc = -1.673°)».

**E.9 ★ `reemplazar` con clotoides**
- Simulación: radio 120 y espirales de 30. Los `pis` vienen en `despues`, no en `datos`.
- Real: `listar_pis` da radio 120 con espirales de 30.
- `_.UNDO 1` vuelve a radio 100 con espirales de 40.

**E.10 ★ exportar simulado**
- `metodo: "api"` y `bytes_previstos: 5003`.
- `Eje 1`, `Eje 2` y `Eje 3` traen `{"Line":2,"Spiral":2,"Curve":1}`; `Eje 4`, `{"Line":2,"Curve":1,"Spiral":1}`.
- No se crea el archivo.

**E.11 ★ exportar real**
- `existe: true`, `bytes: 5003`, `superficies_exportadas: 0`, sin copia y sin entrada en Deshacer.
- Cabecera: `<LandXML version="1.2" ...>` y `<Metric ... linearUnit="meter" ...>`.
- `Eje 2` (`length="556.03972656"`) lleva:
  - `<Spiral length="36" radiusStart="INF" radiusEnd="100" rot="ccw" spiType="clothoid">`;
  - `<Curve rot="ccw" crvType="arc" radius="100" ...>`;
  - y la espiral de salida.
- Al repetir: «Ya existe el archivo ... Pasa sobrescribir=true ...».

**E.12 exportar con perfiles**: `<ProfAlign name="Rasante 1">` con `<PVI>0 100</PVI>`,
`<ParaCurve length="80">250 105</ParaCurve>` y `<PVI>556 102</PVI>`; `perfiles: [{"nombre":"Rasante 1","pvis":3}]`.

**E.13 ★ importar con espirales (ida y vuelta)**
- Simulación: T 118.52, espirales de 36, `longitud_calculada: 556.0397` y
  `como_se_crea: "PI + radio + espirales (AddFixedLine PI a PI y AddFreeSCS/AddFreeCurve)"`.
- Real: `longitud` = `longitud_archivo` = 556.0397, `curvas_y_pis_coinciden: true` y `perfiles: ["Rasante 1"]`.
- `listar_pis` sale igual que en el dibujo de origen. `_.UNDO 1` quita el eje.

**E.14 importar lo que no se puede: pasa con `4f53f83`**. Con `8a720ad` el error no traía los avisos (fallo 3).
- Curvas compuestas: «No queda ningún alineamiento que importar (mira 'avisos'). Avisos: 'Eje D' no se importa: en
  el PI 1 (Spiral–Curve–Curve–Spiral): curvas compuestas o inversas sin recta entre ellas. ...».
- Espiral bloss: «... 'Eje B' no se importa: en el PI 1 (Spiral–Curve–Spiral): la espiral es de tipo 'bloss' y solo se
  importan clotoides (clothoid). ...».
- Un LandXML con dos `Curve` seguidas pero **sin** espirales se importa por el camino anterior, sin aviso.

**E.15 no hecho**: abre el cuadro modal de `LANDXMLOUT` y hace falta una persona para cerrarlo.

### P. Polilíneas (con `8a720ad`, en `prueba_130_P.dwg`)

Peralte previo: `aplicar_peralte` del puente con 40 km/h y los datos del proyecto puestos para la prueba (tercera
clase, ondulado, pavimentada, rural, peralte máximo 8 %). Resultado: 2 curvas con 16 progresivas críticas.

**P.1 ★ pasa**
- Simulación: `tipo: "2d"`, `n_vertices: 4`, `cerrada: true`, `longitud: 300` y el aviso del vértice repetido, sin
  copia.
- Real: `handle: "7560"`; `LIST` vía LISP da `("LWPOLYLINE" "Contornos" 1 4)`.
- Observación: `capa` sale en `datos`, no en `despues`.

**P.2 pasa**: `tipo: "3d"`, `longitud: 200.5237` y capa `MCP_POLILINEAS`; `POLYLINE` con z 100, 102 y 101.

**P.3 ★ pasa**
- 41 vértices; `calculo.progresivas: 41`.
- El vértice de pk 100 está en (1100, 2012, 101.507), y `cota_superficie` en ese punto da 101.5066.

**P.4 ★ pasa**
- `segmento: "LeftOutLaneCrossSlope"`, `progresivas_criticas_en_rango: 16` y `comprobacion_peralte.diferencia_maxima: 0`.
- Comprobación a mano en el pk 362.5, en transición: rasante 104.625 y pendiente −3.566 %, así que z esperada
  104.3255; el vértice da 104.3255.

**P.5 pasa**: en los pk 105.2 y 230 hay vértice, con z = rasante − 0.072 (101.3307 y 102.9947).

**P.6 pasa**: 11 vértices, todas las z en 100 y longitud 100.

**P.7 ★ pasa**
- Sin `omitir_sin_cota`: «46 vértice(s) sin cota (fuera de la superficie 'Terreno'), en 0+000.000, ... y 36 más. No se
  crea nada. ...». Sin copia ni entrada en Deshacer (línea testigo).
- Con `omitir_sin_cota`: el aviso «Se omitieron 46 vértice(s)...» y 35 vértices.

Las secciones P (desde P.8), R y N se hicieron el 07/12/2026 con el plugin corregido (`4f53f83` y la corrección de R.2,
`996c3f6`), en copias nuevas del dibujo (Civil 3D se había cerrado sin guardar).

**P.8 ★ pasa**
- `BasicLane` no tiene objetivos de ancho ni de elevación, así que se usó `Ensamblaje transicion` con
  `BasicLaneTransition` y `TransitionType` = `MoveToOffsetHA` (4). Con el valor por defecto, `HoldOriginalPosition`,
  el carril no sigue los objetivos.
- `asignar_objetivos` con la polilínea de P.4 (handle `7560`) como objetivo de desplazamiento y de elevación: «4
  asignaciones aplicadas, 0 fallidas (de 4)».
- `listar_objetivos` da `{"tipo":"polilinea","nombre":"7560","handle":"7560"}` en los dos.
- Tras `reconstruir_corredor`, `seccion_corredor` pone el borde del carril izquierdo (ETW) a −8.4 con la cota de la
  polilínea:

  | pk | Cota (eje + relativa) | Cota de la polilínea |
  |---|---|---|
  | 100 | 101.3333 − 0.21 = 101.1233 | 101.1233 |
  | 360 | 104.6 − 0.3404 = 104.2596 | 104.2596 |
  | 450 | 105.5 + 0.2724 = 105.7724 | 105.7724 |

**P.9 pasa**
- `rotura` con la polilínea 3D: `n_lineas_rotura` 0 → 1.
- `contorno` con `poligono` = el rectángulo de P.1 y tipo `ocultar`: `n_contornos` 0 → 1 (`Explanación1 [Hide]`).
- La cota dentro del rectángulo da «fuera de la superficie»; fuera, 102.062.
- Se deshicieron las dos con dos `_.UNDO 1`.

**P.10 ★ pasa**: la polilínea de P.6 existe, y tras un `_.UNDO 1` `handent` ya no la encuentra.

**P.11 pasa**
- «'paso' es 0.05 m; el mínimo es 0.1 m.».
- «El nombre de la capa 'A*B' lleva '*', que AutoCAD no admite (<>/\":;?*|,=`).».
- En un eje sin peralte (`Eje 2` con `Rasante 2`): «El eje 'Eje 2' no tiene peralte (solo las progresivas de contorno o
  curvas vacías). Míralo con listar_peralte; aplícalo con aplicar_peralte o usa pendiente_transversal.».
- Ninguno deja copia ni entrada en Deshacer (línea testigo).

### R. Rasante en el mismo objeto (en `prueba_130_R.dwg`)

**R.0 (preparación)**
- `Rasante objetivo` con PVI 0/99.8, 400/109.8 (L 120) y 814.1593/104.8, y el `Ensamblaje transicion` con
  `TransitionType` 3.
- `asignar_objetivos` necesita `linea_base` en cada asignación, aunque la guía no la pone: sin ella responde
  «asignaciones[0]: Falta el parámetro obligatorio 'linea_base'.».
- H = `755F`.

**R.1 ★ pasa**
- `accion`: «Reescribir en el mismo objeto (handle 755F, tipo FG) el perfil 'Rasante objetivo' del eje 'Eje 1'
  (reemplazar): vaciar sus 3 entidades con ProfileEntityCollection.Clear y poner 4 PVI y 2 curvas verticales (parábola
  simétrica), de 0 a 814.1593».
- `numero_pvis` 3 → 4, con el aviso «El perfil es objetivo en los corredores Corredor 1: como se reescribe en el mismo
  objeto...».
- Sin copia nueva.

**R.2 ★ pasa con la corrección**
- Con `4f53f83` fallaba: «No se pudo añadir el PVI 1 (progresiva 0): Value does not fall within the expected range..
  Nada queda escrito.». Con `metodo` = `remove_at`, lo mismo.
- Diagnóstico con `ejecutar_codigo` simulado. Después de `Clear`, el perfil queda vacío (0 entidades y 0 PVI), pero:
  - `AddPVI(0)` falla y `AddPVI(10)` funciona;
  - `AddFixedTangent((0, 99.8), (400, 110))` funciona;
  - y después `AddPVI(600)`, `AddPVI(814.159)` y dos parábolas dan 4 PVI, 3 tangentes y 2 curvas con las cotas
    pedidas.
- Corrección (`996c3f6`): en un perfil vaciado, el primer tramo va con `AddFixedTangent` y el resto con `AddPVI`.
  `crear_rasante` no cambia.
- Resultado:
  - `datos`: `mismo_objeto: true`, `handle_antes` = `handle_despues` = `755F`, `tipo` y `tipo_despues` `FG`,
    `vaciado: "ProfileEntityCollection.Clear"`, `entidades_quitadas: 3`;
  - `objetivo_en_antes` y `objetivo_en_despues`: `["Corredor 1"]`;
  - `siguiente_paso: "reconstruir_corredor en Corredor 1"`; `numero_pvis: 4` y `numero_curvas: 2`.
- Línea de `mcp_log.jsonl`:
  `{"tipo":"llamada","id":"20261207-112235-c209af",...,"herramienta":"editar_rasante",...,"ok":true,"ms":128,"error":null,"version":"1.30.0"}`.

**R.3 ★ pasa**
- `listar_pvis`: 0/99.8, 400/110 (L 120, `ParabolaSymmetric`), 600/107.5 (L 80) y 814.1593/104.8.
- `listar_objetivos`: el carril sigue con `Rasante objetivo (Eje 1)` y handle `755F`.
- `listar_perfiles`: un solo `Rasante objetivo`.
- `reconstruir_corredor`: `ok` y `esta_desactualizado: false`.

**R.4 ★ pasa**
- Como R.3 termina con `reconstruir_corredor`, el primer `_.UNDO 1` deshace la reconstrucción (siguen 4 PVI).
- El segundo vuelve a los 3 PVI de R.0 (0/99.8, 400/109.8 y 814.1593/104.8), con el objetivo aún en `755F`.
- **`Clear` se deshace con un `_.UNDO 1`.**

**R.5 pasa**: con `remove_at`, `vaciado: "ProfileEntityCollection.Remove/RemoveAt"`, sin `+ ProfilePVICollection.RemoveAt`
(no quedaron PVI), handle `755F` y 4 PVI. `_.UNDO 1` vuelve a 3 PVI.

**R.6 pasa**: el aviso «La rasante es objetivo (de elevación) en los corredores Corredor 1: la nueva es otro objeto y esos
objetivos se pierden. Repite con mismo_objeto: true...».

**R.7 pasa**, los tres errores literales, sin copia:
- (a) «'mismo_objeto' solo vale con las acciones que calculan una lista de PVI nueva...».
- (b) «'metodo' solo vale con mismo_objeto: true...».
- (c) ★ «El perfil 'Terreno - Terreno' es de terreno (tipo EG)...».

**R.8 no aplica**: el dibujo de prueba no tiene intersección ni glorieta. Queda por saber si `Clear` vacía un perfil de
bordillo de retorno.

### N. Reemplazar una pieza de ensamblaje (en `prueba_130_N.dwg` y `prueba_130_N2.dwg`)

**N.1 pasa**
- `Subassembly.BasicCurb`: AttachmentPoint, Width, Depth, DepthBelow, BackHeight, Deflection y TopApplyDeflection.
- `Subassembly.BasicCurbAndGutter`: InsertionPoint, GutterWidth, GutterSlope, CurbHeight, CurbWidth y CurbDepth.
- **Ninguna clave común.**

**N.2 pasa**: `berma_d` engancha en `Ensamblaje 1 - bordillo_d`, y `Ensamblaje 1` se usa en `Corredor 1`.

**N.3 ★ pasa**
- «El ensamblaje 'Ensamblaje 2' no tiene la pieza 'Ensamblaje 2 - no_existe'. Sus piezas: Ensamblaje 2 - carril_d
  (Subassembly.BasicLane, derecha, grupo 'Derecha'); Ensamblaje 2 - bordillo_d (Subassembly.BasicCurb, derecha, grupo
  'Derecha'). No se cambió nada. Usa listar_ensamblajes.».
- Con `todos`: «Ningún ensamblaje del dibujo tiene piezas de la clase 'Subassembly.NoExiste'. Piezas por ensamblaje:
  ...».
- Sin copia ni entrada en Deshacer; una línea con `"ok":false`.

**N.4 ★ pasa**
- `antes` y `despues` con las tres posiciones, como en la guía: `Ensamblaje 1 - BasicCurbAndGutter`,
  `..._i` y `Ensamblaje 2 - BasicCurbAndGutter`.
- Cada reemplazo: `orden: 2`, `engancha_en` el carril de su lado y `piezas_enganchadas: ["Ensamblaje 1 - berma_d"]`
  en el de `bordillo_d`.
- `parametros_copiados: {}`: no hay claves comunes; todo va a `por_defecto` y `perdidos`.
- `ajustes_tras_reemplazar` vacío; `pieza_vieja.borrada_del_dibujo: true`.
- Después, `listar_ensamblajes` **sin ningún cambio**: `ReplaceSubassembly` se descarta al abortar.
- Observación: `corredores_afectados` no está en `datos`; el corredor afectado lo dice el aviso «Los ensamblajes
  cambiados los usan 1 región(es) de corredor (Corredor 1 / Región 1)...».

**N.5 ★ pasa**: `cambios` con las tres posiciones y la copia en `backups\`. Con la línea testigo, el reemplazo deja **una**
entrada en Deshacer.

**N.6 ★ pasa**
- `Ensamblaje 1`: `carril_d`, `BasicCurbAndGutter` (derecha, en `carril_d`), `berma_d` (en `BasicCurbAndGutter`),
  `carril_i` y `BasicCurbAndGutter_i` (izquierda).
- `Ensamblaje 2`: `carril_d` y `BasicCurbAndGutter`. Ningún `bordillo_*`.

**N.7 pasa**
- `estado_corredor` desactualizado; `reconstruir_corredor` lo deja al día.
- `seccion_corredor` (pk 100): la pieza nueva trae `Back_Curb`, `Flange`, `Flowline_Gutter` y `Top_Curb`.

**N.8 ★ pasa**
- En la secuencia completa N.2 → N.7 (07/12/2026, copia limpia `prueba_130_N2.dwg`): el primer `_.UNDO 1` deshace la
  reconstrucción de N.7 y el segundo, el reemplazo.
- Vuelven `bordillo_d` y `bordillo_i`, con `berma_d` enganchada en `bordillo_d`, y ninguna `BasicCurbAndGutter`.
- Un primer intento el 07/12 no cuadró. Mientras tanto se abrió en Civil 3D otro dibujo y varias llamadas
  respondieron «No hay ningún dibujo abierto». En la copia limpia cuadra.

**N.9 pasa**
- En `pieza_nueva`: `parametros_pedidos: {"GutterWidth":0.5}`, `parametros_copiados: {}` y `por_defecto` con el resto.
- Sin claves comunes, ningún `perdido` lleva «conservar_parametros=false».
- Con una clave que no existe: «Ensamblaje 'Ensamblaje 2', pieza 'Ensamblaje 2 - bordillo_d': Pieza nueva: La pieza no
  tiene el parámetro 'NoExiste'. Parámetros (clave (nombre visible)): CurbDepth (317), ...».

**N.10 ★ pasa**
- `generar_pkt` de `BordilloA.pkt` y `BordilloB.pkt`; `Ensamblaje 3` con `bordillo_d` desde `BordilloA.pkt`
  (`Alto` 0.18).
- `reemplazar_pieza` con `pkt_actual: "BordilloA.pkt"`: `parametros_copiados: {"Alto":0.18,"Ancho":0.15}`,
  `por_defecto: {"Bisel":0.02}`, `perdidos` vacío y `no_coincide` vacío.
- Real: `listar_ensamblajes` da `Ensamblaje 3 - BordilloPruebaB` (`Subassembly.BordilloPruebaB`) con `Alto` 0.18,
  `Ancho` 0.15 y `Bisel` 0.02. La búsqueda por PKT encontró la pieza.

## Lo que la parte A deja por saber de la API

- `DEMFileName` **se puede cambiar** (S.6).
- `MoveUp` **sube hacia el índice 0** (S.7).
- `AddFreeSCS` **acepta una espiral de 0** (solo de salida, E.6).
- `Clear()` vacía una rasante FG y se deshace con `_.UNDO 1`. Después, `AddPVI` en la progresiva inicial falla, y por
  eso se usa `AddFixedTangent` (R.2). En un bordillo de retorno, sin probar (R.8 no aplica).
- `ReplaceSubassembly` borra la pieza vieja del dibujo (`borrada_del_dibujo: true`) y se descarta al abortar la
  transacción (N.4).
- `ProjectOrAssemblyName` permite buscar por PKT (N.10).

## Pendiente

- **E.15** (`landxml` con `metodo = cuadro`): necesita a una persona para el cuadro de diálogo modal.
- **R.8**: no aplica en este dibujo.
- **Parte B** (réplica de un diseño de referencia): no se hizo, porque usa un diseño de obra y la tarea pide probar solo
  en copias de dibujos de prueba genéricos. Queda para el dueño.

## Resultado de la parte A

**Pasa**: todos los pasos ★ pasan con las cuatro correcciones de esta validación:
1. `listar_lineas_muestreo` y el inventario sin entrada en Deshacer;
2. la lista JSON en texto en `secciones`;
3. los avisos en el error de `landxml importar`;
4. la primera tangente al reescribir una rasante en el mismo objeto.

Quedan sin hacer E.15 (por el cuadro de diálogo) y R.8 (no aplica en este dibujo).