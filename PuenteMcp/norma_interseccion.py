# -*- coding: utf-8 -*-
"""interseccion con la norma (1.27.0): radios de los acuerdos de esquina, triángulos de visibilidad y pendientes de una
intersección a nivel según la DG-2018 (sección 502).

El puente amplía la herramienta 'interseccion' del plugin con los datos del proyecto (vehiculo_diseno o
trafico_por_tipo, velocidad_diseno, velocidad_secundaria, velocidad_giro, peralte_giro, tipo_acuerdo, control). Con
alguno de ellos, el puente:

1. valida los datos; si falta alguno, responde 'faltan' sin llamar a Civil 3D;
2. pide al plugin la geometría (accion=proponer, solo lectura): las esquinas con su ángulo de giro;
3. elige el radio de cada esquina:
   - giro hasta 15 km/h (sin 'velocidad_giro', o ≤ 15): la Tabla 502.02 por tipo de vehículo (VL, VP o VA, 502.08.01) y
     ángulo de giro (filas de 25, 45, 60, 75, 90, 105, 120, 135, 150 y 180°). La norma no se interpola: a menos de 1° de
     una fila, esa fila; entre dos, la del ángulo mayor (el giro más cerrado, la más exigente; PLAN_1.27), siempre con
     aviso; si su curva de tres centros no cabe, la otra de la fila. El ángulo es el giro real entre los ejes en las
     conexiones (en ejes curvos no es el del cruce: el puente vuelve a elegir con él);
   - con 'velocidad_giro' > 15 km/h: la Tabla 502.04 (radio mínimo con peralte 0 % u 8 %), la fila de esa velocidad o
     la siguiente mayor (la más exigente);
4. con velocidad_diseno: el triángulo de visibilidad de cada esquina (502.03.02: lados = Dp de la Tabla 205.01);
5. con las dos rasantes: la diferencia de pendientes de 502.12 (4 % con PARE, 0,5 % con CEDA EL PASO);
6. avisos: 502.05 (los radios mínimos valen con carriles de deceleración, que la 1.27.0 no crea), 502.07 (curvas de
   enlace si la vía va 30 km/h o más por encima del ramal, con el A de la Tabla 502.05) y el ángulo de cruce;
7. llama al plugin con esos radios ('esquinas'): proponer (otra lectura, con tangentes y conexiones) o crear.

Funciones puras sobre lo que devuelve el plugin y la base de la norma (dg2018.sqlite de memoria-firma, versión 1.4 de la
extracción, con las Tablas 502.02 a 502.07 y las reglas R502.*). Los valores de la norma se leen de la base; en el código
solo quedan, como respaldo si una regla no trae valor_num, los umbrales que cita el texto (15 km/h de 502.05, 30 km/h de
502.07, 4 % y 0,5 % de 502.12) y las dos columnas de peralte de la Tabla 502.04 (0 y 8 %).
"""
import json
import math
import typing

import norma as n
import norma_sobreancho as ns
import trafico

CLASES = ("VL", "VP", "VA")
CAMPOS_PROYECTO = {
    "vehiculo_diseno": (str, "Vehículo tipo del giro (DG-2018, 502.08.01): VL (ligero), VP (camiones y buses rígidos) o "
                             "VA (articulados), o un código de vehículo (B2, T2S1... de la T202.01; C2 y C3 del RNV), que se "
                             "convierte (rígido → VP, articulado → VA). Con él el puente toma los radios de la Tabla 502.02"),
    "trafico_por_tipo": (typing.Union[dict, str], "Opcional, en lugar de vehiculo_diseno: el conteo por tipo de vehículo "
                         "(vehículos/día), como en crear_bordes_calzada; se elige el de mayor L entre los que llegan a "
                         "'umbral_pct' % del IMDA y se convierte a VL, VP o VA"),
    "umbral_pct": (float, "Con 'trafico_por_tipo': % del IMDA para que un tipo cuente (por defecto 1)"),
    "velocidad_diseno": (float, "Velocidad de diseño de la vía principal (km/h): da su Dp (Tabla 205.01) para el triángulo "
                                "de visibilidad (502.03.02) y el aviso de curvas de enlace (502.07)"),
    "velocidad_secundaria": (float, "Velocidad de diseño de la vía secundaria (km/h), para su Dp. Sin ella, la de la principal "
                                    "(con aviso)"),
    "velocidad_giro": (float, "Velocidad de giro en el acuerdo (km/h). Hasta 15 km/h (o sin ella): Tabla 502.02 (502.05). "
                              "Más de 15: Tabla 502.04 (radio mínimo según el peralte del ramal)"),
    "peralte_giro": (float, "Con velocidad_giro > 15: peralte del ramal en %, 0 u 8 (columnas de la Tabla 502.04; por "
                            "defecto 0)"),
    "tipo_acuerdo": (str, "simple o tres_centros. Por defecto, la curva simple si la Tabla 502.02 la da para ese ángulo y "
                          "vehículo; si no, la de tres centros"),
    "solo_esquinas": (typing.Union[list, str], "Opcional: los números de las esquinas (de accion=proponer) a las que se "
                                               "pone radio y que se crean; sin él, todas"),
    "control": (str, "pare o ceda: control de la vía secundaria, para el límite de 502.12 (4 % con PARE, 0,5 % con CEDA "
                     "EL PASO). Sin él se dan los dos límites"),
}
PARAMETROS_NECESARIOS = {"accion", "principal", "secundaria", "esquinas", "dp_principal", "dp_secundaria", "parametros_norma"}
PARAMETROS_OPCIONALES = {}
CAMPOS = CAMPOS_PROYECTO

SECCION = "502"
REF_SIN_CANALIZAR = "T502.02"
REF_CANALIZADA = "T502.04"
REF_CLOTOIDE = "T502.05"
REF_PARADA = "T205.01"
REGLA_TRIANGULO = "R502.03.02-1"
REGLA_RADIOS_MINIMOS = "R502.05-1"
REGLA_ENLACE = "R502.07-1"
REGLA_PARE = "R502.12-1"
REGLA_CEDA = "R502.12-2"
REFERENCIAS_USADAS = (REF_SIN_CANALIZAR, REF_CANALIZADA, REF_CLOTOIDE, REF_PARADA, REGLA_TRIANGULO, REGLA_RADIOS_MINIMOS,
                      REGLA_ENLACE, REGLA_PARE, REGLA_CEDA)
TABLAS = ("radios_interseccion_sin_canalizar", "radios_interseccion_canalizada", "clotoide_interseccion",
          "visibilidad_parada", "vehiculos_diseno")
TOLERANCIA_ANGULO = 1.0   # ° : un ángulo a menos de esto de una fila usa esa fila (precisión de dibujo; a confirmar por el dueño)

DESCRIPCION = (
    "\n\nCON LA NORMA DG-2018 (puente, desde 1.27.0): con 'vehiculo_diseno' (VL, VP o VA, o un código de la T202.01) o "
    "'trafico_por_tipo', y 'velocidad_diseno' (y 'velocidad_secundaria'), el puente lee la geometría con accion=proponer, "
    "elige el radio de cada esquina de la Tabla 502.02 por vehículo y ángulo de giro (si el ángulo no es de la tabla, la "
    "fila vecina más holgada: no interpola; con 'velocidad_giro' > 15 km/h, la Tabla 502.04), da el triángulo de "
    "visibilidad con la Dp de la Tabla 205.01 (502.03.02) y, con las dos rasantes y 'control' (pare o ceda), la "
    "comprobación de 502.12; después llama al plugin con esos radios: proponer devuelve la propuesta y crear crea los "
    "acuerdos (simula primero). No pases 'radio' ni 'esquinas' con la norma. Si falta un dato responde 'faltan' sin llamar "
    "a Civil 3D: pregúntalo, no lo supongas. La respuesta lleva 'propuesta_norma' con la fila de la tabla de cada esquina, "
    "por qué se eligió y los avisos (carriles de deceleración de 502.05, curvas de enlace de 502.07): díselos al usuario. "
    "Necesita MEMORIA_FIRMA_DIR."
)


# ---------------------------------------------------------------------------------------------- llamada
def campos_que_chocan(parametros: list) -> list:
    return sorted({p.get("name") for p in parametros} & set(CAMPOS_PROYECTO))


def se_puede_ampliar(parametros: list) -> bool:
    nombres = {p.get("name") for p in parametros}
    return PARAMETROS_NECESARIOS <= nombres and not campos_que_chocan(parametros)


def es_con_norma(datos: dict) -> bool:
    """Con la norma si trae cualquiera de los datos del proyecto y la acción no es 'listar' (sin vehículo, 'faltan' lo
    pide: las velocidades solas no eligen radios)."""
    if n.normalizar(datos.get("accion")) == "listar":
        return False
    return any(datos.get(c) is not None for c in CAMPOS_PROYECTO)


def separar(datos: dict) -> tuple[dict, dict]:
    plugin = {k: v for k, v in datos.items() if k not in CAMPOS_PROYECTO}
    proyecto = {k: datos.get(k) for k in CAMPOS_PROYECTO}
    return plugin, proyecto


def respuesta_faltan(faltan: list) -> dict:
    return {"ok": False,
            "error": "Faltan datos del proyecto para la intersección de la DG-2018: " + ", ".join(f["dato"] for f in faltan)
                     + ". Pregúntalos al usuario con los valores válidos; no los supongas. No se llamó a Civil 3D.",
            "faltan": faltan}


def comprobar_tablas(base: n.BaseNorma):
    existentes = {r["name"] for r in base.filas("SELECT name FROM sqlite_master WHERE type IN ('table', 'view')")}
    faltan = [t for t in TABLAS if t not in existentes]
    if faltan:
        raise n.ErrorNorma(f"La base de la norma {base.ruta} no tiene todavía las tablas de intersecciones: "
                           f"{', '.join(faltan)}. Actualiza memoria-firma (git pull): las añadió la versión 1.4 de la "
                           "extracción. No se llamó a Civil 3D.")


def _cita(base: n.BaseNorma, ident: str) -> str:
    return n.texto_referencia(base.referencia(ident))


def _umbral(base: n.BaseNorma, regla: str, por_defecto: float) -> float:
    f = base.fila("SELECT valor_num FROM reglas WHERE id = ?", regla)
    return float(f["valor_num"]) if f and f.get("valor_num") is not None else por_defecto


# ---------------------------------------------------------------------------------------------- vehículo
def clase_de(vehiculo: dict) -> str:
    """VL, VP o VA (502.08.01): el VL es el ligero; un vehículo con más de una separación de ejes es articulado (VA); el
    resto, camiones y buses rígidos (VP)."""
    codigo = n.normalizar(vehiculo.get("codigo"))
    if codigo == "vl":
        return "VL"
    seps = ns.separaciones(vehiculo)
    nsep = vehiculo.get("n_separaciones")
    if (nsep is not None and nsep > 1) or (seps and len(seps) > 1):
        return "VA"
    return "VP"


def resolver(base: n.BaseNorma, proyecto: dict) -> tuple[dict | None, list]:
    """Comprueba los datos. Devuelve (contexto, faltan)."""
    faltan = []
    lista = ns.vehiculos(base) + [dict(v) for v in trafico.VEHICULOS_RNV] + [dict(v) for v in trafico.VEHICULOS_GREEN_BOOK]
    codigos = list(CLASES) + [v["codigo"] for v in lista if v["codigo"] != "VL"]
    texto = proyecto.get("vehiculo_diseno")
    clase, origen, eleccion, vehiculo = None, None, None, None
    if not n._vacio(texto) and str(texto).strip().upper() in CLASES:
        clase, origen = str(texto).strip().upper(), "vehiculo_diseno (clase de la 502.08.01)"
    elif not n._vacio(texto):
        vehiculo = ns._elegir_vehiculo(lista, texto)
        if vehiculo is None:
            faltan.append(n._falta("vehiculo_diseno", f"'{texto}' no es VL, VP, VA ni un vehículo de la T202.01.", codigos))
        else:
            clase, origen = clase_de(vehiculo), f"vehiculo_diseno {vehiculo['codigo']} → {clase_de(vehiculo)} (502.08.01)"
    if proyecto.get("trafico_por_tipo") is not None:
        umbral = ns._numero(proyecto.get("umbral_pct")) if proyecto.get("umbral_pct") is not None else trafico.UMBRAL_PCT_POR_DEFECTO
        conteo, error = trafico.leer_trafico(proyecto.get("trafico_por_tipo"))
        if umbral is None or umbral <= 0 or umbral > 100:
            faltan.append(n._falta("umbral_pct", "% del IMDA para que un tipo cuente (> 0 y ≤ 100; por defecto 1)."))
        elif error:
            faltan.append(n._falta("trafico_por_tipo", error))
        else:
            elegido, eleccion = trafico.elegir(conteo, umbral, lista, ns.l_de, {})
            if clase is None:
                if elegido is None:
                    faltan.append(n._falta("vehiculo_diseno", "El tráfico no da un vehículo: " + eleccion["motivo"]
                                           + " Da 'vehiculo_diseno' (VL, VP o VA).", list(CLASES)))
                else:
                    vehiculo, clase = elegido, clase_de(elegido)
                    origen = f"trafico_por_tipo: {elegido['codigo']} → {clase} (502.08.01)"
                    eleccion["usado"] = True
            else:
                eleccion["usado"] = False
                if elegido is not None and clase_de(elegido) != clase:
                    eleccion.setdefault("avisos", []).append(
                        f"Manda el vehiculo_diseno que diste ({clase}); con el tráfico habría salido {elegido['codigo']} "
                        f"({clase_de(elegido)}).")
    if clase is None and not faltan:
        faltan.append(n._falta("vehiculo_diseno", "Vehículo tipo del giro (502.08.01): VL, VP o VA, o un código de la "
                                                  "T202.01; o 'trafico_por_tipo'.", codigos))
    v = ns._numero(proyecto.get("velocidad_diseno"))
    if proyecto.get("velocidad_diseno") is not None and (v is None or v <= 0):
        faltan.append(n._falta("velocidad_diseno", "Velocidad de diseño de la principal en km/h (> 0)."))
    vs = ns._numero(proyecto.get("velocidad_secundaria"))
    if proyecto.get("velocidad_secundaria") is not None and (vs is None or vs <= 0):
        faltan.append(n._falta("velocidad_secundaria", "Velocidad de diseño de la secundaria en km/h (> 0)."))
    vg = ns._numero(proyecto.get("velocidad_giro"))
    if proyecto.get("velocidad_giro") is not None and (vg is None or vg <= 0):
        faltan.append(n._falta("velocidad_giro", "Velocidad de giro en el acuerdo en km/h (> 0)."))
    pg = ns._numero(proyecto.get("peralte_giro")) if proyecto.get("peralte_giro") is not None else 0.0
    if pg not in (0.0, 8.0):
        faltan.append(n._falta("peralte_giro", "Peralte del ramal en %: 0 u 8 (las dos columnas de la Tabla 502.04).", [0, 8]))
    tipo = n.normalizar(proyecto.get("tipo_acuerdo")).replace(" ", "_") if proyecto.get("tipo_acuerdo") is not None else None
    if tipo is not None and tipo not in ("simple", "tres_centros"):
        faltan.append(n._falta("tipo_acuerdo", "simple o tres_centros.", ["simple", "tres_centros"]))
    control = n.normalizar(proyecto.get("control")) if proyecto.get("control") is not None else None
    if control is not None:
        control = {"pare": "pare", "stop": "pare", "ceda": "ceda", "ceda el paso": "ceda"}.get(control)
        if control is None:
            faltan.append(n._falta("control", "Control de la secundaria: pare o ceda.", ["pare", "ceda"]))
    solo = proyecto.get("solo_esquinas")
    solo_esquinas = None
    if solo is not None:
        try:
            lista_solo = json.loads(solo) if isinstance(solo, str) else solo
            solo_esquinas = sorted({int(x) for x in lista_solo}) if isinstance(lista_solo, list) and lista_solo else None
        except (ValueError, TypeError):
            solo_esquinas = None
        if solo_esquinas is None:
            faltan.append(n._falta("solo_esquinas", "Lista de números de esquina de accion=proponer, por ejemplo [1, 3]."))
    if faltan:
        return None, faltan
    avisos = []
    if v is not None and vs is None:
        vs = v
        avisos.append("Sin 'velocidad_secundaria' se usa la velocidad de la principal para la Dp de la secundaria.")
    return {"clase": clase, "clase_origen": origen, "vehiculo": vehiculo["codigo"] if vehiculo else None,
            "eleccion_vehiculo": eleccion, "velocidad": v, "velocidad_secundaria": vs, "velocidad_giro": vg,
            "peralte_giro": pg, "tipo": tipo, "control": control, "solo_esquinas": solo_esquinas, "avisos": avisos}, []


def faltan_esquinas(ctx: dict, geometria: dict) -> list:
    """'faltan' si 'solo_esquinas' pide una esquina que la intersección no tiene."""
    if not ctx.get("solo_esquinas"):
        return []
    hay = [e["esquina"] for e in geometria.get("esquinas") or []]
    malas = [k for k in ctx["solo_esquinas"] if k not in hay]
    return [n._falta("solo_esquinas", f"La intersección no tiene la(s) esquina(s) {malas}: tiene {hay}.", hay)] if malas else []


# ---------------------------------------------------------------------------------------------- geometría de un acuerdo
def tangente(radios: dict, angulo_giro: float) -> float | None:
    """Tangente del acuerdo al ángulo real (la misma fórmula que ArbaMcp.Nucleo.Interseccion): simple, R tan(Δ/2); tres
    centros simétrica, (R2 + p) tan(Δ/2) + (R1 − R2) sen α con (R1 − R2)(1 − cos α) = p. None si los tres centros no caben
    (2α ≥ Δ) o el desplazamiento no cabe."""
    d = math.radians(angulo_giro)
    if radios.get("radio") is not None:
        return radios["radio"] * math.tan(d / 2)
    r1, r2, p = radios["radio_extremo"], radios["radio_central"], radios["desplazamiento"]
    if r1 <= r2:          # auditoría 1.27.0, M7: sin dividir entre cero
        return None
    c = 1 - p / (r1 - r2)
    if c < -1:
        return None
    a = math.acos(c)
    if 2 * a >= d:
        return None
    return (r2 + p) * math.tan(d / 2) + (r1 - r2) * math.sin(a)


def _tipo_de_fila(fila: dict, cual: str) -> dict | None:
    """Los radios de una fila de la T502.02 de un tipo ('simple' o 'tres_centros'), o None si la fila no lo da."""
    if cual == "simple":
        return {"radio": fila["radio_circular_m"]} if fila.get("radio_circular_m") is not None else None
    return ({"radio_extremo": fila["radio_extremo_m"], "radio_central": fila["radio_central_m"],
             "desplazamiento": fila["desplazamiento_m"]} if fila.get("radio_extremo_m") is not None else None)


def _radios_de_fila(fila: dict, tipo: str | None) -> tuple[dict | None, str | None]:
    """(radios, aviso) de una fila de la T502.02 con el tipo pedido; si la fila no da ese tipo, el otro con aviso."""
    simple, tres = _tipo_de_fila(fila, "simple"), _tipo_de_fila(fila, "tres_centros")
    if tipo == "tres_centros":
        return (tres, None) if tres else (simple, f"La fila de {n._limpio(fila['angulo_giro_grados'])}° no da tres centros: se usa la curva simple.")
    if tipo == "simple" and simple is None:
        return tres, f"La fila de {n._limpio(fila['angulo_giro_grados'])}° no da curva simple: se usa la de tres centros."
    return (simple or tres), None


def _texto_radios(r: dict) -> str:
    if r.get("radio") is not None:
        return f"R {n._limpio(r['radio'])} m"
    return f"{n._limpio(r['radio_extremo'])}-{n._limpio(r['radio_central'])}-{n._limpio(r['radio_extremo'])} m con {n._limpio(r['desplazamiento'])} m"


def _probar(f: dict, tipo: str | None, angulo: float) -> dict:
    """Radios de una fila con el tipo pedido y su tangente al ángulo real (None si los tres centros no caben)."""
    r, aviso = _radios_de_fila(f, tipo)
    t = tangente(r, angulo) if r else None
    return {"angulo_tabla": f["angulo_giro_grados"], "radios": r, "tangente": None if t is None else round(t, 3),
            "cabe": t is not None, "aviso": aviso}


def radios_sin_canalizar(filas: list[dict], clase: str, angulo: float, tipo: str | None) -> dict:
    """Radios de la T502.02 para una esquina, sin interpolar (auditoría 1.27.0, I2). Un ángulo a menos de
    TOLERANCIA_ANGULO de una fila usa esa fila; si cae entre dos, la del ángulo MAYOR (el giro más cerrado: la más
    exigente de las dos vecinas, PLAN_1.27, 502.05), siempre con aviso. Si su curva no cabe en el giro real (tres centros
    con 2α ≥ Δ), el otro tipo de la misma fila y, si tampoco, la fila de ángulo menor."""
    propias = sorted([f for f in filas if f["vehiculo_tipo"] == clase], key=lambda f: f["angulo_giro_grados"])
    avisos = []
    cercana = min(propias, key=lambda f: abs(f["angulo_giro_grados"] - angulo))
    if abs(cercana["angulo_giro_grados"] - angulo) <= TOLERANCIA_ANGULO:
        orden, criterio = [cercana], "fila del ángulo"
    elif angulo < propias[0]["angulo_giro_grados"]:
        orden, criterio = [propias[0]], "ángulo menor que la primera fila"
        avisos.append(f"El giro de {round(angulo, 2)}° es menor que el primero de la {REF_SIN_CANALIZAR} "
                      f"({n._limpio(propias[0]['angulo_giro_grados'])}°): se usa esa fila.")
    elif angulo > propias[-1]["angulo_giro_grados"]:
        orden, criterio = [propias[-1]], "ángulo mayor que la última fila"
    else:
        alta = min((f for f in propias if f["angulo_giro_grados"] > angulo), key=lambda f: f["angulo_giro_grados"])
        baja = max((f for f in propias if f["angulo_giro_grados"] < angulo), key=lambda f: f["angulo_giro_grados"])
        orden, criterio = [alta, baja], "entre dos filas: la del ángulo mayor, la más exigente (sin interpolar)"
        avisos.append(f"El giro de {round(angulo, 2)}° no está en la {REF_SIN_CANALIZAR} (filas de "
                      f"{', '.join(str(n._limpio(f['angulo_giro_grados'])) for f in propias)}°): se usa la fila de "
                      f"{n._limpio(alta['angulo_giro_grados'])}°, la más exigente de las dos vecinas (la norma no se "
                      f"interpola). Criterio a confirmar por el dueño.")
    probadas = []
    for f in orden:
        p = _probar(f, tipo, angulo)
        probadas.append(p)
        if not p["cabe"]:
            otro = "simple" if (p["radios"] or {}).get("radio") is None else "tres_centros"
            r = _tipo_de_fila(f, otro)
            t = tangente(r, angulo) if r else None
            if t is not None:
                p = {"angulo_tabla": f["angulo_giro_grados"], "radios": r, "tangente": round(t, 3), "cabe": True,
                     "aviso": f"Con el giro de {round(angulo, 2)}° la curva de la fila de {n._limpio(f['angulo_giro_grados'])}° "
                              "no cabe (tres centros con 2α ≥ Δ): se usa la otra que da la tabla en esa fila."}
                probadas.append(p)
        if p["cabe"]:
            if p.get("aviso"):
                avisos.append(p["aviso"])
            if f is not orden[0]:
                avisos.append(f"En la fila de {n._limpio(orden[0]['angulo_giro_grados'])}° no cabe ninguna curva: se usa "
                              f"la de {n._limpio(f['angulo_giro_grados'])}°.")
            return {"radios": p["radios"], "angulo_tabla": p["angulo_tabla"], "tangente": p["tangente"],
                    "probadas": probadas, "criterio": criterio, "avisos": avisos}
    return {"radios": None, "probadas": probadas, "criterio": criterio,
            "avisos": avisos + [f"Ninguna curva de la {REF_SIN_CANALIZAR} cabe en un giro de {round(angulo, 2)}°: da "
                                "'esquinas' con tus radios (sin la norma)."]}


def radio_canalizado(filas: list[dict], velocidad_giro: float, peralte: float) -> dict:
    """Radio mínimo de la T502.04 para la velocidad de giro (la fila de esa velocidad o la siguiente mayor) y el peralte."""
    ordenadas = sorted(filas, key=lambda f: f["velocidad_kmh"])
    fila = next((f for f in ordenadas if f["velocidad_kmh"] >= velocidad_giro - 1e-9), None)
    avisos = []
    if fila is None:
        fila = ordenadas[-1]
        avisos.append(f"La velocidad de giro {n._limpio(velocidad_giro)} km/h pasa de la última fila de la {REF_CANALIZADA} "
                      f"({fila['velocidad_kmh']} km/h): se usa esa fila; un ramal más rápido es un enlace, no una intersección.")
    elif fila["velocidad_kmh"] != velocidad_giro:
        avisos.append(f"La {REF_CANALIZADA} no tiene {n._limpio(velocidad_giro)} km/h: se usa la fila de "
                      f"{fila['velocidad_kmh']} km/h (la siguiente, más exigente; sin interpolar).")
    columna = "radio_min_p8_m" if peralte == 8.0 else "radio_min_p0_m"
    r = fila.get(columna)
    if r is None:
        r = fila.get("radio_min_p0_m")
        avisos.append(f"La {REF_CANALIZADA} no da radio con peralte 8 % a {fila['velocidad_kmh']} km/h"
                      + (f" ({fila['nota']})" if fila.get("nota") else "") + ": se usa el de peralte 0 %.")
    return {"radios": {"radio": r}, "fila_velocidad": fila["velocidad_kmh"], "f_max": fila.get("f_max"),
            "peralte_pct": peralte, "avisos": avisos}


# ---------------------------------------------------------------------------------------------- propuesta
def dp(base: n.BaseNorma, v: float | None) -> tuple[float | None, str | None]:
    """Dp redondeada de la T205.01 en terreno llano (la fila de V o la siguiente mayor, sin interpolar)."""
    if v is None:
        return None, None
    filas = sorted(base.filas("SELECT velocidad_kmh, dp_redondeada_m FROM visibilidad_parada WHERE ref = ?", REF_PARADA),
                   key=lambda f: f["velocidad_kmh"])
    fila = next((f for f in filas if f["velocidad_kmh"] >= v - 1e-9), None)
    if fila is None:
        return None, f"La {REF_PARADA} de la base no llega a {n._limpio(v)} km/h: no se da el triángulo de visibilidad."
    aviso = None if fila["velocidad_kmh"] == v else (f"La {REF_PARADA} no tiene {n._limpio(v)} km/h: se usa la Dp de "
                                                     f"{fila['velocidad_kmh']} km/h (la siguiente, sin interpolar).")
    return float(fila["dp_redondeada_m"]), aviso


def proponer(base: n.BaseNorma, ctx: dict, geometria: dict) -> dict:
    """Radios por esquina, comprobación de 502.12 y avisos, sobre la respuesta de interseccion accion=proponer."""
    avisos = list(ctx["avisos"])
    v15 = _umbral(base, REGLA_RADIOS_MINIMOS, 15.0)
    canalizada = ctx["velocidad_giro"] is not None and ctx["velocidad_giro"] > v15
    filas_02 = base.filas("SELECT * FROM radios_interseccion_sin_canalizar ORDER BY orden")
    filas_04 = base.filas("SELECT * FROM radios_interseccion_canalizada ORDER BY orden")
    esquinas, para_plugin = [], []
    for e in geometria.get("esquinas") or []:
        if ctx.get("solo_esquinas") and e["esquina"] not in ctx["solo_esquinas"]:
            continue
        # auditoría 1.27.0, C1: con radios, el plugin da el giro real entre los ejes en las conexiones (en ejes curvos no
        # es el del cruce) y la fila se elige con él
        ang_cruce = float(e["angulo_giro"])
        ang = float(e["angulo_giro_real"]) if e.get("angulo_giro_real") is not None else ang_cruce
        if abs(ang - ang_cruce) > 0.5:
            avisos.append(f"Esquina {e['esquina']}: el giro real entre los ejes en las conexiones es de {n._limpio(round(ang, 2))}° "
                          f"(en el cruce, {n._limpio(round(ang_cruce, 2))}°; ejes curvos): la fila se elige con el giro real.")
        if canalizada:
            sel = radio_canalizado(filas_04, ctx["velocidad_giro"], ctx["peralte_giro"])
            sel["tangente"] = round(tangente(sel["radios"], ang), 3)
            ref = REF_CANALIZADA
        else:
            sel = radios_sin_canalizar(filas_02, ctx["clase"], ang, ctx["tipo"])
            ref = REF_SIN_CANALIZAR
        fila = {"esquina": e["esquina"], "etiqueta": e.get("etiqueta"), "angulo_giro": ang, "angulo_giro_cruce": ang_cruce,
                "tabla": ref, **sel}
        if sel["radios"] is not None:
            fila["texto"] = _texto_radios(sel["radios"])
            para_plugin.append({"esquina": e["esquina"], **sel["radios"]})
        esquinas.append(fila)
    if not canalizada:
        avisos.append(f"Los radios de la {REF_SIN_CANALIZAR} son mínimos para girar a {n._limpio(v15)} km/h como máximo, "
                      "medidos al borde interior del pavimento, y valen «siempre que se consideren carriles de "
                      f"deceleración» ({_cita(base, REGLA_RADIOS_MINIMOS)}). La 1.27.0 no crea esos carriles (fase 2, 1.28.0).")
    # 502.07: curvas de enlace
    if canalizada:
        avisos.append(f"La {REF_CANALIZADA} es de intersecciones canalizadas (con isla y ancho de ramal, 502.06): la 1.27.0 "
                      "crea el acuerdo con ese radio pero no la isla ni el ancho de ramal (fase 2, 1.28.0).")
    # 502.07: curvas de enlace si una de las vías va 30 km/h o más por encima del giro (auditoría 1.27.0, I10)
    v_ramal = ctx["velocidad_giro"] if ctx["velocidad_giro"] is not None else v15
    dif = _umbral(base, REGLA_ENLACE, 30.0)
    enlace = None
    vias = [(nombre, v) for nombre, v in (("principal", ctx["velocidad"]), ("secundaria", ctx["velocidad_secundaria"]))
            if v is not None and v - v_ramal >= dif - 1e-9]
    if vias:
        filas_a = sorted(base.filas("SELECT velocidad_kmh, radio_minimo_m, a_adoptado_m FROM clotoide_interseccion"),
                         key=lambda f: f["velocidad_kmh"])
        # la fila de la velocidad del ramal o la siguiente (más exigente); por encima de la última, la última
        fa = next((f for f in filas_a if f["velocidad_kmh"] >= v_ramal - 1e-9), filas_a[-1] if filas_a else None)
        nota = ""
        if fa is not None and fa["velocidad_kmh"] != v_ramal:
            nota = (f" (la {REF_CLOTOIDE} no tiene {n._limpio(v_ramal)} km/h: fila de {fa['velocidad_kmh']} km/h, "
                    + ("la primera" if fa is filas_a[0] else "la última" if v_ramal > fa["velocidad_kmh"] else "la siguiente") + ")")
        mayor = max(v for _, v in vias)
        enlace = {"vias": [x for x, _ in vias], "diferencia_kmh": mayor - v_ramal,
                  "a_clotoide_m": fa["a_adoptado_m"] if fa else None, "fila_velocidad": fa["velocidad_kmh"] if fa else None}
        avisos.append(f"La {' y la '.join(x for x, _ in vias)} va{'n' if len(vias) > 1 else ''} {n._limpio(dif)} km/h o más "
                      f"por encima del giro ({n._limpio(v_ramal)} km/h): conviene intercalar curvas de enlace "
                      f"({_cita(base, REGLA_ENLACE)}), de preferencia clotoides con A ≥ "
                      f"{n._limpio(fa['a_adoptado_m']) if fa else '?'} m ({REF_CLOTOIDE}){nota}. La 1.27.0 crea acuerdos "
                      "circulares o de tres centros, sin clotoides.")
    # 502.12
    lim_pare, lim_ceda = _umbral(base, REGLA_PARE, 4.0), _umbral(base, REGLA_CEDA, 0.5)
    p502 = []
    for f in geometria.get("pendientes_502_12") or []:
        d = float(f["diferencia_pct"])
        fila = {**f, "limite_pare_pct": lim_pare, "limite_ceda_pct": lim_ceda}
        if f.get("comprobado") is False:      # auditoría 1.27.0, C2: con peralte en la principal no hay veredicto
            fila["resultado"] = "No comprobado (peralte en la principal)"
            fila["referencia"] = _cita(base, REGLA_PARE) + "; " + _cita(base, REGLA_CEDA)
            p502.append(fila)
            continue
        if ctx["control"] is not None:
            lim = lim_pare if ctx["control"] == "pare" else lim_ceda
            fila["control"] = ctx["control"]
            fila["resultado"] = "Cumple" if d <= lim + 1e-9 else "No cumple"
            fila["referencia"] = _cita(base, REGLA_PARE if ctx["control"] == "pare" else REGLA_CEDA)
        else:
            fila["resultado"] = ("Cumple con PARE y con CEDA" if d <= lim_ceda + 1e-9 else
                                 "Cumple solo con PARE" if d <= lim_pare + 1e-9 else "No cumple")
            fila["referencia"] = _cita(base, REGLA_PARE) + "; " + _cita(base, REGLA_CEDA)
        p502.append(fila)
        if fila["resultado"].startswith("No cumple"):
            avisos.append(f"502.12: en la rama {f.get('rama')} de la secundaria la pendiente difiere {n._limpio(d)} % de la "
                          "del carril prolongado de la principal: corrige la rasante de la secundaria cerca del cruce.")
    return {"esquinas": esquinas, "para_plugin": para_plugin, "curvas_de_enlace": enlace, "pendientes_502_12": p502,
            "avisos": avisos, "canalizada": canalizada}


def parametros_guardados(ctx: dict, propuesta: dict) -> dict:
    """Lo que se guarda en la descripción de cada acuerdo (parametros_norma)."""
    return {"norma": "DG-2018", "seccion": SECCION, "clase": ctx["clase"], "vehiculo": ctx["vehiculo"],
            "velocidad_giro": ctx["velocidad_giro"], "peralte_giro": ctx["peralte_giro"] if propuesta["canalizada"] else None,
            "tabla": REF_CANALIZADA if propuesta["canalizada"] else REF_SIN_CANALIZAR}


def bloque_propuesta(base: n.BaseNorma, ctx: dict, propuesta: dict, dps: dict, lecturas: dict) -> dict:
    return {
        "norma": "DG-2018", "seccion": SECCION,
        "base": {"ruta": base.ruta, **{k: v for k, v in base.metadatos().items() if k in ("script_version", "fecha")}},
        "proyecto": {"clase_vehiculo": ctx["clase"], "origen": ctx["clase_origen"], "vehiculo": ctx["vehiculo"],
                     "vehiculo_desde_trafico": ctx["eleccion_vehiculo"], "velocidad_diseno": ctx["velocidad"],
                     "velocidad_secundaria": ctx["velocidad_secundaria"], "velocidad_giro": ctx["velocidad_giro"],
                     "control": ctx["control"]},
        "dp": dps,
        "esquinas": propuesta["esquinas"],
        "curvas_de_enlace": propuesta["curvas_de_enlace"],
        "pendientes_502_12": propuesta["pendientes_502_12"],
        "avisos": propuesta["avisos"],
        "referencias": {r: _cita(base, r) for r in REFERENCIAS_USADAS},
        "criterio": ("Tabla 502.02 por vehículo tipo (502.08.01) y ángulo de giro, sin interpolar: con un ángulo entre dos "
                     "filas, la vecina de mayor tangente al ángulo real (la más holgada) que cabe; con velocidad de giro de "
                     "más de 15 km/h, la Tabla 502.04 (fila de esa velocidad o la siguiente). Triángulo de visibilidad con la "
                     "Dp de la Tabla 205.01 en llano (502.03.02). Criterio de la orquestadora, no de la norma: la elección "
                     "entre filas vecinas; a confirmar por el dueño."),
        "lecturas": lecturas,
    }


def argumentos_plugin(args: dict, propuesta: dict, dps: dict, ctx: dict) -> dict:
    final = dict(args)
    final["esquinas"] = json.dumps(propuesta["para_plugin"], ensure_ascii=False)
    final["parametros_norma"] = json.dumps(parametros_guardados(ctx, propuesta), ensure_ascii=False)
    final.pop("radio", None)
    if dps.get("principal") is not None:
        final["dp_principal"] = dps["principal"]
    if dps.get("secundaria") is not None:
        final["dp_secundaria"] = dps["secundaria"]
    return final
