# -*- coding: utf-8 -*-
"""1.26.0: optimización de la rasante de un eje (optimizar_geometria, modo 'rasante'). Pura lógica, sin Civil 3D.

Dos etapas:
1. Búsqueda global por PROGRAMACIÓN DINÁMICA sobre una malla de progresivas (cada 'paso') y cotas (cada dz): el estado
   es (cota, pendiente de llegada) y de una estación a la siguiente la pendiente solo puede cambiar lo que permite la K
   de visibilidad de parada (convexa al bajar la pendiente, cóncava al subirla: ΔA por paso = paso / K), sin pasar de la
   pendiente máxima. Cada paso suma el movimiento de tierras del tramo y un pequeño costo por cambio de pendiente (para
   que salgan pocos PVI). Es exacta en la malla salvo por el «haz» (se guardan los mejores estados de cada estación).
   El balance |corte − relleno| no es aditivo: se prueban tres pesos de corte y relleno (λ) y se elige por el costo total.
2. Afinado LOCAL por EVOLUCIÓN DIFERENCIAL de las cotas y progresivas de los PVI que salen de la etapa 1, con la rasante
   exacta (parábolas simétricas de longitud K × A) y el costo total (con el balance).

Cada etapa se corre dos veces: con la norma DURA (la alternativa «cumple») y con la norma BLANDA (cada incumplimiento
cuesta peso_incumplimiento × el costo de la que cumple, y se permiten la pendiente excepcional y hasta la mitad de la K).
"""
import math
import random
import time

import norma as n
import optimizacion as o

COSTO_CAMBIO_PENDIENTE = 0.002   # por cambio de pendiente en el DP, en fracción del movimiento medio por estación
DZ_MAXIMO = 0.10                 # m: resolución de cotas de la malla
DZ_MINIMO = 0.02
FACTOR_K_BLANDA = 0.5            # con la norma blanda, la búsqueda admite hasta la mitad de la K


# ---------------------------------------------------------------------------------------------- controles
def leer_controles(controles, s0: float, s1: float, terreno_inicio: float, terreno_fin: float,
                   cota_inicio=None, cota_fin=None) -> list[dict]:
    """[{pk, cota_min, cota_max}] con el inicio y el final. Sin cota_inicio/cota_fin, la rasante empieza y termina en el
    terreno (±0,5 m). Cada control: {pk, cota, tolerancia} o {pk, cota_min, cota_max} (por ejemplo, gálibo bajo un
    puente o cota mínima sobre un río)."""
    import json
    lista = []
    ci = o.numero(cota_inicio, "cota_inicio")
    cf = o.numero(cota_fin, "cota_fin")
    lista.append({"pk": s0, "cota_min": (ci if ci is not None else terreno_inicio - 0.5),
                  "cota_max": (ci if ci is not None else terreno_inicio + 0.5), "origen": "inicio"})
    lista.append({"pk": s1, "cota_min": (cf if cf is not None else terreno_fin - 0.5),
                  "cota_max": (cf if cf is not None else terreno_fin + 0.5), "origen": "final"})
    if controles is None:
        return lista
    if isinstance(controles, str):
        try:
            controles = json.loads(controles)
        except ValueError:
            raise o.ErrorOptimizacion("'controles' no es un JSON válido. Ejemplo: [{\"pk\": 420, \"cota_min\": 101.5}].")
    if not isinstance(controles, list):
        raise o.ErrorOptimizacion("'controles' debe ser una lista de {pk, cota, tolerancia} o {pk, cota_min, cota_max}.")
    for i, c in enumerate(controles, 1):
        if not isinstance(c, dict) or c.get("pk") is None:
            raise o.ErrorOptimizacion(f"El control {i} debe tener 'pk'.")
        pk = o.numero(c.get("pk"), f"pk del control {i}")
        if pk < s0 - 1e-6 or pk > s1 + 1e-6:
            raise o.ErrorOptimizacion(f"El control {i} (pk {n._limpio(pk)}) queda fuera del eje ({n._limpio(s0)}-{n._limpio(s1)}).")
        if c.get("cota") is not None:
            z = o.numero(c.get("cota"), f"cota del control {i}")
            t = o.numero(c.get("tolerancia"), f"tolerancia del control {i}", 0.0) or 0.0
            cmin, cmax = z - t, z + t
        else:
            cmin = o.numero(c.get("cota_min"), f"cota_min del control {i}")
            cmax = o.numero(c.get("cota_max"), f"cota_max del control {i}")
            if cmin is None and cmax is None:
                raise o.ErrorOptimizacion(f"El control {i} necesita 'cota' (con 'tolerancia') o 'cota_min'/'cota_max'.")
            cmin = -math.inf if cmin is None else cmin
            cmax = math.inf if cmax is None else cmax
        if cmax < cmin:
            raise o.ErrorOptimizacion(f"El control {i}: cota_max menor que cota_min.")
        lista.append({"pk": pk, "cota_min": cmin, "cota_max": cmax, "origen": f"control {i}"})
    return lista


# ---------------------------------------------------------------------------------------------- etapa 1: DP
def malla_dp(paso: float, lim: dict) -> tuple[float, float]:
    """(Δ, dz) para que la K más exigente deje cambiar la pendiente al menos un nivel por estación."""
    kmax = max(lim["k_convexa"], lim["k_concava"])
    delta = paso
    dz = min(DZ_MAXIMO, delta * delta / (100.0 * kmax))
    if dz < DZ_MINIMO:
        delta = math.sqrt(100.0 * kmax * DZ_MINIMO)
        dz = DZ_MINIMO
    return delta, dz


def programacion_dinamica(s: list, zt: list, lim: dict, op: dict, controles: list, modo: str, unidad: float,
                          lam: float, limite_s: float) -> list[float] | None:
    """Cotas de la rasante en las estaciones 's' (equiespaciadas). None si ningún camino respeta los controles. Con la
    norma dura, primero con las cotas que llegan a los controles con la pendiente máxima; si así no hay camino, con la
    excepcional (la verificación lo marcará)."""
    if modo == "dura":
        z = _programacion_dinamica(s, zt, lim, op, controles, modo, unidad, lam, limite_s, lim["pendiente_max"])
        if z is not None:
            return z
    return _programacion_dinamica(s, zt, lim, op, controles, modo, unidad, lam, limite_s, None)


def _programacion_dinamica(s: list, zt: list, lim: dict, op: dict, controles: list, modo: str, unidad: float,
                           lam: float, limite_s: float, pendiente_banda: float | None) -> list[float] | None:
    N = len(s)
    delta = s[1] - s[0]
    _, dz = malla_dp(delta, lim)
    paso_g = dz / delta                                  # pendiente de un nivel
    blanda = modo == "blanda"
    pmax = lim["pendiente_exc" if blanda else "pendiente_max"]
    tope = lim["pendiente_exc"] + (0.02 if blanda else 0.0)
    gmax = int(math.floor(tope / paso_g + 1e-9))
    g_lim = int(math.floor(lim["pendiente_max"] / paso_g + 1e-9))
    fk = FACTOR_K_BLANDA if blanda else 1.0
    sube_dura = max(1, int(math.floor(delta * delta / (100.0 * lim["k_concava"] * dz) + 1e-9)))
    baja_dura = max(1, int(math.floor(delta * delta / (100.0 * lim["k_convexa"] * dz) + 1e-9)))
    sube = max(1, int(math.floor(delta * delta / (100.0 * lim["k_concava"] * fk * dz) + 1e-9)))
    baja = max(1, int(math.floor(delta * delta / (100.0 * lim["k_convexa"] * fk * dz) + 1e-9)))
    cc, cr = op["costo_corte"] * (1 + lam), op["costo_relleno"] * (1 - lam)
    H = op["altura_max_m"]
    # costo de un cambio de pendiente: proporcional al movimiento «típico» de una estación
    tipico = op["ancho_plataforma"] * 1.0 * delta
    c_cambio = COSTO_CAMBIO_PENDIENTE * tipico * 50
    # controles en la estación más cercana
    banda = [(-math.inf, math.inf)] * N
    for c in controles:
        i = min(range(N), key=lambda k: abs(s[k] - c["pk"]))
        lo, hi = banda[i]
        banda[i] = (max(lo, c["cota_min"]), min(hi, c["cota_max"]))
    inicio = time.perf_counter()
    # Cotas posibles en cada estación: las de la altura máxima y los controles, y además las que todavía pueden llegar a
    # cada control sin pasar de la pendiente tope (pasada hacia delante y hacia atrás). Sin esto, el haz podía quedarse
    # solo con estados baratos que ya no llegan a la cota final y la búsqueda no encontraba rasante (eje de 3 km).
    pb = tope if pendiente_banda is None else pendiente_banda
    banda = [(max(zt[i] - H, banda[i][0]), min(zt[i] + H, banda[i][1])) for i in range(N)]
    for i in range(1, N):
        d = s[i] - s[i - 1]
        banda[i] = (max(banda[i][0], banda[i - 1][0] - pb * d), min(banda[i][1], banda[i - 1][1] + pb * d))
    for i in range(N - 2, -1, -1):
        d = s[i + 1] - s[i]
        banda[i] = (max(banda[i][0], banda[i + 1][0] - pb * d), min(banda[i][1], banda[i + 1][1] + pb * d))

    def rango(i):
        lo, hi = banda[i]
        if hi < lo:
            return None
        a, b = int(math.ceil(lo / dz - 1e-9)), int(math.floor(hi / dz + 1e-9))
        return (a, b) if a <= b else None

    def area_i(i, zk):
        h = zk * dz - zt[i]
        a = o.area(h, op)
        return a

    r0 = rango(0)
    if r0 is None:
        return None
    # en la estación 0 no hay pendiente de llegada: un solo estado por cota (la primera pendiente es libre)
    estados = {(zk, 0): 0.0 for zk in range(r0[0], r0[1] + 1)}
    atras = [dict() for _ in range(N)]
    for i in range(N - 1):
        if time.perf_counter() - inicio > limite_s:
            return None
        r = rango(i + 1)
        if r is None:
            return None
        nuevos = {}
        atr = atras[i + 1]
        cache_area = {}
        d = s[i + 1] - s[i]
        for (zk, gk), costo in estados.items():
            if (zk, i) not in cache_area:
                cache_area[(zk, i)] = area_i(i, zk)
            ac0, ar0 = cache_area[(zk, i)]
            gmin_t = -gmax if i == 0 else max(-gmax, gk - baja)
            gmax_t = gmax if i == 0 else min(gmax, gk + sube)
            for g2 in range(gmin_t, gmax_t + 1):
                z2 = zk + g2
                if z2 < r[0] or z2 > r[1]:
                    continue
                clave = (z2, i + 1)
                if clave not in cache_area:
                    cache_area[clave] = area_i(i + 1, z2)
                ac1, ar1 = cache_area[clave]
                c = costo + 0.5 * d * (cc * (ac0 + ac1) + cr * (ar0 + ar1))
                if i > 0 and g2 != gk:
                    c += c_cambio
                    if blanda:
                        dg = g2 - gk
                        if dg > sube_dura:
                            c += o.castigo((dg - sube_dura) / sube_dura, modo, unidad) * 0.1
                        elif -dg > baja_dura:
                            c += o.castigo((-dg - baja_dura) / baja_dura, modo, unidad) * 0.1
                if abs(g2) > g_lim:
                    c += o.castigo((abs(g2) - g_lim) / max(1, g_lim), modo, unidad) * (d / 200.0)
                previo = nuevos.get((z2, g2))
                if previo is None or c < previo:
                    nuevos[(z2, g2)] = c
                    atr[(z2, g2)] = (zk, gk)
        if not nuevos:
            return None
        if len(nuevos) > op["haz"]:
            mejores = sorted(nuevos.items(), key=lambda kv: kv[1])[:op["haz"]]
            nuevos = dict(mejores)
        estados = nuevos
    final = min(estados.items(), key=lambda kv: kv[1])[0]
    camino = [final]
    for i in range(N - 1, 0, -1):
        camino.append(atras[i][camino[-1]])
    camino.reverse()
    return [zk * dz for zk, _ in camino]


# ---------------------------------------------------------------------------------------------- de cotas a PVI
def a_pvis(s: list, z: list) -> list[dict]:
    """PVI [{pk, cota}] de una rasante por estaciones: rachas de pendiente constante (las de dos o más tramos, más la
    primera y la última, son tangentes) y, entre dos tangentes, el PVI en el cruce de sus prolongaciones."""
    g = [(z[i + 1] - z[i]) / (s[i + 1] - s[i]) for i in range(len(s) - 1)]
    rachas = []
    i0 = 0
    for i in range(1, len(g) + 1):
        if i == len(g) or abs(g[i] - g[i0]) > 1e-9:
            rachas.append((i0, i, g[i0]))
            i0 = i
    tangentes = [r for k, r in enumerate(rachas) if r[1] - r[0] >= 2 or k in (0, len(rachas) - 1)]
    pvis = [{"pk": s[0], "cota": z[0]}]
    for t1, t2 in zip(tangentes, tangentes[1:]):
        a, g1 = t1[1], t1[2]       # la tangente 1 acaba en la estación a
        b, g2 = t2[0], t2[2]       # la tangente 2 empieza en la estación b
        if abs(g1 - g2) < 1e-6:
            continue
        # z1(x) = z[a] + g1 (x − s[a]);  z2(x) = z[b] + g2 (x − s[b])
        x = (z[b] - z[a] + g1 * s[a] - g2 * s[b]) / (g1 - g2)
        x = min(max(x, s[a]), s[b]) if b > a else s[a]
        if x <= pvis[-1]["pk"] + 1e-6 or x >= s[-1] - 1e-6:
            continue
        pvis.append({"pk": x, "cota": z[a] + g1 * (x - s[a])})
    pvis.append({"pk": s[-1], "cota": z[-1]})
    return pvis


# ---------------------------------------------------------------------------------------------- rasante exacta
def geometria(pvis: list, lim: dict, factor_k: float = 1.0) -> list[dict]:
    """Por PVI: pendientes de entrada y salida, A, tipo, longitud exigida (K × A) y la que cabe; la curva es la exigida
    si cabe (sin curva si A no pasa del umbral de curva obligatoria)."""
    out = []
    m = len(pvis)
    for i, p in enumerate(pvis):
        q = dict(p)
        q["ge"] = None if i == 0 else (p["cota"] - pvis[i - 1]["cota"]) / (p["pk"] - pvis[i - 1]["pk"])
        q["gs"] = None if i == m - 1 else (pvis[i + 1]["cota"] - p["cota"]) / (pvis[i + 1]["pk"] - p["pk"])
        q["L"] = 0.0
        q["L_exigida"] = 0.0
        if 0 < i < m - 1:
            a = abs(q["gs"] - q["ge"])
            q["a"] = a
            q["convexa"] = q["gs"] < q["ge"]
            k = lim["k_convexa"] if q["convexa"] else lim["k_concava"]
            exigida = k * factor_k * a * 100.0 if a > lim["a_sin_curva"] + 1e-12 else 0.0
            cabe = min(p["pk"] - pvis[i - 1]["pk"], pvis[i + 1]["pk"] - p["pk"])
            q["L_exigida"] = exigida
            q["L_cabe"] = cabe
            q["L"] = min(math.ceil(exigida - 1e-9), cabe) if exigida > 0 else 0.0
        out.append(q)
    return out


def cotas(s: list, geo: list) -> list[float]:
    """Cota de la rasante en cada estación, con parábolas simétricas (z = z_PC + g1 x + (g2 − g1) x² / 2L)."""
    z = []
    j = 0
    for x in s:
        while j < len(geo) - 2 and x > geo[j + 1]["pk"]:
            j += 1
        a, b = geo[j], geo[j + 1]
        zz = a["cota"] + (b["cota"] - a["cota"]) * (x - a["pk"]) / (b["pk"] - a["pk"])
        for p in (a, b):
            if p["L"] > 0 and abs(x - p["pk"]) < p["L"] / 2.0:
                pc = p["pk"] - p["L"] / 2.0
                t = x - pc
                zz = p["cota"] - p["ge"] * p["L"] / 2.0 + p["ge"] * t + (p["gs"] - p["ge"]) * t * t / (2.0 * p["L"])
                break
        z.append(zz)
    return z


def evaluar(pvis: list, s: list, zt: list, lim: dict, op: dict, controles: list, modo: str, unidad: float) -> dict:
    geo = geometria(pvis, lim)
    z = cotas(s, geo)
    corte, relleno = o.volumenes(s, [z[i] - zt[i] for i in range(len(s))], op)
    costo = o.costo_tierras(corte, relleno, op)
    penal = 0.0
    for i, p in enumerate(geo):
        if p["gs"] is not None:
            g = abs(p["gs"])
            if g > lim["pendiente_max"] + 1e-9:
                penal += o.castigo((g - lim["pendiente_max"]) / lim["pendiente_max"], modo, unidad) * (
                    0.5 if g <= lim["pendiente_exc"] + 1e-9 else 1.0)
        if p.get("L_exigida", 0) > 0 and p["L"] < p["L_exigida"] - 1e-6:
            penal += o.castigo((p["L_exigida"] - p["L"]) / p["L_exigida"], modo, unidad)
    for c in controles:
        zc = cotas([c["pk"]], geo)[0]
        if zc < c["cota_min"] - 1e-6 or zc > c["cota_max"] + 1e-6:
            penal += o.PENALIZACION_DURA * (1 + abs(zc - min(max(zc, c["cota_min"]), c["cota_max"])))
    info = lim.get("adelantamiento")
    adel = None
    if info and lim.get("adelantamiento_en_busqueda", True):
        adel = o.porcentaje_adelantamiento(s, z, info)
        if not adel["cumple"]:
            # % de la carretera ENTERA (T205.05): en un tramo puede no alcanzarse; pesa siempre como castigo blando,
            # también en la búsqueda «cumple», para que no se sacrifique todo el movimiento de tierras por él
            penal += o.castigo((info["pct_minimo"] - adel["pct"]) / info["pct_minimo"], "blanda",
                               unidad if modo == "blanda" else lim.get("_unidad_adelantamiento", 0.0))
    return {"costo": costo + penal, "tierras": costo, "corte": corte, "relleno": relleno, "z": z, "geo": geo,
            "adelantamiento": adel}


def afinar(pvis: list, s: list, zt: list, lim: dict, op: dict, controles: list, modo: str, unidad: float,
           rng: random.Random, limite_s: float) -> list[dict]:
    """Etapa 2: evolución diferencial sobre las cotas de todos los PVI y las progresivas de los intermedios."""
    m = len(pvis)
    x0, lo, hi = [], [], []
    for i, p in enumerate(pvis):
        x0.append(p["cota"])
        lo.append(p["cota"] - 3.0)
        hi.append(p["cota"] + 3.0)
    for i in range(1, m - 1):
        hueco = min(pvis[i]["pk"] - pvis[i - 1]["pk"], pvis[i + 1]["pk"] - pvis[i]["pk"]) * 0.45
        x0.append(pvis[i]["pk"])
        lo.append(pvis[i]["pk"] - hueco)
        hi.append(pvis[i]["pk"] + hueco)

    def desde(x):
        out = [{"pk": pvis[i]["pk"], "cota": x[i]} for i in range(m)]
        for k, i in enumerate(range(1, m - 1)):
            out[i]["pk"] = x[m + k]
        return out

    def f(x):
        q = desde(x)
        if any(q[i + 1]["pk"] - q[i]["pk"] < 1.0 for i in range(m - 1)):
            return o.PENALIZACION_DURA * 10
        return evaluar(q, s, zt, lim, op, controles, modo, unidad)["costo"]

    mejor, _, _ = o.evolucion_diferencial(f, x0, lo, hi, rng, op["poblacion"], op["generaciones"], limite_s)
    return desde(mejor)


# ---------------------------------------------------------------------------------------------- informe
def pvis_para_verificar(geo: list) -> list[dict]:
    """Los PVI con el formato de listar_pvis, para norma.verificar_rasante."""
    out = []
    for i, p in enumerate(geo):
        out.append({"n": i + 1, "progresiva": p["pk"], "cota": p["cota"],
                    "pe_pct": None if p["ge"] is None else p["ge"] * 100.0,
                    "ps_pct": None if p["gs"] is None else p["gs"] * 100.0,
                    "a_pct": None if p.get("a") is None else p["a"] * 100.0,
                    "tiene_curva": p["L"] > 0, "longitud_curva": p["L"] if p["L"] > 0 else None})
    return out


def para_crear_rasante(geo: list) -> list[dict]:
    out = []
    for i, p in enumerate(geo):
        q = {"progresiva": round(p["pk"], 3), "cota": round(p["cota"], 3)}
        if 0 < i < len(geo) - 1 and p["L"] > 0:
            q["longitud_curva"] = round(p["L"], 2)
        out.append(q)
    return out


def informe(base: n.BaseNorma, ctx: dict, ev: dict, s: list, lim: dict, modo: str, tabla_pis: dict | None = None,
            sin_vision_planta: list | None = None) -> dict:
    filas, no_comprobado = n.verificar_rasante(base, ctx, pvis_para_verificar(ev["geo"]), tabla_pis)
    info = lim.get("adelantamiento")
    if info:
        adel = o.porcentaje_adelantamiento(s, ev["z"], info, sin_vision_planta)
        filas.append(o.fila_adelantamiento(adel, info, sin_vision_planta is not None))
    inc = o.incumplimientos(filas)
    return {
        "norma": "dura" if modo == "dura" else "blanda",
        "costo": round(ev["tierras"], 1),   # costo económico, sin los castigos de la norma (esos solo guían la búsqueda)
        "movimiento_tierras": {"corte_m3": round(ev["corte"], 1), "relleno_m3": round(ev["relleno"], 1),
                               "balance_m3": round(ev["corte"] - ev["relleno"], 1), "costo": round(ev["tierras"], 1)},
        "pvis": para_crear_rasante(ev["geo"]),
        "pendiente_max_pct": round(max(abs(p["gs"]) for p in ev["geo"] if p["gs"] is not None) * 100.0, 3),
        "altura_max_corte_m": round(max(0.0, max(zt - z for zt, z in zip(ev["_zt"], ev["z"]))), 2),
        "altura_max_relleno_m": round(max(0.0, max(z - zt for zt, z in zip(ev["_zt"], ev["z"]))), 2),
        "incumplimientos": inc,
        "resumen_norma": n.resumir(filas),
        "filas": filas,
        "no_comprobado": no_comprobado,
    }


def optimizar(base: n.BaseNorma, ctx: dict, s: list, zt: list, lim: dict, op: dict, controles: list,
              limite_s: float, tabla_pis: dict | None = None, sin_vision_planta: list | None = None) -> dict:
    """Las dos alternativas (cumple y, si compensa, con incumplimientos) de la rasante sobre el terreno 'zt'."""
    if len(s) < 3:
        raise o.ErrorOptimizacion("El eje es demasiado corto para optimizar la rasante con ese 'paso' (hacen falta 3 estaciones).")
    if any(z is None for z in zt):
        malos = [n._limpio(s[i]) for i, z in enumerate(zt) if z is None][:5]
        raise o.ErrorOptimizacion(f"El eje sale de la superficie en las progresivas {malos}...: no hay terreno. Recorta con "
                                  "'desde'/'hasta' o usa otra superficie.")
    rng = random.Random(op["semilla"])
    inicio = time.perf_counter()
    resto = lambda: max(1.0, limite_s - (time.perf_counter() - inicio))
    salida = {}
    unidad = 0.0
    for modo in ("dura", "blanda"):
        mejores = []
        for lam in (0.0, 0.25, -0.25):
            z = programacion_dinamica(s, zt, lim, op, controles, modo, unidad, lam, resto() / 4)
            if z is None:
                continue
            pv = a_pvis(s, z)
            mejores.append((evaluar(pv, s, zt, lim, op, controles, modo, unidad)["costo"], pv))
        if not mejores:
            if modo == "dura":
                raise o.ErrorOptimizacion("No se encontró ninguna rasante que respete los controles con la altura máxima de "
                                          f"corte/relleno ({n._limpio(op['altura_max_m'])} m): sube 'altura_max_m' o revisa "
                                          "los controles y las cotas de inicio y final.")
            break
        pv = min(mejores, key=lambda t: t[0])[1]
        if modo == "dura":
            lim["_unidad_adelantamiento"] = op["peso_incumplimiento"] * max(
                evaluar(pv, s, zt, {**lim, "adelantamiento_en_busqueda": False}, op, controles, modo, 0.0)["tierras"], 1.0)
        pv = afinar(pv, s, zt, lim, op, controles, modo, unidad, rng, resto() / 2)
        ev = evaluar(pv, s, zt, lim, op, controles, modo, unidad)
        ev["_zt"] = zt
        salida[modo] = informe(base, ctx, ev, s, lim, modo, tabla_pis, sin_vision_planta)
        if modo == "dura":
            unidad = op["peso_incumplimiento"] * max(ev["tierras"], 1.0)
    salida["dura"], salida["blanda"] = o.reconciliar(salida.get("dura"), salida.get("blanda"))
    return salida
