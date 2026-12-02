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
   `listar_alineamientos` busca el eje de un retorno y con `listar_perfiles` su perfil; anota el `tipo` literal (¿`CurbReturn`?).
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
