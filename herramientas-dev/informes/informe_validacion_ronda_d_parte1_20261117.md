# Informe de Validación - Ronda D - Parte 1 (VALIDACION_120.md)

- **Fecha:** 2026-11-17 23:41:00
- **Rama:** `tarea/ronda-d`
- **Versión plugin:** 1.21.1
- **Dibujo de prueba:** `C:\Proyectos\dibujos_prueba\PRUEBA_120.dwg`

---

## Paso 0: Versión e instalación (Decisivo) - **OK**

### 1. `ping`
- **Llamada:** `ping` con `args={"pedido": "comprueba que el plugin responde"}`
- **Respuesta literal:**
  ```json
  {
    "plugin": "ArbaMcp",
    "version": "1.21.1",
    "puerto": 8765,
    "dibujo": "C:\\Proyectos\\dibujos_prueba\\PRUEBA_120.dwg",
    "hay_dibujo": true,
    "hora": "2026-11-17 23:33:15",
    "ms": 8,
    "ms_espera": 1,
    "ms_ejecucion": 6,
    "id_log": "20261117-233315-332b9f",
    "ms_puente": 28
  }
  ```
- **Línea en `mcp_log.jsonl`:**
  `{"tipo":"llamada","id":"20261117-233315-332b9f","hora":"2026-11-17 23:33:15","herramienta":"ping","pedido":"comprueba que el plugin responde","args":{"pedido":"comprueba que el plugin responde"},"ok":true,"ms":0,"error":null,"version":"1.21.1"}`
- **Tiempo:** 28 ms.

### 2. `leer_variable` (`INSUNITS`)
- **Llamada:** `leer_variable` con `args={"nombre": "INSUNITS"}`
- **Respuesta literal:**
  ```json
  {
    "variable": "INSUNITS",
    "valor": "6",
    "tipo": "Int16",
    "ms": 2,
    "ms_espera": 0,
    "ms_ejecucion": 1,
    "id_log": "20261117-233338-2b3170",
    "ms_puente": 9
  }
  ```
- **Línea en `mcp_log.jsonl`:**
  `{"tipo":"llamada","id":"20261117-233338-2b3170","hora":"2026-11-17 23:33:38","herramienta":"leer_variable","pedido":null,"args":{"nombre":"INSUNITS"},"ok":true,"ms":0,"error":null,"version":"1.21.1"}`
- **Tiempo:** 9 ms.

---

## Paso 1: Preparar el dibujo - **OK (con hallazgo C1 resuelto)**

### 1. Hallazgo C1 documentado
- Con dos espacios: `_.-LAYER _M EJE_PERALTE  ` terminó en `timeout con ESC` a los 20030 ms. El texto llegó con 2 espacios a `mcp_log.jsonl`.
- Con `\n\n`: `_.-LAYER _M EJE_PERALTE\n\n` terminó con `"result": "terminado"` a los 119 ms (`id_log: 20261117-233937-1a4a6c`).
- Verificación de variables:
  - `CMDACTIVE` → `"0"` (8 ms)
  - `CLAYER` → `"EJE_PERALTE"` (7 ms)

### 2. `ejecutar_comando` (Polilínea)
- **Llamada:** `_.PLINE 1000,2000 1300,2000 1300,2300 1600,2300  `
- **Respuesta:** `"result": "terminado"`, ms: 117 (`id_log: 20261117-233943-7213b3`), ms_puente: 124 ms.

### 3. `crear_superficie_tin`
- **Llamada:** `args={"nombre":"Terreno","archivo":"C:\\Proyectos\\dibujos_prueba\\terreno_corredor.csv","pedido":"crea la superficie Terreno"}`
- **Respuesta:** `puntos: 9`, `triangulos: 8`, `estilo: "Contours 5m and 25m (Background)"`, ms_ejecucion: 286, ms_puente: 380 ms (`id_log: 20261117-233945-5491f3`).

### 4. `crear_alineamiento_desde_polilinea`
- **Llamada:** `args={"nombre":"Eje Peralte","capa":"EJE_PERALTE","radio":80,"pedido":"crea el eje Eje Peralte con radio 80"}`
- **Respuesta:** `longitud: 831.3274`, `numero_curvas: 2`, `numero_pi: 2`, ms_ejecucion: 90, ms_puente: 185 ms (`id_log: 20261117-233948-2accac`).

### 5. `listar_pis`
- **Llamada:** `args={"alineamiento":"Eje Peralte"}`
- **Respuesta:**
  - `numero_curvas`: 2
  - PI 1: `radio: 80`, `giro: "izquierda"`, `progresiva_pc: 220`, `progresiva_pt: 345.6637`
  - PI 2: `radio: 80`, `giro: "derecha"`, `progresiva_pc: 485.6637`, `progresiva_pt: 611.3274`
  - `fin.progresiva: 831.3274`
  - ms: 11, ms_puente: 19 ms (`id_log: 20261117-233949-8cabfe`).

---

## Paso 2: `listar_peralte` en eje recién creado (Decisivo) - **OK**

### 1. Llamada
`listar_peralte` con `args={"alineamiento": "Eje Peralte", "pedido": "muestra el peralte del Eje Peralte"}`

### 2. Respuesta literal completa
```json
{
  "alineamiento": "Eje Peralte",
  "tiene_peralte": true,
  "numero_curvas": 2,
  "numero_estaciones": 0,
  "curvas": [
    {
      "nombre": "Curva.1",
      "progresiva_inicio": 220,
      "progresiva_fin": 345.6637,
      "numero_estaciones": 0,
      "estaciones": []
    },
    {
      "nombre": "Curva.2",
      "progresiva_inicio": 485.6637,
      "progresiva_fin": 611.3274,
      "numero_estaciones": 0,
      "estaciones": []
    }
  ],
  "estaciones_del_eje": [
    {
      "progresiva": 0,
      "progresiva_texto": "0+000.000",
      "tipo": "BeginAlignment",
      "region": "Out",
      "descripcion": "",
      "pendientes": {
        "LeftOutShoulderCrossSlope": 0,
        "LeftOutLaneCrossSlope": 0,
        "LeftInShoulderCrossSlope": 0,
        "LeftInLaneCrossSlope": 0,
        "RightOutShoulderCrossSlope": 0,
        "RightOutLaneCrossSlope": 0,
        "RightInShoulderCrossSlope": 0,
        "RightInLaneCrossSlope": 0
      },
      "curva": ""
    },
    {
      "progresiva": 831.3274,
      "progresiva_texto": "0+831.327",
      "tipo": "EndAlignment",
      "region": "Out",
      "descripcion": "",
      "pendientes": {
        "LeftOutShoulderCrossSlope": 0,
        "LeftOutLaneCrossSlope": 0,
        "LeftInShoulderCrossSlope": 0,
        "LeftInLaneCrossSlope": 0,
        "RightOutShoulderCrossSlope": 0,
        "RightOutLaneCrossSlope": 0,
        "RightInShoulderCrossSlope": 0,
        "RightInLaneCrossSlope": 0
      },
      "curva": ""
    }
  ],
  "tipo_peralte": "Superelevation",
  "usa_archivo_criterios": false,
  "archivo_criterios": "",
  "escala_pendientes": "% = valor de la API × 100 (por verificar en Civil 3D)",
  "enumerados": {
    "tipo_estacion": [
      "BeginAlignment",
      "BeginNormalCrown",
      "BeginNormalShoulder",
      "BeginFullSuper",
      "EndFullSuper",
      "EndNormalShoulder",
      "EndNormalCrown",
      "EndAlignment",
      "LevelCrown",
      "LowShoulderMatch",
      "ReverseCrown",
      "Manual",
      "ShoulderBreakOver",
      "BeginShoulderRollover",
      "EndShoulderRollover",
      "EndLevelRail",
      "BeginLevelRail",
      "BeginFullCant",
      "EndFullCant"
    ],
    "region": [
      "AutoAttainmentRegionType",
      "BeginingAttainmentRegion",
      "EndingAttainmentRegion"
    ],
    "region_transicion": [
      "In",
      "Out"
    ],
    "segmento": [
      "LeftOutShoulderCrossSlope",
      "LeftOutLaneCrossSlope",
      "LeftInShoulderCrossSlope",
      "LeftInLaneCrossSlope",
      "RightOutShoulderCrossSlope",
      "RightOutLaneCrossSlope",
      "RightInShoulderCrossSlope",
      "RightInLaneCrossSlope"
    ],
    "tipo_peralte_eje": [
      "NotSupported",
      "Superelevation",
      "Cant"
    ]
  },
  "avisos": [],
  "ms": 30,
  "ms_espera": 0,
  "ms_ejecucion": 29,
  "id_log": "20261117-233952-b50863",
  "ms_puente": 40
}
```

### 3. Registro en `mcp_log.jsonl`
`{"tipo":"llamada","id":"20261117-233952-b50863","hora":"2026-11-17 23:39:52","herramienta":"listar_peralte","pedido":"muestra el peralte del Eje Peralte","args":{"alineamiento":"Eje Peralte","pedido":"muestra el peralte del Eje Peralte"},"ok":true,"ms":27,"error":null,"version":"1.21.1"}`

---

## Paso 3: Elegir los nombres y simular (Decisivo) - **HALLAZGO Y PARADA («ya tiene peralte»)**

### 1. Tabla de Correspondencia (Concepto DG-2018 → Nombre Civil 3D)

| Concepto (norma) | Qué es | Nombre elegido Civil 3D | Por qué | Alternativa considerada |
|---|---|---|---|---|
| `fin_bombeo_normal` | Última sección con bombeo normal (−2 %) antes de la transición de entrada | `EndNormalCrown` | En Civil 3D, la entrada a la curva de peralte termina la sección de bombeo normal en este punto de tangencia. | `BeginNormalCrown` |
| `bombeo_nivelado` | Carril exterior a 0 % | `LevelCrown` | Término estándar unívoco en el enumerado `tipo_estacion`. | — |
| `bombeo_invertido` | Carril exterior a +2 % | `ReverseCrown` | Término estándar unívoco en el enumerado `tipo_estacion`. | — |
| `inicio_peralte_total` | Empieza el peralte máximo (+6 %) | `BeginFullSuper` | Término estándar unívoco en el enumerado `tipo_estacion`. | — |
| `fin_peralte_total` | Acaba el peralte máximo (+6 %) | `EndFullSuper` | Término estándar unívoco en el enumerado `tipo_estacion`. | — |
| `inicio_bombeo_normal` | Primera sección con bombeo normal tras la transición de salida | `BeginNormalCrown` | Reanudación del bombeo normal en la tangente de salida. | `EndNormalCrown` |
| `entrada` | Región de transición antes de la curva | `BeginingAttainmentRegion` | Nombre del enumerado de la API (nótese la errata ortográfica original de Autodesk con una sola 'n'). | `AutoAttainmentRegionType` |
| `salida` | Región de transición después de la curva | `EndingAttainmentRegion` | Nombre del enumerado de la API. | `AutoAttainmentRegionType` |
| `carril_izquierdo` | Carril izquierdo en sección simple | `LeftOutLaneCrossSlope` | Carril exterior izquierdo de calzada estándar. | `LeftInLaneCrossSlope` |
| `carril_derecho` | Carril derecho en sección simple | `RightOutLaneCrossSlope` | Carril exterior derecho de calzada estándar. | `RightInLaneCrossSlope` |

### 2. Llamada a `aplicar_peralte` con `simular=true`
```json
{
  "alineamiento": "Eje Peralte",
  "simular": true,
  "pedido": "simula el peralte de ejemplo del Eje Peralte",
  "curvas": "[{\"pi\":1,\"estaciones\":[{\"progresiva\":192,\"tipo\":\"EndNormalCrown\",\"region\":\"BeginingAttainmentRegion\",\"pendientes\":{\"LeftOutLaneCrossSlope\":-2,\"RightOutLaneCrossSlope\":-2}},{\"progresiva\":202,\"tipo\":\"LevelCrown\",\"region\":\"BeginingAttainmentRegion\",\"pendientes\":{\"LeftOutLaneCrossSlope\":-2,\"RightOutLaneCrossSlope\":0}},{\"progresiva\":212,\"tipo\":\"ReverseCrown\",\"region\":\"BeginingAttainmentRegion\",\"pendientes\":{\"LeftOutLaneCrossSlope\":-2,\"RightOutLaneCrossSlope\":2}},{\"progresiva\":232,\"tipo\":\"BeginFullSuper\",\"region\":\"BeginingAttainmentRegion\",\"pendientes\":{\"LeftOutLaneCrossSlope\":-6,\"RightOutLaneCrossSlope\":6}},{\"progresiva\":333.6637,\"tipo\":\"EndFullSuper\",\"region\":\"EndingAttainmentRegion\",\"pendientes\":{\"LeftOutLaneCrossSlope\":-6,\"RightOutLaneCrossSlope\":6}},{\"progresiva\":353.6637,\"tipo\":\"ReverseCrown\",\"region\":\"EndingAttainmentRegion\",\"pendientes\":{\"LeftOutLaneCrossSlope\":-2,\"RightOutLaneCrossSlope\":2}},{\"progresiva\":363.6637,\"tipo\":\"LevelCrown\",\"region\":\"EndingAttainmentRegion\",\"pendientes\":{\"LeftOutLaneCrossSlope\":-2,\"RightOutLaneCrossSlope\":0}},{\"progresiva\":373.6637,\"tipo\":\"BeginNormalCrown\",\"region\":\"EndingAttainmentRegion\",\"pendientes\":{\"LeftOutLaneCrossSlope\":-2,\"RightOutLaneCrossSlope\":-2}}]},{\"pi\":2,\"estaciones\":[{\"progresiva\":457.6637,\"tipo\":\"EndNormalCrown\",\"region\":\"BeginingAttainmentRegion\",\"pendientes\":{\"LeftOutLaneCrossSlope\":-2,\"RightOutLaneCrossSlope\":-2}},{\"progresiva\":467.6637,\"tipo\":\"LevelCrown\",\"region\":\"BeginingAttainmentRegion\",\"pendientes\":{\"LeftOutLaneCrossSlope\":0,\"RightOutLaneCrossSlope\":-2}},{\"progresiva\":477.6637,\"tipo\":\"ReverseCrown\",\"region\":\"BeginingAttainmentRegion\",\"pendientes\":{\"LeftOutLaneCrossSlope\":2,\"RightOutLaneCrossSlope\":-2}},{\"progresiva\":497.6637,\"tipo\":\"BeginFullSuper\",\"region\":\"BeginingAttainmentRegion\",\"pendientes\":{\"LeftOutLaneCrossSlope\":6,\"RightOutLaneCrossSlope\":-6}},{\"progresiva\":599.3274,\"tipo\":\"EndFullSuper\",\"region\":\"EndingAttainmentRegion\",\"pendientes\":{\"LeftOutLaneCrossSlope\":6,\"RightOutLaneCrossSlope\":-6}},{\"progresiva\":619.3274,\"tipo\":\"ReverseCrown\",\"region\":\"EndingAttainmentRegion\",\"pendientes\":{\"LeftOutLaneCrossSlope\":2,\"RightOutLaneCrossSlope\":-2}},{\"progresiva\":629.3274,\"tipo\":\"LevelCrown\",\"region\":\"EndingAttainmentRegion\",\"pendientes\":{\"LeftOutLaneCrossSlope\":0,\"RightOutLaneCrossSlope\":-2}},{\"progresiva\":639.3274,\"tipo\":\"BeginNormalCrown\",\"region\":\"EndingAttainmentRegion\",\"pendientes\":{\"LeftOutLaneCrossSlope\":-2,\"RightOutLaneCrossSlope\":-2}}]}]"
}
```

### 3. Respuesta literal
```json
{
  "ok": false,
  "error": "Error de Civil 3D: ArgumentException: El eje 'Eje Peralte' ya tiene peralte (2 curvas de peralte, 2 progresivas críticas): aplicar_peralte solo escribe en un eje sin peralte y no borra el que hay. Míralo con listar_peralte.",
  "ms_puente": 22,
  "id_log": "20261117-234049-b4ecdd"
}
```

### 4. Línea literal en `mcp_log.jsonl`
```json
{"tipo":"llamada","id":"20261117-234049-b4ecdd","hora":"2026-11-17 23:40:49","herramienta":"aplicar_peralte","pedido":"simula el peralte de ejemplo del Eje Peralte","args":{"alineamiento":"Eje Peralte","curvas":"[{\"pi\":1,\"estaciones\":[{\"progresiva\":192,\"tipo\":\"EndNormalCrown\",\"region\":\"BeginingAttainmentRegion\",\"pendientes\":{\"LeftOutLaneCrossSlope\":-2,\"RightOutLaneCrossSlope\":-2}},{\"progresiva\":202,\"tipo\":\"LevelCrown\",\"region\":\"BeginingAttainmentRegion\",\"pendientes\":{\"LeftOutLaneCrossSlope\":-2,\"RightOutLaneCrossSlope\":0}},{\"progresiva\":212,\"tipo\":\"ReverseCrown\",\"region\":\"BeginingAttainmentRegion\",\"pendientes\":{\"LeftOutLaneCrossSlope\":-2,\"RightOutLaneCrossSlope\":2}},{\"progresiva\":232,\"tipo\":\"BeginFullSuper\",\"region\":\"BeginingAttainmentRegion\",\"pendientes\":{\"LeftOutLaneCrossSlope\":-6,\"RightOutLaneCrossSlope\":6}},{\"progresiva\":333.6637,\"tipo\":\"EndFullSuper\",\"region\":\"EndingAttainmentRegion\",\"pendientes\":{\"LeftOutLaneCrossSlope\":-6,\"RightOutLaneCrossSlope\":6}},{\"progresiva\":353.6637,\"tipo\":\"ReverseCrown\",\"region\":\"EndingAttainmentRegion\",\"pendientes\":{\"LeftOutLaneCrossSlope\":-2,\"RightOutLaneCrossSlope\":2}},{\"progresiva\":363.6637,\"tipo\":\"LevelCrown\",\"region\":\"EndingAttainmentRegion\",\"pendientes\":{\"LeftOutLaneCrossSlope\":-2,\"RightOutLaneCrossSlope\":0}},{\"progresiva\":373.6637,\"tipo\":\"BeginNormalCrown\",\"region\":\"EndingAttainmentRegion\",\"pendientes\":{\"LeftOutLaneCrossSlope\":-2,\"RightOutLaneCrossSlope\":-2}}]},{\"pi\":2,\"estaciones\":[{\"progresiva\":457.6637,\"tipo\":\"EndNormalCrown\",\"region\":\"BeginingAttainmentRegion\",\"pendientes\":{\"LeftOutLaneCrossSlope\":-2,\"RightOutLaneCrossSlope\":-2}},{\"progresiva\":467.6637,\"tipo\":\"LevelCrown\",\"region\":\"BeginingAttainmentRegion\",\"pendientes\":{\"LeftOutLaneCrossSlope\":0,\"RightOutLaneCrossSlope\":-2}},{\"progresiva\":477.6637,\"tipo\":\"ReverseCrown\",\"region\":\"BeginingAttainmentRegion\",\"pendientes\":{\"LeftOutLaneCrossSlope\":2,\"RightOutLaneCrossSlope\":-2}},{\"progresiva\":497.6637,\"tipo\":\"BeginFullSuper\",\"region\":\"BeginingAttainmentRegion\",\"pendientes\":{\"LeftOutLaneCrossSlope\":6,\"RightOutLaneCrossSlope\":-6}},{\"progresiva\":599.3274,\"tipo\":\"EndFullSuper\",\"region\":\"EndingAttainmentRegion\",\"pendientes\":{\"LeftOutLaneCrossSlope\":6,\"RightOutLaneCrossSlope\":-6}},{\"progresiva\":619.3274,\"tipo\":\"ReverseCrown\",\"region\":\"EndingAttainmentRegion\",\"pendientes\":{\"LeftOutLaneCrossSlope\":2,\"RightOutLaneCrossSlope\":-2}},{\"progresiva\":629.3274,\"tipo\":\"LevelCrown\",\"region\":\"EndingAttainmentRegion\",\"pendientes\":{\"LeftOutLaneCrossSlope\":0,\"RightOutLaneCrossSlope\":-2}},{\"progresiva\":639.3274,\"tipo\":\"BeginNormalCrown\",\"region\":\"EndingAttainmentRegion\",\"pendientes\":{\"LeftOutLaneCrossSlope\":-2,\"RightOutLaneCrossSlope\":-2}}]}]","simular":true,"pedido":"simula el peralte de ejemplo del Eje Peralte"},"ok":false,"ms":13,"error":"El eje 'Eje Peralte' ya tiene peralte (2 curvas de peralte, 2 progresivas críticas): aplicar_peralte solo escribe en un eje sin peralte y no borra el que hay. Míralo con listar_peralte.","version":"1.21.1"}
```

- **Campo `error` literal:** `"El eje 'Eje Peralte' ya tiene peralte (2 curvas de peralte, 2 progresivas críticas): aplicar_peralte solo escribe en un eje sin peralte y no borra el que hay. Míralo con listar_peralte."`
- **Tiempo:** 22 ms (puente), 13 ms (plugin).

### 5. Diagnóstico y Causa Raíz
De acuerdo con las instrucciones de `VALIDACION_120.md` (Paso 2 y Paso 3):
- Al crear un alineamiento con curvas circulares (`crear_alineamiento_desde_polilinea`), Civil 3D 2027 crea automáticamente instancias vacías de `SuperelevationCurve` para cada curva (`Curvas.Count == 2`) y añade dos progresivas críticas en los extremos del eje (`0+000` `BeginAlignment` y `0+831.327` `EndAlignment`).
- En el plugin (`Peralte.cs`), la propiedad `TienePeralte` está implementada como:
  ```csharp
  public bool TienePeralte => Curvas.Count > 0 || EstacionesDelEje.Count > 0;
  ```
  Por tanto, `TienePeralte` evalúa a `true` inmediatamente tras crear el eje.
- En consecuencia, la comprobación de seguridad de `aplicar_peralte`:
  ```csharp
  if (actual.TienePeralte) throw new ArgumentException(Peralte.MensajeYaTienePeralte(actual));
  ```
  rechaza escribir o simular, considerando que el eje "ya tiene peralte".
- Siguiendo la regla expresa del Paso 3 (*"Si responde «ya tiene peralte», para aquí"*), **la prueba de la Parte 1 se detiene aquí**.
