// ClienteAzure.cs · el adaptador: IClienteDeModulo sobre ModuleClient. Es lo ÚNICO que sabe del SDK de Azure.
using System.Text;
using System.Text.Json.Nodes;
using Edge.Modulos;
using Microsoft.Azure.Devices.Client;
using Microsoft.Azure.Devices.Shared;

namespace Edge.Host;

public sealed class ClienteAzure(ModuleClient cliente, string moduloId) : IClienteDeModulo
{
    public string ModuloId => moduloId;

    public async Task EnviarAsync(string salida, Mensaje mensaje, CancellationToken ct = default)
    {
        // ContentType y ContentEncoding: sin ellos, edgeHub no puede evaluar $body en las rutas.
        using var m = new Message(mensaje.Cuerpo) { ContentType = "application/json", ContentEncoding = "utf-8" };
        foreach (var (k, v) in mensaje.Propiedades) m.Properties[k] = v;
        await cliente.SendEventAsync(salida, m, ct);
    }

    public Task AlRecibirAsync(string entrada, Func<Mensaje, Task<Resultado>> manejador)
        => cliente.SetInputMessageHandlerAsync(entrada, async (m, _) =>
        {
            var mensaje = new Mensaje(m.GetBytes(), m.Properties) { ModuloOrigen = m.ConnectionModuleId };
            return await manejador(mensaje) == Resultado.Completado ? MessageResponse.Completed : MessageResponse.Abandoned;
        }, null);

    public async Task<Gemelo> LeerGemeloAsync(CancellationToken ct = default)
    {
        var gemelo = await cliente.GetTwinAsync(ct);
        return new Gemelo(Json(gemelo.Properties.Desired), Json(gemelo.Properties.Reported));
    }

    public Task AlCambiarDeseadasAsync(Func<JsonObject, Task> manejador)
        => cliente.SetDesiredPropertyUpdateCallbackAsync((deseadas, _) => manejador(Json(deseadas)), null);

    public Task ReportarAsync(JsonObject reportadas, CancellationToken ct = default)
        => cliente.UpdateReportedPropertiesAsync(new TwinCollection(reportadas.ToJsonString()), ct);

    public Task AlLlamarMetodoAsync(string metodo, Func<string, Task<RespuestaDeMetodo>> manejador)
        => cliente.SetMethodHandlerAsync(metodo, async (pedido, _) =>
        {
            var r = await manejador(pedido.DataAsJson ?? "{}");
            return new MethodResponse(Encoding.UTF8.GetBytes(r.Json), r.Estado);
        }, null);

    // El SDK 1.x usa Newtonsoft (TwinCollection); el resto del código, System.Text.Json. La frontera es este método.
    private static JsonObject Json(TwinCollection coleccion) => JsonNode.Parse(coleccion.ToJson()) as JsonObject ?? [];
}
