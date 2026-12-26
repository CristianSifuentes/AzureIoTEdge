// EdgeHubSimulado.cs · el broker local de IoT Edge, en memoria: rutas, entradas, la nube, gemelos y métodos directos.
using System.Text.Json;
using System.Text.Json.Nodes;
using Edge.Modulos;

namespace Edge.Simulador;

/// <summary>
/// Lo que hace edgeHub en un dispositivo, reducido a lo que hay que entender:
///   - Cada mensaje que un módulo envía por una SALIDA se compara con TODAS las rutas. Cada ruta que lo cubre (y cuyo
///     WHERE se cumple) lo entrega a su destino: la entrada de otro módulo o la nube ($upstream). Si ninguna lo cubre, se descarta.
///   - Sin conexión, lo que va a la nube se GUARDA (store and forward) y se envía en orden al reconectar. Lo que esperó más
///     que el tiempo de vida (storeAndForwardConfiguration.timeToLiveSecs, 7200 por defecto) se descarta.
///   - Si un módulo todavía no registró su manejador de entrada, los mensajes esperan en esa entrada.
///   - Guarda el gemelo de cada módulo y le entrega los cambios de propiedades deseadas; atiende los métodos directos.
/// Lo que NO simula: MQTT/AMQP, la persistencia en disco, la autenticación, las prioridades de rutas ni la reentrega
/// de mensajes Abandonados.
/// </summary>
public sealed class EdgeHubSimulado(TimeProvider? reloj = null)
{
    private readonly TimeProvider _reloj = reloj ?? TimeProvider.System;
    private readonly List<Ruta> _rutas = [];
    private readonly List<(Mensaje Mensaje, DateTimeOffset Encolado)> _paraLaNube = [];
    private readonly List<Mensaje> _enLaNube = [];
    private readonly Dictionary<(string, string), Func<Mensaje, Task<Resultado>>> _entradas = [];
    private readonly Dictionary<(string, string), Queue<Mensaje>> _esperando = [];
    private readonly Dictionary<string, EstadoDelModulo> _modulos = [];

    private sealed class EstadoDelModulo
    {
        public JsonObject Deseadas { get; } = new() { ["$version"] = 1 };
        public JsonObject Reportadas { get; } = new() { ["$version"] = 1 };
        public Func<JsonObject, Task>? AlCambiar { get; set; }
        public Dictionary<string, Func<string, Task<RespuestaDeMetodo>>> Metodos { get; } = [];
    }

    public TimeSpan TiempoDeVida { get; set; } = TimeSpan.FromSeconds(7200);
    public bool Conectado { get; private set; } = true;
    public IReadOnlyList<Ruta> Rutas => _rutas;
    public IReadOnlyList<Mensaje> EnLaNube => _enLaNube;
    public int PendientesParaLaNube => _paraLaNube.Count;
    public int Caducados { get; private set; }
    public int Descartados { get; private set; }
    public List<string> Bitacora { get; } = [];

    // ── Configuración (la manda edgeAgent desde el manifiesto) ──────────────────────────

    public void DefinirRutas(IEnumerable<KeyValuePair<string, string>> rutas)
    {
        _rutas.Clear();
        _rutas.AddRange(rutas.Select(r => Ruta.Parsear(r.Key, r.Value)));
    }

    public IClienteDeModulo Conectar(string moduloId)
    {
        _modulos.TryAdd(moduloId, new EstadoDelModulo());
        return new ClienteSimulado(this, moduloId);
    }

    // ── Mensajes ────────────────────────────────────────────────────────────────────────

    internal async Task EnrutarAsync(string modulo, string salida, Mensaje original)
    {
        var mensaje = original.Copia();
        mensaje.ModuloOrigen = modulo;
        mensaje.SalidaOrigen = salida;
        var camino = $"/messages/modules/{modulo}/outputs/{salida}";
        var rutas = _rutas.Where(r => r.Cubre(camino) && (r.Donde?.Evaluar(c => Campo(mensaje, c)) ?? true)).ToList();
        if (rutas.Count == 0)
        {
            Descartados++;
            Bitacora.Add($"{modulo}/{salida} → (ninguna ruta: descartado)");
            return;
        }
        foreach (var ruta in rutas)
        {
            Bitacora.Add($"{modulo}/{salida} → [{ruta.Nombre}] → {ruta.Destino}");
            if (ruta.Entrada is var (destino, entrada)) await EntregarAsync(destino, entrada, mensaje.Copia());
            else if (Conectado) _enLaNube.Add(mensaje.Copia());
            else _paraLaNube.Add((mensaje.Copia(), _reloj.GetUtcNow()));
        }
    }

    private async Task EntregarAsync(string modulo, string entrada, Mensaje mensaje)
    {
        if (_entradas.TryGetValue((modulo, entrada), out var manejador)) await manejador(mensaje);
        else (_esperando.TryGetValue((modulo, entrada), out var cola) ? cola : _esperando[(modulo, entrada)] = new()).Enqueue(mensaje);
    }

    internal async Task RegistrarEntradaAsync(string modulo, string entrada, Func<Mensaje, Task<Resultado>> manejador)
    {
        _entradas[(modulo, entrada)] = manejador;
        if (_esperando.Remove((modulo, entrada), out var cola))
            while (cola.TryDequeue(out var m)) await manejador(m);
    }

    /// <summary>Cuánto vale un campo de la condición WHERE para este mensaje.</summary>
    private static JsonNode? Campo(Mensaje m, string campo)
    {
        if (campo.Equals("$connectionModuleId", StringComparison.OrdinalIgnoreCase)) return JsonValue.Create(m.ModuloOrigen);
        if (campo.StartsWith("$body.", StringComparison.OrdinalIgnoreCase))
        {
            try { return Condicion.Camino(JsonNode.Parse(m.Cuerpo), campo["$body.".Length..]); }
            catch (JsonException) { return null; } // el cuerpo no es JSON: $body no existe
        }
        return m.Propiedades.TryGetValue(campo, out var v) ? JsonValue.Create(v) : null;
    }

    public void Desconectar() => Conectado = false;

    /// <summary>Vuelve la conexión: lo guardado sale en orden; lo que esperó más que el tiempo de vida se descarta.</summary>
    public int Reconectar()
    {
        Conectado = true;
        var ahora = _reloj.GetUtcNow();
        var enviados = 0;
        foreach (var (mensaje, encolado) in _paraLaNube)
        {
            if (ahora - encolado > TiempoDeVida) { Caducados++; continue; }
            _enLaNube.Add(mensaje);
            enviados++;
        }
        _paraLaNube.Clear();
        return enviados;
    }

    // ── Gemelos (el lado de la nube) ────────────────────────────────────────────────────

    public JsonObject Deseadas(string modulo) => (JsonObject)Estado(modulo).Deseadas.DeepClone();
    public JsonObject Reportadas(string modulo) => (JsonObject)Estado(modulo).Reportadas.DeepClone();

    /// <summary>La nube cambia propiedades deseadas: se mezclan, sube $version y el módulo recibe el parche.</summary>
    public async Task ActualizarDeseadasAsync(string modulo, JsonObject parche)
    {
        var estado = Estado(modulo);
        Gemelos.Mezclar(estado.Deseadas, parche);
        var version = estado.Deseadas["$version"]!.GetValue<int>() + 1;
        estado.Deseadas["$version"] = version;
        var entregado = (JsonObject)parche.DeepClone();
        entregado["$version"] = version;
        if (estado.AlCambiar is { } alCambiar) await alCambiar(entregado);
    }

    internal Gemelo Gemelo(string modulo) => new(Deseadas(modulo), Reportadas(modulo));
    internal void AlCambiarDeseadas(string modulo, Func<JsonObject, Task> manejador) => Estado(modulo).AlCambiar = manejador;

    internal void Reportar(string modulo, JsonObject reportadas)
    {
        var estado = Estado(modulo);
        Gemelos.Mezclar(estado.Reportadas, reportadas);
        estado.Reportadas["$version"] = estado.Reportadas["$version"]!.GetValue<int>() + 1;
    }

    // ── Métodos directos ────────────────────────────────────────────────────────────────

    internal void RegistrarMetodo(string modulo, string metodo, Func<string, Task<RespuestaDeMetodo>> manejador) => Estado(modulo).Metodos[metodo] = manejador;

    /// <summary>
    /// La nube invoca un método y ESPERA la respuesta (a diferencia de un mensaje o de una propiedad deseada).
    /// Sin manejador: 501. Si no responde a tiempo: 504. Sin conexión con la nube, el método ni siquiera llega: 404.
    /// </summary>
    public async Task<RespuestaDeMetodo> InvocarMetodoAsync(string modulo, string metodo, string json = "{}", TimeSpan? espera = null)
    {
        if (!Conectado) return new(404, """{"mensaje":"El dispositivo no está conectado."}""");
        if (!Estado(modulo).Metodos.TryGetValue(metodo, out var manejador))
            return new(501, $$"""{"mensaje":"El módulo {{modulo}} no tiene el método {{metodo}}."}""");
        var llamada = manejador(json);
        var limite = Task.Delay(espera ?? TimeSpan.FromSeconds(30));
        return await Task.WhenAny(llamada, limite) == llamada ? await llamada : new(504, """{"mensaje":"El módulo no respondió a tiempo."}""");
    }

    private EstadoDelModulo Estado(string modulo) => _modulos.TryGetValue(modulo, out var e) ? e : _modulos[modulo] = new EstadoDelModulo();
}

/// <summary>El IClienteDeModulo del simulador: cada llamada va al EdgeHubSimulado, como ModuleClient va al edgeHub real.</summary>
internal sealed class ClienteSimulado(EdgeHubSimulado hub, string moduloId) : IClienteDeModulo
{
    public string ModuloId => moduloId;
    public Task EnviarAsync(string salida, Mensaje mensaje, CancellationToken ct = default) => hub.EnrutarAsync(moduloId, salida, mensaje);
    public Task AlRecibirAsync(string entrada, Func<Mensaje, Task<Resultado>> manejador) => hub.RegistrarEntradaAsync(moduloId, entrada, manejador);
    public Task<Gemelo> LeerGemeloAsync(CancellationToken ct = default) => Task.FromResult(hub.Gemelo(moduloId));
    public Task AlCambiarDeseadasAsync(Func<JsonObject, Task> manejador) { hub.AlCambiarDeseadas(moduloId, manejador); return Task.CompletedTask; }
    public Task ReportarAsync(JsonObject reportadas, CancellationToken ct = default) { hub.Reportar(moduloId, reportadas); return Task.CompletedTask; }
    public Task AlLlamarMetodoAsync(string metodo, Func<string, Task<RespuestaDeMetodo>> manejador) { hub.RegistrarMetodo(moduloId, metodo, manejador); return Task.CompletedTask; }
}
