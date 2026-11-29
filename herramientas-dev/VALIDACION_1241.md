# Validación de ArbaMcp 1.24.1: peralte y sobreancho de la DG-2018 con espirales

Qué cambia: `listar_pis` lee las curvas con espirales; `aplicar_peralte` las acepta y, con la norma, desarrolla el
peralte en la espiral (302.08, Figuras 302.14 y 302.16), usa una pendiente relativa de diseño (Tabla 3-15 del Green
Book, nunca mayor que la ipmáx de la DG-2018) y, con un radio bajo el mínimo, pone el peralte máximo con aviso;
`crear_bordes_calzada` desarrolla el sobreancho en la espiral o en la transición del peralte (302.09.02), con
`sobreancho_maximo` y `longitud_vehiculo`, y admite hasta 1000 ensanchamientos.

## Requisitos

- Plugin 1.24.1 instalado (`ArbaMcp\instalar.ps1` con Civil 3D cerrado) y el puente reiniciado.
- **Copias** de dos dibujos de prueba (nunca uno de obra): A, un eje de 80 km/h con curvas SCS (clotoides de 60 m o
  más) y una curva circular grande; B, un eje de 40 km/h con muchas curvas circulares cerradas (R 15 a 120 m) y radios
  bajo el mínimo. Los dos **sin peralte**: si ya tienen, quítalo antes en Civil 3D en las copias.
- `MEMORIA_FIRMA_DIR` apuntando a `memoria-firma`.

## Reglas

Simula siempre primero (`simular: true`). No se escribe en un dibujo de obra. Si un paso decisivo falla, para y anota
la respuesta literal.

## Pasos

1. **(DECISIVO)** `listar_pis` en el eje A. Esperado: las curvas SCS salen como `tipo: "curva"` con `espiral_entrada`
   (`progresiva_ts`, `progresiva_sc`, `longitud`) y `espiral_salida` (`progresiva_cs`, `progresiva_st`, `longitud`),
   `progresiva_pc` = SC y `progresiva_pt` = CS, y `deflexion_total_grados` mayor que `deflexion_grados`. Ya no hay filas
   `AlignmentSCS` ni `AlignmentSpiral` con «tipo no soportado todavía» (salvo una espiral entre dos curvas de radio
   distinto). Compara TS, SC, CS y ST con el informe de alineamiento de Civil 3D (±0,001).
2. `aplicar_peralte` en el eje A con `velocidad_diseno` 80, los datos del proyecto (primera clase, plano, rural,
   pavimento, bombeo 2.5, `ancho_carril` 3.6) y `simular: true`. Esperado en `propuesta_norma.curvas` de una SCS:
   `con_espiral: true`, `bombeo_nivelado` (entrada) = TS, `inicio_peralte_total` = SC, `fin_peralte_total` = CS,
   `bombeo_nivelado` (salida) = ST, `fin_bombeo_normal` = TS − Lb con Lb ≤ 20 m, y `pendiente_relativa_pct` 0.5.
3. **(DECISIVO)** El mismo, sin `simular` (**probado el 29/11/2026** en una copia vaciada con `ejecutar_codigo`: 5 curvas, 37 progresivas, `verificado: true`, curvas 3 y 4 en 0 % en la inflexión). Esperado: `ok: true`, una entrada de Deshacer, y en `listar_peralte` cada
   curva SCS con sus progresivas en TS, SC, CS y ST. Si el eje tiene una curva en S con espirales, en el punto de
   inflexión los dos carriles en 0 %. Mira la vista de peralte de Civil 3D: sin dientes de sierra.
4. En el eje B (40 km/h, peralte máximo 12 %, `ancho_carril` 3.0), `aplicar_peralte` con `simular: true`. Esperado:
   las curvas bajo el radio mínimo con `no_cumple_radio_minimo: true`, el peralte máximo y un aviso «No cumple»; el
   resto con `pendiente_relativa_pct` 0.7. Con `radio_bajo_minimo: "rechazar"`, error sin escribir (como la 1.24.0).
5. `crear_bordes_calzada` en el eje A (`velocidad_diseno` 80, 2 carriles, 7.2, `vehiculo_diseno` B2) con
   `simular: true`, **después** del paso 3. Esperado: en las SCS, ensanchamiento del SC al CS con `longitud_transicion`
   = la espiral (40 si mide más); en la curva circular, del inicio al fin del peralte total con la transición del
   peralte; `lecturas.listar_peralte` presente.
6. `crear_bordes_calzada` en el eje B con `vehiculo_diseno` T3S3, `longitud_vehiculo` 12.5 y `sobreancho_maximo`
   1.8, `simular: true`. Esperado: ninguna curva pasa de 1.8 (`tope_aplicado: true` en las cerradas) y no falla por el
   número de ensanchamientos (hasta 1000).
7. **(DECISIVO)** El paso 5 sin `simular`: los bordes medidos con el sobreancho pedido (±0,005) y la transición
   `fuera` del tramo pleno. **Ya probado el 29/11/2026** en una copia: sobreancho exacto en todas las curvas; con el ajuste al límite de entidad, todas las regiones (la primera de cada borde también) con su transición de 40 m y el aviso «N extremos de ensanchamiento ... se llevaron a ese límite exacto». En las curvas con espiral `medido.transicion` sale `otra` (rampa medida de ~35,6 m dentro de la espiral); en la curva simple, `fuera`. Anota si en otro eje aparece una entrada de 0 m.

Informe en `herramientas-dev/informes/informe_validacion_1241_<AAAAMMDD>.md`, con la respuesta literal de cada paso
decisivo y los valores de TS, SC, CS y ST comparados con el informe de alineamiento de Civil 3D.
