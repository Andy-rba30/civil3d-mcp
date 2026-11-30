# Pendientes para la próxima versión del MCP (después de la 1.24.1)

Este archivo recoge lo que en obra (28 y 29/11/2026) se tuvo que hacer con `ejecutar_codigo`, con LISP por
`ejecutar_comando` o con scripts externos, porque ninguna herramienta lo cubría.

Criterio del dueño: **no llenar el MCP de herramientas**. Lo que se pueda agrupar va en una sola herramienta
con acciones, o se añade como parámetro de una que ya existe. Antes de programar, plan y aprobación (CLAUDE.md).

## 1. `editar_alineamiento` (herramienta nueva que agrupa varias acciones)

Una sola herramienta con `accion`. Todas las acciones siguen el mismo patrón: simular, copia de seguridad,
antes y después (`listar_pis`), aviso de lo que depende del eje (perfiles, vistas, bordes, corredores) y relectura.

| Acción | Caso real | Cómo se hizo | API confirmada |
|---|---|---|---|
| `prolongar` / `recortar` | Alargar la tangente final de un eje secundario 43,2 m | ejecutar_codigo | `AlignmentEntityCollection.AddFixedLine(prevId, distancia)`: colineal, pero deja un PI de deflexión 0 |
| `unir` | Continuar el eje principal con un enlace de R 600 desde su PC | ejecutar_codigo | `Entities.Remove`, `AddFixedLine(prevId, p1, p2)`, `AddFreeCurve(idA, idB, punto)`: da R 599,9998, hay que forzar el radio |
| `borrar` | Rehacer dos ejes sobre el eje de la vía existente | LISP `vla-delete` por `ejecutar_comando` | Borra también sus perfiles y vistas. Avisar si hay bordes (desfases) o corredores que lo usan |
| `renombrar` | Perfiles y ejes | ejecutar_codigo | `Profile.Name` / `Alignment.Name` escribibles |
| `reemplazar` | Eje rehecho con el mismo nombre (borrar y crear) | LISP + `crear_alineamiento_desde_polilinea` | Debería conservar estilo, capa, conjunto de etiquetas y, si se pide, reproyectar sus rasantes (ver 2) |

Mejoras a `crear_alineamiento_desde_polilinea` (no hace falta una herramienta nueva):
- Aceptar `vertices: [[x,y], ...]` en lugar de una polilínea. Hoy hay que dibujar la polilínea con `_.PLINE` por
  `ejecutar_comando`, y con `OSNAPCOORD` = 2 la referencia a objetos puede mover los vértices tecleados. Esta vez
  no los movió, pero no está garantizado. Además la polilínea queda en la capa actual y hay que borrarla después.
- Permitir `radios_por_pi` también con `velocidad_diseno`, como ahora.

## 2. `editar_rasante` (herramienta nueva)

Pedida por el dueño el 28/11, porque `crear_rasante` falla si el perfil ya existe. Acciones: añadir, quitar o
mover PVI, cambiar la longitud de curva y reemplazar la lista de PVI, con los mismos cálculos que `crear_rasante`
(tramos, A, K, si la curva cabe). Editar los PVI en su sitio es frágil:
- `PVIs.RemoveAt(índice)` solo funciona si antes se quita su curva con `Entities.Remove(pvi.VerticalCurve)`.
- `AddPVI` falla más allá del final del perfil.
- Dentro de la misma transacción, `GetProfileIds()` sigue devolviendo los perfiles borrados.

La estrategia que funcionó:
1. Crear la rasante nueva completa.
2. Comprobar que coincide con la vieja hasta la progresiva de corte.
3. Copiar estilo y capa.
4. Cambiar la línea base con `Baseline.SetAlignmentAndProfile`.
5. Borrar la vieja.
6. Renombrar la nueva.

No escribir `ProfilePVI.Station`: abrió un cuadro modal que colgó Civil 3D.

**Acción nueva: `reproyectar`.** Cuando un eje se rehace (1, `reemplazar`), pasar los PVI de su rasante al eje
nuevo por posición: la XY del PVI en el eje viejo se proyecta en el eje nuevo. Se hizo a mano con un script el
29/11 (ramal y vía local rehechos 1 a 5 m al lado). Avisar de los PVI que caen fuera del eje nuevo y de los
tramos nuevos sin PVI.

## 3. `aplicar_peralte`: parámetros nuevos (sin herramienta nueva)

- **`pis: [3, 4, 5]`** para escribir solo en las curvas sin peralte de un eje que ya tiene peralte en otras.
  Caso: eje con peralte nativo en las curvas 1 y 2; a las curvas 3, 4 (en S, con espirales) y 5 se les escribió
  con ejecutar_codigo los valores de la propuesta de la norma. Hoy la herramienta rechaza todo el eje si
  cualquier curva tiene peralte. Avisar si la transición de una curva nueva pisa la de una curva que ya lo tiene.
- **`reemplazar: true`** (con confirmación explícita) para vaciar y reescribir. Hoy se vacía con
  `SuperelevationCriticalStationCollection.RemoveAt(i)` por ejecutar_codigo.
- Nota de API: los nombres de región son `BeginingAttainmentRegion` (sic) y `EndingAttainmentRegion`, no
  Increasing/Decreasing.

## 4. `crear_bordes_calzada`: correcciones y parámetros

- **Fallo: transición que empieza en el inicio del eje.** Si `InicioAddWidening` cae en la progresiva inicial,
  Civil 3D funde el ensanchamiento con la primera región, no hay transición de entrada y la de salida queda en
  0 m: un escalón en el PT. Dejar un margen y avisar. Caso: ramal con el PC en 0+030,67. Se arregló pasando
  `longitud_transicion` 30.
- **`reemplazar: true`** para borrar los bordes del eje y crearlos de nuevo. Hoy se borran con LISP. Se hizo 3
  veces en un día: al pasar de 6,60 a 7,20 m, tras añadir peralte y al cambiar la L del vehículo.
- **Vehículos articulados con la Tabla 202.01:** para el T3S3 (separación de ejes 5,40 / 11,90 m) usar por
  defecto L = √(5,40² + 11,90²) = 13,07 m, la suma de cuadrados de cada tramo. Ahora `longitud_vehiculo` es
  obligatoria para los articulados y es fácil poner un valor redondo (12,5) sin base.
- **Piso de 0,40 m con reducción:** con la T302.20, R 700 da 0,02 m y la herramienta lo sube a 0,40 m. Para el
  dueño, por debajo de 0,40 m no se pone sobreancho (302.09.03). Revisar P7 y que el resultado sea 0.
- **Recalcular tras el peralte:** si el eje recibe peralte después de crear los bordes, la transición de una
  curva simple debería pasar a la del peralte (302.09.02). Hoy hay que rehacer los bordes (ver `reemplazar`).
- **Opcional: `tipo_transicion`** `lineal` (por defecto, DG-2018 Fig. 302.19) o `curva_recta_curva`, para
  redondear los quiebres del borde. API: `AlignmentTransition.TransitionType` (escribible) y
  `CurveLineCurveTransitionDescription.EntryCurveRadius/ExitCurveRadius`. Enumerado:
  Linear, CurveLineCurve, CurveCurveReverseCurve, CurveReverseCurve. Probado solo en simulación.
- **Bordes que se actualicen (prioridad alta).** Los bordes del MCP no se recalculan solos cuando cambian el eje,
  el peralte o el vehículo; los nativos de Civil 3D con criterios sí. Propuesta en dos partes:
  1. Guardar en el borde (descripción o XData) los parámetros con que se creó: V, n, calzada, vehículo, L,
     reducción, tope, longitud de transición y fecha.
  2. Acción `actualizar` (o `crear_bordes_calzada` con `reemplazar` y sin parámetros): relee esos datos, el eje
     y su peralte, avisa qué cambió y rehace solo los bordes desactualizados. `listar_bordes_calzada` marca como
     «desactualizado» el borde cuyo eje o peralte cambió después de crearlo.

  Alternativa a estudiar: que el MCP genere el método DG-2018 (F46 con la L del vehículo, solo en el borde
  interior) dentro del XML de criterios y use el ensanchamiento dinámico nativo. Falta comprobar que Civil 3D
  desarrolla así la transición en la espiral o en el peralte (302.09.02) y que no reparte el sobreancho entre
  los dos bordes.
- **Explicar el XML:** el método «formula estandar» del XML de criterios (fórmula del Green Book en Civil 3D)
  usa `{w}` = ancho de carril en lugar del ancho del vehículo y sobredimensiona unos 1,4 m en calzadas de 2
  carriles (en R 550 dio 2,00 m contra 0,63 m de la F46). Añadirlo al aviso o a la documentación de la norma.

## 5. `ejecutar_comando`: modo LISP

`lisp: true` para enviar una expresión, no esperar a que empiece un comando y devolver su valor. Hoy hay que
añadir `(command "_.REGEN")` y leer el resultado de USERS1–3, o escribir un archivo en %TEMP%. Se usó para
borrar ejes y bordes, listar las vistas de perfil con su extensión y moverlas.

## 6. `crear_perfil_terreno_y_vista`: ubicación de la vista

La colocación automática pone la vista «a la derecha del eje», encima de la planta y la ortofoto, cuando el
dibujo tiene sus vistas en otra zona. Opción: colocar la vista junto a las vistas que ya hay en el dibujo, en
el primer hueco libre, o aceptar el nombre de una vista de referencia. Hoy se movieron con `_.MOVE` por LISP.
Junto con esto, `listar_vistas_perfil` como acción de lectura (nombre, eje, extensión) en una herramienta de
listado que ya exista, no una nueva.

## 6 bis. Corredores y ensamblajes: lo que faltó al armar las intersecciones (29/11/2026)

- **Fallo: `crear_ensamblaje` no inserta `Subassembly.LinkVertical`.** Da «Operation is not valid due to the
  current state of the object», incluso sola. Se resolvió con un PKT de un enlace vertical («EscalonIsleta»).
- **Copiar parámetros entre ensamblajes.** Al copiar los de un ensamblaje existente se perdieron los parámetros
  de lista por lado (`UseSuperelevation` = LeftLO/RightLO del carril, `UseSuperelevationSlope` de la berma): los
  carriles quedaron sin peralte. Propuesta: en `crear_ensamblaje`, una opción `copiar_de: {ensamblaje, pieza}` que
  copie todos los parámetros y ajuste por lado los de peralte, o un aviso cuando un LaneSuperelevationAOR queda
  con `UseSuperelevation` por defecto.
- **Regiones.** Faltan `borrar_region` (hoy, para dejar el anillo sin sección se deja una región de 1 cm) y
  `renombrar_region`. Además, `dividir_region` nombra las copias «R01 [Copiar] [Copiar]…»; mejor «R02», «R03»...
  Encaja en una sola herramienta `regiones` con acciones crear, dividir, rango, borrar y renombrar.
- **Corredor por plan.** Armar un corredor con 17 regiones obliga a unas 40 llamadas (crear, dividir, ensamblaje,
  frecuencias, objetivos, superficie, reconstruir). Propuesta: `crear_corredor` con `regiones: [{desde, hasta,
  ensamblaje | null, frecuencias, objetivos}]`, en una sola transacción y con simulación.
- **Eje sin peralte = carriles planos.** Un eje sin progresivas críticas deja BeginAlignment y EndAlignment en
  0 %, y LaneSuperelevationAOR pone el carril a 0 %. Hay que avisarlo en `crear_corredor`, y en `aplicar_peralte`
  dar una opción `solo_bombeo` que ponga el bombeo normal en el eje sin curvas de peralte.
- **Comprobar objetivos contra regiones (antes de reconstruir).** Los errores del visor de sucesos salieron de
  tres casos que se pueden calcular sin reconstruir: (1) el objetivo no cubre el PK de inicio o fin de la región
  (la isleta empieza 1 cm después que la región) y Civil 3D usa el ancho por defecto en ese PK; (2) el objetivo
  queda del lado contrario del eje o con desplazamiento 0 (carril de giro que nace con ancho 0); (3) dos objetivos
  encadenados se cruzan: borde de pavimento igual al borde de carril (±1 cm) y la berma ShoulderExtendAll queda con
  ancho negativo («El valor está en el lado equivocado… LeftMedianWidth»). Propuesta: acción `verificar` en
  `listar_objetivos` (o en la herramienta `regiones`) que trace la normal al eje cada 0,25 m y devuelva por región y
  pieza los PK sin objetivo, con lado equivocado y con ancho < 1 cm entre piezas encadenadas, y proponga los límites
  de región válidos. En la vía se resolvió con márgenes de 1 cm entre regiones y un ensamblaje «sin berma» en los
  ~25 m junto al anillo.
- **Borrar regiones: la API COM no lo permite.** `IAeccBaselineRegions` solo tiene `Item` (sin `Add`/`Remove`) y
  la línea base no tiene `RemoveRegion`. Para quitar el tramo de una glorieta hubo que borrar el corredor y
  rehacerlo copiando ensamblajes, objetivos y frecuencias de las regiones que se conservan (script `rehacer`).
  Propuesta: acción `rehacer` (o `borrar`) en la herramienta `regiones`, con la API .NET si expone el borrado, o
  con ese mismo flujo de copia: plan `[{region_vieja | null, desde, hasta}]`, copia de seguridad en JSON y
  reconstrucción al final.

## 6 ter. Glorietas nativas (Vehicle Tracking) — lo que se hizo a mano (29/11/2026)

- Las glorietas se crearon con `ROUNDABOUTCREATE` (Vehicle Tracking; «Crear glorieta» solo dibuja tres
  círculos). No hay API pública: se hizo con el puntero (computer use). Pasos que una herramienta debería
  cubrir, o al menos documentar en una receta:
  1. Centro, norma «Generic → Single Lane Roundabout», diámetro inscrito, isla central, delantal.
  2. Brazos con `ROUNDABOUTADDAPPROACH` sobre **líneas o polilíneas temporales** que siguen el eje de cada vía
     (si el eje curva, una polilínea de puntos cada 8–10 m hace que el brazo siga la curva).
  3. En propiedades (`ROUNDABOUTEDIT`): ancho de carril de entrada/salida, radios de entrada/salida del borde
     exterior, isleta separadora (longitud, desfases), cotas.
  4. **Cotas:** anillo con «Elevación definida por el usuario» + «Plano inclinado» (pendiente y dirección WCB
     de caída). Brazos con «Elevación e inclinación definidas por el usuario» en el punto de unión, tomadas de
     la rasante de diseño. Ojo con el signo: la «Inclinación (%)» es positiva cuando la vía **sube hacia la
     glorieta**. Arco de transición vertical: R 1220 (K 12,2) o 4000 según el caso; comprobar después la
     diferencia con la rasante (aquí quedó ≤ 12 cm).
  5. «Obra lineal» → crea alineamientos, perfiles y un corredor propio por glorieta.
- Trampas: `ROUNDABOUTREMOVEAPPROACH` con «Demasiadas entidades designadas» borró brazos de más; para designar
  la rotonda o las líneas hay que apagar las demás capas (se hizo con `vla-put-LayerOn` y se restauró).
- **Intersección en T (`_CreateIntersection`):** el asistente toma la P.K. 0+000 de la vía principal como punto
  de la T (la columna P.K. del asistente siempre muestra 0+000). Con un eje largo, los desfases y retornos salen
  en el sitio equivocado («Sin solución», retornos de longitud 0 o cruzados). Solución usada: un **eje auxiliar
  recto** del tramo de la T (copia de la tangente de la vía principal, con su rasante copiada cada 5 m) con
  `ReferencePointStation` tal que la P.K. 0 cae en la T; desplazado unos cm para que el asistente no detecte
  también el eje original, y el ramal prolongado esos cm para que **termine** sobre el auxiliar (si lo cruza, el
  asistente crea cuatro cuadrantes y falla). Retornos de tres centros: R1 55 / L1 17,25 / R2 18 / R3 55 /
  L3 17,25 (desplazamiento 1,80 m). Después se cambiaron los ensamblajes de Autodesk por los del proyecto.
- **`asignar_objetivos` con varios objetivos en el mismo parámetro:** cada elemento del lote reemplaza al
  anterior (y la verificación falla). El asistente pone dos objetivos al carril de los retornos (eje del ramal y
  borde de la vía principal). Se resolvió con una polilínea 3D en «L» con cotas como objetivo único. Propuesta:
  aceptar `objetivo` como lista (o `agregar: true`) para dejar varios objetivos, como hace Civil 3D.
- **Fallo: `pegar_superficie` informa error aunque pega.** Dice «origen_pegado: se pidió True y tiene False», pero la
  superficie destino sí toma los datos (comprobado con `cota_superficie`). Revisar cómo se detecta el pegado.
- **Superficies:** faltan crear una TIN vacía (`crear_superficie_tin` exige puntos; se usó un archivo «semilla»),
  añadir líneas de rotura desde polilíneas 3D o líneas características (no solo códigos de corredor) y añadir
  contornos a una TIN cualquiera (`agregar_contorno_superficie_corredor` solo sirve para corredores). Agrupar en
  una herramienta `superficie` con acciones crear / pegar / rotura / contorno.
- **Estilo de códigos del corredor:** no hay herramienta para cambiarlo (se hizo con la paleta de propiedades); con
  «Basic» el corredor no se ve en el estilo visual realista.
- Herramienta propuesta: `glorieta` con acciones `crear` (desde un JSON de parámetros, si alguna vez hay API, o
  generando un guion para el puntero) y `verificar_cotas` (comparar los perfiles «Niveles ajustados» de cada
  brazo con la rasante de diseño de la vía, como el script `chkz`).

## 7. Importar LandXML (herramienta nueva, pareja de `exportar_landxml`)

Pedida por el dueño el 29/11/2026. Caso: paquetes de objetivos de intersecciones, con decenas de alineamientos
de bordes, isletas, sardineles y anillos con su rasante en LandXML. Hoy se importan con `LANDXMLIN` y el cuadro de
diálogo a mano.

**Propuesta:** `importar_landxml` con:
- `ruta`;
- filtro de nombres;
- `tipo_alineamiento` (`miscelaneo`, `eje`, `desplazado`...);
- estilo, capa, sitio o sin sitio;
- si ya existe un nombre: `renombrar`, `omitir` o `error`;
- `simular`, que lista lo que traería: alineamientos, perfiles y superficies, con longitud y extensión.

Vía API, si existe (`LandXMLImport`), o leyendo el LandXML en el puente y creando cada alineamiento con
`Alignment.Create` + `AddFixedLine`/`AddFixedCurve`. Después, relectura y comparación con el archivo, con la
tolerancia de las coordenadas.

Podría unirse con `exportar_landxml` en una sola herramienta `landxml` con `accion: importar | exportar`.

## 8. Comparar ejes con la vía existente sobre la ortofoto (herramienta del puente)

**`comparar_con_ortofoto`:** una sola herramienta de lectura, en el puente (Python, PIL; no usa Civil 3D salvo
`pk_a_punto`), con dos modos:
- **`verificar`:** para un eje (y sus bordes) da, cada N m, los bordes del asfalto existente medidos en la
  ortofoto respecto al eje: desviación del centro, ancho y si los bordes del diseño caen dentro.
- **`trazar`:** propone el eje del asfalto existente: centros iterados, Douglas-Peucker y PI con el radio que
  mejor ajusta. Lo devuelve como `vertices` para `crear_alineamiento_desde_polilinea`.

Método que funcionó el 29/11:
1. Leer los JPG con su `.jgw` (WGS84 UTM).
2. Sacar franjas perpendiculares de ±7 m y tomar la mediana del gris en 4 m.
3. Detectar los bordes por el gradiente más fuerte a cada lado, iterar dos veces y filtrar los anchos fuera de
   5,8–7,7 m.

Precisión de ±0,2–0,4 m: bastó para realinear dos ejes y medir anchos de 6,3–7,2 m. Parámetros: carpeta del
mosaico, eje, rango, paso. El ECW necesita GDAL con el controlador ECW, que no está; los JPG sí.

## 9. Intersecciones: replicar las glorietas y la T de obra (para la 1.26; anotado el 30/11/2026)

Investigación del 30/11/2026 sobre Civil 3D 2027 y Vehicle Tracking 2027 (en la PC, con un inspector de metadatos y la
ayuda de Autodesk):

- **Asistente de intersecciones:** `Autodesk.Civil.DatabaseServices.Intersection` solo se lee (`IntersectionRoads`,
  `CivilDocument.GetIntersectionIds`); no hay `Create`. Sí se puede crear por API todo lo que genera el asistente:
  bordes (`Alignment.CreateOffsetAlignment`), ejes de acuerdo (`Alignment.Create` con `AlignmentType.CurbReturn` y una
  curva tangente a los dos bordes), sus rasantes y las regiones del corredor con sus objetivos.
- **Vehicle Tracking 2027 no tiene API pública.** `atra260_arx.arx`, `atra260_dbx.dbx` y `Ui.dll` son nativos;
  `atrc260_arx.dll` y `atrc260_crx.dll` son C++/CLI: sus tipos de glorieta (`JunctionRoundabout`, `JunctionArm`,
  `AVT_INTEROP.AVTRoundaboutData`...) son estructuras opacas y ningún comando se registra desde .NET. Los comandos
  (`RoundaboutCreate`, `RoundaboutAddApproach`, `RoundaboutEdit`, `RoundaboutRemoveApproach`...) están en el ARX y no
  tienen variante con guion. La web no muestra SDK. La importación de glorietas de InfraWorks (IMX) exige InfraWorks y
  un formato sin documentar: descartada.

### 9.1 Intersección en T: herramienta `interseccion` (acción `t`), todo por API

Entrada: eje principal, ramal, radios de los acuerdos, ensamblajes (vía, ramal, acuerdo) y superficie. Pasos:
1. Punto de cruce de los ejes (sin eje auxiliar ni P.K. 0+000: eso solo lo exigía el asistente).
2. Bordes de las dos vías si no existen (`crear_bordes_calzada`).
3. Ejes de acuerdo tangentes a los bordes con el radio pedido (comprobado contra la norma).
4. Rasante de cada acuerdo desde las cotas de los bordes de las dos vías en sus extremos.
5. Corredor: la vía principal partida en regiones (`regiones`), el ramal terminado en el borde y regiones de acuerdo
   con el ensamblaje de retorno, con los ejes de acuerdo como objetivos (sin polilíneas 3D en «L»).
6. `regiones verificar` y superficie.
Patrón de siempre: `simular`, copia, una entrada de Deshacer, relectura.

### 9.2 Glorietas de Vehicle Tracking: primero UI Automation, si no, una skill de puntero

Decisión del dueño (30/11/2026): **probar primero UI Automation**; si no funciona bien, pasar a la skill.

**Resultado (30/11/2026): UI Automation funciona** (desde .NET 10; la entrada de la línea de comandos va en la cola de
`ejecutar_comando`, no con UI Automation). El prototipo `herramientas-dev/InspectorUia` (`glorieta`) hizo una glorieta
de 3 brazos con niveles desde un JSON en 22,5 s, sin puntero. Informe y esbozo de la herramienta `glorieta` en
`herramientas-dev/informes/informe_prototipo_uia_glorietas_20261130.md`.

1. **Prototipo de UI Automation** (`System.Windows.Automation`, desde el plugin o el puente):
   - lanzar `ROUNDABOUTCREATE` y dar el centro y los brazos por la línea de comandos (coordenadas, handles);
   - leer el árbol de controles de cada cuadro de Vehicle Tracking (norma, «Niveles e inclinación», añadir y quitar
     brazos) y comprobar si se pueden rellenar y pulsar por nombre;
   - riesgo: `Ui.dll` es nativo y puede que sus controles no se publiquen en UI Automation. Si funciona, herramienta
     `glorieta` del MCP sin capturas de pantalla.
2. **Si no:** una skill «glorieta-vt» que pide el puntero solo para Civil 3D y lo usa solo en los cuadros de Vehicle
   Tracking (receta de `docs/receta_glorietas.md`); todo lo demás, con el MCP.
3. **En los dos casos, herramientas del MCP alrededor:**
   - antes: polilíneas de los brazos siguiendo la curva del eje, y cota e inclinación de cada brazo desde la rasante en
     el punto de unión, con el signo correcto (positivo = la vía sube hacia la glorieta);
   - después: `verificar_cotas` de cada brazo contra la rasante, recortar los corredores de las vías hasta los brazos
     (`regiones`) y `superficie desde_corredor` (secciones del corredor de la glorieta → puntos → TIN con contorno,
     informe `informe_uso_real_125_20261130.md` §3).
4. Reserva: generador de glorietas propio por API (anillo, brazos, islas y corredor), si nada de lo anterior sirve.
