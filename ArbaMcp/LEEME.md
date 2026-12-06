# ArbaMcp: conector entre Civil 3D 2027 y un agente de IA

Plugin independiente de las herramientas de cálculo. Al cargarse en Civil 3D abre un servidor HTTP local en `http://127.0.0.1:8765/` (solo accesible desde tu máquina) y agrega el botón **Conexión IA** en la pestaña ARBA. Un puente MCP externo, en Python, traduce las herramientas del agente a peticiones a ese servidor, igual que el conector de Revit.

## Instalar

Con Civil 3D cerrado, en PowerShell dentro de esta carpeta:

```powershell
powershell -ExecutionPolicy Bypass -File .\instalar.ps1
```

Compila e instala el paquete en `%APPDATA%\Autodesk\ApplicationPlugins\ArbaMcp.bundle` (desde 1.3.0, dos DLL: `ArbaMcp.dll` y `ArbaMcp.Nucleo.dll`; desde 1.16.0 además `Contents\roslyn\`, el compilador de `ejecutar_codigo`, que viene de NuGet y nunca va junto a `ArbaMcp.dll`). Requiere Visual Studio 2026 con .NET 10 y Civil 3D 2027 en la ruta indicada en `C3DPath` del `.csproj`. Compilar desde Visual Studio también instala.

## Seguridad

El servidor solo acepta peticiones con la cabecera `X-Arba-Token` (salvo `GET /ping`, que desde 1.3.0 es público y solo devuelve `ok`, `servidor` y `version`, para que el puente sepa cuándo ha arrancado Civil 3D). El token se genera en cada arranque de Civil 3D y se guarda en `%LOCALAPPDATA%\ArbaMcp\token`, legible solo por tu usuario; el puente Python lo lee de ahí. Además rechaza peticiones con cabecera `Origin`, con `Host` distinto de 127.0.0.1 o localhost, y `POST` que no sean JSON. Los 401 se anotan en el historial una vez por ruta y minuto. Detalle en `CONTRATO.md`.

## Seguridad de escritura

Las herramientas que modifican el dibujo (`asignar_*`, `establecer_*`, `agregar_*`, `crear_*`, `regiones`, `reconstruir_*`, `superficie`, `guardar_*`) comparten estas reglas (`Escritura.cs`):

- **Antes de escribir** comprueban que no hay un comando activo (`CMDACTIVE`), que el dibujo no es de solo lectura y que el mismo archivo no está abierto dos veces; si algo falla, responden error sin tocar nada.
- **Copias**: antes de cada escritura real copian el `.dwg` **de disco** a `<carpeta del dwg>\backups\<nombre>_<fecha>_<herramienta>.dwg` en un hilo aparte (se espera justo antes de tocar el dibujo; se reutiliza si el archivo no cambió) y conservan las últimas 20. La copia refleja el último guardado en disco, no el estado en memoria; la respuesta lo dice (`copia.nota`, `copia.refleja_guardado_de`). Un dibujo sin guardar usa `SaveAs` en `%LOCALAPPDATA%\ArbaMcp\backups`. Si la copia falla no se escribe. `guardar_copia` hace una copia a mano (SaveAs, estado en memoria) con el sufijo que indiques.
- **Deshacer**: cada herramienta de escritura (también un lote) es una sola entrada `Executefunction` del menú Deshacer (validado en Civil 3D 2027, 28/09/2026); las lecturas y las simulaciones no dejan entrada. Desde 1.10.1 una escritura real se ensaya antes con `simular=true`: si el ensayo falla (nombre repetido, objeto o estilo que no existe...), responde el error sin abrir el contexto de comando, así que tampoco deja entrada (hasta 1.10.0 quedaba una `Executefunction` vacía) ni hace copia. `_.UNDO 1` revierte las frecuencias, pero **Civil 3D no deshace los cambios de objetivos**, ni siquiera los hechos desde Propiedades de corredor con Ctrl+Z (validado el 28/09/2026). Por eso, desde 1.3.3, cada escritura de objetivos guarda lo que había antes y devuelve un bloque `restaurar`, y **`deshacer_objetivos`** lo reaplica (comprobando que nadie cambió el objetivo después); validado en Civil 3D 2027 el 28/09/2026. El plugin también rechaza como objetivo una superficie generada por el mismo corredor, como hace Civil 3D.
- **Lotes**: `asignar_objetivos` y `establecer_frecuencias` aplican varias asignaciones o regiones en un solo contexto de comando, con una copia, una línea de log y una entrada de Deshacer; validan todo antes de tocar nada y devuelven `fallidos[]` sin abortar el lote. Antes de encadenar varias llamadas iguales, el agente debe usar el lote.
- **Log**: desde 1.6.0 **toda** llamada (lecturas incluidas) añade una línea JSON a `<carpeta del dwg>\mcp_log.jsonl` (tipo `llamada`: id, hora, herramienta, pedido, args, ok, ms, error, version); `leer_log` la devuelve. Todas las herramientas aceptan el parámetro opcional `pedido` (las palabras del usuario; solo se guarda, no cambia nada) y toda respuesta trae `id_log`, el id de su línea. Con `aprobar_resultado` (id_log, aprobado, comentario) el agente anota que el usuario dio por bueno un resultado (línea `aprobacion`), y el script `exportar_dataset` del puente convierte las llamadas aprobadas en un dataset anonimizado (ver `CONTRATO.md`). El historial del plugin se guarda además en `%LOCALAPPDATA%\ArbaMcp\historial.log`.
- **`simular`**: todas aceptan `simular=true` y entonces devuelven lo que harían (`antes`/`despues` previstos) sin tocar el dibujo.
- **Verificación**: después de escribir vuelven a leer el objeto y devuelven `antes`/`despues` con los campos que cambiaron; si el dibujo no refleja el cambio, responden error y no reintentan.
- **Límites**: ninguna herramienta borra ni recrea regiones, líneas base, ensamblajes ni superficies. `ejecutar_comando` es el último recurso y **ya no envuelve la orden en UNDO por defecto**: pásale `undo=true` si quieres un grupo de deshacer.

## Hilos y contextos de ejecución

Desde la versión 1.2.2 el servidor HTTP nunca llama a la API de AutoCAD: cada herramienta se lleva al hilo principal
por el Dispatcher de WPF esperando a que Civil 3D esté libre (sin comando activo ni cuadro de diálogo). Las de
escritura se ejecutan en el contexto de comando del dibujo activo (`ExecuteInCommandContextAsync`, una entrada de
Deshacer por herramienta); desde 1.3.0 las de solo lectura (y desde 1.3.1 también las simulaciones) corren en contexto
de aplicación con el dibujo bloqueado en modo lectura, para no llenar el menú Deshacer de entradas vacías. `ping`, `leer_historial`, `leer_log`,
`leer_variable` y `capturar_pantalla` responden siempre. Si Civil 3D se cierra con errores o traza en blanco con el
plugin cargado, sigue `ESTABILIDAD.md`.

## Comprobar

Abre Civil 3D y pulsa **Conexión IA** en la pestaña ARBA, o escribe `ARBAMCP`. Verás un aviso con el estado y el puerto. Desde PowerShell:

```powershell
$t = Get-Content "$env:LOCALAPPDATA\ArbaMcp\token" -Raw
curl.exe -H "X-Arba-Token: $t" http://127.0.0.1:8765/ping
curl.exe -H "X-Arba-Token: $t" http://127.0.0.1:8765/tools
curl.exe -X POST http://127.0.0.1:8765/execute -H "X-Arba-Token: $t" -H "Content-Type: application/json" -d "{\"tool\":\"listar_alineamientos\"}"
```

## Icono del botón

Copia el PNG de tu icono a `Recursos\ARBA_BTN_MCP.png` (32×32) y recompila. Ver `Recursos\LEEME.md`.

## Configurar

- `ARBA_MCP_PORT`: puerto (por defecto 8765).
- `ARBA_MCP=0`: desactiva el servidor.
- `ARBA_MCP_CODIGO=1` (desde 1.16.0): activa `ejecutar_codigo`, que viene **desactivada**. Es una variable de usuario de Windows y se lee al arrancar Civil 3D: `[Environment]::SetEnvironmentVariable('ARBA_MCP_CODIGO','1','User')` y reiniciar Civil 3D; para quitarla, `[Environment]::SetEnvironmentVariable('ARBA_MCP_CODIGO',$null,'User')` y reiniciar. Solo cuando el dueño lo pida.

## Herramientas

- Generales: `ping`, `listar_alineamientos`, `listar_perfiles`, `listar_pvis`, `listar_pis` (1.15.0; tabla de PI de un eje: progresiva, coordenadas, deflexión y, si hay curva, radio, longitud, PC y PT), `listar_peralte` (1.20.0; peralte de un eje: curvas de peralte y progresivas críticas con tipo, región y pendientes por segmento, y los nombres reales de los enumerados del peralte que acepta `aplicar_peralte`), `listar_superficies`, `abrir_dibujo`, `ejecutar_comando` (último recurso; espera a que el comando termine, con tiempo límite y `undo` opcional; desde 1.10.1 conserva los espacios finales, que equivalen a Enter y cierran órdenes interactivas como `_.PLINE`), `leer_historial`, `leer_log`, `aprobar_resultado` (1.6.0; anota en el log que el usuario aprobó una llamada, no toca el dibujo), `leer_variable`, `capturar_pantalla`.
- Ensamblajes (1.23.0): `listar_paleta_subensamblajes` (lectura: piezas de la paleta instalada con sus parámetros y valores por defecto), `leer_pkt` (lectura: piezas y parámetros de un .pkt de Subassembly Composer, que `crear_ensamblaje` inserta con `pkt`), `generar_pkt` (1.24.0; escribe un .pkt a partir de una descripción JSON, comprobando antes su estructura; no toca el dibujo; su geometría se comprueba con `comprobar_pkt` del puente), `crear_ensamblaje` (escritura: ensamblaje nuevo con piezas de la paleta, lados, enganches y parámetros; su simulación importa las piezas y aborta, con copia y una entrada en Deshacer) y `cambiar_parametros_subensamblaje` (escritura: parámetros de piezas de un ensamblaje existente; devuelve los corredores afectados). Desde 1.30.0, `crear_ensamblaje` con `accion=reemplazar_pieza` cambia una pieza por otra (de la paleta o de un PKT) en uno, varios o todos los ensamblajes, conservando lado, enganche y parámetros comunes.
- Lectura por API .NET: `listar_corredores`, `listar_regiones`, `listar_objetivos`, `listar_ensamblajes` (desde la ronda E, tarea 7.3, cada subensamblaje trae también `parametros_detalle`: clave interna, tipo, valor y, en los parámetros de lista, la opción actual y todas las opciones), `seccion_corredor` (ronda E, tarea 7.3; la sección aplicada del corredor en una progresiva: subensamblajes con clase, lado, parámetros aplicados y puntos, la pendiente de cada tramo y la de cada carril de Crown a ETW, en % y negativa si baja al alejarse del eje), `listar_intersecciones`, `listar_lineas_muestreo`, `estado_corredor` (desde 1.14.1 cada contorno trae `es_extension_corredor`; `usar_como_exterior`, con el mismo valor, es obsoleto), `punto_a_pk`, `pk_a_punto`, `cota_superficie` (desde 1.28.0 también muchos puntos en una lectura: `puntos`, `malla` o `alineamiento` con `paso`, hasta 250000), `extension_superficie` (extensión, centro y sistema de coordenadas, para georreferenciar Revit), `interseccion_ejes`, `listar_bordes_calzada` (1.21.0; los bordes de calzada de un eje, o el eje de un borde: desplazamiento nominal, lado, estilo, capa, las regiones de Civil 3D y cada borde **medido** a lo largo del eje, con las zonas ensanchadas y sus transiciones).
- Escritura por API .NET (todas con `simular`): `asignar_ensamblaje_region`, `asignar_objetivo`, `asignar_objetivos` (lote), `asignar_objetivos_superficie`, `deshacer_objetivos` (1.3.3), `regiones` (1.25.0; acciones sobre las regiones de un corredor: dividir, rango, renombrar, borrar, rehacer con un plan, estilo de códigos y verificar los objetivos contra la normal al eje, esta última solo lee; sustituye a `dividir_region` y `establecer_rango_region`), `establecer_frecuencia`, `establecer_frecuencias` (lote), `agregar_estacion_region`, `reconstruir_corredor`, `agregar_superficie_corredor`, `agregar_codigo_superficie_corredor`, `superficie` (1.25.0; acciones sobre superficies: crear una TIN vacía, pegar, líneas de rotura desde polilíneas 3D, líneas características o códigos de corredor, contornos exterior, de ocultar o de mostrar en una TIN y los de una superficie de corredor, y quitar un contorno; desde 1.30.0, añadir un DEM, reemplazar el archivo de datos sin recrear la superficie, elevar o bajar, leer, quitar o desactivar operaciones de la definición, y contornos con `vertices` y en superficies de volumen; sustituye a `pegar_superficie`, `agregar_linea_rotura_superficie` y `agregar_contorno_superficie_corredor`), `reconstruir_superficie`, `crear_superficie_tin` (1.7.0; superficie TIN nueva desde un grupo de puntos o un archivo de puntos), `crear_alineamiento_desde_polilinea` (1.8.0; eje nuevo desde una polilínea 2D de tangentes con una curva por PI, desde 1.30.0 también con clotoides de entrada y salida; desde 1.19.0, con `velocidad_diseno` y los datos del proyecto, el **puente** propone el radio mínimo de la DG-2018 en cada PI y adjunta la verificación de `verificar_norma`), `crear_perfil_terreno_y_vista` (1.9.0; perfil de terreno de un eje sobre una superficie y su vista de perfil, en una sola entrada de Deshacer; desde 1.14.1, sin `punto_insercion`, la vista va a la derecha del eje y de sus vistas de perfil, no de todo el dibujo), `crear_rasante` (1.10.0; rasante o perfil de diseño FG desde una lista de PVI con curvas verticales), `crear_corredor` (1.11.0; corredor nuevo con eje, rasante y ensamblaje existentes, frecuencia, objetivos de superficie de los taludes y reconstrucción, en una sola entrada de Deshacer; devuelve `estado_corredor` y `restaurar`; desde 1.14.1 pone el corredor en la capa de corredores de la configuración del dibujo, o avisa si no la encuentra), `crear_superficies_corredor` (1.12.0; superficies Top y Datum de un corredor existente, como líneas de rotura, con corrección de voladizo y contorno de la extensión del corredor, y reconstrucción, en una sola entrada de Deshacer; devuelve los nombres y `estado_corredor`), `crear_secciones` (1.13.0; grupo de líneas de muestreo cada X m con anchos izquierdo y derecho, fuentes muestreadas y una vista de sección por línea en cuadrícula de N filas por columna, en una sola entrada de Deshacer; desde 1.14.1, sin `punto_insercion`, las vistas van a la derecha del eje y de sus vistas de perfil y de sección; desde 1.14.2, si algún nombre de línea ya existe en el dibujo, las líneas del grupo llevan delante el nombre del grupo, porque Civil 3D no deja repetirlos), `calcular_volumenes` (1.14.0; superficie de volumen TIN entre el terreno y la Datum del corredor con los factores de esponjamiento y compactación, y corte, relleno y neto, en una sola entrada de Deshacer; con la tabla por progresivas calculada leyendo las secciones de un grupo de líneas de muestreo; desde 1.14.2 encuentra la sección de la Datum, que Civil 3D nombra `<corredor> <superficie>`, y devuelve `identificacion_secciones`; desde 1.14.3 comprueba los puntos de las secciones con el ancho de la línea y las cotas de las superficies, y devuelve `puntos_secciones`), `aplicar_peralte` (1.20.0; pone el peralte en las curvas circulares de un eje **sin peralte** con los valores pedidos: por curva, una curva de peralte de usuario con sus progresivas críticas y pendientes por segmento; si el eje ya tiene peralte responde error sin tocar nada; con `velocidad_diseno` lo calcula el puente con la DG-2018), `editar_alineamiento` (1.25.0; prolongar, recortar, unir, borrar, renombrar y reemplazar un eje, este último con sus rasantes reproyectadas y, desde 1.30.0, con clotoides), `editar_rasante` (1.25.0; añadir, quitar o mover un PVI, cambiar una curva, reemplazar la lista, reproyectar en otro eje y renombrar, creando otra rasante con la lista nueva: nunca edita los PVI en su sitio; desde 1.30.0, con `mismo_objeto`, reescribe el mismo perfil, también los de bordillo de retorno, y los objetivos siguen apuntando a él), `crear_bordes_calzada` (1.21.0; los dos bordes de calzada de un eje, alineamientos desplazados a media calzada, con sus ensanchamientos por tramo, en una sola entrada de Deshacer; los verifica midiéndolos a lo largo del eje; después se asignan al corredor con `asignar_objetivos` de tipo desplazamiento), `interseccion` (1.29.0; acciones proponer y listar, que solo leen, y crear: los acuerdos de esquina de una intersección a nivel como alineamientos conectados, con su perfil, en una sola entrada de Deshacer; con `vehiculo_diseno` el puente toma los radios de la Tabla 502.02 de la DG-2018), `polilinea` (1.30.0; crea una polilínea 2D o 3D desde una lista de vértices, o una 3D a lo largo de un eje con desplazamiento y la cota de una superficie, de la rasante más el peralte o una pendiente transversal, o constante; devuelve su handle para objetivos de corredor, roturas y contornos), `guardar_dibujo`, `guardar_copia`.
- Ejecución de código (1.16.0, **desactivada por defecto**, `ARBA_MCP_CODIGO=1`): `ejecutar_codigo` (compila un fragmento de C# con Roslyn y lo ejecuta en el hilo principal con el dibujo bloqueado; lista blanca revisada antes de compilar, sin red, procesos, archivos fuera de `%LOCALAPPDATA%\ArbaMcp\scripts`, reflexión, hilos ni comandos; `simular=true` por defecto, con copia de seguridad también al simular; desde 1.17.6, `solo_lectura=true` para los scripts que solo leen: dibujo bloqueado para lectura, sin copia y sin entrada en Deshacer, y no compila si usa algo que escribe; tiempo límite cooperativo de 60 s; lo que devuelve con `return` sale en `resultado`). Va después de las herramientas específicas y de las recetas y antes de `ejecutar_comando`.
- Redes de tuberías (1.27.0): `red_tuberias` (acciones `crear`, `agregar_tubo`, `agregar_estructura` y `crear_obras_desde_csv`, de escritura y con `simular`; `leer` y `listar_piezas`, de lectura). Pensada para modelar alcantarillas: tubos circulares o marcos rectangulares entre dos bocas con sus cotas de fondo, con estructuras nulas o cabezales; la medida tiene que estar en la lista de piezas de la red (no se inventa).
- LandXML (1.25.0): `landxml` (acción `importar`, por API, sin el cuadro de `LANDXMLIN`: alineamientos de rectas y curvas y, desde 1.30.0, con clotoides, y sus rasantes; acción `exportar`, desde 1.30.0 por API y sin cuadro (`metodo=api`, por defecto: ejes con rectas, arcos y clotoides y sus rasantes), o con `metodo=cuadro` por comando, la que era `exportar_landxml`). Exportación por comando (no hay API): `exportar_imx`.
- Del **puente**, no del plugin (desde 1.5.0): `buscar_api` (busca recetas, glosario y catálogo de la API en el repositorio privado `memoria-firma`; funciona con Civil 3D cerrado; desde 1.14.1, como comando escribe en UTF-8 aunque la consola sea cp1252; desde 1.17.0 muestra primero también las recetas de código), `guardar_receta` (1.17.0; guarda un script de `ejecutar_codigo` que funcionó como receta `.cs` + `.yaml` en `memoria-firma\recetas\`, solo con la aprobación explícita del dueño; sin ella devuelve la vista previa), `ejecutar_receta` (1.17.0; reutiliza una receta con `ejecutar_codigo`, `simular=true` por defecto, y suma `veces_usada` solo en una ejecución real correcta; desde 1.17.6 acepta `solo_lectura`, que también suma si sale bien) `optimizar_geometria` (1.28.0; propone la rasante de un eje, o el eje y su rasante desde puntos de paso o desde una ruta del usuario, que mueven menos tierra con la DG-2018 como restricción blanda: la alternativa que cumple y, si ahorra al menos un 15 %, otra con sus incumplimientos para que decida el usuario; solo lee) y `comparar_con_ortofoto` (1.25.0; mide en la ortofoto JPG con su `.jgw` los bordes del asfalto existente respecto a un eje, o propone el eje del asfalto como `vertices` y `radios_por_pi`; solo lee) y `verificar_norma` (1.18.0; verifica un eje o una rasante contra la norma DG-2018 con la base `normas\tablas\dg2018.sqlite` de `memoria-firma` y devuelve una tabla con cada curva, tangente, tramo y PVI, el valor exigido, Cumple / No cumple y la referencia de la norma; si falta un dato del proyecto lo pregunta sin leer el dibujo; solo lee); además amplía `crear_alineamiento_desde_polilinea` (1.19.0, radios de la norma) y `aplicar_peralte` (1.20.0, peralte de la norma) con `velocidad_diseno` y los datos del proyecto. Desde 1.21.0 el puente amplía además `crear_bordes_calzada`: con `velocidad_diseno`, `numero_carriles`, `ancho_calzada` y `vehiculo_diseno` calcula el sobreancho de cada curva con la DG-2018 (302.09) y lo pone en el borde interior (desde 1.28.0, con `trafico_por_tipo` elige el vehículo de diseño del conteo por tipo); ver *Herramientas del puente* en `CONTRATO.md`.
- Réplica de un diseño (1.30.0): `inventario_dibujo` (plugin, lectura: vuelca a un JSON los ejes con sus PI, peralte, bordes y perfiles, los ensamblajes, los corredores con sus regiones y objetivos, las superficies con su definición en orden y los volúmenes, las líneas de muestreo y las intersecciones) y `comparar_inventarios` (puente: compara el inventario de referencia con el de la réplica, con las tolerancias de la prueba de réplica, y da por tipo iguales, distintos, faltan y sobran).

El contrato completo, con parámetros, respuestas y ejemplos `curl`, está en `CONTRATO.md`. Otros plugins pueden registrar sus propias herramientas (ver el final de ese archivo).

## Estructura

```
Cinta.cs          Arranque del plugin, botón Conexión IA, comando ARBAMCP, pestaña ARBA compartida
Servidor.cs       HTTP mínimo en 127.0.0.1 (GET /ping sin token, GET /tools, POST /execute) e historial; el análisis y la autorización están en el núcleo
HiloPrincipal.cs  Lleva cada herramienta al hilo principal de AutoCAD, en su contexto (Documento, Aplicacion, Inmediato) y con Civil 3D libre; la política de cola está en el núcleo (Planificador)
ESTABILIDAD.md    Qué fallaba en los hilos, qué cambió en 1.2.2 y cómo comprobar en tu equipo si el plugin causaba cierres o trazados en blanco
Herramientas.cs   Registro, ayudantes y herramientas generales
Herramientas.Corredores.cs   Corredores, regiones, objetivos, ensamblajes, intersecciones, líneas de muestreo, lotes
Herramientas.Superficies.cs  Geometría de ejes, superficies, líneas de rotura, pegado, creación de superficies TIN (1.7.0) y exportación
Herramientas.Alineamientos.cs  Alineamientos: creación desde polilínea de tangentes con curvas por PI (1.8.0)
Herramientas.Alineamientos.Bordes.cs  Bordes de calzada: alineamientos desplazados con ensanchamientos, creación y lectura medida (1.21.0)
Herramientas.Alineamientos.Peralte.cs  Peralte del eje: listar_peralte y aplicar_peralte con valores explícitos (1.20.0)
Herramientas.Perfiles.cs     Perfiles: perfil de terreno y vista de perfil de un eje sobre una superficie (1.9.0)
Herramientas.Rasantes.cs     Rasantes: perfil de diseño (FG) desde una lista de PVI con curvas verticales (1.10.0)
Herramientas.Corredores.Crear.cs  Corredores: creación con línea base, región, frecuencia, objetivos de superficie y reconstrucción (1.11.0)
Herramientas.Corredores.Superficies.cs  Corredores: superficies Top y Datum con voladizo, contorno y reconstrucción (1.12.0)
Herramientas.Corredores.Seccion.cs  Corredores: seccion_corredor, la sección aplicada en una progresiva con sus pendientes (ronda E, tarea 7.3)
Herramientas.Ensamblajes.cs  Ensamblajes: paleta de subensamblajes, crear_ensamblaje y cambiar_parametros_subensamblaje (1.23.0)
Herramientas.Secciones.cs    Líneas de muestreo y vistas de sección: grupo, líneas cada X m, fuentes y vistas en cuadrícula (1.13.0)
Herramientas.Volumenes.cs    Volúmenes: superficie de volumen TIN terreno-Datum con factores y tabla por progresivas por áreas medias (1.14.0)
Herramientas.Inventario.cs   inventario_dibujo (1.30.0): inventario del dibujo en JSON para la prueba de réplica
Herramientas.Polilinea.cs    polilinea (1.30.0): polilíneas 2D/3D desde vértices o a lo largo de un eje con la cota de superficie, rasante + peralte o constante
Herramientas.Seguridad.cs    leer_log, aprobar_resultado, guardar_dibujo, guardar_copia
Herramientas.Codigo.cs       ejecutar_codigo (1.16.0): activación, compilación, ejecución en transacción propia, qué cambió, verificación
Fachada.cs        La F de los scripts de ejecutar_codigo: dibujo, transacción, búsquedas por nombre, mensajes, parámetros y archivos
Escritura.cs      Reglas de seguridad de escritura: comprobaciones, copia de disco en hilo aparte, mcp_log.jsonl, simular, antes/después; desde 1.7.0, CrearObjeto (camino común para crear objetos nuevos)
Restauraciones.cs Pila en memoria, por dibujo, de lo que había antes de cada escritura de objetivos, también la de crear_corredor (la usa deshacer_objetivos)
Bundle/           PackageContents.xml para la carga automática
instalar.ps1      Compila e instala las dos DLL (y, desde 1.16.0, Roslyn en Contents\roslyn)
CONTRATO.md       Contrato para escribir el puente MCP
Recursos/         Iconos de los botones
pruebas/          probar_servidor.py: seguridad, ejecutar_comando, "Civil 3D ocupado" y, con --dwg, lectura/escritura; --fase 13 para lo nuevo de 1.3.0

../ArbaMcp.Nucleo/     Biblioteca .NET 10 sin AutoCAD: Http y Autorizacion, Argumentos, Catalogo, Verificacion, Copias y CopiaSeguridad,
                       RegistroEscritura, Registro401, Lotes, Pendiente y Planificador, Api (reflexión); desde 1.16.0, Codigo* (lista
                       blanca, compilador con Roslyn, tiempo límite, ejecución aislada de ejecutar_codigo). Se prueba sin Civil 3D.
../ArbaMcp.Pruebas/    xUnit sobre el núcleo (dotnet test ArbaMcp.Pruebas)
../herramientas-dev/CompilarSinCivil/  Compila los .cs del plugin contra sustitutos de la API para cazar errores de nombres sin Civil 3D
```

## Pruebas

- Sin Civil 3D: `dotnet test ArbaMcp.Pruebas` (núcleo, xUnit), `cd PuenteMcp; uv run --frozen pytest -q` (puente, con un
  servidor falso) y `dotnet build herramientas-dev/CompilarSinCivil`. Las tres corren en la integración continua
  (`.github/workflows/pruebas.yml`); el plugin no se compila en CI porque necesita las DLL de Civil 3D.
- Con Civil 3D: `pruebas\probar_servidor.py` (ver README) y los prompts `herramientas-dev/VALIDACION_122.md` y
  `VALIDACION_13.md` para el agente local. Lo que cada miembro de la API tiene comprobado está en
  `herramientas-dev/miembros_por_verificar_civil3d.md`.

El puente Python está en la carpeta `PuenteMcp` del repositorio (escucha en `localhost:8001/mcp`; Antigravity se conecta ahí).
