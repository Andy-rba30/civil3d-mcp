# -*- coding: utf-8 -*-
"""1.28.0: la herramienta optimizar_geometria del puente (solo lee el dibujo; no escribe nada).

Modo 'rasante': lee el eje (listar_pis) y el terreno a lo largo de él (cota_superficie con 'alineamiento') y devuelve la
rasante que mueve menos tierra con la norma (optimizacion_rasante), lista para crear_rasante.
Modo 'planta': lee la extensión de la superficie (unidades), la malla del terreno (cota_superficie con 'malla') y, si la
guía es un eje del dibujo, su recorrido; busca los PI (optimizacion_planta), lee el terreno exacto de cada candidato
(cota_superficie con 'puntos'), le optimiza la rasante y devuelve los vértices y los radios para
crear_alineamiento_desde_polilinea, y los PVI para crear_rasante.

'ejecutar(herramienta, args, timeout_s)' es main._ejecutar: devuelve {"resultado": ...} o {"error": ...}.
"""
import json
import math
import time

import anyio

import norma as n
import optimizacion as o
import optimizacion_planta as op_planta
import optimizacion_rasante as op_rasante

CLAVE_ID_LOG = "id_log"
TIMEOUT_LECTURA = 30
TIMEOUT_LARGO = 300
PASO_POR_DEFECTO = 20.0
CAMPOS_NORMA = ("velocidad_diseno", "clasificacion", "orografia", "ubicacion", "peralte_maximo", "pavimentada",
                "altitud_msnm", "cotas_msnm")


def _faltan(faltan: list) -> dict:
    return {"ok": False, "error": "Faltan datos del proyecto: " + ", ".join(f["dato"] for f in faltan) + ". Pregúntalos al "
            "usuario con los valores válidos; no los supongas. No se leyó el dibujo.", "faltan": faltan}


def _resolver(base, tipos: tuple, datos: dict) -> tuple[dict, list]:
    ctxs, faltan = {}, []
    for tipo in tipos:
        ctx, f = n.resolver_proyecto(base, tipo, datos)
        ctxs[tipo] = ctx
        for x in f:
            if x["dato"] not in [y["dato"] for y in faltan]:
                faltan.append(x)
    return ctxs, faltan


def _alternativa(a: dict, extra: dict | None = None) -> dict:
    """Lo que se devuelve de una alternativa: sin las filas (van en la tabla markdown)."""
    salida = {k: v for k, v in a.items() if k not in ("filas", "filas_planta")}
    filas = list(a.get("filas_planta") or []) + list(a.get("filas") or [])
    salida["tabla_norma"] = n.tabla_markdown(filas)
    if extra:
        salida.update(extra)
    return salida


def _limites_publicos(lim: dict) -> dict:
    return {"pendiente_max_pct": n._limpio(lim["pendiente_max"] * 100), "pendiente_excepcional_pct":
            n._limpio(lim["pendiente_exc"] * 100), "pendiente_referencia": lim["pendiente_ref"],
            "k_convexa": round(lim["k_convexa"], 2), "k_concava": round(lim["k_concava"], 2),
            "k_referencias": [lim.get("k_convexa_ref"), lim.get("k_concava_ref")],
            "distancia_parada_m": lim.get("distancia_parada_convexa"),
            "adelantamiento": ({k: v for k, v in lim["adelantamiento"].items() if k not in ("pct_ref", "longitud_max_sin")} |
                               {"pct_ref": n.texto_referencia(lim["adelantamiento"]["pct_ref"]),
                                "longitud_max_sin_m": (lim["adelantamiento"].get("longitud_max_sin") or {}).get("longitud_m")})
            if lim.get("adelantamiento") else None}


async def ejecutar_herramienta(ejecutar, datos: dict) -> dict:
    inicio = time.perf_counter()
    pedido = datos.get("pedido")
    lecturas = {}

    def leer(args):
        return {**args, "pedido": pedido} if pedido else args

    async def llamar(herramienta, args, timeout):
        r = await ejecutar(herramienta, leer(args), timeout)
        if "error" in r:
            raise o.ErrorOptimizacion(f"{herramienta}: {r['error']}")
        lecturas.setdefault(herramienta, []).append(r.get(CLAVE_ID_LOG))
        return r["resultado"]

    modo = n.normalizar(datos.get("modo"))
    if modo not in ("rasante", "planta"):
        return {"ok": False, "error": "'modo' debe ser 'rasante' (optimiza la rasante de un eje que ya existe) o 'planta' "
                                      "(propone el eje desde puntos de paso o desde una ruta tuya, y su rasante)."}
    if n._vacio(datos.get("superficie")):
        return {"ok": False, "error": "Falta 'superficie': la del terreno. Usa listar_superficies."}
    try:
        base = n.BaseNorma(n.localizar_base())
    except n.ErrorNorma as e:
        return {"ok": False, "error": str(e)}
    try:
        normas = {k: datos.get(k) for k in CAMPOS_NORMA}
        ctxs, faltan = _resolver(base, ("rasante",) if modo == "rasante" else ("alineamiento", "rasante"), normas)
        if faltan:
            return _faltan(faltan)
        op, supuestos = o.opciones(datos)
        paso = o.numero(datos.get("paso"), "paso", 1.0) or PASO_POR_DEFECTO
        pend_usuario = o.numero(datos.get("pendiente_maxima"), "pendiente_maxima", 0.0, 30.0, permitir_cero=False)
        if modo == "rasante":
            salida = await _rasante(base, ctxs["rasante"], datos, op, paso, pend_usuario, llamar)
        else:
            salida = await _planta(base, ctxs, datos, op, paso, pend_usuario, llamar)
        salida["supuestos"] = supuestos + salida.get("supuestos", [])
        salida["lecturas"] = lecturas
        salida["proyecto"] = n._proyecto(ctxs["rasante"])
        salida["avisos"] = list(ctxs["rasante"]["avisos"]) + salida.get("avisos", [])
        salida["nota"] = ("Solo se leyó el dibujo: no se creó nada. Los volúmenes son una estimación con la sección "
                          "simplificada (supuestos) para comparar alternativas; los definitivos, con calcular_volumenes "
                          "sobre el corredor. Enséñale al usuario la alternativa «cumple» y, si existe, la de «con "
                          "incumplimientos» con su ahorro y cada incumplimiento: la decisión es suya.")
        return salida
    except (o.ErrorOptimizacion, n.ErrorNorma) as e:
        return {"ok": False, "error": str(e), "lecturas": lecturas}
    except Exception as e:   # noqa: BLE001 — nunca una traza en bruto al agente (auditoría 1.26.0, M6)
        return {"ok": False, "error": f"Error interno de optimizar_geometria ({type(e).__name__}: {e}). No se creó nada; "
                                      "copia este mensaje al informe.", "lecturas": lecturas}
    finally:
        base.cerrar()
        # ms en la respuesta
        pass


def _uniforme(longitud: float, paso: float, lim: dict) -> float:
    delta, _ = op_rasante.malla_dp(paso, lim)
    m = max(2, int(round(longitud / delta)))
    return longitud / m


async def _rasante(base, ctx, datos, op, paso, pend_usuario, llamar) -> dict:
    eje = datos.get("alineamiento")
    if n._vacio(eje):
        raise o.ErrorOptimizacion("Con modo 'rasante' falta 'alineamiento': el eje ya creado. Usa listar_alineamientos.")
    tabla = await llamar("listar_pis", {"alineamiento": eje}, TIMEOUT_LECTURA)
    motivo = n.unidades_no_validas(tabla)
    if motivo:
        raise o.ErrorOptimizacion(motivo)
    s0 = float((tabla.get("inicio") or {}).get("progresiva") or 0.0)
    s1 = float((tabla.get("fin") or {}).get("progresiva"))
    desde = o.numero(datos.get("desde"), "desde")
    hasta = o.numero(datos.get("hasta"), "hasta")
    a = s0 if desde is None else max(s0, desde)
    b = s1 if hasta is None else min(s1, hasta)
    if b - a <= 2 * paso:
        raise o.ErrorOptimizacion(f"El tramo {n._limpio(a)}-{n._limpio(b)} es demasiado corto para 'paso' {n._limpio(paso)}.")
    lim0 = o.limites(base, ctx, pend_usuario)
    delta = _uniforme(b - a, paso, lim0)
    # 'desde'/'hasta' siempre: el plugin recorta un exceso de menos de 1 mm (el redondeo de listar_pis hacia arriba,
    # auditoría C3); sin 'hasta', con el redondeo hacia abajo salía un último tramo de 0,04 mm (auditoría 2, N1)
    r = await llamar("cota_superficie", {"superficie": datos["superficie"], "alineamiento": eje, "paso": delta,
                                         "desde": a, "hasta": b}, TIMEOUT_LARGO)
    filas = r.get("filas") or []
    # y, por si acaso, un último tramo de menos de 1 mm se une al anterior
    if len(filas) > 2 and float(filas[-1]["pk"]) - float(filas[-2]["pk"]) < 1e-3:
        filas = filas[:-2] + [filas[-1]]
    s = [float(f["pk"]) for f in filas]
    zt = [f["cotas"][0] for f in filas]
    lim = o.limites(base, ctx, pend_usuario, max(z for z in zt if z is not None) if any(z is not None for z in zt) else None)
    if any(z is None for z in zt):
        malos = [n._limpio(s[i]) for i, z in enumerate(zt) if z is None]
        raise o.ErrorOptimizacion(f"El eje sale de la superficie '{datos['superficie']}' en {len(malos)} progresivas "
                                  f"({', '.join(map(str, malos[:5]))}...): recorta con 'desde'/'hasta'.")
    controles = op_rasante.leer_controles(datos.get("controles"), s[0], s[-1], zt[0], zt[-1], datos.get("cota_inicio"),
                                          datos.get("cota_fin"))
    res = await anyio.to_thread.run_sync(
        lambda: op_rasante.optimizar(base, ctx, s, zt, lim, op, controles, op["tiempo_max_s"], tabla))
    cumple, blanda = res.get("dura"), res.get("blanda")
    comp = o.comparar(cumple, blanda, op, res.get("motivo_blanda"))
    avisos_r = list(res.get("avisos") or [])
    if datos.get("despeje_lateral_m") is not None:
        avisos_r.append("'despeje_lateral_m' no se usa en modo 'rasante' (es para la visibilidad en planta).")
    alternativas = {"cumple": _alternativa(cumple, {"crear_rasante": {"alineamiento": eje, "pvis": cumple["pvis"]}})}
    if comp["ofrecer"]:
        alternativas["con_incumplimientos"] = _alternativa(blanda, {"crear_rasante": {"alineamiento": eje,
                                                                                       "pvis": blanda["pvis"]}})
    return {"ok": True, "modo": "rasante", "alineamiento": eje, "superficie": datos["superficie"],
            "tramo": {"desde": n._limpio(s[0]), "hasta": n._limpio(s[-1]), "paso": round(delta, 4), "estaciones": len(s)},
            "limites_norma": _limites_publicos(lim), "controles": [
                {**c, "cota_min": None if math.isinf(c["cota_min"]) else round(c["cota_min"], 3),
                 "cota_max": None if math.isinf(c["cota_max"]) else round(c["cota_max"], 3)} for c in controles],
            "alternativas": alternativas,
            "comparacion": comp, "cumple_todo": not cumple["incumplimientos"],
            "inevitables": bool(cumple.get("inevitables")),
            "no_comprobado": lim["no_comprobado"] + cumple["no_comprobado"], "avisos": lim["avisos"] + avisos_r,
            "siguiente_paso": "Con la aprobación del usuario: crear_rasante con el 'crear_rasante' de la alternativa "
                              "elegida y un 'nombre' nuevo, primero con simular=true; después verificar_norma con "
                              "tipo_elemento='rasante'."}


async def _planta(base, ctxs, datos, op, paso, pend_usuario, llamar) -> dict:
    ctx_al, ctx_ras = ctxs["alineamiento"], ctxs["rasante"]
    fuentes = [k for k in ("puntos_paso", "ruta", "ruta_alineamiento") if not n._vacio(datos.get(k))]
    if len(fuentes) != 1:
        raise o.ErrorOptimizacion("Con modo 'planta' pasa UNA guía: 'puntos_paso' ([[x, y], ...], dos o más: los une por el "
                                  "camino de menor costo), 'ruta' ([[x, y], ...]: tu ruta, una vía existente o una línea "
                                  "de ceros) o 'ruta_alineamiento' (un eje del dibujo con esa ruta).")
    fuente = fuentes[0]
    sup = datos["superficie"]
    ext = await llamar("extension_superficie", {"superficie": sup}, TIMEOUT_LECTURA)
    unidades = (ext.get("sistema_coordenadas") or {}).get("unidades")
    motivo = n.unidades_no_validas({"unidades": unidades})
    if motivo:
        raise o.ErrorOptimizacion(motivo.replace("listar_pis", "extension_superficie"))
    lim = o.limites(base, ctx_ras, pend_usuario, ext.get("max_z"))
    con_guia = fuente != "puntos_paso"
    op["costo_por_metro"] = o.numero(datos.get("costo_por_metro"), "costo_por_metro", 0.0)
    supuestos = []
    if op["costo_por_metro"] is None:
        op["costo_por_metro"] = 0.5 * op["ancho_plataforma"]
        supuestos.append(f"costo_por_metro = {n._limpio(op['costo_por_metro'])} m³ equivalentes por metro de eje (por "
                         "defecto, 0,5 × ancho_plataforma)")
    op["peso_guia"] = o.numero(datos.get("peso_guia"), "peso_guia", 0.0)
    if op["peso_guia"] is None:
        op["peso_guia"] = 1.0 if con_guia else 0.0
        if con_guia:
            supuestos.append("peso_guia = 1 m³ equivalente por metro de desvío medio y metro de eje (por defecto)")
    op["tolerancia_paso_m"] = o.numero(datos.get("tolerancia_paso_m"), "tolerancia_paso_m", 0.0) or 5.0
    if fuente == "ruta_alineamiento":
        r = await llamar("cota_superficie", {"superficie": sup, "alineamiento": datos["ruta_alineamiento"], "paso": paso},
                         TIMEOUT_LARGO)
        guia = [(float(f["x"]), float(f["y"])) for f in r.get("filas") or []]
        if len(guia) < 2:
            raise o.ErrorOptimizacion("El eje de la ruta no tiene recorrido.")
    else:
        guia = op_planta.leer_puntos(datos.get(fuente), fuente, 2)
    desvio = o.numero(datos.get("desvio_max_m"), "desvio_max_m", 0.0, permitir_cero=False)
    largo_recto = sum(math.hypot(b[0] - a[0], b[1] - a[1]) for a, b in zip(guia, guia[1:]))
    margen = o.numero(datos.get("corredor_m"), "corredor_m", 0.0)
    if margen is None:
        margen = max(200.0, 0.3 * largo_recto) if fuente == "puntos_paso" else (desvio or 30.0) + 60.0
    x0, y0, x1, y1 = op_planta.caja(guia, margen)
    x0, y0 = max(x0, ext["min_x"]), max(y0, ext["min_y"])
    x1, y1 = min(x1, ext["max_x"]), min(y1, ext["max_y"])
    if x1 <= x0 or y1 <= y0:
        raise o.ErrorOptimizacion("La guía queda fuera de la superficie (extension_superficie).")
    pm = op_planta.paso_malla(x0, y0, x1, y1, o.numero(datos.get("paso_malla"), "paso_malla", 0.5))
    rm = await llamar("cota_superficie", {"superficie": sup, "malla": json.dumps(
        {"xmin": x0, "ymin": y0, "xmax": x1, "ymax": y1, "paso": pm})}, TIMEOUT_LARGO)
    malla = op_planta.Malla(rm)
    t0 = time.perf_counter()
    limite = op["tiempo_max_s"]
    resto = lambda: max(2.0, limite - (time.perf_counter() - t0))

    def buscar():
        if fuente == "puntos_paso":
            piezas = [op_planta.camino_menor_costo(malla, a, b, lim["pendiente_max"], resto() / 3)
                      for a, b in zip(guia, guia[1:])]
            obligados = guia[1:-1]
        else:
            piezas = [guia]
            obligados = []
        norma_planta = op_planta.NormaPlanta(base, ctx_al)
        dmax = desvio or (30.0 if con_guia else max(50.0, 4 * pm))
        op["desvio_max_m"] = dmax if con_guia else None
        guia_eval = densificar(guia, paso) if con_guia else None
        # cada PI se puede mover hasta 3 × desvio_max_m (en una curva cerrada el PI tiene que salir hacia fuera para que el
        # eje siga la ruta); el límite de desvío lo pone el castigo del desvío máximo, medido sobre el eje con curvas
        caja_pi = 3.0 * dmax if con_guia else dmax
        cands = op_planta.candidatos(piezas, norma_planta, malla, lim, op, obligados, paso, caja_pi, resto() * 0.5,
                                     guia_eval)
        return cands, piezas, obligados, guia_eval, dmax

    def densificar(pts, d):
        out = [pts[0]]
        for a, b in zip(pts, pts[1:]):
            largo = math.hypot(b[0] - a[0], b[1] - a[1])
            k = max(1, int(largo // d))
            out.extend((a[0] + (b[0] - a[0]) * i / k, a[1] + (b[1] - a[1]) * i / k) for i in range(1, k + 1))
        return out

    cands, piezas, obligados, guia_eval, dmax = await anyio.to_thread.run_sync(buscar)
    op_rapido = {**op, **o.ESFUERZOS["rapido"]}
    evaluadas, avisos = [], []
    for c in cands:
        prop = await anyio.to_thread.run_sync(lambda: op_planta.proponer_radios(base, ctx_al, c["vertices"]))
        radios = [float(r or 0.0) for r in prop["radios_por_pi"]]
        inf = await anyio.to_thread.run_sync(lambda: op_planta.informe_planta(base, ctx_al, c["vertices"], radios))
        el = inf["elementos"]
        delta = _uniforme(el["longitud"], paso, lim)
        muestras = op_planta.muestrear(el["partes"], delta)
        rp = await llamar("cota_superficie", {"superficie": sup, "puntos": json.dumps(
            [[round(x, 4), round(y, 4)] for _, x, y in muestras])}, TIMEOUT_LARGO)
        zt = rp.get("cotas") or []
        if len(zt) != len(muestras) or any(z is None for z in zt):
            avisos.append(f"Un candidato (tolerancia {round(c['tolerancia'], 1)} m) sale de la superficie: se descarta."
                          + (f" Primer error de Civil 3D: {rp['primer_error_fuera']}" if rp.get("primer_error_fuera") else ""))
            continue
        s = [m[0] for m in muestras]
        controles = op_rasante.leer_controles(None, s[0], s[-1], zt[0], zt[-1])
        despeje = o.numero(datos.get("despeje_lateral_m"), "despeje_lateral_m", 0.0)
        sin_vision = (op_planta.sin_vision_en_planta(muestras, el, lim["adelantamiento"]["da_m"], despeje)
                      if despeje is not None and lim.get("adelantamiento") else None)
        try:
            ras = await anyio.to_thread.run_sync(lambda: op_rasante.optimizar(
                base, ctx_ras, s, zt, lim, op_rapido, controles, max(5.0, op["tiempo_max_s"] / (2 * len(cands))),
                el["tabla"], sin_vision))
        except o.ErrorOptimizacion as e:
            avisos.append(f"Un candidato (tolerancia {round(c['tolerancia'], 1)} m) no tiene rasante posible: {e}")
            continue
        # el eje con sus curvas, cada 2 m: el desvío de la ruta y los puntos de paso se miden contra él (I3, I4)
        eje_fino = [(x, y) for _, x, y in op_planta.muestrear(el["partes"], 2.0)]
        desvio_medio, desvio_maximo = op_planta.desvios(guia_eval, eje_fino) if guia_eval else (None, None)
        propios = []
        if desvio_maximo is not None and desvio_maximo > dmax + 1e-6:
            propios.append({"elemento": "Eje", "progresiva": None, "comprobacion": "Desvío máximo de la ruta del usuario",
                            "valor": round(desvio_maximo, 2), "exigido": dmax, "unidad": "m",
                            "referencia": "límite del usuario (desvio_max_m)", "nota": None})
        for k, pnt in enumerate(obligados, 1):
            dpp = op_planta.distancia_al_eje(pnt, eje_fino)
            if dpp > op["tolerancia_paso_m"] + 1e-6:
                propios.append({"elemento": f"Punto de paso {k}", "progresiva": None,
                                "comprobacion": "Distancia al punto de paso obligado", "valor": round(dpp, 2),
                                "exigido": op["tolerancia_paso_m"], "unidad": "m",
                                "referencia": "límite del usuario (tolerancia_paso_m)",
                                "nota": f"El eje pasa a {round(dpp, 2)} m de ({n._limpio(pnt[0])}, {n._limpio(pnt[1])})."})
        for modo_r in ("dura", "blanda"):
            rr = ras.get(modo_r)
            if rr is None or (c["norma"] == "dura" and modo_r == "blanda"):
                continue
            costo_desvio = op["peso_guia"] * desvio_medio * el["longitud"] if desvio_medio is not None else 0.0
            costo = rr["costo"] + op["costo_por_metro"] * el["longitud"] + costo_desvio
            evaluadas.append({
                "norma": "dura" if c["norma"] == "dura" and modo_r == "dura" else "blanda",
                "costo": round(costo, 1),
                "costo_partes": {"movimiento_tierras": rr["costo"],
                                 "longitud": round(op["costo_por_metro"] * el["longitud"], 1),
                                 "desvio_de_la_ruta": round(costo_desvio, 1)},
                "vertices": [[round(x, 3), round(y, 3)] for x, y in c["vertices"]],
                "radios_por_pi": [n._limpio(r) for r in radios],
                "longitud_m": round(el["longitud"], 2), "numero_pi": len(c["vertices"]) - 2,
                "desvio_medio_m": None if desvio_medio is None else round(desvio_medio, 2),
                "desvio_max_real_m": None if desvio_maximo is None else round(desvio_maximo, 2),
                "movimiento_tierras": rr["movimiento_tierras"], "pvis": rr["pvis"],
                "pendiente_max_pct": rr["pendiente_max_pct"],
                "incumplimientos": propios + inf["incumplimientos"] + rr["incumplimientos"],
                "no_comprobado": inf["no_comprobado"] + rr["no_comprobado"],
                "resumen_norma_planta": inf["resumen_norma"], "resumen_norma_rasante": rr["resumen_norma"],
                "filas_planta": inf["filas"], "filas": rr["filas"],
                "avisos_radios": prop.get("avisos") or [],
                "requiere_confirmacion": [p["numero"] for p in prop["pis"] if p.get("requiere_confirmacion")],
                "tolerancia_simplificacion_m": round(c["tolerancia"], 2)})
    if not evaluadas:
        raise o.ErrorOptimizacion("Ningún candidato se pudo evaluar: " + " ".join(avisos))
    duras = [e for e in evaluadas if e["norma"] == "dura"] or evaluadas
    cumple = min(duras, key=lambda e: (len(e["incumplimientos"]), e["costo"]))
    blanda = min(evaluadas, key=lambda e: e["costo"])
    if blanda is cumple:
        blanda = None
    cumple, blanda = o.reconciliar(cumple, blanda)
    comp = o.comparar(cumple, blanda, op)
    # lo no comprobado: lo de la verificación de planta y rasante, la visibilidad de parada en curvas horizontales
    # (no se calcula nunca) y, sin despeje lateral, la de adelantamiento en planta (auditoría 1.26.0, I5)
    no_comprobado = list(lim["no_comprobado"])
    for x in cumple.get("no_comprobado") or []:
        if x not in no_comprobado:
            no_comprobado.append(x)
    no_comprobado.append({"que": "Visibilidad de parada en curvas horizontales (despeje lateral frente a Dp)",
                          "motivo": "optimizar_geometria no la calcula: compruébala con el despeje real de cada curva"})
    if datos.get("despeje_lateral_m") is None:
        no_comprobado.append({"que": "Visibilidad de adelantamiento en planta (curvas horizontales)",
                              "motivo": "hace falta 'despeje_lateral_m' (distancia libre del eje al obstáculo en el "
                                        "interior de la curva); sin él solo se mide en alzado"})

    def con_pasos(a):
        return _alternativa(a, {"crear_alineamiento_desde_polilinea": {
            "vertices": a["vertices"], "radios_por_pi": a["radios_por_pi"], "radio": max(
                [r for r in a["radios_por_pi"] if r] or [1.0])},
            "crear_rasante": {"pvis": a["pvis"]}})

    alternativas = {"cumple": con_pasos(cumple)}
    if comp["ofrecer"]:
        alternativas["con_incumplimientos"] = con_pasos(blanda)
    return {"ok": True, "modo": "planta", "superficie": sup, "guia": fuente,
            "malla": {"paso": pm, "nx": malla.nx, "ny": malla.ny},
            "limites_norma": _limites_publicos(lim) | {"radio_minimo_m": op_planta.NormaPlanta(base, ctx_al).radio_minimo},
            "candidatos_evaluados": len(evaluadas), "alternativas": alternativas, "comparacion": comp,
            "cumple_todo": not cumple["incumplimientos"], "supuestos": supuestos,
            "no_comprobado": no_comprobado,
            "avisos": lim["avisos"] + avisos,
            "siguiente_paso": "Con la aprobación del usuario: crear_alineamiento_desde_polilinea con 'vertices' y "
                              "'radios_por_pi' de la alternativa elegida (los radios son los de la norma: pasa también "
                              "velocidad_diseno y los datos del proyecto para que lo verifique), primero con simular=true; "
                              "después crear_perfil_terreno_y_vista y crear_rasante con su 'pvis' (las progresivas "
                              "empiezan en 0 en el primer vértice)."}
