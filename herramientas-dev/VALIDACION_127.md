# Validación de ArbaMcp 1.27.0: intersecciones a nivel (acuerdos de esquina) con la DG-2018 (30/11/2026)

Qué cambia:

- **`interseccion` (plugin, nueva):** intersección a nivel de dos ejes. La API de Civil 3D no crea el objeto
  Intersección, así que la herramienta crea los **acuerdos de esquina** como alineamientos conectados
  (`Alignment.CreateConnectedAlignment`) y su perfil. Acciones: `proponer` (solo lee: cruce, ángulo, esquinas, radios,
  conexiones, triángulos de visibilidad y pendientes de 502.12), `crear` (escritura, una entrada de Deshacer) y `listar`
  (solo lee).
- **`interseccion` con la norma (puente):** con `vehiculo_diseno` (VL, VP o VA, o un código de la T202.01) o
  `trafico_por_tipo`, los radios de la **Tabla 502.02** (o de la 502.04 con `velocidad_giro` > 15 km/h), la Dp de la
  Tabla 205.01 para el triángulo de visibilidad, la comprobación de 502.12 con `control` (pare o ceda) y los avisos de
  502.05 (carriles de deceleración) y 502.07 (curvas de enlace).

Nada de esto se probó en Civil 3D: se escribió en la nube, sin las DLL de Autodesk, con pruebas contra un plugin falso.
Los miembros de los alineamientos conectados están **por verificar** (tabla de miembros, sección 1.27.0). Por eso el
**paso 0** va primero: prueba la API sola, con `ejecutar_codigo`, antes de usar la herramienta.

## Requisitos

- Plugin 1.27.0 instalado (`ArbaMcp\instalar.ps1` con Civil 3D cerrado) y el puente reiniciado (`cd PuenteMcp; uv
  sync`). `ping` debe responder `"version": "1.27.0"`.
- `MEMORIA_FIRMA_DIR` apuntando a `memoria-firma` actualizado (`git pull`): la base `normas\tablas\dg2018.sqlite` debe
  ser la **versión 1.4** de la extracción (con las Tablas 502.02 a 502.07).
- `ARBA_MCP_CODIGO=1` para el paso 0 (y reiniciar Civil 3D si no estaba).
- Una **copia** de un dibujo de prueba genérico (nunca uno de obra), por ejemplo `C:\Proyectos\prueba_127.dwg`, en
  metros, con:
  - `Eje 1` y `Eje 2`, rectos, de unos 300 m, que se cruzan **a 90°** cerca de su mitad, con las rasantes `Rasante 1` y
    `Rasante 2` (la de `Eje 2` con una pendiente del 5 % en el cruce y la de `Eje 1` casi plana);
  - `Eje 3`, recto, que cruza a `Eje 1` **a 60°**;
  - `Eje 4`, que **empieza** en el borde de `Eje 1` (una T).

## Reglas

`proponer` y `listar` **solo leen**: ninguna entrada en el menú Deshacer ni archivo nuevo en `backups\`, y una línea por
llamada en `mcp_log.jsonl`. Cada `crear` real: **una** entrada en el menú Deshacer («Grupo de comandos») y una copia en
`backups\`. Entre una escritura y su `_.UNDO 1` no hagas zoom ni encuadre. Si un paso **DECISIVO** falla, para y copia
la respuesta literal y las líneas de `mcp_log.jsonl` (`Get-Content -Encoding UTF8 mcp_log.jsonl | Select-Object -Last
3`).

## Pasos

0. **(DECISIVO) La API sola, con `ejecutar_codigo`** (lo que la nube no pudo probar).

   a. `ejecutar_codigo` con `solo_lectura: true`:

   ```csharp
   return new {
       grupo = Enum.GetNames(typeof(Autodesk.Civil.CurbReturnCurveGroupType)),
       espiral = Enum.GetNames(typeof(Autodesk.Civil.SpiralType))
   };
   ```

   Esperado: dos listas de nombres. **Cópialas literales al informe.** Si la lista blanca rechaza `Enum.GetNames`,
   copia el mensaje.

   b. Con `simular: true` y después real: un acuerdo de radio 15 m. Cambia `<pk1>` y `<pk2>` por las progresivas de cada
   eje unos 20 m después del cruce (las da `interseccion_ejes` con `Eje 1` y `Eje 2`: `pk_a + 20` y `pk_b + 20`), y
   `<TIPO>` por el nombre de la curva simple que salió en 0.a:

   ```csharp
   var e1 = F.Alineamiento("Eje 1");
   var e2 = F.Alineamiento("Eje 2");
   var p = new Autodesk.Civil.DatabaseServices.ConnectedAlignmentParams();
   p.IncomingParentAlignmentId = e1;
   p.IncomingParentAlignmentStation = <pk1>;
   p.OutgoingParentAlignmentId = e2;
   p.OutgoingParentAlignmentStation = <pk2>;
   p.OffsetIn = -3.6;
   p.OffsetOut = 3.6;
   p.CurveRadius = 15.0;
   p.CurveGroupType = (Autodesk.Civil.CurbReturnCurveGroupType)Enum.Parse(typeof(Autodesk.Civil.CurbReturnCurveGroupType), "<TIPO>");
   var padre = F.Abrir<Autodesk.Civil.DatabaseServices.Alignment>(e1);
   var id = Autodesk.Civil.DatabaseServices.Alignment.CreateConnectedAlignment("Acuerdo prueba", padre.SiteId,
       padre.LayerId, padre.StyleId, ObjectId.Null, p);
   var a = F.Abrir<Autodesk.Civil.DatabaseServices.Alignment>(id);
   return new { a.Name, a.Length, a.StartingStation, a.EndingStation, tipo = a.AlignmentType.ToString(),
                conectado = a.IsConnectedAlignment, info = a.ConnectedAlignmentInfo?.GetType().Name };
   ```

   Esperado: un eje nuevo «Acuerdo prueba», `conectado: true`, `info` = `ConnectedAlignmentArcInfo`. **Anota**, con
   `punto_a_pk` en el inicio y el final del acuerdo (`pk_a_punto` del acuerdo en su `StartingStation` y `EndingStation`):
   - en qué esquina quedó y si su inicio está a −3,6 m de `Eje 1` y su final a +3,6 m de `Eje 2` (si quedó en la esquina
     contraria, repite con los signos cambiados y anota cuál vale: el plugin usa `signo_desplazamiento`);
   - qué son `<pk1>` y `<pk2>`: si el acuerdo empieza y termina en ellas o en otro sitio (ten en cuenta
     `ConnectionOverlapLengthIn/Out`);
   - si `ObjectId.Null` vale como conjunto de etiquetas (si no, el error literal);
   - si queda **una** entrada en el menú Deshacer y si un `_.UNDO 1` lo quita.
   - si la lista blanca de `ejecutar_codigo` rechaza algún miembro, el mensaje literal.

   Repite con el tipo de tres centros de 0.a (`ArcInRadius` 36, `ArcMiddleRadius` 12, `ArcOutRadius` 36, `ArcInLength`
   y `ArcOutLength` 8,067 (36 × acos(1 − 0,6/24) en radianes), sin `CurveRadius`) y copia lo que salga. Con este informe se corrige lo que haga falta en la
   misma rama antes de seguir.

1. `ping`: `"version": "1.27.0"`. `tools/list` del puente: aparece `interseccion` (75 herramientas en total).

2. **(DECISIVO) Proponer un cruce a 90° sin la norma.** `interseccion` `{"accion": "proponer", "principal": "Eje 1",
   "secundaria": "Eje 2", "media_calzada_principal": 3.6, "media_calzada_secundaria": 3.0, "radio": 15}`. Esperado:
   `tipo: "cruce"`, `angulo_cruce` 90 (±0,5), cuatro `esquinas` con `angulo_giro` 90, `tangente` 15 y `longitud` 23,562
   (15 × π/2), y en cada conexión `dentro_del_eje: true` y `desplazamiento` ±3,6 o ±3,0. `tipos_curva_api` con los
   nombres de 0.a. Sin entrada en Deshacer.

3. **(DECISIVO) Con la norma, B2 (VP) a 90°.** Por el puente: `interseccion` `{"accion": "proponer", "principal": "Eje
   1", "secundaria": "Eje 2", "media_calzada_principal": 3.6, "media_calzada_secundaria": 3.0, "vehiculo_diseno": "B2",
   "velocidad_diseno": 60}`. Esperado: `propuesta_norma.proyecto.clase_vehiculo: "VP"`; en cada esquina `tabla:
   "T502.02"`, `radios: {"radio": 15}` (fila de 90°, VP) y `triangulo_visibilidad` con lados de 85 m (Dp de 60 km/h,
   Tabla 205.01); avisos de carriles de deceleración (502.05) y de curvas de enlace (502.07, A 20 m de la T502.05).
   `mcp_log.jsonl`: dos líneas de `interseccion` (las dos lecturas del puente).

4. **Esviado a 60°.** Como el paso 3 con `Eje 3`: dos esquinas con `angulo_giro` 60 (VP, R 18,00) y dos con 120 (VP, tres
   centros 30-9-30 con 0,90 m). Aviso de 502.02.01 (ángulo recto, por lo general el más seguro). Anota si las
   conexiones de las esquinas de 120° caben en los ejes.

5. **Articulado.** El paso 3 con `"vehiculo_diseno": "T3S3"`: `clase_vehiculo: "VA"` y tres centros 55-18-55 con 1,80
   m en las cuatro esquinas.

6. **T.** Con `Eje 4` de secundaria: `tipo: "T"`, dos esquinas.

7. **(DECISIVO) Crear simulado y real.** El paso 3 con `"accion": "crear", "simular": true, "rasante_principal":
   "Rasante 1", "rasante_secundaria": "Rasante 2"`: `despues.acuerdos` con cuatro nombres `Eje 1 x Eje 2 - Esquina
   <n>`, sin copia ni entrada en Deshacer. Después la real (sin `simular`), con la aprobación del dueño. Esperado: **una**
   entrada en el menú Deshacer, una copia en `backups\`, `despues.existen: true` y en `despues.detalle` cada acuerdo
   con `conectado: true`, `radio` 15 (±0,001) y `curvas` con 15, y un perfil `<acuerdo> - Rasante` con 2 PVI. En el
   Prospector aparecen los cuatro alineamientos con su perfil; dibújalos: cada uno en su esquina, tangente a los dos
   bordes. Si responde «no quedó donde se pidió», copia el error entero (dice qué medida falló y si salió del lado
   contrario).

8. **`listar`.** `interseccion` `{"accion": "listar"}`: los cuatro acuerdos con `eje_entrada`, `eje_salida`,
   `desplazamiento_entrada`/`salida`, `radio` y `perfiles`, y `descripcion` con `parametros_norma`.

9. **(DECISIVO) Deshacer.** Sin zoom: un `_.UNDO 1` quita los cuatro acuerdos y sus perfiles (`listar` da `n: 0`).

10. **Pendientes de 502.12.** El paso 3 con las dos rasantes y `"control": "pare"`: en `pendientes_502_12`, la rama con
    unos 5 puntos de diferencia sale «No cumple» (4 %, R502.12-1) con su aviso; con `"control": "ceda"` y una
    secundaria de diferencia 0,3 %, «Cumple» (0,5 %, R502.12-2). Compara las pendientes con Civil 3D (perfil de `Eje 2`
    a 5 m del borde de la principal).

11. **Velocidad de giro.** El paso 3 con `"velocidad_giro": 30, "peralte_giro": 8`: `tabla: "T502.04"`, R 20 m, sin el
    aviso de carriles de deceleración; con `velocidad_diseno` 80, aviso de 502.07 con el A de la fila de 30 km/h.

12. **Errores sin tocar nada.** `crear` con un radio que no cabe (por ejemplo 200 m en un eje de 300 m): error «cae fuera
    del eje», sin copia ni entrada en Deshacer. Con la norma y `"radio": 12`: error «no pases 'radio'», sin llamar a Civil
    3D (ninguna línea nueva en `mcp_log.jsonl`). Sin `vehiculo_diseno` ni tráfico pero con `velocidad_diseno`: `faltan`
    con `vehiculo_diseno`.

Informe en `herramientas-dev/informes/informe_validacion_127_<AAAAMMDD>.md`, con las dos listas literales del paso 0.a,
lo que se anotó en 0.b (signo, progresivas, conjunto de etiquetas, Deshacer), la respuesta literal de cada paso
decisivo, las líneas de `mcp_log.jsonl` copiadas del archivo y lo que no coincida, para corregirlo en la misma rama.
