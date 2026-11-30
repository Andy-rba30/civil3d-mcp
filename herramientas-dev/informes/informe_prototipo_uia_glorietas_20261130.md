# Prototipo de UI Automation para las glorietas de Vehicle Tracking (1.26, 30/11/2026)

Tarea `tarea/10-uia-glorietas`, plan en `herramientas-dev/PENDIENTES_PROXIMA_VERSION.md` §9.2 y receta en
`docs/receta_glorietas.md`. Pregunta: **¿se pueden leer y manejar los cuadros de diálogo de Vehicle Tracking 2027 con
UI Automation de Windows, sin capturas de pantalla ni puntero?**

**Dibujo:** copia nueva de un dibujo de prueba genérico (`dibujos_prueba\PRUEBA_1221.dwg` → `PRUEBA_126_uia.dwg`),
abierta como otro documento con `abrir_dibujo`. Se prepararon dos ejes en T (`Eje G1` de (1800, 2000) a (2200, 2000) y
`Eje G2` de (2000, 2000) a (2000, 2200), con `crear_alineamiento_desde_polilinea` y `vertices`) y una línea por brazo
en la capa `GLORIETA_BRAZOS` hacia el centro (2000, 2000). No se probó nada en un dibujo de obra; al terminar la copia se
cerró sin guardar. Plugin 1.25.0 (`8b5fb75`). Herramienta: `herramientas-dev/InspectorUia` (ver su `LEEME.md`).

## Veredicto

**Sí funciona.** Los cuadros de Vehicle Tracking son diálogos clásicos de Windows (`#32770`, controles `Button`,
`Edit`, `ComboBox`, `SysTreeView32`) y UI Automation los publica enteros: nombre, número de control (AutomationId, fijo
entre aperturas), valor y patrones. Sin puntero y sin poner Civil 3D delante se creó una glorieta de 3 brazos
(`ROUNDABOUTCREATE`), se le añadió un cuarto (`ROUNDABOUTADDAPPROACH`) y se cambiaron los «Niveles e inclinación» del
anillo y de un brazo (`ROUNDABOUTEDIT`), verificado después con el MCP. El prototipo (`InspectorUia glorieta`) hizo
después una glorieta de 3 brazos con los niveles del anillo y de dos brazos desde un JSON, de punta a punta, en 22,5 s
y con la verificación correcta.

Con dos condiciones:
1. **Desde .NET 10 (o .NET Framework compilado), no desde PowerShell 5.1.** En PowerShell los mismos controles salen
   como `Pane` sin patrones (no carga los proveedores de Win32 de UI Automation; registrarlos a mano dio
   `NullReferenceException`). En .NET 10 con WPF salen como `Button [Invoke]`, `Edit [Value]`, `ComboBox [Selection]`,
   `CheckBox [Toggle]`, `TreeItem [ExpandCollapse, SelectionItem]`.
2. **La línea de comandos no se escribe con UI Automation.** Se lee (comando, petición e historial), pero escribir en
   su cuadro cambia solo el texto visible: AutoCAD no lo recibe y el Enter repitió el comando anterior. La entrada va
   **toda en la cola de `ejecutar_comando`**, detrás del nombre del comando (centro, punto de la línea de cada brazo y
   un Enter final): Vehicle Tracking toma cada entrada al cerrarse el cuadro anterior. Enviar caracteres `WM_CHAR` a
   la vista del dibujo también funciona, pero falló de forma intermitente en el primer brazo; la cola no falló.

## Qué se puede y qué no se puede automatizar

| Paso de la receta | Cómo | Resultado |
|---|---|---|
| Lanzar el comando | `ejecutar_comando` con el **nombre global** `AECCROUNDABOUTCREATE` (`ADDAPPROACH`, `EDIT`) | Sí. Con `ROUNDABOUTCREATE` el plugin no reconoce el final (el evento trae `AECCROUNDABOUTCREATE`): espera todo `timeout_s` y manda dos ESC (pasó a los 900 s) |
| Centro de la glorieta | En la cola: `AECCROUNDABOUTCREATE\n2000,2000\n` | Sí: la petición «Seleccione la ubicación del centro» lo toma después de los cuadros |
| Norma (Generic → Single Lane Roundabout) | «Explorador de normas de rotonda»: `TreeItem` Expand + Select, «Continuar» (2073) | Sí |
| Mensaje «¿norma por defecto?» (solo la primera vez) | Diálogo «Civil 3D», botón «No» (7) | Sí. Se contestó «No» para no cambiar la configuración del usuario |
| Nombre, diámetro inscrito, isla, delantal, carriles | «Detalles de la nueva rotonda»: `Edit` 1027, 3112, 2721, 2724; `ComboBox` 2919 | Sí. **Dependen entre sí**: el último que se escribe manda (ICD 40 después de isla 20 → isla 19,0; isla 20 después de ICD 40 → ICD 41,0) |
| Superficie existente y final | `ComboBox` 2651 y 2648 (lista de superficies del dibujo) | Visible y elegible; no probado al aceptar |
| Elegir la línea de cada brazo | En la cola, `x,y⏎` por brazo, para la petición «Seleccione la línea que define el eje de la nueva vía de acceso» | Sí. **El punto que se da es el punto de unión con la vía**: el eje central del brazo empieza ahí (`Alineación central … Oeste` en (1900, 2000), 80 m). **El punto debe caer solo en la línea**: en (1900, 2000), marca de PK 0+100 de `Eje G1`, Civil 3D respondió «No se puede usar la entidad seleccionada para definir un ramal de acceso»; en (1910, 2000), bien |
| Nombre y anchos del brazo | «Ramal nuevo»: `Edit` 3181, 3323 (entrada), 3570 (salida); carriles 1124/1105; separador 2786–2791 | Sí |
| Terminar los brazos | Un Enter vacío al final de la cola | Sí; el comando termina y `ejecutar_comando` responde `terminado` |
| Añadir un brazo | `AECCROUNDABOUTADDAPPROACH`: «Seleccione una rotonda» y la línea (un punto del anillo y otro de la línea), «Ramal nuevo» | Sí (brazo Sur, con sus 10 ejes; los puntos se dieron con `WM_CHAR`) |
| Abrir propiedades | `AECCROUNDABOUTEDIT\n<punto del círculo inscrito>\n`, **con la selección vacía** (`(sssetfirst nil nil)` antes) | Sí; título «Propiedades de la rotonda   `<nombre>`». Sin vaciar la selección, la glorieta recién creada sigue seleccionada, el comando no pide objeto y el punto sobrante cae en «Comando:» (ver «Avisos») |
| Páginas de propiedades | `TreeItem` del árbol 32766: General, Isla central/{Dimensiones, Líneas de carriles, Niveles e inclinación}, `<brazo> (<brazo>)`/{Acceso, Entrada, Salida, Niveles e inclinación, Isla separadora, …}, Obra lineal… | Sí; cada página es un `#32770` hijo con sus controles |
| Niveles del anillo | `ComboBox` 3563 («Elevación definida por el usuario»), cota en el centro 3535, «Plano inclinado» 3527, peralte total 3536, «Pendiente hacia el punto más bajo en ICD» 3526, dirección WCB 3537 | Sí. La dirección solo se activa al desmarcar 3526 |
| Niveles de un brazo | 3563 («Elevación e inclinación definidas por el usuario»), cota 3557, inclinación 3552, arco de transición 3691 y radio 3686 | Sí; aplicado, el perfil «Niveles ajustados» del brazo empieza en la cota pedida (99,5) |
| Aplicar y cerrar | «Aplicar» 12321 (se desactiva al terminar), «Cerrar» 2 | Sí |
| Obra lineal | Página «Obra lineal»: casillas 3528–3536 (crear/actualizar ejes, perfiles, obra lineal, superficie superior) y «Reconstruir ahora» 3533 | Visible y con patrones; no se pulsó |
| Deshacer | `_.UNDO 1` | Una entrada por comando: deshizo toda la edición (el perfil volvió a cota 0) y la glorieta siguió en el dibujo; un segundo `_.UNDO 1` quitó la glorieta con sus 33 ejes |
| Borrar una glorieta | `entdel` (solo en la copia) | Vehicle Tracking pregunta «¿Desea eliminar las subentidades (alineaciones vinculadas, perfiles, etc.) controladas por esta entidad?» (Sí 6 / No 7); mientras el cuadro está abierto, la llamada al plugin no vuelve |

No hizo falta el puntero en ningún paso. Lo que no se cubrió: los cuadros de «...» (estilos, superficies, norma) y los
análisis (ruta de barrido, ARCADY, visibilidad), `ROUNDABOUTREMOVEAPPROACH`, y la «Obra lineal» al pulsarla.

## Pruebas (volcados del árbol, recortados)

Con `InspectorUia arbol` (en .NET 10). En PowerShell 5.1 el mismo «Explorador de normas» salía así:

```text
Window 'Explorador de normas de rotonda    (Dim.: m, grad, s, km/h)' class='#32770' [Window,Transform]
  Pane 'Cerrar' id='1502' class='Button' []
  Pane 'Tree1' id='3440' class='SysTreeView32' []
  Pane 'Continuar' id='2073' class='Button' []
```

y en .NET 10:

```text
Window 'Explorador de normas de rotonda    (Dim.: m, grad, s, km/h)' class='#32770' [Window,Transform]
  Button 'Cerrar' id='1502' [Invoke]
  Tree 'Tree1' id='3440' class='SysTreeView32' [Selection]
    Tree '' id='2' class='SysTreeView32' [Selection]
      TreeItem 'Generic Roundabout Standard' [ExpandCollapse,SelectionItem]
        TreeItem 'Dual Lane Roundabout' [ExpandCollapse,SelectionItem]
        TreeItem 'Single Lane Roundabout' [ExpandCollapse,SelectionItem]
      TreeItem 'Grupo para <dibujo> (Actual)' [ExpandCollapse,SelectionItem]
  Button 'Continuar' id='2073' activo=False → True al elegir la norma [Invoke]
```

«Detalles de la nueva rotonda»:

```text
Edit 'Rotonda 1' id='1027' [Value,Text] valor='Rotonda 1'                     ← nombre
CheckBox 'Calcular niveles' id='3394' [Toggle] marcado=On
Edit id='1095' valor='Single Lane Roundabout'  Button '...' id='636'            ← norma usada
Edit id='3112' valor='36.0'   (mín 3113 = 28.0, máx 3114 = 36.0)               ← diámetro inscrito (ICD)
Edit id='2721' valor='16.0'   (mín 3064 = 4.0, máx 2722 = 32.0)                ← isla central
Edit id='2724' valor='1.0'    (mín 3066 = 0.0, máx 2727 = 20.0)                ← delantal
ComboBox id='2919' [Selection,ExpandCollapse] eleccion=[1]  (1, 2, 3, 4)        ← carriles de circulación
ComboBox id='3168' eleccion=[Light Colours for Dark Backgrounds]                ← estilo de dibujo
ComboBox id='2651' / '2648' eleccion=[(Sin definir)]  ((Sin definir), Terreno)  ← superficie existente / final
CheckBox 'Proyectar planta en la superficie final' id='3393' [Toggle]
Button 'Aceptar' id='1'  Button 'Cancelar' id='2'
```

«Ramal nuevo»:

```text
Edit 'Nombre' id='3181' valor='Brazo 1'
ComboBox 'Tomar elevación desde' id='3563' activo=False eleccion=[Superficie existente]
Edit 'Desfase de alineación' id='4024' valor='0.0'
Edit id='2786' valor='0.0'  (2790 / 2791 = 0.0 / 3.0)                            ← anchura del separador central
ComboBox 'Carriles' id='1124' (entrada)  id='1105' (salida)  eleccion=[1]
Edit id='3323' valor='3.5'  (3324 / 3325 = 2.0 / 4.0)                            ← anchura de carril de entrada
Edit id='3570' valor='3.5'  (3571 / 3572 = 2.0 / 4.0)                            ← anchura de carril de salida
Button 'Aceptar' id='1'
```

«Propiedades de la rotonda» → «Oeste (Oeste)» → «Niveles e inclinación»:

```text
Group 'Punto de unión'
ComboBox 'Tomar elevación e inclinación desde' id='3563' eleccion=[Superficie existente]
    ListItem 'Elevación e inclinación definidas por el usuario' [SelectionItem]
Edit 'Alzado' id='3557' activo=False → True con «definidas por el usuario»
Edit 'Inclinación (%)' id='3552'
CheckBox 'Utilizar arco de transición vertical' id='3691' [Toggle]
Edit 'Radio del arco de transición vertical' id='3686'
ComboBox 'Modo de transición del lado de la entrada' id='3947'   Edit 'Peralte del lado de entrada (%)' id='3555'
ComboBox 'Modo de transición del lado de la salida' id='3954'    Edit 'Peralte del lado de salida (%)' id='1112'
Button 'Aplicar' id='12321'  Button 'Cerrar' id='2'
```

Línea de comandos (`CommandLineControl`, WPF): `Text 'ROUNDABOUTCREATE'`, `Text 'Seleccione la línea que define el eje de
la nueva vía de acceso'` y un `Edit` (`local:AutoCompleteEdit_1`) con `Value` que acepta `SetValue`, pero AutoCAD no lo
lee.

## Resultado en el dibujo

- Glorieta «Rotonda UIA 2» (`VehicleTrackingJunction`, capa `JTN2`) con los brazos Oeste, Este y Norte y después Sur;
  Vehicle Tracking creó **10 ejes por brazo** (capa `JTN2ALIGNMENTS`), cada uno con su perfil «Niveles ajustados»
  (`JTN2ADJUSTEDPROFILES`), y bloques de señales (`JTN2SIGNS`). `listar_alineamientos` los ve.
- Anillo: cota 100,0 en el centro, plano inclinado 2 % hacia WCB 45°. Brazo Oeste: cota 99,5, inclinación 1,5 %, arco
  R 1220. `listar_pvis` del perfil «Alineación central Rotonda UIA 2 Oeste Niveles ajustados»: PK 0 → 99,5; PK 80 (en el
  anillo, (1980, 2000)) → 100,2818, con la pendiente bajando de 1,036 % a 0,919 % por el arco.
- `_.UNDO 1` después de `ROUNDABOUTEDIT`: el perfil volvió a cota 0 en todos los PVI y la glorieta siguió existiendo.
- La primera glorieta («Rotonda UIA», sin brazos) quedó fuera del centro pedido: fue el intento de dar el centro
  escribiendo en el cuadro de la línea de comandos con UI Automation (no llega a AutoCAD; el Enter tomó otro punto).

## Prototipo: glorieta de 3 brazos desde un JSON

`InspectorUia glorieta herramientas-dev\datos_prueba\glorieta_3_brazos.json` (orden `glorieta`, `Glorieta.cs`), en una
segunda copia nueva de `PRUEBA_1221.dwg` con los mismos ejes en T y una línea por brazo.

| Prueba | Resultado |
|---|---|
| `--simular` | `ok: true, simulado: true`, la lista de pasos, sin tocar nada |
| JSON con otro `dibujo` | Error sin tocar nada: «El dibujo activo es 'PRUEBA_126_uia.dwg' y el JSON pide 'otro.dwg': no se toca nada.» |
| JSON sin brazos, centro con un número, brazo repetido | Errores antes de llamar al plugin |
| Ejecución real (6.ª) | **`ok: true` en 22,5 s**: norma, «No» a la norma por defecto, detalles (nombre, delantal 1,5, ICD 40 → isla 19,0), 3 brazos con anchos de 3,6, `ROUNDABOUTEDIT` con el anillo (100, plano 2 % a WCB 45°) y los brazos Oeste (99,5, +1,5 %, R 1220) y Este (99,8, −0,5 %, R 1220), y verificación: los tres ejes «Alineación central Rotonda 3 brazos …» existen y la cota del perfil «Niveles ajustados» en el PK 0 es 99,5 y 99,8 |
| Deshacer | Primer `_.UNDO 1`: el perfil del brazo Oeste vuelve a 0 (deshace la edición); segundo: desaparecen los 33 ejes (deshace la creación) |

Lo que fue fallando por el camino y cómo quedó resuelto:
1. **Primer brazo con `WM_CHAR`** (ejecuciones 1 a 3): el punto tecleado no llegaba (no salía en el historial) y el
   comando terminaba sin brazos. Pasó con el inspector y no con un guion que enviaba los mismos caracteres; no se
   encontró la causa. Con **toda la entrada en la cola** de `ejecutar_comando` los tres brazos entraron a la primera
   (ejecuciones 4 a 6), así que el prototipo ya no teclea.
2. **Punto sobre una marca de PK** (ejecución 2): «No se puede usar la entidad seleccionada…». El prototipo ahora lo
   detecta en el historial y para con el motivo; con la cola, un rechazo haría que el punto siguiente se tomara para
   el brazo equivocado.
3. **`EXPORTTOAUTOCAD2000` que nadie pidió** (ejecuciones 4 y 5): tras `ROUNDABOUTEDIT` se abrió «Exportar nombre de
   dibujo» (`AECEXPORTTOAUTOCAD2000`). La glorieta recién creada seguía seleccionada, `ROUNDABOUTEDIT` no pidió objeto
   y el punto `2000,1980` quedó para «Comando:», donde el autocompletado de AutoCAD lo convirtió en el comando que
   contiene «2000». Con `(sssetfirst nil nil)` antes de editar, el comando pidió «Seleccione una rotonda» y no pasó
   más. El rescate del prototipo canceló el cuadro de exportación; no se exportó nada. El prototipo comprueba ahora,
   al terminar, que no quede ningún comando ni cuadro abierto.
4. Al terminar `ROUNDABOUTCREATE` el historial muestra siempre «; error: argumentos insuficientes» (también a mano):
   es de Vehicle Tracking y no impide nada.

## Avisos para el MCP

- **`ejecutar_comando` y los alias.** `ROUNDABOUTCREATE` se ejecuta como `AECCROUNDABOUTCREATE`, así que la espera del
  plugin (que compara el nombre enviado con `GlobalCommandName`) no ve el final: espera `timeout_s` entero y manda dos
  ESC, aunque el comando terminara antes. Usar los nombres `AECC…`; propuesta para la 1.26: reconocer también el nombre
  global (el plugin puede apuntar el `GlobalCommandName` de `CommandWillStart` justo después de enviar).
- **Mientras un cuadro de Vehicle Tracking está abierto, las demás llamadas al MCP esperan** («hay un cuadro de diálogo
  abierto») y caducan a los 30 s; las de solo lectura del contexto inmediato (`leer_variable`, `ping`,
  `leer_historial`) sí responden. Y todas actúan sobre el **dibujo activo**: otra sesión que trabaje a la vez lee o
  escribe en la copia de prueba. Durante la prueba otra sesión leyó corredores de la obra y recibió los de la copia.
- **La entrada que sobra en la cola es peligrosa.** Si un comando pide menos de lo que lleva la cola, lo que sobra cae
  en «Comando:» y el autocompletado de AutoCAD puede convertirlo en un comando cualquiera (`2000,1980` →
  `EXPORTTOAUTOCAD2000`). Hay que vaciar la selección antes de los comandos que la usan, comprobar al final que no
  quede nada en marcha y, en la herramienta real, preferir enviar cada entrada solo cuando se lee la petición que le
  corresponde (ver el esbozo).
- **Posible efecto en la sesión de Civil 3D (sin confirmar).** Después de estas pruebas, otra sesión vio que el MCP
  respondía «CivilException: Retrieve attribute failed» al leer o crear ensamblajes en el dibujo de obra, incluso con
  uno mínimo, y reinició Civil 3D. No se sabe la causa. Lo que estas pruebas dejaron en la sesión, fuera de la copia:
  el módulo «Descomposición objetos AEC» cargado por los dos `EXPORTTOAUTOCAD2000` no pedidos (cancelados), la norma
  de Vehicle Tracking copiada «to pool» y dos variables de sistema supervisadas cambiadas (no se miró cuáles). Hasta
  aclararlo: después de probar glorietas, reiniciar Civil 3D antes de seguir con corredores o ensamblajes.
- **No escribir nunca en el cuadro de la línea de comandos con UI Automation.** No llega a AutoCAD y el texto se queda
  en el cuadro; el prototipo lo vacía antes de empezar.
- **El servidor del plugin corta la respuesta HTTP a los 120 s** aunque `ejecutar_comando` siga esperando el comando;
  la respuesta real queda en `mcp_log.jsonl` cuando termina.

## Esbozo de la herramienta `glorieta` del MCP

**Dónde.** UI Automation es un cliente de ventanas: no debe correr dentro de `acad.exe` (el hilo principal está en el
bucle modal del cuadro y el plugin no puede esperar a sus propias ventanas sin riesgo de bloqueo). Propuesta:
- un programa aparte `GlorietaUia` (.NET 10, lo que hoy es la orden `glorieta` de `InspectorUia`), que el **puente**
  llama como llama a `ComprobarPkt` (`comprobar_pkt`), con un JSON de entrada y un JSON de salida;
- en el **plugin**, la corrección de `ejecutar_comando` con los nombres globales y, opcional, una herramienta pequeña
  `entrada_comando` (texto a un comando ya activo con `SendStringToExecute` por la cola `Inmediato`, la misma que hoy
  envía los ESC). El prototipo funciona sin ella, con toda la entrada en la cola desde el principio; con ella cada
  entrada se enviaría solo al leer su petición, y no podría sobrar nada en la cola (aviso de la entrada que sobra).

**Acciones.** `crear` (centro, norma, diámetro/isla/delantal, brazos con punto de unión y anchos), `editar` (niveles del
anillo y de los brazos, anchos, isla separadora), `agregar_brazo`, `verificar_cotas` (lo que ya hace `listar_pvis` con
`comparar_con`) y, más adelante, `obra_lineal` (casillas de la página «Obra lineal» y «Reconstruir ahora»).

**Secuencia de `crear`.** Comprobaciones previas (dibujo pedido = dibujo activo, `CMDACTIVE` 0, ningún `#32770` abierto,
una línea por brazo que pase por su punto, sin otro objeto en ese punto, y se vea en pantalla; cuadro de la línea de
comandos vacío) → `ejecutar_comando AECCROUNDABOUTCREATE\n<centro>\n<punto brazo 1>\n…\n\n` (así lo hace el prototipo)
→ explorador (norma, Continuar) → «No» al mensaje de norma por defecto si sale → detalles (escribir y **releer**) → por
brazo, «Ramal nuevo» (o el rechazo «No se puede usar…» en el historial, que para todo), Aceptar → fin del comando →
`(sssetfirst nil nil)` → `editar` si hay niveles → comprobar que no quede ningún comando ni cuadro → verificación.

**Esperar a cada ventana.** Sondeo cada 200 ms de los `#32770` de `acad` por título (o un manejador
`WindowOpenedEvent` de UI Automation), con tiempo máximo por paso (20–30 s) y comprobación de la petición de la línea
de comandos antes de cada entrada («Seleccione la línea…»). Nunca esperar a ciegas.

**Errores.** Si un paso no llega: volcar los cuadros abiertos, cerrarlos con Cancelar/Cerrar, mandar ESC si sigue el
comando, y responder el error con el paso, la línea de comandos y la pista. Errores típicos: «No hay línea en el punto
del brazo» (no aparece «Ramal nuevo»), «Se abrieron las propiedades de otra glorieta», «El dibujo activo no es el
pedido», «La norma no está en el explorador» (lista de normas leída del árbol).

**`simular`, copia y Deshacer.** `simular=true`: solo comprobaciones previas y la lista de pasos (y, si se quiere, abrir
el cuadro y cancelarlo para leer los valores por defecto de la norma). Escritura real: copia de seguridad antes con el
mismo camino que `Escritura.cs` (una llamada del puente a `guardar_copia` o una herramienta del plugin que solo haga la
copia), **una entrada de Deshacer por comando de Vehicle Tracking** (crear y editar son dos; el puente lo dice en la
respuesta: «para quitarla, dos `_.UNDO 1`») y relectura con `listar_alineamientos`/`listar_pvis`. El registro en
`mcp_log.jsonl` lo dejan las llamadas al plugin que hace el programa. Antes de nada, el puente debe impedir otras
escrituras mientras dura (el MCP actúa sobre el dibujo activo).

**Si UI Automation fallara en otra instalación** (otro idioma de Vehicle Tracking, cuadros cambiados): los números de
control no dependen del idioma, pero los títulos sí; el programa busca por número y usa el título solo para reconocer
la ventana. Reserva: la skill «glorieta-vt» con el puntero solo en esos cuadros (§9.2, punto 2), que ya no hace falta
para lo probado.
