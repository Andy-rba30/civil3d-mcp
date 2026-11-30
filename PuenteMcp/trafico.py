# -*- coding: utf-8 -*-
"""1.26.0: el vehículo de diseño a partir del tráfico (IMDA por tipo de vehículo), para crear_bordes_calzada.

La DG-2018 clasifica la carretera por su IMDA (101, 203.02) y pide que el vehículo de diseño salga de la composición del
tráfico (203.03; 202.01: «el vehículo de diseño normal será el vehículo comercial rígido»). No da un umbral: aquí cuenta
un tipo de vehículo si llega a 'umbral_pct' % del IMDA (por defecto 1 %, decisión del dueño del 30/11/2026, cambiable), y
de los que llegan se elige el de mayor L (la distancia del frente al eje trasero, la que entra en la F46 del sobreancho;
en un articulado, √(suma de los cuadrados de sus separaciones), P6 opción c). Es un criterio del proyecto, no de la norma,
y la respuesta lo dice.

Los conteos usan los nombres del formato de conteo del MTC (Auto, Station Wagon, Pick Up, Panel, Rural Combi, Micro, B2,
B3, B4, C2, C3, C4, 2S1, 2S2, 2S3, 3S1, 3S2, 3S3, 2T2, 2T3, 3T2, 3T3) o los códigos de la T202.01. Los camiones rígidos
C2 y C3 no están en la T202.01: se toman del Green Book (AASHTO 2011, Tabla 2-1a): C2 = SU-9 (L = 7,32 m: vuelo delantero 1,22 + WB 6,10; 24 ft = 7,315 m) y C3 = SU-12
(L = 8,84 m), decisión del dueño del 30/11/2026 («revisa el Green Book; si no, opción 1»). El Green Book no tiene un camión
rígido de 4 ejes, así que el C4 se toma como el ómnibus de cuatro ejes de la T202.01 (B4-1, opción 1). Los
semirremolques y remolques que no están en la T202.01 se toman como el de la tabla más parecido, con un aviso.
"""
import math

import norma as n

UMBRAL_PCT_POR_DEFECTO = 1.0
CRITERIO = (
    "Cuenta un tipo de vehículo si llega a umbral_pct % del IMDA (la suma de los conteos); de los que llegan, el de mayor "
    "L (la de la F46). Es un criterio del proyecto (decisión del dueño, 30/11/2026): la DG-2018 pide que el vehículo de "
    "diseño salga de la composición del tráfico (203.03, 202.01) pero no da un umbral.")

REF_GREEN_BOOK = "AASHTO, A Policy on Geometric Design of Highways and Streets (Green Book), 2011, Tabla 2-1a"
# Green Book 2011, Tabla 2-1a (unidades métricas): largo total, vuelo delantero, vuelo trasero y distancia entre ejes
# (WB). L = largo − vuelo trasero = vuelo delantero + WB.
VEHICULOS_GREEN_BOOK = [
    {"codigo": "SU-9", "tipo_vehiculo": "Camión rígido de dos ejes (SU-9, Green Book)", "largo_total_m": 9.14,
     "vuelo_delantero_m": 1.22, "vuelo_trasero_m": 1.83, "separacion_ejes_json": "[6.1]", "n_separaciones": 1,
     "l_m": round(1.22 + 6.10, 2), "ref": REF_GREEN_BOOK, "fuera_de_la_dg": True},
    {"codigo": "SU-12", "tipo_vehiculo": "Camión rígido de tres ejes (SU-12, Green Book)", "largo_total_m": 12.04,
     "vuelo_delantero_m": 1.22, "vuelo_trasero_m": 3.20, "separacion_ejes_json": "[7.62]", "n_separaciones": 1,
     "l_m": round(1.22 + 7.62, 2), "ref": REF_GREEN_BOOK, "fuera_de_la_dg": True},
]

# Nombre del conteo (normalizado: sin tildes, mayúsculas ni separadores) → (código, aviso de equivalencia o None).
_LIGEROS = ("AUTO", "AUTOMOVIL", "STATIONWAGON", "SW", "PICKUP", "CAMIONETA", "CAMIONETAPICKUP", "PANEL", "RURALCOMBI",
            "COMBI", "VL", "LIGERO", "LIGEROS")
EQUIVALENCIAS = {**{k: ("VL", None) for k in _LIGEROS},
                 "MICRO": ("B2", "El micro no está en la T202.01: se toma el ómnibus más pequeño de la tabla (B2)."),
                 "B2": ("B2", None), "B2E": ("B2", None), "BUS2E": ("B2", None),
                 "B3": ("B3-1", None), "B3E": ("B3-1", None), "B31": ("B3-1", None), "BUS3E": ("B3-1", None),
                 "B4": ("B4-1", None), "B4E": ("B4-1", None), "B41": ("B4-1", None), "BUS4E": ("B4-1", None),
                 "BA": ("BA-1", None), "BA1": ("BA-1", None),
                 "C2": ("SU-9", None), "C2E": ("SU-9", None), "SU9": ("SU-9", None),
                 "C3": ("SU-12", None), "C3E": ("SU-12", None), "SU12": ("SU-12", None),
                 "C4": ("B4-1", "El Green Book no tiene un camión rígido de 4 ejes: el C4 se toma como el B4-1 de la "
                                "T202.01 (decisión del dueño, 30/11/2026)."),
                 "C4E": ("B4-1", "El Green Book no tiene un camión rígido de 4 ejes: el C4 se toma como el B4-1 de la "
                                 "T202.01 (decisión del dueño, 30/11/2026)."),
                 "2S1": ("T2S1", None), "T2S1": ("T2S1", None),
                 "2S2": ("T2S1", "El 2S2 no está en la T202.01: se toma el T2S1."),
                 "T2S2": ("T2S1", "El T2S2 no está en la T202.01: se toma el T2S1."),
                 "2S3": ("T2S1", "El 2S3 no está en la T202.01: se toma el T2S1."),
                 "T2S3": ("T2S1", "El T2S3 no está en la T202.01: se toma el T2S1."),
                 "3S1": ("T3S3", "El 3S1 no está en la T202.01: se toma el T3S3."),
                 "T3S1": ("T3S3", "El T3S1 no está en la T202.01: se toma el T3S3."),
                 "3S2": ("T3S3", "El 3S2 no está en la T202.01: se toma el T3S3."),
                 "T3S2": ("T3S3", "El T3S2 no está en la T202.01: se toma el T3S3."),
                 "3S3": ("T3S3", None), "T3S3": ("T3S3", None),
                 "2T2": ("C2R1", None), "C2R1": ("C2R1", None),
                 "2T3": ("C2R1", "El 2T3 no está en la T202.01: se toma el C2R1."),
                 "3T2": ("C2R1", "El 3T2 no está en la T202.01: se toma el C2R1."),
                 "3T3": ("C2R1", "El 3T3 no está en la T202.01: se toma el C2R1."),
                 "T3S2S2": ("T3S2S2", None), "T3S2S1S2": ("T3S2S1S2", None)}


def clave(texto) -> str:
    """'Station Wagon', 'B-3', '≥3S3', 'camión 2E' → 'STATIONWAGON', 'B3', '3S3', 'CAMION2E'."""
    t = n.normalizar(texto).upper()
    return "".join(c for c in t if c.isalnum())


def _numero(valor):
    if valor is None or isinstance(valor, bool):
        return None
    try:
        v = float(str(valor).replace(",", ".")) if isinstance(valor, str) else float(valor)
    except ValueError:
        return None
    return v if math.isfinite(v) else None


def leer_trafico(valor) -> tuple[dict | None, str | None]:
    """El conteo como {nombre: vehículos/día}. Acepta un objeto o un texto JSON. (None, error) si no vale."""
    import json
    if isinstance(valor, str):
        try:
            valor = json.loads(valor)
        except ValueError:
            return None, "'trafico_por_tipo' no es un JSON válido. Ejemplo: {\"Auto\": 820, \"B2\": 40, \"C2\": 95, \"3S3\": 12}."
    if not isinstance(valor, dict) or not valor:
        return None, "'trafico_por_tipo' debe ser un objeto {tipo: vehículos/día}, por ejemplo {\"Auto\": 820, \"C2\": 95}."
    conteo = {}
    for k, v in valor.items():
        x = _numero(v)
        if x is None or x < 0:
            return None, f"El conteo de '{k}' en 'trafico_por_tipo' debe ser un número ≥ 0 (vehículos/día)."
        conteo[str(k)] = x
    if sum(conteo.values()) <= 0:
        return None, "'trafico_por_tipo' suma 0 vehículos/día: no hay IMDA."
    return conteo, None


_PATRONES = [
    # (expresión sobre la clave, función → clave de EQUIVALENCIAS)
    (r"^(?:CAMION|CAMIONES|C)(\d)E?$", lambda m: f"C{min(int(m.group(1)), 4)}"),
    (r"^(?:BUS|BUSES|OMNIBUS|B)(\d)E?$", lambda m: f"B{min(int(m.group(1)), 4)}"),
    (r"^(?:BUS|BUSES|OMNIBUS)MAYORA?(\d)E?$", lambda m: f"B{min(int(m.group(1)), 4)}"),
    (r"^(?:SEMITRAYLER|SEMITRAILER|SEMIREMOLQUE|TRAYLER|TRAILER|REMOLQUE|T|C)?(\d)([ST])(\d)$",
     lambda m: f"{m.group(1)}{m.group(2)}{min(int(m.group(3)), 3)}"),
    (r"^(?:CAMIONETAS?)?(?:RURAL)?(?:COMBI)$|^CAMIONETAS?RURAL$", lambda m: "RURALCOMBI"),
    (r"^(?:CAMIONETAS?)?PICKUPS?$|^CAMIONETAS$", lambda m: "PICKUP"),
    (r"^AUTOS?$|^AUTOMOVILES$", lambda m: "AUTO"),
    (r"^STATIONWAGONS?$", lambda m: "STATIONWAGON"),
    (r"^PANELES$", lambda m: "PANEL"),
    (r"^MICROS?(?:BUS)?$|^MICROBUSES$", lambda m: "MICRO"),
]


def equivalencia(nombre: str, por_codigo: dict) -> tuple[str | None, str | None]:
    """(código de la T202.01 o del Green Book, aviso) de un tipo del conteo: los nombres del MTC («Camión 2E»,
    «Semi Trayler 2S2», «Camioneta Rural (Combi)», «2S1/2S2»...), los códigos de la tabla tal cual o (None, None).
    Auditoría 1.26.0 (I9): hasta entonces «Camión 2E» no se reconocía y salía un VL como vehículo de diseño."""
    import re
    partes = [x for x in str(nombre).split("/") if x.strip()]
    if len(partes) > 1:
        # «2S1/2S2», «3S1/3S2»: el de mayor L de las dos (normalmente el mismo de la tabla)
        opciones = [equivalencia(x, por_codigo) for x in partes]
        validas = [op for op in opciones if op[0] in por_codigo]
        if not validas:
            return None, None
        return validas[-1]
    k = clave(nombre)
    if k in EQUIVALENCIAS:
        return EQUIVALENCIAS[k]
    codigo = next((c for c in por_codigo if clave(c) == k), None)
    if codigo:
        return codigo, None
    for patron, f in _PATRONES:
        m = re.match(patron, k)
        if m and f(m) in EQUIVALENCIAS:
            return EQUIVALENCIAS[f(m)]
    return None, None


def elegir(conteo: dict, umbral_pct: float, lista: list[dict], l_de) -> tuple[dict | None, dict]:
    """(vehículo elegido o None, explicación). 'lista' son los vehículos de la base más los del Green Book; 'l_de(v)'
    da la L de un vehículo (la de la tabla o, en un articulado, la de sus separaciones), o None. Los tipos que equivalen
    al mismo vehículo se suman antes de comparar con el umbral (Micro y B2 son B2). Si un tipo SIN equivalencia llega
    al umbral, no se elige: hay que preguntar (podría ser el vehículo de diseño)."""
    por_codigo = {v["codigo"]: v for v in lista}
    imda = sum(conteo.values())
    umbral = imda * umbral_pct / 100.0
    filas, sin_equivalencia, avisos = [], [], []
    suma = {}
    for nombre, cantidad in conteo.items():
        codigo, aviso = equivalencia(nombre, por_codigo)
        if codigo is None or codigo not in por_codigo:
            sin_equivalencia.append((nombre, cantidad))
            continue
        suma[codigo] = suma.get(codigo, 0.0) + cantidad
        filas.append({"tipo": nombre, "vehiculos_dia": n._limpio(cantidad), "porcentaje": round(100.0 * cantidad / imda, 2),
                      "equivale_a": codigo, "_aviso": aviso})
    for f in filas:
        v = por_codigo[f["equivale_a"]]
        l_m = l_de(v)
        total = suma[f["equivale_a"]]
        f["vehiculos_dia_equivalente"] = n._limpio(total)
        f["llega_al_umbral"] = total >= umbral - 1e-9 and total > 0
        f["l_m"] = None if l_m is None else round(l_m, 2)
        f["fuente"] = v.get("ref") or "T202.01"
        aviso = f.pop("_aviso")
        if aviso and f["llega_al_umbral"] and aviso not in avisos:
            avisos.append(aviso)
    explicacion = {"imda": n._limpio(imda), "umbral_pct": n._limpio(umbral_pct), "umbral_vehiculos_dia": round(umbral, 2),
                   "criterio": CRITERIO, "tipos": filas, "avisos": avisos}
    if sin_equivalencia:
        explicacion["sin_equivalencia"] = [{"tipo": t, "vehiculos_dia": n._limpio(c)} for t, c in sin_equivalencia]
    pesados = [t for t, c in sin_equivalencia if c >= umbral - 1e-9 and c > 0]
    if pesados:
        explicacion["motivo"] = (f"{', '.join(pesados)} llega(n) al {n._limpio(umbral_pct)} % del IMDA y no tiene(n) "
                                 "equivalencia en la T202.01 ni en el Green Book: podría ser el vehículo de diseño. Dime a "
                                 "qué tipo equivale (por ejemplo C3 o 3S3) o da 'vehiculo_diseno'.")
        return None, explicacion
    if sin_equivalencia:
        avisos.append("Sin equivalencia (no llegan al umbral, no cuentan): " + ", ".join(t for t, _ in sin_equivalencia)
                      + ".")
    candidatos = [f for f in filas if f["llega_al_umbral"] and f["l_m"] is not None]
    if not candidatos:
        explicacion["motivo"] = "Ningún tipo con equivalencia llega al umbral."
        return None, explicacion
    mejor = max(candidatos, key=lambda f: (f["l_m"], por_codigo[f["equivale_a"]].get("largo_total_m") or 0))
    elegido = por_codigo[mejor["equivale_a"]]
    explicacion["elegido"] = mejor["equivale_a"]
    explicacion["motivo"] = (f"De los tipos que llegan al {n._limpio(umbral_pct)} % del IMDA ({round(umbral, 2)} veh/día de "
                             f"{n._limpio(imda)}), el de mayor L es {mejor['tipo']} → {mejor['equivale_a']} "
                             f"(L = {mejor['l_m']} m, {mejor['fuente']}).")
    if elegido.get("fuera_de_la_dg"):
        explicacion["avisos"].append(f"{elegido['codigo']} no es de la DG-2018: sale del Green Book ({REF_GREEN_BOOK}), "
                                     "porque la T202.01 no tiene camiones rígidos C2/C3 (decisión del dueño, 30/11/2026).")
    if elegido["codigo"] == "VL":
        explicacion["avisos"].append("Sale un vehículo ligero (VL) como vehículo de diseño: solo los ligeros llegan al "
                                     "umbral. La DG-2018 (202.01) dice que «el vehículo de diseño normal será el vehículo "
                                     "comercial rígido»: confírmalo con el usuario o baja 'umbral_pct'.")
    return elegido, explicacion
