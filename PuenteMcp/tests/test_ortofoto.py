"""1.25.0 (bloque E, P§8): comparar_con_ortofoto con una ortofoto SINTÉTICA (no se sube ninguna ortofoto real).

La imagen es gris claro (200) con una franja oscura (60) de 7 m de ancho centrada en y = 50 (una vía hacia el este) y
10 cm por píxel. El archivo de mundo pone la esquina superior izquierda en (0, 100).
"""
import json
import math
import os

import pytest
from PIL import Image, ImageDraw

import ortofoto
from conftest import ejecutar

PX = 0.1


def crear_mosaico(carpeta, centro_y=50.0, ancho=7.0, curva=False):
    img = Image.new("L", (1000, 1000), 200)
    d = ImageDraw.Draw(img)
    if not curva:
        fila_sup = int(round((100 - (centro_y + ancho / 2)) / PX))
        fila_inf = int(round((100 - (centro_y - ancho / 2)) / PX))
        d.rectangle([0, fila_sup, 999, fila_inf], fill=60)
    else:
        # una curva de radio 40 m centrada en (50, 10): la vía la sigue (anillo de 36,5 a 43,5 m)
        for c in range(1000):
            for f in range(1000):
                x, y = c * PX, 100 - f * PX
                r = math.hypot(x - 50, y - 10)
                if 36.5 <= r <= 43.5 and y >= 10:
                    img.putpixel((c, f), 60)
    img.save(os.path.join(carpeta, "orto.jpg"), quality=95)
    with open(os.path.join(carpeta, "orto.jgw"), "w") as f:
        f.write(f"{PX}\n0\n0\n{-PX}\n{PX / 2}\n{100 - PX / 2}\n")


def muestras_rectas(y_eje, pks):
    return [{"pk": pk, "x": 10 + pk, "y": y_eje, "nx": 0.0, "ny": -1.0} for pk in pks]


def test_mosaico_lee_el_archivo_de_mundo(tmp_path):
    crear_mosaico(str(tmp_path))
    m = ortofoto.Mosaico(str(tmp_path))
    assert len(m.teselas) == 1
    assert m.gris(20, 50) < 100 and m.gris(20, 60) > 150 and m.gris(200, 50) is None


def test_carpeta_sin_imagenes_dice_que_hacer(tmp_path):
    (tmp_path / "x.ecw").write_bytes(b"")
    with pytest.raises(ortofoto.ErrorOrtofoto, match="GDAL"):
        ortofoto.Mosaico(str(tmp_path))
    with pytest.raises(ortofoto.ErrorOrtofoto, match="No existe"):
        ortofoto.Mosaico(str(tmp_path / "no"))


def test_verificar_mide_los_bordes_y_el_ancho(tmp_path):
    crear_mosaico(str(tmp_path))
    m = ortofoto.Mosaico(str(tmp_path))
    # eje 0,3 m al norte del centro de la vía: el centro medido sale a +0,3 (a la derecha, hacia el sur)
    r = ortofoto.verificar(m, muestras_rectas(50.3, [0, 20, 40]), media_calzada=3.6)
    for f in r["filas"]:
        assert f["valido"] and abs(f["ancho"] - 7.0) <= 0.3 and abs(f["centro"] - 0.3) <= 0.3
        assert f["diseno_dentro"] is False   # 3,6 m a cada lado del eje no cabe en 7 m desplazados 0,3
    assert r["resumen"]["validas"] == 3 and abs(r["resumen"]["ancho_medio"] - 7.0) <= 0.3


def test_un_ancho_fuera_de_rango_no_vale(tmp_path):
    crear_mosaico(str(tmp_path), ancho=10)
    r = ortofoto.verificar(ortofoto.Mosaico(str(tmp_path)), muestras_rectas(50, [10]))
    assert r["filas"][0]["valido"] is False and "fuera de 5.8" in r["filas"][0]["motivo"]


def test_douglas_peucker_y_circulo():
    pts = [(0, 0), (1, 0.01), (2, 0), (3, 1), (4, 2)]
    assert ortofoto.douglas_peucker(pts, 0.1) == [(0, 0), (2, 0), (4, 2)]
    circ = [(50 + 40 * math.cos(a / 10), 10 + 40 * math.sin(a / 10)) for a in range(5, 25)]
    assert abs(ortofoto.ajustar_circulo(circ) - 40) < 1e-6
    assert ortofoto.ajustar_circulo([(0, 0), (1, 1), (2, 2)]) is None
    with pytest.raises(ortofoto.ErrorOrtofoto):
        ortofoto.progresivas(0, 1e6, 0.1)


def test_trazar_una_recta_da_dos_vertices(tmp_path):
    crear_mosaico(str(tmp_path))
    r = ortofoto.trazar(ortofoto.Mosaico(str(tmp_path)), muestras_rectas(50.4, range(0, 61, 5)))
    assert len(r["vertices"]) == 2 and r["radios_por_pi"] == []
    assert all(abs(v[1] - 50) <= 0.3 for v in r["vertices"])


def test_la_herramienta_del_puente_lee_el_eje_con_pk_a_punto(servidor, puente, tmp_path):
    crear_mosaico(str(tmp_path))
    servidor.herramienta("pk_a_punto")

    def punto(cuerpo):
        a = cuerpo["args"]
        # eje recto hacia el este en y = 50,2; desplazamiento positivo a la derecha (sur)
        return {"ok": True, "result": {"x": 10 + a["pk"], "y": 50.2 - a.get("desplazamiento", 0)}}
    servidor.respuestas["pk_a_punto"] = punto
    texto = ejecutar(puente.comparar_con_ortofoto("verificar", "Eje 1", str(tmp_path), 0, 20, 10))
    r = json.loads(texto)
    assert r["ok"] and r["resumen"]["validas"] == 3 and abs(r["resumen"]["desviacion_media"] - 0.2) <= 0.3
    assert len([c for c in servidor.llamadas if c["tool"] == "pk_a_punto"]) == 6
    malo = json.loads(ejecutar(puente.comparar_con_ortofoto("medir", "Eje 1", str(tmp_path))))
    assert malo["ok"] is False and "verificar" in malo["error"]
