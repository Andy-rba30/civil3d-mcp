# Validación de ArbaMcp 1.27.0: redes de tuberías (`red_tuberias`)

Qué cambia:

- **Herramienta nueva:** `red_tuberias`, una sola herramienta con acciones (criterio del dueño: no llenar el MCP de
  herramientas). Escritura, con `simular`: `crear` (red nueva o reutilizada), `agregar_tubo` (tubo circular o marco
  rectangular entre dos bocas, con las cotas de **fondo**), `agregar_estructura` (nula o cabezal, conectada al tubo) y
  `crear_obras_desde_csv` (lote con informe por obra). Lectura, sin entrada en Deshacer: `leer` (cotas de fondo, largo,
  pendiente, piezas y conexiones; con `ruta`, compara con el CSV) y `listar_piezas`.
- **La medida nunca se inventa:** si el diámetro o el ancho × alto pedidos no están en la lista de piezas de la red, la
  herramienta responde un error con las medidas que sí hay, sin tocar el dibujo.
- **Cotas:** los puntos de un tubo de Civil 3D son los de su **eje**; la herramienta pone el eje en fondo + alto
  interior / 2 y, al leer, da `cota_fondo` = eje − alto interior / 2. Antes de confirmar vuelve a leer las cotas: si
  difieren más de 0,5 mm, aborta y no deja nada escrito.

Los miembros de la API están en `miembros_por_verificar_civil3d.md`, sección 1.27.0. El plugin compila contra las DLL
reales de Civil 3D 2027.

## Requisitos

- Plugin 1.27.0 instalado (`ArbaMcp\instalar.ps1` con Civil 3D cerrado) y el puente reiniciado. `ping` debe responder
  `"version": "1.27.0"`.
- Una **copia** de un dibujo de prueba genérico (nunca uno de obra), por ejemplo `C:\Proyectos\prueba\prueba_127.dwg`,
  guardado en disco, con una **lista de piezas** de redes de tuberías que tenga:
  - un tubo circular de concreto de **900 mm** (catálogo *Metric Pipes*, «Circular Concrete Pipe»);
  - una familia rectangular con la medida **4000 × 3250 mm** (no está en el catálogo de serie: se añade con Part Builder,
    por ejemplo en una familia «Rectangular Culvert»);
  - una **estructura nula** (*Null Structure*) y, si se quiere probar el paso 9, un cabezal de *Inlet-Outlets*.
- `herramientas-dev\datos_prueba\obras_red_tuberias.csv` y `obras_red_tuberias_medida_ausente.csv` (4,50 × 0,90, que no
  está en el catálogo) copiados a `C:\Proyectos\prueba\`.
- Para editar la lista de piezas con el puntero: el menú contextual del Espacio de herramientas no se abre con clics
  simulados; el comando `AeccEditNetworkPartsList` abre el mismo editor (lista → lápiz → pestaña Tuberías → clic
  derecho en la familia → «Añadir tamaño de pieza»).

## Reglas

Simula siempre primero (`simular: true`). Nunca en un dibujo de obra. Si un paso **DECISIVO** falla, para y copia la
respuesta literal y la última línea de `mcp_log.jsonl` (`Get-Content -Encoding UTF8 mcp_log.jsonl | Select-Object
-Last 1`). Entre una escritura y su `_.UNDO 1` no hagas zoom ni encuadre.

## Pasos

0. `ping` → `"version": "1.27.0"`.
1. `red_tuberias` `{"accion": "listar_piezas"}` → `lista_piezas` con su nombre; en `tubos`, la familia de concreto con
   un tamaño `"medida": "Ø 0.9"` y la rectangular con `"medida": "4 × 3.25"`; en `estructuras`, la nula con
   `"tipo": "StructNull"`. Las medidas en metros (si salen 900 o 4000, las unidades del catálogo no se convirtieron:
   anótalo). Sin entrada en el menú Deshacer.
2. `{"accion": "crear", "red": "Prueba 127", "capa": "C-PRUEBA-ALC", "simular": true}` y después sin `simular` →
   `despues.existe: true`, `lista_piezas` la del paso 1, `capa: "C-PRUEBA-ALC"`, `tubos: 0`. Una entrada «Grupo de
   comandos» en Deshacer y una copia en `backups\`. Repetir la llamada → `ok: true` con el aviso «La red 'Prueba 127' ya
   existía: se reutiliza sin cambios.».
3. **DECISIVO.** `{"accion": "agregar_tubo", "red": "Prueba 127", "nombre": "A1", "forma": "circular", "diametro": 0.9,
   "material": "concreto", "x_ent": 1000, "y_ent": 2000, "z_ent": 100.5, "x_sal": 1012.5, "y_sal": 1996,
   "z_sal": 100.375, "estructuras": "nula"}` (simulado y real) → `despues.entrada.cota_fondo: 100.5`,
   `despues.salida.cota_fondo: 100.375`, `entrada.cota_eje: 100.95`, `diferencia_fondo_entrada: 0`,
   `diferencia_fondo_salida: 0`, `estructura_entrada: "A1-ENT"`, `estructura_salida: "A1-SAL"`.
4. **DECISIVO.** Lo mismo con un marco: `"nombre": "M1", "forma": "rectangular", "ancho": 4, "alto": 3.25`,
   `x_ent 1050, y_ent 2010, z_ent 99.8, x_sal 1050, y_sal 1985, z_sal 99.55` → `cota_fondo` 99.8 y 99.55,
   `alto_interior: 3.25`, `cota_eje` 101.425 y 101.175, diferencias 0.
5. **DECISIVO.** Medida ausente: `"nombre": "M2", "forma": "rectangular", "ancho": 4.5, "alto": 0.9, ...` → `ok: false`,
   error «La medida marco rectangular 4.5 × 0.9 no está en la lista de piezas de la red: medidas rectangular
   disponibles: ... No se inventa: ...». Sin entrada nueva en Deshacer ni copia nueva.
6. **DECISIVO.** `{"accion": "leer", "red": "Prueba 127", "comprobar_solido": true}` → dos tubos con las cotas de los
   pasos 3 y 4, `largo_2d` 13.1244 (A1) y 25 (M1), `pendiente_fondo` 0.0095 y 0.01, y `fondo_minimo_por_solido` igual a
   `fondo_minimo_por_eje` con ±0,005 (si no, el supuesto «los puntos del tubo son los del eje» es falso: anótalo con los
   dos valores). Cuatro estructuras con `tubos` = su tubo. En Civil 3D, Propiedades de A1: «Elevación de fondo inicial»
   100.500 y «final» 100.375.
7. **DECISIVO.** Lote: borra los tubos con `_.UNDO` hasta antes del paso 3 (o usa otra red, `"red": "Prueba 127 b"`) y
   `{"accion": "crear_obras_desde_csv", "red": "Prueba 127 b", "ruta": "C:\\Proyectos\\prueba\\obras_red_tuberias.csv",
   "simular": true}` → `despues.obras` con A1 y M1, familia y tamaño elegidos. Real → `tubos_creados: 2`,
   `obras_exactas: 2`, `maxima_diferencia_fondo: 0`, una sola entrada en Deshacer. Repetir → error «ya existe un tubo con
   ese nombre» y nada escrito; con `"si_existe": "omitir"` → error «No queda ninguna obra que crear».
8. `{"accion": "crear_obras_desde_csv", "red": "Prueba 127 b", "ruta": "...obras_red_tuberias_medida_ausente.csv"}` →
   error «No se crea ninguna obra: 1 con error. M2: La medida ... no está en la lista de piezas ...».
9. Opcional: `{"accion": "agregar_estructura", "red": "Prueba 127", "tubo": "M1", "extremo": "entrada", "tipo":
   "cabezal"}` → error «ya está conectada a 'M1-ENT'» (la boca ya tiene la nula). En un tubo sin estructuras (crea uno con
   `estructuras: ninguna`), `tipo: cabezal` → el cabezal queda conectado y mirando hacia fuera del tubo (compruébalo en
   planta); las cotas del tubo no cambian.
10. `{"accion": "leer", "red": "Prueba 127 b", "ruta": "C:\\Proyectos\\prueba\\obras_red_tuberias.csv"}` →
    `comparacion.exactas: 2`, `maxima_diferencia_fondo: 0`.
11. `_.UNDO 1` sin zoom → la red del paso 7 se queda sin los dos tubos (`leer` da `tubos: []`).

## Informe

Guárdalo en `herramientas-dev/informes/informe_validacion_127_<AAAAMMDD>.md`, con la respuesta literal de cada paso
decisivo, lo que se vio en Propiedades (paso 6) y las líneas de `mcp_log.jsonl` de los errores.
