# Informe de validación de ArbaMcp 1.27.0: `red_tuberias` (05/12/2026)

Guía seguida: `herramientas-dev/VALIDACION_127.md`. Resultado: **todos los pasos pasan**, incluidos los decisivos (3, 4,
5, 6 y 7). Los tubos que crea el MCP quedan con las cotas de fondo pedidas: **la diferencia leída es 0,000 m** en las
cuatro bocas.

## Entorno

- Civil 3D 2027 (español), plugin 1.27.0 instalado con `ArbaMcp\instalar.ps1` y Civil 3D cerrado; `ping` → `"version":
  "1.27.0"`.
- Dibujo de prueba genérico `C:\Proyectos\prueba\prueba_127.dwg`: una copia de la plantilla `_Autodesk Civil 3D (Metric)
  NCS.dwt` guardada en disco. Coordenadas inventadas (1000, 2000…), sin datos de obra.
- Lista de piezas «Storm Sewer» de la plantilla, editada con `AeccEditNetworkPartsList`:
  - se añadió la familia «O.D.T. marco de hormigón SI», con todos sus tamaños;
  - se añadió «Tubería de metal corrugado SI», que se quedó solo con Ø 0,3.
- Catálogo *Metric Pipes* de la PC: se añadieron 11 medidas a `Rectangular Pipes\AeccRectangularConcretePipe_Metric.xml`
  y se ejecutó `PARTCATALOGREGEN` («Se han actualizado 11 piezas correctamente»). La copia del original está en
  `C:\Proyectos\_respaldo_catalogo_tuberias_20261205\`.
  - Medidas (ancho × alto interior, m): 1,20×0,60, 1,20×0,90, 1,50×0,60, 1,50×0,80, 1,50×0,90, 2,00×0,80, 2,00×0,90,
    4,00×0,80, 4,00×0,90, 5,50×0,80 y 4,00×3,25.
  - Espesor de pared: 150 mm (anchos de 1,20 y 1,50), 200 mm (2,00), 250 mm (4,00×0,80 y 4,00×0,90) y 300 mm (5,50×0,80
    y 4,00×3,25).
- Llamadas directas al plugin (`POST http://127.0.0.1:8765/execute` con la cabecera `X-Arba-Token: <oculto>`).

Las respuestas de abajo son literales. Solo se recortó el bloque `copia` (ruta de la copia de seguridad en `backups\`) y
la lista larga de medidas de los errores (marcada `…`).

## Pasos

### 2. Crear la red

`{"accion":"crear","red":"Prueba 127","capa":"C-PRUEBA-ALC"}`

```json
{"ok":true,"result":{"mensaje":"Crear la red de tuberías 'Prueba 127'","antes":{"existe":false},"despues":{"existe":true,"lista_piezas":"Storm Sewer","capa":"C-PRUEBA-ALC","tubos":0,"estructuras":0},"avisos":["La capa 'C-PRUEBA-ALC' no existía: se creó."]}}
```

La segunda llamada devolvió `ok: true` con el aviso «La red 'Prueba 127' ya existía: se reutiliza sin cambios.», sin copia
nueva ni entrada en Deshacer.

### 3. DECISIVO: tubo circular Ø 0,90 de concreto (pasa)

```json
{"ok":true,"result":{"mensaje":"Añadir el tubo 'A1' (Ø 0.9) a la red 'Prueba 127'","antes":{"tubo":null,"tubos":0},"despues":{"tubo":"A1","familia":"Concrete Pipe SI","tamano":"900 mm Tubería de hormigón","forma":"Circular","diametro_o_ancho_interior":0.9,"alto_interior":0.9,"espesor_pared":0.175,"entrada":{"x":1000,"y":2000,"cota_eje":100.95,"cota_fondo":100.5},"salida":{"x":1012.5,"y":1996,"cota_eje":100.825,"cota_fondo":100.375},"largo_2d":13.1244,"largo_3d":13.125,"pendiente":0.0095,"pendiente_fondo":0.0095,"estructura_entrada":"A1-ENT","estructura_salida":"A1-SAL","capa":"C-PRUEBA-ALC","diferencia_fondo_entrada":0,"diferencia_fondo_salida":0}}}
```

### 4. DECISIVO: marco rectangular 4,00 × 3,25 (pasa)

```json
{"ok":true,"result":{"mensaje":"Añadir el tubo 'M1' (4 × 3.25) a la red 'Prueba 127'","antes":{"tubo":null,"tubos":1},"despues":{"tubo":"M1","familia":"O.D.T. marco de hormigón SI","tamano":"4,000 x 3,250 mm O.D.T. rectangular de hormigón","forma":"Rectangular","diametro_o_ancho_interior":4,"alto_interior":3.25,"espesor_pared":0.3,"entrada":{"x":1050,"y":2010,"cota_eje":101.425,"cota_fondo":99.8},"salida":{"x":1050,"y":1985,"cota_eje":101.175,"cota_fondo":99.55},"largo_2d":25,"largo_3d":25.0012,"pendiente":0.01,"pendiente_fondo":0.01,"estructura_entrada":"M1-ENT","estructura_salida":"M1-SAL","diferencia_fondo_entrada":0,"diferencia_fondo_salida":0}}}
```

### 5. DECISIVO: medida ausente (pasa: error claro, nada escrito)

Marco 4,50 × 0,90 (no está en el catálogo):

```text
{"ok":false,"error":"ArgumentException: La medida marco rectangular 4.5 × 0.9 no está en la lista de piezas de la red: medidas rectangular disponibles: O.D.T. marco de hormigón SI: 1 × 0.5, 1 × 0.625, … 4 × 3.5, 4 × 4, 1.2 × 0.6, 1.2 × 0.9, 1.5 × 0.6, 1.5 × 0.8, 1.5 × 0.9, 2 × 0.8, 2 × 0.9, 4 × 0.8, 4 × 0.9, 5.5 × 0.8, 4 × 3.25. No se inventa: añádela a la lista de piezas (con Part Builder si falta en el catálogo) o usa red_tuberias accion=listar_piezas."}
```

TMC Ø 0,90 (la familia de metal corrugado de la lista solo tiene Ø 0,3):

```text
{"ok":false,"error":"ArgumentException: La medida tubo circular Ø 0.9 de tmc no está en la lista de piezas de la red: medidas circular disponibles: Tubería de metal corrugado SI: Ø 0.3. No se inventa: añádela a la lista de piezas (con Part Builder si falta en el catálogo) o usa red_tuberias accion=listar_piezas."}
```

Ninguna de las dos dejó una entrada en Deshacer ni una copia nueva en `backups\`.

### 6. DECISIVO: lectura con comprobación por el sólido (pasa)

`{"accion":"leer","red":"Prueba 127","comprobar_solido":true}` (extracto de los dos tubos):

```json
{"nombre":"A1","entrada":{"cota_eje":100.95,"cota_fondo":100.5},"salida":{"cota_eje":100.825,"cota_fondo":100.375},"largo_2d":13.1244,"pendiente_fondo":0.0095,"fondo_minimo_por_solido":100.375,"fondo_minimo_por_eje":100.375}
{"nombre":"M1","entrada":{"cota_eje":101.425,"cota_fondo":99.8},"salida":{"cota_eje":101.175,"cota_fondo":99.55},"largo_2d":25,"pendiente_fondo":0.01,"fondo_minimo_por_solido":99.5501,"fondo_minimo_por_eje":99.55}
```

- El fondo leído del sólido 3D coincide con eje − alto / 2: 100,375 = 100,375 y 99,5501 frente a 99,55 (0,1 mm). Esto
  confirma el supuesto «los puntos del tubo son los de su eje».
- Hay cuatro estructuras nulas (A1-ENT, A1-SAL, M1-ENT y M1-SAL), cada una con `tubos` = su tubo.
- La cota Z de una estructura nula la recalcula Civil 3D (por ejemplo, M1-ENT queda en 103,5425). No afecta a las cotas
  del tubo. Está anotado en `miembros_por_verificar_civil3d.md`.

### 7. DECISIVO: lote desde CSV (pasa, tras una corrección)

**Primer intento (red «Prueba 127 b»): fallo.** El plugin creó los dos tubos, pero la verificación posterior abortó con
«El dibujo no refleja el cambio pedido en 'tubos_creados': se pidió 0 y después de escribir tiene 2».

- Causa: el valor esperado se calculaba antes de que `Antes` llenara el plan de obras.
- Corrección: en `Herramientas.RedesTuberias.cs`, `Esperado` es ahora un diccionario que se rellena en `Antes`.
- Se recompiló, se reinstaló y se repitió el paso en una red nueva, «Prueba 127 c». En «Prueba 127 b» siguen los dos
  tubos de aquel intento.

**Segundo intento (red «Prueba 127 c»):**

```json
{"ok":true,"result":{"mensaje":"Crear las obras de obras_red_tuberias.csv en la red 'Prueba 127 c'","antes":{"red_existe":false,"tubos_creados":0},"despues":{"red_existe":true,"tubos_creados":2,"obras_exactas":2,"maxima_diferencia_fondo":0,"informe":[{"obra":"A1","estado":"creada","familia":"Concrete Pipe SI","fondo_entrada":100.5,"fondo_salida":100.375,"diferencia_fondo_entrada":0,"diferencia_fondo_salida":0},{"obra":"M1","estado":"creada","familia":"O.D.T. marco de hormigón SI","fondo_entrada":99.8,"fondo_salida":99.55,"diferencia_fondo_entrada":0,"diferencia_fondo_salida":0}]}}}
```

Al repetir el lote:

```text
{"ok":false,"error":"ArgumentException: No se crea ninguna obra: 2 con error. A1: ya existe un tubo con ese nombre en la red (si_existe = omitir para saltarla) | M1: ya existe un tubo con ese nombre en la red (si_existe = omitir para saltarla) (omitir_errores=true crea las demás)."}
```

Con `"si_existe":"omitir"`:

```text
{"ok":false,"error":"ArgumentException: No queda ninguna obra que crear (mira el informe)."}
```

### 8. CSV con una medida ausente

```text
{"ok":false,"error":"ArgumentException: No se crea ninguna obra: 1 con error. M2: La medida marco rectangular 4.5 × 0.9 no está en la lista de piezas de la red: … No se inventa: … (omitir_errores=true crea las demás)."}
```

### 9. Cabezal de catálogo

Se creó el tubo H1 con `estructuras: ninguna` y después `{"accion":"agregar_estructura","tubo":"H1","extremo":"entrada","tipo":"cabezal"}`:

```json
{"ok":true,"result":{"mensaje":"Añadir la estructura 'H1-ENT' (cabezal) en la entrada del tubo 'H1'","antes":{"estructura":null,"conectada_a":null},"despues":{"estructura":"H1-ENT","conectada_a":"H1","familia":"Concrete Rectangular Headwall SI","tamano":"2,668 x 305 x 2,794 mm Embocadura rectangular de hormigón","tipo":"StructInletOutlet","ubicacion":[1000,2050,101.275],"rotacion_grados":180,"tubos":["H1"]}}}
```

- Las cotas de H1 no cambiaron.
- En planta, el cabezal queda perpendicular al tubo, en la boca de entrada y mirando hacia fuera.
- Un segundo cabezal en la misma boca da `{"ok":false,"error":"ArgumentException: La entrada del tubo 'H1' ya está
  conectada a 'H1-ENT'."}`.

### 10. Comparación con el CSV

`{"accion":"leer","red":"Prueba 127 c","ruta":"…obras_red_tuberias.csv"}`:

```json
"comparacion":{"csv":"obras_red_tuberias.csv","obras":2,"exactas":2,"maxima_diferencia_fondo":0,"tolerancia":0.0005,"errores_csv":[],"filas":[{"obra":"A1","encontrada":true,"ok":true,"diferencia_fondo_entrada":0,"diferencia_fondo_salida":0,"diferencia_xy_entrada":0,"diferencia_xy_salida":0},{"obra":"M1","encontrada":true,"ok":true,"diferencia_fondo_entrada":0,"diferencia_fondo_salida":0,"diferencia_xy_entrada":0,"diferencia_xy_salida":0}]}
```

### 11. Deshacer

Un solo `_.UNDO 1` sin zoom deshizo el lote entero del paso 7, incluida la red «Prueba 127 c», que ese lote había creado.
`leer` ya no la encuentra.

## Pruebas automáticas

- `dotnet test`: 910 superadas, 0 con error. Incluye 13 pruebas nuevas en `RedTuberiasPruebas.cs`.
- `uv run --frozen pytest -q` (PuenteMcp): 463 superadas. Se actualizaron la versión fijada (1.27.0) y el recuento
  (68 herramientas del plugin, 74 en total).
- Evaluador: 21 superadas.
- `CompilarSinCivil` compila con los stubs nuevos.

## Lecciones

- No abras Civil 3D con `open_application` de computer use. Arranca un segundo AutoCAD, que reescribe el archivo del
  token, y el plugin del primero responde «Unauthorized». Ábrelo con su acceso directo `.lnk`.
- Los menús contextuales del Espacio de herramientas no se abren con clics simulados. Para editar la lista de piezas usa
  el comando `AeccEditNetworkPartsList`.
- Los puntos `StartPoint` y `EndPoint` de un `Pipe` están en el **eje** del tubo, no en el fondo. Lo confirmó la lectura
  del sólido 3D (paso 6).
