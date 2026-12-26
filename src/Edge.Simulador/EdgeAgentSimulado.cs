// EdgeAgentSimulado.cs · el reconciliador: compara lo que pide el manifiesto con lo que corre, y actúa.
using Edge.Modulos;

namespace Edge.Simulador;

/// <summary>El estado de un módulo, como lo reporta edgeAgent (runtimeStatus, restartCount…).</summary>
public sealed record EstadoDeModulo(string Nombre, string Version, string Estado, int Reinicios, string? UltimoError);

/// <summary>
/// edgeAgent no «ejecuta un script de despliegue»: RECONCILIA. Lee el manifiesto deseado, mira lo que corre y calcula
/// la diferencia: crear lo que falta, recrear lo que cambió (imagen, versión, variables), detener o eliminar lo que sobra.
/// Después vigila: si un módulo se cae, lo reinicia según su restartPolicy.
/// Simplificaciones: un «contenedor» es una tarea; en vez del retroceso exponencial real hay un máximo de reinicios.
/// </summary>
public sealed class EdgeAgentSimulado(EdgeHubSimulado hub)
{
    public const int MaximoDeReinicios = 3;

    private readonly Dictionary<string, (ModuloDeseado Deseado, CancellationTokenSource Parar, Task Tarea)> _corriendo = [];
    private readonly Dictionary<string, EstadoDeModulo> _estados = [];

    /// <summary>Qué código corre en cada imagen: en el dispositivo real, lo que hay dentro del contenedor.</summary>
    public Dictionary<string, Func<IClienteDeModulo, CancellationToken, Task>> Catalogo { get; } = [];

    public IReadOnlyList<EstadoDeModulo> Estados => [.. _estados.Values.OrderBy(e => e.Nombre)];

    public async Task<IReadOnlyList<string>> AplicarAsync(Manifiesto manifiesto)
    {
        var acciones = new List<string>();
        hub.DefinirRutas(manifiesto.Rutas);
        hub.TiempoDeVida = manifiesto.TiempoDeVida;
        acciones.Add($"edgeHub: {manifiesto.Rutas.Count} rutas, tiempo de vida {manifiesto.TiempoDeVida.TotalHours:0.#} h");

        var deseados = manifiesto.Modulos.ToDictionary(m => m.Nombre);
        foreach (var nombre in _corriendo.Keys.Except(deseados.Keys).ToList())
        {
            await DetenerAsync(nombre);
            _estados.Remove(nombre);
            acciones.Add($"eliminar  {nombre}");
        }

        // Los gemelos ANTES de arrancar: el módulo lee sus deseadas al iniciar.
        foreach (var (modulo, deseadas) in manifiesto.GemelosDeseados)
            await hub.ActualizarDeseadasAsync(modulo, deseadas);

        foreach (var m in manifiesto.Modulos)
        {
            var existe = _corriendo.TryGetValue(m.Nombre, out var actual);
            if (existe && actual.Deseado.Huella == m.Huella && (m.Estado == "running") == !actual.Tarea.IsCompleted)
            {
                acciones.Add($"sin cambio {m.Nombre}");
                continue;
            }
            if (existe) await DetenerAsync(m.Nombre);
            if (m.Estado == "running")
            {
                Arrancar(m);
                acciones.Add($"{(existe ? "recrear" : "crear"),-9} {m.Nombre} ({m.Imagen}, v{m.Version})");
            }
            else
            {
                _estados[m.Nombre] = new(m.Nombre, m.Version, "stopped", 0, null);
                acciones.Add($"detener   {m.Nombre}");
            }
        }
        await Task.Yield();
        return acciones;
    }

    private void Arrancar(ModuloDeseado m)
    {
        var parar = new CancellationTokenSource();
        _estados[m.Nombre] = new(m.Nombre, m.Version, "running", 0, null);
        _corriendo[m.Nombre] = (m, parar, Task.Run(() => VigilarAsync(m, parar.Token)));
    }

    private async Task VigilarAsync(ModuloDeseado m, CancellationToken ct)
    {
        if (!Catalogo.TryGetValue(m.Nombre, out var codigo))
        {
            _estados[m.Nombre] = _estados[m.Nombre] with { Estado = "failed", UltimoError = $"No hay código para la imagen {m.Imagen}" };
            return;
        }
        for (var reinicios = 0; ; reinicios++)
        {
            try
            {
                await codigo(hub.Conectar(m.Nombre), ct);
                if (ct.IsCancellationRequested || m.Reinicio != "always") { _estados[m.Nombre] = _estados[m.Nombre] with { Estado = "stopped" }; return; }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception e)
            {
                var reiniciar = m.Reinicio is "always" or "on-failure" && reinicios < MaximoDeReinicios;
                _estados[m.Nombre] = _estados[m.Nombre] with { Estado = reiniciar ? "backoff" : "failed", Reinicios = reinicios + (reiniciar ? 1 : 0), UltimoError = e.Message };
                if (!reiniciar) return;
            }
        }
    }

    private async Task DetenerAsync(string nombre)
    {
        if (!_corriendo.Remove(nombre, out var actual)) return;
        await actual.Parar.CancelAsync();
        try { await actual.Tarea; } catch (OperationCanceledException) { }
        actual.Parar.Dispose();
    }

    /// <summary>Espera a que los módulos terminen de arrancar o de fallar (para las lecciones y las pruebas).</summary>
    public async Task EsperarAsync(Func<IReadOnlyList<EstadoDeModulo>, bool> condicion, TimeSpan? maximo = null)
    {
        var limite = DateTime.UtcNow + (maximo ?? TimeSpan.FromSeconds(5));
        while (!condicion(Estados) && DateTime.UtcNow < limite) await Task.Delay(10);
    }

    public async Task DetenerTodoAsync()
    {
        foreach (var nombre in _corriendo.Keys.ToList()) await DetenerAsync(nombre);
    }
}
