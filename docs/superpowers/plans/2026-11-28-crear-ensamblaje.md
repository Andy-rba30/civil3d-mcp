# Crear ensamblajes desde el MCP: plan de implementación (1.23.0)

> **Para agentes:** se ejecuta en esta misma sesión (el dueño pidió implementarlo directamente), tarea por tarea.

**Objetivo:** tres herramientas nuevas del plugin (`listar_paleta_subensamblajes`, `crear_ensamblaje`,
`cambiar_parametros_subensamblaje`) y su integración en el flujo vial.

**Arquitectura:** la lógica sin AutoCAD (lectura de los `.atc`, validación de la lista `piezas`, nombres y valores de
parámetros, comparación) va en `ArbaMcp.Nucleo/Ensamblaje.cs` y se prueba con xUnit; la parte de Civil 3D va en
`ArbaMcp/Herramientas.Ensamblajes.cs` por `Escritura.Ejecutar` / `Escritura.CrearObjeto`.

**Tecnología:** .NET 10, xUnit, API de Civil 3D 2027.

**Diseño:** `docs/superpowers/specs/2026-11-28-crear-ensamblaje-design.md`.

## Restricciones globales

- Reglas 3 a 11 de `CLAUDE.md`; versión **1.23.0** en todos los archivos de la regla 5.
- Nada de catálogos, DLL ni volcados de Autodesk en el repositorio: el `.atc` de las pruebas es inventado.
- Rama `tarea/8.1-crear-ensamblaje`; commits solo con el visto bueno del dueño.

## Decisiones tomadas al planificar (a la vista del código y de los catálogos instalados)

1. **Los parámetros salen del `.atc`.** Cada herramienta del catálogo trae `<Params>` con la clave, el tipo
   (`Double`, `Long`, `String`, `Bool`), el valor métrico por defecto y las opciones de lista (`<Enum>`). Así
   `listar_paleta_subensamblajes` los da sin importar nada, y por eso se retira su opción `parametros=true` (el diseño
   lo permitía). Los nombres visibles del catálogo son recursos de una DLL (`resource="501"`), no texto: la pieza se
   nombra por su clase (`BasicLane`) y su categoría sale del nombre del archivo (`Basic`, `Lanes`, `Daylight`...).
2. **«Valor por defecto de Civil 3D» = el de la paleta.** Un parámetro que el usuario no da toma el valor del `.atc`,
   que es el que Civil 3D pone al insertar la pieza desde la paleta. Si al importar Civil 3D deja otro valor, se escribe
   el de la paleta y la respuesta lo dice (`fuente: "paleta"`).
3. **Simulación de `crear_ensamblaje` en contexto Documento.** Nuevo campo `Herramienta.SimularEnDocumento`; el
   servidor no pasa esas simulaciones a contexto Aplicación. Dentro, la herramienta distingue con
   `HiloPrincipal.EnTrabajoDeDocumento`: en Documento importa las piezas y aborta la transacción (con copia, como
   `ejecutar_codigo`); en Aplicación (la comprobación previa de 1.10.1, que no cambia) solo valida sin importar.
4. **Enganche.** `engancha_en: "eje"` → `Assembly.AddSubassembly(id)`; una pieza → `AddSubassembly(id, punto)` con el
   punto de la pieza madre elegido por `punto` (índice o código) o, si falta, el de mayor desplazamiento absoluto y,
   a igualdad, el más alto. Se verifica con `Subassembly.SubassemblyHookTo` (confirmado en el catálogo).
5. **`cambiar_parametros_subensamblaje`** usa la simulación normal (bloqueo de lectura): no necesita importar nada.

## Tarea 1: núcleo `Ensamblaje.cs` y pruebas

**Archivos:** crear `ArbaMcp.Nucleo/Ensamblaje.cs`, `ArbaMcp.Pruebas/EnsamblajePruebas.cs`.

**Produce:**
- `PiezaPaleta { Clase, Nombre, Categoria, Archivo, Palabras, List<ParametroPaleta> Parametros }`,
  `ParametroPaleta { Clave, Tipo ("double"|"long"|"string"|"bool"), PorDefecto (object), List<OpcionPaleta> Opciones }`,
  `OpcionPaleta { Nombre, Valor }`.
- `PaletaSubensamblajes.EsCatalogoDeSubensamblajes(string archivo)`: `C3D Metric * Subassembly Catalog.atc` sin `VBA`.
- `PaletaSubensamblajes.Categoria(string archivo)`: `"C3D Metric Basic Subassembly Catalog.atc"` → `"Basic"`.
- `PaletaSubensamblajes.Leer(string xml, string archivo) → List<PiezaPaleta>` (solo `DotNetClass`; sin `Side`, que se
  maneja con `lado`).
- `PaletaSubensamblajes.Filtrar(lista, categoria, buscar)` y `Resolver(lista, clase)`: acepta `BasicLane` o
  `Subassembly.BasicLane`, sin distinguir mayúsculas; error con hasta 5 parecidas.
- `PiezaPedida { Id, Clase, Lado ("izquierda"|"derecha"|"ninguno"), EnganchaEn ("eje" o id), Punto (string o null),
  Dictionary<string, JsonElement> Parametros }`.
- `Ensamblaje.LeerPiezas(JsonElement piezas) → List<PiezaPedida>` con las reglas: lista no vacía (máx. 30), `id` y
  `clase` obligatorios, ids únicos, `lado` válido, `engancha_en` = `eje` o un id **anterior**; por defecto la anterior
  del mismo lado o `eje`.
- `Ensamblaje.NombrePieza(ensamblaje, id)` → `"<ensamblaje> - <id>"`.
- `Ensamblaje.ResolverParametro(string pedido, IList<(string clave, string nombre)> disponibles) → clave`.
- `Ensamblaje.ConvertirValor(JsonElement v, string tipo, IList<OpcionPaleta> opciones) → object`.
- `Ensamblaje.Iguales(object esperado, object leido)` con ±0,0001.
- `Ensamblaje.ElegirPuntoEnganche(IList<(int indice, double offset, double cota, string[] codigos)>, string punto) → int`.

**Pruebas (todas con datos inventados):** lectura de un `.atc` de ejemplo con un `Double`, un `Long` con `Enum` y un
`Bool`; categoría y filtro; resolver clase corta, larga, desconocida (mensaje con parecidas); `LeerPiezas` con
enganche por defecto, enganche a una posterior (error), id repetido (error), lado inválido (error); parámetro por
clave, por nombre visible y desconocido (error con la lista); conversión de una opción de lista por nombre y por
número; `Iguales` dentro y fuera de la tolerancia; punto de enganche por defecto, por índice y por código.

## Tarea 2: herramientas del plugin

**Archivos:** crear `ArbaMcp/Herramientas.Ensamblajes.cs`; modificar `ArbaMcp/Herramientas.cs` (campo
`SimularEnDocumento` y registro), `ArbaMcp/Servidor.cs` (no cambiar a Aplicación si `SimularEnDocumento`),
`ArbaMcp/Herramientas.Corredores.Crear.cs` (mensaje de `BuscarEnsamblajeParaCorredor`).

- `listar_paleta_subensamblajes`: lectura, contexto Aplicación, lee `%ProgramData%\Autodesk\C3D 2027\<idioma>\Tool
  Catalogs\Road Catalog` (todas las carpetas de idioma que existan; clases repetidas una vez).
- `crear_ensamblaje`: sección 4.2 del diseño con las decisiones 2 a 4.
- `cambiar_parametros_subensamblaje`: sección 4.3 del diseño; devuelve `corredores_afectados`.
- Verificación: compilar el plugin real con las DLL de la PC (`dotnet build ArbaMcp`) y `CompilarSinCivil`.

## Tarea 3: documentación, versión y sustitutos

`CONTRATO.md`, `LEEME.md`, `INSTRUCCIONES_AGENTE.md` (paso 4b y reglas), `miembros_por_verificar_civil3d.md`,
`Stubs/Civil3D.cs`, versión 1.23.0 en los siete sitios de la regla 5 (`uv lock`), `README.md`, `CLAUDE.md` (dónde está
cada cosa) y `herramientas-dev/VALIDACION_123.md` con los pasos de la sección 7 del diseño.

## Tarea 4: pruebas y validación

Las cuatro órdenes de la regla 6 en verde. Después, con el permiso del dueño (hay que cerrar Civil 3D), `instalar.ps1`
y los pasos de `VALIDACION_123.md` con el MCP en un dibujo nuevo.

## Atención en la revisión

- Un `.atc` con un parámetro sin valor o con un tipo desconocido: se lee con `PorDefecto = null` y no rompe la lista.
- `piezas` llega como texto con JSON (así lo manda el puente) o ya estructurado: se aceptan los dos.
- Un parámetro de lista pedido con una etiqueta que no existe: error con las opciones válidas.
- Dos piezas con el mismo id en lados distintos: error (los ids son únicos en todo el ensamblaje).
- Un ensamblaje sin piezas a un lado: válido (media sección).
