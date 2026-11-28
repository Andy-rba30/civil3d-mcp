# Validación de ArbaMcp 1.24.0: generar y comprobar PKT

Ya validado en la PC del dueño el 28/11/2026 (ver `miembros_por_verificar_civil3d.md`, sección 1.24.0). Para repetirlo:

1. `dotnet build herramientas-dev\ComprobarPkt -c Release` (necesita Subassembly Composer 2027).
2. Civil 3D con un dibujo de prueba guardado y el puente reiniciado (para que aparezca `comprobar_pkt`).
3. `generar_pkt` con una pieza sencilla (una losa: 4 puntos, 4 enlaces y una forma) → respuesta con `ruta` y `clase`.
   Con un enlace a un punto que no existe → error con «no existe antes en este camino del flujo» y sin archivo.
4. `comprobar_pkt` con esa ruta → `ok: true`, `resumen` con «4 puntos, 4 enlaces, 1 formas; sin errores» en los dos lados.
5. Abrir el `.pkt` en Subassembly Composer → carga sin errores y la vista previa dibuja la pieza.
6. `crear_ensamblaje` con una pieza `pkt` → `no_coincide: []`.
7. Con una pieza con listas: `comprobar_pkt` da una ejecución por lado y por opción.

Informe en `herramientas-dev/informes/informe_validacion_124_<AAAAMMDD>.md`.
