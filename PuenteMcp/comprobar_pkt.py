"""comprobar_pkt (1.24.0): ejecuta un .pkt de Subassembly Composer con el motor de Composer, sin abrir su ventana, por
medio de herramientas-dev/ComprobarPkt (un programa .NET Framework 4.7.2 que usa las DLL de Composer instaladas), y
devuelve su JSON: por cada lado y cada combinación de opciones de sus listas, los puntos (desplazamiento, cota, códigos,
auxiliar), enlaces, formas y errores de Composer. Funciona con Civil 3D cerrado.
"""
import json
import os
import subprocess

CARPETA = os.path.dirname(os.path.abspath(__file__))
EXE_POR_DEFECTO = os.path.join(CARPETA, "..", "herramientas-dev", "ComprobarPkt", "bin", "Release", "net472", "ComprobarPkt.exe")
TIEMPO_MAXIMO = 120


def ruta_exe() -> str:
    """ARBA_COMPROBAR_PKT o el programa compilado del repositorio."""
    return os.path.abspath(os.environ.get("ARBA_COMPROBAR_PKT") or EXE_POR_DEFECTO)


def comprobar(ruta: str, lado: str = "ambos", ejecutar=subprocess.run) -> dict:
    """Devuelve el JSON del comprobador como dict, o {"ok": False, "error": ...} con lo que hay que arreglar."""
    if not ruta or not os.path.isfile(ruta):
        return {"ok": False, "error": f"No existe el archivo '{ruta}'."}
    if lado not in ("ambos", "derecha", "izquierda"):
        return {"ok": False, "error": "'lado' debe ser ambos, derecha o izquierda."}
    exe = ruta_exe()
    if not os.path.isfile(exe):
        return {"ok": False, "error": f"No está compilado el comprobador ({exe}). Compílalo con: "
                                      "dotnet build herramientas-dev\\ComprobarPkt -c Release (necesita Subassembly Composer 2027 instalado), "
                                      "o pon su ruta en la variable ARBA_COMPROBAR_PKT."}
    try:
        r = ejecutar([exe, ruta, "--lado", lado], capture_output=True, timeout=TIEMPO_MAXIMO)
    except subprocess.TimeoutExpired:
        return {"ok": False, "error": f"El comprobador no terminó en {TIEMPO_MAXIMO} s (¿un bucle en el flujo?)."}
    salida = (r.stdout or b"").decode("utf-8", errors="replace").strip()
    try:
        datos = json.loads(salida.splitlines()[-1]) if salida else {}
    except (json.JSONDecodeError, IndexError):
        datos = {}
    if not datos:
        error = (r.stderr or b"").decode("utf-8", errors="replace").strip() or salida
        return {"ok": False, "error": f"El comprobador no devolvió JSON (código {r.returncode}): {error[:1500]}"}
    datos["codigo_salida"] = r.returncode
    datos["resumen"] = resumen(datos)
    return datos


def resumen(datos: dict) -> list:
    """Una línea por ejecución: lado, opciones, cuántos puntos, enlaces y formas, y los errores."""
    lineas = []
    for e in datos.get("ejecuciones", []):
        opciones = ", ".join(f"{k}={v}" for k, v in (e.get("opciones") or {}).items())
        errores = [f"{x.get('nivel')}: {x.get('elemento')}: {x.get('mensaje')}" for x in e.get("errores", [])]
        lineas.append(f"{e.get('lado')}{' (' + opciones + ')' if opciones else ''}: {len(e.get('puntos', []))} puntos, "
                      f"{len(e.get('enlaces', []))} enlaces, {len(e.get('formas', []))} formas"
                      + (f"; {len(errores)} aviso(s)/error(es): " + " | ".join(errores) if errores else "; sin errores"))
    return lineas
