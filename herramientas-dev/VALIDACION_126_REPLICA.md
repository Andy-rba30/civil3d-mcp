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

Secciones: **0** versión; **I** inventario y comparación; **S** superficies; **E** ejes con clotoides y LandXML;
**P** polilíneas; **R** rasante en el mismo objeto; **N** reemplazar una pieza de ensamblaje. Cada sección dice qué
dibujo genérico necesita; los decisivos llevan ★.

### 0. Versión y herramientas

`ping`. Esperado: `"version": "1.26.0"`. `tools/list` del puente: aparecen `inventario_dibujo`, `polilinea` y `comparar_inventarios` (69 herramientas del plugin y 76 en total).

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

### S. Superficies (B-1.1, B-1.2, B-8.1, B-8.2, B-8.3 y B-5.2: acciones nuevas de `superficie`)

**Qué abrir:** Civil 3D 2027 con una **copia** del dibujo de prueba del flujo vial (`C:\Proyectos\prueba\prueba_superficies.dwg`:
TIN `Terreno` creada con `crear_superficie_tin` desde `puntos_prueba.csv`, `Corredor 1` con su Datum y el VOL
`Corredor 1 - Volumen` de `calcular_volumenes`), guardado en disco; el plugin de esta rama con `ARBAMCP`; el agente con
el MCP `civil3d`. Preparar en `C:\Proyectos\prueba\` dos DEM GeoTIFF de la misma zona: `dem_a.tif` (por ejemplo, exportado
de `Terreno` con «Exportar superficie a DEM» de Civil 3D) y `dem_b.tif` (el mismo con las cotas 1 m más altas), y
`puntos_prueba_2.csv` (copia de `puntos_prueba.csv` con todas las cotas +1). Tras cada escritura real, mirar el menú
Deshacer (**una** entrada «Grupo de comandos») y `backups\` (un archivo `prueba_superficies_<AAAAMMDD_HHMMSS>_superficie.dwg`
o la copia reutilizada, con `copia.reutilizada: true`). Las lecturas y simulaciones no dejan ni entrada ni archivo.
Los decisivos van con ★.

#### S.1 ★ — `operaciones` (solo lectura)
- **Qué escribir:** `superficie` con `{"accion":"operaciones","superficie":"Terreno"}`.
- **Qué debería ver:** `ok: true`; `result.superficie: "Terreno"`, `tipo: "TIN"`, `handle` (anotarlo), `n_operaciones: 1`,
  `firma: "archivo_puntos"`, `operaciones: [{"indice": 0, "tipo": "archivo_puntos", "clase": "SurfaceOperationAddPointFile",
  "activa": true, "archivo": "puntos_prueba.csv", "ruta": "C:\\Proyectos\\prueba\\puntos_prueba.csv"}]`, `puntos` > 0 y
  `extension`. **Ninguna** entrada nueva en Deshacer, **ningún** archivo nuevo en `backups\`, una línea `ok: true` en
  `mcp_log.jsonl`. Si deja entrada en Deshacer, `EsLectura` no llegó al servidor.

#### S.2 — `crear` y `dem` simulado
- **Qué escribir:** `{"accion":"crear","superficie":"Terreno DEM"}`; después
  `{"accion":"dem","superficie":"Terreno DEM","archivo":"C:\\Proyectos\\prueba\\dem_a.tif","simular":true}`.
- **Qué debería ver:** `crear`: `datos.siguiente_paso` empieza por «Para un terreno desde un DEM (GeoTIFF de dron...), llama
  ahora a superficie accion=dem». `dem` simulado: `simulado: true`, `cambios` con `n_dem` y `ultimo_dem`; `antes.n_dem: 0`,
  `antes.ultimo_dem: null`, `despues.n_dem: 1`, `despues.ultimo_dem: "dem_a.tif"`; `archivo` con `nombre: "dem_a.tif"`,
  `extension: ".tif"`, `bytes` = tamaño del archivo; `avisos` con «El número de puntos y la extensión solo se saben al
  construir la superficie». Sin entrada en Deshacer ni copia.

#### S.3 ★ — `dem` real
- **Qué escribir:** `{"accion":"dem","superficie":"Terreno DEM","archivo":"C:\\Proyectos\\prueba\\dem_a.tif"}` (con
  `timeout_s` 600 si el DEM es grande).
- **Qué debería ver:** `simulado: false`, `mensaje: "Añadir el archivo DEM 'C:\Proyectos\prueba\dem_a.tif' a la superficie TIN
  'Terreno DEM' y reconstruirla"`, `cambios` con `n_dem` (0 → 1), `ultimo_dem` (null → "dem_a.tif"), `puntos` (0 → N > 0) y
  `extension`; **sin** el aviso «La superficie no ganó puntos». `copia.ruta` en `backups\`; una entrada en Deshacer. Después
  `extension_superficie` de `Terreno DEM` parecida a la de `Terreno`, y `cota_superficie` en un punto interior parecida en las dos.
  `_.UNDO 1` debe dejar `Terreno DEM` sin el DEM (`operaciones` con `n_operaciones: 0`); rehacer la llamada para seguir.

#### S.4 — errores de `dem`
- **Qué escribir:** (a) `{"accion":"dem","superficie":"Terreno DEM","archivo":"C:\\Proyectos\\prueba\\no_existe.tif"}`;
  (b) `{"accion":"dem","superficie":"Terreno X","archivo":"C:\\Proyectos\\prueba\\dem_a.tif"}`;
  (c) `{"accion":"dem","superficie":"Corredor 1 - Volumen","archivo":"C:\\Proyectos\\prueba\\dem_a.tif","simular":true}`.
- **Qué debería ver:** (a) «No existe el archivo 'C:\Proyectos\prueba\no_existe.tif' en la PC de Civil 3D...»; (b) «No existe la
  superficie 'Terreno X'. Un terreno nuevo desde un DEM son dos llamadas: superficie accion=crear con superficie='Terreno X' y
  después accion=dem con 'archivo'. Usa listar_superficies...»; (c) «... es TinVolume: los archivos DEM se añaden a superficies
  TIN...». Ninguno deja entrada en Deshacer ni archivo en `backups\` (comprobación previa).

#### S.5 — `dem` con `cota_nula`
- **Qué escribir:** `crear` `Terreno DEM 2` y `{"accion":"dem","superficie":"Terreno DEM 2","archivo":"C:\\Proyectos\\prueba\\dem_a.tif","cota_nula":-9999}`.
- **Qué debería ver:** `mensaje` con «(cota nula -9999)», `n_dem` 0 → 1 y `puntos` > 0. En Prospector, la definición de
  `Terreno DEM 2` muestra el DEM. (Opcional: lo mismo con `sistema_coordenadas` = el código del dibujo, que da
  `extension_superficie` en `sistema_coordenadas.codigo`.)

#### S.6 ★ — `reemplazar_datos` por nombre (B-1.2)
- **Qué escribir:** primero `{"accion":"reemplazar_datos","superficie":"Terreno DEM","archivo":"C:\\Proyectos\\prueba\\dem_b.tif","simular":true}`
  y después lo mismo sin `simular`. Antes, anotar `cota_superficie` de `Terreno DEM` en un punto interior y el `handle` del paso 1 de
  `Terreno DEM` (`operaciones`).
- **Qué debería ver:** simulación: `cambios` con `ruta` y `archivo` (`dem_a.tif` → `dem_b.tif`). Real: `simulado: false`,
  `cambios` con `ruta` (`C:\Proyectos\prueba\dem_a.tif` → `C:\Proyectos\prueba\dem_b.tif`) y `archivo`; `datos.metodo: "nombre"`,
  `datos.handle` = el anotado, `datos.mismo_objeto: true`; una entrada en Deshacer y la copia. `cota_superficie` en el mismo
  punto ≈ 1 m más. `operaciones` sigue con `n_operaciones: 1` y `archivo: "dem_b.tif"`. **Si responde «sigue con el archivo
  ...: Civil 3D no aceptó el cambio de nombre. Repite con metodo=quitar_y_anadir»**, anotarlo (DEMFileName no se puede escribir)
  y seguir con el paso 7.

#### S.7 ★ — `reemplazar_datos` con `quitar_y_anadir` y orden de la definición
- **Qué escribir:** `{"accion":"elevar","superficie":"Terreno DEM","delta":0.5}` (para tener dos operaciones), `operaciones`
  (debe dar `firma: "dem, elevar"`), y `{"accion":"reemplazar_datos","superficie":"Terreno DEM","operacion":"0","archivo":"C:\\Proyectos\\prueba\\dem_a.tif","metodo":"quitar_y_anadir"}`.
- **Qué debería ver:** `simulado: false`, `cambios` con `ruta` y `archivo` (→ `dem_a.tif`), **sin** `firma` ni `handle` en
  `cambios` (no cambiaron); `datos.metodo: "quitar_y_anadir"`, `datos.mismo_objeto: true`. `operaciones`: `0: dem 'dem_a.tif'`,
  `1: elevar '0.5'` (la operación nueva volvió al índice 0: `MoveUp` sube hacia el índice 0). **Si sale «El dibujo no refleja el
  cambio pedido en 'firma': se pidió 'dem, elevar' y ... tiene 'elevar, dem'»**, `MoveUp` va al revés: anotarlo (se corrige con
  `MoveDown` o `SwapAt`). Una entrada en Deshacer; `_.UNDO 1` deja otra vez `dem_b.tif`.

#### S.8 — `reemplazar_datos` en un archivo de puntos
- **Qué escribir:** `{"accion":"reemplazar_datos","superficie":"Terreno","archivo":"C:\\Proyectos\\prueba\\puntos_prueba_2.csv"}`.
- **Qué debería ver:** `cambios` con `ruta` y `archivo` (`puntos_prueba.csv` → `puntos_prueba_2.csv`), `datos.mismo_objeto: true`;
  `cota_superficie` en un punto ≈ +1. `listar_corredores` / `estado_corredor` de `Corredor 1` sin objetivos rotos (siguen en
  `Terreno`). Deshacer con `_.UNDO 1` antes del paso 9.

#### S.9 ★ — `elevar`
- **Qué escribir:** `{"accion":"elevar","superficie":"Terreno","delta":-0.08,"simular":true}` y después sin `simular`.
  Antes, `cota_superficie` en un punto interior.
- **Qué debería ver:** simulación: `cambios` con `n_elevar` (0 → 1), `ultimo_delta` (null → -0.08), `cota_minima` y `cota_maxima`
  (las de antes − 0.08). Real: `mensaje: "Bajar la superficie 'Terreno' -0.08 m (TinSurface.RaiseSurface) y reconstruirla"`,
  `cambios` con `n_elevar`, `ultimo_delta`, `cota_minima`, `cota_maxima` y `cotas_desplazadas` (→ true); `datos.delta: -0.08`,
  `datos.tolerancia_cotas: 0.001`. `cota_superficie` en el mismo punto: 0.08 menos. `operaciones`: `firma: "archivo_puntos, elevar"`
  y la operación 1 con `delta: -0.08`. Una entrada en Deshacer.
- Error: `{"accion":"elevar","superficie":"Terreno","delta":0}` → «'delta' debe ser distinto de 0 ...», sin copia ni Deshacer.

#### S.10 ★ — `activar_operacion`
- **Qué escribir:** `{"accion":"activar_operacion","superficie":"Terreno","operacion":"elevar","activa":false}`; después
  `{"accion":"activar_operacion","superficie":"Terreno","operacion":"1","activa":true}`; y sin `activa`.
- **Qué debería ver:** la primera: `cambios` con `descripcion` (`1: elevar '-0.08'` → `1: elevar '-0.08' (desactivada)`) y
  `activa` (true → false); `cota_superficie` vuelve a la de antes del paso 9. La segunda: `activa` false → true y la cota vuelve
  a bajar 0.08. Sin `activa`: «Falta el parámetro obligatorio 'activa': true para activar la operación, false para
  desactivarla.» sin copia ni Deshacer.

#### S.11 ★ — `quitar_operacion`
- **Qué escribir:** `{"accion":"quitar_operacion","superficie":"Terreno","operacion":"elevar","simular":true}` y después sin
  `simular`. Y `{"accion":"quitar_operacion","superficie":"Corredor 1 - Top","operacion":"0","simular":true}` (si `Corredor 1 - Top`
  existe).
- **Qué debería ver:** real: `cambios` con `n_operaciones` (2 → 1), `firma` (`archivo_puntos, elevar` → `archivo_puntos`) y
  `operaciones` (`["0: archivo_puntos 'puntos_prueba.csv'", "1: elevar '-0.08'"]` → `["0: archivo_puntos 'puntos_prueba.csv'"]`);
  `datos.quitada: "1: elevar '-0.08'"`; `cota_superficie` como antes del paso 9; una entrada en Deshacer. La de la superficie de
  corredor: si su operación 0 es `desde_corredor`, «La operación 0 es la que une la superficie a su corredor
  (SurfaceOperationCreatedFromCorridor): no se quita...»; anotar los tipos que da `operaciones` en una superficie de corredor.

#### S.12 ★ — `contorno` con `vertices` en una TIN (B-5.2)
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

#### S.13 ★ — `contorno` y `quitar_contorno` en una superficie de volumen (B-8.1)
- **Qué escribir:** `inventario_dibujo` (o el volumen de `calcular_volumenes`) para anotar corte y relleno de
  `Corredor 1 - Volumen`; `{"accion":"contorno","superficie":"Corredor 1 - Volumen","vertices":[[1100,1990],[1150,1990],[1150,2010],[1100,2010]],"tipo":"ocultar","nombre":"Puente"}`;
  `{"accion":"operaciones","superficie":"Corredor 1 - Volumen"}`; y `{"accion":"quitar_contorno","superficie":"Corredor 1 - Volumen","contorno":"Puente"}`.
- **Qué debería ver:** `contorno`: `ok: true` (en la 1.25.0 respondía «es TinVolumeSurface»), `cambios` con `n_contornos` (0 → 1)
  y `contornos: ["Puente [Hide]"]`; en pantalla, el hueco del rectángulo en el VOL; corte y relleno algo menores. `operaciones`:
  una operación `contorno` con `nombre: "Puente"` y `tipo_contorno: "Hide"`. `quitar_contorno`: `n_contornos` 1 → 0 y los
  volúmenes de antes. Una entrada en Deshacer por cada escritura.

### E. Ejes con clotoides y LandXML (B-3.1, B-3.2 y B-3.3)

**Qué abrir**: Civil 3D 2027 con un dibujo **nuevo y genérico** en metros (plantilla de Civil 3D, sin datos de obra),
guardado como `C:\Proyectos\prueba_clotoides.dwg` (para que `backups\` y `mcp_log.jsonl` queden a su lado), el plugin de
la rama compilado e instalado y el agente con el MCP conectado. Los valores esperados salen del núcleo (los mismos que
las pruebas xUnit) y se redondean a 4 decimales. Los pasos decisivos llevan ★.

**E.1** ★ **Simular un eje con clotoides.**
   Qué escribir: `crear_alineamiento_desde_polilinea` con
   `{"nombre": "Eje 1", "vertices": [[1000,2000],[1300,2000],[1300,2300]], "radio": 100, "longitud_espiral": 40, "simular": true}`.
   Qué debería ver: `ok: true`, `simulado: true`, `avisos` vacío; `despues.longitud: 555.8015`, `numero_curvas: 1` y en
   `despues.pis[0]`: `progresiva: 300`, `x: 1300`, `y: 2000`, `deflexion_grados: 90`, `giro: "izquierda"`,
   `radio_aplicado: 100`, `tangente: 120.6391`, `tangente_salida: 120.6391`, `longitud_curva: 197.0796`,
   `progresiva_pc: 179.3609`, `progresiva_pt: 376.4406`, `radio_maximo: 279.765`, `deflexion_circular_grados: 67.0817`,
   `longitud_circular: 117.0796`, `espiral_entrada: {longitud: 40, parametro_a: 63.2456, theta_grados: 11.4592,
   xs: 39.8403, ys: 2.6591, p: 0.6657, k: 19.9734, progresiva_ts: 179.3609, progresiva_sc: 219.3609}` y `espiral_salida`
   igual con `progresiva_cs: 336.4406`, `progresiva_st: 376.4406`. Ni entrada nueva en el menú Deshacer ni archivo nuevo en
   `backups\`. Si sale «El enumerado … SpiralParamType … no tiene …» o «… SpiralType …», copiar la lista de valores
   del error: es lo que hay que anotar (el paso 2 no se puede hacer hasta corregir el nombre).

**E.2** ★ **Crear el eje con clotoides (AddFreeSCS).**
   Qué escribir: lo mismo sin `simular`.
   Qué debería ver: `ok: true`, `despues.existe: true`, `despues.longitud: 555.8015` (±0,01), `numero_curvas: 1`,
   `datos.curvas_con_espirales: 1`, `datos.curvas[0]` con `radio: 100`, `longitud: 197.0796`, `espiral_entrada: 40`,
   `espiral_salida: 40`, `progresiva_pc: 179.3609`, `progresiva_pt: 376.4406`; ningún aviso «Relectura del eje». Una
   entrada `Executefunction` («Grupo de comandos» en español) en el menú Deshacer y un archivo nuevo en `backups\` (o el
   reutilizado si el `.dwg` no cambió). Si responde «No se pudo crear la curva con espirales del PI 1 (…
   AddFreeSCS: …)», copiar el mensaje literal: es el fallo de `AddFreeSCS` (nada debe quedar escrito: `listar_alineamientos`
   sin `Eje 1`).

**E.3** ★ **Releer con `listar_pis`.**
   Qué escribir: `listar_pis` con `{"alineamiento": "Eje 1"}`.
   Qué debería ver: `numero_pi: 1`, `numero_curvas: 1`, `longitud: 555.8015`; en `pis[0]`: `radio: 100`,
   `longitud_curva: 117.0796` (solo el arco), `deflexion_grados: 67.0817` (el arco), `deflexion_total_grados: 90`,
   `progresiva_pc: 219.3609` (SC) y `progresiva_pt: 336.4406` (CS), `espiral_entrada: {progresiva_ts: 179.3609,
   progresiva_sc: 219.3609, longitud: 40, parametro_a: 63.2456}`, `espiral_salida: {progresiva_cs: 336.4406,
   progresiva_st: 376.4406, longitud: 40, parametro_a: 63.2456}`. En Civil 3D, Propiedades de alineación → Entidades: una
   «Espiral-Curva-Espiral» (SCS) con L1 = L2 = 40 y R = 100. Comprobar en el informe de Civil 3D que la espiral es
   **clotoide** (si fuera otro tipo, anotar el nombre de `SpiralType` usado).

**E.4** **`parametro_a`.**
   Qué escribir: `crear_alineamiento_desde_polilinea` con
   `{"nombre": "Eje 2", "vertices": [[1000,2400],[1300,2400],[1300,2700]], "radio": 100, "parametro_a": 60}`.
   Qué debería ver: `ok: true`, `despues.longitud: 556.0397`, `pis[0].espiral_entrada.longitud: 36`,
   `parametro_a: 60`, `tangente: 118.52`; en `listar_pis` de `Eje 2`: espirales de 36 m y `parametro_a: 60`. Una
   entrada de Deshacer.

**E.5** ★ **Espirales distintas por PI (asimétricas).**
   Qué escribir: `crear_alineamiento_desde_polilinea` con
   `{"nombre": "Eje 3", "vertices": [[1000,2800],[1300,2800],[1300,3100]], "radio": 100, "radios_por_pi": "[{\"pi\":1,\"espiral_entrada\":50,\"espiral_salida\":30}]"}`.
   Qué debería ver: `ok: true`, `pis[0].tangente: 125.3227`, `tangente_salida: 116.0281`, `progresiva_pc: 174.6773`,
   `progresiva_pt: 371.7569`, `despues.longitud: 555.7288`; en `listar_pis`: espiral de entrada 50 (`parametro_a: 70.7107`)
   y de salida 30 (`parametro_a: 54.7723`), `progresiva_ts: 174.6773`, `progresiva_st: 371.7569`. Es la prueba de que
   `spiral1Param` es la espiral de **entrada**: si salen al revés (30 y 50), la relectura da error «espiral de entrada
   de 30 m y se pidió 50 m».

**E.6** ★ **Una espiral solo de un lado.**
   Qué escribir: `crear_alineamiento_desde_polilinea` con
   `{"nombre": "Eje 4", "vertices": [[1000,3200],[1300,3200],[1300,3500]], "radio": 100, "radios_por_pi": "[{\"pi\":1,\"espiral_entrada\":0,\"espiral_salida\":40}]"}`.
   Qué debería ver (si Civil 3D acepta un parámetro 0 en `AddFreeSCS`): `ok: true`, `tangente: 100.6657`,
   `tangente_salida: 119.9734`, `despues.longitud: 556.4406`, y en `listar_pis` solo `espiral_salida` (40). Si responde
   «No se pudo crear la curva con espirales del PI 1 (… AddFreeSCS: …) … Civil 3D puede no aceptar una espiral de
   longitud 0 …», anotarlo con el mensaje literal: nada escrito, sin entrada de Deshacer nueva.

**E.7** **Curva que no cabe.**
   Qué escribir: `crear_alineamiento_desde_polilinea` con
   `{"nombre": "Eje 5", "vertices": [[1000,3600],[1300,3600],[1300,3900]], "radio": 300, "longitud_espiral": 40, "simular": true}`.
   Qué debería ver: `ok: true`, `numero_curvas: 0`, `pis[0].radio_aplicado: null`, `radio_maximo: 279.765` y en `avisos`
   «PI 1: la curva de radio 300 con espirales de 40 y 40 m no cabe (tangente de entrada 320.219 m y quedan 300 m antes
   del PI; tangente de salida 320.219 m y quedan 300 m después del PI); se deja sin curva. Radio máximo que cabría con
   esas espirales: 279.765.»

**E.8** **Errores sin tocar nada.**
   Qué escribir: el paso 1 con `"longitud_espiral": 40, "parametro_a": 60` (sin `simular`).
   Qué debería ver: `ok: false` con «Indica solo uno: 'longitud_espiral' … o 'parametro_a' …»; sin entrada de Deshacer, sin
   copia, `Eje 6` no existe. Con `"longitud_espiral": 60, "radio": 50` (las espirales giran más de 90°), simulado:
   `numero_curvas: 0` y aviso con «no queda arco circular».

**E.9** ★ **`editar_alineamiento reemplazar` con clotoides.**
   Qué escribir: `editar_alineamiento` con
   `{"accion": "reemplazar", "alineamiento": "Eje 1", "vertices": [[1000,2000],[1300,2000],[1300,2300]], "radio": 120, "longitud_espiral": 30, "confirmar": "Eje 1"}`
   (primero con `"simular": true`).
   Qué debería ver: en la simulación `datos.pis[0].espiral_entrada.longitud: 30` y `radio_aplicado: 120`; en la real
   `ok: true`, `despues.numero_curvas: 1` y `listar_pis` de `Eje 1` con radio 120 y espirales de 30. Una sola entrada de
   Deshacer; un `_.UNDO 1` deja `Eje 1` como en el paso 2 (radio 100, espirales de 40).

**E.10** ★ **Exportar sin cuadro (simulado).**
    Qué escribir: `landxml` con `{"accion": "exportar", "ruta": "C:\\Proyectos\\ejes.xml", "simular": true}`.
    Qué debería ver: `simulado: true`, `metodo: "api"`, `bytes_previstos` > 0, `alineamientos` con `Eje 1`…`Eje 4`, cada uno
    con `elementos` (`Eje 2`: `{"Line": 2, "Spiral": 2, "Curve": 1}`) y `pis` (numero 1, x 1300, radio 100, espirales);
    `C:\Proyectos\ejes.xml` **no** existe todavía; ningún cuadro de diálogo en Civil 3D; sin entrada de Deshacer ni copia.

**E.11** ★ **Exportar sin cuadro (real).**
    Qué escribir: lo mismo sin `simular`.
    Qué debería ver: `existe: true`, `bytes` > 0, `superficies_exportadas: 0`, ningún cuadro de diálogo, ninguna entrada
    nueva en Deshacer ni en `backups\`. Abrir `C:\Proyectos\ejes.xml` con el Bloc de notas: `<LandXML … version="1.2">`,
    `<Metric … linearUnit="meter" …>`, por eje `<Alignment name="Eje 2" length="556.0397…" staStart="0">` y en su
    `CoordGeom` `<Line>`, `<Spiral length="36" radiusStart="INF" radiusEnd="100" rot="ccw" spiType="clothoid">`,
    `<Curve rot="ccw" crvType="arc" radius="100" …>`, `<Spiral … radiusStart="100" radiusEnd="INF" …>`, `<Line>`. Repetir
    la llamada: `ok: false` con «Ya existe el archivo … Pasa sobrescribir=true …».

**E.12** **Exportar con perfiles.**
    Qué escribir: `crear_perfil_terreno_y_vista` no hace falta; crear una rasante con `crear_rasante` en `Eje 2`
    (`{"alineamiento": "Eje 2", "nombre": "Rasante 1", "pvis": "[{\"progresiva\":0,\"cota\":100},{\"progresiva\":250,\"cota\":105,\"longitud_curva\":80},{\"progresiva\":556,\"cota\":102}]"}`)
    y exportar con `{"accion": "exportar", "ruta": "C:\\Proyectos\\ejes2.xml", "alineamientos": "Eje 2"}`.
    Qué debería ver: en el archivo, dentro de `Eje 2`, `<Profile name="Eje 2"><ProfAlign name="Rasante 1">` con
    `<PVI>0 100</PVI>`, `<ParaCurve length="80">250 105</ParaCurve>` y `<PVI>556 102</PVI>`;
    `alineamientos[0].perfiles: [{"nombre": "Rasante 1", "pvis": 3}]`.

**E.13** ★ **Importar con espirales (ida y vuelta).**
    Qué abrir: un dibujo nuevo genérico guardado como `C:\Proyectos\prueba_clotoides_2.dwg`.
    Qué escribir: `landxml` con `{"accion": "importar", "ruta": "C:\\Proyectos\\ejes2.xml", "tipo_alineamiento": "eje", "simular": true}` y después sin `simular`.
    Qué debería ver: simulación con `lista[0].pis[0]` (el plan: `x: 1300`, `y: 2400`, `radio_aplicado: 100`,
    `espiral_entrada.longitud: 36`, `espiral_salida.longitud: 36`, `tangente: 118.52`), `longitud_calculada: 556.0397` y
    `como_se_crea: "PI + radio + espirales (…)"`; la real con
    `ok: true`, `despues.lista[0]` con `longitud` = `longitud_archivo` (±0,01), `curvas_y_pis_coinciden: true`, `perfiles:
    ["Rasante 1"]`. `listar_pis` de `Eje 2` igual que en el dibujo de origen (paso 4). Una entrada de Deshacer y copia en
    `backups\`; un `_.UNDO 1` quita el eje.

**E.14** **Importar lo que no se puede.**
    Qué escribir: `landxml importar` de un LandXML genérico con dos `Curve` seguidas entre dos `Line` y alguna `Spiral`
    (o con una `Spiral spiType="bloss"`), con `simular: true`.
    Qué debería ver: `avisos` con «'Eje X' no se importa: en el PI 1 (…): curvas compuestas o inversas sin recta entre
    ellas. Las espirales se importan en la secuencia recta–espiral–curva–espiral–recta …» (o «… solo se importan
    clotoides (clothoid)»); ese eje no aparece en `lista`; si no queda ninguno, `ok: false` con «No queda ningún
    alineamiento que importar (mira 'avisos').».

**E.15** **`metodo = cuadro` sigue como en la 1.25.**
    Qué escribir: `landxml` con `{"accion": "exportar", "metodo": "cuadro", "ruta": "C:\\Proyectos\\ejes_cuadro.xml"}`.
    Qué debería ver: se abre el cuadro de `LANDXMLOUT` como en la 1.25 (`estado`, `existe`, `nota`).

### P. Polilíneas (B-5.1: herramienta nueva `polilinea`)

Dibujo genérico: una copia de un dibujo de prueba con el eje `Eje 1` (de 0 a unos 500 m, con al menos una curva), la
superficie TIN `Terreno` que lo cubre, la rasante `Rasante 1` del eje y el peralte aplicado con `aplicar_peralte`
(compruébalo con `listar_peralte`: `tiene_peralte: true`). Los pasos decisivos van con ★. Antes de cada escritura
real, la simulación; después, la línea literal de `mcp_log.jsonl` con `Get-Content -Encoding UTF8`.

**P.1** ★ **vertices 2D cerrada.** Qué escribir: `polilinea` `{"accion":"vertices","vertices":"[[1000,2000],[1100,2000],[1100,2050],[1000,2050],[1000,2000]]","cerrada":true,"capa":"Contornos","simular":true}` y después lo mismo sin `simular`.
   Qué debería ver: en la simulación `simulado: true`, `despues.tipo: "2d"`, `n_vertices: 4`, `cerrada: true`, `longitud: 300`, `primer_punto: [1000, 2000, 0]`, `ultimo_punto: [1000, 2050, 0]` y el aviso «El último vértice repite el primero…»; ni copia ni entrada en Deshacer. En la real, `simulado: false`, `despues.handle` (hexadecimal), `despues.capa: "Contornos"`, `capa_existe: true` (en `cambios` si la capa no existía) y la misma geometría; un rectángulo cerrado de 100 × 50 en pantalla (`LIST` lo da como LWPOLYLINE cerrada en la capa `Contornos`); una entrada «Grupo de comandos» en Deshacer y un `.dwg` nuevo (o reutilizado) en `backups\`.
**P.2** **vertices 3D.** Qué escribir: `{"accion":"vertices","vertices":"[[1000,2000,100],[1100,2000,102],[1200,2010,101]]"}`.
   Qué debería ver: `tipo: "3d"`, `n_vertices: 3`, `cerrada: false`, `capa: "MCP_POLILINEAS"`, `longitud: 200.5237`, `primer_punto: [1000, 2000, 100]`, `ultimo_punto: [1200, 2010, 101]`; `LIST` da una polilínea 3D con esas z.
**P.3** ★ **desde_eje, cota superficie.** Qué escribir: `{"accion":"desde_eje","eje":"Eje 1","desplazamiento":-12,"desde":0,"hasta":200,"paso":5,"cota":"superficie","superficie":"Terreno"}` (primero con `simular`).
   Qué debería ver: `tipo: "3d"`, `n_vertices: 41`, `datos.calculo.progresivas: 41`, `muestra` con pk 0 … 200; la polilínea 3D a 12 m a la izquierda del eje, pegada al terreno. Comprobación: `pk_a_punto` (`Eje 1`, pk 100, desplazamiento −12) y `cota_superficie` en ese x, y deben dar el vértice de pk 100 de `muestra` (o un `ID` sobre el vértice) a ±0,001.
**P.4** ★ **desde_eje, rasante + peralte.** Qué escribir: `{"accion":"desde_eje","eje":"Eje 1","desplazamiento":-8.4,"paso":0.25,"cota":"rasante","perfil":"Rasante 1","peralte":true,"simular":true}` y luego real.
   Qué debería ver: `datos.calculo.segmento: "LeftOutLaneCrossSlope"` (o el nombre real del carril exterior izquierdo), `progresivas_criticas_en_rango` igual al número de progresivas críticas de `listar_peralte` dentro del eje, y `comprobacion_peralte.diferencia_maxima` ≤ 0,05 sin aviso. Comprobación a mano en un pk en mitad de una transición (por ejemplo entre `EndNormalCrown` y `BeginFullSuper`): z = cota de `pk_a_punto` con `perfil` + pendiente de `listar_peralte` con `progresivas` en ese pk / 100 × 8,4, a ±0,001 (si Civil 3D suaviza, la diferencia la explica `comprobacion_peralte`). Ver también que en cada progresiva crítica hay un vértice.
**P.5** **desde_eje, rasante + pendiente transversal.** Qué escribir: `{"accion":"desde_eje","eje":"Eje 1","desplazamiento":3.6,"cota":"rasante","perfil":"Rasante 1","pendiente_transversal":-2,"progresivas_extra":"[105.2, 230]"}`.
   Qué debería ver: z = rasante − 0,072 en todos los vértices; pk 105.2 y 230 en la lista de vértices (`muestra` no siempre los trae: compruébalo con `ID` o con `LIST`).
**P.6** **desde_eje, cota constante.** Qué escribir: `{"accion":"desde_eje","eje":"Eje 1","desplazamiento":5,"desde":0,"hasta":100,"paso":10,"cota":"constante","valor_cota":100}`.
   Qué debería ver: `n_vertices: 11`, todas las z en 100; `longitud` ≈ 100 si el tramo es recto.
**P.7** ★ **Vértices sin cota.** Qué escribir: el paso 3 con un `desplazamiento` que salga de `Terreno` en parte del tramo; luego con `"omitir_sin_cota": true`.
   Qué debería ver: primero error «N vértice(s) sin cota (fuera de la superficie 'Terreno'), en 0+…, …. No se crea nada. …», sin copia ni entrada en Deshacer (comprobación previa); después `ok` con el aviso «Se omitieron N vértice(s) sin cota…» y `calculo.omitidas_sin_cota: N`.
**P.8** ★ **Como objetivo de corredor.** `asignar_objetivos` acepta polilíneas por handle (`ResolverObjetivo` → `IntentarHandle`) en objetivos de desplazamiento y de elevación. Qué escribir: `asignar_objetivos` `{"corredor":"Corredor 1","asignaciones":"[{\"linea_base\":\"<la de listar_corredores>\",\"region\":\"0\",\"subensamblaje\":\"<pieza izquierda>\",\"tipo\":\"desplazamiento\",\"objetivo\":\"<handle del paso 4>\"},{\"linea_base\":\"…\",\"region\":\"0\",\"subensamblaje\":\"<pieza izquierda>\",\"tipo\":\"elevacion\",\"objetivo\":\"<handle del paso 4>\"}]"}` y `reconstruir_corredor`.
   Qué debería ver: `ok`, `listar_objetivos` con `tipo: "polilinea"` y `handle` igual al de la polilínea; tras reconstruir, `seccion_corredor` en un pk del tramo con el punto del borde a −8,4 y la z de la polilínea (±0,001).
**P.9** **Como rotura y contorno.** Qué escribir: `superficie` `{"accion":"rotura","superficie":"<TIN de prueba>","polilineas":"[\"<handle del paso 2>\"]"}` y `superficie` `{"accion":"contorno","superficie":"<TIN de prueba>","poligono":"<handle del paso 1>","tipo":"ocultar"}`.
   Qué debería ver: `n_lineas_rotura` +1 y `n_contornos` +1; `cota_superficie` dentro del rectángulo del paso 1 da error (oculto).
**P.10** ★ **Deshacer.** Sin zoom entre medias, `_.UNDO 1` después del paso 6: la polilínea desaparece (`ID`/`LIST` sobre su handle ya no la encuentra; `polilinea` no tiene lectura propia: usa `inventario_dibujo` o `_.SELECT` en la capa). Una sola entrada de Deshacer por llamada.
**P.11** **Errores sin tocar nada.** `{"accion":"desde_eje","eje":"Eje 1","cota":"constante","valor_cota":1,"paso":0.05}` → «'paso' es 0.05 m; el mínimo es 0.1 m.»; `{"accion":"vertices","vertices":"[[0,0],[1,1]]","capa":"A*B"}` → «… lleva '*', que AutoCAD no admite …»; peralte en un eje sin peralte → «El eje 'Eje 2' no tiene peralte …». Ninguno deja copia ni entrada en Deshacer.

### R. Rasante en el mismo objeto (B-4.1: `editar_rasante` con `mismo_objeto`)

Sobre el dibujo de prueba de los requisitos: `Corredor 1` sobre `Eje 1` con una región (índice 0) y un carril que admita un
objetivo de elevación. Si el dibujo tiene una **intersección** (bordillos de retorno) o una **glorieta** de Vehicle
Tracking, mejor: paso R.8.

**R.0** **Preparación** (no se juzga). `crear_rasante` `{"alineamiento": "Eje 1", "nombre": "Rasante objetivo", "pvis":
   [{"progresiva": 0, "cota": 99.8}, {"progresiva": 400, "cota": 109.8, "longitud_curva": 120}, {"progresiva": 831.3274,
   "cota": 104.8}]}`. `listar_objetivos` `{"corredor": "Corredor 1", "linea_base": "<la de listar_corredores>",
   "region": "0"}` y elige un objetivo de tipo `elevacion` del carril izquierdo; `asignar_objetivos` con
   `{"corredor": "Corredor 1", "asignaciones": "[{\"region\":\"0\",\"subensamblaje\":\"<el de listar_objetivos>\",\"tipo\":\"elevacion\",\"objetivo\":\"Rasante objetivo\",\"alineamiento_del_perfil\":\"Eje 1\",\"parametro\":\"<el de listar_objetivos>\"}]"}`
   y `reconstruir_corredor`. Vuelve a `listar_objetivos` y **anota el `handle`** de `Rasante objetivo (Eje 1)`: es H.

**R.1** ★ **Simulación en el mismo objeto.** Qué escribir: `editar_rasante` `{"accion": "reemplazar", "alineamiento": "Eje 1",
   "perfil": "Rasante objetivo", "mismo_objeto": true, "pvis": [{"progresiva": 0, "cota": 99.8}, {"progresiva": 400,
   "cota": 110, "longitud_curva": 120}, {"progresiva": 600, "cota": 107.5, "longitud_curva": 80}, {"progresiva":
   831.3274, "cota": 104.8}], "simular": true}`. Qué debería ver: `simulado: true`; `accion` = «Reescribir en el mismo
   objeto (handle H, tipo FG) el perfil 'Rasante objetivo' del eje 'Eje 1' (reemplazar): vaciar sus 3 entidades con
   ProfileEntityCollection.Clear y poner 4 PVI y 2 curvas verticales (parábola simétrica), de 0 a 831.3274» (si no son 3
   entidades, anota cuántas); `antes.numero_pvis` 3 y `despues.numero_pvis` 4, `antes.pvis` y `despues.pvis` con las
   listas, `despues.tramos` (3) y `despues.curvas` (2); en `avisos`, «El perfil es objetivo en los corredores Corredor 1:
   como se reescribe en el mismo objeto, esos objetivos siguen apuntando a él...». Sin entrada nueva en el menú Deshacer
   ni archivo nuevo en `backups\`.

**R.2** ★ **Escritura real.** Qué escribir: los mismos `args` sin `simular`. Qué debería ver: `ok: true`;
   `result.datos.mismo_objeto: true`, `handle_antes` = `handle_despues` = H, `tipo: "FG"`, `tipo_despues: "FG"`,
   `vaciado: "ProfileEntityCollection.Clear"`, `entidades_quitadas: 3`, `objetivo_en_antes` y `objetivo_en_despues`
   = `["Corredor 1"]`, `siguiente_paso: "reconstruir_corredor en Corredor 1"`; `result.despues.numero_pvis: 4`,
   `numero_curvas: 2`; `result.copia.ruta` en `backups\` (archivo `prueba_126_<fecha>_editar_rasante.dwg`); una línea
   nueva en `mcp_log.jsonl` con `"ok":true`; **una** entrada nueva «Grupo de comandos» en el menú Deshacer.

**R.3** ★ **Relectura con otras herramientas.** `listar_pvis` `{"alineamiento": "Eje 1", "perfil": "Rasante objetivo"}`:
   4 PVI en 0, 400, 600 y 831.3274 con cotas 99.8, 110, 107.5 y 104.8 (±0,001), curvas de 120 y 80. `listar_objetivos`
   (los mismos args del paso 0): el carril sigue con el objetivo `Rasante objetivo (Eje 1)` y **el mismo handle H**.
   `listar_perfiles` `{"alineamiento": "Eje 1"}`: un solo `Rasante objetivo` (no hay copias «(nueva ...)» ni «(vieja ...)»).
   `reconstruir_corredor` `{"corredor": "Corredor 1"}`: `ok: true` y `esta_desactualizado: false`.

**R.4** ★ **Deshacer.** `ejecutar_comando` `{"comando": "_.UNDO 1"}` (sin zoom antes). Qué debería ver: `listar_pvis` vuelve a
   los 3 PVI del paso 0 y `listar_objetivos` sigue con el handle H. Si `_.UNDO 1` no devuelve los PVI, anótalo: es lo
   que más importa saber de `Clear`.

**R.5** **Plan B (`remove_at`).** Repite el paso 2 (simular y real) con `"metodo": "remove_at"`. Qué debería ver: lo mismo,
   con `vaciado: "ProfileEntityCollection.Remove/RemoveAt"` (o con `+ ProfilePVICollection.RemoveAt` si quedaron PVI:
   anótalo) y el handle H. Después `_.UNDO 1`.

**R.6** **Sin `mismo_objeto` sobre una rasante objetivo.** `editar_rasante` `{"accion": "mover_pvi", "alineamiento": "Eje 1",
   "perfil": "Rasante objetivo", "progresiva": 400, "cota": 110.5, "simular": true}`. Qué debería ver: la simulación de la
   1.25.0 (otra rasante), con el aviso «La rasante es objetivo (de elevación) en los corredores Corredor 1: la nueva es
   otro objeto y esos objetivos se pierden. Repite con mismo_objeto: true para que sigan apuntando a ella (1.26.0)...».
   No escribas.

**R.7** **Errores sin tocar nada** (ninguno deja copia ni entrada de Deshacer):
   - `{"accion": "reproyectar", "alineamiento": "Eje 1", "perfil": "Rasante 1", "alineamiento_nuevo": "Eje 2",
     "mismo_objeto": true, "simular": true}` → «'mismo_objeto' solo vale con las acciones que calculan una lista de PVI
     nueva (anadir_pvi, quitar_pvi, mover_pvi, longitud_curva, reemplazar). reproyectar pasa la rasante a otro eje, así que
     siempre es otro objeto.»
   - `{"accion": "mover_pvi", "alineamiento": "Eje 1", "perfil": "Rasante 1", "progresiva": 400, "cota": 110,
     "metodo": "remove_at", "simular": true}` → «'metodo' solo vale con mismo_objeto: true (es cómo se vacía el perfil
     antes de reescribirlo).»
   - ★ El perfil de terreno de `Eje 1` (el de tipo `EG` en `listar_perfiles`): `{"accion": "reemplazar", "alineamiento":
     "Eje 1", "perfil": "<perfil EG>", "mismo_objeto": true, "pvis": [[0, 100], [831.3274, 105]], "simular": true}` →
     «El perfil '<perfil EG>' es de terreno (tipo EG): sale de una superficie y no tiene PVI de diseño, así que
     editar_rasante no lo toca. ...».

**R.8** ★ **Bordillo de retorno de una intersección** (si el dibujo la tiene; si no, márcalo «no aplica»). Con
   `listar_alineamientos` busca el eje de un retorno y con `listar_perfiles` su perfil; anota el `tipo` literal (en 2027 el enumerado tiene `CurbReturnProfile`).
   - 8a. `{"accion": "reemplazar", "alineamiento": "<eje del retorno>", "perfil": "<su perfil>", "pvis": <lista>,
     "simular": true}` **sin** `mismo_objeto` → «El perfil '<su perfil>' es de tipo <tipo> (no es una rasante FG):
     editar_rasante no crea otro perfil en su lugar, porque se perderían su tipo y los objetivos que apuntan a él. Repite
     con mismo_objeto: true para reescribir sus PVI en el mismo objeto (mismo handle).»
   - 8b. `<lista>`: un PVI **cada 1 m** desde el inicio hasta el final del eje del retorno (el último en el final exacto),
     con la cota que da hoy el perfil en cada progresiva (`listar_pvis`) menos 0,05 m: `[[inicio, z0], [inicio + 1, z1],
     ..., [fin, zn]]`, sin curvas. Simula con `"mismo_objeto": true`: `accion` con el handle y el tipo del retorno,
     `despues.numero_pvis` = número de la lista, `numero_curvas` 0, y el aviso «El perfil es de tipo <tipo> (no FG): se
     reescribe en el mismo objeto...».
   - 8c. Real: `ok: true`, `handle_antes` = `handle_despues`, `tipo_despues` igual a `tipo` (sin el aviso «era de tipo»),
     `objetivo_en_despues` igual que `objetivo_en_antes`; `listar_objetivos` del corredor de la intersección sigue con el
     perfil y el mismo handle; `listar_pvis` con todos los PVI (±0,001); anota los ms. Después `_.UNDO 1` y comprueba que
     vuelve el perfil anterior.
   - 8d. Si la glorieta tiene «Niveles ajustados»: lo mismo (8a–8c) con su perfil y anota su `tipo`.
   - 8e. Si 8c falla en el vaciado con `clear`, repite 8c con `"metodo": "remove_at"` y copia los dos errores literales.

### N. Reemplazar una pieza de ensamblaje (B-7.1: `crear_ensamblaje` con `accion=reemplazar_pieza`)

Sobre el dibujo de prueba de los requisitos (con un eje, su rasante y `Corredor 1`). Si una clase de la paleta no existe
con ese nombre, usa la que dé el paso N.1 y anótalo.

**N.1** **Qué escribir**: `listar_paleta_subensamblajes` `{"buscar":"Curb","parametros":true}`.
   **Qué debería ver**: `Subassembly.BasicCurb` y `Subassembly.BasicCurbAndGutter` con sus claves. Anotar las claves
   **comunes** (serán `parametros_copiados`) y las que solo tiene cada una (`por_defecto` y `perdidos`).
**N.2** **Qué escribir**: `crear_ensamblaje` (real, `simular=false`) dos veces:
   `{"nombre":"Ensamblaje 1","piezas":"[{\"id\":\"carril_d\",\"clase\":\"Subassembly.BasicLane\",\"lado\":\"derecha\",\"grupo\":\"Derecha\"},{\"id\":\"bordillo_d\",\"clase\":\"Subassembly.BasicCurb\",\"lado\":\"derecha\"},{\"id\":\"berma_d\",\"clase\":\"Subassembly.BasicShoulder\",\"lado\":\"derecha\"},{\"id\":\"carril_i\",\"clase\":\"Subassembly.BasicLane\",\"lado\":\"izquierda\",\"grupo\":\"Izquierda\"},{\"id\":\"bordillo_i\",\"clase\":\"Subassembly.BasicCurb\",\"lado\":\"izquierda\"}]"}`
   y `{"nombre":"Ensamblaje 2","piezas":"[{\"id\":\"carril_d\",\"clase\":\"Subassembly.BasicLane\",\"lado\":\"derecha\",\"grupo\":\"Derecha\"},{\"id\":\"bordillo_d\",\"clase\":\"Subassembly.BasicCurb\",\"lado\":\"derecha\"}]"}`.
   Después `asignar_ensamblaje_region` `{"corredor":"Corredor 1","linea_base":"<la de listar_corredores>","region":"0","ensamblaje":"Ensamblaje 1"}` y `reconstruir_corredor` `{"corredor":"Corredor 1"}`.
   **Qué debería ver**: `listar_ensamblajes` con las dos piezas `BasicCurb` y `berma_d` enganchada en
   `Ensamblaje 1 - bordillo_d`; `Ensamblaje 1` usado en `Corredor 1`.
**N.3** ★ **Pieza que no existe** — **Qué escribir**: `crear_ensamblaje`
   `{"accion":"reemplazar_pieza","ensamblaje":"Ensamblaje 2","pieza":"Ensamblaje 2 - no_existe","clase":"Subassembly.BasicCurbAndGutter"}`.
   **Qué debería ver**: error literal que empieza «El ensamblaje 'Ensamblaje 2' no tiene la pieza
   'Ensamblaje 2 - no_existe'. Sus piezas: Ensamblaje 2 - carril_d (Subassembly.BasicLane, derecha, grupo 'Derecha');
   Ensamblaje 2 - bordillo_d (Subassembly.BasicCurb, derecha, grupo 'Derecha'). No se cambió nada. Usa
   listar_ensamblajes.». Ningún archivo nuevo en `backups\`, ninguna entrada nueva en el menú Deshacer, una línea con
   `"ok": false` en `mcp_log.jsonl`. Repetir con `"ensamblaje":"todos","clase_actual":"Subassembly.NoExiste"` →
   «Ningún ensamblaje del dibujo tiene piezas de la clase 'Subassembly.NoExiste'. Piezas por ensamblaje: ...».
**N.4** ★ **Simulación** — **Qué escribir**: `crear_ensamblaje`
   `{"accion":"reemplazar_pieza","ensamblaje":"todos","clase_actual":"Subassembly.BasicCurb","clase":"Subassembly.BasicCurbAndGutter","simular":true}`.
   **Qué debería ver**: `simulado: true`; `antes` con `"Ensamblaje 1 / grupo 1 'Derecha' / pieza 2": "Ensamblaje 1 - bordillo_d"`,
   `"Ensamblaje 1 / grupo 2 'Izquierda' / pieza 2": "Ensamblaje 1 - bordillo_i"` y
   `"Ensamblaje 2 / grupo 1 'Derecha' / pieza 2": "Ensamblaje 2 - bordillo_d"`; `despues` con
   `Ensamblaje 1 - BasicCurbAndGutter`, `Ensamblaje 1 - BasicCurbAndGutter_i` y `Ensamblaje 2 - BasicCurbAndGutter`;
   `datos.no_coincide: []`; en cada `datos.reemplazos[]`: `pieza_nueva.clase` `Subassembly.BasicCurbAndGutter`, el
   `lado` de la vieja, `orden: 2`, `engancha_en` el carril de su lado, `parametros_copiados` = las claves comunes del
   paso 1, `por_defecto` y `perdidos` con el resto; en el de `bordillo_d` de `Ensamblaje 1`,
   `piezas_enganchadas: ["Ensamblaje 1 - berma_d"]`; `corredores_afectados` con
   `{"corredor":"Corredor 1", ..., "ensamblaje":"Ensamblaje 1"}` y su aviso. `datos.copia` con la ruta en `backups\`
   (`..._crear_ensamblaje.dwg`; reutilizada si el `.dwg` no cambió) y una entrada «Grupo de comandos» en Deshacer (sin
   efectos), como la simulación de crear.
   **Anotar** `ajustes_tras_reemplazar` (vacío = `ReplaceSubassembly` respeta lado y parámetros) y
   `pieza_vieja.borrada_del_dibujo` / `en_un_ensamblaje`.
   ★ Justo después, `listar_ensamblajes`: **nada cambió** (siguen `bordillo_d`/`bordillo_i`, ninguna
   `BasicCurbAndGutter`). Si cambió algo, `ReplaceSubassembly` no se deshace al abortar: parar y avisar.
**N.5** ★ **Reemplazo real** — **Qué escribir**: lo mismo con `"simular":false`.
   **Qué debería ver**: `simulado: false`, `cambios` con las tres posiciones, `antes`/`despues` como en el paso 4,
   `copia` con la ruta en `backups\`, los mismos `datos.reemplazos[]` y `corredores_afectados`. Una sola entrada nueva
   «Grupo de comandos» en el menú Deshacer.
**N.6** ★ **Relectura independiente** — `listar_ensamblajes`: en `Ensamblaje 1`, grupo `Derecha`: `carril_d`,
   `Ensamblaje 1 - BasicCurbAndGutter` (`clase` `Subassembly.BasicCurbAndGutter`, `lado` derecha, `engancha_en`
   `Ensamblaje 1 - carril_d`), `berma_d` con `engancha_en` `Ensamblaje 1 - BasicCurbAndGutter`; grupo `Izquierda`:
   `carril_i` y `Ensamblaje 1 - BasicCurbAndGutter_i` (izquierda). En `Ensamblaje 2`, `Ensamblaje 2 - BasicCurbAndGutter`.
   Ningún `bordillo_*`. Mirar en el Prospector (Subensamblajes) si los `bordillo_*` viejos siguen sueltos y anotarlo.
**N.7** **Corredor** — `estado_corredor` `{"corredor":"Corredor 1"}` → desactualizado; `reconstruir_corredor` → ok;
   `seccion_corredor` en una progresiva → la pieza nueva con sus códigos (los de cuneta y bordillo). En pantalla, la
   sección del corredor con la cuneta.
**N.8** ★ **Deshacer** — `_.UNDO 1` sin zoom ni encuadre entre medias (con `ejecutar_comando` o a mano) y `listar_ensamblajes`:
   vuelven `bordillo_d`/`bordillo_i` en su sitio, con `berma_d` enganchada en `bordillo_d`, y ninguna `BasicCurbAndGutter`.
**N.9** **Parámetros pedidos sin conservar** — `crear_ensamblaje`
   `{"accion":"reemplazar_pieza","ensamblaje":"Ensamblaje 2","pieza":"Ensamblaje 2 - bordillo_d","clase":"Subassembly.BasicCurbAndGutter","parametros":"{\"<una clave double de BasicCurbAndGutter del paso 1>\":0.5}","conservar_parametros":false,"simular":true}`.
   **Qué debería ver**: `parametros_pedidos` con esa clave en 0.5; `parametros_copiados: {}`; en `perdidos`, las claves
   comunes con `"motivo": "conservar_parametros=false"`. Con una clave que no existe, error «Ensamblaje 'Ensamblaje 2',
   pieza 'Ensamblaje 2 - bordillo_d': Pieza nueva: La pieza no tiene el parámetro '...'. Parámetros (clave (nombre
   visible)): ...».
**N.10** ★ **PKT por versión** — `generar_pkt` dos veces, `C:\Proyectos\BordilloA.pkt` y `C:\Proyectos\BordilloB.pkt`, con
    `{"nombre":"BordilloPruebaA","parametros":[{"nombre":"Alto","tipo":"double","por_defecto":0.15},{"nombre":"Ancho","tipo":"double","por_defecto":0.15}],"pasos":[{"punto":"P1","codigos":["Bordillo"]},{"punto":"P2","desde":"P1","dx":"0","dy":"Alto"},{"punto":"P3","desde":"P2","dx":"Ancho","dy":"0"},{"enlace":"L1","de":"P1","a":"P2","codigos":["Top"]},{"enlace":"L2","de":"P2","a":"P3","codigos":["Top"]}]}`
    y la B igual con `"nombre":"BordilloPruebaB"`, `Alto` 0.20 y un tercer parámetro `{"nombre":"Bisel","tipo":"double","por_defecto":0.02}`.
    `crear_ensamblaje` `Ensamblaje 3` con `carril_d` (BasicLane, grupo `Derecha`) y
    `{"id":"bordillo_d","pkt":"C:\\Proyectos\\BordilloA.pkt","lado":"derecha","parametros":{"Alto":0.18}}`. Después
    `{"accion":"reemplazar_pieza","ensamblaje":"Ensamblaje 3","pkt_actual":"BordilloA.pkt","pkt":"C:\\Proyectos\\BordilloB.pkt","simular":true}`.
    **Qué debería ver**: `parametros_copiados` `{"Alto": 0.18, "Ancho": 0.15}`, `por_defecto` `{"Bisel": 0.02}`,
    `perdidos: []`, `no_coincide: []`. Si responde «Ningún ensamblaje del dibujo tiene piezas del PKT 'BordilloA.pkt'»,
    **copiar el `origen:` de la pieza** del mensaje: es lo que trae `ProjectOrAssemblyName` (decide cómo buscar por PKT).
    Repetir con `"simular":false` y `listar_ensamblajes`.

### Informe de la parte A

Archivo: `herramientas-dev/informes/informe_validacion_126_<AAAAMMDD>.md`, sin nombres ni coordenadas de obra. Por cada
paso: pasa / no pasa, la respuesta literal de los pasos ★ y la línea de `mcp_log.jsonl` de los que fallen. Anota además
lo que la parte A deja por saber de la API (`BRECHAS_REPLICA_DISENO_126.md`, sección 5): si `DEMFileName` se puede
cambiar, hacia dónde mueve `MoveUp`, si `AddFreeSCS` acepta una espiral de un solo lado, si `Clear()` vacía un perfil de
bordillo de retorno, qué hace `ReplaceSubassembly` con la pieza vieja y qué trae `ProjectOrAssemblyName` en un PKT.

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
| 1.1 | Crear `Terreno` desde el DEM de `entradas/` (`superficie` `accion=crear` y después `accion=dem`; B-1.1, pasos S) | Mismo número de puntos y misma extensión; malla de 200 puntos con `cota_superficie` en lote: diferencia 0,000 m |
| 1.2 | Insertar la imagen de fondo con su georreferencia (B-2.1) | Esquinas de la imagen iguales a la referencia (±0,01 m) |

## Fase 2: ejes

| Paso | Qué se pide | Criterio |
|---|---|---|
| 2.1 | `Eje principal` con clotoides, desde vértices + radios + longitudes de espiral (`crear_alineamiento_desde_polilinea` con `longitud_espiral`/`parametro_a` o `espiral_entrada`/`espiral_salida` por PI) o desde LandXML (`landxml` `accion=importar`; el de la referencia con `accion=exportar`, sin cuadro) (B-3.1/3.2/3.3, pasos E) | `listar_pis`: cada PI ±0,001 m; radio ±0,001 m; longitud de espiral ±0,001 m; longitud total ±0,01 m |
| 2.2 | Ejes secundarios y ejes auxiliares (bordes de isla, acuerdos) | Igual que 2.1 |
| 2.3 | `comparar_con_ortofoto verificar` sobre el eje principal | Mismo resultado que en la referencia (desviaciones ±0,05 m) |

## Fase 3: perfiles

| Paso | Qué se pide | Criterio |
|---|---|---|
| 3.1 | `crear_perfil_terreno_y_vista` de cada eje | Mismas progresivas inicial y final; cota del terreno en 20 progresivas ±0,001 m |
| 3.2 | `crear_rasante` de cada eje con los PVI del inventario | `listar_pvis`: progresiva ±0,001 m, cota ±0,001 m, longitud de curva ±0,01 m |
| 3.3 | Perfiles de bordillo de retorno y de «Niveles ajustados» con `editar_rasante` `accion=reemplazar` y `mismo_objeto: true` (B-4.1, pasos R) | `listar_pvis` igual que la referencia; los objetivos del corredor siguen apuntando al perfil (mismo handle) |

## Fase 4: peralte y bordes

| Paso | Qué se pide | Criterio |
|---|---|---|
| 4.1 | `aplicar_peralte` con la norma (o con los valores del inventario) | `listar_peralte`: progresivas críticas ±0,01 m, pendientes ±0,01 % |
| 4.2 | `crear_bordes_calzada` (con entrada y salida distintas donde la referencia las tiene, B-6.1) | `listar_bordes_calzada`: desplazamiento y rangos de ensanchamiento ±0,01 m |

## Fase 5: ensamblajes

| Paso | Qué se pide | Criterio |
|---|---|---|
| 5.1 | `crear_ensamblaje` de cada ensamblaje del inventario (piezas de paleta y PKT de `entradas/`) | `listar_ensamblajes`: mismas piezas, clase, lado, enganche y parámetros (±0,0001) |
| 5.2 | `crear_ensamblaje` `accion=reemplazar_pieza` de una pieza por su versión PKT nueva (`pkt_actual` y `pkt`; B-7.1, pasos N) | La pieza cambia; enganche y parámetros comunes iguales |

## Fase 6: corredores

| Paso | Qué se pide | Criterio |
|---|---|---|
| 6.1 | `crear_corredor` de cada corredor, con su plan de regiones (`regiones: [...]`) | `listar_regiones`: mismos rangos (±0,001 m), ensamblaje, frecuencias y estaciones adicionales |
| 6.2 | Objetivos de cada región (`asignar_objetivos`), incluidas las polilíneas 3D de borde (`polilinea` `accion=desde_eje`; B-5.1, pasos P) | `listar_objetivos`: mismos objetivos por pieza |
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
| 8.3 | Superficies por capa: pegar y `superficie` `accion=elevar` (B-8.2, pasos S), huella de pavimento (B-8.5) como contorno | Mismo número de contornos; área de la huella ±0,1 m² |
| 8.4 | Superficies de volumen (`calcular_volumenes`) y contornos en ellas si hace falta (`superficie` `accion=contorno` en el VOL, con `poligono` o `vertices`; B-8.1, pasos S) | Corte, relleno y neto de cada VOL ±0,5 % frente a la referencia; ocultaciones del puente iguales |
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
