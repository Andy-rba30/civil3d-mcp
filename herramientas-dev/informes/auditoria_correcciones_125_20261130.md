# Auditoría de las correcciones de la validación 1.25.0 (30/11/2026)

Revisión de los commits `97be070`..`3edab84` de la rama `tarea/9-pendientes-obra` (PR #60), que corrigen los fallos F1 a
F14 de `informe_validacion_125_20261130.md`. Se comparó cada corrección con la causa del informe y con el código
(`git diff 6b4e3b0..3edab84`). **No se cambió código**, no se instaló el plugin y no se abrió Civil 3D.

## Veredicto

**Sí se puede reinstalar y repetir la validación en Civil 3D.** No hay ningún hallazgo bloqueante: los cuatro fallos
que impedían el merge (F1 a F4) están corregidos en su causa, no solo en el síntoma, y los diez menores también. Hay
tres hallazgos **importantes** que no impiden repetir la validación, pero conviene tenerlos en cuenta:

- **H1**: con `solo_bombeo`, un `bombeo` positivo (`2` en vez de `-2`) se escribe tal cual, con el bombeo al revés y sin
  aviso. Al compartir el parámetro con la norma (F2) el texto que ve el agente dice «se acepta con signo, -2 = 2», así
  que el error es más fácil que antes.
- **H2**: `objetivos_copiados` (F13) cuenta todos los parámetros de objetivo de la región vieja, tengan objetivo o no.
  El paso de la validación que pide «mayor que 0» no puede fallar.
- **H3**: `ping` da `1.25.0` con la versión vieja y con la corregida: no sirve para saber si se instaló la buena.

H2 y H3 se resuelven ajustando los pasos de la validación (abajo, «Pasos a repetir»). H1 se puede corregir antes de
reinstalar o dejarlo anotado; el dueño decide.

## Lo que se corrió aquí

| Qué | Resultado |
|---|---|
| Compilar `ArbaMcp` contra las DLL reales de Civil 3D 2027 (`-c Release`) | 0 errores; 2 advertencias CS0618, las mismas de antes (`OffsetDist` y `CriticalStations.Add`) |
| `dotnet test ArbaMcp.Pruebas` | 895 correctas, 0 con error |
| `dotnet build herramientas-dev\CompilarSinCivil` | 0 errores |
| Puente: `uv lock --check` y `uv run --frozen pytest -q` | 461 correctas |
| Evaluador: `uv lock --check` y `uv run --frozen pytest -q` | 21 correctas |
| `InspectC3D` sobre `AlignmentType`, `SuperelevationTransitionRegionType`, `SuperelevationAttainmentRegionType`, `ProfileEntityType` y las sobrecargas de `Alignment.Create` | Los valores coinciden con los de la tabla de miembros (ver F1, F9 y F12) |

**Aviso sobre la compilación.** El `.csproj` del plugin copia lo compilado a la carpeta del bundle instalado
(`InstalarEnBundle` = `true` por defecto). La primera compilación de esta auditoría se lanzó sin desactivarlo y con
Civil 3D abierto: **las DLL del plugin no se copiaron** (Civil 3D las tenía bloqueadas; siguen siendo las de las 10:37,
la versión validada), pero sí se copiaron los `.pdb` (los símbolos de depuración) y las DLL de Roslyn, que son
idénticas a las instaladas (mismo MD5). Unos `.pdb` que no casan con la DLL solo afectan a los números de línea de las
trazas de error; la reinstalación con `instalar.ps1` lo deja todo igualado. Las demás compilaciones se hicieron con
`-p:InstalarEnBundle=false`.

## Fallo por fallo

| Fallo | ¿Corregido en la causa? | Comentario |
|---|---|---|
| F1 | **Sí** | Confirmado con `InspectC3D`: `AlignmentType` = `Centerline` 1, `Offset` 2, `CurbReturn` 3, `Utility` 4, `Rail` 5; no hay `Miscellaneous`. `ValorTipoAlineamiento` elige el primer nombre que existe y ya se resuelve al simular, así que un tipo que no exista falla sin tocar el dibujo. Que `Utility` sea el «Misceláneo» de la interfaz queda por verificar (paso 6). Ver H6 (pre-existente). |
| F2 | **Sí** | `bombeo` deja de contar como choque (`CAMPOS_COMPARTIDOS`), `aplicar_peralte` se vuelve a ampliar y `velocidad_diseno` llega al cálculo. `solo_bombeo` con `bombeo` y sin datos de la norma va directo al plugin (`es_con_norma` ignora el compartido). Con la norma, `separar` quita `bombeo` de lo que va al plugin y se usa su valor absoluto con aviso. La prueba nueva lee los parámetros del código C#, así que una lista vieja ya no esconde el fallo; sin la corrección fallan 4. Ver H1, H4 y H7. |
| F3 | **Sí** | La previsión de `renombrar` y `borrar` y el índice de `RemoveAt` reconocen la región por nombre y rango (`PlanRegiones.IndiceRegion`). No queda ningún `ReferenceEquals` sobre regiones; el de `Herramientas.Corredores.cs:873` ya comparaba también el nombre. De paso, `renombrar` ya no da «Ya hay una región» al cambiar solo mayúsculas de la propia región. |
| F4 | **Sí** | Con menos de 2 objetivos la clave `opcion` no entra en lo previsto, y `Verificacion.ComprobarEsperado` solo compara las claves previstas. Es lo mismo que hace `asignar_objetivos`. No es una verificación debilitada: con un objetivo la opción no la controla el plugin. |
| F5 | **Sí** | `radio` solo es obligatorio con algún PI; se comprueba con `vertices` y, para polilíneas, dentro de `Antes`, también al simular. El puente sigue ampliando la herramienta (prueba nueva). |
| F6 | **Sí** (límite por verificar) | Se rechaza antes de enviar si la expresión envuelta pasa de 2048 caracteres. La prueba real solo dice que 800 funcionan y 2066 (≈2370 envuelta) no: el 2048 está bien anotado como **por verificar** y el paso 7 lo cubre. |
| F7 | **Solo el mensaje** (como dice el informe) | Ahora todo el armado lleva el paso en curso y la relectura de la simulación también. No arregla `LinkVertical`; la próxima validación dirá en qué paso falla. Ver H5. |
| F8 | **Sí** | `copiar_de` acepta `grupo`; con dos piezas del mismo nombre y sin grupo, error que lo pide con los grupos reales. `AssemblyGroup.Name` (lectura) anotado como por verificar. |
| F9 | **Sí** (equivalencia por verificar) | Confirmado con `InspectC3D`: `SuperelevationTransitionRegionType` = `In`, `Out` y `SuperelevationAttainmentRegionType` = `AutoAttainmentRegionType`, `BeginingAttainmentRegion`, `EndingAttainmentRegion`. `Peralte.Diferencias` no compara la región, así que escribir `In` y leer `In` no da un falso error. La equivalencia `In` = entrada queda por verificar (paso 4). |
| F10 | **Sí** | `bombeo_extremos` va en `antes` y `despues` (no en lo esperado: lo escrito se sigue comprobando con `DiferenciasExtremos`), así que `cambios` ya no sale vacío. Afecta a todas las llamadas de `aplicar_peralte`: la respuesta trae esa clave cuando cambian los extremos. |
| F11 | **Sí** | `antes` lee si existe cada borde. |
| F12 | **Sí** | Confirmado con `InspectC3D`: `ProfileEntityType` = `Tangent`, `Circular`, `ParabolaSymmetric`, `ParabolaAsymmetric`, `None`. Se compara el nombre exacto; no hay otro sitio con la búsqueda de «Asymmetric». |
| F13 | **Nombre: sí. Recuento: no del todo** | `ConservarNombresViejos` conserva el nombre de la región vieja y no repite nombres (probado con varios casos). `objetivos_copiados` cuenta de más: ver H2. |
| F14 | **Sí** | Texto de `accion` según `ubicacion` y `vista_referencia`. |

## Hallazgos

### H1. Importante: `solo_bombeo` con `bombeo` positivo escribe el bombeo al revés sin avisar

- **Dónde**: `ArbaMcp/Herramientas.Alineamientos.Peralte.cs:460` (pasa `Num(a, "bombeo", 0)` tal cual a
  `PeralteParcial.PendientesBombeo`, `ArbaMcp.Nucleo/PeralteParcial.cs:145`, que no mira el signo);
  `PuenteMcp/main.py:821-826` y `PuenteMcp/norma_peralte.py:52` (el texto que ve el agente).
- **Qué pasa**: el agente llama `aplicar_peralte` con `{"alineamiento": "Eje 2", "solo_bombeo": true, "bombeo": 2}`.
  La llamada va directa al plugin y escribe +2 % en los carriles de `BeginAlignment` y `EndAlignment`: el agua iría
  hacia el eje. No hay error ni aviso. Antes de F2 el texto de `bombeo` era solo el del plugin («con signo, por
  ejemplo -2»); ahora el esquema une los dos textos: «con signo (por ejemplo -2) | Con la norma DG-2018: Bombeo en %
  (dos aguas; se acepta con signo, -2 = 2)». Con la norma el signo da igual; sin ella, no.
- **Propuesta**: que el plugin, con `solo_bombeo`, rechace un `bombeo` mayor que 0 (o lo avise) con un texto claro
  («el bombeo normal va con signo negativo: -2»). Otra opción: que el puente, en el camino directo, cambie el signo con
  aviso, como hace la norma. Añadir la prueba.

### H2. Importante: `objetivos_copiados` cuenta los parámetros de objetivo, no los objetivos

- **Dónde**: `ArbaMcp/Herramientas.Corredores.Regiones.cs:509`
  (`CopiarRegion(tr, vieja).Objetivos.Count`).
- **Qué pasa**: `GetTargets()` da una entrada por cada parámetro que admite objetivo (ancho, cota, pendiente...), tenga
  un objetivo asignado o no. El propio `PonerObjetivosCopiados` lo sabe: su aviso cuenta solo los que tienen objetivo
  (`x.Ids.Count > 0`, línea 268). Una región sin ningún objetivo daría, por ejemplo, `objetivos_copiados: 6`. Además
  se calcula en la previsión, antes de escribir: es lo que «se intentará copiar», no lo copiado. El paso 2 de la
  repetición («`objetivos_copiados` mayor que 0») pasaría aunque no se copiara ninguno.
- **Propuesta**: contar `Objetivos.Count(x => x.Ids.Count > 0)` y, tras escribir, devolver el número que devuelve
  `PonerObjetivosCopiados` (hoy se ignora, línea 562). Mientras tanto, en la validación comparar el número con
  `listar_objetivos` de la región vieja, no con «mayor que 0».

### H3. Importante (proceso): `ping` no distingue la versión corregida de la validada

- **Dónde**: `ArbaMcp/Herramientas.cs:247` (`version = Servidor.Version`) y la lista de pasos del informe de validación
  (`informe_validacion_125_20261130.md`, «Pasos ... que hay que repetir», primer párrafo).
- **Qué pasa**: la versión sigue en 1.25.0 (bien, porque no hubo merge), pero los pasos piden comprobar
  `"version": "1.25.0"`, que también da el plugin viejo. Si `instalar.ps1` no copia las DLL (por ejemplo con Civil 3D
  abierto, como pasó en esta auditoría), la validación se repetiría sobre el plugin viejo y los fallos «volverían».
- **Propuesta**: en los pasos, comprobar antes de abrir Civil 3D que la rama está en `3edab84` o posterior
  (`git log -1 --format=%h`) y que la fecha de `ArbaMcp.dll` en
  `%APPDATA%\Autodesk\ApplicationPlugins\ArbaMcp.bundle\Contents` es la de la instalación nueva (hoy es la de las 10:37).
  Más adelante, que `ping` devuelva también el commit o la fecha de compilación.

### H4. Menor: `solo_bombeo` con datos de la norma da un error confuso

- **Dónde**: `PuenteMcp/main.py:598-667` (`_aplicar_peralte_con_norma`).
- **Qué pasa**: con `solo_bombeo: true` y `velocidad_diseno`, el puente sigue por la norma: lee INSUNITS y `listar_pis`,
  calcula las curvas y llama al plugin con `curvas` y `solo_bombeo`; el plugin responde «Con solo_bombeo=true no se pasan
  'curvas'», aunque el agente no pasó `curvas`. No escribe nada, pero confunde. En un eje sin curvas sale «no tiene
  curvas circulares», también sin decir que `solo_bombeo` no va con la norma.
- **Propuesta**: que el puente rechace al principio `solo_bombeo` junto con datos de la norma, sin llamar a Civil 3D, con
  el mensaje «solo_bombeo no usa la norma: pasa solo `bombeo` (con signo, -2)».

### H5. Menor: el mensaje de F7 afirma lo que no está comprobado, y un comentario quedó duplicado

- **Dónde**: `ArbaMcp.Nucleo/EnsamblajeCopia.cs:111` y `:96-104`.
- **Qué pasa**: si el ensamblaje lleva un `LinkVertical`, cualquier fallo fuera de una pieza (por ejemplo, al poner el
  estilo de códigos) dice «Civil 3D no deja insertar Subassembly.LinkVertical desde la API». Con el texto genérico de
  .NET «Operation is not valid due to the current state of the object» dice «no deja insertar alguna pieza de la
  paleta». Ese texto lo da cualquier `InvalidOperationException` sin mensaje, también del propio plugin, y la causa real
  de F7 no se conoce todavía. Además, el resumen de documentación de `MensajeFalloPieza` quedó encima de
  `MensajeFalloEnsamblaje` (dos `<summary>` seguidos) y `MensajeFalloPieza` se quedó sin él.
- **Propuesta**: decir «puede que Civil 3D no deje...» hasta que la validación lo confirme, y devolver cada comentario
  a su función.

### H6. Menor (ya existía): `CreateConTipo` puede elegir la sobrecarga de líneas características

- **Dónde**: `ArbaMcp/Herramientas.LandXml.cs:30-31`.
- **Qué pasa**: el filtro busca un `Alignment.Create` de 7 parámetros con texto en el 2.º y un enumerado en el 7.º.
  `InspectC3D` muestra dos que cumplen: `Create(CivilDocument, String, ObjectId ×4, AlignmentType)` y
  `Create(CorridorFeatureLine, String, ObjectId ×4, AlignmentType)`. Hoy sale la buena (la importación con `eje`
  funcionó), pero depende del orden en que .NET devuelve los métodos. Si saliera la otra, el error sería claro
  (no se puede convertir `CivilDocument`), no silencioso. Es anterior a estas correcciones; la refactorización la
  reutiliza también en la previsión.
- **Propuesta**: añadir `m.GetParameters()[0].ParameterType == typeof(CivilDocument)` al filtro.

### H7. Menor: el lector de parámetros de las pruebas se salta los que tienen texto concatenado

- **Dónde**: `PuenteMcp/tests/parametros_plugin.py:17`.
- **Qué pasa**: la expresión solo reconoce `P("nombre", "tipo", "texto literal"[, true])`. Si una descripción se arma
  con `+`, el parámetro no se lee y un choque con un campo de la norma pasaría sin que la prueba lo vea. Hoy las tres
  herramientas ampliadas se leen enteras (comprobado: 10, 11 y 10 parámetros, todos los del código), pero en otras ya
  faltan algunos (`crear_corredor`: 11 de 13; `calcular_volumenes`: 8 de 10).
- **Propuesta**: que la prueba cuente también las apariciones de `P("` en el bloque y falle si no coinciden con las
  leídas.

## Reglas de `CLAUDE.md`

- **Repositorio público (regla 7)**: ni el código, ni los mensajes de commit, ni el informe traen nombres de proyectos,
  rutas del PC del dueño ni datos de obra. Las rutas del informe son genéricas (`C:\Proyectos\dibujos_prueba\...`,
  `C:/Proyectos/prueba/...`) y los dibujos, de prueba.
- **Versión y archivos de la regla 5**: no hay herramienta nueva y la 1.25.0 no se ha fusionado, así que dejar la
  versión igual es razonable (el informe lo dice). La consecuencia práctica está en H3. `CONTRATO.md` tiene una nota por
  fallo; `LEEME.md` e `INSTRUCCIONES_AGENTE.md` no necesitaban cambios.
- **Miembros de la API**: los enumerados y `AssemblyGroup.Name` (lectura) están en `miembros_por_verificar_civil3d.md`,
  con lo que queda por verificar marcado. Los sustitutos de `CompilarSinCivil` no necesitan cambios: los enumerados se
  leen por reflexión o ya existían.
- **No afirmar sin probar**: el informe dice con claridad que nada se probó en Civil 3D y marca como «por verificar»
  `Utility` = «Misceláneo», `In` = `BeginingAttainmentRegion` y el límite de 2048. Las dos frases que dan algo por hecho
  sin probarlo son las de H5. La fila «`BaselineRegionCollection.Remove` existe y funciona» se apoya en la validación
  real (borrar pasó de 3 a 2 regiones), así que es correcta.
- **Pruebas**: ninguna prueba se borró ni se aflojó. Las nuevas prueban lo que dicen, con la salvedad de H7 y de que la
  de F13 no detecta H2 (asigna `ObjetivosCopiados` a mano).

## Pasos a repetir en Civil 3D

La lista del informe cubre todos los fallos. Con estos cambios cubriría también todo lo que cambió:

1. **Antes de abrir Civil 3D** (H3): `git log -1 --format=%h` da `3edab84` o posterior, `ArbaMcp\instalar.ps1` con
   Civil 3D cerrado termina sin errores, y la fecha de `ArbaMcp.dll` en
   `%APPDATA%\Autodesk\ApplicationPlugins\ArbaMcp.bundle\Contents` es la de ahora, no la de las 10:37 del 30/11/2026.
   Puente reiniciado.
2. **Paso 4 (F13)**: comparar `datos.plan[].objetivos_copiados` con `listar_objetivos` de la región vieja, en vez de
   «mayor que 0» (H2). Añadir un `rehacer` (simulado) con un tramo nuevo con `ensamblaje` en medio: debe tomar el
   R0x libre más bajo sin repetir nombre.
3. **Paso 7 (F2)**: comprobar en la lista de herramientas del agente que `aplicar_peralte` tiene `velocidad_diseno`.
   Añadir `solo_bombeo` con `"bombeo": 2` (simular) y anotar lo que responde (H1: hoy lo aceptaría con +2 %).
4. **Paso 9 (F1)**: repetir también la importación con `"tipo_alineamiento": "eje"` (simular y real), porque el
   código que resuelve el tipo cambió para todos los tipos, no solo para el de por defecto.
5. **Paso 8 (F5)**: además del eje recto sin `radio`, uno con tres vértices sin `radio`: error «Falta el parámetro
   'radio' ... 1 PI intermedio».

El resto de la lista del informe (pasos 2, 3, 6, 10, 11, 12 y 14) vale tal cual.

## Resumen

1. **Archivos**: solo este informe (`herramientas-dev/informes/auditoria_correcciones_125_20261130.md`); no se tocó
   código.
2. **Fallos**: F1 a F14 corregidos en su causa (F7, solo el mensaje, como ya decía el informe). Siete hallazgos: tres
   importantes (H1 signo de `solo_bombeo`, H2 `objetivos_copiados`, H3 `ping` sin la versión de compilación) y cuatro
   menores (H4 a H7).
3. **Pruebas**: compila contra las DLL reales (0 errores); 895 xUnit, 461 del puente, 21 del evaluador y
   `CompilarSinCivil`, todo bien.
4. **Versión**: sigue en 1.25.0 (sin merge).
5. **Pendiente en Civil 3D**: reinstalar comprobando la fecha de la DLL y repetir los pasos del informe con los cinco
   ajustes de arriba.
