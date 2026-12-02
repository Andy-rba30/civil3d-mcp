# Qué le falta al MCP para replicar un diseño geométrico completo (base de la 1.26)

Fecha: 02/12/2026. Versión instalada al escribirlo: **1.25.0** (commit `8b5fb75`).

## De dónde sale esta lista

Del uso real del MCP en un proyecto vial completo, entre el 28/11 y el 02/12/2026. El proyecto tiene:

- **Vía principal**: unos 4,5 km, con clotoides, peralte y sobreancho de la DG-2018.
- **Tres vías secundarias** y **dos glorietas** de Vehicle Tracking.
- **Una intersección en Y canalizada**, con boca, retornos, conector e isla.
- **Un puente existente** sobre un canal.
- **Superficies por capa y volúmenes** para el metrado.

Las fuentes son tres:

1. El registro del dibujo (`mcp_log.jsonl`):
   - Desde que se instaló la 1.25: unas 2 200 llamadas a `ejecutar_comando`, 2 a `ejecutar_codigo` y unas 300 000 lecturas de puntos sueltos.
   - Cada escritura se hizo con una herramienta, con LISP o con comandos.
2. El registro de cambios de la auditoría final del diseño (paquetes P1 a P8): lo que no se pudo hacer con el MCP y cómo se rodeó.
3. Las sesiones del 01 y el 02/12: terreno nuevo, imagen de fondo y región del puente.

En la PC del dueño, `ejecutar_codigo` está **desactivada**. Todo lo que no cubre una herramienta se hizo de tres formas:

- con LISP por `ejecutar_comando`;
- con comandos y cuadros de diálogo manejados con mensajes de Windows o UI Automation (la sesión de Windows estaba bloqueada);
- con scripts de Python fuera de Civil 3D.

Cada fila de la tabla es un hueco que hoy impide repetir el diseño **solo con herramientas del MCP**.

Criterio del dueño, que se mantiene: **no llenar el MCP de herramientas**. Lo que se pueda agrupar va como acción de
una herramienta existente (`superficie`, `regiones`, `editar_alineamiento`, `editar_rasante`, `landxml`...) o como
parámetro.

Leyenda de prioridad:

- **A**: sin esto no se puede replicar el diseño.
- **B**: se puede rodear, pero con LISP o cuadros de diálogo.
- **C**: comodidad o rendimiento.

---

## 0. Lo que ya cubre la 1.25 (no repetir)

- `regiones`: dividir, rango, renombrar, borrar, rehacer y verificar.
- `superficie`: crear, pegar, rotura, contorno y quitar_contorno, en TIN.
- `editar_alineamiento` y `editar_rasante` (incluida `reproyectar`).
- `landxml`: exportar con el cuadro de Civil 3D; importar sin espirales.
- `comparar_con_ortofoto`.
- `ejecutar_comando` con `lisp: true`.
- `crear_ensamblaje` con `copiar_de`.
- Varios objetivos en un mismo parámetro.
- `aplicar_peralte` con `pis`, `reemplazar` y `solo_bombeo`.
- `crear_bordes_calzada` con `reemplazar` y `actualizar`.

Se usaron en obra y funcionaron. El 02/12, por ejemplo, la región de un puente se hizo entera con herramientas:

1. `crear_ensamblaje` con `copiar_de`: carriles y bermas recortadas, sin talud.
2. `regiones dividir` dos veces.
3. `asignar_ensamblaje_region`.
4. `reconstruir_corredor`.

---

## 1. Matriz de brechas por paso del flujo

| # | Paso del flujo | Qué se hizo en obra | Qué falta en el MCP | Prior. |
|---|---|---|---|---|
| 1.1 | **Terreno desde un DEM** (GeoTIFF de dron, 7,6 millones de puntos) | `ejecutar_codigo` (cuando estaba activa) para ver cómo estaba hecha la superficie y cambiarle los datos | `superficie` acción `dem`: añadir o reemplazar un archivo DEM en una TIN (buscar en el catálogo `TinSurface.DEMFilesDefinition` / `AddDEMFile`; si no está confirmado, «por verificar»), con simulación (extensión y número de puntos) y reconstrucción | A |
| 1.2 | Terreno: **reemplazar los datos** de una superficie que usan muchos objetos (corredores, VOL), sin borrarla | Igual que 1.1 | Acción `reemplazar_datos` (archivo de puntos o DEM nuevo, sin recrear la superficie ni romper referencias) | A |
| 1.3 | Terreno: **parche local** (tablero de un puente que el DEM no tenía) | Script externo que reclasificó y reinterpoló el GeoTIFF | Rotura con cota fija desde una polilínea cerrada y una cota (o un plano): `superficie rotura` con `cota` o `plano` | C |
| 1.4 | `crear_superficie_tin` con archivo de puntos | Falló: «No existe el formato 'PNEZD (comma delimited)'» | Elegir el formato por su nombre interno o crearlo; la lista de formatos ya viene en el error | B |
| 2.1 | **Imagen de fondo** georreferenciada (ECW/JPG con `.jgw`) | `_.-IMAGE _P` por `ejecutar_comando` para cambiar la ruta de una imagen perdida | `imagen` (listar, insertar con su archivo de georreferencia, cambiar ruta). Lectura de `ACAD_IMAGE_DICT` | B |
| 3.1 | **Eje con clotoides** (vía principal con curvas espiral-circular-espiral) | Hecho con la interfaz antes de la 1.20; `listar_pis` ya las lee (1.24.1) | `crear_alineamiento_desde_polilinea` y `editar_alineamiento` con espirales de entrada y salida por PI (`longitud_espiral` o `parametro_a`). Confirmar con el catálogo cómo se añaden (`AddFixedSCS`/`AddFreeSCS` u otras) | A |
| 3.2 | **Importar LandXML con espirales** | La rasante sí; el eje no (el importador lo rechaza). Se escribió un LandXML propio con las lecturas | `landxml importar` con `Spiral` (clotoide); `landxml exportar` **sin cuadro de diálogo** (escribir el LandXML desde las lecturas en el puente: tangentes, arcos, clotoides, PVI) | A |
| 3.3 | `landxml exportar` | El cuadro «Guardar» de LANDXMLOUT no aceptó entrada sin pantalla: terminó sin archivo | Igual que 3.2: exportación propia, sin cuadro | A |
| 4.1 | **Editar perfiles de tipo bordillo de retorno** (`CurbReturnProfile`) y **«Niveles ajustados»** de las glorietas | COM por LISP: se borran las entidades del perfil y se crean tangentes `AddFixedTangent` cada 1 m (54, 67 y 6–14 PVI) **en el mismo objeto**, para no romper objetivos | `editar_rasante reemplazar` que acepte cualquier tipo de perfil de diseño y reescriba **en el mismo objeto** (sin crear otro), con la lista de PVI | A |
| 4.2 | **Rasante calculada desde un plano** (bordillo = rasante + peralte × desplazamiento; plano de la intersección) | Script que muestreó `pk_a_punto` y `cota_superficie` y escribió los PVI | `editar_rasante` acción `desde_plano` o `desde_superficie` (cota de una superficie o de rasante + pendiente transversal a lo largo de un eje, cada N m) | B |
| 5.1 | **Polilínea 3D objetivo** sobre el borde real de una berma (Z = rasante + p(pk) × 8,40 m, cada 0,25 m) | LISP `entmake` con vértices calculados fuera | Herramienta o acción para crear una polilínea 3D o línea característica **a lo largo de un eje** con desplazamiento y cota de: superficie, rasante + peralte, o código de corredor | A |
| 5.2 | Polilíneas 2D cerradas para contornos (huella de pavimento, islas, cajón, puente) | LISP `entmake` | Mismo punto que 5.1 en 2D: `vertices` → polilínea cerrada en una capa, o directamente `poligono: [[x,y],...]` en `superficie contorno` | B |
| 6.1 | **Sobreancho con transición de entrada y salida distintas** | Paleta «Parámetros de desfase» manejada con mensajes de Windows | `crear_bordes_calzada` con `transicion_entrada` y `transicion_salida`; acción para **editar una región de ensanchamiento existente** sin rehacer el borde (los objetivos del corredor siguen apuntando a él) | B |
| 7.1 | **Cambiar un subensamblaje por su versión nueva** (PKT del bordillo P3) en todos los ensamblajes que lo usan | `_AECCCHANGESUBASSEMBLY` (17 veces), `_AECCREPLACESACSUBASSEMBLYPATHS`, `_AECCUPDATEALLSUBASSEMBLIES`, con cuadros manejados por mensajes | `reemplazar_subensamblaje`: en un ensamblaje (o en todos los que usan una clase o PKT), cambiar la pieza por otra conservando enganche, lado, grupo y parámetros comunes; y `rutas_pkt` (listar y reenlazar rutas de PKT) | A |
| 7.2 | `cambiar_parametros_subensamblaje` con valores no exactos | Error «se pidió 1.4999 y tiene 1.5»: Civil 3D redondea | Tolerancia por tipo de parámetro (o leer el valor redondeado y avisar, sin fallar) | C |
| 7.3 | `crear_ensamblaje` sin estilo por defecto | Aviso: «No se encontró el estilo por defecto»; queda el de Civil 3D | Usar el estilo de un ensamblaje existente (`estilo_de: <ensamblaje>`) | C |
| 8.1 | **Contorno en una superficie de volumen** (ocultar el puente en los VOL) | `superficie contorno` la rechaza («es TinVolumeSurface»). Se ocultó en las superficies de origen | `superficie contorno` también en `TinVolumeSurface` (confirmar `BoundariesDefinition` en el catálogo) | A |
| 8.2 | **Elevar o bajar una superficie** (tope de base −0,08, tope de subbase −0,28) | `_RaiseLowerSurface` por comando | `superficie` acción `elevar` (`RaiseSurface` si está en la API; si no, la operación de la definición) | A |
| 8.3 | **Quitar una operación de la definición** (pegados viejos, elevar/bajar antiguo, contornos «Explanación») | Cuadro Propiedades de superficie › Definición, con UI Automation | `superficie` acción `quitar_operacion` (índice o tipo de la lista de operaciones), con relectura. Hoy solo existe `quitar_contorno` | A |
| 8.4 | **Superficie desde las secciones de un corredor** (glorietas de Vehicle Tracking, que no dan Top útil) | Script: secciones → puntos → TIN con contorno | `superficie desde_corredor` (propuesto en PENDIENTES §9.2) | B |
| 8.5 | **Huella de pavimento** para recortar las capas (polilínea exterior e islas) | Scripts externos (`w_capas.py`, `w_huella.py`) con las secciones | Acción que construya la huella desde los códigos ETW/EPS de los corredores (exterior + islas) como polilíneas cerradas | B |
| 8.6 | Contorno de ocultar después de uno exterior | `SurfaceException: Failure` en algunos casos | Revisar el orden de las operaciones y explicar el error | C |
| 9.1 | **Medir superposiciones y costuras** entre corredores (cada m² lo modela un solo corredor) | Malla de 1 m con `cota_superficie`: decenas de miles de llamadas | Lectura en lote (ver 12.1) y acción `verificar_costuras` (diferencia de cota entre Top de corredores en una franja) | B |
| 9.2 | **Reconstrucción automática** de un corredor | LISP (propiedad COM) | Parámetro en `estado_corredor` o `regiones` (`reconstruir_automatico`) | C |
| 9.3 | Corredor con varias líneas base creadas por el asistente | `regiones verificar` exige `linea_base`; no se pueden borrar líneas base | Quitar líneas base (`Baselines.Remove` si existe en .NET) y `verificar` de todas las líneas base de una vez | C |
| 10.1 | **Intersección en Y o en T** (boca, retornos de tres centros, carril central de giro, aceleración) | Asistente `_CreateIntersection` sobre un eje auxiliar, y después a mano: regiones partidas, ensamblaje vacío de 1 cm, objetivos | `interseccion` (PENDIENTES §9.1) para la T **y la Y canalizada**: bordes, ejes de acuerdo `CurbReturn`, sus rasantes y regiones con objetivos | A |
| 10.2 | **Glorietas de Vehicle Tracking** | Puntero y cuadros; cotas de los brazos en «Niveles e inclinación» | PENDIENTES §9.2: prototipo de UI Automation o skill; más `verificar_cotas` | A |
| 11.1 | **Listas de materiales (QTO)** y metrado por capa | No se crearon: `QTOMaterialList` solo existe en .NET y el cuadro `_AeccComputeMaterials` no se pudo llenar. El metrado salió de los VOL (área × espesor) | `materiales`: crear la lista con criterio desde los VOL o las superficies por capa, y leer la tabla por progresivas | B |
| 12.1 | **Lecturas en lote**: ~157 000 `cota_superficie` y ~98 000 `pk_a_punto` en cuatro días (25 000 fuera de la superficie) | Bucle de llamadas sueltas, ~10 ms cada una | `cota_superficie` con `puntos: [[x,y],...]` y varias `superficies`; `pk_a_punto` con `pks`/`desplazamientos`; las dos en el puente sin pasar uno a uno por el plugin | B |
| 12.2 | **Operaciones largas** (reconstruir un VOL contra un terreno de 7,6 M de puntos) | El cliente cortó por tiempo (httpx `ReadTimeout`) aunque Civil 3D terminó | `timeout_s` por herramienta en el puente para `reconstruir_*`, o respuesta «en curso» con consulta posterior | B |
| 12.3 | **`ejecutar_codigo` desactivada** en el uso real | Todo lo de arriba se rodeó con LISP o cuadros | Mantenerla desactivada, pero que lo que se hizo con ella o con LISP tenga herramienta (es lo que pide esta lista) | — |
| 13.1 | **Cuadros y tablas** (curvas verticales, elementos de curva, peralte) para planos | Pendiente en el proyecto | Fuera del alcance de la 1.26; anotar para después | C |
| 14.1 | **Inventario y comparación de dibujos** | No existe: para comparar hubo que leer herramienta por herramienta | `inventario_dibujo` (lectura que vuelca a JSON ejes, PI, perfiles, PVI, peralte, bordes, ensamblajes, corredores, regiones, objetivos, superficies con su definición, VOL con volúmenes, líneas de muestreo) y `comparar_inventarios` en el puente, con tolerancias. **Es la base de la prueba de réplica** (ver `VALIDACION_126_REPLICA.md`) | A |

---

## 2. Correcciones vistas en el uso de la 1.25

- `superficie contorno` sobre una superficie de volumen: rechazo correcto según su contrato, pero el caso existe (8.1).
- `cambiar_parametros_subensamblaje`: falla por el redondeo de Civil 3D (7.2).
- `crear_superficie_tin`: el formato de puntos por nombre en inglés no existe en un dibujo en español (1.4).
- `regiones verificar` en un corredor de varias líneas base obliga a nombrar cada una (9.3).
- Cliente del puente: `ReadTimeout` en reconstrucciones largas (12.2).
- `crear_ensamblaje`: aviso de estilo por defecto no encontrado (7.3).

## 3. Orden propuesto para la 1.26

1. **14.1 `inventario_dibujo` + `comparar_inventarios`.** Sin esto no se puede medir la réplica.
2. **Terreno y datos:** 1.1, 1.2 y 3.1–3.3 (ejes con clotoides y LandXML sin cuadro).
3. **Superficies:** 8.1, 8.2, 8.3, 5.1 y 5.2.
4. **Perfiles:** 4.1 y 4.2.
5. **Ensamblajes:** 7.1.
6. **Intersecciones:** 10.1. La 10.2 queda con UI Automation o skill, como está decidido.
7. **Lote y tiempos:** 12.1 y 12.2.
8. Lo demás (B y C) si sobra tiempo.

Cada punto sigue las reglas del repositorio: plan antes de código, `Escritura.cs`, simular, copia, una entrada de
Deshacer, relectura, miembros de la API confirmados en el catálogo o anotados «por verificar», y pruebas del núcleo
en la nube.

---

## 4. Estado tras la 1.26.0 (02/12/2026)

Hecho en la rama `tarea/1.26-replica-diseno` (sin probar en Civil 3D: compilado contra sustitutos y contra las DLL reales
de Civil 3D 2027 sin instalar, con las pruebas del núcleo, del puente y del evaluador). Cada fila tiene sus pasos en la
parte A de `VALIDACION_126_REPLICA.md` (letra entre paréntesis).

| # | Prior. | Estado | Herramienta o acción |
|---|---|---|---|
| 14.1 | A | hecho (I) | `inventario_dibujo` (plugin, nueva) y `comparar_inventarios` (puente, nueva) |
| 1.1 | A | hecho (S) | `superficie` `accion=dem` |
| 1.2 | A | hecho (S) | `superficie` `accion=reemplazar_datos` (`metodo` `nombre` o `quitar_y_anadir`) |
| 3.1 | A | hecho (E) | `crear_alineamiento_desde_polilinea` y `editar_alineamiento reemplazar` con `longitud_espiral`, `parametro_a` y `espiral_entrada`/`espiral_salida` por PI (`AddFreeSCS`) |
| 3.2 | A | hecho (E) | `landxml` `accion=importar` con espirales (clotoides entre rectas) |
| 3.3 | A | hecho (E) | `landxml` `accion=exportar` sin cuadro (`metodo=api` por defecto; `metodo=cuadro`, lo de antes) |
| 8.1 | A | hecho (S) | `superficie` `contorno` y `quitar_contorno` en superficies de volumen |
| 8.2 | A | hecho (S) | `superficie` `accion=elevar` |
| 8.3 | A | hecho (S) | `superficie` `accion=operaciones` (lectura), `quitar_operacion` y `activar_operacion` |
| 5.1 | A | hecho, salvo «código de corredor» (P) | `polilinea` (herramienta nueva): `accion=vertices` y `accion=desde_eje` con cota de superficie, rasante (+ peralte o pendiente transversal) o constante |
| 5.2 | B | hecho (S, P) | `superficie` `contorno` con `vertices`; `polilinea` `accion=vertices` con `cerrada` |
| 4.1 | A | hecho (R) | `editar_rasante` con `mismo_objeto` (y `metodo` `clear` o `remove_at`) |
| 7.1 | A | hecho, salvo `rutas_pkt` (N) | `crear_ensamblaje` `accion=reemplazar_pieza` (`Assembly.ReplaceSubassembly`) |
| 10.1 | A | **pendiente** | Intersección en T o en Y por API: no entró en esta sesión |
| 12.2 | B | en parte | `inventario_dibujo`, `superficie` y `polilinea` en `HERRAMIENTAS_LARGAS` (300 s); falta `timeout_s` por llamada en el puente |

Herramientas: 69 del plugin (dos nuevas: `inventario_dibujo` y `polilinea`) y 7 del puente (una nueva:
`comparar_inventarios`), 76 en total.

### Brechas que siguen abiertas

- **A**: 10.1 (intersección en T o en Y por API; plan en `PENDIENTES_PROXIMA_VERSION.md` §9.1: no hay `Intersection.Create`
  en la API .NET, sí `Alignment.CreateOffsetAlignment`, `AlignmentType.CurbReturn` y `Alignment.CreateConnectedAlignment`);
  10.2 (glorietas de Vehicle Tracking: UI Automation o skill, como está decidido); el resto de 7.1 (`rutas_pkt`: listar y
  reenlazar las rutas de los PKT, y actualizar todas las piezas); el resto de 5.1 (polilínea desde un código de corredor).
- **B**: 1.4, 2.1, 4.2, 6.1, 8.4, 8.5, 9.1, 11.1, 12.1 y 12.2 (`timeout_s` por llamada en el puente).
- **C**: 1.3, 7.2, 7.3, 8.6, 9.2, 9.3 y 13.1.

## 5. Riesgos de la 1.26.0 que decide la validación en Civil 3D

Lo que los agentes que escribieron cada bloque no pudieron comprobar sin Civil 3D. Si un paso ★ de la parte A falla,
empezar por aquí.

### Superficies (B-1.1, 1.2, 8.1, 8.2, 8.3, 5.2)

1. **`DEMFileName` / `PointFileName` escribibles** según el catálogo, pero no se sabe si Civil 3D vuelve a leer el archivo al
   reconstruir o si el `set` se ignora. Si al releer sigue el viejo, la herramienta da error y propone `metodo=quitar_y_anadir`;
   si el `set` no hace efecto ni en la misma transacción, el error sale antes de confirmar y no cambia nada.
2. **`MoveUp`**: se supone que «arriba» es hacia el índice 0 (el orden de la definición en Propiedades de superficie). Si es al
   revés, la relectura falla por `firma` (paso 7) con el dibujo ya cambiado (hay copia y `_.UNDO 1`); la corrección sería
   `MoveDown` o `SwapAt`.
3. **Polígono de `vertices` cerrado**: se pasa a `AddBoundaries(Point2dCollection, ...)` con el primer vértice repetido al final.
   No se sabe si Civil 3D lo quiere abierto; si lo rechaza, quitar el vértice de cierre en `PoligonoContorno.Cerrado`. No se
   comprueba si el polígono se corta a sí mismo.
4. **Formato del archivo de puntos** en `quitar_y_anadir`: se busca por el nombre del `FileFormat` de la operación vieja entre
   los formatos del dibujo; si no aparece, se usa el objeto leído de la operación vieja después de quitarla (podría no ser válido).
5. **DEM grandes**: `Rebuild` de un DEM de millones de puntos puede pasar de los 120 s; `superficie` ya está en
   `HERRAMIENTAS_LARGAS` del puente, pero por `curl` hay que pasar `timeout_s`. La simulación no lee el DEM (no hay número de
   puntos previsto).
6. **Extensiones de DEM** (.tif, .tiff, .dem, .asc, .adf, .flt, .dt0–.dt2): sacadas de la ayuda de Civil 3D, sin confirmar en la
   2027; fuera de la lista solo hay aviso.
7. **`elevar`** exige una TIN al día y con puntos (si está desactualizada, error que pide `reconstruir_superficie`), porque la
   comprobación compara la cota mínima y máxima antes y después. En superficies con contornos que recortan, el desplazamiento
   de las dos cotas debería seguir siendo exacto; si no, la herramienta responde error tras escribir (deshacer con `_.UNDO 1`).
8. **`quitar_operacion`** admite cualquier superficie y cualquier operación salvo `desde_corredor`; quitar el pegado o el único
   DEM deja la superficie sin esos puntos (hay aviso). En una superficie de corredor, solo se ha protegido esa operación.
9. **`n_dem` y `ultimo_dem`** se leen de `DEMFilesDefinition` (Count e indexador) suponiendo que el último índice es el DEM
   recién añadido.

### Ejes con clotoides y LandXML (B-3.1 a 3.3)

- **`AddFreeSCS` no se ha ejecutado nunca** desde el plugin: puede que el orden de `spiral1Param`/`spiral2Param` sea otro,
  que no acepte 0 en una de las dos (paso 6) o que con `isGreaterThan180 = false` falle en deflexiones grandes. La
  relectura lo detecta (error sin reintentar, la transacción se descarta).
- **Valores de `SpiralParamType` y `SpiralType`**: el catálogo no los trae; en la DLL de 2027 están `Length` y `Clothoid`
  (leídos con `InspectC3D` al integrar). El plugin los busca por nombre al ejecutar.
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

### Polilíneas (B-5.1)

- **Interpolación del peralte.** El núcleo interpola linealmente entre progresivas críticas; Civil 3D puede suavizar (`GetCrossSlopeAtStation` con `applySmoothing`). La polilínea sigue la interpolación lineal; `comprobacion_peralte` mide la diferencia en 10 vértices. Si sale aviso, decidir si conviene usar la lectura de Civil 3D en cada vértice.
- **Segmento por defecto.** Se elige el «Out…Lane» del lado. En vías divididas o con arcén con su propio peralte puede no ser el que se quiere: pasar `segmento`.
- **Modelo de cota.** Z = rasante + p × \|d\| supone el giro en el eje y una sola pendiente hasta el desplazamiento (es lo que se hizo en obra con 8,40 m). Con giro en el borde o con arcén de otra pendiente, la cota real es distinta.
- **Desplazamientos grandes en curvas cerradas** (desplazamiento mayor que el radio del lado interior): `PointLocation` da puntos que retroceden y la polilínea se cruza; no se comprueba.
- **Relectura después de confirmar.** Como en las demás creaciones, si la relectura falla la polilínea ya está escrita: el error lo dice y `_.UNDO 1` la quita. El recorrido de vértices de `Polyline3d` está por verificar (hay respaldo con `EndParam`).
- **Rendimiento.** Con 100 000 vértices (10 km cada 0,1 m) se calculan dos veces (comprobación previa y escritura) y la respuesta puede acercarse a los 120 s del puente; al integrar se añadió `polilinea` a `HERRAMIENTAS_LARGAS` (300 s).
- **Sin vínculo dinámico.** Si cambian el eje, la rasante o el peralte, hay que volver a crear la polilínea y reasignar el objetivo.
- **Capa.** El nombre se valida con una lista de caracteres prohibidos (no con `SymbolUtilityServices.ValidateSymbolName`); no se mira si la capa está apagada, inutilizada o bloqueada.
- **Coordenadas.** Los vértices se escriben en el SCU (WCS); `Polyline.Normal` queda por defecto (0, 0, 1).
- **Huecos con `omitir_sin_cota`.** Los vértices quitados dejan un tramo recto entre los dos vecinos con cota.
- `desde` debe ser menor que `hasta`: la polilínea va siempre en el sentido de las progresivas.

### Rasante en el mismo objeto (B-4.1)

- **`Clear()` no probado.** Puede que Civil 3D no deje vaciar un perfil de bordillo de retorno (ligado a la intersección)
  o los «Niveles ajustados» de Vehicle Tracking, o que `PVIs.Count` no quede en 0. En los dos casos el plugin responde
  error **sin escribir nada** (la transacción se descarta) y, con `clear`, propone `metodo: "remove_at"`.
- **`AddPVI` sobre un perfil vaciado** (no recién creado) está por verificar; la 1.25.0 anotó que `AddPVI` falla «más allá
  del final» de un perfil con PVI. Vacío debería comportarse como uno nuevo de `CreateByLayout`.
- **Regeneración**: si después se actualiza la intersección o la glorieta (cambiar sus parámetros, «Actualizar»), Civil 3D
  puede volver a generar esos perfiles y deshacer el cambio. Pasaba igual con el LISP de obra.
- **Tipos de perfil**: al integrar se leyeron los valores de `ProfileType` en la DLL (`EG`, `FG`, `Superimposed`, `File`,
  `CorridorFeature`, `OffsetProfile`, `CurbReturnProfile`): se rechazan `EG` y los tres que salen de otro objeto. `File`
  y el tipo de los «Niveles ajustados» de Vehicle Tracking (sin ver) se aceptan con `mismo_objeto`.
- **Curvas circulares**: la relectura compara fin − inicio (longitud horizontal) con la pedida ±0,01. Si
  `AddFreeCircularCurveByPVIAndLength` mide la longitud a lo largo del arco, una curva larga con pendientes fuertes podría
  dar un error falso después de escribir (se deshace con `_.UNDO 1`). Con parábolas no pasa.
- **Eje de un retorno**: el plugin busca los ejes con `CivilDocument.GetAlignmentIds()`; si los de una intersección no
  salen en `listar_alineamientos`, `editar_rasante` no los alcanza (duda para el paso 8).
- **Listas densas**: con cientos de PVI la simulación devuelve `pvis`, `tramos` y `curvas` enteros (respuesta grande) y
  la escritura hace un `AddPVI` por PVI; 55 a 70 PVI (lo de obra) no debería notarse.
- **Código compartido**: `ConstruirRasante` (también lo usa `editar_alineamiento` `reemplazar`) llama ahora a
  `RellenarRasante`, con los mismos mensajes. `crear_rasante` conserva su propio relleno (mensajes más largos); unificarlo
  sería otra tarea.
- **Sin `mismo_objeto`** el camino de la 1.25.0 no cambia para las rasantes FG; un perfil que no es FG pasa de «solo
  edita rasantes FG» a un error que pide `mismo_objeto: true`.

### Reemplazar una pieza de ensamblaje (B-7.1)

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
