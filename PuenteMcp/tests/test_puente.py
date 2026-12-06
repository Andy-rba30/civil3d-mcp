# -*- coding: utf-8 -*-
"""Pruebas del puente sin Civil 3D: contra el servidor falso de conftest.py."""
import json

import httpx
import pytest

from conftest import ejecutar

P_CORREDOR = {"name": "corredor", "type": "string", "description": "Nombre del corredor", "required": True}
P_SIMULAR = {"name": "simular", "type": "boolean", "description": "Con true devuelve lo que haría sin tocar nada"}
P_TIMEOUT = {"name": "timeout_s", "type": "number", "description": "Segundos"}


def nombres(puente):
    """Herramientas que vienen del plugin: sin las locales del puente (buscar_api desde 1.5.0, siempre presente)."""
    return sorted(t.name for t in puente.mcp._tool_manager.list_tools() if t.name not in puente.HERRAMIENTAS_LOCALES)


# ---------------------------------------------------------------------------------------------- registro dinámico
def test_registra_las_herramientas_que_publica_el_plugin(servidor, puente):
    servidor.herramienta("ping")
    servidor.herramienta("listar_regiones", [P_CORREDOR], "Regiones de un corredor")
    r = ejecutar(puente.sincronizar_herramientas())
    assert r["estado"] == "ok" and r["añadidas"] == ["ping", "listar_regiones"] and r["quitadas"] == []
    assert nombres(puente) == ["listar_regiones", "ping"]
    herramienta = puente.mcp._tool_manager.get_tool("listar_regiones")
    assert herramienta.description == "Regiones de un corredor"
    esquema = herramienta.parameters
    modelo = esquema["$defs"]["listar_regiones_Model"]
    assert modelo["properties"]["corredor"]["type"] == "string" and modelo["required"] == ["corredor"]
    assert esquema["required"] == ["args"], "el agente pasa los argumentos dentro de 'args'"
    # segunda pasada sin cambios: nada que añadir ni quitar
    r = ejecutar(puente.sincronizar_herramientas())
    assert r == {"estado": "ok", "añadidas": [], "quitadas": []}


def test_quita_las_herramientas_que_desaparecen(servidor, puente):
    servidor.herramienta("ping")
    servidor.herramienta("vieja")
    ejecutar(puente.sincronizar_herramientas())
    assert "vieja" in nombres(puente)
    servidor.tools = [t for t in servidor.tools if t["name"] != "vieja"]
    r = ejecutar(puente.sincronizar_herramientas())
    assert r["quitadas"] == ["vieja"] and nombres(puente) == ["ping"]
    assert puente.known_tools == {"ping"}


def test_vuelve_a_registrar_si_cambian_los_parametros(servidor, puente):
    """1.23.0: si el plugin cambia los parámetros de una herramienta ya registrada, el puente la registra de nuevo
    (antes descartaba sin aviso los argumentos nuevos, como 'estilo_codigos' de crear_ensamblaje)."""
    servidor.herramienta("crear_x", [{"name": "nombre", "type": "string", "required": True}])
    ejecutar(puente.sincronizar_herramientas())
    servidor.tools = []
    servidor.herramienta("crear_x", [{"name": "nombre", "type": "string", "required": True}, {"name": "estilo", "type": "string"}])
    r = ejecutar(puente.sincronizar_herramientas())
    assert r["estado"] == "ok" and r["actualizadas"] == ["crear_x"] and r["añadidas"] == [] and r["quitadas"] == []
    modelo = puente.mcp._tool_manager.get_tool("crear_x").parameters["$defs"]["crear_x_Model"]["properties"]
    assert "estilo" in modelo
    assert ejecutar(puente.sincronizar_herramientas()) == {"estado": "ok", "añadidas": [], "quitadas": []}


def test_tipos_del_contrato(servidor, puente):
    servidor.herramienta("h", [
        {"name": "n", "type": "number", "required": True},
        {"name": "b", "type": "boolean"},
        {"name": "s", "type": "string"},
        {"name": "j", "type": "json", "description": "Lista JSON. Ejemplo: [{\"region\":\"0\"}]"},
    ])
    ejecutar(puente.sincronizar_herramientas())
    modelo = puente.mcp._tool_manager.get_tool("h").parameters["$defs"]["h_Model"]["properties"]
    assert modelo["n"]["type"] == "number"
    assert {"type": "boolean"} in modelo["b"]["anyOf"]
    assert {"type": "string"} in modelo["s"]["anyOf"]
    assert {"type": "string"} in modelo["j"]["anyOf"], "json se expone como texto"
    assert "Ejemplo" in modelo["j"]["description"]
    assert puente.type_to_python("json") is str


def test_sin_conexion_y_401_al_sincronizar(servidor, puente, monkeypatch):
    servidor.herramienta("ping")
    monkeypatch.setenv("ARBA_MCP_PORT", "1")   # nadie escucha
    assert ejecutar(puente.sincronizar_herramientas())["estado"] == "sin_conexion"
    monkeypatch.setenv("ARBA_MCP_PORT", str(servidor.puerto))
    servidor.token = "b" * 64                  # Civil 3D se reinició: el archivo aún tiene el token viejo
    r = ejecutar(puente.sincronizar_herramientas())
    assert r["estado"] == "401" and puente._cached_token is None, "olvida el token para releerlo"


# ---------------------------------------------------------------------------------------------- timeout por herramienta
@pytest.mark.parametrize("nombre, parametros, args, esperado", [
    ("listar_alineamientos", [], {}, 30),
    ("asignar_objetivo", [P_CORREDOR, P_SIMULAR], {}, 120),
    ("ejecutar_comando", [P_TIMEOUT], {}, 120),
    ("abrir_dibujo", [], {}, 120),
    ("reconstruir_corredor", [P_CORREDOR, P_SIMULAR], {}, 300),
    ("crear_corredor", [P_SIMULAR], {}, 300),   # 1.11.0: crea y reconstruye el corredor
    ("crear_superficies_corredor", [P_CORREDOR, P_SIMULAR], {}, 300),   # 1.12.0: crea las superficies Top y Datum y reconstruye el corredor
    ("crear_secciones", [P_SIMULAR], {}, 300),   # 1.13.0: muestrea el terreno y el corredor y crea una vista por línea
    ("calcular_volumenes", [P_SIMULAR], {}, 300),   # 1.14.0: superficie de volumen de un terreno grande y tabla por progresivas
    ("landxml", [P_TIMEOUT, P_SIMULAR], {}, 300),
    ("ejecutar_comando", [P_TIMEOUT], {"timeout_s": 200}, 210),
    ("exportar_imx", [P_TIMEOUT], {"timeout_s": 600}, 610),
    ("ejecutar_comando", [P_TIMEOUT], {"timeout_s": 5}, 120),
    ("ejecutar_comando", [P_TIMEOUT], {"timeout_s": "no"}, 120),
])
def test_timeout_por_herramienta(puente, nombre, parametros, args, esperado):
    assert puente._timeout_s(nombre, parametros, args) == esperado


def test_el_timeout_elegido_viaja_en_la_peticion(servidor, puente):
    servidor.herramienta("reconstruir_corredor", [P_CORREDOR, P_SIMULAR])
    servidor.respuestas["reconstruir_corredor"] = {"ok": True, "tool": "reconstruir_corredor", "ms": 5, "result": {"simulado": False}}
    ejecutar(puente.sincronizar_herramientas())
    ejecutar(puente.mcp.call_tool("reconstruir_corredor", {"args": {"corredor": "C1"}}))
    assert servidor.llamadas[-1] == {"tool": "reconstruir_corredor", "args": {"corredor": "C1"}, "timeout_s": 300}


# ---------------------------------------------------------------------------------------------- token y 401
def test_reintenta_una_vez_ante_401_releyendo_el_token(servidor, puente, tmp_path):
    servidor.respuestas["ping"] = {"ok": True, "result": {"plugin": "ArbaMcp"}}
    assert ejecutar(puente._c3d_execute("ping", {}, 30)) == {"plugin": "ArbaMcp"}
    # Civil 3D arranca de nuevo: token nuevo en el archivo, el puente aún tiene el viejo en memoria
    servidor.token = "c" * 64
    (tmp_path / "token").write_text(servidor.token, encoding="utf-8")
    assert ejecutar(puente._c3d_execute("ping", {}, 30)) == {"plugin": "ArbaMcp"}
    tokens = [t for (m, r, t) in servidor.peticiones if r == "/execute"]
    assert tokens == ["a" * 64, "a" * 64, "c" * 64], "una petición con el viejo (401) y el reintento con el nuevo"
    # si el archivo tampoco tiene el token bueno, el reintento es uno solo y se informa
    servidor.token = "d" * 64
    r = ejecutar(puente._c3d_execute("ping", {}, 30))
    assert r == {"ok": False, "error": "Error HTTP 401 de Civil 3D"}
    assert len([1 for (m, ru, t) in servidor.peticiones if ru == "/execute"]) == 5


# ---------------------------------------------------------------------------------------------- JSON y errores
def test_devuelve_json_valido_con_tildes(servidor, puente):
    servidor.herramienta("listar_regiones", [P_CORREDOR])
    servidor.respuestas["listar_regiones"] = {"ok": True, "result": [{"nombre": "Región 1 – Ñandú", "ensamblaje": "Calzada 7 m", "inicio": 0.0}]}
    ejecutar(puente.sincronizar_herramientas())
    resultado = ejecutar(puente.mcp.call_tool("listar_regiones", {"args": {"corredor": "C1"}}))
    texto = resultado.content[0].text
    assert "Región 1 – Ñandú" in texto and "\\u00" not in texto
    assert json.loads(texto)["result"][0]["ensamblaje"] == "Calzada 7 m"   # las listas van envueltas con los tiempos (1.3.0)


def test_a_texto_con_objetos_no_serializables():
    import main
    assert main._a_texto({"a": 1}) == '{"a": 1}'
    assert json.loads(main._a_texto({1, 2}))["ok"] is True


def test_error_del_plugin_se_traduce(servidor, puente):
    servidor.respuestas["asignar_objetivo"] = {"ok": False, "error": "No existe el corredor 'X'."}
    r = ejecutar(puente._c3d_execute("asignar_objetivo", {"corredor": "X"}, 120))
    assert r == {"ok": False, "error": "Error de Civil 3D: No existe el corredor 'X'."}


def test_connect_error_se_traduce_al_mensaje_del_contrato(puente, monkeypatch):
    monkeypatch.setenv("ARBA_MCP_PORT", "1")
    r = ejecutar(puente._c3d_execute("ping", {}, 30))
    assert r == {"ok": False, "error": "Civil 3D no está abierto o ArbaMcp no cargó; pulsa Conexión IA en la pestaña ARBA"}


def test_timeout_se_traduce_al_mensaje_del_contrato(servidor, puente, monkeypatch):
    async def lento(*a, **k):
        raise httpx.ReadTimeout("lento")
    monkeypatch.setattr(httpx.AsyncClient, "post", lento)
    r = ejecutar(puente._c3d_execute("reconstruir_corredor", {"corredor": "C1"}, 300))
    assert r == {"ok": False, "error": "Civil 3D no respondió en 300 s; puede estar ocupado o con un cuadro de diálogo abierto (usa capturar_pantalla)"}


def test_timeout_real_con_un_servidor_lento(servidor, puente, monkeypatch):
    # El puente espera timeout_s + 10 segundos: con timeout_s=0 y el servidor durmiendo más de 10 s tardaría;
    # se acorta el margen con un reloj falso vía monkeypatch del cliente.
    servidor.retardo_s = 0.6
    servidor.respuestas["ping"] = {"ok": True, "result": {}}
    original = httpx.AsyncClient.post

    async def post_corto(self, *a, **k):
        k["timeout"] = 0.2
        return await original(self, *a, **k)
    monkeypatch.setattr(httpx.AsyncClient, "post", post_corto)
    r = ejecutar(puente._c3d_execute("ping", {}, 7))
    assert r["ok"] is False and "7 s" in r["error"]


# ---------------------------------------------------------------------------------------------- servidor
def test_construir_app_expone_mcp_y_sse(puente):
    app = puente.construir_app()
    rutas = sorted(getattr(r, "path", "") for r in app.routes)
    assert "/mcp" in rutas and "/sse" in rutas
    assert puente.PUERTO_PUENTE == 8001
    assert puente.__version__ == "1.30.0"


def _herramientas_del_plugin() -> list:
    """Los nombres que registra el plugin (Registrar(new Herramienta { Nombre = ... }) en ArbaMcp/*.cs), resolviendo
    las constantes de texto de ArbaMcp y ArbaMcp.Nucleo."""
    import glob
    import os
    import re
    raiz = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
    fuentes = {f: open(f, encoding="utf-8").read()
               for f in glob.glob(os.path.join(raiz, "ArbaMcp", "*.cs")) + glob.glob(os.path.join(raiz, "ArbaMcp.Nucleo", "*.cs"))}
    constantes = {}
    for texto in fuentes.values():
        for m in re.finditer(r'const string (\w+)\s*=\s*"([^"]+)"', texto):
            constantes.setdefault(m.group(1), m.group(2))
    nombres = []
    for f, texto in fuentes.items():
        if os.path.basename(os.path.dirname(f)) != "ArbaMcp":
            continue
        for m in re.finditer(r'Registrar\(new Herramienta\s*\{\s*Nombre\s*=\s*(?:"([^"]+)"|(\w+))', texto):
            nombres.append(m.group(1) or constantes[m.group(2)])
    return nombres


def test_recuento_de_herramientas_1_24_0(servidor, puente):
    """1.28.0: 68 del plugin y 75 en total (el puente suma optimizar_geometria). 1.27.0: 68 y 74 (red_tuberias).
    1.25.0, bloque B: 67 del plugin (regiones sustituye a dividir_region y establecer_rango_region) y 72 en total;
    bloque C: 65 y 70 (superficie sustituye a pegar_superficie, agregar_linea_rotura_superficie y
    agregar_contorno_superficie_corredor); bloque D: 67 y 72 (editar_alineamiento y editar_rasante); bloque E: 67 y 73 (landxml sustituye a
    exportar_landxml y el puente suma comparar_con_ortofoto). Rama de la 1.28.0 antes de la 1.27.0: 67 y 74.
    1.29.0: 69 y 76 (el plugin suma interseccion).
    1.30.0: 71 y 79 (la réplica suma inventario_dibujo y polilinea en el plugin y comparar_inventarios en el puente).
    1.23.0: 63 herramientas del plugin (60 de la 1.22.0 + listar_paleta_subensamblajes, crear_ensamblaje y
    cambiar_parametros_subensamblaje y leer_pkt de la 1.23.0 + generar_pkt, crear_estilo_codigos, cambiar_colores_estilo_codigos y asignar_estilo_ensamblaje de la 1.24.0: 68)
    y 73 en total con las 5 del puente (comprobar_pkt desde 1.24.0) con las 4 del puente, publicadas por GET /tools del servidor falso."""
    nombres = _herramientas_del_plugin()
    # 1.25.0: las herramientas que se absorben en otras van a HERRAMIENTAS_RETIRADAS y ya no las registra el plugin
    assert not set(nombres) & set(puente.HERRAMIENTAS_RETIRADAS)
    assert len(nombres) == len(set(nombres)) == 71
    assert {"listar_peralte", "aplicar_peralte", "crear_bordes_calzada", "listar_bordes_calzada",
            "seccion_corredor", "listar_paleta_subensamblajes", "crear_ensamblaje",
            "cambiar_parametros_subensamblaje", "leer_pkt", "generar_pkt", "crear_estilo_codigos", "cambiar_colores_estilo_codigos",
            "asignar_estilo_ensamblaje", "red_tuberias", "interseccion"} <= set(nombres)
    for nombre in nombres:
        servidor.herramienta(nombre)
    r = ejecutar(puente.sincronizar_herramientas())
    assert r["estado"] == "ok" and len(r["añadidas"]) == 71
    expuestas = {h.name for h in ejecutar(puente.mcp.list_tools())}
    assert len(expuestas) == 79 and puente.HERRAMIENTAS_LOCALES <= expuestas


# ---------------------------------------------------------------------------------------------- id_log (1.6.0)
def test_id_log_llega_al_agente_en_objetos_listas_y_errores(servidor, puente):
    servidor.herramienta("listar_superficies")
    servidor.herramienta("listar_regiones", [P_CORREDOR])
    servidor.herramienta("aprobar_resultado", [{"name": "id_log", "type": "string", "required": True}, {"name": "aprobado", "type": "boolean", "required": True}])
    servidor.respuestas["listar_superficies"] = {"ok": True, "tool": "listar_superficies", "id_log": "20261031-143501-a3f9c2", "ms": 4, "result": {"superficies": []}}
    servidor.respuestas["listar_regiones"] = {"ok": True, "tool": "listar_regiones", "id_log": "20261031-143502-b4c5d6", "ms": 4, "result": [{"nombre": "R1"}]}
    servidor.respuestas["aprobar_resultado"] = {"ok": False, "error": "ArgumentException: No existe ninguna llamada con id_log 'x'. Usa leer_log para ver los id de las últimas llamadas.", "id_log": "20261031-143503-c7d8e9"}
    ejecutar(puente.sincronizar_herramientas())
    objeto = json.loads(ejecutar(puente.mcp.call_tool("listar_superficies", {"args": {}})).content[0].text)
    assert objeto["id_log"] == "20261031-143501-a3f9c2" and objeto["superficies"] == [] and objeto["ms"] == 4
    lista = json.loads(ejecutar(puente.mcp.call_tool("listar_regiones", {"args": {"corredor": "C1"}})).content[0].text)
    assert lista["id_log"] == "20261031-143502-b4c5d6" and lista["result"] == [{"nombre": "R1"}]
    error = json.loads(ejecutar(puente.mcp.call_tool("aprobar_resultado", {"args": {"id_log": "x", "aprobado": True}})).content[0].text)
    assert error["ok"] is False and error["id_log"] == "20261031-143503-c7d8e9" and "leer_log" in error["error"]
    # un plugin anterior a 1.6.0 (sin id_log) sigue funcionando igual que antes
    servidor.respuestas["listar_superficies"] = {"ok": True, "tool": "listar_superficies", "ms": 4, "result": {"superficies": []}}
    assert "id_log" not in json.loads(ejecutar(puente.mcp.call_tool("listar_superficies", {"args": {}})).content[0].text)
    assert puente.con_tiempos({"error": "x"}, 5) == {"ok": False, "error": "x", "ms_puente": 5}


def test_el_pedido_viaja_en_args_sin_cambios(servidor, puente):
    servidor.herramienta("listar_superficies", [{"name": "pedido", "type": "string", "description": "Pedido original del usuario"}])
    servidor.respuestas["listar_superficies"] = {"ok": True, "id_log": "id-1", "result": {"superficies": []}}
    ejecutar(puente.sincronizar_herramientas())
    modelo = puente.mcp._tool_manager.get_tool("listar_superficies").parameters["$defs"]["listar_superficies_Model"]["properties"]
    assert {"type": "string"} in modelo["pedido"]["anyOf"]
    ejecutar(puente.mcp.call_tool("listar_superficies", {"args": {"pedido": "lista las superficies"}}))
    assert servidor.llamadas[-1]["args"] == {"pedido": "lista las superficies"}
