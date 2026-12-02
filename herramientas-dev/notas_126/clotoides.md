# Notas 1.26.0: ejes con clotoides y LandXML con espirales y sin cuadro (B-3.1, B-3.2 y B-3.3)

Rama `tmp/126-clotoides`. Estas notas sustituyen a la edición directa de los documentos compartidos (`CONTRATO.md`,
`INSTRUCCIONES_AGENTE.md`, `miembros_por_verificar_civil3d.md`, `VALIDACION_*`): quien integre la 1.26 copia de aquí lo
que toque. **Nada de esto se ha probado en Civil 3D**: solo el núcleo (xUnit), la compilación contra sustitutos
(`CompilarSinCivil`) y el puente (pytest).

Qué cambia, en corto:

- **Núcleo** `ArbaMcp.Nucleo/Clotoide.cs` (nuevo): clotoide (θs = L/(2R), Xs e Ys por serie, p, k, A = √(R·L)) y curva
  espiral–círculo–espiral con tangentes asimétricas T1/T2, Δc = Δ − θs1 − θs2 (> 0 o error), longitud total, si cabe
  entre los PI vecinos y radio máximo con espirales. `Alineamiento.Planificar` acepta espirales por PI. `LandXml` lee
  `Spiral`, pasa a PI los ejes con espirales y escribe LandXML 1.2.
- **Plugin**: `crear_alineamiento_desde_polilinea` y `editar_alineamiento` (`reemplazar`) con clotoides
  (`AddFreeSCS`); `landxml importar` con espirales; `landxml exportar` sin cuadro (`metodo = api`, por defecto).

---

## 1. Filas nuevas de `ArbaMcp/CONTRATO.md`

### `crear_alineamiento_desde_polilinea` (añadir al final de su fila)

**1.26.0 (B-3.1, clotoides):** parámetros nuevos `longitud_espiral` (number, m: la misma clotoide de entrada y de salida en
todas las curvas; 0 = sin espirales) y `parametro_a` (number: A de las clotoides; en cada PI la longitud es L = A²/R),
excluyentes; y en los objetos de `radios_por_pi`, `espiral_entrada` y `espiral_salida` (longitudes en m; 0 = sin esa
espiral), que en su PI mandan sobre los dos anteriores (un objeto con espirales y sin `radio` usa `radio`). La geometría
la calcula `ArbaMcp.Nucleo.Clotoide`: θs = L/(2R), Xs e Ys por serie (integrales de Fresnel), p = Ys − R(1 − cos θs),
k = Xs − R·sen θs, T1 = (R + p1)·tan(Δ/2) + k1 − (p1 − p2)/sen Δ, T2 = (R + p2)·tan(Δ/2) + k2 + (p1 − p2)/sen Δ,
Δc = Δ − θs1 − θs2 (si no es > 0, el PI queda sin curva con «no queda arco circular») y longitud L1 + R·Δc + L2; la curva
cabe si T1 entra en lo que deja la curva anterior y T2 en el tramo siguiente (si no, sin curva y aviso con el **radio
máximo que cabría con esas espirales**). Creación: las tangentes como siempre y, en cada PI con espirales,
`AlignmentEntityCollection.AddFreeSCS(idTangenteAnterior, idTangenteSiguiente, L1, L2, SpiralParamType.Length, radio,
false, SpiralType.Clothoid)` en vez de `AddFreeCurve` (los dos valores de los enumerados se eligen al ejecutar entre los
nombres reales; si no están, error con los valores, ya al simular). En `pis`, una curva con espirales trae además
`tangente_salida` (T2; `tangente` es T1), `espiral_entrada_pedida`/`espiral_salida_pedida`, `espiral_entrada` (longitud,
parametro_a, theta_grados, xs, ys, p, k, progresiva_ts, progresiva_sc), `espiral_salida` (… progresiva_cs,
progresiva_st), `deflexion_circular_grados` y `longitud_circular`; `longitud_curva` es la total y `progresiva_pc` /
`progresiva_pt` son el TS y el ST. `datos` añade `longitud_espiral`, `parametro_a` y `curvas_con_espirales`; `curvas`
incluye las SCS (radio del arco, longitud total, `espiral_entrada`, `espiral_salida`, PC/PT en TS/ST). **Relectura** como
`listar_pis` (`EntidadesDelEje` + `TablaPi`): número de curvas, radio y longitud de cada espiral ±0,001 (si no, error sin
reintentar; antes el radio se comprobaba ±0,01) y la posición de cada PI como corte de sus tangentes ±0,001 (aviso).

```powershell
curl.exe -X POST $u @h -d '{"tool":"crear_alineamiento_desde_polilinea","args":{"nombre":"Eje 1","vertices":[[1000,2000],[1300,2000],[1300,2300]],"radio":100,"longitud_espiral":40,"simular":true}}'
curl.exe -X POST $u @h -d '{"tool":"crear_alineamiento_desde_polilinea","args":{"nombre":"Eje 2","vertices":[[1000,2400],[1300,2400],[1300,2700]],"radio":100,"parametro_a":60}}'
curl.exe -X POST $u @h -d '{"tool":"crear_alineamiento_desde_polilinea","args":{"nombre":"Eje 3","vertices":[[1000,2800],[1300,2800],[1300,3100]],"radio":100,"radios_por_pi":"[{\"pi\":1,\"radio\":100,\"espiral_entrada\":50,\"espiral_salida\":30}]"}}'
```

### `editar_alineamiento` (en la fila, parámetros y `reemplazar`)

Parámetros: añadir `longitud_espiral`, `parametro_a`. En **reemplazar**: «… desde `vertices` o una polilínea con
`radio`/`radios_por_pi` y, desde 1.26.0, clotoides con `longitud_espiral`, `parametro_a` o `espiral_entrada` /
`espiral_salida` por PI (el mismo cálculo y la misma creación que `crear_alineamiento_desde_polilinea`: `AddFreeSCS` en los
PI con espirales) …»; y en la relectura: «en `reemplazar`, radio y espirales de cada curva ±0,001 (error) y PI ±0,001
(aviso), como `listar_pis`». `numero_curvas` cuenta también las curvas con espirales.

```powershell
curl.exe -X POST $u @h -d '{"tool":"editar_alineamiento","args":{"accion":"reemplazar","alineamiento":"Eje 1","vertices":[[1000,2000],[1300,2000],[1300,2300]],"radio":120,"longitud_espiral":30,"confirmar":"Eje 1","simular":true}}'
```

### `landxml` (fila entera)

| `landxml` (1.25.0; espirales y exportar sin cuadro desde 1.26.0) | accion* (importar, exportar), ruta*, filtro, tipo_alineamiento, estilo, capa, sitio, si_existe, perfiles, metodo, alineamientos, superficies, sobrescribir, timeout_s, simular | **exportar** con `metodo = api` (por defecto, 1.26.0): lectura del dibujo en contexto de aplicación con bloqueo de lectura (**sin copia ni entrada de Deshacer**). Por cada eje pedido en `alineamientos` (`;`; por defecto todos, `CivilDocument.GetAlignmentIds`; error con la lista si alguno no existe) recorre sus entidades en orden (`GetEntityByOrder`) y sus subentidades (`AlignmentEntity.SubEntityCount` e indexador): `AlignmentSubEntityLine` → `Line`, `AlignmentSubEntityArc` → `Curve` (`CenterPoint`, `Radius`, `Clockwise`, `PIPoint`), `AlignmentSubEntitySpiral` → `Spiral` (`RadiusIn`/`RadiusOut`, «INF» si es recta, `SPIPoint`, `SpiralDefinition` → `spiType="clothoid"`, sentido por el giro inicio–SPI–fin o el del arco de al lado); puntos con `StartPoint`/`EndPoint` y longitud `EndStation − StartStation`; sin subentidades, la entidad (`AlignmentLine`, `AlignmentArc`, `AlignmentSpiral`). Con `perfiles` (true) sus perfiles de diseño (FG) como `ProfAlign`: PVI con `RawStation` y `Elevation` y la curva que lo contiene (`ParabolaSymmetric` → `ParaCurve`, `Circular` → `CircCurve` con `ProfileCircular.Radius`, `ParabolaAsymmetric` → `UnsymParaCurve`); los que no son FG van a `avisos`. Escribe LandXML 1.2 (`ArbaMcp.Nucleo.LandXml.Escribir`: `Units` Metric o Imperial según `DrawingUnits`, `CoordGeom`, `Profile`) en UTF-8, lo relee con `LandXml.Leer` (el lector de importar) antes y después de escribir y compara ejes, longitudes (±0,01), elementos y PVI; si difiere, error. Error si el archivo existe y no se pasa `sobrescribir = true`. Las **superficies no se exportan** (aviso con cuántas tiene el dibujo). `simular = true` devuelve lo que escribiría (`bytes_previstos`, `alineamientos` con elementos, extensión, perfiles y, con espirales, sus `pis`) sin escribirlo. Respuesta: `ruta`, `metodo`, `existe`, `bytes`, `unidades`, `alineamientos`, `superficies_exportadas: 0`, `avisos`. Con `metodo = cuadro`, lo de la 1.25 (`LANDXMLOUT` con `FILEDIA=0`; el usuario completa el cuadro; `existe` dice si apareció). **importar** (sin el cuadro de `LANDXMLIN`): los ejes **sin espirales**, como en la 1.25 (`Alignment.Create` + `AddFixedLine(p1, p2)` y `AddFixedCurve`). Los ejes **con espirales** (1.26.0): el núcleo (`LandXml.ConvertirAPis`) pasa cada grupo de elementos entre dos rectas a un PI (corte de las dos rectas) con su radio y sus espirales (recta–espiral–curva–espiral–recta, recta–espiral–curva, recta–curva–espiral, recta–curva–recta o dos rectas seguidas), comprueba que las espirales son clotoides de recta (INF) al radio de la curva y que T1 y T2 calculadas son las del archivo (±0,01), y `LandXml.PlanDesdePis` calcula el plan de `crear_alineamiento_desde_polilinea` (si una curva no cabe o la longitud calculada difiere de la del archivo en más de 0,01, ese eje no se crea, con aviso). Se crea con `Alignment.Create` (con su `AlignmentType`), una recta de PI a PI con `AddFixedLine(p1, p2)` y la curva de cada PI con `AddFreeSCS` o `AddFreeCurve`, como `crear_alineamiento_desde_polilinea`. Curvas compuestas o inversas sin recta entre ellas, ejes que empiezan o acaban en curva, espirales sueltas o de otro tipo: aviso «'Eje X' no se importa: …» y **ese eje no se crea** (los demás sí). `simular` lista además los `pis` (numero, x, y, radio, espirales; y del plan: tangentes, TS/SC/CS/ST) y `longitud_calculada`. Una entrada de Deshacer; relee la longitud de cada eje (±0,01 con el archivo) y, en los de espirales, radio y espirales de cada curva y posición de cada PI (±0,001; si no, error sin reintentar). Las superficies solo se listan. |

```powershell
curl.exe -X POST $u @h -d '{"tool":"landxml","args":{"accion":"exportar","ruta":"C:\\Proyectos\\ejes.xml","simular":true}}'
curl.exe -X POST $u @h -d '{"tool":"landxml","args":{"accion":"exportar","ruta":"C:\\Proyectos\\ejes.xml","alineamientos":"Eje 1;Eje 3","sobrescribir":true}}'
curl.exe -X POST $u @h -d '{"tool":"landxml","args":{"accion":"exportar","metodo":"cuadro","ruta":"C:\\Proyectos\\ejes_cuadro.xml"}}'
curl.exe -X POST $u @h -d '{"tool":"landxml","args":{"accion":"importar","ruta":"C:\\Proyectos\\ejes.xml","si_existe":"renombrar","tipo_alineamiento":"eje","simular":true}}'
```

## 2. Líneas para `PuenteMcp/INSTRUCCIONES_AGENTE.md` (sección 6, sustituyen a la frase de `landxml`)

- `landxml accion=exportar` escribe el LandXML por API sin cuadro (`metodo=api`, por defecto: ejes con rectas, arcos y
  clotoides y sus rasantes; las superficies no van); `metodo=cuadro` es el `LANDXMLOUT` de antes, con su cuadro.
- `landxml accion=importar` crea también los ejes con clotoides (recta–espiral–curva–espiral–recta); si avisa «no se
  importa» (curvas compuestas o inversas sin recta, espirales que no son clotoides), díselo al usuario: usa `LANDXMLIN`.
- Ejes con clotoides: `crear_alineamiento_desde_polilinea` / `editar_alineamiento reemplazar` con `longitud_espiral` o
  `parametro_a` (o `espiral_entrada`/`espiral_salida` por PI en `radios_por_pi`); simula primero y revisa con `listar_pis`.

## 3. Miembros de la API nuevos (para `miembros_por_verificar_civil3d.md`, sección 1.26.0)

Catálogo consultado: `memoria-firma/catalogo/catalogo_c3d2027.sqlite` (02/12/2026). Todos **por verificar** en Civil 3D.

| Tipo | Miembro (firma) | Confirmado en el catálogo | Dónde se usa | Estado |
|---|---|---|---|---|
| método | `AlignmentEntityCollection.AddFreeSCS(int previousEntityId, int nextEntityId, double spiral1Param, double spiral2Param, SpiralParamType spType, double radius, bool isGreaterThan180, SpiralType spiralDefinition) → AlignmentSCS` | sí | `crear_alineamiento_desde_polilinea`, `editar_alineamiento reemplazar`, `landxml importar` (`AnadirCurvasDelPlan`) | por verificar; ¿acepta un parámetro 0 (espiral solo de un lado)? |
| enumerado | `Autodesk.Civil.DatabaseServices.SpiralParamType`: se busca `Length` (luego `SpiralLength`, `LengthValue`) | sí el tipo; **los valores no** (el catálogo no los trae) | ídem | por verificar: anotar los nombres reales |
| enumerado | `Autodesk.Civil.SpiralType`: se busca `Clothoid` (luego `Clotoid`, `Euler`) | sí el tipo; los valores no | ídem | por verificar: anotar los nombres reales |
| clase | `AlignmentSCS` (solo como tipo devuelto por `AddFreeSCS`) | sí | — | por verificar |
| propiedad | `AlignmentSubEntity.StartPoint`, `EndPoint` (`Point2d`), `EndStation` (`double`) | sí | `landxml exportar`; `EndStation` también en `CurvasDelAlineamiento` (SCS) | por verificar (`EndStation` se leía antes por reflexión en `listar_pis`) |
| propiedad | `AlignmentSubEntityArc.CenterPoint` (`Point2d`) | sí | `landxml exportar` | por verificar |
| propiedad | `AlignmentSubEntitySpiral.SPIPoint` (`Point2d`), `SpiralDefinition` (`SpiralType`) | sí | `landxml exportar` (PI y sentido de la espiral, `spiType`) | por verificar |
| clase | `AlignmentSubEntityLine` | sí | `landxml exportar` (antes `listar_pis` la reconocía por el nombre de la clase) | por verificar |
| propiedad | `AlignmentCurve.StartPoint`, `EndPoint`; `AlignmentArc.CenterPoint`; `AlignmentSpiral.RadiusIn`, `RadiusOut`, `SPIPoint`, `SpiralDefinition` | sí | `landxml exportar`, solo si una entidad no tiene subentidades | por verificar |
| ya usados | `AddFixedLine(Point3d, Point3d)` (1.25.0), `AddFreeCurve`, `SubEntityCount` e indexador, `ProfilePVI.RawStation`, `ProfileCircular.Radius`, `CivilDocument.GetSurfaceIds` | sí | `landxml importar` con espirales (rectas PI a PI) y `exportar` | los de 1.8.0 y 1.15.0 validados; el resto como estaban |

Sustitutos añadidos en `herramientas-dev/CompilarSinCivil/Stubs/Civil3D.cs`: `AddFreeSCS`, `AlignmentSCS`,
`AlignmentSpiral`, `AlignmentSubEntityLine`, `SpiralParamType` y `Autodesk.Civil.SpiralType` (vacíos), puntos y
`EndStation`/`Length` de `AlignmentSubEntity`, `CenterPoint`, `SPIPoint`, `SpiralDefinition` y `StartPoint`/`EndPoint`
de `AlignmentCurve`.

## 4. Pasos de validación en Civil 3D

**Qué abrir**: Civil 3D 2027 con un dibujo **nuevo y genérico** en metros (plantilla de Civil 3D, sin datos de obra),
guardado como `C:\Proyectos\prueba_clotoides.dwg` (para que `backups\` y `mcp_log.jsonl` queden a su lado), el plugin de
la rama compilado e instalado y el agente con el MCP conectado. Los valores esperados salen del núcleo (los mismos que
las pruebas xUnit) y se redondean a 4 decimales. Los pasos decisivos llevan ★.

1. ★ **Simular un eje con clotoides.**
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

2. ★ **Crear el eje con clotoides (AddFreeSCS).**
   Qué escribir: lo mismo sin `simular`.
   Qué debería ver: `ok: true`, `despues.existe: true`, `despues.longitud: 555.8015` (±0,01), `numero_curvas: 1`,
   `datos.curvas_con_espirales: 1`, `datos.curvas[0]` con `radio: 100`, `longitud: 197.0796`, `espiral_entrada: 40`,
   `espiral_salida: 40`, `progresiva_pc: 179.3609`, `progresiva_pt: 376.4406`; ningún aviso «Relectura del eje». Una
   entrada `Executefunction` («Grupo de comandos» en español) en el menú Deshacer y un archivo nuevo en `backups\` (o el
   reutilizado si el `.dwg` no cambió). Si responde «No se pudo crear la curva con espirales del PI 1 (…
   AddFreeSCS: …)», copiar el mensaje literal: es el fallo de `AddFreeSCS` (nada debe quedar escrito: `listar_alineamientos`
   sin `Eje 1`).

3. ★ **Releer con `listar_pis`.**
   Qué escribir: `listar_pis` con `{"alineamiento": "Eje 1"}`.
   Qué debería ver: `numero_pi: 1`, `numero_curvas: 1`, `longitud: 555.8015`; en `pis[0]`: `radio: 100`,
   `longitud_curva: 117.0796` (solo el arco), `deflexion_grados: 67.0817` (el arco), `deflexion_total_grados: 90`,
   `progresiva_pc: 219.3609` (SC) y `progresiva_pt: 336.4406` (CS), `espiral_entrada: {progresiva_ts: 179.3609,
   progresiva_sc: 219.3609, longitud: 40, parametro_a: 63.2456}`, `espiral_salida: {progresiva_cs: 336.4406,
   progresiva_st: 376.4406, longitud: 40, parametro_a: 63.2456}`. En Civil 3D, Propiedades de alineación → Entidades: una
   «Espiral-Curva-Espiral» (SCS) con L1 = L2 = 40 y R = 100. Comprobar en el informe de Civil 3D que la espiral es
   **clotoide** (si fuera otro tipo, anotar el nombre de `SpiralType` usado).

4. **`parametro_a`.**
   Qué escribir: `crear_alineamiento_desde_polilinea` con
   `{"nombre": "Eje 2", "vertices": [[1000,2400],[1300,2400],[1300,2700]], "radio": 100, "parametro_a": 60}`.
   Qué debería ver: `ok: true`, `despues.longitud: 556.0397`, `pis[0].espiral_entrada.longitud: 36`,
   `parametro_a: 60`, `tangente: 118.52`; en `listar_pis` de `Eje 2`: espirales de 36 m y `parametro_a: 60`. Una
   entrada de Deshacer.

5. ★ **Espirales distintas por PI (asimétricas).**
   Qué escribir: `crear_alineamiento_desde_polilinea` con
   `{"nombre": "Eje 3", "vertices": [[1000,2800],[1300,2800],[1300,3100]], "radio": 100, "radios_por_pi": "[{\"pi\":1,\"espiral_entrada\":50,\"espiral_salida\":30}]"}`.
   Qué debería ver: `ok: true`, `pis[0].tangente: 125.3227`, `tangente_salida: 116.0281`, `progresiva_pc: 174.6773`,
   `progresiva_pt: 371.7569`, `despues.longitud: 555.7288`; en `listar_pis`: espiral de entrada 50 (`parametro_a: 70.7107`)
   y de salida 30 (`parametro_a: 54.7723`), `progresiva_ts: 174.6773`, `progresiva_st: 371.7569`. Es la prueba de que
   `spiral1Param` es la espiral de **entrada**: si salen al revés (30 y 50), la relectura da error «espiral de entrada
   de 30 m y se pidió 50 m».

6. ★ **Una espiral solo de un lado.**
   Qué escribir: `crear_alineamiento_desde_polilinea` con
   `{"nombre": "Eje 4", "vertices": [[1000,3200],[1300,3200],[1300,3500]], "radio": 100, "radios_por_pi": "[{\"pi\":1,\"espiral_entrada\":0,\"espiral_salida\":40}]"}`.
   Qué debería ver (si Civil 3D acepta un parámetro 0 en `AddFreeSCS`): `ok: true`, `tangente: 100.6657`,
   `tangente_salida: 119.9734`, `despues.longitud: 556.4406`, y en `listar_pis` solo `espiral_salida` (40). Si responde
   «No se pudo crear la curva con espirales del PI 1 (… AddFreeSCS: …) … Civil 3D puede no aceptar una espiral de
   longitud 0 …», anotarlo con el mensaje literal: nada escrito, sin entrada de Deshacer nueva.

7. **Curva que no cabe.**
   Qué escribir: `crear_alineamiento_desde_polilinea` con
   `{"nombre": "Eje 5", "vertices": [[1000,3600],[1300,3600],[1300,3900]], "radio": 300, "longitud_espiral": 40, "simular": true}`.
   Qué debería ver: `ok: true`, `numero_curvas: 0`, `pis[0].radio_aplicado: null`, `radio_maximo: 279.765` y en `avisos`
   «PI 1: la curva de radio 300 con espirales de 40 y 40 m no cabe (tangente de entrada 320.219 m y quedan 300 m antes
   del PI; tangente de salida 320.219 m y quedan 300 m después del PI); se deja sin curva. Radio máximo que cabría con
   esas espirales: 279.765.»

8. **Errores sin tocar nada.**
   Qué escribir: el paso 1 con `"longitud_espiral": 40, "parametro_a": 60` (sin `simular`).
   Qué debería ver: `ok: false` con «Indica solo uno: 'longitud_espiral' … o 'parametro_a' …»; sin entrada de Deshacer, sin
   copia, `Eje 6` no existe. Con `"longitud_espiral": 60, "radio": 50` (las espirales giran más de 90°), simulado:
   `numero_curvas: 0` y aviso con «no queda arco circular».

9. ★ **`editar_alineamiento reemplazar` con clotoides.**
   Qué escribir: `editar_alineamiento` con
   `{"accion": "reemplazar", "alineamiento": "Eje 1", "vertices": [[1000,2000],[1300,2000],[1300,2300]], "radio": 120, "longitud_espiral": 30, "confirmar": "Eje 1"}`
   (primero con `"simular": true`).
   Qué debería ver: en la simulación `datos.pis[0].espiral_entrada.longitud: 30` y `radio_aplicado: 120`; en la real
   `ok: true`, `despues.numero_curvas: 1` y `listar_pis` de `Eje 1` con radio 120 y espirales de 30. Una sola entrada de
   Deshacer; un `_.UNDO 1` deja `Eje 1` como en el paso 2 (radio 100, espirales de 40).

10. ★ **Exportar sin cuadro (simulado).**
    Qué escribir: `landxml` con `{"accion": "exportar", "ruta": "C:\\Proyectos\\ejes.xml", "simular": true}`.
    Qué debería ver: `simulado: true`, `metodo: "api"`, `bytes_previstos` > 0, `alineamientos` con `Eje 1`…`Eje 4`, cada uno
    con `elementos` (`Eje 2`: `{"Line": 2, "Spiral": 2, "Curve": 1}`) y `pis` (numero 1, x 1300, radio 100, espirales);
    `C:\Proyectos\ejes.xml` **no** existe todavía; ningún cuadro de diálogo en Civil 3D; sin entrada de Deshacer ni copia.

11. ★ **Exportar sin cuadro (real).**
    Qué escribir: lo mismo sin `simular`.
    Qué debería ver: `existe: true`, `bytes` > 0, `superficies_exportadas: 0`, ningún cuadro de diálogo, ninguna entrada
    nueva en Deshacer ni en `backups\`. Abrir `C:\Proyectos\ejes.xml` con el Bloc de notas: `<LandXML … version="1.2">`,
    `<Metric … linearUnit="meter" …>`, por eje `<Alignment name="Eje 2" length="556.0397…" staStart="0">` y en su
    `CoordGeom` `<Line>`, `<Spiral length="36" radiusStart="INF" radiusEnd="100" rot="ccw" spiType="clothoid">`,
    `<Curve rot="ccw" crvType="arc" radius="100" …>`, `<Spiral … radiusStart="100" radiusEnd="INF" …>`, `<Line>`. Repetir
    la llamada: `ok: false` con «Ya existe el archivo … Pasa sobrescribir=true …».

12. **Exportar con perfiles.**
    Qué escribir: `crear_perfil_terreno_y_vista` no hace falta; crear una rasante con `crear_rasante` en `Eje 2`
    (`{"alineamiento": "Eje 2", "nombre": "Rasante 1", "pvis": "[{\"progresiva\":0,\"cota\":100},{\"progresiva\":250,\"cota\":105,\"longitud_curva\":80},{\"progresiva\":556,\"cota\":102}]"}`)
    y exportar con `{"accion": "exportar", "ruta": "C:\\Proyectos\\ejes2.xml", "alineamientos": "Eje 2"}`.
    Qué debería ver: en el archivo, dentro de `Eje 2`, `<Profile name="Eje 2"><ProfAlign name="Rasante 1">` con
    `<PVI>0 100</PVI>`, `<ParaCurve length="80">250 105</ParaCurve>` y `<PVI>556 102</PVI>`;
    `alineamientos[0].perfiles: [{"nombre": "Rasante 1", "pvis": 3}]`.

13. ★ **Importar con espirales (ida y vuelta).**
    Qué abrir: un dibujo nuevo genérico guardado como `C:\Proyectos\prueba_clotoides_2.dwg`.
    Qué escribir: `landxml` con `{"accion": "importar", "ruta": "C:\\Proyectos\\ejes2.xml", "tipo_alineamiento": "eje", "simular": true}` y después sin `simular`.
    Qué debería ver: simulación con `lista[0].pis[0]` (el plan: `x: 1300`, `y: 2400`, `radio_aplicado: 100`,
    `espiral_entrada.longitud: 36`, `espiral_salida.longitud: 36`, `tangente: 118.52`), `longitud_calculada: 556.0397` y
    `como_se_crea: "PI + radio + espirales (…)"`; la real con
    `ok: true`, `despues.lista[0]` con `longitud` = `longitud_archivo` (±0,01), `curvas_y_pis_coinciden: true`, `perfiles:
    ["Rasante 1"]`. `listar_pis` de `Eje 2` igual que en el dibujo de origen (paso 4). Una entrada de Deshacer y copia en
    `backups\`; un `_.UNDO 1` quita el eje.

14. **Importar lo que no se puede.**
    Qué escribir: `landxml importar` de un LandXML genérico con dos `Curve` seguidas entre dos `Line` y alguna `Spiral`
    (o con una `Spiral spiType="bloss"`), con `simular: true`.
    Qué debería ver: `avisos` con «'Eje X' no se importa: en el PI 1 (…): curvas compuestas o inversas sin recta entre
    ellas. Las espirales se importan en la secuencia recta–espiral–curva–espiral–recta …» (o «… solo se importan
    clotoides (clothoid)»); ese eje no aparece en `lista`; si no queda ninguno, `ok: false` con «No queda ningún
    alineamiento que importar (mira 'avisos').».

15. **`metodo = cuadro` sigue como en la 1.25.**
    Qué escribir: `landxml` con `{"accion": "exportar", "metodo": "cuadro", "ruta": "C:\\Proyectos\\ejes_cuadro.xml"}`.
    Qué debería ver: se abre el cuadro de `LANDXMLOUT` como en la 1.25 (`estado`, `existe`, `nota`).

## 5. Riesgos y dudas

- **`AddFreeSCS` no se ha ejecutado nunca** desde el plugin: puede que el orden de `spiral1Param`/`spiral2Param` sea otro,
  que no acepte 0 en una de las dos (paso 6) o que con `isGreaterThan180 = false` falle en deflexiones grandes. La
  relectura lo detecta (error sin reintentar, la transacción se descarta).
- **Valores de `SpiralParamType` y `SpiralType`**: el catálogo no los trae. Se buscan `Length` y `Clothoid` (y
  alternativas) al ejecutar, ya en la simulación; si no están, el error lista los reales para anotarlos.
- **Convenio de la tabla de PI**: en el plan (`crear_alineamiento_desde_polilinea`), `tangente` es T1, `progresiva_pc`
  y `progresiva_pt` son el TS y el ST y `longitud_curva` es la total; en `listar_pis` (1.24.1) PC y PT son SC y CS y la
  longitud es la del arco. Es intencionado (el plan mide la curva entera), pero puede confundir al comparar.
- **Puente con la norma** (`velocidad_diseno`): propone radios para curvas **circulares** y comprueba la cabida sin
  espirales; con `longitud_espiral` las tangentes son mayores y alguna curva puede quedar sin sitio (el plugin avisa). Y
  `norma_alineamiento.geometria` mide el último tramo con `progresiva_pt + tangente`: con espirales asimétricas en el
  último PI sale desplazado T1 − T2. No se tocó el puente (fuera de esta tarea).
- **`radios_por_pi`**: un objeto con `espiral_entrada`/`espiral_salida` y sin `radio` conserva el radio por defecto (antes
  un objeto sin `radio` dejaba el PI sin curva; sin espirales sigue igual).
- **Importar**: los ejes con espirales se crean desde los PI (rectas PI a PI y `AddFreeSCS`), no elemento a elemento; si
  el archivo no es coherente con una clotoide (±0,01 en las tangentes o en la longitud) el eje no se crea. Los ejes sin
  espirales siguen por el camino de la 1.25 (que sí crea curvas compuestas).
- **Exportar**: las subentidades se leen por `StartPoint`/`EndPoint` (no validadas). El sentido de una espiral sale del
  giro inicio–SPI–fin; si `SPIPoint` falla, del arco de al lado. Los perfiles que no son FG (terreno) no se exportan y
  las curvas asimétricas van como `UnsymParaCurve` (al importar se crean como simétricas, como en la 1.25). Las
  superficies no se exportan. La unidad sale de `DrawingUnits` (Metric o Imperial en pies).
- La radio máxima con espirales se busca numéricamente (escala geométrica y bisección) y se redondea hacia abajo al mm.
