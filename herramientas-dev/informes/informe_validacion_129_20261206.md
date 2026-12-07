# Informe de validación 1.29.0 (06/12/2026)

Guía: `herramientas-dev/VALIDACION_129.md`. Rama `tarea/11-intersecciones` (PR #62).

- **Resultado: PASA**, con tres correcciones del plugin hechas en la misma rama durante la validación: dos salieron del
  paso 0 y una del paso 13. Con la primera versión instalada (`6e4ce84`), `crear` fallaba en todas las esquinas
  (paso 7). Con el código final (`b7f93c4`) pasan todos los pasos decisivos (0, 2, 3, 7 y 9) y los demás.
- La rama trae `main` con la 1.28.0 ya validada y fusionada (commit `6e4ce84`).
- `memoria-firma` en `61fb12a` (`dg2018.sqlite` v1.4, con las Tablas 502.02 a 502.07). `ARBA_MCP_CODIGO=1`.
- Dibujo: copia de un dibujo de prueba vacío (`prueba_129.dwg`), sin terreno. Los ejes se crearon con vértices:
  - `Eje 1`, de (1000, 1000) a (1300, 1000), y `Eje 2`, de (1150, 850) a (1150, 1150): se cruzan a 90° en la pk 150 de
    los dos;
  - `Eje 3`, recto, a 60°: cruza `Eje 1` en la pk 240;
  - `Eje 4`, que empieza en el eje de `Eje 1` (pk 60) y va 150 m al sur (una T);
  - `Eje 5`, curvo, con R 150, que cruza `Eje 2` en la curva.

  Rasantes: `Rasante 1` llana (cota 100) en `Eje 1` y `Rasante 2` al +5 % en `Eje 2` (100 en el cruce). Ningún dato de
  obra.
- Las llamadas se hicieron con un cliente MCP propio contra el puente (el MCP `civil3d` no estaba en la sesión). Token:
  `<oculto>`.

## Pruebas de la regla 6 (código final, `b7f93c4`)

| Prueba | Resultado |
|---|---|
| `dotnet test ArbaMcp.Pruebas` | 936 de 936 (935 + 1 nueva) |
| `cd PuenteMcp; uv lock --check; uv run --frozen pytest -q` | 600 passed |
| `dotnet build herramientas-dev\CompilarSinCivil` | 0 errores |
| `cd herramientas-dev\Evaluador; uv lock --check; uv run --frozen pytest -q` | 21 passed |
| `ArbaMcp` contra las DLL reales de Civil 3D 2027 (Release) | 0 errores |

## Correcciones hechas en la rama

1. **`ConnectionOverlapLengthIn`/`Out` > 0** (`b2656ee`). `CreateConnectedAlignment` rechaza el valor por defecto
   (0). Con la primera versión, el paso 7 respondió: `"error": "Error de Civil 3D: InvalidOperationException: Civil 3D
   no dejó crear el acuerdo de la esquina 1 con Alignment.CreateConnectedAlignment('Eje 1 x Eje 2 - Esquina 1', entrada
   'Eje 1' pk 168 desplazamiento -3.6, salida 'Eje 2' pk 168.6 desplazamiento 3, tipo Arc, convención progresivas).
   Civil 3D respondió: ArgumentException: ConnectionOverlapLengthIn should be greater than 0.0.. Nada queda escrito (la
   transacción se descarta) y no se reintenta. ..."`. No dejó nada en el dibujo ni copia nueva.

   Ahora el plugin pasa 1 m (`Interseccion.SolapeConexion`): un tramo recto sobre el borde antes de la curva y otro
   después, que también tiene que caber en el eje.
2. **Convención de signo `sin_signo` por defecto** (`b2656ee`). Con el signo de las progresivas, el acuerdo sale del
   lado contrario (paso 0.c).
3. **Eje curvo** (`b7f93c4`):
   - `TienePeralteEn` contaba como peralte la curva de peralte vacía que Civil 3D crea en cada arco de un eje nuevo:
     `Eje 5`, sin peralte, salía «En el cruce 'Eje 5' tiene peralte, no bombeo...». Ahora solo cuenta una curva con
     `CriticalStations`.
   - `ArcosDelAcuerdo` contaba los solapes, que en un eje curvo llegan como arcos del radio del borde: `curvas` daba
     147 y 15, y `giro_medido` 98,2° con 96,98° entre los ejes. Ahora no cuenta el primer tramo ni el último.
4. Una prueba nueva en `ArbaMcp.Pruebas/InterseccionPruebas.cs` (`PorDefectoSinSignoYSolapeMayorQueCero`).
   Actualizados `CONTRATO.md`, la tabla de miembros (sección 1.29.0) y los sustitutos de `CompilarSinCivil`.

## Paso 0 (DECISIVO): la API sola. PASA, y de él salen las correcciones 1 y 2

**0.a.** `interseccion {"accion": "listar"}` → `{"n": 0, "acuerdos": [], "tipos_curva_api": ["Arc", "CCC", "SCS",
"SSCS", "SCSS", "SSCSS"], ...}`. Curva simple: `Arc`. Tres centros: `CCC`.

**0.b.** `proponer` de `Eje 1` y `Eje 2` con radio 15 (cuatro esquinas a 90°). Las dos usadas:

| Esquina | entrada | salida | conexion_entrada | conexion_salida |
|---|---|---|---|---|
| 1 | `Eje 1`, `"adelante"` | `Eje 2`, `"adelante"` | pk 168, desplazamiento −3,6 | pk 168,6, desplazamiento 3 |
| 3 | `Eje 1`, `"atras"` | `Eje 2`, `"atras"` | pk 132, desplazamiento 3,6 | pk 131,4, desplazamiento −3 |

**0.c.** Con el guion de la guía tal cual (más `xi, yi, xf, yf` en el `return`, para situar el acuerdo):
- con `ObjectId.Null` de conjunto de etiquetas: `"El script falló en la línea 14: ArgumentNullException: Value cannot
  be null. (Parameter 'labelSetId')"`. **`ObjectId.Null` no vale.** El plugin ya pasa el de la configuración; en el
  guion se usó `F.Civil.Styles.LabelSetStyles.AlignmentLabelSetStyles[0]`;
- después: `"ArgumentException: ConnectionOverlapLengthIn should be greater than 0.0."` (corrección 1). Con
  `ConnectionOverlapLengthIn` y `Out` en 1:

```
"resultado": {"Name": "Acuerdo prueba", "Length": 25.561944901923454, "conectado": true, "info": "ConnectedAlignmentArcInfo",
 "inicio_sobre_entrada": {"pk": 169, "desplazamiento": 3.6000000000000227}, "final_sobre_salida": {"pk": 162.39999999999998, "desplazamiento": 3},
 "off_in": -3.6, "off_out": 3, "solape_in": 1, "solape_out": 1,
 "entidades": ["AlignmentLine (1)", "AlignmentArc (1)", "AlignmentLine (1)"], "xi": 1169, "yi": 996.4, "xf": 1153, "yf": 1012.4}
```

Con −3,6 (el signo de las progresivas), el acuerdo empieza al **sur** de `Eje 1` (y 996,4), no al norte, y su curva
cruza la calzada. Sale del lado contrario.

**0.d.** Las tres convenciones, simuladas y, la buena, también real:

| Esquina | Convención | OffsetIn, OffsetOut | Inicio (x, y) | Final (x, y) | ¿En su esquina? |
|---|---|---|---|---|---|
| 1 | progresivas | −3,6, 3 | 1169, 996,4 | 1153, 1012,4 | no: lado contrario |
| 1 | **sin_signo** (= circulacion) | 3,6, 3 | 1169, 1003,6 | 1153, 1019,6 | **sí**: noreste, tangente a los dos bordes |
| 3 | progresivas | 3,6, −3 | 1137, 996,4 | 1153, 980,4 | no: termina al este de `Eje 2` |
| 3 | **sin_signo** (= circulacion) | 3,6, 3 | 1131, 996,4 | 1147, 980,4 | **sí**: suroeste |

**Vale `sin_signo`**: Civil 3D mide el desplazamiento a la derecha del sentido en que el vehículo recorre el acuerdo.
La `circulacion` del plugin da los mismos números en las cuatro esquinas, porque en un acuerdo de esquina el bordillo
queda siempre a esa derecha.

Con `sin_signo`, la curva empieza en la pk pedida (168 y 132: el punto de tangencia) y el solape va antes, alejándose
del cruce. Por eso el acuerdo empieza en la pk 169 y en la 131, y acaba 1 m después de la conexión con la salida (169,6
y 130,4).

Real (esquina 1): `"simulado": false`, `conectado: true`, `ConnectedAlignmentArcInfo`, de (1169, 1003,6) a (1153,
1019,6); `deshacer.comando: "EXECUTEFUNCTION"`. Un `_.UNDO 1` lo quitó (`listar_alineamientos` vuelve a los cinco
ejes y `Rasante 1` sigue). Lo mismo con la esquina 3. La lista blanca de `ejecutar_codigo` no rechazó ningún miembro.

**0.e.** Tres centros (`CCC`, 36-12-36, `ArcIn/OutLength` 8,067), real y deshecho: `"Length": 31.60555592153877`,
`"info": "ConnectedAlignmentCCCInfo"`, `"entidades": ["AlignmentLine (1)", "AlignmentMultipleSegments (3)",
"AlignmentLine (1)"]`. Los tres arcos llegan como **una entidad con tres subentidades**. El inicio queda en la pk
171,933: el tres centros necesita más tangente que el arco simple.

Nota de método: `ejecutar_codigo` simula si no se le pasa `"simular": false`; el primer intento «real» fue una
simulación, y no se deshizo nada porque se comprobó antes que el acuerdo existiera.

## Pasos 1 a 13 (código final, salvo donde se dice)

**1.** `ping` → `{"plugin": "ArbaMcp", "version": "1.29.0", "commit": "b7f93c4", ...}`. `tools/list`: 76 herramientas,
con `interseccion`.

**2. (DECISIVO) PASA.** `tipo: "cruce"`, `angulo_cruce: 90`, cuatro esquinas con `angulo_giro` 90, `angulo_giro_real`
90, `tangente` 15, `longitud` 23,5619, conexiones `dentro_del_eje: true` con ±3,6 y ±3. Solo lectura.

**3. (DECISIVO) PASA.** `clase_vehiculo: "VP"`. En las cuatro esquinas: `tabla: "T502.02"`, `angulo_tabla: 90.0` y
`radios: {"radio": 15.0}`. `triangulo_visibilidad`: lados de 85 m (en la entrada (1235, 1000) y en la salida (1150,
1085)). Avisos de 502.05 (carriles de deceleración) y de 502.07 («A ≥ 20 m (T502.05) (la T502.05 no tiene 15 km/h:
fila de 30 km/h, la primera)»). En el log, dos líneas de `interseccion` (copiadas abajo).

**4. PASA.** `Eje 3`: `angulo_cruce: 60`. Esquinas 2 y 4: giro 60, `{"radio": 18.0}`. Esquinas 1 y 3: giro 120,
`{"radio_extremo": 30.0, "radio_central": 9.0, "desplazamiento": 0.9}`. Todas las conexiones caben. Aviso de 502.03.03.
Observación: sale **ya a 60° justos**, y la guía lo espera por debajo de 60°.

**5. PASA.** `T3S3`: `clase_vehiculo: "VA"`, 55-18-55 con 1,8 en las cuatro esquinas.

**6. PASA.** `Eje 4`: `tipo: "T"`, dos esquinas (R 15). `Eje 4` empieza en el eje de `Eje 1` y no tiene cola.

**7. (DECISIVO) PASA tras las correcciones 1 y 2.** Simulación: sin copia y sin línea nueva en `backups\`. Real:
`despues.existen: true`, `n_acuerdos: 4` y una copia nueva (`prueba_129_20261206_195928_interseccion.dwg`). Detalle:

| Acuerdo | Clase | curvas | giro_medido | longitud | Perfil (2 PVI) |
|---|---|---|---|---|---|
| Eje 1 x Eje 2 - Esquina 1 | ConnectedAlignmentArcInfo | 15 | 90 | 25,5619 | 99,928 → 100,92 |
| Esquina 2 | ConnectedAlignmentArcInfo | 15 | 90 | 25,5619 | 100,92 → 99,928 |
| Esquina 3 | ConnectedAlignmentArcInfo | 15 | 90 | 25,5619 | 99,928 → 98,96 |
| Esquina 4 | ConnectedAlignmentArcInfo | 15 | 90 | 25,5619 | 98,96 → 99,928 |

El 99,928 es 100 − 2 % × 3,6 en el borde de `Eje 1`. El 100,92 es la cota de `Rasante 2` en la pk 169,6 menos 2 % ×
3. La longitud es la curva (23,5619) más los dos solapes de 1 m.

El plugin midió cada acuerdo antes de confirmar (bordes ±0,05 m, tangencia ±2°, radio ±0,01 m y giro ±2°) y todo
cuadró. No se dibujaron a mano: la posición quedó comprobada con esa medida y con las coordenadas de 0.c y 0.d.

Repetido con el código final, lo mismo. Además, `crear` real y deshecho con:
- `T3S3`: cuatro `ConnectedAlignmentCCCInfo`, `curvas` 55, 18 y 55, giro 90;
- `Eje 3` a 60°: dos CCC 30-9-30 con giro 120 y dos Arc R 18 con giro 60;
- la T con `Eje 4`: dos Arc R 15.

**8. PASA.** `listar` → `n: 4`. Cada acuerdo trae `eje_entrada`, `eje_salida`, `desplazamiento_entrada` 3,6 y
`desplazamiento_salida` 3 (sin signo), `radio` 15, `curvas` [15], `giro_medido` 90, `perfiles` y `descripcion` con
`parametros_norma`.

**9. (DECISIVO) PASA.** Sin zoom, un `_.UNDO 1` → `listar` da `n: 0`. Los cuatro perfiles también se fueron, y
`Rasante 1` y `Rasante 2` siguen (`listar_perfiles`). Igual en cada `crear` de los pasos 7 y 13.

**10. PASA.** Con «pare»: en la rama «adelante», +5 % frente al −2 % del carril prolongado, `diferencia_pct: 7`, «No
cumple» (R502.12-1) con su aviso; en la «atras», 3 %, «Cumple». Con «ceda», las dos «No cumple» (R502.12-2).
`pk_a_punto` en `Eje 2` con `Rasante 2`: 100,43 en la pk 158,6 y 100,68 en la 163,6 (+5,00 %); 99,57 en la 141,4 y
99,32 en la 136,4 (−5,00 % alejándose del cruce). Coincide.

**11. PASA.** Con `velocidad_giro` 30 y `peralte_giro` 8: `tabla: "T502.04"`, `{"radio": 20.0}`, aviso «La T502.04 es
de intersecciones canalizadas (con isla y ancho de ramal, 502.06): la 1.29.0 crea el acuerdo con ese radio pero no la
isla ni el ancho de ramal (fase 2).», y sin el aviso de carriles de deceleración. Con 100 y 65: R 140 y aviso de 502.07
con «A ≥ 70 m (T502.05) (la T502.05 no tiene 65 km/h: fila de 60 km/h, la última)».

**12. PASA.**

| Caso | Respuesta | Log | `backups\` |
|---|---|---|---|
| `crear` con radio 200 | «Esquina 1: la conexión con 'Eje 1' cae fuera del eje; con ese radio el acuerdo no cabe...» | +1 | +0 |
| `estilo` que no existe, con `simular` | «No existe el estilo de alineamiento 'No existe' en el dibujo. Disponibles: Intersection Basic, Basic, Layout, Proposed, Existing, Offsets...» | +1 | +0 |
| `estilo` que no existe, real | el mismo error | +1 | +0 |
| Norma y `"radio": 12` | «...no pases 'radio' ni 'esquinas'... No se llamó a Civil 3D.» | **+0** | +0 |
| Sin vehículo ni tráfico | `faltan` con `vehiculo_diseno` | +0 | +0 |
| `"solo_esquinas": [9]` | `"faltan": [{"dato": "solo_esquinas", "motivo": "La intersección no tiene la(s) esquina(s) [9]: tiene [1, 2, 3, 4].", "valores_validos": [1, 2, 3, 4]}]` | +1 | +0 |

**13. PASA tras la corrección 3.** `Eje 2` con `Eje 5`: cruce en la pk 250,363 de `Eje 2`. `angulo_giro_real`:
96,981° en las esquinas 1 y 2 y 83,290° en la 3 y la 4, con aviso en cada una. Con la norma, `angulo_giro` es el real:
- 1 y 2: `angulo_tabla` 105, tres centros 30-10,5-30;
- 3 y 4: tabla de 90, R 15.

Hay una tercera lectura en el log (`interseccion_proponer_giro_real`). `crear` con radio 15, simulado y real: cuatro
acuerdos tangentes, sin error de longitud. Con la primera versión salió el aviso falso de peralte y `curvas` 147/15;
con la final, `curvas` 15, giro 97,84° y 83,85° (hay 96,98° y 83,29° entre los ejes en las conexiones) y ningún
aviso de peralte. Un `_.UNDO 1` los quitó.

## Deshacer y copias

- `proponer` y `listar` no dejaron copia y `DBMOD` no cambió.
- Cada `crear` real dejó una copia en `backups\`: una nueva cuando el archivo de disco cambió, y la misma reutilizada
  cuando no.
- Un solo `_.UNDO 1` lo quitó todo cada vez, lo que confirma que es una sola entrada de Deshacer. El menú no se abrió
  con el ratón (no había control de pantalla).

## Líneas literales de `mcp_log.jsonl`

Paso 3 (la geometría y la lectura con los radios):

```
{"tipo":"llamada","id":"20261206-195227-431f17","hora":"2026-12-06 19:52:27","herramienta":"interseccion","pedido":null,"args":{"accion":"proponer","principal":"Eje 1","secundaria":"Eje 2","media_calzada_principal":3.6,"media_calzada_secundaria":3.0},"ok":true,"ms":3,"error":null,"version":"1.29.0"}
{"tipo":"llamada","id":"20261206-195228-bfbdba","hora":"2026-12-06 19:52:28","herramienta":"interseccion","pedido":null,"args":{"accion":"proponer","principal":"Eje 1","secundaria":"Eje 2","media_calzada_principal":3.6,"media_calzada_secundaria":3.0,"esquinas":"[{\"esquina\": 1, \"radio\": 15.0}, {\"esquina\": 2, \"radio\": 15.0}, {\"esquina\": 3, \"radio\": 15.0}, {\"esquina\": 4, \"radio\": 15.0}]","parametros_norma":"{\"norma\": \"DG-2018\", \"seccion\": \"502\", \"clase\": \"VP\", \"vehiculo\": \"B2\", \"velocidad_giro\": null, \"peralte_giro\": null, \"tabla\": \"T502.02\"}","dp_principal":85.0,"dp_secundaria":85.0},"ok":true,"ms":4,"error":null,"version":"1.29.0"}
```

Paso 7 con el código final (real):

```
{"tipo":"llamada","id":"20261206-200538-e8c9e1","hora":"2026-12-06 20:05:38","herramienta":"interseccion","pedido":null,"args":{"accion":"crear","principal":"Eje 1","secundaria":"Eje 2","media_calzada_principal":3.6,"media_calzada_secundaria":3.0,"rasante_principal":"Rasante 1","rasante_secundaria":"Rasante 2","esquinas":"[{\"esquina\": 1, \"radio\": 15.0}, {\"esquina\": 2, \"radio\": 15.0}, {\"esquina\": 3, \"radio\": 15.0}, {\"esquina\": 4, \"radio\": 15.0}]","parametros_norma":"{\"norma\": \"DG-2018\", \"seccion\": \"502\", \"clase\": \"VP\", \"vehiculo\": \"B2\", \"velocidad_giro\": null, \"peralte_giro\": null, \"tabla\": \"T502.02\"}","dp_principal":85.0,"dp_secundaria":85.0},"ok":true,"ms":120,"error":null,"version":"1.29.0"}
```

Paso 7 con la primera versión (el fallo del solape; recortada en el medio con «…»):

```
{"tipo":"llamada","id":"20261206-195328-d9872d","hora":"2026-12-06 19:53:28","herramienta":"interseccion","pedido":null,"args":{"accion":"crear","principal":"Eje 1","secundaria":"Eje 2", … ,"ok":fals … hould be greater than 0.0.. Nada queda escrito (la transacción se descarta) y no se reintenta. El detalle está en leer_historial.","version":"1.29.0"}
```

Paso 13, la tercera lectura (el giro real):

```
{"tipo":"llamada","id":"20261206-200203-f8cf86","hora":"2026-12-06 20:02:03","herramienta":"interseccion","pedido":null,"args":{"accion":"proponer","principal":"Eje 2","secundaria":"Eje 5","media_calzada_principal":3.0,"media_calzada_secundaria":3.0,"esquinas":"[{\"esquina\": 1, \"radio_extremo\": 30.0, \"radio_central\": 10.5, \"desplazamiento\": 0.9}, {\"esquina\": 2, \"radio_extremo\": 30.0, \"radio_central\": 10.5, \"desplazamiento\": 0.9}, {\"esquina\": 3, \"radio\": 15.0}, {\"esquina\": 4, \"radio\": 15.0}]","parametros_norma":"{\"norma\": \"DG-2018\", \"seccion\": \"502\", \"clase\": \"VP\", \"vehiculo\": \"B2\", \"velocidad_giro\": null, \"peralte_giro\": null, \"tabla\": \"T502.02\"}","dp_principal":85.0,"dp_secundaria":85.0},"ok":true,"ms":3,"error":null,"version":"1.29.0"}
```

## Observaciones (no bloquean; propuestas para otra sesión)

1. El aviso de 502.03.03 («la DG-2018 considera inconvenientes los ángulos de menos de 60°») sale ya con un cruce de
   60° justos (paso 4).
2. Con `solo_esquinas: [9]` el error dice «No se llamó a Civil 3D», pero el puente leyó la geometría (una línea en el
   log) para saber qué esquinas hay (paso 12).
3. El campo `perfiles` de `listar_alineamientos` sale vacío en ejes que sí tienen rasante (`listar_perfiles` sí las
   da).
4. En un eje curvo, el `giro_medido` del acuerdo (97,84°) difiere del giro entre los ejes en las conexiones (96,98°):
   Civil 3D ajusta el acuerdo a los bordes reales. Está dentro de la tolerancia de 2°.
5. El solape de 1 m es fijo. Si hiciera falta otro valor (por ejemplo para corredores), podría ser un parámetro.
