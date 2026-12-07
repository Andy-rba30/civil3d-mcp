# -*- coding: utf-8 -*-
"""crear_bordes_calzada con velocidad_diseno (1.21.0): el puente calcula el sobreancho de cada curva con la DG-2018
(302.09) y llama al plugin con esos ensanchamientos. Con la base de ejemplo (base_norma_ejemplo.py, esquema de la base
1.2 de la tarea 6.4: L de los vehículos de la T202.01 y algunas filas reales de la T302.20; el resto de EJEMPLO) y un
plugin falso con listar_pis y la herramienta.
"""
import json
import math

import pytest

import norma as n
import norma_sobreancho as ns
from base_norma_ejemplo import crear_base
from conftest import ejecutar

HERRAMIENTA = "crear_bordes_calzada"
PARAMETROS = [
    {"name": "eje", "type": "string", "description": "Eje", "required": True},
    {"name": "desplazamiento", "type": "number", "description": "Media calzada (> 0)", "required": True},
    {"name": "nombre_izquierdo", "type": "string", "description": "Nombre del borde izquierdo"},
    {"name": "nombre_derecho", "type": "string", "description": "Nombre del borde derecho"},
    {"name": "estilo", "type": "string", "description": "Estilo"},
    {"name": "ensanchamientos", "type": "json", "description": "Ensanchamientos"},
    {"name": "simular", "type": "boolean", "description": "Simular"},
    {"name": "pedido", "type": "string", "description": "Pedido original del usuario"},
]
PROYECTO = {"velocidad_diseno": 60, "numero_carriles": 2, "ancho_calzada": 7.2, "vehiculo_diseno": "B2"}
L_B2, L_VL = 10.55, 4.30   # T202.01 (DG-2018), l_frontal_eje_trasero_m
# los de la base de ejemplo con L de la tabla (los articulados la calculan, P6 c) y, desde 1.28.0, los camiones rígidos del
# Green Book (SU-9 y SU-12), que la T202.01 no tiene (decisión del dueño del 30/11/2026)
# y, desde la decisión del 30/11/2026, el C2 y el C3 con la envolvente del RNV (L = longitud máxima − 3,50 m)
CON_L = ["VL", "B2", "B3-1", "B4-1", "C2", "C3", "SU-9", "SU-12"]


def curva(numero, giro, radio, pc, pt):
    return {"numero": numero, "tipo": "curva", "tiene_curva": True, "giro": giro, "radio": radio,
            "progresiva_pc": pc, "progresiva_pt": pt, "progresiva": (pc + pt) / 2}


# Ejes de prueba (progresivas genéricas): el Eje 1 es el de las validaciones (dos curvas de R = 80).
EJES = {
    "Eje 1": {"fin": 831.3274, "pis": [curva(1, "izquierda", 80, 220, 345.6637), curva(2, "derecha", 80, 485.6637, 611.3274)]},
    "Eje grande": {"fin": 1000, "pis": [curva(1, "derecha", 300, 300, 500)]},
    "Eje juntas": {"fin": 1000, "pis": [curva(1, "izquierda", 80, 200, 300), curva(2, "izquierda", 100, 350, 450)]},
    "Eje inicio": {"fin": 500, "pis": [curva(1, "izquierda", 80, 20, 120)]},
    # Vía de baja velocidad (30 y 40 km/h) con curvas cerradas de R = 25 y 30 m (requisito de la orquestadora: el XML de
    # criterios que usa hoy el dueño no funciona a 30 km/h).
    "Eje cerrado": {"fin": 600, "pis": [curva(1, "izquierda", 25, 200, 239.2699), curva(2, "derecha", 30, 400, 447.1239)]},
    # Casos de control de la 6.4 (caso 8, B2) a 60 km/h: R = 400 (fila real de la T302.20) y R = 700 (Sa < 0,40).
    "Eje control": {"fin": 3000, "pis": [curva(1, "izquierda", 400, 500, 900), curva(2, "derecha", 700, 1500, 2100)]},
    "Eje espiral": {"fin": 800, "pis": [{"numero": 1, "tipo": "AlignmentSCS", "tiene_curva": False, "giro": "izquierda",
                                         "aviso": "tipo no soportado todavía"}, curva(2, "derecha", 80, 400, 500)]},
}


class PluginFalso:
    def __init__(self, servidor):
        self.servidor = servidor
        self.unidades = "Meters"
        servidor.herramienta(HERRAMIENTA, PARAMETROS, "Crea los bordes de calzada de un eje.")
        servidor.respuestas[HERRAMIENTA] = self.crear
        servidor.respuestas["listar_pis"] = self.listar_pis

    def crear(self, cuerpo):
        a = cuerpo["args"]
        ens = json.loads(a["ensanchamientos"]) if a.get("ensanchamientos") else []
        simulado = bool(a.get("simular"))
        indice = len(self.servidor.llamadas) - 1
        despues = {"eje": a["eje"], "existe_izquierdo": True, "existe_derecho": True,
                   "izquierdo": {"nombre": a["eje"] + " - Borde izq", "desplazamiento_nominal": -a["desplazamiento"],
                                 "ensanchamientos": [e for e in ens if e["borde"] == "izquierdo"]},
                   "derecho": {"nombre": a["eje"] + " - Borde der", "desplazamiento_nominal": a["desplazamiento"],
                               "ensanchamientos": [e for e in ens if e["borde"] == "derecho"]}}
        resultado = {"simulado": simulado, "herramienta": HERRAMIENTA, "cambios": ["existe_izquierdo", "existe_derecho"],
                     "antes": {"existe_izquierdo": False, "existe_derecho": False}, "despues": despues}
        if not simulado:
            resultado["copia"] = {"ruta": "C:\\Proyectos\\prueba\\backups\\prueba.dwg"}
        return {"ok": True, "tool": HERRAMIENTA, "id_log": f"id-bordes-{indice}", "ms": 9, "result": resultado}

    def listar_pis(self, cuerpo):
        nombre = cuerpo["args"]["alineamiento"]
        eje = EJES.get(nombre)
        if eje is None:
            return {"ok": False, "error": f"No existe el alineamiento '{nombre}'. Usa listar_alineamientos.", "id_log": "id-no"}
        tabla = {"alineamiento": nombre, "unidades": self.unidades, "longitud": eje["fin"],
                 "inicio": {"progresiva": 0.0}, "fin": {"progresiva": eje["fin"]}, "numero_pi": len(eje["pis"]),
                 "pis": eje["pis"], "avisos": []}
        return {"ok": True, "tool": "listar_pis", "id_log": "id-listar-pis", "result": tabla}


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


def crear(puente, **args):
    texto = ejecutar(puente.mcp.call_tool(HERRAMIENTA, {"args": args})).content[0].text
    return json.loads(texto)


def llamadas(servidor):
    return [c["tool"] for c in servidor.llamadas]


def enviados(servidor):
    """Los ensanchamientos que el puente pasó al plugin en la última llamada a crear_bordes_calzada."""
    ultima = [c for c in servidor.llamadas if c["tool"] == HERRAMIENTA][-1]
    return ultima["args"], json.loads(ultima["args"]["ensanchamientos"])


def sa(carriles, radio, l, v):
    return carriles * (radio - math.sqrt(radio * radio - l * l)) + v / (10 * math.sqrt(radio))


# ---------------------------------------------------------------------------------------------- sin la norma
def test_sin_velocidad_todo_igual_que_antes(servidor, puente, plugin):
    args = {"eje": "Eje 1", "desplazamiento": 3.6, "simular": True, "pedido": "crea los bordes"}
    r = crear(puente, **args)
    assert servidor.llamadas == [{"tool": HERRAMIENTA, "args": args, "timeout_s": 120}]
    assert r["simulado"] is True and "propuesta_norma" not in r


def modelo(puente):
    herramienta = puente.mcp._tool_manager.get_tool(HERRAMIENTA)
    return herramienta, herramienta.parameters["$defs"][f"{HERRAMIENTA}_Model"]


def test_esquema_ampliado(servidor, puente, plugin):
    herramienta, m = modelo(puente)
    assert set(ns.CAMPOS_PROYECTO) <= set(m["properties"])
    assert m["required"] == ["eje"], "desplazamiento deja de ser obligatorio"
    assert "Con 'velocidad_diseno' no hace falta" in m["properties"]["desplazamiento"]["description"]
    assert "CON LA NORMA DG-2018" in herramienta.description and "302.09" in herramienta.description


def test_no_se_amplia_si_el_plugin_cambia_sus_parametros(servidor, puente):
    servidor.herramienta(HERRAMIENTA, [p for p in PARAMETROS if p["name"] != "ensanchamientos"], "Bordes")
    ejecutar(puente.sincronizar_herramientas())
    _, m = modelo(puente)
    assert "velocidad_diseno" not in m["properties"] and "desplazamiento" in m["required"]
    assert ns.campos_que_chocan([{"name": "vehiculo_diseno"}]) == ["vehiculo_diseno"]
    assert not ns.se_puede_ampliar(PARAMETROS + [{"name": "numero_carriles"}])


def test_las_tres_ampliaciones_con_la_forma_comun(servidor, puente, memoria):
    """AMPLIACIONES_NORMA tiene una sola forma (módulo, manejador) para el eje (1.19.0), el peralte (1.20.0) y los bordes
    (1.21.0); cada módulo publica CAMPOS y PARAMETROS_OPCIONALES."""
    import norma_alineamiento as ne
    import norma_interseccion as ni
    import norma_peralte as np_
    # 1.29.0: interseccion (ningún parámetro del plugin pasa a ser opcional)
    esperado = {"crear_alineamiento_desde_polilinea": (ne, puente._crear_eje_con_norma, {"radio"}),
                "aplicar_peralte": (np_, puente._aplicar_peralte_con_norma, {"curvas"}),
                HERRAMIENTA: (ns, puente._crear_bordes_con_norma, {"desplazamiento"}),
                "interseccion": (ni, puente._interseccion_con_norma, set())}
    assert set(puente.AMPLIACIONES_NORMA) == set(esperado)
    for nombre, (modulo, manejador, opcionales) in esperado.items():
        assert puente.AMPLIACIONES_NORMA[nombre] == (modulo, manejador)
        assert set(modulo.PARAMETROS_OPCIONALES) == opcionales and modulo.CAMPOS


# ---------------------------------------------------------------------------------------------- cálculo
def test_formula_y_sus_terminos():
    f = ns.sobreancho_formula(2, 80, L_B2, 60)
    assert f["termino_geometrico"] == pytest.approx(2 * (80 - math.sqrt(6400 - L_B2 ** 2)))
    assert f["termino_velocidad"] == pytest.approx(60 / (10 * math.sqrt(80)))
    assert f["sobreancho"] == pytest.approx(sa(2, 80, L_B2, 60))
    with pytest.raises(ValueError, match="no es mayor que L"):
        ns.sobreancho_formula(2, 10, L_B2, 60)


def test_control_de_la_f46():
    """El control de la F46 de la base 1.2: n = 2, R = 60, L = 10,55, V = 40 → 2,386."""
    assert round(ns.sobreancho_formula(2, 60, L_B2, 40)["sobreancho"], 3) == 2.386


@pytest.mark.parametrize("velocidad, radio, esperado, se_aplica", [
    (30, 25, 5.27, True), (30, 30, 4.38, True), (40, 60, 2.39, True), (60, 400, 0.58, True), (60, 700, 0.39, False)])
def test_casos_de_control_de_la_6_4(velocidad, radio, esperado, se_aplica):
    """normas/casos_prueba, caso 8 (B2, n = 2): Sa de la F46 sin factor y si pasa del mínimo de 0,40 m."""
    f = ns.sobreancho_formula(2, radio, L_B2, velocidad)
    assert round(f["sobreancho"], 2) == esperado
    assert n.cumple(f["sobreancho"], ns.SOBREANCHO_MINIMO_M, n.MINIMO) is se_aplica


def test_el_termino_de_velocidad_es_el_de_la_norma():
    """V / (10 √R) de la DG-2018 (302.09), no 0,05·V/√R: a 30 km/h y R = 25 da 0,6 m, no 0,3."""
    f = ns.sobreancho_formula(1, 25, L_VL, 30)
    assert f["termino_velocidad"] == pytest.approx(0.6)
    assert f["termino_velocidad"] != pytest.approx(0.05 * 30 / math.sqrt(25))


def test_dos_curvas_en_el_borde_interior_sin_factor_por_defecto(servidor, puente, plugin):
    """P5, opción F (decidida por el dueño el 20/11/2026): sin reduccion_t30220 se aplica Sa entero, aunque la calzada
    sea de 7,20 m y el radio esté en la T302.20. Antes (opción A) se aplicaba el factor por defecto: cambio pedido."""
    r = crear(puente, eje="Eje 1", simular=True, pedido="bordes con sobreancho", **PROYECTO)
    # 1.24.1: el puente lee también el peralte del eje (aquí el plugin falso no lo tiene: sigue con 40 m)
    assert llamadas(servidor) == ["listar_pis", "listar_peralte", HERRAMIENTA]
    args, ens = enviados(servidor)
    assert args["desplazamiento"] == pytest.approx(3.6)
    assert args["simular"] is True and args["pedido"] == "bordes con sobreancho"
    for campo in ns.CAMPOS_PROYECTO:
        assert campo not in args
    entero = round(sa(2, 80, L_B2, 60), 4)
    assert ens == [
        {"borde": "izquierdo", "progresiva_inicial": 220, "progresiva_final": 345.6637, "sobreancho": entero,
         "longitud_transicion": 40},
        {"borde": "derecho", "progresiva_inicial": 485.6637, "progresiva_final": 611.3274, "sobreancho": entero,
         "longitud_transicion": 40},
    ]
    p = r["propuesta_norma"]
    assert r["simulado"] is True and r["id_log"].startswith("id-bordes")
    assert p["seccion"] == "302.09" and p["formula"] == ns.FORMULA and p["formula_referencia"].startswith("F46")
    assert p["desplazamiento"] == 3.6 and p["desplazamiento_origen"] == "ancho_calzada / 2"
    assert p["longitud_transicion"] == 40 and p["longitud_transicion_origen"].startswith("por defecto")
    assert p["proyecto"]["l_m"] == L_B2 and p["proyecto"]["vehiculo_diseno"] == "B2"
    assert p["proyecto"]["vehiculo_nombre"] == "Ómnibus de dos ejes (B2)"
    assert p["proyecto"]["referencia_vehiculo"].startswith("T202.01")
    assert p["proyecto"]["reduccion_t30220"] is False
    c1 = p["curvas"][0]
    assert c1["borde"] == "izquierdo" and c1["se_aplica"] is True
    assert c1["sobreancho_sin_factor"] == c1["sobreancho"] == entero
    # El factor se informa (calzada de 7,20 m y V ≤ 80), pero no se aplica: la respuesta da Sa con factor para comparar.
    assert c1["factor_reduccion"]["valor"] == 0.5 and c1["factor_reduccion"]["referencia"].startswith("T302.20")
    assert c1["factor_reduccion"]["como"] == "fila de 80 m"
    assert c1["sobreancho_con_factor"] == round(sa(2, 80, L_B2, 60) * 0.5, 4)   # factor de EJEMPLO 0,5 para R = 80
    assert c1["reduccion_aplicada"] is False and c1["piso_0_40"] is False
    assert "Sa entero, sin factor: P5, opción F" in c1["manda"] and "× factor" not in c1["manda"]
    assert "Sin reducción (por defecto, P5 opción F)" in c1["nota_factor"]
    assert c1["ensanchamiento"]["pis"] == [1]
    assert p["curvas"][1]["borde"] == "derecho"
    pendientes = p["pendiente_de_decision"]
    assert [x["id"] for x in pendientes] == ["P4", "P5", "P6", "P7", "P8"]
    assert all(x["opcion_usada"] for x in pendientes)
    # 1.25.0: P6 (L del T3S3) y P7 (sin sobreancho bajo 0,40 m) los decidió el dueño el 29/11/2026
    assert [(x["id"], x["a_confirmar"]) for x in pendientes] == [("P4", True), ("P5", False), ("P6", False),
                                                                  ("P7", False), ("P8", True)]
    p5 = pendientes[1]
    assert p5["a_confirmar"] is False and p5["opcion"] == "F" and p5["decidida"] == "por el dueño el 20/11/2026"
    assert [(x["punto"], x["a_confirmar"]) for x in p5["puntos_a_confirmar"]] == [("a", True), ("b", False)]
    assert "opcional" in p5["puntos_a_confirmar"][0]["texto"] and "0,40 m" in p5["puntos_a_confirmar"][1]["texto"]
    assert p5["referencia"].startswith("T302.20") and pendientes[3]["referencia"].startswith("R302.09.03-2")
    assert "Sin redondear" in p["nota_redondeo"]
    assert p["lecturas"] == {"listar_pis": "id-listar-pis"}


def test_dos_curvas_con_la_reduccion_pedida(servidor, puente, plugin):
    """Con reduccion_t30220 = true, calzada de 7,20 m y V ≤ 80: Sa × factor de la T302.20 (fila exacta de 80 m)."""
    r = crear(puente, eje="Eje 1", simular=True, reduccion_t30220=True, **PROYECTO)
    args, ens = enviados(servidor)
    assert "reduccion_t30220" not in args
    reducido = round(sa(2, 80, L_B2, 60) * 0.5, 4)
    assert [e["sobreancho"] for e in ens] == [reducido, reducido]
    p = r["propuesta_norma"]
    assert p["proyecto"]["reduccion_t30220"] is True
    c1 = p["curvas"][0]
    assert c1["sobreancho_sin_factor"] == round(sa(2, 80, L_B2, 60), 4)
    assert c1["sobreancho_con_factor"] == c1["sobreancho"] == reducido
    assert c1["reduccion_aplicada"] is True and c1["piso_0_40"] is False and "nota_factor" not in c1
    assert "× factor 0.5 de la T302.20" in c1["manda"] and "(reduccion_t30220, P5 opción F)" in c1["manda"]
    assert not any("Pediste reduccion_t30220" in a for a in p["avisos"])


@pytest.mark.parametrize("reduccion", [False, True])
@pytest.mark.parametrize("velocidad", [30, 40])
def test_baja_velocidad_con_curvas_cerradas(servidor, puente, plugin, velocidad, reduccion):
    """30 y 40 km/h con R = 25 y 30 m (B2): la F46 con V / (10 √R), dentro del rango de la figura 302.18B (sin aviso
    de velocidad). Por defecto Sa entero (P5, opción F); con la reducción, R = 25 usa su fila (EJEMPLO 0,75) y R = 30,
    entre las filas de 25 y 80 m, el factor mayor de las dos (0,75), sin interpolar."""
    r = crear(puente, eje="Eje cerrado", simular=True, reduccion_t30220=reduccion,
              **{**PROYECTO, "velocidad_diseno": velocidad})
    _, ens = enviados(servidor)
    p = r["propuesta_norma"]
    assert not any("figura 302.18B" in a for a in p["avisos"])
    c25, c30 = p["curvas"]
    assert c25["termino_velocidad"] == round(velocidad / (10 * math.sqrt(25)), 4)
    assert c25["termino_geometrico"] == round(2 * (25 - math.sqrt(25 * 25 - L_B2 ** 2)), 4)
    assert c25["sobreancho_sin_factor"] == round(sa(2, 25, L_B2, velocidad), 4)
    assert c25["factor_reduccion"]["valor"] == 0.75 and c25["factor_reduccion"]["como"] == "fila de 25 m"
    assert c30["factor_reduccion"]["valor"] == 0.75 and c30["factor_reduccion"]["radio_tabla"] == 25
    assert c30["factor_reduccion"]["como"].startswith("entre las filas de 25 y 80 m: el factor mayor")
    for c, radio in ((c25, 25), (c30, 30)):
        assert c["sobreancho_con_factor"] == round(sa(2, radio, L_B2, velocidad) * 0.75, 4)
        assert c["reduccion_aplicada"] is reduccion
        assert c["sobreancho"] == round(sa(2, radio, L_B2, velocidad) * (0.75 if reduccion else 1), 4)
    if velocidad == 30:
        assert round(c25["sobreancho_sin_factor"], 2) == 5.27 and round(c30["sobreancho_sin_factor"], 2) == 4.38   # 6.4
    assert [(e["borde"], e["progresiva_inicial"], e["progresiva_final"], e["sobreancho"]) for e in ens] == [
        ("izquierdo", 200, 239.2699, c25["sobreancho"]), ("derecho", 400, 447.1239, c30["sobreancho"])]
    assert all(e["longitud_transicion"] == 40 for e in ens)


def test_control_a_60_kmh_con_r_400_y_700(servidor, puente, plugin):
    """Por defecto (P5, opción F): R = 400 da Sa = 0,58 entero y se aplica; el factor 0,07 de la T302.20 (fila real,
    posible errata) se informa: Sa × 0,07 = 0,04 (desde 1.25.0 ya no se sube a 0,40: decisión del dueño). R = 700:
    Sa = 0,39 < 0,40, no se aplica y se avisa (P7). Antes (opción A) R = 400 se reducía por defecto y no se aplicaba."""
    r = crear(puente, eje="Eje control", simular=True, **PROYECTO)
    _, ens = enviados(servidor)
    assert [(e["borde"], round(e["sobreancho"], 2)) for e in ens] == [("izquierdo", 0.58)]
    c400, c700 = r["propuesta_norma"]["curvas"]
    assert round(c400["sobreancho_sin_factor"], 2) == 0.58 and c400["sobreancho"] == round(sa(2, 400, L_B2, 60), 4)
    assert c400["factor_reduccion"]["valor"] == 0.07 and "Posible errata" in c400["factor_reduccion"]["nota"]
    assert c400["factor_reduccion"]["producto"] == round(sa(2, 400, L_B2, 60) * 0.07, 4)
    assert c400["sobreancho_con_factor"] == round(sa(2, 400, L_B2, 60) * 0.07, 4)
    assert c400["se_aplica"] is True and c400["reduccion_aplicada"] is False
    assert round(c700["sobreancho"], 2) == 0.39 and c700["se_aplica"] is False
    # 700 m pasa de la última fila de la tabla de ejemplo (450 m, real): su factor, 0,08, con el aviso de posible errata
    assert c700["factor_reduccion"]["valor"] == 0.08 and "por encima de la última fila" in c700["factor_reduccion"]["como"]
    assert "Posible errata" in c700["factor_reduccion"]["nota"] and "nota_factor" not in c700
    assert "menor de 0,40 m" in c700["motivo"] and "(P7)" in c700["motivo"]
    assert any("PI 2: Sa = " in a and "menor de 0,40 m" in a for a in r["propuesta_norma"]["avisos"])


def test_control_a_60_kmh_con_la_reduccion_y_el_piso(servidor, puente, plugin):
    """Con reduccion_t30220: R = 400 da Sa × 0,07 = 0,04. Hasta la 1.24.1 subía al piso de 0,40 m; desde la 1.25.0
    (decisión del dueño del 29/11/2026, P5 punto b y P7) por debajo de 0,40 m no se pone sobreancho: ningún
    ensanchamiento. R = 700 sigue sin aplicarse: Sa = 0,39 < 0,40 (P7)."""
    r = crear(puente, eje="Eje control", simular=True, reduccion_t30220=True, **PROYECTO)
    _, ens = enviados(servidor)
    assert ens == []
    c400, c700 = r["propuesta_norma"]["curvas"]
    assert c400["sobreancho_con_factor"] == round(sa(2, 400, L_B2, 60) * 0.07, 4) < 0.4
    assert c400["se_aplica"] is False and c400["reduccion_aplicada"] is True and c400["piso_0_40"] is False
    assert "reducido (× 0.07)" in c400["motivo"] and "menor de 0,40 m" in c400["motivo"]
    assert c700["se_aplica"] is False and c700["reduccion_aplicada"] is False and c700["piso_0_40"] is False
    assert c700["sobreancho"] == round(sa(2, 700, L_B2, 60), 4) < 0.4


@pytest.mark.parametrize("cambio, motivo", [({"velocidad_diseno": 90}, "V = 90 km/h pasa de 80"),
                                            ({"ancho_calzada": 6.6}, "la calzada en tangente es de 6.6 m")])
def test_reduccion_pedida_que_no_vale_aplica_sa_entero_y_avisa(servidor, puente, plugin, cambio, motivo):
    """P5, opción F, punto 3: con la reducción pedida a más de 80 km/h o con una calzada distinta de 7,20 m no se reduce:
    se aplica Sa entero y se avisa por qué."""
    r = crear(puente, eje="Eje 1", simular=True, reduccion_t30220=True, **{**PROYECTO, **cambio})
    _, ens = enviados(servidor)
    v = cambio.get("velocidad_diseno", 60)
    assert [e["sobreancho"] for e in ens] == [round(sa(2, 80, L_B2, v), 4)] * 2
    p = r["propuesta_norma"]
    assert any(a.startswith("Pediste reduccion_t30220, pero " + motivo) and "se aplica el sobreancho entero" in a
               for a in p["avisos"])
    for c in p["curvas"]:
        assert c["factor_reduccion"] is None and c["sobreancho_con_factor"] is None and c["reduccion_aplicada"] is False
        assert c["sobreancho"] == c["sobreancho_sin_factor"] and c["nota_factor"]


# Filas de la T302.20 (DG-2018, pág. 162) que necesitan los valores de control del dueño (tarea 7.5); la tabla entera
# está en la base de memoria-firma y casos_norma_reales.py repite estos controles contra ella.
FILAS_CONTROL = [{"radio_m": r, "factor_reduccion": f, "ref": "T302.20"} for r, f in (
    (25, 0.86), (30, 0.83), (120, 0.54), (130, 0.52), (150, 0.47), (200, 0.38), (400, 0.07), (450, 0.08), (500, 0.05))]


def aplicado(velocidad, radio, reduccion, filas=FILAS_CONTROL):
    """El sobreancho que se aplica (0 si no se aplica) con B2, n = 2 y calzada de 7,20 m."""
    s = ns.sobreancho_formula(2, radio, L_B2, velocidad)["sobreancho"]
    factor = ns.factor_de_tabla(filas, radio)["valor"] if velocidad <= 80 else None
    return ns.decidir(s, factor, reduccion)["sobreancho"]


@pytest.mark.parametrize("velocidad, radio, sin_reduccion, con_reduccion", [
    (30, 25, 5.27, 4.53), (30, 30, 4.38, 3.64), (60, 125, 1.43, 0.77), (60, 150, 1.23, 0.58), (60, 200, 0.98, 0),
    (60, 400, 0.58, 0), (60, 500, 0.49, 0), (60, 600, 0.43, 0), (80, 600, 0.51, 0), (80, 700, 0.46, 0),
    (30, 500, 0, 0)])
def test_valores_de_control_de_la_opcion_f(velocidad, radio, sin_reduccion, con_reduccion):
    """Valores de control del dueño (P5, opción F; B2, n = 2, calzada de 7,20 m), en m. Desde la 1.25.0 (decisión del
    dueño del 29/11/2026), con la reducción un reducido por debajo de 0,40 m da 0: antes se subía a 0,40."""
    assert round(aplicado(velocidad, radio, False), 2) == sin_reduccion
    assert round(aplicado(velocidad, radio, True), 2) == con_reduccion


def test_factor_de_la_tabla_sin_interpolar():
    """Fila exacta; entre dos filas, el factor mayor de las dos; por debajo de la primera, la primera; por encima de la
    última (500 m), la última; la fila de 450 m tal como está (0,08)."""
    def factor(radio):
        return ns.factor_de_tabla(FILAS_CONTROL, radio)["valor"]
    assert factor(25) == 0.86 and factor(30) == 0.83 and factor(27) == 0.86
    assert factor(125) == 0.54 and factor(130) == 0.52 and factor(175) == 0.47
    assert factor(20) == 0.86 and factor(500) == 0.05 and factor(600) == 0.05 and factor(5000) == 0.05
    assert factor(400) == 0.07 and factor(425) == 0.08 and factor(450) == 0.08 and factor(475) == 0.08
    assert ns.factor_de_tabla([], 100) is None
    assert ns.factor_de_tabla(FILAS_CONTROL, 125)["filas_usadas"] == [120, 130]


def test_piso_de_0_40_solo_si_sa_llega():
    """1.25.0: sin piso; un reducido por debajo de 0,40 m no se aplica (decisión del dueño del 29/11/2026)."""
    assert ns.reducir(0.58, 0.07) == {"producto": pytest.approx(0.0406), "con_factor": pytest.approx(0.0406),
                                      "piso": False, "bajo_minimo": True}
    assert ns.reducir(2.0, 0.5) == {"producto": 1.0, "con_factor": 1.0, "piso": False, "bajo_minimo": False}
    assert ns.reducir(0.39, 0.5)["con_factor"] == pytest.approx(0.195)   # Sa < 0,40: no se aplica, P7
    assert ns.decidir(0.39, 0.5, True) == {"se_aplica": False, "reducido": ns.reducir(0.39, 0.5),
                                           "reduccion_aplicada": False, "sobreancho": 0.0, "bajo_minimo_reducido": False}
    d = ns.decidir(0.58, 0.07, True)
    assert d["se_aplica"] is False and d["sobreancho"] == 0.0 and d["bajo_minimo_reducido"] is True
    assert ns.decidir(0.58, None, True)["sobreancho"] == 0.58 and ns.decidir(0.58, 0.07, False)["sobreancho"] == 0.58


@pytest.mark.parametrize("reduccion", [False, True])
@pytest.mark.parametrize("velocidad", [30, 50, 60, 80])
def test_el_sobreancho_aplicado_nunca_sube_al_crecer_el_radio(velocidad, reduccion):
    """Barrido de radios de 11 a 1000 m cada 0,5 m (y los radios de la tabla): el sobreancho aplicado no sube."""
    radios = sorted({11 + 0.5 * i for i in range(1979)} | {f["radio_m"] for f in FILAS_CONTROL})
    valores = [aplicado(velocidad, r, reduccion) for r in radios]
    subidas = [(radios[i], valores[i], radios[i + 1], valores[i + 1]) for i in range(len(radios) - 1)
               if valores[i + 1] > valores[i] + 1e-9]
    assert subidas == []
    assert valores[-1] == 0.0 and valores[0] > 0.40


def test_resolver_lee_la_reduccion(memoria):
    with n.BaseNorma(n.localizar_base(str(memoria))) as base:
        sin, _ = ns.resolver(base, PROYECTO)
        con, _ = ns.resolver(base, {**PROYECTO, "reduccion_t30220": "sí"})
        _, faltan = ns.resolver(base, {**PROYECTO, "reduccion_t30220": "quizá"})
    assert sin["reduccion_t30220"] is False and con["reduccion_t30220"] is True
    assert [f["dato"] for f in faltan] == ["reduccion_t30220"] and faltan[0]["valores_validos"] == [True, False]


def test_control_a_60_kmh_sin_factor_con_otro_ancho(servidor, puente, plugin):
    """Con una calzada que no es de 7,20 m no hay factor (P5): R = 400 da 0,58 y se aplica."""
    r = crear(puente, eje="Eje control", simular=True, **{**PROYECTO, "ancho_calzada": 6.6})
    _, ens = enviados(servidor)
    assert [(e["borde"], round(e["sobreancho"], 2)) for e in ens] == [("izquierdo", 0.58)]
    assert "es para calzadas de 7,20 m" in r["propuesta_norma"]["curvas"][0]["nota_factor"]


def test_menos_de_40_cm_no_se_aplica_y_se_crean_los_bordes(servidor, puente, plugin):
    r = crear(puente, eje="Eje grande", **{**PROYECTO, "vehiculo_diseno": "VL", "velocidad_diseno": 30})
    _, ens = enviados(servidor)
    assert ens == []
    c = r["propuesta_norma"]["curvas"][0]
    assert c["se_aplica"] is False and c["sobreancho"] == round(sa(2, 300, L_VL, 30), 4)
    assert "menor de 0,40 m" in c["motivo"] and c["ensanchamiento"] is None
    # P5, opción F: 300 m está entre las filas de 150 y 400 m (EJEMPLO 0,25 y real 0,07): el mayor, sin interpolar. Antes
    # (opción A) solo valía el radio exacto y la nota decía «no está en la T302.20»: cambio pedido.
    assert c["factor_reduccion"]["valor"] == 0.25 and c["factor_reduccion"]["como"].startswith("entre las filas de 150 y 400")
    assert c["reduccion_aplicada"] is False and "nota_factor" not in c


def test_velocidad_mayor_de_80_sin_factor(servidor, puente, plugin):
    r = crear(puente, eje="Eje 1", simular=True, **{**PROYECTO, "velocidad_diseno": 90})
    _, ens = enviados(servidor)
    assert ens[0]["sobreancho"] == round(sa(2, 80, L_B2, 90), 4)
    p = r["propuesta_norma"]
    c = p["curvas"][0]
    assert c["factor_reduccion"] is None and "pasa de 80" in c["nota_factor"] and "R302.09.03-4" in c["nota_factor"]
    assert any("fuera del rango de la figura 302.18B" in a for a in p["avisos"])
    assert any("calculado para cada caso" in a for a in p["avisos"])


def test_otro_ancho_de_calzada_sin_factor_y_desplazamiento_del_usuario(servidor, puente, plugin):
    r = crear(puente, eje="Eje 1", simular=True, desplazamiento=3.5, **{**PROYECTO, "ancho_calzada": 6.6})
    args, ens = enviados(servidor)
    assert args["desplazamiento"] == 3.5
    assert ens[0]["sobreancho"] == round(sa(2, 80, L_B2, 60), 4)
    p = r["propuesta_norma"]
    assert p["desplazamiento_origen"] == "usuario"
    assert "no es la mitad de 'ancho_calzada'" in p["avisos"][0]
    assert "es para calzadas de 7,20 m" in p["curvas"][0]["nota_factor"]


def test_zonas_del_mismo_borde_que_se_tocan_se_unen(servidor, puente, plugin):
    r = crear(puente, eje="Eje juntas", simular=True, **PROYECTO)
    _, ens = enviados(servidor)
    assert len(ens) == 1
    e = ens[0]
    assert (e["borde"], e["progresiva_inicial"], e["progresiva_final"]) == ("izquierdo", 200, 450)
    # el mayor de los dos, ambos sin factor (P5, opción F; antes R = 80 se reducía con el factor de ejemplo 0,5): R = 80
    assert e["sobreancho"] == round(sa(2, 80, L_B2, 60), 4) > round(sa(2, 100, L_B2, 60), 4)
    assert any("se tocan: se unen" in a for a in r["propuesta_norma"]["avisos"])
    assert r["propuesta_norma"]["curvas"][1]["ensanchamiento"]["pis"] == [1, 2]


def test_transicion_recortada_al_inicio_del_eje_y_longitud_del_usuario(servidor, puente, plugin):
    """1.25.0 (A4): el recorte deja 1 m de margen al inicio del eje (con la transición justo en el inicio, Civil 3D
    funde el ensanchamiento con la primera región y deja un escalón en el PT): 20 m de sitio → 19 m."""
    r = crear(puente, eje="Eje inicio", simular=True, longitud_transicion=30, **PROYECTO)
    _, ens = enviados(servidor)
    assert ens[0]["longitud_transicion"] == 19
    p = r["propuesta_norma"]
    assert p["longitud_transicion"] == 30 and p["longitud_transicion_origen"] == "usuario"
    assert any("se recorta a 19 m" in a and "margen de 1 m" in a for a in p["avisos"])


def test_espiral_no_soportada_avisa(servidor, puente, plugin):
    r = crear(puente, eje="Eje espiral", simular=True, **PROYECTO)
    _, ens = enviados(servidor)
    assert [e["progresiva_inicial"] for e in ens] == [400]
    assert any("tipo 'AlignmentSCS' no soportado" in a for a in r["propuesta_norma"]["avisos"])


def test_vehiculo_por_su_nombre(servidor, puente, plugin):
    r = crear(puente, eje="Eje 1", simular=True, **{**PROYECTO, "vehiculo_diseno": "omnibus de dos ejes (b2)"})
    assert r["propuesta_norma"]["proyecto"]["vehiculo_diseno"] == "B2"


# ---------------------------------------------------------------------------------------------- sin llamar a Civil 3D
def test_faltan_datos_no_llama_al_plugin(servidor, puente, plugin):
    r = crear(puente, eje="Eje 1", velocidad_diseno=60, numero_carriles=0)
    assert servidor.llamadas == []
    assert r["ok"] is False and "No se llamó a Civil 3D" in r["error"]
    faltan = {f["dato"]: f for f in r["faltan"]}
    assert set(faltan) == {"numero_carriles", "ancho_calzada", "vehiculo_diseno"}
    assert faltan["vehiculo_diseno"]["valores_validos"] == CON_L
    assert "B2 (Ómnibus de dos ejes (B2), L = 10.55 m)" in faltan["vehiculo_diseno"]["motivo"]


def test_vehiculo_articulado_sin_l_no_se_inventa(servidor, puente, plugin):
    """P6 desde la 1.25.0 (decisión del dueño del 29/11/2026): el T3S3, sin L en la T202.01, usa por defecto
    L = √(5,40² + 11,90²) = 13,07 m, la suma de cuadrados de cada tramo."""
    r = crear(puente, eje="Eje 1", simular=True, **{**PROYECTO, "vehiculo_diseno": "t3s3"})
    _, ens = enviados(servidor)
    l = math.sqrt(5.40 ** 2 + 11.90 ** 2)
    assert round(l, 2) == 13.07
    assert ens[0]["sobreancho"] == round(sa(2, 80, l, 60), 4)
    p = r["propuesta_norma"]
    assert p["proyecto"]["l_m"] == round(l, 3) or abs(p["proyecto"]["l_m"] - l) < 1e-3
    assert "13.07 m" in p["proyecto"]["l_origen"] and "AASHTO" in p["proyecto"]["l_origen"]


def test_articulado_con_separaciones_de_la_base(servidor, puente, plugin):
    """P6, opción c (30/11/2026): cualquier articulado con separaciones en la T202.01 usa √(Σ separación²): T2S1 →
    √(6,00² + 12,50²) = 13,87 m, leído de la base (ya no hay tramos escritos en el código)."""
    r = crear(puente, eje="Eje 1", simular=True, **{**PROYECTO, "vehiculo_diseno": "T2S1"})
    _, ens = enviados(servidor)
    l = math.sqrt(6.0 ** 2 + 12.5 ** 2)
    assert ens[0]["sobreancho"] == round(sa(2, 80, l, 60), 4)
    assert "AASHTO" in r["propuesta_norma"]["proyecto"]["l_origen"] and "13.87 m" in r["propuesta_norma"]["proyecto"]["l_origen"]
    assert ns.longitud_articulado((3, 4)) == 5
    assert not hasattr(ns, "TRAMOS_ARTICULADOS_M")


def test_articulado_sin_separaciones_en_la_base_no_se_inventa(servidor, puente, plugin):
    """P6: si la base no trae las separaciones de un articulado, 'faltan', sin llamar a Civil 3D."""
    r = crear(puente, eje="Eje 1", **{**PROYECTO, "vehiculo_diseno": "X3S9"})
    assert servidor.llamadas == [] and r["faltan"][0]["dato"] == "vehiculo_diseno"


def test_vehiculo_que_no_esta_en_la_base(servidor, puente, plugin):
    r = crear(puente, eje="Eje 1", **{**PROYECTO, "vehiculo_diseno": "camión inventado"})
    assert servidor.llamadas == []
    assert r["faltan"][0]["dato"] == "vehiculo_diseno" and "no es un vehículo de la T202.01" in r["faltan"][0]["motivo"]


def test_longitud_de_transicion_no_valida(servidor, puente, plugin):
    r = crear(puente, eje="Eje 1", longitud_transicion=0, **PROYECTO)
    assert servidor.llamadas == []
    assert [f["dato"] for f in r["faltan"]] == ["longitud_transicion"]


def test_ensanchamientos_con_la_norma_es_error(servidor, puente, plugin):
    r = crear(puente, eje="Eje 1", ensanchamientos="[]", **PROYECTO)
    assert servidor.llamadas == []
    assert r["ok"] is False and "no pases 'ensanchamientos'" in r["error"]


@pytest.mark.parametrize("tabla", ["sobreancho_reduccion", "vehiculos_diseno"])
def test_base_sin_tablas_del_sobreancho(servidor, puente, plugin, memoria, tabla):
    crear_base(str(memoria), sin_tablas=(tabla,))
    r = crear(puente, eje="Eje 1", **PROYECTO)
    assert servidor.llamadas == []
    assert f"no tiene todavía las tablas del sobreancho: {tabla}" in r["error"]


def test_sin_memoria_firma(servidor, puente, plugin, monkeypatch):
    monkeypatch.delenv("MEMORIA_FIRMA_DIR")
    r = crear(puente, eje="Eje 1", **PROYECTO)
    assert servidor.llamadas == []
    assert r["ok"] is False and "MEMORIA_FIRMA_DIR" in r["error"]


# ---------------------------------------------------------------------------------------------- errores de Civil 3D
def test_dibujo_que_no_esta_en_metros(servidor, puente, plugin):
    plugin.unidades = "Feet"
    r = crear(puente, eje="Eje 1", **PROYECTO)
    assert llamadas(servidor) == ["listar_pis"]
    assert r["ok"] is False and "no en metros" in r["error"] and "No se llamó a crear_bordes_calzada" in r["error"]


def test_eje_que_no_existe(servidor, puente, plugin):
    r = crear(puente, eje="Eje 9", **PROYECTO)
    assert llamadas(servidor) == ["listar_pis"]
    assert r["ok"] is False and "No existe el alineamiento 'Eje 9'" in r["error"] and r["id_log"] == "id-no"


def test_error_del_plugin_lleva_la_propuesta(servidor, puente, plugin):
    servidor.respuestas[HERRAMIENTA] = {"ok": False, "error": "Ya existe el alineamiento 'Eje 1 - Borde izq'.", "id_log": "id-x"}
    r = crear(puente, eje="Eje 1", **PROYECTO)
    assert r["ok"] is False and "Ya existe" in r["error"] and r["id_log"] == "id-x"
    assert "propuesta_norma" in r


def test_resolver_sin_civil3d(memoria):
    with n.BaseNorma(n.localizar_base(str(memoria))) as base:
        ctx, faltan = ns.resolver(base, {"velocidad_diseno": "60", "numero_carriles": 2.0, "ancho_calzada": "7,2",
                                         "vehiculo_diseno": "b2"})
        citas = {i: base.referencia(i).get("tipo") for i in ns.REFERENCIAS_USADAS}
    assert faltan == []
    assert ctx["velocidad"] == 60 and ctx["numero_carriles"] == 2 and ctx["ancho_calzada"] == 7.2
    assert ctx["vehiculo"] == "B2" and ctx["l_m"] == L_B2 and ctx["longitud_transicion"] == 40
    assert all(citas.values()), citas   # todo lo que cita el módulo está en la base de ejemplo


# ---------------------------------------------------------------------------------------------- casos_norma_reales.py
def test_casos_norma_reales_comprueba_el_sobreancho(memoria):
    """El script de la base real compara la F46 del código con la de la base, el umbral 0,40 de la R302.09.03-2 y las
    referencias del sobreancho (con la base de ejemplo, todo coincide)."""
    import io
    import casos_norma_reales
    carpeta = memoria / "normas" / "casos_prueba"
    carpeta.mkdir(parents=True)
    (carpeta / "casos_dg2018.yaml").write_text("version: ejemplo\ncasos: []\n", encoding="utf-8")
    salida = io.StringIO()
    codigo = casos_norma_reales.main(["--memoria", str(memoria)], salida)
    texto = salida.getvalue()
    assert codigo == 0, texto
    assert "[OK   ] F46" in texto and "[OK   ] R302.09.03-2" in texto
    assert f"[OK   ] Referencias que cita el sobreancho ({len(ns.REFERENCIAS_USADAS)}) presentes en la base" in texto
    # Sin la F47 en la base, la comprobación de referencias del sobreancho falla
    import sqlite3
    con = sqlite3.connect(str(memoria / "normas" / "tablas" / "dg2018.sqlite"))
    con.execute("DELETE FROM formulas WHERE id = 'F47'")
    con.commit()
    con.close()
    salida = io.StringIO()
    assert casos_norma_reales.main(["--memoria", str(memoria)], salida) == 1
    assert "faltan F47" in salida.getvalue()


# ---------------------------------------------------------------------------------------------- 1.24.1
def curva_espiral(numero, giro, radio, ts, pc, pt, st):
    return {**curva(numero, giro, radio, pc, pt),
            "espiral_entrada": {"progresiva_ts": ts, "progresiva_sc": pc, "longitud": pc - ts},
            "espiral_salida": {"progresiva_cs": pt, "progresiva_st": st, "longitud": st - pt}}


EJES["Eje con espirales"] = {"fin": 1200, "pis": [curva_espiral(1, "izquierda", 80, 200, 230, 330, 360),
                                                   curva_espiral(2, "derecha", 80, 600, 665, 765, 830)]}
# Peralte del Eje 1 como lo da listar_peralte: la curva 1 con su bombeo nivelado en 200 y peralte total de 236 a 330
PERALTE_EJE_1 = {"alineamiento": "Eje 1", "curvas": [{"nombre": "Curva.1", "estaciones": [
    {"progresiva": 190.0, "tipo": "EndNormalCrown"}, {"progresiva": 200.0, "tipo": "LevelCrown"},
    {"progresiva": 210.0, "tipo": "ReverseCrown"}, {"progresiva": 236.0, "tipo": "BeginFullSuper"},
    {"progresiva": 330.0, "tipo": "EndFullSuper"}, {"progresiva": 356.0, "tipo": "ReverseCrown"},
    {"progresiva": 366.0, "tipo": "LevelCrown"}, {"progresiva": 376.0, "tipo": "BeginNormalCrown"}]}]}


def test_con_espirales_el_sobreancho_va_del_sc_al_cs_y_se_desarrolla_en_la_espiral(servidor, puente, plugin):
    """302.09.02: en las curvas con espiral, en la longitud de la espiral (30 m en la curva 1); si mide 40 m o más,
    40 m (la curva 2 tiene espirales de 65 m)."""
    crear(puente, eje="Eje con espirales", simular=True, **PROYECTO)
    _, ens = enviados(servidor)
    assert [(e["progresiva_inicial"], e["progresiva_final"], e["longitud_transicion"]) for e in ens] == [
        (230, 330, 30), (665, 765, 40)]


def test_curva_simple_con_peralte_usa_su_transicion(servidor, puente, plugin):
    """302.09.02: «en la misma longitud utilizada para la transición del peralte»: pleno donde el peralte es total
    (236 a 330) y transición del bombeo nivelado al peralte total (36 m)."""
    servidor.respuestas["listar_peralte"] = {"ok": True, "tool": "listar_peralte", "id_log": "id-peralte", "result": PERALTE_EJE_1}
    r = crear(puente, eje="Eje 1", simular=True, **PROYECTO)
    _, ens = enviados(servidor)
    assert (ens[0]["progresiva_inicial"], ens[0]["progresiva_final"], ens[0]["longitud_transicion"]) == (236, 330, 36)
    assert ens[1]["longitud_transicion"] == 40         # la curva 2 no tiene peralte: 40 m
    p = r["propuesta_norma"]
    assert p["lecturas"] == {"listar_pis": "id-listar-pis", "listar_peralte": "id-peralte"}
    assert "transición del peralte" in p["curvas"][0]["transicion_origen"]


def test_sin_peralte_avisa_que_usa_40_m(servidor, puente, plugin):
    r = crear(puente, eje="Eje 1", simular=True, **PROYECTO)
    assert any("no tiene peralte" in a and "aplicar_peralte" in a for a in r["propuesta_norma"]["avisos"])


def test_longitud_transicion_del_usuario_manda_y_no_lee_el_peralte(servidor, puente, plugin):
    crear(puente, eje="Eje 1", simular=True, longitud_transicion=25, **PROYECTO)
    assert llamadas(servidor) == ["listar_pis", HERRAMIENTA]
    _, ens = enviados(servidor)
    assert [e["longitud_transicion"] for e in ens] == [25, 25] and ens[0]["progresiva_inicial"] == 220


def test_tope_del_sobreancho(servidor, puente, plugin):
    r = crear(puente, eje="Eje cerrado", simular=True, sobreancho_maximo=1.8, **{**PROYECTO, "velocidad_diseno": 30})
    _, ens = enviados(servidor)
    assert [e["sobreancho"] for e in ens] == [1.8, 1.8]
    c = r["propuesta_norma"]["curvas"][0]
    assert c["tope_aplicado"] is True and c["sobreancho_sin_factor"] > 1.8
    assert any("sobreancho_maximo" in a and "no da tope" in a for a in r["propuesta_norma"]["avisos"])


def test_vehiculo_articulado_con_su_l(servidor, puente, plugin):
    """P6: con 'longitud_vehiculo' el articulado se acepta, con su L y un aviso."""
    r = crear(puente, eje="Eje 1", simular=True, longitud_vehiculo=12.5, **{**PROYECTO, "vehiculo_diseno": "T3S3"})
    _, ens = enviados(servidor)
    assert ens[0]["sobreancho"] == round(sa(2, 80, 12.5, 60), 4)
    p = r["propuesta_norma"]
    assert p["proyecto"]["l_m"] == 12.5 and "usuario" in p["proyecto"]["l_origen"]
    assert "longitud_vehiculo" in p["curvas"][0]["nota_l"]


def test_longitud_vehiculo_no_valida_pregunta(servidor, puente, plugin):
    r = crear(puente, eje="Eje 1", longitud_vehiculo=-3, **PROYECTO)
    assert servidor.llamadas == [] and r["faltan"][0]["dato"] == "longitud_vehiculo"


def test_transiciones_del_peralte_de_listar_peralte():
    t = ns.transiciones_del_peralte(PERALTE_EJE_1)
    assert t == [{"nombre": "Curva.1", "bfs": 236.0, "efs": 330.0, "lc_entrada": 200.0, "lc_salida": 366.0}]
    assert ns.transiciones_del_peralte(None) == [] and ns.transiciones_del_peralte({"curvas": [{"estaciones": []}]}) == []


# ---------------------------------------------------------------------------------------------- 1.25.0 (A4)
PARAMETROS_125 = PARAMETROS + [
    {"name": "reemplazar", "type": "boolean", "description": "Reemplazar"},
    {"name": "parametros_norma", "type": "json", "description": "Datos de la norma que se guardan en el borde"},
]


@pytest.fixture
def plugin125(servidor, puente, memoria):
    servidor.tools.clear()
    p = PluginFalso.__new__(PluginFalso)
    p.servidor, p.unidades = servidor, "Meters"
    servidor.herramienta(HERRAMIENTA, PARAMETROS_125, "Crea los bordes de calzada de un eje.")
    servidor.respuestas[HERRAMIENTA] = p.crear
    servidor.respuestas["listar_pis"] = p.listar_pis
    ejecutar(puente.sincronizar_herramientas())
    return p


def test_los_datos_de_la_norma_van_al_borde(servidor, puente, plugin125):
    crear(puente, eje="Eje 1", simular=True, **PROYECTO)
    args, _ = enviados(servidor)
    guardados = json.loads(args["parametros_norma"])
    assert guardados["velocidad_diseno"] == 60 and guardados["vehiculo_diseno"] == "B2" and guardados["l_m"] == L_B2
    assert guardados["reduccion_t30220"] is False and guardados["longitud_transicion"] is None


def test_sin_parametros_norma_en_el_plugin_no_se_mandan(servidor, puente, plugin):
    crear(puente, eje="Eje 1", simular=True, **PROYECTO)
    args, _ = enviados(servidor)
    assert "parametros_norma" not in args


def test_actualizar_rehace_con_los_datos_guardados(servidor, puente, plugin125):
    guardado = {"eje": "Eje 1", "desplazamiento": 3.6, "nombre_izquierdo": "Eje 1 - Borde izq",
                "nombre_derecho": "Eje 1 - Borde der", "norma": {"velocidad_diseno": 60, "numero_carriles": 2,
                                                                 "ancho_calzada": 7.2, "vehiculo_diseno": "B2"}}
    servidor.respuestas["listar_bordes_calzada"] = {"ok": True, "id_log": "id-lb", "result": {
        "eje": "Eje 1", "bordes": [{"nombre": "Eje 1 - Borde izq", "parametros_creacion": guardado, "desactualizado": True}]}}
    r = crear(puente, eje="Eje 1", actualizar=True, simular=True)
    assert llamadas(servidor)[0] == "listar_bordes_calzada"
    args, ens = enviados(servidor)
    assert args["reemplazar"] is True and args["desplazamiento"] == 3.6 and args["nombre_izquierdo"] == "Eje 1 - Borde izq"
    assert [e["sobreancho"] for e in ens] == [round(sa(2, 80, L_B2, 60), 4)] * 2
    assert r["propuesta_norma"]["lecturas"]["listar_bordes_calzada"] == "id-lb"


def test_actualizar_manda_lo_que_pasa_el_usuario(servidor, puente, plugin125):
    guardado = {"desplazamiento": 3.6, "norma": {"velocidad_diseno": 60, "numero_carriles": 2, "ancho_calzada": 7.2,
                                                 "vehiculo_diseno": "B2"}}
    servidor.respuestas["listar_bordes_calzada"] = {"ok": True, "result": {"bordes": [{"parametros_creacion": guardado}]}}
    crear(puente, eje="Eje 1", actualizar=True, simular=True, vehiculo_diseno="VL")
    _, ens = enviados(servidor)
    assert [e["sobreancho"] for e in ens] == [round(sa(2, 80, L_VL, 60), 4)] * 2


def test_actualizar_sin_bordes_de_la_norma_no_escribe(servidor, puente, plugin125):
    servidor.respuestas["listar_bordes_calzada"] = {"ok": True, "result": {"bordes": [{"parametros_creacion": None}]}}
    r = crear(puente, eje="Eje 1", actualizar=True)
    assert r["ok"] is False and "no tiene bordes creados con la norma" in r["error"]
    assert llamadas(servidor) == ["listar_bordes_calzada"]


def test_nota_del_xml_de_criterios(servidor, puente, plugin):
    r = crear(puente, eje="Eje 1", simular=True, **PROYECTO)
    assert "formula estandar" in r["propuesta_norma"]["nota_xml_criterios"]


# ---------------------------------------------------------------------------------------------- 1.28.0: tráfico (IMDA)
import trafico  # noqa: E402

TRAFICO = {"Auto": 700, "Pick Up": 150, "Micro": 5, "B2": 30, "C2": 80, "C3": 25, "3S3": 9, "2T3": 1}


def test_trafico_elige_el_de_mayor_l_que_llega_al_umbral(servidor, puente, plugin):
    """IMDA 1000: al 1 % (10 veh/día) llegan Auto, Pick Up, B2, C2 y C3; el 3S3 (9) no llega. Mayor L: B2 (10,55)."""
    p = {k: v for k, v in PROYECTO.items() if k != "vehiculo_diseno"}
    r = crear(puente, eje="Eje 1", simular=True, trafico_por_tipo=TRAFICO, **p)
    pr = r["propuesta_norma"]["proyecto"]
    assert pr["vehiculo_diseno"] == "B2" and pr["l_m"] == L_B2
    e = pr["vehiculo_desde_trafico"]
    assert e["imda"] == 1000 and e["umbral_vehiculos_dia"] == 10 and e["elegido"] == "B2" and e["usado"] is True
    tipos = {t["tipo"]: t for t in e["tipos"]}
    # C2 y C3: envolvente del RNV, L = 12,30 − 3,50 y 13,20 − 3,50 (decisión del dueño, 30/11/2026)
    assert tipos["3S3"]["llega_al_umbral"] is False and tipos["C2"]["equivale_a"] == "C2"
    assert tipos["C3"]["l_m"] == 9.7 and tipos["C2"]["l_m"] == 8.8
    assert "criterio del proyecto" in e["criterio"]
    _, ens = enviados(servidor)
    assert ens[0]["sobreancho"] == round(sa(2, 80, L_B2, 60), 4)


def test_trafico_con_umbral_menor_cuenta_el_articulado(servidor, puente, plugin):
    """Con umbral 0,5 % (5 veh/día) llega el 3S3. Desde la decisión del dueño (30/11/2026) un semirremolque del conteo
    es el más exigente de la T202.01, el T2S1 (L 13,87, la mayor); el Micro → B2 con aviso."""
    p = {k: v for k, v in PROYECTO.items() if k != "vehiculo_diseno"}
    r = crear(puente, eje="Eje 1", simular=True, trafico_por_tipo=json.dumps(TRAFICO), umbral_pct=0.5, **p)
    pr = r["propuesta_norma"]["proyecto"]
    assert pr["vehiculo_diseno"] == "T2S1" and abs(pr["l_m"] - math.sqrt(6.0 ** 2 + 12.5 ** 2)) < 1e-3
    tipos = {t["tipo"]: t for t in pr["vehiculo_desde_trafico"]["tipos"]}
    assert tipos["3S3"]["rnv"]["longitud_max_m"] == "22.00" and "019-2018" in tipos["3S3"]["rnv"]["referencia"]
    assert any("micro" in a.lower() for a in r["propuesta_norma"]["avisos"])


def test_trafico_solo_camiones_rigidos_usa_la_envolvente_del_rnv(servidor, puente, plugin):
    p = {k: v for k, v in PROYECTO.items() if k != "vehiculo_diseno"}
    r = crear(puente, eje="Eje 1", simular=True, trafico_por_tipo={"Auto": 500, "C2": 60, "C3": 40}, **p)
    pr = r["propuesta_norma"]["proyecto"]
    assert pr["vehiculo_diseno"] == "C3" and pr["l_m"] == 9.7
    assert "RNV" in pr["referencia_vehiculo"] and "3,50 m" in pr["referencia_vehiculo"]
    assert any("no está en la T202.01" in a for a in r["propuesta_norma"]["avisos"])


def test_trafico_c4_es_el_b4_1(servidor, puente, plugin):
    p = {k: v for k, v in PROYECTO.items() if k != "vehiculo_diseno"}
    r = crear(puente, eje="Eje 1", simular=True, trafico_por_tipo={"Auto": 500, "C3": 40, "C4": 20}, **p)
    assert r["propuesta_norma"]["proyecto"]["vehiculo_diseno"] == "B4-1"
    assert any("C4 se toma como el B4-1" in a for a in r["propuesta_norma"]["avisos"])


def test_vehiculo_diseno_del_usuario_manda_sobre_el_trafico(servidor, puente, plugin):
    r = crear(puente, eje="Eje 1", simular=True, trafico_por_tipo={"Auto": 500, "C3": 40}, **PROYECTO)
    pr = r["propuesta_norma"]["proyecto"]
    assert pr["vehiculo_diseno"] == "B2" and pr["vehiculo_desde_trafico"]["usado"] is False
    assert any("Manda el vehiculo_diseno que diste (B2)" in a and "C3" in a for a in r["propuesta_norma"]["avisos"])


@pytest.mark.parametrize("trafico_valor, umbral, dato", [
    ("no es json", None, "trafico_por_tipo"),
    ({"Auto": -3}, None, "trafico_por_tipo"),
    ({"Auto": 0}, None, "trafico_por_tipo"),
    ({"Auto": 100}, 0, "umbral_pct"),
    ({"Auto": 100}, 150, "umbral_pct"),
])
def test_trafico_no_valido_no_llama_al_plugin(servidor, puente, plugin, trafico_valor, umbral, dato):
    p = {k: v for k, v in PROYECTO.items() if k != "vehiculo_diseno"}
    extra = {"umbral_pct": umbral} if umbral is not None else {}
    r = crear(puente, eje="Eje 1", trafico_por_tipo=trafico_valor, **extra, **p)
    assert servidor.llamadas == [] and r["ok"] is False
    assert [f["dato"] for f in r["faltan"]] == [dato]


def test_trafico_sin_equivalencias_pide_el_vehiculo(servidor, puente, plugin):
    p = {k: v for k, v in PROYECTO.items() if k != "vehiculo_diseno"}
    r = crear(puente, eje="Eje 1", trafico_por_tipo={"Tractor agrícola": 30}, **p)
    assert servidor.llamadas == []
    f = r["faltan"][0]
    assert f["dato"] == "vehiculo_diseno" and "El tráfico no da un vehículo" in f["motivo"]


def test_equivalencias_del_conteo_del_mtc():
    assert trafico.clave("Station Wagon") == "STATIONWAGON" and trafico.clave("B-3") == "B3"
    assert trafico.EQUIVALENCIAS[trafico.clave("Camioneta Pick Up")][0] == "VL"
    assert trafico.EQUIVALENCIAS[trafico.clave("2S3")][0] == "T2S1"
    gb = {v["codigo"]: v for v in trafico.VEHICULOS_GREEN_BOOK}
    # Green Book 2011, Tabla 2-1a: L = largo total − vuelo trasero = vuelo delantero + WB
    for v in gb.values():
        assert abs(v["l_m"] - (v["largo_total_m"] - v["vuelo_trasero_m"])) < 0.02
    assert gb["SU-9"]["l_m"] == 7.32 and gb["SU-12"]["l_m"] == 8.84


def test_actualizar_con_trafico_nuevo_no_usa_el_vehiculo_guardado():
    bordes = {"bordes": [{"parametros_creacion": {"desplazamiento": 3.6, "norma": {
        "velocidad_diseno": 60, "numero_carriles": 2, "ancho_calzada": 7.2, "vehiculo_diseno": "B2"}}}]}
    completo, _, error = ns.datos_para_actualizar(bordes, {"trafico_por_tipo": {"Auto": 10, "C3": 5}})
    assert error is None and completo["vehiculo_diseno"] is None and completo["trafico_por_tipo"] == {"Auto": 10, "C3": 5}


# ---------------------------------------------------------------------------------------------- auditoría 1.26.0 (I9, M8)
def test_nombres_largos_del_conteo_del_mtc():
    lista = [{"codigo": c} for c in ("VL", "B2", "B3-1", "B4-1", "T2S1", "T3S3", "C2R1", "C2", "C3", "SU-9", "SU-12")]
    por = {v["codigo"]: v for v in lista}
    casos = {"Camión 2E": "C2", "Camión 3E": "C3", "Bus ≥3E": "B4-1", "Bus >= 3E": "B4-1", "Bus 3E": "B3-1",
             "T3S3": "T2S1", "Rural Combi": "VL", "Camión 4E": "B4-1", "Semi Trayler 2S2": "T2S1",
             "Semi Trayler >=3S3": "T2S1", "Semi Trayler 3S1/3S2": "T2S1", "Trayler 3T3": "C2R1", "Camioneta Rural (Combi)": "VL",
             "Camionetas Pick Up": "VL", "2S1/2S2": "T2S1", "3S1/3S2": "T2S1", "Bus 3E": "B3-1", "Ómnibus 2E": "B2"}
    for nombre, codigo in casos.items():
        assert trafico.equivalencia(nombre, por)[0] == codigo, nombre


def test_un_tipo_sin_equivalencia_que_llega_al_umbral_pregunta(servidor, puente, plugin):
    p = {k: v for k, v in PROYECTO.items() if k != "vehiculo_diseno"}
    r = crear(puente, eje="Eje 1", trafico_por_tipo={"Auto": 800, "Volquete raro": 140}, **p)
    assert servidor.llamadas == [] and r["faltan"][0]["dato"] == "vehiculo_diseno"
    assert "Volquete raro" in r["faltan"][0]["motivo"]


def test_solo_ligeros_avisa_del_vl(servidor, puente, plugin):
    p = {k: v for k, v in PROYECTO.items() if k != "vehiculo_diseno"}
    r = crear(puente, eje="Eje 1", simular=True, trafico_por_tipo={"Auto": 800, "C2": 5}, **p)
    assert r["propuesta_norma"]["proyecto"]["vehiculo_diseno"] == "VL"
    assert any("vehículo ligero (VL)" in a for a in r["propuesta_norma"]["avisos"])


def test_los_tipos_equivalentes_se_suman_para_el_umbral():
    lista = [{"codigo": "VL", "l_m": 4.3}, {"codigo": "B2", "l_m": 10.55}]
    # Micro 6 + B2 6 = 12 ≥ 10 (1 % de 1000): B2 llega aunque cada uno por separado no
    e, x = trafico.elegir({"Auto": 988, "Micro": 6, "B2": 6}, 1.0, lista, lambda v: v["l_m"])
    assert e["codigo"] == "B2" and all(t["vehiculos_dia_equivalente"] == 12 for t in x["tipos"] if t["equivale_a"] == "B2")


# ---------------------------------------------------------------------------------------------- 1.28.0: RNV y separaciones
def test_separaciones_por_tipo_mandan_sobre_la_equivalencia(servidor, puente, plugin):
    """Con las separaciones reales del 3S2 (√(5,6² + 12,1²) = 13,33 m) y C2 de 9 m, el de mayor L es el 3S2."""
    p = {k: v for k, v in PROYECTO.items() if k != "vehiculo_diseno"}
    r = crear(puente, eje="Eje 1", simular=True, trafico_por_tipo={"Auto": 800, "C2": 100, "3S2": 50},
              separaciones_por_tipo={"3S2": [5.6, 12.1], "C2": 9.0}, **p)
    pr = r["propuesta_norma"]["proyecto"]
    l = math.sqrt(5.6 ** 2 + 12.1 ** 2)
    assert pr["vehiculo_diseno"] == "T2S1" and abs(pr["l_m"] - l) < 1e-3
    assert "separaciones_por_tipo" in pr["l_origen"] and "3S2" in pr["l_origen"]
    _, ens = enviados(servidor)
    assert ens[0]["sobreancho"] == round(sa(2, 80, l, 60), 4)
    # el C2 con su L de 9 m no lleva el aviso del RNV (ya se dio su L)
    assert not any("12,30 m" in a for a in r["propuesta_norma"]["avisos"])


def test_el_c2_del_conteo_es_la_envolvente_del_rnv(servidor, puente, plugin):
    """DG-2018 202.03: las dimensiones máximas del RNV. C2 de 12,30 m con voladizo trasero ≤ 3,50 m: L = 8,80 m."""
    p = {k: v for k, v in PROYECTO.items() if k != "vehiculo_diseno"}
    r = crear(puente, eje="Eje 1", simular=True, trafico_por_tipo={"Auto": 800, "C2": 100}, **p)
    pr = r["propuesta_norma"]["proyecto"]
    assert pr["vehiculo_diseno"] == "C2" and pr["l_m"] == 8.8
    assert trafico.L_C2_RNV_M == 8.8
    # el SU-9 del Green Book solo si se pide por su nombre, y entonces avisa de que es más corto que el C2 del RNV
    r2 = crear(puente, eje="Eje 1", simular=True, trafico_por_tipo={"Auto": 800, "SU-9": 100}, **p)
    assert r2["propuesta_norma"]["proyecto"]["vehiculo_diseno"] == "SU-9"
    assert any("8.8 m" in a for a in r2["propuesta_norma"]["avisos"])


@pytest.mark.parametrize("valor", ["no json", {"3S2": [5.6, -1]}, {"C2": 0}, {"C2": "x"}, "{}"])
def test_separaciones_no_validas_preguntan(servidor, puente, plugin, valor):
    p = {k: v for k, v in PROYECTO.items() if k != "vehiculo_diseno"}
    r = crear(puente, eje="Eje 1", trafico_por_tipo={"Auto": 800, "C2": 100}, separaciones_por_tipo=valor, **p)
    assert servidor.llamadas == [] and "separaciones_por_tipo" in [f["dato"] for f in r["faltan"]]


def test_los_grupos_del_rnv():
    assert trafico.grupo_rnv("C2")["longitud_max_m"] == "12.30" and trafico.grupo_rnv("SU9")["grupo"] == "Camión rígido C2"
    assert trafico.grupo_rnv("2S2")["longitud_max_m"] == "20.50" and trafico.grupo_rnv("3S3")["longitud_max_m"] == "22.00"
    assert trafico.grupo_rnv("3T3")["longitud_max_m"] == "23.00" and trafico.grupo_rnv("B2")["longitud_max_m"] == "14.00"
    assert trafico.EQUIVALENCIAS["3S2"][0] == trafico.EQUIVALENCIAS["2S3"][0] == "T2S1"
    # en un conteo, el T3S3 es un semirremolque más (decisión del dueño, 30/11/2026)
    assert trafico.EQUIVALENCIAS["T3S3"][0] == "T2S1" and trafico.grupo_rnv("BUS3OMAS")["longitud_max_m"] == "15.00"


def test_el_t3s3_del_conteo_se_suma_a_los_semirremolques_y_el_elegido_se_respeta(servidor, puente, plugin):
    p = {k: v for k, v in PROYECTO.items() if k != "vehiculo_diseno"}
    # 6 + 6 = 12 ≥ 9,12 (1 % de 912): juntos llegan al umbral (por separado, no)
    r = crear(puente, eje="Eje 1", simular=True, trafico_por_tipo={"Auto": 900, "T3S3": 6, "3S3": 6}, **p)
    assert r["propuesta_norma"]["proyecto"]["vehiculo_diseno"] == "T2S1"
    # elegido a propósito como vehiculo_diseno: el T3S3 de la tabla, con el aviso de los 22,00 m del RNV
    r2 = crear(puente, eje="Eje 1", simular=True, **{**PROYECTO, "vehiculo_diseno": "T3S3"})
    assert r2["propuesta_norma"]["proyecto"]["vehiculo_diseno"] == "T3S3"
    assert any("22,00 m" in a for a in r2["propuesta_norma"]["avisos"])


# ---------------------------------------------------------------------------------------------- auditoría 2 (N8, N10, N11, N14, N15)
def test_un_rigido_no_acepta_una_lista_de_separaciones(servidor, puente, plugin):
    p = {k: v for k, v in PROYECTO.items() if k != "vehiculo_diseno"}
    r = crear(puente, eje="Eje 1", trafico_por_tipo={"Auto": 800, "C3": 100}, separaciones_por_tipo={"C3": [5.5, 1.3]}, **p)
    assert servidor.llamadas == [] and "rígido" in [f for f in r["faltan"] if f["dato"] == "separaciones_por_tipo"][0]["motivo"]


def test_la_combi_es_vl_con_aviso_y_el_micro_b2(servidor, puente, plugin):
    p = {k: v for k, v in PROYECTO.items() if k != "vehiculo_diseno"}
    r = crear(puente, eje="Eje 1", simular=True, trafico_por_tipo={"Auto": 500, "Camioneta Rural (Combi)": 300}, **p)
    assert r["propuesta_norma"]["proyecto"]["vehiculo_diseno"] == "VL"
    assert any("M2" in a and "5,80 × 2,10" in a for a in r["propuesta_norma"]["avisos"])


def test_una_l_menor_que_la_equivalencia_avisa(servidor, puente, plugin):
    p = {k: v for k, v in PROYECTO.items() if k != "vehiculo_diseno"}
    r = crear(puente, eje="Eje 1", simular=True, trafico_por_tipo={"Auto": 800, "C3": 100},
              separaciones_por_tipo={"C3": 6.0}, **p)
    assert any("es menor que la de su equivalencia" in a for a in r["propuesta_norma"]["avisos"])


def test_las_separaciones_casan_por_el_codigo_del_encabezado(servidor, puente, plugin):
    p = {k: v for k, v in PROYECTO.items() if k != "vehiculo_diseno"}
    r = crear(puente, eje="Eje 1", simular=True, trafico_por_tipo={"Auto": 800, "Semi Trayler 3S2": 50},
              separaciones_por_tipo={"3S2": [5.6, 12.1]}, **p)
    assert abs(r["propuesta_norma"]["proyecto"]["l_m"] - math.sqrt(5.6 ** 2 + 12.1 ** 2)) < 1e-3
    assert not any("no están en el conteo" in a for a in r["propuesta_norma"]["avisos"])


def test_un_nombre_combinado_toma_el_de_mayor_l():
    lista = [{"codigo": "C2", "l_m": 8.8}, {"codigo": "C3", "l_m": 9.7}, {"codigo": "B2", "l_m": 10.55},
             {"codigo": "B3-1", "l_m": 9.95}]
    por = {v["codigo"]: v for v in lista}
    assert trafico.equivalencia("C3/C2", por, lambda v: v["l_m"])[0] == "C3"
    assert trafico.equivalencia("B2/B3", por, lambda v: v["l_m"])[0] == "B2"


def test_el_aviso_del_3s3_dice_22_m():
    assert "22,00 m" in trafico.EQUIVALENCIAS["3S3"][1] and "20,50 m" in trafico.EQUIVALENCIAS["3S2"][1]


def test_separaciones_sin_trafico_pregunta(servidor, puente, plugin):
    r = crear(puente, eje="Eje 1", separaciones_por_tipo={"C2": 9.0}, **PROYECTO)
    assert servidor.llamadas == [] and "separaciones_por_tipo" in [f["dato"] for f in r["faltan"]]



# ---------------------------------------------------------------------------------------------- auditoría 3
def test_i1_el_aviso_del_3s3_no_dice_que_no_esta_en_la_tabla(servidor, puente, plugin):
    p = {k: v for k, v in PROYECTO.items() if k != "vehiculo_diseno"}
    r = crear(puente, eje="Eje 1", simular=True, trafico_por_tipo={"Auto": 900, "T3S3": 6, "3S3": 6}, **p)
    avisos = r["propuesta_norma"]["avisos"]
    assert any("es el T3S3 de la T202.01" in a and "22,00 m" in a for a in avisos)
    assert not any("T3S3 no está en la T202.01" in a or "3S3 no está en la T202.01" in a for a in avisos)


def test_i3_el_c2_del_conteo_avisa_de_que_su_l_es_la_minima(servidor, puente, plugin):
    p = {k: v for k, v in PROYECTO.items() if k != "vehiculo_diseno"}
    r = crear(puente, eje="Eje 1", simular=True, trafico_por_tipo={"Auto": 800, "C2": 100}, **p)
    assert any("es la mínima de un camión" in a and "C2" in a for a in r["propuesta_norma"]["avisos"])
    assert "RNV" in r["propuesta_norma"]["proyecto"]["l_origen"]          # M8: la fuente de L, no «T202.01»
    assert r["propuesta_norma"]["curvas"][0].get("nota_l")


def test_vehiculo_diseno_c2_explicito(servidor, puente, plugin):
    r = crear(puente, eje="Eje 1", simular=True, **{**PROYECTO, "vehiculo_diseno": "C2"})
    assert r["propuesta_norma"]["proyecto"]["l_m"] == 8.8


@pytest.mark.parametrize("nombre, codigo", [("Camión ≥3E", "B4-1"), ("Camión >= 3E", "B4-1"), ("Bus =>3E", "B4-1"),
                                            ("Bus ≧3E", "B4-1"), ("Bus ⩾3E", "B4-1"), ("Bus 3E", "B3-1"), ("B3-1", "B3-1"),
                                            ("Camión 3E", "C3")])
def test_m1_variantes_de_mayor_o_igual(nombre, codigo):
    lista = [{"codigo": c} for c in ("B2", "B3-1", "B4-1", "C2", "C3")]
    assert trafico.equivalencia(nombre, {v["codigo"]: v for v in lista})[0] == codigo


def test_m9_separaciones_por_el_codigo_del_vehiculo(servidor, puente, plugin):
    p = {k: v for k, v in PROYECTO.items() if k != "vehiculo_diseno"}
    r = crear(puente, eje="Eje 1", simular=True, trafico_por_tipo={"Auto": 800, "Bus ≥3E": 100},
              separaciones_por_tipo={"B4-1": 11.5}, **p)
    assert r["propuesta_norma"]["proyecto"]["l_m"] == 11.5
    assert not any("no están en el conteo" in a for a in r["propuesta_norma"]["avisos"])


def test_el_micro_es_b2(servidor, puente, plugin):
    p = {k: v for k, v in PROYECTO.items() if k != "vehiculo_diseno"}
    r = crear(puente, eje="Eje 1", simular=True, trafico_por_tipo={"Auto": 800, "Micro": 100}, **p)
    assert r["propuesta_norma"]["proyecto"]["vehiculo_diseno"] == "B2"
