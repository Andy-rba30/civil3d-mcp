# -*- coding: utf-8 -*-
"""interseccion con la norma (1.29.0): radios de los acuerdos de esquina de las Tablas 502.02 y 502.04 de la DG-2018,
triángulo de visibilidad, 502.07 y 502.12. Con la base de ejemplo (base_norma_ejemplo.py: un subconjunto de las tablas
de la 502) y un plugin falso con 'interseccion'.
"""
import json
import math

import pytest

import norma as n
import norma_interseccion as ni
from base_norma_ejemplo import crear_base
from conftest import ejecutar

HERRAMIENTA = "interseccion"
PARAMETROS = [
    {"name": "accion", "type": "string", "description": "proponer, crear o listar", "required": True},
    {"name": "principal", "type": "string", "description": "Eje principal"},
    {"name": "secundaria", "type": "string", "description": "Eje secundario"},
    {"name": "media_calzada_principal", "type": "number", "description": "m"},
    {"name": "media_calzada_secundaria", "type": "number", "description": "m"},
    {"name": "radio", "type": "number", "description": "Radio para todas"},
    {"name": "esquinas", "type": "json", "description": "Radios por esquina"},
    {"name": "rasante_principal", "type": "string", "description": "Rasante"},
    {"name": "rasante_secundaria", "type": "string", "description": "Rasante"},
    {"name": "dp_principal", "type": "number", "description": "Dp"},
    {"name": "dp_secundaria", "type": "number", "description": "Dp"},
    {"name": "nombre", "type": "string", "description": "Nombre base"},
    {"name": "parametros_norma", "type": "json", "description": "Del puente"},
    {"name": "simular", "type": "boolean", "description": "Simular"},
    {"name": "pedido", "type": "string", "description": "Pedido original del usuario"},
]
BASE_ARGS = {"accion": "proponer", "principal": "Eje 1", "secundaria": "Eje 2", "media_calzada_principal": 3.6,
             "media_calzada_secundaria": 3.0}


class PluginFalso:
    """Un cruce con dos esquinas de 90° y dos de 97° (esviado), y las pendientes de 502.12 si hay rasantes."""

    def __init__(self, servidor, angulos=(90.0, 97.0, 90.0, 97.0)):
        self.servidor = servidor
        self.angulos = angulos
        self.diferencias = (0.3, 2.5)
        self.giro_real = {}        # esquina → ángulo de giro real que devuelve con radios (ejes curvos, C1)
        self.comprobado = True     # False: la principal tiene peralte en el cruce (C2)
        servidor.herramienta(HERRAMIENTA, PARAMETROS, "Intersección a nivel de dos ejes.")
        servidor.respuestas[HERRAMIENTA] = self.responder

    def responder(self, cuerpo):
        a = cuerpo["args"]
        if a["accion"] == "listar":
            return {"ok": True, "tool": HERRAMIENTA, "id_log": "id-listar", "result": {"n": 0, "acuerdos": []}}
        esquinas = [{"esquina": i + 1, "etiqueta": f"esquina {i + 1}", "angulo_giro": g} for i, g in enumerate(self.angulos)]
        radios = {e["esquina"]: e for e in json.loads(a["esquinas"])} if a.get("esquinas") else {}
        for e in esquinas:
            if e["esquina"] in radios:
                e.update({k: v for k, v in radios[e["esquina"]].items() if k != "esquina"})
                e["angulo_giro_real"] = self.giro_real.get(e["esquina"], e["angulo_giro"])
        geo = {"principal": a["principal"], "secundaria": a["secundaria"], "esquinas": esquinas, "pendientes_502_12": []}
        if a.get("rasante_principal") and a.get("rasante_secundaria"):
            geo["pendientes_502_12"] = [{"rama": "adelante", "diferencia_pct": self.diferencias[0], "comprobado": self.comprobado},
                                        {"rama": "atras", "diferencia_pct": self.diferencias[1], "comprobado": self.comprobado}]
        if a["accion"] == "crear":
            return {"ok": True, "tool": HERRAMIENTA, "id_log": "id-crear",
                    "result": {"simulado": bool(a.get("simular")), "despues": {"existen": True, "propuesta": geo}}}
        return {"ok": True, "tool": HERRAMIENTA, "id_log": "id-proponer", "result": geo}


@pytest.fixture
def memoria(tmp_path, monkeypatch):
    carpeta = tmp_path / "memoria-firma"
    crear_base(str(carpeta))
    monkeypatch.setenv("MEMORIA_FIRMA_DIR", str(carpeta))
    return carpeta


@pytest.fixture
def plugin(servidor, puente, memoria):
    p = PluginFalso(servidor)
    ejecutar(puente.sincronizar_herramientas())
    return p


def llamar(puente, **args):
    return json.loads(ejecutar(puente.mcp.call_tool(HERRAMIENTA, {"args": args})).content[0].text)


def llamadas(servidor):
    return [c for c in servidor.llamadas if c["tool"] == HERRAMIENTA]


@pytest.fixture
def base(memoria):
    b = n.BaseNorma(n.localizar_base())
    yield b
    b.cerrar()


# ---------------------------------------------------------------------------------------------- funciones puras
def test_tangente_simple_y_tres_centros():
    assert ni.tangente({"radio": 15}, 90) == pytest.approx(15.0)
    a = math.acos(1 - 0.6 / 24)
    assert ni.tangente({"radio_extremo": 36, "radio_central": 12, "desplazamiento": 0.6}, 90) == \
        pytest.approx(12.6 + 24 * math.sin(a))
    # tres centros que no caben en un giro de 28°: 2α ≈ 34°
    assert ni.tangente({"radio_extremo": 60, "radio_central": 22.5, "desplazamiento": 1.65}, 28) is None
    assert ni.tangente({"radio_extremo": 12, "radio_central": 12, "desplazamiento": 0.6}, 90) is None   # M7


def test_clase_del_vehiculo(base):
    lista = {v["codigo"]: v for v in __import__("norma_sobreancho").vehiculos(base)}
    assert ni.clase_de(lista["VL"]) == "VL"
    assert ni.clase_de(lista["B2"]) == "VP"
    assert ni.clase_de(lista["T2S1"]) == "VA"


def filas(base):
    return base.filas("SELECT * FROM radios_interseccion_sin_canalizar ORDER BY orden")


def test_fila_exacta_simple_por_defecto_o_tres_centros(base):
    r = ni.radios_sin_canalizar(filas(base), "VP", 90.2, None)
    assert r["radios"] == {"radio": 15.0} and r["criterio"] == "fila del ángulo"
    r = ni.radios_sin_canalizar(filas(base), "VP", 90, "tres_centros")
    assert r["radios"] == {"radio_extremo": 36.0, "radio_central": 12.0, "desplazamiento": 0.6}
    # VA a 90°: la tabla no da curva simple → tres centros aunque se pida simple, con aviso
    r = ni.radios_sin_canalizar(filas(base), "VA", 90, "simple")
    assert r["radios"]["radio_extremo"] == 55.0 and any("no da curva simple" in x for x in r["avisos"])


def test_entre_filas_la_mas_exigente_con_aviso(base):
    """Auditoría 1.27.0, I2: entre dos filas, la del ángulo mayor (el giro más cerrado, la más exigente; PLAN_1.29, 502.05),
    sin interpolar y siempre con aviso; antes se tomaba la de mayor tangente, que no es la más holgada."""
    r = ni.radios_sin_canalizar(filas(base), "VP", 97, None)
    assert r["angulo_tabla"] == 105.0 and r["radios"] == {"radio_extremo": 30.0, "radio_central": 10.5, "desplazamiento": 0.9}
    assert any("no está en la T502.02" in a for a in r["avisos"])
    # VA entre 45° y 60°: la fila de 60° (tres centros), no la circular R 50 de 45° que la tabla ya no da a 60°
    r = ni.radios_sin_canalizar(filas(base), "VA", 50, None)
    assert r["angulo_tabla"] == 60.0 and r["radios"]["radio_extremo"] == 60.0


def test_un_cruce_dibujado_casi_recto_usa_la_fila_de_90(base):
    for angulo in (89.4, 90.6):
        r = ni.radios_sin_canalizar(filas(base), "VP", angulo, None)
        assert r["angulo_tabla"] == 90.0 and r["radios"] == {"radio": 15.0}, angulo


def test_la_curva_que_no_cabe_se_descarta(base):
    # VA a 28°: la fila de 45° (la más exigente); sus tres centros 60-30-60 con 0,90 m giran 2α ≈ 28,1° y no caben en
    # un giro de 28°: se usa la circular de esa fila (R 50), con aviso
    r = ni.radios_sin_canalizar(filas(base), "VA", 28, "tres_centros")
    assert r["angulo_tabla"] == 45.0 and r["radios"] == {"radio": 50.0}
    assert any("no cabe" in a for a in r["avisos"])
    assert ni.tangente({"radio_extremo": 60, "radio_central": 30, "desplazamiento": 0.9}, 28) is None


def test_curvas_de_enlace_con_la_fila_mas_exigente(base):
    """Auditoría 1.27.0, I10: V 100 y giro a 65 km/h → la última fila de la T502.05 (A 70), no la primera."""
    ctx = {"avisos": [], "velocidad_giro": 65.0, "peralte_giro": 0.0, "clase": "VP", "tipo": None, "control": None,
           "velocidad": 100.0, "velocidad_secundaria": 100.0}
    p = ni.proponer(base, ctx, {"esquinas": [{"esquina": 1, "angulo_giro": 90}]})
    assert p["curvas_de_enlace"]["a_clotoide_m"] == 70.0
    assert any("canalizadas" in a for a in p["avisos"])       # I11: la 502.04 es de intersecciones canalizadas


def test_angulo_menor_que_la_tabla(base):
    r = ni.radios_sin_canalizar(filas(base), "VL", 20, None)
    assert r["radios"] == {"radio": 18.0} and any("menor que el primero" in x for x in r["avisos"])


def test_tabla_502_04(base):
    f = base.filas("SELECT * FROM radios_interseccion_canalizada")
    r = ni.radio_canalizado(f, 32, 0.0)
    assert r["radios"] == {"radio": 40.0} and r["fila_velocidad"] == 35 and any("siguiente" in x for x in r["avisos"])
    assert ni.radio_canalizado(f, 30, 8.0)["radios"] == {"radio": 20.0}
    r = ni.radio_canalizado(f, 25, 8.0)
    assert r["radios"] == {"radio": 15.0} and any("peralte 8 %" in x for x in r["avisos"])


def test_dp_sin_interpolar(base):
    assert ni.dp(base, 60) == (85.0, None)
    v, aviso = ni.dp(base, 70)
    assert v == 185.0 and "siguiente" in aviso
    assert ni.dp(base, None) == (None, None)


# ---------------------------------------------------------------------------------------------- con el puente
def test_esquema_ampliado(servidor, puente, plugin):
    h = puente.mcp._tool_manager.get_tool(HERRAMIENTA)
    props = h.parameters["$defs"][f"{HERRAMIENTA}_Model"]["properties"]
    for c in ("vehiculo_diseno", "trafico_por_tipo", "velocidad_diseno", "velocidad_giro", "control", "tipo_acuerdo"):
        assert c in props
    assert "CON LA NORMA DG-2018" in h.description


def test_sin_norma_todo_igual(servidor, puente, plugin):
    r = llamar(puente, **{**BASE_ARGS, "radio": 12})
    assert len(llamadas(servidor)) == 1 and llamadas(servidor)[0]["args"]["radio"] == 12
    assert "propuesta_norma" not in r


def test_faltan_sin_llamar_a_civil3d(servidor, puente, plugin):
    r = llamar(puente, **BASE_ARGS, velocidad_diseno=60)
    assert r["ok"] is False and [f["dato"] for f in r["faltan"]] == ["vehiculo_diseno"]
    assert "VP" in r["faltan"][0]["valores_validos"]
    r = llamar(puente, **BASE_ARGS, vehiculo_diseno="XX9")
    assert r["faltan"][0]["dato"] == "vehiculo_diseno"
    r = llamar(puente, **BASE_ARGS, vehiculo_diseno="VP", control="semaforo", peralte_giro=4)
    assert {f["dato"] for f in r["faltan"]} == {"control", "peralte_giro"}
    assert llamadas(servidor) == []


def test_radio_con_norma_es_error(servidor, puente, plugin):
    r = llamar(puente, **{**BASE_ARGS, "radio": 12}, vehiculo_diseno="VP")
    assert r["ok"] is False and "no pases 'radio'" in r["error"] and llamadas(servidor) == []


def test_proponer_con_la_tabla_502_02(servidor, puente, plugin):
    r = llamar(puente, **BASE_ARGS, vehiculo_diseno="B2", velocidad_diseno=60, pedido="propón la intersección")
    ll = llamadas(servidor)
    assert [c["args"]["accion"] for c in ll] == ["proponer", "proponer"]
    assert "esquinas" not in ll[0]["args"] and ll[0]["args"]["pedido"] == "propón la intersección"
    enviadas = json.loads(ll[1]["args"]["esquinas"])
    assert enviadas[0] == {"esquina": 1, "radio": 15.0}
    pn = r["propuesta_norma"]
    assert pn["proyecto"]["clase_vehiculo"] == "VP" and "B2" in pn["proyecto"]["origen"]
    assert pn["dp"] == {"principal": 85.0, "secundaria": 85.0}
    assert ll[1]["args"]["dp_principal"] == 85.0
    assert json.loads(ll[1]["args"]["parametros_norma"])["tabla"] == "T502.02"
    textos = " ".join(pn["avisos"])
    assert "carriles de deceleración" in textos and "velocidad de la principal" in textos
    # 502.07: 60 km/h frente a un giro de 15 → curvas de enlace con A de la T502.05 (fila de 30 km/h)
    assert pn["curvas_de_enlace"]["a_clotoide_m"] == 20.0 and "curvas de enlace" in textos


def test_crear_pasa_los_radios_y_simular(servidor, puente, plugin):
    r = llamar(puente, **{**BASE_ARGS, "accion": "crear", "simular": True, "nombre": "Cruce 1"}, vehiculo_diseno="VA")
    ll = llamadas(servidor)
    # auditoría 1.27.0, C1: una lectura más con los radios (giro real) antes de crear
    assert [c["args"]["accion"] for c in ll] == ["proponer", "proponer", "crear"]
    assert all("simular" not in c["args"] and "nombre" not in c["args"] for c in ll[:2])
    assert ll[2]["args"]["simular"] is True and ll[2]["args"]["nombre"] == "Cruce 1"
    assert json.loads(ll[2]["args"]["esquinas"])[0] == {"esquina": 1, "radio_extremo": 55.0, "radio_central": 18.0,
                                                        "desplazamiento": 1.8}
    assert r["simulado"] is True and r["propuesta_norma"]["proyecto"]["clase_vehiculo"] == "VA"


def test_velocidad_de_giro_usa_la_502_04(servidor, puente, plugin):
    r = llamar(puente, **BASE_ARGS, vehiculo_diseno="VL", velocidad_giro=30, peralte_giro=8)
    enviadas = json.loads(llamadas(servidor)[1]["args"]["esquinas"])
    assert {e["radio"] for e in enviadas} == {20.0}
    assert r["propuesta_norma"]["esquinas"][0]["tabla"] == "T502.04"
    assert not any("carriles de deceleración" in a for a in r["propuesta_norma"]["avisos"])


def test_vehiculo_desde_el_trafico(servidor, puente, plugin):
    r = llamar(puente, **BASE_ARGS, trafico_por_tipo={"Auto": 900, "B2": 60, "T2S1": 30})
    pn = r["propuesta_norma"]["proyecto"]
    assert pn["clase_vehiculo"] == "VA" and "T2S1" in pn["origen"] and pn["vehiculo_desde_trafico"]["usado"] is True


def test_502_12_con_y_sin_control(servidor, puente, plugin):
    args = {**BASE_ARGS, "rasante_principal": "Rasante 1", "rasante_secundaria": "Rasante 2"}
    r = llamar(puente, **args, vehiculo_diseno="VP", control="ceda")
    p = r["propuesta_norma"]["pendientes_502_12"]
    assert [x["resultado"] for x in p] == ["Cumple", "No cumple"]
    assert any("502.12" in a for a in r["propuesta_norma"]["avisos"])
    r = llamar(puente, **args, vehiculo_diseno="VP")
    assert [x["resultado"] for x in r["propuesta_norma"]["pendientes_502_12"]] == ["Cumple con PARE y con CEDA",
                                                                                   "Cumple solo con PARE"]


def test_listar_no_usa_la_norma(servidor, puente, plugin):
    r = llamar(puente, accion="listar", vehiculo_diseno="VP")
    assert len(llamadas(servidor)) == 1 and "propuesta_norma" not in r


def test_base_sin_tablas_de_la_502(servidor, puente, plugin, memoria):
    crear_base(str(memoria), sin_tablas=("radios_interseccion_sin_canalizar",))
    r = llamar(puente, **BASE_ARGS, vehiculo_diseno="VP")
    assert r["ok"] is False and "tablas de intersecciones" in r["error"] and llamadas(servidor) == []


def test_eje_curvo_se_elige_con_el_giro_real(servidor, puente, plugin):
    """Auditoría 1.27.0, C1: si el giro real en las conexiones cambia de fila, el puente vuelve a elegir y a proponer."""
    plugin.giro_real = {1: 97.9}
    r = llamar(puente, **BASE_ARGS, vehiculo_diseno="VP")
    ll = llamadas(servidor)
    assert [c["args"]["accion"] for c in ll] == ["proponer", "proponer", "proponer"]
    assert json.loads(ll[2]["args"]["esquinas"])[0]["radio_extremo"] == 30.0     # fila de 105° (VP)
    e1 = r["propuesta_norma"]["esquinas"][0]
    assert e1["angulo_giro"] == 97.9 and any("giro real" in a for a in r["propuesta_norma"]["avisos"])


def test_502_12_sin_veredicto_con_peralte(servidor, puente, plugin):
    """Auditoría 1.27.0, C2: con peralte en la principal el plugin marca comprobado = false y no hay veredicto."""
    plugin.comprobado = False
    r = llamar(puente, **BASE_ARGS, rasante_principal="R1", rasante_secundaria="R2", vehiculo_diseno="VP", control="pare")
    assert {x["resultado"] for x in r["propuesta_norma"]["pendientes_502_12"]} == {"No comprobado (peralte en la principal)"}


def test_solo_algunas_esquinas_con_la_norma(servidor, puente, plugin):
    """Auditoría 1.27.0, I9: con la norma se pueden pedir solo algunas esquinas."""
    llamar(puente, **{**BASE_ARGS, "accion": "crear", "simular": True}, vehiculo_diseno="VP", solo_esquinas=[2, 4])
    final = llamadas(servidor)[-1]
    assert final["args"]["accion"] == "crear" and [e["esquina"] for e in json.loads(final["args"]["esquinas"])] == [2, 4]
    r = llamar(puente, **BASE_ARGS, vehiculo_diseno="VP", solo_esquinas=[7])
    assert r["ok"] is False and r["faltan"][0]["dato"] == "solo_esquinas"
