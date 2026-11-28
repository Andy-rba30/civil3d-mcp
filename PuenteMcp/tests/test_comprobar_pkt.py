"""comprobar_pkt (1.24.0): llamada al comprobador y lectura de su JSON. El comprobador real necesita Subassembly
Composer, así que aquí se sustituye la ejecución del proceso por una función falsa."""
import json
import os
import subprocess
import sys

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
import comprobar_pkt as cp  # noqa: E402


class Resultado:
    def __init__(self, stdout=b"", stderr=b"", returncode=0):
        self.stdout, self.stderr, self.returncode = stdout, stderr, returncode


SALIDA = {"ok": True, "ruta": "x.pkt", "ejecuciones": [
    {"lado": "derecha", "opciones": {"Acabado": "Plano"}, "puntos": [{"desplazamiento": 0}] * 4, "enlaces": [{}] * 4, "formas": [{}], "errores": []},
    {"lado": "izquierda", "opciones": {}, "puntos": [], "enlaces": [], "formas": [],
     "errores": [{"nivel": "Error", "elemento": "L1", "mensaje": "End Point 'P99' does not exist."}]}]}


def preparar(tmp_path, monkeypatch, exe=True):
    pkt = tmp_path / "pieza.pkt"
    pkt.write_bytes(b"PK")
    if exe:
        falso = tmp_path / "ComprobarPkt.exe"
        falso.write_bytes(b"")
        monkeypatch.setenv("ARBA_COMPROBAR_PKT", str(falso))
    else:
        monkeypatch.setenv("ARBA_COMPROBAR_PKT", str(tmp_path / "no_existe.exe"))
    return str(pkt)


def test_lee_el_json_y_resume(tmp_path, monkeypatch):
    pkt = preparar(tmp_path, monkeypatch)
    llamadas = []

    def ejecutar(args, **kw):
        llamadas.append(args)
        return Resultado(json.dumps(SALIDA).encode("utf-8"), returncode=1)

    r = cp.comprobar(pkt, "ambos", ejecutar)
    assert llamadas[0][1:] == [pkt, "--lado", "ambos"]
    assert r["codigo_salida"] == 1 and len(r["ejecuciones"]) == 2
    assert r["resumen"][0] == "derecha (Acabado=Plano): 4 puntos, 4 enlaces, 1 formas; sin errores"
    assert "Error: L1: End Point 'P99' does not exist." in r["resumen"][1]


def test_errores_claros(tmp_path, monkeypatch):
    pkt = preparar(tmp_path, monkeypatch, exe=False)
    assert "No está compilado el comprobador" in cp.comprobar(pkt)["error"]
    assert "No existe el archivo" in cp.comprobar(str(tmp_path / "nada.pkt"))["error"]
    pkt = preparar(tmp_path, monkeypatch)
    assert "'lado'" in cp.comprobar(pkt, "arriba")["error"]
    r = cp.comprobar(pkt, "ambos", lambda *a, **k: Resultado(b"basura", b"fallo grave", 2))
    assert r["ok"] is False and "fallo grave" in r["error"]

    def lento(*a, **k):
        raise subprocess.TimeoutExpired("x", 1)

    assert "no terminó" in cp.comprobar(pkt, "ambos", lento)["error"]
