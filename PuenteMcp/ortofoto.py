"""Comparar un eje con la vía existente sobre la ortofoto (1.25.0, bloque E, P§8): herramienta del puente.

Método que funcionó en obra el 29/11/2026 (precisión de ±0,2–0,4 m, suficiente para realinear dos ejes y medir anchos
de 6,3–7,2 m):
  1. Leer los JPG del mosaico con su archivo de mundo `.jgw` (seis líneas: A, D, B, E, C, F; X = A·col + B·fila + C,
     Y = D·col + E·fila + F, en las coordenadas del dibujo, por ejemplo WGS84 UTM).
  2. En cada progresiva, una franja perpendicular al eje de ±7 m (`semiancho`) y, en cada punto de la franja, la mediana
     del gris en 4 m (`ancho_mediana`) a lo largo del eje.
  3. Los bordes del asfalto son el gradiente más fuerte a cada lado; se centra la franja en el centro hallado y se repite
     (dos iteraciones); los anchos fuera de 5,8–7,7 m (`ancho_min`, `ancho_max`) se descartan.

Modos: `verificar` (cada `paso` m: bordes medidos respecto al eje, desviación del centro, ancho y si los bordes del diseño
—a `media_calzada` del eje— caen dentro del asfalto) y `trazar` (los centros medidos → Douglas-Peucker → los PI, con el
radio que mejor ajusta en cada uno; se devuelven como `vertices` y `radios_por_pi` para crear_alineamiento_desde_polilinea).

No usa Civil 3D salvo `pk_a_punto` del plugin (la posición y la normal del eje). Las ortofotos no se suben al
repositorio: las pruebas usan una imagen sintética. El ECW necesita GDAL con su controlador, que no está: solo JPG (o PNG
o TIF con su archivo de mundo).
"""
import glob
import math
import os
import statistics

EXTENSIONES = {".jpg": ".jgw", ".jpeg": ".jgw", ".png": ".pgw", ".tif": ".tfw", ".tiff": ".tfw"}
SEMIANCHO_M = 7.0
ANCHO_MEDIANA_M = 4.0
ANCHO_MIN_M = 5.8
ANCHO_MAX_M = 7.7
PASO_FRANJA_M = 0.1
ITERACIONES = 2
MAXIMO_PROGRESIVAS = 2000


class ErrorOrtofoto(Exception):
    pass


class Tesela:
    """Una imagen del mosaico con su archivo de mundo; la imagen se abre la primera vez que se lee."""

    def __init__(self, ruta_imagen: str, mundo: list[float]):
        self.ruta = ruta_imagen
        self.a, self.d, self.b, self.e, self.c, self.f = mundo
        det = self.a * self.e - self.b * self.d
        if abs(det) < 1e-15:
            raise ErrorOrtofoto(f"El archivo de mundo de {os.path.basename(ruta_imagen)} no es válido (determinante 0).")
        self._det = det
        self._img = None
        self.ancho = self.alto = None

    def _abrir(self):
        if self._img is None:
            from PIL import Image  # solo aquí: el puente arranca sin Pillow
            img = Image.open(self.ruta).convert("L")
            self._img = img
            self.ancho, self.alto = img.size
            self._px = img.load()
        return self._img

    def pixel(self, x: float, y: float) -> tuple[float, float]:
        dx, dy = x - self.c, y - self.f
        col = (self.e * dx - self.b * dy) / self._det
        fila = (-self.d * dx + self.a * dy) / self._det
        return col, fila

    def contiene(self, x: float, y: float) -> bool:
        self._abrir()
        col, fila = self.pixel(x, y)
        return 0 <= col <= self.ancho - 1 and 0 <= fila <= self.alto - 1

    def gris(self, x: float, y: float) -> float | None:
        """Gris (0–255) en (x, y), con interpolación bilineal; None fuera de la imagen."""
        self._abrir()
        col, fila = self.pixel(x, y)
        if not (0 <= col <= self.ancho - 1 and 0 <= fila <= self.alto - 1):
            return None
        c0, f0 = int(math.floor(col)), int(math.floor(fila))
        c1, f1 = min(c0 + 1, self.ancho - 1), min(f0 + 1, self.alto - 1)
        tc, tf = col - c0, fila - f0
        p = self._px
        arriba = p[c0, f0] * (1 - tc) + p[c1, f0] * tc
        abajo = p[c0, f1] * (1 - tc) + p[c1, f1] * tc
        return arriba * (1 - tf) + abajo * tf


def leer_mundo(ruta: str) -> list[float]:
    with open(ruta, encoding="utf-8", errors="replace") as f:
        valores = [float(l.strip().replace(",", ".")) for l in f if l.strip()]
    if len(valores) < 6:
        raise ErrorOrtofoto(f"El archivo de mundo {os.path.basename(ruta)} debe tener 6 líneas (A, D, B, E, C, F).")
    return valores[:6]


class Mosaico:
    """Las imágenes de una carpeta que tienen archivo de mundo."""

    def __init__(self, carpeta: str):
        if not os.path.isdir(carpeta):
            raise ErrorOrtofoto(f"No existe la carpeta del mosaico: {carpeta}")
        self.teselas = []
        for ruta in sorted(glob.glob(os.path.join(carpeta, "*"))):
            base, ext = os.path.splitext(ruta)
            mundo = EXTENSIONES.get(ext.lower())
            if mundo is None:
                if ext.lower() == ".ecw":
                    continue
                continue
            for candidato in (base + mundo, base + mundo.upper(), ruta + "w"):
                if os.path.exists(candidato):
                    self.teselas.append(Tesela(ruta, leer_mundo(candidato)))
                    break
        if not self.teselas:
            ecw = glob.glob(os.path.join(carpeta, "*.ecw")) + glob.glob(os.path.join(carpeta, "*.ECW"))
            extra = " Hay ECW, pero leerlos necesita GDAL con su controlador ECW, que no está: expórtalos a JPG con su .jgw." if ecw else ""
            raise ErrorOrtofoto(f"La carpeta {carpeta} no tiene imágenes JPG, PNG o TIF con su archivo de mundo (.jgw...).{extra}")
        self._ultima = None

    def gris(self, x: float, y: float) -> float | None:
        if self._ultima is not None:
            g = self._ultima.gris(x, y)
            if g is not None:
                return g
        for t in self.teselas:
            g = t.gris(x, y)
            if g is not None:
                self._ultima = t
                return g
        return None


# ---------------------------------------------------------------------------------------------- bordes
def perfil_transversal(mosaico, p, normal, centro, semiancho, ancho_mediana, paso=PASO_FRANJA_M):
    """Gris mediano en cada desplazamiento t (de centro − semiancho a centro + semiancho) a lo largo de la normal
    'normal' (unitaria, a la derecha del eje) desde el punto 'p' del eje; la mediana se toma en 'ancho_mediana' m a lo
    largo del eje. Devuelve [(t, gris | None)]."""
    tangente = (-normal[1], normal[0])
    n = int(round(semiancho / paso))
    pasos_u = max(1, int(round(ancho_mediana / 0.25)))
    salida = []
    for k in range(-n, n + 1):
        t = centro + k * paso
        valores = []
        for j in range(pasos_u + 1):
            u = -ancho_mediana / 2 + j * ancho_mediana / pasos_u
            g = mosaico.gris(p[0] + normal[0] * t + tangente[0] * u, p[1] + normal[1] * t + tangente[1] * u)
            if g is not None:
                valores.append(g)
        salida.append((t, statistics.median(valores) if valores else None))
    return salida


def bordes(perfil, centro):
    """Desplazamientos del gradiente más fuerte a cada lado de 'centro' (izquierda: t < centro, derecha: t > centro)."""
    mejor_i = mejor_d = None
    for k in range(1, len(perfil) - 1):
        (t0, g0), (t, _), (t1, g1) = perfil[k - 1], perfil[k], perfil[k + 1]
        if g0 is None or g1 is None:
            continue
        g = abs(g1 - g0)
        if t < centro - 0.3 and (mejor_i is None or g > mejor_i[1]):
            mejor_i = (t, g)
        if t > centro + 0.3 and (mejor_d is None or g > mejor_d[1]):
            mejor_d = (t, g)
    return (mejor_i[0] if mejor_i else None), (mejor_d[0] if mejor_d else None)


def medir(mosaico, p, normal, semiancho=SEMIANCHO_M, ancho_mediana=ANCHO_MEDIANA_M, ancho_min=ANCHO_MIN_M,
          ancho_max=ANCHO_MAX_M, iteraciones=ITERACIONES) -> dict:
    """Bordes del asfalto en un punto del eje: {borde_izq, borde_der, centro, ancho, valido, motivo} (desplazamientos
    con signo respecto al eje, negativo a la izquierda)."""
    centro = 0.0
    izq = der = None
    for _ in range(iteraciones + 1):
        perfil = perfil_transversal(mosaico, p, normal, centro, semiancho, ancho_mediana)
        if all(g is None for _, g in perfil):
            return {"borde_izq": None, "borde_der": None, "centro": None, "ancho": None, "valido": False,
                    "motivo": "fuera del mosaico"}
        izq, der = bordes(perfil, centro)
        if izq is None or der is None:
            return {"borde_izq": izq, "borde_der": der, "centro": None, "ancho": None, "valido": False,
                    "motivo": "no se encontró un borde a cada lado"}
        centro = (izq + der) / 2
    ancho = der - izq
    valido = ancho_min <= ancho <= ancho_max
    return {"borde_izq": round(izq, 3), "borde_der": round(der, 3), "centro": round(centro, 3), "ancho": round(ancho, 3),
            "valido": valido, "motivo": None if valido else f"ancho {round(ancho, 2)} m fuera de {ancho_min}–{ancho_max} m"}


def progresivas(desde: float, hasta: float, paso: float) -> list[float]:
    if paso <= 0 or hasta <= desde:
        raise ErrorOrtofoto("'paso' debe ser mayor que 0 y 'hasta' mayor que 'desde'.")
    n = int(math.floor((hasta - desde) / paso + 1e-9))
    l = [desde + i * paso for i in range(n + 1)]
    if hasta - l[-1] > 1e-6:
        l.append(hasta)
    if len(l) > MAXIMO_PROGRESIVAS:
        raise ErrorOrtofoto(f"Salen {len(l)} progresivas (máximo {MAXIMO_PROGRESIVAS}): usa un 'paso' mayor o un tramo más corto.")
    return l


def verificar(mosaico, muestras: list[dict], media_calzada: float | None = None, **parametros) -> dict:
    """'muestras' = [{pk, x, y, nx, ny}] (punto del eje y su normal a la derecha). Devuelve filas y resumen."""
    filas = []
    for m in muestras:
        r = medir(mosaico, (m["x"], m["y"]), (m["nx"], m["ny"]), **parametros)
        fila = {"pk": round(m["pk"], 3), **r}
        if media_calzada is not None and r["valido"]:
            fila["diseno_dentro"] = r["borde_izq"] <= -media_calzada + 1e-9 and r["borde_der"] >= media_calzada - 1e-9
        filas.append(fila)
    validas = [f for f in filas if f["valido"]]
    resumen = {"muestras": len(filas), "validas": len(validas)}
    if validas:
        desv = [abs(f["centro"]) for f in validas]
        resumen.update({"desviacion_media": round(sum(desv) / len(desv), 3), "desviacion_maxima": round(max(desv), 3),
                        "ancho_medio": round(sum(f["ancho"] for f in validas) / len(validas), 3),
                        "ancho_minimo": min(f["ancho"] for f in validas), "ancho_maximo": max(f["ancho"] for f in validas)})
        if media_calzada is not None:
            fuera = [f["pk"] for f in validas if not f.get("diseno_dentro")]
            resumen["diseno_fuera_del_asfalto"] = fuera
    return {"filas": filas, "resumen": resumen}


# ---------------------------------------------------------------------------------------------- trazar
def douglas_peucker(puntos: list[tuple[float, float]], tolerancia: float) -> list[tuple[float, float]]:
    if len(puntos) < 3:
        return list(puntos)
    (x0, y0), (x1, y1) = puntos[0], puntos[-1]
    dx, dy = x1 - x0, y1 - y0
    largo = math.hypot(dx, dy) or 1e-12
    peor, indice = -1.0, 0
    for i in range(1, len(puntos) - 1):
        d = abs(dy * (puntos[i][0] - x0) - dx * (puntos[i][1] - y0)) / largo
        if d > peor:
            peor, indice = d, i
    if peor <= tolerancia:
        return [puntos[0], puntos[-1]]
    izq = douglas_peucker(puntos[:indice + 1], tolerancia)
    der = douglas_peucker(puntos[indice:], tolerancia)
    return izq[:-1] + der


def ajustar_circulo(puntos: list[tuple[float, float]]) -> float | None:
    """Radio del círculo que mejor ajusta los puntos (mínimos cuadrados algebraicos de Kåsa); None si están en línea."""
    if len(puntos) < 3:
        return None
    mx = sum(p[0] for p in puntos) / len(puntos)
    my = sum(p[1] for p in puntos) / len(puntos)
    u = [p[0] - mx for p in puntos]
    v = [p[1] - my for p in puntos]
    suu = sum(a * a for a in u); svv = sum(b * b for b in v); suv = sum(a * b for a, b in zip(u, v))
    suuu = sum(a ** 3 for a in u); svvv = sum(b ** 3 for b in v)
    suvv = sum(a * b * b for a, b in zip(u, v)); svuu = sum(b * a * a for a, b in zip(u, v))
    det = suu * svv - suv * suv
    if abs(det) < 1e-9:
        return None
    uc = (svv * (suuu + suvv) - suv * (svvv + svuu)) / (2 * det)
    vc = (suu * (svvv + svuu) - suv * (suuu + suvv)) / (2 * det)
    r = math.sqrt(uc * uc + vc * vc + (suu + svv) / len(puntos))
    return r if r < 1e5 else None


def trazar(mosaico, muestras: list[dict], tolerancia_dp: float = 0.5, **parametros) -> dict:
    """Los centros del asfalto medidos → Douglas-Peucker → PI; el radio de cada PI, el que mejor ajusta los centros
    entre los puntos medios de sus dos tangentes. Devuelve {vertices, radios_por_pi, centros, avisos}."""
    centros, avisos = [], []
    for m in muestras:
        r = medir(mosaico, (m["x"], m["y"]), (m["nx"], m["ny"]), **parametros)
        if not r["valido"]:
            avisos.append(f"pk {round(m['pk'], 3)}: {r['motivo']}")
            continue
        centros.append((m["x"] + m["nx"] * r["centro"], m["y"] + m["ny"] * r["centro"]))
    if len(centros) < 2:
        raise ErrorOrtofoto("Menos de 2 centros válidos: no se puede trazar. Revisa la carpeta, el tramo y los anchos (avisos).")
    vertices = douglas_peucker(centros, tolerancia_dp)
    radios = []
    for i in range(1, len(vertices) - 1):
        a = ((vertices[i - 1][0] + vertices[i][0]) / 2, (vertices[i - 1][1] + vertices[i][1]) / 2)
        b = ((vertices[i][0] + vertices[i + 1][0]) / 2, (vertices[i][1] + vertices[i + 1][1]) / 2)
        # los centros de la zona de la curva, sin los que están sobre las tangentes (sesgarían el radio)
        cerca = [c for c in centros if _entre(c, a, vertices[i], b)
                 and _dist_recta(c, a, vertices[i]) > 0.05 and _dist_recta(c, vertices[i], b) > 0.05]
        r = ajustar_circulo(cerca)
        radios.append(round(r, 1) if r else 0)
        if not r:
            avisos.append(f"PI {i}: no se pudo ajustar un radio (pocos puntos o en línea): 0 = sin curva.")
    return {"vertices": [[round(x, 3), round(y, 3)] for x, y in vertices], "radios_por_pi": radios,
            "centros": len(centros), "avisos": avisos}


def _entre(c, a, pi, b) -> bool:
    """El punto c cae en el triángulo de los puntos medios a, b y el PI (la zona de la curva)."""
    def lado(p, q, r):
        return (q[0] - p[0]) * (r[1] - p[1]) - (q[1] - p[1]) * (r[0] - p[0])
    d1, d2, d3 = lado(a, pi, c), lado(pi, b, c), lado(b, a, c)
    neg = d1 < 0 or d2 < 0 or d3 < 0
    pos = d1 > 0 or d2 > 0 or d3 > 0
    return not (neg and pos)


def _dist_recta(c, p, q) -> float:
    dx, dy = q[0] - p[0], q[1] - p[1]
    largo = math.hypot(dx, dy) or 1e-12
    return abs(dy * (c[0] - p[0]) - dx * (c[1] - p[1])) / largo
