// L02 · un módulo: entradas, salidas y el contrato con edgeHub.
using Edge.Modulos;
using Edge.Simulador;

namespace EdgeRapido.Lecciones;

public static class L02_UnModulo
{
    public static async Task EjecutarAsync(CancellationToken ct)
    {
        Consola.Leccion(2, "Un módulo", "Un módulo es un contenedor que habla con edgeHub por ENTRADAS y SALIDAS con nombre. No sabe quién está del otro lado.");

        Consola.Paso("El contrato (IClienteDeModulo) y su equivalente en el SDK (ModuleClient)");
        foreach (var (nuestro, sdk) in new[]
                 {
                     ("EnviarAsync(salida, mensaje)", "SendEventAsync(outputName, message)"),
                     ("AlRecibirAsync(entrada, manejador)", "SetInputMessageHandlerAsync(inputName, handler, ctx)"),
                     ("LeerGemeloAsync()", "GetTwinAsync()"),
                     ("AlCambiarDeseadasAsync(manejador)", "SetDesiredPropertyUpdateCallbackAsync(callback, ctx)"),
                     ("ReportarAsync(json)", "UpdateReportedPropertiesAsync(TwinCollection)"),
                     ("AlLlamarMetodoAsync(nombre, manejador)", "SetMethodHandlerAsync(methodName, handler, ctx)"),
                 })
            Consola.Info($"{nuestro,-40} ↔ {sdk}");
        Consola.Nota("El módulo (Edge.Modulos) solo conoce la interfaz: el simulador y el contenedor real (Edge.Host/ClienteAzure.cs) la implementan.");

        Consola.Paso("El filtro, mensaje por mensaje (umbral inicial 25 °C, sin manifiesto)");
        var hub = new EdgeHubSimulado();
        hub.DefinirRutas([new("alertas", "FROM /messages/modules/filtro/outputs/alertas INTO $upstream"),
                          new("entrada", "FROM /messages/modules/sensor/outputs/* INTO BrokeredEndpoint(\"/modules/filtro/inputs/entrada\")")]);
        var sensor = hub.Conectar("sensor");

        await SensorDeTemperatura.PublicarAsync(sensor, new Lectura("prensa-1", 31.0, Comun.T0), ct);
        Consola.Info($"Antes de que el filtro arranque: subieron {hub.EnLaNube.Count}. El mensaje espera en la entrada «entrada».");
        var filtro = new FiltroDeTemperatura(hub.Conectar("filtro"));
        await filtro.IniciarAsync(ct);
        Consola.Ok($"El filtro arranca y lo procesa: recibidas {filtro.Recibidas}, alertas {filtro.Alertas}.");

        await sensor.EnviarAsync("temperatura", new Mensaje("esto no es JSON"u8.ToArray()), ct);
        Consola.Ok($"Un mensaje inválido: inválidas {filtro.Invalidas}. Se completa (no se abandona): reintentarlo no lo arreglaría.");

        Consola.Recuerda(
            "Completado = edgeHub lo borra. Abandonado = lo vuelve a entregar: solo para fallas pasajeras.",
            "Primero el gemelo, después los manejadores de métodos y al final el de mensajes: así nunca se procesa con una configuración vieja.",
            "Las salidas y entradas son nombres: el cableado entre módulos vive en las RUTAS, no en el código.");
    }
}
