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
