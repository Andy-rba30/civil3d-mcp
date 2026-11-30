# Plan de la 1.27.0: intersecciones a nivel con acuerdos de esquina por API (30/11/2026)

Pedido del dueño (30/11/2026): meter en el MCP la creación de intersecciones, que en Civil 3D se hace con un asistente
de cuadros de diálogo. El dueño pidió no preguntarle por el plan y **contrastarlo con la norma** (DG-2018, sección 502).
Antes de programar, según CLAUDE.md (regla 3), este plan espera su visto bueno al volver; nada de lo de aquí está
programado todavía.

## 1. Qué permite la API (catálogo de Civil 3D 2027 en `memoria-firma`)

- El objeto `Intersection` existe pero **solo se lee** (`listar_intersecciones`): no tiene ningún método para crearlo.
  El asistente «Crear intersección» no se puede manejar con `ejecutar_comando` (es todo cuadros de diálogo).
- Sí existe **`Alignment.CreateConnectedAlignment(nombre, sitio, capa, estilo, etiquetas, ConnectedAlignmentParams)`**
  (estático; devuelve el `ObjectId`). Es el eje que une dos ejes con una curva: el **acuerdo de esquina**.
  `ConnectedAlignmentParams` trae: `IncomingParentAlignmentId` y `IncomingParentAlignmentStation` (eje y progresiva de
  entrada), `OutgoingParentAlignmentId` y `OutgoingParentAlignmentStation` (de salida), `OffsetIn` y `OffsetOut`
  (desplazamientos: el borde de cada vía), `CurveGroupType` (`CurbReturnCurveGroupType`: curva simple, con espirales o
  de tres centros), `CurveRadius`, `ArcInRadius`/`ArcMiddleRadius`/`ArcOutRadius` y sus longitudes (tres centros),
  `SpiralInLength`/`SpiralOutLength`/`SpiralDefinition` (espirales), `ConnectionOverlapLengthIn/Out` y `GreaterThan180`.
  El eje creado trae `IsConnectedAlignment` y `ConnectedAlignmentInfo` (`ConnectedAlignmentArcInfo`, `...SCSInfo`,
  `...CCCInfo`) para releerlo.
- **No se conocen** los valores del enumerado `CurbReturnCurveGroupType` (el catálogo no los trae) ni cómo se comporta
  `CreateConnectedAlignment` en el dibujo. Por eso el **paso 0** se hace en Civil 3D antes de programar nada (sección 4).
- Lo demás ya existe en el MCP: bordes de calzada (`crear_bordes_calzada`), rasantes (`crear_rasante`), corredores y
  regiones (`crear_corredor`, `regiones`), objetivos (`asignar_objetivos`), superficies (`superficie`), cruce de dos ejes
  (`interseccion_ejes`) y el vehículo de diseño desde el tráfico (1.26.0).

Una intersección hecha así **no aparece como objeto «Intersección» del Prospector**: son piezas con nombres ordenados
(«I1 - Esquina NE»...). No se edita con las herramientas de intersección de Civil 3D. Las glorietas siguen sin API
(receta `docs/receta_glorietas.md`).

## 2. Lo que dice la norma y cómo entra en la herramienta

| DG-2018 | Qué dice (texto literal o resumen fiel) | Cómo lo aplica la herramienta |
|---|---|---|
| **502.01 / Tabla 502.01** | Tipos básicos de intersección a nivel | Solo intersecciones de dos ejes (en T, en cruz o esviadas); rotondas fuera (502.13 → receta de glorietas) |
| **502.02.01** | «Preferencia de los movimientos más importantes … debe especificarse la(s) vía(s) principales y secundarias» | Parámetros `principal` y `secundaria` obligatorios: la secundaria es la que se adapta (perfil, 502.12) |
| **502.02.01** | «Las intersecciones en ángulo recto, por lo general son las que proporcionan mayor seguridad»; Figura 502.05, criterios para cruces perpendiculares | Se calcula el ángulo de cruce; si se aleja de 90°, **aviso** con la Figura 502.05 (no se cambia el eje: lo decide el proyectista) |
| **502.02.01** | «No debe proyectarse grandes áreas pavimentadas» | Los radios por defecto son los **mínimos** de la tabla que toque; uno mayor solo si el usuario lo pide |
| **502.03.02** | «El triángulo mínimo de visibilidad seguro, corresponde a la zona que tiene como lado sobre cada camino, una longitud igual a la distancia de visibilidad de parada» | Se devuelven los vértices del triángulo de cada cuadrante con Dp de la T205.01 para la V de cada vía; **no se comprueba** que esté libre de obstáculos (va a `no_comprobado`) |
| **502.05 / Tabla 502.02** | Radios mínimos en intersecciones **sin canalizar**, «referidos al borde interior del pavimento», para giro «hasta 15 Km/h», por **vehículo tipo (VL, VP, VA)** y **ángulo de giro** (25° a 180°): curva circular o compuesta de tres centros simétrica (radios y desplazamiento); donde la circular sale «------» no vale y hace falta la de tres centros | El radio por defecto de cada esquina sale de esta tabla: vehículo tipo del proyecto (VL, VP o VA; ver la fila siguiente) y ángulo de giro de esa esquina. Circular si la tabla la da; si no, **tres centros** (`CurveGroupType` de tres centros con `ArcInRadius`, `ArcMiddleRadius` y `ArcOutRadius`). El acuerdo va en el **borde del pavimento** (`OffsetIn`/`OffsetOut` = media calzada de cada vía, o los bordes de `crear_bordes_calzada`). Un ángulo que no está en la tabla **no se interpola** (como en el resto del MCP): se toma la fila más exigente de las dos vecinas, con aviso. La tabla dice que estos mínimos van «siempre que se consideren carriles de deceleración»: **aviso** |
| **502.08.01** (casos A, B, C) | VL = vehículos ligeros; VP = camiones o buses; VA = vehículos articulados. Caso B: VP entre el 5 % y el 25 %; caso C: VP más del 25 % y/o VA «circulan normalmente» | El vehículo tipo sale del vehículo de diseño de la 1.26.0 (`vehiculo_diseno` o `trafico_por_tipo`): VL → VL; rígidos de la T202.01 y del RNV (B2, B3-1, B4-1, C2, C3) → **VP**; articulados (T2S1, T3S3, C2R1, BA-1, T3S2S2...) → **VA**. Con `trafico_por_tipo` se dice además el caso A, B o C (sirve para el ancho de los ramales, fase 2) |
| **502.06 / Tabla 502.03** | Giros mínimos en intersecciones **canalizadas**: tres centros, ancho del ramal y tamaño de la isla, por vehículo y ángulo | Fase 2 (canalizadas con islas). En la 1.27.0, si se pide `canalizada`, se responde con los valores de la tabla y sin crear islas |
| **Tabla 502.04** | Radios mínimos en intersecciones canalizadas por velocidad de giro (25 a 65 km/h), con peralte 0 % y 8 % («Radio mínimo < 15: no aceptable … salvo en curvas de tres centros») | Si el usuario da `velocidad_giro` (> 15 km/h), el radio mínimo sale de esta tabla (con el peralte que diga; sin interpolar velocidades) en lugar de la 502.02 |
| **502.07 / Tablas 502.05 y 502.06** | Si se entra a un ramal desde una vía con V superior en 30 km/h o más, «es conveniente intercalar las curvas de enlace … clotoides o circulares de mayor radio» (A mínimo de la T502.05; desarrollos de la T502.06) | Se compara la V de la vía con la del giro: si la diferencia es de 30 km/h o más, **aviso** con el A de la T502.05 y, si el usuario lo pide, acuerdo con espirales (`SpiralInLength`/`SpiralOutLength`, comprobado en el paso 0) |
| **502.12 / Figura 502.28** | El perfil de la vía secundaria arranca en el plano del carril prolongado de la principal; «La pendiente inicial … deberá ser de preferencia, la del carril prolongado … podrá permitirse diferencias de inclinación de hasta 4% en el caso de condición de parada, y de 0,5% en el caso de un "CEDA EL PASO"» | El perfil de cada acuerdo sale de las cotas de los dos bordes que une (rasante de cada eje + bombeo o peralte del carril, leídos de `listar_peralte`). Con `control` = `pare` o `ceda_el_paso` se comprueba la diferencia de pendiente entre la secundaria y el carril prolongado: **4 %** o **0,5 %**, «No cumple» con su referencia si se pasa |
| **502.13** | Rotondas | Fuera: receta de glorietas |

**Tablas que faltan en la base de la norma.** `dg2018.sqlite` de `memoria-firma` no trae todavía las Tablas 502.02 a
502.07 (la consulta de `referencias` las da vacías). Como en el resto del MCP, **ningún valor de la norma se escribe en
el código**: antes de programar hay que añadirlas a la base (tarea de `memoria-firma`, en su propia sesión, con su
procedimiento y su validador). Valores leídos del PDF para esa tarea, como control: Tabla 502.02 a 90°, VL 9,00 m
circular; VP 15,00 m; VA solo tres centros 55,0–18,0–55,0 con 1,80 m de desplazamiento (pág. 221). Tabla 502.04, p = 0 %:
15, 25, 40, 55, 75, 100, 130, 170 y 210 m para 25 a 65 km/h (pág. 225).

## 3. La herramienta: `interseccion` (una sola, con acciones, como `regiones` y `superficie`)

- **`accion: "proponer"`** (solo lee): con `principal`, `secundaria` y los datos del proyecto, calcula el punto de cruce
  (`interseccion_ejes`), el ángulo, los cuatro cuadrantes (o dos en una T) con su ángulo de giro, el vehículo tipo (VL,
  VP o VA), el radio o los tres centros de cada esquina con su fila de la Tabla 502.02 (o 502.04), las progresivas de
  entrada y salida en cada eje, el perfil de cada acuerdo con la comprobación de 502.12, los triángulos de visibilidad
  (502.03.02) y los avisos (ángulo, carriles de deceleración, curvas de enlace de 502.07). No crea nada.
- **`accion: "crear"`** (escritura, con `simular`): crea los acuerdos de esquina con `CreateConnectedAlignment` y su
  rasante (`Profile.CreateByLayout`, como `crear_rasante`), todo en **una transacción y una entrada de Deshacer**, por el
  camino de siempre (`Escritura.CrearObjeto`: comprobaciones previas, copia, relectura). Relee cada acuerdo
  (`IsConnectedAlignment`, `ConnectedAlignmentInfo`, radio, longitud, progresivas de conexión) y verifica radios y
  cotas; si algo no cuadra, error sin reintentar. Nombres `<nombre> - Esquina <cuadrante>`; nunca borra ni recrea ejes.
- **`accion: "listar"`** (solo lee): los acuerdos de esquina del dibujo (`IsConnectedAlignment`) con sus padres,
  progresivas, radios y perfiles.
- En el **puente**, como `crear_bordes_calzada`: con `velocidad_diseno`, `vehiculo_diseno` o `trafico_por_tipo` lee las
  tablas de la 502 de la base de la norma y propone los radios; sin ellos, el usuario da los radios. Lógica sin AutoCAD
  en `ArbaMcp.Nucleo/Interseccion.cs` (geometría: cruce, cuadrantes, ángulos, progresivas de conexión, triángulos) con
  pruebas xUnit; norma en `PuenteMcp/norma_interseccion.py` con pytest.

**Fase 2 (1.28.0, después de validar la 1.27.0):** el corredor de la zona de cruce (regiones por tramo y objetivos de los
carriles hacia los acuerdos, con las herramientas que ya existen), las canalizadas con islas (Tabla 502.03), los anchos
de ramal (Tabla 502.07, casos A/B/C) y los carriles de cambio de velocidad (502.09).

## 4. Paso 0, en Civil 3D, antes de programar (con `ejecutar_codigo`)

Con `ARBA_MCP_CODIGO` activo, en una **copia** de un dibujo de prueba con dos ejes que se cruzan (`Eje 1`, `Eje 2`):

**0.a (solo lectura):** los valores de los enumerados. `ejecutar_codigo` con `solo_lectura: true`:

```csharp
return new {
    grupo = Enum.GetNames(typeof(Autodesk.Civil.CurbReturnCurveGroupType)),
    espiral = Enum.GetNames(typeof(Autodesk.Civil.SpiralType))
};
```

Esperado: dos listas de nombres. Cópialas literales al informe (si la lista blanca rechaza `Enum.GetNames`, copia el
mensaje: hay que ampliarla para este paso).

**0.b (escritura, primero `simular: true`):** un acuerdo de esquina de radio 15 m. Cambia `<pk1>` y `<pk2>` por las
progresivas de cada eje unos 20 m antes y después del cruce (las da `interseccion_ejes`), y `<TIPO>` por el nombre de la
curva simple que salió en 0.a:

```csharp
var e1 = F.Alineamiento("Eje 1");
var e2 = F.Alineamiento("Eje 2");
var p = new Autodesk.Civil.DatabaseServices.ConnectedAlignmentParams();
p.IncomingParentAlignmentId = e1;
p.IncomingParentAlignmentStation = <pk1>;
p.OutgoingParentAlignmentId = e2;
p.OutgoingParentAlignmentStation = <pk2>;
p.OffsetIn = 3.6;
p.OffsetOut = 3.6;
p.CurveRadius = 15.0;
p.CurveGroupType = (Autodesk.Civil.CurbReturnCurveGroupType)Enum.Parse(typeof(Autodesk.Civil.CurbReturnCurveGroupType), "<TIPO>");
var padre = F.Abrir<Autodesk.Civil.DatabaseServices.Alignment>(e1);
var id = Autodesk.Civil.DatabaseServices.Alignment.CreateConnectedAlignment("Acuerdo prueba", padre.SiteId,
    padre.LayerId, padre.StyleId, ObjectId.Null, p);
var a = F.Abrir<Autodesk.Civil.DatabaseServices.Alignment>(id);
return new { a.Name, a.Length, a.StartingStation, a.EndingStation, tipo = a.AlignmentType.ToString(),
             conectado = a.IsConnectedAlignment, con_info = a.ConnectedAlignmentInfo != null };
```

Esperado: un eje nuevo «Acuerdo prueba», `conectado: true`, longitud del orden de 15 × el ángulo de giro en radianes.
Anota: el signo de `OffsetIn`/`OffsetOut` que deja el acuerdo en la esquina buscada (repite con −3.6 si sale en la
contraria), si `ObjectId.Null` vale como conjunto de etiquetas (si no, el error literal), si queda una sola entrada en el
menú Deshacer y si un `_.UNDO 1` lo quita. Repite con el tipo de tres centros (`ArcInRadius` 55, `ArcMiddleRadius` 18,
`ArcOutRadius` 55) y copia lo que pida.

Con ese informe se cierra la lista de miembros «por verificar» y se programa la 1.27.0.

## 5. Antes de programar (orden)

1. Paso 0 en Civil 3D (sección 4), con su informe.
2. En `memoria-firma`: añadir a `normas/tablas/dg2018.sqlite` las Tablas 502.02 a 502.07, con sus referencias, en una
   sesión propia de ese repositorio (su `CLAUDE.md`).
3. Visto bueno del dueño a este plan (regla 3).
4. Programar en la rama `tarea/11-intersecciones`: núcleo y pruebas, plugin, puente, documentos de la regla 5, versión
   1.27.0, `VALIDACION_127.md`, PR en borrador y una auditoría independiente al final, como en la 1.26.0.

## 6. Pruebas de la 1.27.0 (las que irán en `VALIDACION_127.md`)

- `proponer` en un cruce a 90° de dos ejes con vehículo B2 (VP): cuatro esquinas de 15,00 m (Tabla 502.02, 90°, VP),
  triángulos con lado Dp, sin avisos de ángulo.
- Lo mismo esviado 60°/120°: dos esquinas a 60° (VP 18,00 m circular) y dos a 120° (VP tres centros 30,0–9,0–30,0, 0,90 m),
  y el aviso de 502.02.01.
- Con un articulado (T3S3 → VA) a 90°: tres centros 55,0–18,0–55,0, desplazamiento 1,80 m.
- `crear` simulado y real: una entrada de Deshacer, copia en `backups\`, cuatro acuerdos que aparecen en `listar` y en
  el Prospector como alineamientos, radios releídos iguales a los pedidos (±0,001), y un `_.UNDO 1` que los quita.
- Perfil: con `control: "pare"` y una secundaria con 5 % de diferencia con el carril prolongado, «No cumple» (4 %,
  502.12); con `ceda_el_paso` y 0,3 %, «Cumple» (0,5 %).
- Un eje con V = 80 km/h y giro a 15 km/h: aviso de 502.07 con el A de la T502.05.
