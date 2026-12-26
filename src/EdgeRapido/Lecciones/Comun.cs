// Comun.cs · piezas que repiten las lecciones.
using System.Text.Json.Nodes;
using Edge.Modulos;
using Edge.Simulador;

namespace EdgeRapido.Lecciones;

public static class Comun
{
    public static readonly DateTimeOffset T0 = new(2026, 12, 26, 8, 0, 0, TimeSpan.Zero);

    public static JsonNode Leer(string archivo) => JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "despliegue", archivo)))!;

    /// <summary>Un hub con las dos rutas del manifiesto, un sensor y un filtro ya iniciado.</summary>
    public static async Task<(EdgeHubSimulado Hub, IClienteDeModulo Sensor, FiltroDeTemperatura Filtro)> ArmarAsync(TimeProvider? reloj = null)
    {
        var hub = new EdgeHubSimulado(reloj);
        hub.DefinirRutas(Manifiesto.Leer(Leer("deployment.json")).Rutas);
        var filtro = new FiltroDeTemperatura(hub.Conectar("filtro"));
        await filtro.IniciarAsync();
        return (hub, hub.Conectar("sensor"), filtro);
    }

    public static string Corto(Mensaje m) => $"{m.Texto} {(m.Propiedades.Count == 0 ? "" : "{" + string.Join(", ", m.Propiedades.Select(p => $"{p.Key}={p.Value}")) + "}")}";
}
