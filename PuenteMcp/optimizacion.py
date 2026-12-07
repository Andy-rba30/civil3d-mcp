# -*- coding: utf-8 -*-
"""1.28.0: piezas comunes de optimizar_geometria (rasante y planta). Pura lógica, sin Civil 3D.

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
    op["tiempo_max_s"] = numero(datos.get("tiempo_max_s"), "tiempo_max_s", 5.0, 600.0) or 120.0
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
        # la verificación final de cada alternativa también la usa, no solo la búsqueda (validación 1.28.0, paso 6)
        lim["pendiente_usuario"] = {"pct": float(pendiente_usuario), "norma_pct": pm["exigido"]}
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


# 205.03 de la DG-2018: «la altura del vehículo que viaja en sentido contrario es de 1.30 m y la del ojo del conductor del
# vehículo que realiza la maniobra de adelantamiento es 1.07 m» (decisión del dueño, 30/11/2026: las de la norma, no las
# deducidas de la K de paso)
ALTURA_OJO_ADELANTAMIENTO_M = 1.07
ALTURA_OBJETO_ADELANTAMIENTO_M = 1.30
PENDIENTE_CORRECCION_DA = 0.06    # «En pendientes mayores del 6.0% usar ... una velocidad de diseño de 10 km/h superior»
TRAMO_MINIMO_ADELANTAMIENTO_M = 5000.0   # la T205.05 vale «en un tramo de carretera de longitud superior a 5 km»


def adelantamiento(base: n.BaseNorma, ctx: dict) -> dict | None:
    """Lo que pide la DG-2018 para adelantar (205.03): Da (T205.03) y la de V + 10 km/h para pendientes de más del 6 %,
    las alturas de ojo (1,07 m) y del vehículo contrario (1,30 m), el % de la T205.05 (por orografía; «se procurará» en
    tramos de más de 5 km) y la longitud máxima sin visibilidad de adelantar de la T205.04 (por clasificación)."""
    if not (_tabla(base, "visibilidad_adelantamiento") and _tabla(base, "porcentaje_visibilidad_adelantar")):
        return None
    v = ctx["velocidad"]
    da = base.fila("SELECT da_redondeada_m, ref FROM visibilidad_adelantamiento WHERE velocidad_kmh = ?", v)
    da10 = base.fila("SELECT da_redondeada_m FROM visibilidad_adelantamiento WHERE velocidad_kmh = ?", v + 10)
    filas = base.filas("SELECT condicion, pct_minimo, ref FROM porcentaje_visibilidad_adelantar")
    tipo = ctx.get("orografia_tipo")
    pct = next((f for f in filas if f"tipo {tipo}" in n.normalizar(f["condicion"])), None)
    if not da or da["da_redondeada_m"] is None or not pct:
        return None
    maxima = None
    if _tabla(base, "longitud_max_sin_adelantamiento"):
        # la clase EFECTIVA: en Tercera Clase pavimentada, las reglas de Segunda (101.05; auditoría 3, I2)
        clas = n.normalizar(f"{ctx.get('tipo_via') or ''} {ctx.get('clase') or ctx.get('clasificacion') or ''}")
        for f in base.filas("SELECT categoria, longitud_m, ref FROM longitud_max_sin_adelantamiento"):
            cat = n.normalizar(f["categoria"])
            if ("autopista" in clas and "autopista" in cat) or ("primera" in clas and "primera" in cat and "autopista" not in cat
                                                                and "autopista" not in clas) \
                    or ("segunda" in clas and "segunda" in cat and "autopista" not in cat and "autopista" not in clas):
                maxima = {"longitud_m": float(f["longitud_m"]), "categoria": f["categoria"],
                          "ref": base.referencia(f["ref"] or "T205.04")}
                break
    return {"da_m": float(da["da_redondeada_m"]),
            "da_mas10_m": float(da10["da_redondeada_m"]) if da10 and da10["da_redondeada_m"] is not None else None,
            "da_ref": n.texto_referencia(base.referencia(da["ref"] or "T205.03")),
            "pct_minimo": float(pct["pct_minimo"]), "pct_ref": base.referencia(pct["ref"] or "T205.05"),
            "condicion": pct["condicion"], "altura_ojo_m": ALTURA_OJO_ADELANTAMIENTO_M,
            "altura_objeto_m": ALTURA_OBJETO_ADELANTAMIENTO_M,
            "altura_origen": "ojo 1,07 m y vehículo contrario 1,30 m (205.03)", "longitud_max_sin": maxima,
            "velocidad": v}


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
def visibilidad_vertical(s: list, z: list, h1: float, h2: float, distancia) -> list:
    """Por estación, si desde ella (ojo a h1 sobre la rasante) se ve un objeto a h2 a 'distancia' m hacia delante (un
    número, o uno por estación), sin que la rasante corte la visual (pendiente máxima vista desde el ojo). None si no
    quedan 'distancia' m por delante (no se puede saber: hasta la 1.28.0 contaba como visible)."""
    out = []
    m = len(s)
    for i in range(m):
        dist = distancia[i] if isinstance(distancia, (list, tuple)) else distancia
        objetivo = s[i] + dist
        if objetivo > s[-1] + 1e-9:
            out.append(None)
            continue
        ojo = z[i] + h1
        maxima = -math.inf
        j = i + 1
        while j < m and s[j] < objetivo - 1e-9:
            maxima = max(maxima, (z[j] - ojo) / (s[j] - s[i]))
            j += 1
        k = min(max(j, 1), m - 1)
        t = (objetivo - s[k - 1]) / (s[k] - s[k - 1]) if s[k] > s[k - 1] else 0.0
        z_obj = z[k - 1] + t * (z[k] - z[k - 1]) + h2
        out.append((z_obj - ojo) / dist >= maxima - 1e-12)
    return out


def _distancias(s: list, z: list, info: dict) -> list:
    """Da por estación: la de V + 10 km/h donde la pendiente (del tramo que sale de la estación) pasa del 6 % (205.03)."""
    da, da10 = info["da_m"], info.get("da_mas10_m") or info["da_m"]
    out = []
    for i in range(len(s)):
        k = min(i, len(s) - 2)
        g = abs((z[k + 1] - z[k]) / (s[k + 1] - s[k])) if s[k + 1] > s[k] else 0.0
        out.append(da10 if g > PENDIENTE_CORRECCION_DA + 1e-12 else da)
    return out


def porcentaje_adelantamiento(s: list, z: list, info: dict, sin_vision_planta: list | None = None) -> dict:
    """% de la longitud con visibilidad de adelantar, en cada sentido sobre las estaciones que tienen Da por delante, y
    la media de los dos sentidos (en alzado; y, si se da, la planta); y el tramo más largo sin visibilidad (T205.04)."""
    h1, h2 = info.get("altura_ojo_m", ALTURA_OJO_ADELANTAMIENTO_M), info.get("altura_objeto_m", ALTURA_OBJETO_ADELANTAMIENTO_M)
    ida = visibilidad_vertical(s, z, h1, h2, _distancias(s, z, info))
    sr = [s[-1] - x for x in reversed(s)]
    zr = list(reversed(z))
    vuelta = list(reversed(visibilidad_vertical(sr, zr, h1, h2, _distancias(sr, zr, info))))
    if sin_vision_planta:
        ida = [None if a is None else (a and not b) for a, b in zip(ida, sin_vision_planta)]
        vuelta = [None if a is None else (a and not b) for a, b in zip(vuelta, sin_vision_planta)]

    da_min = info["da_m"]

    def sentido(vis):
        """(%, longitud medida, tramo más largo sin visibilidad). Un tramo con visibilidad solo corta la cuenta de la
        T205.04 si mide al menos Da: un hueco visible de 20 m no es una oportunidad de adelantar (auditoría 3, M2;
        205.03: «varios subtramos de distancia mayor a la mínima»)."""
        con = total = tramo = maximo = visible = pendiente = 0.0
        for i in range(1, len(s)):
            a, b = vis[i - 1], vis[i]
            if a is None or b is None:
                continue
            d = s[i] - s[i - 1]
            total += d
            if a and b:
                con += d
                visible += d
                pendiente += d
                if visible >= da_min - 1e-9:
                    tramo = pendiente = 0.0
            else:
                tramo += pendiente + d
                pendiente = visible = 0.0
                maximo = max(maximo, tramo)
        return (100.0 * con / total if total > 0 else None), total, maximo

    p1, t1, m1 = sentido(ida)
    p2, t2, m2 = sentido(vuelta)
    validos = [p for p in (p1, p2) if p is not None]
    pct = sum(validos) / len(validos) if validos else None
    largo = s[-1] - s[0]
    maxima = (info.get("longitud_max_sin") or {}).get("longitud_m")
    tramo_sin = max(m1, m2)
    return {"pct": pct, "pct_minimo": info["pct_minimo"],
            "cumple": pct is None or pct >= info["pct_minimo"] - 1e-9,
            "evaluable_m": max(t1, t2), "tramo_corto": largo <= TRAMO_MINIMO_ADELANTAMIENTO_M or pct is None,
            "tramo_mas_largo_sin_m": tramo_sin,
            "cumple_longitud_sin": maxima is None or tramo_sin <= maxima + 1e-9, "longitud_max_sin_m": maxima}


def fila_adelantamiento(r: dict, info: dict, planta: bool) -> dict:
    """Fila del % de la T205.05. En un tramo de 5 km o menos (o sin Da por delante en ninguna estación) es «Aviso»: la
    norma la pide «en un tramo de carretera de longitud superior a 5 km» y dice «se procurará»."""
    da10 = info.get("da_mas10_m")
    nota = (f"Da = {n._limpio(info['da_m'])} m ({info['da_ref']})"
            + (f", y {n._limpio(da10)} m (V + 10 km/h) donde la pendiente pasa del 6 % (205.03)" if da10 else "")
            + f"; {info['condicion']}; {info['altura_origen']}. "
            + ("Visibilidad en alzado y en planta (despeje_lateral_m)." if planta else
               "Solo en alzado: la planta no se comprueba sin 'despeje_lateral_m'.")
            + " Media de los dos sentidos, sobre las estaciones con Da por delante"
            + f" ({round(r['evaluable_m'], 1)} m). Tramo más largo sin visibilidad: {round(r['tramo_mas_largo_sin_m'], 1)} m."
            + (" Sin fila de V + 10 km/h en la T205.03: en pendientes de más del 6 % se usa la Da de V." if not da10 else "")
            + (" A 100 km/h la norma dice «≥ 650 m»; se usa la T205.03 de 110 km/h, más exigente." if da10 and
               info.get("velocidad") == 100 else "")
            + " La norma dice «se procurará»: en la búsqueda pesa como castigo blando.")
    if r["pct"] is None:
        return n.fila("Tramo", "Longitud con visibilidad de adelantar (%)", None, info["pct_minimo"], "%", n.MINIMO,
                      n.AVISO, info["pct_ref"], nota="El tramo es más corto que Da: no se puede medir. " + nota)
    if r["tramo_corto"]:
        resultado = n.AVISO
        nota = ("Tramo de 5 km o menos: la T205.05 vale para tramos de más de 5 km; aquí solo es indicativo. " + nota)
    else:
        resultado = n.CUMPLE if r["cumple"] else n.NO_CUMPLE
    return n.fila("Tramo", "Longitud con visibilidad de adelantar (%)", round(r["pct"], 1), info["pct_minimo"], "%",
                  n.MINIMO, resultado, info["pct_ref"], nota=nota)


def filas_adelantamiento(r: dict, info: dict, planta: bool) -> list:
    """Las filas del adelantamiento: el % de la T205.05 y, si la clasificación tiene fila, la longitud máxima sin
    visibilidad de adelantar de la T205.04 («se debe tratar»; pesa como castigo blando en la búsqueda)."""
    filas = [fila_adelantamiento(r, info, planta)]
    maxima = info.get("longitud_max_sin")
    if maxima and r["pct"] is not None:
        filas.append(n.fila("Tramo", "Longitud máxima sin visibilidad de adelantar", round(r["tramo_mas_largo_sin_m"], 1),
                            maxima["longitud_m"], "m", n.MAXIMO, n.CUMPLE if r["cumple_longitud_sin"] else n.NO_CUMPLE,
                            maxima["ref"], nota=f"{maxima['categoria']}. El tramo más largo sin visibilidad para adelantar, "
                                                + ("en alzado y en planta" if planta else "en alzado")
                                                + ", en cualquiera de los dos sentidos; solo lo corta un tramo visible de "
                                                  "al menos Da. La norma dice «se debe tratar»: en la búsqueda pesa como "
                                                  "castigo blando."))
    return filas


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
def _rango_pk(texto) -> tuple[float, float] | None:
    """'0+400.000 a 0+600.000' → (400, 600); '1+200.000' → (1200, 1200); None si no hay progresiva."""
    if not texto:
        return None
    import re
    pks = [float(a) * 1000 + float(b) for a, b in re.findall(r"(\d+)\+(\d+(?:\.\d+)?)", str(texto))]
    if not pks:
        return None
    return min(pks), max(pks)


def _exceso(i: dict) -> float | None:
    v, e = i.get("valor"), i.get("exigido")
    if isinstance(v, (int, float)) and isinstance(e, (int, float)) and e:
        return abs(v - e) / abs(e)
    return None


MARGEN_SITIO_M = 100.0     # dos incumplimientos son «el mismo» si caen a menos de 100 m (o se solapan)
MARGEN_PEOR = 0.10         # y si el de la blanda no es más de un 10 % (relativo al exigido) peor


def _mismo(a: dict, b: dict) -> bool:
    if a["comprobacion"] != b["comprobacion"]:
        return False
    ra, rb = _rango_pk(a.get("progresiva")), _rango_pk(b.get("progresiva"))
    if ra and rb and (rb[0] > ra[1] + MARGEN_SITIO_M or ra[0] > rb[1] + MARGEN_SITIO_M):
        return False
    ea, eb = _exceso(a), _exceso(b)
    return not (ea is not None and eb is not None and eb > ea + MARGEN_PEOR)


def nuevos(inc_cumple: list, inc_blanda: list) -> list:
    """Los incumplimientos de la alternativa blanda que la «cumple» no tiene: misma comprobación, en el mismo sitio
    (±100 m) y no claramente peor (+10 % del exigido) cuentan como el mismo; si no, es nuevo (auditoría 1.26.0, I7)."""
    libres = list(inc_cumple or [])
    salida = []
    for b in inc_blanda or []:
        k = next((idx for idx, a in enumerate(libres) if _mismo(a, b)), None)
        if k is None:
            salida.append(b)
        else:
            libres.pop(k)
    return salida


def reconciliar(cumple: dict | None, blanda: dict | None) -> tuple[dict | None, dict | None]:
    """Si la blanda cuesta menos sin incumplimientos nuevos ni peores, es una «cumple» mejor: pasa a serlo (y no hay
    alternativa con incumplimientos que ofrecer)."""
    if cumple is not None and blanda is not None and blanda["costo"] < cumple["costo"] \
            and not nuevos(cumple["incumplimientos"], blanda["incumplimientos"]):
        extra = {k: cumple[k] for k in ("inevitables",) if k in cumple}
        return {**blanda, **extra, "norma": "dura", "nota_busqueda": "La búsqueda con la norma blanda encontró una "
                "solución más barata sin incumplimientos nuevos ni peores: se toma como la que cumple."}, None
    return cumple, blanda


def comparar(cumple: dict | None, blanda: dict | None, op: dict, motivo_sin_blanda: str | None = None) -> dict:
    """Decide si se ofrece la alternativa con incumplimientos: solo si añade alguno y ahorra ≥ ahorro_minimo_pct del
    costo frente a la que cumple."""
    if blanda is None or cumple is None:
        return {"ofrecer": False, "motivo": motivo_sin_blanda or "No hay alternativa con incumplimientos que ahorre frente "
                                                                  "a la que cumple."}
    extra = nuevos(cumple["incumplimientos"], blanda["incumplimientos"])
    if not extra:
        return {"ofrecer": False, "motivo": "La búsqueda con la norma blanda no encontró nada mejor que incumpla más."}
    c0, c1 = cumple["costo"], blanda["costo"]
    ahorro = 100.0 * (c0 - c1) / c0 if c0 > 0 else 0.0
    if ahorro < op["ahorro_minimo_pct"] - 1e-9:
        return {"ofrecer": False, "ahorro_pct": round(ahorro, 1),
                "motivo": f"La alternativa con {len(extra)} incumplimiento(s) más solo ahorra {round(ahorro, 1)} % (menos "
                          f"del {n._limpio(op['ahorro_minimo_pct'])} %): no compensa."}
    # cada sacrificio tiene que compensar por sí mismo: al menos peso_incumplimiento (5 %) de ahorro por incumplimiento
    # nuevo (auditoría 1.26.0, M3)
    por_cada = ahorro / len(extra)
    if por_cada < 100.0 * op["peso_incumplimiento"] - 1e-9:
        return {"ofrecer": False, "ahorro_pct": round(ahorro, 1),
                "motivo": f"Ahorra {round(ahorro, 1)} %, pero repartido entre {len(extra)} incumplimientos nuevos sale a "
                          f"{round(por_cada, 1)} % cada uno (menos del {n._limpio(100 * op['peso_incumplimiento'])} %): no "
                          "compensa."}
    return {"ofrecer": True, "ahorro_pct": round(ahorro, 1), "incumplimientos_nuevos": extra,
            "motivo": f"Ahorra {round(ahorro, 1)} % del costo frente a la que cumple, a cambio de {len(extra)} "
                      "incumplimiento(s) más de la norma (incumplimientos_nuevos): decide el proyectista; no la apliques "
                      "sin su confirmación."}
