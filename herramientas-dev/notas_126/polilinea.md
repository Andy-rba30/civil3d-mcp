# Notas 1.26.0: `polilinea` (brecha B-5.1, y la 5.2 en 2D)

Herramienta nueva de escritura. Código: `ArbaMcp/Herramientas.Polilinea.cs` (`RegistrarPolilinea()`), núcleo
`ArbaMcp.Nucleo/PolilineaEje.cs`, pruebas `ArbaMcp.Pruebas/PolilineaEjePruebas.cs` (18). Estas notas son para copiar a
los documentos compartidos al integrar la rama; **nada de esto está probado en Civil 3D**.

## 1. Fila para `ArbaMcp/CONTRATO.md` (tabla «Herramientas de escritura»)

| Herramienta | Parámetros | Acción |
|---|---|---|
| `polilinea` (1.26.0) | accion* (vertices, desde_eje), vertices (json), cerrada, tipo (2d/3d), elevacion, capa, eje, desplazamiento, desde, hasta, paso, progresivas_extra (json), cota (superficie/rasante/constante), superficie, perfil, peralte, segmento, pendiente_transversal, valor_cota, omitir_sin_cota, simular | Crea una polilínea en el espacio modelo y devuelve su **`handle`** (`datos.handle` y `despues.handle`) para usarla como objetivo (`asignar_objetivos`, objetivo = handle), línea de rotura (`superficie` rotura, `polilineas`) o contorno (`superficie` contorno, `poligono`). **vertices**: `[[x, y], ...]` o `[[x, y, z], ...]` (todos con z o ninguno); `tipo` 2d → `Polyline` (LWPOLYLINE: `new Polyline()`, `AddVertexAt(i, Point2d, 0, 0, 0)`, `Elevation` = `elevacion`, o la z común de los vértices, o 0; z distintas sin `elevacion`: error) o 3d → `new Polyline3d(Poly3dType.SimplePoly, Point3dCollection, cerrada)`; por defecto 3d si los vértices traen z; con `cerrada` y el último vértice igual al primero, se quita (aviso). **desde_eje**: polilínea 3D a lo largo de `eje` con `desplazamiento` (m, negativo a la izquierda, como `pk_a_punto`) de `desde` a `hasta` (por defecto el eje entero, ±1 mm), un vértice cada `paso` m (por defecto 1, mínimo 0,1; 100 000 vértices como máximo) desde `desde`, más los dos extremos, `progresivas_extra` y, con peralte, las progresivas críticas del eje dentro del rango, en orden y sin repetir (a menos de 1 mm son la misma). Punto: `Alignment.PointLocation(pk, desplazamiento)`. Cota: `superficie` (`Surface.FindElevationAtXY`), `rasante` (`Profile.ElevationAt(pk)`; con `peralte` = true suma la pendiente transversal del peralte del eje en ese pk × \|desplazamiento\|, interpolada linealmente entre progresivas críticas (las de las curvas de peralte y las del eje, leídas como `listar_peralte`); segmento por el lado (el de «Out…Lane» de `Left…` o `Right…`, nombres del enumerado `SuperelevationCrossSegmentType` leídos de la DLL) o con `segmento`; o `pendiente_transversal` en % constante) o `constante` (`valor_cota`). Vértices sin cota (fuera de la superficie o del perfil): error con los 10 primeros PK, salvo `omitir_sin_cota` (aviso). Con peralte, `datos.calculo.comprobacion_peralte` compara en 10 vértices la pendiente interpolada con `Alignment.GetCrossSlopeAtStation` (diagnóstico; aviso si difiere más de 0,05 puntos de %). `capa`: por defecto `MCP_POLILINEAS` (se crea si no existe). Con `Escritura.CrearObjeto`: simular (devuelve `tipo`, `n_vertices`, `primer_punto`, `ultimo_punto`, `longitud`, `calculo` y `muestra` de 10 vértices), copia, una entrada de Deshacer y relectura: `n_vertices`, `tipo`, `cerrada`, `capa` exactos y primer y último punto y longitud a ±0,001 (`Polyline.NumberOfVertices`/`GetPoint3dAt`/`Length`; `Polyline3d` recorriendo sus vértices `PolylineVertex3d.Position`, `Length`, `Closed`); si no coincide, error sin reintentar. |

Ejemplos `curl` (PowerShell, con `$h` y `$u` de los ejemplos del contrato):

```powershell
# vertices: contorno 2D cerrado
curl.exe -X POST $u @h -d '{"tool":"polilinea","args":{"accion":"vertices","vertices":"[[1000,2000],[1100,2000],[1100,2050],[1000,2050]]","cerrada":true,"capa":"Contornos","simular":true}}'
# vertices: polilínea 3D
curl.exe -X POST $u @h -d '{"tool":"polilinea","args":{"accion":"vertices","vertices":"[[1000,2000,100],[1100,2000,102],[1200,2010,101]]"}}'
# desde_eje con la cota de una superficie
curl.exe -X POST $u @h -d '{"tool":"polilinea","args":{"accion":"desde_eje","eje":"Eje 1","desplazamiento":-12,"desde":0,"hasta":200,"paso":5,"cota":"superficie","superficie":"Terreno"}}'
# desde_eje con rasante + peralte (borde de berma a 8,40 m a la izquierda, cada 0,25 m)
curl.exe -X POST $u @h -d '{"tool":"polilinea","args":{"accion":"desde_eje","eje":"Eje 1","desplazamiento":-8.4,"paso":0.25,"cota":"rasante","perfil":"Rasante 1","peralte":true,"simular":true}}'
# desde_eje con rasante + pendiente transversal constante
curl.exe -X POST $u @h -d '{"tool":"polilinea","args":{"accion":"desde_eje","eje":"Eje 1","desplazamiento":3.6,"cota":"rasante","perfil":"Rasante 1","pendiente_transversal":-2,"progresivas_extra":"[105.2, 230]"}}'
# desde_eje con cota constante
curl.exe -X POST $u @h -d '{"tool":"polilinea","args":{"accion":"desde_eje","eje":"Eje 1","desplazamiento":5,"desde":0,"hasta":100,"paso":10,"cota":"constante","valor_cota":100}}'
```

## 2. Línea para `ArbaMcp/LEEME.md` (lista «Escritura por API .NET»)

`polilinea` (1.26.0; crea una polilínea 2D o 3D desde una lista de vértices, o una 3D a lo largo de un eje con desplazamiento y la cota de una superficie, de la rasante más el peralte o una pendiente transversal, o constante; devuelve su handle para objetivos de corredor, roturas y contornos)

## 3. Líneas para `PuenteMcp/INSTRUCCIONES_AGENTE.md`

- Para un objetivo de corredor que no es un eje ni una línea característica (borde real de una berma, cuneta), crea la polilínea 3D con `polilinea` accion=desde_eje (rasante + peralte o superficie) y pasa su `handle` a `asignar_objetivos`; no escribas LISP ni `ejecutar_codigo`.
- Para roturas y contornos (huella, islas, puente), crea la polilínea con `polilinea` (vertices, cerrada=true para contornos) y usa el `handle` en `superficie` rotura (`polilineas`) o contorno (`poligono`).
- Simula primero (`simular=true`) y revisa `muestra`, `longitud` y, con peralte, `calculo.comprobacion_peralte`.

## 4. Miembros de la API usados

| Firma | Confirmado en el catálogo | Estado |
|---|---|---|
| `Polyline3d(Poly3dType type, Point3dCollection vertices, bool closed)` con `Poly3dType.SimplePoly` | sí (el valor del enumerado no está en el catálogo) | ya usado en `superficie` rotura con corredor (abierta); **cerrada = true, por verificar** |
| `Polyline()`, `Polyline.AddVertexAt(int, Point2d, double, double, double)` | sí | ya usados (`editar_alineamiento`, polilínea temporal); en el dibujo, por verificar |
| `Polyline.Elevation` (escritura) | sí (`Double rw`) | **por verificar** |
| `Polyline.Closed` (escritura) | sí (`Boolean rw`) | **por verificar** |
| `Polyline.NumberOfVertices` | sí | ejecutado (1.8.0) |
| `Polyline.GetPoint3dAt(int)` | sí | **por verificar** (¿da la z = `Elevation`?) |
| `Polyline.Length`, `Polyline3d.Length` | sí | **por verificar** |
| `Polyline3d.Closed` (lectura) | sí | **por verificar** |
| `Polyline3d.GetEnumerator()` (recorre los `ObjectId` de los vértices) | sí (devuelve `IEnumerator`; el tipo de cada elemento no está en el catálogo) | **por verificar**; si falla, respaldo con `Curve.EndParam` y `Curve.GetPointAtParameter` (catálogo sí; por verificar) y aviso |
| `PolylineVertex3d.Position` (lectura) | sí | **por verificar** |
| `Entity.LayerId` (escritura), `Entity.Layer` (lectura), `LayerTable.Has`, `LayerTable.Add`, `BlockTableRecord.AppendEntity`, `Transaction.AddNewlyCreatedDBObject` | sí | ya usados (`AsegurarCapa`, roturas) |
| `Alignment.PointLocation`, `StartingStation`, `EndingStation`; `Profile.ElevationAt`, `StartingStation`, `EndingStation`; `Surface.FindElevationAtXY` | sí | ejecutados (`pk_a_punto`, `cota_superficie`, volúmenes) |
| `Alignment.SuperelevationCurves`, `SuperelevationCriticalStations`, `SuperelevationCriticalStation.Station`/`GetSlope` (lectura de `listar_peralte`) | sí | ejecutados (ronda D) |
| `Alignment.GetCrossSlopeAtStation(double, SuperelevationCrossSegmentType, bool)` | sí | por verificar (tarea 7.4); aquí solo para el diagnóstico |

Sustitutos añadidos en `herramientas-dev/CompilarSinCivil/Stubs/AutoCAD.cs`: `Polyline.Elevation`, `Polyline3d.Length` e
`IEnumerable`, `Vertex` y `PolylineVertex3d.Position`.

## 5. Validación en Civil 3D

Dibujo genérico: una copia de un dibujo de prueba con el eje `Eje 1` (de 0 a unos 500 m, con al menos una curva), la
superficie TIN `Terreno` que lo cubre, la rasante `Rasante 1` del eje y el peralte aplicado con `aplicar_peralte`
(compruébalo con `listar_peralte`: `tiene_peralte: true`). Los pasos decisivos van con ★. Antes de cada escritura
real, la simulación; después, la línea literal de `mcp_log.jsonl` con `Get-Content -Encoding UTF8`.

1. ★ **vertices 2D cerrada.** Qué escribir: `polilinea` `{"accion":"vertices","vertices":"[[1000,2000],[1100,2000],[1100,2050],[1000,2050],[1000,2000]]","cerrada":true,"capa":"Contornos","simular":true}` y después lo mismo sin `simular`.
   Qué debería ver: en la simulación `simulado: true`, `despues.tipo: "2d"`, `n_vertices: 4`, `cerrada: true`, `longitud: 300`, `primer_punto: [1000, 2000, 0]`, `ultimo_punto: [1000, 2050, 0]` y el aviso «El último vértice repite el primero…»; ni copia ni entrada en Deshacer. En la real, `simulado: false`, `despues.handle` (hexadecimal), `despues.capa: "Contornos"`, `capa_existe: true` (en `cambios` si la capa no existía) y la misma geometría; un rectángulo cerrado de 100 × 50 en pantalla (`LIST` lo da como LWPOLYLINE cerrada en la capa `Contornos`); una entrada «Grupo de comandos» en Deshacer y un `.dwg` nuevo (o reutilizado) en `backups\`.
2. **vertices 3D.** Qué escribir: `{"accion":"vertices","vertices":"[[1000,2000,100],[1100,2000,102],[1200,2010,101]]"}`.
   Qué debería ver: `tipo: "3d"`, `n_vertices: 3`, `cerrada: false`, `capa: "MCP_POLILINEAS"`, `longitud: 200.5237`, `primer_punto: [1000, 2000, 100]`, `ultimo_punto: [1200, 2010, 101]`; `LIST` da una polilínea 3D con esas z.
3. ★ **desde_eje, cota superficie.** Qué escribir: `{"accion":"desde_eje","eje":"Eje 1","desplazamiento":-12,"desde":0,"hasta":200,"paso":5,"cota":"superficie","superficie":"Terreno"}` (primero con `simular`).
   Qué debería ver: `tipo: "3d"`, `n_vertices: 41`, `datos.calculo.progresivas: 41`, `muestra` con pk 0 … 200; la polilínea 3D a 12 m a la izquierda del eje, pegada al terreno. Comprobación: `pk_a_punto` (`Eje 1`, pk 100, desplazamiento −12) y `cota_superficie` en ese x, y deben dar el vértice de pk 100 de `muestra` (o un `ID` sobre el vértice) a ±0,001.
4. ★ **desde_eje, rasante + peralte.** Qué escribir: `{"accion":"desde_eje","eje":"Eje 1","desplazamiento":-8.4,"paso":0.25,"cota":"rasante","perfil":"Rasante 1","peralte":true,"simular":true}` y luego real.
   Qué debería ver: `datos.calculo.segmento: "LeftOutLaneCrossSlope"` (o el nombre real del carril exterior izquierdo), `progresivas_criticas_en_rango` igual al número de progresivas críticas de `listar_peralte` dentro del eje, y `comprobacion_peralte.diferencia_maxima` ≤ 0,05 sin aviso. Comprobación a mano en un pk en mitad de una transición (por ejemplo entre `EndNormalCrown` y `BeginFullSuper`): z = cota de `pk_a_punto` con `perfil` + pendiente de `listar_peralte` con `progresivas` en ese pk / 100 × 8,4, a ±0,001 (si Civil 3D suaviza, la diferencia la explica `comprobacion_peralte`). Ver también que en cada progresiva crítica hay un vértice.
5. **desde_eje, rasante + pendiente transversal.** Qué escribir: `{"accion":"desde_eje","eje":"Eje 1","desplazamiento":3.6,"cota":"rasante","perfil":"Rasante 1","pendiente_transversal":-2,"progresivas_extra":"[105.2, 230]"}`.
   Qué debería ver: z = rasante − 0,072 en todos los vértices; pk 105.2 y 230 en la lista de vértices (`muestra` no siempre los trae: compruébalo con `ID` o con `LIST`).
6. **desde_eje, cota constante.** Qué escribir: `{"accion":"desde_eje","eje":"Eje 1","desplazamiento":5,"desde":0,"hasta":100,"paso":10,"cota":"constante","valor_cota":100}`.
   Qué debería ver: `n_vertices: 11`, todas las z en 100; `longitud` ≈ 100 si el tramo es recto.
7. ★ **Vértices sin cota.** Qué escribir: el paso 3 con un `desplazamiento` que salga de `Terreno` en parte del tramo; luego con `"omitir_sin_cota": true`.
   Qué debería ver: primero error «N vértice(s) sin cota (fuera de la superficie 'Terreno'), en 0+…, …. No se crea nada. …», sin copia ni entrada en Deshacer (comprobación previa); después `ok` con el aviso «Se omitieron N vértice(s) sin cota…» y `calculo.omitidas_sin_cota: N`.
8. ★ **Como objetivo de corredor.** `asignar_objetivos` acepta polilíneas por handle (`ResolverObjetivo` → `IntentarHandle`) en objetivos de desplazamiento y de elevación. Qué escribir: `asignar_objetivos` `{"corredor":"Corredor 1","asignaciones":"[{\"linea_base\":\"<la de listar_corredores>\",\"region\":\"0\",\"subensamblaje\":\"<pieza izquierda>\",\"tipo\":\"desplazamiento\",\"objetivo\":\"<handle del paso 4>\"},{\"linea_base\":\"…\",\"region\":\"0\",\"subensamblaje\":\"<pieza izquierda>\",\"tipo\":\"elevacion\",\"objetivo\":\"<handle del paso 4>\"}]"}` y `reconstruir_corredor`.
   Qué debería ver: `ok`, `listar_objetivos` con `tipo: "polilinea"` y `handle` igual al de la polilínea; tras reconstruir, `seccion_corredor` en un pk del tramo con el punto del borde a −8,4 y la z de la polilínea (±0,001).
9. **Como rotura y contorno.** Qué escribir: `superficie` `{"accion":"rotura","superficie":"<TIN de prueba>","polilineas":"[\"<handle del paso 2>\"]"}` y `superficie` `{"accion":"contorno","superficie":"<TIN de prueba>","poligono":"<handle del paso 1>","tipo":"ocultar"}`.
   Qué debería ver: `n_lineas_rotura` +1 y `n_contornos` +1; `cota_superficie` dentro del rectángulo del paso 1 da error (oculto).
10. ★ **Deshacer.** Sin zoom entre medias, `_.UNDO 1` después del paso 6: la polilínea desaparece (`ID`/`LIST` sobre su handle ya no la encuentra; `polilinea` no tiene lectura propia: usa `inventario_dibujo` o `_.SELECT` en la capa). Una sola entrada de Deshacer por llamada.
11. **Errores sin tocar nada.** `{"accion":"desde_eje","eje":"Eje 1","cota":"constante","valor_cota":1,"paso":0.05}` → «'paso' es 0.05 m; el mínimo es 0.1 m.»; `{"accion":"vertices","vertices":"[[0,0],[1,1]]","capa":"A*B"}` → «… lleva '*', que AutoCAD no admite …»; peralte en un eje sin peralte → «El eje 'Eje 2' no tiene peralte …». Ninguno deja copia ni entrada en Deshacer.

## 6. Riesgos y dudas

- **Interpolación del peralte.** El núcleo interpola linealmente entre progresivas críticas; Civil 3D puede suavizar (`GetCrossSlopeAtStation` con `applySmoothing`). La polilínea sigue la interpolación lineal; `comprobacion_peralte` mide la diferencia en 10 vértices. Si sale aviso, decidir si conviene usar la lectura de Civil 3D en cada vértice.
- **Segmento por defecto.** Se elige el «Out…Lane» del lado. En vías divididas o con arcén con su propio peralte puede no ser el que se quiere: pasar `segmento`.
- **Modelo de cota.** Z = rasante + p × \|d\| supone el giro en el eje y una sola pendiente hasta el desplazamiento (es lo que se hizo en obra con 8,40 m). Con giro en el borde o con arcén de otra pendiente, la cota real es distinta.
- **Desplazamientos grandes en curvas cerradas** (desplazamiento mayor que el radio del lado interior): `PointLocation` da puntos que retroceden y la polilínea se cruza; no se comprueba.
- **Relectura después de confirmar.** Como en las demás creaciones, si la relectura falla la polilínea ya está escrita: el error lo dice y `_.UNDO 1` la quita. El recorrido de vértices de `Polyline3d` está por verificar (hay respaldo con `EndParam`).
- **Rendimiento.** Con 100 000 vértices (10 km cada 0,1 m) se calculan dos veces (comprobación previa y escritura) y la respuesta puede acercarse a los 120 s del puente; no se añadió a `HERRAMIENTAS_LARGAS`.
- **Sin vínculo dinámico.** Si cambian el eje, la rasante o el peralte, hay que volver a crear la polilínea y reasignar el objetivo.
- **Capa.** El nombre se valida con una lista de caracteres prohibidos (no con `SymbolUtilityServices.ValidateSymbolName`); no se mira si la capa está apagada, inutilizada o bloqueada.
- **Coordenadas.** Los vértices se escriben en el SCU (WCS); `Polyline.Normal` queda por defecto (0, 0, 1).
- **Huecos con `omitir_sin_cota`.** Los vértices quitados dejan un tramo recto entre los dos vecinos con cota.
- `desde` debe ser menor que `hasta`: la polilínea va siempre en el sentido de las progresivas.
