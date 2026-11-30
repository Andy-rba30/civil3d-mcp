# -*- coding: utf-8 -*-
"""crear_bordes_calzada con la norma (1.21.0): sobreancho de cada curva según la DG-2018 (sección 302.09).

El puente amplía la herramienta del plugin con seis parámetros opcionales: velocidad_diseno, numero_carriles,
ancho_calzada, vehiculo_diseno, longitud_transicion y reduccion_t30220. Con alguno de ellos, el puente:

1. valida los datos del proyecto; si falta alguno, responde 'faltan' sin llamar a Civil 3D;
2. lee las curvas del eje con listar_pis (y comprueba que el dibujo está en metros);
3. calcula el sobreancho de cada curva circular con la F46 de la 302.09, Sa = n (R − √(R² − L²)) + V / (10 √R), con
   L la del vehículo de diseño (T202.01); el factor de reducción de la T302.20 solo si se pide (P5, opción F);
4. lo pone solo en el borde INTERIOR de la curva (giro a la izquierda → borde izquierdo), en el tramo del PC al PT,
   con un desarrollo lineal (F47) de 40 m que termina en el PC y empieza en el PT (o longitud_transicion);
5. llama al plugin con esos ensanchamientos y devuelve su respuesta más 'propuesta_norma'.

Este módulo no usa la red ni Civil 3D: son funciones puras sobre lo que devuelve listar_pis y la base de la norma. La
escritura la sigue haciendo el plugin (Escritura.CrearObjeto): el puente no escribe nada en el dibujo.

Base: dg2018.sqlite de memoria-firma, versión 1.2 de la tarea 6.4 (commit 13776b1), con las tablas vehiculos_diseno
(T202.01: L = l_frontal_eje_trasero_m, solo en los vehículos de una separación de ejes; NULL en los articulados) y
sobreancho_reduccion (T302.20: radio_m y factor_reduccion, para calzadas de 7,20 m en tangente), las fórmulas F46 a F49
y las reglas R302.09.02-1 a -4 y R302.09.03-1 a -4. sobreancho_holguras (T302.19) es solo informativa: la F46 no la usa.

Decisiones del dueño (P4 a P8 de la 6.4): P4, P6, P7 y P8 usan la opción recomendada y la respuesta las marca
a_confirmar; P5 la decidió el dueño el 20/11/2026 (opción F), con dos puntos que Jose debe confirmar.
- P4 (R302.09.03-1): el segundo término, V / (10 √R), lo evalúa el diseñador; se incluye siempre (la F46 entera).
- P5 (T302.20), opción F: por defecto se aplica Sa entero, sin factor, en cualquier calzada y velocidad. La reducción
  solo si se pide (reduccion_t30220 = true, por defecto false) y solo con calzada en tangente de 7,20 m y V ≤ 80 km/h:
  Sa reducido = Sa × factor; entre dos filas de la tabla, el factor mayor de las dos (sin interpolar); por debajo de la
  primera fila, el de la primera; por encima de la última (500 m), el de la última; el reducido no baja de 0,40 m
  mientras Sa ≥ 0,40 m. La fila de 450 m se usa como está (posible errata, con aviso). Si se pide con V > 80 km/h o con
  otra calzada, no se reduce y se avisa. La respuesta da Sa sin y con factor y cuál se aplicó. A confirmar por Jose:
  (a) que la reducción sea opcional y no automática en 7,20 m; (b) que con reducción el piso sea 0,40 m.
- P6 (T202.01), decidida (opción c, 30/11/2026): en los articulados, L = √(Σ separación²) con las separaciones de ejes
  de la tabla (criterio AASHTO, no DG-2018); si la base no las trae, 'faltan' con los vehículos que sí tienen L.
- P7 (R302.09.03-2): «un valor mínimo de 0.40 m de sobreancho para justificar su adopción»: si Sa < 0,40 m no se
  aplica y se avisa; no se sube a 0,40.
- P8 (R302.09.02, F47/F48): desarrollo en 40 m («Normalmente ... será de 40 m»), no en la transición del peralte.
Además: con V > 80 km/h, «el valor del sobreancho será calculado para cada caso» (R302.09.03-4): fórmula sin factor y
aviso; velocidades fuera de 30 a 80 km/h (figura 302.18B): fórmula y aviso. Sin redondeo: el valor exacto.
Ningún valor de la norma está escrito en este archivo, salvo los umbrales que cita el texto (0,40 m, 40 m, 7,20 m, 30 y
80 km/h) y los radios de la posible errata de la T302.20.
"""
import json
import math
import typing

import norma as n
import trafico

# Parámetros que el puente añade a crear_bordes_calzada: nombre → (tipo de Python, descripción).
CAMPOS_PROYECTO = {
    "velocidad_diseno": (float, "Velocidad de diseño en km/h. Con este parámetro y los otros tres datos del proyecto "
                                "(numero_carriles, ancho_calzada, vehiculo_diseno) el puente calcula el sobreancho de "
                                "cada curva con la DG-2018 (302.09)"),
    "numero_carriles": (int, "Número de carriles de la calzada (n de la fórmula del sobreancho, F46 de la 302.09)"),
    "ancho_calzada": (float, "Ancho de la calzada en tangente, en m (la reducción de la T302.20 solo vale con 7,20 m; y, "
                             "si no pasas 'desplazamiento', la media calzada = ancho_calzada / 2)"),
    "vehiculo_diseno": (str, "Vehículo de diseño de la T202.01 por su código (VL, B2...) o su nombre: da L, la distancia "
                             "del frente al eje trasero. Si no está o es articulado (sin L), 'faltan' trae los válidos"),
    "longitud_transicion": (float, "Longitud (m) del desarrollo lineal del sobreancho, antes del PC y después del PT. "
                                   "Sin ella (1.24.1, 302.09.02): en una curva con espirales, la espiral (40 m si mide más); "
                                   "en una curva simple, la transición del peralte que ya tenga el eje (aplica antes "
                                   "aplicar_peralte); si no hay peralte, 40 m"),
    "reduccion_t30220": (bool, "Reducir el sobreancho con el factor de la Tabla 302.20 (DG-2018). Por defecto false: se "
                               "aplica el sobreancho entero de la fórmula (decisión P5 del dueño, opción F). Con true, y "
                               "solo con ancho_calzada de 7,20 m y velocidad_diseno ≤ 80 km/h: sobreancho × factor (entre "
                               "dos radios de la tabla, el factor mayor). Desde 1.25.0, si el reducido queda por debajo de "
                               "0,40 m no se pone sobreancho (302.09.03). Con otra calzada o más de "
                               "80 km/h no se reduce y se avisa. Úsalo solo si el usuario lo pide"),
    # 1.24.1
    "sobreancho_maximo": (float, "Opcional. Tope del sobreancho en m (por ejemplo 1.80). La DG-2018 no da tope: es un "
                                 "criterio del proyectista y la respuesta lo avisa en cada curva que lo alcanza"),
    "longitud_vehiculo": (float, "Opcional. L del vehículo de diseño en m (del frente al eje trasero), para usar otro "
                                 "valor. Sin ella, en un articulado (T2S1, T3S3, BA-1...): L = √(suma de los cuadrados de sus "
                                 "separaciones de ejes de la T202.01), el criterio de AASHTO (P6, opción c); en el T3S3, 13,07 m. "
                                 "Se avisa"),
    # 1.26.0: el vehículo de diseño a partir del tráfico
    "trafico_por_tipo": (typing.Union[dict, str], "Desde 1.26.0, opcional: el conteo por tipo de vehículo (vehículos/día), "
                         "por ejemplo {\"Auto\": 820, \"B2\": 40, \"C2\": 95, \"C3\": 30, \"3S3\": 12}, con los nombres del "
                         "conteo del MTC o los códigos de la T202.01. Sin 'vehiculo_diseno', el puente elige el de mayor L "
                         "de los que llegan a 'umbral_pct' % del IMDA (C2 y C3 con la envolvente del RNV, L 8,80 y 9,70 m; C4 = B4-1) y "
                         "lo explica en 'propuesta_norma.proyecto.vehiculo_desde_trafico'. Con 'vehiculo_diseno', manda "
                         "el tuyo y se avisa si el tráfico da otro"),
    "umbral_pct": (float, "Desde 1.26.0, con 'trafico_por_tipo': % del IMDA que debe alcanzar un tipo de vehículo para "
                          "contar (por defecto 1)"),
    "separaciones_por_tipo": (typing.Union[dict, str], "Desde 1.26.0, con 'trafico_por_tipo', opcional: las separaciones "
                              "de ejes reales de un tipo del conteo (del aforo o de la ficha técnica), {\"3S2\": [5.6, 12.1]} "
                              "(L = √Σ separación², el criterio de AASHTO de P6) o su L en m, {\"C2\": 8.1}. Mandan sobre la "
                              "equivalencia con la T202.01 (el RNV solo da la longitud máxima de cada grupo)"),
    # 1.25.0 (A4)
    "actualizar": (bool, "Desde 1.25.0: con true rehace los bordes del eje que se crearon con la norma, con los datos "
                         "guardados en ellos (V, carriles, calzada, vehículo, L, reducción, tope, transición) y el eje y el "
                         "peralte de ahora: lee listar_bordes_calzada, recalcula y llama al plugin con reemplazar=true. "
                         "Los datos que pases mandan sobre los guardados. Basta con 'eje' y 'actualizar': true"),
}
OBLIGATORIOS = ("velocidad_diseno", "numero_carriles", "ancho_calzada", "vehiculo_diseno")
# Lo que el plugin tiene que publicar para que el puente amplíe la herramienta.
PARAMETROS_NECESARIOS = {"eje", "desplazamiento", "ensanchamientos", "simular"}
# Parámetro obligatorio del plugin que con la norma pasa a ser opcional (sale de ancho_calzada / 2).
PARAMETRO_OPCIONAL = "desplazamiento"

DESCRIPCION = (
    "\n\nCON LA NORMA DG-2018 (puente, desde 1.21.0): con 'velocidad_diseno', 'numero_carriles', 'ancho_calzada' y "
    "'vehiculo_diseno' (código de la T202.01: VL, B2...) dentro de 'args' (y 'longitud_transicion' opcional), el puente "
    "lee las curvas del eje con listar_pis, calcula el sobreancho de cada curva con la F46 de la 302.09, Sa = "
    "n(R − √(R² − L²)) + V/(10√R), entero (sin el factor de la T302.20: decisión P5 del dueño), y lo pone solo en el "
    "borde INTERIOR de la curva, con un desarrollo lineal (302.09.02, desde 1.24.1): en una curva con espirales, del SC "
    "al CS y en la espiral (40 m si mide más); en una curva simple, donde el peralte del eje es total y en su transición "
    "(el puente lee listar_peralte: aplica antes aplicar_peralte); sin peralte, del PC al PT con 40 m; o "
    "'longitud_transicion' si la das. 'sobreancho_maximo' pone un tope (no es de la DG-2018) y 'longitud_vehiculo' da la L "
    "de un vehículo articulado (T3S3...). Un sobreancho menor de 0,40 m no se aplica. Solo si el usuario pide la reducción de la T302.20, "
    "pasa 'reduccion_t30220': true (vale con calzada de 7,20 m y V ≤ 80 km/h; si el reducido queda por debajo de 0,40 m "
    "no se pone sobreancho; si no vale, se aplica el entero y se avisa). Desde 1.25.0: 'actualizar': true rehace los "
    "bordes con los datos guardados en ellos (cuando cambian el eje o el peralte), y la transición nunca empieza ni "
    "acaba a menos de 1 m de un extremo del eje. No pases 'ensanchamientos' (los calcula el puente) ni "
    "'desplazamiento' salvo que el usuario lo pida (por defecto ancho_calzada / 2). Si falta un dato responde 'faltan' "
    "sin llamar a Civil 3D: pregúntalo al usuario, no lo supongas. Devuelve la respuesta del plugin más "
    "'propuesta_norma' (por curva: R, V, n, L, los términos de la fórmula, Sa sin y con factor, cuál se aplicó, si se "
    "aplica, el borde y las progresivas; qué manda; y 'pendiente_de_decision', las decisiones del dueño, con lo que "
    "queda a_confirmar: díselo). Simula primero (simular=true). Necesita MEMORIA_FIRMA_DIR."
)
DESCRIPCION_DESPLAZAMIENTO = " Con 'velocidad_diseno' no hace falta: por defecto ancho_calzada / 2."
# Para main._crear_handler (forma común de las herramientas ampliadas con la norma, 1.20.0): los parámetros que se
# añaden y los del plugin que dejan de ser obligatorios, con el texto que se añade a su descripción.
CAMPOS = CAMPOS_PROYECTO
PARAMETROS_OPCIONALES = {PARAMETRO_OPCIONAL: DESCRIPCION_DESPLAZAMIENTO}

SECCION = "302.09"
PAGINAS_IMPRESAS = "159 a 162"
REF_VEHICULOS = "T202.01"
REF_REDUCCION = "T302.20"
CAMPO_REDUCCION = "reduccion_t30220"
FORMULA_SA = "F46"
FORMULA_DESARROLLO = "F47"
REGLA_DESARROLLO = "R302.09.02-1"
REGLA_SEGUNDO_TERMINO = "R302.09.03-1"
REGLA_MINIMO = "R302.09.03-2"
REGLA_BORDE_INTERIOR = "R302.09.03-3"
REGLA_MAS_DE_80 = "R302.09.03-4"
# Todo lo que este módulo cita por id (las tablas, fórmulas y reglas de la 6.4).
REFERENCIAS_USADAS = (REF_VEHICULOS, REF_REDUCCION, FORMULA_SA, FORMULA_DESARROLLO, REGLA_DESARROLLO,
                      REGLA_SEGUNDO_TERMINO, REGLA_MINIMO, REGLA_BORDE_INTERIOR, REGLA_MAS_DE_80)

ANCHO_TABLA_REDUCCION_M = 7.20     # título de la T302.20: «para anchos de calzada en tangente de 7.20 m»
V_MIN_FIGURA_KMH = 30.0            # rango de la figura 302.18B
V_MAX_FIGURA_KMH = 80.0
V_MAX_FACTOR_KMH = 80.0            # «V ≤ 80» (R302.09.03-3); por encima, «calculado para cada caso» (R302.09.03-4)
SOBREANCHO_MINIMO_M = 0.40         # «un valor mínimo de 0.40 m ... para justificar su adopción» (R302.09.03-2)
# 1.25.0 (P6 = opción c, decidida por el dueño el 30/11/2026): la L de un vehículo ARTICULADO (más de una separación de
# ejes en la T202.01) es la raíz de la suma de los cuadrados de sus separaciones, leídas de la base: el criterio de AASHTO
# (Green Book) para el barrido de los articulados, no el de la DG-2018 (que define L para un vehículo rígido).
CRITERIO_ARTICULADOS = "criterio AASHTO para articulados (P6, opción c): L = √(suma de los cuadrados de las separaciones de ejes de la T202.01); no es de la DG-2018"
# 1.25.0 (A4): margen entre el extremo del eje y la transición. Con la transición empezando justo en el inicio del eje,
# Civil 3D funde el ensanchamiento con la primera región y deja un escalón en el PT (obra, 29/11/2026). No es de la norma.
MARGEN_EXTREMO_M = 1.0
NOTA_XML_CRITERIOS = (
    "El método «formula estandar» del XML de criterios de diseño de Civil 3D (la fórmula del Green Book) usa {w} = ancho "
    "de carril en lugar del ancho del vehículo, y en calzadas de 2 carriles sobredimensiona unos 1,4 m (con R 550 dio "
    "2,00 m frente a 0,63 m de la F46). Por eso el puente calcula el sobreancho con la F46 de la DG-2018 y no con ese XML.")
LONGITUD_TRANSICION_M = 40.0       # «Normalmente la longitud para desarrollar el sobreancho será de 40 m»
TABLAS_SOBREANCHO = ("vehiculos_diseno", "sobreancho_reduccion")
# Umbrales de las reglas de la 302.09 que usa el código; casos_norma_reales.py los compara con reglas.valor_num.
UMBRALES_REGLAS = {REGLA_MINIMO: SOBREANCHO_MINIMO_M}
# Filas de la T302.20 que la 6.4 marcó como posible errata (450 m da 0,08 y 400 m da 0,07).
POSIBLE_ERRATA_RADIOS_M = (400.0, 450.0)

FORMULA = "Sa = n (R − √(R² − L²)) + V / (10 √R)"
CRITERIO = (
    "Por curva circular: Sa = n (R − √(R² − L²)) + V / (10 √R) (F46, 302.09), con L la del vehículo de diseño "
    "(T202.01), entera: sin el factor de la T302.20 (P5, opción F, decidida por el dueño el 20/11/2026). Solo con "
    "reduccion_t30220 = true, calzada en tangente de 7,20 m y V ≤ 80 km/h, Sa × factor de la T302.20 (entre dos radios "
    "de la tabla, el factor mayor; por debajo de la primera fila, el de la primera; por encima de la última, el de la "
    "última), sin bajar de 0,40 m. Sin redondear. Si Sa < 0,40 m no se aplica (P7). Solo en el borde "
    "interior (giro a la izquierda → borde izquierdo), sobreancho pleno del PC al PT y desarrollo lineal (F47) de 40 m "
    "(o longitud_transicion) que termina en el PC y empieza en el PT, recortado si no cabe en el eje (P8). Si las zonas "
    "de dos curvas del mismo borde se tocan, se unen con el mayor sobreancho."
)
# Decisiones del dueño (6.4): P4, P6, P7 y P8 con la opción recomendada, a_confirmar; P5 decidida (opción F, 20/11/2026),
# con dos puntos a_confirmar.
PENDIENTES = [
    {"id": "P4", "tema": "El segundo término de la F46, V / (10 √R), que «lo evalúa el diseñador»",
     "referencia": REGLA_SEGUNDO_TERMINO, "opcion_usada": "Se incluye siempre: la F46 entera.", "a_confirmar": True},
    {"id": "P5", "tema": "Cómo se aplica el factor de reducción de la T302.20",
     "referencia": REF_REDUCCION, "opcion": "F", "decidida": "por el dueño el 20/11/2026",
     "opcion_usada": "Por defecto se aplica Sa entero, sin factor, en cualquier calzada y velocidad. La reducción solo si "
     "se pide (reduccion_t30220 = true) y solo con calzada de 7,20 m en tangente y V ≤ 80 km/h: Sa × factor (entre dos "
     "radios de la tabla, el factor mayor de los dos; por encima de 500 m, el último). Desde 1.25.0 (decisión del dueño, "
     "29/11/2026), si el reducido queda por debajo de 0,40 m no se pone sobreancho (302.09.03): ya no se sube a 0,40 m. "
     "La respuesta da Sa sin y con factor y cuál se aplicó.", "a_confirmar": False,
     "puntos_a_confirmar": [
         {"punto": "a", "texto": "Que la reducción de la T302.20 sea opcional (reduccion_t30220) y no automática en las "
                                 "calzadas de 7,20 m.", "a_confirmar": True},
         {"punto": "b", "texto": "Con la reducción, por debajo de 0,40 m no se pone sobreancho (R302.09.03-2; decidido por "
                                 "el dueño el 29/11/2026: con R 700 la reducción daba 0,02 m y se subía a 0,40 m).",
          "a_confirmar": False}]},
    {"id": "P6", "tema": "L de los vehículos articulados (NULL en la T202.01)",
     "referencia": REF_VEHICULOS, "opcion": "c", "decidida": "por el dueño el 30/11/2026",
     "opcion_usada": "Opción c: en los articulados, L = √(suma de los cuadrados de sus separaciones de ejes de la "
     "T202.01), el criterio de AASHTO para el barrido de un articulado (no es de la DG-2018, que define L para un rígido: "
     "del parachoques delantero al eje trasero). T3S3: √(5,40² + 11,90²) = 13,07 m; T2S1: √(6,00² + 12,50²) = 13,87 m. "
     "Con 'longitud_vehiculo' manda la del usuario.", "a_confirmar": False},
    {"id": "P7", "tema": "Sobreancho menor de 0,40 m", "referencia": REGLA_MINIMO,
     "opcion_usada": "No se aplica y se avisa; no se sube a 0,40 m, tampoco con la reducción de la T302.20 (confirmado "
     "por el dueño el 29/11/2026).", "a_confirmar": False},
    {"id": "P8", "tema": "Longitud del desarrollo en curvas circulares simples: 40 m (F47) o la transición del peralte "
     "(F48, la calcula la tarea 6.5)", "referencia": REGLA_DESARROLLO,
     "opcion_usada": "40 m terminando en el PC y empezando en el PT, o 'longitud_transicion'.", "a_confirmar": True},
]
NOTA_REDONDEO = "Sin redondear: el texto de la 302.09 no dice cómo redondear el sobreancho; se da el valor exacto."


# ---------------------------------------------------------------------------------------------- llamada
def campos_que_chocan(parametros: list) -> list:
    """Parámetros del plugin con el mismo nombre que uno de los del puente (entonces no se amplía la herramienta)."""
    return sorted({p.get("name") for p in parametros} & set(CAMPOS_PROYECTO))


def se_puede_ampliar(parametros: list) -> bool:
    nombres = {p.get("name") for p in parametros}
    return PARAMETROS_NECESARIOS <= nombres and not campos_que_chocan(parametros)


def es_con_norma(datos: dict) -> bool:
    """La llamada usa la norma si trae cualquiera de los datos del proyecto."""
    return any(datos.get(c) is not None for c in CAMPOS_PROYECTO)


def separar(datos: dict) -> tuple[dict, dict]:
    """(argumentos para el plugin, datos del proyecto para la norma)."""
    plugin = {k: v for k, v in datos.items() if k not in CAMPOS_PROYECTO}
    proyecto = {k: datos.get(k) for k in CAMPOS_PROYECTO}
    return plugin, proyecto


def respuesta_faltan(faltan: list) -> dict:
    return {
        "ok": False,
        "error": "Faltan datos del proyecto para calcular el sobreancho de la DG-2018: " + ", ".join(f["dato"] for f in faltan)
                 + ". Pregúntalos al usuario con los valores válidos; no los supongas. No se llamó a Civil 3D: ni copia, "
                   "ni Deshacer, ni línea en mcp_log.jsonl.",
        "faltan": faltan,
    }


def referencia_seccion() -> dict:
    return n.referencia_seccion(SECCION, None, PAGINAS_IMPRESAS)


def _cita(base: n.BaseNorma, ident: str) -> str:
    return n.texto_referencia(base.referencia(ident))


# ---------------------------------------------------------------------------------------------- base (esquema de la 6.4)
def comprobar_tablas(base: n.BaseNorma):
    """Lanza ErrorNorma si la base no tiene las tablas del sobreancho (las añadió la tarea 6.4, base 1.2)."""
    existentes = {r["name"] for r in base.filas("SELECT name FROM sqlite_master WHERE type IN ('table', 'view')")}
    faltan = [t for t in TABLAS_SOBREANCHO if t not in existentes]
    if faltan:
        raise n.ErrorNorma(f"La base de la norma {base.ruta} no tiene todavía las tablas del sobreancho: {', '.join(faltan)}. "
                           "Actualiza memoria-firma (git pull): las añadió la tarea 6.4 (base 1.2). No se llamó a Civil 3D.")


def vehiculos(base: n.BaseNorma) -> list[dict]:
    """Vehículos de diseño de la T202.01 con su L (l_frontal_eje_trasero_m; NULL en los articulados), en orden."""
    return base.filas("SELECT codigo, tipo_vehiculo, l_frontal_eje_trasero_m AS l_m, n_separaciones, ref, "
                      "separacion_ejes_json, largo_total_m FROM vehiculos_diseno ORDER BY orden")


def factores_reduccion(base: n.BaseNorma) -> list[dict]:
    """Filas de la T302.20 (radio_m, factor_reduccion), para calzadas de 7,20 m en tangente."""
    return base.filas("SELECT radio_m, factor_reduccion, factor_texto_pdf, ref FROM sobreancho_reduccion ORDER BY radio_m")


# ---------------------------------------------------------------------------------------------- datos del proyecto
def _numero(valor):
    if valor is None or isinstance(valor, bool):
        return None
    try:
        v = float(str(valor).replace(",", ".")) if isinstance(valor, str) else float(valor)
    except ValueError:
        return None
    return v if math.isfinite(v) else None


def _booleano(valor):
    """True/False (también 'true', 'sí', '1'...); None si no se entiende. Sin valor: False (por defecto, P5)."""
    if valor is None:
        return False
    if isinstance(valor, bool):
        return valor
    if isinstance(valor, (int, float)) and valor in (0, 1):
        return bool(valor)
    texto = n.normalizar(valor)
    if texto in ("true", "si", "1", "verdadero"):
        return True
    if texto in ("false", "no", "0", "falso"):
        return False
    return None


def _texto_vehiculo(v: dict) -> str:
    return f"{v['codigo']} ({v['tipo_vehiculo']}, L = {n._limpio(v['l_m'])} m)" if v.get("tipo_vehiculo") else v["codigo"]


def _elegir_vehiculo(lista: list[dict], texto) -> dict | None:
    """El vehículo por su código o por su nombre (sin mayúsculas ni tildes), o None."""
    clave = n.normalizar(texto)
    for v in lista:
        if clave and clave in (n.normalizar(v.get("codigo")), n.normalizar(v.get("tipo_vehiculo"))):
            return v
    return None


def resolver(base: n.BaseNorma, proyecto: dict) -> tuple[dict | None, list]:
    """Comprueba los datos del proyecto. Devuelve (contexto, faltan); si 'faltan' no está vacío, hay que preguntarlos."""
    faltan = []
    lista = vehiculos(base) + [dict(v) for v in trafico.VEHICULOS_RNV] + [dict(v) for v in trafico.VEHICULOS_GREEN_BOOK]
    con_l = [v for v in lista if v.get("l_m") is not None]
    codigos = [v["codigo"] for v in con_l]
    detalle = "; ".join(_texto_vehiculo(v) for v in con_l)

    v = _numero(proyecto.get("velocidad_diseno"))
    if v is None or v <= 0:
        faltan.append(n._falta("velocidad_diseno", "Velocidad de diseño en km/h (> 0): entra en la fórmula del sobreancho "
                                                   "y decide si se usa el factor de la T302.20."))
    carriles = _numero(proyecto.get("numero_carriles"))
    if carriles is None or carriles < 1 or abs(carriles - round(carriles)) > 1e-9:
        faltan.append(n._falta("numero_carriles", "Número de carriles de la calzada (n de la fórmula, entero ≥ 1).", [1, 2, 3, 4]))
    ancho = _numero(proyecto.get("ancho_calzada"))
    if ancho is None or ancho <= 0:
        faltan.append(n._falta("ancho_calzada", "Ancho de la calzada en tangente en m (> 0): decide el factor de reducción "
                                                "de la T302.20 y la media calzada por defecto."))
    elegido = _elegir_vehiculo(lista, proyecto.get("vehiculo_diseno"))
    # 1.26.0: el vehículo a partir del tráfico (si no se da vehiculo_diseno, lo elige; si se da, solo se compara)
    eleccion = None
    if proyecto.get("separaciones_por_tipo") is not None and proyecto.get("trafico_por_tipo") is None:
        # auditoría 2, N15: sin conteo no se usan; mejor decirlo que ignorarlas
        faltan.append(n._falta("separaciones_por_tipo", "'separaciones_por_tipo' solo se usa con 'trafico_por_tipo'. Para "
                                                        "dar la L del vehículo de diseño, usa 'longitud_vehiculo'."))
    if proyecto.get("trafico_por_tipo") is not None:
        umbral = _numero(proyecto.get("umbral_pct")) if proyecto.get("umbral_pct") is not None else trafico.UMBRAL_PCT_POR_DEFECTO
        conteo, error_trafico = trafico.leer_trafico(proyecto.get("trafico_por_tipo"))
        if umbral is None or umbral <= 0 or umbral > 100:
            faltan.append(n._falta("umbral_pct", "% del IMDA para que un tipo de vehículo cuente (> 0 y ≤ 100; por defecto 1)."))
        elif error_trafico:
            faltan.append(n._falta("trafico_por_tipo", error_trafico))
        else:
            seps, error_seps = trafico.leer_separaciones(proyecto.get("separaciones_por_tipo"))
            if error_seps:
                faltan.append(n._falta("separaciones_por_tipo", error_seps))
                seps = {}
            desde_trafico, eleccion = trafico.elegir(conteo, umbral, lista, l_de, seps)
            if eleccion.get("error_separaciones"):
                faltan.append(n._falta("separaciones_por_tipo", eleccion["error_separaciones"]))
            elif n._vacio(proyecto.get("vehiculo_diseno")):
                if desde_trafico is None:
                    faltan.append(n._falta("vehiculo_diseno", "El tráfico no da un vehículo de diseño: " + eleccion["motivo"]
                                           + " Da 'vehiculo_diseno' o corrige 'trafico_por_tipo'.", codigos))
                else:
                    elegido = desde_trafico
                    eleccion["usado"] = True
            else:
                eleccion["usado"] = False
                if elegido is not None and desde_trafico is not None and desde_trafico["codigo"] != elegido["codigo"]:
                    eleccion["avisos"].append(f"Manda el vehiculo_diseno que diste ({elegido['codigo']}); con el tráfico "
                                              f"habría salido {desde_trafico['codigo']}.")
    sin_vehiculo = n._vacio(proyecto.get("vehiculo_diseno"))
    if sin_vehiculo and proyecto.get("trafico_por_tipo") is not None:
        pass   # el vehículo sale del tráfico, o 'faltan' ya dice por qué no sale
    elif sin_vehiculo:
        faltan.append(n._falta("vehiculo_diseno", f"Vehículo de diseño de la {REF_VEHICULOS}: da L, la distancia del frente "
                                                  f"al eje trasero. Con L: {detalle}.", codigos))
    elif elegido is None:
        faltan.append(n._falta("vehiculo_diseno", f"'{proyecto.get('vehiculo_diseno')}' no es un vehículo de la "
                                                  f"{REF_VEHICULOS}. Con L: {detalle}.", codigos))
    l_usuario = _numero(proyecto.get("longitud_vehiculo"))
    if proyecto.get("longitud_vehiculo") is not None and (l_usuario is None or l_usuario <= 0):
        faltan.append(n._falta("longitud_vehiculo", "L del vehículo en m (> 0), del frente al eje trasero."))
        l_usuario = None
    origen_usuario = "usuario (longitud_vehiculo, P6)"
    if l_usuario is not None and eleccion and eleccion.get("usado") and eleccion.get("l_usuario_m") is not None:
        eleccion["avisos"].append(f"Manda 'longitud_vehiculo' ({n._limpio(l_usuario)} m) sobre la L de "
                                  f"'separaciones_por_tipo' ({n._limpio(eleccion['l_usuario_m'])} m).")
    if l_usuario is None and eleccion and eleccion.get("usado") and eleccion.get("l_usuario_m") is not None:
        # 1.26.0: la L del tipo elegido sale de las separaciones del usuario (separaciones_por_tipo)
        l_usuario = float(eleccion["l_usuario_m"])
        origen_usuario = f"usuario ({eleccion['l_usuario_origen']}, tipo {eleccion['tipo_elegido']} del conteo)"
    l_tramos = None
    tramos = separaciones(elegido) if elegido is not None else None
    if elegido is not None and elegido.get("l_m") is None and l_usuario is None and tramos and len(tramos) > 1:
        l_tramos = longitud_articulado(tramos)
    if (elegido is not None and elegido.get("l_m") is None and l_usuario is None and l_tramos is None
            and proyecto.get("longitud_vehiculo") is None):
        faltan.append(n._falta("vehiculo_diseno", f"'{elegido['codigo']}' es un vehículo articulado: la {REF_VEHICULOS} no da "
                                                  "su L y no se inventa (pendiente del dueño, P6). Elige uno con L: "
                                                  f"{detalle}; o da su L con 'longitud_vehiculo'.", codigos))
    lt = _numero(proyecto.get("longitud_transicion"))
    if proyecto.get("longitud_transicion") is not None and (lt is None or lt <= 0):
        faltan.append(n._falta("longitud_transicion", "Longitud del desarrollo del sobreancho en m (> 0); sin ella, 40 m "
                                                      "(302.09)."))
    tope = _numero(proyecto.get("sobreancho_maximo"))
    if proyecto.get("sobreancho_maximo") is not None and (tope is None or tope <= 0):
        faltan.append(n._falta("sobreancho_maximo", "Tope del sobreancho en m (> 0), por ejemplo 1.80."))
    reducir = _booleano(proyecto.get(CAMPO_REDUCCION))
    if reducir is None:
        faltan.append(n._falta(CAMPO_REDUCCION, f"true o false: reducir el sobreancho con el factor de la {REF_REDUCCION} "
                                                "(por defecto false, P5).", [True, False]))
    if faltan:
        return None, faltan
    return {
        "velocidad": v,
        "numero_carriles": int(round(carriles)),
        "ancho_calzada": ancho,
        "vehiculo": elegido["codigo"],
        "vehiculo_nombre": elegido.get("tipo_vehiculo"),
        "l_m": float(l_usuario) if l_usuario is not None else (l_tramos if l_tramos is not None else float(elegido["l_m"])),
        "l_origen": origen_usuario if l_usuario is not None else (
            f"√({' + '.join(str(n._limpio(t)) + '²' for t in tramos)}) = {round(l_tramos, 2)} m, {CRITERIO_ARTICULADOS}"
            if l_tramos is not None else (elegido.get("ref") if elegido.get("fuera_de_la_dg") else REF_VEHICULOS)),
        "sobreancho_maximo": tope,
        "referencia_vehiculo": (elegido.get("ref") if elegido.get("fuera_de_la_dg")
                                else _cita(base, elegido.get("ref") or REF_VEHICULOS)),
        "eleccion_vehiculo": eleccion,
        # 1.26.0: el T3S3 elegido a propósito se respeta, con el aviso de los 22,00 m del RNV
        "avisos_vehiculo": [trafico.AVISO_T3S3] if elegido["codigo"] == "T3S3" and l_usuario is None else [],
        "longitud_transicion": lt if lt is not None else LONGITUD_TRANSICION_M,
        "longitud_transicion_origen": "usuario" if lt is not None else "por defecto, 40 m (302.09, P8)",
        "longitud_transicion_usuario": lt is not None,
        "reduccion_t30220": reducir,
    }, []


def l_de(vehiculo: dict) -> float | None:
    """1.26.0: L de un vehículo, la de la tabla o, en un articulado, la de sus separaciones (P6, opción c), o None."""
    if vehiculo.get("l_m") is not None:
        return float(vehiculo["l_m"])
    tramos = separaciones(vehiculo)
    return longitud_articulado(tramos) if tramos and len(tramos) > 1 else None


def separaciones(vehiculo: dict) -> list[float] | None:
    """Las separaciones de ejes de la T202.01 (separacion_ejes_json), o None si la base no las trae."""
    texto = (vehiculo or {}).get("separacion_ejes_json")
    if not texto:
        return None
    try:
        valores = json.loads(texto)
    except ValueError:
        return None
    return [float(v) for v in valores] if isinstance(valores, list) and valores else None


def longitud_articulado(tramos) -> float:
    """P6, opción c: L de un articulado como la raíz de la suma de cuadrados de sus separaciones (T3S3: 5,40 y 11,90 → 13,07)."""
    return math.sqrt(sum(float(t) ** 2 for t in tramos))


# ---------------------------------------------------------------------------------------------- cálculo
def sobreancho_formula(carriles: int, radio: float, l_m: float, v_kmh: float) -> dict:
    """F46: Sa = n (R − √(R² − L²)) + V / (10 √R), con sus dos términos. Lanza ValueError si R ≤ L."""
    if radio <= l_m:
        raise ValueError(f"el radio ({n._limpio(radio)} m) no es mayor que L ({n._limpio(l_m)} m): la fórmula no vale")
    geometrico = carriles * (radio - math.sqrt(radio * radio - l_m * l_m))
    velocidad = v_kmh / (10.0 * math.sqrt(radio))
    return {"termino_geometrico": geometrico, "termino_velocidad": velocidad, "sobreancho": geometrico + velocidad}


def factor_de_tabla(filas: list[dict], radio: float) -> dict | None:
    """Factor de la T302.20 para un radio (P5, opción F), sin interpolar: la fila exacta; entre dos filas, el factor
    MAYOR de las dos vecinas; por debajo de la primera fila, el de la primera; por encima de la última, el de la última.
    Devuelve {valor, texto_pdf, radio_tabla, ref, como, filas_usadas} o None si la tabla está vacía."""
    orden = sorted(filas, key=lambda f: float(f["radio_m"]))
    if not orden:
        return None

    def salida(fila, como, usadas):
        return {"valor": float(fila["factor_reduccion"]), "texto_pdf": fila.get("factor_texto_pdf"),
                "radio_tabla": float(fila["radio_m"]), "ref": fila.get("ref"), "como": como,
                "filas_usadas": [float(f["radio_m"]) for f in usadas]}

    exacta = next((f for f in orden if abs(float(f["radio_m"]) - radio) <= n.TOLERANCIA), None)
    if exacta is not None:
        return salida(exacta, f"fila de {n._limpio(exacta['radio_m'])} m", [exacta])
    primera, ultima = orden[0], orden[-1]
    if radio < float(primera["radio_m"]):
        return salida(primera, f"radio por debajo de la primera fila ({n._limpio(primera['radio_m'])} m): su factor",
                      [primera])
    if radio > float(ultima["radio_m"]):
        return salida(ultima, f"radio por encima de la última fila ({n._limpio(ultima['radio_m'])} m): su factor", [ultima])
    for antes, despues in zip(orden, orden[1:]):
        if float(antes["radio_m"]) < radio < float(despues["radio_m"]):
            mayor = antes if float(antes["factor_reduccion"]) >= float(despues["factor_reduccion"]) else despues
            return salida(mayor, f"entre las filas de {n._limpio(antes['radio_m'])} y {n._limpio(despues['radio_m'])} m: "
                                 "el factor mayor de las dos, sin interpolar", [antes, despues])
    return None


def reducir(sobreancho: float, factor: float) -> dict:
    """Sa × factor (P5, opción F). Desde 1.25.0 (P5 punto b, decisión del dueño del 29/11/2026) el reducido ya no se sube
    a 0,40 m: si queda por debajo, no se aplica (302.09.03). Devuelve {producto, con_factor, piso, bajo_minimo}."""
    producto = sobreancho * factor
    return {"producto": producto, "con_factor": producto, "piso": False,
            "bajo_minimo": not n.cumple(producto, SOBREANCHO_MINIMO_M, n.MINIMO)}


def decidir(sobreancho: float, factor: float | None, pide_reduccion: bool) -> dict:
    """Lo que se aplica en una curva (P5, opción F, y P7). Sin reducción pedida, o sin factor (calzada distinta de
    7,20 m o V > 80 km/h), Sa entero; con reducción pedida y factor, Sa × factor con el piso de 0,40 m. Si Sa < 0,40 m,
    nada. Devuelve {se_aplica, reducido (o None), reduccion_aplicada, sobreancho (el aplicado, 0 si no se aplica)}."""
    llega = n.cumple(sobreancho, SOBREANCHO_MINIMO_M, n.MINIMO)
    reducido = reducir(sobreancho, factor) if factor is not None else None
    aplica_reduccion = bool(pide_reduccion) and reducido is not None and llega
    # 1.25.0: con la reducción, un reducido por debajo de 0,40 m tampoco se aplica (antes se subía a 0,40 m)
    if aplica_reduccion and reducido["bajo_minimo"]:
        llega = False
    valor = (reducido["con_factor"] if aplica_reduccion else sobreancho) if llega else 0.0
    return {"se_aplica": llega, "reducido": reducido, "reduccion_aplicada": aplica_reduccion, "sobreancho": valor,
            "bajo_minimo_reducido": bool(aplica_reduccion and reducido["bajo_minimo"])}


def factor_reduccion(base: n.BaseNorma, ctx: dict, radio: float) -> tuple[dict | None, str | None]:
    """(factor de la T302.20 para el radio, motivo por el que la tabla no vale). La tabla vale con calzada de 7,20 m en
    tangente y V ≤ 80 km/h (P5, opción F); el factor se da aunque no se pida la reducción, para comparar."""
    if ctx["velocidad"] > V_MAX_FACTOR_KMH + n.TOLERANCIA:
        return None, (f"V = {n._limpio(ctx['velocidad'])} km/h pasa de 80: «el valor del sobreancho será calculado para cada "
                      f"caso» ({_cita(base, REGLA_MAS_DE_80)}), así que se usa la fórmula sin el factor de la "
                      f"{REF_REDUCCION}.")
    if abs(ctx["ancho_calzada"] - ANCHO_TABLA_REDUCCION_M) > n.TOLERANCIA:
        return None, (f"La {REF_REDUCCION} es para calzadas de 7,20 m en tangente y la del proyecto es de "
                      f"{n._limpio(ctx['ancho_calzada'])} m: no hay factor (P5, opción F).")
    elegido = factor_de_tabla(factores_reduccion(base), radio)
    if elegido is None:
        return None, f"La {REF_REDUCCION} de la base no tiene filas: no hay factor."
    factor = {"valor": elegido["valor"], "texto_pdf": elegido["texto_pdf"], "radio_tabla": elegido["radio_tabla"],
              "como": elegido["como"], "referencia": _cita(base, elegido.get("ref") or REF_REDUCCION)}
    if any(abs(r - e) <= n.TOLERANCIA for r in elegido["filas_usadas"] for e in POSIBLE_ERRATA_RADIOS_M):
        factor["nota"] = (f"Posible errata en la {REF_REDUCCION}: 400 m da 0,07 y 450 m da 0,08 (el factor debería bajar "
                          "al subir el radio). Se usa la fila tal como está; revisa el PDF.")
    return factor, None


def _curvas(tabla_pis: dict) -> tuple[list, list]:
    """(curvas circulares de listar_pis con radio, PC, PT y giro; avisos de las filas no soportadas)."""
    curvas, avisos = [], []
    for p in (tabla_pis or {}).get("pis") or []:
        tipo = p.get("tipo")
        if tipo == "curva" and p.get("radio") and p.get("progresiva_pc") is not None and p.get("progresiva_pt") is not None:
            curvas.append(p)
        elif tipo not in ("curva", "sin_curva"):
            avisos.append(f"PI {p.get('numero')}: tipo '{tipo}' no soportado (curvas circulares, con o sin espirales): no "
                          "se calcula su sobreancho; hazlo con 'ensanchamientos' a mano.")
    return curvas, avisos


def transiciones_del_peralte(peralte: dict | None) -> list[dict]:
    """1.24.1: de la respuesta de listar_peralte, por curva de peralte: inicio y fin del peralte total (BeginFullSuper,
    EndFullSuper) y el bombeo nivelado (LevelCrown) de entrada y de salida. Las curvas sin peralte total se saltan."""
    salida = []
    for c in (peralte or {}).get("curvas") or []:
        es = sorted((e for e in c.get("estaciones") or [] if e.get("progresiva") is not None), key=lambda e: e["progresiva"])
        bfs = [float(e["progresiva"]) for e in es if e.get("tipo") == "BeginFullSuper"]
        efs = [float(e["progresiva"]) for e in es if e.get("tipo") == "EndFullSuper"]
        if not bfs or not efs or max(efs) < min(bfs):
            continue
        b, f = min(bfs), max(efs)
        lc_e = [float(e["progresiva"]) for e in es if e.get("tipo") == "LevelCrown" and float(e["progresiva"]) < b]
        lc_s = [float(e["progresiva"]) for e in es if e.get("tipo") == "LevelCrown" and float(e["progresiva"]) > f]
        salida.append({"nombre": c.get("nombre"), "bfs": b, "efs": f, "lc_entrada": max(lc_e) if lc_e else None,
                       "lc_salida": min(lc_s) if lc_s else None})
    return salida


def zona_de_curva(p: dict, ctx: dict, transiciones: list[dict]) -> dict:
    """1.24.1 (DG-2018, 302.09.02): dónde va el sobreancho pleno de una curva y en cuánto se desarrolla.
    - 'longitud_transicion' del usuario: pleno del PC al PT, con esa transición (como antes);
    - curva con espirales: pleno del SC al CS (PC y PT de listar_pis), transición en la espiral: su longitud, o 40 m si
      mide más («Si la curva de transición es mayor o igual a 40 m, el inicio de la transición se ubicará 40 m antes»);
    - curva simple con peralte en el eje: pleno donde el peralte es total, transición = la del peralte (bombeo nivelado →
      peralte total): «en la misma longitud utilizada para la transición del peralte»;
    - si no: pleno del PC al PT y 40 m («Normalmente la longitud para desarrollar el sobreancho será de 40 m»)."""
    pc, pt = float(p["progresiva_pc"]), float(p["progresiva_pt"])
    if ctx.get("longitud_transicion_usuario"):
        return {"inicio": pc, "fin": pt, "transicion": ctx["longitud_transicion"], "origen": "usuario"}
    ee, es = p.get("espiral_entrada") or {}, p.get("espiral_salida") or {}
    largos = [float(x["longitud"]) for x in (ee, es) if x.get("longitud")]
    if largos:
        return {"inicio": pc, "fin": pt, "transicion": min(min(largos), LONGITUD_TRANSICION_M),
                "origen": "espiral (302.09.02: en la espiral, 40 m como máximo)"}
    centro = (pc + pt) / 2
    candidatas = [t for t in transiciones if t["bfs"] <= pt + n.TOLERANCIA and t["efs"] >= pc - n.TOLERANCIA]
    if candidatas:
        t = min(candidatas, key=lambda x: abs((x["bfs"] + x["efs"]) / 2 - centro))
        largos = [x for x in ((t["bfs"] - t["lc_entrada"]) if t["lc_entrada"] is not None else None,
                              (t["lc_salida"] - t["efs"]) if t["lc_salida"] is not None else None) if x and x > 0]
        if largos:
            return {"inicio": t["bfs"], "fin": t["efs"], "transicion": min(largos),
                    "origen": f"transición del peralte del eje (curva '{t['nombre']}', 302.09.02)"}
    return {"inicio": pc, "fin": pt, "transicion": ctx["longitud_transicion"], "origen": ctx["longitud_transicion_origen"]}


def proponer(base: n.BaseNorma, ctx: dict, tabla_pis: dict, peralte: dict | None = None) -> dict:
    """Sobreancho por curva y ensanchamientos para el plugin. 'peralte' es la respuesta de listar_peralte (1.24.1) o
    None. Devuelve {curvas, ensanchamientos, avisos}."""
    curvas, avisos = _curvas(tabla_pis)
    transiciones = transiciones_del_peralte(peralte)
    if not ctx.get("longitud_transicion_usuario") and not transiciones and any(
            not (p.get("espiral_entrada") or p.get("espiral_salida")) for p in curvas):
        avisos.append("El eje no tiene peralte: en las curvas sin espirales el sobreancho se desarrolla en 40 m. Para "
                      "desarrollarlo en la transición del peralte (302.09.02), aplica antes aplicar_peralte.")
    inicio = float(((tabla_pis or {}).get("inicio") or {}).get("progresiva") or 0.0)
    fin_eje = ((tabla_pis or {}).get("fin") or {}).get("progresiva")
    fin = float(fin_eje) if fin_eje is not None else float("inf")
    v = ctx["velocidad"]
    if v < V_MIN_FIGURA_KMH - n.TOLERANCIA or v > V_MAX_FIGURA_KMH + n.TOLERANCIA:
        avisos.append(f"V = {n._limpio(v)} km/h está fuera del rango de la figura 302.18B (30 a 80 km/h): se usa la fórmula "
                      f"de la 302.09 ({FORMULA_SA}).")
    if v > V_MAX_FACTOR_KMH + n.TOLERANCIA:
        avisos.append(f"Con V > 80 km/h «el valor del sobreancho será calculado para cada caso» ({_cita(base, REGLA_MAS_DE_80)}): "
                      "revisa cada curva; el sobreancho propuesto es el de la fórmula, en el borde interior.")
    pide_reduccion = bool(ctx.get(CAMPO_REDUCCION))
    if pide_reduccion:
        motivo_no = None
        if v > V_MAX_FACTOR_KMH + n.TOLERANCIA:
            motivo_no = f"V = {n._limpio(v)} km/h pasa de 80"
        elif abs(ctx["ancho_calzada"] - ANCHO_TABLA_REDUCCION_M) > n.TOLERANCIA:
            motivo_no = (f"la calzada en tangente es de {n._limpio(ctx['ancho_calzada'])} m y la {REF_REDUCCION} es para "
                         "7,20 m")
        if motivo_no:
            avisos.append(f"Pediste {CAMPO_REDUCCION}, pero {motivo_no}: no se reduce, se aplica el sobreancho entero de la "
                          f"fórmula (P5, opción F).")
    cita_formula = _cita(base, FORMULA_SA)
    filas, zonas = [], []
    for p in curvas:
        radio = float(p["radio"])
        pc, pt = float(p["progresiva_pc"]), float(p["progresiva_pt"])
        borde = "izquierdo" if p.get("giro") == "izquierda" else "derecho" if p.get("giro") == "derecha" else None
        fila = {"pi": p.get("numero"), "radio": n._limpio(radio), "giro": p.get("giro"), "borde": borde,
                "progresiva_pc": n._limpio(pc), "progresiva_pt": n._limpio(pt),
                "datos": {"n": ctx["numero_carriles"], "R": n._limpio(radio), "L": n._limpio(ctx["l_m"]), "V": n._limpio(v)},
                "termino_geometrico": None, "termino_velocidad": None, "sobreancho_sin_factor": None,
                "factor_reduccion": None, "sobreancho_con_factor": None, "reduccion_aplicada": False,
                "piso_0_40": False, "sobreancho": None, "se_aplica": False,
                "manda": None, "motivo": None, "ensanchamiento": None}
        filas.append(fila)
        if borde is None:
            fila["motivo"] = "La curva no tiene giro (izquierda o derecha) en listar_pis: no se sabe cuál es el borde interior."
            avisos.append(f"PI {p.get('numero')}: {fila['motivo']}")
            continue
        try:
            f = sobreancho_formula(ctx["numero_carriles"], radio, ctx["l_m"], v)
        except ValueError as e:
            fila["motivo"] = f"PI {p.get('numero')}: {e}."
            avisos.append(fila["motivo"])
            continue
        factor, sin_factor = factor_reduccion(base, ctx, radio)
        decision = decidir(f["sobreancho"], factor["valor"] if factor else None, pide_reduccion)
        reducido, llega, aplica_reduccion = decision["reducido"], decision["se_aplica"], decision["reduccion_aplicada"]
        sa = decision["sobreancho"] if llega else f["sobreancho"]   # si no se aplica, se informa el de la fórmula
        if factor:
            factor["producto"] = round(reducido["producto"], 4)
        fila.update({"termino_geometrico": round(f["termino_geometrico"], 4), "termino_velocidad": round(f["termino_velocidad"], 4),
                     "sobreancho_sin_factor": round(f["sobreancho"], 4), "factor_reduccion": factor,
                     "sobreancho_con_factor": round(reducido["con_factor"], 4) if reducido else None,
                     "reduccion_aplicada": aplica_reduccion, "piso_0_40": bool(aplica_reduccion and reducido["piso"]),
                     "sobreancho": round(sa, 4),
                     "manda": f"Fórmula {cita_formula}: {FORMULA}" + (
                         f" × factor {n._limpio(factor['valor'])} de la {factor['referencia']} ({CAMPO_REDUCCION}, P5 "
                         "opción F)" + (", con el piso de 0,40 m" if reducido["piso"] else "")
                         if aplica_reduccion else " (Sa entero, sin factor: P5, opción F)")})
        if sin_factor:
            fila["nota_factor"] = sin_factor
        elif factor and not pide_reduccion and llega:
            fila["nota_factor"] = (f"Sin reducción (por defecto, P5 opción F): se aplica Sa entero. Con {CAMPO_REDUCCION} = "
                                   f"true sería {round(reducido['con_factor'], 4)} m.")
        if not llega:
            sa_motivo = round(reducido["producto"], 4) if decision.get("bajo_minimo_reducido") else round(f["sobreancho"], 4)
            reducido_txt = f" reducido (× {n._limpio(factor['valor'])})" if decision.get("bajo_minimo_reducido") else ""
            fila["motivo"] = (f"Sa{reducido_txt} = "
                              f"{sa_motivo} m es menor de 0,40 m: «Se considera apropiado un valor "
                              f"mínimo de 0.40 m de sobreancho para justificar su adopción» ({_cita(base, REGLA_MINIMO)}). "
                              "No se aplica (P7).")
            avisos.append(f"PI {p.get('numero')}: {fila['motivo']}")
            continue
        fila["se_aplica"] = True
        tope = ctx.get("sobreancho_maximo")
        if tope is not None and sa > tope + n.TOLERANCIA:
            avisos.append(f"PI {p.get('numero')}: el sobreancho ({round(sa, 4)} m) pasa del tope del proyecto "
                          f"({n._limpio(tope)} m, sobreancho_maximo): se aplica el tope. La DG-2018 no da tope.")
            sa = float(tope)
            fila["sobreancho"] = round(sa, 4)
            fila["tope_aplicado"] = True
        if ctx.get("l_origen", REF_VEHICULOS) != REF_VEHICULOS:
            fila["nota_l"] = f"L = {n._limpio(ctx['l_m'])} m: {ctx['l_origen']}."
        zona = zona_de_curva(p, ctx, transiciones)
        if transiciones and zona["origen"] == ctx["longitud_transicion_origen"] and not ctx.get("longitud_transicion_usuario"):
            avisos.append(f"PI {p.get('numero')}: esta curva no tiene peralte en el eje: el sobreancho se desarrolla en "
                          f"{n._limpio(ctx['longitud_transicion'])} m (302.09.02).")
        lt = zona["transicion"]
        # 1.25.0 (A4): con un margen de 1 m al extremo del eje (si la transición empieza justo en el inicio, Civil 3D
        # funde el ensanchamiento con la primera región y deja un escalón en el PT)
        cabe = min(lt, zona["inicio"] - inicio - MARGEN_EXTREMO_M, fin - MARGEN_EXTREMO_M - zona["fin"])
        if cabe < lt - n.TOLERANCIA:
            avisos.append(f"PI {p.get('numero')}: el desarrollo de {n._limpio(lt)} m no cabe entre el extremo del eje y la "
                          f"curva con un margen de {n._limpio(MARGEN_EXTREMO_M)} m: se recorta a {n._limpio(max(cabe, 0.0))} m.")
        fila.update({"transicion_m": round(max(cabe, 0.0), 4), "transicion_origen": zona["origen"],
                     "progresiva_pleno_inicial": round(zona["inicio"], 4), "progresiva_pleno_final": round(zona["fin"], 4)})
        zonas.append({"borde": borde, "progresiva_inicial": zona["inicio"], "progresiva_final": zona["fin"], "sobreancho": sa,
                      "longitud_transicion": max(cabe, 0.0), "pis": [p.get("numero")], "fila": fila})

    ensanchamientos = []
    for borde in ("izquierdo", "derecho"):
        propias = sorted((z for z in zonas if z["borde"] == borde), key=lambda z: z["progresiva_inicial"])
        unidas = []
        for z in propias:
            ultima = unidas[-1] if unidas else None
            if ultima and z["progresiva_inicial"] - z["longitud_transicion"] < ultima["progresiva_final"] + ultima["longitud_transicion"] - n.TOLERANCIA:
                avisos.append(f"Las zonas de sobreancho de los PI {', '.join(str(x) for x in ultima['pis'])} y {z['pis'][0]} "
                              f"(borde {borde}) se tocan: se unen en una sola, con el mayor sobreancho, de "
                              f"{n._limpio(ultima['progresiva_inicial'])} a {n._limpio(z['progresiva_final'])}.")
                ultima["progresiva_final"] = max(ultima["progresiva_final"], z["progresiva_final"])
                ultima["sobreancho"] = max(ultima["sobreancho"], z["sobreancho"])
                ultima["longitud_transicion"] = min(ultima["longitud_transicion"], z["longitud_transicion"])
                ultima["pis"] = ultima["pis"] + [z["pis"][0]]
                ultima["filas"].append(z["fila"])
            else:
                unidas.append({**z, "filas": [z["fila"]]})
        for z in unidas:
            e = {"borde": borde, "progresiva_inicial": round(z["progresiva_inicial"], 4),
                 "progresiva_final": round(z["progresiva_final"], 4), "sobreancho": round(z["sobreancho"], 4),
                 "longitud_transicion": round(z["longitud_transicion"], 4)}
            ensanchamientos.append(e)
            for fila in z["filas"]:
                fila["ensanchamiento"] = {**e, "pis": list(z["pis"])}
    return {"curvas": filas, "ensanchamientos": ensanchamientos, "avisos": avisos}


def desplazamiento(args: dict, ctx: dict) -> tuple[float, str, str | None]:
    """(media calzada, de dónde sale, aviso). El 'desplazamiento' del usuario manda."""
    mitad = ctx["ancho_calzada"] / 2.0
    d = args.get("desplazamiento")
    if d is None:
        return mitad, "ancho_calzada / 2", None
    aviso = None
    if abs(float(d) - mitad) > n.TOLERANCIA:
        aviso = (f"'desplazamiento' ({n._limpio(d)} m) no es la mitad de 'ancho_calzada' ({n._limpio(ctx['ancho_calzada'])} "
                 "m): manda el tuyo.")
    return float(d), "usuario", aviso


def pendientes(base: n.BaseNorma) -> list[dict]:
    """Las decisiones pendientes del dueño (P4 a P8) con la referencia citada de la base."""
    return [{**p, "referencia": _cita(base, p["referencia"])} for p in PENDIENTES]


def bloque_propuesta(base: n.BaseNorma, ctx: dict, propuesta: dict, d: float, origen_d: str, lecturas: dict) -> dict:
    return {
        "norma": n.NORMA,
        "seccion": SECCION,
        "referencia": n.texto_referencia(referencia_seccion()),
        "formula": FORMULA,
        "formula_referencia": _cita(base, FORMULA_SA),
        "criterio": CRITERIO,
        "proyecto": {"velocidad_diseno": n._limpio(ctx["velocidad"]), "numero_carriles": ctx["numero_carriles"],
                     "ancho_calzada": n._limpio(ctx["ancho_calzada"]), "vehiculo_diseno": ctx["vehiculo"],
                     "vehiculo_nombre": ctx["vehiculo_nombre"], "l_m": n._limpio(ctx["l_m"]),
                     "referencia_vehiculo": ctx["referencia_vehiculo"], "l_origen": ctx.get("l_origen"),
                     "sobreancho_maximo": ctx.get("sobreancho_maximo"),
                     CAMPO_REDUCCION: bool(ctx.get(CAMPO_REDUCCION)),
                     "vehiculo_desde_trafico": ctx.get("eleccion_vehiculo")},
        "desplazamiento": n._limpio(d),
        "desplazamiento_origen": origen_d,
        "longitud_transicion": n._limpio(ctx["longitud_transicion"]),
        "longitud_transicion_origen": ctx["longitud_transicion_origen"],
        "curvas": propuesta["curvas"],
        "ensanchamientos": propuesta["ensanchamientos"],
        "pendiente_de_decision": pendientes(base),
        "nota_redondeo": NOTA_REDONDEO,
        "nota_xml_criterios": NOTA_XML_CRITERIOS,
        "avisos": list(ctx.get("avisos_vehiculo") or []) + list((ctx.get("eleccion_vehiculo") or {}).get("avisos") or [])
                  + propuesta["avisos"],
        "lecturas": lecturas,
    }


def parametros_guardados(ctx: dict) -> dict:
    """1.25.0 (A4): los datos del proyecto que el plugin guarda en el borde (parametros_norma), para 'actualizar'."""
    return {"velocidad_diseno": ctx["velocidad"], "numero_carriles": ctx["numero_carriles"],
            "ancho_calzada": ctx["ancho_calzada"], "vehiculo_diseno": ctx["vehiculo"],
            "longitud_vehiculo": ctx["l_m"] if str(ctx.get("l_origen") or "").startswith("usuario") else None,
            "l_m": ctx["l_m"], CAMPO_REDUCCION: bool(ctx.get(CAMPO_REDUCCION)),
            "sobreancho_maximo": ctx.get("sobreancho_maximo"),
            "longitud_transicion": ctx["longitud_transicion"] if ctx.get("longitud_transicion_usuario") else None}


def datos_para_actualizar(bordes: dict, proyecto: dict) -> tuple[dict | None, dict | None, str | None]:
    """1.25.0 (A4): de la respuesta de listar_bordes_calzada, (proyecto completado con lo guardado, argumentos del
    plugin guardados: desplazamiento y nombres, error). Lo que el usuario pasa manda sobre lo guardado."""
    lista = [b for b in (bordes or {}).get("bordes") or [] if isinstance(b.get("parametros_creacion"), dict)]
    con_norma = [b for b in lista if isinstance(b["parametros_creacion"].get("norma"), dict)]
    if not con_norma:
        return None, None, ("El eje no tiene bordes creados con la norma desde la 1.25.0 (sin 'parametros_creacion.norma' "
                            "en listar_bordes_calzada): no hay datos que reutilizar. Recréalos con crear_bordes_calzada, "
                            "velocidad_diseno y reemplazar=true. No se llamó a Civil 3D para escribir.")
    g = con_norma[0]["parametros_creacion"]
    norma = dict(g["norma"])
    completo = {k: (proyecto.get(k) if proyecto.get(k) is not None else norma.get(k)) for k in CAMPOS_PROYECTO if k != "actualizar"}
    # 1.26.0: con un tráfico nuevo y sin vehiculo_diseno, el vehículo sale del tráfico, no del guardado
    if proyecto.get("trafico_por_tipo") is not None and proyecto.get("vehiculo_diseno") is None:
        completo["vehiculo_diseno"] = None
        completo["longitud_vehiculo"] = proyecto.get("longitud_vehiculo")
    args = {"desplazamiento": g.get("desplazamiento"), "nombre_izquierdo": g.get("nombre_izquierdo"),
            "nombre_derecho": g.get("nombre_derecho")}
    return completo, {k: v for k, v in args.items() if v is not None}, None


def argumentos_plugin(args: dict, d: float, ensanchamientos: list, ctx: dict | None = None,
                      parametros: list | None = None) -> dict:
    final = dict(args)
    final["desplazamiento"] = d
    final["ensanchamientos"] = json.dumps(ensanchamientos, ensure_ascii=False)
    # 1.25.0 (A4): los datos de la norma van al borde si el plugin los acepta
    if ctx is not None and parametros is not None and any(p.get("name") == "parametros_norma" for p in parametros):
        final["parametros_norma"] = json.dumps(parametros_guardados(ctx), ensure_ascii=False)
    return final
