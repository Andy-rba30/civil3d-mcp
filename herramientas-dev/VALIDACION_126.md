# Validación de ArbaMcp 1.26.0: optimización de la geometría, cotas en lote y vehículo desde el tráfico (30/11/2026)

Qué cambia:

- **`cota_superficie` (plugin):** además de un punto (`x`, `y`, igual que antes), muchos puntos en **una sola lectura**:
  `puntos` (lista de [x, y]), `malla` ({xmin, ymin, xmax, ymax, paso}) o `alineamiento` con `paso` (y `desde`, `hasta`,
  `desplazamientos`). Hasta 250000 puntos; los de fuera de la superficie salen `null`, sin error.
- **`optimizar_geometria` (puente, nueva; solo lee):** propone la **rasante** de un eje que ya existe, o el **eje y su
  rasante** desde `puntos_paso` (camino de menor costo sobre el terreno, como una línea de ceros) o desde una **ruta del
  usuario** (`ruta` o `ruta_alineamiento`: una vía existente o una línea de ceros), que mueven menos tierra. La DG-2018 es
  una restricción **blanda**: sale la mejor alternativa que cumple y, si otra que incumple algo ahorra al menos un 15 %,
  también esa, con cada incumplimiento y su referencia, para que decida el usuario.
- **`crear_bordes_calzada` con la norma (puente):** `trafico_por_tipo` y `umbral_pct` (1 %): el vehículo de diseño es el
  de mayor L de los tipos que llegan al umbral del IMDA; C2 y C3 con la envolvente del RNV (L 8,80 y 9,70 m),
  C4 = B4-1.

Nada de esto se probó en Civil 3D: se escribió en la nube, sin las DLL de Autodesk, con pruebas contra un plugin falso y
terrenos sintéticos. No hay miembros nuevos de la API (tabla de miembros, sección 1.26.0), pero `cota_superficie` los
usa de otra forma (miles de llamadas en una lectura).

## Requisitos

- Plugin 1.26.0 instalado (`ArbaMcp\instalar.ps1` con Civil 3D cerrado) y el puente reiniciado (`cd PuenteMcp; uv
  sync`). `ping` debe responder `"version": "1.26.0"`.
- `MEMORIA_FIRMA_DIR` apuntando a `memoria-firma` (la base `normas\tablas\dg2018.sqlite`).
- Una **copia** de un dibujo de prueba genérico (nunca uno de obra), por ejemplo `C:\Proyectos\prueba_126.dwg`, en
  metros, con `Terreno` (TIN de unos 2 × 1 km con relieve: una loma y una vaguada), `Eje 1` (1 km o más, sobre el
  terreno) y una polilínea que siga una ruta sobre el terreno (para el paso 7; anota sus vértices o crea un eje con ella:
  `Ruta 1`).
- Datos del proyecto para los pasos con la norma: `velocidad_diseno` 60, `clasificacion` «Carretera de segunda clase»,
  `orografia` «Ondulado», `ubicacion` «rural» (o los del proyecto de prueba).

## Reglas

`optimizar_geometria` y `cota_superficie` **solo leen**: no deben dejar entrada en el menú Deshacer, ni archivo nuevo en
`backups\`, y sí una línea por lectura en `mcp_log.jsonl`. Nunca apliques la alternativa `con_incumplimientos` sin que el
dueño lo diga en el chat. Si un paso **DECISIVO** falla, para y copia la respuesta literal y las líneas de
`mcp_log.jsonl` (`Get-Content -Encoding UTF8 mcp_log.jsonl | Select-Object -Last 3`). Entre una escritura y su
`_.UNDO 1` no hagas zoom ni encuadre.

## Pasos

0. `ping`: `"version": "1.26.0"`. `tools/list` del puente: aparece `optimizar_geometria` (74 herramientas en total).

1. **(DECISIVO) Un punto, como antes.** `cota_superficie` `{"superficie": "Terreno", "x": <x>, "y": <y>}` dentro del
   terreno: `{superficie, x, y, cota}` igual que en la 1.25.0. Fuera del terreno: el mismo error «El punto (...) está
   fuera de la superficie 'Terreno'».

2. **(DECISIVO) Malla en una lectura.** `cota_superficie` `{"superficie": "Terreno", "malla": "{\"xmin\": <x0>,
   \"ymin\": <y0>, \"xmax\": <x0+500>, \"ymax\": <y0+300>, \"paso\": 10}"}`. Esperado: `modo: "malla"`, `nx: 51`,
   `ny: 31`, `n: 1581`, `cotas` con 31 filas de 51 valores; la cota de la fila 0, columna 0 igual (±0,001) a la de
   `cota_superficie` con `x: <x0>`, `y: <y0>`, y la de la fila 10, columna 20, a la de `x0 + 200`, `y0 + 100`. Si la
   malla sale del terreno, esos nodos `null` y `fuera` > 0, sin error. **Anota `ms_lectura`.** Después una malla de unos
   250000 nodos (por ejemplo 500 × 500 con `paso` 2 en una zona de 1 km): anota `ms_lectura` y si Civil 3D se queda
   respondiendo (`ping` justo después). Con más de 250000: error que dice cuántos nodos salen y que subas `paso`.

3. **Puntos y eje.** `cota_superficie` con `"puntos": "[[x1, y1], [x2, y2], [x_fuera, y_fuera]]"`: `cotas` con dos
   números y `null`, `fuera: 1`. Con `"alineamiento": "Eje 1", "paso": 50, "desplazamientos": "[-10, 0, 10]"`: `filas`
   cada 50 m más la última progresiva, cada una con `x`, `y` (los de `pk_a_punto` con desplazamiento 0) y tres `cotas`;
   la de −10 coincide con `cota_superficie` en el punto de `pk_a_punto` con `desplazamiento: -10` (izquierda).

4. **(DECISIVO) Rasante optimizada.** `optimizar_geometria` `{"modo": "rasante", "superficie": "Terreno",
   "alineamiento": "Eje 1", <datos del proyecto>}`. Esperado: `ok: true`, `alternativas.cumple` con `pvis` (el primero en
   la progresiva inicial y el último en la final, a ±0,5 m del terreno), `movimiento_tierras` (corte, relleno y balance),
   `pendiente_max_pct` ≤ la de `limites_norma.pendiente_max_pct`, `resumen_norma` y `tabla_norma`; `supuestos` con los
   valores por defecto. `lecturas`: una de `listar_pis` y una de `cota_superficie`. Copia `ms_puente` (debe ser menos de
   `tiempo_max_s` + 30 s). Ni entrada de Deshacer ni copia.

5. **(DECISIVO) Crear y verificar la rasante propuesta.** Con la aprobación del dueño: `crear_rasante` con
   `alternativas.cumple.crear_rasante` y `"nombre": "Rasante optimizada"` (primero `simular: true`); después
   `verificar_norma` `{"tipo_elemento": "rasante", "nombre": "Rasante optimizada", "alineamiento": "Eje 1", ...}`.
   Esperado: el `resumen` de `verificar_norma` coincide con `resumen_norma` de la propuesta (los mismos «No cumple»,
   salvo las filas de adelantamiento, que `verificar_norma` no comprueba: en un tramo de 5 km o menos la de la T205.05 es
   «Aviso» y la de la T205.04 puede salir «No cumple»; anótalo). En la vista
   de perfil, la rasante va cerca del terreno, sin tramos de más de la pendiente máxima. Un `_.UNDO 1` la quita.

6. **Controles y alternativa con incumplimientos.** Repite el paso 4 con `"controles": [{"pk": <pk de la vaguada>,
   "cota_min": <cota del terreno + 4>}]`: la rasante pasa por encima de esa cota en esa progresiva (compruébalo con
   `pk_a_punto` y la cota de la rasante creada, o en la vista de perfil). En un eje con un tramo de terreno más empinado
   que la pendiente máxima (o con `"pendiente_maxima": 4`): `alternativas.con_incumplimientos` con `comparacion.ahorro_pct`
   ≥ 15 y `incumplimientos_nuevos` con «Pendiente máxima» y su referencia (T303.01). **No la apliques**; copia la
   respuesta al informe.

7. **(DECISIVO) Eje desde una ruta del usuario.** `optimizar_geometria` `{"modo": "planta", "superficie": "Terreno",
   "ruta_alineamiento": "Ruta 1", "desvio_max_m": 20, "esfuerzo": "rapido", <datos del proyecto>}` (o `"ruta"` con los
   vértices). Esperado: `alternativas.cumple` con `vertices` (el primero y el último los de la ruta), `radios_por_pi`
   (los de la norma o, si no caben, con `requiere_confirmacion`), `desvio_max_real_m` ≤ 20 o, si no, el incumplimiento
   «Desvío máximo de la ruta del usuario» (no basta `desvio_medio_m`), `pvis`, `incumplimientos` y `no_comprobado` con «Visibilidad de parada en curvas horizontales» y «Visibilidad de adelantamiento en planta» (no se
   pasó `despeje_lateral_m`).
   `lecturas`: `extension_superficie`, una `cota_superficie` con `malla` (y una con `alineamiento` para la ruta) y una con
   `puntos` por candidato. Anota `ms_puente` y `malla.paso`.

8. **(DECISIVO) Crear el eje propuesto.** Con la aprobación del dueño: `crear_alineamiento_desde_polilinea` con
   `"vertices"` y `"radios_por_pi"` de `alternativas.cumple.crear_alineamiento_desde_polilinea`, `"nombre": "Eje
   optimizado"` y los datos del proyecto (primero `simular: true`). Esperado: los radios de la simulación son los de la
   propuesta, la longitud del eje coincide con `longitud_m` (±0,05 m) y la verificación adjunta da los mismos «No
   cumple» que `resumen_norma_planta`. Después `crear_perfil_terreno_y_vista` y `crear_rasante` con la `pvis` de la
   propuesta: las progresivas empiezan en 0 en el primer vértice (si el eje empieza en otra progresiva, anótalo). Un
   `_.UNDO 1` por escritura las quita. **Mide en Civil 3D la separación máxima entre el eje creado y la ruta** (por
   ejemplo en el centro de cada curva) y compárala con `desvio_max_real_m`.

9. **Eje desde puntos de paso.** `optimizar_geometria` `{"modo": "planta", "superficie": "Terreno", "puntos_paso":
   [[<inicio>], [<fin>]], "esfuerzo": "rapido", ...}` con una loma entre los dos puntos: el eje la rodea (no pasa por la
   cumbre) si eso mueve menos tierra; con un tercer punto intermedio, el eje creado pasa a menos de 5 m de él (mídelo en Civil 3D) o la respuesta trae el
   incumplimiento «Distancia al punto de paso obligado». Con `"despeje_lateral_m": 6`: desaparece «Visibilidad de
   adelantamiento en planta» de `no_comprobado` (la de **parada** en curvas horizontales sigue: no se calcula) y la fila
   de adelantamiento dice «en alzado y en planta».

10. **(DECISIVO) Vehículo desde el tráfico.** `crear_bordes_calzada` `{"eje": "Eje 1", "simular": true,
    "velocidad_diseno": 60, "numero_carriles": 2, "ancho_calzada": 7.2, "trafico_por_tipo": {"Auto": 700, "Pick Up": 150,
    "B2": 30, "C2": 80, "C3": 25, "3S3": 9}}`. Esperado: `propuesta_norma.proyecto.vehiculo_diseno: "B2"`, `l_m: 10.55`,
    `vehiculo_desde_trafico` con `imda: 994`, `umbral_vehiculos_dia: 9.94` y el 3S3 (9) `llega_al_umbral: false`, y el C2
    con `equivale_a: "C2"` y `l_m: 8.8` (envolvente del RNV: 12,30 − 3,50). Con `"umbral_pct": 0.5`: `T2S1` (L 13,87: el semirremolque más exigente
    de la T202.01) y el 3S3 con `rnv.longitud_max_m: "22.00"`. Con `"umbral_pct": 0.5` y `"separaciones_por_tipo": {"3S3": [5.6, 12.1]}`:
    L = 13,33 m, `l_origen` con «separaciones_por_tipo» y el aviso de que es menor que la del T2S1 (13,87). Con `{"Auto": 500, "C2": 60, "C3": 40}`: `C3` (L 9,70, envolvente del RNV) y el aviso de que no está en
    la T202.01. Con `"vehiculo_diseno": "B2"` y ese tráfico: manda B2 y un aviso dice que el tráfico daría C3. «Bus ≥3E» →
    B4-1; «Camioneta Rural (Combi)» → VL con el aviso de M2; `{"T3S3": 6, "3S3": 6}` con 900 Auto → T2S1 (se suman).
    Ninguna de estas llamadas deja entrada en Deshacer (son simulaciones).

11. **(DECISIVO) Lo que encontró la auditoría (30/11/2026), ya corregido en la nube; confírmalo en Civil 3D.**
    a. `listar_pis` de dos ejes: anota `fin.progresiva` y compárala con Propiedades del alineamiento (con 5 decimales).
       `optimizar_geometria` `modo=rasante` en los dos responde `ok: true` (antes, si el redondeo subía, «queda fuera del eje»).
    b. `cota_superficie` con `alineamiento`, `paso` no entero (19.9124) y sin `desde`/`hasta`: sin error y la última
       `pk` igual a la progresiva final del eje.
    c. `optimizar_geometria` rasante con `cota_inicio` exacta (la cota del terreno con 3 decimales) y con un control
       `{"pk": ..., "cota": ...}` sin tolerancia: `ok: true` y, tras crear la rasante, su cota en esa pk a ±5 mm.
    d. Control `cota_min` en una vaguada en terreno llano: crear la rasante y leer su cota en esa pk en la vista de
       perfil (no basta `cumple_todo`).
    e. Dos controles que obligan a una pendiente mayor que la máxima: `ok: true`, `inevitables: true` y el aviso «la que
       MENOS incumple» (no un error).
    f. `crear_rasante` con las `pvis` propuestas: ningún aviso «queda como quiebre»; el `resumen` de `verificar_norma`
       es igual que `resumen_norma` salvo las dos filas de adelantamiento, T205.05 y T205.04 (que `verificar_norma` no tiene).
    g. Una malla con huecos (superficie con contorno): `fuera` cuenta los huecos y, si `primer_error_fuera` trae un
       texto distinto de «fuera de la superficie», cópialo.
    h. `crear_bordes_calzada` con un conteo con los encabezados reales de una hoja del MTC («Camión 2E», «Camión 3E»,
       «Semi Trayler 3S3»...): sale el vehículo de mayor L (no VL) y `tipos` con cada encabezado reconocido.
    i. `ms_puente` de una rasante en un eje de 5 km o más y de una planta con `esfuerzo` normal: el agente no corta la
       llamada por tiempo; y el tamaño de las líneas de `mcp_log.jsonl` de las llamadas con `puntos` (anótalo).

    j. (Segunda auditoría.) Un eje cuya progresiva final real redondea **hacia abajo** en `listar_pis` (831,32744 →
       831,3274; mírala en Propiedades con 5 decimales): `optimizar_geometria` rasante sin un último tramo de menos de
       1 m entre los dos últimos PVI, y `verificar_norma` de la rasante creada sin una pendiente extrema al final.
    k. Planta con `ruta` y `paso` 40: mide en Civil 3D el desvío máximo y medio de la ruta al eje creado y compáralos
       con `desvio_max_real_m` y `desvio_medio_m`.
    l. Rasante con **dos** controles interiores de cota exacta en pk que no caen en múltiplos del paso: la cota del
       perfil creado en cada pk a ±5 mm, o la fila «Cota pedida por el usuario» y un aviso.
    m. Rasante en un eje de 5 km o más con `tiempo_max_s` 5 y 15 (esfuerzo normal): no responde «no dio tiempo» antes
       de agotar el tiempo; si `cumple` trae incumplimientos, hay un aviso que lo dice.
    n. Tráfico: la cabecera «Bus ≥3E» sola (B4-1), «Camión ≥3E» (B4-1), «Semi Trayler 3S2» con `separaciones_por_tipo` dadas por el
       código `3S2`, «Camioneta Rural» (VL) y un C3 con `separaciones_por_tipo` en lista (debe pedir su L).
    o. Una superficie con un hueco en modo planta: si un candidato se descarta, el aviso trae el primer error de
       Civil 3D.

    p. (Tercera auditoría.) Rasante en un eje de **más de 5 km** de Segunda o Primera Clase: sale la fila «Longitud máxima
       sin visibilidad de adelantar» (2500 o 2000 m) y la de la T205.05 es «Cumple» o «No cumple», no «Aviso»; la misma
       con `desde`/`hasta` de 4 km da «Aviso».
    q. Tercera Clase con `pavimentada: true`: sale la fila de la T205.04 con 2500 m (reglas de Segunda, 101.05).
    r. Un tramo de más del 6 % (Tercera Clase o `pendiente_maxima`: 8): la nota de la T205.05 dice «485 m (V + 10 km/h)».
    s. Si está la herramienta de visibilidad de Civil 3D: ojo a 1,07 m, objeto a 1,30 m y 410 m; compara sus zonas sin
       visibilidad con el «tramo más largo sin visibilidad» de la respuesta.
    t. Tráfico: el aviso literal de `{"T3S3": 6, "3S3": 6}` («es el T3S3 de la T202.01»); `vehiculo_diseno: "T3S3"` →
       aviso de los 22,00 m; `vehiculo_diseno: "C2"` → L 8,8. Escritura real de `crear_bordes_calzada` con un conteo que dé
       C2: `listar_bordes_calzada` muestra `parametros_norma.vehiculo_diseno: "C2"` y `l_m` 8,8, y `actualizar: true` los
       conserva; mide en Civil 3D el sobreancho pleno de una curva frente al propuesto.

12. **Deshacer y log.** Tras los pasos 1 a 4, 6, 7 y 9 (solo lecturas), el menú Deshacer no tiene entradas nuevas y
    `backups\` no tiene archivos nuevos; `mcp_log.jsonl` tiene una línea por cada lectura del plugin, con `ok: true`.

Informe en `herramientas-dev/informes/informe_validacion_126_<AAAAMMDD>.md`, con la respuesta literal de cada paso
decisivo (sin las listas largas de cotas: basta `n`, `fuera`, `ms_lectura` y dos o tres valores), los `ms_puente` y
`ms_lectura`, las líneas de `mcp_log.jsonl` copiadas del archivo, y lo que no coincida, para corregirlo en la misma rama.
