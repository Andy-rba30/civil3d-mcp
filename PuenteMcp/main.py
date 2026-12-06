"""Puente MCP para Civil 3D: expone al agente, por streamable-http en 127.0.0.1:8001/mcp, las herramientas que publica
el plugin ArbaMcp en GET /tools (127.0.0.1:8765). Registra las herramientas de forma dinámica, elige el tiempo máximo
por herramienta, añade ms_puente a cada respuesta, sondea GET /ping (sin token) mientras Civil 3D arranca y traduce
los errores de conexión al contrato (CONTRATO.md).

La construcción del servidor está separada de uvicorn para poder probar el puente sin Civil 3D (tests/).
"""
import os
import sys
import json
import math
import time
import asyncio
import typing

import httpx
import anyio
import uvicorn
from mcp.server.mcpserver import MCPServer
from pydantic import create_model, Field

import buscar_api as memoria_firma  # herramienta local del puente (1.5.0): busca en memoria-firma sin Civil 3D
import recetas  # herramientas locales del puente (1.17.0): guardar_receta y ejecutar_receta
import norma as norma_vial  # herramienta local del puente (1.18.0): verificar_norma (DG-2018)
import norma_alineamiento as norma_eje  # 1.19.0: crear_alineamiento_desde_polilinea con velocidad_diseno (DG-2018)
import norma_peralte  # 1.20.0: aplicar_peralte con velocidad_diseno (DG-2018)
import norma_sobreancho as norma_bordes  # 1.21.0: crear_bordes_calzada con velocidad_diseno (sobreancho DG-2018)
import norma_interseccion  # 1.29.0: interseccion con vehiculo_diseno (radios de las Tablas 502.02 y 502.04, DG-2018)
import ortofoto  # 1.25.0: comparar_con_ortofoto (herramienta local del puente, con Pillow)
import comprobar_pkt as pkt_composer  # 1.24.0: comprobar_pkt (motor de Subassembly Composer sin ventana)
import optimizacion_herramienta  # 1.28.0: optimizar_geometria (rasante y planta que mueven menos tierra, con la DG-2018)
import inventario  # 1.30.0: comparar_inventarios (compara dos inventarios de inventario_dibujo, sin Civil 3D)

__version__ = "1.30.0"

CARPETA = os.path.dirname(os.path.abspath(__file__))


def _leer_instrucciones() -> str:
    """Instrucciones para el agente (precedencia API > comando, flujo de corredores, glosario)."""
    ruta = os.path.join(CARPETA, "INSTRUCCIONES_AGENTE.md")
    try:
        with open(ruta, "r", encoding="utf-8") as f:
            return f.read()
    except Exception as e:
        print(f"Aviso: no se pudo leer {ruta}: {e}")
        return ""


try:
    mcp = MCPServer("Civil 3D MCP Server", instructions=_leer_instrucciones())
except TypeError:
    # Versiones del SDK sin el argumento 'instructions'
    mcp = MCPServer("Civil 3D MCP Server")

ARBA_HOST = "127.0.0.1"
PUERTO_PUENTE = 8001


def puerto_plugin() -> int:
    """Puerto del servidor del plugin (ARBA_MCP_PORT, por defecto 8765). Se lee en cada uso para poder probarlo."""
    return int(os.environ.get("ARBA_MCP_PORT", 8765))


def base_url() -> str:
    return f"http://{ARBA_HOST}:{puerto_plugin()}"


def ruta_token() -> str:
    """%LOCALAPPDATA%\\ArbaMcp\\token, o la ruta de ARBA_MCP_TOKEN_FILE (pruebas)."""
    return os.environ.get("ARBA_MCP_TOKEN_FILE") or os.path.expandvars(r"%LOCALAPPDATA%\ArbaMcp\token")


# Tiempo máximo por herramienta (segundos). Lectura 30 s; escritura 120 s; reconstrucciones y exportaciones 300 s.
TIMEOUT_LECTURA = 30
TIMEOUT_ESCRITURA = 120
TIMEOUT_LARGO = 300
# 1.28.0: cota_superficie con malla o alineamiento lee hasta 250000 puntos. 1.30.0 (réplica): inventario_dibujo (lee
# todo el dibujo), superficie (un DEM de millones de puntos con dem o reemplazar_datos) y polilinea (desde_eje con
# decenas de miles de vértices, calculados dos veces: comprobación previa y escritura)
HERRAMIENTAS_LARGAS = {"reconstruir_corredor", "crear_corredor", "crear_superficies_corredor", "crear_secciones", "calcular_volumenes", "reconstruir_superficie", "landxml", "exportar_imx",
                       "cota_superficie", "inventario_dibujo", "superficie", "polilinea"}
HERRAMIENTAS_ESCRITURA_SIN_SIMULAR = {"ejecutar_comando", "abrir_dibujo"}


def _timeout_s(nombre: str, parametros: list, args: dict) -> int:
    if nombre in HERRAMIENTAS_LARGAS:
        base = TIMEOUT_LARGO
    elif nombre in HERRAMIENTAS_ESCRITURA_SIN_SIMULAR or any(p.get("name") == "simular" for p in parametros):
        base = TIMEOUT_ESCRITURA
    else:
        base = TIMEOUT_LECTURA
    # Si la herramienta recibe su propio timeout_s (ejecutar_comando, exportar_*), el del puente debe superarlo
    try:
        propio = float(args.get("timeout_s") or 0)
    except (TypeError, ValueError):
        propio = 0
    return int(max(base, propio + 10))


# ---------------------------------------------------------------------------------------------- token y cliente HTTP
_cached_token = None


def _get_token() -> str:
    global _cached_token
    if _cached_token:
        return _cached_token
    try:
        with open(ruta_token(), "r", encoding="utf-8") as f:
            _cached_token = f.read().strip()
    except Exception as e:
        print(f"Warning: could not read token: {e}")
        _cached_token = ""
    return _cached_token


def _clear_token():
    global _cached_token
    _cached_token = None


_http_client = None
_http_client_base = None


def _get_client() -> httpx.AsyncClient:
    global _http_client, _http_client_base
    url = base_url()
    if _http_client is None or _http_client.is_closed or _http_client_base != url:
        _http_client = httpx.AsyncClient(base_url=url, limits=httpx.Limits(max_keepalive_connections=10, max_connections=20))
        _http_client_base = url
    return _http_client


async def cerrar_cliente():
    global _http_client
    if _http_client is not None and not _http_client.is_closed:
        await _http_client.aclose()
    _http_client = None


def _error(mensaje: str) -> dict:
    return {"ok": False, "error": mensaje}


MENSAJE_SIN_CONEXION = "Civil 3D no está abierto o ArbaMcp no cargó; pulsa Conexión IA en la pestaña ARBA"


def _mensaje_timeout(timeout_s: int) -> str:
    return f"Civil 3D no respondió en {timeout_s} s; puede estar ocupado o con un cuadro de diálogo abierto (usa capturar_pantalla)"


CLAVES_TIEMPO = ("ms", "ms_espera", "ms_ejecucion")
# Desde 1.6.0 el plugin devuelve en cada respuesta (también en los errores) el id de la línea que la llamada dejó en
# mcp_log.jsonl; el puente lo pasa al agente tal cual para que pueda citarlo en aprobar_resultado.
CLAVE_ID_LOG = "id_log"


async def _ejecutar(tool_name: str, args: dict, timeout_s: int = TIMEOUT_ESCRITURA, retry=True) -> dict:
    """POST /execute. Devuelve {"resultado": <result>, "tiempos": {ms, ms_espera, ms_ejecucion}} o
    {"error": <mensaje>} ya traducido al contrato.

    Ante un 401 relee el token del archivo (Civil 3D lo cambia en cada arranque) y reintenta una sola vez.
    """
    try:
        client = _get_client()
        headers = {"Content-Type": "application/json"}
        token = _get_token()
        if token:
            headers["X-Arba-Token"] = token

        response = await client.post("/execute", json={"tool": tool_name, "args": args, "timeout_s": timeout_s}, headers=headers, timeout=timeout_s + 10.0)

        if response.status_code == 401 and retry:
            _clear_token()
            return await _ejecutar(tool_name, args, timeout_s, retry=False)

        if response.status_code != 200:
            return {"error": f"Error HTTP {response.status_code} de Civil 3D"}

        data = response.json()
        if not data.get("ok"):
            salida = {"error": f"Error de Civil 3D: {data.get('error')}"}
            if data.get(CLAVE_ID_LOG):
                salida[CLAVE_ID_LOG] = data[CLAVE_ID_LOG]
            return salida
        tiempos = {k: data[k] for k in CLAVES_TIEMPO if k in data}
        salida = {"resultado": data.get("result", data), "tiempos": tiempos}
        if data.get(CLAVE_ID_LOG):
            salida[CLAVE_ID_LOG] = data[CLAVE_ID_LOG]
        return salida
    except httpx.ConnectError:
        return {"error": MENSAJE_SIN_CONEXION}
    except httpx.TimeoutException:
        return {"error": _mensaje_timeout(timeout_s)}
    except Exception as e:
        return {"error": f"Error de conexión: {e}"}


async def _c3d_execute(tool_name: str, args: dict, timeout_s: int = TIMEOUT_ESCRITURA, retry=True):
    """Ejecuta una herramienta en el plugin. Devuelve el resultado (objeto JSON) o {"ok": false, "error": ...}."""
    r = await _ejecutar(tool_name, args, timeout_s, retry)
    if "error" in r:
        return _error(r["error"])
    return r["resultado"]


def con_tiempos(respuesta: dict, ms_puente: int):
    """Lo que ve el agente: el resultado de Civil 3D más ms (Civil 3D), ms_espera, ms_ejecucion y ms_puente (total
    visto desde Python) y, desde 1.6.0, id_log (la línea de mcp_log.jsonl de esta llamada). Si el resultado es un
    objeto, van como claves suyas (sin pisar las que ya tenga); si es una lista o un valor, se envuelve en
    {"result": ..., ...}. Un error lleva ok=false, error, ms_puente y, si el plugin lo dio, id_log."""
    if "error" in respuesta:
        salida = {"ok": False, "error": respuesta["error"], "ms_puente": ms_puente}
        if respuesta.get(CLAVE_ID_LOG):
            salida[CLAVE_ID_LOG] = respuesta[CLAVE_ID_LOG]
        return salida
    resultado = respuesta["resultado"]
    tiempos = dict(respuesta.get("tiempos") or {})
    if respuesta.get(CLAVE_ID_LOG):
        tiempos[CLAVE_ID_LOG] = respuesta[CLAVE_ID_LOG]
    tiempos["ms_puente"] = ms_puente
    if isinstance(resultado, dict):
        salida = dict(resultado)
        for k, v in tiempos.items():
            salida.setdefault(k, v)
        return salida
    salida = {"result": resultado}
    salida.update(tiempos)
    return salida


def _a_texto(resultado) -> str:
    """JSON válido para el agente (no la representación de Python), con las tildes tal cual."""
    try:
        return json.dumps(resultado, ensure_ascii=False)
    except (TypeError, ValueError):
        return json.dumps({"ok": True, "result": str(resultado)}, ensure_ascii=False)


def type_to_python(t: str):
    """Tipos del contrato: number → float, boolean → bool, string y json → str (json es un texto con un valor JSON)."""
    if t == "number":
        return float
    if t == "boolean":
        return bool
    return str


# ---------------------------------------------------------------------------------------------- herramientas locales
# Herramientas que viven en el puente y no en el plugin: se registran al arrancar, están disponibles aunque Civil 3D
# esté cerrado y la sincronización con GET /tools nunca las quita (no están en known_tools).
HERRAMIENTAS_LOCALES = {"buscar_api", "guardar_receta", "ejecutar_receta", "verificar_norma", "comprobar_pkt",
                        "comparar_con_ortofoto", "optimizar_geometria", "comparar_inventarios"}


async def buscar_api(consulta: str, limite: int = memoria_firma.LIMITE_POR_DEFECTO) -> str:
    """Busca en la memoria técnica de la firma (memoria-firma) antes de escribir código contra la API de Civil 3D:
    primero las recetas (recetas/*.md, procedimientos para seguir, y las recetas de código recetas/*.cs + *.yaml, que
    se reutilizan con ejecutar_receta), luego el glosario español → API (catalogo/glosario.yaml, con el estado
    'confirmado' o 'por confirmar' de cada concepto) y después el catálogo de la API de Civil 3D 2027 (clases,
    métodos con firma y parámetros, propiedades, obsoletos). La consulta se amplía con el glosario antes de buscar.
    Funciona con Civil 3D cerrado. Los argumentos van directos (consulta, limite), no dentro de 'args'. Necesita la
    variable de entorno MEMORIA_FIRMA_DIR; si falta algo, devuelve un texto que empieza por 'Error:' y dice cómo
    arreglarlo. Devuelve texto, no JSON."""
    return await anyio.to_thread.run_sync(memoria_firma.buscar, consulta, limite)


mcp.add_tool(buscar_api)


async def guardar_receta(nombre: str, pedido: str, codigo: str,
                         parametros: typing.Union[list, str, None] = None, notas: str = "",
                         aprobada_por_el_dueno: bool = False, aprobacion_del_dueno: str = "",
                         reemplazar: bool = False) -> str:
    """Guarda un script de ejecutar_codigo que ya funcionó como receta reutilizable de la memoria técnica:
    MEMORIA_FIRMA_DIR\\recetas\\<nombre>.cs (el código tal cual) y <nombre>.yaml (pedido de ejemplo en español,
    parámetros, versión de Civil 3D, fecha, veces_usada=0 y la aprobación del dueño). SOLO CON LA APROBACIÓN EXPLÍCITA
    DEL DUEÑO: sin aprobada_por_el_dueno=true no escribe nada y devuelve la vista previa (guardada=false); enséñasela,
    pregúntale si la guarda y, solo si responde que sí, repite la llamada con aprobada_por_el_dueno=true y sus palabras
    literales en aprobacion_del_dueno. Nunca lo decidas tú ni inventes su respuesta. nombre: de 3 a 64 caracteres en
    minúsculas, números y _ (crear_capa_con_color). pedido: lo que pidió el usuario, con sus palabras. parametros: lista
    JSON [{"nombre": "nombre_capa", "tipo": "string", "descripcion": "Nombre de la capa", "obligatorio": true},
    {"nombre": "color", "tipo": "number", "por_defecto": 7}] (tipos string, number, boolean, json); el script los lee de
    Parametros. Rechaza rutas absolutas, nombres .dwg, nombres de obra (casos\\PROHIBIDOS.txt) y el token: pásalos como
    parámetro. No sobrescribe una receta que ya existe salvo reemplazar=true, solo si el dueño pidió cambiarla.
    Argumentos directos (no dentro de 'args'); funciona con Civil 3D cerrado; responde JSON. Al guardar devuelve el
    recordatorio de correr L.2 para subir la receta a GitHub: díselo al dueño."""
    def guardar() -> dict:
        return recetas.guardar(nombre, pedido, codigo, parametros, notas, aprobada_por_el_dueno, aprobacion_del_dueno,
                               reemplazar, token=_get_token(), version_conector=__version__)

    return _a_texto(await anyio.to_thread.run_sync(guardar))


async def ejecutar_receta(nombre: str, parametros: typing.Union[dict, str, None] = None, simular: bool = True,
                          solo_lectura: bool = False, pedido: typing.Optional[str] = None) -> str:
    """Reutiliza una receta de código de la memoria técnica (buscar_api la muestra en RECETAS como «receta de
    código»): lee MEMORIA_FIRMA_DIR\\recetas\\<nombre>.cs y <nombre>.yaml, comprueba parametros contra los declarados
    (objeto JSON con un valor por parámetro, {"nombre_capa": "Capa 1"}; los que faltan toman su por_defecto) y ejecuta
    el código guardado con la herramienta ejecutar_codigo del plugin (tiene que estar activada). simular=true por
    defecto: simula primero, enseña el resultado, confirma con el usuario y después repite con simular=false. Solo una
    ejecución real (simular=false) que sale bien suma 1 a veces_usada; una simulación no suma. Si la receta solo lee
    (contar, listar, medir), pasa solo_lectura=true (desde 1.17.6, igual que en ejecutar_codigo): corre con el dibujo
    bloqueado para lectura, sin copia de seguridad y sin entrada en Deshacer, no compila si el código escribe, y si sale
    bien suma 1 a veces_usada. Devuelve la respuesta de ejecutar_codigo (resultado, id_log, tiempos) más el bloque
    receta (nombre, parametros usados, veces_usada, sumada y nota). Envía pedido con las palabras del usuario.
    Argumentos directos (no dentro de 'args'); responde JSON."""
    inicio = time.perf_counter()

    def ms() -> int:
        return int((time.perf_counter() - inicio) * 1000)

    try:
        preparada = await anyio.to_thread.run_sync(
            lambda: recetas.preparar_ejecucion(nombre, parametros, simular, pedido, solo_lectura=solo_lectura))
    except recetas.ErrorReceta as e:
        return _a_texto({"ok": False, "error": str(e), "ms_puente": ms()})
    args = preparada["args"]
    respuesta = recetas.traducir_error(
        await _ejecutar("ejecutar_codigo", args, _timeout_s("ejecutar_codigo", [{"name": "simular"}], args)))
    bloque = await anyio.to_thread.run_sync(lambda: recetas.cerrar_ejecucion(preparada, respuesta))
    salida = con_tiempos(respuesta, ms())
    salida["receta"] = bloque
    return _a_texto(salida)


mcp.add_tool(guardar_receta)
mcp.add_tool(ejecutar_receta)


def _args_lectura(args: dict, pedido: typing.Optional[str]) -> dict:
    if pedido:
        args["pedido"] = pedido
    return args


async def verificar_norma(norma: str, tipo_elemento: str, nombre: str, alineamiento: typing.Optional[str] = None,
                          velocidad_diseno: typing.Optional[float] = None, clasificacion: typing.Optional[str] = None,
                          orografia: typing.Optional[str] = None, ubicacion: typing.Optional[str] = None,
                          peralte_maximo: typing.Optional[float] = None, pavimentada: typing.Optional[bool] = None,
                          altitud_msnm: typing.Optional[float] = None, cotas_msnm: typing.Optional[bool] = None,
                          pedido: typing.Optional[str] = None) -> str:
    """Verifica un eje o una rasante del dibujo contra la norma DG-2018 (solo norma='DG-2018') con la base
    MEMORIA_FIRMA_DIR\\normas\\tablas\\dg2018.sqlite. tipo_elemento='alineamiento' (nombre = el eje; se lee con
    listar_pis) o 'rasante' (nombre = el perfil y alineamiento = su eje; se leen listar_pis y listar_pvis). Datos del
    proyecto: velocidad_diseno (km/h, una celda de la T204.01), clasificacion ('Carretera de segunda clase'...),
    orografia (Plano, Ondulado, Accidentado, Escarpado), ubicacion (rural, urbana, rural con peligro de hielo),
    peralte_maximo (%; en un eje de Tercera Clase o en terreno accidentado), pavimentada (Tercera Clase),
    altitud_msnm o cotas_msnm=true (rasante en terreno accidentado o escarpado). SI FALTA UN DATO no lee el dibujo:
    responde ok=false con 'faltan' (dato, motivo y valores válidos); pregúntaselo al usuario, nunca lo supongas ni
    interpoles una velocidad. Si no, devuelve 'filas' (elemento, progresiva, comprobación, valor de diseño, valor
    exigido, resultado Cumple / No cumple / Cumple con aviso / Aviso / No verificable / Sin valor en la norma, y la
    referencia con tabla, sección y páginas), 'resumen', 'no_comprobado', 'avisos' y 'tabla' (markdown para mostrar).
    Manda la tabla de la norma; si la fórmula pide más, «Cumple con aviso». Solo lee el dibujo. Argumentos directos
    (no dentro de 'args'); responde JSON. Envía pedido con las palabras del usuario."""
    inicio = time.perf_counter()

    def ms() -> int:
        return int((time.perf_counter() - inicio) * 1000)

    datos = {"velocidad_diseno": velocidad_diseno, "clasificacion": clasificacion, "orografia": orografia,
             "ubicacion": ubicacion, "peralte_maximo": peralte_maximo, "pavimentada": pavimentada,
             "altitud_msnm": altitud_msnm, "cotas_msnm": cotas_msnm}
    try:
        preparada = await anyio.to_thread.run_sync(
            lambda: norma_vial.preparar(norma, tipo_elemento, nombre, alineamiento, datos))
    except norma_vial.ErrorNorma as e:
        return _a_texto({"ok": False, "error": str(e), "ms_puente": ms()})
    try:
        if preparada["faltan"]:
            salida = norma_vial.respuesta_faltan(preparada)
            salida["ms_puente"] = ms()
            return _a_texto(salida)
        lecturas = {}
        r_pis = await _ejecutar("listar_pis", _args_lectura({"alineamiento": preparada["eje"]}, pedido), TIMEOUT_LECTURA)
        if "error" in r_pis:
            return _a_texto(con_tiempos(r_pis, ms()))
        lecturas["listar_pis"] = r_pis.get(CLAVE_ID_LOG)
        pvis = None
        if preparada["tipo_elemento"] == "rasante" and not norma_vial.unidades_no_validas(r_pis["resultado"]):
            r_pvis = await _ejecutar("listar_pvis", _args_lectura(
                {"alineamiento": preparada["eje"], "perfil": preparada["perfil"]}, pedido), TIMEOUT_LECTURA)
            if "error" in r_pvis:
                return _a_texto(con_tiempos(r_pvis, ms()))
            lecturas["listar_pvis"] = r_pvis.get(CLAVE_ID_LOG)
            pvis = r_pvis["resultado"]
        salida = await anyio.to_thread.run_sync(
            lambda: norma_vial.verificar(preparada, r_pis["resultado"], pvis, lecturas))
    except norma_vial.ErrorNorma as e:
        return _a_texto({"ok": False, "error": str(e), "ms_puente": ms()})
    finally:
        preparada["base"].cerrar()
    salida["ms_puente"] = ms()
    return _a_texto(salida)


mcp.add_tool(verificar_norma)


JsonOpcional = typing.Optional[typing.Union[list, dict, str]]


async def optimizar_geometria(modo: str, superficie: str, velocidad_diseno: typing.Optional[float] = None,
                              clasificacion: typing.Optional[str] = None, orografia: typing.Optional[str] = None,
                              ubicacion: typing.Optional[str] = None, peralte_maximo: typing.Optional[float] = None,
                              pavimentada: typing.Optional[bool] = None, altitud_msnm: typing.Optional[float] = None,
                              cotas_msnm: typing.Optional[bool] = None, alineamiento: typing.Optional[str] = None,
                              paso: typing.Optional[float] = None, desde: typing.Optional[float] = None,
                              hasta: typing.Optional[float] = None, cota_inicio: typing.Optional[float] = None,
                              cota_fin: typing.Optional[float] = None, controles: JsonOpcional = None,
                              pendiente_maxima: typing.Optional[float] = None, puntos_paso: JsonOpcional = None,
                              ruta: JsonOpcional = None, ruta_alineamiento: typing.Optional[str] = None,
                              paso_malla: typing.Optional[float] = None, corredor_m: typing.Optional[float] = None,
                              desvio_max_m: typing.Optional[float] = None, tolerancia_paso_m: typing.Optional[float] = None,
                              despeje_lateral_m: typing.Optional[float] = None,
                              ancho_plataforma: typing.Optional[float] = None, talud_corte: typing.Optional[float] = None,
                              talud_relleno: typing.Optional[float] = None, costo_corte: typing.Optional[float] = None,
                              costo_relleno: typing.Optional[float] = None, peso_balance: typing.Optional[float] = None,
                              costo_por_metro: typing.Optional[float] = None, peso_guia: typing.Optional[float] = None,
                              peso_incumplimiento: typing.Optional[float] = None,
                              ahorro_minimo_pct: typing.Optional[float] = None, altura_max_m: typing.Optional[float] = None,
                              esfuerzo: typing.Optional[str] = None, semilla: typing.Optional[int] = None,
                              tiempo_max_s: typing.Optional[float] = None, pedido: typing.Optional[str] = None) -> str:
    """Propone la geometría que MUEVE MENOS TIERRA con la DG-2018 (desde 1.28.0). SOLO LEE el dibujo: no crea nada.
    modo='rasante': la rasante de un eje que ya existe ('alineamiento'; 'desde'/'hasta' opcionales), con la pendiente
    máxima (T303.01), la K de visibilidad de parada (T303.02/T303.03 o F26-F31) y la visibilidad de adelantamiento
    (T205.03 a T205.05); 'cota_inicio'/'cota_fin' (si no, en el terreno ±0,5 m) y 'controles' ([{pk, cota, tolerancia}]
    o [{pk, cota_min, cota_max}]: un puente, un río, un cruce). Devuelve los PVI para crear_rasante.
    modo='planta': el eje y su rasante desde UNA guía: 'puntos_paso' ([[x, y], ...], dos o más: el camino de menor costo
    sobre el terreno, como una línea de ceros), 'ruta' ([[x, y], ...]: la ruta que traza el usuario, una vía existente o
    una línea de ceros) o 'ruta_alineamiento' (un eje del dibujo con esa ruta); 'desvio_max_m' acota cuánto se aleja cada
    PI de la ruta. Radios, tangentes y longitudes de la norma (como crear_alineamiento_desde_polilinea con
    velocidad_diseno). Devuelve 'vertices' y 'radios_por_pi' para crear_alineamiento_desde_polilinea y los PVI.
    Datos del proyecto (los de verificar_norma): velocidad_diseno, clasificacion, orografia, ubicacion, peralte_maximo,
    pavimentada, altitud_msnm o cotas_msnm. SI FALTA UNO responde 'faltan' sin leer el dibujo: pregúntaselo al usuario.
    La norma es BLANDA: 'alternativas.cumple' es la mejor que cumple todo lo que se puede cumplir; si otra que incumple
    algo ahorra al menos 'ahorro_minimo_pct' % (15 por defecto), sale en 'alternativas.con_incumplimientos' con
    'comparacion.incumplimientos_nuevos' y su referencia: díselo al usuario y que DECIDA él; nunca la apliques sin su
    confirmación. Costos en m³ equivalentes: corte + relleno + 'peso_balance' × |corte − relleno| (+ 'costo_por_metro'
    × longitud y el desvío de la ruta en planta), con la sección simplificada 'ancho_plataforma', 'talud_corte' y
    'talud_relleno' (los supuestos usados salen en 'supuestos': díselos). 'esfuerzo' rapido, normal (por defecto) o alto.
    Puede tardar hasta 'tiempo_max_s' (120 s por defecto). Argumentos directos (no dentro de 'args'); responde JSON.
    Envía pedido con las palabras del usuario."""
    inicio = time.perf_counter()
    datos = {k: v for k, v in dict(locals()).items() if k != "inicio"}
    salida = await optimizacion_herramienta.ejecutar_herramienta(_ejecutar, datos)
    salida["ms_puente"] = int((time.perf_counter() - inicio) * 1000)
    return _a_texto(salida)

mcp.add_tool(optimizar_geometria)


async def comprobar_pkt(ruta: str, lado: str = "ambos") -> dict:
    """Comprueba un subensamblaje de Subassembly Composer (.pkt, por ejemplo el que escribe generar_pkt) ejecutándolo
    con el motor de Composer, sin abrir su ventana: en los lados derecho e izquierdo (lado: ambos, derecha o izquierda)
    y en cada combinación de opciones de sus listas (máximo 24 ejecuciones). Devuelve 'ok' (false si Composer dio algún
    error), 'resumen' (una línea por ejecución) y 'ejecuciones' (puntos con desplazamiento, cota, códigos y si son
    auxiliares; enlaces; formas; errores y avisos de Composer). Funciona con Civil 3D cerrado; necesita Subassembly
    Composer 2027 instalado y el comprobador compilado (herramientas-dev/ComprobarPkt). Los argumentos van directos,
    no dentro de 'args'."""
    return await anyio.to_thread.run_sync(pkt_composer.comprobar, ruta, lado)


mcp.add_tool(comprobar_pkt)


# ---------------------------------------------------------------------------------------------- ortofoto (1.25.0)
async def comparar_con_ortofoto(modo: str, alineamiento: str, carpeta: str, desde: typing.Optional[float] = None,
                                hasta: typing.Optional[float] = None, paso: float = 10.0,
                                media_calzada: typing.Optional[float] = None, semiancho: float = ortofoto.SEMIANCHO_M,
                                ancho_mediana: float = ortofoto.ANCHO_MEDIANA_M, ancho_min: float = ortofoto.ANCHO_MIN_M,
                                ancho_max: float = ortofoto.ANCHO_MAX_M, tolerancia: float = 0.5,
                                pedido: typing.Optional[str] = None) -> str:
    """Compara un eje con el asfalto existente en la ortofoto (JPG con su .jgw, en la carpeta del mosaico; el ECW no).
    modo 'verificar': cada 'paso' m, los bordes del asfalto medidos respecto al eje (negativo a la izquierda), la
    desviación del centro, el ancho y, con 'media_calzada', si los bordes del diseño caen dentro del asfalto. modo
    'trazar': propone el eje del asfalto existente (centros medidos → Douglas-Peucker con 'tolerancia' m → PI con el radio
    que mejor ajusta) y lo devuelve como 'vertices' y 'radios_por_pi' para crear_alineamiento_desde_polilinea. Método de
    obra: franjas de ±'semiancho' m (7), mediana del gris en 'ancho_mediana' m (4) a lo largo del eje, el gradiente más
    fuerte a cada lado, dos iteraciones, y se descartan los anchos fuera de 'ancho_min'–'ancho_max' (5,8–7,7 m). Precisión
    de ±0,2–0,4 m. Solo lee: no usa Civil 3D salvo pk_a_punto del plugin (dos lecturas por progresiva). Los argumentos
    van directos, no dentro de 'args'."""
    inicio = time.perf_counter()
    modo = (modo or "").strip().lower()
    if modo not in ("verificar", "trazar"):
        return _a_texto(_error("'modo' debe ser 'verificar' o 'trazar'."))
    try:
        mosaico = await anyio.to_thread.run_sync(ortofoto.Mosaico, carpeta)
    except ortofoto.ErrorOrtofoto as e:
        return _a_texto(_error(str(e) + " No se llamó a Civil 3D."))
    if desde is None or hasta is None:
        r = await _ejecutar("listar_alineamientos", _args_lectura({}, pedido), TIMEOUT_LECTURA)
        if "error" in r:
            return _a_texto(con_tiempos(r, int((time.perf_counter() - inicio) * 1000)))
        eje = next((a for a in r["resultado"] or [] if str(a.get("nombre", "")).lower() == alineamiento.lower()), None)
        if eje is None:
            return _a_texto(_error(f"No existe el alineamiento '{alineamiento}'. Usa listar_alineamientos."))
        desde = eje.get("inicio") if desde is None else desde
        hasta = eje.get("fin") if hasta is None else hasta
        if desde is None or hasta is None:
            return _a_texto(_error(f"No se pudo leer el rango del eje '{alineamiento}': pasa 'desde' y 'hasta'."))
    try:
        pks = ortofoto.progresivas(float(desde), float(hasta), float(paso))
    except ortofoto.ErrorOrtofoto as e:
        return _a_texto(_error(str(e)))
    muestras = []
    for pk in pks:
        r0 = await _ejecutar("pk_a_punto", _args_lectura({"alineamiento": alineamiento, "pk": pk}, pedido), TIMEOUT_LECTURA)
        r1 = await _ejecutar("pk_a_punto", _args_lectura({"alineamiento": alineamiento, "pk": pk, "desplazamiento": 1}, pedido), TIMEOUT_LECTURA)
        if "error" in r0 or "error" in r1:
            return _a_texto(con_tiempos(r0 if "error" in r0 else r1, int((time.perf_counter() - inicio) * 1000)))
        p0, p1 = r0["resultado"], r1["resultado"]
        nx, ny = p1["x"] - p0["x"], p1["y"] - p0["y"]
        m = math.hypot(nx, ny) or 1.0
        muestras.append({"pk": pk, "x": p0["x"], "y": p0["y"], "nx": nx / m, "ny": ny / m})
    parametros = {"semiancho": semiancho, "ancho_mediana": ancho_mediana, "ancho_min": ancho_min, "ancho_max": ancho_max}
    try:
        if modo == "verificar":
            salida = await anyio.to_thread.run_sync(lambda: ortofoto.verificar(mosaico, muestras, media_calzada, **parametros))
        else:
            salida = await anyio.to_thread.run_sync(lambda: ortofoto.trazar(mosaico, muestras, tolerancia, **parametros))
            salida["siguiente_paso"] = ("crear_alineamiento_desde_polilinea con 'vertices' y 'radios_por_pi' (simular=true "
                                        "primero), o editar_alineamiento accion=reemplazar si el eje ya existe.")
    except ortofoto.ErrorOrtofoto as e:
        return _a_texto(_error(str(e)))
    salida.update({"ok": True, "modo": modo, "alineamiento": alineamiento, "desde": desde, "hasta": hasta, "paso": paso,
                   "teselas": len(mosaico.teselas), "ms_puente": int((time.perf_counter() - inicio) * 1000)})
    return _a_texto(salida)


mcp.add_tool(comparar_con_ortofoto)


# ---------------------------------------------------------------------------------------------- inventarios (1.30.0)
async def comparar_inventarios(referencia: str, replica: str, tolerancias: typing.Union[dict, str, None] = None,
                               ignorar: typing.Union[list, str, None] = None, ruta_salida: typing.Optional[str] = None,
                               max_diferencias: int = 50, pedido: typing.Optional[str] = None) -> str:
    """Compara dos inventarios de inventario_dibujo (rutas de los .json: el del dibujo de referencia y el de su réplica).
    Devuelve 'pasa' (ningún objeto falta en la réplica y ninguno es distinto más allá de la tolerancia), 'tabla' y
    'texto' (por tipo: ejes, ensamblajes, corredores, superficies, lineas_muestreo, intersecciones; columnas referencia,
    replica, iguales, distintos, diferencia_maxima, faltan, sobran) y 'detalle' (nombres que faltan o sobran y, de cada
    objeto distinto, sus diferencias con ruta, valor de referencia, de la réplica, diferencia y tolerancia). Los objetos se
    emparejan por nombre; dentro de cada uno, las listas por su clave natural (regiones por línea base e índice, PI por
    número, PVI por n, definición de superficie por índice). Tolerancias por defecto, las de la prueba de réplica:
    progresiva, cota, coordenada y radio 0.001; longitud 0.01; longitud_espiral 0.001; pendiente (y peralte) 0.01 %;
    progresiva_peralte 0.01; desplazamiento 0.01; parametro (de ensamblaje) 0.0001; volumen 0.005 (relativa: 0,5 %);
    otro 0.001; se cambian con 'tolerancias' ({"cota": 0.005}). Enteros y textos, exactos; archivos, por su nombre. No
    compara handles, tiempos, fechas, rutas ni avisos; 'ignorar' añade claves. Con 'ruta_salida' guarda el resultado
    completo en un .json. Solo lee los dos archivos: no llama a Civil 3D. Los argumentos van directos, no dentro de
    'args'."""
    inicio = time.perf_counter()
    try:
        r = await anyio.to_thread.run_sync(lambda: inventario.comparar_archivos(referencia, replica, tolerancias, ignorar,
                                                                              max_diferencias, ruta_salida))
    except inventario.ErrorInventario as e:
        return _a_texto(_error(str(e) + " No se llamó a Civil 3D."))
    r["ms_puente"] = int((time.perf_counter() - inicio) * 1000)
    return _a_texto(r)


mcp.add_tool(comparar_inventarios)


# ---------------------------------------------------------------------------------------------- eje con la norma (1.19.0)
async def _crear_eje_con_norma(nombre: str, parametros: list, datos: dict) -> dict:
    """crear_alineamiento_desde_polilinea con velocidad_diseno: valida los datos del proyecto (sin llamar al plugin si
    falta alguno), comprueba INSUNITS, simula una vez para leer los PI, propone el radio mínimo de la norma por PI,
    llama al plugin con radios_por_pi y adjunta la verificación (prevista si se simula). El puente no escribe nada:
    la única escritura es la llamada final del plugin, con sus reglas (copia, una entrada de Deshacer, log)."""
    inicio = time.perf_counter()

    def ms() -> int:
        return int((time.perf_counter() - inicio) * 1000)

    def con_ms(salida: dict) -> dict:
        salida["ms_puente"] = ms()
        return salida

    args, proyecto = norma_eje.separar(datos)
    timeout = _timeout_s(nombre, parametros, args)
    pedido = args.get("pedido")
    try:
        preparada = await anyio.to_thread.run_sync(
            lambda: norma_vial.preparar(norma_vial.NORMA, "alineamiento", args.get("nombre"), None, proyecto))
    except norma_vial.ErrorNorma as e:
        return con_ms({"ok": False, "error": str(e)})
    base, ctx = preparada["base"], preparada["contexto"]
    try:
        if preparada["faltan"]:
            return con_ms(norma_eje.respuesta_faltan(preparada["faltan"]))
        comunes = await anyio.to_thread.run_sync(lambda: norma_eje.minimos_del_proyecto(base, ctx))
        if not comunes and args.get("radio") is None:
            return con_ms({"ok": False, "error": f"La base de la norma no tiene radio mínimo (T302.02/T302.04) ni radio sin "
                                                 f"curva de transición (T302.11) para {ctx['velocidad']} km/h: no se puede "
                                                 "proponer. Pasa 'radio' (y 'radios_por_pi' si hace falta). No se llamó a "
                                                 "Civil 3D."})

        r_unidades = await _ejecutar("leer_variable", _args_lectura({"nombre": "INSUNITS"}, pedido), TIMEOUT_LECTURA)
        if "error" in r_unidades:
            return con_tiempos(r_unidades, ms())
        insunits = {"INSUNITS": (r_unidades["resultado"] or {}).get("valor") if isinstance(r_unidades["resultado"], dict)
                    else None, "id_log": r_unidades.get(CLAVE_ID_LOG)}
        motivo = norma_eje.unidades_no_metros(r_unidades["resultado"])
        if motivo:
            return con_ms({"ok": False, "error": motivo, "unidades": insunits})

        # Simulación de ensayo: solo para leer los PI (el plugin valida aquí nombre, polilínea y radios_por_pi)
        ensayo = dict(args)
        ensayo["simular"] = True
        if ensayo.get("radio") is None:
            ensayo["radio"] = norma_eje.RADIO_PROVISIONAL
        r_ensayo = await _ejecutar(nombre, ensayo, timeout)
        if "error" in r_ensayo:
            return con_tiempos(r_ensayo, ms())
        ensayo_id = r_ensayo.get(CLAVE_ID_LOG)
        despues_ensayo = (r_ensayo["resultado"] or {}).get("despues") if isinstance(r_ensayo["resultado"], dict) else None

        def calcular():
            geo = norma_eje.geometria(despues_ensayo)
            fijos = norma_eje.radios_del_usuario(args.get("radio"), args.get("radios_por_pi"), len(geo["pis"]))
            return norma_eje.proponer(base, ctx, geo, fijos)

        try:
            propuesta = await anyio.to_thread.run_sync(calcular)
        except norma_vial.ErrorNorma as e:
            return con_ms({"ok": False, "error": str(e), "propuesta_norma": {"simulacion_de_ensayo": {"id_log": ensayo_id}}})
        # 1.21.1: en la escritura real, un PI bajo la norma no se crea sin la confirmación del usuario (radios_por_pi)
        bloqueo = norma_eje.falta_confirmacion(propuesta, args.get("simular"))
        if bloqueo:
            bloqueo["propuesta_norma"] = norma_eje.bloque_propuesta(ctx, propuesta, None, insunits, ensayo_id)
            return con_ms(bloqueo)

        final = dict(args)
        final["radio"] = norma_eje.radio_por_defecto(args.get("radio"), propuesta["radios_por_pi"])
        final["radios_por_pi"] = json.dumps(propuesta["radios_por_pi"])
        bloque = norma_eje.bloque_propuesta(ctx, propuesta, final["radio"], insunits, ensayo_id)
        r_final = await _ejecutar(nombre, final, timeout)
        if "error" in r_final:
            salida = con_tiempos(r_final, ms())
            salida["propuesta_norma"] = bloque
            return salida

        resultado = r_final["resultado"] if isinstance(r_final["resultado"], dict) else {}
        despues = resultado.get("despues") or {}
        norma_eje.completar_con_plugin(bloque, despues)
        eje = args.get("nombre")
        if resultado.get("simulado"):
            tabla = norma_eje.tabla_pis_simulada(eje, despues, norma_vial.UNIDADES_METROS)
            verificacion = await anyio.to_thread.run_sync(
                lambda: norma_vial.verificar(preparada, tabla, None, {"simulacion": r_final.get(CLAVE_ID_LOG)}))
            verificacion["prevista"] = True
            verificacion["nota"] = ("Verificación prevista sobre la tabla de PI de la simulación: el eje aún no existe. Al "
                                    "crearlo se verifica de nuevo con listar_pis.")
        else:
            r_pis = await _ejecutar("listar_pis", _args_lectura({"alineamiento": eje}, pedido), TIMEOUT_LECTURA)
            if "error" in r_pis:
                verificacion = {"ok": False, "verificado": False, "error": r_pis["error"] + " (el eje sí se creó: verifica "
                                "después con verificar_norma)", "id_log": r_pis.get(CLAVE_ID_LOG)}
            else:
                verificacion = await anyio.to_thread.run_sync(
                    lambda: norma_vial.verificar(preparada, r_pis["resultado"], None,
                                                 {"listar_pis": r_pis.get(CLAVE_ID_LOG)}))
        salida = con_tiempos(r_final, ms())
        salida["propuesta_norma"] = bloque
        salida["verificacion"] = verificacion
        return salida
    finally:
        base.cerrar()


# ---------------------------------------------------------------------------------------------- peralte con la norma (1.20.0)
async def _aplicar_peralte_con_norma(nombre: str, parametros: list, datos: dict) -> dict:
    """aplicar_peralte con velocidad_diseno: valida los datos del proyecto (sin llamar al plugin si falta alguno),
    comprueba INSUNITS, lee las curvas con listar_pis, calcula con la DG-2018 el peralte y las progresivas críticas de
    cada curva, comprueba que caben y llama al plugin con 'curvas'; con la escritura real, relee con listar_peralte. El
    puente no escribe nada: la única escritura es la llamada del plugin, con sus reglas."""
    inicio = time.perf_counter()

    def ms() -> int:
        return int((time.perf_counter() - inicio) * 1000)

    def con_ms(salida: dict) -> dict:
        salida["ms_puente"] = ms()
        return salida

    args, proyecto = norma_peralte.separar(datos)
    choque = norma_peralte.error_curvas_y_norma(args) or norma_peralte.error_solo_bombeo_y_norma(args)
    if choque:
        return con_ms({"ok": False, "error": choque})
    args.pop("curvas", None)
    eje = args.get("alineamiento")
    pedido = args.get("pedido")
    try:
        preparada = await anyio.to_thread.run_sync(
            lambda: norma_vial.preparar(norma_vial.NORMA, "alineamiento", eje, None, proyecto))
    except norma_vial.ErrorNorma as e:
        return con_ms({"ok": False, "error": str(e)})
    base, ctx = preparada["base"], preparada["contexto"]
    try:
        try:
            datos_peralte, faltan_peralte = await anyio.to_thread.run_sync(
                lambda: norma_peralte.preparar_peralte(base, ctx, proyecto))
        except norma_vial.ErrorNorma as e:
            return con_ms({"ok": False, "error": str(e)})
        faltan = list(preparada["faltan"] or []) + list(faltan_peralte or [])
        if faltan:
            return con_ms(norma_peralte.respuesta_faltan(faltan))

        r_unidades = await _ejecutar("leer_variable", _args_lectura({"nombre": "INSUNITS"}, pedido), TIMEOUT_LECTURA)
        if "error" in r_unidades:
            return con_tiempos(r_unidades, ms())
        insunits = {"INSUNITS": (r_unidades["resultado"] or {}).get("valor") if isinstance(r_unidades["resultado"], dict)
                    else None, "id_log": r_unidades.get(CLAVE_ID_LOG)}
        motivo = norma_peralte.unidades_no_metros(r_unidades["resultado"])
        if motivo:
            return con_ms({"ok": False, "error": motivo, "unidades": insunits})

        r_pis = await _ejecutar("listar_pis", _args_lectura({"alineamiento": eje}, pedido), TIMEOUT_LECTURA)
        if "error" in r_pis:
            return con_tiempos(r_pis, ms())
        lecturas = {"leer_variable": r_unidades.get(CLAVE_ID_LOG), "listar_pis": r_pis.get(CLAVE_ID_LOG)}
        motivo = norma_vial.unidades_no_validas(r_pis["resultado"])
        if motivo:
            return con_ms({"ok": False, "error": motivo, "lecturas": lecturas})
        try:
            calculo = await anyio.to_thread.run_sync(
                lambda: norma_peralte.calcular(base, ctx, datos_peralte, r_pis["resultado"]))
        except norma_vial.ErrorNorma as e:
            return con_ms({"ok": False, "error": str(e), "lecturas": lecturas})
        bloque = norma_peralte.bloque_propuesta(ctx, calculo["curvas"], calculo["avisos"], insunits, lecturas)
        if not calculo["curvas"]:
            return con_ms({"ok": False, "error": f"El eje '{eje}' no tiene curvas circulares: no hay peralte que aplicar. "
                                                 "No se llamó a aplicar_peralte.", "propuesta_norma": bloque})
        if calculo["problemas"]:
            return con_ms({"ok": False, "error": "El peralte de la norma no cumple o no cabe en el eje: "
                                                 + " ".join(calculo["problemas"]) + " No se llamó a aplicar_peralte.",
                           "propuesta_norma": bloque})
        if calculo["error_tablas"]:
            return con_ms({"ok": False, "error": calculo["error_tablas"], "propuesta_norma": bloque})
        if not any(c["estaciones"] for c in calculo["curvas"]):
            return con_ms({"ok": False, "error": f"Ninguna curva del eje '{eje}' lleva peralte según la norma (todas sin "
                                                 "peralte, bombeo normal): no se llamó a aplicar_peralte.",
                           "propuesta_norma": bloque})
        try:
            curvas_plugin = norma_peralte.curvas_para_el_plugin(calculo["curvas"])
            # 1.25.0 (A5): con 'pis', solo esas curvas (el plugin comprueba que no tengan peralte)
            pis = norma_peralte.leer_pis(args.get("pis"))
            curvas_plugin = norma_peralte.filtrar_pis(curvas_plugin, pis)
        except norma_vial.ErrorNorma as e:
            return con_ms({"ok": False, "error": str(e), "propuesta_norma": bloque})
        if pis and not curvas_plugin:
            return con_ms({"ok": False, "error": f"Ninguno de los PI {pis} lleva peralte según la norma: no se llamó a "
                                                 "aplicar_peralte.", "propuesta_norma": bloque})

        final = dict(args)
        final["curvas"] = json.dumps(curvas_plugin)
        r_final = await _ejecutar(nombre, final, _timeout_s(nombre, parametros, final))
        salida = con_tiempos(r_final, ms())
        salida["propuesta_norma"] = bloque
        if "error" in r_final:
            return salida
        resultado = r_final["resultado"] if isinstance(r_final["resultado"], dict) else {}
        if not resultado.get("simulado"):
            r_leido = await _ejecutar("listar_peralte", _args_lectura({"alineamiento": eje}, pedido), TIMEOUT_LECTURA)
            if "error" in r_leido:
                salida["verificacion"] = {"verificado": False, "error": r_leido["error"] + " (el peralte sí se aplicó: "
                                          "míralo con listar_peralte)", "id_log": r_leido.get(CLAVE_ID_LOG)}
            else:
                # revisión: con 'pis' solo se verifican las curvas que se escribieron
                verificacion = norma_peralte.verificar_lectura(norma_peralte.filtrar_pis(calculo["curvas"], pis),
                                                               r_leido["resultado"])
                verificacion["id_log"] = r_leido.get(CLAVE_ID_LOG)
                salida["verificacion"] = verificacion
        salida["ms_puente"] = ms()
        return salida
    finally:
        base.cerrar()


# ---------------------------------------------------------------------------------------------- bordes con la norma (1.21.0)
async def _crear_bordes_con_norma(nombre: str, parametros: list, datos: dict) -> dict:
    """crear_bordes_calzada con velocidad_diseno: valida los datos del proyecto (sin llamar al plugin si falta alguno),
    lee las curvas del eje con listar_pis (y las unidades), calcula el sobreancho de cada curva con la DG-2018 (302.09)
    y llama al plugin con esos ensanchamientos. El puente no escribe nada: la única escritura es la llamada final del
    plugin, con sus reglas (copia, una entrada de Deshacer, log)."""
    inicio = time.perf_counter()

    def ms() -> int:
        return int((time.perf_counter() - inicio) * 1000)

    def con_ms(salida: dict) -> dict:
        salida["ms_puente"] = ms()
        return salida

    args, proyecto = norma_bordes.separar(datos)
    if args.get("ensanchamientos") is not None:
        return con_ms({"ok": False, "error": "Con velocidad_diseno el puente calcula los ensanchamientos de la DG-2018: no "
                                             "pases 'ensanchamientos'. Si el usuario quiere sus propios valores, llama sin "
                                             "los datos del proyecto. No se llamó a Civil 3D."})
    pedido = args.get("pedido")
    base = None
    lecturas_previas = {}
    # 1.25.0 (A4): actualizar = los datos guardados en los bordes del eje, el eje y el peralte de ahora, y reemplazar
    if proyecto.get("actualizar"):
        r_bordes = await _ejecutar("listar_bordes_calzada", _args_lectura({"alineamiento": args.get("eje")}, pedido),
                                   TIMEOUT_LECTURA)
        if "error" in r_bordes:
            return con_tiempos(r_bordes, ms())
        lecturas_previas["listar_bordes_calzada"] = r_bordes.get(CLAVE_ID_LOG)
        completo, guardados, error = norma_bordes.datos_para_actualizar(r_bordes.get("resultado"), proyecto)
        if error:
            return con_ms({"ok": False, "error": error, "lecturas": lecturas_previas})
        proyecto = completo
        for k, v in guardados.items():
            args.setdefault(k, v)
        args["reemplazar"] = True
    try:
        try:
            base = norma_vial.BaseNorma(norma_vial.localizar_base())
            norma_bordes.comprobar_tablas(base)
            ctx, faltan = norma_bordes.resolver(base, proyecto)
        except norma_vial.ErrorNorma as e:
            return con_ms({"ok": False, "error": str(e)})
        if faltan:
            return con_ms(norma_bordes.respuesta_faltan(faltan))
        eje = args.get("eje")
        r_pis = await _ejecutar("listar_pis", _args_lectura({"alineamiento": eje}, pedido), TIMEOUT_LECTURA)
        if "error" in r_pis:
            return con_tiempos(r_pis, ms())
        lecturas = {**lecturas_previas, "listar_pis": r_pis.get(CLAVE_ID_LOG)}
        tabla = r_pis["resultado"] if isinstance(r_pis["resultado"], dict) else {}
        motivo = norma_vial.unidades_no_validas(tabla)
        if motivo:
            return con_ms({"ok": False, "error": motivo + " No se llamó a crear_bordes_calzada: crea los bordes sin "
                                                          "velocidad_diseno, con tus 'ensanchamientos'.",
                           "lecturas": lecturas})
        # 1.24.1: el peralte del eje, para desarrollar el sobreancho en su transición (302.09.02). Si no se puede leer,
        # se sigue sin él (40 m en las curvas simples, con aviso)
        peralte = None
        if not ctx.get("longitud_transicion_usuario"):
            r_peralte = await _ejecutar("listar_peralte", _args_lectura({"alineamiento": eje}, pedido), TIMEOUT_LECTURA)
            if "error" not in r_peralte and isinstance(r_peralte.get("resultado"), dict):
                peralte = r_peralte["resultado"]
                lecturas["listar_peralte"] = r_peralte.get(CLAVE_ID_LOG)
        propuesta = await anyio.to_thread.run_sync(lambda: norma_bordes.proponer(base, ctx, tabla, peralte))
        d, origen_d, aviso_d = norma_bordes.desplazamiento(args, ctx)
        if aviso_d:
            propuesta["avisos"].insert(0, aviso_d)
        bloque = norma_bordes.bloque_propuesta(base, ctx, propuesta, d, origen_d, lecturas)
        final = norma_bordes.argumentos_plugin(args, d, propuesta["ensanchamientos"], ctx, parametros)
        r_final = await _ejecutar(nombre, final, _timeout_s(nombre, parametros, final))
        salida = con_tiempos(r_final, ms())
        salida["propuesta_norma"] = bloque
        return salida
    finally:
        if base is not None:
            base.cerrar()


async def _interseccion_con_norma(nombre: str, parametros: list, datos: dict) -> dict:
    """interseccion con vehiculo_diseno (1.29.0): valida los datos del proyecto (sin llamar al plugin si falta alguno),
    lee la geometría con accion=proponer, elige los radios de cada esquina con las Tablas 502.02 o 502.04 de la DG-2018 y
    vuelve a llamar al plugin con ellos: proponer (otra lectura) o crear (la única escritura, con sus reglas)."""
    inicio = time.perf_counter()

    def con_ms(salida: dict) -> dict:
        salida["ms_puente"] = int((time.perf_counter() - inicio) * 1000)
        return salida

    args, proyecto = norma_interseccion.separar(datos)
    if args.get("radio") is not None or args.get("esquinas") is not None:
        return con_ms({"ok": False, "error": "Con los datos del proyecto el puente elige los radios de la DG-2018: no pases "
                                             "'radio' ni 'esquinas'. Si el usuario quiere sus propios radios, llama sin los "
                                             "datos del proyecto. No se llamó a Civil 3D."})
    accion = norma_vial.normalizar(args.get("accion"))
    if accion not in ("proponer", "crear"):
        return con_ms({"ok": False, "error": f"accion '{args.get('accion')}' no existe con la norma: proponer o crear. "
                                             "No se llamó a Civil 3D."})
    pedido = args.get("pedido")
    base = None
    try:
        try:
            base = norma_vial.BaseNorma(norma_vial.localizar_base())
            norma_interseccion.comprobar_tablas(base)
            ctx, faltan = norma_interseccion.resolver(base, proyecto)
        except norma_vial.ErrorNorma as e:
            return con_ms({"ok": False, "error": str(e)})
        if faltan:
            return con_ms(norma_interseccion.respuesta_faltan(faltan))
        dps, avisos_dp = {}, []
        for clave, v in (("principal", ctx["velocidad"]), ("secundaria", ctx["velocidad_secundaria"])):
            valor, aviso = norma_interseccion.dp(base, v)
            dps[clave] = valor
            if aviso:
                avisos_dp.append(aviso)
        lectura = {k: v for k, v in args.items() if k not in ("simular", "nombre", "estilo")}
        lectura["accion"] = "proponer"
        r_geo = await _ejecutar(nombre, _args_lectura(lectura, pedido), TIMEOUT_LECTURA)
        if "error" in r_geo:
            return con_tiempos(r_geo, int((time.perf_counter() - inicio) * 1000))
        lecturas = {"interseccion_proponer": r_geo.get(CLAVE_ID_LOG)}
        geometria = r_geo["resultado"] if isinstance(r_geo.get("resultado"), dict) else {}
        faltan = norma_interseccion.faltan_esquinas(ctx, geometria)
        if faltan:
            return con_ms(norma_interseccion.respuesta_faltan(faltan))
        propuesta = norma_interseccion.proponer(base, ctx, geometria)
        if not propuesta["para_plugin"]:
            propuesta["avisos"][:0] = avisos_dp
            return con_ms({"ok": False, "error": "Ninguna esquina tiene radio de la DG-2018 (ver propuesta_norma.avisos). "
                                                 "No se llamó a crear.",
                           "propuesta_norma": norma_interseccion.bloque_propuesta(base, ctx, propuesta, dps, lecturas)})
        # auditoría 1.27.0, C1: otra lectura con esos radios da el giro real entre los ejes en las conexiones (ejes
        # curvos); si con él cambia la fila de alguna esquina, se elige otra vez y se lee una tercera vez (una sola)
        lectura_radios = norma_interseccion.argumentos_plugin({**args, "accion": "proponer"}, propuesta, dps, ctx)
        for k in ("simular", "nombre", "estilo"):
            lectura_radios.pop(k, None)
        r_prop = await _ejecutar(nombre, lectura_radios, TIMEOUT_LECTURA)
        if "error" in r_prop:
            return con_tiempos(r_prop, int((time.perf_counter() - inicio) * 1000))
        lecturas["interseccion_proponer_radios"] = r_prop.get(CLAVE_ID_LOG)
        if isinstance(r_prop.get("resultado"), dict):
            reelegida = norma_interseccion.proponer(base, ctx, r_prop["resultado"])
            if reelegida["para_plugin"] != propuesta["para_plugin"]:
                propuesta = reelegida
                lectura_radios = norma_interseccion.argumentos_plugin({**args, "accion": "proponer"}, propuesta, dps, ctx)
                for k in ("simular", "nombre", "estilo"):
                    lectura_radios.pop(k, None)
                r_prop = await _ejecutar(nombre, lectura_radios, TIMEOUT_LECTURA)
                lecturas["interseccion_proponer_giro_real"] = r_prop.get(CLAVE_ID_LOG)
            else:
                propuesta = reelegida
        propuesta["avisos"][:0] = avisos_dp
        bloque = norma_interseccion.bloque_propuesta(base, ctx, propuesta, dps, lecturas)
        if accion == "proponer":
            salida = con_tiempos(r_prop, int((time.perf_counter() - inicio) * 1000))
            salida["propuesta_norma"] = bloque
            return salida
        final = norma_interseccion.argumentos_plugin(args, propuesta, dps, ctx)
        r_final = await _ejecutar(nombre, final, _timeout_s(nombre, parametros, final))
        salida = con_tiempos(r_final, int((time.perf_counter() - inicio) * 1000))
        salida["propuesta_norma"] = bloque
        return salida
    finally:
        if base is not None:
            base.cerrar()


# Herramientas del plugin que el puente amplía con los datos del proyecto de la DG-2018: nombre → (módulo, manejador).
# Cada módulo publica CAMPOS (los parámetros que añade), PARAMETROS_OPCIONALES (parámetros del plugin que dejan de ser
# obligatorios, con el texto que se añade a su descripción), PARAMETROS_NECESARIOS, DESCRIPCION, se_puede_ampliar,
# campos_que_chocan y es_con_norma. La ampliación se aplica en _crear_handler, el único camino por el que se registran
# las herramientas del plugin (también al volver a sincronizar), así que no se pierde.
AMPLIACIONES_NORMA = {
    "crear_alineamiento_desde_polilinea": (norma_eje, _crear_eje_con_norma),   # 1.19.0
    "aplicar_peralte": (norma_peralte, _aplicar_peralte_con_norma),             # 1.20.0
    "crear_bordes_calzada": (norma_bordes, _crear_bordes_con_norma),            # 1.21.0
    "interseccion": (norma_interseccion, _interseccion_con_norma),             # 1.29.0
}


# ---------------------------------------------------------------------------------------------- registro dinámico
known_tools = set()
# 1.23.0: firma (descripción y parámetros) con la que se registró cada herramienta del plugin. Si el plugin cambia los
# parámetros de una herramienta ya registrada (por ejemplo tras reinstalarlo con Civil 3D cerrado y el puente en
# marcha), se vuelve a registrar: antes el puente conservaba el esquema viejo y descartaba sin aviso los argumentos
# nuevos (validación de crear_ensamblaje del 28/11/2026: 'estilo_codigos' no llegaba al plugin).
_firmas_herramientas = {}


def _firma(info: dict) -> str:
    return json.dumps({"p": info.get("parameters", []), "d": info.get("description", "")}, sort_keys=True, ensure_ascii=False)


def _crear_handler(nombre: str, parametros: list, descripcion: str):
    """Función que el SDK expone como herramienta MCP: un único argumento 'args' con el modelo de la herramienta.
    Las herramientas de AMPLIACIONES_NORMA (1.19.0, 1.20.0 y 1.21.0) reciben además los datos del proyecto de la
    DG-2018 y sus PARAMETROS_OPCIONALES dejan de ser obligatorios ('radio' en crear_alineamiento_desde_polilinea,
    'curvas' en aplicar_peralte, 'desplazamiento' en crear_bordes_calzada), si el plugin publica los parámetros que
    hacen falta y ninguno con el mismo nombre."""
    modulo, manejador = AMPLIACIONES_NORMA.get(nombre, (None, None))
    ampliada = modulo is not None and modulo.se_puede_ampliar(parametros)
    if modulo is not None and not ampliada:
        print(f"Aviso: no se amplía '{nombre}' con la norma: el plugin no publica "
              f"{', '.join(sorted(modulo.PARAMETROS_NECESARIOS))} o ya publica {modulo.campos_que_chocan(parametros)}")
    opcionales = modulo.PARAMETROS_OPCIONALES if ampliada else {}
    fields = {}
    for p in parametros:
        ptype = type_to_python(p["type"])
        desc = p.get("description", "")
        if p["name"] in opcionales:
            fields[p["name"]] = (typing.Optional[ptype], Field(None, description=desc + opcionales[p["name"]]))
        elif p.get("required", False):
            fields[p["name"]] = (ptype, Field(..., description=desc))
        else:
            fields[p["name"]] = (typing.Optional[ptype], Field(None, description=desc))
    if ampliada:
        for campo, (ptype, desc) in modulo.CAMPOS.items():
            if campo in fields:
                # 1.25.0 (validación): un campo compartido (CAMPOS_COMPARTIDOS, p. ej. 'bombeo' de aplicar_peralte) ya lo
                # publica el plugin: se conserva el suyo y se añade lo que significa con la norma
                tipo_plugin, campo_plugin = fields[campo]
                fields[campo] = (tipo_plugin, Field(campo_plugin.default, description=(campo_plugin.description or "")
                                                    + " | Con la norma DG-2018 (velocidad_diseno): " + desc))
                continue
            fields[campo] = (typing.Optional[ptype], Field(None, description=desc))
    SchemaModel = create_model(f"{nombre}_Model", **fields)

    async def handler(args: SchemaModel) -> str:  # type: ignore[valid-type]
        datos = args.model_dump(exclude_none=True)
        if ampliada and modulo.es_con_norma(datos):
            return _a_texto(await manejador(nombre, parametros, datos))
        inicio = time.perf_counter()
        respuesta = await _ejecutar(nombre, datos, _timeout_s(nombre, parametros, datos))
        return _a_texto(con_tiempos(respuesta, int((time.perf_counter() - inicio) * 1000)))

    handler.__name__ = nombre
    handler.__doc__ = (descripcion or "") + (modulo.DESCRIPCION if ampliada else "")
    return handler


async def sincronizar_herramientas() -> dict:
    """Una pasada: lee GET /tools, registra las herramientas nuevas y quita las que ya no están.

    Devuelve {"estado": "ok" | "401" | "sin_conexion" | "error", "añadidas": [...], "quitadas": [...]} y, desde 1.23.0,
    "actualizadas": [...] solo si alguna herramienta ya registrada cambió de parámetros o de descripción.
    """
    resultado = {"estado": "error", "añadidas": [], "quitadas": []}
    try:
        client = _get_client()
        headers = {}
        token = _get_token()
        if token:
            headers["X-Arba-Token"] = token
        res = await client.get("/tools", headers=headers, timeout=5.0)
    except httpx.ConnectError:
        resultado["estado"] = "sin_conexion"
        return resultado
    except Exception as e:
        resultado["detalle"] = str(e)
        return resultado

    if res.status_code == 401:
        _clear_token()
        resultado["estado"] = "401"
        return resultado
    if res.status_code != 200:
        resultado["detalle"] = f"HTTP {res.status_code}"
        return resultado
    data = res.json()
    if not data.get("ok"):
        resultado["detalle"] = data.get("error")
        return resultado

    herramientas = data.get("tools", [])
    actuales = set(t["name"] for t in herramientas)
    for tname in list(known_tools):
        if tname not in actuales:
            mcp.remove_tool(tname)
            known_tools.remove(tname)
            _firmas_herramientas.pop(tname, None)
            resultado["quitadas"].append(tname)
    for info in herramientas:
        if info["name"] in known_tools:
            if _firmas_herramientas.get(info["name"]) == _firma(info):
                continue
            # Cambió su descripción o sus parámetros: se registra de nuevo con el esquema actual
            mcp.remove_tool(info["name"])
            mcp.add_tool(_crear_handler(info["name"], info.get("parameters", []), info.get("description", "")))
            _firmas_herramientas[info["name"]] = _firma(info)
            resultado.setdefault("actualizadas", []).append(info["name"])
            continue
        if info["name"] in HERRAMIENTAS_LOCALES:
            print(f"Aviso: el plugin publica '{info['name']}', que ya existe como herramienta local del puente; se ignora la del plugin")
            continue
        mcp.add_tool(_crear_handler(info["name"], info.get("parameters", []), info.get("description", "")))
        known_tools.add(info["name"])
        _firmas_herramientas[info["name"]] = _firma(info)
        resultado["añadidas"].append(info["name"])
    resultado["estado"] = "ok"
    return resultado


# ---------------------------------------------------------------------------------------------- arranque de Civil 3D
async def ping_plugin(timeout: float = 3.0):
    """GET /ping sin token: {"ok": true, "servidor": "ArbaMcp", "version": "1.3.0"} si el plugin escucha; None si no."""
    try:
        res = await _get_client().get("/ping", timeout=timeout)
        if res.status_code == 200:
            data = res.json()
            if data.get("ok"):
                return data
    except Exception:
        pass
    return None


async def esperar_plugin(intervalo_s: float = 2.0, maximo_s: float = None) -> bool:
    """Sondea /ping hasta que el plugin responde (Civil 3D arrancando). Después olvida el token para releerlo:
    cada arranque de Civil 3D genera uno nuevo. Devuelve False si se agota 'maximo_s' (None = sin límite)."""
    inicio = time.monotonic()
    while True:
        if await ping_plugin() is not None:
            _clear_token()
            return True
        if maximo_s is not None and time.monotonic() - inicio >= maximo_s:
            return False
        await asyncio.sleep(intervalo_s)


async def update_tools_loop():
    while True:
        try:
            r = await sincronizar_herramientas()
            if r["estado"] == "sin_conexion":
                await esperar_plugin()
                continue
        except Exception:
            pass
        await asyncio.sleep(5)


# ---------------------------------------------------------------------------------------------- nombres retirados
# Herramientas retiradas o renombradas: nombre viejo → con qué sustituirlo. En 1.3.0 no se retira ninguna; el
# mecanismo queda listo (como en revit-mcp): si un cliente llama a un nombre de esta tabla, recibe el mensaje en vez
# del "Unknown tool" genérico del SDK.
# 1.25.0: herramientas absorbidas por otras con acciones (no llenar el MCP de herramientas, PLAN_1.25.md). Nunca se
# borra un nombre sin dejar aquí su sustituta.
HERRAMIENTAS_RETIRADAS = {
    "dividir_region": "regiones(accion=\"dividir\", corredor=..., region=..., pk=...)",
    "establecer_rango_region": "regiones(accion=\"rango\", corredor=..., region=..., inicio=..., fin=...)",
    "pegar_superficie": "superficie(accion=\"pegar\", superficie=<destino>, origen=...)",
    "agregar_linea_rotura_superficie": "superficie(accion=\"rotura\", superficie=..., corredor=..., codigo=... | polilineas=[...])",
    "agregar_contorno_superficie_corredor": "superficie(accion=\"contorno\", superficie=<la del corredor>, tipo=..., poligono=...)",
    "exportar_landxml": "landxml(accion=\"exportar\", ruta=...)",
}


def mensaje_retirada(nombre: str) -> str:
    sustituta = HERRAMIENTAS_RETIRADAS.get(nombre)
    if sustituta is None:
        return f"Unknown tool: {nombre}"
    return (f"La herramienta '{nombre}' se retiró en {__version__}. Usa en su lugar: {sustituta}. "
            "Consulta la lista de herramientas del servidor (tools/list).")


def instalar_retiradas(mcp_server):
    """Envuelve MCPServer._tool_manager.call_tool (o MCPServer.call_tool) para que un nombre retirado responda con su
    sustituta como ToolError (resultado is_error, sin traza). No se registran herramientas ocultas: el SDK no
    permite excluir una herramienta de tools/list. Devuelve el nombre del método envuelto o None."""
    try:
        from mcp.server.mcpserver.exceptions import ToolError
    except ImportError:  # pragma: no cover - SDK distinto
        ToolError = Exception

    manager = getattr(mcp_server, "_tool_manager", None)
    objetivo = manager if manager is not None and hasattr(manager, "call_tool") else mcp_server
    original = getattr(objetivo, "call_tool", None)
    if original is None:
        print("Aviso: no se pudo instalar la interceptación de herramientas retiradas")
        return None
    if getattr(original, "_retiradas_instaladas", False):
        return getattr(original, "_retiradas_objetivo", None)

    def _registrada(nombre):
        get_tool = getattr(objetivo, "get_tool", None)
        if get_tool is None:
            return False
        try:
            return get_tool(nombre) is not None
        except Exception:
            return False

    async def call_tool(name, *args, **kwargs):
        if name in HERRAMIENTAS_RETIRADAS and not _registrada(name):
            raise ToolError(mensaje_retirada(name))
        return await original(name, *args, **kwargs)

    etiqueta = "_tool_manager.call_tool" if objetivo is manager else "call_tool"
    call_tool._retiradas_instaladas = True
    call_tool._retiradas_objetivo = etiqueta
    setattr(objetivo, "call_tool", call_tool)
    return etiqueta


RETIRADAS_INSTALADAS_EN = instalar_retiradas(mcp)


# ---------------------------------------------------------------------------------------------- servidor
def construir_app():
    """Aplicación ASGI con streamable-http (/mcp) y SSE (/sse, /messages/), sin arrancar uvicorn."""
    http_app = mcp.streamable_http_app(host="127.0.0.1", stateless_http=True, json_response=True)
    sse_app = mcp.sse_app(host="127.0.0.1")
    for route in sse_app.routes:
        http_app.routes.append(route)
    return http_app


async def run_combined_async():
    print(f"Puente MCP Civil 3D {__version__}: plugin en {base_url()}, agente en http://127.0.0.1:{PUERTO_PUENTE}/mcp")
    asyncio.create_task(update_tools_loop())
    config = uvicorn.Config(construir_app(), host="127.0.0.1", port=PUERTO_PUENTE, log_level="info")
    server = uvicorn.Server(config)
    await server.serve()


if __name__ == "__main__":
    anyio.run(run_combined_async)
