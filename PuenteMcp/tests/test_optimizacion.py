# -*- coding: utf-8 -*-
"""optimizar_geometria (1.26.0): rasante y planta que mueven menos tierra con la DG-2018 como restricción blanda. Con
la base de ejemplo (base_norma_ejemplo.py: Segunda Clase ondulada rural a 60 km/h, pendiente máxima 6 %, K 11 y 18,
Da 410 m) y terrenos sintéticos; la parte del dibujo, con un plugin falso (cota_superficie, listar_pis,
extension_superficie)."""
import asyncio
import json
import math
import random

import pytest

import norma as n
import optimizacion as o
import optimizacion_herramienta as oh
import optimizacion_planta as opl
import optimizacion_rasante as ora
from base_norma_ejemplo import crear_base

PROYECTO = {"velocidad_diseno": 60, "clasificacion": "Carretera de segunda clase", "orografia": "Ondulado",
            "ubicacion": "rural"}


@pytest.fixture
def memoria(tmp_path, monkeypatch):
    carpeta = tmp_path / "memoria-firma"
    crear_base(str(carpeta))
    monkeypatch.setenv("MEMORIA_FIRMA_DIR", str(carpeta))
    return carpeta


@pytest.fixture
def base(memoria):
    b = n.BaseNorma(n.localizar_base())
    yield b
    b.cerrar()


def contexto(base, tipo="rasante"):
    ctx, faltan = n.resolver_proyecto(base, tipo, PROYECTO)
    assert faltan == []
    return ctx


def loma(x):
    return 100 + 25 * math.exp(-((x - 500) / 180) ** 2) + 3 * math.sin(x / 60)


def rampa(x):   # 3 %, 10 % entre 400 y 600, 3 %
    return 100 + (0.03 * x if x < 400 else 12 + 0.10 * (x - 400) if x < 600 else 32 + 0.03 * (x - 600))


def estaciones(f, largo=1000.0, paso=20.0):
    s = [i * paso for i in range(int(largo / paso) + 1)]
    return s, [f(x) for x in s]


def opciones(**extra):
    op, _ = o.opciones({"esfuerzo": "rapido", **extra})
    return op


# ---------------------------------------------------------------------------------------------- piezas
def test_area_y_volumenes_de_la_seccion_simplificada():
    op = opciones()
    assert o.area(2.0, op) == (0.0, 10 * 2 + 1.5 * 4)       # relleno: b h + t h²
    assert o.area(-2.0, op) == (10 * 2 + 1.0 * 4, 0.0)      # corte
    corte, relleno = o.volumenes([0, 10, 20], [-1, -1, 1], op)
    assert corte == pytest.approx(0.5 * (11 + 11) * 10 + 0.5 * 11 * 10)
    assert relleno == pytest.approx(0.5 * 11.5 * 10)
    assert o.costo_tierras(100, 60, op) == pytest.approx(100 + 60 + 0.3 * 40)


def test_evolucion_diferencial_minimiza_y_nunca_empeora():
    rng = random.Random(3)
    f = lambda x: (x[0] - 2) ** 2 + (x[1] + 1) ** 2
    x, fx, evals = o.evolucion_diferencial(f, [0.0, 0.0], [-5, -5], [5, 5], rng, 20, 80)
    assert fx < 1e-3 and evals > 100
    x, fx, _ = o.evolucion_diferencial(f, [2.0, -1.0], [-5, -5], [5, 5], rng, 6, 1)
    assert fx == 0.0


def test_visibilidad_vertical_en_llano_y_tras_un_lomo():
    s = [i * 10.0 for i in range(101)]
    assert all(o.visibilidad_vertical(s, [100.0] * 101, 1.08, 1.08, 300))
    z = [100 + 10 * math.exp(-((x - 500) / 60) ** 2) for x in s]
    vis = o.visibilidad_vertical(s, z, 1.08, 1.08, 300)
    assert vis[0] is True and vis[30] is False     # desde 300 m el lomo de 500 tapa el objeto a 600


def test_a_pvis_recupera_una_poligonal():
    s = [i * 10.0 for i in range(31)]
    z = [100 + (0.02 * x if x <= 100 else 2 - 0.01 * (x - 100)) for x in s]
    pv = ora.a_pvis(s, z)
    assert [round(p["pk"], 6) for p in pv] == [0, 100, 300]
    assert pv[1]["cota"] == pytest.approx(102.0)


def test_parabola_simetrica_flecha_a_l_entre_8():
    lim = {"k_convexa": 10.0, "k_concava": 10.0, "a_sin_curva": 0.01}
    geo = ora.geometria([{"pk": 0, "cota": 100}, {"pk": 200, "cota": 104}, {"pk": 400, "cota": 100}], lim)
    assert geo[1]["convexa"] and geo[1]["L"] == 40     # K 10 × A 4 %
    z = ora.cotas([200.0], geo)[0]
    assert z == pytest.approx(104 - 0.04 * 40 / 8)    # e = A L / 8


def test_controles_y_sus_errores():
    c = ora.leer_controles('[{"pk": 300, "cota_min": 105}, {"pk": 600, "cota": 110, "tolerancia": 0.2}]', 0, 1000, 100, 120)
    assert [x["origen"] for x in c] == ["inicio", "final", "control 1", "control 2"]
    assert c[0]["cota_min"] == 99.5 and c[2]["cota_max"] == math.inf and c[3]["cota_min"] == pytest.approx(109.8)
    with pytest.raises(o.ErrorOptimizacion, match="fuera del eje"):
        ora.leer_controles([{"pk": 2000, "cota": 1}], 0, 1000, 100, 120)
    with pytest.raises(o.ErrorOptimizacion, match="necesita 'cota'"):
        ora.leer_controles([{"pk": 10}], 0, 1000, 100, 120)


def test_limites_de_la_norma(base):
    lim = o.limites(base, contexto(base))
    assert lim["pendiente_max"] == pytest.approx(0.06) and lim["pendiente_exc"] == pytest.approx(0.07)
    assert lim["adelantamiento"]["da_m"] == 410 and lim["adelantamiento"]["pct_minimo"] == 33
    assert lim["adelantamiento"]["altura_m"] == pytest.approx((410 / (20 * math.sqrt(195))) ** 2 / 2)
    assert lim["k_convexa"] > 10 and lim["k_concava"] > 10


# ---------------------------------------------------------------------------------------------- rasante
def _comprobar_cumple(alt, lim):
    assert alt["pendiente_max_pct"] <= lim["pendiente_max"] * 100 + 1e-6
    assert not [i for i in alt["incumplimientos"] if i["comprobacion"] != "Longitud con visibilidad de adelantar (%)"]


def test_rasante_sobre_una_loma_cumple_y_compensa(base):
    ctx = contexto(base)
    s, zt = estaciones(loma)
    lim = o.limites(base, ctx)
    ctr = ora.leer_controles(None, s[0], s[-1], zt[0], zt[-1])
    r = ora.optimizar(base, ctx, s, zt, lim, opciones(), ctr, 60)
    a = r["dura"]
    _comprobar_cumple(a, lim)
    assert abs(a["pvis"][0]["cota"] - zt[0]) <= 0.5 + 1e-6 and abs(a["pvis"][-1]["cota"] - zt[-1]) <= 0.5 + 1e-6
    m = a["movimiento_tierras"]
    assert abs(m["balance_m3"]) < 0.25 * (m["corte_m3"] + m["relleno_m3"])
    # mejor que la rasante recta entre los extremos
    recta = [zt[0] + (zt[-1] - zt[0]) * x / s[-1] for x in s]
    c, rl = o.volumenes(s, [a_ - b for a_, b in zip(recta, zt)], opciones())
    assert m["costo"] < o.costo_tierras(c, rl, opciones())


def test_rasante_en_rampa_ofrece_la_que_incumple_si_ahorra(base):
    ctx = contexto(base)
    s, zt = estaciones(rampa)
    lim = o.limites(base, ctx)
    op = opciones()
    ctr = ora.leer_controles(None, s[0], s[-1], zt[0], zt[-1])
    r = ora.optimizar(base, ctx, s, zt, lim, op, ctr, 60)
    _comprobar_cumple(r["dura"], lim)
    comp = o.comparar(r["dura"], r["blanda"], op)
    assert comp["ofrecer"] is True and comp["ahorro_pct"] >= 15
    assert any(i["comprobacion"] == "Pendiente máxima" for i in comp["incumplimientos_nuevos"])
    # con un umbral de ahorro del 99 % ya no se ofrece
    assert o.comparar(r["dura"], r["blanda"], {**op, "ahorro_minimo_pct": 99.0})["ofrecer"] is False


def test_rasante_respeta_un_control(base):
    ctx = contexto(base)
    s, zt = estaciones(loma)
    lim = o.limites(base, ctx)
    ctr = ora.leer_controles([{"pk": 500, "cota_max": 118}], s[0], s[-1], zt[0], zt[-1])
    r = ora.optimizar(base, ctx, s, zt, lim, opciones(), ctr, 60)
    geo = ora.geometria([{"pk": p["progresiva"], "cota": p["cota"]} for p in r["dura"]["pvis"]], lim)
    assert ora.cotas([500.0], geo)[0] <= 118 + 1e-6


def test_reconciliar_toma_la_blanda_si_no_incumple_mas():
    a = {"costo": 100, "incumplimientos": [{"comprobacion": "X"}]}
    b = {"costo": 80, "incumplimientos": [{"comprobacion": "X"}]}
    c, d = o.reconciliar(a, b)
    assert c["costo"] == 80 and d is None and c["norma"] == "dura"
    b2 = {"costo": 80, "incumplimientos": [{"comprobacion": "X"}, {"comprobacion": "Y"}]}
    assert o.reconciliar(a, b2) == (a, b2)
    assert [i["comprobacion"] for i in o.nuevos(a["incumplimientos"], b2["incumplimientos"])] == ["Y"]


# ---------------------------------------------------------------------------------------------- planta
def _malla(f, x0, y0, x1, y1, paso):
    nx, ny = int((x1 - x0) // paso) + 1, int((y1 - y0) // paso) + 1
    return opl.Malla({"xmin": x0, "ymin": y0, "paso": paso, "nx": nx, "ny": ny,
                      "cotas": [[f(x0 + i * paso, y0 + j * paso) for i in range(nx)] for j in range(ny)]})


def monte(x, y):
    return 100 + 0.02 * x + 30 * math.exp(-(((x - 1000) / 250) ** 2 + ((y - 500) / 200) ** 2))


def test_malla_interpola_y_fuera_es_none():
    m = _malla(lambda x, y: x + 2 * y, 0, 0, 100, 100, 10)
    assert m.cota(15, 25) == pytest.approx(65)
    assert m.cota(150, 10) is None


def test_camino_de_menor_costo_rodea_la_loma():
    m = _malla(monte, 0, 0, 2000, 1200, 20)
    c = opl.camino_menor_costo(m, (100, 500), (1900, 500), 0.06, 30)
    assert c[0] == (100, 500) and c[-1] == (1900, 500)
    medio = min(c, key=lambda p: abs(p[0] - 1000))
    assert abs(medio[1] - 500) > 150      # no cruza la cumbre


def test_douglas_peucker():
    pts = [(0, 0), (50, 1), (100, 0), (150, 60), (200, 120)]
    assert opl.douglas_peucker(pts, 5) == [(0, 0), (100, 0), (200, 120)]


def test_geometria_de_un_pi_a_90_grados():
    v = [(0, 0), (500, 0), (500, 500)]
    el = opl.elementos(v, [100.0])
    p = el["tabla"]["pis"][0]
    assert p["giro"] == "izquierda" and p["deflexion_grados"] == pytest.approx(90)
    assert p["tangente"] == pytest.approx(100) and el["longitud"] == pytest.approx(400 + 400 + 100 * math.pi / 2)
    mu = opl.muestrear(el["partes"], 10.0)
    assert mu[-1][0] == pytest.approx(el["longitud"]) and mu[-1][1:] == pytest.approx((500, 500))
    # un punto del arco está a R del centro (400, 100)
    arco = [q for q in mu if 400 < q[0] < 400 + 100 * math.pi / 2]
    assert all(math.hypot(x - 400, y - 100) == pytest.approx(100) for _, x, y in arco)


def test_radios_rapidos_con_la_norma(base):
    ctx = contexto(base, "alineamiento")
    npl = opl.NormaPlanta(base, ctx)
    radios, excesos = opl.radios_rapidos([(0, 0), (1000, 0), (2000, 600)], npl)
    assert radios[0] == pytest.approx(npl.necesidad(opl.deflexion((0, 0), (1000, 0), (2000, 600))[0], "izquierda")
                                      ["radio_minimo_norma"])
    assert excesos == []
    radios, excesos = opl.radios_rapidos([(0, 0), (60, 0), (60, 60)], npl)   # no cabe el mínimo
    assert excesos and excesos[0][0] == "radio"


# ---------------------------------------------------------------------------------------------- herramienta
class PluginFalso:
    def __init__(self, terreno, largo_eje=1000.0, unidades="Meters", ext=(0, 0, 2000, 1200)):
        self.terreno, self.largo, self.unidades, self.ext = terreno, largo_eje, unidades, ext
        self.llamadas = []

    async def __call__(self, tool, args, timeout):
        self.llamadas.append((tool, args))
        if tool == "listar_pis":
            return {"resultado": {"alineamiento": args["alineamiento"], "unidades": self.unidades, "pis": [],
                                  "inicio": {"progresiva": 0.0}, "fin": {"progresiva": self.largo}}, "id_log": "id-pis"}
        if tool == "extension_superficie":
            x0, y0, x1, y1 = self.ext
            return {"resultado": {"min_x": x0, "min_y": y0, "max_x": x1, "max_y": y1, "max_z": 200,
                                  "sistema_coordenadas": {"unidades": self.unidades}}}
        if tool == "cota_superficie":
            if "alineamiento" in args:
                a, b, p = args.get("desde", 0.0), args.get("hasta", self.largo), args["paso"]
                k = int(math.floor((b - a) / p + 1e-9))
                pks = [a + i * p for i in range(k + 1)]
                if b - pks[-1] > 1e-6:
                    pks.append(b)
                return {"resultado": {"filas": [{"pk": x, "x": x, "y": 0.0, "cotas": [self.terreno(x, 0.0)]} for x in pks]},
                        "id_log": "id-cotas"}
            if "malla" in args:
                m = json.loads(args["malla"])
                mm = _malla(self.terreno, m["xmin"], m["ymin"], m["xmax"], m["ymax"], m["paso"])
                return {"resultado": {"xmin": mm.xmin, "ymin": mm.ymin, "paso": mm.paso, "nx": mm.nx, "ny": mm.ny,
                                      "cotas": mm.z}}
            if "puntos" in args:
                return {"resultado": {"cotas": [self.terreno(x, y) for x, y in json.loads(args["puntos"])]}}
        return {"error": f"Herramienta desconocida: {tool}"}


def correr(plugin, **datos):
    return asyncio.run(oh.ejecutar_herramienta(plugin, {"esfuerzo": "rapido", "superficie": "Terreno", **datos}))


def test_herramienta_rasante(memoria):
    p = PluginFalso(lambda x, y: loma(x))
    r = correr(p, modo="rasante", alineamiento="Eje 1", pedido="optimiza la rasante", **PROYECTO)
    assert r["ok"] is True and r["modo"] == "rasante"
    pv = r["alternativas"]["cumple"]["crear_rasante"]["pvis"]
    assert pv[0]["progresiva"] == 0 and pv[-1]["progresiva"] == pytest.approx(1000)
    assert "longitud_curva" not in pv[0] and "longitud_curva" not in pv[-1]
    assert [t for t, _ in p.llamadas] == ["listar_pis", "cota_superficie"]
    assert all(a.get("pedido") == "optimiza la rasante" for _, a in p.llamadas)
    assert r["tramo"]["estaciones"] >= 3
    assert any("ancho_plataforma" in s for s in r["supuestos"])
    assert "Solo se leyó el dibujo" in r["nota"]
    json.dumps(r, allow_nan=False)    # JSON estándar (sin Infinity)


def test_herramienta_faltan_datos_no_lee_el_dibujo(memoria):
    p = PluginFalso(lambda x, y: loma(x))
    r = correr(p, modo="rasante", alineamiento="Eje 1", velocidad_diseno=60)
    assert r["ok"] is False and {f["dato"] for f in r["faltan"]} >= {"clasificacion", "orografia"}
    assert p.llamadas == []


@pytest.mark.parametrize("datos, error", [
    ({"modo": "otro"}, "'modo' debe ser"),
    ({"modo": "rasante", "superficie": None}, "Falta 'superficie'"),
    ({"modo": "rasante"}, "falta 'alineamiento'"),
    ({"modo": "planta"}, "pasa UNA guía"),
    ({"modo": "planta", "puntos_paso": [[0, 0], [1, 1]], "ruta": [[0, 0], [1, 1]]}, "pasa UNA guía"),
    ({"modo": "rasante", "alineamiento": "Eje 1", "esfuerzo": "maximo"}, "'esfuerzo' debe ser"),
])
def test_herramienta_errores_claros(memoria, datos, error):
    r = correr(PluginFalso(lambda x, y: loma(x)), **{**PROYECTO, **datos})
    assert r["ok"] is False and error in r["error"]


def test_herramienta_dibujo_que_no_esta_en_metros(memoria):
    r = correr(PluginFalso(lambda x, y: loma(x), unidades="Feet"), modo="rasante", alineamiento="Eje 1", **PROYECTO)
    assert r["ok"] is False and "no en metros" in r["error"]


def test_herramienta_planta_desde_puntos_de_paso(memoria):
    p = PluginFalso(monte)
    r = correr(p, modo="planta", puntos_paso=[[100, 500], [1900, 500]], tiempo_max_s=40, **PROYECTO)
    assert r["ok"] is True, r
    a = r["alternativas"]["cumple"]
    v = a["crear_alineamiento_desde_polilinea"]["vertices"]
    assert v[0] == [100, 500] and v[-1] == [1900, 500]
    assert len(a["radios_por_pi"]) == len(v) - 2
    assert a["crear_rasante"]["pvis"][-1]["progresiva"] == pytest.approx(a["longitud_m"], abs=0.01)
    herramientas = [t for t, _ in p.llamadas]
    assert herramientas[:2] == ["extension_superficie", "cota_superficie"] and "malla" in p.llamadas[1][1]
    assert all("puntos" in a_ for t, a_ in p.llamadas[2:])
    assert any(x["que"].startswith("Visibilidad en planta") for x in r["no_comprobado"])
    json.dumps(r, allow_nan=False)


def test_herramienta_planta_sigue_la_ruta_del_usuario(memoria):
    ruta = [[100, 500], [700, 520], [1000, 760], [1300, 520], [1900, 500]]
    r = correr(PluginFalso(monte), modo="planta", ruta=ruta, desvio_max_m=40, tiempo_max_s=40, **PROYECTO)
    assert r["ok"] is True, r
    a = r["alternativas"]["cumple"]
    assert a["desvio_medio_m"] is not None and a["costo_partes"]["desvio_de_la_ruta"] >= 0
    # el eje no se va al otro lado de la loma: pasa por el norte, como la ruta
    medio = min(a["vertices"], key=lambda q: abs(q[0] - 1000))
    assert medio[1] > 600


def test_registrada_como_herramienta_local(puente):
    import main
    assert "optimizar_geometria" in main.HERRAMIENTAS_LOCALES
    assert "optimizar_geometria" in {t.name for t in asyncio.run(main.mcp.list_tools())}


def test_rasante_larga_no_pierde_el_final_por_el_haz(base):
    """Un eje de 3 km ondulado: el haz se quedaba solo con estados que ya no llegaban a la cota final y la búsqueda
    respondía «No se encontró ninguna rasante». Las cotas posibles se acotan ahora con lo que llega a cada control."""
    ctx = contexto(base)
    s = [i * 20.0 for i in range(151)]
    zt = [100 + 20 * math.sin(x / 300) + 8 * math.sin(x / 70) for x in s]
    lim = o.limites(base, ctx)
    ctr = ora.leer_controles(None, s[0], s[-1], zt[0], zt[-1])
    r = ora.optimizar(base, ctx, s, zt, lim, opciones(), ctr, 60)
    _comprobar_cumple(r["dura"], lim)
    assert abs(r["dura"]["pvis"][-1]["cota"] - zt[-1]) <= 0.5 + 1e-6
