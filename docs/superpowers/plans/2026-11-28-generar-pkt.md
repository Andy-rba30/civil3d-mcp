# Generar subensamblajes PKT: plan de implementación (1.24.0)

> **Para agentes:** se ejecuta en esta sesión (el dueño aprobó el diseño y pidió avanzar), tarea por tarea.

**Objetivo:** `generar_pkt` crea un `.pkt` a partir de una descripción JSON y `comprobar_pkt` lo ejecuta con el motor de
Subassembly Composer, sin abrir su ventana, para devolver la geometría o los errores.

**Arquitectura:** el modelo JSON, la comprobación estructural y la escritura del paquete (XAML, catálogo y demás) van en
`ArbaMcp.Nucleo/Pkt*.cs` (.NET 10, xUnit, sin Composer). El comprobador es un programa aparte .NET Framework 4.7.2
(`herramientas-dev/ComprobarPkt`) que referencia las DLL de Composer instaladas; el puente lo llama.

**Diseño:** `docs/superpowers/specs/2026-11-28-generar-pkt-design.md`.

## Lo que demostró la prueba corta (28/11/2026)

- `new WorkflowHost(rutaXaml, true).Execute(entradas)` ejecuta el XAML; la geometría sale en `salida["Geometry"]`
  (`Points` con `Offset`, `Elevation`, `Codes`, `IsAuxiliary`; `Links`; `Shapes`) y los errores en
  `salida["SubassemblyErrorCenter"].mErrorInfoList` (`mErrorLevel`, `mErrorHost`, `mErrorDescption`).
- Las entradas son los `Value` de `host.InputParameters`, salvo las listas: `EnumType(clave, nombre, tipo)` con
  `ItemName` = la opción (si no, un `FlowSwitch` sobre `X.value` no entra en ningún caso y no sale geometría).
- Bordillo: 12 puntos, 12 enlaces y 3 formas. Cuneta del dueño: CunT 12/8/1, CunR 8/8/1, CunRT 27/18/2.
- Un enlace a un punto que no existe → `End Point 'P99' does not exist`; forma sin cerrar → `This shape isn't
  closed`; una expresión con un nombre desconocido → `InvalidWorkflowException` al cargar.
- Falta el peralte de vista previa: sin él, `SE.RightOutsideShoulder` da error. El comprobador debe pasar
  `BaseLineInfo` con las pendientes del `.pvd` (o −2 %/−4 % por defecto).

## Restricciones

- `CLAUDE.md` (reglas 3 a 9); versión **1.24.0** en los sitios de la regla 5.
- Ninguna DLL de Autodesk en el repositorio; `ComprobarPkt` no entra en la integración continua (como el plugin).
- El PKT del dueño no se copia al repositorio; las pruebas usan piezas inventadas.

## Tarea 1: núcleo

**Archivos:** `ArbaMcp.Nucleo/PktModelo.cs` (lectura del JSON), `PktValidacion.cs`, `PktEscritura.cs`;
pruebas `ArbaMcp.Pruebas/PktPruebas.cs`.

- `PktModelo.Leer(JsonElement) → DefinicionPkt` con `Nombre`, `Descripcion`, `Parametros` (double, entero, lista,
  bool, texto, pendiente), `Objetivos` (superficie, desplazamiento, elevación) y `Pasos` (árbol): `variable`, `punto`,
  `punto_aux`, `enlace`, `forma`, `interseccion` (dos puntos y dos pendientes), `curva` (arco por 3 puntos), `si`
  (con `entonces` y `si_no`), `segun` (por una lista, con `casos`) y `error`.
- `PktValidacion.Comprobar(DefinicionPkt) → List<string>` (vacía si está bien): nombres válidos y únicos; en cada
  camino del flujo, cada referencia a un punto o enlace ya definido antes; una forma con enlaces encadenados y cerrada;
  `segun` sobre un parámetro de lista con casos que existen; expresiones solo con parámetros, variables, objetivos y las
  palabras de Composer (`Side`, `Left`, `Right`, `SE`, `IF`, `ABS`, `MIN`, `MAX`, `SQRT`, `True`, `False`, `And`,
  `Or`, `Not`, `P1.X`…).
- `PktEscritura.Escribir(DefinicionPkt, string ruta)`: ZIP con `[Content_Types].xml`, `<guid>.atc`, `.xaml`, `.cfg`
  (Composer 13.9.628.0), `.pvd` (peralte de vista previa −2 %/−4 %), `.emd` (listas y variables) y `.cdmd`. El XAML,
  sin datos de diseño visual, con las actividades que usa la cuneta del dueño (atributos copiados de ella).
- Pruebas: lectura, cada regla de la validación con su mensaje, y que el paquete escrito se vuelve a leer con
  `PaquetePkt.Leer` (clase y parámetros) y su XAML es XML válido con una actividad por paso.

## Tarea 2: comprobador

**Archivos:** `herramientas-dev/ComprobarPkt/ComprobarPkt.csproj` (net472, x64), `Program.cs`, `LEEME.md`.

- `ComprobarPkt.exe <ruta.pkt> [--json]`: abre el paquete, ejecuta el XAML en los lados derecho e izquierdo y, si hay
  listas, en cada combinación de opciones (máximo 24); imprime JSON con, por ejecución, los puntos (nombre, código,
  desplazamiento, cota, auxiliar), enlaces, formas y errores; código de salida 0 si no hay errores, 1 si los hay,
  2 si no carga.

## Tarea 3: herramientas

- Plugin: `generar_pkt` (`definicion` json, `ruta`, `sobrescribir`): valida, escribe y devuelve la ruta, la clase y
  los parámetros (como `leer_pkt`). Contexto Aplicación; no toca el dibujo.
- Puente: `comprobar_pkt` (`ruta`): llama a `ComprobarPkt.exe` (ruta por la variable `ARBA_COMPROBAR_PKT` o la carpeta
  compilada del repositorio) y devuelve su JSON; error claro si no está compilado o no hay Composer.
- Documentación y versión 1.24.0 (regla 5), recuento de herramientas en las pruebas del puente.

## Tarea 4: validación

1. `generar_pkt` con una pieza sencilla (losa rectangular) → `comprobar_pkt` sin errores → abrirla en Composer
   (captura) → `crear_ensamblaje` con `pkt` en `PRUEBA_PKT.dwg`.
2. Prueba de aceptación: describir en JSON la cuneta del dueño, generarla y comparar con `comprobar_pkt` la geometría
   del original y la generada en los tres tipos y los dos lados; después recrear con ella un ensamblaje de la fase 1.
