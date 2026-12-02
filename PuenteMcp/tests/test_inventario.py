# -*- coding: utf-8 -*-
"""comparar_inventarios (1.26.0, B-14.1): comparación de dos inventarios de inventario_dibujo con las tolerancias de
la prueba de réplica. Inventarios inventados con nombres genéricos (Eje 1, Corredor 1, Terreno); ningún dato real."""
import copy
import json

import pytest

import inventario


def _inventario():
    return {
        "formato": inventario.FORMATO, "version_plugin": "1.26.0", "fecha": "2026-12-02 10:00:00", "dibujo": "prueba.dwg",
        "secciones": list(inventario.SECCIONES),
        "ejes": [{
            "nombre": "Eje 1", "inicio": 0.0, "fin": 831.3274, "longitud": 831.3274,
            "pis": {"alineamiento": "Eje 1", "numero_pi": 2, "pis": [
                {"numero": 1, "x": 1300.0, "y": 2000.0, "radio": 150.0, "longitud_curva": 117.81, "progresiva": 300.0,
                 "progresiva_texto": "0+300.000",
                 "espiral_entrada": {"longitud": 40.0, "a": 77.4597}, "espiral_salida": {"longitud": 40.0, "a": 77.4597}},
                {"numero": 2, "x": 1300.0, "y": 2300.0, "radio": 200.0, "longitud_curva": 157.08, "progresiva": 600.0},
            ]},
            "peralte": {"tiene_peralte": True, "numero_estaciones": 2, "curvas": [{"nombre": "Curva 1", "estaciones": [
                {"progresiva": 220.0, "pendientes": {"Izquierda carril": -2.0, "Derecha carril": -2.0}},
                {"progresiva": 260.0, "pendientes": {"Izquierda carril": 6.0, "Derecha carril": -6.0}}]}]},
            "perfiles": [
                {"nombre": "Terreno", "tipo": "EG", "muestras": [{"progresiva": 0.0, "cota": 100.0}, {"progresiva": 831.3274, "cota": 104.2}]},
                {"nombre": "Rasante 1", "tipo": "FG", "pvis": 3, "lista_pvis": [
                    {"n": 1, "progresiva": 0.0, "cota": 100.0}, {"n": 2, "progresiva": 400.0, "cota": 110.0, "longitud_curva": 80.0},
                    {"n": 3, "progresiva": 831.3274, "cota": 105.0}]},
            ],
            "handle": "2A3F",
        }],
        "ensamblajes": [{"nombre": "Ensamblaje 1", "grupos": [{"nombre": "Izquierda", "subensamblajes": [
            {"nombre": "Carril", "clase": "Subassembly.LaneSuperelevationAOR", "parametros": {"Width": 3.6, "Default Slope": -0.02}}]}]}],
        "corredores": [{"nombre": "Corredor 1", "regiones": [
            {"linea_base": "LB 1", "indice": 0, "nombre": "R01", "inicio": 0.0, "fin": 400.0},
            {"linea_base": "LB 1", "indice": 1, "nombre": "R02", "inicio": 400.0, "fin": 831.3274}]}],
        "superficies": [
            {"nombre": "Terreno", "tipo": "TinSurface", "puntos": 1250, "definicion": [
                {"indice": 0, "tipo": "dem", "archivo": "terreno.tif", "ruta": "C:\\Proyectos\\a\\terreno.tif", "activa": True},
                {"indice": 1, "tipo": "contorno", "nombre": "Exterior", "activa": True}]},
            {"nombre": "VOL 1", "tipo": "TinVolumeSurface", "volumen": {"corte": 10000.0, "relleno": 4000.0, "neto": 6000.0}},
        ],
        "lineas_muestreo": [{"nombre": "Muestreo 1", "n_lineas": 43, "inicio": 0.0, "fin": 831.3274}],
        "intersecciones": [],
        "recuento": {"ejes": 1}, "errores": [],
    }


def _fila(r, tipo):
    return next(f for f in r["tabla"] if f["tipo"] == tipo)


def test_un_inventario_es_igual_a_si_mismo():
    a = _inventario()
    r = inventario.comparar(a, copy.deepcopy(a))
    assert r["pasa"] is True
    for f in r["tabla"]:
        assert f["distintos"] == 0 and f["faltan"] == 0 and f["sobran"] == 0
    assert _fila(r, "ejes")["iguales"] == 1
    assert "| ejes | 1 | 1 | 1 | 0 |  | 0 | 0 |" in r["texto"]


def test_lo_que_cambia_siempre_entre_dibujos_no_cuenta():
    a, b = _inventario(), _inventario()
    b["fecha"] = "2026-12-03 11:00:00"
    b["dibujo"] = "replica.dwg"
    b["ejes"][0]["handle"] = "FFFF"
    b["ejes"][0]["pis"]["pis"][0]["progresiva_texto"] = "otro texto"
    b["superficies"][0]["definicion"][0]["ruta"] = "D:\\otra\\carpeta\\terreno.tif"
    b["recuento"] = {"ejes": 99}
    assert inventario.comparar(a, b)["pasa"] is True


def test_dentro_de_tolerancia_es_igual_y_fuera_es_distinto():
    a, b = _inventario(), _inventario()
    b["ejes"][0]["pis"]["pis"][0]["x"] = 1300.0009            # coordenada ±0,001: igual
    b["ejes"][0]["pis"]["pis"][1]["radio"] = 200.002          # radio ±0,001: distinto
    r = inventario.comparar(a, b)
    assert r["pasa"] is False
    f = _fila(r, "ejes")
    assert f["distintos"] == 1 and f["iguales"] == 0
    assert f["diferencia_maxima"] == pytest.approx(0.002)
    dif = r["detalle"]["ejes"]["distintos"][0]["diferencias"]
    assert len(dif) == 1
    assert dif[0]["ruta"] == "pis.pis[2].radio" and dif[0]["categoria"] == "radio" and dif[0]["tolerancia"] == 0.001


def test_tolerancias_por_tipo_de_dato():
    assert inventario.categoria("longitud", "pis.pis[1].espiral_entrada.longitud") == "longitud_espiral"
    assert inventario.categoria("a", "pis.pis[1].espiral_entrada.a") == "parametro_espiral"
    assert inventario.categoria("longitud_curva", "pis.pis[1].longitud_curva") == "longitud"
    assert inventario.categoria("progresiva", "peralte.curvas[Curva 1].estaciones[0].progresiva") == "progresiva_peralte"
    assert inventario.categoria("progresiva", "lista_pvis[1].progresiva") == "progresiva"
    assert inventario.categoria("Izquierda carril", "peralte.curvas[Curva 1].estaciones[0].pendientes.Izquierda carril") == "pendiente"
    assert inventario.categoria("Width", "grupos[Izquierda].subensamblajes[Carril].parametros.Width") == "parametro"
    assert inventario.categoria("corte", "volumen.corte") == "volumen"
    assert inventario.categoria("desplazamiento_nominal", "bordes.bordes[x].desplazamiento_nominal") == "desplazamiento"
    assert inventario.categoria("min_z", "extension.min_z") == "cota"
    assert inventario.categoria("x", "pis.pis[1].x") == "coordenada"


def test_longitud_de_espiral_mas_estricta_que_la_del_eje():
    a, b = _inventario(), _inventario()
    b["ejes"][0]["longitud"] = 831.3324                        # longitud ±0,01: igual
    b["ejes"][0]["pis"]["pis"][0]["espiral_entrada"]["longitud"] = 40.005   # espiral ±0,001: distinta
    r = inventario.comparar(a, b)
    rutas = [d["ruta"] for d in r["detalle"]["ejes"]["distintos"][0]["diferencias"]]
    assert rutas == ["pis.pis[1].espiral_entrada.longitud"]


def test_volumen_relativo_medio_por_ciento():
    a, b = _inventario(), _inventario()
    b["superficies"][1]["volumen"]["corte"] = 10049.0           # 0,49 %: igual
    assert inventario.comparar(a, b)["pasa"] is True
    b["superficies"][1]["volumen"]["corte"] = 10051.0           # 0,51 %: distinto
    r = inventario.comparar(a, b)
    d = r["detalle"]["superficies"]["distintos"][0]
    assert d["nombre"] == "VOL 1" and d["diferencias"][0]["tolerancia"] == pytest.approx(50.0)


def test_peralte_a_la_centesima_de_por_ciento():
    a, b = _inventario(), _inventario()
    b["ejes"][0]["peralte"]["curvas"][0]["estaciones"][1]["pendientes"]["Izquierda carril"] = 6.009
    b["ejes"][0]["peralte"]["curvas"][0]["estaciones"][1]["progresiva"] = 260.009
    assert inventario.comparar(a, b)["pasa"] is True
    b["ejes"][0]["peralte"]["curvas"][0]["estaciones"][1]["pendientes"]["Izquierda carril"] = 6.02
    assert inventario.comparar(a, b)["pasa"] is False


def test_parametros_de_ensamblaje_a_la_diezmilesima():
    a, b = _inventario(), _inventario()
    b["ensamblajes"][0]["grupos"][0]["subensamblajes"][0]["parametros"]["Width"] = 3.60009
    assert inventario.comparar(a, b)["pasa"] is True
    b["ensamblajes"][0]["grupos"][0]["subensamblajes"][0]["parametros"]["Width"] = 3.6002
    assert _fila(inventario.comparar(a, b), "ensamblajes")["distintos"] == 1


def test_enteros_y_textos_exactos():
    a, b = _inventario(), _inventario()
    b["superficies"][0]["puntos"] = 1249
    b["superficies"][0]["definicion"][1]["nombre"] = "Otro"
    r = inventario.comparar(a, b)
    dif = {d["ruta"]: d for d in r["detalle"]["superficies"]["distintos"][0]["diferencias"]}
    assert set(dif) == {"puntos", "definicion[1].nombre"}
    assert dif["puntos"]["tolerancia"] == 0


def test_archivo_por_nombre_sin_carpeta():
    a, b = _inventario(), _inventario()
    b["superficies"][0]["definicion"][0]["archivo"] = "TERRENO.TIF"
    assert inventario.comparar(a, b)["pasa"] is True
    b["superficies"][0]["definicion"][0]["archivo"] = "otro.tif"
    assert inventario.comparar(a, b)["pasa"] is False


def test_faltan_y_sobran_objetos_y_elementos():
    a, b = _inventario(), _inventario()
    b["corredores"] = []
    b["lineas_muestreo"].append({"nombre": "Muestreo 2", "n_lineas": 10})
    b["ejes"][0]["perfiles"][1]["lista_pvis"].pop(1)          # falta el PVI 2 en la réplica
    r = inventario.comparar(a, b)
    assert r["pasa"] is False
    assert _fila(r, "corredores")["faltan"] == 1
    assert r["detalle"]["corredores"]["faltan_en_replica"] == ["Corredor 1"]
    assert _fila(r, "lineas_muestreo")["sobran"] == 1
    dif = r["detalle"]["ejes"]["distintos"][0]["diferencias"]
    assert any(d["ruta"] == "perfiles[Rasante 1].lista_pvis[2]" and d.get("falta_en_replica") for d in dif)


def test_regiones_por_linea_base_e_indice():
    a, b = _inventario(), _inventario()
    b["corredores"][0]["regiones"].reverse()                  # el orden no importa: se emparejan por linea_base+indice
    assert inventario.comparar(a, b)["pasa"] is True
    b["corredores"][0]["regiones"][0]["fin"] = 831.0
    dif = inventario.comparar(a, b)["detalle"]["corredores"]["distintos"][0]["diferencias"]
    assert dif[0]["ruta"] == "regiones[LB 1/1].fin"


def test_lista_sin_clave_se_compara_por_posicion():
    a, b = _inventario(), _inventario()
    b["ejes"][0]["perfiles"][0]["muestras"][1]["cota"] = 104.2005
    assert inventario.comparar(a, b)["pasa"] is True
    b["ejes"][0]["perfiles"][0]["muestras"].append({"progresiva": 900.0, "cota": 1.0})
    dif = inventario.comparar(a, b)["detalle"]["ejes"]["distintos"][0]["diferencias"]
    assert dif[0]["ruta"] == "perfiles[Terreno].muestras[2]" and dif[0]["sobra_en_replica"]


def test_tolerancias_pedidas_e_ignorar():
    a, b = _inventario(), _inventario()
    b["ejes"][0]["pis"]["pis"][1]["radio"] = 200.002
    assert inventario.comparar(a, b, tolerancias={"radio": 0.005})["pasa"] is True
    assert inventario.comparar(a, b, tolerancias='{"radio": 0.005}')["pasa"] is True
    assert inventario.comparar(a, b, ignorar=["radio"])["pasa"] is True
    with pytest.raises(inventario.ErrorInventario, match="desconocida"):
        inventario.comparar(a, b, tolerancias={"nada": 1})
    with pytest.raises(inventario.ErrorInventario, match="mayor o igual"):
        inventario.comparar(a, b, tolerancias={"radio": -1})


def test_max_diferencias_recorta_el_detalle_pero_no_el_numero():
    a, b = _inventario(), _inventario()
    for pv in b["ejes"][0]["perfiles"][1]["lista_pvis"]:
        pv["cota"] += 1
    d = inventario.comparar(a, b, max_diferencias=2)["detalle"]["ejes"]["distintos"][0]
    assert d["n_diferencias"] == 3 and len(d["diferencias"]) == 2


def test_leer_y_comparar_archivos(tmp_path):
    ra, rb, salida = tmp_path / "ref.json", tmp_path / "rep.json", tmp_path / "sub" / "comparacion.json"
    ra.write_text(json.dumps(_inventario()), encoding="utf-8")
    rb.write_text(json.dumps(_inventario()), encoding="utf-8")
    r = inventario.comparar_archivos(str(ra), str(rb), ruta_salida=str(salida))
    assert r["pasa"] is True and salida.exists()
    assert json.loads(salida.read_text(encoding="utf-8"))["pasa"] is True


def test_errores_de_lectura_claros(tmp_path):
    with pytest.raises(inventario.ErrorInventario, match="No existe el inventario"):
        inventario.leer(str(tmp_path / "no.json"))
    malo = tmp_path / "malo.json"
    malo.write_text("{no es json", encoding="utf-8")
    with pytest.raises(inventario.ErrorInventario, match="como JSON"):
        inventario.leer(str(malo))
    otro = tmp_path / "otro.json"
    otro.write_text(json.dumps({"formato": "otro"}), encoding="utf-8")
    with pytest.raises(inventario.ErrorInventario, match="no es un inventario"):
        inventario.leer(str(otro))
