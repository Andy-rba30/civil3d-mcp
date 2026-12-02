# Validación 1.26: replicar un diseño geométrico completo solo con el MCP

Prompt para el **agente instalador** en la PC del dueño (Civil 3D 2027 con el MCP `civil3d` conectado). Prueba si el
MCP puede **rehacer desde cero un diseño real ya terminado** y si el resultado coincide con el original.

El diseño real es el **dibujo de referencia**. Sus datos (nombres, coordenadas, volúmenes) **no van en este
repositorio** (CLAUDE.md, regla 7). Viven en la carpeta del proyecto, en la PC del dueño:

- `inventario_referencia_<fecha>.json`: lo genera `inventario_dibujo` (o, mientras no exista, el script de lectura que
  dejó la sesión del 02/12/2026).
- `entradas/`: los archivos de partida (DEM del terreno, LandXML o vértices de los ejes, PVI de las rasantes, PKT de
  los subensamblajes, polilíneas de contorno). La lista sale de la Fase 0.
- `REPLICA_LEEME.md`: qué es cada cosa en ese proyecto.

En este documento todo va con nombres genéricos: `Terreno`, `Eje principal`, `Eje secundario 1..3`, `Glorieta 1..2`,
`Intersección Y`, `Corredor principal`...

El documento tiene dos partes:

- **Parte A: pasos por herramienta (1.26.0).** Un paso por cada herramienta, acción o parámetro nuevo de la 1.26.0,
  sobre un **dibujo genérico de prueba**, con la respuesta esperada literal y los pasos decisivos marcados con ★. Se
  corre primero: si un paso ★ falla, la parte B no tiene sentido.
- **Parte B: réplica del diseño de referencia.** Las fases 0 a 9, con los criterios de «pasa» de la prueba de réplica.

Nada de la 1.26.0 se probó en Civil 3D: se escribió y se compiló sin ejecutar Civil 3D (las pruebas del núcleo, del
puente y del evaluador, y la compilación contra sustitutos y contra las DLL reales, sin instalar). Los miembros nuevos de
la API están como «por verificar» en `miembros_por_verificar_civil3d.md` (secciones 1.26.0).

---

# Parte A: pasos por herramienta (1.26.0)

## Requisitos

- Plugin 1.26.0 instalado (`ArbaMcp\instalar.ps1` con Civil 3D cerrado) y el puente reiniciado. `ping` debe responder
  `"version": "1.26.0"`.
- Una **copia** de un dibujo de prueba genérico (nunca uno de obra), por ejemplo `C:\Proyectos\prueba_126.dwg`, con
  `Terreno` (TIN), `Eje 1` (dos curvas) con su `Rasante 1`, el ensamblaje del flujo vial, `Corredor 1` sobre `Eje 1`,
  sus superficies `Corredor 1 - Top` y `Corredor 1 - Datum` y una superficie de volumen `VOL 1` (`calcular_volumenes`).
- `MEMORIA_FIRMA_DIR` apuntando a `memoria-firma`.

## Reglas

Simula siempre primero (`simular: true`) y muestra la simulación antes de escribir. Nunca en un dibujo de obra. Si un
paso ★ (DECISIVO) falla, para y copia la respuesta literal y la línea de `mcp_log.jsonl` (`Get-Content -Encoding UTF8
mcp_log.jsonl | Select-Object -Last 1`). Entre una escritura y su `_.UNDO 1` no hagas zoom ni encuadre. Las lecturas no
dejan entrada en el menú Deshacer (en Civil 3D en español, las escrituras se ven como «Grupo de comandos»).

## Pasos

### 0. Versión y herramientas

`ping`. Esperado: `"version": "1.26.0"`. `tools/list` del puente: aparecen `inventario_dibujo` y `comparar_inventarios`.

### I. Inventario y comparación (B-14.1)

**I.1 ★ `inventario_dibujo`.** Qué escribir: `inventario_dibujo` con
`{"ruta_salida": "C:\\Proyectos\\prueba\\inventario_A.json"}`. Qué debería ver: `ok: true`, `ruta_salida` con esa ruta,
`formato: "arbamcp.inventario/1"`, `secciones` con las seis (`ejes`, `ensamblajes`, `corredores`, `superficies`,
`lineas_muestreo`, `intersecciones`), `recuento` con `ejes` igual al número de `listar_alineamientos`, `perfiles` igual a
la suma de `listar_perfiles` de cada eje, `superficies` igual al de `listar_superficies`, `superficies_volumen: 1` y
`regiones` igual al de `listar_regiones` de `Corredor 1`; `errores: 0` (si no, copia `primeros_errores`). El archivo
existe; ábrelo y comprueba: en `superficies`, `Terreno` trae `definicion` con sus operaciones en orden (por ejemplo
`{"indice": 0, "tipo": "archivo_puntos", "archivo": "...", "activa": true}`) y `VOL 1` trae `volumen` con `corte`,
`relleno` y `neto` iguales a los de `calcular_volumenes` (±0,5 m³); en `ejes`, `Rasante 1` trae `lista_pvis` y el
perfil de terreno trae 20 `muestras`. No aparece entrada nueva en el menú Deshacer ni archivo nuevo en `backups\`. Si
no se crea el archivo o falta una sección, el paso no pasa.

**I.2 ★ `comparar_inventarios` del inventario consigo mismo.** Qué escribir (puente, argumentos directos):
`{"referencia": "C:\\Proyectos\\prueba\\inventario_A.json", "replica": "C:\\Proyectos\\prueba\\inventario_A.json"}`.
Qué debería ver: `ok: true`, `pasa: true` y en `tabla` todas las filas con `distintos: 0`, `faltan: 0` y `sobran: 0`.
`mcp_log.jsonl` no suma ninguna línea (no llama a Civil 3D).

**I.3 ★ Una diferencia fuera de tolerancia.** `editar_rasante` `{"alineamiento": "Eje 1", "rasante": "Rasante 1",
"accion": "mover_pvi", "progresiva": <la de un PVI intermedio>, "cota": <su cota + 0.01>}` (simular y real);
`inventario_dibujo` con `ruta_salida` `...\inventario_B.json`; `comparar_inventarios` A frente a B. Qué debería ver:
`pasa: false`; fila `ejes` con `distintos: 1` y `diferencia_maxima: 0.01`; en `detalle.ejes.distintos[0].diferencias`
una con `ruta` `perfiles[Rasante 1].lista_pvis[<n>].cota`, `diferencia: 0.01`, `tolerancia: 0.001`, `categoria: "cota"`.
Después `_.UNDO 1` y repite el inventario y la comparación con A: `pasa: true`.

**I.4 Errores claros.** `comparar_inventarios` con `"replica": "C:\\Proyectos\\prueba\\no_existe.json"`. Qué debería
ver: `ok: false` y «No existe el inventario 'C:\Proyectos\prueba\no_existe.json'. Créalo con inventario_dibujo
(ruta_salida). No se llamó a Civil 3D.».

---

# Parte B: réplica del diseño de referencia

---

## Reglas de la prueba

1. **Nunca se trabaja sobre el dibujo de referencia.** Se abre una plantilla vacía (o la plantilla del proyecto, sin
   objetos) guardada como `replica_<fecha>.dwg` en una carpeta propia. La referencia solo se lee, cerrada, con su
   inventario.
2. **Solo herramientas del MCP de escritura.** No se usan `ejecutar_comando` para escribir, `ejecutar_codigo`, el
   puntero ni cuadros de diálogo.
   - **Excepción**: las glorietas de Vehicle Tracking, mientras la 1.26 no tenga su herramienta. Se hacen con la
     receta `docs/receta_glorietas.md` y se anotan aparte.
   - `ejecutar_comando` solo se admite para **leer** (`lisp: true` sin efectos).
3. **Cada vez que algo no se pueda hacer con una herramienta**: se anota como **brecha abierta**, con el paso, lo que
   faltó y el número de `BRECHAS_REPLICA_DISENO_126.md` si ya está. Ese paso se salta, salvo que el dueño autorice el
   rodeo. Si lo autoriza, se anota como **rodeo** y no cuenta como «pasa».
4. Cada escritura: primero `simular=true`, después la escritura, después la relectura. Se guarda el `id_log` de cada
   paso.
5. Se guarda (`guardar_dibujo`) al final de cada fase.

## Fase 0: inventario de la referencia (solo lectura)

1. **Qué abrir:** la referencia con `abrir_dibujo`, en solo lectura si la herramienta lo permite; si no, una copia.
2. **Qué escribir:** `inventario_dibujo` con `ruta_salida` en la carpeta de la prueba (desde la 1.26.0; paso I.1 de la
   parte A). Llama por dentro a `listar_alineamientos`, `listar_perfiles`, `listar_pis`, `listar_peralte`,
   `listar_bordes_calzada`, `listar_pvis`, `listar_corredores`, `listar_regiones`, `listar_objetivos`,
   `listar_ensamblajes`, `listar_superficies`, `listar_lineas_muestreo` y `listar_intersecciones`.
3. **Qué debería ver:** un JSON con:
   - el recuento de objetos de cada tipo;
   - por superficie, su definición (archivos, pegados, contornos, roturas, elevar/bajar);
   - por superficie de volumen, corte, relleno y neto.
4. Con ese JSON se arma la **lista de entradas**: lo que no se puede deducir del dibujo y hay que llevar como archivo
   (DEM, PKT, imagen de fondo). Las entradas van a `entradas/`.

## Fase 1: terreno e imagen

| Paso | Qué se pide al MCP | Criterio de «pasa» |
|---|---|---|
| 1.1 | Crear `Terreno` desde el DEM de `entradas/` (`superficie` acción `dem`, B-1.1) | Mismo número de puntos y misma extensión; malla de 200 puntos con `cota_superficie` en lote: diferencia 0,000 m |
| 1.2 | Insertar la imagen de fondo con su georreferencia (B-2.1) | Esquinas de la imagen iguales a la referencia (±0,01 m) |

## Fase 2: ejes

| Paso | Qué se pide | Criterio |
|---|---|---|
| 2.1 | `Eje principal` con clotoides, desde vértices + radios + longitudes de espiral, o desde LandXML (B-3.1/3.2) | `listar_pis`: cada PI ±0,001 m; radio ±0,001 m; longitud de espiral ±0,001 m; longitud total ±0,01 m |
| 2.2 | Ejes secundarios y ejes auxiliares (bordes de isla, acuerdos) | Igual que 2.1 |
| 2.3 | `comparar_con_ortofoto verificar` sobre el eje principal | Mismo resultado que en la referencia (desviaciones ±0,05 m) |

## Fase 3: perfiles

| Paso | Qué se pide | Criterio |
|---|---|---|
| 3.1 | `crear_perfil_terreno_y_vista` de cada eje | Mismas progresivas inicial y final; cota del terreno en 20 progresivas ±0,001 m |
| 3.2 | `crear_rasante` de cada eje con los PVI del inventario | `listar_pvis`: progresiva ±0,001 m, cota ±0,001 m, longitud de curva ±0,01 m |
| 3.3 | Perfiles de bordillo de retorno y de «Niveles ajustados» con `editar_rasante reemplazar` en el mismo objeto (B-4.1) | `listar_pvis` igual que la referencia; los objetivos del corredor siguen apuntando al perfil (mismo handle) |

## Fase 4: peralte y bordes

| Paso | Qué se pide | Criterio |
|---|---|---|
| 4.1 | `aplicar_peralte` con la norma (o con los valores del inventario) | `listar_peralte`: progresivas críticas ±0,01 m, pendientes ±0,01 % |
| 4.2 | `crear_bordes_calzada` (con entrada y salida distintas donde la referencia las tiene, B-6.1) | `listar_bordes_calzada`: desplazamiento y rangos de ensanchamiento ±0,01 m |

## Fase 5: ensamblajes

| Paso | Qué se pide | Criterio |
|---|---|---|
| 5.1 | `crear_ensamblaje` de cada ensamblaje del inventario (piezas de paleta y PKT de `entradas/`) | `listar_ensamblajes`: mismas piezas, clase, lado, enganche y parámetros (±0,0001) |
| 5.2 | `reemplazar_subensamblaje` de una pieza por su versión PKT nueva (B-7.1) | La pieza cambia; enganche y parámetros comunes iguales |

## Fase 6: corredores

| Paso | Qué se pide | Criterio |
|---|---|---|
| 6.1 | `crear_corredor` de cada corredor, con su plan de regiones (`regiones: [...]`) | `listar_regiones`: mismos rangos (±0,001 m), ensamblaje, frecuencias y estaciones adicionales |
| 6.2 | Objetivos de cada región (`asignar_objetivos`), incluidas las polilíneas 3D de borde (B-5.1) | `listar_objetivos`: mismos objetivos por pieza |
| 6.3 | `regiones verificar` en todos | Sin tramos sin objetivo, ni con lado equivocado, ni con ancho menor de 1 cm |
| 6.4 | `seccion_corredor` en 30 progresivas repartidas (incluidas costuras, intersección y puente) | Puntos con código: desplazamiento y cota ±0,001 m |

## Fase 7: intersecciones

| Paso | Qué se pide | Criterio |
|---|---|---|
| 7.1 | `Intersección Y` con `interseccion` (B-10.1) | Retornos (radios R1/R2/R3), regiones y objetivos como en la referencia; malla de 0,5 m en la boca: Top ±0,005 m |
| 7.2 | Glorietas (excepción: receta de Vehicle Tracking) y `verificar_cotas` | Brazos a la cota de la rasante (±0,12 m, como la referencia); se anota como rodeo si se usó el puntero |

## Fase 8: superficies y volúmenes

| Paso | Qué se pide | Criterio |
|---|---|---|
| 8.1 | Superficies Top y Datum de cada corredor | Malla de 1 m sobre cada corredor: ±0,001 m frente a la referencia |
| 8.2 | Superficie de diseño compuesta y su Datum (`superficie crear` + `pegar`), con los contornos de ocultar (puente, islas) | Mismas operaciones en el mismo orden (inventario); malla ±0,001 m |
| 8.3 | Superficies por capa: pegar y `superficie elevar` (B-8.2), huella de pavimento (B-8.5) como contorno | Mismo número de contornos; área de la huella ±0,1 m² |
| 8.4 | Superficies de volumen (`calcular_volumenes`) y contornos en ellas si hace falta (B-8.1) | Corte, relleno y neto de cada VOL ±0,5 % frente a la referencia; ocultaciones del puente iguales |
| 8.5 | `crear_secciones` (líneas de muestreo) | Mismo número de líneas, progresivas ±0,01 m y mismo ancho a izquierda y derecha |
| 8.6 | Listas de materiales (B-11.1) | Cantidades por material ±0,5 % frente a la planilla del proyecto |

## Fase 9: comparación final

1. `inventario_dibujo` de la réplica.
2. `comparar_inventarios` (puente; `referencia` y `replica`: las rutas de los dos inventarios) con las tolerancias de
   arriba, que son las suyas por defecto (no pases `tolerancias`).
3. **Qué debería ver**: una tabla por tipo de objeto con estas columnas:
   - `iguales`;
   - `distintos` (con la diferencia máxima);
   - `faltan en la réplica`;
   - `sobran en la réplica`.

**La prueba pasa** si se cumplen las cuatro condiciones:

- no hay ninguna fila en `faltan`;
- ningún `distintos` supera la tolerancia;
- no hay ningún rodeo, salvo las glorietas si aún son excepción;
- la lista de brechas abiertas está vacía.

## Informe

Archivo: `herramientas-dev/informes/informe_validacion_126_replica_<fecha>.md`. Va **sin nombres ni coordenadas del
proyecto**: solo los nombres genéricos de arriba y las diferencias numéricas. Contenido:

- por fase: pasa / no pasa / rodeo / brecha, con el `id_log`;
- la tabla de `comparar_inventarios`;
- la lista de brechas abiertas con su número de `BRECHAS_REPLICA_DISENO_126.md`;
- el tiempo total y el número de llamadas por herramienta (`leer_log`).
