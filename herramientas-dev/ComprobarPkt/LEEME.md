# ComprobarPkt

Ejecuta un subensamblaje de Subassembly Composer (`.pkt`) con el motor de Composer, **sin abrir su ventana**, y escribe
en la salida un JSON con la geometría y los errores. Lo usa la herramienta `comprobar_pkt` del puente (1.24.0).

```powershell
dotnet build herramientas-dev\ComprobarPkt -c Release
herramientas-dev\ComprobarPkt\bin\Release\net472\ComprobarPkt.exe C:\ruta\pieza.pkt --lado ambos
```

- Necesita **Subassembly Composer 2027** instalado: referencia sus DLL desde `C:\Program Files\Autodesk\Subassembly
  Composer 2027` (propiedad `SAC` del `.csproj`, o la variable `ARBA_COMPOSER_DIR` al ejecutar) y no las copia. No entra
  en la integración continua.
- Ejecuta el XAML en los lados derecho e izquierdo y en cada combinación de opciones de sus listas (máximo 24
  ejecuciones), con el peralte de vista previa del `.pvd` del paquete.
- Salida: `{"ok", "ruta", "ejecuciones": [{"lado", "opciones", "puntos": [{"desplazamiento", "cota", "codigos",
  "auxiliar", "actividad"}], "enlaces", "formas", "errores": [{"nivel", "elemento", "mensaje"}]}]}`.
- Código de salida: 0 sin errores; 1 si Composer dio algún error (los avisos no cuentan); 2 si no se pudo cargar
  (por ejemplo, una expresión con un nombre que no existe: `InvalidWorkflowException`).

Cómo funciona (prueba del 28/11/2026): `new WorkflowHost(rutaXaml, true).Execute(entradas)` con los `Value` de
`InputParameters`; las listas van como `EnumType(clave, nombre, grupo)` con `ItemName` = la opción (si no, un
`FlowSwitch` sobre `X.value` no entra en ningún caso); el peralte se pone en `Superelevation.Data`.
