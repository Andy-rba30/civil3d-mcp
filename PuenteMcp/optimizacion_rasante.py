# -*- coding: utf-8 -*-
"""1.28.0: optimización de la rasante de un eje (optimizar_geometria, modo 'rasante'). Pura lógica, sin Civil 3D.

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

TOLERANCIA_CONTROL_M = 0.005     # una cota exacta se da por cumplida a ±5 mm (la búsqueda trabaja con números reales)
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
                  "cota_max": (ci if ci is not None else terreno_inicio + 0.5), "origen": "inicio",
                  "por_defecto": ci is None})
    lista.append({"pk": s1, "cota_min": (cf if cf is not None else terreno_fin - 0.5),
                  "cota_max": (cf if cf is not None else terreno_fin + 0.5), "origen": "final",
                  "por_defecto": cf is None})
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


class TiempoAgotado(Exception):
    """La búsqueda no terminó en su tiempo (no es lo mismo que «no hay camino»)."""


def programacion_dinamica(s: list, zt: list, lim: dict, op: dict, controles: list, modo: str, unidad: float,
                          lam: float, limite_s: float, relajar: bool | None = None) -> list[float] | None:
    """Cotas de la rasante en las estaciones 's' (equiespaciadas). None si ningún camino respeta los controles; lanza
    TiempoAgotado si no termina en 'limite_s'. 'relajar' (por defecto, con la norma blanda) admite la pendiente
    excepcional + 2 % y la mitad de la K; los castigos los pone 'modo' (con modo dura y relajar, sale la rasante que
    menos incumple). Sin relajar, primero con las cotas que llegan a los controles con la pendiente máxima; si así no
    hay camino, con la excepcional (la verificación lo marcará)."""
    relajar = (modo == "blanda") if relajar is None else relajar
    if not relajar:
        z = _programacion_dinamica(s, zt, lim, op, controles, modo, unidad, lam, limite_s, lim["pendiente_max"], False)
        if z is not None:
            return z
    return _programacion_dinamica(s, zt, lim, op, controles, modo, unidad, lam, limite_s, None, relajar)


def _programacion_dinamica(s: list, zt: list, lim: dict, op: dict, controles: list, modo: str, unidad: float,
                           lam: float, limite_s: float, pendiente_banda: float | None, relajar: bool) -> list[float] | None:
    N = len(s)
    delta = s[1] - s[0]
    _, dz = malla_dp(delta, lim)
    paso_g = dz / delta                                  # pendiente de un nivel
    blanda = relajar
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
        if hi < lo - 1e-9:
            return None
        a, b = int(math.ceil(lo / dz - 1e-9)), int(math.floor(hi / dz + 1e-9))
        if a > b:
            # banda más estrecha que dz (una cota exacta): el nivel de la malla más cercano; la cota exacta la ponen el
            # afinado y la comprobación final de los controles
            a = b = int(round((lo + hi) / 2.0 / dz))
        return a, b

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
            raise TiempoAgotado()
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
def a_pvis(s: list, z: list, extremos: bool = False) -> list[dict]:
    """PVI [{pk, cota}] de una rasante por estaciones: rachas de pendiente constante (las de dos o más tramos, más la
    primera y la última, son tangentes) y, entre dos tangentes, el PVI en el cruce de sus prolongaciones."""
    g = [(z[i + 1] - z[i]) / (s[i + 1] - s[i]) for i in range(len(s) - 1)]
    rachas = []
    i0 = 0
    for i in range(1, len(g) + 1):
        if i == len(g) or abs(g[i] - g[i0]) > 1e-9:
            rachas.append((i0, i, g[i0]))
            i0 = i
    # tangentes: rachas de dos o más tramos (una primera o última racha corta no: su PVI no dejaría sitio a la curva
    # vertical junto al extremo; el inicio y el final se unen al primer y al último PVI)
    tangentes = [r for k, r in enumerate(rachas) if r[1] - r[0] >= 2 or (extremos and k in (0, len(rachas) - 1))]
    pvis = [{"pk": s[0], "cota": z[0]}]
    for t1, t2 in zip(tangentes, tangentes[1:]):
        a, g1 = t1[1], t1[2]       # la tangente 1 acaba en la estación a
        b, g2 = t2[0], t2[2]       # la tangente 2 empieza en la estación b
        if abs(g1 - g2) < 1e-6:
            # misma pendiente: si en medio hay una «joroba» (tramos sueltos que suben o bajan), sus quiebres son PVI;
            # saltarla la borraba y la rasante dejaba de pasar por un control (auditoría 1.26.0, C1)
            for k in range(a, b + 1):
                if 0 < k < len(s) - 1 and abs(g[k] - g[k - 1]) > 1e-9 and s[k] > pvis[-1]["pk"] + 1e-6:
                    pvis.append({"pk": s[k], "cota": z[k]})
            continue
        # z1(x) = z[a] + g1 (x − s[a]);  z2(x) = z[b] + g2 (x − s[b])
        x = (z[b] - z[a] + g1 * s[a] - g2 * s[b]) / (g1 - g2)
        x = min(max(x, s[a]), s[b]) if b > a else s[a]
        if x <= pvis[-1]["pk"] + 1e-6 or x >= s[-1] - 1e-6:
            continue
        pvis.append({"pk": x, "cota": z[a] + g1 * (x - s[a])})
    pvis.append({"pk": s[-1], "cota": z[-1]})
    return pvis


def variantes_pvis(s: list, z: list) -> list[list[dict]]:
    """Las formas de pasar a PVI la rasante de la búsqueda (auditoría 1.26.0, N4): por tangentes sin las rachas cortas
    de los extremos (deja sitio a la curva junto al extremo), con ellas (no pierde una cima junto al final) y con
    Douglas-Peucker a 0,05 y 0,2 m (todos los quiebres). La búsqueda se queda con la que cuesta menos."""
    out = [a_pvis(s, z, False), a_pvis(s, z, True)]
    for tol in (0.05, 0.2):
        out.append([{"pk": x, "cota": y} for x, y in _dp_perfil(list(zip(s, z)), tol)])
    return out


def _poligonal(pvis: list, x: float) -> float:
    for a, b in zip(pvis, pvis[1:]):
        if x <= b["pk"] + 1e-9:
            return a["cota"] + (b["cota"] - a["cota"]) * (x - a["pk"]) / (b["pk"] - a["pk"])
    return pvis[-1]["cota"]


def _flecha_max(pvis: list, g: list) -> float:
    """Lo que la poligonal se puede separar de una rasante con curvas: A L / 8 con A el mayor cambio de pendiente y L
    la mayor separación entre PVI (cota generosa)."""
    if len(pvis) < 3:
        return 0.0
    a = max(g) - min(g)
    largo = max(b["pk"] - p["pk"] for p, b in zip(pvis, pvis[1:]))
    return a * largo / 8.0


def _dp_perfil(pts: list, tol: float) -> list:
    if len(pts) < 3:
        return list(pts)
    (x0, y0), (x1, y1) = pts[0], pts[-1]
    peor, k = -1.0, 0
    for i in range(1, len(pts) - 1):
        x, y = pts[i]
        d = abs(y - (y0 + (y1 - y0) * (x - x0) / (x1 - x0)))
        if d > peor:
            peor, k = d, i
    if peor <= tol:
        return [pts[0], pts[-1]]
    return _dp_perfil(pts[:k + 1], tol)[:-1] + _dp_perfil(pts[k:], tol)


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
            q["L"] = min(math.ceil(exigida - 1e-9), math.floor(cabe * 100.0) / 100.0) if exigida > 0 else 0.0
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
        if zc < c["cota_min"] - TOLERANCIA_CONTROL_M or zc > c["cota_max"] + TOLERANCIA_CONTROL_M:
            penal += o.PENALIZACION_DURA * (1 + abs(zc - min(max(zc, c["cota_min"]), c["cota_max"])))
    extra = lim.get("_reglas_extra")
    if extra:
        # 1.26.0 (auditoría, I8): las reglas de Tercera Clase que verificar_rasante marca y la búsqueda no conocía
        for f in extra(pvis_para_verificar(geo)):
            penal += o.castigo(_exceso_fila(f), modo, unidad)
    info = lim.get("adelantamiento")
    adel = None
    if info and lim.get("adelantamiento_en_busqueda", True):
        adel = o.porcentaje_adelantamiento(s, z, info)
        u_adel = unidad if modo == "blanda" else lim.get("_unidad_adelantamiento", 0.0)
        # T205.05 («se procurará», en tramos de más de 5 km): en un tramo de 5 km o menos es solo indicativo (fila
        # «Aviso») y no guía la búsqueda; en uno más largo pesa como castigo blando, también en la «cumple»
        if not adel["cumple"] and not adel["tramo_corto"]:
            penal += o.castigo((info["pct_minimo"] - adel["pct"]) / info["pct_minimo"], "blanda", u_adel)
        # T205.04 (longitud máxima sin visibilidad de adelantar, «se debe tratar»): castigo blando
        if not adel["cumple_longitud_sin"]:
            penal += o.castigo((adel["tramo_mas_largo_sin_m"] - adel["longitud_max_sin_m"]) / adel["longitud_max_sin_m"],
                               "blanda", u_adel)
    return {"costo": costo + penal, "tierras": costo, "corte": corte, "relleno": relleno, "z": z, "geo": geo,
            "adelantamiento": adel}


def _exceso_fila(f: dict) -> float:
    v, e = f.get("valor_diseno"), f.get("valor_exigido")
    if isinstance(v, (int, float)) and isinstance(e, (int, float)) and e:
        return abs(v - e) / abs(e)
    return 0.0


def controles_incumplidos(geo: list, controles: list) -> list[dict]:
    """Filas «No cumple» de los controles del usuario que la rasante final no respeta (auditoría 1.26.0, C1)."""
    filas = []
    for c in controles:
        zc = cotas([c["pk"]], geo)[0]
        if zc < c["cota_min"] - TOLERANCIA_CONTROL_M or zc > c["cota_max"] + TOLERANCIA_CONTROL_M:
            limite = c["cota_min"] if zc < c["cota_min"] else c["cota_max"]
            que = ("Empalme con el terreno (±0,5 m por defecto)" if c.get("por_defecto") else "Cota pedida por el usuario")
            filas.append(n.fila(f"Control ({c['origen']})", que, round(zc, 3), round(limite, 3),
                                "m", n.MINIMO if zc < c["cota_min"] else n.MAXIMO, n.NO_CUMPLE, "control del usuario",
                                n.progresiva_texto(c["pk"]),
                                nota=f"La rasante pasa a {round(zc, 3)} m; se pidió entre "
                                     f"{_texto_cota(c['cota_min'])} y {_texto_cota(c['cota_max'])} m."))
    return filas


def _texto_cota(v):
    return "—" if math.isinf(v) else str(round(v, 3))


def reparar_controles(pvis: list, s: list, zt: list, lim: dict, op: dict, controles: list, modo: str,
                      unidad: float) -> list[dict]:
    """Después del afinado, lleva la rasante a los controles interiores que todavía no respeta (auditoría 1.26.0, C2):
    mueve las cotas de los dos PVI del tramo del control lo justo (con el reparto de mínima norma), cinco pasadas como
    mucho. Se queda con la reparación solo si el costo total (con los castigos) baja."""
    actual = [dict(p) for p in pvis]
    mejor_costo = evaluar(actual, s, zt, lim, op, controles, modo, unidad)["costo"]
    prueba = [dict(p) for p in actual]
    for _ in range(5):
        geo = geometria(prueba, lim)
        movido = False
        for c in controles:
            zc = cotas([c["pk"]], geo)[0]
            objetivo = None
            if zc < c["cota_min"] - TOLERANCIA_CONTROL_M:
                objetivo = c["cota_min"] + TOLERANCIA_CONTROL_M / 2
            elif zc > c["cota_max"] + TOLERANCIA_CONTROL_M:
                objetivo = c["cota_max"] - TOLERANCIA_CONTROL_M / 2
            if objetivo is None:
                continue
            d = objetivo - zc
            j = next((k for k in range(len(prueba) - 1) if prueba[k]["pk"] <= c["pk"] <= prueba[k + 1]["pk"]), None)
            if j is None:
                continue
            a, b = prueba[j], prueba[j + 1]
            t = (c["pk"] - a["pk"]) / (b["pk"] - a["pk"])
            libre_a, libre_b = j > 0, j + 1 < len(prueba) - 1   # el inicio y el final los fijan sus controles
            if libre_a and libre_b:
                den = (1 - t) ** 2 + t ** 2
                a["cota"] += d * (1 - t) / den
                b["cota"] += d * t / den
            elif libre_b and t > 1e-6:
                b["cota"] += d / t
            elif libre_a and t < 1 - 1e-6:
                a["cota"] += d / (1 - t)
            else:
                continue
            movido = True
        if not movido:
            break
    costo = evaluar(prueba, s, zt, lim, op, controles, modo, unidad)["costo"]
    return prueba if costo < mejor_costo else actual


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
    out = desde(mejor)
    # el inicio y el final, dentro de su control (con una cota exacta, la exacta)
    for c in controles:
        for q in (out[0], out[-1]):
            if abs(q["pk"] - c["pk"]) < 1e-6:
                q["cota"] = min(max(q["cota"], c["cota_min"]), c["cota_max"])
    return out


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
            q["longitud_curva"] = math.floor(p["L"] * 100.0) / 100.0   # hacia abajo: dos curvas que llenan el hueco no se solapan
        out.append(q)
    return out


def con_pendiente_usuario(f: dict, pu: dict | None) -> dict:
    """Con 'pendiente_maxima' del usuario más estricta que la norma, la fila «Pendiente máxima» de verificar_rasante (que
    compara con la T303.01) se compara con la del usuario. Sin esto, la alternativa blanda que pasaba de la del usuario
    pero no de la norma salía como «cumple» (validación 1.28.0, paso 6: 5,068 % con 'pendiente_maxima' 4)."""
    if not pu or f.get("comprobacion") != "Pendiente máxima":
        return f
    v, e = f.get("valor_diseno"), f.get("valor_exigido")
    if not isinstance(v, (int, float)) or (isinstance(e, (int, float)) and e <= pu["pct"] + 1e-9):
        return f
    g = dict(f)
    g["valor_exigido"] = n._limpio(pu["pct"])
    nota = (f"Pendiente máxima del usuario: {n._limpio(pu['pct'])} % (la de la norma es "
            f"{n._limpio(pu['norma_pct']) if pu.get('norma_pct') is not None else '—'} %).")
    if v > pu["pct"] + 1e-9:
        g["resultado"] = n.NO_CUMPLE
    elif f.get("resultado") == n.SIN_VALOR:
        g["resultado"] = n.CUMPLE      # celda vacía de la T303.01: manda la del usuario
    detalle = dict(f.get("detalle") or {})
    detalle["nota"] = (str(detalle["nota"]) + " " if detalle.get("nota") else "") + nota
    g["detalle"] = detalle
    return g


def informe(base: n.BaseNorma, ctx: dict, ev: dict, s: list, lim: dict, modo: str, tabla_pis: dict | None = None,
            sin_vision_planta: list | None = None, controles: list | None = None) -> dict:
    filas, no_comprobado = n.verificar_rasante(base, ctx, pvis_para_verificar(ev["geo"]), tabla_pis)
    filas = [con_pendiente_usuario(f, lim.get("pendiente_usuario")) for f in filas]
    # el adelantamiento sí se comprueba aquí (fila propia): fuera de la lista de lo no comprobado (auditoría, I5)
    no_comprobado = [x for x in no_comprobado if not str(x.get("que", "")).startswith("Visibilidad de paso")]
    filas.extend(controles_incumplidos(ev["geo"], controles or []))
    info = lim.get("adelantamiento")
    if info:
        adel = o.porcentaje_adelantamiento(s, ev["z"], info, sin_vision_planta)
        filas.extend(o.filas_adelantamiento(adel, info, sin_vision_planta is not None))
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


def reglas_extra(base: n.BaseNorma, ctx: dict):
    """En Tercera Clase, las reglas de verificar_rasante que la búsqueda tiene que conocer: tramos de más del 10 %,
    pendiente media en 2000 m y descansos (auditoría 1.26.0, I8). Devuelve una función pvis → filas «No cumple»."""
    if not ctx.get("tercera_clase"):
        return None

    def f(pvis):
        tramos = n._tramos(pvis)
        filas = list(n.comprobar_tramos_mas_de_10(base, ctx, tramos))
        media = n.comprobar_pendiente_media(base, ctx, pvis)
        if media:
            filas.append(media)
        filas.extend(n.comprobar_descansos(base, ctx, tramos))
        return [x for x in filas if x.get("resultado") == n.NO_CUMPLE]
    return f


def optimizar(base: n.BaseNorma, ctx: dict, s: list, zt: list, lim: dict, op: dict, controles: list,
              limite_s: float, tabla_pis: dict | None = None, sin_vision_planta: list | None = None) -> dict:
    """Las dos alternativas de la rasante sobre el terreno 'zt': 'dura' (la que cumple o, si cumplir es imposible con
    los controles, la que menos incumple: 'inevitables') y 'blanda' (con incumplimientos, si la búsqueda terminó);
    'motivo_blanda' dice por qué no hay blanda."""
    if len(s) < 3:
        raise o.ErrorOptimizacion("El eje es demasiado corto para optimizar la rasante con ese 'paso' (hacen falta 3 estaciones).")
    if any(z is None for z in zt):
        malos = [n._limpio(s[i]) for i, z in enumerate(zt) if z is None][:5]
        raise o.ErrorOptimizacion(f"El eje sale de la superficie en las progresivas {malos}...: no hay terreno. Recorta con "
                                  "'desde'/'hasta' o usa otra superficie.")
    lim = dict(lim)   # cada llamada, sus valores internos (en planta se comparte entre candidatos; auditoría, M7)
    lim["_reglas_extra"] = reglas_extra(base, ctx)
    rng = random.Random(op["semilla"])
    inicio = time.perf_counter()
    salida = {"dura": None, "blanda": None, "motivo_blanda": None, "avisos": []}
    unidad = 0.0

    def buscar(modo, relajar, presupuesto):
        """(pvis o None, tiempo agotado)."""
        t0 = time.perf_counter()
        mejores, agotado = [], False
        for lam in (0.0, 0.25, -0.25):
            # la etapa 1 deja un 40 % para afinar, pero solo si ya hay algo que afinar: sin ninguna rasante todavía, ese
            # 40 % se perdía y, en una PC lenta, la búsqueda se rendía antes de agotar su tiempo (validación 1.28.0, N3)
            queda = presupuesto * (0.6 if mejores else 1.0) - (time.perf_counter() - t0)
            if queda <= 0.2:
                agotado = True
                break
            try:
                z = programacion_dinamica(s, zt, lim, op, controles, modo, unidad, lam, queda / 2, relajar)
            except TiempoAgotado:
                agotado = True
                continue
            if z is None:
                continue
            pv = min(variantes_pvis(s, z), key=lambda q: evaluar(q, s, zt, lim, op, controles, modo, unidad)["costo"])
            mejores.append((evaluar(pv, s, zt, lim, op, controles, modo, unidad)["costo"], pv))
        if not mejores:
            return None, agotado
        mejores.sort(key=lambda t: t[0])
        if modo == "dura":
            lim["_unidad_adelantamiento"] = op["peso_incumplimiento"] * max(
                evaluar(mejores[0][1], s, zt, {**lim, "adelantamiento_en_busqueda": False}, op, controles, modo,
                        0.0)["tierras"], 1.0)
        # se afinan todas las de la etapa 1 (una por peso del balance) y gana la mejor al final: partir solo de la mejor
        # de la etapa 1 dejaba el resultado a merced de un mínimo local
        finales = []
        for k, (_, pv) in enumerate(mejores):
            queda = presupuesto - (time.perf_counter() - t0)
            pv = afinar(pv, s, zt, lim, op, controles, modo, unidad, rng, max(0.3, queda / (len(mejores) - k)))
            pv = reparar_controles(pv, s, zt, lim, op, controles, modo, unidad)
            finales.append((evaluar(pv, s, zt, lim, op, controles, modo, unidad)["costo"], pv))
        return min(finales, key=lambda t: t[0])[1], False

    queda = lambda: limite_s - (time.perf_counter() - inicio)
    # la búsqueda «cumple» tiene la mitad del tiempo; la blanda, lo que quede (auditoría, I2). Si la «cumple» no
    # termina, se reintenta con casi todo lo que queda antes de rendirse (auditoría, N3)
    pv, agotado = buscar("dura", False, limite_s * 0.5)
    if pv is None and agotado and queda() > 1.0:
        pv, agotado = buscar("dura", False, queda() * 0.8)
    inevitables = sin_tiempo = False
    if pv is None:
        # cumplir es imposible con estos controles (o no dio tiempo): la que MENOS incumple, con castigos duros y la
        # búsqueda relajada (auditoría, I1)
        pv, agotado2 = buscar("dura", True, max(1.0, queda()))
        if pv is None:
            causa = ("no dio tiempo (sube 'tiempo_max_s', baja 'esfuerzo' o sube 'paso')" if (agotado or agotado2) else
                     "ninguna cota posible respeta los controles con la altura máxima de corte/relleno "
                     f"({n._limpio(op['altura_max_m'])} m) y la pendiente excepcional + 2 %: revisa los controles y "
                     "las cotas de inicio y final, o sube 'altura_max_m'")
            raise o.ErrorOptimizacion("No se encontró ninguna rasante: " + causa + ".")
        sin_tiempo = agotado
        inevitables = not agotado
    ev = evaluar(pv, s, zt, lim, op, controles, "dura", 0.0)
    ev["_zt"] = zt
    salida["dura"] = informe(base, ctx, ev, s, lim, "dura", tabla_pis, sin_vision_planta, controles)
    if inevitables:
        salida["dura"]["inevitables"] = True
        salida["avisos"].append("No hay ninguna rasante que cumpla toda la norma con estos controles y esta altura máxima: "
                                "'cumple' es la que MENOS incumple; sus incumplimientos son inevitables con estos datos.")
    elif sin_tiempo:
        salida["dura"]["sin_tiempo"] = True
        salida["avisos"].append("No dio tiempo a terminar la búsqueda que cumple toda la norma: 'cumple' es la que MENOS "
                                "incumple de lo que dio tiempo a buscar; con más 'tiempo_max_s' puede que se cumpla todo.")
    elif salida["dura"]["incumplimientos"]:
        # auditoría 1.26.0, N6: la «cumple» con incumplimientos nunca en silencio
        salida["avisos"].append(f"La búsqueda no logró cumplir todo: 'cumple' trae {len(salida['dura']['incumplimientos'])} "
                                "incumplimiento(s) (no está demostrado que sean inevitables). Prueba 'esfuerzo': alto o "
                                "más 'tiempo_max_s', o revisa los controles, y díselo al usuario.")
    unidad = op["peso_incumplimiento"] * max(ev["tierras"], 1.0)
    resto = queda()
    if resto < 1.0:
        salida["motivo_blanda"] = "No quedó tiempo para buscar la alternativa con incumplimientos (sube 'tiempo_max_s')."
    else:
        pvb, agotado_b = buscar("blanda", True, resto)
        if pvb is None:
            salida["motivo_blanda"] = ("No dio tiempo a terminar la búsqueda con la norma blanda (sube 'tiempo_max_s')."
                                       if agotado_b else "La búsqueda con la norma blanda no encontró rasante.")
        else:
            evb = evaluar(pvb, s, zt, lim, op, controles, "blanda", unidad)
            evb["_zt"] = zt
            salida["blanda"] = informe(base, ctx, evb, s, lim, "blanda", tabla_pis, sin_vision_planta, controles)
    if salida["motivo_blanda"]:
        salida["avisos"].append(salida["motivo_blanda"])
    salida["dura"], salida["blanda"] = o.reconciliar(salida["dura"], salida["blanda"])
    return salida
