# -*- coding: utf-8 -*-
"""Parámetros que publica de verdad el plugin, leídos del código C# de ArbaMcp (los P("nombre", "tipo", "texto", true)
de cada Registrar(new Herramienta { Nombre = ..., Parametros = { ... } })).

Validación de la 1.25.0 (30/11/2026, F2): las pruebas del puente usaban listas de parámetros escritas a mano y no vieron
que el plugin 1.25 publicaba 'bombeo' en aplicar_peralte, que chocaba con un campo de la norma. Leer el código evita que
la lista de las pruebas se quede vieja. Solo lee texto: no necesita Civil 3D ni compilar nada.
"""
import pathlib
import re

RAIZ = pathlib.Path(__file__).resolve().parents[2]
CARPETA_PLUGIN = RAIZ / "ArbaMcp"

_CONSTANTE = re.compile(r'const\s+string\s+(\w+)\s*=\s*"([^"]+)"')
_REGISTRO = re.compile(r'Registrar\(new\s+Herramienta\s*\{\s*Nombre\s*=\s*(\w+|"[^"]+")')
_LLAMADA_P = re.compile(r'\bP\(\s*"')
_PARAMETRO = re.compile(r'\bP\(\s*"(\w+)"\s*,\s*"(\w+)"\s*,\s*"((?:[^"\\]|\\.)*)"\s*(,\s*true\s*)?\)')


def _fuentes() -> dict:
    return {f: f.read_text(encoding="utf-8") for f in sorted(CARPETA_PLUGIN.glob("Herramientas*.cs"))}


def parametros_publicados(herramienta: str) -> list:
    """Lista de parámetros de 'herramienta' como los da GET /tools (name, type, description, required), más 'pedido',
    que el plugin añade a todas (Catalogo.AsegurarPedido)."""
    fuentes = _fuentes()
    constantes = {}
    for texto in fuentes.values():
        constantes.update({m.group(1): m.group(2) for m in _CONSTANTE.finditer(texto)})
    for archivo, texto in fuentes.items():
        for m in _REGISTRO.finditer(texto):
            nombre = m.group(1).strip('"')
            if constantes.get(nombre, nombre) != herramienta:
                continue
            inicio = texto.index("Parametros", m.end())
            fin = re.search(r"\n\s*\},\s*\n\s*(Ejecutar|EjecutarAsync|SimularEnDocumento)", texto[inicio:])
            assert fin, f"No se encontró el final de los parámetros de {herramienta} en {archivo.name}"
            bloque = texto[inicio:inicio + fin.start()]
            lista = [{"name": p.group(1), "type": p.group(2), "description": p.group(3).replace('\\"', '"'),
                      "required": bool(p.group(4))} for p in _PARAMETRO.finditer(bloque)]
            assert lista, f"{herramienta} no tiene parámetros en {archivo.name}"
            # Auditoría de la 1.25.0 (H7): un P("...") con la descripción armada con '+' no lo lee _PARAMETRO; sin esta
            # comprobación ese parámetro faltaría en silencio (y un choque con un campo de la norma no se vería)
            total = len(_LLAMADA_P.findall(bloque))
            assert total == len(lista), (f"{herramienta}: hay {total} P(...) en {archivo.name} y solo se leyeron "
                                         f"{len(lista)}; ¿alguna descripción armada con '+'?")
            if not any(p["name"] == "pedido" for p in lista):
                lista.append({"name": "pedido", "type": "string", "description": "Pedido original del usuario", "required": False})
            return lista
    raise AssertionError(f"No se encontró el registro de '{herramienta}' en {CARPETA_PLUGIN}")
