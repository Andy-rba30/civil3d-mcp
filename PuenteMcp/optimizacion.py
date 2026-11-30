# -*- coding: utf-8 -*-
"""1.26.0: piezas comunes de optimizar_geometria (rasante y planta). Pura lógica, sin Civil 3D.

Lo que se optimiza es el MOVIMIENTO DE TIERRAS (decisión del dueño del 30/11/2026): corte + relleno, con un término de
balance (|corte − relleno|) y, en planta, un pequeño peso por la longitud. La norma DG-2018 entra como restricción
BLANDA (decisión del dueño del 30/11/2026): se busca primero la mejor alternativa que cumple todo lo que se comprueba
(«cumple»), y después otra en la que cada incumplimiento cuesta 'peso_incumplimiento' × el costo de la que cumple; esa
segunda solo se ofrece si ahorra al menos 'ahorro_minimo_pct' %, con la lista de cada incumplimiento y su referencia,
para que el proyectista decida (puede haber «beneficio económico considerable» en sacrificar la norma en un punto).

Los volúmenes son una ESTIMACIÓN por áreas medias con una sección simplificada (plataforma de 'ancho_plataforma' m y
taludes de corte y relleno): sirven para comparar alternativas, no sustituyen a calcular_volumenes sobre el corredor.
"""
import math
import random
import time

import norma as n

ESFUERZOS = {
    #            haz del DP, población y generaciones de la evolución diferencial, candidatos de planta
    "rapido": {"haz": 500, "poblacion": 12, "generaciones": 30, "candidatos": 2},
    "normal": {"haz": 1500, "poblacion": 20, "generaciones": 60, "candidatos": 3},
    "alto": {"haz": 4000, "poblacion": 30, "generaciones": 120, "candidatos": 4},
}
PENALIZACION_DURA = 1e9          # en la búsqueda «cumple», un incumplimiento pesa como mil millones de m³
PESO_INCUMPLIMIENTO = 0.05       # por defecto: cada incumplimiento cuesta el 5 % del movimiento de la que cumple
AHORRO_MINIMO_PCT = 15.0         # por defecto: la alternativa con incumplimientos se ofrece si ahorra ≥ 15 %
SUPUESTOS_POR_DEFECTO = {"ancho_plataforma": 10.0, "talud_corte": 1.0, "talud_relleno": 1.5, "costo_corte": 1.0,
                         "costo_relleno": 1.0, "peso_balance": 0.3, "altura_max_m": 25.0}


class ErrorOptimizacion(Exception):
    pass


# ---------------------------------------------------------------------------------------------- opciones
def numero(valor, nombre: str, minimo=None, maximo=None, permitir_cero=True):
    if valor is None:
        return None
    try:
        v = float(str(valor).replace(",", ".")) if isinstance(valor, str) else float(valor)
    except (TypeError, ValueError):
        raise ErrorOptimizacion(f"'{nombre}' debe ser un número.")
    if not math.isfinite(v):
        raise ErrorOptimizacion(f"'{nombre}' debe ser un número finito.")
    if minimo is not None and (v < minimo or (not permitir_cero and v == minimo)):
        raise ErrorOptimizacion(f"'{nombre}' debe ser {'mayor que' if not permitir_cero else 'al menos'} {minimo}.")
    if maximo is not None and v > maximo:
        raise ErrorOptimizacion(f"'{nombre}' debe ser como mucho {maximo}.")
    return v


def opciones(datos: dict) -> tuple[dict, list]:
    """Modelo de costos y búsqueda, con los supuestos por defecto que se usaron (para decirlos en la respuesta)."""
    op, supuestos = {}, []
    for k, defecto in SUPUESTOS_POR_DEFECTO.items():
        v = numero(datos.get(k), k, 0.0, permitir_cero=k in ("talud_corte", "talud_relleno", "peso_balance"))
        if v is None:
            v = defecto
            supuestos.append(f"{k} = {n._limpio(defecto)} (por defecto)")
        op[k] = v
    op["peso_incumplimiento"] = numero(datos.get("peso_incumplimiento"), "peso_incumplimiento", 0.0)
    if op["peso_incumplimiento"] is None:
        op["peso_incumplimiento"] = PESO_INCUMPLIMIENTO
    op["ahorro_minimo_pct"] = numero(datos.get("ahorro_minimo_pct"), "ahorro_minimo_pct", 0.0, 100.0)
    if op["ahorro_minimo_pct"] is None:
        op["ahorro_minimo_pct"] = AHORRO_MINIMO_PCT
    esfuerzo = n.normalizar(datos.get("esfuerzo") or "normal")
    if esfuerzo not in ESFUERZOS:
        raise ErrorOptimizacion(f"'esfuerzo' debe ser {', '.join(ESFUERZOS)}.")
    op["esfuerzo"] = esfuerzo
    op.update(ESFUERZOS[esfuerzo])
    semilla = datos.get("semilla")
    op["semilla"] = int(numero(semilla, "semilla") or 1) if semilla is not None else 1
    op["tiempo_max_s"] = numero(datos.get("tiempo_max_s"), "tiempo_max_s", 5.0) or 120.0
    return op, supuestos


# ---------------------------------------------------------------------------------------------- límites de la norma
def limites(base: n.BaseNorma, ctx: dict, pendiente_usuario=None, cota_max=None) -> dict:
    """Los valores de la norma que usa la búsqueda, con su referencia. La verificación final de cada alternativa la hace
    norma.verificar_rasante / verificar_alineamiento, la misma que verificar_norma."""
    lim = {"velocidad": ctx["velocidad"], "avisos": [], "no_comprobado": []}
    altitud = ctx.get("altitud_msnm")
    if ctx.get("cotas_msnm") and cota_max is not None:
        altitud = cota_max if altitud is None else max(altitud, cota_max)
    pm = n.pendiente_maxima_exigida(base, ctx, altitud)
    if pendiente_usuario is not None:
        lim["pendiente_max"] = pendiente_usuario / 100.0
        lim["pendiente_exc"] = pendiente_usuario / 100.0
        lim["avisos"].append(f"Pendiente máxima del usuario: {n._limpio(pendiente_usuario)} % (la de la norma es "
                             f"{n._limpio(pm['exigido'])} %, {n.texto_referencia(pm['referencia'])}).")
    elif pm["exigido"] is None:
        raise ErrorOptimizacion("La T303.01 no tiene pendiente máxima para este proyecto (celda vacía): pasa "
                                "'pendiente_maxima' (%) con el valor que quieras usar.")
    else:
        lim["pendiente_max"] = pm["exigido"] / 100.0
        lim["pendiente_exc"] = (pm["excepcional"] or pm["exigido"]) / 100.0
    lim["pendiente_ref"] = n.texto_referencia(pm["referencia"])
    # K de visibilidad de parada (por A grande, donde la curva es más larga que la distancia: K = L / A)
    k = {}
    for tipo, (pe, ps) in (("convexa", (10.0, -10.0)), ("concava", (-10.0, 10.0))):
        ex = n.longitud_curva_vertical_exigida(base, ctx, pe, ps)
        if ex["exigido"] is None:
            raise ErrorOptimizacion(f"La norma no da la longitud de curva vertical {tipo} para {ctx['velocidad']} km/h: "
                                    "no se puede optimizar la rasante con visibilidad de parada.")
        k[tipo] = ex["exigido"] / 20.0
        lim[f"k_{tipo}_ref"] = n.texto_referencia(ex["referencia"]) if ex.get("referencia") else None
        lim[f"distancia_parada_{tipo}"] = ex.get("distancia")
    lim["k_convexa"], lim["k_concava"] = k["convexa"], k["concava"]
    pavimentada = ctx.get("pavimentada") is not False
    lim["a_sin_curva"] = n.UMBRALES_REGLAS["R303.04.01-1" if pavimentada else "R303.04.01-2"] / 100.0
    # Adelantamiento (205.03 a 205.05): solo carreteras de dos carriles y dos sentidos, no autopistas
    lim["adelantamiento"] = None
    if not ctx.get("autopista"):
        lim["adelantamiento"] = adelantamiento(base, ctx)
        if lim["adelantamiento"] is None:
            lim["no_comprobado"].append({"que": "Visibilidad de adelantamiento (T205.03 a T205.05)",
                                         "motivo": "la base de la norma no tiene esas tablas para esta velocidad u orografía"})
    return lim


def _tabla(base: n.BaseNorma, nombre: str) -> bool:
    return bool(base.fila("SELECT name FROM sqlite_master WHERE type = 'table' AND name = ?", nombre))


def adelantamiento(base: n.BaseNorma, ctx: dict) -> dict | None:
    """Da (T205.03), % mínimo del tramo con visibilidad de adelantar (T205.05, por orografía) y la altura de ojo y
    objeto que sale de la K de «paso» de la T303.02: K = D² / (100 (√(2h) + √(2h))²) → h = (D / (20 √K))² / 2."""
    if not (_tabla(base, "visibilidad_adelantamiento") and _tabla(base, "porcentaje_visibilidad_adelantar")):
        return None
    v = ctx["velocidad"]
    da = base.fila("SELECT da_redondeada_m, ref FROM visibilidad_adelantamiento WHERE velocidad_kmh = ?", v)
    filas = base.filas("SELECT condicion, pct_minimo, ref FROM porcentaje_visibilidad_adelantar")
    tipo = ctx.get("orografia_tipo")
    pct = next((f for f in filas if f"tipo {tipo}" in n.normalizar(f["condicion"])), None)
    if not da or da["da_redondeada_m"] is None or not pct:
        return None
    k_paso = base.indice_k("convexa", v, "paso")
    if k_paso and k_paso.get("k") and k_paso.get("distancia_visibilidad_m"):
        h = (k_paso["distancia_visibilidad_m"] / (20.0 * math.sqrt(k_paso["k"]))) ** 2 / 2.0
        origen_h = (f"h = {round(h, 3)} m (ojo y objeto), deducida de la K de paso de la T303.02 "
                    f"(K {n._limpio(k_paso['k'])}, D {n._limpio(k_paso['distancia_visibilidad_m'])} m)")
    else:
        h = n.ALTURA_OJO_M
        origen_h = f"h = {n.ALTURA_OJO_M} m (altura del ojo de las F26/F27; la base no tiene la K de paso)"
    return {"da_m": float(da["da_redondeada_m"]), "da_ref": n.texto_referencia(base.referencia(da["ref"] or "T205.03")),
            "pct_minimo": float(pct["pct_minimo"]), "pct_ref": base.referencia(pct["ref"] or "T205.05"),
            "condicion": pct["condicion"], "altura_m": h, "altura_origen": origen_h}


# ---------------------------------------------------------------------------------------------- movimiento de tierras
def area(h: float, op: dict) -> tuple[float, float]:
    """(área de corte, área de relleno) de la sección simplificada para una altura h = rasante − terreno."""
    b = op["ancho_plataforma"]
    if h >= 0:
        return 0.0, b * h + op["talud_relleno"] * h * h
    h = -h
    return b * h + op["talud_corte"] * h * h, 0.0


def volumenes(s: list, alturas: list, op: dict) -> tuple[float, float]:
    """(corte, relleno) por áreas medias."""
    corte = relleno = 0.0
    previo = area(alturas[0], op)
    for i in range(1, len(s)):
        actual = area(alturas[i], op)
        d = s[i] - s[i - 1]
        corte += 0.5 * (previo[0] + actual[0]) * d
        relleno += 0.5 * (previo[1] + actual[1]) * d
        previo = actual
    return corte, relleno


def costo_tierras(corte: float, relleno: float, op: dict) -> float:
    return op["costo_corte"] * corte + op["costo_relleno"] * relleno + op["peso_balance"] * abs(corte - relleno)


# ---------------------------------------------------------------------------------------------- incumplimientos
def castigo(exceso: float, modo: str, unidad: float) -> float:
    """Lo que suma un incumplimiento al costo: 'dura' → PENALIZACION_DURA; 'blanda' → unidad × (1 + 4 × exceso), con
    exceso el incumplimiento relativo (0,10 = un 10 % más allá del límite)."""
    e = max(0.0, exceso)
    return (PENALIZACION_DURA if modo == "dura" else unidad) * (1.0 + 4.0 * e)


def incumplimientos(filas: list) -> list[dict]:
    """Las filas «No cumple» de la verificación, resumidas."""
    salida = []
    for f in filas:
        if f.get("resultado") == n.NO_CUMPLE:
            salida.append({"elemento": f.get("elemento"), "progresiva": f.get("progresiva"),
                           "comprobacion": f.get("comprobacion"), "valor": f.get("valor_diseno"),
                           "exigido": f.get("valor_exigido"), "unidad": f.get("unidad"),
                           "referencia": n.texto_referencia(f["referencia"]) if isinstance(f.get("referencia"), dict)
                           else f.get("referencia"), "nota": (f.get("detalle") or {}).get("nota")})
    return salida


# ---------------------------------------------------------------------------------------------- visibilidad vertical
def visibilidad_vertical(s: list, z: list, h1: float, h2: float, distancia: float) -> list[bool]:
    """Por estación, si desde ella (ojo a h1 sobre la rasante) se ve un objeto a h2 a 'distancia' m hacia delante, sin
    que la rasante corte la visual (pendiente máxima vista desde el ojo). Al final del tramo, sin distancia, cuenta
    como visible."""
    out = []
    m = len(s)
    for i in range(m):
        objetivo = s[i] + distancia
        if objetivo > s[-1] + 1e-9:
            out.append(True)
            continue
        ojo = z[i] + h1
        maxima = -math.inf
        visible = True
        j = i + 1
        while j < m and s[j] < objetivo - 1e-9:
            pend = (z[j] - ojo) / (s[j] - s[i])
            maxima = max(maxima, pend)
            j += 1
        # cota del objeto en 'objetivo' (interpolada)
        k = min(max(j, 1), m - 1)
        t = (objetivo - s[k - 1]) / (s[k] - s[k - 1]) if s[k] > s[k - 1] else 0.0
        z_obj = z[k - 1] + t * (z[k] - z[k - 1]) + h2
        if (z_obj - ojo) / distancia < maxima - 1e-12:
            visible = False
        out.append(visible)
    return out


def porcentaje_adelantamiento(s: list, z: list, info: dict, sin_vision_planta: list | None = None) -> dict:
    """% de la longitud con visibilidad de adelantar en los dos sentidos (vertical; y, si se da, la planta)."""
    h = info["altura_m"]
    ida = visibilidad_vertical(s, z, h, h, info["da_m"])
    sr = [s[-1] - x for x in reversed(s)]
    vuelta = list(reversed(visibilidad_vertical(sr, list(reversed(z)), h, h, info["da_m"])))
    ok = [a and b for a, b in zip(ida, vuelta)]
    if sin_vision_planta:
        ok = [a and not b for a, b in zip(ok, sin_vision_planta)]
    largo = s[-1] - s[0]
    con = 0.0
    tramo_sin, maximo_sin = 0.0, 0.0
    for i in range(1, len(s)):
        d = s[i] - s[i - 1]
        if ok[i - 1] and ok[i]:
            con += d
            tramo_sin = 0.0
        else:
            tramo_sin += d
            maximo_sin = max(maximo_sin, tramo_sin)
    pct = 100.0 * con / largo if largo > 0 else 100.0
    return {"pct": pct, "pct_minimo": info["pct_minimo"], "cumple": pct >= info["pct_minimo"] - 1e-9,
            "tramo_mas_largo_sin_m": maximo_sin}


def fila_adelantamiento(r: dict, info: dict, planta: bool) -> dict:
    return n.fila("Tramo", "Longitud con visibilidad de adelantar (%)", round(r["pct"], 1), info["pct_minimo"], "%",
                  n.MINIMO, n.CUMPLE if r["cumple"] else n.NO_CUMPLE, info["pct_ref"],
                  nota=(f"Da = {n._limpio(info['da_m'])} m ({info['da_ref']}); {info['condicion']}; {info['altura_origen']}. "
                        + ("Visibilidad en alzado y en planta (despeje_lateral_m)." if planta else
                           "Solo en alzado: la planta no se comprueba sin 'despeje_lateral_m'.")
                        + f" Tramo más largo sin visibilidad: {round(r['tramo_mas_largo_sin_m'], 1)} m."))


# ---------------------------------------------------------------------------------------------- evolución diferencial
def evolucion_diferencial(f, x0: list, lo: list, hi: list, rng: random.Random, poblacion: int, generaciones: int,
                          limite_s: float | None = None, F: float = 0.7, CR: float = 0.9):
    """DE/rand/1/bin con límites; la población incluye x0 (la solución de la primera etapa), así que nunca empeora.
    Devuelve (mejor x, mejor f, evaluaciones)."""
    dim = len(x0)
    if dim == 0:
        return list(x0), f(list(x0)), 1
    inicio = time.perf_counter()
    pop = [list(x0)]
    for _ in range(max(4, poblacion) - 1):
        pop.append([min(hi[d], max(lo[d], x0[d] + rng.gauss(0, 0.3) * (hi[d] - lo[d]))) for d in range(dim)])
    val = [f(x) for x in pop]
    evals = len(pop)
    for _ in range(generaciones):
        if limite_s is not None and time.perf_counter() - inicio > limite_s:
            break
        for i in range(len(pop)):
            a, b, c = rng.sample([j for j in range(len(pop)) if j != i], 3)
            jr = rng.randrange(dim)
            prueba = []
            for d in range(dim):
                if d == jr or rng.random() < CR:
                    v = pop[a][d] + F * (pop[b][d] - pop[c][d])
                    if v < lo[d] or v > hi[d]:
                        v = lo[d] + rng.random() * (hi[d] - lo[d])
                else:
                    v = pop[i][d]
                prueba.append(v)
            fp = f(prueba)
            evals += 1
            if fp <= val[i]:
                pop[i], val[i] = prueba, fp
    k = min(range(len(pop)), key=lambda i: val[i])
    return pop[k], val[k], evals


# ---------------------------------------------------------------------------------------------- comparación
def nuevos(inc_cumple: list, inc_blanda: list) -> list:
    """Los incumplimientos de la alternativa blanda que la «cumple» no tiene (por tipo de comprobación: si la que cumple
    ya incumple dos veces la visibilidad de adelantar, los dos primeros de la blanda no son nuevos)."""
    cuenta = {}
    for i in inc_cumple or []:
        cuenta[i["comprobacion"]] = cuenta.get(i["comprobacion"], 0) + 1
    salida = []
    for i in inc_blanda or []:
        if cuenta.get(i["comprobacion"], 0) > 0:
            cuenta[i["comprobacion"]] -= 1
        else:
            salida.append(i)
    return salida


def reconciliar(cumple: dict | None, blanda: dict | None) -> tuple[dict | None, dict | None]:
    """Si la blanda cuesta menos sin añadir incumplimientos, es una «cumple» mejor: pasa a serlo (y no hay alternativa
    con incumplimientos que ofrecer)."""
    if cumple is not None and blanda is not None and blanda["costo"] < cumple["costo"] \
            and not nuevos(cumple["incumplimientos"], blanda["incumplimientos"]):
        return {**blanda, "norma": "dura", "nota_busqueda": "La búsqueda con la norma blanda encontró una solución "
                "más barata sin incumplimientos nuevos: se toma como la que cumple."}, None
    return cumple, blanda


def comparar(cumple: dict | None, blanda: dict | None, op: dict) -> dict:
    """Decide si se ofrece la alternativa con incumplimientos: solo si añade alguno y ahorra ≥ ahorro_minimo_pct del
    costo frente a la que cumple."""
    if blanda is None or cumple is None:
        return {"ofrecer": False, "motivo": "No hay alternativa con incumplimientos que ahorre frente a la que cumple."}
    extra = nuevos(cumple["incumplimientos"], blanda["incumplimientos"])
    if not extra:
        return {"ofrecer": False, "motivo": "La búsqueda con la norma blanda no encontró nada mejor que incumpla más."}
    c0, c1 = cumple["costo"], blanda["costo"]
    ahorro = 100.0 * (c0 - c1) / c0 if c0 > 0 else 0.0
    if ahorro < op["ahorro_minimo_pct"] - 1e-9:
        return {"ofrecer": False, "ahorro_pct": round(ahorro, 1),
                "motivo": f"La alternativa con {len(extra)} incumplimiento(s) más solo ahorra {round(ahorro, 1)} % (menos "
                          f"del {n._limpio(op['ahorro_minimo_pct'])} %): no compensa."}
    return {"ofrecer": True, "ahorro_pct": round(ahorro, 1), "incumplimientos_nuevos": extra,
            "motivo": f"Ahorra {round(ahorro, 1)} % del costo frente a la que cumple, a cambio de {len(extra)} "
                      "incumplimiento(s) más de la norma (incumplimientos_nuevos): decide el proyectista; no la apliques "
                      "sin su confirmación."}
