// SensorDeTemperatura.cs · un módulo que mide y publica. En un dispositivo real leería Modbus, OPC UA o un GPIO.
namespace Edge.Modulos;

public sealed record Lectura(string Maquina, double Temperatura, DateTimeOffset Momento);

public static class SensorDeTemperatura
{
    public const string Salida = "temperatura";

    /// <summary>Lecturas deterministas: suben y bajan entre 21 y 27 °C, y cada 7 hay un pico de 31.5 °C.</summary>
    public static Lectura Medir(int n, DateTimeOffset momento)
        => new($"prensa-{n % 2 + 1}", n % 7 == 6 ? 31.5 : 21.0 + n % 5 * 1.5, momento);

    public static Task PublicarAsync(IClienteDeModulo cliente, Lectura lectura, CancellationToken ct = default)
        => cliente.EnviarAsync(Salida, Mensaje.Json(lectura, new Dictionary<string, string> { ["tipo"] = "lectura", ["maquina"] = lectura.Maquina }), ct);

    /// <summary>El bucle del contenedor: una lectura por intervalo hasta que el runtime lo detenga.</summary>
    public static async Task CorrerAsync(IClienteDeModulo cliente, TimeSpan intervalo, TimeProvider reloj, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(intervalo, reloj);
        var n = 0;
        try
        {
            do await PublicarAsync(cliente, Medir(n++, reloj.GetUtcNow()), ct);
            while (await timer.WaitForNextTickAsync(ct));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }
}
