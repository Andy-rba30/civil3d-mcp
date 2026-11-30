# Receta: glorietas nativas (Vehicle Tracking) con el puntero

**Estado:** receta documentada a partir de la obra del 29/11/2026. No hay API pública de las glorietas de Vehicle
Tracking (`ROUNDABOUTCREATE`): el agente las hace con el puntero (computer use) siguiendo estos pasos, y las comprueba
después con el MCP. Esta receta vive aquí y no en `INSTRUCCIONES_AGENTE.md` (regla 10 de `CLAUDE.md`); cuando
`memoria-firma` esté en la sesión, conviene copiarla a `memoria-firma/recetas/` para que la encuentre `buscar_api`.

## Antes de empezar (con el MCP)

1. `listar_alineamientos` y `listar_perfiles`: los ejes de cada vía que llega a la glorieta y sus rasantes de diseño.
2. Para cada brazo, una **línea o polilínea temporal** que siga el eje de la vía (si el eje curva, una polilínea con un
   punto cada 8–10 m, con `pk_a_punto`): `ROUNDABOUTADDAPPROACH` se apoya en ella. Dibújala en una capa propia.

## Pasos en Civil 3D (con el puntero)

1. `ROUNDABOUTCREATE` («Crear glorieta» solo dibuja tres círculos: no sirve). Centro, norma **Generic → Single Lane
   Roundabout**, diámetro inscrito, isla central y delantal.
2. Brazos con `ROUNDABOUTADDAPPROACH` sobre las polilíneas temporales.
3. En las propiedades (`ROUNDABOUTEDIT`): ancho de carril de entrada y de salida, radios de entrada y de salida del borde
   exterior, isleta separadora (longitud y desfases) y cotas.
4. **Cotas:** el anillo con «Elevación definida por el usuario» y «Plano inclinado» (pendiente y dirección WCB de caída).
   Cada brazo con «Elevación e inclinación definidas por el usuario» en el punto de unión, tomadas de la rasante de
   diseño (`pk_a_punto` con `perfil`). **Ojo con el signo:** la «Inclinación (%)» es positiva cuando la vía **sube hacia
   la glorieta**. Arco de transición vertical: R 1220 (K 12,2) o 4000 según el caso.
5. «Obra lineal» → crea alineamientos, perfiles y un corredor propio por glorieta.

## Trampas

- `ROUNDABOUTREMOVEAPPROACH` con «Demasiadas entidades designadas» borró brazos de más.
- Para designar la rotonda o las polilíneas, apaga las demás capas (en obra, con `vla-put-LayerOn` por
  `ejecutar_comando` con `lisp: true`) y vuelve a encenderlas después.

## Comprobar las cotas (con el MCP, solo lee)

Para cada brazo, compara su perfil «Niveles ajustados» con la rasante de la vía en el mismo punto en planta:

```json
{"tool": "listar_pvis", "args": {"alineamiento": "<eje del brazo>", "perfil": "<Niveles ajustados>",
  "comparar_con": {"alineamiento": "<eje de la vía>", "perfil": "<rasante de diseño>"}, "paso": 5, "tolerancia": 0.12}}
```

`verificar_cotas.resumen` da la diferencia máxima, dónde está, si cumple la tolerancia (en obra quedó ≤ 12 cm) y las
muestras fuera de ella. Las muestras a más de `desplazamiento_maximo` m (15) del eje de la vía no se comparan.

## Intersección en T (`_CreateIntersection`)

El asistente toma la P.K. 0+000 de la vía principal como punto de la T. Con un eje largo, usa un **eje auxiliar recto**
del tramo de la T (una copia de la tangente de la vía, con `crear_alineamiento_desde_polilinea` y `vertices`, y su
rasante copiada con `editar_rasante` `reproyectar`), con la P.K. 0 en la T, desplazado unos centímetros, y prolonga el
ramal esos centímetros (`editar_alineamiento` `prolongar`) para que **termine** sobre el auxiliar. Retornos de tres
centros de la obra: R1 55 / L1 17,25 / R2 18 / R3 55 / L3 17,25 (desplazamiento 1,80 m). Después, objetivos con
`asignar_objetivos` (varios objetivos en un parámetro con `objetivo` como lista) y `regiones` `verificar` antes de
reconstruir.
