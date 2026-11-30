# Plan de la 1.25.0: lo que faltó en obra (28 y 29/11/2026)

Fuente: `herramientas-dev/PENDIENTES_PROXIMA_VERSION.md` (cada punto cita su sección como «P§n»). Plan aprobado
por el dueño el 29/11/2026 para hacerlo en una sesión de Claude Code web, siguiendo CLAUDE.md (regla 11).

## Criterios

- **No llenar el MCP de herramientas.** Se agrupa por acciones. Herramientas nuevas: `editar_alineamiento`,
  `editar_rasante`, `regiones`, `superficie` y `landxml`. Todo lo demás son parámetros nuevos o correcciones.
  Lo que se reemplaza va a `HERRAMIENTAS_RETIRADAS` con su sustituta, sin borrar nombres.
- Patrón de escritura de siempre: `simular`, copia de seguridad, antes/después, relectura y `pedido`.
- Lógica sin AutoCAD en `ArbaMcp.Nucleo` con pruebas xUnit; lógica de norma o de cálculo en el puente con pytest.
- Miembros de la API nuevos: buscarlos con `buscar_api`. Si no se pueden confirmar, entran en
  `miembros_por_verificar_civil3d.md` como «por verificar».
- Versión **1.25.0** en todos los archivos de la regla 5. Al final, `VALIDACION_125.md` (ver abajo).
- Una sola rama, `tarea/9-pendientes-obra`, con **un commit por bloque**, y un PR en borrador con las secciones
  «Para el agente instalador» y «Para Jose». Si un bloque no se puede terminar, se deja fuera, se dice en el PR y
  se sigue con el siguiente.

## Bloques, en orden de prioridad

### A. Correcciones de herramientas que ya existen (fallos vistos en obra)
1. `pegar_superficie`: informa error aunque pega. Corregir cómo se lee `origen_pegado` (P§6 ter).
2. `asignar_objetivo(s)`: aceptar varios objetivos en un parámetro (`objetivo` como lista o `agregar: true`);
   hoy cada elemento del lote reemplaza al anterior (P§6 ter).
3. `crear_ensamblaje`: averiguar por qué falla `Subassembly.LinkVertical`; si no se puede arreglar, error claro
   que sugiera un PKT. Aviso cuando un `LaneSuperelevationAOR` queda con `UseSuperelevation` por defecto, y
   opción `copiar_de: {ensamblaje, pieza}` que copie todos los parámetros y ajuste por lado los de peralte (P§6 bis).
4. `crear_bordes_calzada` (P§4): margen cuando la transición empieza en la progresiva inicial del eje; L del T3S3
   por defecto = 13,07 m (Tabla 202.01); sin sobreancho por debajo de 0,40 m con reducción (revisar P7);
   `reemplazar: true`; guardar los parámetros en el borde y acción `actualizar` (prioridad alta); nota sobre el
   método «formula estandar» del XML. `tipo_transicion` es opcional y va al final si sobra tiempo.
5. `aplicar_peralte` (P§3): `pis: [..]`, `reemplazar: true` (con confirmación) y `solo_bombeo`. Aviso en
   `crear_corredor` cuando el eje no tiene progresivas críticas (los carriles quedarían a 0 %) (P§6 bis).

### B. Corredores: herramienta `regiones` (P§6 bis)
Acciones `dividir`, `rango`, `borrar`, `renombrar`, `rehacer` y `verificar`:
- `dividir_region` y `establecer_rango_region` pasan a ser acciones de `regiones` y se retiran con su sustituta.
- `dividir` nombra las regiones nuevas «R02», «R03»…, no «R01 [Copiar]».
- `borrar`: la API COM no tiene `Remove`. Buscar en .NET (`BaselineRegionCollection.Remove…`); si no existe,
  `rehacer` con el plan `[{region_vieja | null, desde, hasta}]`: copia los ensamblajes, objetivos y frecuencias a
  JSON, rehace el corredor y reconstruye. El script que funcionó está descrito en P§6 bis.
- `verificar`: traza la normal al eje cada 0,25 m y da, por región y pieza, los PK sin objetivo, con el lado
  equivocado o con un ancho menor de 1 cm entre piezas encadenadas, y propone límites de región válidos. Es pura
  geometría: va al núcleo con pruebas.
- `crear_corredor` con `regiones: [{desde, hasta, ensamblaje | null, frecuencias, objetivos}]` en una sola
  transacción, con simulación.
- Estilo de códigos del corredor: parámetro `estilo_codigos` en `crear_corredor` y acción en `regiones`, o en la
  herramienta de corredor más cercana. Con «Basic» el corredor no se ve en el estilo visual realista (P§6 ter).

### C. Superficies: herramienta `superficie` (P§6 ter)
Acciones `crear` (TIN vacía, sin archivo de puntos), `pegar` (absorbe `pegar_superficie`, ya corregida en A1),
`rotura` (líneas de rotura desde polilíneas 3D, líneas características o códigos de corredor; absorbe
`agregar_linea_rotura_superficie`), `contorno` (exterior, ocultar o mostrar, en una TIN cualquiera, desde una
polilínea; absorbe `agregar_contorno_superficie_corredor` para las de corredor) y `quitar_contorno`. En obra, el
contorno por COM (`Boundaries.Add` con un safearray de objetos) dio un error de tipo: usar la API .NET.

### D. Ejes y rasantes (P§1, P§2)
- `editar_alineamiento`: `prolongar`/`recortar`, `unir`, `borrar`, `renombrar` y `reemplazar`.
- `crear_alineamiento_desde_polilinea` con `vertices: [[x, y], ...]`, sin polilínea previa.
- `editar_rasante`: añadir, quitar o mover PVI, cambiar la longitud de curva, `reemplazar` (con la estrategia
  segura de P§2: nunca escribir `ProfilePVI.Station`) y `reproyectar` al eje rehecho.
- Prolongar un eje por COM funcionó con `vlax-invoke-method Entities 'AddFixedLine1 punto1 punto2` (3D, variante).

### E. Lo demás
- `ejecutar_comando` con `lisp: true`, que devuelva el valor (P§5).
- Ubicación de la vista de perfil y `listar_vistas_perfil` como acción de lectura (P§6).
- Herramienta `landxml` con `importar` y `exportar` (absorbe `exportar_landxml`) (P§7).
- `comparar_con_ortofoto` en el puente (Python con PIL, `verificar` y `trazar`) (P§8). Pruebas con una imagen
  sintética: no se sube ninguna ortofoto real.
- Glorietas (P§6 ter): no hay API. Solo una **receta** documentada (`docs/` o `INSTRUCCIONES_AGENTE.md`) con los
  pasos para el puntero, y la acción de lectura `verificar_cotas` (perfiles «Niveles ajustados» de cada brazo
  contra la rasante de la vía), si se puede hacer con lo que ya lee el MCP.

## Pruebas

- En la nube (regla 6): `dotnet test ArbaMcp.Pruebas`, pytest del puente y del evaluador, y
  `dotnet build herramientas-dev\CompilarSinCivil`. Las cuatro deben pasar en cada commit.
- En Civil 3D: `herramientas-dev/VALIDACION_125.md`, con la estructura de `VALIDACION_14.md`. Un paso por
  herramienta o acción, con **dibujo genérico de prueba** (nombres `Eje 1`, `Corredor 1`, `Terreno`…), la respuesta
  esperada literal y los pasos decisivos marcados. Los pasos los correrá el agente con el MCP en la PC del dueño.
  Deben incluir, como mínimo:
  1. `pegar_superficie` ya no da error y `cota_superficie` confirma el pegado.
  2. Varios objetivos en un parámetro: listar_objetivos los muestra todos.
  3. `regiones verificar` detecta un objetivo que no cubre el inicio de la región y uno del lado equivocado.
  4. `regiones borrar` o `rehacer` quita el tramo central de un corredor de 3 regiones y reconstruye sin errores.
  5. `superficie crear` (vacía) + `pegar` dos superficies + `rotura` con una polilínea 3D + `contorno` exterior:
     la cota dentro de la rotura cambia y fuera del contorno no hay superficie.
  6. `crear_bordes_calzada reemplazar` y `actualizar` tras cambiar el peralte.
  7. `aplicar_peralte pis` en un eje con peralte en otras curvas; `solo_bombeo` en un eje sin curvas.
  8. `editar_alineamiento prolongar` y `editar_rasante reproyectar`.
  9. `landxml importar` de un archivo de prueba con 3 alineamientos.
  10. `ejecutar_comando lisp: true` devuelve `(+ 1 2)` = 3.
- El informe se guarda en `herramientas-dev/informes/informe_validacion_125_<AAAAMMDD>.md`.
