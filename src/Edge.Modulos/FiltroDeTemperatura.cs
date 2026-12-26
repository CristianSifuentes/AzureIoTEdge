// FiltroDeTemperatura.cs · el módulo que justifica el borde: decide en el sitio y solo sube lo que importa.
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Edge.Modulos;

public sealed record Alerta(string Maquina, double Temperatura, double Umbral, DateTimeOffset Momento);

/// <summary>
/// Lee lecturas de la entrada «entrada»; si pasan el umbral, publica una Alerta por la salida «alertas».
///   - El umbral viene del GEMELO (propiedad deseada «umbral»): se cambia desde la nube sin redesplegar.
///   - Informa lo que hace en las propiedades REPORTADAS: la nube ve su estado sin preguntarle.
///   - Dos métodos directos: «Estado» (consulta) y «Reiniciar» (pone los contadores en cero).
/// </summary>
public sealed class FiltroDeTemperatura(IClienteDeModulo cliente)
{
    public const string Entrada = "entrada", SalidaAlertas = "alertas";
    public const double UmbralInicial = 25.0;

    private int _recibidas, _alertas, _invalidas;

    public double Umbral { get; private set; } = UmbralInicial;
    public int Recibidas => _recibidas;
    public int Alertas => _alertas;
    public int Invalidas => _invalidas;

    public async Task IniciarAsync(CancellationToken ct = default)
    {
        // 1. El gemelo completo al arrancar: lo deseado puede haber cambiado mientras el módulo estaba apagado.
        AplicarDeseadas((await cliente.LeerGemeloAsync(ct)).Deseadas);
        // 2. Después, solo los cambios.
        await cliente.AlCambiarDeseadasAsync(async parche => { AplicarDeseadas(parche); await ReportarAsync(); });
        await cliente.AlLlamarMetodoAsync("Estado", _ => Task.FromResult(RespuestaDeMetodo.Ok(new { Umbral, Recibidas, Alertas, Invalidas })));
        await cliente.AlLlamarMetodoAsync("Reiniciar", async _ =>
        {
            Interlocked.Exchange(ref _recibidas, 0); Interlocked.Exchange(ref _alertas, 0); Interlocked.Exchange(ref _invalidas, 0);
            await ReportarAsync();
            return RespuestaDeMetodo.Ok(new { reiniciado = true });
        });
        // 3. Los mensajes, al final: cuando llegan, el umbral ya es el correcto.
        await cliente.AlRecibirAsync(Entrada, ProcesarAsync);
        await ReportarAsync(ct);
    }

    private async Task<Resultado> ProcesarAsync(Mensaje mensaje)
    {
        Lectura? lectura;
        try { lectura = mensaje.Leer<Lectura>(); }
        catch (JsonException) { lectura = null; }
        if (lectura is null)
        {
            // Completado, no Abandonado: un mensaje mal formado no se arregla reintentando (sería un mensaje venenoso).
            Interlocked.Increment(ref _invalidas);
            return Resultado.Completado;
        }

        Interlocked.Increment(ref _recibidas);
        if (lectura.Temperatura > Umbral)
        {
            Interlocked.Increment(ref _alertas);
            await cliente.EnviarAsync(SalidaAlertas, Mensaje.Json(new Alerta(lectura.Maquina, lectura.Temperatura, Umbral, lectura.Momento),
                                                                   new Dictionary<string, string> { ["nivel"] = lectura.Temperatura > Umbral + 5 ? "critica" : "alta" }));
        }
        return Resultado.Completado;
    }

    private void AplicarDeseadas(JsonObject deseadas)
    {
        // Validar lo que llega de la nube como cualquier entrada: un umbral absurdo se ignora (y se ve en lo reportado).
        // GetValueKind + Parse: el número puede venir como int, double o JsonElement según quién armó el JSON.
        if (deseadas["umbral"] is JsonValue v && v.GetValueKind() == JsonValueKind.Number
            && double.TryParse(v.ToJsonString(), System.Globalization.CultureInfo.InvariantCulture, out var umbral) && umbral is > -40 and < 150)
            Umbral = umbral;
    }

    private Task ReportarAsync(CancellationToken ct = default) => cliente.ReportarAsync(new JsonObject
    {
        ["umbral"] = Umbral, ["recibidas"] = Recibidas, ["alertas"] = Alertas, ["invalidas"] = Invalidas,
    }, ct);
}
