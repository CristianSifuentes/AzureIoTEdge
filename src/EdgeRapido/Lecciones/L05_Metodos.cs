// L05 · métodos directos: una orden con respuesta inmediata.
using Edge.Modulos;
using Edge.Simulador;

namespace EdgeRapido.Lecciones;

public static class L05_Metodos
{
    public static async Task EjecutarAsync(CancellationToken ct)
    {
        Consola.Leccion(5, "Métodos directos", "La nube llama, el módulo responde (código + JSON) y la nube espera. Para órdenes, no para datos.");
        var (hub, sensor, _) = await Comun.ArmarAsync();
        for (var i = 0; i < 7; i++) await SensorDeTemperatura.PublicarAsync(sensor, SensorDeTemperatura.Medir(i, Comun.T0), ct);

        foreach (var (metodo, json) in new[] { ("Estado", "{}"), ("Reiniciar", "{}"), ("Estado", "{}"), ("Apagar", "{}") })
        {
            var r = await hub.InvocarMetodoAsync("filtro", metodo, json);
            (r.Estado == 200 ? (Action<string>)Consola.Ok : Consola.Mal)($"{metodo,-10} → {r.Estado} {r.Json}");
        }

        Consola.Paso("Un módulo que no contesta a tiempo");
        await hub.Conectar("lento").AlLlamarMetodoAsync("Calibrar", async _ => { await Task.Delay(2000, ct); return RespuestaDeMetodo.Ok(new { }); });
        var lento = await hub.InvocarMetodoAsync("lento", "Calibrar", espera: TimeSpan.FromMilliseconds(200));
        Consola.Mal($"Calibrar → {lento.Estado} {lento.Json}");

        Consola.Paso("Sin conexión");
        hub.Desconectar();
        var r404 = await hub.InvocarMetodoAsync("filtro", "Estado");
        Consola.Mal($"Estado → {r404.Estado} {r404.Json}");
        Consola.Nota("Un mensaje espera al dispositivo; un método no. Lo que debe aplicarse aunque esté desconectado va en el gemelo.");

        Consola.Recuerda(
            "En la nube: ServiceClient.InvokeDeviceMethodAsync(deviceId, moduleId, CloudToDeviceMethod) o «az iot hub invoke-module-method».",
            "Pon un tiempo de espera corto y que el método sea idempotente: la nube puede reintentar.",
            "501 = no existe ese método · 504 = no respondió a tiempo · 404 = el dispositivo no está conectado.");
    }
}
