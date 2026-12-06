# -*- coding: utf-8 -*-
"""Las herramientas que el puente amplía con la norma DG-2018 (AMPLIACIONES_NORMA) se siguen ampliando con los
parámetros que publica de verdad el plugin (leídos del código C#, parametros_plugin.py).

Validación de la 1.25.0 (30/11/2026, F2): el plugin 1.25 publicaba 'bombeo' en aplicar_peralte, que también era un
campo de la norma; el puente dejó de ampliar la herramienta y perdía velocidad_diseno sin aviso. Las pruebas no lo
vieron porque usaban una lista de parámetros vieja.
"""
import pytest

import main
from parametros_plugin import parametros_publicados

AMPLIADAS = sorted(main.AMPLIACIONES_NORMA)


@pytest.mark.parametrize("herramienta", AMPLIADAS)
def test_ningun_campo_de_la_norma_choca_con_un_parametro_del_plugin(herramienta):
    modulo = main.AMPLIACIONES_NORMA[herramienta][0]
    parametros = parametros_publicados(herramienta)
    compartidos = set(getattr(modulo, "CAMPOS_COMPARTIDOS", ()))
    nombres = {p["name"] for p in parametros}
    choques = sorted((nombres & set(modulo.CAMPOS)) - compartidos)
    assert choques == [], (f"{herramienta}: el plugin publica {choques}, que también son campos de la norma en "
                           f"{modulo.__name__}. Renombra uno o decláralo en CAMPOS_COMPARTIDOS si es el mismo dato.")
    assert modulo.campos_que_chocan(parametros) == []


@pytest.mark.parametrize("herramienta", AMPLIADAS)
def test_el_puente_amplia_la_herramienta_con_los_parametros_reales(herramienta):
    modulo = main.AMPLIACIONES_NORMA[herramienta][0]
    parametros = parametros_publicados(herramienta)
    faltan = sorted(modulo.PARAMETROS_NECESARIOS - {p["name"] for p in parametros})
    assert faltan == [], f"{herramienta}: el plugin ya no publica {faltan}, que el puente necesita para ampliarla"
    assert modulo.se_puede_ampliar(parametros), f"{herramienta}: el puente no la ampliaría con la norma"


@pytest.mark.parametrize("herramienta", AMPLIADAS)
def test_el_esquema_tiene_los_campos_de_la_norma_una_sola_vez(herramienta):
    modulo = main.AMPLIACIONES_NORMA[herramienta][0]
    parametros = parametros_publicados(herramienta)
    manejador = main._crear_handler(herramienta, parametros, "descripción")
    modelo = manejador.__annotations__["args"]
    campos = modelo.model_fields
    assert set(modulo.CAMPOS) <= set(campos)
    assert {p["name"] for p in parametros} <= set(campos)
    assert "DG-2018" in manejador.__doc__


def test_los_compartidos_conservan_el_tipo_del_plugin_y_explican_la_norma():
    import norma_peralte as npe
    parametros = parametros_publicados("aplicar_peralte")
    modelo = main._crear_handler("aplicar_peralte", parametros, "").__annotations__["args"]
    for campo in npe.CAMPOS_COMPARTIDOS:
        del_plugin = next(p for p in parametros if p["name"] == campo)
        descripcion = modelo.model_fields[campo].description
        assert descripcion.startswith(del_plugin["description"])
        assert "Con la norma DG-2018" in descripcion


def test_el_lector_del_codigo_ve_los_parametros_de_la_1_25():
    nombres = [p["name"] for p in parametros_publicados("aplicar_peralte")]
    assert nombres == ["alineamiento", "curvas", "pis", "reemplazar", "confirmar_reemplazo", "solo_bombeo", "bombeo",
                       "bombeo_bermas", "simular", "pedido"]
    desplazamiento = next(p for p in parametros_publicados("crear_bordes_calzada") if p["name"] == "desplazamiento")
    assert desplazamiento["type"] == "number" and desplazamiento["required"] is True
