# Diseño: generar subensamblajes PKT con código (fase 2)

Fecha: 28/11/2026. Estado: borrador para aprobación del dueño.

## 1. Para qué

Cuando una sección necesita una pieza que no está en la paleta (una cuneta, un bordillo, una losa), hoy hay que dibujarla
a mano en Subassembly Composer. El objetivo es que el agente describa la pieza (parámetros, puntos, enlaces, formas y
condiciones) y el MCP genere el `.pkt`, lo compruebe en Composer y lo deje listo para `crear_ensamblaje` con `pkt`.

## 2. Lo que ya sabemos (28/11/2026)

- Un `.pkt` es un ZIP (Open Packaging) con `<guid>.atc` (catálogo: clase y parámetros, la forma que ya lee
  `leer_pkt`), `<guid>.xaml` (la geometría: un flujo de Windows Workflow con las actividades de Composer),
  `<guid>.cfg`, `.pvd` (datos de vista previa), `.emd` (listas y variables) y `.cdmd` (códigos), más
  `[Content_Types].xml`. La DLL compilada y la imagen son opcionales: Civil 3D interpreta el XAML.
- El `Tipo_de_cunetas_-2.2.pkt` del dueño (hecho con IA) no trae datos de diseño visual de Composer y funciona en
  Civil 3D: la fase 1 lo insertó en cuatro ensamblajes con 0 diferencias respecto al original.
- Actividades que usa esa cuneta, que fijan el alcance mínimo: `CreatePoint` (por delta X y delta Y),
  `CreateAuxPoint`, `CreateLink`, `CreateShape`, `LinkIntersection` (dos puntos y dos pendientes), `CreateCurve`
  (arco por tres puntos), `InternalVariableDefine`, `FlowDecision`, `FlowSwitch` (por una lista) y
  `CustomErrorReportActivity`. Las expresiones van en VB (`[IF(Side=Left, ...)]`, `SE.LeftSO`...).
- Composer 2027 y su motor son .NET Framework 4.7.2 (`Subassembly.WorkflowEngine.dll`, `Subassembly.ActivityLibrary.dll`).

## 3. Enfoque (elegido por el dueño: A)

Herramienta `generar_pkt` que recibe la pieza en JSON y arma el paquete completo. B (el agente escribe el XAML) y C
(manejar Composer por pantalla) quedan descartados: B no se valida hasta que falla en Civil 3D y C es lento y frágil.

## 4. Qué se construye

### 4.1 `generar_pkt` (plugin, solo escribe un archivo; no toca el dibujo)

Entrada (resumen):

```json
{ "nombre": "CunetaTriangular", "descripcion": "...", "ruta": "C:\\...\\CunetaTriangular.pkt",
  "parametros": [ {"nombre":"Ancho","tipo":"double","por_defecto":0.95},
                  {"nombre":"Tipo","tipo":"lista","opciones":["CunT","CunR"],"por_defecto":"CunT"} ],
  "objetivos":  [ {"nombre":"Terreno","tipo":"superficie"} ],
  "pasos": [
    {"variable":"PendienteBerma","tipo":"double","valor":"IF(Side=Left, SE.LeftSO, SE.RightSO)"},
    {"punto":"P1","dx":"0","dy":"0","codigos":["EPS"]},
    {"punto":"P2","desde":"P1","dx":"Ancho","dy":"-Alto"},
    {"enlace":"L1","de":"P1","a":"P2","codigos":["Top"]},
    {"forma":"S1","enlaces":["L1","L2","L3"],"codigos":["Cuneta"]},
    {"si":"Ancho>0.8","entonces":[...],"si_no":[...]},
    {"segun":"Tipo","casos":{"CunT":[...],"CunR":[...]}} ] }
```

- Primera versión: las actividades de la sección 2, que bastan para reproducir la cuneta del dueño. Lo demás
  (objetivos de desplazamiento o elevación, marcas, pendiente a superficie...) se añade después, una por una.
- El lado (`Side`) se añade siempre, como hace Composer.

### 4.2 Comprobaciones, de la más barata a la más fiel

1. **Estructural (núcleo, con pruebas xUnit, sin Composer)**: nombres únicos; cada enlace, forma, curva o
   intersección usa puntos o enlaces definidos antes en el mismo camino del flujo; las expresiones solo usan parámetros,
   variables, puntos y las palabras de Composer (`Side`, `SE.*`, `IF`...); una forma cierra (sus enlaces encadenan);
   los tipos de los parámetros son válidos. Error claro antes de escribir nada.
2. **Motor de Composer, sin abrir la ventana (lo pidió el dueño)**: un programa auxiliar .NET Framework 4.7.2
   (`herramientas-dev/ComprobarPkt`) carga el XAML con las DLL de Composer instaladas (sin copiarlas al repositorio) y
   lo ejecuta con los valores por defecto, en los lados izquierdo y derecho y en cada caso de las listas. Devuelve los
   puntos (desplazamiento y cota), enlaces y formas, o el error de Composer. **Hay que confirmarlo con una prueba
   corta** antes de construirlo: si el motor no corre fuera de Composer, esta capa se sustituye por la 3.
3. **Composer con su ventana**: abrir el `.pkt` en Subassembly Composer y comprobar que carga sin errores y que la
   vista previa dibuja la pieza (captura de pantalla). Es la comprobación que el dueño puede ver.
4. **Civil 3D**: `crear_ensamblaje` con `pkt` en un dibujo de prueba y lectura de los puntos de la pieza insertada.

`generar_pkt` corre la 1 siempre; la 2 desde una herramienta del puente (`comprobar_pkt`), porque el plugin vive en
.NET 10 dentro de Civil 3D; la 3 y la 4 las hace el agente cuando el usuario lo pida o en la validación.

## 5. Prueba de aceptación

Regenerar la cuneta del dueño (`TiposCunetas`, los tres tipos) a partir de un JSON y comprobar que, en Civil 3D,
los cuatro ensamblajes de la fase 1 hechos con el PKT generado dan los mismos puntos y parámetros que con el original.

## 6. Restricciones

- Reglas de `CLAUDE.md` (plan aprobado antes del código, pruebas, documentación, versión 1.24.0).
- Ninguna DLL de Autodesk en el repositorio: `ComprobarPkt` las referencia desde `C:\Program Files\Autodesk\Subassembly
  Composer 2027` como el plugin referencia las de Civil 3D.
- El PKT del dueño no se copia al repositorio (es suyo); las pruebas usan piezas inventadas.

## 7. Orden

1. Prueba corta del motor de Composer sin ventana (decide la capa 2).
2. Núcleo: modelo JSON, comprobación estructural y escritura del paquete, con pruebas.
3. `generar_pkt` en el plugin y `comprobar_pkt` en el puente.
4. Validación: abrir en Composer, insertar en Civil 3D y la prueba de aceptación.
