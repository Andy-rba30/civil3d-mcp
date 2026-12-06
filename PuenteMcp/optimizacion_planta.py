# -*- coding: utf-8 -*-
"""1.28.0: optimización del eje en planta (optimizar_geometria, modo 'planta'). Pura lógica, sin Civil 3D.

De dónde sale la GUÍA (el recorrido aproximado):
- 'puntos_paso' (dos o más): el CAMINO DE MENOR COSTO sobre la malla del terreno entre cada par de puntos (Dijkstra con
  16 vecinos), con un costo por tramo que castiga la pendiente del terreno por encima de la pendiente objetivo
  (0,85 × la máxima de la norma): sale el recorrido de una «línea de ceros» que busca el terreno que deja la rasante
  sin mucho corte ni relleno. Los puntos intermedios son de paso obligado (a menos de 'tolerancia_paso_m').
- 'ruta' (vértices) o 'ruta_alineamiento' (un eje del dibujo): la ruta que traza el usuario (una vía existente, una
  línea de ceros...). El eje nuevo se mantiene cerca: 'desvio_max_m' acota cuánto se mueve cada PI y 'peso_guia'
  castiga el desvío medio.

Dos etapas, como la rasante:
1. Global: la guía se simplifica a PI con Douglas-Peucker a varias tolerancias (cada una, un candidato).
2. Local: EVOLUCIÓN DIFERENCIAL de las coordenadas de los PI intermedios. El costo de cada prueba es un movimiento de
   tierras aproximado (el perfil del terreno a lo largo del eje, con una rasante «que sigue el terreno» sin pasar de la
   pendiente máxima), la longitud × 'costo_por_metro', el desvío de la guía y los incumplimientos de la norma en planta
   (radio que no cabe bajo el mínimo, PI que hay que eliminar), calculados con los mismos mínimos que
   crear_alineamiento_desde_polilinea (norma_alineamiento).
Después, el puente lee el terreno exacto de cada candidato con cota_superficie, le optimiza la rasante
(optimizacion_rasante) y los ordena por el costo total; los radios finales son los de norma_alineamiento.proponer y la
verificación, la de norma.verificar_alineamiento (la misma que verificar_norma).
"""
import heapq
import math
import random
import time

import norma as n
import norma_alineamiento as na
import optimizacion as o

PENDIENTE_OBJETIVO = 0.85        # la guía busca pendientes de terreno por debajo de 0,85 × la máxima
PESO_PENDIENTE_GUIA = 25.0
MAX_NODOS_MALLA = 40000
VECINOS = [(1, 0), (0, 1), (-1, 0), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1),
           (1, 2), (2, 1), (-1, 2), (-2, 1), (1, -2), (2, -1), (-1, -2), (-2, -1)]


# ---------------------------------------------------------------------------------------------- malla del terreno
class Malla:
    """La respuesta de cota_superficie con 'malla': cotas por filas de y (null fuera de la superficie)."""

    def __init__(self, r: dict):
        self.xmin, self.ymin, self.paso = float(r["xmin"]), float(r["ymin"]), float(r["paso"])
        self.nx, self.ny = int(r["nx"]), int(r["ny"])
        self.z = r["cotas"]

    def nodo(self, x, y):
        return (int(round((x - self.xmin) / self.paso)), int(round((y - self.ymin) / self.paso)))

    def xy(self, i, j):
        return self.xmin + i * self.paso, self.ymin + j * self.paso

    def cota_nodo(self, i, j):
        if 0 <= i < self.nx and 0 <= j < self.ny:
            return self.z[j][i]
        return None

    def cota(self, x, y):
        """Interpolación bilineal; None si falta alguna de las cuatro esquinas."""
        fx, fy = (x - self.xmin) / self.paso, (y - self.ymin) / self.paso
        i, j = int(math.floor(fx)), int(math.floor(fy))
        if i == self.nx - 1:
            i -= 1
        if j == self.ny - 1:
            j -= 1
        z00, z10, z01, z11 = self.cota_nodo(i, j), self.cota_nodo(i + 1, j), self.cota_nodo(i, j + 1), self.cota_nodo(i + 1, j + 1)
        if None in (z00, z10, z01, z11):
            return None
        tx, ty = fx - i, fy - j
        if not (-1e-9 <= tx <= 1 + 1e-9 and -1e-9 <= ty <= 1 + 1e-9):
            return None
        return (z00 * (1 - tx) * (1 - ty) + z10 * tx * (1 - ty) + z01 * (1 - tx) * ty + z11 * tx * ty)


def paso_malla(xmin, ymin, xmax, ymax, paso_usuario=None) -> float:
    """El paso de la malla: el del usuario o el menor múltiplo de 1 m que deja MAX_NODOS_MALLA nodos como mucho."""
    if paso_usuario is not None:
        return float(paso_usuario)
    area = max(1.0, (xmax - xmin) * (ymax - ymin))
    return max(2.0, float(math.ceil(math.sqrt(area / MAX_NODOS_MALLA))))


def caja(puntos: list, margen: float) -> tuple[float, float, float, float]:
    xs, ys = [p[0] for p in puntos], [p[1] for p in puntos]
    return min(xs) - margen, min(ys) - margen, max(xs) + margen, max(ys) + margen


# ---------------------------------------------------------------------------------------------- guía: menor costo
def camino_menor_costo(malla: Malla, a, b, pendiente: float, limite_s: float) -> list[tuple[float, float]]:
    """Dijkstra sobre la malla de a a b (coordenadas). Lanza ErrorOptimizacion si no hay camino por la superficie."""
    p_obj = max(1e-4, PENDIENTE_OBJETIVO * pendiente)
    ini, fin = malla.nodo(*a), malla.nodo(*b)
    for nodo, punto in ((ini, a), (fin, b)):
        if malla.cota_nodo(*nodo) is None:
            raise o.ErrorOptimizacion(f"El punto ({n._limpio(punto[0])}, {n._limpio(punto[1])}) queda fuera de la superficie.")
    dist = {ini: 0.0}
    previo = {}
    cola = [(0.0, ini)]
    inicio = time.perf_counter()
    while cola:
        d, u = heapq.heappop(cola)
        if u == fin:
            break
        if d > dist.get(u, math.inf):
            continue
        if time.perf_counter() - inicio > limite_s:
            raise o.ErrorOptimizacion("La búsqueda del camino de menor costo superó el tiempo: sube 'paso_malla' o acerca "
                                      "los puntos de paso.")
        zu = malla.cota_nodo(*u)
        for di, dj in VECINOS:
            v = (u[0] + di, u[1] + dj)
            zv = malla.cota_nodo(*v)
            if zv is None:
                continue
            largo = malla.paso * math.hypot(di, dj)
            exceso = max(0.0, abs(zv - zu) / largo - p_obj) / p_obj
            nd = d + largo * (1.0 + PESO_PENDIENTE_GUIA * exceso * exceso)
            if nd < dist.get(v, math.inf):
                dist[v] = nd
                previo[v] = u
                heapq.heappush(cola, (nd, v))
    if fin not in dist:
        raise o.ErrorOptimizacion("No hay camino por la superficie entre los puntos de paso (la malla tiene huecos): "
                                  "revisa la superficie o los puntos.")
    camino = [fin]
    while camino[-1] != ini:
        camino.append(previo[camino[-1]])
    camino.reverse()
    pts = [malla.xy(*c) for c in camino]
    pts[0], pts[-1] = tuple(a), tuple(b)
    return pts


def douglas_peucker(puntos: list, tol: float) -> list:
    if len(puntos) < 3:
        return list(puntos)
    (x0, y0), (x1, y1) = puntos[0], puntos[-1]
    dx, dy = x1 - x0, y1 - y0
    largo = math.hypot(dx, dy)
    peor, k = -1.0, 0
    for i in range(1, len(puntos) - 1):
        x, y = puntos[i]
        d = abs(dy * (x - x0) - dx * (y - y0)) / largo if largo > 0 else math.hypot(x - x0, y - y0)
        if d > peor:
            peor, k = d, i
    if peor <= tol:
        return [puntos[0], puntos[-1]]
    return douglas_peucker(puntos[:k + 1], tol)[:-1] + douglas_peucker(puntos[k:], tol)


# ---------------------------------------------------------------------------------------------- geometría del eje
def deflexion(a, b, c) -> tuple[float, str]:
    """(deflexión en grados, giro) en el vértice b."""
    u = (b[0] - a[0], b[1] - a[1])
    v = (c[0] - b[0], c[1] - b[1])
    ang = math.atan2(u[0] * v[1] - u[1] * v[0], u[0] * v[0] + u[1] * v[1])
    giro = "izquierda" if ang > 1e-12 else "derecha" if ang < -1e-12 else "ninguno"
    return abs(math.degrees(ang)), giro


def geo_para_proponer(vertices: list) -> dict:
    """La geometría que espera norma_alineamiento.proponer: PI (con deflexión y giro) y tramos entre vértices."""
    pis = []
    for k in range(1, len(vertices) - 1):
        d, g = deflexion(vertices[k - 1], vertices[k], vertices[k + 1])
        pis.append({"numero": k, "progresiva": None, "x": vertices[k][0], "y": vertices[k][1], "deflexion_grados": d,
                    "giro": g})
    tramos = [math.hypot(b[0] - a[0], b[1] - a[1]) for a, b in zip(vertices, vertices[1:])]
    return {"pis": pis, "tramos": tramos}


def elementos(vertices: list, radios: list) -> dict:
    """Tangentes y arcos del eje (PC, PT, centro) y la tabla de PI con el formato de listar_pis."""
    pis, partes = [], []
    s = 0.0
    previo = vertices[0]
    for k in range(1, len(vertices) - 1):
        a, b, c = vertices[k - 1], vertices[k], vertices[k + 1]
        d, giro = deflexion(a, b, c)
        r = radios[k - 1] if k - 1 < len(radios) else 0.0
        lu = math.hypot(b[0] - a[0], b[1] - a[1])
        lv = math.hypot(c[0] - b[0], c[1] - b[1])
        u = ((b[0] - a[0]) / lu, (b[1] - a[1]) / lu)
        v = ((c[0] - b[0]) / lv, (c[1] - b[1]) / lv)
        fila = {"numero": k, "x": b[0], "y": b[1], "deflexion_grados": d, "giro": giro}
        if r and r > 0 and d > 1e-9:
            t = r * math.tan(math.radians(d) / 2.0)
            pc = (b[0] - t * u[0], b[1] - t * u[1])
            pt = (b[0] + t * v[0], b[1] + t * v[1])
            s += math.hypot(pc[0] - previo[0], pc[1] - previo[1])
            partes.append(("recta", previo, pc))
            lc = r * math.radians(d)
            signo = 1.0 if giro == "izquierda" else -1.0
            centro = (pc[0] - signo * u[1] * r, pc[1] + signo * u[0] * r)
            partes.append(("arco", pc, pt, centro, r, signo, lc))
            fila.update({"tipo": "curva", "tiene_curva": True, "radio": r, "tangente": t, "longitud_curva": lc,
                         "progresiva_pc": s, "progresiva_pt": s + lc, "progresiva": s + t})
            s += lc
            previo = pt
        else:
            s += math.hypot(b[0] - previo[0], b[1] - previo[1])
            partes.append(("recta", previo, b))
            fila.update({"tipo": "sin_curva", "tiene_curva": False, "radio": None, "progresiva": s})
            previo = b
        fila["progresiva_texto"] = n.progresiva_texto(fila["progresiva"])
        pis.append(fila)
    s += math.hypot(vertices[-1][0] - previo[0], vertices[-1][1] - previo[1])
    partes.append(("recta", previo, vertices[-1]))
    return {"partes": partes, "longitud": s,
            "tabla": {"alineamiento": "(propuesta de optimizar_geometria)", "unidades": n.UNIDADES_METROS, "longitud": s,
                      "inicio": {"progresiva": 0.0, "progresiva_texto": n.progresiva_texto(0.0)},
                      "fin": {"progresiva": s, "progresiva_texto": n.progresiva_texto(s)},
                      "numero_pi": len(pis), "numero_curvas": sum(1 for p in pis if p["tiene_curva"]), "pis": pis,
                      "avisos": []}}


def muestrear(partes: list, delta: float) -> list[tuple[float, float, float]]:
    """(progresiva, x, y) cada 'delta' m, con el final."""
    out = []
    s0 = 0.0
    siguiente = 0.0
    for p in partes:
        if p[0] == "recta":
            a, b = p[1], p[2]
            largo = math.hypot(b[0] - a[0], b[1] - a[1])
            while siguiente <= s0 + largo + 1e-9:
                t = (siguiente - s0) / largo if largo > 0 else 0.0
                out.append((siguiente, a[0] + t * (b[0] - a[0]), a[1] + t * (b[1] - a[1])))
                siguiente += delta
        else:
            _, pc, pt, c, r, signo, largo = p
            ang0 = math.atan2(pc[1] - c[1], pc[0] - c[0])
            while siguiente <= s0 + largo + 1e-9:
                ang = ang0 + signo * (siguiente - s0) / r
                out.append((siguiente, c[0] + r * math.cos(ang), c[1] + r * math.sin(ang)))
                siguiente += delta
        s0 += largo
    if not out or s0 - out[-1][0] > 1e-6:
        fin = partes[-1][2]
        out.append((s0, fin[0], fin[1]))
    return out


def distancia_a_polilinea(p, pts: list) -> float:
    mejor = math.inf
    for a, b in zip(pts, pts[1:]):
        dx, dy = b[0] - a[0], b[1] - a[1]
        l2 = dx * dx + dy * dy
        t = 0.0 if l2 == 0 else max(0.0, min(1.0, ((p[0] - a[0]) * dx + (p[1] - a[1]) * dy) / l2))
        mejor = min(mejor, math.hypot(p[0] - a[0] - t * dx, p[1] - a[1] - t * dy))
    return mejor


def _dist_segmento(p, a, b) -> float:
    dx, dy = b[0] - a[0], b[1] - a[1]
    l2 = dx * dx + dy * dy
    t = 0.0 if l2 == 0 else max(0.0, min(1.0, ((p[0] - a[0]) * dx + (p[1] - a[1]) * dy) / l2))
    return math.hypot(p[0] - a[0] - t * dx, p[1] - a[1] - t * dy)


def desvios(guia: list, eje: list) -> tuple[float, float]:
    """(desvío medio, desvío máximo) de los puntos de la guía al EJE con sus curvas ('eje': sus muestras en orden).
    Hasta la auditoría de la 1.26.0 se medía a la poligonal de los PI y daba 0 con el eje a 72 m de la ruta (I3).
    Recorre los dos en orden: cada punto de la guía busca en una ventana de tramos alrededor del último más cercano
    (y, si queda lejos, en todos)."""
    if not guia or len(eje) < 2:
        return 0.0, 0.0
    j = 0
    total, maximo = 0.0, 0.0
    m = len(eje) - 1
    # la ventana, proporcional a la separación de los puntos de la guía frente a la de las muestras del eje (con
    # 'paso' de 24 m o más, una ventana fija de 12 tramos se quedaba atrás: auditoría 2, N2)
    sep_g = sum(math.hypot(b[0] - a[0], b[1] - a[1]) for a, b in zip(guia, guia[1:])) / max(1, len(guia) - 1)
    sep_e = sum(math.hypot(b[0] - a[0], b[1] - a[1]) for a, b in zip(eje, eje[1:])) / max(1, m)
    adelante = 12 + int(math.ceil(3.0 * sep_g / max(sep_e, 1e-9)))
    for g in guia:
        lo, hi = max(0, j - 6), min(m, j + adelante)
        d, k = min((_dist_segmento(g, eje[i], eje[i + 1]), i) for i in range(lo, hi))
        if d > 50.0:
            d, k = min((_dist_segmento(g, eje[i], eje[i + 1]), i) for i in range(m))
        j = k
        total += d
        maximo = max(maximo, d)
    return total / len(guia), maximo


def distancia_al_eje(p, eje: list) -> float:
    return min(_dist_segmento(p, a, b) for a, b in zip(eje, eje[1:]))


# ---------------------------------------------------------------------------------------------- norma en la búsqueda
class NormaPlanta:
    """Los mínimos de radio por deflexión y la tangente mínima, en caché (la búsqueda los pide miles de veces)."""

    def __init__(self, base: n.BaseNorma, ctx: dict):
        self.base, self.ctx = base, ctx
        self.comunes = na.minimos_del_proyecto(base, ctx)
        self._cache = {}
        self.tmin = {True: na.tangente_minima(base, ctx, True)["valor"], False: na.tangente_minima(base, ctx, False)["valor"]}
        minimos = [m["radio_necesario"] for m in self.comunes if m.get("radio_necesario") is not None]
        self.radio_minimo = max(minimos) if minimos else None

    def necesidad(self, deflexion_grados: float, giro: str) -> dict:
        clave = (round(deflexion_grados, 2), giro == "ninguno")
        if clave not in self._cache:
            self._cache[clave] = na._necesidad(self.base, self.ctx, {"numero": 0, "deflexion_grados": deflexion_grados,
                                                                     "giro": giro}, self.comunes)
        return self._cache[clave]


def radios_rapidos(vertices: list, norma: NormaPlanta) -> tuple[list, list]:
    """Radio por PI (el mínimo de la norma si cabe con la tangente mínima; si no, el que cabe) y los excesos relativos
    de incumplimiento [(tipo, exceso)]. Aproximado: la verificación final es la de la norma."""
    k = len(vertices) - 2
    d = [math.hypot(b[0] - a[0], b[1] - a[1]) for a, b in zip(vertices, vertices[1:])]
    info = []
    for i in range(1, k + 1):
        defl, giro = deflexion(vertices[i - 1], vertices[i], vertices[i + 1])
        nec = norma.necesidad(defl, giro)
        objetivo = nec["radio_minimo_norma"] if nec["necesita_curva"] and nec["radio_minimo_norma"] else 0.0
        tm = math.tan(math.radians(defl) / 2.0) if defl > 1e-9 else 0.0
        info.append({"objetivo": objetivo, "tan": tm, "giro": giro, "eliminar": nec["eliminar_pi"], "defl": defl})
    t_obj = [f["objetivo"] * f["tan"] for f in info]
    excesos, radios = [], []
    for i, f in enumerate(info):
        if f["eliminar"]:
            excesos.append(("eliminar_pi", 1.0))
        if f["objetivo"] <= 0:
            radios.append(0.0)
            continue
        caps = []
        for gap, j in ((d[i], i - 1), (d[i + 1], i + 1)):
            if 0 <= j < k and t_obj[j] > 0:
                mismo = info[j]["giro"] == f["giro"]
                libre = gap - norma.tmin[mismo]
                caps.append(max(0.0, libre) * t_obj[i] / (t_obj[i] + t_obj[j]))
            else:
                caps.append(gap)
        cabe = min(caps)
        r = min(f["objetivo"], cabe / f["tan"]) if f["tan"] > 0 else 0.0
        radios.append(r)
        if r < f["objetivo"] - 1e-6:
            excesos.append(("radio", (f["objetivo"] - r) / f["objetivo"]))
    return radios, excesos


def rasante_que_sigue(s: list, zt: list, pendiente: float) -> list[float]:
    """Rasante aproximada que sigue el terreno sin pasar de 'pendiente' (pasada hacia delante y hacia atrás, media)."""
    m = len(s)
    ida = list(zt)
    for i in range(1, m):
        d = s[i] - s[i - 1]
        ida[i] = min(max(zt[i], ida[i - 1] - pendiente * d), ida[i - 1] + pendiente * d)
    vuelta = list(zt)
    for i in range(m - 2, -1, -1):
        d = s[i + 1] - s[i]
        vuelta[i] = min(max(zt[i], vuelta[i + 1] - pendiente * d), vuelta[i + 1] + pendiente * d)
    media = [(a + b) / 2.0 for a, b in zip(ida, vuelta)]
    # la media puede pasarse de la pendiente: una pasada más hacia delante
    for i in range(1, m):
        d = s[i] - s[i - 1]
        media[i] = min(max(media[i], media[i - 1] - pendiente * d), media[i - 1] + pendiente * d)
    return media


# ---------------------------------------------------------------------------------------------- búsqueda
def costo_rapido(vertices: list, malla: Malla, norma: NormaPlanta, lim: dict, op: dict, modo: str, unidad: float,
                 guia: list | None, obligados: list, delta: float) -> dict:
    radios, excesos = radios_rapidos(vertices, norma)
    el = elementos(vertices, radios)
    muestras = muestrear(el["partes"], delta)
    s, zt = [], []
    fuera = 0
    for pk, x, y in muestras:
        z = malla.cota(x, y)
        if z is None:
            fuera += 1
            continue
        s.append(pk)
        zt.append(z)
    if fuera or len(s) < 2:
        return {"costo": o.PENALIZACION_DURA * (10 + fuera), "radios": radios}
    z = rasante_que_sigue(s, zt, lim["pendiente_max"])
    corte, relleno = o.volumenes(s, [a - b for a, b in zip(z, zt)], op)
    tierras = o.costo_tierras(corte, relleno, op)
    economico = tierras + op["costo_por_metro"] * el["longitud"]
    penal = sum(o.castigo(e, modo, unidad) for _, e in excesos)
    desvio = 0.0
    eje = [(x, y) for _, x, y in muestras]
    if guia:
        desvio, maximo = desvios(guia, eje)
        penal += op["peso_guia"] * desvio * el["longitud"]
        if op.get("desvio_max_m") and maximo > op["desvio_max_m"]:
            # límite del usuario: siempre duro (con la ruta de una vía existente, salirse es expropiar o cortar)
            penal += o.PENALIZACION_DURA * (1 + (maximo - op["desvio_max_m"]) / op["desvio_max_m"])
    for p in obligados:
        dist = distancia_al_eje(p, eje)
        if dist > op["tolerancia_paso_m"]:
            penal += o.PENALIZACION_DURA * (1 + dist)
    return {"costo": economico + penal, "economico": economico, "radios": radios, "desvio": desvio,
            "longitud": el["longitud"], "excesos": excesos}


def afinar(vertices: list, malla: Malla, norma: NormaPlanta, lim: dict, op: dict, modo: str, unidad: float,
           guia, obligados, delta: float, desvio_max: float, rng: random.Random, limite_s: float) -> list:
    """Evolución diferencial de las coordenadas de los PI intermedios, a ±desvio_max de su posición inicial."""
    k = len(vertices) - 2
    x0, lo, hi = [], [], []
    for v in vertices[1:-1]:
        for c in v:
            x0.append(c)
            lo.append(c - desvio_max)
            hi.append(c + desvio_max)

    def desde(x):
        return [vertices[0]] + [(x[2 * i], x[2 * i + 1]) for i in range(k)] + [vertices[-1]]

    def f(x):
        return costo_rapido(desde(x), malla, norma, lim, op, modo, unidad, guia, obligados, delta)["costo"]

    mejor, _, _ = o.evolucion_diferencial(f, x0, lo, hi, rng, op["poblacion"], op["generaciones"], limite_s)
    return desde(mejor)


def candidatos(piezas: list, norma: NormaPlanta, malla: Malla, lim: dict, op: dict, obligados: list, delta: float,
               desvio_max: float, limite_s: float, guia_eval: list | None) -> list[dict]:
    """Etapa 1 y 2: candidatos (vértices) para la norma dura y la blanda, sin repetir."""
    rng = random.Random(op["semilla"])
    rmin = norma.radio_minimo or 100.0
    t_lo = max(2.0 * malla.paso, 5.0)
    t_hi = max(0.5 * rmin, 4.0 * malla.paso, t_lo * 1.5)
    m = op["candidatos"]
    tols = [t_lo * (t_hi / t_lo) ** (i / max(1, m - 1)) for i in range(m)]
    inicio = time.perf_counter()
    vistos, salida = set(), []
    unidad = 0.0
    base_por_tol = []
    guia = [p for k, pieza in enumerate(piezas) for p in (pieza if k == 0 else pieza[1:])]
    for tol in tols:
        # cada pieza (entre dos puntos de paso) por separado: los puntos de paso quedan como vértices
        v = []
        for k, pieza in enumerate(piezas):
            sv = douglas_peucker(pieza, tol)
            v.extend(sv if k == 0 else sv[1:])
        clave = tuple((round(x, 1), round(y, 1)) for x, y in v)
        if clave in vistos:
            continue
        vistos.add(clave)
        base_por_tol.append((tol, v))
    por_resto = lambda: max(1.0, (limite_s - (time.perf_counter() - inicio)) / max(1, 2 * len(base_por_tol)))
    # norma dura primero (fija la unidad de la blanda)
    duras = []
    for tol, v in base_por_tol:
        v2 = afinar(v, malla, norma, lim, op, "dura", 0.0, guia_eval, obligados, delta, desvio_max, rng, por_resto())
        c = costo_rapido(v2, malla, norma, lim, op, "dura", 0.0, guia_eval, obligados, delta)
        duras.append(c.get("economico") or c["costo"])
        salida.append({"vertices": v2, "tolerancia": tol, "norma": "dura", "costo_rapido": c["costo"]})
    unidad = op["peso_incumplimiento"] * max(min(duras) if duras else 1.0, 1.0)
    for tol, v in base_por_tol:
        v2 = afinar(v, malla, norma, lim, op, "blanda", unidad, guia_eval, obligados, delta, desvio_max, rng, por_resto())
        c = costo_rapido(v2, malla, norma, lim, op, "blanda", unidad, guia_eval, obligados, delta)
        salida.append({"vertices": v2, "tolerancia": tol, "norma": "blanda", "costo_rapido": c["costo"]})
    return salida


# ---------------------------------------------------------------------------------------------- informe de un candidato
def proponer_radios(base: n.BaseNorma, ctx: dict, vertices: list) -> dict:
    """Los radios de crear_alineamiento_desde_polilinea con velocidad_diseno (norma_alineamiento.proponer)."""
    geo = geo_para_proponer(vertices)
    return na.proponer(base, ctx, geo, {})


def informe_planta(base: n.BaseNorma, ctx: dict, vertices: list, radios: list) -> dict:
    el = elementos(vertices, radios)
    lectura = n.lectura_transicion(base, ctx)
    filas, no_comprobado = n.verificar_alineamiento(base, ctx, el["tabla"], lectura)
    return {"elementos": el, "filas": filas, "no_comprobado": no_comprobado, "incumplimientos": o.incumplimientos(filas),
            "resumen_norma": n.resumir(filas)}


def sin_vision_en_planta(muestras: list, el: dict, distancia: float, despeje: float) -> list[bool]:
    """Por estación, True si está en una curva cuya flecha para la visual de 'distancia' (M = R (1 − cos(D / 2R)))
    supera el despeje lateral: la planta tapa la visual."""
    tapadas = []
    for p in el["tabla"]["pis"]:
        if p.get("tiene_curva"):
            r = p["radio"]
            flecha = r * (1 - math.cos(min(math.pi, distancia / (2.0 * r))))
            if flecha > despeje:
                tapadas.append((p["progresiva_pc"] - distancia / 2.0, p["progresiva_pt"] + distancia / 2.0))
    return [any(a <= s <= b for a, b in tapadas) for s, _, _ in muestras]


def leer_puntos(valor, nombre: str, minimo: int) -> list[tuple[float, float]]:
    import json
    if isinstance(valor, str):
        try:
            valor = json.loads(valor)
        except ValueError:
            raise o.ErrorOptimizacion(f"'{nombre}' no es un JSON válido: usa [[x, y], [x, y], ...].")
    if not isinstance(valor, list):
        raise o.ErrorOptimizacion(f"'{nombre}' debe ser una lista de [x, y].")
    out = []
    for i, p in enumerate(valor, 1):
        if isinstance(p, dict):
            p = [p.get("x"), p.get("y")]
        if not isinstance(p, (list, tuple)) or len(p) < 2:
            raise o.ErrorOptimizacion(f"El punto {i} de '{nombre}' debe ser [x, y].")
        out.append((o.numero(p[0], f"x del punto {i} de '{nombre}'"), o.numero(p[1], f"y del punto {i} de '{nombre}'")))
    limpio = [out[0]] + [q for a, q in zip(out, out[1:]) if math.hypot(q[0] - a[0], q[1] - a[1]) > 1e-6] if out else []
    if len(limpio) < minimo:
        raise o.ErrorOptimizacion(f"'{nombre}' necesita al menos {minimo} puntos distintos.")
    return limpio
