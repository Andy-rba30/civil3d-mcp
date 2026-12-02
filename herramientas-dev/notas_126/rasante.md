# Notas 1.26.0 (B-4.1): `editar_rasante` con `mismo_objeto`

Rama `tmp/126-rasante`. Escrito en la nube sin Civil 3D: **nada de esto está probado en Civil 3D**. Este archivo junta lo
que hay que pasar a los documentos compartidos (CONTRATO, INSTRUCCIONES_AGENTE, tabla de miembros, VALIDACION) cuando se
unan las ramas de la 1.26.

## Qué cambia

Hoy `editar_rasante` crea otra rasante con la lista nueva, pasa las líneas base a ella, borra la vieja y renombra. Eso
rompe los objetivos de elevación que apuntan al perfil y no sirve para perfiles que no son FG. Con `mismo_objeto: true`
(en `reemplazar`, `anadir_pvi`, `quitar_pvi`, `mover_pvi` y `longitud_curva`) el plugin reescribe **el mismo perfil**:
vacía sus entidades (`ProfileEntityCollection.Clear()`, o `metodo: "remove_at"` como plan B) y vuelve a poner los PVI y
las curvas con el mismo relleno que `crear_rasante` (`RellenarRasante`, que ahora usa también `ConstruirRasante`). El
handle no cambia: los objetivos y las líneas base siguen apuntando al perfil. Es lo que se hizo en obra con COM por LISP.

Archivos: `ArbaMcp/Herramientas.Rasantes.MismoObjeto.cs` (nuevo), `ArbaMcp/Herramientas.Alineamientos.Editar.cs`
(parámetros, bifurcación y `ConstruirRasante` con `RellenarRasante`), `ArbaMcp.Nucleo/RasanteMismoObjeto.cs` (nuevo),
`ArbaMcp.Pruebas/RasanteMismoObjetoPruebas.cs` (nuevo, 6 pruebas) y `herramientas-dev/CompilarSinCivil/Stubs/Civil3D.cs`.

## 1. CONTRATO.md: fila nueva de `editar_rasante` y ejemplo `curl`

Sustituye la fila actual de `editar_rasante` por esta:

| `editar_rasante` (1.25.0; `mismo_objeto` 1.26.0) | accion* (anadir_pvi, quitar_pvi, mover_pvi, longitud_curva, reemplazar, reproyectar, renombrar), alineamiento*, perfil*, progresiva, cota, nueva_progresiva, longitud_curva, longitud, pvis (json), tipo_curva, alineamiento_nuevo, desplazamiento_maximo, nombre, mismo_objeto, metodo, simular | Edita una rasante FG **sin tocar sus PVI en su sitio** (`PVIs.RemoveAt` exige quitar antes la curva, `AddPVI` falla más allá del final y escribir `ProfilePVI.Station` colgó Civil 3D en obra): calcula la lista nueva (`ArbaMcp.Nucleo.EdicionEjes`; PVI por su progresiva ±0,01; los extremos no se quitan y no llevan curva) y la planifica como `crear_rasante` (pendientes, A, K, si cabe cada curva); crea otra rasante (`Profile.CreateByLayout` + `AddPVI` + curvas) con el estilo y la capa de la vieja (conjunto de etiquetas por defecto), pasa a ella las líneas base que usaban la vieja (`Baseline.SetAlignmentAndProfile`), borra la vieja y le pone su nombre, en una entrada de Deshacer; relee y compara los PVI. Si la rasante es objetivo de elevación de un corredor, el aviso dice que esos objetivos se pierden y propone `mismo_objeto: true`. **reproyectar**: los PVI de la rasante pasan a `alineamiento_nuevo` por su posición en planta (`PointLocation` en el eje viejo, `StationOffset` en el nuevo); los que caen fuera se quitan, los que quedan a más de `desplazamiento_maximo` m (10) se avisan y, si el eje nuevo es más largo, se añade un PVI en el extremo con la pendiente del tramo; la vieja se queda en su eje. **renombrar**: `Profile.Name`. **Validación 1.25.0 (F12)**: el aviso «curvas circulares o asimétricas» compara el nombre exacto del tipo de entidad (`Circular`, `ParabolaAsymmetric`): antes salía en una rasante de parábolas simétricas. **1.26.0 (B-4.1), `mismo_objeto`** (boolean, por defecto false; solo con anadir_pvi, quitar_pvi, mover_pvi, longitud_curva y reemplazar; con reproyectar, error): reescribe **el mismo perfil** en vez de crear otro. Vacía sus entidades con `ProfileEntityCollection.Clear()` (con `metodo` = `remove_at`: `ProfileEntityCollection.Remove` de cada curva, `RemoveAt` de las tangentes desde la última y, si aún quedan PVI, `ProfilePVICollection.RemoveAt(int)` desde el último) y pone los PVI y las curvas como `crear_rasante` (`ProfilePVICollection.AddPVI` en orden y `AddFreeSymmetricParabolaByPVIAndCurveLength` o `AddFreeCircularCurveByPVIAndLength`), en una transacción y una entrada de Deshacer. Si Civil 3D no deja vaciarlo, o después de vaciarlo quedan entidades o PVI, error sin escribir nada (con `clear`, la pista `metodo: "remove_at"`). Acepta cualquier perfil de diseño (texto de `Profile.ProfileType`) salvo los de terreno (`EG`), que se rechazan con un error claro; un perfil que no es `FG` sin `mismo_objeto` responde un error que pide `mismo_objeto: true` (y `reproyectar` solo acepta FG). Estilo, capa, conjunto de etiquetas, líneas base y objetivos no se tocan. `antes`/`despues`: eje, perfil, existe, handle, tipo, numero_pvis, numero_curvas, pvis [{progresiva, cota, longitud_curva}], objetivo_en (corredores con algún objetivo que apunta al perfil), lineas_base; la simulación añade tramos y curvas, y su `accion` dice el handle, el tipo, cuántas entidades se vacían y con qué miembro. **Relectura** (error sin reintentar si falla): el perfil que se llama así en el eje tiene el **mismo handle** que antes; mismo número de PVI y cada progresiva y cota ±0,001; mismo número de curvas verticales, cada una con longitud (fin − inicio) ±0,01 de la pedida y su PVI dentro; y los corredores que lo tenían de objetivo lo siguen teniendo. Si el tipo releído es otro, aviso. `datos`: mismo_objeto, handle_antes, handle_despues, tipo, tipo_despues, vaciado (miembros usados), entidades_quitadas, tramos, curvas, objetivo_en_antes, objetivo_en_despues, siguiente_paso (`reconstruir_corredor en ...`). Admite muchos PVI sin curva (una tangente cada 1 m, como los bordillos de retorno en obra). |

Ejemplos `curl` (debajo de los de la 1.25.0):

```powershell
# 1.26.0: editar_rasante en el mismo objeto (simular primero; el handle no cambia y los objetivos siguen apuntando al perfil)
curl.exe -X POST $u @h -d '{"tool":"editar_rasante","args":{"accion":"reemplazar","alineamiento":"Eje 1","perfil":"Rasante objetivo","mismo_objeto":true,"pvis":[{"progresiva":0,"cota":99.8},{"progresiva":400,"cota":110,"longitud_curva":120},{"progresiva":600,"cota":107.5,"longitud_curva":80},{"progresiva":831.3274,"cota":104.8}],"simular":true}}'
curl.exe -X POST $u @h -d '{"tool":"editar_rasante","args":{"accion":"mover_pvi","alineamiento":"Eje 1","perfil":"Rasante 1","progresiva":400,"cota":110.5,"mismo_objeto":true,"simular":true}}'
```

## 2. INSTRUCCIONES_AGENTE.md (2 líneas)

Donde dice «para cambiar una rasante: `editar_rasante` (...)», añadir:

- Si la rasante es objetivo de un corredor o el perfil no es FG (bordillo de retorno de una intersección, «Niveles
  ajustados» de una glorieta), pasa `mismo_objeto: true`: reescribe el mismo perfil y los objetivos siguen apuntando a él;
  sin él se crea otro perfil y esos objetivos se pierden. Los perfiles de terreno (EG) no se editan.

## 3. Miembros de la API nuevos (para `miembros_por_verificar_civil3d.md`, sección 1.26.0)

Confirmados en el catálogo de `memoria-firma` (`catalogo_c3d2027.sqlite`) el 02/12/2026; ninguno probado en Civil 3D.

| Tipo | Firma | En el catálogo | Herramienta | Estado |
|---|---|---|---|---|
| método | `ProfileEntityCollection.Clear() → void` | sí | `editar_rasante` (`mismo_objeto`, `metodo` = `clear`) | por verificar: que vacía también los PVI (`PVIs.Count` = 0 después) y que se puede en un perfil de bordillo de retorno |
| método | `ProfileEntityCollection.Remove(ProfileEntity entity) → void` | sí | `editar_rasante` (`metodo` = `remove_at`, las curvas) | por verificar |
| método | `ProfileEntityCollection.RemoveAt(int index) → void` | sí | `editar_rasante` (`metodo` = `remove_at`, las tangentes desde la última) | por verificar |
| método | `ProfilePVICollection.RemoveAt(int index) → void` | sí (también hay `RemoveAt(double station, double elevation)`) | `editar_rasante` (`metodo` = `remove_at`, solo si quedan PVI) | por verificar |
| propiedad | `ProfileEntityCollection.Count`, `ProfilePVICollection.Count` (`int`, lectura) | sí | `editar_rasante` (comprobar que el perfil quedó vacío) | por verificar |
| método | `ProfilePVICollection.AddPVI(double station, double elevation)`, `ProfileEntityCollection.AddFreeSymmetricParabolaByPVIAndCurveLength(ProfilePVI, double)`, `AddFreeCircularCurveByPVIAndLength(ProfilePVI, double)` | sí | `editar_rasante` (`mismo_objeto`) | validados sobre un perfil **nuevo** (1.10.0); por verificar sobre un perfil **vaciado** que ya existía |
| enumerado | `Autodesk.Civil.DatabaseServices.ProfileType` (texto de `ToString()`) | el tipo sí, los valores no | `editar_rasante` | por verificar: `EG` y `FG` ya vistos; el texto de un bordillo de retorno (¿`CurbReturn`?) y de los «Niveles ajustados» de Vehicle Tracking, sin ver. Solo se compara con `EG` (rechazo) y `FG` |
| propiedad | `ObjectId.Handle` (AutoCAD) | — | `editar_rasante` (relectura del handle) | API estable, ya usada en el plugin |

## 4. Validación en Civil 3D (para `VALIDACION_126.md`)

**Qué abrir**: Civil 3D con una **copia** de un dibujo de prueba genérico (`C:\Proyectos\prueba_126.dwg`, nunca uno de
obra) con `Terreno`, `Eje 1` (de 0 a 831.3274) con `Rasante 1` (FG) y `Corredor 1` sobre `Eje 1` / `Rasante 1` con una
región (índice 0) y un carril que admita un objetivo de elevación; el agente con el MCP conectado y el plugin de esta rama.
Si el dibujo tiene una **intersección** (bordillos de retorno) o una **glorieta** de Vehicle Tracking, mejor: paso 8.
Simula siempre primero y no hagas zoom ni encuadre entre una escritura y su `_.UNDO 1`. Si un paso ★ falla, para y copia
la respuesta literal y la última línea de `mcp_log.jsonl` (`Get-Content -Encoding UTF8 mcp_log.jsonl | Select-Object -Last 1`).

0. **Preparación** (no se juzga). `crear_rasante` `{"alineamiento": "Eje 1", "nombre": "Rasante objetivo", "pvis":
   [{"progresiva": 0, "cota": 99.8}, {"progresiva": 400, "cota": 109.8, "longitud_curva": 120}, {"progresiva": 831.3274,
   "cota": 104.8}]}`. `listar_objetivos` `{"corredor": "Corredor 1", "linea_base": "<la de listar_corredores>",
   "region": "0"}` y elige un objetivo de tipo `elevacion` del carril izquierdo; `asignar_objetivos` con
   `{"corredor": "Corredor 1", "asignaciones": "[{\"region\":\"0\",\"subensamblaje\":\"<el de listar_objetivos>\",\"tipo\":\"elevacion\",\"objetivo\":\"Rasante objetivo\",\"alineamiento_del_perfil\":\"Eje 1\",\"parametro\":\"<el de listar_objetivos>\"}]"}`
   y `reconstruir_corredor`. Vuelve a `listar_objetivos` y **anota el `handle`** de `Rasante objetivo (Eje 1)`: es H.

1. ★ **Simulación en el mismo objeto.** Qué escribir: `editar_rasante` `{"accion": "reemplazar", "alineamiento": "Eje 1",
   "perfil": "Rasante objetivo", "mismo_objeto": true, "pvis": [{"progresiva": 0, "cota": 99.8}, {"progresiva": 400,
   "cota": 110, "longitud_curva": 120}, {"progresiva": 600, "cota": 107.5, "longitud_curva": 80}, {"progresiva":
   831.3274, "cota": 104.8}], "simular": true}`. Qué debería ver: `simulado: true`; `accion` = «Reescribir en el mismo
   objeto (handle H, tipo FG) el perfil 'Rasante objetivo' del eje 'Eje 1' (reemplazar): vaciar sus 3 entidades con
   ProfileEntityCollection.Clear y poner 4 PVI y 2 curvas verticales (parábola simétrica), de 0 a 831.3274» (si no son 3
   entidades, anota cuántas); `antes.numero_pvis` 3 y `despues.numero_pvis` 4, `antes.pvis` y `despues.pvis` con las
   listas, `despues.tramos` (3) y `despues.curvas` (2); en `avisos`, «El perfil es objetivo en los corredores Corredor 1:
   como se reescribe en el mismo objeto, esos objetivos siguen apuntando a él...». Sin entrada nueva en el menú Deshacer
   ni archivo nuevo en `backups\`.

2. ★ **Escritura real.** Qué escribir: los mismos `args` sin `simular`. Qué debería ver: `ok: true`;
   `result.datos.mismo_objeto: true`, `handle_antes` = `handle_despues` = H, `tipo: "FG"`, `tipo_despues: "FG"`,
   `vaciado: "ProfileEntityCollection.Clear"`, `entidades_quitadas: 3`, `objetivo_en_antes` y `objetivo_en_despues`
   = `["Corredor 1"]`, `siguiente_paso: "reconstruir_corredor en Corredor 1"`; `result.despues.numero_pvis: 4`,
   `numero_curvas: 2`; `result.copia.ruta` en `backups\` (archivo `prueba_126_<fecha>_editar_rasante.dwg`); una línea
   nueva en `mcp_log.jsonl` con `"ok":true`; **una** entrada nueva «Grupo de comandos» en el menú Deshacer.

3. ★ **Relectura con otras herramientas.** `listar_pvis` `{"alineamiento": "Eje 1", "perfil": "Rasante objetivo"}`:
   4 PVI en 0, 400, 600 y 831.3274 con cotas 99.8, 110, 107.5 y 104.8 (±0,001), curvas de 120 y 80. `listar_objetivos`
   (los mismos args del paso 0): el carril sigue con el objetivo `Rasante objetivo (Eje 1)` y **el mismo handle H**.
   `listar_perfiles` `{"alineamiento": "Eje 1"}`: un solo `Rasante objetivo` (no hay copias «(nueva ...)» ni «(vieja ...)»).
   `reconstruir_corredor` `{"corredor": "Corredor 1"}`: `ok: true` y `esta_desactualizado: false`.

4. ★ **Deshacer.** `ejecutar_comando` `{"comando": "_.UNDO 1"}` (sin zoom antes). Qué debería ver: `listar_pvis` vuelve a
   los 3 PVI del paso 0 y `listar_objetivos` sigue con el handle H. Si `_.UNDO 1` no devuelve los PVI, anótalo: es lo
   que más importa saber de `Clear`.

5. **Plan B (`remove_at`).** Repite el paso 2 (simular y real) con `"metodo": "remove_at"`. Qué debería ver: lo mismo,
   con `vaciado: "ProfileEntityCollection.Remove/RemoveAt"` (o con `+ ProfilePVICollection.RemoveAt` si quedaron PVI:
   anótalo) y el handle H. Después `_.UNDO 1`.

6. **Sin `mismo_objeto` sobre una rasante objetivo.** `editar_rasante` `{"accion": "mover_pvi", "alineamiento": "Eje 1",
   "perfil": "Rasante objetivo", "progresiva": 400, "cota": 110.5, "simular": true}`. Qué debería ver: la simulación de la
   1.25.0 (otra rasante), con el aviso «La rasante es objetivo (de elevación) en los corredores Corredor 1: la nueva es
   otro objeto y esos objetivos se pierden. Repite con mismo_objeto: true para que sigan apuntando a ella (1.26.0)...».
   No escribas.

7. **Errores sin tocar nada** (ninguno deja copia ni entrada de Deshacer):
   - `{"accion": "reproyectar", "alineamiento": "Eje 1", "perfil": "Rasante 1", "alineamiento_nuevo": "Eje 2",
     "mismo_objeto": true, "simular": true}` → «'mismo_objeto' solo vale con las acciones que calculan una lista de PVI
     nueva (anadir_pvi, quitar_pvi, mover_pvi, longitud_curva, reemplazar). reproyectar pasa la rasante a otro eje, así que
     siempre es otro objeto.»
   - `{"accion": "mover_pvi", "alineamiento": "Eje 1", "perfil": "Rasante 1", "progresiva": 400, "cota": 110,
     "metodo": "remove_at", "simular": true}` → «'metodo' solo vale con mismo_objeto: true (es cómo se vacía el perfil
     antes de reescribirlo).»
   - ★ El perfil de terreno de `Eje 1` (el de tipo `EG` en `listar_perfiles`): `{"accion": "reemplazar", "alineamiento":
     "Eje 1", "perfil": "<perfil EG>", "mismo_objeto": true, "pvis": [[0, 100], [831.3274, 105]], "simular": true}` →
     «El perfil '<perfil EG>' es de terreno (tipo EG): sale de una superficie y no tiene PVI de diseño, así que
     editar_rasante no lo toca. ...».

8. ★ **Bordillo de retorno de una intersección** (si el dibujo la tiene; si no, márcalo «no aplica»). Con
   `listar_alineamientos` busca el eje de un retorno y con `listar_perfiles` su perfil; anota el `tipo` literal (¿`CurbReturn`?).
   - 8a. `{"accion": "reemplazar", "alineamiento": "<eje del retorno>", "perfil": "<su perfil>", "pvis": <lista>,
     "simular": true}` **sin** `mismo_objeto` → «El perfil '<su perfil>' es de tipo <tipo> (no es una rasante FG):
     editar_rasante no crea otro perfil en su lugar, porque se perderían su tipo y los objetivos que apuntan a él. Repite
     con mismo_objeto: true para reescribir sus PVI en el mismo objeto (mismo handle).»
   - 8b. `<lista>`: un PVI **cada 1 m** desde el inicio hasta el final del eje del retorno (el último en el final exacto),
     con la cota que da hoy el perfil en cada progresiva (`listar_pvis`) menos 0,05 m: `[[inicio, z0], [inicio + 1, z1],
     ..., [fin, zn]]`, sin curvas. Simula con `"mismo_objeto": true`: `accion` con el handle y el tipo del retorno,
     `despues.numero_pvis` = número de la lista, `numero_curvas` 0, y el aviso «El perfil es de tipo <tipo> (no FG): se
     reescribe en el mismo objeto...».
   - 8c. Real: `ok: true`, `handle_antes` = `handle_despues`, `tipo_despues` igual a `tipo` (sin el aviso «era de tipo»),
     `objetivo_en_despues` igual que `objetivo_en_antes`; `listar_objetivos` del corredor de la intersección sigue con el
     perfil y el mismo handle; `listar_pvis` con todos los PVI (±0,001); anota los ms. Después `_.UNDO 1` y comprueba que
     vuelve el perfil anterior.
   - 8d. Si la glorieta tiene «Niveles ajustados»: lo mismo (8a–8c) con su perfil y anota su `tipo`.
   - 8e. Si 8c falla en el vaciado con `clear`, repite 8c con `"metodo": "remove_at"` y copia los dos errores literales.

Informe en `herramientas-dev/informes/informe_validacion_126_rasante_<AAAAMMDD>.md` con la respuesta literal de cada
paso ★, el `tipo` literal de los perfiles del paso 8 y si `_.UNDO 1` devolvió los PVI.

## 5. Riesgos y dudas

- **`Clear()` no probado.** Puede que Civil 3D no deje vaciar un perfil de bordillo de retorno (ligado a la intersección)
  o los «Niveles ajustados» de Vehicle Tracking, o que `PVIs.Count` no quede en 0. En los dos casos el plugin responde
  error **sin escribir nada** (la transacción se descarta) y, con `clear`, propone `metodo: "remove_at"`.
- **`AddPVI` sobre un perfil vaciado** (no recién creado) está por verificar; la 1.25.0 anotó que `AddPVI` falla «más allá
  del final» de un perfil con PVI. Vacío debería comportarse como uno nuevo de `CreateByLayout`.
- **Regeneración**: si después se actualiza la intersección o la glorieta (cambiar sus parámetros, «Actualizar»), Civil 3D
  puede volver a generar esos perfiles y deshacer el cambio. Pasaba igual con el LISP de obra.
- **Tipos de perfil**: solo se rechaza `EG`. Otros tipos que no son de composición (superpuesto, de desfase, de línea
  característica, rápido...; textos sin ver) se aceptarían con `mismo_objeto`: lo más probable es que `Clear` o `AddPVI`
  fallen (error sin escribir) o que su origen los regenere. Cuando se vean sus textos, conviene rechazarlos también.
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
