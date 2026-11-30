# Validación de ArbaMcp 1.25.0: lo que faltó en obra (28 y 29/11/2026)

Qué cambia (plan: `herramientas-dev/PLAN_1.25.md`; detalle: `PENDIENTES_PROXIMA_VERSION.md`):

- **Correcciones (A):** `pegar_superficie` (ahora `superficie` `pegar`) ya no da error cuando pega; varios objetivos en
  un parámetro (`objetivo` como lista o `agregar`); `crear_ensamblaje` con `copiar_de`, aviso de `UseSuperelevation` por
  defecto y error claro para `LinkVertical`; `crear_bordes_calzada` con `reemplazar`, datos guardados en el borde,
  `actualizar` (puente), margen de 1 m en los extremos del eje, L de los articulados = √(Σ separación²) de la T202.01 (P6, opción c; T3S3 13,07 m) y sin sobreancho bajo 0,40 m con la
  reducción; `aplicar_peralte` con `pis`, `reemplazar` y `solo_bombeo`; `crear_corredor` avisa de un eje sin peralte.
- **Herramientas nuevas:** `regiones` (B), `superficie` (C), `editar_alineamiento` y `editar_rasante` (D), `landxml`
  (E) y, en el puente, `comparar_con_ortofoto` (E).
- **Retiradas, con su sustituta en el puente:** `dividir_region`, `establecer_rango_region` → `regiones`;
  `pegar_superficie`, `agregar_linea_rotura_superficie`, `agregar_contorno_superficie_corredor` → `superficie`;
  `exportar_landxml` → `landxml`.
- **Parámetros nuevos (E):** `ejecutar_comando` `lisp`; `crear_perfil_terreno_y_vista` `ubicacion` y
  `vista_referencia`; `listar_alineamientos` `vistas_perfil`; `listar_pvis` `comparar_con` (verificar_cotas de las
  glorietas, receta en `docs/receta_glorietas.md`); `crear_alineamiento_desde_polilinea` `vertices`; `crear_corredor`
  `regiones` y `estilo_codigos`.

Nada de esto se probó en Civil 3D: se escribió en la nube, sin las DLL de Autodesk. Los miembros nuevos de la API están
como «por verificar» en `miembros_por_verificar_civil3d.md` (secciones 1.25.0, bloques A a E).

## Requisitos

- Plugin 1.25.0 instalado (`ArbaMcp\instalar.ps1` con Civil 3D cerrado) y el puente reiniciado (ahora necesita
  **Pillow**: `cd PuenteMcp; uv sync`). `ping` debe responder `"version": "1.25.0"`.
- Una **copia** de un dibujo de prueba genérico (nunca uno de obra), por ejemplo `C:\Proyectos\prueba_125.dwg`, con:
  `Terreno` (TIN), `Eje 1` (dos curvas) con su `Rasante 1`, `Eje 2` recto (sin curvas), el ensamblaje del flujo vial y
  `Corredor 1` sobre `Eje 1` con **tres regiones** (R01, R02, R03) y los bordes `Eje 1 - Borde izq` / `Eje 1 - Borde der`
  como objetivos de desplazamiento de los carriles. Una polilínea 3D cerrada alrededor de una parte del terreno y otra
  abierta que lo cruce (anota sus handles con `_.LIST`).
- `herramientas-dev\datos_prueba\landxml_3_alineamientos.xml` copiado a `C:\Proyectos\prueba\`.
- `MEMORIA_FIRMA_DIR` apuntando a `memoria-firma` (pasos 6 y 7 con la norma).

## Reglas

Simula siempre primero (`simular: true`) y muestra la simulación antes de escribir. Nunca en un dibujo de obra. Las
acciones con `confirmar` / `confirmar_reemplazo` solo con la confirmación del dueño en el chat. Si un paso **DECISIVO**
falla, para y copia la respuesta literal y la línea de `mcp_log.jsonl` (`Get-Content -Encoding UTF8 mcp_log.jsonl |
Select-Object -Last 1`). Entre una escritura y su `_.UNDO 1` no hagas zoom ni encuadre.

## Pasos

0. `ping`. Esperado: `"version": "1.25.0"`. `tools/list` del puente: aparecen `regiones`, `superficie`,
   `editar_alineamiento`, `editar_rasante`, `landxml` y `comparar_con_ortofoto`; **no** aparecen `dividir_region`,
   `establecer_rango_region`, `pegar_superficie`, `agregar_linea_rotura_superficie`,
   `agregar_contorno_superficie_corredor` ni `exportar_landxml`. Llamar a `pegar_superficie` responde «La herramienta
   'pegar_superficie' se retiró en 1.25.0. Usa en su lugar: superficie(accion="pegar", ...)».

1. **(DECISIVO) Pegar sin error.** `superficie` con `{"accion": "crear", "superficie": "Compuesta"}` (simular y real);
   después `{"accion": "pegar", "superficie": "Compuesta", "origen": "Terreno"}`. Esperado: `ok: true`,
   `despues.origen_pegado: true` (ya no «se pidió True y tiene False»), `datos.operaciones` con la operación de pegado y
   sus propiedades (cópialas al informe: dicen qué miembro nombra el origen). `cota_superficie` de `Compuesta` y de
   `Terreno` en tres puntos del terreno: la misma cota (±0,001). Si hay un aviso «Se reconoce el pegado porque la
   superficie tiene una operación más», anótalo.

2. **(DECISIVO) Varios objetivos en un parámetro.** `asignar_objetivos` en `Corredor 1`, región `R01`, un carril con
   `tipo: desplazamiento`, `"objetivo": ["Eje 1 - Borde izq", "Eje 2"]` y `"opcion": "mas_cercano"`. Esperado:
   `ok: true`; `listar_objetivos` de R01 muestra **los dos** objetivos en ese parámetro y la opción `mas_cercano`. Repite
   con dos elementos del lote sobre el mismo parámetro, el segundo con `"agregar": true`: un aviso «es del mismo
   parámetro ... se suma» y, al final, los dos. `deshacer_objetivos` lo devuelve a lo de antes.

3. **(DECISIVO) `regiones verificar`.** Prepara en la copia dos fallos: un objetivo de desplazamiento que empiece 1 cm
   después que la región (por ejemplo, recorta `Eje 1 - Borde izq` o usa una polilínea que no llegue al inicio de R02) y
   un objetivo del lado contrario (un carril derecho apuntando al borde izquierdo). `regiones` con
   `{"accion": "verificar", "corredor": "Corredor 1"}`. Esperado: sin entrada nueva en el menú Deshacer ni copia en
   `backups\`; en R02, la pieza con `cubre_inicio: false` y un tramo en `sin_objetivo` que empieza en el inicio de la
   región; la pieza mal asignada con `lado_equivocado`; `ok: false` y `limites_validos` con el tramo bueno. Las regiones
   sin fallos, `ok: true`.

4. **(DECISIVO) Quitar el tramo central.** `regiones` `{"accion": "borrar", "corredor": "Corredor 1", "region": "R02",
   "confirmar": "R02", "simular": true}` y luego real. Esperado: `ok: true` y dos regiones; o, si la API no lo permite,
   el error «La API de Civil 3D cargada no expone el borrado de regiones (BaselineRegionCollection.Remove / RemoveAt;
   miembros: ...)» (copia la lista de miembros). En ese caso: `regiones` `{"accion": "rehacer", "corredor": "Corredor 1",
   "confirmar": "Corredor 1", "quitar_superficies": true, "plan": [{"region_vieja": "R01", "desde": <inicio R01>,
   "hasta": <fin R01>}, {"region_vieja": "R03", "desde": <inicio R03>, "hasta": <fin R03>}]}`. Esperado: `ok: true`,
   `datos.copia_regiones` con la ruta del JSON en `backups\`; `listar_regiones` con dos regiones y los ensamblajes y
   frecuencias de antes; `listar_objetivos` con los objetivos copiados; `estado_corredor` con
   `esta_desactualizado: false` y el Visor de sucesos sin errores nuevos. Un `_.UNDO 1` vuelve a las tres regiones.
   Prueba también `dividir` en R01: la región nueva se llama **R02** (o la siguiente libre), no «R01 [Copiar]».

5. **(DECISIVO) Superficie compuesta.** Sobre `Compuesta` del paso 1: `superficie` `{"accion": "rotura", "superficie":
   "Compuesta", "polilineas": ["<handle de la polilínea 3D abierta>"]}` y `{"accion": "contorno", "superficie":
   "Compuesta", "poligono": "<handle de la cerrada>", "tipo": "exterior"}` (simular y real cada una). Esperado:
   `n_lineas_rotura` +1 y `n_contornos` +1; `cota_superficie` en un vértice de la rotura da la cota de la polilínea
   (antes de la rotura daba otra); `cota_superficie` fuera del contorno responde que no hay superficie ahí. Si el contorno
   falla, copia el error: dice qué devolvió `AddBoundaries`. `quitar_contorno` con `"contorno": "0"` lo quita.

6. **(DECISIVO) Bordes: reemplazar y actualizar.** `crear_bordes_calzada` en `Eje 1` con `velocidad_diseno` 60, 2
   carriles, 7.2, `vehiculo_diseno` B2 y `reemplazar: true` (simular y real). Esperado: aviso «reemplazar=true: se
   borran y se crean de nuevo ...» y la lista de corredores que los usan; los dos bordes nuevos; `listar_bordes_calzada`
   con `parametros_creacion` (con `norma`) y `desactualizado: false`. Aplica peralte al eje (paso 7 o `aplicar_peralte`)
   y vuelve a `listar_bordes_calzada`: `desactualizado: true`, motivo «el peralte del eje cambió». `crear_bordes_calzada`
   con `{"eje": "Eje 1", "actualizar": true}`: los rehace con los mismos datos y el sobreancho desarrollado en la
   transición del peralte; `desactualizado: false`. Reasigna los objetivos del corredor y reconstruye. Con un eje cuya
   primera curva empiece a menos de 40 m del inicio: la transición empieza a 1 m del inicio (aviso de margen), sin escalón
   en el PT. Con `vehiculo_diseno` T3S3 sin `longitud_vehiculo`: `l_m` 13.07 y `l_origen` con «criterio AASHTO»; con T2S1, 13.87 (las separaciones salen de la base).

7. **(DECISIVO) Peralte parcial y solo bombeo.** En una copia de `Eje 1` con peralte solo en el PI 1:
   `aplicar_peralte` con `velocidad_diseno` y `"pis": [2]` (simular y real). Esperado: escribe solo el PI 2, no toca el 1
   (`listar_peralte`); si las transiciones se pisan, aviso «pisa la de la curva de peralte ...». Con `"pis": [1]`: error
   «El PI 1 ya tiene peralte». En `Eje 2` (sin curvas): `{"alineamiento": "Eje 2", "solo_bombeo": true, "bombeo": -2}`.
   Esperado: BeginAlignment y EndAlignment con −2 % en los carriles (`listar_peralte` → `estaciones_del_eje`); un
   corredor nuevo sobre `Eje 2` ya no avisa «no tiene progresivas críticas de peralte» y sus carriles salen a −2 %
   (`seccion_corredor`). `reemplazar: true` sin `confirmar_reemplazo`: error sin tocar nada.

8. **(DECISIVO) Prolongar y reproyectar.** `editar_alineamiento` `{"accion": "prolongar", "alineamiento": "Eje 2",
   "longitud": 43.2}` (simular y real). Esperado: `despues.longitud` = antes + 43.2 (±0,01), aviso del PI de deflexión 0.
   Después `crear_alineamiento_desde_polilinea` con `"vertices"` de un eje paralelo a `Eje 1` desplazado 2 m (sin
   dibujar polilínea; ninguna polilínea nueva queda en el dibujo) como `Eje 1b`, y `editar_rasante`
   `{"accion": "reproyectar", "alineamiento": "Eje 1", "perfil": "Rasante 1", "alineamiento_nuevo": "Eje 1b"}`.
   Esperado: `Eje 1b` con `Rasante 1`, los mismos PVI desplazados en progresiva y avisos de los PVI fuera o de los tramos
   nuevos; `listar_pvis` compara bien. `editar_rasante` `anadir_pvi` en `Rasante 1` de `Eje 1`: la rasante nueva sigue
   siendo la de la línea base de `Corredor 1` (`listar_corredores`) y no se abrió ningún cuadro de diálogo.

9. **(DECISIVO) Importar LandXML.** `landxml` `{"accion": "importar", "ruta":
   "C:\\Proyectos\\prueba\\landxml_3_alineamientos.xml", "simular": true}`. Esperado: `lista` con **3** alineamientos
   (`LX Borde 1` 100 m, `LX Isleta 1` 128.5398 m con 1 perfil, `LX Anillo 1` 125.6637 m), sin tocar el dibujo. Real:
   `ok: true`, una entrada de Deshacer, `listar_alineamientos` con los tres y sus longitudes (±0,01) y `LX Isleta 1` con
   `LX Rasante isleta`. Repetir: error «Ya existe el alineamiento 'LX Borde 1'»; con `si_existe: "renombrar"`, `LX Borde 1
   (LandXML)`. `landxml` `{"accion": "exportar", ...}` se comporta como el antiguo `exportar_landxml`.

10. **(DECISIVO) LISP con valor.** `ejecutar_comando` `{"comando": "(+ 1 2)", "lisp": true}`. Esperado: `"valor": 3`,
    `"texto": "3"`, `"error_lisp": null` y `fuente` (`Document.GetLispSymbol`, o `USERS5` si esa no existe: anótalo).
    `{"comando": "(car nil nil)", "lisp": true}`: `error_lisp` con el mensaje de LISP y Civil 3D sigue respondiendo.

11. **Ensamblajes.** `crear_ensamblaje` con un carril `LaneSuperelevationAOR` sin `UseSuperelevation`: aviso «queda
    con UseSuperelevation por defecto». Con `"copiar_de": {"ensamblaje": "<el del corredor>", "pieza": "<su carril
    izquierdo>"}` en un carril derecho: `datos.piezas[].copiado_de` y `UseSuperelevation` = `RightLO` (o el espejo de lo
    que tenía). Una pieza `Subassembly.LinkVertical`: el error dice en qué paso falló y propone `generar_pkt` (copia el
    paso y el mensaje de Civil 3D).

12. **Vistas y cotas.** `listar_alineamientos` con `vistas_perfil: true`: cada eje con sus vistas y su extensión.
    `crear_perfil_terreno_y_vista` con `ubicacion: "vistas"` y `simular: true`: el punto queda a la derecha de la fila de
    vistas de abajo (aviso con el punto). `listar_pvis` de `Rasante 1` con `"comparar_con": {"alineamiento": "Eje 1b",
    "perfil": "Rasante 1"}`: `verificar_cotas.resumen.diferencia_maxima` pequeña (son la misma rasante reproyectada).

13. **Ortofoto (si hay un mosaico JPG + `.jgw` de prueba, no de obra).** `comparar_con_ortofoto` `{"modo": "verificar",
    "alineamiento": "Eje 1", "carpeta": "<carpeta>", "paso": 20, "media_calzada": 3.6}` y `{"modo": "trazar", ...}`.
    Esperado: filas con anchos de 5,8–7,7 m, `resumen.desviacion_media` y, en `trazar`, `vertices` y `radios_por_pi`.

14. **Deshacer.** Tras cualquiera de las escrituras anteriores, sin zoom: el menú Deshacer muestra una sola entrada
    («Grupo de comandos» en español) y un `_.UNDO 1` la quita (los objetivos, con `deshacer_objetivos`).

Informe en `herramientas-dev/informes/informe_validacion_125_<AAAAMMDD>.md`, con la respuesta literal de cada paso
decisivo, las líneas de `mcp_log.jsonl` copiadas del archivo, `datos.operaciones` del paso 1 y los miembros de la API que
fallaron (con la lista de miembros que dé el error), para corregirlos en la misma rama.
