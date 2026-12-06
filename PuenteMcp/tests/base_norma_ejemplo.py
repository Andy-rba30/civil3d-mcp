# -*- coding: utf-8 -*-
"""Base pequeña de ejemplo con el mismo esquema que normas/tablas/dg2018.sqlite de memoria-firma, para probar
verificar_norma sin la base real.

Los valores con el comentario «DG-2018» son de la norma pública del MTC (Manual de Carreteras: Diseño Geométrico
DG-2018) y los marcados «ejemplo» son inventados solo para probar la lógica: no los uses como datos de la norma.
"""
import os
import sqlite3

ESQUEMA = """
CREATE TABLE deflexion_sin_curva (ref TEXT, pagina_pdf INTEGER, orden INTEGER, velocidad_kmh INTEGER,
    deflexion_texto_pdf TEXT, grados INTEGER, minutos INTEGER, deflexion_max_grados REAL);
CREATE TABLE equivalencias_clasificacion (orden INTEGER, zona TEXT, clasificacion TEXT, orografia TEXT,
    orografia_tipo INTEGER, tipo_via TEXT, clase TEXT, demanda_veh_dia TEXT, grupo_relacion_radios INTEGER,
    ubicacion_radios TEXT, condicion_peralte TEXT, condicion_peralte_otra TEXT, preguntar TEXT, fuente TEXT);
CREATE TABLE formulas (id TEXT PRIMARY KEY, nombre TEXT, expresion TEXT, expresion_python TEXT, variables_json TEXT,
    seccion TEXT, pagina_pdf INTEGER, pagina_impresa INTEGER, nota TEXT);
CREATE TABLE friccion_maxima (ref TEXT, pagina_pdf INTEGER, orden INTEGER, velocidad_kmh INTEGER, velocidad_texto TEXT,
    f_max REAL);
CREATE TABLE indice_k (ref TEXT, pagina_pdf INTEGER, orden INTEGER, tipo_curva TEXT, control TEXT, velocidad_kmh INTEGER,
    distancia_visibilidad_m REAL, k REAL);
CREATE TABLE longitud_minima_curva (ref TEXT, pagina_pdf INTEGER, orden INTEGER, tipo_carretera TEXT, expresion_pdf TEXT,
    factor_v REAL);
CREATE TABLE longitud_tangente (ref TEXT, pagina_pdf INTEGER, orden INTEGER, velocidad_kmh INTEGER, l_min_s_m REAL,
    l_min_o_m REAL, l_max_m REAL);
CREATE TABLE metadatos (clave TEXT PRIMARY KEY, valor TEXT);
CREATE TABLE pendiente_maxima (ref TEXT, pagina_pdf INTEGER, orden INTEGER, tipo_via TEXT, clase TEXT,
    demanda_veh_dia TEXT, orografia_tipo INTEGER, velocidad_kmh INTEGER, pendiente_max_pct REAL);
CREATE TABLE peralte_maximo (ref TEXT, pagina_pdf INTEGER, orden INTEGER, condicion TEXT, absoluto_pct REAL,
    normal_pct REAL, absoluto_texto_pdf TEXT, normal_texto_pdf TEXT, figura TEXT);
CREATE TABLE radio_sin_transicion (ref TEXT, pagina_pdf INTEGER, orden INTEGER, velocidad_kmh INTEGER, radio_m REAL);
CREATE TABLE radios_minimos (ref TEXT, pagina_pdf INTEGER, orden INTEGER, ubicacion TEXT, velocidad_kmh INTEGER,
    peralte_max_pct REAL, f_max REAL, radio_calculado_m REAL, radio_redondeado_m REAL, texto_pdf TEXT);
CREATE TABLE referencias (id TEXT PRIMARY KEY, tipo TEXT, numero TEXT, titulo TEXT, seccion TEXT, titulo_seccion TEXT,
    paginas_pdf TEXT, paginas_impresas TEXT, tabla_sqlite TEXT, filas INTEGER, revisar INTEGER DEFAULT 0, imagen TEXT);
CREATE TABLE reglas (id TEXT PRIMARY KEY, seccion TEXT, pagina_pdf INTEGER, pagina_impresa INTEGER, elemento TEXT,
    aplica_a TEXT, condicion TEXT, operador TEXT, valor TEXT, valor_num REAL, unidad TEXT, tipo TEXT, verbo_pdf TEXT,
    regla TEXT, cita_pdf TEXT, referencia TEXT, nota TEXT, imagen TEXT);
CREATE TABLE relacion_radios (ref TEXT, pagina_pdf INTEGER, orden INTEGER, grupo INTEGER, lado_pdf TEXT,
    radio_entrada_m REAL, salida_max_texto TEXT, salida_max_operador TEXT, salida_max_m REAL, salida_min_m REAL);
CREATE TABLE sobreancho_reduccion (ref TEXT, pagina_pdf INTEGER, orden INTEGER, lado_pdf TEXT, radio_m REAL,
    factor_reduccion REAL, factor_texto_pdf TEXT);
CREATE TABLE tangente_min_mismo_sentido (ref TEXT, pagina_pdf INTEGER, orden INTEGER, velocidad_kmh INTEGER,
    longitud_min_m REAL);
CREATE TABLE vehiculos_diseno (ref TEXT, pagina_pdf INTEGER, orden INTEGER, tipo_vehiculo TEXT, codigo TEXT,
    alto_total_m REAL, ancho_total_m REAL, vuelo_lateral_m REAL, ancho_ejes_m REAL, largo_total_m REAL,
    vuelo_delantero_m REAL, separacion_ejes_texto TEXT, separacion_ejes_json TEXT, n_separaciones INTEGER,
    vuelo_trasero_m REAL, radio_min_texto_pdf TEXT, radio_min_rueda_exterior_m REAL, l_frontal_eje_trasero_m REAL);
CREATE TABLE velocidad_diseno (ref TEXT, pagina_pdf INTEGER, orden INTEGER, clasificacion TEXT, orografia TEXT,
    velocidad_kmh INTEGER);
CREATE VIEW velocidad_diseno_rango AS
    SELECT clasificacion, orografia, MIN(velocidad_kmh) AS v_min_kmh, MAX(velocidad_kmh) AS v_max_kmh,
           GROUP_CONCAT(velocidad_kmh, ',') AS velocidades, ref
    FROM velocidad_diseno GROUP BY clasificacion, orografia ORDER BY MIN(orden);
CREATE TABLE visibilidad_parada (ref TEXT, pagina_pdf INTEGER, orden INTEGER, velocidad_kmh INTEGER,
    dist_percepcion_reaccion_m REAL, dist_frenado_m REAL, dp_calculada_m REAL, dp_redondeada_m REAL);
CREATE TABLE visibilidad_adelantamiento (ref TEXT, pagina_pdf INTEGER, orden INTEGER, velocidad_kmh INTEGER,
    v_adelantado_kmh INTEGER, v_adelanta_kmh INTEGER, da_calculada_m REAL, da_redondeada_m REAL);
CREATE TABLE longitud_max_sin_adelantamiento (ref TEXT, pagina_pdf INTEGER, orden INTEGER, categoria TEXT,
    longitud_m REAL);
CREATE TABLE radios_interseccion_sin_canalizar (ref TEXT, pagina_pdf INTEGER, orden INTEGER, vehiculo_tipo TEXT,
    angulo_giro_grados REAL, radio_circular_m REAL, radio_extremo_m REAL, radio_central_m REAL, desplazamiento_m REAL,
    texto_pdf TEXT);
CREATE TABLE radios_interseccion_canalizada (ref TEXT, pagina_pdf INTEGER, orden INTEGER, velocidad_kmh INTEGER,
    f_max REAL, radio_min_p0_m REAL, radio_min_p8_m REAL, nota TEXT);
CREATE TABLE clotoide_interseccion (ref TEXT, pagina_pdf INTEGER, orden INTEGER, velocidad_kmh INTEGER,
    radio_minimo_m REAL, a_adoptado_m REAL);
CREATE TABLE porcentaje_visibilidad_adelantar (ref TEXT, pagina_pdf INTEGER, orden INTEGER, condicion TEXT,
    pct_minimo REAL, pct_deseable_texto TEXT, pct_deseable_operador TEXT, pct_deseable_valor REAL);
"""

RURAL_PLANO = "Área rural (plano u ondulada)"
RURAL_ACCIDENTADO = "Área rural (accidentada o escarpada)"
URBANA = "Área urbana"
P_RURAL_POA = "Zona rural (T. Plano, Ondulado o Accidentado)"
P_RURAL_AE = "Zona rural (T. Accidentado o Escarpado)"
P_URBANA = "Atravesamiento de zonas urbanas"
TERCERA = "Carretera de tercera clase"
SEGUNDA = "Carretera de segunda clase"
AUTOPISTA = "Autopista de primera clase"


def crear_base(carpeta_memoria: str, sin_tablas: tuple = ()) -> str:
    """Crea <carpeta_memoria>/normas/tablas/dg2018.sqlite con la tabla pequeña de ejemplo. Devuelve su ruta."""
    ruta = os.path.join(carpeta_memoria, "normas", "tablas", "dg2018.sqlite")
    os.makedirs(os.path.dirname(ruta), exist_ok=True)
    if os.path.exists(ruta):
        os.remove(ruta)
    con = sqlite3.connect(ruta)
    con.executescript(ESQUEMA)
    ins = lambda tabla, filas: con.executemany(  # noqa: E731
        f"INSERT INTO {tabla} VALUES ({','.join('?' * len(filas[0]))})", filas)

    # T204.01 (DG-2018, subconjunto de celdas)
    vel = []
    for clas, oro, velocidades in ((TERCERA, "Ondulado", (40, 50, 60, 70, 80)), (TERCERA, "Accidentado", (30, 40, 50, 60)),
                                   (SEGUNDA, "Ondulado", (60, 70, 80)), (SEGUNDA, "Accidentado", (50, 60, 70)),
                                   (AUTOPISTA, "Plano", (100,))):
        for v in velocidades:
            vel.append(("T204.01", 98, len(vel) + 1, clas, oro, v))
    ins("velocidad_diseno", vel)

    # Equivalencias (patrón de la base real; el texto de 'preguntar' es de ejemplo)
    ins("equivalencias_clasificacion", [
        (1, "rural", TERCERA, "Ondulado", 2, "Carretera", "Tercera clase", "< 400", 2, RURAL_PLANO, P_RURAL_POA, None,
         "Pregunta si la vía está pavimentada", "ejemplo"),
        (2, "urbana", TERCERA, "Ondulado", 2, "Carretera", "Tercera clase", "< 400", 2, URBANA, P_URBANA, None,
         "Pregunta si la vía está pavimentada", "ejemplo"),
        (3, "rural", TERCERA, "Accidentado", 3, "Carretera", "Tercera clase", "< 400", 2, RURAL_ACCIDENTADO, P_RURAL_POA,
         P_RURAL_AE, "Pregunta el peralte (8 o 12) y si la vía está pavimentada", "ejemplo"),
        (4, "rural", SEGUNDA, "Ondulado", 2, "Carretera", "Segunda clase", "2.000-400", 2, RURAL_PLANO, P_RURAL_POA, None,
         None, "ejemplo"),
        (5, "rural", SEGUNDA, "Accidentado", 3, "Carretera", "Segunda clase", "2.000-400", 2, RURAL_ACCIDENTADO,
         P_RURAL_POA, P_RURAL_AE, "Pregunta el peralte (8 o 12)", "ejemplo"),
        (6, "urbana", SEGUNDA, "Accidentado", 3, "Carretera", "Segunda clase", "2.000-400", 2, URBANA, P_URBANA, None,
         None, "ejemplo"),
        (7, "urbana", SEGUNDA, "Ondulado", 2, "Carretera", "Segunda clase", "2.000-400", 2, URBANA, P_URBANA, None,
         None, "ejemplo"),
        (8, "rural", AUTOPISTA, "Plano", 1, "Autopista", "Primera clase", "> 6.000", 1, RURAL_PLANO, P_RURAL_POA, None,
         None, "ejemplo"),
    ])

    # T304.05 (DG-2018)
    ins("peralte_maximo", [
        ("T304.05", 197, 1, P_URBANA, 6.0, 4.0, "6,0 %", "4,0 %", None),
        ("T304.05", 197, 2, P_RURAL_POA, 8.0, 6.0, "8,0 %", "6,0 %", None),
        ("T304.05", 197, 3, P_RURAL_AE, 12.0, 8.0, "12,0 %", "8,0 %", None),
    ])

    # T302.02 y T302.04 (DG-2018; las filas de 50 km/h muestran el choque entre las dos tablas)
    ins("radios_minimos", [
        ("T302.02", 130, 1, URBANA, 60, 4.0, 0.15, 149.2, 150.0, None),
        ("T302.02", 130, 2, RURAL_PLANO, 40, 8.0, 0.17, 50.4, 50.0, None),
        ("T302.02", 130, 3, RURAL_PLANO, 50, 8.0, 0.16, 82.0, 85.0, None),
        ("T302.02", 130, 4, RURAL_PLANO, 60, 8.0, 0.15, 123.2, 125.0, None),
        ("T302.02", 130, 5, RURAL_PLANO, 80, 8.0, 0.14, 229.1, 230.0, None),
        ("T302.02", 130, 6, RURAL_PLANO, 100, 8.0, 0.12, 393.7, 395.0, None),
        ("T302.02", 130, 7, RURAL_ACCIDENTADO, 50, 12.0, 0.16, 70.3, 70.0, None),
        ("T302.02", 130, 8, RURAL_ACCIDENTADO, 60, 12.0, 0.15, 105.0, 105.0, None),
        ("T302.04", 133, 1, None, 40, 8.0, 0.17, 50.4, 50.0, None),
        ("T302.04", 133, 2, None, 50, 8.0, 0.16, 82.0, 80.0, None),
        ("T302.04", 133, 3, None, 60, 8.0, 0.15, 123.2, 125.0, None),
        ("T302.04", 133, 4, None, 60, 12.0, 0.15, 105.0, 105.0, None),
        ("T302.04", 133, 5, None, 60, 6.0, 0.15, 135.0, 135.0, None),
    ])

    # T302.01 (DG-2018: 1,39 V, 2,78 V y 16,70 V redondeados)
    ins("longitud_tangente", [
        ("T302.01", 128, 1, 40, 56.0, 111.0, 668.0),
        ("T302.01", 128, 2, 60, 83.0, 167.0, 1002.0),
        ("T302.01", 128, 3, 80, 111.0, 222.0, 1336.0),
        ("T302.01", 128, 4, 100, 139.0, 278.0, 1670.0),
    ])
    ins("tangente_min_mismo_sentido", [("T304.08", 199, 1, 60, 85.0)])  # DG-2018

    # Cuadro de deflexión máxima sin curva (DG-2018)
    ins("deflexion_sin_curva", [
        ("C302.02-DEFLEX", 127, 1, 30, "2º 30´", 2, 30, 2.5),
        ("C302.02-DEFLEX", 127, 2, 40, "2º 15´", 2, 15, 2.25),
        ("C302.02-DEFLEX", 127, 3, 50, "1º 50´", 1, 50, 1 + 50 / 60),
        ("C302.02-DEFLEX", 127, 4, 60, "1º 30´", 1, 30, 1.5),
        ("C302.02-DEFLEX", 127, 5, 70, "1º 20´", 1, 20, 1 + 20 / 60),
        ("C302.02-DEFLEX", 127, 6, 80, "1º 10´", 1, 10, 1 + 10 / 60),
    ])
    ins("longitud_minima_curva", [  # DG-2018
        ("C302.02-LMIN", 126, 1, "Autopistas", "6 V", 6.0),
        ("C302.02-LMIN", 126, 2, "Carreteras de dos carriles", "3 V", 3.0),
    ])
    ins("radio_sin_transicion", [
        ("T302.11B", 147, 1, 60, 210.0),   # DG-2018
        ("T302.11B", 147, 2, 50, 150.0),   # DG-2018
        ("T302.11A", 147, 1, 60, 250.0),   # ejemplo
        ("T302.11A", 147, 2, 100, 900.0),  # ejemplo
    ])

    # T302.08 grupo 2 (DG-2018, unas pocas filas) y T302.07 grupo 1 (ejemplo, con la fila repetida de la errata)
    ins("relacion_radios", [
        ("T302.08", 138, 1, 2, "izquierda", 40.0, "60", None, 60.0, 50.0),
        ("T302.08", 138, 2, 2, "izquierda", 50.0, "75", None, 75.0, 50.0),
        ("T302.08", 138, 3, 2, "izquierda", 60.0, "90", None, 90.0, 50.0),
        ("T302.08", 138, 4, 2, "izquierda", 70.0, "105", None, 105.0, 50.0),
        ("T302.08", 138, 5, 2, "izquierda", 80.0, "120", None, 120.0, 53.0),
        ("T302.08", 138, 6, 2, "izquierda", 90.0, "135", None, 135.0, 60.0),
        ("T302.08", 139, 7, 2, "derecha", 660.0, "> 670", ">", 670.0, 298.0),
        ("T302.08", 139, 8, 2, "derecha", 680.0, "> 670", ">", 670.0, 302.0),
        ("T302.08", 139, 9, 2, "derecha", 700.0, "> 670", ">", 670.0, 306.0),
        ("T302.07", 137, 1, 1, "izquierda", 860.0, "> 1720", ">", 1720.0, 500.0),
        ("T302.07", 137, 2, 1, "izquierda", 880.0, "> 1720", ">", 1720.0, 510.0),
        ("T302.07", 137, 3, 1, "izquierda", 880.0, "> 1720", ">", 1720.0, 517.0),
    ])

    # T303.02 y T303.03 (DG-2018, 60 km/h)
    ins("indice_k", [
        ("T303.02", 181, 1, "convexa", "parada", 60, 85.0, 11.0),
        ("T303.03", 183, 1, "concava", "parada", 60, 85.0, 18.0),
    ])
    # T303.01: Segunda clase accidentado 60 km/h es de la DG-2018; las demás celdas son de ejemplo
    ins("pendiente_maxima", [
        ("T303.01", 172, 1, "Carretera", "Segunda clase", "2.000-400", 3, 60, 8.0),
        ("T303.01", 172, 2, "Carretera", "Segunda clase", "2.000-400", 2, 60, 6.0),
        ("T303.01", 172, 3, "Carretera", "Tercera clase", "< 400", 2, 60, 8.0),
        ("T303.01", 172, 4, "Carretera", "Tercera clase", "< 400", 2, 40, 9.0),
    ])
    ins("visibilidad_parada", [  # T205.01 (DG-2018, pendiente 0 %)
        ("T205.01", 105, 1, 60, 41.7, 42.5, 84.2, 85.0),
        ("T205.01", 105, 2, 100, 69.4, 115.0, 184.4, 185.0),
    ])

    # Referencias: id, sección y páginas de la DG-2018 (títulos abreviados)
    refs = [
        ("T204.01", "tabla", "Rangos de la velocidad de diseño", "204.02", "98", "97"),
        ("T205.01", "tabla", "Distancia de visibilidad de parada", "205.02", "105", "104"),
        ("T302.01", "tabla", "Longitudes de tramos en tangente", "302.03", "128", "127"),
        ("T302.02", "tabla", "Radios mínimos y peraltes máximos", "302.04.02", "130", "129"),
        ("T302.04", "tabla", "Radios mínimos y peraltes máximos (Tercera Clase)", "302.04.03", "133", "132"),
        ("T302.07", "tabla", "Relación de radios (grupo 1)", "302.04.05", "136,137,138", "135,136,137"),
        ("T302.08", "tabla", "Relación de radios (grupo 2)", "302.04.05", "138,139", "137,138"),
        ("T302.11A", "tabla", "Radios que permiten prescindir de la transición", "302.05.07", "147", "146"),
        ("T302.11B", "tabla", "Radios que permiten prescindir de la transición (Tercera Clase)", "302.05.07", "147", "146"),
        ("T303.01", "tabla", "Pendientes máximas", "303.03.02", "172", "171"),
        ("T303.02", "tabla", "Índice K para curvas convexas", "303.04.03", "181", "180"),
        ("T303.03", "tabla", "Índice K para curvas cóncavas", "303.04.04", "183", "182"),
        ("T304.05", "tabla", "Peralte máximo", "304.06.01", "197", "196"),
        ("T304.08", "tabla", "Tangente mínima entre curvas del mismo sentido", "304.06.03", "199", "198"),
        ("C302.02-DEFLEX", "cuadro", "Deflexión máxima sin curva", "302.02", "127", "126"),
        ("C302.02-LMIN", "cuadro", "Longitud mínima de curva", "302.02", "126", "125"),
    ]
    ins("referencias", [(i, t, None, ti, s, None, pp, pi, None, None, 0, None) for i, t, ti, s, pp, pi in refs])

    # Reglas: id, sección, páginas, tipo y valor (texto de ejemplo, no citas de la norma)
    reglas = [
        ("R101.05-1", "101.05", 13, 12, "=", None, "obligatoria"),
        ("R302.02-1", "302.02", 126, 125, ">", None, "obligatoria"),
        ("R302.02-2", "302.02", 126, 125, "≥", 59, "obligatoria"),
        ("R302.02-3", "302.02", 126, 125, "≥", None, "obligatoria"),
        ("R302.02-4", "302.02", 127, 126, "≤", None, "permiso"),
        ("R302.02-7", "302.02", 127, 126, "≤", 800, "recomendación"),
        ("R302.02-8", "302.02", 127, 126, ">", 500, "obligatoria"),
        ("R302.04.05-1", "302.04.05", 135, 134, "≤", 200, "obligatoria"),
        ("R302.04.05-3", "302.04.05", 139, 138, "≥", 700, "obligatoria"),
        ("R302.06.02-1", "302.06.02", 148, 147, "≤", 1.5, "obligatoria"),
        ("R302.06.03-1", "302.06.03", 148, 147, "≥", 400, "recomendación"),
        ("R303.03.01-1", "303.03.01", 171, 170, "≥", 0.5, "recomendación"),
        ("R303.03.02-1", "303.03.02", 171, 170, "=", -1, "obligatoria"),
        ("R303.03.02-2", "303.03.02", 171, 170, "=", 2, "permiso"),
        ("R303.03.03-1", "303.03.03", 173, 172, "=", 1, "excepción"),
        ("R303.03.03-2", "303.03.03", 173, 172, "≥", 500, "obligatoria"),
        ("R303.03.03-3", "303.03.03", 173, 172, "≤", 180, "obligatoria"),
        ("R303.03.03-4", "303.03.03", 173, 172, "≤", 6, "obligatoria"),
        ("R303.03.03-5", "303.03.03", 173, 172, "≤", 8, "recomendación"),
        ("R303.04.01-1", "303.04.01", 175, 174, ">", 1, "obligatoria"),
        ("R303.04.01-2", "303.04.01", 175, 174, ">", 2, "obligatoria"),
    ]
    ins("reglas", [(i, s, pp, pi, None, None, None, op, None, num, None, tipo, None, "ejemplo", None, None, None, None)
                   for i, s, pp, pi, op, num, tipo in reglas])

    formulas = [
        ("F08", "Radio mínimo", "V**2/(127*(Pmax + fmax))", "302.04.02", 129, 128),
        ("F09", "Radio mínimo (Tercera Clase)", "V**2/(127*(0.01*emax + fmax))", "302.04.03", 132, 131),
        ("F26", "Convexa, parada, D < L", "A*Dp**2/(100*((2*h1)**0.5 + (2*h2)**0.5)**2)", "303.04.03", 179, 178),
        ("F27", "Convexa, parada, D > L", "2*Dp - 200*(h1**0.5 + h2**0.5)**2/A", "303.04.03", 179, 178),
        ("F30", "Cóncava, D < L", "A*D**2/(120 + 3.5*D)", "303.04.04", 181, 180),
        ("F31", "Cóncava, D > L", "2*D - (120 + 3.5*D)/A", "303.04.04", 181, 180),
        ("F34", "L mín.s", "1.39*V", "302.03", 128, 127),
        ("F35", "L mín.o", "2.78*V", "302.03", 128, 127),
        ("F36", "L máx", "16.70*V", "302.03", 128, 127),
        ("F37", "Longitud con deflexión pequeña", "30*(10 - Delta)", "302.02", 126, 125),
    ]
    ins("formulas", [(i, n, None, e, None, s, pp, pi, None) for i, n, e, s, pp, pi in formulas])

    # Sobreancho (1.21.0), con el esquema de la base 1.2 de la tarea 6.4. T202.01: el código y L
    # (l_frontal_eje_trasero_m) son de la DG-2018 (VL 4,30, B2 10,55, B3-1 9,95, B4-1 10,95; el articulado T3S3 sin L),
    # la fila del B2 completa; los nombres de los demás y sus otras columnas son de EJEMPLO o NULL.
    ins("vehiculos_diseno", [
        ("T202.01", 28, 1, "Vehículo ligero (ejemplo de nombre)", "VL", None, None, None, None, None, None, None, None, 1,
         None, None, None, 4.30),
        ("T202.01", 28, 2, "Ómnibus de dos ejes (B2)", "B2", 4.1, 2.6, 0.0, 2.6, 13.2, 2.3, "8.25", "[8.25]", 1, 2.65,
         "12.80", 12.8, 10.55),
        ("T202.01", 28, 3, "Ómnibus de tres ejes (ejemplo de nombre)", "B3-1", None, None, None, None, None, None, None,
         None, 1, None, None, None, 9.95),
        ("T202.01", 28, 4, "Ómnibus de cuatro ejes (ejemplo de nombre)", "B4-1", None, None, None, None, None, None, None,
         None, 1, None, None, None, 10.95),
        ("T202.01", 28, 5, "Semitrayler (ejemplo de nombre)", "T3S3", None, None, None, None, 20.5, 1.2, "5.40 / 11.90",
         "[5.4, 11.9]", 2, 2.0, None, None, None),
        # 1.25.0 (P6, opción c): un articulado de la T202.01 con sus separaciones, y otro sin ellas (la base no las trae)
        ("T202.01", 28, 6, "Semirremolque simple (T2S1)", "T2S1", None, None, None, None, 20.5, 1.2, "6.00 /12.50",
         "[6.0, 12.5]", 2, 0.8, None, None, None),
        ("T202.01", 28, 7, "Articulado sin separaciones (ejemplo)", "X3S9", None, None, None, None, None, None, None, None, 3,
         None, None, None, None),
    ])
    # T302.20: las filas de 400 y 450 m son de la DG-2018 (la 6.4 las marcó como posible errata); las de 25, 80 y 150 m
    # son de EJEMPLO, solo para probar la lógica.
    ins("sobreancho_reduccion", [
        ("T302.20", 163, 1, None, 25.0, 0.75, "ejemplo"),
        ("T302.20", 163, 2, None, 80.0, 0.5, "ejemplo"),
        ("T302.20", 163, 3, None, 150.0, 0.25, "ejemplo"),
        ("T302.20", 163, 4, None, 400.0, 0.07, "0.07"),
        ("T302.20", 163, 5, None, 450.0, 0.08, "0.08"),
    ])
    for fila in (("T302.20", "tabla", None, "Factores de reducción del sobreancho para anchos de calzada en tangente de "
                  "7.20 m", "302.09", None, "163", None, None, None, 0, None),
                 ("T202.01", "tabla", None, "Vehículos de diseño (ejemplo de título)", "202.01", None, "28", None, None,
                  None, 0, None)):
        con.execute("INSERT INTO referencias VALUES (?,?,?,?,?,?,?,?,?,?,?,?)", fila)
    # F46 (expresión de la base 1.2) y F47; reglas de la 302.09 (texto de ejemplo, no citas de la norma)
    con.executemany("INSERT INTO formulas VALUES (?,?,?,?,?,?,?,?,?)", [
        ("F46", "Sobreancho", None, "n*(R - (R**2 - L**2)**0.5) + V/(10*R**0.5)", None, "302.09", None, None, None),
        ("F47", "Sobreancho en el desarrollo", None, "Sa/L*ln", None, "302.09", None, None, None),
    ])
    con.executemany("INSERT INTO reglas VALUES (?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)", [
        (i, "302.09", None, None, None, None, None, op, None, num, None, "obligatoria", None, "ejemplo", None, None, None, None)
        for i, op, num in (("R302.09.02-1", "=", 40), ("R302.09.03-1", "=", None), ("R302.09.03-2", "≥", 0.4),
                           ("R302.09.03-3", "≤", 80), ("R302.09.03-4", ">", 80))
    ])

    # 1.28.0 (optimizar_geometria): adelantamiento, T205.03 a 60 km/h, T205.05 y la K de paso de la T303.02 a 60 km/h
    # (DG-2018)
    ins("visibilidad_adelantamiento", [("T205.03", 110, 1, 60, None, None, 410.0, 410.0),
                                       ("T205.03", 110, 2, 70, None, None, 485.0, 485.0)])   # V + 10 (205.03)
    ins("longitud_max_sin_adelantamiento", [("T205.04", 111, 1, "Autopistas de primera y segunda clase", 1500.0),
                                            ("T205.04", 111, 2, "Carretera de Primera clase", 2000.0),
                                            ("T205.04", 111, 3, "Carretera de Segunda clase", 2500.0)])
    ins("porcentaje_visibilidad_adelantar", [
        ("T205.05", 111, 1, "Terreno plano Tipo 1", 50.0, "> 70", ">", 70.0),
        ("T205.05", 111, 2, "Terreno ondulado Tipo 2", 33.0, "> 50", ">", 50.0),
        ("T205.05", 111, 3, "Terreno accidentado Tipo 3", 25.0, "> 35", ">", 35.0),
        ("T205.05", 111, 4, "Terreno escarpado Tipo 4", 15.0, "> 25", ">", 25.0),
    ])
    ins("indice_k", [("T303.02", 181, 2, "convexa", "paso", 60, 410.0, 195.0)])
    ins("referencias", [("T205.03", "tabla", None, "Distancia de visibilidad de adelantamiento", "205.03", None, "110",
                         "109", None, None, 0, None),
                        ("T205.04", "tabla", None, "Máximas longitudes sin visibilidad de paso o adelantamiento", "205.03",
                         None, "111", "110", None, None, 0, None),
                        ("T205.05", "tabla", None, "Porcentaje de la carretera con visibilidad para adelantar", "205.03",
                         None, "111", "110", None, None, 0, None)])

    # 1.29.0 (interseccion): filas de las Tablas 502.02, 502.04 y 502.05 (DG-2018, subconjunto) y las reglas de la 502
    ins("radios_interseccion_sin_canalizar", [
        ("T502.02", 222, o, veh, ang, rc, r1, r2, p, None) for o, (veh, ang, rc, r1, r2, p) in enumerate((
            ("VL", 25.0, 18.0, None, None, None), ("VP", 25.0, 30.0, None, None, None), ("VA", 25.0, 60.0, None, None, None),
            ("VA", 45.0, 50.0, 60.0, 30.0, 0.9),
            ("VL", 60.0, 12.0, None, None, None), ("VP", 60.0, 18.0, None, None, None), ("VA", 60.0, None, 60.0, 22.5, 1.65),
            ("VL", 75.0, 10.5, 30.0, 7.5, 0.6), ("VP", 75.0, 16.5, 36.0, 13.5, 0.6), ("VA", 75.0, None, 45.0, 15.0, 1.8),
            ("VL", 90.0, 9.0, 30.0, 6.0, 0.75), ("VP", 90.0, 15.0, 36.0, 12.0, 0.6), ("VA", 90.0, None, 55.0, 18.0, 1.8),
            ("VL", 105.0, None, 30.0, 6.0, 0.75), ("VP", 105.0, None, 30.0, 10.5, 0.9), ("VA", 105.0, None, 55.0, 13.5, 2.4),
            ("VL", 120.0, None, 30.0, 6.0, 0.6), ("VP", 120.0, None, 30.0, 9.0, 0.9), ("VA", 120.0, None, 55.0, 12.0, 2.55),
        ), start=1)])
    ins("radios_interseccion_canalizada", [
        ("T502.04", 227, 1, 25, 0.31, 15.0, None, "(*) ejemplo de nota"), ("T502.04", 227, 2, 30, 0.28, 25.0, 20.0, None),
        ("T502.04", 227, 3, 35, 0.25, 40.0, 30.0, None), ("T502.04", 227, 4, 40, 0.23, 55.0, 40.0, None)])
    ins("clotoide_interseccion", [("T502.05", 232, 1, 30, 25.0, 20.0), ("T502.05", 232, 2, 35, 35.0, 30.0),
                                  ("T502.05", 232, 7, 60, 120.0, 70.0)])
    con.executemany("INSERT INTO reglas VALUES (?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)", [
        (i, s_, None, None, None, None, None, op, None, num, None, "permiso", None, "ejemplo", None, None, None, None)
        for i, s_, op, num in (("R502.03.02-1", "502.03.02", "=", None), ("R502.05-1", "502.05", "≤", 15.0),
                               ("R502.07-1", "502.07", "≥", 30.0), ("R502.12-1", "502.12", "≤", 4.0),
                               ("R502.12-2", "502.12", "≤", 0.5))
    ])
    ins("referencias", [(t, "tabla", None, titulo, "502", None, pag, None, None, None, 0, None) for t, titulo, pag in (
        ("T502.02", "Radios mínimos en intersecciones sin canalizar", "222"),
        ("T502.04", "Radios mínimos en intersecciones canalizadas", "227"),
        ("T502.05", "Valores mínimos del parámetro A de la clotoide", "232"))])

    ins("metadatos", [("documento", "DG-2018 (tabla pequeña de ejemplo para pruebas)"), ("script_version", "ejemplo")])
    for tabla in sin_tablas:
        con.execute(f"DROP TABLE {tabla}")
    con.commit()
    con.close()
    return ruta
