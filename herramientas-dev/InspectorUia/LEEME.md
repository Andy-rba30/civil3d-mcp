# InspectorUia: UI Automation de las ventanas de Civil 3D (1.26)

Herramienta de desarrollo, **fuera del plugin y del puente**, para leer y manejar desde fuera los cuadros de diálogo de
Civil 3D con UI Automation de Windows (`System.Windows.Automation`), sin capturas de pantalla ni puntero. Se hizo para
las glorietas de Vehicle Tracking, que no tienen API (`ROUNDABOUTCREATE`, `ROUNDABOUTADDAPPROACH`, `ROUNDABOUTEDIT`).
El resultado de la prueba está en `herramientas-dev/informes/informe_prototipo_uia_glorietas_20261130.md`.

- No referencia ninguna DLL de Autodesk: habla con Civil 3D por UI Automation, por mensajes de Windows y por el
  servidor HTTP del plugin (`127.0.0.1:8765`, con el token de `%LOCALAPPDATA%\ArbaMcp\token`, que nunca imprime).
- Es **.NET 10 con WPF** a propósito: en PowerShell 5.1 los controles de Windows de los cuadros de Vehicle Tracking
  salen como `Pane` sin patrones (no carga los proveedores de Win32 de UI Automation) y no se pueden pulsar ni leer.
- No entra en la integración continua (un proyecto `net10.0-windows` con WPF no compila en Linux).

## Compilar

```powershell
dotnet build herramientas-dev\InspectorUia -c Release
$e = "herramientas-dev\InspectorUia\bin\Release\net10.0-windows\InspectorUia.exe"
```

## Órdenes

| Orden | Qué hace |
|---|---|
| `ventanas` | Ventanas de `acad.exe` y los diálogos abiertos (`#32770`), con su `hwnd` |
| `arbol <ventana> [prof] [archivo]` | Vuelca el árbol de controles: tipo, nombre, `id` (AutomationId = número de control), clase, si está activo, patrones (Invoke, Value, Toggle, SelectionItem…) y valor |
| `vigilar [segundos] [archivo]` | Vuelca cada ventana nueva de `acad` en cuanto aparece |
| `linea` | Lee la línea de comandos: el comando y lo que pide (solo lectura) |
| `historial [n]` | Últimas `n` líneas del historial de la línea de comandos (solo lectura) |
| `pulsar <ventana> <control>` | Pulsa un botón (Invoke) |
| `escribir <ventana> <control> <valor>` | Escribe en un campo (Value) y dice qué dejó el cuadro (algunos campos se recalculan) |
| `elegir <ventana> <control>` | Elige un elemento de una lista, un desplegable o un árbol (SelectionItem) |
| `expandir <ventana> <control>` | Expande una rama de un árbol |
| `marcar <ventana> <control> si\|no` | Marca o desmarca una casilla (Toggle) |
| `teclear <texto>` | Teclea en la línea de comandos (`\n` = Enter, `\e` = ESC). Para diagnóstico: falló de forma intermitente en el primer brazo de `ROUNDABOUTCREATE` |
| `glorieta <json> [--simular]` | Prototipo: glorieta de Vehicle Tracking desde un JSON (ver abajo) |

`<ventana>` es una parte del título (`"Ramal nuevo"`) o el `hwnd`. `<control>` es el `id` (`3181`), el nombre, o una
ruta con `/` que expande las ramas intermedias de un árbol (`"Oeste (Oeste)/Niveles e inclinación"`) o entra en un
desplegable (`"3563/Elevación e inclinación definidas por el usuario"`).

### Línea de comandos: leer sí, escribir no

UI Automation **lee** la línea de comandos, pero escribir en su cuadro solo cambia el texto visible: AutoCAD no lo
recibe (el Enter repite el comando anterior) y el texto se queda en el cuadro: no lo hagas. La entrada va en la cola
de `ejecutar_comando`, detrás del nombre del comando, y Vehicle Tracking la toma después de cada cuadro:
`AECCROUNDABOUTCREATE\n2000,2000\n1910,2000\n2090,2000\n2000,2090\n\n` (centro, un punto por brazo y Enter final).
Lo que sobre en la cola cae en «Comando:» y el autocompletado puede lanzar otro comando (`2000,1980` →
`EXPORTTOAUTOCAD2000`): vacía la selección antes de un comando que la use y comprueba al final que no quede nada en
marcha. `teclear` envía caracteres (`WM_CHAR`) a la vista del dibujo, sin foco ni puntero, y sirve para diagnosticar.

## Prototipo `glorieta`

```powershell
& $e glorieta herramientas-dev\datos_prueba\glorieta_3_brazos.json --simular
& $e glorieta herramientas-dev\datos_prueba\glorieta_3_brazos.json
```

Antes hay que tener, **en una copia de un dibujo de prueba** (nunca en un dibujo de obra):
- el dibujo activo con el nombre que pone `"dibujo"` en el JSON (si no coincide, no hace nada);
- una **línea o polilínea por brazo** que pase por su `"punto"` (el punto con que se elige la línea es el punto de
  unión del brazo con la vía: ahí empieza el eje central del brazo), visible en pantalla y **sin otro objeto en ese
  punto**: sobre una marca de PK del eje, Civil 3D elige la etiqueta y responde «No se puede usar la entidad
  seleccionada para definir un ramal de acceso»;
- ningún comando activo ni cuadro de diálogo abierto.

Pasos: `ejecutar_comando` con `AECCROUNDABOUTCREATE`, el centro, el punto de cada brazo y Enter en la cola → norma en
el «Explorador de normas de rotonda» → «No» si pregunta por la norma por defecto → «Detalles de la nueva rotonda»
(nombre, delantal, isla, diámetro inscrito) → «Ramal nuevo» de cada brazo → `(sssetfirst nil nil)` →
`AECCROUNDABOUTEDIT` por un punto del círculo inscrito → «Niveles e inclinación» del anillo y de cada brazo que los
trae → Aplicar → Cerrar → comprobar que no queda nada en marcha → verificación con
`listar_alineamientos` (el eje «Alineación central `<glorieta>` `<brazo>`») y `listar_pvis` (la cota del perfil
«Niveles ajustados» en el PK 0 es la pedida). Responde un JSON con `ok`, lo leído de cada cuadro, los avisos y los
pasos con su tiempo. Si algo falla vuelca los cuadros abiertos a `%TEMP%\glorieta_error_<fecha>.txt`, los cierra
(Cancelar/Cerrar) y manda ESC; lo que Vehicle Tracking llegó a crear se quita con `_.UNDO 1` (una entrada por comando).

Campos del JSON: `dibujo`, `nombre`, `centro` [x, y], `norma` {grupo, nombre} (por defecto Generic Roundabout Standard →
Single Lane Roundabout), `delantal`, `isla_central`, `diametro_inscrito` (dependen entre sí: manda el último que se
escribe, el diámetro), `brazos` [{nombre, punto [x, y], ancho_carril_entrada, ancho_carril_salida, niveles {cota,
inclinacion_pct (positiva = la vía sube hacia la glorieta), radio_arco}}], `anillo` {cota_centro, plano_inclinado,
peralte_pct, direccion_wcb}.
