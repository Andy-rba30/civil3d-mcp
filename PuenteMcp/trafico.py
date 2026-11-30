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
C2 y C3 no están en la T202.01: se toman con la envolvente del RNV (DG-2018, 202.03: «las dimensiones máximas de los
vehículos a emplear en la definición geométrica son las establecidas en el RNV»): L = longitud máxima − voladizo trasero
máximo (3,50 m), C2 = 12,30 − 3,50 = 8,80 m y C3 = 13,20 − 3,50 = 9,70 m; el C4, como el B4-1 de la T202.01 (10,95 m),
más exigente; el SU-9 y el SU-12 del Green Book quedan solo si se piden por su nombre; «Bus ≥3E» → B4-1; la combi (M2)
→ VL por sus dimensiones; el T3S3 de un conteo → T2S1 (decisiones del dueño del 30/11/2026). Los
semirremolques y remolques que no están en la T202.01 se toman como el más exigente de la tabla en su grupo del RNV
(D.S. 058-2003-MTC, Anexo IV): todo semirremolque → T2S1 y todo camión con remolque → C2R1, con aviso; las separaciones
de ejes reales del usuario (separaciones_por_tipo) mandan (decisión del dueño del 30/11/2026).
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

AVISO_SEMIRREMOLQUE = ("El {} no está en la T202.01: se toma el semirremolque más exigente de la tabla, el T2S1 "
                       "(L 13,87 m). El RNV (Anexo IV) solo da su longitud máxima, {} m, no sus ejes: con sus "
                       "separaciones reales, pásalas en 'separaciones_por_tipo'.")
# el 3S3 del conteo SÍ está en la T202.01 (el T3S3, L 13,07 m): se toma el T2S1 por decisión del dueño (auditoría 3, I1)
AVISO_3S3 = ("El {} del conteo es el T3S3 de la T202.01 (L 13,07 m); por decisión del dueño (30/11/2026) todo semirremolque "
             "del conteo se toma como el más exigente de la tabla, el T2S1 (L 13,87 m). El RNV admite el T3S3 hasta 22,00 m.")
AVISO_REMOLQUE = ("El {} no está en la T202.01: se toma el camión con remolque de la tabla, el C2R1 (L 13,09 m). El RNV "
                  "(Anexo IV) solo da su longitud máxima, 23,00 m, no sus ejes: con sus separaciones reales, pásalas en "
                  "'separaciones_por_tipo'.")
REF_RNV = "RNV (D.S. 058-2003-MTC), Anexo IV, numeral 1, modificado por el D.S. 019-2018-MTC"
# El grupo del RNV y su longitud máxima (Anexo IV), por la clave de equivalencia
def grupo_rnv(clave_eq: str) -> dict | None:
    import re as _re
    fijos = {"MICRO": ("Bus M2 (más de 8 asientos y hasta 5 t)", None), "B2": ("Bus B2", "14.00"),
             "B3": ("Bus B3-1", "14.00 convencional / 15.00 integral"), "B4": ("Bus B4-1", "15.00"),
             "BA": ("Bus articulado BA-1", "18.30"), "C2": ("Camión rígido C2", "12.30"),
             "C3": ("Camión rígido C3", "13.20"), "C4": ("Camión rígido C4", "13.20"),
             "T3S2S2": ("Combinación T3S2S2", "23.00"), "T3S2S1S2": ("Combinación T3S2S1S2", "23.00")}
    k = {"B2E": "B2", "BUS2E": "B2", "B3E": "B3", "B31": "B3", "BUS3E": "B3", "B4E": "B4", "B41": "B4", "BUS4E": "B4",
         "BA1": "BA", "C2E": "C2", "SU9": "C2", "C3E": "C3", "SU12": "C3", "C4E": "C4", "BUS3OMAS": "B4",
         "CAMION3OMAS": "C4"}.get(clave_eq, clave_eq)
    if k in fijos:
        g, largo = fijos[k]
        return {"grupo": g, "longitud_max_m": largo, "referencia": REF_RNV}
    m = _re.match(r"^T?(\d)([ST])(\d)$", k)
    if m and m.group(2) == "S":
        return {"grupo": "Tractor con semirremolque", "longitud_max_m": "22.00" if k in ("3S3", "T3S3") else "20.50",
                "referencia": REF_RNV}
    m = _re.match(r"^(\d)T(\d)$|^C(\d)R(\d)$", k)
    if m:
        return {"grupo": "Camión con remolque", "longitud_max_m": "23.00", "referencia": REF_RNV}
    return None


# El C2 más largo que permite el RNV: 12,30 m de longitud y un voladizo trasero de la categoría N de, como mucho, el 60 %
# de la distancia entre ejes y nunca más de 3,50 m (Anexo IV, numeral 6.4). Como L = longitud − voladizo trasero, un C2
# de 12,30 m tiene L ≥ 12,30 − 3,50 = 8,80 m, sea cual sea su vuelo delantero (auditoría 2, N7: la 1.26.0 decía 8,14 m
# porque olvidaba el tope de 3,50 m).
LARGO_C2_RNV_M = 12.30
VOLADIZO_MAX_N_M = 3.50
L_C2_RNV_M = round(LARGO_C2_RNV_M - VOLADIZO_MAX_N_M, 2)
AVISO_C2 = (f"El SU-9 del Green Book (L 7,32 m) es más corto que un C2 del RNV (12,30 m con voladizo trasero ≤ 3,50 m: "
            f"L ≥ {n._limpio(L_C2_RNV_M)} m). Para el C2 del conteo se usa la envolvente del RNV salvo que des su L en "
            "'separaciones_por_tipo'.")
# Los camiones rígidos del conteo con la envolvente del RNV: L = longitud máxima − voladizo trasero máximo (3,50 m)
REF_RNV_RIGIDOS = ("RNV (D.S. 058-2003-MTC), Anexo IV: longitud máxima (numeral 1, modificado por el D.S. 019-2018-MTC) y "
                   "voladizo trasero de la categoría N ≤ 60 % de la distancia entre ejes y ≤ 3,50 m (numeral 6.4); L = "
                   "longitud − 3,50 m: la L MÍNIMA de un camión de longitud máxima, con el voladizo máximo (DG-2018, "
                   "202.03: las dimensiones máximas del RNV)")
AVISO_RIGIDO_RNV = ("La L del {} ({} m) es la mínima de un camión de la longitud máxima del RNV, con el voladizo trasero "
                    "máximo (3,50 m): un {} igual de largo con menos voladizo tiene más L y pide más sobreancho. Si los hay "
                    "en la vía, da su L en 'separaciones_por_tipo'.")
VEHICULOS_RNV = [
    {"codigo": "C2", "tipo_vehiculo": "Camión rígido de dos ejes (C2): L mínima de un C2 de longitud máxima del RNV",
     "largo_total_m": 12.30,
     "vuelo_trasero_m": VOLADIZO_MAX_N_M, "separacion_ejes_json": None, "n_separaciones": 1,
     "l_m": round(12.30 - VOLADIZO_MAX_N_M, 2), "ref": REF_RNV_RIGIDOS, "fuera_de_la_dg": True},
    {"codigo": "C3", "tipo_vehiculo": "Camión rígido de tres ejes (C3): L mínima de un C3 de longitud máxima del RNV",
     "largo_total_m": 13.20,
     "vuelo_trasero_m": VOLADIZO_MAX_N_M, "separacion_ejes_json": None, "n_separaciones": 1,
     "l_m": round(13.20 - VOLADIZO_MAX_N_M, 2), "ref": REF_RNV_RIGIDOS, "fuera_de_la_dg": True},
]
AVISO_C4 = ("El C4 se toma como el B4-1 de la T202.01 (L 10,95 m), más exigente que la envolvente del RNV para un camión de "
            "13,20 m (L 9,70 m) (decisión del dueño, 30/11/2026).")
AVISO_T3S3 = ("El RNV admite el T3S3 hasta 22,00 m desde el D.S. 019-2018-MTC (la T202.01 dice 20,50 m): se usan las "
              "separaciones de la T202.01, porque el RNV no da otras.")

# Nombre del conteo (normalizado: sin tildes, mayúsculas ni separadores) → (código, aviso de equivalencia o None).
_LIGEROS = ("AUTO", "AUTOMOVIL", "STATIONWAGON", "SW", "PICKUP", "CAMIONETA", "CAMIONETAPICKUP", "PANEL", "VL", "LIGERO",
            "LIGEROS")
# La combi es categoría M2 (pesado para el tráfico, 202.01), pero por sus dimensiones (unos 5,4 m) cabe en el vehículo
# ligero de la DG-2018 (5,80 × 2,10 m, 202.02): VL con aviso (decisión del dueño, 30/11/2026). El micro (7 m o más) no.
AVISO_COMBI = ("La combi es categoría M2 del RNV (vehículo pesado para el tráfico, DG-2018 202.01), pero por sus "
               "dimensiones cabe en el vehículo ligero de la DG-2018 (5,80 × 2,10 m, 202.02): se toma como VL.")
# «Bus ≥3E»: la columna del conteo junta buses de 3 y 4 ejes: el más exigente de la T202.01, el B4-1 (decisión del dueño)
AVISO_BUS_3_O_MAS = ("La columna «Bus ≥3E» junta buses de 3 y 4 ejes: se toma el más exigente de la T202.01, el B4-1 "
                     "(L 10,95 m; el RNV lo admite hasta 15,00 m).")
EQUIVALENCIAS = {**{k: ("VL", None) for k in _LIGEROS},
                 "RURALCOMBI": ("VL", AVISO_COMBI), "COMBI": ("VL", AVISO_COMBI),
                 "BUS3OMAS": ("B4-1", AVISO_BUS_3_O_MAS),
                 "CAMION3OMAS": ("B4-1", "La columna «Camión ≥3E» junta camiones de 3 y 4 ejes: se toma el más exigente, "
                                         "el del C4 (B4-1 de la T202.01, L 10,95 m)."),
                 "MICRO": ("B2", "El micro no está en la T202.01: se toma el ómnibus más pequeño de la tabla (B2)."),
                 "B2": ("B2", None), "B2E": ("B2", None), "BUS2E": ("B2", None),
                 "B3": ("B3-1", None), "B3E": ("B3-1", None), "B31": ("B3-1", None), "BUS3E": ("B3-1", None),
                 "B4": ("B4-1", None), "B4E": ("B4-1", None), "B41": ("B4-1", None), "BUS4E": ("B4-1", None),
                 "BA": ("BA-1", None), "BA1": ("BA-1", None),
                 # C2 y C3: la envolvente del RNV (decisión del dueño, 30/11/2026; DG-2018 202.03: «las dimensiones
                 # máximas de los vehículos a emplear en la definición geométrica son las establecidas en el RNV»)
                 "C2": ("C2", None), "C2E": ("C2", None), "SU9": ("SU-9", None),
                 "C3": ("C3", None), "C3E": ("C3", None), "SU12": ("SU-12", None),
                 "C4": ("B4-1", AVISO_C4), "C4E": ("B4-1", AVISO_C4),
                 "2S1": ("T2S1", None), "T2S1": ("T2S1", None),
                 # 1.26.0 (decisión del dueño, 30/11/2026): un semirremolque del conteo que no está en la T202.01 se
                 # toma como el semirremolque MÁS EXIGENTE de la tabla, el T2S1 (L 13,87 m), porque el RNV (Anexo IV)
                 # solo da la envolvente del grupo (20,50 m; el T3S3, 22,00 m desde el D.S. 019-2018-MTC) y no sus ejes
                 **{k: ("T2S1", AVISO_SEMIRREMOLQUE.format(k, "20,50")) for k in ("2S2", "T2S2", "2S3", "T2S3", "3S1", "T3S1",
                                                                                   "3S2", "T3S2")},
                 "3S3": ("T2S1", AVISO_3S3.format("3S3")),
                 # en un CONTEO el T3S3 es un semirremolque más (decisión del dueño, 30/11/2026): T2S1 y se suma con
                 # el 3S3; elegido a propósito como 'vehiculo_diseno', se respeta el T3S3 de la tabla
                 "T3S3": ("T2S1", AVISO_3S3.format("T3S3")),
                 "2T2": ("C2R1", None), "C2R1": ("C2R1", None),
                 "2T3": ("C2R1", AVISO_REMOLQUE.format("2T3")),
                 "3T2": ("C2R1", AVISO_REMOLQUE.format("3T2")),
                 "3T3": ("C2R1", AVISO_REMOLQUE.format("3T3")),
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


def equivalencia(nombre: str, por_codigo: dict, l_de=None) -> tuple[str | None, str | None]:
    """(código de la T202.01 o del Green Book, aviso) de un tipo del conteo: los nombres del MTC («Camión 2E»,
    «Semi Trayler 2S2», «Camioneta Rural (Combi)», «2S1/2S2»...), los códigos de la tabla tal cual o (None, None).
    Auditoría 1.26.0 (I9): hasta entonces «Camión 2E» no se reconocía y salía un VL como vehículo de diseño."""
    import re
    partes = [x for x in str(nombre).split("/") if x.strip()]
    if len(partes) > 1:
        # «2S1/2S2», «3S1/3S2»: el de mayor L de las dos (normalmente el mismo de la tabla)
        opciones = [equivalencia(x, por_codigo, l_de) for x in partes]
        validas = [op for op in opciones if op[0] in por_codigo]
        if not validas:
            return None, None
        if l_de is None:
            return validas[-1]
        return max(validas, key=lambda op: l_de(por_codigo[op[0]]) or 0.0)
    k = clave_equivalencia(nombre, por_codigo)
    if k is None:
        return None, None
    if k in EQUIVALENCIAS:
        return EQUIVALENCIAS[k]
    return next((c for c in por_codigo if clave(c) == k), None), None


def clave_equivalencia(nombre: str, por_codigo: dict) -> str | None:
    """La clave de EQUIVALENCIAS (o el código de la tabla) de un nombre simple del conteo, o None."""
    import re
    # «Bus ≥3E», «Bus >= 3E», «Bus 3E o más»: clave() quita el «≥» y se leía como «Bus 3E» (auditoría 2, N9); y las
    # demás formas de escribir «≥» (=>, ≧, ⩾) y los camiones «Camión ≥3E» (auditoría 3, M1)
    texto = str(nombre).upper()
    for otra in ("=>", ">=", "≧", "⩾", "≥ "):
        texto = texto.replace(otra, "≥")
    texto = n.normalizar(texto).upper()
    mas = r"(≥|>|MAS\s*DE|MAYOR\s*A?)\s*3\s*E|3\s*E\s*(O\s*MAS|\+|A\s*MAS)"
    if re.search(r"(BUS|OMNIBUS|\bB)\s*(" + mas + ")", texto):
        return "BUS3OMAS"
    if re.search(r"(CAMION|\bC)\s*(" + mas + ")", texto):
        return "CAMION3OMAS"
    k = clave(nombre)
    if k in EQUIVALENCIAS:
        return k
    if any(clave(c) == k for c in por_codigo):
        return k
    for patron, f in _PATRONES:
        m = re.match(patron, k)
        if m and f(m) in EQUIVALENCIAS:
            return f(m)
    return None


def leer_separaciones(valor) -> tuple[dict | None, str | None]:
    """'separaciones_por_tipo': {tipo del conteo: [separaciones de ejes en m] (dos o más: L = √Σ s², el criterio de
    AASHTO de P6) o un número (la L del rígido, del frente al eje trasero)} → ({clave del tipo: L}, error)."""
    import json
    if valor is None:
        return {}, None
    if isinstance(valor, str):
        try:
            valor = json.loads(valor)
        except ValueError:
            return None, "'separaciones_por_tipo' no es un JSON válido. Ejemplo: {\"3S2\": [5.6, 12.1], \"C2\": 8.1}."
    if not isinstance(valor, dict) or not valor:
        return None, "'separaciones_por_tipo' debe ser un objeto {tipo: [separaciones en m] o L en m}."
    salida = {}
    for tipo, v in valor.items():
        if isinstance(v, (list, tuple)):
            nums = [_numero(x) for x in v]
            if len(nums) < 1 or any(x is None or x <= 0 for x in nums):
                return None, f"Las separaciones de '{tipo}' deben ser números > 0 (m)."
            l_m = math.sqrt(sum(x * x for x in nums)) if len(nums) > 1 else nums[0]
            texto = (f"√({' + '.join(str(n._limpio(x)) + '²' for x in nums)}) = {round(l_m, 2)} m" if len(nums) > 1
                     else f"{n._limpio(l_m)} m")
        else:
            l_m = _numero(v)
            if l_m is None or l_m <= 0:
                return None, f"La L de '{tipo}' en 'separaciones_por_tipo' debe ser un número > 0 (m)."
            texto = f"{n._limpio(l_m)} m"
        salida[clave(tipo)] = {"l_m": l_m, "texto": texto, "tipo": str(tipo),
                               "lista": isinstance(v, (list, tuple)), "n": len(v) if isinstance(v, (list, tuple)) else 0}
    return salida, None


def _separaciones_del_tipo(separaciones: dict | None, tipo: str, por_codigo: dict) -> dict | None:
    """Las del usuario para este tipo: por su nombre del conteo o por su código («3S2» vale para «Semi Trayler 3S2»;
    auditoría 2, N11)."""
    if not separaciones:
        return None
    if clave(tipo) in separaciones:
        return separaciones[clave(tipo)]
    partes = [x for x in str(tipo).split("/") if x.strip()]
    k = clave_equivalencia(partes[-1], por_codigo) if partes else None
    if k and k in separaciones:
        return separaciones[k]
    # también por el código del vehículo al que equivale («B4-1» o «B4» para «Bus ≥3E»; auditoría 3, M9)
    destino = EQUIVALENCIAS.get(k, (k, None))[0] if k else None
    for clave_s in (clave(destino or ""), {"B41": "B4", "B31": "B3", "BA1": "BA"}.get(clave(destino or ""), "")):
        if clave_s and clave_s in separaciones:
            return separaciones[clave_s]
    return None


def elegir(conteo: dict, umbral_pct: float, lista: list[dict], l_de, separaciones: dict | None = None
           ) -> tuple[dict | None, dict]:
    """(vehículo elegido o None, explicación). 'lista' son los vehículos de la base más los del Green Book; 'l_de(v)'
    da la L de un vehículo (la de la tabla o, en un articulado, la de sus separaciones), o None. Los tipos que equivalen
    al mismo vehículo se suman antes de comparar con el umbral (Micro y B2 son B2). Si un tipo SIN equivalencia llega
    al umbral, no se elige: hay que preguntar (podría ser el vehículo de diseño)."""
    por_codigo = {v["codigo"]: v for v in lista}
    imda = sum(conteo.values())
    umbral = imda * umbral_pct / 100.0
    filas, sin_equivalencia, avisos = [], [], []
    errores_sep = []
    suma = {}
    usadas = set()
    for t in conteo:
        usadas.add(clave(t))
        partes = [x for x in str(t).split("/") if x.strip()]
        k = clave_equivalencia(partes[-1], por_codigo) if partes else None
        if k:
            usadas.add(k)
            destino = clave(EQUIVALENCIAS.get(k, (k, None))[0] or "")
            usadas.update({destino, {"B41": "B4", "B31": "B3", "BA1": "BA"}.get(destino, destino)})
    sobran = [v["tipo"] for k, v in (separaciones or {}).items() if k not in usadas]
    for nombre, cantidad in conteo.items():
        codigo, aviso = equivalencia(nombre, por_codigo, l_de)
        if codigo is None or codigo not in por_codigo:
            sin_equivalencia.append((nombre, cantidad))
            continue
        suma[codigo] = suma.get(codigo, 0.0) + cantidad
        partes = [x for x in str(nombre).split("/") if x.strip()]
        rnv = grupo_rnv(clave_equivalencia(partes[-1], por_codigo) or "")
        filas.append({"tipo": nombre, "vehiculos_dia": n._limpio(cantidad), "porcentaje": round(100.0 * cantidad / imda, 2),
                      "equivale_a": codigo, "rnv": rnv, "_aviso": aviso})
    for f in filas:
        v = por_codigo[f["equivale_a"]]
        l_m = l_de(v)
        total = suma[f["equivale_a"]]
        f["vehiculos_dia_equivalente"] = n._limpio(total)
        f["llega_al_umbral"] = total >= umbral - 1e-9 and total > 0
        f["l_m"] = None if l_m is None else round(l_m, 2)
        f["fuente"] = v.get("ref") or "T202.01"
        propia = _separaciones_del_tipo(separaciones, f["tipo"], por_codigo)
        if propia:
            # las separaciones reales del usuario mandan sobre la equivalencia (1.26.0). En un rígido (una sola separación
            # en la tabla) la L es del frente al eje trasero: una lista de separaciones no vale (√Σ s² daría de menos;
            # auditoría 2, N8); en un articulado, las distancias entre grupos de ejes y del pivote al grupo trasero
            rigido = (v.get("n_separaciones") or 1) <= 1
            if rigido and propia["lista"]:
                errores_sep.append(f"'{f['tipo']}' equivale a un vehículo rígido ({f['equivale_a']}): en "
                                   "'separaciones_por_tipo' da su L en m (del parachoques delantero al eje trasero), no "
                                   "una lista de separaciones.")
                continue
            if not rigido and propia["lista"] and propia["n"] < 2:
                errores_sep.append(f"'{f['tipo']}' es articulado: da sus separaciones entre grupos de ejes y del pivote "
                                   "al grupo trasero (dos o más), o su L en m.")
                continue
            if f["l_m"] is not None and propia["l_m"] < f["l_m"] - 1e-9:
                avisos.append(f"La L que diste para '{f['tipo']}' ({propia['texto']}) es menor que la de su equivalencia "
                              f"{f['equivale_a']} ({f['l_m']} m): da menos sobreancho. Compruébala.")
            f["l_m"] = round(propia["l_m"], 4)
            f["l_usuario"] = True
            f["fuente"] = f"separaciones_por_tipo del usuario: {propia['texto']}"
        aviso = f.pop("_aviso")
        if aviso and f["llega_al_umbral"] and aviso not in avisos:
            avisos.append(aviso)
    if sobran:
        avisos.append("'separaciones_por_tipo' trae tipos que no están en el conteo (no se usan): " + ", ".join(sobran) + ".")
    explicacion = {"imda": n._limpio(imda), "umbral_pct": n._limpio(umbral_pct), "umbral_vehiculos_dia": round(umbral, 2),
                   "criterio": CRITERIO, "tipos": filas, "avisos": avisos}
    if errores_sep:
        explicacion["error_separaciones"] = " ".join(errores_sep)
        explicacion["motivo"] = explicacion["error_separaciones"]
        return None, explicacion
    if sin_equivalencia:
        explicacion["sin_equivalencia"] = [{"tipo": t, "vehiculos_dia": n._limpio(c)} for t, c in sin_equivalencia]
    pesados = [t for t, c in sin_equivalencia if c >= umbral - 1e-9 and c > 0]
    if pesados:
        explicacion["motivo"] = (f"{', '.join(pesados)} llega(n) al {n._limpio(umbral_pct)} % del IMDA y no tiene(n) "
                                 "equivalencia en la T202.01, el RNV ni el Green Book: podría ser el vehículo de diseño. Dime a "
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
    explicacion["tipo_elegido"] = mejor["tipo"]
    if mejor.get("l_usuario"):
        explicacion["l_usuario_m"] = mejor["l_m"]
        explicacion["l_usuario_origen"] = mejor["fuente"]
    if any(f["equivale_a"] == "SU-9" and f["llega_al_umbral"] and not f.get("l_usuario") for f in filas):
        explicacion["avisos"].append(AVISO_C2)
    for codigo in ("C2", "C3"):
        if any(f["equivale_a"] == codigo and f["llega_al_umbral"] and not f.get("l_usuario") for f in filas):
            explicacion["avisos"].append(AVISO_RIGIDO_RNV.format(codigo, n._limpio(por_codigo[codigo]["l_m"]), codigo))
    explicacion["motivo"] = (f"De los tipos que llegan al {n._limpio(umbral_pct)} % del IMDA ({round(umbral, 2)} veh/día de "
                             f"{n._limpio(imda)}), el de mayor L es {mejor['tipo']} → {mejor['equivale_a']} "
                             f"(L = {mejor['l_m']} m, {mejor['fuente']}).")
    if elegido.get("fuera_de_la_dg"):
        explicacion["avisos"].append(f"{elegido['codigo']} no está en la T202.01 de la DG-2018 (no tiene camiones rígidos "
                                     f"C2/C3): su L sale de {elegido.get('ref')}.")
    if elegido["codigo"] == "VL":
        explicacion["avisos"].append("Sale un vehículo ligero (VL) como vehículo de diseño: solo los ligeros llegan al "
                                     "umbral. La DG-2018 (202.01) dice que «el vehículo de diseño normal será el vehículo "
                                     "comercial rígido»: confírmalo con el usuario o baja 'umbral_pct'.")
    return elegido, explicacion
