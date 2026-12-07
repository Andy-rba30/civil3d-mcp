# Informe de validación 1.28.0 (06/12/2026)

Guía: `herramientas-dev/VALIDACION_128.md`. Rama `tarea/10-optimizacion-geometrica` (PR #61).

- **Resultado: PASA**, con dos correcciones del puente hechas en la misma rama durante la validación (pasos 6 y 11l) y
  una tercera antes de instalar (pruebas de tiempo, paso previo). Los pasos decisivos (1, 2, 4, 5, 7, 8, 10 y 11) pasan
  con el código final.
- Plugin instalado: `ping` → `{"plugin": "ArbaMcp", "version": "1.28.0", "commit": "9e9daff", "compilado": "2026-12-06
  18:40:52", "puerto": 8765, ...}`. El plugin no cambió después; las correcciones del paso 6 y 11l son del puente
  (commit `52e9fcb`), que se reinició para cargarlas.
- `memoria-firma`: actualizada con `git pull` de `a9e5d6d` a `61fb12a` (trae `dg2018.sqlite` v1.4).
- Dibujo: copia de un dibujo de prueba vacío en una carpeta de prueba (`prueba_128.dwg`), con un terreno **sintético**
  de 2 × 1 km (`Terreno`, 5151 puntos, cotas 97 a 145 m, una loma y una vaguada) y otro de 5,9 km (`Terreno largo`).
  Ejes creados con vértices: `Eje 1` (1838,02 m), `Eje 2` (1652,84 m), `Ruta 1` (1987,17 m, R 250) y `Eje largo`
  (5855,25 m, R 600). Ningún dato de obra.
- El MCP `civil3d` no estaba cargado en la sesión de Claude Code: las llamadas se hicieron con un cliente MCP propio
  contra el mismo puente (`127.0.0.1:8001/mcp`), con las mismas herramientas y parámetros que usa el agente.
- Token: `<oculto>` (no aparece en ninguna salida copiada).

## Pruebas de la regla 6 (con el código final, commit `52e9fcb`)

| Prueba | Resultado |
|---|---|
| `dotnet test ArbaMcp.Pruebas` | 918 de 918 |
| `cd PuenteMcp; uv lock --check; uv run --frozen pytest -q` | 573 passed (571 + 2 nuevas) |
| `dotnet build herramientas-dev\CompilarSinCivil` | 0 errores |
| `cd herramientas-dev\Evaluador; uv lock --check; uv run --frozen pytest -q` | 21 passed |
| `ArbaMcp` contra las DLL reales de Civil 3D 2027 (Release) | 0 errores |

## Correcciones hechas en la rama

1. **Antes de instalar** (`9e9daff`, `optimizacion_rasante.py`, `buscar`): con la CPU de esta PC, dos pruebas de tiempo
   del puente fallaban siempre (n3: «no dio tiempo» a los 4,1 s de 5; i2: error con 0,4 s). La etapa 1 de la búsqueda
   reservaba un 40 % del tiempo para afinar aunque todavía no hubiera ninguna rasante que afinar. Ahora, sin rasante,
   usa todo el tiempo. No se tocó ninguna prueba.
2. **Paso 6** (`52e9fcb`, `optimizacion.py` y `optimizacion_rasante.py`): con `"pendiente_maxima": 4`, la alternativa
   `cumple` salía con `pendiente_max_pct: 5.068` y `resumen_norma` con 0 «No cumple»: la búsqueda usaba el 4 %, pero la
   verificación final de cada alternativa comparaba con el 7 % de la norma. Ahora la fila «Pendiente máxima» compara con
   la del usuario (con su nota) y, repetido el paso, `cumple` sale con 3,504 %.
3. **Paso 11l** (`52e9fcb`, `norma.py`, `texto_referencia`): con dos controles de cota exacta, la respuesta era
   `"error": "Error interno: AttributeError: 'str' object has no attribute 'get'"`. La fila «Cota pedida por el usuario»
   trae la referencia en texto («control del usuario») y la tabla la trataba como un diccionario. Ahora acepta el texto.
4. Dos pruebas nuevas en `PuenteMcp/tests/test_optimizacion.py`: `test_un_control_incumplido_no_rompe_la_tabla` y
   `test_la_pendiente_del_usuario_cuenta_en_la_verificacion`.

## Pasos

**0. `ping` y herramientas.** `"version": "1.28.0"`. `tools/list` del puente: aparece `optimizar_geometria`; hay **75**
herramientas, no 74: la guía no cuenta `red_tuberias`, que llegó con la 1.27.0 desde `main`. Solo es la cuenta de la
guía.

**1. (DECISIVO) Un punto. PASA.** `cota_superficie {"superficie": "Terreno", "x": 10800, "y": 20500}` →
`{"superficie": "Terreno", "x": 10800, "y": 20500, "cota": 145, ...}`. Fuera: `{"ok": false, "error": "Error de Civil
3D: InvalidOperationException: El punto (9000, 20500) está fuera de la superficie 'Terreno': Point Outside Surface."}`.

**2. (DECISIVO) Malla. PASA.** `xmin 10200, ymin 20200, xmax 10700, ymax 20500, paso 10` → `modo: "malla"`, `nx: 51`,
`ny: 31`, `n: 1581`, `fuera: 0`. Fila 0, columna 0: 103,267, igual que `cota_superficie` en (10200, 20200) = 103.267.
Fila 10, columna 20: 105,099, igual que en (10400, 20300) = 105.099. Una malla que sale del terreno (paso 50) da
`n: 63`, `fuera: 38`, sin error. Malla de 500 × 500 con paso 2: `n: 250000`, `fuera: 0`, **`ms_lectura: 31`**, y `ping`
responde justo después. Con 501 × 501: `"error": "Error de Civil 3D: ArgumentException: La malla tiene 251001 nodos
(501 × 501), más de 250000: sube 'paso' o divide la zona."`.

**3. Puntos y eje. PASA.** `puntos [[10800, 20500], [11500, 20400], [9000, 20000]]` → `"cotas": [145, 97.647, null]`,
`"fuera": 1`. Con `alineamiento: "Eje 1", paso: 50, desplazamientos: [-10, 0, 10]`: `n: 114`, `fuera: 0`, filas cada
50 m más la final. En la pk 300, la cota a −10 es 104,5941, igual que `cota_superficie` en el punto de `pk_a_punto`
con `desplazamiento: -10` (x 10399.1263, y 20374.9688, cota 104.5941).

**4. (DECISIVO) Rasante optimizada. PASA.** `optimizar_geometria {"modo": "rasante", "superficie": "Terreno",
"alineamiento": "Eje 1", velocidad 60, Segunda Clase, Ondulado, rural}` → `ok: true`, `ms_puente: 9338`,
`tramo: {"desde": 0, "hasta": 1838.021, "paso": 19.9785, "estaciones": 93}`, `lecturas: {"listar_pis":
["20261206-185005-6e4261"], "cota_superficie": ["20261206-185005-d5f8b1"]}`. `cumple`: `pendiente_max_pct: 6.507` (≤ 7),
`movimiento_tierras: {"corte_m3": 41731.2, "relleno_m3": 28840.7, "balance_m3": 12890.5}`, `resumen_norma: {"Cumple":
130, "No cumple": 0, "Aviso": 36}`. `con_incumplimientos`: 10,672 %, `comparacion.ahorro_pct: 49.7`, con «Pendiente
máxima» (T303.01). Ni entrada de Deshacer ni copia (paso 12).

**5. (DECISIVO) Crear y verificar. PASA.** `crear_rasante` (simulada y luego real) con `nombre: "Rasante optimizada"`:
`"mensaje": "Crear la rasante 'Rasante optimizada' (perfil de diseño FG) del alineamiento 'Eje 1' con 45 PVI y 41
curvas verticales (parábola simétrica), de 0 a 1838.021"`, sin ningún aviso «queda como quiebre».
`verificar_norma` → `"resumen": {"Cumple": 129, "No cumple": 0, "Aviso": 35}`: la diferencia con la propuesta (130 y
36) son las dos filas de adelantamiento que `verificar_norma` no tiene (T205.04 «Cumple» y T205.05 «Aviso»: tramo de
menos de 5 km). Un `_.UNDO 1` la quitó (`Eje 1` vuelve a `perfiles: []`).

**6. Controles y alternativa con incumplimientos. PASA tras la corrección 2.**
- Terreno en la vaguada, pk 1440: 97,7388. Control `{"pk": 1440, "cota_min": 101.739}` (terreno + 4): `ok: true`,
  `cumple_todo: true`. Repetido con `cota_min` 105.739 (terreno + 8) y creada (`Rasante control`): pasa a **105,7846**
  en la pk 1440 (`pk_a_punto` con `perfil`), por encima de la cota pedida.
- `"pendiente_maxima": 4`: antes de corregir, `cumple` con `pendiente_max_pct: 5.068` y 0 «No cumple» (ver arriba).
  Corregido: `cumple` 3,504 %, `resumen_norma: {"Cumple": 32, "No cumple": 0, "Aviso": 1}`, aviso «Pendiente máxima del
  usuario: 4 % (la de la norma es 7 %, T303.01 ...)»; no se ofrece la otra (ahorra 5,3 %).
- Con `pendiente_maxima` 3: `con_incumplimientos` con `ahorro_pct: 17.8` e `incumplimientos_nuevos` con «Pendiente
  máxima» 4,505 % frente a 3 (T303.01). Con 2,5: `ahorro_pct: 16.6`, «Pendiente máxima» 3,18 frente a 2,5. **No se
  aplicó** ninguna.

**7. (DECISIVO) Eje desde una ruta. PASA.** `{"modo": "planta", "ruta_alineamiento": "Ruta 1", "desvio_max_m": 20,
"esfuerzo": "rapido", ...}` → `ok: true`, **`ms_puente: 16870`**, **`malla.paso: 7.0`** (281 × 116), `cumple`:
`radios_por_pi: [330, 330]`, `longitud_m: 1985.76`, `desvio_medio_m: 0.71`, `desvio_max_real_m: 3.32` (≤ 20),
`resumen_norma_planta: {"Cumple": 11, "Aviso": 2}`, `resumen_norma_rasante: {"Cumple": 42, "Aviso": 6}`, y en
`no_comprobado` las dos visibilidades en planta. `lecturas`: `extension_superficie` (1), `cota_superficie` (6: la malla,
la ruta con `alineamiento` y una con `puntos` por candidato).

**8. (DECISIVO) Crear el eje propuesto. PASA.** Simulación y real con los radios de la propuesta (330 y 330):
`longitud 1985.7565` (propuesta 1985,76), 0 «No cumple». Después `crear_perfil_terreno_y_vista` y `crear_rasante`
(16 PVI, 11 curvas, **de 0 a 1985.757**; aviso «PVI 16: la progresiva 1985.757 se ajusta al final del eje»).
Separación medida entre `Eje optimizado` y `Ruta 1` (los dos muestreados cada 1 m con `cota_superficie`): **máxima
3,325 m y media 0,721 m**, frente a 3,32 y 0,71 de la respuesta. Tres `_.UNDO 1` quitaron, uno a uno, la rasante, el
perfil con su vista y el eje.

**9. Eje desde puntos de paso. PASA.** Entre (10450, 20500) y (11150, 20500), con la loma en medio: `ok: true`,
`ms_puente: 5767`, un PI (R 330), `cumple_todo: true`. Con un punto intermedio en (10800, 20300): el eje creado pasa a
25,54 m y la respuesta lo dice con el incumplimiento `"Distancia al punto de paso obligado"`, `"valor": 25.54,
"exigido": 5.0`. Con `despeje_lateral_m: 6`: desaparece «Visibilidad de adelantamiento en planta» de `no_comprobado`
y sigue la de parada.

**10. (DECISIVO) Vehículo desde el tráfico. PASA.** Todas simulaciones:

| Tráfico | Vehículo | L (m) | Detalle |
|---|---|---|---|
| Auto 700, Pick Up 150, B2 30, C2 80, C3 25, 3S3 9 | B2 | 10.55 | `imda` 994, `umbral_vehiculos_dia` 9.94; 3S3 no llega; C2 `equivale_a` C2, L 8.8 |
| lo mismo con `umbral_pct` 0.5 | T2S1 | 13.865 | aviso: el 3S3 es el T3S3 de la T202.01, se toma el T2S1; «El RNV admite el T3S3 hasta 22,00 m» |
| `umbral_pct` 0.5 y `separaciones_por_tipo {"3S3": [5.6, 12.1]}` | T2S1 | 13.333 | `l_origen` «usuario (separaciones_por_tipo ...)»; aviso «es menor que la de su equivalencia T2S1 (13.87 m)» |
| Auto 500, C2 60, C3 40 | C3 | 9.7 | aviso «C3 no está en la T202.01 de la DG-2018 ...» |
| lo mismo con `vehiculo_diseno` B2 | B2 | 10.55 | aviso «Manda el vehiculo_diseno que diste (B2); con el tráfico habría salido C3.» |
| «Bus ≥3E» | B4-1 | 10.95 | |
| «Camioneta Rural (Combi)» | VL | 4.3 | aviso de la categoría M2 |
| T3S3 6, 3S3 6, Auto 900 | T2S1 | 13.865 | `imda` 912: se suman |

**11. (DECISIVO) Auditoría. PASA tras la corrección 3.**
- **a.** Progresiva final exacta (leída con `ejecutar_codigo` y `solo_lectura`, `Alignment.EndingStation`, más
  decimales que Propiedades): `Eje 1` 1838,0211991 (`listar_pis`: 1838.0212), `Eje 2` 1652,8409772 (1652.841),
  `Ruta 1` 1987,1693193 (1987.1693), `Eje largo` 5855,2466465 (5855.2466). `optimizar_geometria` rasante: `ok: true`
  en `Eje 2` y `Ruta 1`.
- **b.** `cota_superficie` con `alineamiento: "Eje 1", paso: 19.9124`, sin `desde`/`hasta`: `n: 94`, sin error, y la
  última `pk` 1838,0212.
- **c.** `cota_inicio: 99.379` y control `{"pk": 1000, "cota": 124.0}`: `ok: true`; la rasante creada da 99,379 en la
  pk 0 y **123,9997** en la pk 1000 (0,3 mm).
- **d.** Ver paso 6: 105,7846 en la pk 1440 con `cota_min` 105,739.
- **e.** Controles `{"pk": 500, "cota": 118}` y `{"pk": 600, "cota": 126}` (8 %): `ok: true`, `inevitables: true`,
  aviso «No hay ninguna rasante que cumpla toda la norma con estos controles y esta altura máxima: 'cumple' es la que
  MENOS incumple; sus incumplimientos son inevitables con estos datos.». Con 112 y 132 (20 %) responde error: «ninguna
  cota posible respeta los controles con la altura máxima de corte/relleno (25 m) y la pendiente excepcional + 2 %».
- **f.** Ver pasos 5 y 11j: sin «queda como quiebre» y los mismos resúmenes salvo las dos filas de adelantamiento.
- **g.** Hueco (contorno «ocultar» de 200 × 150 m): malla de 41 × 26 → `n: 1066`, `fuera: 266`,
  `"primer_error_fuera": "(11010, 20760): Point Outside Surface."`. Un `_.UNDO 1` quitó el contorno (la cota en
  (11100, 20800) vuelve: 114,756) y otro la polilínea.
- **h.** Encabezados del MTC («Camión 2E», «Camión 3E», «Semi Trayler 3S3», «Camioneta Rural»...): `T2S1`, L 13,865, no
  VL, con cada encabezado reconocido en `tipos`.
- **i.** `ms_puente`: rasante en `Eje largo` (5,9 km, 294 estaciones) **32994 ms**; planta con `ruta` y `esfuerzo`
  normal **20313 ms**. El cliente no cortó ninguna llamada. Líneas de `mcp_log.jsonl` de `cota_superficie` con `puntos`:
  25 líneas, **de 264 a 2789 caracteres** (el texto de `puntos` va entero en `args`).
- **j.** `Ruta 1` y `Eje largo` redondean **hacia abajo**. Rasante de `Ruta 1`: últimos PVI en 1906,88 y 1987,169
  (tramo de 80,29 m, 0,996 %); de `Eje largo`: 5815,279 y 5855,247 (39,97 m, −2,0 %). `verificar_norma` de la rasante
  creada en `Ruta 1`: `{"Cumple": 100, "No cumple": 0, "Aviso": 4}`, sin pendiente extrema al final.
- **k.** Planta con `ruta` (los 4 vértices de `Ruta 1`) y `paso: 40`: `desvio_max_real_m: 15.15`, `desvio_medio_m:
  0.96` (R 330 frente a la poligonal de la ruta). Eje creado y medido cada 1 m contra la poligonal: **máximo 15,145 m**
  (en la mitad de la primera curva: es su externa) y **medio 0,90 m**. Un `_.UNDO 1` lo quitó.
- **l.** Controles `{"pk": 513.37, "cota": 120.5}` y `{"pk": 1271.83, "cota": 107.2}`. Antes de corregir: `Error
  interno: AttributeError` (corrección 3). Después: `ok: true`, `cumple_todo: false` con las dos filas «Cota pedida por
  el usuario» (120,105 frente a 120,5; 107,642 frente a 107,2) y el aviso «La búsqueda no logró cumplir todo: 'cumple'
  trae 2 incumplimiento(s) ...». La rasante creada da 120,105 y 107,6421 con `pk_a_punto`, igual que la respuesta. Lo
  mismo con `esfuerzo: "alto"` (29076 ms).
- **m.** `Eje largo` con `esfuerzo: "normal"`: con `tiempo_max_s: 5` → `"error": "No se encontró ninguna rasante: no
  dio tiempo (sube 'tiempo_max_s', baja 'esfuerzo' o sube 'paso')."` a los **5128 ms** (después de agotar los 5 s); con
  15 → `ok: true` a los 14288 ms, `cumple_todo: true`, sin incumplimientos.
- **n.** «Bus ≥3E» → B4-1; «Camión ≥3E» → B4-1 (10,95); «Semi Trayler 3S2» con `separaciones_por_tipo {"3S2": [5.5,
  11.0]}` → L 12,298 con el aviso de que es menor que la del T2S1; «Camioneta Rural» → VL; C3 con `separaciones_por_tipo
  {"C3": [5.0, 1.3]}` → `"error": "Faltan datos del proyecto para calcular el sobreancho de la DG-2018:
  separaciones_por_tipo. Pregúntalos al usuario ..."` (pide su L).
- **o.** Planta con el hueco entre los puntos: `"error": "Ningún candidato se pudo evaluar: Un candidato (tolerancia
  6.0 m) sale de la superficie: se descarta. Primer error de Civil 3D: (11014.4939, 20897.6849): Point Outside Surface.
  ..."`: cada descarte trae el primer error de Civil 3D.
- **p.** `Eje largo` (5,9 km, Segunda Clase): `| Tramo | — | Longitud con visibilidad de adelantar (%) | 54.2 % | 33 % |
  Cumple | T205.05 ...|` y `| Tramo | — | Longitud máxima sin visibilidad de adelantar | 779.4 m | 2500 m | Cumple |
  T205.04 ...|`. Con `desde: 0, hasta: 4000`: la T205.05 da **Aviso** (52,5 %) y la T205.04 Cumple (820 m).
- **q.** Tercera Clase con `pavimentada: true`: fila T205.04 con **2500 m** y el aviso «Tercera Clase pavimentada: se
  verifica con las reglas de Segunda Clase (R101.05-1 ...)».
- **r.** Con `pendiente_maxima: 8` en `Eje largo` (la `cumple` llega a 7,506 %): nota de la T205.05 «Da = 410 m
  (T205.03 ...), y 485 m (V + 10 km/h) donde la pendiente pasa del 6 % (205.03); ...». `limites_norma.adelantamiento.
  da_mas10_m: 485.0`. La nota no se ve en `tabla_norma` (ver observaciones); se leyó con un script de solo lectura que
  llama al mismo código del puente.
- **s.** No se hizo: la comprobación de visibilidad de Civil 3D es interactiva y no hay herramienta del plugin para ella.
- **t.** `{"T3S3": 6, "3S3": 6}`: aviso literal «El T3S3 del conteo es el T3S3 de la T202.01 (L 13,07 m); por decisión
  del dueño (30/11/2026) todo semirremolque del conteo se toma como el más exigente de la tabla, el T2S1 (L 13,87 m). El
  RNV admite el T3S3 hasta 22,00 m.». `vehiculo_diseno: "T3S3"` → L 13,068 y aviso «El RNV admite el T3S3 hasta 22,00 m
  desde el D.S. 019-2018-MTC ...»; `vehiculo_diseno: "C2"` → L 8,8. Escritura real con `{"Auto": 500, "C2": 40}`: C2,
  sobreancho 0,6046 (medido por el plugin 0.6046, y aparte con `pk_a_punto` del borde en la pk 600: −4,2046 = 3,6 +
  0,6046). `listar_bordes_calzada`: `parametros_creacion.norma` con `vehiculo_diseno: "C2"` y `l_m: 8.8`; `actualizar:
  true` los conservó. Dos `_.UNDO 1` (comprobando entre uno y otro) dejaron 0 bordes.

**12. Deshacer y log. PASA.** `DBMOD` antes y después de `listar_pis`, `cota_superficie` y un `optimizar_geometria`
completo: 5 y 5; `backups\` con 2 archivos antes y después (las escrituras reutilizaron la copia mientras el archivo de
disco no cambió); y una línea por lectura con `ok: true`:

```
2026-12-06 19:19:37 listar_pis ok=True ms=1
2026-12-06 19:19:39 cota_superficie ok=True ms=9
2026-12-06 19:19:40 listar_pis ok=True ms=1
2026-12-06 19:19:40 cota_superficie ok=True ms=7
```

El menú Deshacer no se abrió con el ratón (no había control de pantalla); la prueba equivalente es `DBMOD` sin cambio
y, en `ejecutar_codigo` con `solo_lectura`, `undoctl_antes` 53 = `undoctl_despues` 53 y `dbmod` 5 = 5. Cada
escritura se deshizo con un solo `_.UNDO 1`, comprobando antes que existía y después que ya no.

## Líneas literales de `mcp_log.jsonl`

```
{"tipo":"llamada","id":"20261206-185005-6e4261","hora":"2026-12-06 18:50:05","herramienta":"listar_pis","pedido":null,"args":{"alineamiento":"Eje 1"},"ok":true,"ms":8,"error":null,"version":"1.28.0"}
{"tipo":"llamada","id":"20261206-185005-d5f8b1","hora":"2026-12-06 18:50:05","herramienta":"cota_superficie","pedido":null,"args":{"superficie":"Terreno","alineamiento":"Eje 1","paso":19.978491304347823,"desde":0.0,"hasta":1838.0212},"ok":true,"ms":16,"error":null,"version":"1.28.0"}
{"tipo":"llamada","id":"20261206-185810-20b64d","hora":"2026-12-06 18:58:10","herramienta":"extension_superficie","pedido":null,"args":{"superficie":"Terreno"},"ok":true,"ms":9,"error":null,"version":"1.28.0"}
{"tipo":"llamada","id":"20261206-185810-e63d47","hora":"2026-12-06 18:58:10","herramienta":"cota_superficie","pedido":null,"args":{"superficie":"Terreno","alineamiento":"Ruta 1","paso":20.0},"ok":true,"ms":9,"error":null,"version":"1.28.0"}
{"tipo":"llamada","id":"20261206-191627-307c43","hora":"2026-12-06 19:16:27","herramienta":"cota_superficie","pedido":null,"args":{"superficie":"Terreno largo","alineamiento":"Eje largo","paso":19.983776791808875,"desde":0.0,"hasta":5855.2466},"ok":true,"ms":10,"error":null,"version":"1.28.0"}
{"tipo":"llamada","id":"20261206-185914-b1101e","hora":"2026-12-06 18:59:14","herramienta":"crear_perfil_terreno_y_vista","pedido":null,"args":{"alineamiento":"Eje optimizado","superficie":"Terreno"},"ok":true,"ms":105,"error":null,"version":"1.28.0"}
```

Una línea de `cota_superficie` con `puntos` (1470 caracteres; aquí recortada en el medio con «…»):

```
{"tipo":"llamada","id":"20261206-191756-de1777","hora":"2026-12-06 19:17:56","herramienta":"cota_superficie","pedido":null,"args":{"superficie":"Terreno","puntos":"[[10100.0, 20850.0], [10139.0922, 20841.3943], … [11863.2725, 20215.9168], [11900.0, 20200.0]]"},"ok":true,"ms":11,"error":null,"version":"1.28.0"}
```

## Observaciones (no bloquean; propuestas para otra sesión)

1. `alternativas.*.crear_rasante.pvis` sale como **lista**, y `crear_rasante` pide `pvis` como **texto JSON**: pasar el
   bloque tal cual da un error de validación (pydantic). El agente lo convierte, pero el bloque debería poder pasarse
   tal cual.
2. En modo planta, el bloque `crear_rasante` no trae `alineamiento` (el eje aún no existe); hay que añadirlo a mano.
3. `tabla_norma` (markdown) no muestra las notas: no se ven «Visibilidad en alzado y en planta» (paso 9) ni «485 m
   (V + 10 km/h)» (11r).
4. Controles de cota exacta en progresivas que no son múltiplos del paso: la rasante queda a unos 0,4 m (11l). La guía
   acepta la fila «Cota pedida por el usuario» con un aviso, que es lo que sale.
5. En planta, el camino cruza el hueco de la superficie en lugar de rodearlo: todos los candidatos se descartan (11o).
6. Dos controles que piden un 20 % dan error en vez de la alternativa que menos incumple (11e): el límite es la
   pendiente excepcional + 2 %. Con un 8 % sí sale la que menos incumple.
7. La guía cuenta 74 herramientas; hay 75 por `red_tuberias` (1.27.0).
