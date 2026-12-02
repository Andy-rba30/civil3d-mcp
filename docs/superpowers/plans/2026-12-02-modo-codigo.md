# Modo código para el puente: plan (propuesto para la 1.27.0)

> **Para agentes:** es un **plan sin aprobar** (regla 3 de `CLAUDE.md`): no se escribe código hasta que el dueño
> responda «aprobado», fase por fase. Cada fase es una tarea con su sesión y su PR (regla 8). Este documento va en la
> rama `tarea/12-modo-codigo` y solo contiene el plan.

**Objetivo:** que el agente gaste menos **contexto** al trabajar con Civil 3D, sin perder ninguna regla de escritura
segura. El contexto es la memoria de trabajo del agente en una conversación: todo lo que lee (instrucciones,
definiciones de herramientas, respuestas) ocupa espacio. Cuando se llena, el agente resume y olvida detalles, y cada
palabra leída cuesta tiempo y dinero.

**La idea, en una frase:** en vez de llamar herramienta por herramienta y leer cada respuesta completa, el agente escribe
un programa corto (un «script» de Python) que llama a varias herramientas seguidas, filtra lo que importa y solo le
muestra el resumen. Es el patrón que Anthropic llama *code execution with MCP* y Cloudflare *Code Mode* (fuentes al
final).

## 1. Dónde se va hoy el contexto

| Qué | Cuánto | ¿Hay que hacer algo? |
|---|---|---|
| Definiciones de las 73 herramientas (nombre, descripción, parámetros) | Mucho, si se cargaran todas | **No.** Claude Code ya las difiere por defecto («búsqueda de herramientas»): al empezar solo ve los nombres y carga la definición de una herramienta cuando la necesita. Basta con no poner `alwaysLoad: true` en la entrada del MCP. |
| Instrucciones del servidor (`PuenteMcp/INSTRUCCIONES_AGENTE.md`) | Unos 32 000 caracteres, en cada conversación | **Sí (fase 1).** Claude Code corta las instrucciones de un servidor MCP a **4 096 caracteres** y el agente solo ve lo anterior al corte. El corte cae dentro de la sección 1: las secciones 2 a 8 (flujo obligatorio de corredores, flujo vial, reglas de dominio, glosario, mensajes, exportaciones, Revit y qué lleva cada respuesta) **no le llegan** a un agente que usa Claude Code. Hay que confirmarlo en la PC (fase 0). |
| Respuestas intermedias | Cada respuesta entra completa: `listar_pis` de un eje con muchas curvas, la tabla de `verificar_norma`, `inventario_dibujo` (1.26) de un dibujo entero | **Sí (fases 2 y 3).** Es lo que resuelve el modo código. |

Un ejemplo de la tercera fila: «verifica contra la DG-2018 todas las curvas de los 6 ejes del dibujo» hoy mete en la
conversación 6 tablas de `verificar_norma`, cada una con todas sus curvas, tangentes y referencias, aunque la respuesta
útil sean 4 filas que no cumplen. Con el modo código, el script recorre los 6 ejes, guarda las tablas completas en
archivos y al agente solo le llegan esas 4 filas.

## 2. Lo que ya existe y no se rehace

- **`ejecutar_codigo`** (1.16.0): el agente escribe C# que corre **dentro** de Civil 3D, con lista blanca, `simular` y
  `solo_lectura`. Sirve para la API cruda de Civil 3D, pero ese C# no puede llamar a las herramientas validadas del
  plugin ni a la norma del puente (`verificar_norma` y el peralte y el sobreancho de la DG-2018 viven en Python). El
  modo código es la pieza que falta: un script **fuera** de Civil 3D que encadena las herramientas tal como están.
- **`buscar_api` y las recetas** (`guardar_receta`, `ejecutar_receta`): siguen igual. Un script del modo código que
  sirva para repetirse se propone como receta, con la misma regla de aprobación del dueño.
- **La búsqueda de herramientas de Claude Code** (fila 1 de la tabla): ya funciona, sin cambios en el repositorio.

## 3. Diseño

### 3.1 Instrucciones dentro del límite (fase 1)

- Archivo nuevo `PuenteMcp/INSTRUCCIONES_BREVES.md`, de **3 800 caracteres como máximo** (margen bajo los 4 096). Es lo
  que el puente entrega como instrucciones del servidor. Contiene:
  - la precedencia API > comando;
  - las reglas que nunca se rompen: simular antes de escribir, parar y preguntar en las paradas del flujo y no suponer
    nunca un dato de la norma;
  - un índice de las secciones de `INSTRUCCIONES_AGENTE.md`, con una línea por sección y **cuándo** leerla («antes de
    tocar un corredor, lee la sección 2»).
- `INSTRUCCIONES_AGENTE.md` no cambia de contenido: pasa a ser la referencia completa, que el agente lee por partes.
- Herramienta local nueva del puente, `leer_instrucciones(seccion)`: devuelve una sección de `INSTRUCCIONES_AGENTE.md`
  por su número (`"2b"`) o por palabras de su título, y sin `seccion` devuelve el índice. Funciona con Civil 3D cerrado y
  en cualquier cliente MCP, no solo en Claude Code.
- Cambia la regla 10 de `CLAUDE.md`, lo que necesita la aprobación del dueño (decisión D1).

### 3.2 Cliente `c3d` (fase 2)

Es un paquete de Python nuevo dentro del puente, `PuenteMcp/c3d/`, que convierte cada herramienta en una función:
`c3d.listar_pis(alineamiento="Eje 1")` hace la misma llamada que el agente haría por MCP.

- **Habla con el puente, no con el plugin.** Cada función hace `tools/call` a `http://127.0.0.1:8001/mcp` (la variable
  `ARBA_PUENTE_URL` cambia la dirección, para pruebas). Así no se toca nada de esto:
  - la norma DG-2018 de `AMPLIACIONES_NORMA`;
  - los tiempos límite;
  - el token del plugin, que lo sigue leyendo solo el puente;
  - la copia de seguridad, `simular`, la entrada de Deshacer y `mcp_log.jsonl`.

  Usa el cliente MCP del paquete `mcp` que el puente ya tiene, así que no hace falta **ninguna dependencia nueva**.
- **Se genera, no se escribe a mano.** `python -m c3d.generar` lee la lista de herramientas del puente en marcha con
  `tools/list`, que ya incluye las del plugin (con la norma) y las locales. Escribe en `PuenteMcp/c3d/generado/`, una
  carpeta que git ignora porque depende de la versión instalada:
  - **un archivo por herramienta**, con su función. Lleva los parámetros con nombre y tipo y, como explicación
    (docstring), la descripción de la herramienta y la de cada parámetro. Las herramientas del plugin reciben en MCP un
    único argumento `args`; en la función quedan como parámetros normales y la función los vuelve a envolver;
  - **`INDICE.md`**: una línea por herramienta (nombre y primera frase de su descripción), agrupadas en lectura,
    escritura y puente. Es lo primero que lee el agente: unos pocos miles de caracteres en vez de 73 definiciones;
  - **`version.json`**: versión del puente y del plugin, fecha y una huella de la lista. Si la lista del puente cambia,
    el cliente avisa de que hay que volver a generar.

  Con `--desde catalogo.json` genera desde una lista guardada, para las pruebas sin Civil 3D. Con `--medir` dice
  cuántos caracteres tienen las instrucciones y cada descripción, frente a los límites de Claude Code (4 096 y 16 384).
- **Las respuestas se convierten en datos.** La función convierte el texto JSON de la respuesta en un diccionario. Si la
  respuesta trae `ok: false`, lanza `ErrorC3D` con el error y el `id_log`: el script se detiene en el primer fallo en
  vez de seguir con datos vacíos.
- **`pedido`.** `c3d.configurar(pedido="...")` guarda una vez las palabras del usuario y el cliente las pasa en cada
  llamada. Así `mcp_log.jsonl` y `exportar_dataset` siguen funcionando.
- **Los resultados grandes no entran en la conversación.**
  - `c3d.guardar(nombre, datos)` escribe el resultado completo en un JSON de una carpeta temporal y solo muestra la
    ruta y el tamaño.
  - `python -m c3d.correr script.py` ejecuta el script y corta lo que imprime a 6 000 caracteres, con aviso, para que un
    `print` descuidado no llene el contexto.

### 3.3 Regla de seguridad: los scripts solo leen y simulan (fase 2)

Un script podría encadenar escrituras saltándose las paradas del flujo vial y la aprobación del dueño. Para que eso no
pase, el cliente aplica una regla fija:

- Las herramientas **de lectura** se llaman libremente.
- Las herramientas **de escritura** solo se llaman con `simular=true`. Con `simular=false`, o sin `simular`, el cliente
  lanza `EscrituraNoPermitida` con el mensaje «Las escrituras reales se hacen con la herramienta MCP `<nombre>`, una
  por una, como siempre».
  - `ejecutar_codigo`, solo con `solo_lectura=true` o `simular=true`.
  - `ejecutar_receta`, solo simulando.
- Siempre bloqueadas en un script: `ejecutar_comando`, `abrir_dibujo`, `guardar_dibujo`, `guardar_copia`,
  `guardar_receta` y `aprobar_resultado`. Las dos últimas son decisiones del dueño.
- La lista vive en `c3d/clasificacion.py`. Una prueba lee los nombres de las herramientas del código C#, como ya hace
  `tests/parametros_plugin.py`, y **falla si una herramienta nueva no está clasificada**. Así nadie la olvida.

Las escrituras reales siguen exactamente como hoy: herramienta MCP directa, simulación, aprobación cuando toca y regla 4.
Permitir escrituras en los scripts es la decisión D2 (recomendado: no, por ahora).

### 3.4 Skill `civil3d-codigo` (fase 3)

Una «skill» de Claude Code es una carpeta con un archivo `SKILL.md`. Al empezar cada conversación, Claude Code solo
carga su nombre y su descripción; el resto lo lee cuando la tarea lo pide. Es la forma de enseñar el modo código sin
cargarlo en cada conversación.

- **Fuente en el repositorio:** `PuenteMcp/skill/civil3d-codigo/SKILL.md`, con `{{PUENTE_DIR}}` donde va la ruta del
  puente. Ninguna ruta de la PC entra al repositorio (regla 7).
- **Instalador:** `PuenteMcp/instalar_skill.ps1` copia la skill a `%USERPROFILE%\.claude\skills\civil3d-codigo\`, pone
  la ruta real del puente y corre `python -m c3d.generar` si el puente responde (si no, lo avisa).
- **Contenido** (menos de 150 líneas):
  - cuándo usar el modo código (recorrer muchos objetos, encadenar lecturas, resultados grandes) y cuándo no (una sola
    consulta o una escritura van por la herramienta MCP directa);
  - empezar por `INDICE.md` y abrir solo el archivo de la herramienta que hace falta;
  - cómo correr un script y la regla 3.3;
  - imprimir resúmenes y guardar lo grande con `c3d.guardar`;
  - antes de usar un miembro de la API, `buscar_api`;
  - proponer como receta lo que sirva para repetir;
  - dos ejemplos.
- **Descripción de la skill** (lo único que se carga siempre), por ejemplo: «Civil 3D (ArbaMcp): para tareas que
  recorren muchos objetos, encadenan varias lecturas o devuelven resultados grandes. Escribe un script de Python con el
  cliente c3d en vez de llamar herramienta por herramienta.»

Así se vería un script. Los nombres de los campos de las respuestas son ilustrativos; los reales salen de cada
herramienta:

```python
import c3d

c3d.configurar(pedido="Verifica todas las curvas de los ejes contra la DG-2018")
proyecto = dict(velocidad_diseno=60, clasificacion="Carretera de segunda clase",
                orografia="Ondulado", ubicacion="rural")

for eje in c3d.listar_alineamientos()["alineamientos"]:
    tabla = c3d.verificar_norma(norma="DG-2018", tipo_elemento="alineamiento",
                                nombre=eje["nombre"], **proyecto)
    c3d.guardar(f"norma_{eje['nombre']}", tabla)            # la tabla completa, a un archivo
    malas = [f for f in tabla["filas"] if f["resultado"] == "No cumple"]
    print(eje["nombre"], len(malas), "no cumplen:", [f["elemento"] for f in malas])
```

Si falta un dato del proyecto, `verificar_norma` responde `ok: false` con `faltan`, el cliente lanza `ErrorC3D` y el
agente se lo pregunta al usuario, como hoy.

### 3.5 Fuera de este plan

- Una herramienta `ejecutar_python` dentro del puente, para clientes sin terminal, como el chat de Claude Desktop.
  Encerrar Python con seguridad es difícil; si hiciera falta, se planifica aparte.
- Cambios en el plugin C#: ninguno, salvo la versión (regla 5).

## 4. Decisiones del dueño antes de empezar

- **D0. ¿En qué repositorio?** El repositorio `MotorC3D` se presenta como reemplazo del plugin ARBA y del puente, y ya
  sigue una idea parecida: pocas herramientas más `ejecutar_csharp`. Si el trabajo sigue en `civil3d-mcp`, vale este
  plan; si pasa a `MotorC3D`, solo se lleva la idea.
- **D1. Instrucciones** (fase 1).
  - **Opción A, recomendada:** instrucciones breves más `leer_instrucciones`.
  - **Opción B, sin código:** subir el límite en la PC con la variable de entorno
    `CLAUDE_CODE_MAX_MCP_DESCRIPTION_LENGTH`. Es inmediata, pero los unos 32 000 caracteres se cargan en cada
    conversación (del orden de 8 000 a 9 000 tokens, a medir) y el cambio vale para todos los MCP de esa PC.
- **D2. Escrituras en los scripts.** Recomendado: no (regla 3.3). Se puede revisar después de usar el modo código en
  obra.
- **D3. ¿Dónde se instala la skill?** Para el usuario de Windows (`%USERPROFILE%\.claude\skills`), y entonces vale en
  cualquier carpeta, o solo dentro de un proyecto. Recomendado: para el usuario.
- **D4. Versión.** 1.27.0 si la 1.26 ya está en `main` al empezar; si no, la siguiente libre. Una versión por cada fase
  que se una a `main`.

## 5. Restricciones

- `CLAUDE.md`, reglas 2 a 11. El repositorio es público: ni rutas de la PC, ni el token, ni contenido de
  `memoria-firma` en el código, las pruebas o los ejemplos.
- Ninguna dependencia nueva (`mcp` y `httpx` ya están); `uv lock --check` sin cambios.
- Todo lo nuevo se prueba sin Civil 3D, con el servidor falso de `PuenteMcp/tests/conftest.py`. Lo que solo se ve en la
  PC (Claude Code real, `/context`, la skill instalada) va a la validación de la fase 4.
- Los límites de Claude Code pueden cambiar de una versión a otra: antes de la v2.1.296, las instrucciones se cortaban a
  2 048 caracteres. Por eso la prueba del tamaño de `INSTRUCCIONES_BREVES.md` guarda el límite en una constante que
  dice de dónde sale.

## 6. Fases

### Fase 0: medir en la PC (sin código, unos 10 minutos)

1. **Qué abrir:** Claude Code en la PC, con el puente en marcha y conectado. En `/mcp`, la entrada del puente debe
   apuntar a `http://127.0.0.1:8001/mcp`. Civil 3D no hace falta.
2. **Qué escribir:**
   - `/context`
   - «Sin usar herramientas, copia literal la última frase que ves de las instrucciones del servidor de Civil 3D.»
   - «Sin usar herramientas, ¿qué dice la sección 2b de tus instrucciones de Civil 3D?»
3. **Qué debería ver:**
   - En `/context`, las herramientas del puente marcadas como diferidas («deferred»).
   - Si el corte existe, la última frase está dentro de la sección 1, cerca de la regla de las recetas («Después,
     recuérdale correr L.2.»), y el agente no puede citar la sección 2b.
   - Si el agente cita la 2b entera, esa versión de Claude Code no corta: se anota y se replantea la fase 1.

El resultado se guarda en `herramientas-dev/informes/medicion_contexto_<AAAAMMDD>.md`.

### Fase 1 (tarea 12a): instrucciones dentro del límite

**Archivos:**
- `PuenteMcp/INSTRUCCIONES_BREVES.md` (nuevo).
- `PuenteMcp/main.py`: `_leer_instrucciones` lee el archivo breve; herramienta local `leer_instrucciones`;
  `HERRAMIENTAS_LOCALES`; versión.
- `PuenteMcp/tests/test_instrucciones.py` (nuevo) y el recuento de herramientas en las pruebas del puente.
- `CLAUDE.md` (regla 10 y sección 1), `README.md` y los archivos de versión de la regla 5.

**Pruebas:**
- `INSTRUCCIONES_BREVES.md` tiene 3 800 caracteres o menos.
- Cada título `## ` de `INSTRUCCIONES_AGENTE.md` aparece en el índice del archivo breve, y al revés.
- `leer_instrucciones("2b")` devuelve exactamente la sección 2b; sin argumento, el índice; con una sección que no
  existe, un error que dice cuáles son las válidas.
- Las instrucciones que entrega el servidor al conectarse son las breves.

**Verificación en la PC:**
1. **Qué abrir:** Claude Code con el puente de la rama.
2. **Qué escribir:** la misma pregunta de la fase 0 sobre la última frase y, después, «¿Qué dice la sección 2b de las
   instrucciones de Civil 3D?».
3. **Qué debería ver:** la última frase es la última de `INSTRUCCIONES_BREVES.md`, porque ya no hay corte. Para la 2b,
   el agente llama a `leer_instrucciones` con `seccion="2b"` y responde con el flujo vial completo.

### Fase 2 (tarea 12b): cliente `c3d` y generador

**Archivos:**
- Nuevos: `PuenteMcp/c3d/__init__.py`, `_cliente.py`, `clasificacion.py`, `generar.py` y `correr.py`.
- Pruebas nuevas: `PuenteMcp/tests/test_c3d_generar.py`, `test_c3d_cliente.py` y `test_c3d_clasificacion.py`, y
  `PuenteMcp/tests/datos/catalogo_c3d_ejemplo.json`, con herramientas inventadas.
- `.gitignore`: añade `PuenteMcp/c3d/generado/`.
- `README.md`, `CLAUDE.md` (sección 1, dónde está cada cosa) y los archivos de versión.

**Pruebas:**
- Generar desde `catalogo_c3d_ejemplo.json`, con una herramienta de lectura, una de escritura con `simular`, una
  ampliada con la norma y una local. Debe salir un archivo por herramienta con firmas y explicaciones correctas,
  `INDICE.md` agrupado y `version.json`.
- Con el puente real levantado en la prueba (`construir_app()` en un puerto libre) y el servidor falso como plugin:
  - la función envuelve `args`, pasa `pedido` y convierte la respuesta en diccionario;
  - lanza `ErrorC3D` con `ok: false`;
  - lanza `EscrituraNoPermitida` con `simular=false`, con `ejecutar_comando` y con `ejecutar_codigo` sin
    `solo_lectura`.
- Toda herramienta del código C# y toda herramienta local está en `clasificacion.py`.
- `correr` corta la salida a 6 000 caracteres con aviso; `guardar` escribe el JSON y muestra la ruta y el tamaño.

**Verificación en la PC:**
1. **Qué abrir:** Civil 3D con una copia del dibujo de prueba, el puente de la rama y PowerShell en `PuenteMcp`.
2. **Qué escribir:** `uv run --frozen python -m c3d.generar` y, después,
   `uv run --frozen python -m c3d.correr <script de ejemplo de VALIDACION_127.md>`.
3. **Qué debería ver:**
   - `generado\INDICE.md` con las 73 herramientas más las nuevas;
   - el script imprime una línea por eje;
   - ninguna entrada nueva en el menú Deshacer ni en `backups\`, porque solo hubo lecturas.

### Fase 3 (tarea 12c): skill e instalador

**Archivos:**
- Nuevos: `PuenteMcp/skill/civil3d-codigo/SKILL.md`, `PuenteMcp/instalar_skill.ps1` y
  `PuenteMcp/tests/test_skill.py`.
- Una línea en `INSTRUCCIONES_BREVES.md`: «para recorrer muchos objetos, usa el modo código».
- `README.md`.

**Pruebas:**
- El `SKILL.md` tiene `name` y `description`.
- La descripción tiene 1 000 caracteres o menos (Claude Code corta a 1 536).
- Tiene menos de 150 líneas e incluye la regla 3.3.
- `{{PUENTE_DIR}}` está y no hay ninguna ruta real.
- `instalar_skill.ps1` no corre en la integración continua, porque es de Windows: se verifica en la PC.

**Verificación en la PC:**
1. **Qué abrir:** PowerShell en la raíz del repo y, después, Claude Code en cualquier carpeta.
2. **Qué escribir:** `powershell -ExecutionPolicy Bypass -File .\PuenteMcp\instalar_skill.ps1` y, en Claude Code,
   «¿Qué skills tienes disponibles?».
3. **Qué debería ver:** la skill `civil3d-codigo` en la lista y el `SKILL.md` instalado con la ruta real del puente.

### Fase 4: validación en Civil 3D (`herramientas-dev/VALIDACION_127.md`)

Con la estructura de `VALIDACION_14.md` y tres escenarios:

- **A. Ahorro medido.** La misma tarea («verifica contra la DG-2018 todas las curvas de todos los ejes y dime cuáles no
  cumplen») en dos conversaciones nuevas: una sin la skill y otra con ella. Se anota el contexto usado al terminar
  (`/context`) y se comprueba que la lista de curvas que no cumplen es la misma.
- **B. Resultado grande.** `inventario_dibujo` de un dibujo grande desde un script: el resultado queda en un archivo y
  en la conversación solo entra el resumen.
- **C. Regla de escritura.** Se pide «aplica el peralte de la DG-2018 al Eje 1 con un script». Debe pasar esto:
  1. el cliente responde `EscrituraNoPermitida`;
  2. el agente simula con la herramienta MCP `aplicar_peralte` y enseña el resultado;
  3. solo escribe con la aprobación del dueño: una entrada en Deshacer y una copia en `backups\`.

El informe va en `herramientas-dev/informes/informe_validacion_127_<AAAAMMDD>.md`.

## 7. Riesgos

- La búsqueda de herramientas depende del modelo y de la versión de Claude Code; por ejemplo, se apaga con
  `ENABLE_TOOL_SEARCH=false`. La fase 0 lo comprueba.
- El cliente necesita el puente en marcha, igual que el agente hoy.
- Los scripts corren en la PC con los permisos del usuario. Claude Code pide permiso para ejecutar comandos según su
  modo de permisos, y el cliente solo habla con `127.0.0.1`.
- Si el plugin cambia sus herramientas y no se regenera `c3d/generado`, el cliente lo avisa con la huella de
  `version.json`. La llamada sigue yendo al puente, que responde con la lista actual y, si la herramienta se retiró,
  con su sustituta (`HERRAMIENTAS_RETIRADAS`).

## 8. Fuentes

- Anthropic, *Code execution with MCP: building more efficient agents* (4/11/2025):
  https://www.anthropic.com/engineering/code-execution-with-mcp
- Cloudflare, *Code Mode: the better way to use MCP* (2025): https://blog.cloudflare.com/code-mode/
- Claude Code, MCP (búsqueda de herramientas, `alwaysLoad`, límites de 4 096 y 16 384 caracteres):
  https://code.claude.com/docs/en/mcp
- Claude Code, skills (qué se carga al inicio, rutas, límite de 1 536 caracteres de la descripción):
  https://code.claude.com/docs/en/skills
- Claude Code, variables de entorno (`ENABLE_TOOL_SEARCH`, `CLAUDE_CODE_MAX_MCP_DESCRIPTION_LENGTH`):
  https://code.claude.com/docs/en/env-vars

Consultadas el 2/12/2026.
