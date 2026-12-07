# Contrato del servidor local para el puente MCP

El plugin **ArbaMcp** abre, al cargarse en Civil 3D, un servidor HTTP mínimo que escucha **solo en 127.0.0.1**.
No usa http.sys ni necesita permisos de administrador.

- Puerto: variable de entorno `ARBA_MCP_PORT` (por defecto **8765**). `ARBA_MCP=0` desactiva el servidor.
- Comando `ARBAMCP` (botón *Conexión IA* de la pestaña ARBA): muestra si está activo, el puerto y las últimas líneas del historial.
- Desde la versión **1.3.0** el plugin son dos DLL: `ArbaMcp.dll` (lo que toca AutoCAD y Civil 3D) y `ArbaMcp.Nucleo.dll`
  (análisis y autorización HTTP, argumentos, verificación antes/después, copias de seguridad, cola de trabajos,
  reflexión), que se prueba sin Civil 3D con `ArbaMcp.Pruebas` (xUnit). Ver *Pruebas* al final.
- Todas las llamadas a la API de Civil 3D se ejecutan en el hilo principal, en el contexto que declara cada
  herramienta (ver *Contextos de ejecución*). Si Civil 3D está ocupado (comando activo o cuadro de diálogo modal
  abierto) la petición espera; pasado `timeout_s` responde error. Si la acción seguía esperando se descarta (no se
  ejecutará al liberarse Civil 3D) y el mensaje lo indica.

## Contextos de ejecución (desde la versión 1.2.2)

El servidor HTTP corre en hilos del ThreadPool y nunca llama a la API de AutoCAD. Cada herramienta se encola en
`HiloPrincipal`, que la lleva al hilo principal por el Dispatcher de WPF de ese hilo (con `Idle` de respaldo) y la
ejecuta en el contexto que la herramienta declara en `Herramienta.Contexto`:

| Contexto | Qué hace | Espera a que Civil 3D esté libre | Herramientas |
|---|---|---|---|
| `Documento` (por defecto) | Contexto de comando del dibujo activo (`DocumentManager.ExecuteInCommandContextAsync`): la herramienta corre como un comando más, con el documento bloqueado y los gráficos actualizados al terminar. AutoCAD la anota como **una entrada `Executefunction` del menú Deshacer** (validado el 28/09/2026) | Sí | Todas las de escritura del dibujo, y `listar_lineas_muestreo` (abre el grupo para escritura con `fuentes=true`); desde 1.16.0, `ejecutar_codigo` también al simular (necesita bloqueo de escritura; ver *Ejecución de código*), salvo con `solo_lectura=true` (1.17.6) |
| `Aplicacion` | Contexto de aplicación en el hilo principal. Las lecturas y las simulaciones bloquean el dibujo **en modo lectura** (`DocumentLockMode.Read`): un bloqueo de escritura fuera de un comando deja un `Grupo de comandos` en el menú Deshacer aunque no cambie nada (validado el 28/09/2026 con la 1.3.0); el de lectura no lo deja (validado el 28/09/2026 con la 1.3.1: ni las lecturas ni las simulaciones dejan entrada) | Sí | Desde 1.3.0, todas las de solo lectura (`listar_*`, `estado_corredor`, `punto_a_pk`, `pk_a_punto`, `cota_superficie`, `extension_superficie`, `interseccion_ejes`); desde 1.3.1, también cualquier herramienta de escritura llamada con `simular=true`; desde 1.10.1, la comprobación previa de cada escritura real (ver *Seguridad de escritura*, regla 1); `abrir_dibujo`, el envío de `ejecutar_comando` y de las exportaciones; desde 1.17.6, `ejecutar_codigo` con `solo_lectura=true` (bloqueo de lectura, sin copia ni entrada de Deshacer) |
| `Inmediato` | Contexto de aplicación, sin esperar y por delante de los demás trabajos | No | `ping`, `leer_historial`, `leer_log`, `aprobar_resultado` (1.6.0), `leer_variable`, `capturar_pantalla`, los ESC de `ejecutar_comando` |

"Libre" significa `CMDACTIVE = 0` y ventana principal habilitada (sin cuadro de diálogo modal). Los trabajos
`Documento` y `Aplicacion` se ejecutan de uno en uno; mientras uno espera, el historial anota
`MCP ⏳ <herramienta> espera: <motivo>`. Detalle y comprobaciones en `ESTABILIDAD.md`.

## Seguridad (desde la versión 1.1.0)

Toda petición debe cumplir estas reglas; si no, se rechaza antes de procesar nada:

| Regla | Si falla |
|---|---|
| Cabecera `X-Arba-Token` con el token de la sesión (32 bytes aleatorios del generador criptográfico, en hexadecimal; se compara en tiempo constante). El plugin lo genera al iniciar y lo guarda en `%LOCALAPPDATA%\ArbaMcp\token` (permisos solo para tu usuario). Cambia en cada arranque de Civil 3D. Aplica a todas las rutas **salvo `GET /ping`**, pública desde 1.3.0 (solo responde `ok`, `servidor` y `version`, nada del dibujo; es lo que sondea el puente mientras Civil 3D arranca) | 401 |
| Sin cabecera `Origin` (evita llamadas desde navegadores) | 403 |
| Cabecera `Host` exactamente `127.0.0.1:<puerto>` o `localhost:<puerto>` | 400 |
| En `POST`, `Content-Type: application/json` | 415 |

El puente Python lee el token del archivo al arrancar y lo vuelve a leer si recibe 401 o cuando `/ping` vuelve a responder
tras un arranque de Civil 3D. Los 401 se anotan en el historial **una vez por ruta y minuto** (el primero en el acto y,
si hubo más, una línea con el recuento al cerrarse el minuto), no uno por petición.

## Rutas

| Método | Ruta | Descripción |
|---|---|---|
| GET | `/ping` | **Sin token.** `{"ok":true,"servidor":"ArbaMcp","version":"1.3.0"}`; sin datos del dibujo (para eso, la herramienta `ping`) |
| GET | `/tools` | Lista de herramientas con nombre, descripción y parámetros (nombre, tipo, descripción, requerido) |
| POST | `/execute` | Ejecuta una herramienta. Cuerpo: `{"tool":"nombre","args":{...},"timeout_s":120}` |

Respuesta de `/execute`:

```json
{"ok": true,  "tool": "ping", "ms": 3, "ms_espera": 0, "ms_ejecucion": 2, "result": { ... }}
{"ok": false, "error": "mensaje"}
```

`ms` es el tiempo total visto por el servidor; `ms_espera`, lo que el trabajo esperó en cola a que Civil 3D estuviera
libre; `ms_ejecucion`, la herramienta en el hilo principal (los dos últimos son `null` en las herramientas asíncronas,
`ejecutar_comando` y las exportaciones, que gestionan su propia espera). Desde 1.10.1, en una escritura real
`ms_espera` incluye también la comprobación previa (la simulación que se ensaya antes; ver *Seguridad de escritura*,
regla 1) y `ms_ejecucion` es solo la escritura. El puente añade `ms_puente` (total visto desde Python) a lo que entrega
al agente.

Los tipos de parámetro son `string`, `number`, `boolean` o, desde 1.3.0, `json`: un texto que contiene un valor JSON
(los lotes lo usan para sus listas). El puente expone `json` como `str` y su descripción lleva un ejemplo; si un cliente
habla HTTP directamente puede enviar el valor ya estructurado. El puente debe leer `/tools` al arrancar y registrar
cada herramienta de forma dinámica, de modo que al añadir herramientas en C# no haya que tocar Python. El puente pasa
`timeout_s` según la herramienta: 30 s en lectura, 120 s en escritura y 300 s en `reconstruir_corredor`,
`reconstruir_superficie`, `crear_superficies_corredor` (1.12.0), `crear_secciones` (1.13.0), `calcular_volumenes` (1.14.0), `landxml` (1.25.0; antes `exportar_landxml`) y `exportar_imx`. Si un cliente llama a un nombre retirado, el puente
responde con la sustituta (tabla `HERRAMIENTAS_RETIRADAS` de `main.py`; vacía hasta la 1.24.1; desde la 1.25.0, `dividir_region` y
`establecer_rango_region` → `regiones`, `pegar_superficie`, `agregar_linea_rotura_superficie` y `agregar_contorno_superficie_corredor` →
`superficie`, y `exportar_landxml` → `landxml`). Desde 1.5.0 el puente
registra además **herramientas locales** propias (`HERRAMIENTAS_LOCALES` de `main.py`: `buscar_api`; desde 1.17.0,
`guardar_receta` y `ejecutar_receta`; desde 1.18.0, `verificar_norma`; desde 1.24.0, `comprobar_pkt`; desde 1.25.0, `comparar_con_ortofoto`; y desde 1.28.0, `optimizar_geometria`) que no
vienen de `GET /tools`, están disponibles aunque el plugin no responda y nunca se quitan al sincronizar; si el
plugin publicara una herramienta con el mismo nombre, el puente la ignora y avisa en consola (ver *Herramientas del
puente*). Desde 1.19.0 amplía también una herramienta del plugin (`AMPLIACIONES_NORMA` de `main.py`:
`crear_alineamiento_desde_polilinea`) con los datos del proyecto de la DG-2018; ver *crear_alineamiento_desde_polilinea
con la norma*.

## Seguridad de escritura (desde la versión 1.2.0)

Toda herramienta de escritura pasa por `Escritura.Ejecutar` (`Escritura.cs`), que aplica estas reglas antes y después del cambio:

1. **Comprobaciones previas**: responde error, sin tocar nada, si `CMDACTIVE > 0` (hay un comando activo), si el dibujo está en solo lectura o si el mismo archivo está abierto más de una vez en Civil 3D. **Desde 1.10.1, comprobación previa por simulación**: antes de entregar una escritura real al contexto de comando, el hilo principal ejecuta la misma herramienta con `simular=true` en contexto de aplicación (bloqueo de lectura, sin copia, sin entrada de Deshacer), en el mismo turno y sin otro trabajo en medio. Si la simulación falla, la llamada responde ese mismo error (`ok=false`, el mismo texto que daría la escritura) **sin abrir el contexto de comando**, sin empezar la copia de seguridad y sin dejar entrada en el menú Deshacer; el historial lo anota con `MCP ✗ <herramienta> no se ejecutó: falló la comprobación previa (simulación); sin contexto de comando, sin copia y sin entrada en Deshacer: <error>`. Si pasa, su resultado se descarta (no aparece en la respuesta ni en el registro) y la escritura sigue como siempre. Aplica a toda herramienta síncrona de contexto `Documento` que declare `simular`; no a `ejecutar_comando`, a `exportar_*` ni, desde 1.16.0, a `ejecutar_codigo` (asíncronas; ver *Ejecución de código*) ni a `listar_lineas_muestreo` (no declara `simular`). Los errores que solo aparecen al escribir (copia fallida, fallo de la API al crear, verificación antes/después) siguen ocurriendo dentro del contexto de comando y pueden dejar su entrada en Deshacer. Coste: cada escritura real hace antes su simulación (milisegundos en casi todas; `crear_superficie_tin` desde archivo lee el archivo dos veces).
2. **Copia de seguridad antes de cada escritura real (desde 1.3.0, como en Revit)**: si el dibujo está guardado en disco, se copia el `.dwg` **de disco** con `File.Copy` en un hilo aparte, iniciado al entrar en la herramienta y esperado justo antes de tocar el dibujo, a `<carpeta del dwg>\backups\<nombre>_<yyyyMMdd_HHmmss>_<herramienta>.dwg`. Si el `.dwg` no cambió de fecha ni de tamaño desde la copia anterior (y esa copia sigue en disco) se reutiliza sin copiar. **La copia refleja el último guardado en disco, no el estado en memoria** (la respuesta lo dice en `copia.nota`; para conservar el estado actual, `guardar_dibujo` o `guardar_copia` antes). Un dibujo sin guardar en disco sigue usando `SaveAs(ruta, false, DwgVersion.Current, SecurityParameters)` en `%LOCALAPPDATA%\ArbaMcp\backups` y la respuesta lo indica (`copia.metodo: "SaveAs"`). Se conservan las últimas 20 copias de cada dibujo. **Nunca se escribe sin copia terminada**: si la copia falla, la herramienta responde error sin tocar el dibujo. `guardar_copia` no cambia (SaveAs a mano con el sufijo que indiques).
3. **Registro por llamada**: cada escritura añade una línea a `<carpeta del dwg>\mcp_log.jsonl` y otra al historial (`leer_historial`). `leer_log` devuelve las últimas líneas ya interpretadas. Un lote es una sola línea. **Desde 1.6.0 se registra toda llamada, también las lecturas**, con `id`, `pedido` y `version` (ver *Registro de llamadas* más abajo).
4. **Verificación antes/después**: tras escribir, la herramienta vuelve a leer el objeto y responde `{"simulado":false,"cambios":[...],"antes":{...},"despues":{...},"copia":{...},"datos":...,"avisos":...}` con los campos que cambiaron. `copia` es un objeto: `ruta`, `metodo` (`copia_de_disco` | `SaveAs`), `reutilizada`, `ms` (lo que tardó la copia; 0 si se reutilizó), `espera_ms` (lo que la escritura esperó a que terminara), `refleja_guardado_de` (fecha del último guardado del `.dwg`; `null` con SaveAs), `bytes`, `estado` y `nota`. Si el dibujo no refleja el cambio pedido, responde `ok=false` con la explicación (y el estado leído) y **no reintenta**.
5. **Nada se borra ni se recrea**: ninguna herramienta elimina regiones, líneas base, ensamblajes ni superficies, ni usa `Erase()`.
6. **`simular`** (boolean, por defecto `false`): con `true` responde `{"simulado":true,"accion":"...","antes":{...},"despues":{...}}` con lo que haría, sin tocar el dibujo (tampoco hace copia; sí registra la llamada en el log). **Excepción desde 1.16.0**: `ejecutar_codigo` simula por defecto (`simular` vale `true` si no se pasa), y su simulación ejecuta el script de verdad dentro de una transacción que se aborta, así que **sí hace copia de seguridad** y corre en contexto `Documento` (ver *Ejecución de código*). Desde 1.17.6, con `solo_lectura=true` no: corre como una lectura (contexto `Aplicacion`, bloqueo de lectura), sin copia y sin entrada de Deshacer.
7. **Una entrada de Deshacer por herramienta, y deshacer propio para los objetivos**: cada escritura (también un lote) corre como un pseudocomando y AutoCAD la anota como una sola entrada `Executefunction` del menú Deshacer, con todas sus transacciones (validado en Civil 3D 2027 el 28/09/2026; no hacen falta marcas de deshacer). AutoCAD anota esa entrada aunque la herramienta falle sin cambiar nada (informe 1.10.0, pasos 8 y 10: un `crear_rasante` con nombre repetido dejó una entrada vacía y luego hizo falta un `_.UNDO 1` de más); desde 1.10.1 la comprobación previa de la regla 1 evita esa entrada en los errores que se detectan leyendo. Las lecturas y las simulaciones no dejan entrada (contexto `Aplicacion` con bloqueo de lectura, validado con la 1.3.1); la excepción es la simulación de `ejecutar_codigo` (1.16.0), que corre en contexto `Documento` con bloqueo de escritura y deja una entrada `Executefunction` que no deshace nada (informe 1.17.5, 16/11/2026: también un simple conteo); desde 1.17.6, un script con `solo_lectura=true` no la deja (contexto `Aplicacion`, bloqueo de lectura). `_.UNDO 1` revierte las frecuencias, pero **Civil 3D no deshace los cambios de objetivos**: ni tras `SetTargets` ni tras cambiarlos en Propiedades de corredor, `_.UNDO 1` y Ctrl+Z retiran la entrada del menú y el objetivo sigue en el valor nuevo (validado con la 1.3.2, pasos 9 y 9b, con un cambio hecho desde el propio cuadro de Civil 3D). Por eso, desde 1.3.3, cada escritura de objetivos (`asignar_objetivo`, `asignar_objetivos`, `asignar_objetivos_superficie` y, desde 1.11.0, `crear_corredor`, cuyo `antes` es "ninguno" porque el corredor es nuevo) guarda en memoria lo que había antes y devuelve un bloque `restaurar` (`herramienta: deshacer_objetivos`, `args.id`, `antes` por objetivo); **`deshacer_objetivos`** reaplica ese estado tras comprobar que cada objetivo sigue como lo dejó la escritura (si no, va a `fallidos` salvo `forzar=true`). Validado en Civil 3D 2027 el 28/09/2026 (`VALIDACION_13` 1.3.3, pasos 9, 9b y 14; las dos suites de `probar_servidor.py` en `TODO OK`). La pila (50 entradas por dibujo, `Restauraciones.cs`) vive hasta cerrar Civil 3D; si se perdió, `antes` sirve para reasignar a mano.

8. **Creación de objetos nuevos (desde 1.7.0)**: las herramientas que crean un objeto (`crear_superficie_tin` desde 1.7.0, `crear_alineamiento_desde_polilinea` desde 1.8.0, `crear_perfil_terreno_y_vista` desde 1.9.0, que crea **dos** objetos, perfil y vista, dentro de la misma transacción: si el segundo falla, la transacción se descarta y el primero tampoco queda; `crear_rasante` desde 1.10.0, que crea el perfil de diseño con todos sus PVI y curvas en la misma transacción; `crear_corredor` desde 1.11.0, que crea el corredor con su línea base y su región, pone frecuencias y objetivos y lo reconstruye en la misma transacción, y usa el añadido `AlConfirmar` de `Escritura.Creacion` para apilar la restauración de objetivos justo después de confirmar; `crear_bordes_calzada` desde 1.21.0, que crea **dos** bordes y sus ensanchamientos en la misma transacción y los verifica **midiéndolos** a lo largo del eje) pasan por `Escritura.CrearObjeto` con los mismos pasos: `Antes` comprueba que el nombre está libre y que existen el origen, el estilo y el formato (si algo falta, error **sin tocar nada**), la simulación se hace con bloqueo de lectura, la copia debe estar terminada antes de crear, la creación es una sola transacción (una entrada `Executefunction` de Deshacer), y después se relee el objeto nuevo y se verifica (`existe=true` y la comprobación propia de cada herramienta, por ejemplo `puntos > 0`); si no cumple, error sin reintentar. Ninguna herramienta de creación borra ni sustituye un objeto existente del mismo nombre. **Estilo releído (desde 1.17.6)**: `crear_superficie_tin`, `crear_alineamiento_desde_polilinea`, `crear_perfil_terreno_y_vista` (perfil y vista), `crear_rasante`, `calcular_volumenes` y, desde 1.21.0, `crear_bordes_calzada` (los dos bordes) releen el estilo del objeto creado con enlace directo a `Autodesk.Civil.DatabaseServices.Entity.StyleId` y su nombre con `DBObject.Name` (o `Entity.StyleName`), nunca por reflexión. Hasta la 1.17.5 se leía con `Api.Leer` (`StyleName`/`StyleId`) y, si la clase vuelve a declarar la propiedad solo de escritura (`Surface.StyleId`, confirmado en el catálogo el 17/11/2026), la reflexión daba vacío sin error y la respuesta repetía el estilo previsto sin decirlo. Ahora: si la relectura falla, `avisos` trae «No se pudo releer el estilo de <objeto> (<qué falló>): 'estilo' es el previsto ('<estilo>'), sin comprobar.»; si se relee un estilo distinto del pedido (o del de la configuración, si no se pidió), error sin reintentar «El estilo releído de <objeto> es 'X' y se pidió 'Y' (releído con Entity.StyleId y DBObject.Name): el dibujo no refleja el estilo pedido.» (`ArbaMcp.Nucleo.RelecturaEstilo`). En `calcular_volumenes` sin `estilo` no se compara (el estilo por defecto no se conoce antes de crear).

El historial del plugin (`leer_historial`) también se escribe en `%LOCALAPPDATA%\ArbaMcp\historial.log` (rota a 5 MB en `historial.1.log`).

9. **Simulación en contexto Documento (desde 1.23.0, solo `crear_ensamblaje`)**: para devolver los parámetros reales de cada pieza hay que importarla, y el bloqueo de lectura no lo permite. La herramienta declara `SimularEnDocumento`: el servidor deja su simulación en contexto Documento, donde importa las piezas en una transacción que se aborta. Como `ejecutar_codigo`, esa simulación hace **copia de seguridad** y deja **su propia entrada en Deshacer** (sin efectos); no queda ningún objeto. La comprobación previa de su escritura real (regla 1, contexto Aplicación) solo valida nombres, sin importar nada (decisión del dueño, 28/11/2026).

## Registro de llamadas, `pedido`, `id_log` y aprobaciones (desde la versión 1.6.0)

El registro sirve como **dataset**: cada llamada queda escrita con el pedido del usuario que la motivó, y el usuario
puede aprobar el resultado; el script `exportar_dataset` del puente (ver *Herramientas del puente*) convierte las
llamadas aprobadas en pares `pedido → herramientas` anonimizados.

- **`pedido`** (string, opcional): **todas** las herramientas del plugin lo aceptan (se añade al registrarlas, en
  `Herramientas.Registrar`, y `GET /tools` lo publica en cada una como último parámetro). Es el pedido original del
  usuario en lenguaje natural, con sus palabras. **No cambia lo que hace la herramienta**: solo se guarda en la línea
  del log y, recortado, en el historial.
- **Una línea por llamada**: toda llamada (lectura, escritura, simulación, exportación, también `ping` y `leer_log`)
  añade una línea de tipo `llamada` a `<carpeta del dwg>\mcp_log.jsonl` (sin dibujo abierto, en
  `%LOCALAPPDATA%\ArbaMcp\mcp_log.jsonl`): `{"tipo":"llamada","id","hora","herramienta","pedido","args","ok","ms","error","version"}`.
  La escribe el punto común `Herramientas.EjecutarRegistrando` en el hilo principal, al terminar la herramienta,
  tenga éxito o falle. Si el archivo no se puede escribir, lo anota el historial y la herramienta responde igual.
  Desde 1.10.1, si una escritura real falla en la comprobación previa (ver *Seguridad de escritura*, regla 1), la
  línea de la llamada la escribe la comprobación (mismo `id`, `args` originales, `ok:false`); si la comprobación pasa
  no escribe nada. Sigue habiendo una sola línea por llamada.
- **`id`**: identificador único de la línea, `AAAAMMDD-HHMMSS-xxxxxx` (fecha y hora más seis caracteres al azar),
  generado por el servidor antes de encolar la herramienta.
- **`id_log`**: toda respuesta de `POST /execute` lleva ese mismo `id` como campo `id_log` del sobre, tanto en éxito
  (`{"ok":true,"tool":...,"id_log":"20261031-143501-a3f9c2","ms":...,"result":...}`) como en error
  (`{"ok":false,"error":"...","id_log":"..."}`); el puente lo pasa al agente junto a los tiempos (`ms`, `ms_puente`).
  La única respuesta sin `id_log` es "Herramienta desconocida" (no se registra nada). En un "Tiempo agotado" la
  línea aparece cuando la herramienta termine, o nunca si se descartó sin ejecutarse.
- **Aprobaciones**: `aprobar_resultado` añade una línea de tipo `aprobacion`:
  `{"tipo":"aprobacion","id","hora","id_log","aprobado","comentario"}`, enlazada por `id_log` con la llamada. Es la
  única herramienta que escribe en el log por sí misma; no toca el dibujo (contexto `Inmediato`, sin copia, sin
  entrada en Deshacer). Si el `id_log` no está en el log responde error ("No existe ninguna llamada con id_log '...'.
  Usa leer_log ..."). Su propia llamada deja además su línea `llamada`, como cualquier otra.
- Las líneas anteriores a la 1.6.0 (sin `id` ni `tipo`) se siguen leyendo con `leer_log`, pero no se pueden aprobar.

## Herramientas generales

| Herramienta | Parámetros | Devuelve |
|---|---|---|
| `ping` | — | plugin, versión (tres números, `"1.10.1"`, la misma que `GET /ping`; hasta 1.10.0 daba cuatro, `"1.10.0.0"`), `commit` (auditoría de la 1.25.0, H3: los 7 primeros caracteres del commit de git con el que se compiló, de `AssemblyInformationalVersion`; `null` si no lo trae) y `compilado` (fecha de `ArbaMcp.dll` en disco), puerto, dibujo activo, hora |
| `listar_alineamientos` | vistas_perfil (1.25.0) | nombre, inicio, fin, longitud, perfiles[]; con `vistas_perfil` = true, también `vistas_perfil` [{nombre, extension: [minx, miny, maxx, maxy]}] (`Alignment.GetProfileViewIds` + `Entity.GeometricExtents`), lo que antes se leía con LISP |
| `listar_perfiles` | alineamiento* | nombre, tipo (EG/FG), inicio, fin, pvis |
| `listar_pvis` | alineamiento*, perfil* | n, progresiva, cota, pe_pct, ps_pct, a_pct, tiene_curva, tipo_curva, longitud_curva **1.25.0 (E, verificar_cotas de las glorietas):** con `comparar_con` = `{"alineamiento", "perfil"}` (y `paso` 5, `tolerancia` 0,12, `desplazamiento_maximo` 15) devuelve `{pvis, verificar_cotas}`: cada `paso` m la cota de este perfil y la del otro en el mismo punto en planta (`PointLocation` → `StationOffset` del otro eje → `Profile.ElevationAt`), con `resumen` (diferencia máxima y dónde, media, `cumple`, `fuera_de_tolerancia`). Solo lee. |
| `listar_pis` (1.15.0) | alineamiento* | Tabla de PI del eje. `alineamiento`, `unidades` (las del dibujo, `Meters` o `Feet`), `longitud`, `inicio` y `fin` del eje (aparte, no son PI: `progresiva`, `progresiva_texto`, `x`, `y`), `numero_pi`, `numero_curvas`, `avisos` y `pis[]`, una fila por PI en el orden del eje: `numero`, `tipo` (`curva`; `sin_curva` = dos tangentes seguidas; o la clase de un tipo no soportado, como `AlignmentSCS`), `tiene_curva`, `progresiva` y `progresiva_texto` (`0+300.000`), `x`, `y`, `deflexion_grados`, `deflexion_gms` (`90°00'00.00"`), `giro` (`izquierda`, `derecha` o `ninguno`), `radio`, `longitud_curva`, `tangente`, `progresiva_pc`/`progresiva_pc_texto`, `progresiva_pt`/`progresiva_pt_texto` (los de la curva vacíos, `null`, si el PI no tiene curva), `diferencia_pi_civil3d` y `aviso`. **Curva** (`AlignmentArc`): progresiva = `PIStation` (PC + T, la de Civil 3D); coordenadas = PC + T en la dirección de la tangente de entrada (la cuerda PC→PT girada Δ/2), con PC y PT de `Alignment.PointLocation`; Δ = `Delta`, giro por `Clockwise`, radio `Radius`, longitud PT − PC, T = R·tan(Δ/2); `diferencia_pi_civil3d` = distancia al PI que da Civil 3D (`AlignmentSubEntityArc.PIPoint` de la primera subentidad; `null` si no se puede leer). **PI sin curva**: el punto común de las dos tangentes, con su progresiva y la deflexión entre ellas. **Curva con espirales** (desde 1.24.1): de un `AlignmentSCS` u otro grupo se leen sus subentidades en orden (`AlignmentEntity.SubEntityCount` y `[j]`: `AlignmentSubEntityArc` → curva, `AlignmentSubEntitySpiral` → espiral, `AlignmentSubEntityLine` → recta; `EndStation` y `Length` por reflexión), igual que de un `AlignmentSpiral` suelto; una espiral que acaba donde empieza un arco y cuyo radio inicial es una recta (`RadiusIn` 0, infinito o mayor de 10⁶) se pega a esa curva como `espiral_entrada` {`progresiva_ts`, `progresiva_sc`, `progresiva_ts_texto`, `longitud`, `parametro_a`}, y la que empieza donde acaba y termina en recta, como `espiral_salida` {`progresiva_cs`, `progresiva_st`, `progresiva_st_texto`, `longitud`, `parametro_a`}; las dos dejan de ser filas. En esa curva PC y PT son el SC y el CS, y radio, longitud, tangente, PI y `deflexion_grados` son los del arco; `deflexion_total_grados` = Δ del arco + L/(2R) de cada espiral (`null` sin espirales). **Otros tipos** (STS, una espiral entre dos curvas de radio distinto, grupos que no se pueden leer): fila con su tipo, sin radio y el aviso `tipo no soportado todavía`. Avisos (más de 0,001): `PIStation` distinta de PC + T, longitud distinta de R·Δ, cuerda distinta de 2R·sen(Δ/2), PI calculado distinto del de Civil 3D, dos tangentes seguidas que no se tocan. Error si el eje no existe: `No existe el alineamiento 'X'. Usa listar_alineamientos.` Lectura: contexto `Aplicacion`, bloqueo de lectura, sin copia, sin `simular` y sin entrada en Deshacer. Cálculo en `ArbaMcp.Nucleo.TablaPi` |
| `listar_peralte` (1.20.0; `progresivas` desde la tarea 7.4) | alineamiento*, progresivas (json, lista de números, máximo 100) | Peralte del eje. `alineamiento`, `tiene_peralte` (desde 1.21.2, `true` solo si alguna curva de peralte tiene progresivas críticas o si el eje tiene alguna que no sea `BeginAlignment` ni `EndAlignment`: Civil 3D 2027 crea con el eje una curva de peralte vacía por curva horizontal y esas dos progresivas, y eso es un eje sin peralte), `numero_curvas` (todas, también las vacías), `numero_estaciones` (las de las curvas de peralte), `curvas[]` (una por curva de peralte, `SuperelevationCurve`: `nombre`, `progresiva_inicio`, `progresiva_fin`, `numero_estaciones` y `estaciones[]` en orden: `progresiva`, `progresiva_texto`, `tipo` (`StationType`), `region` (`TransitionRegionType`), `descripcion` (`TransitionDescription`) y `pendientes` {segmento: %}, con `GetSlope` de cada valor de `SuperelevationCrossSegmentType` × 100; un segmento que no se lee va a `avisos`), `estaciones_del_eje[]` (las de `Alignment.SuperelevationCriticalStations`, con su `curva`), `tipo_peralte` (`Alignment.SuperelevationType`), `usa_archivo_criterios` y `archivo_criterios` (solo informativos: nada se calcula con el archivo XML de criterios), `escala_pendientes` (% = valor de la API × 100, **por verificar**) y `enumerados`: los nombres **reales** de `tipo_estacion` (`SuperelevationCriticalStationType`), `region` (`SuperelevationAttainmentRegionType`), `region_transicion` (`SuperelevationTransitionRegionType`), `segmento` (`SuperelevationCrossSegmentType`) y `tipo_peralte_eje` (`SuperelevationType`), leídos de la DLL con `Enum.GetNames` (el catálogo no trae los valores y no se inventan). Son los nombres que acepta `aplicar_peralte`. **Con `progresivas`** (tarea 7.4; por ejemplo `[100, 280, 550]`, en el orden pedido; acepta texto con coma decimal): además `pendientes_en_progresivas[]`, una fila por pk con `progresiva`, `progresiva_texto` y `pendientes` {segmento: %} de los 8 segmentos, leídas del **eje** en ese pk aunque no sea una progresiva crítica (lo que pide el corredor), con `Alignment.GetCrossSlopeAtStation(pk, segmento, applySmoothing: true)` × 100; cada lectura en su `try`: si falla, en el lugar del valor va el texto `"error: <excepción>: <mensaje>"` (o «valor no finito») y la respuesta sigue; un pk fuera del eje no se lee (`pendientes` vacío y `error` «Fuera del eje (de ... a ...): no se lee.»). `applySmoothing` = `true`: aplica el suavizado de las transiciones de peralte si la curva lo tiene, que es lo que construye el corredor; `aplicar_peralte` no define suavizado, así que en sus curvas debería dar lo mismo que `false` (el catálogo solo da el nombre del parámetro; **por verificar**). `lectura_en_progresivas` dice el miembro, el suavizado y la escala. Una `progresivas` mal formada (no es una lista, vacía, más de 100, un valor no numérico o no finito) responde error **sin leer el dibujo**. Solo lee: contexto `Aplicacion`, sin entrada en Deshacer |
| `listar_bordes_calzada` (1.21.0) | alineamiento* (el eje o uno de sus bordes) | Los bordes de calzada (alineamientos desplazados) de un eje. `eje`, `consultado`, `es_borde` (si `alineamiento` era un borde: entonces se busca su eje con `OffsetAlignmentInfo.ParentAlignmentId`), `numero_bordes`, `avisos` y `bordes[]` (`Alignment.GetChildOffsetAlignmentIds()` del eje), cada uno con `nombre`, `es_desplazado` (`IsOffsetAlignment`), `eje`, `desplazamiento_nominal` (`OffsetAlignmentInfo.NominalOffset`, con el signo de Civil 3D), `lado_civil3d` (`Side.ToString()`; el catálogo no trae los valores), `lado` (**medido**: `izquierdo` si el desplazamiento medido es negativo, como en `punto_a_pk`), `estilo` (`Entity.StyleId` + `DBObject.Name`), `capa`, `longitud`, `progresiva_inicial`/`progresiva_final`, `regiones_civil3d` (tal como las da `OffsetAlignmentInfo.Regions`: `tipo`, progresivas, `longitud`, `offset`, `offset_dist`, `increased_width` y las transiciones `entrada` y `salida` con `tipo`, `descripcion`, progresivas y `longitud`; cada valor en su `try`, `null` si no se lee) y `medicion`: el borde **medido** a lo largo del eje, cada 1 m (o longitud/2000 si el eje es más largo), con `Alignment.PointLocation(pk, desplazamiento)` del eje y `Alignment.StationOffset` del borde hasta caer sobre él: `lado_medido`, `desplazamiento_medido` (fuera de los ensanchamientos), `muestreo` (`desde`, `hasta`, `paso`, `muestras`, `fallidas`) y `ensanchamientos_medidos[]` (`inicio_transicion`, `inicio_pleno`, `fin_pleno`, `fin_transicion`, `longitud_entrada`, `longitud_salida`, `sobreancho_maximo`, `sobreancho_medio`, `cortada_al_inicio`/`_al_final` y cinco `puntos_entrada`/`puntos_salida` al 0, 25, 50, 75 y 100 % de cada transición). Las transiciones se estiman con los puntos donde el sobreancho cruza el 10 y el 90 % del máximo (bisección a 0,005 m) extrapolados como una rampa lineal. Si el eje no tiene bordes, `bordes: []` y un aviso. Error si no existe: `No existe el alineamiento 'X'. Usa listar_alineamientos.` Lectura: contexto `Aplicacion`, bloqueo de lectura, sin copia, sin `simular` y sin entrada en Deshacer. Cálculo en `ArbaMcp.Nucleo.BordesCalzada` **1.25.0 (A4):** cada borde trae además `parametros_creacion` (lo que guardó `crear_bordes_calzada` en `Entity.Description`, tras la marca `[MCP crear_bordes_calzada] `: eje, borde, desplazamiento, nombres, ensanchamientos, `norma` y las firmas `firma_eje` y `firma_peralte`), `desactualizado` (true si el eje o su peralte cambiaron después de crearlo; null si el borde no tiene datos guardados) y `motivo_desactualizado`. |
| `listar_superficies` | — | nombre, tipo (clase .NET), `tipo_superficie` (TIN, Grid, TinVolume, GridVolume o Corridor), `esta_desactualizada`, `n_lineas_rotura`, `n_contornos`, `corredor` (si es superficie de corredor) |
| `abrir_dibujo` | ruta* | abierto, `ya_estaba_abierto`. Si el archivo ya está abierto, activa esa pestaña en vez de abrirlo otra vez |
| `ejecutar_comando` | comando*, timeout_s, undo | **Último recurso; usa primero las herramientas de API.** Espera a que el comando termine y devuelve `terminado`, `cancelado`, `fallido`, `el comando no se inició en N s (¿nombre incorrecto o Civil 3D ocupado?)` o `timeout con ESC`. Si hay un comando activo responde error sin enviar nada. **Solo con `undo=true`** la orden va entre `_.UNDO _BE` y `_.UNDO _E`; por defecto no se toca UNDO. Si se agota `timeout_s` (60 por defecto) envía dos ESC para cancelar. **Desde 1.10.1 conserva los espacios y saltos de línea finales**: en la línea de comandos **un espacio final equivale a Enter**, así que cierran las entradas de una orden interactiva (`_.PLINE 1000,2000 1300,2000 1300,2300 1600,2300  `, con dos espacios al final, termina la polilínea; hasta 1.10.0 se recortaban y la orden se quedaba esperando). Si el texto termina en espacio o salto de línea se envía tal cual; si no, se añade un Enter, como antes (`REGEN`, `_.ZOOM E`, `_.UNDO 1` no cambian). Un Enter de más repetiría la orden en la línea vacía, por eso no se añade cuando ya lo trae. Los espacios del principio se quitan (en la línea vacía repetirían la última orden). Texto vacío o solo espacios: error `Falta el parámetro obligatorio 'comando'.` El nombre del comando (para reconocer cuándo termina) es la primera palabra sin `_` ni `.` (`ArbaMcp.Nucleo.Comando`) **1.25.0 (E):** con `lisp` = true, `comando` es una expresión LISP (`(+ 1 2)`): se envuelve en `vl-catch-all-apply` y `vl-prin1-to-string`, se espera al evento `Document.LispEnded` (no a un comando) y el valor se lee del símbolo `MCP:TXT` con `Document.GetLispSymbol` (respaldo: `USERS5`, 255 caracteres); devuelve `resultado`, `valor` (número, texto o null), `texto` (como lo imprime LISP), `error_lisp` y `fuente`. Sin `(command "_.REGEN")` ni archivos en `%TEMP%`. Sin comentarios `;` (se envía en una línea). **Validación 1.25.0 (30/11/2026, F6)**: con `lisp`, una expresión que envuelta pasa de 2048 caracteres (`Comando.LimiteLineaLisp`, por verificar) se rechaza antes de enviarla, con la longitud que cabe y la sugerencia de partirla; antes esperaba hasta el tiempo límite sin error útil. |
| `leer_historial` | ultimas_n | líneas con hora: comandos iniciados/terminados, llamadas MCP, mensajes, copias y escrituras |
| `leer_log` | ultimas_n | `ruta` de `mcp_log.jsonl` y `lineas[]`: desde 1.6.0 una por **cada** llamada (`tipo: llamada`: id, hora, herramienta, pedido, args, ok, ms, error, version) y una por aprobación (`tipo: aprobacion`: id, hora, id_log, aprobado, comentario) |
| `aprobar_resultado` (1.6.0) | id_log*, aprobado* (boolean), comentario | Añade la línea `aprobacion` al log y la refleja en el historial. Devuelve `id` (de la línea nueva), `id_log`, `aprobado`, `comentario`, `herramienta`, `hora_llamada`, `pedido` y `llamada_ok` (de la llamada aprobada) y `ruta` del log. Error si el `id_log` no existe ("... Usa leer_log ..."). No toca el dibujo: contexto `Inmediato`, sin copia ni entrada en Deshacer |
| `leer_variable` | nombre* | variable, valor, tipo |
| `capturar_pantalla` | ruta | ruta del PNG, ancho, alto (ventana principal de Civil 3D, con diálogos) |

`*` = obligatorio.

## Herramientas de lectura de corredores y geometría (API .NET, desde 1.2.0)

| Herramienta | Parámetros | Devuelve |
|---|---|---|
| `listar_corredores` | — | nombre, esta_desactualizado, reconstruir_automatico, lineas_base[] (nombre, alineamiento, perfil, inicio, fin, n_regiones) |
| `listar_regiones` | corredor*, linea_base | por región: linea_base, indice, nombre, inicio, fin, ensamblaje, frecuencia_tangentes, frecuencia_curvas, frecuencia_espirales, frecuencia_perfil, estaciones_adicionales[] |
| `listar_objetivos` | corredor*, linea_base*, region* | por subensamblaje: subensamblaje, grupo, lado (izquierda/derecha/ninguno), tipo (superficie/elevacion/desplazamiento), parametro, objetivos[] (tipo: eje, perfil, superficie, polilinea, linea_caracteristica; nombre; handle), opcion_objetivo (mas_cercano/exterior/interior) |
| `listar_ensamblajes` | — | nombre, tipo, estilo y estilo_codigos (1.23.0), grupos[] (nombre, lado, subensamblajes[]: nombre, tipo, lado, parametros{}, y desde la ronda E (tarea 7.3) parametros_detalle[]; desde 1.23.0 `clase`, `engancha_en` ("eje" o la pieza madre, `Subassembly.SubassemblyHookTo`), `madre_posicion` (grupo y orden de la madre en su grupo, porque varias piezas pueden llamarse igual), `punto_enganche` (índice, códigos, desplazamiento y cota del punto de la madre que coincide con `Subassembly.Origin`) y `estilo_codigos`), usado_en[] (corredor, linea_base, region). **`parametros_detalle`** (no cambia `parametros{}`): por parámetro de `ParamsDouble`, `ParamsLong`, `ParamsString` y `ParamsBool`, `nombre` (`DisplayName`), `clave` (`Key` de `ParamBase`, leída por reflexión: la clave interna, que no cambia con el idioma), `tipo` (`double`, `long`, `string` o `bool`) y `valor`; en un parámetro de lista (`ParamLong` con `EnumCount()` > 0), además `opcion` y `etiqueta` del valor actual y `opciones[]` (`nombre`, `etiqueta`, `valor`) con `GetEnumData(uint, out string, out string, out int)`. Cada lectura en su `try`: lo que no se lee sale `null` (**por verificar**) |
| `listar_intersecciones` | — | nombre, eje_principal, eje_secundario, pk_principal, pk_secundaria, x, y, corredor, tipo, regiones_generadas[] |
| `listar_lineas_muestreo` | alineamiento, fuentes (false) | grupos: nombre, alineamiento, n_lineas, inicio, fin; con `fuentes=true`, fuentes[] (nombre, tipo, muestreada). Consultar las fuentes abre el grupo para escritura (lo exige la API) y puede tardar |
| `punto_a_pk` | alineamiento*, x*, y* | pk, desplazamiento, lado (`Alignment.StationOffset`) |
| `pk_a_punto` | alineamiento*, pk*, desplazamiento, perfil | x, y (`Alignment.PointLocation`) y `cota` si se pasa `perfil` (`Profile.ElevationAt`) |
| `cota_superficie` (muchos puntos desde 1.28.0) | superficie*; un modo: x e y (un punto), puntos (json, lista de [x, y] o {x, y}), malla (json, {xmin, ymin, xmax, ymax, paso}) o alineamiento con paso (y desde, hasta, desplazamientos: json, lista de m, negativo a la izquierda, por defecto [0]) | Un punto: `{superficie, x, y, cota}` (`Surface.FindElevationAtXY`) o error si está fuera, como siempre. Desde 1.28.0, varios en **una sola lectura** (sin error por los de fuera: `null`): `puntos` → `{superficie, modo, n, fuera, cotas: [...], ms_lectura}` en el mismo orden; `malla` → `{..., xmin, ymin, paso, nx, ny, cotas: [[fila de y = ymin], ...]}` (en cada fila, de xmin hacia xmax; el último nodo no pasa de xmax/ymax); `alineamiento` → `{..., alineamiento, paso, desplazamientos, filas: [{pk, x, y, cotas: [una por desplazamiento]}]}` (`Alignment.PointLocation`; la última progresiva siempre). Los puntos fuera de la extensión (`Surface.GetGeneralProperties`) ni se preguntan; si `FindElevationAtXY` lanza en uno de dentro, cuenta como fuera y `primer_error_fuera` trae el texto de la primera excepción (para distinguir un hueco de un fallo de la API). Un `desde`/`hasta` que se sale del eje menos de 1 mm (el redondeo a 4 decimales de `listar_pis`) se recorta al extremo, y ninguna progresiva pasa del final. Como mucho **250000** puntos (error que dice cuántos salen y que subas `paso`); un solo modo por llamada. Lógica en `ArbaMcp.Nucleo.MuestreoCotas`. El puente le da 300 s (`HERRAMIENTAS_LARGAS`). La usa `optimizar_geometria` |
| `extension_superficie` | superficie* | min_x, max_x, min_y, max_y, min_z, max_z, ancho_x, alto_y, diagonal, centro (x, y, z), `origen_sugerido` (este, norte redondeados a 100 unidades; cota a 10), n_puntos, `sistema_coordenadas` (codigo, unidades, nota), avisos[] (diagonal mayor de 16 km o de 33 km). `Surface.GetGeneralProperties` y `UnitZoneSettings.CoordinateSystemCode`. Sirve para fijar las coordenadas compartidas de Revit (`set_project_coordinates` del MCP de Revit) antes de vincular el DWG con `placement=shared` |
| `interseccion_ejes` | alineamiento_a*, alineamiento_b* | metodo, n, cruces[] (x, y, pk_a, pk_b). Usa `Entity.IntersectWith`; si no devuelve puntos, muestrea cada 0.5 m |
| `seccion_corredor` (ronda E, tarea 7.3) | corredor*, progresiva* (number), linea_base | **Sección aplicada** del corredor en una progresiva, para comprobar, por ejemplo, si sigue el peralte del eje. Sin `linea_base`, todas las líneas base cuyo rango (`Baseline.StartStation`/`EndStation`, ±0,0001) incluye la progresiva. Devuelve `corredor`, `progresiva`, `progresiva_texto`, `esta_desactualizado` (`Corridor.IsOutOfDate`; si es `true`, aviso: la sección es la de la última reconstrucción), `convencion` (texto con los signos), `avisos` y `lineas_base[]`: `nombre`, `alineamiento` (`Baseline.AlignmentId`), `perfil` (`ProfileId`), `inicio`, `fin`, `region` y `ensamblaje` (la región de `BaselineRegions` que contiene la progresiva; si no hay, aviso), `progresiva_usada` (+ `_texto`), `estacion_anterior` y `estacion_siguiente` (las progresivas calculadas del corredor alrededor de la pedida, `Baseline.SortedStations()`), `numero_subensamblajes`, `carriles[]` (resumen: `subensamblaje`, `lado`, `crown_desplazamiento`, `crown_cota`, `etw_desplazamiento`, `etw_cota`, `pendiente_pct`), `subensamblajes[]` y `avisos`. Cada subensamblaje (`Baseline.GetAppliedAssemblyAtStation(double)` → `AppliedAssembly.GetAppliedSubassemblies()`): `nombre`, `clase`, `lado` y `grupo` (del `Subassembly` de `AppliedSubassembly.SubassemblyId`: `Name`, `GeometryGenerator.MacroOrClassName`, `Side`), `parametros[]` (`AppliedSubassembly.Parameters`, `IAppliedSubassemblyParam[]`: `clave` = `KeyName`, `nombre` = `DisplayName`, `valor` = `ValueAsObject`, `valor_diseno` = `DesignValueAsObject`, `modificado` = `IsOverriden`), `puntos[]` ordenados por desplazamiento (`AppliedSubassembly.Points` → `CalculatedPoint.StationOffsetElevationToBaseline`, leído como **X = progresiva, Y = desplazamiento, Z = cota: por verificar**; si la X de algún punto difiere más de 0,01 de `progresiva_usada`, aviso; y `codigos` = `CorridorCodes`), `tramos[]` y `pendiente_carril`. **Tramos**: en orden de desplazamiento, entre los puntos del **perfil superior** del subensamblaje (en cada vertical, a menos de 0,001 m, solo el punto más alto: las capas del pavimento repiten los desplazamientos debajo y no forman tramos): `desde_desplazamiento`, `hasta_desplazamiento`, `desde_codigos`, `hasta_codigos`, `lado` (`izquierda`, `derecha` o `eje`, por el desplazamiento medio), `ancho`, `diferencia_cota`, `pendiente_pct` y `vertical`. **`pendiente_carril`**: del punto de código `Crown` (el más cercano al eje) al de código `ETW` (el más lejano) del mismo subensamblaje, `null` si falta alguno. **Signos**: desplazamiento negativo a la izquierda; pendientes en % al alejarse del eje, **negativa si baja** (bombeo normal: −2 en los dos carriles; curva a la derecha con 6 %: −6 en el carril derecho y +6 en el izquierdo). **Progresiva sin sección calculada**: si `GetAppliedAssemblyAtStation` en la pedida lanza o no devuelve nada, se usa la calculada más cercana con aviso; si tampoco, la línea base sale sin subensamblajes y con aviso. **Errores**: `No existe el corredor 'X'. Corredores del dibujo: ... Usa listar_corredores.`; línea base que no existe (con la lista y `Usa listar_corredores.`); progresiva fuera de rango: `La progresiva 1200 está fuera del rango de ninguna línea base del corredor 'Corredor 1'. Rangos: Línea base 1: de 0 a 831.3274. Usa listar_corredores.` (con `linea_base`, `...fuera del rango de la línea base 'X' del corredor 'Corredor 1'...`). Cada lectura de la API en su `try`: un miembro que falle va a `avisos` (`No se pudo leer <miembro>: <mensaje>`) y no tumba la respuesta. Lectura: contexto `Aplicacion`, bloqueo de lectura, sin copia, sin `simular` y sin entrada en Deshacer. Cálculo en `ArbaMcp.Nucleo.SeccionCorredor`. Todos los miembros, **por verificar** (confirmados en el catálogo) |
| `listar_paleta_subensamblajes` (1.23.0) | categoria, buscar, parametros (boolean) | Piezas (subensamblajes .NET) de la paleta instalada, leídas de los catálogos `%ProgramData%\Autodesk\C3D 2027\<idioma>\Tool Catalogs\Road Catalog\C3D Metric <categoría> Subassembly Catalog.atc` (sin los VBA): `total`, `categorias`, `piezas[]` (nombre corto, `clase` para `crear_ensamblaje`, categoría, palabras clave) y, con `parametros=true`, `parametros[]` (clave, tipo, `por_defecto` métrico de la paleta, opciones de lista). El lado (`Side`) y `Version` no figuran. Solo lee archivos (contexto Aplicación) |
| `estado_corredor` | corredor* | esta_desactualizado, reconstruir_automatico, ultima_reconstruccion (de las hechas por MCP), n_lineas_base, superficies[] (nombre, codigos_enlace[], codigos_punto[], codigos_lineas_caracteristicas[], contornos[] (nombre, tipo (`BoundaryType`), **es_extension_corredor** (desde 1.14.1: `IsCorridorExtents`, si el contorno es la extensión del corredor) y **usar_como_exterior** (**obsoleto** desde 1.14.1: el mismo valor que `es_extension_corredor`, no dice si el contorno es exterior —eso lo dice `tipo`—; se conserva porque un agente puede depender de él; usa `es_extension_corredor`)), esta_desactualizada; desde 1.12.0 también codigos_enlace_rotura[] (`IsLinkCodeAsBreakLine`), correccion_voladizo (`OverhangCorrection`) y construir (`IsBuild`), leídos por reflexión: `null` si no se pueden leer) |

`region` admite el nombre o el `indice` que devuelve `listar_regiones`.

## Herramientas de escritura (todas con `simular`)

Todas devuelven la respuesta estándar de escritura (`simulado`, `cambios`, `antes`, `despues`, `copia`, `avisos`, `datos`).

| Herramienta | Parámetros | Acción |
|---|---|---|
| `asignar_ensamblaje_region` | corredor*, linea_base*, region*, ensamblaje* | `region.AssemblyId = idEnsamblaje` |
| `asignar_objetivo` | corredor*, linea_base*, region*, subensamblaje*, tipo* (superficie/elevacion/desplazamiento), objetivo* (nombre del objeto o `ninguno`), alineamiento_del_perfil, opcion (mas_cercano/exterior/interior), mismo_lado, grupo, parametro | `region.GetTargets()` → modifica el `SubassemblyTargetInfo` que coincide por `SubassemblyName` y tipo → `region.SetTargets(...)`. Con varios subensamblajes del mismo nombre exige `grupo` (y lista las opciones); con varios objetivos del mismo tipo exige `parametro`. El objetivo se resuelve como superficie, eje, perfil (con `alineamiento_del_perfil`), línea característica o handle de polilínea. Desde 1.3.3 rechaza una superficie generada por el propio corredor y la respuesta lleva `restaurar` (regla 7) **Opción con un solo objetivo** (desde 1.21.5): `opcion` (`TargetToOption`) solo se escribe con **2 o más** objetivos; con uno (o ninguno) se asigna sin opción, con aviso «La opción 'mas_cercano' no se aplica en …: hay 1 objetivo y Civil 3D exige al menos 2…», también en la simulación, y no se compara en la verificación. En Civil 3D 2027, asignar un solo borde con `mas_cercano` falló al escribir con `The count of TargetIds should be greater or equal to 2.` (20/11/2026, `VALIDACION_121`, paso 7d, con la 1.21.4). **1.25.0 (A2):** `objetivo` acepta también una lista JSON de nombres (`["Eje ramal","Borde via"]`, o su texto) para dejar **varios objetivos en el mismo parámetro**, como hace Civil 3D; `agregar` (boolean) los suma a los que ya tiene, sin repetir. `ninguno` solo vale solo. |
| `asignar_objetivos_superficie` | corredor*, superficie*, linea_base, region | Pone la superficie en **todos** los objetivos de tipo superficie del ámbito. Desde 1.3.3 rechaza la superficie del propio corredor y la respuesta lleva `restaurar` |
| `deshacer_objetivos` (1.3.3) | id, forzar, simular | Devuelve la última escritura de objetivos del dibujo (o la entrada `id`, el `restaurar.args.id` de la respuesta) a lo que había antes, con la pila en memoria de `Restauraciones`. Comprueba antes que cada objetivo sigue como lo dejó esa escritura (si no, ese objetivo va a `fallidos` salvo `forzar=true`) y que los objetos anteriores siguen existiendo; responde como un lote (`antes`/`despues` por objetivo, `fallidos`, `datos`) más `deshacer` (`entrada`, `pendientes`). Con `simular=true`, el plan y las pendientes. Es el único deshacer que funciona para objetivos: Civil 3D no los revierte con `_.UNDO` ni Ctrl+Z Desde 1.21.5, la opción anterior (`TargetToOption`) solo se repone si se devuelven 2 o más objetivos; con menos queda la actual (Civil 3D rechaza escribirla). **Validación 1.25.0 (F4)**: con menos de 2 objetivos la opción tampoco se prevé (Civil 3D la deja en `null`); antes daba un falso «El dibujo no refleja el cambio» en `[i].opcion`. |
| `regiones` (1.25.0) | accion* (dividir, rango, renombrar, borrar, rehacer, estilo_codigos, verificar), corredor*, linea_base (por defecto la única), region, pk, inicio, fin, nombre, plan (json), confirmar, quitar_superficies, estilo_codigos, paso, alcance, simular | Acciones sobre las regiones de una línea base. **dividir**: `BaselineRegion.Split(pk)` (si no, recorta y `BaselineRegionCollection.Add` con el mismo ensamblaje, frecuencias y objetivos) y pone a la nueva el **nombre siguiente libre** (`R01` → `R02`, `PlanRegiones.Siguiente`; nunca «R01 [Copiar]»; o `nombre`); **rango**: `StartStation`/`EndStation`, falla si solapa o sale de la línea base; **renombrar**: `BaselineRegion.Name`; **borrar** (con `confirmar` = el nombre de la región; nunca la última): `BaselineRegionCollection.Remove(region)` o `RemoveAt(indice)` por reflexión (**por verificar**: la API COM no lo tiene); si no existen, error que propone `rehacer`; **rehacer** (con `confirmar` = el nombre del corredor; una sola línea base; si tiene superficies, `quitar_superficies` = true): guarda las regiones (ensamblaje, frecuencias, objetivos con handles) en `backups\<corredor>_<fecha>_regiones.json`, crea el corredor nuevo con `CorridorCollection.Add` y `BaselineRegionCollection.Add` según el `plan` (`[{region_vieja, desde, hasta, ensamblaje, frecuencias, objetivos}]`; `region_vieja` copia lo suyo; `ensamblaje` null = hueco), copia capa y estilo de códigos, borra el viejo, le pone el nombre y reconstruye, todo en una entrada de Deshacer; **estilo_codigos**: `Corridor.CodeSetStyleId` (o `CodeSetStyleName`) por reflexión; **verificar** (solo lee, contexto de aplicación, sin entrada en Deshacer ni copia): la normal al eje cada `paso` m (0,25) hasta `alcance` m (60) contra cada objetivo de desplazamiento (eje, polilínea o línea característica, muestreados cada 0,5 m) y devuelve por región y pieza `cubre_inicio`, `cubre_fin`, `sin_objetivo`, `lado_equivocado` y `ancho_menor_1cm` (tramos [desde, hasta]), `encadenada_con` y, por región, `ok`, `limites_validos` y `propuesta`. Sustituye a `dividir_region` y `establecer_rango_region` (retiradas, con su sustituta en el puente). **Validación 1.25.0 (30/11/2026)**: `renombrar` y `borrar` reconocen la región por nombre y rango, no por referencia (F3: falso «El dibujo no refleja el cambio»); `rehacer` conserva el nombre de la región vieja en los tramos sin `nombre` y el plan trae `objetivos_copiados` (F13). **Auditoría (H2)**: `objetivos_copiados` cuenta solo los parámetros de la región vieja con algún objetivo (`GetTargets()` da también los vacíos) y, tras escribir, es lo que copió de verdad `PonerObjetivosCopiados` (sin los objetivos borrados ni las piezas que el ensamblaje nuevo no tiene; aviso si son menos). |
| `establecer_frecuencia` | corredor*, linea_base*, region*, tangentes, curvas, espirales, perfil | Cambia las frecuencias indicadas |
| `asignar_objetivos` (lote, 1.3.0) | corredor*, linea_base, asignaciones* (`json`), forzar, simular | Varias asignaciones de objetivos en **un solo contexto de comando, una copia, una línea de log y una entrada de Deshacer**. `asignaciones` es un arreglo JSON (texto) donde cada elemento lleva los argumentos de `asignar_objetivo` (`linea_base`, `region`, `subensamblaje`, `tipo`, `objetivo` y los opcionales); `corredor` y `linea_base` del nivel superior son valores por defecto. Valida todos antes de tocar nada (error `asignaciones[i]: ...`), aplica en orden; un objeto inexistente va a `fallidos[]` con su motivo sin abortar el lote. Máximo 200 elementos salvo `forzar=true`. Desde 1.3.3 un elemento con la superficie del propio corredor va a `fallidos` y la respuesta lleva `restaurar` con un elemento por objetivo distinto **Opción con un solo objetivo** (desde 1.21.5): `opcion` (`TargetToOption`) solo se escribe con **2 o más** objetivos; con uno (o ninguno) se asigna sin opción, con aviso «La opción 'mas_cercano' no se aplica en …: hay 1 objetivo y Civil 3D exige al menos 2…», también en la simulación, y no se compara en la verificación. En Civil 3D 2027, asignar un solo borde con `mas_cercano` falló al escribir con `The count of TargetIds should be greater or equal to 2.` (20/11/2026, `VALIDACION_121`, paso 7d, con la 1.21.4). **1.25.0 (A2):** cada elemento acepta `objetivo` como lista y `agregar`; los elementos del lote sobre el **mismo parámetro** (línea base, región, subensamblaje, tipo, grupo y parámetro) se combinan en orden y se escribe **una sola vez** el resultado final (antes cada uno pisaba al anterior y la verificación del primero fallaba). Todos esos elementos esperan ese final; la restauración guarda lo que había antes del primero; aviso por cada elemento que se junta con otro. |
| `establecer_frecuencias` (lote, 1.3.0) | corredor*, linea_base, regiones* (`json`), forzar, simular | Igual, para `establecer_frecuencia`: cada elemento lleva `region` (nombre o índice), `linea_base` opcional y las frecuencias a cambiar |
| `agregar_estacion_region` | corredor*, linea_base*, region*, pk* | Añade la estación adicional (`AdditionalStations.Add` o el método equivalente) |
| `reconstruir_corredor` | corredor* | `corridor.Rebuild()`; `datos.ms` y `esta_desactualizado` después |
| `agregar_superficie_corredor` | corredor*, nombre*, codigo_enlace (Top) | `corridor.CorridorSurfaces.Add(nombre)` + `AddLinkCode(codigo, true)` |
| `agregar_codigo_superficie_corredor` | corredor*, superficie*, codigo*, tipo (enlace/linea_caracteristica, acepta punto como alias), como_linea_rotura | `AddLinkCode` / `AddFeatureLineCode` (en Civil 3D 2027 las superficies se definen por líneas características; `punto` se acepta como alias de compatibilidad devolviendo aviso en la respuesta) |
| `superficie` (1.25.0) | accion* (crear, pegar, rotura, contorno, quitar_contorno), superficie*, origen, estilo, polilineas (json), lineas_caracteristicas (json), corredor, codigo, superficie_corredor, poligono, tipo, nombre, contorno, simular | Acciones sobre superficies. **crear**: TIN **vacía** (`TinSurface.Create(db, nombre)` o con estilo), sin archivo de puntos; error si el nombre existe. **pegar** (superficie = destino TIN, origen): `TinSurface.PasteSurface` + `Rebuild`; si ya estaba pegada, solo reconstruye; el pegado se reconoce leyendo cada operación entera (`TinSurface.Operations`) por el id o el nombre del origen, o por una operación más (corrección de la 1.25.0: antes respondía «origen_pegado: se pidió True y tiene False» aunque pegaba); `datos.operaciones`. **rotura** (TIN): `polilineas` (handles de polilíneas 3D; una 2D vale con aviso: cota constante) y/o `lineas_caracteristicas` (nombres), con `BreaklinesDefinition.AddStandardBreaklines(ids, 1, 0, 0, 0)` y reconstrucción; o `corredor` con `codigo` / `superficie_corredor` (lo de antes: polilíneas 3D en `MCP_LINEAS_ROTURA` desde las líneas características del corredor). **contorno**: en una TIN, `poligono` (handle de polilínea cerrada o nombre de línea característica) y `tipo` exterior (por defecto), ocultar o mostrar, con `SurfaceDefinitionBoundaries.AddBoundaries(ids, 1.0, SurfaceBoundaryType, true)` (API .NET, por reflexión: por COM, `Boundaries.Add` con un safearray dio un error de tipo en obra) y `nombre` opcional; en una **superficie de corredor** (se detecta sola), `tipo` extension_corredor (por defecto), talud_por_linea_base o exterior_poligono, como antes. **quitar_contorno** (TIN): `contorno` = nombre o índice; `RemoveAt`/`Remove` por reflexión. Todas: simular, copia, una entrada de Deshacer y relectura (`n_lineas_rotura`, `n_contornos`, `contornos`, `origen_pegado`). Sustituye a `pegar_superficie`, `agregar_linea_rotura_superficie` y `agregar_contorno_superficie_corredor` (retiradas, con su sustituta en el puente). |
| `reconstruir_superficie` | superficie* | `surface.Rebuild()` |
| `crear_superficie_tin` (1.7.0) | nombre*, grupo_puntos **o** archivo (exactamente uno), formato_archivo, estilo, intervalo_curvas_menor, intervalo_curvas_mayor, simular | Crea una superficie TIN nueva con `TinSurface.Create(db, nombre)` (o `Create(nombre, idEstilo)` si se pasa `estilo`, buscado en `CivilDocument.Styles.SurfaceStyles`), le añade el grupo de puntos (`CivilDocument.PointGroups` → `PointGroupsDefinition.AddPointGroup(id)`) o el archivo de puntos (`PointFileFormatCollection.GetPointFileFormats(db)` → `PointFilesDefinition.AddPointFile(ruta, formato)`), la reconstruye (`Rebuild`) y la relee: `despues` trae `puntos` (`GetGeneralProperties().NumberOfPoints`), `triangulos` (`GetTinProperties().NumberOfTriangles`), `estilo` (desde 1.17.6, el estilo releído de la superficie con enlace directo a `Autodesk.Civil.DatabaseServices.Entity.StyleId` y su nombre con `DBObject.Name`, o `Entity.StyleName`; hasta la 1.17.5 se leía por reflexión y daba vacío sin error, porque `Autodesk.Civil.DatabaseServices.Surface` vuelve a declarar `StyleId` solo de escritura: de ahí el aviso «No se pudo releer el estilo de la superficie creada (Entity.StyleId)» del informe 1.17.2, pasos 2 y 4, y un `estilo` que era el previsto), `esta_desactualizada` y `extension` (min_x, max_x, min_y, max_y, min_z, max_z, como `extension_superficie`); `datos` repite nombre, origen, `formato_archivo` (y si se eligió solo), estilo, puntos, triángulos, extensión, `intervalos_curvas` (ver abajo) y `archivo_resumen` (líneas, líneas de puntos, separador, columnas). **Error sin tocar nada** si ya existe una superficie con ese nombre ("Ya existe la superficie 'X'. Usa listar_superficies."), si no existe el grupo (lista los grupos del dibujo y dónde verlos en Civil 3D), el estilo (lista los estilos) o el formato (lista los formatos), si el archivo no existe o no tiene coordenadas legibles, o si se pasan los dos orígenes o ninguno. Sin `formato_archivo` elige uno por las columnas y el separador del archivo (PENZD para 5 columnas con coma, etc.) y lo dice en `avisos`. Verificación: la superficie existe y `puntos > 0`; si no, error sin reintentar. **Intervalos de curvas**: en 2027 viven en el estilo (`SurfaceStyle.ContourStyle.MinorContourInterval/MajorContourInterval`), no en la superficie, y el plugin **no modifica ni crea estilos** (cambiar un estilo cambiaría todas las superficies que lo usan). **Desde 1.17.2**, con `intervalo_curvas_menor`/`intervalo_curvas_mayor` y **sin** `estilo`, la herramienta recorre los estilos de superficie del dibujo (solo lectura: `Styles.SurfaceStyles`, nombre con `DBObject.Name`, intervalos con `ContourStyle` y si dibuja las curvas en planta con `SurfaceStyle.GetDisplayStylePlan(SurfaceDisplayStyleType.MinorContour/MajorContour).Visible`, por reflexión con el valor del enumerado por nombre) y crea la superficie con `TinSurface.Create(nombre, idEstilo)` y un estilo cuyos intervalos pedidos coinciden (±0,001; el que no se pide no se compara). Se descartan los que se sabe que ocultan esas curvas (`Border Only`, `_No Display`...), y se nombran. **Regla fija** si hay varios (`ArbaMcp.Nucleo.SuperficieTin.ElegirEstilo`): 1) los que se sabe que dibujan las curvas, antes que los de visibilidad desconocida; 2) el propio estilo por defecto del dibujo (`GetSettings<SettingsSurface>().Styles.SurfaceStyleId`/`Surface`); 3) los de su misma familia (el texto del último paréntesis: «Background», «Design»); 4) orden alfabético. Ejemplo: con el estilo por defecto `Contours 5m and 25m (Background)` y 1 y 5 se elige `Contours 1m and 5m (Background)`, y `Contours 1m and 5m (Design)` se nombra en el aviso. Si no se puede leer el estilo por defecto, se salta la familia (orden alfabético, y se dice); si no se puede leer la visibilidad, cuenta como desconocida y el aviso pide comprobarlo en pantalla. Con el estilo elegido, `despues.estilo` releído debe ser ese estilo (si no, error sin reintentar). Si ningún estilo coincide, el estilo por defecto con `aplicados: false` y el aviso de siempre ("Ningún estilo de superficie del dibujo tiene esos intervalos..."). **Con `estilo` se respeta siempre**: si sus intervalos no coinciden, `aplicados: false` y un aviso que nombra los estilos del dibujo que sí los tienen; nunca se cambia. `intervalos_curvas` (en `datos` en la escritura real, calculado con el estilo releído de la superficie; desde 1.17.6 solo hay aviso si esa relectura falla de verdad, y dice qué falló: `Entity.StyleId` vacío o con error, o los intervalos del estilo releído; y, solo si se pidió algún intervalo, en `despues` con `simular=true`, que no devuelve `datos`): `pedido_menor`, `pedido_mayor`, `aplicados` (el estilo coincide y no se sabe que oculte esas curvas), `estilo`, `eleccion` (`automatica`, `indicada` o `por_defecto`), `motivo` (el mismo texto que va en `avisos`), `otros_que_coinciden`, `descartados_sin_curvas_visibles`, `estilo_menor`, `estilo_mayor`, `curvas_visibles` (`true`, `false` o `null` si no se pudo leer), `tolerancia` (0.001) y `donde_viven`. Sin intervalos pedidos, la herramienta no recorre los estilos y `datos.intervalos_curvas` sale con `aplicados: false` como antes. Con `simular=true`: `antes` (existe=false) y `despues` previsto con el número de líneas de puntos del archivo (contadas por `ArbaMcp.Nucleo.ArchivoPuntos`, sin Civil 3D) o `PointsCount` del grupo, sin copia ni entrada de Deshacer. Es la primera herramienta que usa `Escritura.CrearObjeto` (ver *Seguridad de escritura*) |
| `crear_alineamiento_desde_polilinea` (1.8.0; con la norma desde 1.19.0) | nombre*, handle **o** capa (exactamente uno), radio*, radios_por_pi (json), estilo, conjunto_etiquetas, sitio, simular; desde 1.19.0, en el **puente**: velocidad_diseno, clasificacion, orografia, ubicacion, peralte_maximo, pavimentada (con alguno de ellos el puente propone el radio mínimo de la DG-2018 en cada PI y `radio` deja de ser obligatorio; ver *crear_alineamiento_desde_polilinea con la norma*) | Crea un alineamiento (eje) nuevo desde una polilínea 2D de tangentes: la busca por `handle` (`Database.TryGetObjectId`) o por `capa` (recorre el espacio modelo; si la capa tiene varias polilíneas, error con sus handles; si ninguna, error), lee sus vértices (`Polyline.NumberOfVertices`, `GetPoint2dAt`) y rechaza con un error que explica cómo dibujarla una polilínea cerrada, con arcos (`GetBulgeAt` ≠ 0), fuera del plano XY (`Normal`), una `Polyline3d` o una `Polyline2d` pesada. La geometría la calcula `ArbaMcp.Nucleo.Alineamiento` sin Civil 3D: por cada PI intermedio la deflexión Δ, la tangente T = R·tan(Δ/2), la longitud L = R·Δ y si la curva cabe (la suma de las tangentes de dos curvas consecutivas no puede superar el tramo entre sus PI; la primera y la última, el tramo inicial o final; cuando dos compiten por un tramo corto se conserva la primera); el PI cuyo radio no cabe queda sin curva y va a `avisos` con el **radio máximo que cabría**. Vía de creación: `Alignment.Create(CivilDocument, PolylineOptions {PlineId, AddCurvesBetweenTangents=false, EraseExistingEntities=false}, nombre, siteId, layerId, styleId, labelSetId)` (la polilínea no se borra ni se modifica; **sin** curvas automáticas porque su radio lo decide la configuración de comandos del dibujo, no la API) y después una curva libre por PI entre sus dos tangentes con `Alignment.Entities.AddFreeCurve(idTangenteAnterior, idTangenteSiguiente, radio, CurveParamType.Radius, false, CurveType.Compound)` (las tangentes se leen en orden con `GetEntityByOrder` y `AlignmentEntity.EntityId`). Estilo: `estilo` buscado en `CivilDocument.Styles.AlignmentStyles` (error con la lista si no existe) o el de la configuración del dibujo (`Settings.GetSettings<SettingsAlignment>().StyleSettings.AlignmentStyleId`; si no se puede leer, el primero del dibujo con aviso). Conjunto de etiquetas: `conjunto_etiquetas` en `Styles.LabelSetStyles.AlignmentLabelSetStyles` o el de la configuración (`AlignmentLabelSetId`). Sitio: `sitio` en `CivilDocument.GetSiteIds()` (error con la lista) o sin sitio (`ObjectId.Null`). Capa: la de objetos "Alineación" de la configuración del dibujo (`ObjectLayerSettings.GetObjectLayerSetting(Alignment)`) o la actual con aviso. `antes`: `existe=false`; `despues` (previsto en `simular`, releído del dibujo en la escritura real): `existe`, `longitud` (`Alignment.Length`), `progresiva_inicial`/`progresiva_final` (`StartingStation`/`EndingStation`), `numero_pi`, `numero_curvas`, `estilo` (releído; desde 1.17.6 con `Entity.StyleId` + `DBObject.Name`, ver *Seguridad de escritura*, regla 8), `conjunto_etiquetas`, `sitio` (`SiteName`), `capa` y la lista `pis` (numero, progresiva, x, y, deflexion_grados, giro, radio_pedido, radio_aplicado o null, tangente, longitud_curva o null, progresiva_pc, progresiva_pt, radio_maximo, aviso). `datos` repite todo y añade `handle_polilinea`, `capa_polilinea`, `vertices`, `longitud_polilinea`, `longitud_prevista` y `curvas` leídas del dibujo (`AlignmentArc.Radius`, `Delta`, `PIStation`, `StartStation`, `EndStation`, `Clockwise`). **Error sin tocar nada** si ya existe el alineamiento ("Ya existe el alineamiento 'X'. Usa listar_alineamientos."), si faltan o sobran `handle`/`capa`, si la polilínea no es 2D de tangentes, si `radio` ≤ 0 o `radios_por_pi` nombra un PI que no existe, o si no existe el estilo, el conjunto o el sitio. Verificación tras crear: el alineamiento existe, `longitud > 0`, el número de curvas leído coincide con el previsto y cada radio leído coincide con el aplicado (±0,01); si no, error sin reintentar. Con `simular=true`: bloqueo de lectura, sin copia ni entrada de Deshacer, devuelve `pis` y `avisos` previstos. Camino `Escritura.CrearObjeto` (ver *Seguridad de escritura*) **1.25.0 (D):** `vertices` (json, `[[x, y], ...]`, los PI en orden; excluyente con `handle` y `capa`): sin dibujar antes la polilínea con `_.PLINE` (con OSNAPCOORD = 2 la referencia a objetos podía mover los vértices); el plugin crea una polilínea temporal en el espacio modelo, crea el eje por el mismo camino (`PolylineOptions`) y la borra en la misma transacción. **Validación 1.25.0 (F5)**: `radio` solo es obligatorio si hay algún PI intermedio; con dos vértices (una recta) se puede omitir. |
| `crear_perfil_terreno_y_vista` (1.9.0) | alineamiento*, superficie*, nombre_perfil, nombre_vista, estilo_perfil, conjunto_etiquetas_perfil, estilo_vista, conjunto_bandas, punto_insercion (json), simular | Crea **dos objetos en una sola transacción y una sola entrada de Deshacer**: el perfil de terreno (EG) del alineamiento sobre la superficie y la vista de perfil de ese alineamiento. Perfil: `Profile.CreateFromSurface(nombre, alignmentId, surfaceId, layerId, styleId, labelSetId)`; nombre por defecto `<superficie> - Terreno`; estilo `estilo_perfil` buscado en `CivilDocument.Styles.ProfileStyles` (error con la lista si no existe) o el de la configuración del dibujo (`Settings.GetSettings<SettingsProfile>().StyleSettings.ProfileStyleId`; si no se puede leer, el primero del dibujo con aviso); conjunto `conjunto_etiquetas_perfil` en `Styles.LabelSetStyles.ProfileLabelSetStyles` o el de la configuración (`ProfileLabelSetId`; sin ninguno, sin etiquetas con aviso); capa de objetos "Perfil" de la configuración (`ObjectLayerSettings.GetObjectLayerSetting(Profile)`) o la actual con aviso. Vista: `ProfileView.Create(alignmentId, Point3d insercion, nombre, bandSetId, styleId)` en la **misma transacción** (si lanza, la transacción se descarta y el perfil desaparece con ella: nunca queda un perfil a medias); nombre por defecto `<alineamiento> - Vista`; estilo `estilo_vista` en `Styles.ProfileViewStyles` o el de la configuración (`GetSettings<SettingsProfileView>().Styles.ProfileViewStyleId`); conjunto `conjunto_bandas` en `Styles.ProfileViewBandSetStyles` o el de la configuración (`Styles.ProfileViewBandStyleId`, solo si el objeto es un `ProfileViewBandSetStyle`; si no, el primero del dibujo con aviso; sin ninguno, sin bandas con aviso). **Punto de inserción**: `punto_insercion` ({"x":..,"y":..}, esquina inferior izquierda de la vista) o, si falta, **automático a la derecha del eje** (desde 1.14.1; hasta la 1.14.0 se usaba la extensión del alineamiento, la de la superficie y la del dibujo entero, y con contenido lejano la vista quedaba muy a la derecha, informe 1.9.0, paso 2): se une la extensión del alineamiento con la de sus **vistas de perfil ya existentes** (`Alignment.GetProfileViewIds` + `Entity.GeometricExtents`, para no caer encima de otra vista del mismo eje), sin la superficie ni el resto del dibujo, y x = extremo máximo en X + margen (el 10 % del ancho de esa extensión, mínimo 50 unidades), y = extremo mínimo en Y; solo si ni el eje ni sus vistas son legibles se usa la del dibujo (`Database.Extmin`/`Extmax`), con aviso. La regla aplicada (con de dónde sale el extremo: "extremo derecho del eje 'Eje 1' y de su vista de perfil") va en `avisos` y el punto usado en `vista.punto_insercion` (`ArbaMcp.Nucleo.PerfilVista.ReferenciaDelEje` y `PuntoAutomatico`); la `accion` termina en "a la derecha del eje". **Bandas**: tras crear la vista asigna el perfil como fuente de todas sus bandas (`ProfileView.Bands.GetBottomBandItems()`/`GetTopBandItems()` → `ProfileViewBandItem.Profile1Id` y `Profile2Id` = el perfil → `SetBottomBandItems`/`SetTopBandItems`); si falla, aviso y las bandas quedan con la configuración de la plantilla (la vista y el perfil se conservan). `antes`: `perfil_existe=false`, `vista_existe=false`. `despues` (previsto en `simular`, releído en la escritura real): `perfil` {nombre, tipo (`Profile.ProfileType`), progresiva_inicial/progresiva_final (`StartingStation`/`EndingStation`), cota_minima/cota_maxima (`ElevationMin`/`ElevationMax`; en la simulación `null`, "se calculan al crear"), estilo (releído; desde 1.17.6 con `Entity.StyleId` + `DBObject.Name`, ver *Seguridad de escritura*, regla 8), conjunto_etiquetas}, `vista` {nombre, punto_insercion {x, y} (`ProfileView.Location`), estilo (releído igual), conjunto_bandas, progresiva_inicial/progresiva_final (`StationStart`/`StationEnd`), bandas (número leído)}, `punto_insercion_automatico`, `capa_perfil`. `datos` repite `perfil` y `vista` y añade `bandas_asignadas` y las progresivas del eje. **Error sin tocar nada** si no existe el alineamiento ("No existe el alineamiento 'X'. Usa listar_alineamientos.") o la superficie ("... Usa listar_superficies."), si ya existe un perfil con ese nombre en el alineamiento ("Ya existe el perfil 'X' en el alineamiento 'Y'. Usa listar_perfiles...", comprobado con `Alignment.GetProfileIds`) o una vista con ese nombre (`Alignment.GetProfileViewIds`), si no existe el estilo o el conjunto pedido (error con la lista), o si `punto_insercion` está incompleto. Verificación tras crear: el perfil existe con progresiva final > inicial y cota_maxima ≥ cota_minima, la vista existe con ese nombre y progresiva final > inicial; si no, error sin reintentar. Con `simular=true`: bloqueo de lectura, sin copia ni entrada de Deshacer. Camino `Escritura.CrearObjeto` (ver *Seguridad de escritura*) **1.25.0 (E):** sin `punto_insercion`, `ubicacion` = `vistas` pone la vista junto a las vistas de perfil que ya hay en el dibujo (a la derecha de la fila de abajo, alineada por abajo) y `vista_referencia` (nombre de una vista) la pone a la derecha de esa vista; así no cae encima de la planta y la ortofoto. Sin vistas en el dibujo, la regla de siempre (a la derecha del eje), con aviso. **Validación 1.25.0 (F14)**: `accion` dice dónde va la vista con `ubicacion=vistas` o `vista_referencia`. |
| `crear_rasante` (1.10.0) | alineamiento*, nombre*, pvis* (json), longitud_curva, tipo_curva (parabola_simetrica/circular), estilo, conjunto_etiquetas, vista_perfil, simular | Crea la **rasante** (perfil de diseño, tipo FG) del alineamiento a partir de `pvis`: lista JSON **ordenada por progresiva** de objetos `{"progresiva": n, "cota": n, "longitud_curva": n opcional}` (también `[progresiva, cota, longitud]`), con al menos 2 PVI; progresivas estrictamente crecientes (si no, error que dice qué PVI está desordenado) y dentro del eje (`Alignment.StartingStation`/`EndingStation`; hasta 0,01 fuera se ajusta al extremo con aviso, más lejos error con la pista `listar_alineamientos`); el primero y el último no llevan curva (si traen longitud, aviso). `longitud_curva` es la longitud por defecto de los PVI intermedios que no traigan la suya; sin ella ni longitudes propias, los PVI intermedios quedan como quiebres de pendiente. **Geometría previa sin Civil 3D** (`ArbaMcp.Nucleo.Rasante`): por tramo, longitud, desnivel y pendiente en % con signo; por PVI intermedio, A = pendiente de salida − de entrada (%), K = L/\|A\|, `cresta` (A < 0) o `valle` (A > 0), progresivas de inicio y fin (PVI ± L/2) y cotas de inicio y fin sobre las tangentes; **una curva cabe** si su mitad no pasa del PVI vecino ni se solapa con la curva anterior (cuando dos compiten se conserva la de menor progresiva); la que no cabe se deja sin curva y `avisos` dice la longitud máxima que cabría; con A = 0 no se crea curva y se avisa; una pendiente mayor que 12 % en valor absoluto es solo un **aviso informativo** (no hay motor normativo). **Creación**: `Profile.CreateByLayout(nombre, alignmentId, layerId, styleId, labelSetId)` (estilo `estilo` buscado en `Styles.ProfileStyles` o el de la configuración `SettingsProfile.StyleSettings.ProfileStyleId`; conjunto `conjunto_etiquetas` en `Styles.LabelSetStyles.ProfileLabelSetStyles` o el de la configuración; capa de objetos "Perfil"), un `ProfilePVICollection.AddPVI(progresiva, cota)` por PVI en orden y, por cada PVI intermedio con curva, `ProfileEntityCollection.AddFreeSymmetricParabolaByPVIAndCurveLength(pvi, L)` (con `tipo_curva=circular`, `AddFreeCircularCurveByPVIAndLength(pvi, L)`), todo en **una transacción y una entrada de Deshacer**; si un PVI o una curva falla, la transacción se descarta y nada queda. `vista_perfil` es opcional y solo se comprueba (`Alignment.GetProfileViewIds` + `ProfileView.Name`; error si no existe): el perfil se dibuja en las vistas del eje según su configuración. `antes`: `existe=false`, `numero_pvis=0`, `numero_curvas=0`. `despues` (previsto en `simular`, releído en la escritura real): nombre, alineamiento, `existe`, `tipo` (`Profile.ProfileType`, debe ser `FG`), `estilo` (releído; desde 1.17.6 con `Entity.StyleId` + `DBObject.Name`, ver *Seguridad de escritura*, regla 8), `conjunto_etiquetas`, `progresiva_inicial`/`progresiva_final` (`StartingStation`/`EndingStation`), `cota_minima`/`cota_maxima` (`ElevationMin`/`ElevationMax`; previstas con los vértices de las parábolas), `numero_pvis`, `numero_curvas`, `tipo_curva`, `tramos` [{numero, progresiva_inicio, progresiva_fin, longitud, cota_inicio, cota_fin, desnivel, pendiente_pct, aviso}], `curvas` (una por PVI intermedio, con o sin curva) [{pvi, progresiva_pvi, cota_pvi, pendiente_entrada_pct, pendiente_salida_pct, a_pct, longitud_pedida, longitud, k, tipo, progresiva_inicio, progresiva_fin, cota_inicio, cota_fin, longitud_maxima, aviso}], `capa`, `vista_perfil`. `datos` repite eso y añade `pvis_creados` (PVI releídos: `ProfilePVI.RawStation`, `Elevation`, `GradeIn`/`GradeOut` tal cual los da la API y `PVIType`), `entidades` (tangentes y curvas releídas de `Profile.Entities`: `ProfileEntity.EntityType`, `StartStation`, `EndStation`, `Length`, `StartElevation`/`EndElevation`; en las tangentes `ProfileTangent.Grade`; en las curvas `K`, `PVIStation`, `PVIElevation`, `CurveType`, `GradeIn`/`GradeOut`, punto alto o bajo) y las progresivas del eje. **Verificación tras crear** (error sin reintentar si falla): el perfil existe, `numero_pvis` y `numero_curvas` coinciden con los previstos, cada PVI releído coincide en progresiva y cota (±0,01) y las progresivas inicial y final coinciden con las pedidas (±0,01). Solo avisos: tipo distinto de `FG`, longitud o K de una curva distintas de las previstas, cotas extremas distintas y en qué unidad vienen las pendientes de la API (tanto por uno o porcentaje). **Error sin tocar nada** si no existe el alineamiento, si ya existe un perfil con ese nombre en el alineamiento ("Ya existe el perfil 'X' en el alineamiento 'Y'. Usa listar_perfiles..."), si `pvis` está mal formado, desordenado o fuera del eje, si `tipo_curva` no es uno de los dos, o si no existe el estilo, el conjunto o la vista pedidos (error con la lista: los nombres de los estilos se leen con `Autodesk.Civil.DatabaseServices.DBObject.Name` o la clave del diccionario `DBDictionary.NameAt`). Con `simular=true`: bloqueo de lectura, sin copia ni entrada de Deshacer. Camino `Escritura.CrearObjeto` (ver *Seguridad de escritura*) |
| `crear_corredor` (1.11.0) | nombre*, alineamiento*, perfil*, ensamblaje*, frecuencia*, inicio, fin, superficie_objetivo, linea_base, region, simular | Crea un **corredor** nuevo con una línea base (el alineamiento y su rasante) y una región con un ensamblaje que ya existe en el dibujo. **Rango** (`ArbaMcp.Nucleo.Corredor`): el tramo común del eje (`Alignment.StartingStation`/`EndingStation`) y de la rasante (`Profile.StartingStation`/`EndingStation`); sin `inicio` ni `fin` se usa entero (aviso si la rasante no cubre todo el eje); un `inicio`/`fin` que se sale menos de 0,01 se ajusta al extremo con aviso, más lejos error con la pista `listar_alineamientos` y `listar_perfiles`; error si `fin` ≤ `inicio` o si eje y rasante no se solapan. **Frecuencia** (m, obligatoria, > 0): la misma en `AppliedAssemblySetting.FrequencyAlongTangents`, `FrequencyAlongCurves`, `FrequencyAlongSpirals` y `FrequencyAlongProfileCurves` (los mismos `AplicarFrecuencias`/`EstadoFrecuencias` de `establecer_frecuencia`; aviso si es mayor que la longitud). **Superficie objetivo**: la pedida (`listar_superficies`); sin pedirla, la única superficie del dibujo que no sea de un corredor (aviso), ninguna si no hay (aviso: el corredor se crea sin objetivos) o error con la lista si hay varias; `"ninguna"` = sin objetivos; aviso si la pedida la genera otro corredor. **Creación** (una transacción, una entrada de Deshacer): `CorridorCollection.Add(nombre, linea_base, alignmentId, profileId, region, assemblyId)` → `ObjectId`; si la región que deja no tiene el rango pedido, `BaselineRegion.StartStation`/`EndStation` (en el orden de `establecer_rango_region`); si la línea base quedara sin región, `BaselineRegionCollection.Add(region, assemblyId, inicio, fin)` (aviso); frecuencias; `ComprobarNoSuperficieDelCorredor` y, en cada objetivo de tipo superficie de `BaselineRegion.GetTargets()`, `TargetIds` = la superficie, `SetTargets` (la lógica de `asignar_objetivos_superficie`); si no aparece ningún objetivo de superficie antes de reconstruir, se reconstruye, se vuelven a leer, se asignan y se reconstruye otra vez (`datos.camino_objetivos` dice qué pasó); `Corridor.Rebuild()`. Si algo lanza, la transacción se descarta y no queda nada. **Restaurar**: tras confirmar apila en `Restauraciones` lo que tenía cada objetivo ("ninguno") y devuelve `restaurar` (`deshacer_objetivos` deja el corredor sin objetivos, no lo borra). `antes`: `existe=false`, `numero_lineas_base=0`, `numero_regiones=0`. `despues` (previsto en `simular`, releído en la escritura real): nombre, `existe`, `numero_lineas_base`, `linea_base`, `alineamiento`, `perfil` (`Baseline.AlignmentId`/`ProfileId`), `numero_regiones`, `region`, `ensamblaje`, `inicio`, `fin`, las cuatro frecuencias, `superficie_objetivo`, `objetivos_superficie` (número; `null` en `simular`, se conoce al crear la región) y `esta_desactualizado`. `datos`: lo anterior más `tipo_perfil`, `subensamblajes` del ensamblaje (grupo, nombre, lado), `rango` (pedido y común), `objetivos` (todos los de la región, como `listar_objetivos`), `camino_objetivos`, `region_creada_por_add` (rango que dejó `CorridorCollection.Add`), `region_anadida_aparte`, `reconstrucciones`, `ms_reconstruccion`, `capa` (la releída, `Entity.Layer`), `capa_configuracion` (desde 1.14.1, la de corredores de la configuración del dibujo o `null`), `eje_con_peralte` y `carriles_sin_peralte` (1.22.1: `null` si el eje no tiene peralte; si lo tiene, la lista de subensamblajes con `UseSuperelevation` = `None`, con los campos de `aplicar_peralte`) y **`estado_corredor`** (el mismo bloque que la herramienta `estado_corredor`). **Capa** (desde 1.14.1; hasta la 1.14.0 el corredor quedaba en la capa `0`, informe 1.11.0, pregunta 5): la capa de objetos "Corredor" de la configuración del dibujo (`ObjectLayerSettings.GetObjectLayerSetting(SettingsObjectLayerType.Corridor)`, el valor resuelto por nombre → `LayerId` o, si es nulo, `LayerName` si existe en el dibujo; el modificador `Modifier`/`ModifierValue` no se aplica, como en el eje y el perfil). `CorridorCollection.Add` no recibe capa, así que se pone después con `Entity.LayerId` en la misma transacción. Si no se puede leer, la capa no existe en el dibujo o `LayerId` lanza, **aviso** y el corredor se queda en la capa que le pone Civil 3D (no la capa actual). `capa` va también en `despues` (prevista en `simular`; `null` si no se encontró), pero no se exige: si la releída no es la prevista, aviso, no error. **Verificación tras crear** (error sin reintentar si falla): el corredor existe con 1 línea base y 1 región, eje, rasante y ensamblaje pedidos, frecuencias exactas, rango ±0,01 y cada objetivo de superficie con la superficie pedida. Solo avisos: perfil que no es `FG`, nombres de línea base o región distintos de los pedidos, `esta_desactualizado=true` tras reconstruir, ensamblaje sin objetivos de superficie. **Carriles que ignoran el peralte** (1.22.1, tarea 7.6, en `simular` y en la escritura real): si el eje ya tiene peralte (`tiene_peralte` como en `listar_peralte`) y algún subensamblaje del ensamblaje tiene el parámetro de clave `UseSuperelevation` en `None` (valor 6; misma lectura que `parametros_detalle`), aviso «El corredor 'X' usa el subensamblaje 'Y' con UseSuperelevation = None: ese carril no sigue el peralte del eje (validado el 20/11/2026). Cámbialo en Propiedades del subensamblaje (por ejemplo, a RightLO/LeftLO según el lado) y reconstruye el corredor.» (X es el corredor nuevo); el corredor se crea igual. Si no se puede leer el peralte o un parámetro, aviso de que no se pudo comprobar. **Error sin tocar nada** si ya existe un corredor con ese nombre ("Ya existe el corredor 'X'. Usa listar_corredores o pasa otro 'nombre'."), si no existen el alineamiento, la rasante en ese alineamiento, el ensamblaje (con la lista del dibujo y la pista `listar_ensamblajes`) o la superficie, o si el rango o la frecuencia no valen. No crea superficies de corredor (Top, Datum: 1.12.0) ni cambia el estilo del corredor (lo pone Civil 3D; el catálogo da `Corridor.StyleId`/`StyleName` solo de escritura). Con `simular=true`: bloqueo de lectura, sin copia ni entrada de Deshacer. Camino `Escritura.CrearObjeto` **1.25.0 (A5):** aviso si el eje no tiene progresivas críticas de peralte y sus extremos (BeginAlignment, EndAlignment) están en 0 %: los `LaneSuperelevationAOR` dejarían los carriles a 0 %; propone `aplicar_peralte` (o `solo_bombeo` en un eje sin curvas). **1.25.0 (B):** `regiones` (json): plan de regiones en una sola llamada y una entrada de Deshacer, `[{desde, hasta, ensamblaje \| null, frecuencias, objetivos, nombre}]` (sin `ensamblaje`, el del parámetro; null = tramo sin región; nombres R01, R02...; `objetivos` como los elementos de `asignar_objetivos`); valida el plan (orden, sin solapes, dentro del tramo común), crea la primera región con `CorridorCollection.Add` y las demás con `BaselineRegionCollection.Add`, pone frecuencias, la superficie objetivo y los objetivos de cada tramo, y comprueba cada rango (±0,01); `datos.regiones`. `estilo_codigos` (string): estilo de códigos del corredor (`Corridor.CodeSetStyleId` por reflexión). |
| `crear_ensamblaje` (1.23.0) | nombre*, piezas* (json; por pieza id*, clase* o pkt* (ruta de un .pkt: `ImportSACSubassembly`), lado*, engancha_en, punto, grupo, parametros), punto_insercion (json `[x, y]`), tipo (`UndividedCrownedRoad` por defecto, `DividedCrownedRoad`, `Other`), estilo, estilo_codigos (por defecto, los del comando Crear ensamblaje del dibujo: `SettingsCmdCreateAssembly` → `StyleSettings`; sin estilo de códigos las piezas salen con relleno negro), simular | Crea un **ensamblaje** con piezas de la paleta en una transacción: `AssemblyCollection.Add`, por pieza `SubassemblyCollection.ImportStockSubassembly("<ensamblaje> - <id>", clase, punto)`, `Subassembly.Side`, `ParamDouble/Long/String/Bool.Value` (lo pedido y, de lo demás, el valor de la paleta si Civil 3D dejó otro) y `Assembly.AddSubassembly(id)` (al eje) o `AddSubassembly(id, Point)` (al punto de la pieza madre: `punto` por índice o código, o el de mayor desplazamiento y, a igualdad, el más alto). Relee y compara clase, lado, madre (`Subassembly.SubassemblyHookTo`) y parámetros (±0,0001): si algo no coincide, error. `datos.piezas[]` con `parametros_pedidos` y `por_defecto`. **Simulación en contexto Documento** (`SimularEnDocumento`): importa las piezas y aborta, con copia y su propia entrada en Deshacer; la comprobación previa de una escritura real valida sin importar **1.25.0 (A3):** por pieza, `copiar_de` = `{"ensamblaje": "...", "pieza": "..."}` copia **todos** los parámetros de esa pieza del dibujo (los de `parametros` mandan) y, si el lado cambia, pasa las opciones de peralte al otro lado (`UseSuperelevation`/`UseSuperelevationSlope`: `LeftLO` → `RightLO`); `datos.piezas[].copiado_de`. Aviso cuando un `LaneSuperelevationAOR` queda con `UseSuperelevation` por defecto (ni pedido ni copiado). Cada paso de una pieza (importar, lado, parámetros, enganche) falla con su nombre; si es `Subassembly.LinkVertical` o «Operation is not valid due to the current state of the object», el error propone un **PKT** con un enlace vertical (`generar_pkt`). **Validación 1.25.0 (F7, F8)**: todo el armado lleva el paso en curso (también crear el ensamblaje, abrir la pieza, los puntos de enganche, el estilo de códigos y la relectura de la simulación), así que un fallo fuera de los pasos de una pieza también sale con su paso y la sugerencia de `generar_pkt`; `copiar_de` acepta `grupo` (`AssemblyGroup.Name`) y, si el ensamblaje de origen tiene dos piezas con ese nombre y no se da, error que lo pide. **Validación final (30/11/2026)**: `copiar_de` ya no copia los parámetros internos `Side` y `Version` de la pieza de origen (copiar la pieza izquierda en un carril derecho lo dejaba a la izquierda: «carril_d: lado izquierda (se pidió derecha)»); el lado lo manda `lado`. |
| `leer_pkt` (1.23.0) | ruta* | Lee un .pkt de Subassembly Composer (paquete ZIP) sin insertarlo: `ruta` y `piezas[]` del .atc que trae (clase, categoría `PKT`, parámetros con clave, tipo, valor por defecto y opciones). Solo lee el archivo |
| `generar_pkt` (1.24.0) | definicion* (json), ruta* (.pkt), sobrescribir | Escribe un **subensamblaje de Subassembly Composer** a partir de una descripción JSON (`ArbaMcp.Nucleo.PktModelo`): parámetros (`double`, `pendiente`, `lista`, `entero`, `bool`, `texto`; `Side` lo añade el generador) y pasos (`variable`, `punto`, `punto_aux` por dx/dy, ángulo y distancia o interpolación, `enlace`, `forma`, `interseccion` de dos rectas, `curva` por 3 puntos, `si`, `segun` una lista, `error`). Antes comprueba la estructura (`PktValidacion`: nombres, referencias en el orden del flujo, formas cerradas, expresiones); si falla, error con la lista y no escribe. El paquete (`PktEscritura`) lleva `.atc`, `.xaml` (flujo plano con `x:Reference`, sin datos de diseño visual), `.cfg`, `.pvd`, `.emd`, `.cdmd` y `[Content_Types].xml`, sin DLL. Devuelve ruta, clase, guid y parámetros. Contexto Aplicación: no toca el dibujo |
| `crear_estilo_codigos` (1.24.0) | nombre*, base (`All Codes`), formas (json código → `#RRGGBB` o índice ACI), enlaces (json), simular | Copia un estilo de códigos (`StyleBase.CopyAsSibling`) y, por cada código, copia su estilo de forma o de enlace (o el primero del dibujo si el código no estaba), le pone el color en planta, modelo y sección (`GetDisplayStylePlan/Model/Section`, todos los `ShapeDisplayStyleType`) y lo asigna al código. Los elementos se leen por tipo cambiando `CodeSetStyle.SubentityStyleType` (`CodeSetStyleItemType` solo tiene Normal/Default/NoCode). Verifica releyendo el estilo de cada código |
| `cambiar_colores_estilo_codigos` (1.24.0) | estilo_codigos*, formas (json), enlaces (json), simular | Cambia el color de códigos de un estilo existente: si el código ya tiene su estilo propio `<estilo> - <código>` lo vuelve a pintar; si no, copia el que tenga (o reutiliza uno con ese nombre) y se lo asigna. Se ve en todo lo que usa el estilo |
| `asignar_estilo_ensamblaje` (1.24.0) | ensamblaje*, estilo_codigos*, simular | Pone el estilo de códigos a un ensamblaje existente y a todas sus piezas (`Assembly.CodeSetStyleId`, `Subassembly.CodeSetStyleName`) y comprueba que ninguna pieza quede con otro (`piezas_con_otro_estilo` = 0). No toca la geometría ni los corredores |
| `cambiar_parametros_subensamblaje` (1.23.0) | ensamblaje*, cambios* (json: `[{subensamblaje*, grupo, parametros*}]`), simular | Escribe `Param*.Value` de piezas de un ensamblaje existente (por clave o nombre visible; listas por nombre o valor) en una entrada de Deshacer; `antes`/`despues` por `"<subensamblaje>.<clave>"` y `corredores_afectados` (corredor, línea base, región). No reconstruye: después `reconstruir_corredor` y `estado_corredor` |
| `crear_superficies_corredor` (1.12.0) | corredor*, nombre_top (por defecto `<corredor> - Top`), nombre_datum (por defecto `<corredor> - Datum`), simular | Crea en un corredor **existente** sus dos superficies de corredor para el movimiento de tierras, por `CambiarCorredor` en **una** transacción y **una** entrada de Deshacer. Antes de tocar nada (también al simular, así que la comprobación previa de la 1.10.1 valida lo mismo): el corredor existe; los dos nombres son distintos y **libres** en todo el dibujo (ninguna superficie del dibujo ni de un corredor se llama así: `Ya existe la superficie 'X' (la genera el corredor 'Y'). Usa listar_superficies o estado_corredor, o pasa otro 'nombre_top'.`); `Corridor.GetLinkCodes()` trae `Top` y `Datum` (sin distinguir mayúsculas; se usa la grafía del corredor; si falta, error con la lista, y si viene vacía, "reconstrúyelo con reconstruir_corredor"); y el enumerado `OverhangCorrectionType` de la instalación tiene `TopLinks` y `BottomLinks` (se buscan por nombre con `Enum.GetNames`; si no están, error con los valores reales: no adivina). Para cada superficie: `CorridorSurfaces.Add(nombre)`, `AddLinkCode(código, true)` (línea de rotura), `OverhangCorrection` = `TopLinks` (Top, vínculos superiores) o `BottomLinks` (Datum, vínculos inferiores) y `Boundaries.AddCorridorExtentsBoundary("Extensión del corredor")` con `BoundaryType = OutsideBoundary` si no lo trae (si la API dice que no cierra, se aborta todo); después `Corridor.Rebuild()` dentro de la transacción. `IsBuild` solo se lee (aviso si es false). Relee y verifica (error sin reintentar si no cuadra) con claves planas: `superficies` (lista ordenada), `top_existe`, `top_codigos_enlace`, `top_codigos_rotura`, `top_voladizo`, `top_contornos`, lo mismo con `datum_`, y `esta_desactualizado: false`. Avisos (no errores) si el contorno no quedó `OutsideBoundary`, si `IsBuild` es false o si una superficie de corredor no tiene aún su superficie del dibujo (`SurfaceId` vacío). `datos`: corredor, superficie_top, superficie_datum, codigo_top, codigo_datum, codigos_corredor, voladizo_top, voladizo_datum, valores_voladizo (los nombres del enumerado), contorno, top y datum (nombre, construir, tipo_contorno, contorno_es_extension, superficie_dibujo), reconstrucciones, ms_reconstruccion y `estado_corredor` (el bloque de la herramienta estado_corredor). Sin `restaurar` (no toca objetivos). El puente le da 300 s (`HERRAMIENTAS_LARGAS`) |
| `crear_secciones` (1.13.0; grupo en otro eje y `secciones_detalle` desde 1.19.3) | alineamiento*, intervalo*, ancho_izquierdo*, ancho_derecho*, nombre, inicio, fin, fuentes (json), crear_vistas (true), filas_por_columna (5), estilo_vista, punto_insercion (json), simular | Crea un **grupo de líneas de muestreo** en el eje con una línea cada `intervalo` m y, si `crear_vistas` (por defecto), **una vista de sección por línea en cuadrícula**, todo en **una transacción y una entrada de Deshacer**. **Progresivas** (`ArbaMcp.Nucleo.Secciones`): desde `inicio` (o el del eje, `Alignment.StartingStation`) cada `intervalo` y una más en `fin` (o el final del eje) si queda a más de 0,01 de la última (aviso con la distancia; si queda más cerca, la última se sustituye por el fin); un `inicio`/`fin` que se sale del eje menos de 0,01 se ajusta con aviso, más lejos error con la pista `listar_alineamientos`; error si `fin` ≤ `inicio` o si salen más de 500 líneas. Nombres: grupo `<eje> - Muestreo` por defecto; líneas por su progresiva (`0+020.00`); vistas `<grupo> <progresiva>`. **Nombres únicos en el dibujo** (desde 1.14.2; hasta la 1.14.1 un segundo grupo en el mismo eje fallaba con `ArgumentException: Sample line name should not duplicate.`, informe 1.13.0 del 14/11/2026, paso 9): antes de crear (también con `simular=true`) lee los nombres de todas las líneas y vistas del dibujo, de los grupos de todos los ejes (`GetAlignmentIds` → `GetSampleLineGroupIds` → `GetSampleLineIds` → `SampleLine.Name`, y `GetSectionViewIds` → `SectionView.Name`) y de las entidades `SampleLine` y `SectionView` del espacio modelo; si ningún nombre por progresiva choca (sin distinguir mayúsculas), se usan tal cual; si choca alguno, **todas** las líneas del grupo llevan delante el nombre del grupo (`Muestreo 100 0+100.00`) y, si aun así chocara, ` (2)`, ` (3)`…, con un aviso que dice qué chocaba y con qué grupo; la vista sigue siendo `<grupo> <progresiva>`, sin repetir el grupo (` (2)` solo si su nombre ya existe). Si Civil 3D rechaza aun así un nombre, error claro sin el texto crudo de Civil 3D ("Civil 3D no deja crear la línea de muestreo 'X' ...: ya hay otro objeto con ese nombre en el dibujo ... Nada queda escrito ... no se reintenta."). **Nombre del grupo en otro eje** (desde 1.19.3; si Civil 3D deja repetir el nombre de un grupo en otro eje está **por verificar**, `VALIDACION_1193.md`): la misma lectura anota cada grupo de todos los ejes con su eje (`SampleLineGroup.Name`); si el nombre pedido (o el de por defecto) ya lo usa un grupo de **otro** eje (sin distinguir mayúsculas), avisa, también con `simular=true` (así lo ve la comprobación previa por simulación), y prepara un nombre alternativo `<eje> - <nombre>` (`Eje 2 - Muestreo 100`; si el nombre ya empieza por el eje, el mismo nombre; ` (2)`, ` (3)`… mientras exista otro grupo así en el dibujo) con sus nombres de líneas y vistas. Al crear se prueba **con el nombre pedido**: si Civil 3D lo acepta, nada cambia (aviso «Civil 3D dejó crear el grupo…»); si lo rechaza, el segundo intento con el alternativo, **en la misma transacción y la misma entrada de Deshacer**, se hace solo si se cumplen las tres condiciones: el rechazo es por nombre repetido (el mismo detector que las líneas), el plugin había visto ese nombre en otro eje y el eje tiene los mismos grupos que antes del intento (`Alignment.GetSampleLineGroupIds().Count`, leído antes y después); entonces avisa («Civil 3D no dejó crear el grupo 'X' … se creó como 'Eje 2 - X'»). En cualquier otro caso, error sin el texto crudo de Civil 3D (va al historial), la transacción se descarta y no se reintenta («…no se prueba con 'Eje 2 - X' porque el eje pasó de 1 a 2 grupos…», «…el plugin no lo encontró entre los N grupos que leyó…» o «…ni con el nombre alternativo…»). No choca con la regla de no reintentar (regla 4.4 de `CLAUDE.md`): esa regla es para cuando, después de escribir, la relectura no refleja el cambio; aquí Civil 3D rechaza el nombre **antes de crear nada**. El grupo del otro eje no se toca. **Fuentes**: por defecto todas las superficies (terreno), los corredores y las superficies de corredor; las de otra clase no, con aviso; error si no hay ninguna superficie de terreno ("crea el terreno con crear_superficie_tin"); con `fuentes` (lista JSON `["Terreno","Corredor 1"]` o texto `"Terreno; Corredor 1"`) exactamente esas (error con la lista si alguna no está). La clase de cada fuente la decide el tipo del objeto de `SectionSource.SourceId` (superficie, `Corridor` o superficie generada por un corredor); `SectionSourceType` se informa como texto. **Creación**: `SampleLineGroup.Create(nombre, alignmentId)`; con el grupo abierto para escritura, `GetSectionSources()` e `IsSampled` = true/false en cada fuente según la elección; por progresiva, los dos extremos con `Alignment.PointLocation(pk, −ancho_izquierdo)` y `(pk, +ancho_derecho)` y `SampleLine.Create(nombre, groupId, Point2dCollection)`; por línea, `SectionView.Create(nombre, sampleLineId, Point3d)` y, si se pide `estilo_vista` (buscado en `Styles.SectionViewStyles`, error con la lista leída con `DBObject.Name`), `SectionView.StyleId`. **Cuadrícula** (`ArbaMcp.Nucleo.CuadriculaVistas`): columnas de izquierda a derecha con `filas_por_columna` vistas y, en cada columna, la progresiva crece de abajo arriba; la primera vista va en `punto_insercion` o, si falta, a la derecha del eje (desde 1.14.1, la regla de `crear_perfil_terreno_y_vista`: extensión del eje unida a la de sus vistas de perfil y a la de las **vistas de sección de sus grupos de muestreo ya existentes** —`GetSampleLineGroupIds` → `GetSampleLineIds` → `GetSectionViewIds`—, para quedar a la derecha de la vista de perfil y de otro grupo; el resto del dibujo solo de respaldo, con aviso; hasta la 1.14.0, extensión del eje y del dibujo entero); cada vista siguiente se coloca con la **extensión real** de la anterior (`Entity.GeometricExtents`): encima de su borde superior más la separación (10 % de la franja, mínimo 5) o, al empezar columna, a la derecha del borde máximo de la columna anterior; si una extensión no se puede leer, se estima y se avisa. Si algo lanza, la transacción se descarta y no queda nada. `antes`: `existe=false`, `numero_lineas=0`, `numero_vistas=0`. `despues` (previsto en `simular`, releído en la escritura real): nombre, alineamiento, `existe`, `numero_lineas`, `progresiva_primera`/`progresiva_ultima`, `progresivas` (`SampleLine.Station`), `nombres_lineas` (previstos en `simular`, releídos con `SampleLine.Name`; desde 1.14.2), `prefijo_lineas` (el texto que llevan delante o `null`), intervalo, anchos, `fuentes_muestreadas` (en `simular`, las previstas: superficies del dibujo y corredores con línea base en el eje), `numero_vistas` (`SampleLine.GetSectionViewIds`), `filas_por_columna`, `columnas`, `estilo_vista` (`Entity.StyleId` + `DBObject.Name`) y `punto_insercion` (`SectionView.Location` de la primera). `datos`: `lineas` [{numero, nombre, progresiva, ancho_izquierdo, ancho_derecho (de `SampleLine.Vertices` con `Alignment.StationOffset`), secciones (`GetSectionIds` → `Section.SourceName`; lista de textos, sin cambios), secciones_detalle (desde 1.19.3, paralela a `secciones`, en el mismo orden: [{source_name (`Section.SourceName`), superficie (el nombre de la **superficie del dibujo**, también en las de corredor, donde `SourceName` es `"<corredor> <superficie>"`; `null` si la fuente es un corredor o no se identificó), clase (`superficie`, `superficie_corredor`, `corredor` u `otra`; `null` si no se identificó), metodo (con qué intento se identificó: `SampleLine.GetSectionId`, `Section.CorridorSurfaceId`, `Section.SourceId`, `Section.SourceName` o `Section.SourceName (<corredor> <superficie>)`, el orden de `ArbaMcp.Nucleo.IdentificacionSecciones` validado en `calcular_volumenes`; `SampleLine.GetSectionId` solo se llama con el id de las superficies muestreadas, el de `SectionSource.SourceId`; primero las superficies y después los corredores; una sección nunca se asigna a dos fuentes)}])}], `lineas_sin_secciones`, `secciones_identificadas` (desde 1.19.3: {secciones, metodos {intento: número}, sin_identificar}), `nombre_grupo` (desde 1.19.3: {pedido, usado, en_otros_ejes (ejes que ya tenían un grupo con ese nombre), alternativo (o `null`), rechazado_por_civil3d (`true`/`false`), texto_civil3d (el texto del rechazo o `null`), grupos_leidos}), `nombres` (desde 1.14.2: {prefijo_lineas, lineas_que_chocaban (hasta 10), numero_que_chocaban, leidos {lineas, vistas, grupos (desde 1.19.3), lineas_por_ejes, lineas_en_espacio_modelo, lineas_solo_en_espacio_modelo, vistas_por_ejes, vistas_en_espacio_modelo, vistas_solo_en_espacio_modelo, errores}}), `fuentes` [{nombre, clase, tipo, muestreada}], `fuentes_previstas`, `vistas` [{nombre, linea, progresiva, x, y, ancho, alto, estilo}], `vistas_colocadas` [{nombre, fila, columna, x, y}], `separacion`, `punto_insercion_automatico`, `extensiones_leidas`, `solapes` y `grupos_vistas` (`SampleLineGroup.SectionViewGroups`, `IndividualSectionViewGroup`). **Verificación tras crear** (error sin reintentar): el grupo existe, número de líneas y de vistas igual al previsto, cada progresiva ±0,01, al menos una fuente muestreada y todas las pedidas en `fuentes`. Solo avisos: fuentes reales distintas de las previstas, nombres releídos distintos de los previstos, anchos leídos distintos (±0,01), líneas sin secciones, vistas que se solapan, extensiones no leídas, estilo distinto del pedido. **Error sin tocar nada** si no existe el alineamiento, si ya existe un grupo con ese nombre en el **mismo** eje ("Ya existe el grupo de líneas de muestreo 'X' en el alineamiento 'Y'. Usa listar_lineas_muestreo o pasa otro 'nombre'."), si `intervalo`, anchos, rango o `filas_por_columna` no valen, si una fuente pedida no existe o no hay terreno, o si no existe el estilo. Alternativa no usada: `SectionViewGroupCollection.Add` (recibe estilo y bandas, pero la cuadrícula la manda el estilo de grupo del dibujo). Con `simular=true`: bloqueo de lectura, sin copia ni entrada de Deshacer (la simulación solo da el punto de la primera vista). El puente le da 300 s. Camino `Escritura.CrearObjeto` |
| `calcular_volumenes` (1.14.0; recorte de la tabla desde 1.17.1) | terreno, datum, corredor, nombre (por defecto `<corredor> - Volumen`), factor_esponjamiento (1), factor_compactacion (1), estilo, grupo_muestreo, tabla_progresivas (true), simular | Crea una **superficie de volumen TIN** entre el terreno (base) y la superficie Datum del corredor (comparación) con los factores, la reconstruye y devuelve **corte, relleno y neto**, todo en **una transacción y una entrada de Deshacer**. **Elección** (`ArbaMcp.Nucleo.Volumenes`): sin `terreno`, la única superficie TIN que no es de corredor ni de volumen (error con la lista si hay varias: "Hay varias superficies TIN que pueden ser el terreno: Terreno, Terreno 2. Pasa 'terreno'..."; error con la pista `crear_superficie_tin` si no hay ninguna); sin `datum`, la superficie de corredor `<corredor> - Datum` del corredor pedido o del único corredor del dibujo (error con la lista si hay varios corredores); si no hay una con ese nombre, la única del corredor con el código de vínculo `Datum` (aviso); error con la pista `crear_superficies_corredor` si no hay ninguna, y con `reconstruir_corredor` si aún no tiene superficie en el dibujo (`CorridorSurface.SurfaceId` vacío). Error si `terreno` o `datum` no existen ("No existe la superficie 'X' ('terreno'). Usa listar_superficies."), si son superficies de volumen, si son la misma, o si se pasan `corredor` y un `datum` que no es de ese corredor. **Factores** (finitos, mayores que 0 y como mucho 5; aviso fuera de 0,5 a 2): **corte ajustado = corte × `factor_esponjamiento` (`CutFactor`); relleno ajustado = relleno × `factor_compactacion` (`FillFactor`); neto = corte ajustado − relleno ajustado** (positivo: sobra material; negativo: falta y hay que traer préstamo). Ejemplo: corte 1000 m³ × 1,25 = **1250**; relleno 800 m³ × 1,10 = **880**; neto **+370 m³** (`balance: "sobra"`). Un coeficiente menor que 1 (compactado/suelto) se pasa como su inverso: el plugin no convierte. **Creación**: `TinVolumeSurface.Create(nombre, idTerreno, idDatum)` (o con `styleId` si se pide `estilo`, buscado en `Styles.SurfaceStyles` con la lista leída con `DBObject.Name`), `CutFactor`, `FillFactor` y `Surface.Rebuild()`. **Relectura** (transacción nueva): `GetVolumeProperties()` (`Unadjusted`/`Adjusted` `Cut`/`Fill`/`NetVolume`, `BaseSurface`, `ComparisonSurface`), `CutFactor`/`FillFactor`, `GetTinProperties().NumberOfTriangles`, `GetGeneralProperties` y el estilo (desde 1.17.6 con `Entity.StyleId` + `DBObject.Name`, ver *Seguridad de escritura*, regla 8; hasta la 1.17.5 `StyleName` por reflexión). `antes`: `superficie`, `existe=false`. `despues` (previsto en `simular`, releído en la escritura real): `existe`, `tipo` (`TinVolume`), `superficie_base`, `superficie_comparacion`, `factor_corte`, `factor_relleno`, `estilo`, `grupo_muestreo` y, en la escritura real, `corte`, `relleno`, `neto` (ajustados), `triangulos` y `esta_desactualizada` (en `simular`, `lineas_tabla`). `datos`: `superficie_volumen` (el nombre creado), `superficie_base`, `superficie_comparacion`, `corredor`, `elegidas_automaticamente` {terreno, datum, corredor, nombre}, `factores` {esponjamiento, compactacion, convencion}, `corte`, `relleno`, `neto`, `balance` (`sobra`/`falta`/`compensado`), `texto` (la frase del balance), `sin_ajustar` {corte, relleno, neto}, `civil3d` (los seis volúmenes y los dos factores tal como los da Civil 3D), `convencion_neto_civil3d` (signo del neto de Civil 3D: `corte_menos_relleno`, `relleno_menos_corte`, `indeterminada` si corte y relleno son iguales, u `otra`), `unidades` (unidades del dibujo al cubo), `estilo`, `triangulos`, `extension`, `tabla_progresivas`, **`puntos_secciones`** (desde 1.14.3; en `simular`, en `despues` junto con `supuesto_ejes` {comprobado, lineas_comprobadas_con_la_superficie, motivo}): {linea, pk, ancho_linea {izquierdo, derecho}, terreno y datum {superficie, left_offset, right_offset, left_swath_width, right_swath_width, minmum_elevation, maximum_elevation, numero_puntos, primeros y ultimos (3 puntos {x, y} cada uno)}, cotas_comparadas [{superficie, desplazamiento, cota_seccion, cota_superficie, diferencia}], comprobacion_completa, tramo_valido (desde 1.17.1; solo diagnóstico) {desde_comun, hasta_comun, tramos [{desde, hasta}], ancho_valido, ancho_descartado, puntos_probados}} de la línea comprobada (o de la primera con las dos secciones), e **`identificacion_secciones`** (desde 1.14.2; en `simular`, en `despues`, porque la simulación no devuelve `datos`): {grupo, alineamiento, orden (los cinco intentos), terreno y datum {superficie, corredor, metodos {intento: líneas}, lineas, lineas_sin_seccion}, primera_linea {linea, pk, get_section_id {terreno, datum: `null` o {de_la_linea, source_name}}, secciones [{source_name, source_type (`SectionSourceType` como texto), source_id y corridor_surface_id ({nombre, tipo, es_el_terreno, es_la_datum} del objeto, o `null`), es (`terreno`, `datum` o `null`)}]}} del grupo elegido o, si no hay, del primer candidato (para ver por qué no vale). **Tabla por progresivas** (solo lectura; nunca rompe la herramienta): del grupo `grupo_muestreo` (error si no existe: se pidió) o del único grupo del eje del corredor con secciones de las dos superficies (si no hay o hay varios, `null` con aviso). Por línea, `SampleLine.GetSectionIds()` → la sección del terreno y la del Datum, **identificadas por intentos** (desde 1.14.2, `ArbaMcp.Nucleo.IdentificacionSecciones`; hasta la 1.14.1 solo por `Section.SourceId` o el nombre exacto, y la Datum no se encontraba: en sus secciones `SourceId` no es la superficie del dibujo y `SourceName` es `"Corredor 1 Corredor 1 - Datum"`, informe 1.14.0 del 14/11/2026, paso 6): 1) la sección que devuelve `SampleLine.GetSectionId(id de la superficie)` si es de la línea, 2) `Section.CorridorSurfaceId` igual al id, 3) `Section.SourceId` igual al id, 4) `SourceName` igual al nombre de la superficie, 5) `SourceName` igual a `"<corredor> <superficie>"`; nombres enteros, sin mayúsculas ni espacios de más, nunca por «contiene» (no se confunden `Corredor 1`, la Top ni `Terreno 2`), y la Datum nunca toma la sección del terreno; cada lectura protegida (si un miembro lanza, se pasa al intento siguiente sin aviso). No se usa `SectionSource.GetSectionIds`: exige abrir el grupo para escritura, imposible en la simulación. Sus puntos `Section.SectionPoints` → `SectionPoint.Location` (X = desplazamiento, Y = cota: **supuesto** que el plugin comprueba; si no cuadra, la tabla sale con `numeros: false`, el motivo y un aviso). Desde 1.14.3 la comprobación que bloquea es: cada punto dentro del **ancho real de la línea de muestreo** (sus vértices con `Alignment.StationOffset`, ±0,01) y, en la primera línea en que se puede, la **cota de la sección del terreno y de la de la Datum igual (±0,01) a la de su superficie** (`Surface.FindElevationAtXY` en `Alignment.PointLocation(pk, desplazamiento)`) en el eje y a cada lado (hasta 5 m, o la mitad del tramo común a ese lado), lo que comprueba también el signo izquierda/derecha; un punto fuera de una TIN no cuenta y se prueba otro. `LeftOffset`/`RightOffset` y `MinmumElevation`/`MaximumElevation` ya **no bloquean** (hasta la 1.14.2 sí, y la tabla de la Datum salía sin números: dieron −3.9 a 3.6 con puntos de −30 a 30, informe 1.14.2 del 14/11/2026, paso 8): si no cuadran, aviso, y el plugin calcula el área de corte (terreno por encima del Datum) y de relleno en el tramo de desplazamientos común y el volumen entre líneas por **áreas medias**: (A₁ + A₂) / 2 × distancia, con los factores, acumulados y ordenada de masas. **Desde 1.17.1** el área de cada línea se cuenta **solo en los tramos de desplazamiento en que existen la Datum y el terreno**, como hace la superficie de volumen (hasta la 1.14.3 se contaba todo el tramo común de las dos secciones, y la sección de la Datum llega al ancho de la línea, ±30 m, aunque su TIN acabe antes: la tabla dio corte +16,58 % y relleno +4,13 % frente a la superficie, informe 1.14.3 del 14/11/2026): en cada línea se prueba `Surface.FindElevationAtXY` de la Datum y, si existe, del terreno en `Alignment.PointLocation(pk, desplazamiento)` (fuera de la TIN lanza y cuenta como «no existe») en los puntos de las dos secciones, en el punto medio de cada tramo y cada 5 m como mucho, y cada borde se afina por bisección hasta 0,01 m, del lado de dentro (unos 40 puntos por línea; `ArbaMcp.Nucleo.Volumenes.Recortar`). Una línea sin ningún tramo válido suma área 0 (aviso), y si el recorte de una línea falla se cuenta su tramo común entero (aviso). Supone líneas perpendiculares al eje, como las de `crear_secciones`. `tabla_progresivas`: `grupo`, `alineamiento`, `metodo`, `numeros`, `supuesto_ejes` {comprobado, lineas_comprobadas_con_la_superficie, motivo}, `numero_lineas`, `tramos`, `tramos_sin_volumen`, `recorte` (desde 1.17.1; `null` sin números) {metodo, precision (0.01), paso_maximo (5), lineas, lineas_recortadas, lineas_sin_tramo_valido, lineas_con_varios_tramos, ancho_medio_descartado (media de las líneas recortadas), ancho_maximo_descartado, puntos_probados}, `totales` {corte, relleno, corte_ajustado, relleno_ajustado, neto}, `diferencia_con_superficie_pct` {corte, relleno} y `filas` [{linea, pk, area_corte, area_relleno, volumen_corte, volumen_relleno, volumen_corte_ajustado, volumen_relleno_ajustado, corte_acumulado, relleno_acumulado, masa, falta, ancho_descartado (desde 1.17.1)}]. No es la tabla de materiales de Civil 3D (vía alternativa no usada: `SampleLineGroup.MaterialLists`, propuesta para una 1.14.x). **Verificación tras crear** (error sin reintentar; la superficie queda en el dibujo y el error dice cómo quitarla): `tipo` `TinVolume`, `factor_corte` y `factor_relleno` releídos iguales a los pedidos, base y comparación releídas iguales a las elegidas (aviso si no se pueden leer), volúmenes legibles y corte o relleno distintos de 0. Solo avisos: ajustado de Civil 3D distinto de sin ajustar × factor, superficies o corredor desactualizados (no se reconstruye nada), 0 triángulos, tabla más de un 10 % distinta de la superficie, tramos sin volumen, puntos de sección fuera de `LeftOffset`/`RightOffset` o de las cotas mínima y máxima (desde 1.14.3), líneas sin tramo dentro de las dos superficies o que no se pudieron recortar (desde 1.17.1). **Error sin tocar nada** si ya existe una superficie (del dibujo o de corredor) con ese nombre ("Ya existe la superficie 'Corredor 1 - Volumen'. Usa listar_superficies o pasa otro 'nombre'."), si un factor no vale, si no existe el estilo o el grupo pedido, o en los casos de la elección. Con `simular=true`: bloqueo de lectura, sin copia ni entrada de Deshacer; no calcula volúmenes (dice qué superficies, factores y grupo se usarán). El puente le da 300 s. No usa `ejecutar_comando`. Camino `Escritura.CrearObjeto` |
| `aplicar_peralte` (1.20.0) | alineamiento*, curvas* (json), simular | Pone el **peralte** en las curvas circulares de un eje **sin peralte** con los valores pedidos (sin norma: con `velocidad_diseno` lo calcula el puente, ver *aplicar_peralte con la norma*). `curvas`: `[{"pi": 2, "estaciones": [{"progresiva": 105.2, "tipo": "<tipo>", "region": "<región>", "pendientes": {"<segmento>": -2.0}}]}]`; `pi` es el número de PI de `listar_pis` (curva circular, con o sin espirales desde 1.24.1; un PI sin curva o un tipo no soportado, error), `tipo`, `region` (opcional) y los segmentos son los nombres de `listar_peralte` → `enumerados` (uno que no existe: error con la lista real, sin tocar nada), pendientes en % con signo. Rechaza, sin tocar nada: PI repetido, curva sin estaciones, estación sin progresiva, tipo o pendientes, números no finitos, progresivas repetidas (0,001 m) o fuera del eje. Avisa si las progresivas de dos curvas se cruzan o si el eje tiene activado un archivo de criterios de diseño. **Si el eje ya tiene peralte** (desde 1.21.2: alguna progresiva crítica en sus curvas de peralte, o en `Alignment.SuperelevationCriticalStations` alguna que no sea `BeginAlignment` ni `EndAlignment`; las curvas vacías y esas dos las crea Civil 3D con el eje, validado el 17/11/2026, `VALIDACION_120` paso 2; hasta la 1.21.1 contaba cualquier curva o progresiva y rechazaba todos los ejes) responde «El eje 'X' ya tiene peralte (N curvas de peralte, M progresivas críticas): aplicar_peralte solo escribe en un eje sin peralte y no borra el que hay. Míralo con listar_peralte.»: no borra ni reemplaza (regla 4) y, con la comprobación previa, sale sin copia ni Deshacer. N cuenta las curvas con progresivas y M las progresivas que no son de contorno. Escritura: por curva, desde 1.21.2, la curva de peralte **vacía** del eje que va del PC al PT del PI (0,001 m) si la hay (la que Civil 3D creó con el eje; no se crea otra); si no, `AlignmentArc` del PC del PI → subentidad 0 (desde 1.24.1, en una curva con espirales, el `AlignmentSubEntityArc` del grupo que empieza en el PC, que es el SC) → `SuperelevationCurves.AddUserDefinedCurve(sub, sub)`; → en `CriticalStations` **de esa curva**, `Add(progresiva, tipo, región)` (o `Add(progresiva, tipo)` sin región) → `GetCriticalStationAt(progresiva, 0.001)` → `SetSlope(segmento, % / 100)` (tanto por uno, **por verificar**). Relee y verifica cada progresiva pedida (0,001 m; la busca en las curvas de peralte y, si no está en ninguna, en `Alignment.SuperelevationCriticalStations`), su tipo y cada pendiente (0,001 %); si no cuadra, error sin reintentar. Las progresivas que Civil 3D añada por su cuenta van a `avisos` (no las de contorno, que ya estaban). `despues.numero_curvas` = las curvas de antes (también las vacías) más una por cada curva pedida sin curva vacía; en la simulación, cada curva de `despues.curvas` dice `nombre` (el de la curva vacía o «(lo pone Civil 3D)») y `curva_de_peralte` (`existente` o `nueva`). **Comprobación entre progresivas** (tarea 7.4, solo en la escritura real; la simulación no lee nada nuevo): tras la relectura, por cada curva pedida toma el pk del **centro del peralte total**, entre las progresivas `BeginFullSuper` y `EndFullSuper` escritas (si la curva no tiene las dos, el centro del tramo entre dos progresivas seguidas con las mismas pendientes, el de mayor pendiente), y lee en ese pk con `Alignment.GetCrossSlopeAtStation(pk, segmento, true)` cada segmento escrito en las dos progresivas; lo esperado es la media de las dos (igual a las dos en el peralte total). Si un valor difiere más de **0,05 puntos de %**, **aviso, no error** (aún no está validado): «El eje no devuelve el peralte escrito en el pk 0+282.832 (PI 1; segmento LeftOutLaneCrossSlope: leído -2 %, escrito 6 %): el corredor podría no seguirlo. Mira listar_peralte con progresivas.»; si la lectura falla, «No se pudo leer el peralte en el pk ... con Alignment.GetCrossSlopeAtStation (...)»; si la curva no tiene tramo, un aviso con el motivo. **Bombeo en los extremos del eje** (1.22.1, tarea 7.6): Civil 3D deja las progresivas de contorno `BeginAlignment` y `EndAlignment` con las pendientes en **0 %** y no las cambia al añadir las de las curvas, así que en las rectas de los extremos el eje interpola de 0 al bombeo: en la validación de la ronda E (20/11/2026, `Eje Peralte`, `EndNormalCrown` en el pk 192 a −2 %) `listar_peralte` dio **−1.0417 %** en el pk 100 en los dos carriles, y el corredor saldría casi plano. Desde la 1.22.1, en la misma transacción, `aplicar_peralte` pone en `BeginAlignment` las pendientes de la primera `EndNormalCrown` de la primera curva pedida y en `EndAlignment` las de la última `BeginNormalCrown` de la última curva, en los mismos segmentos, con el mismo `SetSlope` (la progresiva de contorno se busca en `Alignment.SuperelevationCriticalStations` por `StationType` y `Station`; miembros ya usados). No se escribe (aviso con el motivo, también al simular) si la curva no tiene esa progresiva de bombeo normal, si el eje no tiene la de contorno o si la de contorno no queda antes (o después) de ella; si `SetSlope` falla en un extremo, aviso «No se pudo poner el bombeo normal en BeginAlignment (0+000.000) (SuperelevationCriticalStation.SetSlope: ...): el corredor podría salir casi plano en la recta inicial. ...» y el resto del peralte se escribe igual. Los extremos escritos se verifican en la relectura como las demás progresivas (0,001 %; si no cuadran, error sin reintentar: «BeginAlignment, 0+000.000: pendiente de 'LeftOutLaneCrossSlope' 0 % en vez de -2 % (el bombeo normal)»), y la comprobación entre progresivas añade un pk en la **mitad de la recta inicial** (entre `BeginAlignment` y esa `EndNormalCrown`) y otro en la de la **final**, que esperan el bombeo (filas con `tramo` «recta inicial»/«recta final»; aviso «... en el pk 0+096.000 (recta inicial, junto al PI 2; segmento ...: leído -1 %, escrito -2 %) ...»). La simulación devuelve en `despues.bombeo_en_extremos` lo previsto. **Carriles que ignoran el peralte** (1.22.1, tarea 7.6, solo en la escritura real, tras escribir): por cada corredor cuya línea base usa el eje (`Baseline.AlignmentId`) y cada ensamblaje de sus regiones, revisa los parámetros de los subensamblajes con la lectura de `listar_ensamblajes` → `parametros_detalle` (`ParamBase.Key` y la opción de `ParamLong.GetEnumData`, con `ref`): un parámetro con **clave** `UseSuperelevation` (nunca por el nombre visible) y opción `None` (o, si no se lee la opción, valor 6) da el aviso «El corredor 'X' usa el subensamblaje 'Y' con UseSuperelevation = None: ese carril no sigue el peralte del eje (validado el 20/11/2026). Cámbialo en Propiedades del subensamblaje (por ejemplo, a RightLO/LeftLO según el lado) y reconstruye el corredor.»; cada lectura en su `try`: si falla, «No se pudo comprobar si los carriles del corredor 'X' siguen el peralte del eje (...)». Devuelve `antes`/`despues` (`tiene_peralte`, `numero_curvas`, `numero_estaciones`, `curvas`) y `datos`: `curvas_de_peralte` (desde 1.21.2: por PI, `curva` y `origen`, existente o nueva), `bombeo_en_extremos[]` (1.22.1: por extremo `extremo`, `tipo`, `progresiva`, `progresiva_texto`, `desde` {`pi`, `tipo`, `progresiva`}, `pendientes`, `se_escribe`, `escrito`, `motivo` y `leido`, las pendientes releídas), `carriles_sin_peralte[]` (1.22.1: `corredor`, `ensamblaje`, `grupo`, `subensamblaje`, `lado`, `clave`, `valor`, `opcion`), `comprobacion_entre_progresivas[]` (tarea 7.4: una fila por segmento con `pi`, `progresiva`, `progresiva_texto`, `criterio`, `segmento`, `escrito`, `leido`, `diferencia`, `coincide`, `tramo` en las rectas de los extremos (1.22.1) y, si la lectura falla, `error`; o una por curva sin pk con `motivo` y `coincide: null`), `lectura_entre_progresivas`, `estaciones_del_eje`, `escala_pendientes` y `deshacer` (qué se añadió y cómo volver atrás: `_.UNDO 1` sin zoom, **por verificar**, o la copia). No hay `deshacer_peralte`: `SuperelevationCurveCollection` no tiene ningún método para quitar curvas (catálogo, 17/11/2026) **1.25.0 (A5):** `curvas` deja de ser obligatoria en el esquema (sigue siéndolo salvo con `solo_bombeo`). `pis` (json, lista de PI): escribe solo en esas curvas en un eje que ya tiene peralte en otras; cada PI debe estar sin peralte (error si una curva con peralte cubre su arco) y avisa si su transición pisa la de otra; el bombeo de un extremo solo se toca si ninguna curva con peralte queda entre él y las pedidas. `reemplazar` (boolean) + `confirmar_reemplazo` (el nombre del eje): vacía **todo** el peralte (`SuperelevationCriticalStationCollection.RemoveAt` en cada curva y en el eje, salvo BeginAlignment y EndAlignment) y escribe el pedido, en la misma entrada de Deshacer. `solo_bombeo` (boolean) + `bombeo` (%, carriles) y `bombeo_bermas` (%, opcional): sin curvas, pone el bombeo normal en BeginAlignment y EndAlignment (sin progresivas críticas el corredor pondría los carriles a 0 %). Con la norma, el puente respeta `pis` (solo manda esas curvas). **Validación 1.25.0 (F9, F10)**: `region` acepta también lo que da `listar_peralte` en cada progresiva (`In` = `BeginingAttainmentRegion`, `Out` = `EndingAttainmentRegion`; por verificar); `antes`/`despues` traen `bombeo_extremos` («Tipo.segmento» → %), así que `solo_bombeo` ya no responde `cambios: []`. En el puente, `bombeo` es un campo compartido con la norma: solo, va directo al plugin; con `velocidad_diseno`, es el bombeo del proyecto (se usa su valor absoluto). **Auditoría (H1, H4)**: con `solo_bombeo`, un `bombeo` o un `bombeo_bermas` mayor que 0 se rechaza sin tocar nada («va con signo negativo: ... por ejemplo -2, no 2»; antes se escribía el bombeo al revés sin aviso); y `solo_bombeo` con datos de la norma lo rechaza el puente sin llamar a Civil 3D («solo_bombeo no usa la norma ...»). |
| `crear_bordes_calzada` (1.21.0; con la norma, en el puente; `AddWidening` sin signo desde 1.21.3, con el rango adelantado una transición desde 1.21.4 y 40 m de transición por defecto desde 1.22.1) | eje*, desplazamiento* (media calzada, > 0), nombre_izquierdo (por defecto `<eje> - Borde izq`), nombre_derecho (por defecto `<eje> - Borde der`), estilo, ensanchamientos (json), simular; en el **puente**: velocidad_diseno, numero_carriles, ancho_calzada, vehiculo_diseno, longitud_transicion y, desde la tarea 7.5, reduccion_t30220 (boolean, por defecto false) (con alguno de ellos el puente calcula el sobreancho de la DG-2018 y `desplazamiento` deja de ser obligatorio; P5, opción F: por defecto Sa **entero**, sin el factor de la T302.20; la reducción solo con `reduccion_t30220: true`, calzada de 7,20 m y V ≤ 80 km/h, con el factor mayor de las dos filas vecinas y sin bajar de 0,40 m; ver *crear_bordes_calzada con la norma*) | Crea los **dos bordes de calzada** de un eje en **una sola transacción y una sola entrada de Deshacer**: `Alignment.CreateOffsetAlignment(nombre_izquierdo, idEje, −desplazamiento, idEstilo)` y `CreateOffsetAlignment(nombre_derecho, idEje, +desplazamiento, idEstilo)` (el signo negativo a la izquierda es un **supuesto**: el catálogo no lo documenta y la verificación lo comprueba midiendo), los pone en la capa de alineaciones de la configuración del dibujo (`Entity.LayerId`; si falla, aviso) y, por cada elemento de `ensanchamientos` (`[{"borde": "izquierdo", "progresiva_inicial": 220, "progresiva_final": 345.66, "sobreancho": 0.6, "longitud_transicion": 40}]`; `borde` izquierdo o derecho en el sentido de avance del eje, `sobreancho` > 0 lo que se suma a la media calzada, `longitud_transicion` opcional, ≥ 0), `OffsetAlignmentInfo.AddWidening(progresiva_inicial − longitud_transicion, progresiva_final, total)` (desde 1.21.4, `datos`/`despues` lo dan en `rango_add_widening`. **Sin `longitud_transicion`, 40 m desde 1.22.1** (`longitud_transicion: 40` y `longitud_transicion_por_defecto: true` en cada ensanchamiento, también en `simular`) con el aviso «El ensanchamiento N no tiene 'longitud_transicion': se usan 40 m (DG-2018, 302.09.02: «Normalmente la longitud para desarrollar el sobreancho será de 40 m»). Sin ella, Civil 3D deja la transición en 0 m y el borde da un salto (validado el 20/11/2026).»: `AddWidening` sin escribir `TransitionDescription.Length` dejó las transiciones de **0 m** (entrada 60–60, salida 140–140) aunque los ajustes del comando (`SettingsCmdAddWidening`) decían 25 m (20/11/2026, informe de la ronda E, paso 5.2); de 1.21.4 a 1.22.0 se pasaba el rango tal cual con otro aviso. Con `longitud_transicion: 0` explícito, sin transición y un aviso de que el borde dará un salto. Por qué se adelanta: Civil 3D 2027 pone la transición de **entrada al principio** del rango que recibe y la de **salida después del final**, y una transición lineal **dentro de la curva** salió deformada —sobreancho medido 1,05 m con 0,6 pedidos— mientras que en la recta salió bien; 20/11/2026, `VALIDACION_121`, paso 3, con la 1.21.3; hasta la 1.21.3 se pasaba el rango pedido) con total = \|NominalOffset\| + sobreancho, **sin signo** (desde 1.21.3; hasta la 1.21.2 llevaba el signo de `NominalOffset` y en el borde izquierdo Civil 3D 2027 respondió `ArgumentException: The offsetDistance value must greater than 0. Nombre del parámetro: offsetDistance`, 20/11/2026, `VALIDACION_121`, paso 3). Cada llamada a Civil 3D (`CreateOffsetAlignment` del borde izquierdo, la del derecho, cada `AddWidening`) tiene su propio error, que dice el miembro, el borde y los valores, más el texto de Civil 3D; se lanza sin la excepción interna para que llegue entero a la respuesta y a `mcp_log.jsonl`, y el texto original con su traza va a `leer_historial` (desde 1.21.3). Fija la longitud (la pedida o los 40 m por defecto) con `EntryTransition`/`ExitTransition.TransitionDescription.Length` de la región que cubre el rango (`OffsetAlignmentInfo.Regions`); si no puede, aviso. Estilo: `estilo` o el de alineaciones de la configuración (`SettingsAlignment.StyleSettings.AlignmentStyleId`). **Error sin tocar nada** si no existe el eje, si el eje ya es un borde (`IsOffsetAlignment`), si ya existe un alineamiento con alguno de los nombres (con la lista de alineamientos del dibujo), si los dos nombres son iguales, si `desplazamiento` ≤ 0, si no existe el estilo, o si un ensanchamiento no tiene borde, va al revés, sale del eje (contando la transición), tiene sobreancho ≤ 0 o se solapa con otro del mismo borde (contando las transiciones); como mucho 1000 (200 hasta la 1.24.0). Si no cabe por los 40 m por defecto, el error lo dice y propone pasar `longitud_transicion` menor (0 si no se quiere transición). Si el eje ya tiene alineamientos desplazados, aviso con sus nombres. `antes`: `eje`, `existe_izquierdo=false`, `existe_derecho=false`, `bordes_existentes`; `despues` (previsto en `simular`): además `izquierdo` y `derecho` con `nombre`, `lado`, `desplazamiento_nominal`, `estilo`, `capa` y sus `ensanchamientos` (cada uno con `desplazamiento_total` y `transicion_prevista`); en la escritura real, releídos y **medidos** como en `listar_bordes_calzada`, y cada ensanchamiento con `medido` (`sobreancho_medido`, `transicion`: `fuera` si el rango pedido quedó como tramo pleno y las transiciones fuera, `dentro` si las transiciones quedaron dentro del rango, `otra`; `explicacion_transicion` y `zona_medida`) y `longitud_transicion_aplicada`. **Verificación tras crear** (error sin reintentar): existen los dos, son desplazados del eje, \|`NominalOffset`\| = desplazamiento (±0,001), cada borde está **medido** en su lado y a `desplazamiento` (±0,005) fuera de los ensanchamientos, el mayor sobreancho medido en el rango de cada ensanchamiento es el pedido (±0,005; si coincide con el total, el error dice que AddWidening sumó en vez de tomar el total) y el estilo releído es el previsto. **Aviso** (no error) si la transición no quedó fuera del rango pedido o no mide `longitud_transicion`: es la pregunta decisiva de la validación 1.21.0. `datos`: `eje`, `desplazamiento`, `estilo`, `capa`, `bordes`, `numero_ensanchamientos` y `siguiente_paso` (asignar los bordes a los carriles del corredor con `asignar_objetivos`, tipo `desplazamiento`, y `reconstruir_corredor`). Lógica sin Civil 3D en `ArbaMcp.Nucleo.BordesCalzada`. Camino `Escritura.CrearObjeto` **1.25.0 (A4):** `reemplazar` (boolean): si ya hay bordes **de este eje** con esos nombres, se borran (`DBObject.Erase`) y se crean de nuevo en la misma transacción, con aviso de los corredores que los tenían como objetivo (hay que reasignarlos); un alineamiento con ese nombre que no sea borde del eje sigue siendo error. Los parámetros de creación y las firmas del eje y del peralte se guardan en `Entity.Description` de cada borde (`parametros_norma`, json, lo pasa el puente con los datos de la DG-2018). La transición nunca empieza ni acaba a menos de **1 m** de un extremo del eje: se recorta con aviso (si empezaba en la progresiva inicial, Civil 3D fundía el ensanchamiento con la primera región y dejaba un escalón en el PT). En el puente: `actualizar` = true rehace los bordes con los datos guardados y el eje y el peralte de ahora (lee `listar_bordes_calzada` y llama con `reemplazar`); los **articulados** sin `longitud_vehiculo` (T2S1, T3S3, BA-1...) usan L = √(suma de los cuadrados de sus separaciones de ejes de la T202.01, leídas de la base), el criterio de AASHTO (P6 = opción c, decidida el 30/11/2026; no es de la DG-2018): T3S3 13,07 m, T2S1 13,87 m; con `reduccion_t30220`, un reducido por debajo de 0,40 m **no se aplica** (antes se subía a 0,40; P5 punto b y P7, decididos el 29/11/2026); `propuesta_norma.nota_xml_criterios` explica por qué no se usa el método «formula estandar» del XML de criterios de Civil 3D. **Validación 1.25.0 (F11)**: con `reemplazar`, `antes.existe_izquierdo`/`existe_derecho` dicen `true` si el borde existe. |
| `interseccion` (1.29.0; con la norma, en el puente) | accion* (proponer, crear, listar), principal*, secundaria*, media_calzada_principal*, media_calzada_secundaria* (m al borde del pavimento, > 0), cruce (si se cruzan varias veces), radio (todas las esquinas) o esquinas (json: `[{"esquina": 1, "radio": 15}, {"esquina": 2, "radio_extremo": 36, "radio_central": 12, "desplazamiento": 0.6}]`), rasante_principal, rasante_secundaria, bombeo (%, por defecto 2), dp_principal, dp_secundaria, nombre, estilo, parametros_norma (json, lo pasa el puente), tipo_curva_api y tipo_curva_api_tres_centros, convencion_desplazamiento (sin_signo por defecto, validado en Civil 3D el 06/12/2026; circulacion da lo mismo en un acuerdo de esquina; progresivas lo deja del lado contrario), simular; en el **puente**: vehiculo_diseno, trafico_por_tipo, umbral_pct, velocidad_diseno, velocidad_secundaria, velocidad_giro, peralte_giro, tipo_acuerdo, solo_esquinas, control (ver *interseccion con la norma*) | Intersección a nivel de dos ejes (DG-2018, 502). La API no crea el objeto `Intersection`: se crean los **acuerdos de esquina** (alineamientos conectados). **proponer** y **listar** solo leen (contexto de lectura por `EsLectura`, sin Deshacer ni copia). **proponer**: el cruce (`Entity.IntersectWith`, como `interseccion_ejes`; si hay varios, `cruce`), `angulo_cruce`, `tipo` (cruce o T: la secundaria debe llegar al **eje** de la principal; una rama existe si el eje sigue al menos 10 m más allá del borde de la otra vía, y una cola más corta se avisa y no cuenta), `ramas` (eje, sentido, rumbo) y `esquinas` numeradas (entrada, salida, `etiqueta`, `angulo_giro` de la Tabla 502.02 = 180° − ángulo entre ramas, `cruce_bordes`); con radios, además `tipo` (simple o tres_centros), `tangente` (simple R·tan(Δ/2); tres centros simétrica, con (R1 − R2)(1 − cos α) = desplazamiento), `longitud`, `conexion_entrada` y `conexion_salida` (eje, `pk` afinada con `Alignment.StationOffset`, `pk_eje_recto`, `desplazamiento` con signo, x, y, `dentro_del_eje`), `angulo_giro_real` (entre las direcciones de los ejes en las conexiones: en ejes curvos no es el del cruce; aviso si difiere más de 0,5°) y, con las dos rasantes, `perfil` (cotas de inicio y fin = rasante del eje − bombeo × desplazamiento, `con_bombeo` false y aviso si un eje tiene peralte en el cruce); con dp, `triangulo_visibilidad` (502.03.02); `pendientes_502_12` por rama de la secundaria (carril prolongado de la principal frente a la secundaria, en %; `comprobado: false` si la principal tiene peralte en el cruce: una curva de `Alignment.SuperelevationCurves` con estaciones críticas, `CriticalStations`; la curva vacía que Civil 3D crea en cada arco de un eje nuevo no cuenta); `tipos_curva_api` (`Enum.GetNames(CurbReturnCurveGroupType)`) y `avisos` (cruce de menos de 60°, que la DG-2018 considera inconveniente, 502.03.03 y 502.05.01; colas cortas; conexiones fuera del eje; giro real; peralte). **crear** (escritura por `Escritura.CrearObjeto`: comprobaciones, copia, **una** entrada de Deshacer): por cada esquina con radio, `Alignment.CreateConnectedAlignment('<nombre> - Esquina <n>', SiteId, LayerId, estilo, conjunto de etiquetas de alineamiento de la configuración, ConnectedAlignmentParams)` con `Incoming/OutgoingParentAlignmentId`, `...Station` (la conexión afinada), `OffsetIn/OffsetOut` (el desplazamiento según `convencion_desplazamiento`), `ConnectionOverlapLengthIn/Out` = 1 m (Civil 3D rechaza 0: un tramo recto sobre el borde antes y después de la curva, que también tiene que caber en el eje; el acuerdo mide la curva más 2 m, y los solapes no cuentan en `curvas` ni en `giro_medido`, aunque en un eje curvo lleguen como arcos), `CurveGroupType` (elegido **por su nombre**: el catálogo no trae los valores; `tipo_curva_api` lo fuerza) y `CurveRadius` o `ArcIn/Middle/OutRadius` + `ArcIn/OutLength`; **antes de confirmar** mide cada acuerdo sobre sus dos ejes: el inicio y el final sobre el borde pedido (±0,05 m; detecta si salió al revés o del lado contrario y propone otra `convencion_desplazamiento`), tangente a los dos ejes reales en sus extremos (±2°), con los radios pedidos (±0,01 m, por subentidades: `AlignmentEntity.SubEntityCount` y `AlignmentSubEntityArc`) y con el giro que hay entre los ejes (±2°: descarta un arco que dé la vuelta por fuera); si algo no cuadra, error y la transacción se descarta (nada queda escrito). No compara la longitud con la de los ejes rectos (en ejes curvos Civil 3D la ajusta). Con las dos rasantes, su perfil `<acuerdo> - Rasante` (`Profile.CreateByLayout` y dos `AddPVI`). La descripción guarda `parametros_norma`. **Relectura tras crear**: `IsConnectedAlignment` de todos; si falla, el error dice que los acuerdos quedaron en el dibujo y que un `_.UNDO 1` los quita. Error sin tocar nada si falta un radio, una conexión cae fuera del eje, el nombre ya existe, el estilo no existe o no se reconoce el tipo de curva. **listar**: los alineamientos con `IsConnectedAlignment` (padres, desplazamientos, radios, curvas, perfiles, descripción). Geometría sin Civil 3D en `ArbaMcp.Nucleo.Interseccion`. Miembros **por verificar** (`VALIDACION_129`, paso 0). |
| `editar_alineamiento` (1.25.0) | accion* (prolongar, recortar, unir, borrar, renombrar, reemplazar), alineamiento*, longitud, extremo, punto (json), con, radio, nombre, confirmar, vertices (json), handle, capa, radios_por_pi (json), reproyectar_rasantes, simular | **prolongar**: `AlignmentEntityCollection.AddFixedLine(última, longitud)` (colineal; deja un PI de deflexión 0, aviso); **recortar**: `AlignmentLine.Length` de la última tangente (por reflexión, por verificar); **unir**: `AddFixedLine(última, fin, punto)` hasta `punto` [x, y] o el inicio del eje `con` y, con `radio`, `AddFreeCurve(última, nueva, radio, Radius, false, Compound)` (radio exacto, se comprueba ±0,01); **borrar** (con `confirmar` = el nombre): `DBObject.Erase` (borra sus perfiles y vistas; error si es línea base de un corredor; aviso de sus bordes); **renombrar**: `Alignment.Name`; **reemplazar** (con `confirmar`; error si es línea base): crea el eje nuevo desde `vertices` o una polilínea con `radio`/`radios_por_pi` (como `crear_alineamiento_desde_polilinea`) con el estilo, la capa, el conjunto de etiquetas y el sitio del viejo, pasa sus rasantes FG por su posición en planta (`reproyectar_rasantes`, por defecto true; como `editar_rasante reproyectar`), borra el viejo y le pone su nombre. Solo el extremo `fin`. Todo en una entrada de Deshacer, con relectura (`longitud` ±0,01, entidades, curvas, perfiles). |
| `editar_rasante` (1.25.0) | accion* (anadir_pvi, quitar_pvi, mover_pvi, longitud_curva, reemplazar, reproyectar, renombrar), alineamiento*, perfil*, progresiva, cota, nueva_progresiva, longitud_curva, longitud, pvis (json), tipo_curva, alineamiento_nuevo, desplazamiento_maximo, nombre, simular | Edita una rasante FG **sin tocar sus PVI en su sitio** (`PVIs.RemoveAt` exige quitar antes la curva, `AddPVI` falla más allá del final y escribir `ProfilePVI.Station` colgó Civil 3D en obra): calcula la lista nueva (`ArbaMcp.Nucleo.EdicionEjes`; PVI por su progresiva ±0,01; los extremos no se quitan y no llevan curva) y la planifica como `crear_rasante` (pendientes, A, K, si cabe cada curva); crea otra rasante (`Profile.CreateByLayout` + `AddPVI` + curvas) con el estilo y la capa de la vieja (conjunto de etiquetas por defecto), pasa a ella las líneas base que usaban la vieja (`Baseline.SetAlignmentAndProfile`), borra la vieja y le pone su nombre, en una entrada de Deshacer; relee y compara los PVI. **reproyectar**: los PVI de la rasante pasan a `alineamiento_nuevo` por su posición en planta (`PointLocation` en el eje viejo, `StationOffset` en el nuevo); los que caen fuera se quitan, los que quedan a más de `desplazamiento_maximo` m (10) se avisan y, si el eje nuevo es más largo, se añade un PVI en el extremo con la pendiente del tramo; la vieja se queda en su eje. **renombrar**: `Profile.Name`. **Validación 1.25.0 (F12)**: el aviso «curvas circulares o asimétricas» compara el nombre exacto del tipo de entidad (`Circular`, `ParabolaAsymmetric`): antes salía en una rasante de parábolas simétricas. |
| `red_tuberias` (1.27.0) | accion* (crear, agregar_tubo, agregar_estructura, crear_obras_desde_csv, leer, listar_piezas), red, lista_piezas, capa, superficie, alineamiento, nombre, forma (circular/rectangular), diametro, ancho, alto, material (concreto/tmc), familia, x_ent, y_ent, z_ent, x_sal, y_sal, z_sal, estructuras (ninguna/nula/cabezal), tubo, extremo (entrada/salida), tipo (nula/cabezal), familia_estructura, tamano_estructura, rotacion, ruta, si_existe, omitir_errores, comprobar_solido, simular | Redes de tuberías por gravedad para modelar alcantarillas, en una sola herramienta con acciones. `crear`: `Network.Create(CivilDocument, ref nombre)` con `PartsListId`, capa (`LayerId`, `PipePlanLayerId`, `StructurePlanLayerId`; se crea si falta), `ReferenceSurfaceId` y `ReferenceAlignmentId`; si la red ya existe se reutiliza sin escribir nada. `agregar_tubo`: elige la medida en la lista de piezas de la red (`PartsList`/`PartFamily`/`PartSize` con `PartFamilyCount`/`PartSizeCount` y el indexador, no con foreach; `PartSize.SizeDataRecord.GetDataFieldBy(PipeInnerDiameter / PipeInnerWidth / PipeInnerHeight)` con `PartDataField.Units` convertidas a m): forma igual, material y familia si se piden y medida a menos de 1 mm. **Si no está, error con las medidas disponibles: nunca se inventa una medida.** Crea el tubo con `Network.AddLinePipe(familia, tamaño, LineSegment3d, ref id, applyRules=false)` con el eje en cota de fondo + alto interior / 2, le pone el nombre (`Civil.Entity.Name`: `Part` vuelve a declarar `Name` solo de lectura), comprueba `InnerDiameterOrWidth`/`InnerHeight` y, con `estructuras`, añade las de las dos bocas. `agregar_estructura`: `Network.AddStructure(familia, tamaño, punto del eje en la boca, giro, ref id, false)` y `Pipe.ConnectToStructure(Start/End, id, false)` (si falla, forzando, con aviso); nula = `PartType.StructNull`, cabezal = `StructInletOutlet`, o `familia_estructura`; el giro por defecto mira hacia fuera del tubo. `crear_obras_desde_csv`: CSV (`;` o `,`; con `;` vale la coma decimal) con id, forma, ancho, alto, diametro, x_ent, y_ent, z_ent, x_sal, y_sal, z_sal y opcionales material y familia; crea la red si falta, un tubo por obra llamado como su id y estructuras `<id>-ENT` y `<id>-SAL` (nulas por defecto); si alguna obra falla no crea nada (`omitir_errores=true` crea las demás); `datos`/`despues.informe` trae una fila por obra con las diferencias de fondo. Antes de confirmar se releen las cotas de fondo y la posición de las bocas (diferencia ≤ 0,0005 m o la transacción se aborta). `leer` y `listar_piezas` solo leen (contexto de aplicación, sin Deshacer): `leer` da por tubo familia, tamaño, forma, medida interior, entrada y salida (x, y, cota_eje, cota_fondo), largo_2d, largo_3d, largo_2d_centros, pendiente (`Pipe.Slope`), pendiente_fondo y estructuras; por estructura, ubicación, giro y tubos; con `ruta`, `comparacion` obra por obra con el CSV; con `comprobar_solido`, el fondo más bajo medido en `Part.Solid3dBody` |
| `guardar_dibujo` | como | `SaveAs(ruta actual, true, ...)` (QSAVE por API) o `SaveAs(como, true, ...)`: el nuevo archivo pasa a ser el activo |
| `guardar_copia` | sufijo* | Copia en `backups\` sin renombrar el activo (misma rutina que las copias automáticas) |

Respuesta de un lote: la de escritura, con `antes` y `despues` como **arreglos por índice** (`null` en los fallidos),
`cambios` como `"<índice>.<campo>"`, `datos: {total, aplicadas, fallidas}` y `fallidos: [{indice, accion, motivo}]`;
simulado, además `plan: [{indice, accion, cambios, antes, despues | error}]`. Si algún elemento aplicado no refleja el
cambio, responde error con el índice y el campo (`'[2].objetivos'`) y no reintenta.

### Ejemplos `curl` (PowerShell, con `$t` = token)

```powershell
$t = Get-Content "$env:LOCALAPPDATA\ArbaMcp\token" -Raw
$h = @("-H", "X-Arba-Token: $t", "-H", "Content-Type: application/json")
$u = "http://127.0.0.1:8765/execute"
curl.exe -X POST $u @h -d '{"tool":"asignar_ensamblaje_region","args":{"corredor":"Corredor 1","linea_base":"BL - Eje","region":"0","ensamblaje":"Calzada 7 m","simular":true}}'
curl.exe -X POST $u @h -d '{"tool":"asignar_objetivo","args":{"corredor":"Corredor 1","linea_base":"BL - Eje","region":"0","subensamblaje":"DaylightGeneral - (Right)","tipo":"superficie","objetivo":"Terreno"}}'
curl.exe -X POST $u @h -d '{"tool":"asignar_objetivo","args":{"corredor":"Corredor 1","linea_base":"BL - Eje","region":"0","subensamblaje":"LaneSuperelevationAOR - (Left)","tipo":"desplazamiento","objetivo":"Borde izq","opcion":"mas_cercano"}}'
curl.exe -X POST $u @h -d '{"tool":"asignar_objetivo","args":{"corredor":"Corredor 1","linea_base":"BL - Eje","region":"0","subensamblaje":"LaneSuperelevationAOR - (Left)","tipo":"elevacion","objetivo":"Rasante borde","alineamiento_del_perfil":"Borde izq"}}'
curl.exe -X POST $u @h -d '{"tool":"asignar_objetivos_superficie","args":{"corredor":"Corredor 1","superficie":"Terreno"}}'
# 1.25.0: LISP con su valor; landxml importar (simular primero: lista lo que traería); vista junto a las demás
curl.exe -X POST $u @h -d '{"tool":"ejecutar_comando","args":{"comando":"(+ 1 2)","lisp":true}}'
#   → {"ok":true,"tool":"ejecutar_comando",...,"result":{"resultado":"terminado","valor":3,"texto":"3","error_lisp":null,"fuente":"Document.GetLispSymbol",...}}
curl.exe -X POST $u @h -d '{"tool":"landxml","args":{"accion":"importar","ruta":"C:\\Proyectos\\prueba\\landxml_3_alineamientos.xml","simular":true}}'
curl.exe -X POST $u @h -d '{"tool":"crear_perfil_terreno_y_vista","args":{"alineamiento":"Eje 1","superficie":"Terreno","ubicacion":"vistas","simular":true}}'
# 1.27.0: red_tuberias (las cotas z_* son de FONDO; simular primero)
curl.exe -X POST $u @h -d '{"tool":"red_tuberias","args":{"accion":"listar_piezas"}}'
curl.exe -X POST $u @h -d '{"tool":"red_tuberias","args":{"accion":"crear","red":"Alcantarillas","capa":"C-DREN-ALC"}}'
curl.exe -X POST $u @h -d '{"tool":"red_tuberias","args":{"accion":"agregar_tubo","red":"Alcantarillas","nombre":"A1","forma":"circular","diametro":0.9,"material":"concreto","x_ent":1000,"y_ent":2000,"z_ent":100.5,"x_sal":1012,"y_sal":2000,"z_sal":100.38,"estructuras":"nula","simular":true}}'
curl.exe -X POST $u @h -d '{"tool":"red_tuberias","args":{"accion":"crear_obras_desde_csv","red":"Alcantarillas","ruta":"C:\Proyectos\prueba\obras.csv","simular":true}}'
curl.exe -X POST $u @h -d '{"tool":"red_tuberias","args":{"accion":"leer","red":"Alcantarillas","ruta":"C:\Proyectos\prueba\obras.csv"}}'
# 1.25.0: editar_alineamiento y editar_rasante (simular primero)
curl.exe -X POST $u @h -d '{"tool":"editar_alineamiento","args":{"accion":"prolongar","alineamiento":"Eje 2","longitud":43.2,"simular":true}}'
curl.exe -X POST $u @h -d '{"tool":"editar_rasante","args":{"accion":"anadir_pvi","alineamiento":"Eje 1","perfil":"Rasante 1","progresiva":600,"cota":108,"longitud_curva":80,"simular":true}}'
curl.exe -X POST $u @h -d '{"tool":"editar_rasante","args":{"accion":"reproyectar","alineamiento":"Eje 1","perfil":"Rasante 1","alineamiento_nuevo":"Eje 1b","simular":true}}'
curl.exe -X POST $u @h -d '{"tool":"crear_alineamiento_desde_polilinea","args":{"nombre":"Eje 3","vertices":[[1000,2000],[1300,2000],[1300,2300]],"radio":80,"simular":true}}'
# 1.25.0: regiones (dividir, rango, verificar...). La región nueva se llama R02
curl.exe -X POST $u @h -d '{"tool":"regiones","args":{"accion":"dividir","corredor":"Corredor 1","region":"0","pk":250,"simular":true}}'
curl.exe -X POST $u @h -d '{"tool":"regiones","args":{"accion":"verificar","corredor":"Corredor 1","paso":0.25}}'
curl.exe -X POST $u @h -d '{"tool":"regiones","args":{"accion":"rango","corredor":"Corredor 1","linea_base":"BL - Eje","region":"1","inicio":250,"fin":480.5}}'
curl.exe -X POST $u @h -d '{"tool":"establecer_frecuencia","args":{"corredor":"Corredor 1","linea_base":"BL - Eje","region":"0","tangentes":10,"curvas":5}}'
curl.exe -X POST $u @h -d '{"tool":"asignar_objetivos","args":{"corredor":"Corredor 1","linea_base":"BL - Eje","simular":true,"asignaciones":"[{\"region\":\"0\",\"subensamblaje\":\"DaylightGeneral - (Right)\",\"tipo\":\"superficie\",\"objetivo\":\"Terreno\"},{\"region\":\"0\",\"subensamblaje\":\"LaneSuperelevationAOR - (Left)\",\"tipo\":\"desplazamiento\",\"objetivo\":\"Borde izq\",\"opcion\":\"mas_cercano\"}]"}}'
curl.exe -X POST $u @h -d '{"tool":"establecer_frecuencias","args":{"corredor":"Corredor 1","linea_base":"BL - Eje","regiones":"[{\"region\":\"0\",\"tangentes\":10,\"curvas\":5},{\"region\":\"1\",\"perfil\":20}]"}}'
curl.exe -X POST $u @h -d '{"tool":"agregar_estacion_region","args":{"corredor":"Corredor 1","linea_base":"BL - Eje","region":"0","pk":123.45}}'
curl.exe -X POST $u @h -d '{"tool":"reconstruir_corredor","args":{"corredor":"Corredor 1"},"timeout_s":300}'
curl.exe -X POST $u @h -d '{"tool":"agregar_superficie_corredor","args":{"corredor":"Corredor 1","nombre":"Corredor 1 - Top","codigo_enlace":"Top"}}'
curl.exe -X POST $u @h -d '{"tool":"agregar_codigo_superficie_corredor","args":{"corredor":"Corredor 1","superficie":"Corredor 1 - Top","codigo":"Datum","tipo":"enlace","como_linea_rotura":true}}'
# 1.25.0: superficie (crear vacía, pegar, rotura, contorno, quitar_contorno); en una superficie de corredor, el contorno de antes
curl.exe -X POST $u @h -d '{"tool":"superficie","args":{"accion":"contorno","superficie":"Corredor 1 - Top","tipo":"extension_corredor"}}'
curl.exe -X POST $u @h -d '{"tool":"superficie","args":{"accion":"contorno","superficie":"Corredor 1 - Top","tipo":"exterior_poligono","poligono":"2F3A"}}'
curl.exe -X POST $u @h -d '{"tool":"superficie","args":{"accion":"rotura","superficie":"Rasante","corredor":"Corredor 1","codigo":"Crown;ETW;Daylight"}}'
curl.exe -X POST $u @h -d '{"tool":"superficie","args":{"accion":"pegar","superficie":"Rasante","origen":"Corredor 1 - Top"}}'
curl.exe -X POST $u @h -d '{"tool":"superficie","args":{"accion":"crear","superficie":"Compuesta","simular":true}}'
curl.exe -X POST $u @h -d '{"tool":"superficie","args":{"accion":"rotura","superficie":"Compuesta","polilineas":["2A3F"]}}'
curl.exe -X POST $u @h -d '{"tool":"superficie","args":{"accion":"contorno","superficie":"Compuesta","poligono":"2A40","tipo":"exterior"}}'
curl.exe -X POST $u @h -d '{"tool":"reconstruir_superficie","args":{"superficie":"Rasante"},"timeout_s":300}'
# 1.7.0: superficie TIN nueva desde un archivo de puntos (simular primero) o desde un grupo de puntos
curl.exe -X POST $u @h -d '{"tool":"crear_superficie_tin","args":{"nombre":"Terreno","archivo":"C:\\Proyectos\\dibujos_prueba\\puntos_prueba.csv","simular":true}}'
curl.exe -X POST $u @h -d '{"tool":"crear_superficie_tin","args":{"nombre":"Terreno","archivo":"C:\\Proyectos\\dibujos_prueba\\puntos_prueba.csv","formato_archivo":"PENZD (comma delimited)","intervalo_curvas_menor":1,"intervalo_curvas_mayor":5}}'
curl.exe -X POST $u @h -d '{"tool":"crear_superficie_tin","args":{"nombre":"Terreno 2","grupo_puntos":"_All Points","estilo":"Standard"}}'
# 1.17.2: curvas cada 1 y 5 m sin 'estilo': la herramienta elige un estilo del dibujo que ya las tenga (simular primero; ver despues.intervalos_curvas)
curl.exe -X POST $u @h -d '{"tool":"crear_superficie_tin","args":{"nombre":"Terreno","archivo":"C:\\Proyectos\\dibujos_prueba\\terreno_corredor.csv","intervalo_curvas_menor":1,"intervalo_curvas_mayor":5,"simular":true}}'
# 1.8.0: eje desde una polilínea 2D de tangentes (simular primero: devuelve los PI y qué radios caben)
curl.exe -X POST $u @h -d '{"tool":"crear_alineamiento_desde_polilinea","args":{"nombre":"Eje 1","capa":"EJE_PRUEBA","radio":80,"simular":true}}'
curl.exe -X POST $u @h -d '{"tool":"crear_alineamiento_desde_polilinea","args":{"nombre":"Eje 1","capa":"EJE_PRUEBA","radio":80,"pedido":"crea el eje Eje 1 desde la polilínea de la capa EJE_PRUEBA con radio 80"}}'
curl.exe -X POST $u @h -d '{"tool":"crear_alineamiento_desde_polilinea","args":{"nombre":"Eje 2","handle":"1A2B","radio":80,"radios_por_pi":"[{\"pi\":2,\"radio\":0}]","estilo":"Standard","conjunto_etiquetas":"Standard"}}'
# 1.19.0: con velocidad_diseno la llamada la atiende el puente (propone los radios de la DG-2018); no hay curl:
# ver «crear_alineamiento_desde_polilinea con la norma» más abajo
# 1.20.0: peralte con valores explícitos en un eje sin peralte (los nombres de tipo, región y segmento salen de listar_peralte → enumerados)
curl.exe -X POST $u @h -d '{"tool":"listar_peralte","args":{"alineamiento":"Eje 1"}}'
# tarea 7.4: el peralte que devuelve el eje en cualquier pk, también entre progresivas críticas
curl.exe -X POST $u @h -d '{"tool":"listar_peralte","args":{"alineamiento":"Eje 1","progresivas":"[100, 280, 550]"}}'
curl.exe -X POST $u @h -d '{"tool":"aplicar_peralte","args":{"alineamiento":"Eje 1","simular":true,"curvas":"[{\"pi\":1,\"estaciones\":[{\"progresiva\":58.667,\"tipo\":\"<tipo>\",\"region\":\"<región>\",\"pendientes\":{\"<segmento izquierdo>\":-2,\"<segmento derecho>\":-2}}]}]"}}'
# 1.20.0: con velocidad_diseno la llamada la atiende el puente (calcula el peralte con la DG-2018); no hay curl:
# ver «aplicar_peralte con la norma» más abajo
# 1.9.0: perfil de terreno y vista de perfil de un eje sobre una superficie (simular primero: devuelve los nombres y el punto de inserción previsto)
curl.exe -X POST $u @h -d '{"tool":"crear_perfil_terreno_y_vista","args":{"alineamiento":"Eje 1","superficie":"Terreno","simular":true}}'
curl.exe -X POST $u @h -d '{"tool":"crear_perfil_terreno_y_vista","args":{"alineamiento":"Eje 1","superficie":"Terreno","pedido":"crea el perfil de terreno del Eje 1 sobre la superficie Terreno y su vista a la derecha"}}'
curl.exe -X POST $u @h -d '{"tool":"crear_perfil_terreno_y_vista","args":{"alineamiento":"Eje 1","superficie":"Terreno","nombre_perfil":"EG Eje 1","nombre_vista":"PV Eje 1","estilo_perfil":"Standard","estilo_vista":"Standard","conjunto_bandas":"Standard","punto_insercion":"{\"x\":2000,\"y\":1900}"}}'
# 1.10.0: rasante (perfil de diseño FG) desde una lista de PVI con curvas verticales (simular primero: devuelve pendientes, A, K y qué curvas caben)
curl.exe -X POST $u @h -d '{"tool":"crear_rasante","args":{"alineamiento":"Eje 1","nombre":"Rasante 1","pvis":"[{\"progresiva\":0,\"cota\":100},{\"progresiva\":400,\"cota\":110,\"longitud_curva\":120},{\"progresiva\":831.3274,\"cota\":105}]","simular":true}}'
curl.exe -X POST $u @h -d '{"tool":"crear_rasante","args":{"alineamiento":"Eje 1","nombre":"Rasante 1","pvis":"[{\"progresiva\":0,\"cota\":100},{\"progresiva\":400,\"cota\":110,\"longitud_curva\":120},{\"progresiva\":831.3274,\"cota\":105}]","pedido":"crea la rasante Rasante 1 del Eje 1 con PVI en 0 a cota 100, 400 a cota 110 con curva de 120 m, y 831.33 a cota 105"}}'
curl.exe -X POST $u @h -d '{"tool":"crear_rasante","args":{"alineamiento":"Eje 1","nombre":"Rasante 2","pvis":"[[0,100],[300,106],[400,104],[831.3274,110]]","longitud_curva":60,"tipo_curva":"circular","estilo":"Design Profile","conjunto_etiquetas":"_No Labels"}}'
# 1.11.0: corredor nuevo con eje, rasante y ensamblaje existentes, objetivos de superficie y reconstrucción (simular primero)
curl.exe -X POST $u @h -d '{"tool":"crear_corredor","args":{"nombre":"Corredor 1","alineamiento":"Eje 1","perfil":"Rasante 1","ensamblaje":"Ensamblaje 1","frecuencia":10,"superficie_objetivo":"Terreno","simular":true}}'
curl.exe -X POST $u @h -d '{"tool":"crear_corredor","args":{"nombre":"Corredor 1","alineamiento":"Eje 1","perfil":"Rasante 1","ensamblaje":"Ensamblaje 1","frecuencia":10,"superficie_objetivo":"Terreno","pedido":"crea el corredor Corredor 1 con el Eje 1, la Rasante 1 y el Ensamblaje 1, cada 10 m, con los taludes al Terreno"},"timeout_s":300}'
curl.exe -X POST $u @h -d '{"tool":"crear_corredor","args":{"nombre":"Corredor 2","alineamiento":"Eje 1","perfil":"Rasante 1","ensamblaje":"Ensamblaje 1","frecuencia":20,"inicio":100,"fin":600,"linea_base":"BL Eje 1","region":"Tramo 1"},"timeout_s":300}'
# 1.23.0: piezas de la paleta y ensamblaje nuevo (simular primero: importa las piezas y aborta, con copia y una entrada en Deshacer)
curl.exe -X POST $u @h -d '{"tool":"listar_paleta_subensamblajes","args":{"buscar":"BasicLane","parametros":true}}'
curl.exe -X POST $u @h -d '{"tool":"crear_ensamblaje","args":{"nombre":"Ensamblaje 1","piezas":"[{\"id\":\"carril_d\",\"clase\":\"Subassembly.BasicLane\",\"lado\":\"derecha\",\"parametros\":{\"Width\":3.6}},{\"id\":\"berma_d\",\"clase\":\"Subassembly.BasicShoulder\",\"lado\":\"derecha\"},{\"id\":\"carril_i\",\"clase\":\"Subassembly.BasicLane\",\"lado\":\"izquierda\"}]","simular":true}}'
curl.exe -X POST $u @h -d '{"tool":"cambiar_parametros_subensamblaje","args":{"ensamblaje":"Ensamblaje 1","cambios":"[{\"subensamblaje\":\"Ensamblaje 1 - carril_d\",\"parametros\":{\"Width\":3.5}}]","simular":true}}'
# 1.12.0: superficies Top y Datum de un corredor existente, con voladizo, contorno y reconstrucción (simular primero)
curl.exe -X POST $u @h -d '{"tool":"crear_superficies_corredor","args":{"corredor":"Corredor 1","simular":true},"timeout_s":300}'
curl.exe -X POST $u @h -d '{"tool":"crear_superficies_corredor","args":{"corredor":"Corredor 1","pedido":"crea las superficies Top y Datum del Corredor 1 para calcular los volúmenes"},"timeout_s":300}'
curl.exe -X POST $u @h -d '{"tool":"crear_superficies_corredor","args":{"corredor":"Corredor 2","nombre_top":"Rasante C2","nombre_datum":"Subrasante C2","simular":true},"timeout_s":300}'
# 1.13.0: líneas de muestreo cada 20 m con 30 m a cada lado y vistas de sección en cuadrícula de 5 filas (simular primero)
curl.exe -X POST $u @h -d '{"tool":"crear_secciones","args":{"alineamiento":"Eje 1","intervalo":20,"ancho_izquierdo":30,"ancho_derecho":30,"filas_por_columna":5,"simular":true}}'
curl.exe -X POST $u @h -d '{"tool":"crear_secciones","args":{"alineamiento":"Eje 1","intervalo":20,"ancho_izquierdo":30,"ancho_derecho":30,"filas_por_columna":5,"pedido":"líneas de muestreo cada 20 m con 30 m a cada lado y las vistas de sección en cuadrícula de 5 filas, a la derecha del dibujo"},"timeout_s":300}'
curl.exe -X POST $u @h -d '{"tool":"crear_secciones","args":{"alineamiento":"Eje 1","nombre":"Muestreo terreno","intervalo":50,"ancho_izquierdo":10,"ancho_derecho":25,"inicio":100,"fin":400,"fuentes":"[\"Terreno\"]","crear_vistas":false},"timeout_s":300}'
# 1.19.3: un grupo con el nombre de un grupo de otro eje (aviso en la simulación; en la real, datos.nombre_grupo dice si Civil 3D lo rechazó)
curl.exe -X POST $u @h -d '{"tool":"crear_secciones","args":{"alineamiento":"Eje 2","nombre":"Muestreo 100","intervalo":100,"ancho_izquierdo":20,"ancho_derecho":20,"fuentes":"[\"Terreno\"]","crear_vistas":false,"simular":true},"timeout_s":300}'
# 1.14.0: volúmenes de corte y relleno entre el terreno y la Datum del corredor, con factores y tabla por progresivas (simular primero)
curl.exe -X POST $u @h -d '{"tool":"calcular_volumenes","args":{"corredor":"Corredor 1","terreno":"Terreno","factor_esponjamiento":1.25,"factor_compactacion":1.10,"simular":true},"timeout_s":300}'
curl.exe -X POST $u @h -d '{"tool":"calcular_volumenes","args":{"corredor":"Corredor 1","terreno":"Terreno","factor_esponjamiento":1.25,"factor_compactacion":1.10,"grupo_muestreo":"Eje 1 - Muestreo","pedido":"calcula los volúmenes de corte y relleno entre el terreno y la rasante del corredor 1, con esponjamiento 1,25 y compactación 1,10, y dame la tabla por progresivas"},"timeout_s":300}'
curl.exe -X POST $u @h -d '{"tool":"calcular_volumenes","args":{"terreno":"Terreno","datum":"Corredor 1 - Datum","nombre":"Volumen sin factores","tabla_progresivas":false},"timeout_s":300}'
# 1.21.0: bordes de calzada a 3,6 m del eje con un sobreancho de 0,6 m en el borde izquierdo de la primera curva (simular primero)
curl.exe -X POST $u @h -d '{"tool":"crear_bordes_calzada","args":{"eje":"Eje 1","desplazamiento":3.6,"simular":true}}'
curl.exe -X POST $u @h -d '{"tool":"crear_bordes_calzada","args":{"eje":"Eje 1","desplazamiento":3.6,"ensanchamientos":"[{\"borde\":\"izquierdo\",\"progresiva_inicial\":220,\"progresiva_final\":345.6637,\"sobreancho\":0.6,\"longitud_transicion\":40}]","pedido":"crea los bordes del Eje 1 a 3,6 m con 0,6 m de sobreancho en la primera curva"}}'
curl.exe -X POST $u @h -d '{"tool":"listar_bordes_calzada","args":{"alineamiento":"Eje 1"}}'
# 1.21.0: con velocidad_diseno la llamada la atiende el puente (sobreancho de la DG-2018), no el plugin: se manda al
# puente, en 127.0.0.1:8001/mcp (ver «crear_bordes_calzada con la norma» más abajo). Tarea 7.5: con reduccion_t30220 (P5, F)
$m = "http://127.0.0.1:8001/mcp"
curl.exe -X POST $m -H "Content-Type: application/json" -H "Accept: application/json, text/event-stream" -d '{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"crear_bordes_calzada","arguments":{"args":{"eje":"Eje 1","simular":true,"velocidad_diseno":60,"numero_carriles":2,"ancho_calzada":7.2,"vehiculo_diseno":"B2","reduccion_t30220":true}}}}'
# 1.29.0: intersección a nivel (proponer solo lee; crear: simular primero). Radios en m sin la norma
curl.exe -X POST $u @h -d '{"tool":"interseccion","args":{"accion":"proponer","principal":"Eje 1","secundaria":"Eje 2","media_calzada_principal":3.6,"media_calzada_secundaria":3.0,"radio":15}}'
curl.exe -X POST $u @h -d '{"tool":"interseccion","args":{"accion":"crear","principal":"Eje 1","secundaria":"Eje 2","media_calzada_principal":3.6,"media_calzada_secundaria":3.0,"esquinas":"[{\"esquina\":1,\"radio\":15},{\"esquina\":2,\"radio_extremo\":36,\"radio_central\":12,\"desplazamiento\":0.6}]","rasante_principal":"Rasante 1","rasante_secundaria":"Rasante 2","simular":true}}'
curl.exe -X POST $u @h -d '{"tool":"interseccion","args":{"accion":"listar"}}'
# 1.29.0: con vehiculo_diseno la llamada la atiende el puente (radios de la Tabla 502.02); se manda al puente:
curl.exe -X POST $m -H "Content-Type: application/json" -H "Accept: application/json, text/event-stream" -d '{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"interseccion","arguments":{"args":{"accion":"proponer","principal":"Eje 1","secundaria":"Eje 2","media_calzada_principal":3.6,"media_calzada_secundaria":3.0,"vehiculo_diseno":"VP","velocidad_diseno":60,"control":"pare"}}}}'
curl.exe -X POST $u @h -d '{"tool":"guardar_dibujo","args":{}}'
curl.exe -X POST $u @h -d '{"tool":"guardar_dibujo","args":{"como":"C:\\Proyectos\\obra_v2.dwg"}}'
curl.exe -X POST $u @h -d '{"tool":"guardar_copia","args":{"sufijo":"antes_de_objetivos"}}'
# 1.6.0: 'pedido' en cualquier herramienta (solo se guarda en el log) y aprobación de una llamada por su id_log
curl.exe -X POST $u @h -d '{"tool":"listar_superficies","args":{"pedido":"lista las superficies"}}'
#   → {"ok":true,"tool":"listar_superficies","id_log":"20261031-143501-a3f9c2","ms":12,...,"result":[...]}
curl.exe -X POST $u @h -d '{"tool":"aprobar_resultado","args":{"id_log":"20261031-143501-a3f9c2","aprobado":true,"comentario":"correcto"}}'
#   → {"ok":true,"tool":"aprobar_resultado","id_log":"20261031-143620-b4c5d6","result":{"id":"20261031-143620-0f1e2d","id_log":"20261031-143501-a3f9c2","aprobado":true,"comentario":"correcto","herramienta":"listar_superficies","hora_llamada":"2026-10-31 14:35:01","pedido":"lista las superficies","llamada_ok":true,"ruta":"C:\\Proyectos\\mcp_log.jsonl"}}
```

## Ejecución de código: `ejecutar_codigo` (desde 1.16.0)

El último paso antes de `ejecutar_comando`: compila un fragmento de C# con Roslyn dentro del plugin y lo ejecuta en
Civil 3D. **Desactivada por defecto**: solo funciona si la variable de entorno `ARBA_MCP_CODIGO` vale exactamente `1`
cuando arranca Civil 3D (variable de usuario de Windows; hay que reiniciar Civil 3D). Si no, sigue apareciendo en
`GET /tools` y responde `ok=false` con «ejecutar_codigo está desactivada: ...» sin compilar ni tocar nada: sin copia y
sin entrada en Deshacer (la llamada sí queda en `mcp_log.jsonl`, como todas).

| Herramienta | Parámetros | Devuelve |
|---|---|---|
| `ejecutar_codigo` (1.16.0) | codigo_csharp*, simular (boolean, **por defecto `true`**), parametros (json: un objeto, como texto o ya estructurado; el script lo lee como `Parametros`, de solo lectura), solo_lectura (boolean, por defecto `false`; desde 1.17.6, ver el punto 10 de *Cómo corre*) | La respuesta estándar de escritura (`simulado`, `accion` o `mensaje`, `cambios`, `antes`/`despues` con `objetos_creados`, `objetos_modificados` y `objetos_borrados`, `copia`, `avisos`; con `solo_lectura=true`, la de una simulación con `solo_lectura: true` y `copia: null`) más `datos` (`objetos`: `creados`, `modificados` y `borrados` con `handle`, `tipo`, `nombre` y `capa`, hasta 200 por lista, `temporales`, `recortado` y, desde 1.17.5, `fuente_deteccion`: `creados_por` y lo que vio cada fuente, ver el punto 5 de *Cómo corre*; `deshacer` (1.17.5): `comando` (`CMDNAMES` durante el script), `undoctl_antes`, `undoctl_despues`, `undoctl_texto` y `dbmod_antes`/`dbmod_despues`; `mensajes` de `F.Escribir`; `archivos`: `leidos`, `escritos`, `no_escritos_por_simulacion` y `carpeta`; `compilacion`: `ms`, `de_cache`, `lineas`, `roslyn` y, desde 1.17.6, `solo_lectura` y `escrituras_reconocidas` (cuántos usos que escriben reconoció el compilador); `ms_espera`, `ms_script`, `revisiones`, `tiempo_limite_s` y `eventos_bd`) y **`resultado`**: lo que el script devuelve con `return`, convertido a JSON (`ObjectId` → handle, `Point3d` → `{x,y,z}`, un objeto de AutoCAD → `{tipo, handle, nombre, capa}`; hasta 8 niveles, 1000 elementos por lista y 100 000 caracteres por texto, con aviso si se recorta). API: Roslyn (`Microsoft.CodeAnalysis.CSharp` 5.0.0, de NuGet), `Transaction.GetAllObjects()`, `DBObject.IsNewObject`/`IsModified`/`IsErased`, `ObjectId.IsValid`/`IsErased`/`ObjectClass`, `TransactionManager.TopTransaction`, los eventos `Database.ObjectAppended`/`ObjectModified`/`ObjectErased` y, desde 1.17.5, las variables `CMDNAMES`, `UNDOCTL` y `DBMOD` (`GetSystemVariable`). Desde la ronda E (hallazgo H4, tarea 7.1), la lista blanca permite **leer** `Bounds` de una entidad (`e.Bounds`, la caja de la entidad, que solo declara `Autodesk.AutoCAD.GraphicsInterface.Drawable`), también con `solo_lectura=true`; el resto de `GraphicsInterface`, `DrawableType` incluido, sigue bloqueado como «ventanas y diálogos» |

**El script** es el cuerpo de un método `object Ejecutar(Fachada F, JsonElement Parametros)`: sentencias, variables y
funciones locales, sin declarar clases ni métodos; puede empezar con `using`. Using por defecto: `System`,
`System.Collections.Generic`, `System.Linq`, `System.Text`, `System.Globalization`, `Autodesk.AutoCAD.ApplicationServices`,
`Autodesk.AutoCAD.DatabaseServices` y `Autodesk.AutoCAD.Geometry`, más los alias `Civ` = `Autodesk.Civil.DatabaseServices`
(`Civ.Alignment`, `Civ.Surface`: con un using normal, `Entity`, `DBObject` y `Surface` serían ambiguos), `AcApp` =
`Autodesk.AutoCAD.ApplicationServices.Application` y, desde 1.17.5, `TransactionManager` =
`Autodesk.AutoCAD.DatabaseServices.TransactionManager` (el nombre está en los dos espacios de nombres; sin el alias,
`TransactionManager tm = F.Db.TransactionManager;` daba CS0104, nombre ambiguo; también admite
`F.Doc.TransactionManager`, que es una clase derivada). El script no debe declarar otra vez esos tres alias. La **Fachada `F`** (`Fachada.cs`) tiene lo básico:

- Dibujo: `F.Doc`, `F.Db`, `F.Tr` (la transacción del script), `F.Civil` (`CivilApplication.ActiveDocument`), `F.Simulando`, `F.SoloLectura` (1.17.6) y `F.Parametros`.
- Búsqueda por nombre, con los mismos errores que las herramientas («No existe ... Usa listar_...»): `F.Alineamiento(nombre)`, `F.Perfil(eje, nombre)`, `F.Superficie`, `F.Corredor`, `F.Ensamblaje`, `F.Capa` y `F.Bloque`.
- Objetos: `F.Abrir<T>(id, escribir)`, `F.Agregar(entidad)` (al espacio modelo) y `F.EspacioModelo()`.
- Mensajes y parámetros: `F.Escribir(texto)` (hasta 200, salen en `datos.mensajes`), `F.Texto`, `F.Numero` y `F.Booleano(nombre, porDefecto)`.
- Archivos, solo en la **carpeta permitida** `%LOCALAPPDATA%\ArbaMcp\scripts` y con nombres relativos (sin `..`, sin unidad, sin `CON`/`NUL`...): `F.LeerTexto(nombre)`, `F.EscribirTexto(nombre, texto)`, `F.ListarArchivos()` y `F.CarpetaPermitida`. Lo escrito se guarda al final, solo si el script termina bien y no es una simulación.

**Cómo corre** (`Herramientas.Codigo.cs`; sin Civil 3D, `ArbaMcp.Nucleo/Codigo*.cs`):

1. **Activación y compilación en el hilo del servidor**, sin tocar la API de AutoCAD. El código se envuelve con
   directivas `#line` para que los errores digan la línea del agente; se comprueba que queda entero dentro del método
   (unas llaves que lo cierran antes de tiempo, o una clase nueva, no compilan) y se revisa la **lista blanca**. Si algo
   falla: `ok=false` con «ejecutar_codigo: el código no se puede ejecutar (...). No se ejecutó nada: sin copia de
   seguridad, sin contexto de comando y sin entrada en Deshacer.» y una línea por problema
   (`Línea N, columna M: [bloqueado: categoría] ...` o `Línea N, columna M: CSxxxx ...`, con el texto de la línea, una
   marca `^` y una pista). Los avisos de miembro obsoleto (CS0618) van a `avisos`. Las últimas 32 compilaciones se
   guardan por el texto del código (`de_cache`).
2. **Lista blanca** (`CodigoReglas`, revisada por `CodigoRevisor` con el árbol sintáctico y el modelo semántico de
   Roslyn): solo lo básico de System (números, textos, fechas, colecciones, LINQ, `StringBuilder`, JSON, `Path`,
   `Stopwatch`) y la API de AutoCAD y Civil 3D. **No compila**, y el error dice la categoría: red (`System.Net`,
   `GetRemoteFile`), procesos (`Process`, COM `Autodesk.AutoCAD.Interop`), archivos (`File`, `Directory`, flujos, y todo
   miembro de la API con un parámetro de archivo o ruta, `SaveAs(fileName)`, `AddPointFile(pointFilePath)`..., o asignar una ruta a una propiedad, `RasterImageDef.SourceFileName`, `BlockTableRecord.PathName`),
   reflexión (`GetMethod`, `Assembly`, `Activator`, `dynamic`, expresiones), hilos (`Thread`, `Task`, `async`/`await`,
   `lock`, PLINQ), código nativo (`unsafe`, punteros, `DllImport`, `Marshal`, un `IntPtr` que no sea `IntPtr.Zero`),
   el proceso (`Environment` salvo `NewLine`, `AppDomain`, `GC`, `Console`, `Quit`), ventanas y entrada interactiva
   (`ShowAlertDialog`, `Editor.Get*`, `Autodesk.AutoCAD.Windows`, `Autodesk.Windows`, `System.Windows`), eventos
   (cualquier `+=` a un evento), comandos (`SendStringToExecute`, `Editor.Command`, `Application.Invoke` de LISP),
   la transacción (`StartOpenCloseTransaction`, `TopTransaction`, `ObjectId.Open` y, desde 1.17.6, `Database.AddDBObject`, que hace residente un objeto fuera de la transacción: al abortar una simulación quedaría en el dibujo; para añadir, `F.Agregar` o `AppendEntity`/`SetAt` más `F.Tr.AddNewlyCreatedDBObject`; también desde 1.17.6, `Database.Insert` (las 3 sobrecargas), `DeepCloneObjects`, `WblockCloneObjects`, `EraseEmptyObjects`, `ReclaimMemoryFromErasedObjects` y, desde la auditoría de la ronda C, `DisableUndoRecording` (de `Database` y de `DBObject`: apaga el registro de Deshacer); `Database.Purge` sigue permitido: solo quita de la lista lo que no se puede purgar), documentos (abrir, cerrar,
   guardar, cambiar el dibujo activo; desde 1.17.6 también `Database.Wblock` y `BindXrefs` y, desde la auditoría de la ronda C, `XBindXrefs`, `DetachXref`, `ReloadXrefs`, `UnloadXrefs`, `ResolveXrefs`, `RestoreOriginalXrefSymbols` y `RestoreForwardingXrefSymbols`; `AttachXref` ya lo estaba por su parámetro de archivo), las asignaciones también por desestructuración o con el destino entre paréntesis (`(F.Db.Clayer, _) = (id, 0)` y `(F.Db.Clayer) = id` se bloquean como `F.Db.Clayer = id`), variables de sistema y del dibujo (`SetSystemVariable`, asignar propiedades de `Database` como `Clayer`, el perfil `UserConfigurationManager`: abortar la transacción no las deshace), el plugin (de ArbaMcp solo `F`) y la
   regla del proyecto (`Remove`/`RemoveAt` de regiones, líneas base y superficies de corredor). También `goto`,
   atributos, `#line` y los nombres que empiezan por `__arba`. Desde 1.19.2, sin `solo_lectura`, tampoco un cambio
   sobre un objeto que el script abrió para lectura (`[bloqueado: abierto para lectura]`, punto 11).
3. **Ejecución en el hilo principal**, en contexto `Documento` (una entrada `Executefunction` de Deshacer) y con el
   dibujo bloqueado, por `Escritura.Ejecutar`: comprobaciones previas y **copia de seguridad terminada antes de
   ejecutar nada, también al simular**. El script corre en una transacción anidada (`F.Tr`) dentro de una del plugin
   que el script no ve: si el script confirma, aborta o abre sus propias transacciones (lo normal en el código de
   ejemplo de AutoCAD), el plugin puede deshacerlo todo al simular; las que deje abiertas se abortan con aviso. El
   ensamblado del script se carga en un `AssemblyLoadContext` **coleccionable** propio que se descarga al terminar.
   Si Civil 3D sigue ocupado 30 s, se descarta sin ejecutarse («ejecutar_codigo no se ejecutó: Civil 3D siguió
   ocupado ...»).
4. **Tiempo límite cooperativo de 60 s** (`CodigoVigilante`, con un `CancellationToken`): lo revisa cada ayuda de `F`
   y una llamada que el compilador inserta al principio del script y de **cada bucle, función local y lambda** (sin
   cambiar los números de línea). Esa revisión también mira la pila: una recursión infinita da un error en vez de
   cerrar Civil 3D. **Por qué no se puede detener un script a la fuerza**: .NET 10 no tiene `Thread.Abort`; el script
   tiene que correr en el hilo principal de AutoCAD, el único que puede tocar el dibujo, y matar ese hilo es cerrar
   Civil 3D; y aunque se pudiera, cortarlo a mitad de una llamada a la API dejaría el dibujo a medio escribir, con
   transacciones y bloqueos abiertos. Tampoco puede ir a otro proceso: necesita el dibujo que está en memoria. Así que
   el script se detiene solo, en la siguiente revisión. Lo que no se puede cortar: una sola llamada larga a la API (un
   `Rebuild` enorme) hasta que vuelve, o una operación que agote la memoria; la protección final es la copia.
5. **Qué cambió** (desde 1.17.5, cinco fuentes combinadas por `ArbaMcp.Nucleo.CodigoCambios`, probado sin Civil 3D):
   `fachada` (lo que añade `F.Agregar`), `transaccion_script` (`Transaction.GetAllObjects()` de `F.Tr` con
   `IsNewObject`, `IsModified` e `IsErased`, justo antes de confirmarla y solo si el script no la cerró),
   `transaccion_plugin` (lo mismo con la transacción del plugin, después; el único camino de la 1.16.0 junto con el
   siguiente), `eventos` (`ObjectAppended`, `ObjectModified` y `ObjectErased` mientras corre el script; cada uno en
   su `try`, con baja segura; si no están, `datos.eventos_bd` lo dice y la herramienta sigue) y `eventos_al_cerrar`
   (los mismos eventos mientras se confirma o se aborta la transacción del plugin; sus manejadores solo anotan el
   `ObjectId`, no abren nada, y no entran en la clasificación: si ven un objeto nuevo que nadie más vio, sale un aviso
   con su handle y su clase). Basta con que una fuente vea un objeto nuevo o modificado; el borrado es el último estado
   conocido. Un objeto creado y borrado en el mismo script cuenta como `temporales`. `datos.objetos.fuente_deteccion`
   dice `creados_por` (las fuentes que vieron los creados, o `ninguna`) y, por fuente, `creados`, `modificados`,
   `borrados` (cada fuente cuenta lo que ella vio: un objeto nuevo puede salir también como modificado), `errores` y
   `primer_error`; las dos de transacción, `objetos` (cuántos devolvió `GetAllObjects`; `null` si no se leyó) y
   `no_leida`; `eventos_al_cerrar`, `momento` (`al confirmar`, `al abortar` o `desactivados`). Motivo (informe de
   `VALIDACION_116`, pasos 4b y 5a, 14/11/2026): con la 1.17.4 la línea de `F.Agregar` salió con
   `objetos_creados: 0`; los eventos se soltaban antes de que AutoCAD los mandara (los objetos de una transacción se
   notifican al terminar la exterior) y `GetAllObjects` se leía en la transacción del plugin, no en la que abrió la
   línea. Qué fuente funciona en Civil 3D lo dice `VALIDACION_1175.md`.
6. **Simulación** (`simular=true`, por defecto): se aborta la transacción y se comprueba que lo creado ya no está
   (desde 1.17.5, releyéndolo en una transacción nueva, como en la escritura real). La
   respuesta avisa siempre que **la simulación no es garantía total con objetos de Civil 3D** y que la protección
   real es la copia; si algo creado sigue en el dibujo tras abortar, lo lista con «ATENCIÓN: ...». Los archivos de
   `F.EscribirTexto` no se escriben (`no_escritos_por_simulacion`).
7. **Escritura real** (`simular=false`): se confirma, se vuelve a leer en una transacción nueva y se comprueba que lo
   creado existe y lo borrado está borrado; si no cuadra, error sin reintentar.
8. **Regla del proyecto**: si el script borra una superficie, un corredor o un ensamblaje, se detiene en la siguiente
   revisión, se aborta todo y responde «Regla del proyecto: el script borró ...».
9. **Errores del script** (en tiempo de ejecución): «El script falló en la línea N: Tipo: mensaje. No se aplicó nada:
   la transacción se abortó. Copia de seguridad: ...»; por tiempo, «El script superó el tiempo límite de 60 s y se
   detuvo en la línea N ...» (`TimeoutException`).
10. **Solo lectura** (`solo_lectura=true`, desde 1.17.6; `ArbaMcp.Nucleo.CodigoSoloLectura`): para scripts que solo
   leen (contar, listar, medir). Motivo: en la 1.17.5 cada simulación, también un simple conteo, dejaba su entrada
   `Executefunction` en Deshacer y hacía copia de seguridad (informe 1.17.5, 16/11/2026), así que contaba al deshacer.
   Con `solo_lectura=true` el script corre como una lectura: contexto `Aplicacion`, dibujo bloqueado para lectura
   (`DocumentLockMode.Read`), **sin copia de seguridad y sin entrada en Deshacer**, sin las comprobaciones previas de
   escritura (vale también con un dibujo abierto en solo lectura), y `simular` no cuenta (si llega `simular=false`,
   aviso). No es la opción por defecto: sin `solo_lectura`, todo es como en la 1.17.5. **Con `solo_lectura=true` NO
   hay copia de seguridad**: la protección son las reglas de compilación, el bloqueo de lectura del dibujo, la
   transacción abortada siempre y la detección de cambios después. Son seis capas:
   1. **Al compilar** no pasa (`[bloqueado: solo lectura]`, sin copia, sin contexto y sin Deshacer): `F.Agregar`,
      `F.EscribirTexto`, `F.Abrir` con `escribir` distinto de la constante `false`; cualquier `OpenMode` que no sea la
      constante `OpenMode.ForRead` (`ForWrite`, `ForNotify`, conversiones, variables, condiciones); en cualquier tipo de
      Autodesk, `UpgradeOpen`, `UpgradeFromNotify`, `Erase`, `AppendEntity`, `AddNewlyCreatedDBObject`, `SwapIdWith`,
      `HandOverTo`, `DeepCloneObjects`, `WblockCloneObjects`, `Wblock`, `Audit` y `LockDocument` (pediría bloqueo de
      escritura) y, desde la auditoría de la ronda C, `DeepClone`, `WblockClone`, `XBindXrefs`, `DetachXref`,
      `ReloadXrefs`, `UnloadXrefs`, `ResolveXrefs`, `DisableUndoRecording`, `Close`, `Cancel`, `DowngradeOpen` y
      `EvaluateFields` (actualiza los campos); en los
      objetos del dibujo (`DBObject` y derivados, `Database`, `Transaction`, `TransactionManager`, `Editor` y, desde la
      auditoría, los gestores que no son `DBObject` pero cambian el dibujo: `LayoutManager`, `LayerStateManager`,
      `ObjectContextManager`, `ObjectContextCollection` y `DataLinkManager`) y en cualquier tipo de Civil 3D, los métodos
      que empiezan por `Add`, `Append`, `Create`, `Remove`, `Delete`, `Set`, `Rebuild`, `Paste`, `Import`, `Update`,
      `Rename`, `Insert`, `Extract`, `Clear`, `Reverse`, `Join`, `Transform`, `Save`, `Restore`, `Clone` o `Copy` (como
      palabra: `SetTargets` sí, `Settings` no) y **asignar sus propiedades** (`l.Layer = ...`, `l.StartPoint = ...`,
      `LayoutManager.Current.CurrentLayout = ...`, también por desestructuración, `(l.Layer, _) = ("0", 0)`, y con el
      destino entre paréntesis, `(l.Layer) = "0"`, `(l.ColorIndex)++`, en cualquier anidación). Además,
      desde la auditoría, nada que lleve `OpenMode` escondido: un tipo con `OpenMode` dentro (`OpenMode[]`,
      `List<OpenMode>`, `Func<ObjectId, OpenMode, DBObject>`), `typeof(OpenMode)`, `OpenMode` como argumento genérico
      (`Enum.GetValues<OpenMode>()`, `Enum.Parse<OpenMode>`) o un método con un parámetro `OpenMode` pasado como delegado
      (`.Zip(modos, F.Tr.GetObject)`). **Límite conocido**: los prefijos bloquean también alguna copia que solo vive en
      memoria (`entidad.Clone()`, `DBDictionary.CopyTo`); un script de lectura no las necesita. Lo que vive solo en memoria sigue permitido (`Point3d`, `Extents3d.AddExtents`,
      `ObjectIdCollection.Add`, `new Line(...)` sin añadirla). Las reglas generales siguen mandando. **Desde la 1.19.1,
      en esos mismos tipos (los del dibujo y cualquiera de Civil 3D) solo compilan los métodos de lectura**: los que
      empiezan por `Get`, `TryGet`, `Is`, `Has`, `Can`, `Find`, `Contains`, `To`, `Equals`, `Compare` o `Intersect`
      (como palabra), los operadores y una lista de lecturas sin ese prefijo, confirmadas en el catálogo de la API
      (`CodigoReglas.MetodosDeLectura`: el constructor, `Dispose`, `StartTransaction`, `StartOpenCloseTransaction`,
      `Commit`, `Abort`, `MoveNext`, `IndexOf`, `NameAt`, `Editor.WriteMessage`, `PointLocation`, `StationOffset`,
      `StationOffsetAcceptOutOfRange`, `StationOffsetElevationToXYZ`, `DistanceToAlignment`, `ElevationAt`, `GradeAt`,
      `EntityAtId`, `EntityAtStation`, `DesignChecks`, `SortedStations`, `Stations`, `ObjectIds`,
      `MainBaselineStationToOffsetBaselineStation`, `OffsetBaselineStationToMainBaselineStation`, `OffsetBaselineNames`,
      `SampleElevations`, `IdentifyFeatureTypeAtXY`, `LinkCodes`, `PointCodes`, `FeatureLineCodes`,
      `FeatureLineCodeIsBreak`, `BoundaryNames`, `CodeNames`, `SurfaceNames`, `MaskNames`, `PolygonPoints`,
      `ReferenceBoundaryIds`, `SourceObjectName` y `AdditionalStations`). Cualquier otro método de esos tipos no compila
      (`Curve.Extend`, `TinSurface.RaiseSurface`). Los
      métodos que declara un tipo que no es de Autodesk (LINQ sobre un `BlockTableRecord`, `object.ToString`) no
      cuentan. Motivo: `Curve.Extend` sobre una línea abierta para lectura **cerró Civil 3D** (17/11/2026,
      `VALIDACION_1176.md`, paso 9, con la 1.19.0): en vez del error `eNotOpenForWrite` esperado, el proceso se cayó, así
      que no se puede contar con que Civil 3D pare lo que la capa 1 deje pasar. Sin `solo_lectura` estos métodos se
      siguen permitiendo y se cuentan en `escrituras_reconocidas`, salvo sobre un objeto que el script abrió para
      lectura: desde la 1.19.2 eso no compila (punto 11).
   2. **Bloqueo de lectura** del documento, como las simulaciones de `Escritura.CrearObjeto`: se espera que AutoCAD
      rechace abrir algo para escritura (`eLockViolation`). **Sin forma conocida de probarlo en Civil 3D**: todas las
      maneras conocidas de abrir para escritura las rechaza antes la capa 1, y probarlo exigiría saltarse esas reglas.
      Aparte, cambiar un objeto abierto para lectura **no** da siempre `eNotOpenForWrite`: con `Curve.Extend` Civil 3D
      2027 se cerró (17/11/2026, `VALIDACION_1176.md`, paso 9, con la 1.19.0). Ese caso lo para ahora la capa 1 (desde
      la 1.19.1, solo métodos de lectura), y el paso 9 comprueba ese rechazo al compilar. **Sin `solo_lectura`**, un
      script que llame a un método que escribe sobre un objeto que abrió para lectura (olvidando `F.Abrir(id, true)`)
      también podía cerrar Civil 3D; desde la 1.19.2 no compila cuando el compilador ve de dónde viene el objeto
      (punto 11), y lo que no puede seguir sigue siendo un límite conocido.
   3. **La Fachada** lanza con `F.Agregar`, `F.EscribirTexto` y `F.Abrir(id, true)` («solo_lectura=true: F.Agregar
      escribe en el dibujo...»).
   4. **La transacción del plugin se aborta siempre**, también con `simular=false`.
   5. **Comprobación después del script**: si alguna de las cinco fuentes del punto 5 ve un objeto creado,
      modificado, borrado o temporal, error «Con solo_lectura=true el script no puede cambiar el dibujo, pero se
      detectaron objetos ... La transacción se abortó: no se aplicó nada, sin copia de seguridad y sin entrada en
      Deshacer. ...». Después de abortar, si `DBMOD` cambió o los eventos al cerrar vieron objetos nuevos que nadie
      más vio, error «ATENCIÓN: en un script de solo lectura DBMOD pasó de X a Y ... revisa el dibujo antes de
      guardarlo (o ciérralo sin guardar); esta llamada no hizo copia de seguridad.».
   6. **Un intento de escribir que se impide** (`eLockViolation`, `eNotOpenForWrite`, `eWasOpenedForRead` o el error de
      la Fachada) da «Con solo_lectura=true el script intentó escribir en la línea N y se impidió (Tipo: mensaje). No se
      tocó el dibujo: solo lectura (dibujo bloqueado para lectura y transacción abortada), sin copia de seguridad y sin
      entrada en Deshacer. Si el script necesita escribir, quita solo_lectura y simula primero (simular=true).».
   Por qué no se hace copia: la copia es del `.dwg` guardado en disco, y un script no puede guardar
   (`Save`/`SaveAs`/`ReadDwgFile` bloqueados), así que con solo lectura el `.dwg` de disco no cambia; lo que protege
   el dibujo en memoria son las capas 1 a 5, y si algo escapara a todas, el aviso «ATENCIÓN» de la capa 5 pide no
   guardar el dibujo. Respuesta: la de una simulación (`simulado: true`, `antes`/`despues` en
   0, `datos`, `resultado`) más `solo_lectura: true` y `copia: null`, con `accion` «Ejecutar un script de solo lectura
   de N línea(s): con el dibujo bloqueado para lectura y la transacción abortada al final, sin copia de seguridad y sin
   entrada en Deshacer.»; `datos.deshacer.comando` sale vacío (no hay pseudocomando). **Sugerencia**: sin
   `solo_lectura`, si el compilador no reconoció ninguna escritura (`escrituras_reconocidas: 0`) y el script no cambió
   nada, `avisos` trae «El script no cambió nada y no usa ninguna de las escrituras que el plugin reconoce: si solo lee,
   pásalo con solo_lectura=true la próxima vez ...». `ejecutar_receta` (puente) acepta y pasa `solo_lectura` (ver
   *Recetas de código*).
11. **Objetos abiertos para lectura** (desde 1.19.2, sin `solo_lectura`; `ArbaMcp.Nucleo.CodigoAperturas`). Motivo:
   `Curve.Extend` sobre una línea abierta para lectura **cerró Civil 3D** (17/11/2026, `VALIDACION_1176.md`, paso 9) y,
   sin `solo_lectura`, nada lo paraba. Al compilar, el revisor sigue cada objeto desde donde se abre: abren para lectura
   `F.Abrir<T>(id)`, `F.Abrir<T>(id, false)` y cualquier método de Autodesk con un parámetro `OpenMode` al que se le pasa
   la constante `ForRead` o `ForNotify` (`F.Tr.GetObject`, `id.GetObject`, `TransactionManager.GetObject`); `true`,
   `ForWrite` y los objetos nuevos (`new Line(...)`) no. Lo sigue por variables, conversiones (`(Line)x`, `as`),
   patrones (`is Line x`, `switch`), `?:`, `??`, `?.`, funciones locales, cadenas de LINQ que empiezan por `Select`
   (`Where`, `OfType`, `ToList`, `First`, `foreach`, `ForEach`), listas llenadas con `Add`, arreglos y los subobjetos de
   Civil 3D (`c.Baselines[0].BaselineRegions[0]` de un corredor abierto para lectura). Si el objeto viene **con
   seguridad** de una apertura para lectura (todo lo que se asigna a la variable lo es, o `null`) y el script lo cambia
   con un uso que la regla de solo lectura cuenta como escritura (un método que no es de lectura, como `Extend`,
   `Erase`, `AppendEntity`, `SetDatabaseDefaults`, `Close` o `Cancel`, o asignar una propiedad, también con `++` o por
   desestructuración), **no compila**, sin copia, sin contexto de comando y sin entrada en Deshacer:
   `Línea 5, columna 3: [bloqueado: abierto para lectura] Autodesk.AutoCAD.DatabaseServices.Curve.Extend sobre 'l',
   abierto para lectura en la línea 3 (F.Abrir<Entity>(id)): cambiar un objeto abierto para lectura no siempre da un
   error en Civil 3D: con Curve.Extend, Civil 3D 2027 se cerró (17/11/2026). Para cambiarlo, abre el objeto con
   F.Abrir(id, true) (o con OpenMode.ForWrite en GetObject), o llama a UpgradeOpen() sobre él antes de cambiarlo.`
   Sobre un objeto abierto para lectura sí compilan los métodos que cambian el modo de apertura o leen y copian el
   objeto (`CodigoReglas.MetodosValidosSobreObjetoDeLectura`: `UpgradeOpen`, `UpgradeFromNotify`, `DowngradeOpen`,
   `DowngradeToNotify`, `Clone`, `DeepClone`, `WblockClone`, `Explode`, `Highlight`, `Unhighlight` y `List`; `Close` y
   `Cancel` no, porque sobre un objeto abierto por la transacción no deben llamarse). **Lo que no se puede saber se deja
   pasar, sin aviso**: un parámetro de una función local, una colección que pasa a otro método, una variable que recibe
   aperturas para lectura y para escritura, un `escribir` o un `OpenMode` que no son constantes, o un `UpgradeOpen()`
   sobre la variable o sobre otra que puede ser el mismo objeto (no se mira el orden: con un `UpgradeOpen()` en
   cualquier sitio, deja de rechazarse). Así no se rompe ningún script válido, y cada rechazo se arregla igual (abrir
   para escritura, que siempre vale en un script que escribe); un aviso no serviría, porque sale en la respuesta después
   de ejecutar y, si Civil 3D se cierra, nunca llega. Si el análisis falla, no rechaza nada. Con `solo_lectura=true` no
   cambia nada: esos usos ya no compilan por la capa 1 del punto 10, con sus mensajes de la 1.19.1. **Límites
   conocidos**: un `UpgradeOpen()` puesto después del cambio, o una variable que pasa de lectura a escritura, no se
   detectan; dos `F.Abrir(id)` del mismo objeto, con uno ya promovido a escritura, se rechazan aunque al ejecutar
   valdrían (se arregla con `true`); y `Close()` o `Cancel()` sobre un objeto abierto para escritura siguen compilando
   sin `solo_lectura`.

**Roslyn dentro de Civil 3D**: las DLL (`Microsoft.CodeAnalysis.dll`, `Microsoft.CodeAnalysis.CSharp.dll` y sus
traducciones en `es\`) vienen de NuGet al compilar y `instalar.ps1` las deja en `Contents\roslyn` del bundle, **nunca
junto a `ArbaMcp.dll`** (no van al repositorio). El plugin las carga en un contexto de carga propio
(`ArbaMcp.Compilador`) con una segunda copia de `ArbaMcp.Nucleo.dll` (`CargadorCompilador`), de modo que otra versión
de Roslyn que traigan AutoCAD, Dynamo u otro plugin no estorbe ni se vea estorbada. El script se compila contra las
DLL del runtime, las de Autodesk ya cargadas desde la carpeta de AutoCAD, `ArbaMcp.dll` y `ArbaMcp.Nucleo.dll`.

**Excepciones documentadas a las reglas de escritura** (con `solo_lectura=true`, desde 1.17.6, ninguna aplica: el
script corre como una lectura, sin copia y sin entrada en Deshacer; ver el punto 10):

- **Copia también al simular** (regla 2; regla 4.2 y 4.3 de `CLAUDE.md`): lo pide el prompt 3.1, porque una
  simulación de un script ejecuta el código de verdad y se aborta.
- **La simulación corre en contexto `Documento`** con bloqueo de escritura (para que el script pueda escribir antes de
  abortar) y **puede dejar una entrada `Executefunction` vacía** en Deshacer (regla 7).
- **Sin comprobación previa por simulación** (regla 1): es asíncrona, como `ejecutar_comando`. Ensayarla sería
  ejecutar el script dos veces (el doble de tiempo y de efectos que una transacción abortada puede no deshacer), y la
  comprobación previa corre con bloqueo de lectura, donde cualquier script que escriba fallaría. Lo que buscaba esa
  comprobación (errores sin entrada vacía en Deshacer) ya lo da el paso 1: los errores de compilación y de lista blanca
  se responden antes de tocar Civil 3D.
- Como herramienta asíncrona, `ms_espera` y `ms_ejecucion` del sobre van en `null`; los tiempos están en `datos`.

**Tiempos**: 60 s de script, hasta 30 s esperando a que Civil 3D quede libre y la compilación (la primera, unos
segundos; las repetidas salen de la caché) quedan por debajo de los 120 s que el puente da a las escrituras, así que
`ejecutar_codigo` no está en `HERRAMIENTAS_LARGAS` y el puente no cambia.

```powershell
# 1.16.0: ejecutar_codigo (desactivada por defecto: ARBA_MCP_CODIGO=1 y reiniciar Civil 3D). Sin 'simular' es una simulación.
curl.exe -X POST $u @h -d '{"tool":"ejecutar_codigo","args":{"codigo_csharp":"var l = new Line(new Point3d(0,0,0), new Point3d(100,0,0)); F.Agregar(l); return new { largo = l.Length, capa = l.Layer };","pedido":"dibuja una línea de prueba de 100 m"}}'
#   → {"ok":true,"tool":"ejecutar_codigo",...,"result":{"simulado":true,"herramienta":"ejecutar_codigo","accion":"Ejecutar un script de 1 línea(s) en simulación: ...","cambios":["objetos_creados","objetos_modificados"],...,"copia":{...},"datos":{"objetos":{"creados":[{"handle":"2A3","tipo":"Line","nombre":null,"capa":"0"}],...}},"resultado":{"largo":100,"capa":"0"}}}
curl.exe -X POST $u @h -d '{"tool":"ejecutar_codigo","args":{"codigo_csharp":"var l = new Line(new Point3d(0,0,0), new Point3d(100,0,0)); F.Agregar(l); return new { largo = l.Length, capa = l.Layer };","simular":false}}'
curl.exe -X POST $u @h -d '{"tool":"ejecutar_codigo","args":{"codigo_csharp":"var al = F.Abrir<Civ.Alignment>(F.Alineamiento(F.Texto(\"eje\"))); return new { al.Name, al.Length };","parametros":"{\"eje\":\"Eje 1\"}"}}'
# 1.17.6: un script que solo lee, con solo_lectura=true: sin copia de seguridad y sin entrada en Deshacer
curl.exe -X POST $u @h -d '{"tool":"ejecutar_codigo","args":{"codigo_csharp":"int n = 0; foreach (var id in F.EspacioModelo()) if (F.Abrir<DBObject>(id) is Line) n++; return n;","solo_lectura":true,"pedido":"cuenta las líneas del dibujo"}}'
#   → {"ok":true,...,"result":{"simulado":true,"herramienta":"ejecutar_codigo","accion":"Ejecutar un script de solo lectura de 1 línea(s): ...","cambios":[],...,"solo_lectura":true,"copia":null,"datos":{...},"resultado":0}}
# 1.19.2: cambiar un objeto abierto para lectura no compila (aquí, F.Abrir sin true); con F.Abrir<Entity>(id, true) sí
curl.exe -X POST $u @h -d '{"tool":"ejecutar_codigo","args":{"codigo_csharp":"foreach (var id in F.EspacioModelo()) if (F.Abrir<Entity>(id) is Line x) x.Extend(false, new Point3d(x.EndPoint.X + 50, x.EndPoint.Y, 0)); return 0;","pedido":"alarga las líneas 50 m"}}'
#   → {"ok":false,"error":"Error de Civil 3D: ArgumentException: ejecutar_codigo: el código no se puede ejecutar (1 uso no permitido). ... Línea 1, columna 76: [bloqueado: abierto para lectura] Autodesk.AutoCAD.DatabaseServices.Curve.Extend sobre 'x', abierto para lectura en la línea 1 (F.Abrir<Entity>(id)): ... abre el objeto con F.Abrir(id, true) ..."}
```

## Exportación (excepción: por comando, no por API)

Civil 3D no expone en `Autodesk.Civil.DatabaseServices` una API de exportación a LandXML ni a IMX. `landxml` (acción
`exportar`, desde 1.25.0; antes `exportar_landxml`) y `exportar_imx` son la **excepción documentada**: usan el mismo núcleo que `ejecutar_comando` (sin UNDO), ponen
`FILEDIA=0` durante la orden y envían el comando seguido de la ruta. El cuadro de selección de objetos de
`LANDXMLOUT` lo tiene que completar el usuario en Civil 3D; los parámetros `alineamientos` y `superficies` son
informativos para que el agente le indique qué marcar. Ambas registran la llamada en `mcp_log.jsonl` y admiten `simular`.

| Herramienta | Parámetros | Devuelve |
|---|---|---|
| `landxml` (1.25.0) | accion* (importar, exportar), ruta*, filtro, tipo_alineamiento, estilo, capa, sitio, si_existe, perfiles, alineamientos, superficies, timeout_s, simular | **exportar**: lo que hacía `exportar_landxml` (`LANDXMLOUT` con `FILEDIA=0`; el usuario completa el cuadro; `existe` dice si apareció el archivo). **importar** (sin el cuadro de `LANDXMLIN`): lee el archivo (`ArbaMcp.Nucleo.LandXml`: `CoordGeom` con `Line` y `Curve`, coordenadas «norte este»; `ProfAlign` con `PVI`, `ParaCurve` y `CircCurve`) y crea cada alineamiento con `Alignment.Create(doc, nombre, sitio, capa, estilo, etiquetas)` (con el `AlignmentType` de `tipo_alineamiento` si la API tiene esa sobrecarga, por reflexión: miscelaneo por defecto, eje, desplazado, acuerdo), `AddFixedLine(p1, p2)` y `AddFixedCurve(inicio, medio, fin)`, la progresiva inicial con `ReferencePointStation` y, con `perfiles` (true), sus rasantes como `crear_rasante`; `filtro` (contiene o comodines), `si_existe` (error, renombrar → «nombre (LandXML)», omitir). Las **espirales** no se importan (aviso: usa `LANDXMLIN`); las **superficies** solo se listan. `simular` lista lo que traería (longitud, extensión, elementos, perfiles, superficies). Una entrada de Deshacer; relee la longitud de cada eje (±0,01 con la del archivo). Sustituye a `exportar_landxml` (retirada). **Validación 1.25.0 (F1)**: en Civil 3D 2027 `AlignmentType` es `Centerline, Offset, CurbReturn, Utility, Rail`: «miscelaneo» (por defecto) es `Utility`, no `Miscellaneous` (no existe). Se usa el primer nombre que exista en el enumerado real, ya al simular; si no hay ninguno, error con los valores. |
| `exportar_imx` | ruta*, timeout_s (300), comando (`EXPORTIMX`) | igual |

Si en tu instalación el comando de IMX tiene otro nombre, pásalo en `comando`.

## Herramientas del puente (desde 1.5.0)

`comprobar_pkt` (1.24.0; `ruta`, `lado` = ambos, derecha o izquierda; argumentos directos): ejecuta un `.pkt` con el motor de Subassembly Composer sin abrir su ventana, por medio de `herramientas-dev/ComprobarPkt` (variable `ARBA_COMPROBAR_PKT` para otra ruta), en cada lado y cada combinación de opciones de sus listas (máximo 24). Devuelve `ok`, `codigo_salida` (0 sin errores, 1 con errores de Composer, 2 si no carga), `resumen` (una línea por ejecución) y `ejecuciones` (puntos con desplazamiento, cota, códigos y auxiliar; enlaces; formas; errores). Funciona con Civil 3D cerrado.

Viven en `PuenteMcp` (Python), no en el plugin: no necesitan token (el puente lo pone cuando llama al plugin) y sus
argumentos van **directos** (no dentro de `args`). `buscar_api` y `guardar_receta` no pasan por `/execute`, funcionan
con Civil 3D cerrado y no dejan rastro en `mcp_log.jsonl` ni en el historial del plugin (no tocan el dibujo).
`ejecutar_receta` (1.17.0) sí llama al plugin: ejecuta el código de la receta con `ejecutar_codigo` (1.16.0), así que
esa llamada pasa por `/execute`, sigue las reglas de *Seguridad de escritura* de `ejecutar_codigo` y deja su línea en
`mcp_log.jsonl` como cualquier llamada a `ejecutar_codigo`. `verificar_norma` (1.18.0) solo **lee** el dibujo: llama a
`listar_pis` y, para una rasante, a `listar_pvis` por `/execute` (cada lectura deja su línea en `mcp_log.jsonl`, con el
`pedido`, y ninguna entrada en Deshacer); si faltan datos del proyecto no llama al plugin. Desde 1.19.0 el puente además **amplía** una herramienta del plugin,
`crear_alineamiento_desde_polilinea`, con los datos del proyecto de la DG-2018 (ver *crear_alineamiento_desde_polilinea
con la norma*): sigue siendo una herramienta del plugin (argumentos dentro de `args`) y la escritura la sigue haciendo el
plugin. Desde 1.20.0 amplía también `aplicar_peralte` (ver *aplicar_peralte con la norma*) y desde 1.21.0
`crear_bordes_calzada` con los datos del sobreancho de la DG-2018 (ver *crear_bordes_calzada con la norma*) y desde 1.29.0 `interseccion` con los radios de la sección 502 (ver *interseccion con la norma*). `buscar_api` devuelve
**texto**; `guardar_receta`, `ejecutar_receta` y `verificar_norma` devuelven **JSON**. `exportar_dataset` (1.6.0) es solo un **script**, no una herramienta MCP: se
corre desde PowerShell (ver más abajo).

| Herramienta | Parámetros | Devuelve | Fuente |
|---|---|---|---|
| `buscar_api` | consulta* (texto libre, en español o con nombres de la API), limite (1 a 100, por defecto 10) | Texto compacto: cabecera con cuántas recetas, entradas del glosario y filas del catálogo; "Consulta ampliada con el glosario: ..."; **RECETAS** (archivo, título y primeras líneas; desde 1.17.0 también las recetas de código, ver *Recetas de código*), **GLOSARIO** (término, por qué coincidió, paso, sinónimos, cada concepto con `[confirmado]` o `[por confirmar]` y la nota) y **CATÁLOGO** (clase o enum con su base; método con `→ tipo de retorno`, `[estático]`, `firma:` y `parámetros:`; propiedad con tipo y lectura/escritura; `descripción:` si la hay y `OBSOLETO: mensaje` si aplica). Sin resultados: una línea "Sin resultados ..." con sugerencias. Falta algo: un texto que empieza por `Error:` y dice qué falta y cómo ponerlo | `PuenteMcp/buscar_api.py`; lee `MEMORIA_FIRMA_DIR` |
| `guardar_receta` (1.17.0) | nombre* (3 a 64 caracteres en minúsculas, números y `_`), pedido* (el pedido de ejemplo en español, con las palabras del usuario), codigo* (el script de `ejecutar_codigo` tal cual), parametros (lista JSON de `{nombre, tipo, descripcion, obligatorio, por_defecto}`; tipos `string`, `number`, `boolean`, `json`), notas, aprobada_por_el_dueno (boolean, por defecto false), aprobacion_del_dueno (las palabras literales del dueño), reemplazar (boolean, por defecto false) | JSON. **Sin `aprobada_por_el_dueno=true` y `aprobacion_del_dueno` no escribe nada**: `{"ok":true,"guardada":false,"reemplazaria","archivos_previstos":{codigo,datos},"yaml","lineas_codigo","avisos","siguiente_paso"}`. Con las dos: `{"ok":true,"guardada":true,"reemplazada","archivos":{codigo,datos},"veces_usada","avisos","recordatorio"}`, con el recordatorio de correr L.2. Error: `{"ok":false,"guardada":false,"error"}` | `PuenteMcp/recetas.py`; escribe en `MEMORIA_FIRMA_DIR\recetas\` |
| `ejecutar_receta` (1.17.0) | nombre*, parametros (objeto JSON con un valor por parámetro declarado; también como texto), simular (boolean, **por defecto true**), solo_lectura (boolean, por defecto false; desde 1.17.6, el mismo significado que en `ejecutar_codigo`), pedido | JSON: la respuesta de `ejecutar_codigo` tal cual (`resultado`, `simulado`, `id_log`, `ms`, `ms_espera`, `ms_ejecucion`, `ms_puente`...) más el bloque `receta`: `nombre`, `parametros` (los valores enviados, con los `por_defecto`), `veces_usada`, `sumada` y `nota` (y `aviso` si no se pudo anotar el uso). Error antes de llamar al plugin (receta o parámetros): `{"ok":false,"error","ms_puente"}` | `PuenteMcp/recetas.py` + `ejecutar_codigo` del plugin |
| `optimizar_geometria` (1.28.0) | modo* (`rasante` \| `planta`), superficie*, los datos del proyecto de `verificar_norma`, y los de *optimizar_geometria* (más abajo) | JSON. Faltan datos: `{"ok":false,"error","faltan"}` sin leer el dibujo. Si no: `{"ok":true,"modo","alternativas":{"cumple":{...},"con_incumplimientos"?:{...}},"comparacion","cumple_todo","limites_norma","supuestos","no_comprobado","avisos","lecturas","nota","siguiente_paso","ms_puente"}`. Solo lee | `PuenteMcp/optimizacion*.py` + `listar_pis`, `extension_superficie` y `cota_superficie` del plugin; la base `dg2018.sqlite` |
| `verificar_norma` (1.18.0) | norma* (solo `DG-2018`), tipo_elemento* (`alineamiento` \| `rasante`), nombre* (el eje, o el perfil), alineamiento (el eje de la rasante; obligatorio en `rasante`), velocidad_diseno (km/h), clasificacion, orografia, ubicacion, peralte_maximo (%), pavimentada (boolean), altitud_msnm, cotas_msnm (boolean), pedido | JSON. Faltan datos: `{"ok":false,"verificado":false,"error","faltan":[{dato,motivo,valores_validos}],"ms_puente"}` sin leer el dibujo. Dibujo que no está en metros: `{"ok":true,"verificado":false,"motivo",...}`. Verificado: `{"ok":true,"verificado":true,"norma","tipo_elemento","nombre","alineamiento","proyecto","base","resumen","filas":[...],"no_comprobado","avisos","lecturas","tabla","ms_puente"}` (ver *verificar_norma*). Error: `{"ok":false,"error","ms_puente"}` (y `id_log` si el error viene del plugin) | `PuenteMcp/norma.py` + `listar_pis` y `listar_pvis` del plugin; lee `MEMORIA_FIRMA_DIR\normas\tablas\dg2018.sqlite` |

`*` = obligatorio. `limite` cuenta el total de resultados con prioridad recetas > glosario > catálogo; dentro del
catálogo van primero los nombres exactos que trae la consulta (`ProfilePVI`, `ProfilePVI Station`), luego los
conceptos del glosario y después lo que encuentra el índice de texto FTS5 (`busqueda`) con la consulta ampliada.

**Variable `MEMORIA_FIRMA_DIR`**: carpeta del repositorio privado `memoria-firma`. Dentro se esperan
`catalogo\catalogo_c3d2027.sqlite` (obligatorio; lo genera `herramientas-dev/ExtractorCatalogo`),
`catalogo\glosario.yaml` (la fuente de verdad del glosario; si no existe se usa la tabla `glosario` del catálogo
cuando tiene filas) y `recetas\*.md` y, desde 1.17.0, `recetas\*.cs` + `recetas\*.yaml` (si la carpeta no existe,
la búsqueda sigue sin recetas). `guardar_receta` y `ejecutar_receta` solo necesitan la carpeta (no el catálogo);
`guardar_receta` crea `recetas\` si no existe. `verificar_norma` (1.18.0) necesita `normas\tablas\dg2018.sqlite` (no el
catálogo) y `casos_norma_reales.py`, además, `normas\casos_prueba\casos_dg2018.yaml`. Se pone como variable de usuario de Windows y se reinicia el puente:

```powershell
[Environment]::SetEnvironmentVariable('MEMORIA_FIRMA_DIR','C:\Proyectos\memoria-firma','User')
```

**Uso como comando** (en vez de `curl`: no hay ruta HTTP, es el mismo código que ejecuta la herramienta MCP), desde
`PuenteMcp`:

```powershell
uv run --frozen python buscar_api.py "rasante con PVI" --limite 10
python -m buscar_api "rasante con PVI"
python -m buscar_api "TinSurface" --memoria C:\Proyectos\memoria-firma   # sin la variable de entorno
```

Imprime el mismo texto que recibe el agente; código de salida 0 si pudo buscar (aunque no encuentre nada) y 2 si
falta la memoria. Desde 1.14.1 escribe siempre en **UTF-8**, sea cual sea la página de códigos de la consola (en una
consola Windows en cp1252 moría con `UnicodeEncodeError` al escribir la flecha `→` de la cabecera, como le pasaba a
`exportar_dataset`); solo cambia el modo comando, no la herramienta MCP.

### Recetas de código: `guardar_receta` y `ejecutar_receta` (desde 1.17.0)

Una **receta de código** es un script de `ejecutar_codigo` que ya resolvió un caso y que el dueño aprobó guardar.
Son dos archivos en `MEMORIA_FIRMA_DIR\recetas\`: `<nombre>.cs` (el script tal cual) y `<nombre>.yaml`:

```yaml
# Receta de código de civil3d-mcp, escrita por guardar_receta con la aprobación del dueño. El código está en
# crear_capa_con_color.cs. ejecutar_receta suma veces_usada en cada ejecución real que sale bien: no lo cambies a mano.
nombre: crear_capa_con_color
pedido: Crea la capa MCP Receta A con el color 3 (verde)
parametros:
- nombre: nombre_capa
  tipo: string
  descripcion: Nombre de la capa
  obligatorio: true
- nombre: color
  tipo: number
  descripcion: Color ACI
  obligatorio: false
  por_defecto: 7
notas: Crea la capa si no existe.
codigo: crear_capa_con_color.cs
version_civil3d: '2027'
version_conector: 1.17.0
fecha: '2026-11-14'
veces_usada: 0
ultima_vez: null
aprobacion:
  palabras_del_dueno: Sí, guárdala como receta
  fecha: '2026-11-14'
```

**`guardar_receta`** (no toca el dibujo; funciona con Civil 3D cerrado):

- **Aprobación del dueño**: sin `aprobada_por_el_dueno=true` (el booleano, no un texto) **y** sus palabras literales en
  `aprobacion_del_dueno`, no escribe nada y devuelve la **vista previa** (`guardada: false`, el `.yaml` previsto en
  `yaml`, `archivos_previstos` y `siguiente_paso`: «No se guardó nada. Enséñale al dueño esta vista previa y
  pregúntale...»). Con `aprobada_por_el_dueno=true` y `aprobacion_del_dueno` vacío responde el error `Falta
  'aprobacion_del_dueno': ...`. Las palabras quedan en `aprobacion.palabras_del_dueno` del `.yaml`.
- **Nombre**: de 3 a 64 caracteres en minúsculas, números y `_`, empezando por letra o número; sin rutas, puntos,
  espacios ni nombres reservados de Windows (`con`, `nul`, `com1`...). Error: `El nombre de receta '...' no vale: ...
  (por ejemplo 'crear_capa_de_prueba')`.
- **Receta que ya existe** (su `.cs` o su `.yaml`): error `Ya existe la receta '...' (<ruta>, veces_usada N). No se
  sobrescribe sin decirlo: ...`, también en la vista previa. Con `reemplazar=true` la sustituye, conserva
  `veces_usada`, `ultima_vez` y `fecha` y añade `actualizada`; la respuesta dice `reemplazada: true`.
- **Datos que nunca entran** (regla 7 de `CLAUDE.md`), en el pedido, el código, las notas, las palabras del dueño y
  los parámetros: el token del plugin, cualquier texto de 64 caracteres hexadecimales, una mención al archivo
  `ArbaMcp\token` o a la cabecera `X-Arba-Token`, rutas absolutas (`C:\...`, `C:/...`, `\\servidor\...`), nombres
  `.dwg` y los nombres de `casos\PROHIBIDOS.txt` de `memoria-firma`. El error dice qué campo y que se pase como
  parámetro; nunca repite el token (`<oculto>`) ni el nombre prohibido. La extensión sola (`".dwg"`) y las URL sí se
  admiten.
- **Parámetros**: lista JSON (o texto con la lista) de objetos con `nombre` (minúsculas, números y `_`), `tipo`
  (`string`, `number`, `boolean` o `json`), `descripcion`, `obligatorio` (por defecto true si no hay `por_defecto`) y
  `por_defecto` (del tipo declarado; un parámetro obligatorio no lo lleva). Otras claves, tipos o nombres repetidos
  son error. `avisos` dice qué parámetro no aparece en el código.
- Escritura atómica (temporal y cambio de nombre), en UTF-8. El `.cs` se guarda tal cual.

**`ejecutar_receta`**:

1. Lee `<nombre>.cs` y `<nombre>.yaml`. Errores sin llamar al plugin: `No existe la receta '...' en <carpeta>. Usa
   buscar_api para encontrarla. Recetas de código de la carpeta: ...`; `... no tiene su código (falta <nombre>.cs
   ...)`; `... no tiene sus datos (falta <nombre>.yaml ...)`; `'...' es una receta de procedimiento (<nombre>.md), no
   de código: ...`; `... tiene parámetros inválidos: ...`.
2. Comprueba `parametros` contra los declarados: `La receta no tiene los parámetros: ...`, `Falta el parámetro
   obligatorio '...'`, `El parámetro '...' debe ser number (llegó string)`, cada uno con la lista de parámetros de la
   receta. Los que faltan toman su `por_defecto` (un opcional sin `por_defecto` no se envía). Sin llamar al plugin.
3. Llama a `ejecutar_codigo` con este cuerpo (`parametros` viaja como **texto JSON**, igual que cualquier parámetro de
   tipo `json` que el puente pasa al plugin; el plugin lo convierte con `Argumentos.Json`), y el `timeout_s` que el
   puente elige para `ejecutar_codigo`:
   `{"tool":"ejecutar_codigo","args":{"codigo_csharp":"<el .cs>","simular":true,"parametros":"{\"nombre_capa\": \"Capa B\", \"color\": 7}","pedido":"..."},"timeout_s":120}`.
   Desde 1.17.6, con `solo_lectura=true` el cuerpo lleva además `"solo_lectura":true` (sin él, el cuerpo es el de
   siempre): la receta corre como en `ejecutar_codigo` con `solo_lectura` (dibujo bloqueado para lectura, sin copia de
   seguridad y sin entrada en Deshacer; no compila si el código escribe).
4. **`veces_usada`** sube 1 (y `ultima_vez` pasa a la fecha de hoy) **solo** si se pidió `simular=false`, el plugin
   respondió `ok` y su resultado no trae `simulado: true`; o, desde 1.17.6, si se pidió `solo_lectura=true` y el plugin
   respondió `ok` con `solo_lectura: true` (una lectura no es un ensayo: su resultado es el definitivo; si el plugin no
   lo devuelve, es anterior a la 1.17.6, se ejecutó como una simulación normal y no suma). Una simulación, un error del plugin (también
   `ejecutar_codigo está desactivada`) o Civil 3D cerrado no suman, y `receta.nota` lo dice. Si el plugin no conoce
   `ejecutar_codigo`, el error empieza por `ejecutar_receta necesita la herramienta ejecutar_codigo del plugin
   (1.16.0 o posterior)`. El contador vive en la PC: L.2 lo sube a GitHub.

**Ejemplos** (los argumentos van directos; estas herramientas no tienen ruta HTTP propia, así que no hay `curl`):

```json
{"nombre": "crear_capa_con_color", "pedido": "Crea la capa MCP Receta A con el color 3 (verde)",
 "codigo": "<el script que funcionó>", "parametros": "[{\"nombre\":\"nombre_capa\",\"tipo\":\"string\",\"obligatorio\":true},{\"nombre\":\"color\",\"tipo\":\"number\",\"por_defecto\":7}]"}
{"nombre": "crear_capa_con_color", "pedido": "...", "codigo": "...", "parametros": "...",
 "aprobada_por_el_dueno": true, "aprobacion_del_dueno": "Sí, guárdala como receta"}
{"nombre": "crear_capa_con_color", "parametros": {"nombre_capa": "MCP Receta B", "color": 3}, "simular": true,
 "pedido": "Necesito una capa nueva que se llame MCP Receta B, en verde"}
```

La primera es la vista previa de `guardar_receta`, la segunda guarda (solo tras el sí del dueño) y la tercera es
`ejecutar_receta` simulada.

### `verificar_norma`: el eje y la rasante contra la DG-2018 (desde 1.18.0)

Compara un **eje** (leído con `listar_pis`) o una **rasante** (leída con `listar_pvis`, más `listar_pis` del eje para las
unidades y las curvas en planta) con la norma peruana **DG-2018** (Manual de Carreteras: Diseño Geométrico, MTC). Los
valores de la norma salen de la base `MEMORIA_FIRMA_DIR\normas\tablas\dg2018.sqlite` del repositorio privado
`memoria-firma`; las fórmulas están en el código (`PuenteMcp/norma.py`, una función por comprobación). No escribe nada
en el dibujo.

**Parámetros** (argumentos directos):

| Parámetro | Valores | Cuándo es obligatorio |
|---|---|---|
| `norma` | `DG-2018` (sin distinguir mayúsculas). Otra → `Norma 'X' no soportada. Normas disponibles: DG-2018.` | Siempre |
| `tipo_elemento` | `alineamiento` (un eje) o `rasante` (un perfil de diseño) | Siempre |
| `nombre` | El eje (`alineamiento`) o el perfil (`rasante`) | Siempre |
| `alineamiento` | El eje al que pertenece la rasante | En `rasante` |
| `velocidad_diseno` | km/h: una celda de la T204.01 para esa clasificación y orografía (la norma no permite interpolar) | Siempre |
| `clasificacion` | `Autopista de primera clase`, `Autopista de segunda clase`, `Carretera de primera clase`, `Carretera de segunda clase`, `Carretera de tercera clase` (sin distinguir mayúsculas ni tildes) | Siempre |
| `orografia` | `Plano`, `Ondulado`, `Accidentado`, `Escarpado` (o su tipo, `1` a `4`) | Siempre |
| `ubicacion` | `rural`, `urbana`, `rural con peligro de hielo` (decide la fila de la T302.02 y de la T304.05) | En `alineamiento`; en `rasante` solo si las filas de esa clasificación y orografía no coinciden entre ubicaciones |
| `peralte_maximo` | % (los valores válidos los da la respuesta `faltan`: en Tercera Clase, los de la T302.04 que no pasan del máximo absoluto de la T304.05 para esa fila; en terreno plano u ondulado rural no se ofrecen 10 ni 12 %) | En `alineamiento` de Tercera Clase no pavimentada (decide la fila de la T302.04) y en terreno accidentado rural (8 % o 12 %, T304.05) |
| `pavimentada` | boolean | En Tercera Clase. Con `true` se verifica con las reglas de Segunda Clase (artículo 101.05). En las demás clases la norma ya exige pavimento |
| `altitud_msnm` o `cotas_msnm` | msnm, o `true` si las cotas del perfil ya están en msnm | En `rasante` accidentada o escarpada: por encima de 3000 msnm (3000 justos no) la pendiente máxima baja 1 % |
| `pedido` | Las palabras del usuario | Nunca (va al log de las lecturas) |

**Orden**: valida `norma`, `tipo_elemento` y `nombre` → abre la base → comprueba los datos del proyecto contra la base
(`velocidad_diseno`, `equivalencias_clasificacion` y su columna `preguntar`) → **si falta algún dato responde sin leer
el dibujo** → lee el dibujo → comprueba → responde. Lo que falta sale así:

```json
{"ok": false, "verificado": false,
 "error": "Faltan datos del proyecto: pavimentada, peralte_maximo. Pregúntalos al usuario con los valores válidos; no los supongas. No se leyó el dibujo.",
 "faltan": [{"dato": "pavimentada", "motivo": "Tercera Clase: si está pavimentada se verifica con las reglas de Segunda Clase (101.05); ...", "valores_validos": [true, false]},
            {"dato": "peralte_maximo", "motivo": "Peralte máximo del proyecto en %: en Tercera Clase decide la fila de la T302.04 (solo si la vía no está pavimentada).", "valores_validos": [4, 6, 8]}],
 "ms_puente": 12}
```

**Errores** (`{"ok": false, "error": ..., "ms_puente": ...}`, sin llamar al plugin): `'velocidad_diseno' no es un número
finito (...)` (también `peralte_maximo` y `altitud_msnm`: NaN o infinito), `Falta la variable de entorno
MEMORIA_FIRMA_DIR: ...`, `La carpeta de MEMORIA_FIRMA_DIR no existe: ...`, `Falta la base de la norma
<carpeta>\normas\tablas\dg2018.sqlite. Actualiza memoria-firma (git pull) ... No se verificó nada.`, `La base de la norma
... no tiene las tablas: ...`, `Para una rasante falta 'alineamiento': ...`, `tipo_elemento '...' no vale: ...`. Los
errores del plugin (`No existe el alineamiento 'X'. Usa listar_alineamientos.`) y de conexión salen como en cualquier
herramienta, con su `id_log`. Si `listar_pis` dice que el dibujo **no está en metros** (`unidades` distinto de
`Meters`, o vacío), responde `{"ok": true, "verificado": false, "motivo": "El dibujo está en 'Feet', no en metros ..."}`
y no lee la rasante.

**Respuesta verificada**:

- `proyecto`: los datos usados (`velocidad`, `clasificacion`, `orografia`, `orografia_tipo`, `zona`, `pavimentada`,
  `peralte_maximo`, `altitud_msnm`, `cotas_msnm`), la clase declarada y la que se usa (`clase`; distinta con
  `aplica_101_05: true`) y lo que sale de `equivalencias_clasificacion` (`tipo_via`, `demanda_veh_dia`,
  `grupo_relacion_radios`, `ubicacion_radios`, `condicion_peralte`).
- `base`: `ruta` y `metadatos` de la base.
- `filas`: primero la velocidad (T204.01) y después en el orden del eje o del perfil. Cada fila: `elemento` (`Curva PI
  2`, `PI 3 (sin curva)`, `Tangente PI 1–PI 2`, `PI 1 → PI 2`, `Tramo PVI 1–PVI 2`, `PVI 2`), `progresiva` (texto
  `0+300.000`, o `desde a hasta`), `comprobacion`, `valor_diseno`, `valor_exigido` (un número, o `{"minimo", "maximo"}`
  en la relación de radios; `maximo` null = sin tope), `unidad`, `criterio` (`minimo`, `maximo`, `mayor_estricto`,
  `rango`, `en_lista`, `condicion`), `resultado`, `referencia` (`id`, `tipo`, `titulo`, `seccion`, `pagina_impresa`,
  `pagina_pdf`) y `detalle` (`valor_tabla`, `valor_calculado_en_tabla`, `valor_formula`, `formula` con su id y
  páginas, `otra_tabla`, `aviso`, `nota`...).
- `resumen`: cuántas filas hay de cada resultado. `no_comprobado`: lo que no se pudo comprobar y por qué. `avisos`: los
  del proyecto (101.05, peralte que no coincide con la tabla...), los de `listar_pis` y, desde la tarea 7.2, **una sola
  vez** si alguna curva cumple la T302.11 pero la figura de peralte no se pudo leer (falta la tabla `peralte_figura`, o
  la figura no tiene curva para la velocidad): «302.05.06 pide curva de transición si el radio requiere un peralte de
  más del 3 % (302.05.06, p. 145; PDF 146: «Si R requiere p>3%. Se debe usar curva de transición.»). No se leyó en la
  figura de peralte el peralte de las curvas que cumplen la T302.11: <motivo>. ...» (de la 1.21.1 a la 1.21.5 salía
  siempre, sin cifra). `lecturas`: el `id_log` de cada
  lectura. `tabla`: las filas en markdown, para mostrarlas tal cual.

**Resultados**: `Cumple`; `No cumple`; `Cumple con aviso` (cumple la tabla pero la fórmula pide más, o dos tablas se
contradicen y se aplicó la más exigente, o es una curva compuesta); `Aviso` (reglas que el dueño decidió que solo
avisan); `No verificable` (tipo de entidad no soportado, como las espirales, o tangente junto a uno); `Sin valor en la
norma` (la tabla no tiene fila o celda para ese caso). Tolerancia 0,001: igual cumple, salvo en una desigualdad
estricta.

**Reglas de decisión** (dueño, 17/11/2026): manda la tabla y se informan tabla y fórmula; Tercera Clase pavimentada se
verifica como Segunda (101.05); 3V/6V solo avisa y L > 30(10 − Δ) es «No cumple»; si dos tablas se contradicen
(T302.01 frente a T304.08, T302.02 frente a T302.04, un radio entre dos filas de la T302.07/T302.08 o dos filas con el
mismo radio), se aplica el valor más exigente, se informan las dos y se avisa; el peralte en terreno accidentado se
pregunta. **Decisiones del dueño sobre lo que estaba pendiente** (17/11/2026, desde 1.21.1): la falta de curva de
transición es «No cumple» (T302.11A y T302.11B, las dos «superior»: igual no basta; en Tercera Clase manda la B); un PI
sin curva fuera del cuadro de deflexión sin curva es «No cumple» y, con Δ < 59′, la nota pide quitar el PI; una
deflexión menor de 0°59′ es «No cumple» si el PI tiene curva y `Aviso` si va sin curva; los 500 m (R302.02-8) y los
400 m (R302.06.03-1) siguen como `Aviso`; la pendiente máxima rebaja el 1 % por altitud y después suma el +1 %
excepcional; la pendiente media se mira en todo tramo de 2000 m o más; los descansos solo cortan una subida si suman
500 m seguidos. Lo que no está en la base se cita literal con su página (constantes `CITA_*` de `norma.py`, de la
DG-2018 «Revisada y Corregida a Enero de 2018»).

**Comprobaciones del eje** (`listar_pis`; las tangentes se miden entre inicio → PC y PT de cada curva, o PI sin curva →
fin; mismo sentido si las dos curvas tienen el mismo `giro`). **Recta entre dos curvas con PI sin curva en medio**
(corrección de la auditoría de la ronda C, 17/11/2026): además de los tramos de PI a PI, la recta entre dos curvas
consecutivas se mide **saltando los PI sin curva**, del PT de una al PC de la siguiente (`elemento` `Tangente PI 1–PI 3`,
después de los tramos y antes de la curva siguiente), y en ella se comprueban la tangente mínima (con los avisos de
500 y 400 m si son del mismo sentido), la relación de radios si no pasa de 200 m y, en autopistas, el radio tras una
recta larga; cada fila lleva la nota «Hay un PI sin curva en medio (PI 2): la recta se mide del PT de la curva PI 1 al PC
de la curva PI 3.». Un tipo no soportado (espiral) corta la cuenta. Si `listar_pis` no da un dato (radio, longitud o
deflexión), la fila de ese dato sale `No verificable` en vez de un error:

| Comprobación | Contra | Resultado |
|---|---|---|
| Velocidad de diseño | T204.01 (204.02, PDF 98) | Siempre `Cumple` (si no es una celda, antes se pregunta) |
| Radio mínimo | T302.02 por ubicación (PDF 130) y, en Tercera Clase, T302.04 por peralte (PDF 133); fórmulas F08/F09 | La más exigente de las dos. Si el peralte del proyecto no es el que la T302.02 supone en esa ubicación, el aviso lo dice así («no es una contradicción de la norma sino dos peraltes distintos») |
| Longitud de curva con Δ ≤ 5° | R302.02-1: L > 30 (10 − Δ) (F37, PDF 126) | `No cumple` si L ≤ 30 (10 − Δ) |
| Longitud mínima de curva | C302.02-LMIN: 3V (carreteras) o 6V (autopistas) | Solo `Aviso` |
| Curva de más de 800 m | R302.02-7 | `Aviso` |
| PI sin curva | C302.02-DEFLEX (PDF 127), de 30 a 80 km/h; R302.02-4 es un **permiso** | Fuera de ese rango no hay permiso: con deflexión (más de 0,001°), `No cumple` («la norma solo permite omitir la curva con el cuadro C302.02-DEFLEX, que cubre de 30 a 80 km/h»); si además Δ < 59′, la nota pide **quitar el PI y realinear** (`detalle.quitar_pi: true`), no poner curva; alineados, `Cumple`. Decisión del dueño (17/11/2026) |
| Deflexión menor de 0°59′ | R302.02-2 (302.02, p. 125; PDF 126: «No se usará nunca ángulos de deflexión menores de 59' (minutos).», en `detalle.cita`) | `No cumple` si el PI tiene curva; `Aviso` si va sin curva (decisión del dueño, 17/11/2026) |
| Tangente mínima entre curvas | T302.01 L mín.s (en S) o L mín.o y T304.08 (mismo sentido), F34/F35 | La más exigente; además `Aviso` de R302.02-8 (500 m o menos: la norma pide «superior a 500 m»; nota «la norma pide más de 500 m salvo que sea imposible usar una curva única o compuesta; en Tercera Clase puede ser menor (302.02, p. 126; PDF 127)» y la cita en `detalle.cita`) y de R302.06.03-1 (< 400 m, recomendación) |
| Tangente máxima | T302.01 L máx (F36), también las tangentes de los extremos | Solo `Aviso` |
| Relación de radios (tangente ≤ 200 m), en los dos sentidos | T302.07 (grupo 1) o T302.08 (grupo 2), R302.04.05-1 | Fuera de rango, `Sin valor en la norma` |
| Radio tras una recta de más de 400 m (autopistas) | R302.04.05-3: ≥ 700 m | Solo en una recta **entre dos curvas** y solo para la curva de **salida** (la siguiente en el sentido de la marcha): una fila por curva; nada en la recta inicial ni en la final |
| Curva de transición | T302.11A (general) o T302.11B (Tercera Clase), las dos «superior» desde 1.21.1 (igual no basta), con la cita de 302.05.07 en `detalle.cita` | `No cumple` si hace falta, con la cita de 302.05.06 «Si R requiere p>3%. Se debe usar curva de transición.»: el plugin solo crea arcos. Si cumple, `Cumple` y, desde la tarea 7.2, justo debajo la fila **«Peralte para prescindir de la curva de transición»** (referencia 302.05.06, p. 145; PDF 146): el peralte que pide la figura de peralte del proyecto (F302.02 a F302.05, leída como en `aplicar_peralte`, Decisión 6, redondeado a 0,1 %) para ese radio y esa velocidad; si pasa del 3 %, `Aviso` con la cifra (`valor_diseno`), `valor_exigido` 3 y en `detalle` `radio`, `figura`, `lectura_pct`, `error_pct`, `etiqueta` y la cita (por ejemplo, 60 km/h en zona rural, R 215 m: 6,5 %); con 3 % o menos, sin fila. Si la figura no se puede leer, un solo aviso en `avisos` con el motivo |
| Curva compuesta (tangente 0, mismo sentido) | R302.06.02-1: R mayor ≤ 1,5 R menor | `Cumple con aviso` o `No cumple` |
| Espirales y otros tipos | — | `No verificable` |

**Comprobaciones de la rasante** (`listar_pvis`: pendientes en %, A = |ps − pe|, convexa si pe > ps):

| Comprobación | Contra | Resultado |
|---|---|---|
| Pendiente máxima de cada tramo | T303.01 (PDF 172), −1 % por encima de 3000 msnm en accidentado o escarpado (R303.03.02-1) | `No cumple` por encima; si cabe en el +1 % excepcional (R303.03.03-1), lo dice la nota. Celda vacía: `Sin valor en la norma` |
| Pendiente mínima 0,5 % | R303.03.01-1 | `Aviso` (las excepciones dependen de la sección) |
| Curva vertical obligatoria | R303.04.01-1 (A > 1 %, pavimentada) o -2 (A > 2 %, sin pavimentar) | `No cumple` si falta la curva |
| Curva convexa | Tercera Clase: K de la T303.02 (PDF 181) × A y F26/F27 con la distancia de esa fila; demás clases: F26/F27 con Dp de la T205.01 | Manda la tabla |
| Curva cóncava | Tercera Clase: K de la T303.03 (PDF 183) × A y F30/F31; demás clases: F30/F31 con Dp de la T205.01 | Manda la tabla |
| Tramos de más del 10 % (Tercera Clase) | R303.03.03-3: ≤ 180 m (tramos seguidos del mismo sentido cuentan juntos) | |
| Pendiente media (Tercera Clase) | R303.03.03-4: ≤ 6 % en el **peor tramo de 2000 m o más** (desde 1.21.1: pares de PVI separados 2000 m o más y ventanas de 2000 m con un extremo en un PVI; elemento `Rasante (tramos de 2000 m o más)`, `detalle.longitud_tramo`) | `No cumple` por encima (1000 m al 7 % + 1000 m al 5 % + 1000 m al 7 % da 6,333 % en los 3000 m) |
| Descansos (Tercera Clase) | R303.03.03-2: más de 3 km de subida continua de más del 2 % con algún tramo de más del 5 %; desde 1.21.1 solo la corta un descanso de tramos de 2 % o menos que **seguidos sumen 500 m o más** (un rellano más corto cuenta dentro de la subida: `detalle.rellanos_cortos_m`) | `Aviso` |
| Pendiente en curvas de R < 50 m (Tercera Clase) | R303.03.03-5: 8 % | `Aviso` |
| Lomo quebrado | Sección 303.02 (PDF 170), sin umbral en la norma | `Aviso` solo con **dos curvas verticales seguidas del mismo sentido** y una tangente entre ellas (del PVI + L/2 de una al PVI − L/2 de la otra) menor que la L mín.o de la T302.01 para la velocidad (por analogía con la planta; criterio documentado, no de la norma) |

**No se comprueba** (va en `no_comprobado`): el peralte de diseño y la transición de peralte (`listar_pis` no los lee),
el contraperalte, la visibilidad disponible, el sobreancho, la velocidad específica, la coordinación entre planta y
perfil, la visibilidad de paso (solo si el tramo debe permitir adelantar), las excepciones de la pendiente mínima, y,
en autopistas, la pendiente mayor en bajadas.

**Ejemplos** (los argumentos van directos):

```json
{"norma": "DG-2018", "tipo_elemento": "alineamiento", "nombre": "Eje 1", "velocidad_diseno": 60,
 "clasificacion": "Carretera de tercera clase", "orografia": "Ondulado", "ubicacion": "rural",
 "pavimentada": false, "peralte_maximo": 8, "pedido": "Verifica el Eje 1 con la DG-2018"}
{"norma": "DG-2018", "tipo_elemento": "rasante", "nombre": "Rasante 1", "alineamiento": "Eje 1",
 "velocidad_diseno": 60, "clasificacion": "Carretera de segunda clase", "orografia": "Accidentado",
 "altitud_msnm": 3500}
```

Una fila de la respuesta del primero, para una curva de radio 80 m:

```json
{"elemento": "Curva PI 1", "progresiva": "0+300.000", "comprobacion": "Radio mínimo", "valor_diseno": 80,
 "valor_exigido": 125, "unidad": "m", "criterio": "minimo", "resultado": "No cumple",
 "referencia": {"id": "T302.02", "tipo": "tabla", "titulo": "...", "seccion": "302.04.02", "pagina_impresa": "129", "pagina_pdf": "130"},
 "detalle": {"valor_tabla": 125, "valor_calculado_en_tabla": 123.2, "valor_formula": 123.245,
             "formula": {"id": "F08", "valor": 123.245, "seccion": "302.04.02", "pagina_impresa": "128", "pagina_pdf": "129"},
             "peralte_pct": 8, "f_max": 0.15, "otra_tabla": {"referencia": "T302.04 (302.04.03, p. 132; PDF 133)", "valor": 125}}}
```

**Casos de prueba contra la base real** (sin Civil 3D): `casos_norma_reales.py` lee
`MEMORIA_FIRMA_DIR\normas\casos_prueba\casos_dg2018.yaml` y la base real, corre cada caso con las mismas funciones que
la herramienta y escribe, por cada valor, `[OK   ]` o `[FALLO]` con lo esperado y lo obtenido. Los casos que necesitan un
dato que no se lee del dibujo (el peralte de diseño o la visibilidad disponible) salen como «fuera de alcance». También
compara las fórmulas del código con `formulas.expresion_python`, los umbrales con `reglas.valor_num` y comprueba que
existen en la base todas las referencias que cita el código. Sale con 0 si todo coincide, 1 si algo no coincide y 2 si
falta la memoria, la base o el archivo de casos:

```powershell
cd PuenteMcp
uv run --frozen python casos_norma_reales.py
uv run --frozen python casos_norma_reales.py --memoria C:\Proyectos\memoria-firma
```

### `crear_alineamiento_desde_polilinea` con la norma (puente, desde 1.19.0)

El puente amplía la herramienta del plugin con seis parámetros opcionales, **dentro de `args`**: `velocidad_diseno`,
`clasificacion`, `orografia`, `ubicacion`, `peralte_maximo` y `pavimentada` (los mismos valores que en
*verificar_norma*). Con **alguno** de ellos el puente atiende la llamada y propone el radio mínimo de la DG-2018 en cada
PI; sin ninguno, la reenvía al plugin igual que en la 1.18.0. La ampliación se aplica cada vez que el puente registra la
herramienta (también al volver a sincronizar con `GET /tools`), solo si el plugin publica `nombre`, `radio`,
`radios_por_pi` y `simular` y ninguno de los seis. Con ella `radio` deja de ser obligatorio en el esquema MCP: sin
velocidad y sin `radio` responde el plugin «Falta el parámetro obligatorio 'radio'...». Código:
`PuenteMcp/norma_alineamiento.py` (funciones puras) y `_crear_eje_con_norma` en `PuenteMcp/main.py`.

**Orden** (si un paso falla, responde sin seguir):

1. Datos del proyecto con `norma.preparar`, la misma validación de `verificar_norma`. Si falta alguno:
   `{"ok": false, "error": "Faltan datos del proyecto para proponer los radios de la DG-2018: ... No se llamó a Civil 3D:
   ni copia, ni Deshacer, ni línea en mcp_log.jsonl.", "faltan": [...], "ms_puente"}`. Sin `MEMORIA_FIRMA_DIR` o sin la
   base, los errores de `verificar_norma`. Si la base no tiene radio mínimo ni radio sin transición para esa velocidad y
   no se pasa `radio`, error sin llamar al plugin.
2. Unidades: `leer_variable` con `INSUNITS`. Si no es `6` (metros): `{"ok": false, "error": "El dibujo no está en metros
   (INSUNITS = 2, pies): la DG-2018 está en metros ...", "unidades": {"INSUNITS", "id_log"}}`, sin crear nada.
3. Simulación de ensayo: el plugin con `simular=true` (con el `radio` del usuario o 1, que no se usa, y sus
   `radios_por_pi`) para leer los PI. Un error del plugin (nombre repetido, polilínea no válida, `radios_por_pi` mal
   escrito) sale tal cual. Tramos: el inicial es la progresiva del PI 1 menos la inicial; los intermedios, la distancia
   entre PI; el final, la progresiva final menos la del PT (o del PI sin curva) más T. No se usa su `radio_maximo`.
4. Propuesta por PI, con los criterios de abajo.
4b. Desde 1.21.1, **confirmación en la escritura real**: si la llamada no es una simulación y algún PI queda bajo la
   norma por la propuesta (`requiere_confirmacion: true`: el mínimo no cabe, o «elimina el PI»), no hay llamada de
   escritura: `{"ok": false, "error": "No se creó el eje: la propuesta de la DG-2018 deja 1 PI bajo la norma (PI 2: 80
   m con mínimo 215 m) y en la escritura real eso necesita la confirmación explícita del usuario. Solo se leyó INSUNITS
   y se hizo la simulación de ensayo: sin copia ni entrada en Deshacer. ...", "sin_confirmar": [{"pi", "radio_propuesto",
   "radio_minimo_norma", "eliminar_pi", "aviso"}], "radios_por_pi_para_confirmar": "[{\"pi\": 2, \"radio\": 80}]",
   "seccion_301", "propuesta_norma", "ms_puente"}`. La **confirmación** es repetir la llamada con esos radios en
   `radios_por_pi` (pasan a ser del usuario y mandan); no hay parámetro nuevo. Con `simular=true` no se bloquea.
5. Llamada final al plugin con `radios_por_pi` (la lista completa en orden; 0 = sin curva), `radio` (el del usuario o el
   mayor propuesto: el plugin lo exige y aquí no lo usa) y el resto de `args` tal cual, `simular` incluido. La escritura
   es la del plugin (`Escritura.CrearObjeto`: comprobación previa, copia, una entrada de Deshacer, antes/después,
   `mcp_log.jsonl`).
6. Verificación: con `simular=true`, `verificar_norma` sobre la tabla de PI de la simulación (con el formato de
   `listar_pis` y unidades `Meters`), con `prevista: true`; con la escritura real, `listar_pis` del eje nuevo y la misma
   salida que `verificar_norma` (`lecturas.listar_pis`). Si esa lectura falla, el eje queda creado y `verificacion` es
   `{"ok": false, "verificado": false, "error", "id_log"}`.

Las lecturas (`leer_variable`, la simulación de ensayo y `listar_pis`) dejan su línea en `mcp_log.jsonl` con el
`pedido`, sin copia ni entrada en Deshacer.

**Criterios** (plan 4.3, aprobado el 17/11/2026):

- **Mínimo de un PI**: el mayor de (a) el radio mínimo (T302.02/T302.04, la más exigente, como en `verificar_norma`),
  (b) el radio que permite prescindir de la curva de transición (T302.11A y, en Tercera Clase, T302.11B; desde 1.21.1
  las dos «superior»: igual no basta), porque el plugin solo crea arcos, y (c) con Δ ≤ 5°, L > 30 (10 − Δ) (F37,
  R302.02-1: R > 30 (10 − Δ) / Δ en radianes). Redondeado **hacia arriba a un múltiplo de 5 m**, como las tablas de la
  norma; en una desigualdad estricta, si el redondeo cae en la igualdad, 5 m más (T302.11B a 60 km/h: 210 → 215).
- **Alternativa con clotoide** (desde 1.21.1, Tercera Clase, cuando manda la T302.11B): `alternativa_con_clotoide` con
  el radio de los otros mínimos y la longitud de la espiral de 302.05.06 (p. 145; PDF 146): Le ≥ 0.0178 V³/R y Le ≤ el
  menor de (24R)^0.5 y 1.5 Le mín (p. 146; PDF 147, «Valores Máximos»); a 60 km/h, 125 m con Le de 30,758 a 46,138 m
  (√(24R) = 54,772 m). La norma pone V = velocidad específica; se usa la de diseño. Se sigue proponiendo 215 m mientras
  el plugin solo cree arcos.
- **Sin curva** (0): vértices alineados (0,001° o menos), vuelta de 180° (con aviso) o deflexión que no pasa de la del
  cuadro de deflexión sin curva (C302.02-DEFLEX, de 30 a 80 km/h; R302.02-4). Fuera de 30 a 80 km/h se propone curva
  y, si el usuario la quita con `radios_por_pi`, el aviso y la verificación dicen «No cumple». Desde 1.21.1, si además
  Δ < 59′, no se propone curva (la norma no la admite, 302.02; a 90 km/h con 0,5° pediría R > 32 660 m): 0, `eliminar_pi:
  true` y el aviso «PI n: elimina el PI (realinea la polilínea) ...»; en la escritura real se confirma con 0 en
  `radios_por_pi`. Un radio del usuario en un PI con Δ < 59′ avisa «la norma no admite esa curva».
- **Solo nota**: la longitud mínima 3V/6V (C302.02-LMIN, `nota_3v`). No se imponen la relación de radios
  (T302.07/T302.08) ni los 700 m tras una recta larga en autopista: los muestra la verificación.
- **Cabida**, en el orden de los PI (la primera curva tiene prioridad, como en el plugin): entre dos curvas se deja la
  tangente mínima (T302.01 L mín.s si son de sentido contrario; el mayor de T302.01 L mín.o y T304.08 si son del mismo
  sentido; sin fila, F34 o F35), **también si en medio hay PI sin curva**: se busca la curva anterior real y la
  siguiente que pide curva, y la recta entre ellas (de PT a PC) debe dejar esa tangente (`tangente_minima_antes` y
  `_despues` dicen `entre` y `pi_sin_curva_en_medio`); junto al inicio o al fin no hay mínimo. Radio máximo que cabe =
  mín(libre antes, libre después) / tan(Δ/2), con 1 mm de margen.
- **Si el mínimo no cabe**: aviso «La polilínea no permite cumplir la norma en el PI n (mínimo X m, tabla; cabe hasta
  Y m dejando la tangente mínima): mueve los vértices o baja la velocidad de diseño del tramo homogéneo (T204.01 ...).
  ...», y se pide el mayor radio que cabe dejando la tangente mínima, hacia abajo a 5 m (`nivel: 1`); si no llega a
  5 m, el mayor que cabe sin la tangente mínima (lo que admite el plugin), también hacia abajo a 5 m y, desde 1.21.1,
  **sin pasar del mínimo** (`nivel: 2`; antes podía pedir más que el mínimo, que solo acortaba más la tangente); si
  tampoco, 0 (`nivel: 3`). El aviso dice los incumplimientos (`incumple`; en el nivel 2, «dos incumplimientos a la
  vez» o, si llega al mínimo, solo la tangente), la velocidad que admite ese radio (`velocidad_que_admite`: V =
  √(127·R·(pmáx + fmáx)), F08 despejada, 302.04.02, con pmáx y fmáx de la fila de la velocidad de diseño; y la mayor
  velocidad de la T204.01 con la que cumpliría las tablas, o qué filas faltan) y la Sección 301 (p. 124; PDF 125:
  excepciones solo con la autorización previa del MTC; `seccion_301`). Con `simular=true` se muestra ese radio; en la
  escritura real hace falta la confirmación (paso 4b). Nunca queda un PI sin curva por sorpresa; la verificación marca
  los «No cumple».
- **Reparto** (desde 1.21.1): si un PI queda bajo la norma porque la curva anterior ocupa la recta, y con un radio menor
  en ella (que ya incumple, o que sigue en su mínimo) el PI tendría su mínimo con la tangente mínima, `reparto` lo dice
  («Con R ≤ 100 m en el PI 1 ..., el PI 2 tendría su mínimo (215 m) ...») con el `radios_por_pi` para pasarlo.
- **Radios del usuario**: `radio` vale para los PI que `radios_por_pi` no nombra y `radios_por_pi` para los que nombra.
  Mandan sobre la propuesta (`origen: "usuario"`) y el aviso dice si quedan por debajo del mínimo, si no dejan la
  tangente mínima o si no caben (el plugin los dejará sin curva).

**Respuesta**: la del plugin tal cual (`simulado`, `antes`, `despues`, `copia`, `datos`, `avisos`, `id_log`, `ms`,
`ms_puente`...) más:

- `propuesta_norma`: `norma`, `velocidad_diseno`, `proyecto` (como en `verificar_norma`), `avisos_proyecto`, `criterio`
  (el texto de los criterios), `unidades` (`INSUNITS` e `id_log`), `simulacion_de_ensayo` (`id_log`), `radio` y
  `radios_por_pi` enviados al plugin, `tramos`, `tangentes_minimas` (por tramo entre dos curvas: `tramo`, `sentido`,
  `valor`, `referencia` y `otra_tabla`), `avisos` y `pis`. Cada PI: `numero`, `progresiva` (la del eje con los radios
  pedidos), `deflexion_grados`, `giro`, `origen` (`norma`, `usuario` o `sin_curva`), `minimos` (cada uno con
  `comprobacion`, `valor_exigido`, `unidad`, `criterio`, `radio_exacto`, `radio_necesario` y `referencia` con id,
  título, sección y páginas; el radio mínimo, desde 1.21.1, también `peralte_pct`, `f_max` y `formula_id`),
  `radio_minimo_norma`, `manda` (`comprobacion`, `radio`, `referencia` y `explicacion`, que dice el redondeo),
  `radio_maximo_que_cabe`, `tangente_minima_antes`, `tangente_minima_despues`, `radio_pedido`, `cumple_minimo`, `nota`,
  `nota_3v` y `aviso`; desde 1.21.1, `requiere_confirmacion`, `eliminar_pi`, `alternativa_con_clotoide`, `reparto` y,
  si el mínimo no cabe, `nivel`, `incumple`, `velocidad_que_admite` y `seccion_301`.
- `verificacion`: la salida de `verificar_norma` (`resumen`, `filas`, `tabla`...), con `prevista: true` y `nota` si se
  simuló.

Ejemplo (herramienta MCP; argumentos dentro de `args`):

```json
{"args": {"nombre": "Eje 1", "capa": "EJE_PRUEBA", "simular": true, "velocidad_diseno": 60,
          "clasificacion": "Carretera de tercera clase", "orografia": "Ondulado", "ubicacion": "rural",
          "pavimentada": false, "peralte_maximo": 8, "pedido": "crea el eje con los radios de la norma a 60 km/h"}}
```

Con la polilínea `1000,2000 1500,2000 1500,2700 2100,2700` sale `propuesta_norma.radios_por_pi: [215, 215]` (manda la
T302.11B: 210 m, «superior» → 215) y `verificacion.resumen` sin «No cumple».

### `aplicar_peralte` con la norma (puente, desde 1.20.0)

**Cambios de la 1.24.1** (prevalecen sobre lo que diga abajo):
- **Curvas con espirales** (las de `listar_pis` con `espiral_entrada`/`espiral_salida`): DG-2018, 302.08 y Figura 302.14. Del lado con espiral, el bombeo se desvanece en la recta justo antes del TS (`fin_bombeo_normal` = TS − Lb, `bombeo_nivelado` = TS), el peralte llega al bombeo b en min(Le·b/e, 20 m) (`bombeo_invertido`: «al dos por ciento en una longitud máxima de veinte metros») y crece linealmente hasta el total en el SC (`inicio_peralte_total` = SC); la salida es simétrica (`fin_peralte_total` = CS, `bombeo_nivelado` = ST, `inicio_bombeo_normal` = ST + Lb). Del lado sin espiral, como en una curva simple. Si el arco mide menos que el tramo mínimo con peralte total, todo se corre hacia afuera. Si la espiral es más corta que la transición mínima (F20), aviso «No cumple» y el peralte se desarrolla igual en ella. **Curva en S** (la espiral de salida de una curva acaba donde empieza la de entrada de la siguiente y giran al revés; Figura 302.16): la primera termina en el punto de inflexión con los dos carriles en 0 % (`bombeo_nivelado`) y la segunda empieza en su bombeo invertido, sin los desvanecimientos del bombeo, con aviso «por verificar en Civil 3D».
- **Pendiente relativa de diseño**: las longitudes ya no son siempre la mínima. Con `pendiente_relativa` (%) o, sin ella, la de la Tabla 3-15 del Green Book (AASHTO 2011: 0,80 % a 20 km/h … 0,70 a 40, 0,60 a 60, 0,50 a 80 … 0,35 a 130; entre dos velocidades, la recta que las une), nunca mayor que la ipmáx de la DG-2018 (F19; si se pide más, se usa ipmáx con aviso): Lb = b·B/ip y Lp = p·B/ip, sin bajar de las mínimas de la F20 y de las Tablas 302.13 a 302.18 (que siguen calculándose y van en `valores`), con el desvanecimiento del bombeo en 20 m como máximo (302.08). Cada curva trae `pendiente_relativa_pct` y, en `valores`, la mínima y la de diseño. Con `pendiente_relativa` = ipmáx se obtiene lo de la 1.24.0.
- **Radio bajo el mínimo**: `radio_bajo_minimo` = `peralte_maximo` (por defecto) pone en esa curva el p máx de la figura (sin pasar del máximo de la T304.05), con `no_cumple_radio_minimo: true` y el aviso «No cumple»; `rechazar` hace lo de la 1.24.0 (error sin escribir nada). Otro valor: `faltan`.

El puente amplía `aplicar_peralte` del plugin igual que `crear_alineamiento_desde_polilinea` (1.19.0): con
`velocidad_diseno` o cualquiera de los datos del proyecto de *verificar_norma* (`clasificacion`, `orografia`,
`ubicacion`, `peralte_maximo`, `pavimentada`) y los del peralte (`tipo_superficie` y `precipitacion` para el bombeo de
la T304.03, o `bombeo` en %; `ancho_carril`, la distancia del borde al eje de giro, la B de la F20), **dentro de `args`**
y **sin `curvas`**, el puente calcula el peralte con la DG-2018; sin ninguno, reenvía la llamada al plugin. La ampliación exige
que el plugin publique `alineamiento`, `curvas` y `simular` y ninguno de los campos del puente; con ella `curvas` deja de
ser obligatorio en el esquema MCP. `curvas` y `velocidad_diseno` a la vez: error «Pasa 'curvas' ... o 'velocidad_diseno'
..., no los dos» sin llamar a Civil 3D. Código: `PuenteMcp/norma_peralte.py` (funciones puras) y
`_aplicar_peralte_con_norma` en `PuenteMcp/main.py`. `main.AMPLIACIONES_NORMA` es desde la 1.20.0 un diccionario
herramienta → (módulo, manejador); la 1.19.0 no cambia.

**Orden** (si un paso falla, responde sin seguir; el puente no escribe nada, la única escritura es la del plugin):

1. Datos del proyecto con `norma.preparar` y los del peralte (`preparar_peralte`): la **figura** de peralte según el
   radio sale de la condición de la T304.05 del proyecto (urbana → F302.02, 4 %; rural en terreno plano u ondulado →
   F302.03, 8 %; rural en terreno accidentado o escarpado → F302.04, 12 %; con peligro de hielo → F302.05, 6 %); en
   terreno accidentado, de la que elige el usuario con `peralte_maximo` (Decisión 5). La velocidad tiene que ser una de
   las curvas de esa figura: si no, `faltan` con `velocidad_diseno` y las velocidades de la figura (no se interpola
   entre velocidades). **Bombeo** (T304.03): por `tipo_superficie` y `precipitacion` (el texto de la tabla o los mm/año;
   con 500 justos se pregunta); si la tabla da un rango (`2.5-3.0`), `faltan` con `bombeo` y el rango (R304.05-2: se
   pregunta, nunca se elige); `bombeo` dado manda, con aviso si sale del de la tabla. `ancho_carril` es obligatorio
   (giro sobre el eje, R304.06.02-5). **T304.04** por velocidad; sin fila (30, 50, 70, 90 km/h), la de la velocidad
   siguiente, la más exigente, con aviso (A CONFIRMAR). Si falta algo: `{"ok": false, "error": "Faltan datos del
   proyecto para calcular el peralte con la DG-2018: ... No se llamó a Civil 3D ...", "faltan": [...]}`. Si la base no
   tiene `peralte_figura` (tarea 6.10) o las tablas de la sesión 6.4 (`bombeo`, `radio_sin_peralte`, `peralte_minimo`,
   `proporcion_peralte_tangente`, `transicion_peralte`, `transicion_peralte_tercera_clase`; `dg2018.sqlite` 1.2), el
   error lo dice, sin llamar a Civil 3D.
2. `leer_variable` con `INSUNITS`: si no es `6`, error sin escribir (como en 1.19.0).
3. `listar_pis` del eje: las curvas circulares (las espirales y otros tipos, `avisos`, sin peralte). Un eje sin curvas
   circulares: error sin escribir.
4. Por curva, el **peralte de diseño `e`** con la regla de la Decisión 6 (**A CONFIRMAR por Jose**), sobre la figura
   digitalizada (`peralte_figura`: un nodo por fila, `orden` 1 = radio menor):
   0. La figura es la de la columna `figura` de la T304.05 (`peralte_maximo.figura`; si la base no la trae, por el
      texto de la condición) y su p máx, el de `figuras_peralte.p_max_pct` (si no, el mayor de sus nodos).
   1. R menor que el radio mínimo (T302.02/T302.04, como en `verificar_norma`): «No cumple» y no se lee la figura.
   2. R mayor o igual que el radio de la T304.04: sin peralte (bombeo normal); la curva no recibe progresivas.
   3. Radio mínimo ≤ R < radio del extremo superior de la curva de esa velocidad: el p máx de la figura, con aviso
      (`a_confirmar: true`).
   4. Si no, interpolación lineal en log10(R) entre los dos nodos consecutivos de la misma curva que lo rodean.
      Se entrega con **1 decimal** (la mitad hacia arriba: 7,55 → 7,6; en el caso 10a, 7,549 → 7,5; `peralte_calculado_pct` lleva el valor sin
      redondear), con la etiqueta **«lectura gráfica»** y su `error_pct` (el mayor de los dos nodos).
   5. Si la curva cae en un rango de la T304.06 (velocidad y radio), el peralte es el mayor entre la lectura y el 2 %
      (y `regla: 5` si el 2 % manda).
   6. R más allá del extremo inferior de la curva (sin que la T304.04 diga que no lleva peralte): «Sin valor en la
      norma», `a_confirmar: true`.
   7. Al verificar un peralte de diseño (paso 8 de la Decisión 6, `norma_peralte.verificar_peralte_diseno`; lo usa
      `casos_norma_reales.py`): cumple si es igual o mayor que el obtenido y no pasa del máximo de la T304.05; «Cumple
      con aviso» si el obtenido sale del paso 6 o el diseño queda por debajo del bombeo. Si el obtenido pasara del
      máximo de la T304.05, error sin escribir.
   Siempre un aviso de que el valor sale **de una figura digitalizada** (o leída a mano, o de una tabla tipo AASHTO,
   según la columna `metodo`), no de una tabla de la DG-2018, y otro si queda por debajo del bombeo.

   **Transición** (Figura 302.15, sin espiral, giro sobre el eje), cada valor con su referencia en `valores`:
   - ipmáx = 1,8 − 0,01·V (F19); Lb = b / ipmáx · B y Lp = p / ipmáx · B (F20; B = `ancho_carril`).
   - Tercera Clase (R302.08-2): también la T302.13 (fila de bombeo para Lb; para Lp, la fila de p o, si no la hay, la
     del peralte siguiente, con aviso). Las demás clases: la Tabla 302.14 a 302.18 con fila exacta (velocidad, calzada
     2B, eje de giro a B, de b a −p) para la longitud total. Se usa **el mayor** de la fórmula y la tabla (así cumple
     las dos) y se avisa si difieren (caso 7a: 24 m de F20 frente a 23 de la T302.16).
   - Aviso si Lb pasa de 20 m (R302.08-4, calzada única).
   - Proporción k de Lp en la tangente: **0,7** siempre (P2, opción recomendada b: R302.08-12 y Figura 302.15; **A
     CONFIRMAR**), con la de la T304.07 por rangos informada y aviso si es otra.
   - Tramo con el peralte completo: al menos V/3,6 m (F33) y, si la curva circular mide menos de 30 m, 30 m
     (R302.08-11) (P3, opción a; **A CONFIRMAR**). Si no llega, se centra en la curva y las transiciones se corren
     hacia afuera (caso 7b), con aviso; otro aviso si mide menos de 30 m.

   Progresivas críticas (puntos A, B, C y D de la Figura 302.15): entrada, fin del bombeo normal (A = B − Lb), bombeo
   nivelado (B = D − Lp; sin correr, PC − k·Lp; el carril exterior en 0 %), bombeo invertido (C = B + Lb, el exterior
   en +b; solo si e > b) e inicio del peralte total (D = PC + (1 − k)·Lp, ±e); salida, simétrica respecto al PT (fin
   del peralte total, bombeo invertido, bombeo nivelado, inicio del bombeo normal). Pendientes en %, del eje hacia el borde (negativa = baja): en
   una curva a la derecha el carril exterior es el izquierdo (+e) y el interior el derecho (−e). **Convención por
   verificar** en Civil 3D (`VALIDACION_120`, paso 9).
5. Cabida y norma: error sin escribir si una curva tiene «No cumple» o «Sin valor en la norma» en el paso 4, si no
   deja tramo con el peralte total, si las transiciones salen del eje o si se
   cruzan con las de la curva siguiente (las curvas de sentido contrario, R302.02-9, no se resuelven todavía).
6. Traducción de los conceptos (`fin_bombeo_normal`, `bombeo_nivelado`, `bombeo_invertido`, `inicio_peralte_total`,
   `fin_peralte_total`, `inicio_bombeo_normal`; regiones `entrada` y `salida`; segmentos `carril_izquierdo` y
   `carril_derecho`) a los nombres de Civil 3D con `norma_peralte.CORRESPONDENCIA`. Hasta la 1.21.1 estaba vacía (los
   valores de los enumerados no están en el catálogo y no se inventan). Desde la **1.21.2** tiene los nombres que dio
   `listar_peralte` → `enumerados` en Civil 3D 2027 (17/11/2026, `VALIDACION_120` pasos 2 y 3): `EndNormalCrown`,
   `LevelCrown`, `ReverseCrown`, `BeginFullSuper`, `EndFullSuper` y `BeginNormalCrown` (tipos, en el orden de arriba),
   `BeginingAttainmentRegion` y `EndingAttainmentRegion` (regiones; la errata «Begining» es de Autodesk) y
   `LeftOutLaneCrossSlope` y `RightOutLaneCrossSlope` (carriles; **por verificar** que sean los de una calzada de dos
   carriles sin mediana, `VALIDACION_120` pasos 5b y 9). Si faltara un nombre: `{"ok": false, "error": "Falta la correspondencia entre la
   DG-2018 y los nombres de Civil 3D para ...", "propuesta_norma": {...}}`, sin llamar a `aplicar_peralte`.
7. Llamada al plugin con `curvas` y el resto de `args` tal cual (`simular` incluido). Las curvas llevan `EndNormalCrown`
   y `BeginNormalCrown` (fin e inicio del bombeo normal), así que desde la 1.22.1 el plugin pone el bombeo en
   `BeginAlignment` y `EndAlignment` sin que el puente haga nada más (tarea 7.6). Con la escritura real,
   `listar_peralte` del eje y `verificacion`: por curva y carril, el peralte total pedido frente al leído en el inicio
   del peralte total (`filas[]`: `pi`, `progresiva`, `segmento`, `pedido_pct`, `leido_pct`, `cumple`; `verificado`,
   `avisos`, `id_log`).

**Respuesta**: la del plugin tal cual más `propuesta_norma`: `norma`, `velocidad_diseno`, `proyecto`,
`avisos_proyecto`, `convencion`, `unidades` (`INSUNITS`, `id_log`), `lecturas` (`id_log` de `leer_variable` y
`listar_pis`), `avisos` (con el PI delante) y `curvas[]` (por curva: `pi`, `radio`, `giro`, `progresiva_pc`,
`progresiva_pt`, `peralte_pct`; `peralte`: `figura`, `figura_nombre`, `referencia`, `velocidad_kmh`, `radio_m`,
`radio_minimo_m` y su referencia, `regla` (3, 4, 6 o 7 de la Decisión 6), `resultado` («Lectura gráfica», «Peralte
máximo de la figura», «Sin peralte (bombeo normal)», «No cumple» o «Sin valor en la norma»), `peralte_calculado_pct`,
`peralte_pct`, `error_pct`, `etiqueta`, `nodos` usados, `avisos`, `pendientes` y `a_confirmar`; `bombeo_pct`,
`longitud_peralte_m`, `longitud_bombeo_m`, `proporcion_tangente`, `longitud_peralte_completo_m`,
`transiciones_corridas`, `valores` con la referencia de cada uno, `a_confirmar` (`P2`, `P3`...) y `estaciones[]`: `concepto`, `nombre`, `region`, `progresiva`, `progresiva_texto` y `pendientes` por
carril; vacía si la curva no lleva peralte). Si ninguna curva lleva peralte: error «Ninguna curva del eje ... lleva
peralte según la norma ...», sin escribir.

### `crear_bordes_calzada` con la norma (puente, desde 1.21.0)

**Cambios de la 1.24.1** (prevalecen sobre lo que diga abajo), DG-2018, 302.09.02:
- **Dónde y en cuánto se desarrolla el sobreancho**, por curva: con `longitud_transicion` del usuario, del PC al PT con esa transición (como antes, y el puente no lee el peralte); en una curva con espirales, pleno del SC al CS y transición en la espiral (su longitud, o 40 m si mide más); en una curva simple, si el eje tiene peralte (el puente llama a `listar_peralte`, lectura), pleno de `BeginFullSuper` a `EndFullSuper` y transición = del `LevelCrown` al peralte total («en la misma longitud utilizada para la transición del peralte»); si no, del PC al PT con 40 m y el aviso «El eje no tiene peralte: ... aplica antes aplicar_peralte». Cada curva trae `transicion_m`, `transicion_origen` y `progresiva_pleno_inicial`/`final`; `lecturas` incluye `listar_peralte` si se leyó.
- **`sobreancho_maximo`** (m, opcional): tope; la curva que lo alcanza trae `tope_aplicado: true` y un aviso (la DG-2018 no da tope).
- **`trafico_por_tipo`** (json, desde 1.28.0) y **`umbral_pct`** (por defecto 1): el conteo por tipo de vehículo (veh/día; nombres del conteo del MTC —Auto, Station Wagon, Pick Up, Panel, Rural Combi, Micro, B2, B3, B4, C2, C3, C4, 2S1, 2S2, 2S3, 3S1, 3S2, 3S3, 2T2, 2T3, 3T2, 3T3— o códigos de la T202.01). IMDA = la suma. Sin `vehiculo_diseno`, de los tipos que llegan a `umbral_pct` % del IMDA se elige el de **mayor L** (`PuenteMcp/trafico.py`; criterio del proyecto decidido por el dueño el 30/11/2026: la DG-2018 pide que el vehículo salga de la composición del tráfico, 203.03 y 202.01, pero no da umbral). Equivalencias (decisiones del dueño del 30/11/2026): ligeros → VL; la **combi** (categoría M2, pesado para el tráfico según 202.01) → VL por sus dimensiones (cabe en el VL de 5,80 × 2,10 m, 202.02), con aviso; Micro → B2 (aviso); Bus 2E → B2, Bus 3E → B3-1, **«Bus ≥3E» → B4-1** (la columna junta buses de 3 y 4 ejes: el más exigente); **C2 y C3 con las medidas máximas del Reglamento Nacional de Vehículos** (DG-2018, 202.03: «las dimensiones máximas de los vehículos a emplear en la definición geométrica son las establecidas en el RNV»): L = longitud máxima − voladizo trasero máximo de 3,50 m, **C2 = 12,30 − 3,50 = 8,80 m** y **C3 = 13,20 − 3,50 = 9,70 m** (la L **mínima** de un camión de longitud máxima, con el voladizo máximo: uno igual de largo con menos voladizo tiene más L, y la respuesta lo avisa); `C2` y `C3` valen también como `vehiculo_diseno`; «Camión ≥3E» → B4-1; **C4 → B4-1** (10,95 m, más exigente que los 9,70 m de la envolvente); el SU-9 y el SU-12 del Green Book solo si se piden por su nombre; y, por **grupo del RNV** (D.S. 058-2003-MTC, Anexo IV, modificado por el D.S. 019-2018-MTC, que solo da la longitud máxima de cada grupo y no sus ejes; decisión del dueño del 30/11/2026), el **más exigente de la T202.01 en su grupo**: todo semirremolque del conteo (2S1/2S2, 2S3, 3S1/3S2, ≥3S3; 20,50 m, el T3S3 22,00 m) → **T2S1** (L 13,87 m), y todo camión con remolque (2T2, 2T3, 3T2, ≥3T3; 23,00 m) → **C2R1** (L 13,09 m), con aviso; en un conteo también el código `T3S3` (se suma con el 3S3); elegido a propósito como `vehiculo_diseno`, el T3S3 de la tabla, con un aviso de los 22,00 m del RNV. Cada tipo lleva `rnv` {grupo, longitud_max_m, referencia}. **`separaciones_por_tipo`** (json, solo con `trafico_por_tipo`): en un **articulado**, sus distancias entre grupos de ejes y del pivote al grupo trasero, `{"3S2": [5.6, 12.1]}` (L = √Σ separación², P6); en un **rígido**, su L en m (del parachoques delantero al eje trasero), `{"C2": 9.0}` (una lista en un rígido es `faltan`). Casan por el nombre del conteo o por su código («3S2» vale para «Semi Trayler 3S2»), mandan sobre la equivalencia (`l_origen` lo dice) y, si dan una L menor que la de la equivalencia, aviso. Un nombre combinado («2S1/2S2») toma el de mayor L. Los articulados con la L de P6. `propuesta_norma.proyecto.vehiculo_desde_trafico`: `imda`, `umbral_pct`, `umbral_vehiculos_dia`, `tipos` (cada uno con `porcentaje`, `llega_al_umbral`, `equivale_a`, `l_m`, `fuente`), `elegido`, `usado`, `motivo`, `criterio` y `avisos`. Con `vehiculo_diseno` manda el del usuario (`usado: false`) y se avisa si el tráfico da otro. Se reconocen también los encabezados del formato del MTC («Camión 2E», «Bus 3E», «Semi Trayler 2S2», «Trayler 3T3», «Camioneta Rural (Combi)», «Camionetas Pick Up», «2S1/2S2»...). Los tipos que equivalen al mismo vehículo se **suman** antes del umbral (Micro + B2). Conteo no válido o umbral fuera de (0, 100]: `faltan` sin llamar a Civil 3D; si ningún tipo con equivalencia llega al umbral, o si **un tipo sin equivalencia llega al umbral** (podría ser el vehículo de diseño), `faltan` de `vehiculo_diseno`. Si sale VL (solo los ligeros llegan), aviso: la 202.01 dice que el normal es el comercial rígido. `SU-9` y `SU-12` valen también como `vehiculo_diseno`. Con `actualizar` y un `trafico_por_tipo` nuevo sin `vehiculo_diseno`, el vehículo sale del tráfico, no del guardado.
- **`longitud_vehiculo`** (m, opcional): L del vehículo; manda sobre la calculada; desde 1.25.0 un articulado sin ella usa √(Σ separación²) de la T202.01 (P6, opción c) y solo da `faltan` si la base no trae sus separaciones. `proyecto.l_origen` y la `nota_l` de cada curva lo dicen.
- Hasta **1000** ensanchamientos (límite del plugin; era 200).
- **Medido en Civil 3D 2027 (29/11/2026, eje de 80 km/h con espirales de 65 y 75 m, copia de prueba)**: el sobreancho pleno sale exacto (0,6252 m pedidos y medidos) y, en la curva simple, las transiciones quedan fuera del tramo pleno con su longitud. **En las curvas con espiral no**: el primer ensanchamiento de cada borde quedó con la transición de entrada en **0 m** (un salto en el SC − 40 m) y 35,59 m a la salida, y los demás con transiciones de ~35,6 m y el tramo pleno ~5,4 m antes del SC. **Causa y corrección (29/11/2026, `ejecutar_codigo` en copias)**: no depende de la espiral ni de ser el primero, sino de la **precisión**: el puente pide el SC redondeado a 4 decimales (3497,1586 o 727,9828) y el SC real cae 0,003 a 0,036 mm después. Si `AddWidening` empieza o acaba una fracción de milímetro **antes** de un límite de entidad del eje, Civil 3D deja la entrada en 0 m e ignora `Length` (empieza) o no crea la región (acaba); con el valor exacto, o a 1 mm, bien. Las curvas que salían bien tenían el redondeo por encima del límite. **Desde esta corrección el plugin lleva al límite exacto de la entidad (TS, SC, CS, ST, PC, PT) cada inicio, fin o arranque de transición que esté a menos de 0,5 mm (`BordesCalzada.ToleranciaLimiteEntidad`) y lo avisa** («N extremos de ensanchamiento ... se llevaron a ese límite exacto»). Comprobado en una copia: las 6 regiones de los dos bordes con transición lineal de 40,00 m, la primera también (3457,16–3497,16 y 687,98–727,98). Queda una diferencia sólo de medida: dentro de una espiral la rampa medida por `medicion` es de ~35,6 m y el pleno empieza ~5,4 m antes del SC aunque la región diga 40 m lineales, por eso esas curvas salen con `transicion: "otra"`; en la curva simple, `fuera`.

El puente amplía la herramienta del plugin con seis parámetros opcionales, **dentro de `args`**: `velocidad_diseno`
(km/h), `numero_carriles` (entero ≥ 1), `ancho_calzada` (m, en tangente), `vehiculo_diseno` (código de la T202.01, como
`VL` o `B2`, o su nombre; da L, la distancia del frente al eje trasero), `longitud_transicion` (m, por defecto 40) y,
desde la tarea 7.5, `reduccion_t30220` (boolean, por defecto `false`: reducir con el factor de la T302.20; P5). Con
**alguno** de ellos el puente atiende la llamada y calcula el sobreancho de cada curva con la DG-2018 (sección 302.09,
páginas impresas 159 a 162); sin ninguno, la reenvía al plugin tal cual. La ampliación se aplica cada vez que el puente
registra la herramienta, solo si el plugin publica `eje`, `desplazamiento`, `ensanchamientos` y `simular` y ninguno de
los seis; con ella `desplazamiento` deja de ser obligatorio (por defecto `ancho_calzada / 2`). Va en `AMPLIACIONES_NORMA` de `main.py` con la forma común
de la 1.20.0, herramienta → (módulo, manejador): el módulo publica `CAMPOS` (los seis parámetros) y
`PARAMETROS_OPCIONALES` (`desplazamiento`); `crear_alineamiento_desde_polilinea` y `aplicar_peralte` siguen igual. Código:
`PuenteMcp/norma_sobreancho.py` (funciones puras) y `_crear_bordes_con_norma` en `PuenteMcp/main.py`.

**Base** (`MEMORIA_FIRMA_DIR\normas\tablas\dg2018.sqlite`, versión 1.2, de la tarea 6.4): `vehiculos_diseno` (T202.01;
L = `l_frontal_eje_trasero_m`, que solo tienen los vehículos de una separación de ejes: VL, B2, B3-1 y B4-1; en los
articulados es NULL), `sobreancho_reduccion` (T302.20: `radio_m` y `factor_reduccion`, de 25 a 500 m, para calzadas de
7,20 m en tangente), las fórmulas F46 (Sa) y F47 (desarrollo) y las reglas R302.09.02-1 y R302.09.03-1 a -4.
`sobreancho_holguras` (T302.19) es solo informativa: la F46 no la usa.

**Orden** (si un paso falla, responde sin seguir):

1. Si la llamada trae `ensanchamientos`: error sin llamar a Civil 3D (con la norma los calcula el puente).
2. La base con `vehiculos_diseno` y `sobreancho_reduccion`; si no las tiene: «La base de la norma ... no tiene todavía
   las tablas del sobreancho ... las añadió la tarea 6.4 (base 1.2)», sin llamar a Civil 3D.
3. Datos del proyecto. Si falta alguno o no vale: `{"ok": false, "error": "Faltan datos del proyecto para calcular el
   sobreancho de la DG-2018: ... No se llamó a Civil 3D: ni copia, ni Deshacer, ni línea en mcp_log.jsonl.", "faltan":
   [{dato, motivo, valores_validos}], "ms_puente"}`. Para `vehiculo_diseno`, `valores_validos` son los códigos con L y
   el `motivo` los lista con su nombre y su L; un articulado (sin L) también responde `faltan` (P6). Un
   `reduccion_t30220` que no es true ni false (ni «sí»/«no») responde `faltan` con `valores_validos` `[true, false]`.
4. `listar_pis` del eje (su error sale tal cual) y sus unidades: si no son `Meters`, error sin llamar a
   `crear_bordes_calzada`.
5. Sobreancho por curva circular (las espirales y otros tipos, aviso y sin sobreancho), con los criterios de abajo.
6. Llamada al plugin con `desplazamiento`, `ensanchamientos` (texto JSON) y el resto de `args` tal cual, `simular`
   incluido. La escritura es la del plugin (comprobación previa, copia, una entrada de Deshacer, antes/después medido,
   `mcp_log.jsonl`). Se llama aunque ninguna curva necesite sobreancho: los bordes se crean igual.

**Criterios** (302.09; en las decisiones P4, P6, P7 y P8 se usa la opción recomendada y la respuesta la marca
`a_confirmar`; la P5 la **decidió el dueño el 20/11/2026: opción F**, con dos puntos que Jose debe confirmar):

- **Fórmula** (F46): Sa = n (R − √(R² − L²)) + V / (10 √R), con n = `numero_carriles`, R el radio de la curva, L la del
  vehículo y V = `velocidad_diseno`. El segundo término «lo evalúa el diseñador» (R302.09.03-1): se incluye siempre
  (P4). **Sin redondear**. Si R ≤ L, aviso y sin sobreancho. Control de la base: n = 2, R = 60, L = 10,55, V = 40 →
  2,386.
- **Factor de reducción de la T302.20** («para anchos de calzada en tangente de 7.20 m»), **P5, opción F** (decidida
  por el dueño el 20/11/2026; hasta entonces, opción A: el factor se aplicaba por defecto, solo con el radio exacto de
  la tabla):
  - **Por defecto** se aplica **Sa entero**, sin factor, en cualquier calzada y velocidad (si Sa < 0,40 m, nada: P7).
  - **Reducción solo si se pide**, con `reduccion_t30220: true`, y solo con `ancho_calzada` 7,20 y V ≤ 80 km/h (80
    incluido): Sa reducido = Sa × factor. Radio entre dos filas de la tabla: el factor **mayor** de las dos filas
    vecinas, sin interpolar; por encima de la última fila (500 m), el último factor (0,05); por debajo de la primera
    (25 m), el de la primera. El reducido **no baja de 0,40 m** mientras Sa ≥ 0,40 m (`piso_0_40: true`). La fila de
    450 m se usa tal como está (0,08); las de 400 y 450 m llevan la nota de posible errata (0,07 y 0,08).
  - Con la reducción pedida y V > 80 km/h u otra calzada: **no se reduce**, se aplica Sa entero y un aviso dice por qué
    («Pediste reduccion_t30220, pero ...»). Con V > 80 «el valor del sobreancho será calculado para cada caso»
    (R302.09.03-4): fórmula sin factor y aviso.
  - La respuesta da siempre Sa **sin** factor y, cuando la tabla vale (7,20 m y V ≤ 80), el factor y Sa **con** factor
    (aunque no se pida, para comparar), y cuál se aplicó (`reduccion_aplicada`).
  - **A confirmar por Jose**: (a) que la reducción sea opcional y no automática en las calzadas de 7,20 m; (b) que, con
    reducción, el piso sea 0,40 m.
- **Mínimo** (R302.09.03-2): «Se considera apropiado un valor mínimo de 0.40 m de sobreancho para justificar su
  adopción»: si Sa < 0,40 m, no se aplica y se avisa; no se sube a 0,40 (P7).
- **Velocidad** fuera de 30 a 80 km/h (rango de la figura 302.18B): fórmula y aviso.
- **Dónde**: solo en el borde **interior** (R302.09.03-3; giro a la izquierda → borde izquierdo), sobreancho pleno del PC
  al PT y un desarrollo lineal (F47) de 40 m («Normalmente la longitud para desarrollar el sobreancho será de 40 m»)
  que termina en el PC y empieza en el PT, o `longitud_transicion`, no la transición del peralte (F48; P8); recortado,
  con aviso, si no cabe entre el inicio o el fin del eje y la curva. Si las zonas de dos curvas del mismo borde se tocan
  (contando los desarrollos), se unen en una con el mayor sobreancho y aviso.
- Casos de control de la 6.4 (B2, n = 2, sin factor): 30 km/h y R = 25 → 5,27 m; R = 30 → 4,38 m; 40 km/h y R = 60 →
  2,39 m; 60 km/h y R = 400 → 0,58 m; R = 700 → 0,39 m (no se aplica). Están en `tests/test_norma_sobreancho.py`.
- Valores de control de la opción F (B2, n = 2, calzada 7,20 m; sin / con `reduccion_t30220`, en m): 30 km/h, R 25:
  5,27 / 4,53 (× 0,86); R 30: 4,38 / 3,64 (× 0,83); 60 km/h, R 125: 1,43 / 0,77; R 150: 1,23 / 0,58; R 200: 0,98 /
  0,40; R 400: 0,58 / 0,40; R 500: 0,49 / 0,40; R 600: 0,43 / 0,40; 80 km/h, R 600: 0,51 / 0,40; R 700: 0,46 / 0,40;
  30 km/h, R 500: 0 / 0 (Sa < 0,40). Además, el sobreancho aplicado no sube al crecer el radio (barrido a 30, 50, 60
  y 80 km/h). Están en `tests/test_norma_sobreancho.py` (con solo las filas de la tabla que necesitan) y
  `casos_norma_reales.py` los repite contra la base real.
  Con la base real, `casos_norma_reales.py` compara además la F46 del código con `formulas.expresion_python`, el
  umbral de 0,40 m con `reglas.valor_num` de la R302.09.03-2 y las referencias de `norma_sobreancho.REFERENCIAS_USADAS`.

**Respuesta**: la del plugin tal cual más `propuesta_norma`: `norma`, `seccion`, `referencia`, `formula`,
`formula_referencia`, `criterio`, `proyecto` (`velocidad_diseno`, `numero_carriles`, `ancho_calzada`,
`vehiculo_diseno`, `vehiculo_nombre`, `l_m`, `referencia_vehiculo`, `reduccion_t30220`), `desplazamiento` y `desplazamiento_origen`
(`ancho_calzada / 2` o `usuario`, con aviso si no es la mitad del ancho), `longitud_transicion` y su origen,
`ensanchamientos` (los enviados al plugin), `pendiente_de_decision` (P4 a P8: `id`, `tema`, `referencia`,
`opcion_usada`, `a_confirmar`: `true` en P4, P6, P7 y P8; en P5 `false`, con `opcion: "F"`, `decidida: "por el dueño el
20/11/2026"` y `puntos_a_confirmar`, los puntos a y b, cada uno con `a_confirmar: true`), `nota_redondeo`, `avisos`,
`lecturas` (`listar_pis`: id_log) y `curvas`: por curva `pi`, `radio`, `giro`, `borde`, `progresiva_pc`, `progresiva_pt`,
`datos` (n, R, L, V), `termino_geometrico`, `termino_velocidad`, `sobreancho_sin_factor`, `factor_reduccion` (`valor`,
`texto_pdf`, `radio_tabla`, `como` —fila exacta, entre dos filas o fuera de la tabla—, `referencia`, `producto` = Sa ×
factor sin piso y, si usa la fila de 400 o 450 m, `nota`) o `null` (la tabla no vale: `nota_factor` dice por qué),
`sobreancho_con_factor` (Sa × factor, con el piso de 0,40 m si Sa ≥ 0,40), `reduccion_aplicada`, `piso_0_40`,
`sobreancho` (el que se usa), `se_aplica`, `manda` (la F46 y, si se aplicó, el factor de la T302.20), `nota_factor`
(sin reducción pedida, lo que daría con ella), `motivo` (si no se aplica) y `ensanchamiento` (el enviado, con `pis` si se
unió con otra curva).

Ejemplo (herramienta MCP; argumentos dentro de `args`):

```json
{"args": {"eje": "Eje 1", "simular": true, "velocidad_diseno": 60, "numero_carriles": 2, "ancho_calzada": 7.2,
          "vehiculo_diseno": "B2", "pedido": "crea los bordes del Eje 1 con el sobreancho de la norma"}}
```

Con la reducción de la T302.20 (solo si el usuario la pide; tarea 7.5):

```json
{"args": {"eje": "Eje 1", "simular": true, "velocidad_diseno": 60, "numero_carriles": 2, "ancho_calzada": 7.2,
          "vehiculo_diseno": "B2", "reduccion_t30220": true,
          "pedido": "crea los bordes del Eje 1 con el sobreancho de la norma reducido con la T302.20"}}
```

Por `curl.exe`, al puente (no hace falta abrir sesión: el puente usa `streamable-http` sin estado y responde JSON; la
respuesta de la herramienta llega como texto JSON en `result.content[0].text`):

```powershell
$m = "http://127.0.0.1:8001/mcp"
curl.exe -X POST $m -H "Content-Type: application/json" -H "Accept: application/json, text/event-stream" -d '{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"crear_bordes_calzada","arguments":{"args":{"eje":"Eje 1","simular":true,"velocidad_diseno":60,"numero_carriles":2,"ancho_calzada":7.2,"vehiculo_diseno":"B2","reduccion_t30220":true}}}}'
```

### `interseccion` con la norma (puente, desde 1.29.0)

Con `vehiculo_diseno` (VL, VP o VA de la 502.08.01, o un código de la T202.01: rígido → VP, articulado → VA), o
`trafico_por_tipo` (el de mayor L entre los que llegan a `umbral_pct`, como en `crear_bordes_calzada`), o cualquier otro
dato del proyecto, el puente (`PuenteMcp/norma_interseccion.py`, base `dg2018.sqlite` versión 1.4):

1. valida los datos; si falta alguno, responde `faltan` **sin llamar a Civil 3D**;
2. llama a `interseccion` `accion=proponer` (lectura) para las esquinas y su ángulo de giro;
3. elige el radio de cada esquina: con giro hasta 15 km/h (sin `velocidad_giro`; R502.05-1) la **Tabla 502.02** por
   vehículo y ángulo (filas de 25, 45, 60, 75, 90, 105, 120, 135, 150 y 180°), **sin interpolar**: a menos de 1° de una
   fila, esa fila; entre dos, la del **ángulo mayor** (el giro más cerrado, la más exigente, como dice el plan), siempre
   con aviso; si sus tres centros no caben (2α ≥ Δ), la otra curva de la fila y, si tampoco, la fila de ángulo menor;
   `tipo_acuerdo` (simple o tres_centros; por defecto la simple si la fila la da). Con `velocidad_giro` > 15 km/h, la
   **Tabla 502.04** (`peralte_giro` 0 u 8 %; la fila de esa velocidad o la siguiente mayor), con el aviso de que es de
   intersecciones canalizadas y la 1.29.0 no crea la isla. Después lee otra vez con esos radios: con el giro real entre
   los ejes en las conexiones (ejes curvos) vuelve a elegir y, si cambia alguna fila, lee una tercera vez. La tolerancia
   de 1° y la fila mayor son criterios de la orquestadora, **a confirmar por el dueño**; `solo_esquinas` limita las
   esquinas;
4. con `velocidad_diseno` (y `velocidad_secundaria`, si no, la misma con aviso), la Dp de la **Tabla 205.01** (fila de
   V o la siguiente) para el triángulo de visibilidad de cada esquina (R502.03.02-1);
5. con las dos rasantes, la comprobación de **502.12**: diferencia entre la pendiente de la secundaria y la del carril
   prolongado de la principal, frente a 4 % (`control: pare`, R502.12-1) o 0,5 % (`ceda`, R502.12-2); sin `control`,
   los dos límites;
6. avisos: los radios de la 502.02 valen «siempre que se consideren carriles de deceleración» (la 1.29.0 no los crea);
   con la principal o la secundaria 30 km/h o más por encima del giro, curvas de enlace (R502.07-1) con el A de la
   **Tabla 502.05** (fila de la velocidad del giro o la siguiente; por encima de la última, la última; la 1.29.0 no crea
   clotoides); 502.12 sin veredicto si la principal tiene peralte en el cruce;
7. vuelve a llamar al plugin con `esquinas`, `dp_principal`, `dp_secundaria` y `parametros_norma`: `proponer` (otra
   lectura) o `crear` (la única escritura). `radio` y `esquinas` no se aceptan con la norma; `listar` no la usa.

La respuesta es la del plugin más `propuesta_norma`: `proyecto` (clase, origen, vehículo, velocidades, control), `dp`,
`esquinas` (por esquina: tabla, fila usada, `probadas` con su tangente y si caben, `criterio`, `texto` y avisos),
`curvas_de_enlace`, `pendientes_502_12` (con `resultado` y referencia), `avisos`, `referencias` y `lecturas`
(`id_log` de la lectura). Cada llamada al plugin deja su línea en `mcp_log.jsonl`.

### `comparar_con_ortofoto`: el eje contra el asfalto de la ortofoto (puente, desde 1.25.0)

Herramienta del puente (argumentos directos, no dentro de `args`; solo lee). Parámetros: `modo`* (`verificar` o
`trazar`), `alineamiento`*, `carpeta`* (la del mosaico: JPG, PNG o TIF con su archivo de mundo `.jgw`/`.pgw`/`.tfw`; el
ECW necesita GDAL y no se lee), `desde` y `hasta` (por defecto el eje entero, con `listar_alineamientos`), `paso` (10 m),
`media_calzada` (para `verificar`: si los bordes del diseño caen dentro), `semiancho` (7), `ancho_mediana` (4),
`ancho_min` (5,8), `ancho_max` (7,7) y `tolerancia` (0,5 m, Douglas-Peucker de `trazar`). Por cada progresiva llama dos
veces a `pk_a_punto` (desplazamiento 0 y 1: el punto y la normal) y mide en la imagen (`PuenteMcp/ortofoto.py`): franja
de ±`semiancho` m, mediana del gris en `ancho_mediana` m a lo largo del eje, el gradiente más fuerte a cada lado y dos
iteraciones centrando la franja; descarta los anchos fuera de rango. `verificar` devuelve `filas` (por pk: `borde_izq`,
`borde_der`, `centro`, `ancho`, `valido`, `motivo`, `diseno_dentro`) y `resumen` (desviación media y máxima del centro,
anchos, `diseno_fuera_del_asfalto`). `trazar` devuelve `vertices` y `radios_por_pi` (el radio que mejor ajusta los centros
de cada curva, mínimos cuadrados) para `crear_alineamiento_desde_polilinea`, y `avisos`. Precisión de obra: ±0,2–0,4 m.
Necesita Pillow (dependencia del puente desde 1.25.0); si falta, el resto del puente funciona.

### `optimizar_geometria`: la rasante y el eje que mueven menos tierra (puente, desde 1.28.0)

Herramienta del puente (argumentos directos, no dentro de `args`; **solo lee** el dibujo: no crea nada, ni copia, ni
Deshacer). Optimiza el **movimiento de tierras** (decisión del dueño del 30/11/2026): corte + relleno + `peso_balance` ×
\|corte − relleno\| (y, en planta, `costo_por_metro` × longitud y el desvío de la ruta), en **m³ equivalentes**, con una
sección simplificada: plataforma de `ancho_plataforma` m (10) y taludes `talud_corte` (1, H:V) y `talud_relleno` (1,5),
por áreas medias. Es una **estimación** para comparar alternativas; los volúmenes definitivos, con `calcular_volumenes`.
Los valores por defecto usados salen en `supuestos`.

**La norma es una restricción blanda** (decisión del dueño del 30/11/2026: «no siempre se cumplirá, pero que se trate
de cumplir lo más posible; habrá casos en que se sacrifique no cumplir en algunas partes por un beneficio económico
considerable»). Cada búsqueda se corre dos veces: con la norma **dura** (cada incumplimiento pesa 10⁹ m³: sale la mejor
que cumple todo lo que se puede cumplir, `alternativas.cumple`, con `cumple_todo`) y con la norma **blanda** (cada
incumplimiento cuesta `peso_incumplimiento` × el costo de la que cumple, 0,05 por defecto, × (1 + 4 × el exceso
relativo); se admiten la pendiente excepcional y hasta un 2 % más, y hasta la mitad de la K). La blanda solo se ofrece
(`alternativas.con_incumplimientos`) si añade incumplimientos que la que cumple no tiene y **ahorra al menos
`ahorro_minimo_pct` %** (15 por defecto) del costo; `comparacion` dice el ahorro y `incumplimientos_nuevos`, cada uno con
su comprobación, valor, exigido y referencia. **El agente no la aplica sin la confirmación del usuario.** Si la blanda
cuesta menos sin incumplimientos nuevos, pasa a ser la que cumple (`nota_busqueda`). La visibilidad de adelantamiento
(T205.05) es un **% de la carretera entera**: nunca es una restricción dura. Se mide en cada sentido solo en las estaciones que tienen Da por delante (la media de los dos); la T205.05 vale «en un tramo de carretera de longitud **superior a 5 km**» y dice «se procurará»: en un tramo de 5 km o menos (o más corto que Da) la fila es «Aviso» (indicativa) y no guía la búsqueda; en uno más largo pesa como castigo blando. Donde la pendiente pasa del 6 %, Da es la de V + 10 km/h (205.03). También la **Tabla 205.04**, longitud máxima sin visibilidad de adelantar (2000 m Primera, 2500 m Segunda Clase y Tercera Clase pavimentada, que lleva las reglas de Segunda por 101.05; «se debe tratar»): fila propia y castigo blando; un tramo visible solo corta la cuenta si mide al menos Da. **Si cumplir es imposible** con los controles y la altura máxima, `cumple` es la que **menos** incumple (`inevitables: true` y un aviso), no un error. Cada sacrificio tiene que compensar: la alternativa con incumplimientos se ofrece si ahorra al menos `ahorro_minimo_pct` en total **y** `peso_incumplimiento` (5 %) por cada incumplimiento nuevo; un incumplimiento es el mismo si es de la misma comprobación, a menos de 100 m y no más de un 10 % del exigido peor. Si la búsqueda blanda no terminó a tiempo, `comparacion.motivo` y `avisos` lo dicen. En **Tercera Clase** la búsqueda conoce también los tramos de más del 10 %, la pendiente media en 2000 m y los descansos.

Qué se comprueba (la verificación de cada alternativa es la de `verificar_norma`: `norma.verificar_rasante` y
`verificar_alineamiento`, con sus filas en `tabla_norma`): pendiente máxima (T303.01, con la rebaja por altitud y la
excepcional), longitud de curva vertical con la **visibilidad de parada** (T303.02/T303.03 o F26 a F31 con la Dp de la
T205.01), curva vertical obligatoria, pendiente mínima (aviso), tramos de Tercera Clase, lomo quebrado; en planta, radio
mínimo (T302.02/T302.04), radio sin transición (T302.11), tangentes mínima y máxima (T302.01, T304.08), deflexión sin
curva, longitud mínima de curva y relación de radios; y la **visibilidad de adelantamiento** en alzado: % de la longitud
con Da (T205.03) en los dos sentidos frente al mínimo de la T205.05 por orografía, con las alturas de 205.03: ojo del
conductor 1,07 m y vehículo contrario 1,30 m. La visibilidad **en planta** (parada y
adelantamiento en curvas horizontales) solo con `despeje_lateral_m` (flecha M = R (1 − cos(D / 2R)) frente al despeje);
sin él va a `no_comprobado`. La visibilidad **de parada en curvas horizontales** no se calcula nunca y siempre va a `no_comprobado`. Las autopistas no llevan adelantamiento.

**Modo `rasante`**: `alineamiento`* (el eje), `desde`/`hasta` (por defecto el eje entero), `paso` (20 m),
`cota_inicio`/`cota_fin` (sin ellas, el terreno ±0,5 m), `controles` (json: `[{"pk": 420, "cota_min": 101.5}]`,
`[{"pk": 610, "cota": 98, "tolerancia": 0.2}]`; la búsqueda los trata como obligatorios, una cota exacta a ±5 mm, y tras el afinado repara los interiores que falten; si la rasante final aún no respetara uno, sale como «No cumple» de «Cota pedida por el usuario» (o «Empalme con el terreno» para el ±0,5 m por defecto del inicio y el final), nunca en silencio), `pendiente_maxima` (%, para usar otra que la de la
norma, con aviso), `altura_max_m` (25: corte o relleno máximo que se busca). Lee `listar_pis` (unidades y tabla de PI) y
`cota_superficie` con `alineamiento` (las progresivas equiespaciadas). Etapa 1, **programación dinámica** sobre
progresivas (Δ ≈ `paso`, ajustado para que la K más exigente deje cambiar la pendiente un nivel) y cotas (dz = Δ² / (100
K), entre 0,02 y 0,10 m): el estado es (cota, pendiente de llegada), la pendiente cambia como mucho Δ / K (en %) por
estación (convexa al bajar, cóncava al subir) y no pasa de la máxima; cada estación suma su movimiento de tierras y cada
cambio de pendiente un poco, para que salgan pocos PVI; se guardan los `haz` mejores estados (500, 1500 o 4000 según
`esfuerzo`); el balance se ajusta probando tres pesos de corte y relleno. Los PVI salen del cruce de las tangentes.
Etapa 2, **evolución diferencial** de las cotas (±3 m) y progresivas de los PVI con la rasante exacta (parábolas
simétricas de longitud K × A, la que cabe si no). Devuelve en cada alternativa `pvis` y `crear_rasante`
(`{alineamiento, pvis}`: falta solo el `nombre`), `movimiento_tierras` {corte_m3, relleno_m3, balance_m3, costo},
`pendiente_max_pct`, `altura_max_corte_m`, `altura_max_relleno_m`, `incumplimientos`, `resumen_norma`, `no_comprobado` y
`tabla_norma`; y `tramo`, `limites_norma`, `controles`.

**Modo `planta`**: **una** guía: `puntos_paso` (json, [[x, y], ...], dos o más: el **camino de menor costo** sobre la
malla del terreno entre cada par, Dijkstra con 16 vecinos, que castiga la pendiente del terreno por encima de 0,85 × la
máxima, como una línea de ceros; los intermedios son de paso obligado a menos de `tolerancia_paso_m`, 5), `ruta` (json:
la ruta que traza el usuario, una vía existente o una línea de ceros) o `ruta_alineamiento` (un eje del dibujo con esa
ruta; se lee con `cota_superficie` cada `paso`). Con ruta, el eje se mantiene cerca: el desvío se mide de la ruta al **eje con sus curvas**; su máximo no debe pasar de
`desvio_max_m` (30; si pasa, incumplimiento «Desvío máximo de la ruta del usuario») y `peso_guia` (1 m³ eq. por m de desvío medio y m de eje) entra en el costo (`costo_partes`); cada PI se puede mover hasta 3 × `desvio_max_m`. Los puntos de paso intermedios se comprueban contra el eje final («Distancia al punto de paso obligado» si quedan a más de `tolerancia_paso_m`).
`paso_malla` (por defecto el que deja 40000 nodos), `corredor_m` (margen de la malla: con puntos de paso, el mayor de
200 m y 0,3 × la longitud; con ruta, `desvio_max_m` + 60), `costo_por_metro` (0,5 × `ancho_plataforma`),
`despeje_lateral_m`. Lee `extension_superficie` (unidades: tiene que ser `Meters`; y la extensión),
`cota_superficie` con `malla` y, por candidato, con `puntos`. Etapa 1: la guía se simplifica a PI con
**Douglas-Peucker** a 2, 3 o 4 tolerancias (según `esfuerzo`), cada tramo entre puntos de paso por separado. Etapa 2:
**evolución diferencial** de las coordenadas de los PI con un costo rápido (movimiento de una rasante que sigue el
terreno sin pasar de la pendiente máxima, longitud, desvío y los radios que no caben con la tangente mínima). Cada
candidato, con sus radios de `norma_alineamiento.proponer` (los de `crear_alineamiento_desde_polilinea` con
`velocidad_diseno`), su terreno exacto y su rasante optimizada (esfuerzo rápido); se ordenan por costo total. Devuelve
en cada alternativa `vertices`, `radios_por_pi`, `longitud_m`, `numero_pi`, `desvio_medio_m`, `desvio_max_real_m`, `costo_partes`,
`movimiento_tierras`, `pvis`, `incumplimientos` (planta y rasante), `resumen_norma_planta`, `resumen_norma_rasante`,
`requiere_confirmacion` (los PI bajo la norma), `crear_alineamiento_desde_polilinea` ({vertices, radios_por_pi,
radio}) y `crear_rasante` ({pvis}); y `malla`, `candidatos_evaluados`.

Comunes: `esfuerzo` (`rapido`, `normal`, `alto`), `semilla` (1: el mismo resultado con los mismos datos),
`tiempo_max_s` (120), `peso_incumplimiento`, `ahorro_minimo_pct`, `pedido`. Errores: modo no válido, sin superficie,
sin guía o con dos, dibujo que no está en metros, eje que sale de la superficie, ninguna rasante que respete los
controles con `altura_max_m`, tablas sin pendiente máxima (pasa `pendiente_maxima`). Lógica en
`PuenteMcp/optimizacion.py` (costos, límites, visibilidad, evolución diferencial, comparación),
`optimizacion_rasante.py`, `optimizacion_planta.py` y `optimizacion_herramienta.py` (las lecturas).

```powershell
$m = "http://127.0.0.1:8001/mcp"
curl.exe -X POST $m -H "Content-Type: application/json" -H "Accept: application/json, text/event-stream" -d '{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"optimizar_geometria","arguments":{"modo":"rasante","superficie":"Terreno","alineamiento":"Eje 1","velocidad_diseno":60,"clasificacion":"Carretera de segunda clase","orografia":"Ondulado","ubicacion":"rural","controles":[{"pk":400,"cota_min":101.5}]}}}'
curl.exe -X POST $m -H "Content-Type: application/json" -H "Accept: application/json, text/event-stream" -d '{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"optimizar_geometria","arguments":{"modo":"planta","superficie":"Terreno","ruta":[[1000,2000],[1300,2050],[1600,2300]],"desvio_max_m":20,"velocidad_diseno":60,"clasificacion":"Carretera de segunda clase","orografia":"Ondulado","ubicacion":"rural","esfuerzo":"rapido"}}}'
curl.exe -X POST $m -H "Content-Type: application/json" -H "Accept: application/json, text/event-stream" -d '{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"cota_superficie","arguments":{"args":{"superficie":"Terreno","malla":"{\"xmin\":1000,\"ymin\":2000,\"xmax\":1100,\"ymax\":2050,\"paso\":10}"}}}}'
```

### `exportar_dataset` (script del puente, desde 1.6.0)

Convierte los `mcp_log.jsonl` en un dataset de pares `pedido → herramientas`. Solo toma las llamadas **aprobadas**
(líneas `aprobacion` con `aprobado=true`, enlazadas por `id_log`; si una llamada tiene varias aprobaciones manda la
última), agrupa las llamadas aprobadas consecutivas con el mismo `pedido` en un solo par (las que no tienen `pedido`
van cada una en su par) y escribe `pares.jsonl`, una línea JSON por par:

```json
{"pedido":"lista las superficies","herramientas":[{"nombre":"listar_superficies","args":{}}],"resultado":{"ok":true,"resumen":"1 llamada correcta"},"fecha":"2026-10-31","version":"1.6.0"}
```

`herramientas` va en el orden del log y sin repetir `pedido` dentro de `args`; `resultado.ok` es false si alguna
llamada del par falló y `resumen` lleva el primer error recortado; `fecha` es la de la primera llamada y `version` la
del plugin que la registró. **Anonimiza** antes de escribir, en todos los textos del par: rutas de Windows, UNC y
Linux → `<ruta>`; nombres de archivo `.dwg` → `<dibujo>`; cada nombre de la lista de prohibidos (sin distinguir
mayúsculas) → `<proyecto>`.

```powershell
cd PuenteMcp
uv run --frozen python exportar_dataset.py --logs C:\Proyectos\dibujos_prueba
uv run --frozen python exportar_dataset.py --logs C:\Proyectos\dibujos_prueba\prueba\mcp_log.jsonl --salida C:\Proyectos\pares.jsonl --prohibidos C:\Proyectos\PROHIBIDOS.txt
python -m exportar_dataset --logs C:\Proyectos\dibujos_prueba
```

`--logs` es un archivo `mcp_log.jsonl` o una carpeta (busca `mcp_log.jsonl` de forma recursiva). `--salida` por
defecto es `%MEMORIA_FIRMA_DIR%\dataset\pares.jsonl` (se crea la carpeta; **se sobrescribe** el archivo) y
`--prohibidos` por defecto `%MEMORIA_FIRMA_DIR%\casos\PROHIBIDOS.txt` si existe (una entrada por línea; `#` comenta).
Sin `--salida` y sin la variable responde `Error: ...` y código 2; sin lista de prohibidos avisa y sigue (solo rutas y
`.dwg`). Respuesta esperada:

```
exportar_dataset: 9 líneas de 1 archivo(s) mcp_log.jsonl, 3 llamadas aprobadas, 2 pares → C:\Proyectos\memoria-firma\dataset\pares.jsonl
```
 Respuesta esperada (recortada) para `"rasante con PVI"` con el catálogo real:

```
buscar_api "rasante con PVI" → 0 recetas, 2 entradas del glosario, 8 del catálogo (límite 10). Memoria: C:\Proyectos\memoria-firma
Consulta ampliada con el glosario: Profile, CreateByLayout, ProfileType, FG, CreateStaticFGFromProfile, ProfilePVI, RawStation, Station, Elevation, PVIs

GLOSARIO (2, de glosario.yaml):
- rasante (coincide por "rasante", paso 5; sinónimos: perfil de diseño, subrasante, ...)
    Autodesk.Civil.DatabaseServices.Profile.CreateByLayout [confirmado]
    ...
CATÁLOGO (8; primero los nombres exactos de la consulta, luego los conceptos del glosario y después el índice de texto):
- método Autodesk.Civil.DatabaseServices.Profile.CreateByLayout → ObjectId [estático]
    firma: CreateByLayout(System.String profileName, Autodesk.Civil.ApplicationServices.CivilDocument document, ...)
    parámetros: profileName: String, document: CivilDocument, alignmentName: String, ...
- clase Autodesk.Civil.DatabaseServices.ProfilePVI (base: CivilWrapper<AeccDbVAlignment>)
```

## Miembros de la API en Civil 3D 2027 (.NET 10) y Reflexión

En la versión 1.2.1, todos los miembros verificados contra `AeccDbMgd.dll` y `acdbmgd.dll` de Civil 3D 2027 se llaman
de forma **directa y tipada**. La utilidad interna `herramientas-dev/InspectC3D` (.NET 10 con `MetadataLoadContext`)
permite auditar los metadatos de las DLLs sin requerir la ejecución de AutoCAD. Esa comprobación dice que el miembro
**existe**; que además **funciona** lo dice la validación en Civil 3D: el estado de cada miembro (`existe en la DLL`,
`ejecutado en Civil 3D 2027`, `por verificar`, `no existe`) está en `herramientas-dev/miembros_por_verificar_civil3d.md`
y se actualiza con el informe de cada `VALIDACION_*.md`.

`Api.cs` (reflexión) se mantiene exclusivamente como mecanismo de tolerancia en puntos donde la API pública no
expone una propiedad directa (por ejemplo, identificación del catálogo/componente de un `Subassembly`, o deducción
de lado en `AssemblyGroup`).

### Miembros verificados tipados en Civil 3D 2027

| Tipo / Elemento | Miembro en Civil 3D 2027 | Modo de llamada | Notas |
|---|---|---|---|
| `SubassemblyTargetInfo` | `AssemblyGroupName`, `SubassemblyName`, `LogicalName` | Tipado | Identificación por grupo + nombre recorriendo `Assembly.Groups → GetSubassemblyIds()` con desempate por `LogicalName`. |
| `SubassemblyTargetInfo` | `TargetIds`, `UseSameSideTarget`, `TargetToOption` | Tipado | Propiedades tipadas con getter y setter directo. |
| `CorridorSurface` | `AddLinkCode(codigo, rotura)`, `AddFeatureLineCode(codigo)` | Tipado | Sustituye a `AddPointCode` inexistente. `tipo=punto` se admite como alias. |
| `CorridorSurface` | `LinkCodes()`, `PointCodes()`, `FeatureLineCodes()` | Tipado | Métodos tipados directos para lectura de códigos. |
| `CorridorSurfaceBoundaryCollection` | `AddCorridorExtentsBoundary(nombre)`, `Add(nombre, polylineId)` | Tipado | Adición de contornos tipada; lectura con `BoundaryNames()`. |
| `BaselineRegion` | `AppliedAssemblySetting.FrequencyAlongTangents`, etc. | Tipado | Frecuencias anidadas en `AppliedAssemblySetting`. |
| `BaselineRegion` | `AdditionalStations()`, `AddStation(pk, desc)`, `Split(pk)` | Tipado | Métodos tipados directos de estación y división. |
| `TinSurface` / `Surface` | `IsOutOfDate`, `Rebuild()`, `PasteSurface(id)` | Tipado | Métodos y propiedades tipadas directas. |
| `TinSurface` | `BreaklinesDefinition.AddStandardBreaklines(...)` | Tipado | Adición tipada de líneas de rotura. |
| `Intersection` | `IntersectionRoads[i].CenterlineAlignmentId`, `Location`, `CorridorId`, `GradeRuleType` | Tipado | Acceso directo a propiedades de intersección. |
| `Assembly` | `Type.ToString()` | Tipado | Propiedad tipada `AssemblyType Type`. |
| `ProfilePVI` | `RawStation` | Tipado | Sustituye a `Station` (obsoleto CS0618 en 2027). |

## Pruebas rápidas desde PowerShell (con Civil 3D abierto)

```powershell
$t = Get-Content "$env:LOCALAPPDATA\ArbaMcp\token" -Raw
curl.exe -H "X-Arba-Token: $t" http://127.0.0.1:8765/tools
curl.exe -X POST http://127.0.0.1:8765/execute -H "X-Arba-Token: $t" -H "Content-Type: application/json" -d "{\"tool\":\"ping\"}"
curl.exe -X POST http://127.0.0.1:8765/execute -H "X-Arba-Token: $t" -H "Content-Type: application/json" -d "{\"tool\":\"listar_corredores\"}"
curl.exe -X POST http://127.0.0.1:8765/execute -H "X-Arba-Token: $t" -H "Content-Type: application/json" -d "{\"tool\":\"listar_regiones\",\"args\":{\"corredor\":\"Corredor 1\"}}"
# ronda E (tarea 7.3): sección aplicada del corredor en la progresiva 300 (subensamblajes, parámetros, puntos, pendientes por tramo y Crown → ETW por carril)
curl.exe -X POST http://127.0.0.1:8765/execute -H "X-Arba-Token: $t" -H "Content-Type: application/json" -d "{\"tool\":\"seccion_corredor\",\"args\":{\"corredor\":\"Corredor 1\",\"progresiva\":300}}"
curl.exe -X POST http://127.0.0.1:8765/execute -H "X-Arba-Token: $t" -H "Content-Type: application/json" -d "{\"tool\":\"listar_pvis\",\"args\":{\"alineamiento\":\"Eje principal\",\"perfil\":\"Rasante\"}}"
# 1.20.0: peralte de un eje (curvas de peralte, progresivas críticas con pendientes por segmento y los nombres de los enumerados)
curl.exe -X POST http://127.0.0.1:8765/execute -H "X-Arba-Token: $t" -H "Content-Type: application/json" -d "{\"tool\":\"listar_peralte\",\"args\":{\"alineamiento\":\"Eje 1\"}}"
# 1.15.0: tabla de PI de un eje (una fila por PI con progresiva, coordenadas, deflexión, radio, longitud de curva, PC y PT)
curl.exe -X POST http://127.0.0.1:8765/execute -H "X-Arba-Token: $t" -H "Content-Type: application/json" -d "{\"tool\":\"listar_pis\",\"args\":{\"alineamiento\":\"Eje 1\",\"pedido\":\"Dame la tabla de PI del eje con radio, longitud de curva y progresiva\"}}"
curl.exe -X POST http://127.0.0.1:8765/execute -H "X-Arba-Token: $t" -H "Content-Type: application/json" -d "{\"tool\":\"ejecutar_comando\",\"args\":{\"comando\":\"REGEN\"}}"
# 1.10.1: los dos espacios finales cierran la polilínea (un espacio equivale a Enter); responde "terminado"
curl.exe -X POST http://127.0.0.1:8765/execute -H "X-Arba-Token: $t" -H "Content-Type: application/json" -d "{\"tool\":\"ejecutar_comando\",\"args\":{\"comando\":\"_.PLINE 1000,2000 1300,2000 1300,2300 1600,2300  \",\"timeout_s\":20}}"
```

Sin token responde 401 (salvo `GET /ping`); con cabecera `Origin`, 403; `POST` sin `Content-Type: application/json`, 415.

## Pruebas

| Qué | Dónde | Cómo | Necesita Civil 3D |
|---|---|---|---|
| Núcleo del plugin (autorización, argumentos, verificación, copias, cola, lotes, reflexión; desde 1.16.0 la lista blanca, la compilación, el tiempo límite y la ejecución aislada de `ejecutar_codigo`, con una biblioteca falsa de Autodesk) | `ArbaMcp.Pruebas` (xUnit) | `dotnet test ArbaMcp.Pruebas` | No |
| Puente (registro dinámico, timeouts, 401, JSON, `ms_puente`, `/ping`, retiradas; desde 1.5.0 `buscar_api` con un catálogo y un glosario de ejemplo, nunca los reales; desde 1.6.0 `id_log` y `exportar_dataset` con registros de ejemplo con rutas y obras falsas) | `PuenteMcp/tests` (pytest) | `cd PuenteMcp; uv run --frozen pytest -q` (o `.venv\Scripts\python -m pytest`) | No (servidor falso) |
| Compilación del plugin contra sustitutos de la API | `herramientas-dev/CompilarSinCivil` | `dotnet build herramientas-dev/CompilarSinCivil` | No (solo nombres y tipos) |
| Humo en el programa real | `ArbaMcp/pruebas/probar_servidor.py` | sin argumentos (seguridad, `ejecutar_comando`, "Civil 3D ocupado"); `--dwg RUTA.dwg` (lectura, `simular`, copia nueva o reutilizada, `mcp_log.jsonl`, `deshacer_objetivos`; desde 1.3.2 la suite base sabe que `GET /ping` es público y que la copia puede reutilizarse; desde 1.3.3 la prueba 6 usa `deshacer_objetivos` y nunca una superficie de corredor); `--fase 13` (lo nuevo de 1.3.x: `/ping` sin token, 401 agrupados, `ms_espera`, `ms_puente`, lotes, `deshacer_objetivos` sobre el lote, `_.UNDO 1` sobre las frecuencias, `copia.reutilizada`, rechazo de la superficie del propio corredor); `--fase todo` | Sí |
| Validación documentada | `herramientas-dev/VALIDACION_122.md`, `VALIDACION_13.md` | prompts para el agente local, con informe OK/FALLO | Sí |

La integración continua (`.github/workflows/pruebas.yml`) ejecuta las tres primeras en cada PR y push a `main`. El
plugin `ArbaMcp` no se compila en CI porque referencia las DLL de una instalación local de Civil 3D 2027.

## Añadir herramientas desde otro plugin de la pestaña ARBA

Cualquier plugin que referencie `ArbaMcp.dll` **y** `ArbaMcp.Nucleo.dll` puede registrar sus propias herramientas
desde su `Initialize` (desde 1.3.0 `ContextoEjecucion` vive en `ArbaMcp.Nucleo`; `ArbaMcp.Parametro` se mantiene como
alias de `ArbaMcp.Nucleo.Parametro`; los tipos válidos son `string`, `number`, `boolean` y `json`):

```csharp
ArbaMcp.Herramientas.Registrar(new ArbaMcp.Herramienta
{
    Nombre = "mi_herramienta",
    Descripcion = "...",
    Parametros = { new ArbaMcp.Parametro { name = "x", type = "number", description = "...", required = true } },
    Ejecutar = args => new { resultado = 1 },  // se ejecuta en el hilo principal, en el contexto de comando del dibujo activo
    // Contexto = ArbaMcp.Nucleo.ContextoEjecucion.Inmediato   // solo si no toca el dibujo y debe responder aunque Civil 3D esté ocupado
});
```

El puente las verá en `GET /tools` sin cambios en Python.
