# -*- coding: utf-8 -*-
"""Comparar dos inventarios de `inventario_dibujo` (1.26.0, B-14.1): herramienta del puente `comparar_inventarios`.

Es la base de la prueba de réplica (`herramientas-dev/VALIDACION_126_REPLICA.md`, fase 9): se inventaría el dibujo de
referencia y su réplica, y esta comparación da, por tipo de objeto (ejes, ensamblajes, corredores, superficies, líneas
de muestreo, intersecciones), cuántos son iguales, cuáles son distintos (con la diferencia máxima), cuáles faltan en la
réplica y cuáles sobran.

Cómo se compara, sin saber de antemano la forma de cada lectura del plugin:
  - Los objetos de cada sección se emparejan por `nombre`. Dentro de un objeto se recorren todas sus claves; las listas
    de objetos se emparejan por su clave natural (`linea_base`+`indice` en regiones, `nombre`, `numero` en los PI, `n`
    en los PVI, `indice` en la definición de una superficie) y, si no tienen, por su posición.
  - Los números se comparan con la tolerancia que les toca por el nombre de su clave (TOLERANCIAS: progresivas, cotas,
    coordenadas y radios ±0,001; longitudes ±0,01; longitudes de espiral ±0,001; pendientes y peralte ±0,01 %;
    desplazamientos ±0,01; parámetros de ensamblaje ±0,0001; volúmenes ±0,5 %), que es la de la prueba de réplica. Los
    enteros (número de puntos, de PVI...) y los textos se comparan exactos; de los archivos, solo el nombre.
  - No se comparan los datos que cambian siempre entre dos dibujos: handles, tiempos, fechas, rutas, avisos y textos de
    progresiva (IGNORAR).

Solo lee dos archivos JSON: no llama a Civil 3D. Pura lógica, probada con pytest e inventarios inventados.
"""
from __future__ import annotations

import json
import math
import os

FORMATO = "arbamcp.inventario/1"
SECCIONES = ("ejes", "ensamblajes", "corredores", "superficies", "lineas_muestreo", "intersecciones")

# Tolerancias por defecto (VALIDACION_126_REPLICA.md). Todas absolutas, en unidades del dibujo o en %, salvo 'volumen',
# que es relativa (0,005 = 0,5 % del valor de la referencia).
TOLERANCIAS = {
    "progresiva": 0.001,
    "progresiva_peralte": 0.01,
    "cota": 0.001,
    "coordenada": 0.001,
    "radio": 0.001,
    "longitud": 0.01,
    "longitud_espiral": 0.001,
    "parametro_espiral": 0.001,
    "pendiente": 0.01,
    "angulo": 0.001,
    "desplazamiento": 0.01,
    "parametro": 0.0001,
    "volumen": 0.005,
    "otro": 0.001,
}

# Claves que no se comparan nunca (cambian entre dos dibujos aunque el diseño sea el mismo).
IGNORAR = {
    "handle", "id", "id_log", "ms", "ms_espera", "ms_ejecucion", "ms_puente", "fecha", "hora", "dibujo",
    "version_plugin", "ruta", "ruta_salida", "copia", "avisos", "aviso", "errores", "recuento", "secciones", "formato",
    "progresiva_texto", "progresiva_pc_texto", "progresiva_pt_texto", "deflexion_gms", "bytes", "primeros_errores",
}

_CLAVES_COORDENADA = {"x", "y", "min_x", "max_x", "min_y", "max_y", "este", "norte"}
_CLAVES_VOLUMEN = {"corte", "relleno", "neto", "corte_sin_ajustar", "relleno_sin_ajustar", "neto_sin_ajustar"}
_CLAVES_PROGRESIVA = {"inicio", "fin", "pk", "pk_principal", "pk_secundaria", "progresiva_inicial", "progresiva_final"}


class ErrorInventario(Exception):
    """Un inventario que no se puede leer o no tiene el formato de inventario_dibujo."""


# ---------------------------------------------------------------------------------------------- lectura
def leer(ruta: str) -> dict:
    """Lee un inventario de inventario_dibujo; error claro si no existe, no es JSON o es de otro formato."""
    if not ruta or not os.path.isfile(ruta):
        raise ErrorInventario(f"No existe el inventario '{ruta}'. Créalo con inventario_dibujo (ruta_salida).")
    try:
        with open(ruta, encoding="utf-8-sig") as f:
            datos = json.load(f)
    except (OSError, ValueError) as e:
        raise ErrorInventario(f"No se pudo leer '{ruta}' como JSON: {e}") from e
    if not isinstance(datos, dict) or datos.get("formato") != FORMATO:
        raise ErrorInventario(f"'{ruta}' no es un inventario de inventario_dibujo (formato {FORMATO}).")
    return datos


def tolerancias_con(pedidas) -> dict:
    """TOLERANCIAS con las pedidas encima (objeto o su texto JSON). Error si una clave no existe o no es un número >= 0."""
    t = dict(TOLERANCIAS)
    if pedidas in (None, "", {}):
        return t
    if isinstance(pedidas, str):
        try:
            pedidas = json.loads(pedidas)
        except ValueError as e:
            raise ErrorInventario(f"'tolerancias' no es JSON: {e}") from e
    if not isinstance(pedidas, dict):
        raise ErrorInventario("'tolerancias' debe ser un objeto, por ejemplo {\"cota\": 0.005}.")
    for k, v in pedidas.items():
        if k not in TOLERANCIAS:
            raise ErrorInventario(f"Tolerancia desconocida '{k}'. Válidas: {', '.join(TOLERANCIAS)}.")
        if isinstance(v, bool) or not isinstance(v, (int, float)) or v < 0 or not math.isfinite(v):
            raise ErrorInventario(f"La tolerancia '{k}' debe ser un número mayor o igual que 0.")
        t[k] = float(v)
    return t


# ---------------------------------------------------------------------------------------------- tolerancia de cada clave
def categoria(clave: str, ruta: str = "") -> str:
    """Categoría de tolerancia de un número por el nombre de su clave y, en algunos casos, por dónde está (ruta)."""
    c = (clave or "").lower()
    r = (ruta or "").lower()
    if c in _CLAVES_VOLUMEN:
        return "volumen"
    if ".parametros" in r or r.startswith("parametros") or "parametros_detalle" in r:
        return "parametro"
    if "espiral" in r or "espiral" in c:
        if "longitud" in c:
            return "longitud_espiral"
        if c in ("a", "parametro_a"):
            return "parametro_espiral"
    if "longitud" in c:
        return "longitud"
    if "radio" in c:
        return "radio"
    if "pendiente" in c or c.endswith("_pct") or ".pendientes" in r:
        return "pendiente"
    if "deflexion" in c or "angulo" in c or "azimut" in c:
        return "angulo"
    if "desplazamiento" in c or "ancho" in c or "offset" in c or "sobreancho" in c:
        return "desplazamiento"
    if "progresiva" in c or c in _CLAVES_PROGRESIVA:
        return "progresiva_peralte" if r.startswith("peralte") or ".peralte" in r else "progresiva"
    if "cota" in c or c in ("min_z", "max_z", "z", "elevacion"):
        return "cota"
    if c in _CLAVES_COORDENADA:
        return "coordenada"
    return "otro"


def _es_numero(v) -> bool:
    return isinstance(v, (int, float)) and not isinstance(v, bool)


def _es_entero(v) -> bool:
    return isinstance(v, int) and not isinstance(v, bool)


# ---------------------------------------------------------------------------------------------- comparación
# Claves naturales de los elementos de una lista, en orden de preferencia. Las progresivas no: dos listas que difieren
# en milímetros se emparejan mejor por posición que por un número que no coincide.
_CAMPOS_CLAVE = (("linea_base", "indice"), ("linea_base", "nombre"), ("nombre",), ("numero",), ("n",), ("indice",))


def _clave(e: dict, campos: tuple) -> str:
    return "/".join(str(e.get(c)) for c in campos)


def _campos_clave(*listas):
    """Los primeros campos que están en todos los elementos de todas las listas y no se repiten dentro de cada una; None
    si no hay (entonces se empareja por posición)."""
    if not all(l and all(isinstance(e, dict) for e in l) for l in listas):
        return None
    for campos in _CAMPOS_CLAVE:
        if all(all(c in e for c in campos) for l in listas for e in l):
            if all(len({_clave(e, campos) for e in l}) == len(l) for l in listas):
                return campos
    return None


class _Comparador:
    def __init__(self, tolerancias: dict, ignorar: set):
        self.t = tolerancias
        self.ignorar = ignorar
        self.diferencias = []      # las que superan la tolerancia
        self.maxima = 0.0          # mayor diferencia numérica vista (dentro o fuera de tolerancia)

    def valor(self, ruta: str, clave: str, a, b):
        if clave in self.ignorar:
            return
        if isinstance(a, dict) and isinstance(b, dict):
            for k in a:
                if k in self.ignorar:
                    continue
                if k not in b:
                    self.diferencias.append({"ruta": f"{ruta}.{k}".lstrip("."), "referencia": a[k], "replica": None, "falta_en_replica": True})
                else:
                    self.valor(f"{ruta}.{k}".lstrip("."), k, a[k], b[k])
            for k in b:
                if k not in a and k not in self.ignorar:
                    self.diferencias.append({"ruta": f"{ruta}.{k}".lstrip("."), "referencia": None, "replica": b[k], "sobra_en_replica": True})
            return
        if isinstance(a, list) and isinstance(b, list):
            self.lista(ruta, clave, a, b)
            return
        if _es_numero(a) and _es_numero(b):
            if _es_entero(a) and _es_entero(b) and categoria(clave, ruta) == "otro":
                if a != b:
                    self.diferencias.append({"ruta": ruta, "referencia": a, "replica": b, "diferencia": abs(a - b), "tolerancia": 0})
                    self.maxima = max(self.maxima, abs(a - b))
                return
            cat = categoria(clave, ruta)
            dif = abs(float(a) - float(b))
            tol = self.t[cat] * abs(float(a)) if cat == "volumen" else self.t[cat]
            self.maxima = max(self.maxima, dif)
            if dif > tol + 1e-12:
                self.diferencias.append({"ruta": ruta, "referencia": a, "replica": b, "diferencia": round(dif, 6),
                                         "tolerancia": round(tol, 6), "categoria": cat})
            return
        if clave == "archivo" and isinstance(a, str) and isinstance(b, str):
            if os.path.basename(a.replace("\\", "/")).lower() != os.path.basename(b.replace("\\", "/")).lower():
                self.diferencias.append({"ruta": ruta, "referencia": a, "replica": b})
            return
        if a != b:
            self.diferencias.append({"ruta": ruta, "referencia": a, "replica": b})

    def lista(self, ruta: str, clave: str, a: list, b: list):
        campos = _campos_clave(a, b)
        if campos is not None:
            da = {_clave(e, campos): e for e in a}
            db = {_clave(e, campos): e for e in b}
            for k, e in da.items():
                sub = f"{ruta}[{k}]"
                if k in db:
                    self.valor(sub, clave, e, db[k])
                else:
                    self.diferencias.append({"ruta": sub, "referencia": _resumen(e), "replica": None, "falta_en_replica": True})
            for k, e in db.items():
                if k not in da:
                    self.diferencias.append({"ruta": f"{ruta}[{k}]", "referencia": None, "replica": _resumen(e), "sobra_en_replica": True})
            return
        for i in range(max(len(a), len(b))):
            sub = f"{ruta}[{i}]"
            if i >= len(b):
                self.diferencias.append({"ruta": sub, "referencia": _resumen(a[i]), "replica": None, "falta_en_replica": True})
            elif i >= len(a):
                self.diferencias.append({"ruta": sub, "referencia": None, "replica": _resumen(b[i]), "sobra_en_replica": True})
            else:
                self.valor(sub, clave, a[i], b[i])


def _resumen(e):
    """Un elemento que falta o sobra, sin todo su contenido: su nombre o número, o el valor si es simple."""
    if isinstance(e, dict):
        for c in ("nombre", "numero", "n", "indice", "progresiva", "tipo"):
            if c in e:
                return {c: e[c]}
        return "{…}"
    if isinstance(e, list):
        return f"[{len(e)} elementos]"
    return e


def _por_nombre(objetos) -> dict:
    if not isinstance(objetos, list):
        return {}
    d = {}
    for i, o in enumerate(objetos):
        nombre = o.get("nombre") if isinstance(o, dict) else None
        d[str(nombre) if nombre is not None else f"#{i}"] = o
    return d


def comparar(referencia: dict, replica: dict, tolerancias=None, ignorar=None, max_diferencias: int = 50) -> dict:
    """Compara dos inventarios ya leídos. Devuelve 'pasa' (ningún objeto falta y ninguno es distinto más allá de la
    tolerancia), 'tabla' (por sección: iguales, distintos, diferencia_maxima, faltan, sobran) y 'detalle' (por sección,
    los nombres que faltan o sobran y, de cada objeto distinto, sus diferencias, hasta 'max_diferencias' por objeto)."""
    t = tolerancias_con(tolerancias)
    ign = set(IGNORAR)
    if ignorar:
        ign |= {ignorar} if isinstance(ignorar, str) else set(ignorar)
    secciones = [s for s in SECCIONES if s in referencia or s in replica]
    tabla, detalle = [], {}
    for s in secciones:
        ref, rep = _por_nombre(referencia.get(s)), _por_nombre(replica.get(s))
        faltan = [n for n in ref if n not in rep]
        sobran = [n for n in rep if n not in ref]
        iguales, distintos, maxima = 0, [], 0.0
        for n in ref:
            if n not in rep:
                continue
            c = _Comparador(t, ign)
            c.valor("", "", ref[n], rep[n])
            maxima = max(maxima, c.maxima)
            if c.diferencias:
                numericas = [d["diferencia"] for d in c.diferencias if "diferencia" in d]
                distintos.append({"nombre": n, "n_diferencias": len(c.diferencias),
                                  "diferencia_maxima": max(numericas) if numericas else None,
                                  "diferencias": c.diferencias[:max(1, int(max_diferencias))]})
            else:
                iguales += 1
        numericas = [d["diferencia_maxima"] for d in distintos if d["diferencia_maxima"] is not None]
        tabla.append({"tipo": s, "referencia": len(ref), "replica": len(rep), "iguales": iguales, "distintos": len(distintos),
                      "diferencia_maxima": round(max(numericas), 6) if numericas else None,
                      "diferencia_maxima_vista": round(maxima, 6), "faltan": len(faltan), "sobran": len(sobran)})
        detalle[s] = {"faltan_en_replica": faltan, "sobran_en_replica": sobran, "distintos": distintos}
    pasa = all(f["faltan"] == 0 and f["distintos"] == 0 for f in tabla)
    return {"ok": True, "pasa": pasa, "tabla": tabla, "texto": texto_tabla(tabla), "detalle": detalle, "tolerancias": t,
            "referencia": {k: referencia.get(k) for k in ("dibujo", "fecha", "version_plugin")},
            "replica": {k: replica.get(k) for k in ("dibujo", "fecha", "version_plugin")}}


def texto_tabla(tabla: list) -> str:
    """La tabla en Markdown, para el informe de la prueba de réplica."""
    filas = ["| Tipo | Referencia | Réplica | Iguales | Distintos | Diferencia máxima | Faltan | Sobran |",
             "|---|---|---|---|---|---|---|---|"]
    for f in tabla:
        dm = "" if f["diferencia_maxima"] is None else f"{f['diferencia_maxima']:g}"
        filas.append(f"| {f['tipo']} | {f['referencia']} | {f['replica']} | {f['iguales']} | {f['distintos']} | {dm} | {f['faltan']} | {f['sobran']} |")
    return "\n".join(filas)


def comparar_archivos(ruta_referencia: str, ruta_replica: str, tolerancias=None, ignorar=None, max_diferencias: int = 50,
                      ruta_salida: str | None = None) -> dict:
    """Lee los dos inventarios, los compara y, con 'ruta_salida', guarda el resultado completo en ese JSON."""
    r = comparar(leer(ruta_referencia), leer(ruta_replica), tolerancias, ignorar, max_diferencias)
    if ruta_salida:
        carpeta = os.path.dirname(os.path.abspath(ruta_salida))
        os.makedirs(carpeta, exist_ok=True)
        with open(ruta_salida, "w", encoding="utf-8") as f:
            json.dump(r, f, ensure_ascii=False, indent=1)
        r["ruta_salida"] = os.path.abspath(ruta_salida)
    return r
