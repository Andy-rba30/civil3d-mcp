using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace InspectorUia;

/// <summary>
/// Cliente mínimo del servidor HTTP del plugin ArbaMcp (127.0.0.1:8765), con el token de
/// %LOCALAPPDATA%\ArbaMcp\token. El token nunca se imprime.
/// </summary>
sealed class Plugin : IDisposable
{
    readonly HttpClient http;
    readonly string token;

    public Plugin(string url = "http://127.0.0.1:8765")
    {
        var ruta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ArbaMcp", "token");
        if (!File.Exists(ruta)) throw new InvalidOperationException("No encuentro el token del plugin: ¿está Civil 3D abierto con el botón Conexión IA activo?");
        token = File.ReadAllText(ruta).Trim();
        http = new HttpClient { BaseAddress = new Uri(url), Timeout = TimeSpan.FromSeconds(330) };
    }

    /// <summary>Llama a una herramienta y devuelve "result"; si ok=false lanza con el error del plugin.</summary>
    public async Task<JsonNode> Llamar(string herramienta, object args)
    {
        var cuerpo = JsonSerializer.Serialize(new { tool = herramienta, args });
        using var pet = new HttpRequestMessage(HttpMethod.Post, "/execute") { Content = new StringContent(cuerpo, Encoding.UTF8, "application/json") };
        pet.Headers.Add("X-Arba-Token", token);
        using var resp = await http.SendAsync(pet);
        var texto = await resp.Content.ReadAsStringAsync();
        var nodo = JsonNode.Parse(texto);
        if (nodo?["ok"]?.GetValue<bool>() != true)
            throw new InvalidOperationException($"{herramienta}: {nodo?["error"]?.ToString() ?? texto}");
        return nodo["result"];
    }

    public async Task<string> Variable(string nombre) =>
        (await Llamar("leer_variable", new { nombre }))?["valor"]?.ToString() ?? "";

    public void Dispose() => http.Dispose();
}
