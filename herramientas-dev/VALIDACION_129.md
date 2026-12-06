# Validación de ArbaMcp 1.29.0: intersecciones a nivel (acuerdos de esquina) con la DG-2018 (30/11/2026)

Qué cambia:

- **`interseccion` (plugin, nueva):** intersección a nivel de dos ejes. La API de Civil 3D no crea el objeto
  Intersección, así que la herramienta crea los **acuerdos de esquina** como alineamientos conectados
  (`Alignment.CreateConnectedAlignment`) y su perfil. Acciones:
  - `proponer` (solo lee): cruce, ángulo, esquinas, radios, conexiones, giro real, triángulos de visibilidad y pendientes
    de 502.12;
  - `crear` (escritura, una entrada de Deshacer): antes de confirmar mide cada acuerdo (bordes, tangencia, radios y giro)
    y, si algo no cuadra, no escribe nada;
  - `listar` (solo lee).
- **`interseccion` con la norma (puente):** con `vehiculo_diseno` (VL, VP o VA, o un código de vehículo) o
  `trafico_por_tipo`:
  - los radios de la **Tabla 502.02**, sin interpolar: entre dos filas, la del ángulo mayor, con aviso;
  - o de la 502.04 con `velocidad_giro` > 15 km/h;
  - la Dp de la Tabla 205.01 para el triángulo de visibilidad;
  - la comprobación de 502.12 con `control` (pare o ceda);
  - los avisos de 502.05 (carriles de deceleración), 502.07 (curvas de enlace) y 502.03.03 (ángulo de menos de 60°).

Nada de esto se probó en Civil 3D: se escribió en la nube, sin las DLL de Autodesk, con pruebas contra un plugin falso, y
pasó una auditoría independiente (`herramientas-dev/informes/auditoria_127_20261130.md`). Los miembros de los
alineamientos conectados están **por verificar** (tabla de miembros, sección 1.29.0). Por eso el **paso 0** va primero:
prueba la API sola, con `ejecutar_codigo`, antes de crear nada con la herramienta.

## Requisitos

- Plugin 1.29.0 instalado (`ArbaMcp\instalar.ps1` con Civil 3D cerrado) y el puente reiniciado (`cd PuenteMcp; uv
  sync`). `ping` debe responder `"version": "1.29.0"`.
- `MEMORIA_FIRMA_DIR` apuntando a `memoria-firma` actualizado (`git pull`): la base `normas\tablas\dg2018.sqlite` debe
  ser la **versión 1.4** de la extracción (con las Tablas 502.02 a 502.07).
- `ARBA_MCP_CODIGO=1` para el paso 0 (y reiniciar Civil 3D si no estaba).
- Una **copia** de un dibujo de prueba genérico (nunca uno de obra), por ejemplo `C:\Proyectos\prueba_129.dwg`, en
  metros, con:
  - `Eje 1` y `Eje 2`, rectos, de unos 300 m, que se cruzan **a 90°** cerca de su mitad, con las rasantes `Rasante 1`
    (casi plana en el cruce) y `Rasante 2` (5 % de subida en el cruce, en el sentido de sus progresivas);
  - `Eje 3`, recto, que cruza a `Eje 1` **a 60°**;
  - `Eje 4`, que **empieza en el eje** de `Eje 1` (no en su borde: tiene que tocar el eje para que haya cruce) y se aleja
    unos 150 m (una T);
  - si se puede, `Eje 5`: un eje **curvo** (radio de unos 150 m) que cruce a `Eje 2` (para el paso 13).

## Reglas

- `proponer` y `listar` **solo leen**: ninguna entrada en el menú Deshacer, ningún archivo nuevo en `backups\` y una
  línea por llamada en `mcp_log.jsonl`.
- Cada `crear` real: **una** entrada en el menú Deshacer («Grupo de comandos») y una copia en `backups\`.
- Entre una escritura y su `_.UNDO 1` no hagas zoom ni encuadre.
- Si un paso **DECISIVO** falla, para y copia la respuesta literal y las líneas de `mcp_log.jsonl` (`Get-Content
  -Encoding UTF8 mcp_log.jsonl | Select-Object -Last 3`).

## Pasos

0. **(DECISIVO) La API sola, con `ejecutar_codigo`** (lo que la nube no pudo probar).

   a. **Los tipos de curva.** `interseccion` `{"accion": "listar"}`. Esperado: `n: 0` y `tipos_curva_api` con los
      nombres de `CurbReturnCurveGroupType`. **Cópialos literales al informe** y apunta cuál es la curva simple y cuál
      la de tres centros.

   b. **Dos esquinas, dos sentidos.** `interseccion` `{"accion": "proponer", "principal": "Eje 1", "secundaria": "Eje 2",
      "media_calzada_principal": 3.6, "media_calzada_secundaria": 3.0, "radio": 15}`. Copia al informe, de **dos**
      esquinas, una con `entrada.sentido: "adelante"` y otra con `"atras"`:
      - `entrada.eje` y `salida.eje`;
      - `conexion_entrada.pk` y `.desplazamiento`;
      - `conexion_salida.pk` y `.desplazamiento`.

   c. **El acuerdo de una esquina.** `ejecutar_codigo`, primero con `simular: true` y después real, con este guion.
      Sustituye:
      - `<EJE_ENTRADA>`, `<PK_ENTRADA>` y `<OFF_ENTRADA>` por los datos de la entrada de la primera esquina de 0.b;
      - `<EJE_SALIDA>`, `<PK_SALIDA>` y `<OFF_SALIDA>` por los de su salida;
      - `<TIPO>` por la curva simple de 0.a.

   ```csharp
   var eIn = F.Alineamiento("<EJE_ENTRADA>");
   var eOut = F.Alineamiento("<EJE_SALIDA>");
   var p = new Autodesk.Civil.DatabaseServices.ConnectedAlignmentParams();
   p.IncomingParentAlignmentId = eIn;
   p.IncomingParentAlignmentStation = <PK_ENTRADA>;
   p.OutgoingParentAlignmentId = eOut;
   p.OutgoingParentAlignmentStation = <PK_SALIDA>;
   p.OffsetIn = <OFF_ENTRADA>;
   p.OffsetOut = <OFF_SALIDA>;
   p.CurveRadius = 15.0;
   p.CurveGroupType = (Autodesk.Civil.CurbReturnCurveGroupType)Enum.Parse(typeof(Autodesk.Civil.CurbReturnCurveGroupType), "<TIPO>");
   var padreIn = F.Abrir<Autodesk.Civil.DatabaseServices.Alignment>(eIn);
   var padreOut = F.Abrir<Autodesk.Civil.DatabaseServices.Alignment>(eOut);
   var id = Autodesk.Civil.DatabaseServices.Alignment.CreateConnectedAlignment("Acuerdo prueba", padreIn.SiteId,
       padreIn.LayerId, padreIn.StyleId, ObjectId.Null, p);
   var a = F.Abrir<Autodesk.Civil.DatabaseServices.Alignment>(id);
   double xi = 0, yi = 0, xf = 0, yf = 0, s1 = 0, o1 = 0, s2 = 0, o2 = 0;
   a.PointLocation(a.StartingStation, 0, ref xi, ref yi);
   a.PointLocation(a.EndingStation, 0, ref xf, ref yf);
   padreIn.StationOffset(xi, yi, ref s1, ref o1);
   padreOut.StationOffset(xf, yf, ref s2, ref o2);
   var info = a.ConnectedAlignmentInfo;
   var entidades = new List<string>();
   for (int i = 0; i < a.Entities.Count; i++) { var en = a.Entities.GetEntityByOrder(i); entidades.Add(en.GetType().Name + " (" + en.SubEntityCount + ")"); }
   return new { a.Name, a.Length, conectado = a.IsConnectedAlignment, info = info?.GetType().Name,
                inicio_sobre_entrada = new { pk = s1, desplazamiento = o1 }, final_sobre_salida = new { pk = s2, desplazamiento = o2 },
                off_in = info?.OffsetIn, off_out = info?.OffsetOut,
                solape_in = info?.ConnectionOverlapLengthIn, solape_out = info?.ConnectionOverlapLengthOut, entidades };
   ```

      Esperado: `conectado: true`, `info: "ConnectedAlignmentArcInfo"`, y el inicio sobre la entrada y el final sobre la
      salida con los desplazamientos pedidos (±0,05). **Copia la respuesta entera** y anota:
      - si el acuerdo quedó en la esquina buscada (dibújalo);
      - si `inicio_sobre_entrada.pk` y `final_sobre_salida.pk` coinciden con `<PK_ENTRADA>` y `<PK_SALIDA>` o con otro
        punto (con los solapes);
      - si `ObjectId.Null` valió como conjunto de etiquetas (si no, el error literal: el plugin no lo usa, pasa el de la
        configuración);
      - si queda **una** entrada en el menú Deshacer y si un `_.UNDO 1` lo quita;
      - si la lista blanca de `ejecutar_codigo` rechazó algún miembro (el mensaje literal).

   d. **La otra esquina y el signo.** Quita el acuerdo con `_.UNDO 1` y repite 0.c con la **segunda** esquina de 0.b (la
      de entrada «atrás»). Si alguna de las dos sale en otra esquina o del lado contrario, repite esa esquina:
      - con los dos desplazamientos **sin signo** (positivos);
      - con el signo de la entrada cambiado si su `entrada.sentido` es «adelante» (la convención «circulación»).

      Anota cuál de las tres vale en las dos esquinas: **progresivas** (la de 0.b tal cual), **circulacion** o
      **sin_signo**. Es el valor de `convencion_desplazamiento` para los pasos siguientes (por defecto, progresivas).

   e. **Tres centros.** Repite 0.c con la curva de tres centros de 0.a, sin `CurveRadius` y con `ArcInRadius` 36,
      `ArcMiddleRadius` 12, `ArcOutRadius` 36, `ArcInLength` y `ArcOutLength` 8,067 (36 × acos(1 − 0,6/24) en radianes).
      Copia la respuesta (`info` debería ser `ConnectedAlignmentCCCInfo`, y `entidades` dice si los tres arcos llegan
      como entidades o como subentidades).

   Con este informe se corrige en la misma rama lo que haga falta antes de seguir.

1. `ping`: `"version": "1.29.0"`. `tools/list` del puente: aparece `interseccion` (76 herramientas en total).

2. **(DECISIVO) Proponer un cruce a 90° sin la norma.** La llamada de 0.b. Esperado:
   - `tipo: "cruce"`, `angulo_cruce` 90 (±0,5);
   - cuatro `esquinas` con `angulo_giro` 90 y `angulo_giro_real` 90 (±0,5), `tangente` 15 y `longitud` 23,562 (15 × π/2);
   - en cada conexión, `dentro_del_eje: true` y `desplazamiento` ±3,6 o ±3,0;
   - sin entrada en Deshacer.

3. **(DECISIVO) Con la norma, B2 (VP) a 90°.** Por el puente: `interseccion` `{"accion": "proponer", "principal": "Eje
   1", "secundaria": "Eje 2", "media_calzada_principal": 3.6, "media_calzada_secundaria": 3.0, "vehiculo_diseno": "B2",
   "velocidad_diseno": 60}`. Esperado:
   - `propuesta_norma.proyecto.clase_vehiculo: "VP"`;
   - en cada esquina `tabla: "T502.02"`, `angulo_tabla` 90 y `radios: {"radio": 15}`;
   - `triangulo_visibilidad` con lados de 85 m (Dp de 60 km/h, Tabla 205.01);
   - avisos de carriles de deceleración (502.05) y de curvas de enlace (502.07, A 20 m de la fila de 30 km/h de la
     T502.05, con la nota de que la tabla empieza en 30 km/h);
   - en `mcp_log.jsonl`, dos líneas de `interseccion`: la geometría y la lectura con los radios.

4. **Esviado a 60°.** Como el paso 3 con `Eje 3`. Esperado:
   - dos esquinas con `angulo_giro` 60 (VP, R 18,00);
   - dos con 120 (VP, tres centros 30-9-30 con 0,90 m).

   Anota si las conexiones de las esquinas de 120° caben en los ejes. Con un eje que cruce a menos de 60°, el aviso de
   502.03.03.

5. **Articulado.** El paso 3 con `"vehiculo_diseno": "T3S3"`: `clase_vehiculo: "VA"` y tres centros 55-18-55 con 1,80 m
   en las cuatro esquinas.

6. **T.** Con `Eje 4` de secundaria: `tipo: "T"`, dos esquinas. Si `Eje 4` sigue unos metros al otro lado del eje de
   `Eje 1`, aviso de «cola» de menos de 10 m y sigue siendo una T.

7. **(DECISIVO) Crear simulado y real.** El paso 3 con `"accion": "crear", "simular": true, "rasante_principal": "Rasante
   1", "rasante_secundaria": "Rasante 2"` (y `convencion_desplazamiento` si en 0.d salió otra). Esperado:
   - en la simulación, `despues.acuerdos` con cuatro nombres `Eje 1 x Eje 2 - Esquina <n>`, sin copia ni entrada en
     Deshacer;
   - después la real (sin `simular`), con la aprobación del dueño: **una** entrada en el menú Deshacer, una copia en
     `backups\`, `despues.existen: true`;
   - en `despues.detalle`, cada acuerdo con `conectado: true`, `curvas` con 15 (±0,01), `giro_medido` 90 (±2) y un
     perfil `<acuerdo> - Rasante` con 2 PVI.

   En el Prospector aparecen los cuatro alineamientos con su perfil; dibújalos: cada uno en su esquina, tangente a los
   dos bordes. Si responde «no quedó donde se pidió», copia el error entero (dice qué medida falló: borde, tangencia,
   radio o giro, y si salió al revés o del lado contrario). En ese caso no debe quedar nada en el dibujo; mira si quedó
   una entrada vacía «Grupo de comandos» en el menú Deshacer y anótalo.

8. **`listar`.** `interseccion` `{"accion": "listar"}`: los cuatro acuerdos con `eje_entrada`, `eje_salida`,
   `desplazamiento_entrada`/`salida`, `radio`, `curvas`, `giro_medido`, `perfiles` y `descripcion` con
   `parametros_norma`.

9. **(DECISIVO) Deshacer.** Sin zoom: un `_.UNDO 1` quita los cuatro acuerdos y sus perfiles (`listar` da `n: 0`).

10. **Pendientes de 502.12.** El paso 3 con las dos rasantes y `"control": "pare"`. Con `Rasante 1` llana, `Rasante 2`
    al 5 % y bombeo 2 %, el carril prolongado de la principal baja un 2 % hacia las dos ramas de la secundaria. Esperado:
    - en la rama hacia la que sube la secundaria (+5 %), una diferencia de 7 %, «No cumple» (4 %, R502.12-1), con su
      aviso;
    - en la otra (−5 %), 3 %, «Cumple».

    Con `"control": "ceda"`, las dos «No cumple» (0,5 %, R502.12-2). Compara las pendientes con Civil 3D (perfil de
    `Eje 2` a unos 5 m del borde de la principal). Si `Eje 1` tiene peralte en el cruce, sale «No comprobado (peralte en
    la principal)» con aviso.

11. **Velocidad de giro.** El paso 3 con `"velocidad_giro": 30, "peralte_giro": 8`. Esperado:
    - `tabla: "T502.04"`, R 20 m;
    - el aviso de que la 502.04 es de intersecciones canalizadas (sin isla en esta versión);
    - sin el aviso de carriles de deceleración.

    Con `velocidad_diseno` 100 y `velocidad_giro` 65: aviso de 502.07 con A 70 m (la última fila de la T502.05).

12. **Errores sin tocar nada.**
    - `crear` con un radio que no cabe (por ejemplo 200 m en un eje de 300 m): error «cae fuera del eje», sin copia ni
      entrada en Deshacer.
    - Con un `estilo` que no existe: error con la lista, también con `simular`.
    - Con la norma y `"radio": 12`: error «no pases 'radio'», sin llamar a Civil 3D (ninguna línea nueva en
      `mcp_log.jsonl`).
    - Sin `vehiculo_diseno` ni tráfico pero con `velocidad_diseno`: `faltan` con `vehiculo_diseno`.
    - `"solo_esquinas": [9]`: `faltan` con las esquinas que hay.

13. **Eje curvo (si hay `Eje 5`).** `proponer` con `Eje 2` y `Eje 5` y `"radio": 15`: `angulo_giro_real` distinto de
    `angulo_giro` en alguna esquina, con aviso. Con la norma, `propuesta_norma.esquinas[n].angulo_giro` es el real y
    `mcp_log.jsonl` tiene una tercera lectura si cambió la fila. `crear` simulado y real: los acuerdos tangentes a los
    dos bordes (dibújalos), sin error de longitud.

Informe en `herramientas-dev/informes/informe_validacion_129_<AAAAMMDD>.md`, con:
- las listas literales del paso 0.a;
- lo anotado en 0.b a 0.e: progresivas, desplazamientos, la convención que vale, el conjunto de etiquetas, las entidades
  y el Deshacer;
- la respuesta literal de cada paso decisivo;
- las líneas de `mcp_log.jsonl` copiadas del archivo;
- lo que no coincida, para corregirlo en la misma rama.
