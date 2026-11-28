# Validación de ArbaMcp 1.23.0 en Civil 3D 2027: ensamblajes

Eres el agente que prueba en la PC del dueño. Tu tarea: instalar la **1.23.0** (rama `tarea/8.1-crear-ensamblaje`) y
comprobar con el MCP `civil3d` las tres herramientas nuevas: `listar_paleta_subensamblajes`, `crear_ensamblaje` y
`cambiar_parametros_subensamblaje`. Nada de esto se ha ejecutado aún en Civil 3D: el código se compiló contra las DLL
reales, pero ningún miembro nuevo de la API se ha llamado (ver `miembros_por_verificar_civil3d.md`, sección 1.23.0).

Documentos de referencia: `docs/superpowers/specs/2026-11-28-crear-ensamblaje-design.md` (diseño),
`ArbaMcp/CONTRATO.md` (filas 1.23.0 y regla 9 de «Seguridad de escritura»).

## Reglas

- **No marques OK lo que no viste.** Cada OK lleva la respuesta literal del MCP (o el extracto que importa).
- **Un dibujo nuevo sin guardar** (plantilla métrica) para todo, salvo que se diga otra cosa. Nada de dibujos de obra.
- Si un paso falla, pega el error literal y **sigue con el siguiente** que no dependa de él.
- No toques código ni el repositorio.
- Las líneas de `mcp_log.jsonl` se copian literales con `Get-Content -Encoding UTF8`.
- Informe en `herramientas-dev/informes/informe_validacion_123_<AAAAMMDD>.md`.

## Paso 0. Instalar y comprobar la versión

Civil 3D cerrado. En `ArbaMcp\`: `.\instalar.ps1`. Abre Civil 3D, un dibujo nuevo y pulsa **Conexión IA**.
`ping` → `"version": "1.23.0"`. Lista de herramientas del puente: deben salir las tres nuevas (67 en total).

## Paso 1. Paleta (lectura)

`listar_paleta_subensamblajes` con `{"buscar":"BasicLane","parametros":true}`.
Esperado: `piezas[0].clase` = `Subassembly.BasicLane`, `categoria` = `Basic`, parámetros `Width` (3.6), `Depth` (0.2) y
`Slope` (−0.02), sin `Side`. Sin argumentos: `total` mayor que 50 y `categorias` con `Basic`, `Lanes`, `Shoulders`,
`Daylight`, `Generic`. **Decisivo**: si dice que no encuentra la paleta, copia la carpeta que lista y para.

## Paso 2. Simulación de un ensamblaje (decisivo: primera llamada real a la API nueva)

`crear_ensamblaje` con `simular=true`:

```json
{"nombre":"Prueba 1","simular":true,"piezas":[
 {"id":"carril_d","clase":"Subassembly.BasicLane","lado":"derecha","parametros":{"Width":3.5}},
 {"id":"berma_d","clase":"Subassembly.BasicShoulder","lado":"derecha"},
 {"id":"carril_i","clase":"Subassembly.BasicLane","lado":"izquierda","parametros":{"Width":3.5}},
 {"id":"berma_i","clase":"Subassembly.BasicShoulder","lado":"izquierda"}]}
```

Esperado: `simulado: true`, `datos.piezas` con 4 piezas, `carril_d.parametros_pedidos.Width` = 3.5,
`berma_d.engancha_en` = `Prueba 1 - carril_d`, `por_defecto` con los demás parámetros, `datos.no_coincide` vacío y
`datos.copia` con ruta. Después: `listar_ensamblajes` **no** debe mostrar `Prueba 1` (la transacción se abortó) y en el
dibujo no debe verse nada. Anota la entrada de arriba del menú Deshacer (se espera «Grupo de comandos»).
Si falla, pega el error literal: dice qué miembro de la API no funcionó.

## Paso 3. Creación real

La misma llamada sin `simular`. Esperado: `simulado: false`, `cambios` con `existe` y `numero_piezas`, un archivo nuevo
en `%LOCALAPPDATA%\ArbaMcp\backups`. `listar_ensamblajes`: `Prueba 1` con 4 subensamblajes, lados correctos y
`parametros_detalle` con `Width` = 3.5 en los carriles. **Captura** del ensamblaje en pantalla (sin datos de obra):
los carriles a cada lado del marcador y las bermas en el borde exterior de cada carril.

## Paso 4. Deshacer la creación

Sin zoom ni encuadre desde el paso 3: `ejecutar_comando` `_.UNDO 1`. `listar_ensamblajes` ya no muestra `Prueba 1`.
Repite el paso 3 para seguir.

## Paso 5. Errores sin tocar el dibujo

1. Repite el paso 3: error «Ya existe el ensamblaje 'Prueba 1'», sin entrada nueva en Deshacer ni copia nueva.
2. `clase` = `Subassembly.NoExiste`: error con «listar_paleta_subensamblajes».
3. `parametros` `{"Ancho":3}` en un carril con `simular=true`: error con la lista de parámetros (clave y nombre visible).

## Paso 6. Cambiar parámetros

`cambiar_parametros_subensamblaje` con `{"ensamblaje":"Prueba 1","cambios":[{"subensamblaje":"Prueba 1 - carril_d","parametros":{"Width":3.0}}],"simular":true}`
→ `antes` 3.5, `despues` 3.0, `corredores_afectados` vacío. Sin `simular`: `despues` 3.0 leído del dibujo.
Después, sin zoom, `_.UNDO 1` y `listar_ensamblajes`: ¿`Width` vuelve a 3.5? (Anótalo: decide si hace falta un
deshacer propio de parámetros.)

## Paso 7. Corredor con el ensamblaje nuevo (si hay un eje con rasante y terreno)

Con un dibujo de prueba que tenga eje, rasante y superficie: crea `Prueba 1` y luego `crear_corredor` con él. Después
`cambiar_parametros_subensamblaje` sobre un carril: `corredores_afectados` debe nombrar el corredor; luego
`reconstruir_corredor` y `estado_corredor` (`esta_desactualizado: false`) y `seccion_corredor` con el ancho nuevo.

## Informe

Una sección por paso con OK / FALLO / NO HECHO, la respuesta literal y, al final, la tabla de miembros de la sección
1.23.0 de `miembros_por_verificar_civil3d.md` con el estado observado de cada uno.
