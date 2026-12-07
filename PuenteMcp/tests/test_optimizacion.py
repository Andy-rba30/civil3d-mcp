# -*- coding: utf-8 -*-
"""optimizar_geometria (1.28.0): rasante y planta que mueven menos tierra con la DG-2018 como restricción blanda. Con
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
    vis = o.visibilidad_vertical(s, [100.0] * 101, 1.08, 1.08, 300)
    # 1.26.0 (auditoría, I6): sin 300 m por delante no se sabe (None), ya no cuenta como visible
    assert all(vis[:71]) and vis[71:] == [None] * 30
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
    # 205.03: ojo 1,07 m y vehículo contrario 1,30 m (decisión del dueño, 30/11/2026: las de la norma)
    assert lim["adelantamiento"]["altura_ojo_m"] == 1.07 and lim["adelantamiento"]["altura_objeto_m"] == 1.30
    assert lim["adelantamiento"]["da_mas10_m"] == 485       # la de 70 km/h, para pendientes de más del 6 %
    assert lim["adelantamiento"]["longitud_max_sin"]["longitud_m"] == 2500   # T205.04, Segunda Clase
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
    # el costo lleva el término de balance (peso_balance 0,3)
    assert m["costo"] == pytest.approx(m["corte_m3"] + m["relleno_m3"] + 0.3 * abs(m["balance_m3"]), abs=1.0)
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


def test_un_control_incumplido_no_rompe_la_tabla():
    # validación 1.28.0 (06/12/2026), paso 11l: la fila «Cota pedida por el usuario» lleva como referencia el texto
    # «control del usuario» y tabla_markdown esperaba un dict: «Error interno ... AttributeError: 'str' object has no
    # attribute 'get'»
    lim = {"k_convexa": 10.0, "k_concava": 10.0, "a_sin_curva": 0.01}
    geo = ora.geometria([{"pk": 0, "cota": 100}, {"pk": 1000, "cota": 100}], lim)
    ctr = ora.leer_controles([{"pk": 513.37, "cota": 120.5}], 0, 1000, 100, 100)
    filas = ora.controles_incumplidos(geo, ctr)
    assert [f["comprobacion"] for f in filas] == ["Cota pedida por el usuario"]
    tabla = n.tabla_markdown(filas)
    assert "control del usuario" in tabla and "Cota pedida por el usuario" in tabla
    assert n.texto_referencia("control del usuario") == "control del usuario"


def test_la_pendiente_del_usuario_cuenta_en_la_verificacion(base):
    # validación 1.28.0 (06/12/2026), paso 6: con 'pendiente_maxima' 4, la «cumple» traía tramos de 5,068 % sin ningún
    # «No cumple», porque la verificación final solo comparaba con la T303.01 (6 % aquí)
    pu = {"pct": 4.0, "norma_pct": 6.0}
    f = n.fila("Tramo PVI 1–PVI 2", "Pendiente máxima", 5.068, 6, "%", n.MAXIMO, n.CUMPLE, "T303.01", "0+000 a 0+100")
    g = ora.con_pendiente_usuario(f, pu)
    assert g["resultado"] == n.NO_CUMPLE and g["valor_exigido"] == 4 and "del usuario: 4 %" in g["detalle"]["nota"]
    assert "del usuario: 4 %" in o.incumplimientos([g])[0]["nota"]
    assert f["resultado"] == n.CUMPLE                                   # no cambia la fila original
    assert ora.con_pendiente_usuario({**f, "valor_diseno": 3.5}, pu)["resultado"] == n.CUMPLE
    assert ora.con_pendiente_usuario(f, {"pct": 8.0, "norma_pct": 6.0}) is f      # la del usuario no afloja la norma
    assert ora.con_pendiente_usuario(f, None) is f
    ctx = contexto(base)
    s, zt = estaciones(loma)
    lim = o.limites(base, ctx, pendiente_usuario=4)
    ctr = ora.leer_controles(None, s[0], s[-1], zt[0], zt[-1])
    r = ora.optimizar(base, ctx, s, zt, lim, opciones(), ctr, 60)
    a = r["dura"]
    if not a.get("inevitables") and not a.get("sin_tiempo"):
        assert a["pendiente_max_pct"] <= 4 + 1e-6, a["pendiente_max_pct"]
    if r["blanda"] is not None and r["blanda"]["pendiente_max_pct"] > 4 + 1e-6:
        assert any(i["comprobacion"] == "Pendiente máxima" for i in r["blanda"]["incumplimientos"])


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
    que = [x["que"] for x in r["no_comprobado"]]
    # la de parada en curvas horizontales no se calcula nunca; la de adelantamiento en planta, sin despeje_lateral_m
    assert any(q.startswith("Visibilidad de parada en curvas horizontales") for q in que)
    assert any(q.startswith("Visibilidad de adelantamiento en planta") for q in que)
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


# ---------------------------------------------------------------------------------------------- auditoría 1.26.0
def llano(x):
    return 100.0


def test_c1_la_joroba_de_un_control_no_se_borra(base):
    """Terreno llano y un control cota_min 101,5 en la pk 300 (un paso de agua): la rasante pasa por encima, y si no,
    la respuesta lo dice; nunca cumple_todo con el control incumplido."""
    ctx = contexto(base)
    s, zt = estaciones(llano, 600)
    lim = o.limites(base, ctx)
    ctr = ora.leer_controles([{"pk": 300, "cota_min": 101.5}], s[0], s[-1], zt[0], zt[-1])
    r = ora.optimizar(base, ctx, s, zt, lim, opciones(), ctr, 60)
    geo = ora.geometria([{"pk": p["progresiva"], "cota": p["cota"]} for p in r["dura"]["pvis"]], lim)
    assert ora.cotas([300.0], geo)[0] >= 101.5 - ora.TOLERANCIA_CONTROL_M
    assert not [i for i in r["dura"]["incumplimientos"] if i["comprobacion"] == "Cota pedida por el usuario"]


def test_c1_un_control_incumplido_sale_como_incumplimiento():
    geo = ora.geometria([{"pk": 0, "cota": 100}, {"pk": 600, "cota": 100}],
                        {"k_convexa": 10, "k_concava": 10, "a_sin_curva": 0.01})
    filas = ora.controles_incumplidos(geo, [{"pk": 300, "cota_min": 101.5, "cota_max": math.inf, "origen": "control 1"}])
    assert len(filas) == 1 and filas[0]["resultado"] == n.NO_CUMPLE and filas[0]["valor_exigido"] == 101.5


def test_c1_la_joroba_entre_tangentes_casi_iguales_se_conserva(base):
    """Auditoría 2: con tangentes que difieren un poco (no iguales), la joroba del control también se perdía; ahora
    una de las variantes de paso a PVI la conserva o la reparación de los controles la recupera."""
    ctx = contexto(base)
    s, zt = estaciones(lambda x: 100 + 0.01 * x, 1000)
    lim = o.limites(base, ctx)
    ctr = ora.leer_controles([{"pk": 500, "cota_min": zt[25] + 1.5}], s[0], s[-1], zt[0], zt[-1])
    r = ora.optimizar(base, ctx, s, zt, lim, opciones(), ctr, 60)
    geo = ora.geometria([{"pk": p["progresiva"], "cota": p["cota"]} for p in r["dura"]["pvis"]], lim)
    assert ora.cotas([500.0], geo)[0] >= zt[25] + 1.5 - ora.TOLERANCIA_CONTROL_M


def test_c2_dos_controles_interiores_fuera_de_las_estaciones(base):
    ctx = contexto(base)
    s, zt = estaciones(loma)
    lim = o.limites(base, ctx)
    ctr = ora.leer_controles([{"pk": 250, "cota": 112.0, "tolerancia": 0.05}, {"pk": 730, "cota": 108.0, "tolerancia": 0.05}],
                             s[0], s[-1], zt[0], zt[-1])
    r = ora.optimizar(base, ctx, s, zt, lim, opciones(), ctr, 60)
    geo = ora.geometria([{"pk": p["progresiva"], "cota": p["cota"]} for p in r["dura"]["pvis"]], lim)
    for c in ctr:
        zc = ora.cotas([c["pk"]], geo)[0]
        fuera = not (c["cota_min"] - 0.006 <= zc <= c["cota_max"] + 0.006)
        # se cumple o, si no, la respuesta lo dice (nunca en silencio)
        assert not fuera or any(i["comprobacion"] == "Cota pedida por el usuario" for i in r["dura"]["incumplimientos"])
    assert all(c["cota_min"] - 0.006 <= ora.cotas([c["pk"]], geo)[0] <= c["cota_max"] + 0.006 for c in ctr[2:])


def test_n18_el_empalme_por_defecto_no_es_una_cota_del_usuario():
    ctr = ora.leer_controles(None, 0, 600, 100, 100)
    geo = ora.geometria([{"pk": 0, "cota": 103}, {"pk": 600, "cota": 100}], {"k_convexa": 10, "k_concava": 10, "a_sin_curva": 0.01})
    filas = ora.controles_incumplidos(geo, ctr)
    assert filas and filas[0]["comprobacion"].startswith("Empalme con el terreno")


def test_n2_el_desvio_con_paso_largo_no_sale_de_mas():
    v = [(0, 0), (2000, 0)]
    el = opl.elementos(v, [])
    eje = [(x, y) for _, x, y in opl.muestrear(el["partes"], 2.0)]
    for paso in (20, 24, 40, 50):
        guia = [(float(x), 0.0) for x in range(0, 2001, paso)]
        medio, maximo = opl.desvios(guia, eje)
        assert maximo < 1e-6, paso


def test_n3_con_poco_tiempo_no_da_error_antes_de_tiempo(base):
    ctx = contexto(base)
    s = [i * 20.0 for i in range(151)]
    zt = [100 + 20 * math.sin(x / 300) + 8 * math.sin(x / 70) for x in s]
    lim = o.limites(base, ctx)
    ctr = ora.leer_controles(None, s[0], s[-1], zt[0], zt[-1])
    op, _ = o.opciones({"esfuerzo": "normal"})
    # lo que importa (auditoría 2, N3): no rendirse antes de agotar el tiempo. Con 5 s puede no dar tiempo en una máquina
    # lenta (auditoría 3, M10): entonces el error solo vale si llega después de usar casi todo el tiempo
    import time as _t
    t0 = _t.perf_counter()
    try:
        r = ora.optimizar(base, ctx, s, zt, lim, op, ctr, 5)
        assert r["dura"] is not None
    except o.ErrorOptimizacion as e:
        assert "no dio tiempo" in str(e) and _t.perf_counter() - t0 >= 4.5


# Calidad (auditoría 2, N5): una batería fija de terrenos con esfuerzo «rapido». Valores de referencia del 30/11/2026
# (código de esta rama): si la búsqueda empeora más de un 10 % o aparecen incumplimientos, la prueba falla.
BATERIA = [("loma1k", 1000, 0, 56543 * 1.10, 0), ("t1_3k", 3000, 1, 1119 * 1.10, 0), ("t3_3k", 3000, 3, 950 * 1.10, 0)]


@pytest.mark.parametrize("nombre, largo, semilla, tope, inc", BATERIA)
def test_calidad_de_la_rasante_en_una_bateria_fija(base, nombre, largo, semilla, tope, inc):
    ctx = contexto(base)
    if nombre == "loma1k":
        f = loma
    else:
        rng = random.Random(semilla)
        a = [(rng.uniform(5, 25), rng.uniform(150, 600), rng.uniform(0, 6)) for _ in range(3)]
        f = lambda x: 100 + sum(A * math.sin(x / L + p) for A, L, p in a)
    s, zt = estaciones(f, largo)
    lim = o.limites(base, ctx)
    ctr = ora.leer_controles(None, s[0], s[-1], zt[0], zt[-1])
    r = ora.optimizar(base, ctx, s, zt, lim, opciones(), ctr, 30)
    assert r["dura"]["costo"] <= tope and len(r["dura"]["incumplimientos"]) <= inc


def test_c1_a_pvis_conserva_los_quiebres_entre_tangentes_iguales():
    s = [i * 20.0 for i in range(31)]
    z = [100 + (0.5 * (x - 260) / 20 if 260 < x <= 300 else 1.0 if 300 < x <= 320 else
                0.5 * (360 - x) / 20 if 320 < x < 360 else 0.0) for x in s]
    pv = ora.a_pvis(s, z)
    assert max(p["cota"] for p in pv) >= 101.0 - 1e-9


@pytest.mark.parametrize("extra", [{"cota_inicio": 100.05}, {"cota_inicio": 100.037},
                                   {"controles": [{"pk": 500, "cota": 101.234}]}])
def test_c2_una_cota_exacta_no_impide_la_rasante(base, extra):
    ctx = contexto(base)
    s, zt = estaciones(llano)
    lim = o.limites(base, ctx)
    ctr = ora.leer_controles(extra.get("controles"), s[0], s[-1], zt[0], zt[-1], extra.get("cota_inicio"))
    r = ora.optimizar(base, ctx, s, zt, lim, opciones(), ctr, 60)
    geo = ora.geometria([{"pk": p["progresiva"], "cota": p["cota"]} for p in r["dura"]["pvis"]], lim)
    for c in ctr:
        zc = ora.cotas([c["pk"]], geo)[0]
        assert c["cota_min"] - 0.006 <= zc <= c["cota_max"] + 0.006


class PluginRedondeo(PluginFalso):
    """Como Civil 3D: listar_pis redondea la progresiva final a 4 decimales; cota_superficie (MuestreoCotas) recorta un
    'hasta' que pasa del final menos de 1 mm y da error si pasa más; sin 'hasta' muestrea hasta el final real."""
    async def __call__(self, tool, args, timeout):
        if tool == "listar_pis":
            r = await super().__call__(tool, args, timeout)
            r["resultado"]["fin"]["progresiva"] = round(self.largo, 4)
            return r
        if tool == "cota_superficie" and args.get("alineamiento"):
            hasta = args.get("hasta", self.largo)
            if hasta > self.largo + 1e-3:
                self.llamadas.append((tool, args))
                return {"error": f"Error de Civil 3D: El rango 0-{hasta} queda fuera del eje"}
            args = {**args, "hasta": min(hasta, self.largo)}
        return await super().__call__(tool, args, timeout)


@pytest.mark.parametrize("largo", [831.32746, 831.32744])   # el redondeo sube (C3) y baja (auditoría 2, N1)
def test_c3_el_redondeo_de_la_progresiva_final_no_rompe_la_rasante(memoria, largo):
    p = PluginRedondeo(lambda x, y: loma(x), largo_eje=largo)
    r = correr(p, modo="rasante", alineamiento="Eje 1", **PROYECTO)
    assert r["ok"] is True, r
    pv = r["alternativas"]["cumple"]["crear_rasante"]["pvis"]
    assert all(b["progresiva"] - a["progresiva"] > 1.0 for a, b in zip(pv, pv[1:]))   # sin un último tramo de 0,04 mm
    assert r["tramo"]["paso"] > 1.0


def test_i1_si_cumplir_es_imposible_sale_la_que_menos_incumple(base):
    """Controles que obligan a un 8 % con la máxima del 6 %: ya no es error; 'cumple' es la que menos incumple."""
    ctx = contexto(base)
    s, zt = estaciones(llano, 800)
    lim = o.limites(base, ctx)
    ctr = ora.leer_controles([{"pk": 300, "cota": 100, "tolerancia": 0.05}, {"pk": 400, "cota": 108, "tolerancia": 0.05}],
                             s[0], s[-1], zt[0], zt[-1])
    op = opciones(altura_max_m=40)
    r = ora.optimizar(base, ctx, s, zt, lim, op, ctr, 60)
    assert r["dura"]["inevitables"] is True and r["dura"]["incumplimientos"]
    assert any("MENOS incumple" in a for a in r["avisos"])


def test_i2_sin_tiempo_para_la_blanda_se_dice(base):
    ctx = contexto(base)
    s, zt = estaciones(loma)
    lim = o.limites(base, ctx)
    ctr = ora.leer_controles(None, s[0], s[-1], zt[0], zt[-1])
    r = ora.optimizar(base, ctx, s, zt, lim, opciones(), ctr, 0.4)
    if r["blanda"] is None:
        assert r["motivo_blanda"] and "tiempo" in r["motivo_blanda"].lower() or "no encontró" in r["motivo_blanda"]
        comp = o.comparar(r["dura"], None, opciones(), r["motivo_blanda"])
        assert comp["motivo"] == r["motivo_blanda"]


def test_i3_el_desvio_se_mide_al_eje_con_curvas():
    # un PI a 90° con R 255: la poligonal pasa por el PI, el eje no (la flecha es R (√2 − 1) ≈ 105,6 m... a la bisectriz)
    v = [(0, 0), (500, 0), (500, 500)]
    el = opl.elementos(v, [255.0])
    eje = [(x, y) for _, x, y in opl.muestrear(el["partes"], 2.0)]
    medio, maximo = opl.desvios([(500.0, 0.0)], eje)
    assert maximo == pytest.approx(255 * (math.sqrt(2) - 1), abs=0.5)
    assert opl.distancia_a_polilinea((500.0, 0.0), v) == 0.0     # lo que se medía antes


def test_i3_la_ruta_del_usuario_avisa_si_el_eje_se_aleja(memoria):
    ruta = [[100, 500], [700, 520], [1000, 760], [1300, 520], [1900, 500]]
    r = correr(PluginFalso(monte), modo="planta", ruta=ruta, desvio_max_m=5, tiempo_max_s=40, **PROYECTO)
    assert r["ok"] is True, r
    a = r["alternativas"]["cumple"]
    assert a["desvio_max_real_m"] is not None
    if a["desvio_max_real_m"] > 5:
        assert any(i["comprobacion"] == "Desvío máximo de la ruta del usuario" for i in a["incumplimientos"])
        assert r["cumple_todo"] is False


def test_i4_el_punto_de_paso_se_comprueba_en_el_resultado(memoria):
    pts = [[100, 300], [700, 700], [1300, 300], [1900, 700]]
    r = correr(PluginFalso(monte), modo="planta", puntos_paso=pts, tiempo_max_s=40, **PROYECTO)
    assert r["ok"] is True, r
    a = r["alternativas"]["cumple"]
    v = a["crear_alineamiento_desde_polilinea"]["vertices"]
    el = opl.elementos([tuple(x) for x in v], a["radios_por_pi"])
    eje = [(x, y) for _, x, y in opl.muestrear(el["partes"], 2.0)]
    for k, p in enumerate(pts[1:-1], 1):
        d = opl.distancia_al_eje(tuple(p), eje)
        avisado = any(i["elemento"] == f"Punto de paso {k}" for i in a["incumplimientos"])
        assert d <= 5.0 + 0.05 or avisado


def test_i5_rasante_no_dice_que_no_comprueba_el_adelantamiento(memoria):
    r = correr(PluginFalso(lambda x, y: loma(x)), modo="rasante", alineamiento="Eje 1", despeje_lateral_m=6, **PROYECTO)
    assert r["ok"] is True
    assert not any(str(x.get("que")).startswith("Visibilidad de paso") for x in r["no_comprobado"])
    assert any("despeje_lateral_m" in a for a in r["avisos"])


def test_i5_con_despeje_la_parada_en_planta_sigue_sin_comprobar(memoria):
    r = correr(PluginFalso(monte), modo="planta", puntos_paso=[[100, 500], [1900, 500]], despeje_lateral_m=1000,
               tiempo_max_s=30, **PROYECTO)
    que = [x["que"] for x in r["no_comprobado"]]
    assert any(q.startswith("Visibilidad de parada en curvas horizontales") for q in que)
    assert not any(q.startswith("Visibilidad de adelantamiento en planta") for q in que)


def test_i6_un_tramo_corto_no_sale_cumple_con_todo_tapado(base):
    lim = o.limites(base, contexto(base))
    info = lim["adelantamiento"]
    s = [i * 10.0 for i in range(41)]                              # 400 m < Da 410
    z = [100 + 8 * math.exp(-((x - 200) / 60) ** 2) for x in s]
    r = o.porcentaje_adelantamiento(s, z, info)
    f = o.fila_adelantamiento(r, info, False)
    assert r["pct"] is None and f["resultado"] == n.AVISO
    s = [i * 10.0 for i in range(81)]                              # 800 m: se mide, pero es «Aviso» (< 3 km)
    z = [100 + 8 * math.exp(-((x - 400) / 60) ** 2) for x in s]
    r = o.porcentaje_adelantamiento(s, z, info)
    assert r["pct"] is not None and r["pct"] < 33 and o.fila_adelantamiento(r, info, False)["resultado"] == n.AVISO


def test_i7_nuevos_mira_el_sitio_y_el_valor():
    def inc(c, v, e, pk):
        return {"comprobacion": c, "valor": v, "exigido": e, "progresiva": pk}
    a = [inc("Pendiente máxima", 6.2, 6, "1+200.000 a 1+400.000")]
    b = [inc("Pendiente máxima", 7.0, 6, "0+400.000 a 0+600.000"), inc("Pendiente máxima", 6.2, 6, "1+200.000 a 1+400.000")]
    assert [x["progresiva"] for x in o.nuevos(a, b)] == ["0+400.000 a 0+600.000"]
    peor = [inc("Pendiente máxima", 9.0, 6, "1+200.000 a 1+400.000")]
    assert o.nuevos(a, peor) == peor
    cumple, blanda = {"costo": 100, "incumplimientos": a}, {"costo": 80, "incumplimientos": peor}
    assert o.reconciliar(cumple, blanda) == (cumple, blanda)


def test_i8_tercera_clase_las_reglas_extra_guian_la_busqueda(base):
    ctx = {**contexto(base), "tercera_clase": True}
    assert ora.reglas_extra(base, contexto(base)) is None
    assert callable(ora.reglas_extra(base, ctx))
    s, zt = estaciones(llano, 400)
    lim = o.limites(base, contexto(base))
    pv = [{"pk": 0, "cota": 100}, {"pk": 400, "cota": 100}]
    ctr = ora.leer_controles(None, 0, 400, 100, 100)
    falsa = lambda pvis: [{"resultado": n.NO_CUMPLE, "valor_diseno": 8, "valor_exigido": 6}]
    sin = ora.evaluar(pv, s, zt, lim, opciones(), ctr, "dura", 0)["costo"]
    con = ora.evaluar(pv, s, zt, {**lim, "_reglas_extra": falsa}, opciones(), ctr, "dura", 0)["costo"]
    assert con - sin >= o.PENALIZACION_DURA


def test_m3_cada_incumplimiento_tiene_que_compensar():
    op = opciones()
    cumple = {"costo": 100.0, "incumplimientos": []}
    blanda = {"costo": 80.0, "incumplimientos": [{"comprobacion": c, "valor": 1, "exigido": 1, "progresiva": None}
                                                 for c in ("A", "B", "C", "D", "E")]}
    comp = o.comparar(cumple, blanda, op)       # 20 % entre 5 = 4 % cada uno < 5 %
    assert comp["ofrecer"] is False and "cada uno" in comp["motivo"]



# ---------------------------------------------------------------------------------------------- 205.03 a 205.05 (30/11/2026)
def test_da_de_v_mas_10_en_pendientes_de_mas_del_6(base):
    info = o.limites(base, contexto(base))["adelantamiento"]
    s = [i * 10.0 for i in range(201)]
    llano = o._distancias(s, [100.0] * 201, info)
    empinado = o._distancias(s, [100 + 0.07 * x for x in s], info)
    assert set(llano) == {410.0} and set(empinado) == {485.0}


def test_la_t205_05_vale_en_tramos_de_mas_de_5_km(base):
    info = o.limites(base, contexto(base))["adelantamiento"]
    for largo, corto in ((4000, True), (5000, True), (6000, False)):
        s = [i * 20.0 for i in range(int(largo / 20) + 1)]
        r = o.porcentaje_adelantamiento(s, [100.0] * len(s), info)
        assert r["tramo_corto"] is corto, largo


def test_la_t205_04_longitud_maxima_sin_visibilidad(base):
    info = o.limites(base, contexto(base))["adelantamiento"]
    s = [i * 20.0 for i in range(301)]                           # 6 km
    # una sucesión de lomos de 6 m cada 300 m: nunca se ven 410 m por delante
    z = [100 + 6 * math.sin(2 * math.pi * x / 300) for x in s]
    r = o.porcentaje_adelantamiento(s, z, info)
    filas = o.filas_adelantamiento(r, info, False)
    f = next(x for x in filas if x["comprobacion"] == "Longitud máxima sin visibilidad de adelantar")
    assert r["tramo_mas_largo_sin_m"] > 2500 and f["resultado"] == n.NO_CUMPLE and f["valor_exigido"] == 2500
    llano = o.porcentaje_adelantamiento(s, [100.0] * len(s), info)
    f2 = next(x for x in o.filas_adelantamiento(llano, info, False)
              if x["comprobacion"] == "Longitud máxima sin visibilidad de adelantar")
    assert f2["resultado"] == n.CUMPLE



# ---------------------------------------------------------------------------------------------- auditoría 3
def test_i2_tercera_clase_pavimentada_tiene_la_t205_04(base):
    datos = {"velocidad_diseno": 60, "clasificacion": "Carretera de tercera clase", "orografia": "Ondulado",
             "ubicacion": "rural"}
    ctx_sin, _ = n.resolver_proyecto(base, "rasante", {**datos, "pavimentada": False})
    ctx_pav, _ = n.resolver_proyecto(base, "rasante", {**datos, "pavimentada": True})
    assert o.adelantamiento(base, ctx_sin)["longitud_max_sin"] is None          # Tercera Clase: la T205.04 no la trae
    assert o.adelantamiento(base, ctx_pav)["longitud_max_sin"]["longitud_m"] == 2500   # 101.05: reglas de Segunda


def test_m2_un_hueco_visible_corto_no_corta_la_t205_04():
    info = {"da_m": 400.0, "pct_minimo": 33.0, "altura_ojo_m": 1.07, "altura_objeto_m": 1.30,
            "longitud_max_sin": {"longitud_m": 2500.0}}
    s = [i * 20.0 for i in range(301)]
    # 6 km de lomos cada 200 m (nada visible) salvo una meseta de 60 m en medio
    z = [100 + (0.0 if 2980 <= x <= 3040 else 8 * math.sin(2 * math.pi * x / 200)) for x in s]
    r = o.porcentaje_adelantamiento(s, z, info)
    assert r["tramo_mas_largo_sin_m"] > 2500 and not r["cumple_longitud_sin"]


def test_la_t205_04_pesa_en_la_busqueda(base):
    lim = o.limites(base, contexto(base))
    s, zt = estaciones(llano, 6000)
    pv = [{"pk": 0, "cota": 100}, {"pk": 6000, "cota": 100}]
    ctr = ora.leer_controles(None, 0, 6000, 100, 100)
    lomos = [{"pk": x, "cota": 100 + (8 if k % 2 else 0)} for k, x in enumerate(range(0, 6001, 150))]
    lomos[-1]["cota"] = 100
    sin = ora.evaluar(lomos, s, zt, {**lim, "_unidad_adelantamiento": 0.0}, opciones(), ctr, "dura", 0)
    con = ora.evaluar(lomos, s, zt, {**lim, "_unidad_adelantamiento": 1000.0}, opciones(), ctr, "dura", 0)
    assert not con["adelantamiento"]["cumple_longitud_sin"] and con["costo"] > sin["costo"]
