# Diseño: crear ensamblajes desde el MCP (1.23.0)

Fecha: 28/11/2026. Estado: borrador con las decisiones del dueño incorporadas; pendiente de su aprobación final.

## 1. Para qué

Hoy el flujo vial del MCP se detiene antes del corredor: `crear_corredor` necesita un ensamblaje que ya exista y, si no
hay, pide a la persona que lo arme a mano en Civil 3D con la paleta de herramientas (sección 2b de
`INSTRUCCIONES_AGENTE.md`, regla 1: «lo manual va antes»). El objetivo es que el agente pueda **armar la sección tipo
él mismo** con las piezas de la paleta de Civil 3D (carril, berma, cuneta, talud...), con sus medidas, y que eso sea un
paso más del flujo, con simulación, confirmación, copia de seguridad, una sola entrada de Deshacer y verificación, como
las demás herramientas de creación.

## 2. Objetivos, no objetivos y antiobjetivos

**Objetivos (1.23.0)**
- Crear un ensamblaje nuevo con piezas de la paleta instalada de Civil 3D 2027 (catálogo métrico), a la izquierda y a la
  derecha, cada pieza enganchada a la anterior, con los parámetros pedidos, en **una sola llamada**.
- Cambiar parámetros de piezas de un ensamblaje que ya existe (también uno hecho a mano).
- Consultar qué piezas ofrece la paleta y qué parámetros tiene cada una, para que el agente no invente nombres.
- Integrarlo en el flujo vial como paso 4b, entre la rasante y el corredor.

**No objetivos (quedan para versiones siguientes)**
- Subensamblajes PKT (Subassembly Composer): importar un `.pkt` ya hecho y, más adelante, generarlo con código.
- Biblioteca de ensamblajes propios (enfoque B, `AssemblyCollection.ImportAssembly`).
- Ensamblajes desplazados (`OffsetAssembly`), ensamblajes de intersección y borrar o reordenar piezas.
- Verificar la sección contra la DG-2018 (anchos mínimos de carril y berma, bombeo, taludes): candidata para una tarea
  del puente aparte, como `verificar_norma`.

**Antiobjetivos (sería un fracaso aunque funcione)**
- Que el agente invente nombres de piezas o de parámetros: todo nombre se comprueba contra la paleta instalada o contra
  la pieza ya creada, y un nombre desconocido es error con la lista de los válidos.
- Que una llamada deje un ensamblaje a medias: o se crea entero y verificado, o no queda nada (la transacción se
  descarta).
- Que cambie un ensamblaje que usa un corredor sin avisar: los corredores que lo usan quedan desactualizados.
- Un camino de escritura propio: todo pasa por `Escritura.Ejecutar` / `Escritura.CrearObjeto` (regla 4 de `CLAUDE.md`).
- Necesitar `ejecutar_codigo` activado.

## 3. Enfoques considerados

| Enfoque | Qué es | A favor | En contra |
|---|---|---|---|
| **A (elegido por el dueño)** | Herramientas nuevas del plugin que importan piezas de la paleta (`SubassemblyCollection.ImportStockSubassembly`), las enganchan (`Assembly.AddSubassembly`) y escriben sus parámetros | Cualquier sección de la paleta; encaja con simular y verificar; sin código libre | La de más código y más validación en Civil 3D |
| B | Biblioteca de ensamblajes tipo copiados al dibujo (`AssemblyCollection.ImportAssembly`) | Poco riesgo | Solo secciones ya armadas a mano |
| C | Recetas con `ejecutar_codigo` | No cambia el plugin | Obliga a activar el código libre; protege menos |

El dueño eligió A el 28/11/2026. B queda como complemento posible y los PKT como segunda versión.

## 4. Herramientas nuevas

Nombres en español y `snake_case`, parámetros `string`/`number`/`boolean`/`json`, todas con `pedido` (regla 4).

### 4.1 `listar_paleta_subensamblajes` (lectura)

Lee los catálogos de herramientas instalados (`.atc` de `%ProgramData%\Autodesk\C3D 2027\<idioma>\Tool Catalogs\Road
Catalog\`, solo los métricos y sin los VBA; en la PC del dueño hay una sola carpeta de idioma, `esp`. Si hubiera varias,
se usa la del idioma de Civil 3D en marcha y las clases repetidas se muestran una vez) y devuelve, por pieza: nombre visible, clase interna
(`Subassembly.BasicLane`), categoría (Básicos, Carriles, Bermas, Taludes, Genéricos...) y descripción si el catálogo la
trae.

- Parámetros: `categoria` (opcional), `buscar` (texto opcional sobre nombre o clase).
- La lectura del XML vive en `ArbaMcp.Nucleo` y se prueba sin Civil 3D con un `.atc` de ejemplo **inventado** (no se
  copia ningún catálogo de Autodesk al repositorio, regla 7).
- Con `parametros=true` y una sola pieza (`clase`), importa la pieza en una transacción que se **aborta** y devuelve sus
  parámetros (clave, nombre visible, tipo, valor por defecto y opciones de lista), con la misma forma que
  `parametros_detalle` de `listar_ensamblajes`. No deja copia, Deshacer ni objeto. Si importar en una transacción
  abortada deja rastro en el dibujo (por verificar), esta opción se retira y los parámetros se ven al simular
  `crear_ensamblaje`.

### 4.2 `crear_ensamblaje` (escritura, creación)

Crea un ensamblaje nuevo con sus piezas en una transacción, una entrada de Deshacer y una copia de seguridad.

Parámetros:

| Parámetro | Tipo | Qué es |
|---|---|---|
| `nombre` | string | Nombre del ensamblaje nuevo; error si ya existe |
| `piezas` | json | Lista ordenada de piezas (ver abajo) |
| `punto_insercion` | json `[x, y]` | Opcional; si falta, a la derecha de lo dibujado, como la vista de perfil en `crear_perfil_terreno_y_vista` |
| `tipo` | string | Opcional; el `AssemblyType` (por defecto el de Civil 3D) |
| `simular` | boolean | Por defecto true en el uso del agente (regla del flujo) |

Cada elemento de `piezas`:

```json
{ "id": "carril_d", "clase": "Subassembly.BasicLane", "lado": "derecha",
  "engancha_en": "eje", "parametros": { "Width": 3.6, "Default Slope": -0.02 } }
```

- `clase`: tal como la da `listar_paleta_subensamblajes`; si no está en la paleta, error con las parecidas.
- `lado`: `izquierda` o `derecha` (`Subassembly.Side`); se ignora con aviso si la pieza no tiene lado (`HasSide`).
- `engancha_en`: `eje` (marcador del ensamblaje: empieza un grupo nuevo) o el `id` de una pieza anterior; por defecto
  la pieza anterior del mismo lado, o `eje` si es la primera de ese lado. El punto de enganche es el que Civil 3D usa al
  enganchar desde la paleta; la forma de elegir otro punto (`punto`, por código o por índice de `Subassembly.Points`) se
  decide en la validación.
- `parametros`: por **clave interna** (la de `parametros_detalle`, que no cambia con el idioma) o por nombre visible;
  un nombre que la pieza no tiene es error con la lista de los válidos; las listas aceptan la opción por valor o por
  etiqueta. Las pendientes, en las unidades que use la pieza (se documentan al validar; la API de perfiles usa tanto
  por uno).

Flujo dentro de `Escritura.CrearObjeto`:
1. **Antes**: nombre libre; cada clase en la paleta; enganches válidos (sin ciclos, sin ids repetidos ni posteriores).
2. **Previsión**: el ensamblaje previsto (grupos, piezas, lados, parámetros pedidos).
3. **Crear**: `AssemblyCollection.Add(nombre, tipo, punto)`; por pieza, `ImportStockSubassembly(nombre, clase, punto)`,
   `Side`, parámetros (`ParamDouble.Value` y sus equivalentes Long, String y Bool) y `Assembly.AddSubassembly(id)` para
   la primera de un grupo o `AddSubassembly(id, punto)` para las siguientes; capa de ensamblajes de la configuración del
   dibujo, como hace `crear_corredor` con la de corredores.
4. **Después y verificar**: relee el ensamblaje con la misma función que `listar_ensamblajes` y comprueba número de
   grupos y de piezas, clase, lado, enganche y cada parámetro pedido (±0,0001). Si algo no coincide, error y la
   transacción se descarta; no se reintenta.
**Simulación (decisión del dueño, 28/11/2026)**: la simulación **importa las piezas** en una transacción que se aborta,
para mostrar todos sus parámetros reales y sus valores por defecto antes de crear nada. Como `ejecutar_codigo`, corre en
contexto Documento con bloqueo de escritura, así que deja su propia entrada en Deshacer y hace copia de seguridad; la
respuesta lo dice. Es una excepción documentada a la regla 3 de `CLAUDE.md`, que debe quedar escrita en el contrato.

**Parámetros no indicados (decisión del dueño)**: el agente muestra en la simulación los parámetros que el usuario no
dio, con el valor por defecto de Civil 3D, y le pregunta por ellos. Si el usuario aprueba sin dar valores, se usan los
valores por defecto de Civil 3D. La respuesta separa siempre los parámetros pedidos de los que quedaron por defecto.

5. **Respuesta**: el bloque de `listar_ensamblajes` del ensamblaje nuevo, más los parámetros que quedaron por defecto
   (para que el agente los muestre) y los avisos: un talud que necesitará objetivo de superficie; con un eje que tiene
   peralte, un carril sin `UseSuperelevation` (se reutiliza `CarrilesPeralte`).

Nombres de las piezas (decisión del diseño): `ImportStockSubassembly` recibe el nombre, así que cada pieza se llama
`<ensamblaje> - <id>` (por ejemplo `Sección 1 - carril_d`); así la encuentran `asignar_objetivo` y
`cambiar_parametros_subensamblaje`. Si ese nombre ya existe en el dibujo, error antes de escribir.

Grupos y enganche (decisión del diseño): cada pieza con `engancha_en: "eje"` empieza un grupo (`AddSubassembly(id)`
devuelve un `AssemblyGroup`). La verificación compara, por lado, las piezas en orden dentro de su grupo, su clase y su
lado; el número de grupos se informa pero no se exige. El punto exacto de enganche solo se verifica si la validación
encuentra un miembro de la API que lo lea; si no, se informa como «no verificable» y queda anotado.

### 4.3 `cambiar_parametros_subensamblaje` (escritura)

Cambia parámetros de una o varias piezas de un ensamblaje que ya existe.

- Parámetros: `ensamblaje`, `cambios` (json: lista de `{ grupo, subensamblaje, parametros: {...} }`, como identifica
  hoy `listar_objetivos`), `simular`.
- Devuelve `antes`/`despues` de cada parámetro tocado y la lista de corredores que usan el ensamblaje, con aviso de que
  quedan desactualizados y hay que `reconstruir_corredor`. No reconstruye por su cuenta.
- Corredores que usan el ensamblaje (decisión del dueño, 28/11/2026): no se pide un parámetro de confirmación aparte.
  Se sigue el **flujo obligatorio para cambios en corredores** de `INSTRUCCIONES_AGENTE.md` (sección 2): simular,
  mostrar qué corredores se verán afectados, confirmar con el usuario, escribir y después `reconstruir_corredor` y
  `estado_corredor` en cada corredor afectado. Igual que hoy con `dividir_region` o `asignar_objetivo`, la herramienta
  no reconstruye sola; la reconstrucción es el paso siguiente del flujo.
- Mismas reglas de nombres de parámetros que `crear_ensamblaje`. No cambia lado, enganche ni clase.

## 5. Integración en el flujo vial

- `INSTRUCCIONES_AGENTE.md`, sección 2b: el paso nuevo **4b `crear_ensamblaje`** (antes del corredor; puede hacerse en
  cualquier momento antes del paso 5) y cambia la regla 1, «lo manual va antes»: si no hay ensamblaje, el agente
  propone uno con `listar_paleta_subensamblajes`, pide al usuario las medidas que falten (anchos, bombeo, taludes; nunca
  las supone) y lo simula. La regla de dominio de `crear_corredor` («el plugin no crea ensamblajes») se actualiza.
- El mensaje de error de `BuscarEnsamblajeParaCorredor` deja de mandar a la persona a Civil 3D y menciona
  `crear_ensamblaje`.
- Antigravity y Claude Code las reciben solas: el puente registra las herramientas del plugin de forma dinámica.

## 6. Restricciones

- Reglas de `CLAUDE.md`: plan aprobado antes de código (regla 3); camino de `Escritura.cs` (regla 4); documentación y
  versión 1.23.0 en todos los archivos de la regla 5 (contrato, LEEME, instrucciones, miembros por verificar,
  sustitutos de `CompilarSinCivil`, `VALIDACION_123.md`); las cuatro pruebas de la regla 6 en verde; repositorio público
  (regla 7: ningún catálogo, DLL ni volcado de Autodesk); rama `tarea/...` y PR en borrador (regla 11).
- Miembros de la API confirmados en el catálogo de `memoria-firma` el 28/11/2026, todos **por verificar** en Civil 3D:
  `AssemblyCollection.Add`, `SubassemblyCollection.ImportStockSubassembly`, `Assembly.AddSubassembly` (dos firmas),
  `Subassembly.Side` (lectura/escritura), `Subassembly.HasSide`, `Subassembly.Points`, `Subassembly.Origin`,
  `Assembly.Location`, `ParamDouble.Value` (lectura/escritura) y `ParamDoubleCollection.Add`.
- Nombres de clase confirmados en los catálogos instalados: `Subassembly.BasicLane`, `BasicShoulder`,
  `BasicSideSlopeCutDitch`, `DaylightStandard`, `DaylightGeneral`, `LinkOffsetOnSurface`, `LaneSuperelevationAOR`,
  `ShoulderExtendSubbase`.
- El puente no cambia, salvo que la validación muestre que `crear_ensamblaje` supera 120 s (`HERRAMIENTAS_LARGAS`).

## 7. Primera validación en Civil 3D (antes de escribir todo)

Lo más incierto se prueba primero, con un dibujo nuevo sin guardar, para no construir sobre una suposición:
1. Importar `Subassembly.BasicLane` con `ImportStockSubassembly` y engancharlo a un ensamblaje nuevo.
2. Cambiar `Width` por `ParamDouble.Value` y releerlo.
3. Enganchar una berma al punto exterior del carril y ver cómo se elige ese punto.
4. Simular (transacción abortada) y comprobar que no queda ningún objeto; la entrada de Deshacer que deja la simulación
   se deshace sin efectos.
5. Un `_.UNDO 1` después de crear de verdad quita ensamblaje y piezas.
6. Un `_.UNDO 1` después de cambiar un parámetro lo devuelve a su valor anterior. Si no lo hace (como pasa con los
   objetivos de corredor), `cambiar_parametros_subensamblaje` sigue en la 1.23.0 sin deshacer propio: su respuesta trae
   `antes`, y para volver atrás se llama otra vez con esos valores; queda anotado en `miembros_por_verificar_civil3d.md`
   (decisión del diseño).

Esta prueba puede hacerse con `ejecutar_codigo` activado temporalmente o como primer paso de `VALIDACION_123.md` con la
herramienta ya escrita; lo decide quien prepare el plan.

## 8. Decisiones que se dejan a quien construye

- Organización del código (archivo `Herramientas.Ensamblajes.cs` y núcleo `ArbaMcp.Nucleo/Ensamblaje.cs` es lo
  natural, siguiendo el patrón de `Herramientas.Corredores.Crear.cs` y `ArbaMcp.Nucleo/Corredor.cs`).
- Textos de error y avisos, siguiendo el estilo existente (qué herramienta de lectura usar para corregir).
- Pruebas xUnit del núcleo: lectura del `.atc` inventado, validación de la lista `piezas` (enganches, ids, lados),
  resolución de nombres de parámetros y comparación antes/después.
