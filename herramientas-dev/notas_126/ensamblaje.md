# Notas 1.26.0 — B-7.1: `crear_ensamblaje` con `accion=reemplazar_pieza`

Rama `tmp/126-ensamblaje`. Cambiar un subensamblaje por otro **sin cuadros de diálogo** (en obra se usó
`_AECCCHANGESUBASSEMBLY` 17 veces con cuadros manejados por mensajes de Windows). Código:
`ArbaMcp/Herramientas.Ensamblajes.Reemplazo.cs` (plugin), registro en `ArbaMcp/Herramientas.Ensamblajes.cs`, núcleo en
`ArbaMcp.Nucleo/EnsamblajeReemplazo.cs` con pruebas en `ArbaMcp.Pruebas/EnsamblajeReemplazoPruebas.cs`. Nada de esto se
ha probado en Civil 3D: todo lo que toca la API está **por verificar** (pasos del punto 4).

Para el integrador: estas notas sustituyen los cambios en los documentos compartidos, que no se tocaron (`CONTRATO.md`,
`LEEME.md`, `INSTRUCCIONES_AGENTE.md`, `miembros_por_verificar_civil3d.md`, `VALIDACION_*`). No se subió la versión.

## 1. `ArbaMcp/CONTRATO.md`

### 1a. Fila de `crear_ensamblaje` (tabla de escritura)

En la columna de **parámetros**, sustituir el principio `nombre*, piezas* (json; ...` por:

> accion (`crear` por defecto \| `reemplazar_pieza`). **Con `crear`**: nombre*, piezas* (json; por pieza id*, clase* o
> pkt* (ruta de un .pkt: `ImportSACSubassembly`), lado*, engancha_en, punto, grupo, parametros), punto_insercion (json
> `[x, y]`), tipo (...), estilo, estilo_codigos (...). **Con `reemplazar_pieza` (1.26.0)**: ensamblaje* (un nombre, una
> lista JSON `["Ensamblaje 1","Ensamblaje 2"]` o `todos`), exactamente uno de pieza (nombre del subensamblaje, el de
> `listar_ensamblajes`) \| clase_actual (`Subassembly.BasicCurb`, completa o corta) \| pkt_actual (nombre del archivo,
> con o sin `.pkt`, o ruta completa), clase (pieza nueva de la paleta) o pkt (ruta del .pkt de la pieza nueva; con
> `clase`, elige dentro de un PKT que trae varias), parametros (json, de la pieza nueva), conservar_parametros (boolean,
> por defecto `true`). simular

(`nombre` y `piezas` dejan de llevar `*` en el esquema: siguen siendo obligatorios con `accion=crear`, con el mismo
error «Falta el parámetro obligatorio 'nombre'».)

Al final de la columna de **qué hace / API**, añadir:

> **1.26.0 (B-7.1), `accion=reemplazar_pieza`**: cambia piezas de ensamblajes que ya existen sin cuadros de diálogo (en
> vez de `_AECCCHANGESUBASSEMBLY`). Elige las piezas por nombre, clase (`SubassemblyGenerator.MacroOrClassName`) o PKT
> (`SubassemblyGenerator.ProjectOrAssemblyName`); con ensamblajes nombrados, cada uno debe tener alguna y, con `todos`,
> se saltan los que no la tienen. Si una pieza pedida no existe: error con las piezas de cada ensamblaje y
> «Usa listar_ensamblajes», **sin tocar nada**. Por cada pieza sustituida: `ImportStockSubassembly` o
> `ImportSACSubassembly` con el nombre `<ensamblaje> - <clase corta>` (si ya existe, `_d`/`_i` y después `_2`, `_3`...),
> `Subassembly.Side` de la vieja, `Param*.Value` y `Assembly.ReplaceSubassembly(nueva, vieja)`. Parámetros
> (`ArbaMcp.Nucleo.ReemplazoPieza.PlanificarParametros`): los de `parametros` mandan (por clave o nombre visible); con
> `conservar_parametros`, los de la vieja con la **misma clave interna** y un **tipo compatible** se copian (mismo tipo;
> entero → número; número entero → entero sin lista; en las listas, la **opción por su nombre**, porque el número puede
> cambiar entre versiones); el resto toma el de la paleta; `Side` y `Version` no se tocan. Si `ReplaceSubassembly`
> cambia el lado o algún parámetro de la nueva, se vuelve a escribir en la misma transacción y se informa en
> `ajustes_tras_reemplazar`. Relee cada ensamblaje (`ReemplazoPieza.Comprobar`): la nueva en el **mismo grupo y
> posición**, con el lado de la vieja, la misma madre (`SubassemblyHookTo`; o su sustituta si también se cambió), la
> clase pedida (no en PKT) y los parámetros pedidos y copiados (±0,0001); la vieja fuera del ensamblaje; las piezas que
> colgaban de la vieja, ahora de la nueva; el mismo número de piezas. Si algo no coincide, error sin reintentar.
> `antes`/`despues` por posición (`<ensamblaje> / grupo <n> '<grupo>' / pieza <n>` → nombre); `datos.reemplazos[]` con
> `pieza_vieja` (nombre, clase, lado, engancha_en, parametros, `borrada_del_dibujo`, `en_un_ensamblaje`), `pieza_nueva`
> (nombre, clase, lado, grupo, orden, engancha_en, punto_enganche, `parametros_pedidos`, `parametros_copiados`,
> `por_defecto`), `perdidos` (clave, tipo, valor_vieja, motivo), `motivos_por_defecto`, `piezas_enganchadas` y
> `ajustes_tras_reemplazar`; `datos.no_coincide`; y `corredores_afectados` (ensamblaje, corredor, línea base, región),
> como `cambiar_parametros_subensamblaje`: quedan desactualizados (`reconstruir_corredor` después). No borra la pieza
> vieja si Civil 3D la deja en el dibujo. La simulación, como la de crear, corre en contexto Documento: importa y
> reemplaza en una transacción que se aborta (con copia y su propia entrada en Deshacer); la comprobación previa de la
> escritura real solo lee (elige las piezas y valida los valores pedidos con la paleta). Con `accion=crear`, un
> parámetro de `reemplazar_pieza` es error (falta `accion`), y al revés. Fuera de alcance: reenlazar rutas de PKT.

En la regla 9 de «Contextos» («Simulación en contexto Documento (desde 1.23.0, solo `crear_ensamblaje`)») añadir:
«desde 1.26.0 también con `accion=reemplazar_pieza`: importa la pieza nueva y llama a `ReplaceSubassembly` antes de
abortar».

### 1b. Ejemplo `curl` (junto al de `crear_ensamblaje`)

```powershell
curl.exe -X POST $u @h -d '{"tool":"crear_ensamblaje","args":{"accion":"reemplazar_pieza","ensamblaje":"todos","clase_actual":"Subassembly.BasicCurb","clase":"Subassembly.BasicCurbAndGutter","simular":true}}'
curl.exe -X POST $u @h -d '{"tool":"crear_ensamblaje","args":{"accion":"reemplazar_pieza","ensamblaje":"[\"Ensamblaje 1\",\"Ensamblaje 2\"]","pkt_actual":"BordilloA.pkt","pkt":"C:\\Proyectos\\BordilloB.pkt","parametros":"{\"Alto\":0.2}","simular":true}}'
```

## 2. `PuenteMcp/INSTRUCCIONES_AGENTE.md` (líneas cortas)

- Para cambiar una pieza de ensamblajes que ya existen (por ejemplo el bordillo por su versión nueva en todos), usa
  `crear_ensamblaje` con `accion=reemplazar_pieza` (simulado primero); nunca `_AECCCHANGESUBASSEMBLY` con `ejecutar_comando`.
- Después de reemplazar, enseña al usuario `por_defecto` y `perdidos`; en cada `corredores_afectados`:
  `reconstruir_corredor`, `estado_corredor` y `listar_objetivos` (los objetivos de la pieza vieja pueden no pasar a la nueva).

## 3. Miembros de la API nuevos (para `miembros_por_verificar_civil3d.md`, sección 1.26.0)

| Miembro | Firma (catálogo `memoria-firma`) | Confirmado en el catálogo | Estado | Qué hay que verificar |
|---|---|---|---|---|
| `Assembly.ReplaceSubassembly` | `void ReplaceSubassembly(ObjectId subassemblyId, ObjectId targetSubassemblyId)` | sí (sin descripción) | por verificar | Se llama `(nueva, vieja)` por el nombre de los argumentos, como `InsertSubassemblyBefore(subassemblyId, targetSubassemblyId)`. Qué hace con la vieja (¿la borra o la deja suelta?), con las piezas que colgaban de ella, con el lado y los parámetros de la nueva, y si se deshace al abortar la transacción (simulación) y con `_.UNDO 1` |
| `SubassemblyGenerator.ProjectOrAssemblyName` | `string ProjectOrAssemblyName { get; set; }` | sí | por verificar | Que en una pieza de Subassembly Composer traiga la ruta del `.pkt` (lo usa `pkt_actual`); en una de la paleta, qué trae |
| `Subassembly.IsFromSubassemblyComposer` | `bool IsFromSubassemblyComposer { get; }` | sí | por verificar | `true` en las piezas PKT |
| `Subassembly.HasParentAssembly` | `bool HasParentAssembly { get; }` | sí | por verificar | Solo informa de la pieza vieja tras el reemplazo (`en_un_ensamblaje`) |

Ya usados antes y sin cambios: `SubassemblyCollection.ImportStockSubassembly` / `ImportSACSubassembly` /
`GetSubassemblyIdsByName`, `Subassembly.Side` / `HasSide` / `SubassemblyHookTo` / `GeometryGenerator`,
`Param*.Value`, `AssemblyGroup.GetSubassemblyIds`, `Assembly.Location`, `ObjectId.IsErased` (AutoCAD, estable). Los cuatro
nuevos están en `herramientas-dev/CompilarSinCivil/Stubs/Civil3D.cs`. Ningún valor de enumerado nuevo.

## 4. Validación en Civil 3D

**Qué abrir**: Civil 3D 2027 con una copia del dibujo de prueba guardada en disco (por ejemplo
`C:\Proyectos\prueba.dwg`) con un eje, su rasante y `Corredor 1`; el agente con el MCP `civil3d` conectado; PowerShell
para mirar `backups\` y `mcp_log.jsonl` (`Get-Content -Encoding UTF8`). Los pasos decisivos llevan ★. Si una clase de la
paleta no existe con ese nombre, usar la que dé el paso 1 y anotarlo.

1. **Qué escribir**: `listar_paleta_subensamblajes` `{"buscar":"Curb","parametros":true}`.
   **Qué debería ver**: `Subassembly.BasicCurb` y `Subassembly.BasicCurbAndGutter` con sus claves. Anotar las claves
   **comunes** (serán `parametros_copiados`) y las que solo tiene cada una (`por_defecto` y `perdidos`).
2. **Qué escribir**: `crear_ensamblaje` (real, `simular=false`) dos veces:
   `{"nombre":"Ensamblaje 1","piezas":"[{\"id\":\"carril_d\",\"clase\":\"Subassembly.BasicLane\",\"lado\":\"derecha\",\"grupo\":\"Derecha\"},{\"id\":\"bordillo_d\",\"clase\":\"Subassembly.BasicCurb\",\"lado\":\"derecha\"},{\"id\":\"berma_d\",\"clase\":\"Subassembly.BasicShoulder\",\"lado\":\"derecha\"},{\"id\":\"carril_i\",\"clase\":\"Subassembly.BasicLane\",\"lado\":\"izquierda\",\"grupo\":\"Izquierda\"},{\"id\":\"bordillo_i\",\"clase\":\"Subassembly.BasicCurb\",\"lado\":\"izquierda\"}]"}`
   y `{"nombre":"Ensamblaje 2","piezas":"[{\"id\":\"carril_d\",\"clase\":\"Subassembly.BasicLane\",\"lado\":\"derecha\",\"grupo\":\"Derecha\"},{\"id\":\"bordillo_d\",\"clase\":\"Subassembly.BasicCurb\",\"lado\":\"derecha\"}]"}`.
   Después `asignar_ensamblaje_region` `{"corredor":"Corredor 1","linea_base":"<la de listar_corredores>","region":"0","ensamblaje":"Ensamblaje 1"}` y `reconstruir_corredor` `{"corredor":"Corredor 1"}`.
   **Qué debería ver**: `listar_ensamblajes` con las dos piezas `BasicCurb` y `berma_d` enganchada en
   `Ensamblaje 1 - bordillo_d`; `Ensamblaje 1` usado en `Corredor 1`.
3. ★ **Pieza que no existe** — **Qué escribir**: `crear_ensamblaje`
   `{"accion":"reemplazar_pieza","ensamblaje":"Ensamblaje 2","pieza":"Ensamblaje 2 - no_existe","clase":"Subassembly.BasicCurbAndGutter"}`.
   **Qué debería ver**: error literal que empieza «El ensamblaje 'Ensamblaje 2' no tiene la pieza
   'Ensamblaje 2 - no_existe'. Sus piezas: Ensamblaje 2 - carril_d (Subassembly.BasicLane, derecha, grupo 'Derecha');
   Ensamblaje 2 - bordillo_d (Subassembly.BasicCurb, derecha, grupo 'Derecha'). No se cambió nada. Usa
   listar_ensamblajes.». Ningún archivo nuevo en `backups\`, ninguna entrada nueva en el menú Deshacer, una línea con
   `"ok": false` en `mcp_log.jsonl`. Repetir con `"ensamblaje":"todos","clase_actual":"Subassembly.NoExiste"` →
   «Ningún ensamblaje del dibujo tiene piezas de la clase 'Subassembly.NoExiste'. Piezas por ensamblaje: ...».
4. ★ **Simulación** — **Qué escribir**: `crear_ensamblaje`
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
5. ★ **Reemplazo real** — **Qué escribir**: lo mismo con `"simular":false`.
   **Qué debería ver**: `simulado: false`, `cambios` con las tres posiciones, `antes`/`despues` como en el paso 4,
   `copia` con la ruta en `backups\`, los mismos `datos.reemplazos[]` y `corredores_afectados`. Una sola entrada nueva
   «Grupo de comandos» en el menú Deshacer.
6. ★ **Relectura independiente** — `listar_ensamblajes`: en `Ensamblaje 1`, grupo `Derecha`: `carril_d`,
   `Ensamblaje 1 - BasicCurbAndGutter` (`clase` `Subassembly.BasicCurbAndGutter`, `lado` derecha, `engancha_en`
   `Ensamblaje 1 - carril_d`), `berma_d` con `engancha_en` `Ensamblaje 1 - BasicCurbAndGutter`; grupo `Izquierda`:
   `carril_i` y `Ensamblaje 1 - BasicCurbAndGutter_i` (izquierda). En `Ensamblaje 2`, `Ensamblaje 2 - BasicCurbAndGutter`.
   Ningún `bordillo_*`. Mirar en el Prospector (Subensamblajes) si los `bordillo_*` viejos siguen sueltos y anotarlo.
7. **Corredor** — `estado_corredor` `{"corredor":"Corredor 1"}` → desactualizado; `reconstruir_corredor` → ok;
   `seccion_corredor` en una progresiva → la pieza nueva con sus códigos (los de cuneta y bordillo). En pantalla, la
   sección del corredor con la cuneta.
8. ★ **Deshacer** — `_.UNDO 1` sin zoom ni encuadre entre medias (con `ejecutar_comando` o a mano) y `listar_ensamblajes`:
   vuelven `bordillo_d`/`bordillo_i` en su sitio, con `berma_d` enganchada en `bordillo_d`, y ninguna `BasicCurbAndGutter`.
9. **Parámetros pedidos sin conservar** — `crear_ensamblaje`
   `{"accion":"reemplazar_pieza","ensamblaje":"Ensamblaje 2","pieza":"Ensamblaje 2 - bordillo_d","clase":"Subassembly.BasicCurbAndGutter","parametros":"{\"<una clave double de BasicCurbAndGutter del paso 1>\":0.5}","conservar_parametros":false,"simular":true}`.
   **Qué debería ver**: `parametros_pedidos` con esa clave en 0.5; `parametros_copiados: {}`; en `perdidos`, las claves
   comunes con `"motivo": "conservar_parametros=false"`. Con una clave que no existe, error «Ensamblaje 'Ensamblaje 2',
   pieza 'Ensamblaje 2 - bordillo_d': Pieza nueva: La pieza no tiene el parámetro '...'. Parámetros (clave (nombre
   visible)): ...».
10. ★ **PKT por versión** — `generar_pkt` dos veces, `C:\Proyectos\BordilloA.pkt` y `C:\Proyectos\BordilloB.pkt`, con
    `{"nombre":"BordilloPruebaA","parametros":[{"nombre":"Alto","tipo":"double","por_defecto":0.15},{"nombre":"Ancho","tipo":"double","por_defecto":0.15}],"pasos":[{"punto":"P1","codigos":["Bordillo"]},{"punto":"P2","desde":"P1","dx":"0","dy":"Alto"},{"punto":"P3","desde":"P2","dx":"Ancho","dy":"0"},{"enlace":"L1","de":"P1","a":"P2","codigos":["Top"]},{"enlace":"L2","de":"P2","a":"P3","codigos":["Top"]}]}`
    y la B igual con `"nombre":"BordilloPruebaB"`, `Alto` 0.20 y un tercer parámetro `{"nombre":"Bisel","tipo":"double","por_defecto":0.02}`.
    `crear_ensamblaje` `Ensamblaje 3` con `carril_d` (BasicLane, grupo `Derecha`) y
    `{"id":"bordillo_d","pkt":"C:\\Proyectos\\BordilloA.pkt","lado":"derecha","parametros":{"Alto":0.18}}`. Después
    `{"accion":"reemplazar_pieza","ensamblaje":"Ensamblaje 3","pkt_actual":"BordilloA.pkt","pkt":"C:\\Proyectos\\BordilloB.pkt","simular":true}`.
    **Qué debería ver**: `parametros_copiados` `{"Alto": 0.18, "Ancho": 0.15}`, `por_defecto` `{"Bisel": 0.02}`,
    `perdidos: []`, `no_coincide: []`. Si responde «Ningún ensamblaje del dibujo tiene piezas del PKT 'BordilloA.pkt'»,
    **copiar el `origen:` de la pieza** del mensaje: es lo que trae `ProjectOrAssemblyName` (decide cómo buscar por PKT).
    Repetir con `"simular":false` y `listar_ensamblajes`.

## 5. Riesgos y dudas

- **La pieza vieja tras el reemplazo**: no se sabe si `ReplaceSubassembly` la borra o la deja suelta en el dibujo
  (Prospector → Subensamblajes). La herramienta **no la borra** (no se borran objetos sin pedirlo); lo dice en
  `pieza_vieja.borrada_del_dibujo` y `en_un_ensamblaje`. Si queda suelta, decidir en otra tarea si se limpia.
- **Orden de los argumentos de `ReplaceSubassembly`**: deducido del nombre (`subassemblyId` = la nueva,
  `targetSubassemblyId` = la sustituida). Si fuera al revés, la relectura lo detecta («la pieza vieja ... sigue en el
  ensamblaje», «la pieza nueva ... no está») y la simulación lo muestra en `no_coincide` sin cambiar nada.
- **Piezas enganchadas en la vieja**: si Civil 3D no las pasa a la nueva, error en la relectura. Se comprueba la
  madre, no el índice del punto: si el punto de enganche cambia (la nueva tiene otros puntos), no se detecta; mirarlo en
  `punto_enganche` de `listar_ensamblajes` y en pantalla.
- **Simulación**: corre `ReplaceSubassembly` dentro de una transacción que se aborta. Si eso no se deshace del todo, la
  simulación cambiaría el dibujo: por eso el paso 4 relee con `listar_ensamblajes`.
- **Objetivos de corredor**: se asignan por nombre de subensamblaje. La pieza nueva tiene otro nombre (`<ensamblaje> -
  <clase corta>`, no el de la vieja), así que los objetivos de la vieja casi seguro se pierden. Solo se avisa; reasignarlos
  sería otra tarea (pendiente). Lo mismo con recetas o `copiar_de` que citen el nombre viejo.
- **Copia por clave interna**: dos piezas pueden usar la misma clave con otro sentido o unidad; el valor se copia igual.
  Por eso la respuesta separa `parametros_copiados`, `por_defecto` y `perdidos` para que el usuario los revise.
- **`ajustes_tras_reemplazar`**: si `ReplaceSubassembly` cambia el lado o algún parámetro, se vuelve a escribir en la
  misma transacción (no es un reintento: la verificación va después). Si sale no vacío, anotarlo: es lo que hace la API.
- **`pkt_actual`** depende de que `ProjectOrAssemblyName` traiga la ruta del `.pkt` (paso 10). Si no, usar `pieza` o
  `clase_actual`.
- **Cambios de contrato**: `nombre` y `piezas` ya no son obligatorios en el esquema MCP (lo siguen siendo al crear); con
  `accion=crear`, un parámetro de `reemplazar_pieza` ahora es error (antes se ignoraba).
- **Pendiente (fuera de alcance)**: `rutas_pkt` (listar y reenlazar las rutas de los PKT, como
  `_AECCREPLACESACSUBASSEMBLYPATHS`) y actualizar todas las piezas (`_AECCUPDATEALLSUBASSEMBLIES`), del resto de B-7.1.
