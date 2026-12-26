// IClienteDeModulo.cs · lo que un módulo puede hacer con edgeHub. Tiene la forma de ModuleClient (Microsoft.Azure.Devices.Client).
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Edge.Modulos;

/// <summary>
/// Un mensaje de IoT Edge: un cuerpo (bytes) y propiedades de aplicación (texto). edgeHub enruta mirando las propiedades
/// y, si el cuerpo es JSON en UTF-8, también el cuerpo ($body.campo en la condición WHERE de una ruta).
/// </summary>
public sealed class Mensaje(byte[] cuerpo, IDictionary<string, string>? propiedades = null)
{
    private static readonly JsonSerializerOptions Json_ = new(JsonSerializerDefaults.Web);

    public byte[] Cuerpo { get; } = cuerpo;
    public Dictionary<string, string> Propiedades { get; } = new(propiedades ?? new Dictionary<string, string>());

    /// <summary>Lo pone edgeHub: qué módulo lo envió ($connectionModuleId) y por qué salida.</summary>
    public string? ModuloOrigen { get; set; }
    public string? SalidaOrigen { get; set; }

    public string Texto => Encoding.UTF8.GetString(Cuerpo);

    public static Mensaje Json<T>(T valor, IDictionary<string, string>? propiedades = null)
        => new(JsonSerializer.SerializeToUtf8Bytes(valor, Json_), propiedades);

    public T? Leer<T>() => JsonSerializer.Deserialize<T>(Cuerpo, Json_);

    public Mensaje Copia() => new(Cuerpo, Propiedades) { ModuloOrigen = ModuloOrigen, SalidaOrigen = SalidaOrigen };
}

/// <summary>Qué le dice el módulo a edgeHub sobre un mensaje recibido (MessageResponse en el SDK).</summary>
public enum Resultado
{
    /// <summary>Procesado: edgeHub lo borra.</summary>
    Completado,
    /// <summary>No se pudo ahora: edgeHub lo vuelve a entregar. Para errores pasajeros, nunca para un mensaje inválido.</summary>
    Abandonado,
}

/// <summary>La respuesta a un método directo: un código tipo HTTP y un JSON (MethodResponse en el SDK).</summary>
public sealed record RespuestaDeMetodo(int Estado, string Json)
{
    public static RespuestaDeMetodo Ok(object valor) => new(200, JsonSerializer.Serialize(valor, JsonSerializerOptions.Web));
}

/// <summary>El gemelo del módulo: lo que la nube quiere (deseadas) y lo que el módulo informa (reportadas).</summary>
public sealed record Gemelo(JsonObject Deseadas, JsonObject Reportadas);

/// <summary>
/// El contrato entre un módulo y edgeHub. Cada método corresponde a uno de ModuleClient:
///   EnviarAsync           ↔ SendEventAsync(outputName, message)
///   AlRecibirAsync        ↔ SetInputMessageHandlerAsync(inputName, handler)
///   LeerGemeloAsync       ↔ GetTwinAsync()
///   AlCambiarDeseadasAsync ↔ SetDesiredPropertyUpdateCallbackAsync(callback)
///   ReportarAsync         ↔ UpdateReportedPropertiesAsync(reported)
///   AlLlamarMetodoAsync   ↔ SetMethodHandlerAsync(methodName, handler)
/// Con esta interfaz el mismo módulo corre en el simulador (lecciones y pruebas) y en el contenedor (Edge.Host).
/// </summary>
public interface IClienteDeModulo
{
    string ModuloId { get; }
    Task EnviarAsync(string salida, Mensaje mensaje, CancellationToken ct = default);
    Task AlRecibirAsync(string entrada, Func<Mensaje, Task<Resultado>> manejador);
    Task<Gemelo> LeerGemeloAsync(CancellationToken ct = default);
    Task AlCambiarDeseadasAsync(Func<JsonObject, Task> manejador);
    Task ReportarAsync(JsonObject reportadas, CancellationToken ct = default);
    Task AlLlamarMetodoAsync(string metodo, Func<string, Task<RespuestaDeMetodo>> manejador);
}
