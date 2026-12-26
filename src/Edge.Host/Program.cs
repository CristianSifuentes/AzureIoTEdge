// Program.cs · el punto de entrada del contenedor. MODULO=sensor o MODULO=filtro elige qué módulo es esta instancia.
using System.Runtime.InteropServices;
using Edge.Host;
using Edge.Modulos;
using Microsoft.Azure.Devices.Client;
using Microsoft.Azure.Devices.Client.Transport.Mqtt;

var modulo = Environment.GetEnvironmentVariable("MODULO") ?? "filtro";

// El runtime para el contenedor con SIGTERM: se cancela el token y el módulo termina ordenado.
using var parar = new CancellationTokenSource();
using var sigterm = PosixSignalRegistration.Create(PosixSignal.SIGTERM, c => { c.Cancel = true; parar.Cancel(); });
Console.CancelKeyPress += (_, e) => { e.Cancel = true; parar.Cancel(); };

// CreateFromEnvironmentAsync: el runtime de IoT Edge inyecta las variables (IOTEDGE_*) con la identidad del módulo y la
// dirección de edgeHub. Fuera de un dispositivo IoT Edge, esto falla: para probar sin dispositivo, usa el simulador.
await using var cliente = await ModuleClient.CreateFromEnvironmentAsync([new MqttTransportSettings(TransportType.Mqtt_Tcp_Only)]);
await cliente.OpenAsync(parar.Token);
var edge = new ClienteAzure(cliente, Environment.GetEnvironmentVariable("IOTEDGE_MODULEID") ?? modulo);
Console.WriteLine($"Módulo «{modulo}» conectado a edgeHub ({edge.ModuloId}).");

switch (modulo)
{
    case "sensor":
        await SensorDeTemperatura.CorrerAsync(edge, TimeSpan.FromSeconds(5), TimeProvider.System, parar.Token);
        break;
    case "filtro":
        await new FiltroDeTemperatura(edge).IniciarAsync(parar.Token);
        try { await Task.Delay(Timeout.Infinite, parar.Token); } catch (OperationCanceledException) { }
        break;
    default:
        Console.Error.WriteLine($"MODULO desconocido: «{modulo}» (usa sensor o filtro).");
        return 1;
}
Console.WriteLine($"Módulo «{modulo}» detenido.");
return 0;
