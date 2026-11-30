namespace ArbaMcp.Nucleo
{
    /// <summary>
    /// En qué contexto corre una llamada (lo decide el servidor). Las escrituras reales van al contexto Documento (una
    /// entrada de Deshacer); las simulaciones, al de Aplicación con bloqueo de lectura (sin entrada), salvo las herramientas
    /// que simulan en el dibujo (SimularEnDocumento). Desde la 1.25.0, una herramienta con acciones puede marcar alguna de
    /// lectura (regiones: verificar): esa llamada va también al contexto de Aplicación y no deja entrada en Deshacer.
    /// </summary>
    public static class ContextoLlamada
    {
        public static ContextoEjecucion Elegir(ContextoEjecucion porDefecto, bool simular, bool simularEnDocumento, bool esLectura)
        {
            if (porDefecto != ContextoEjecucion.Documento) return porDefecto;
            if (esLectura) return ContextoEjecucion.Aplicacion;
            if (simular && !simularEnDocumento) return ContextoEjecucion.Aplicacion;
            return porDefecto;
        }
    }
}
