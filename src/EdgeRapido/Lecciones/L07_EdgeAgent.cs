// L07 · edgeAgent y el manifiesto: reconciliar, no ejecutar.
using System.Text.Json.Nodes;
using Edge.Modulos;
using Edge.Simulador;

namespace EdgeRapido.Lecciones;

public static class L07_EdgeAgent
{
    public static async Task EjecutarAsync(CancellationToken ct)
    {
        Consola.Leccion(7, "edgeAgent y el manifiesto", "El manifiesto dice el estado deseado; edgeAgent calcula la diferencia con lo que corre y la aplica. Una y otra vez.");
        var json = Comun.Leer("deployment.json");
        var manifiesto = Manifiesto.Leer(json);

        Consola.Paso("despliegue/deployment.json (el mismo que se manda con az iot edge set-modules)");
        Consola.Info($"edgeAgent {manifiesto.ImagenAgente} · edgeHub {manifiesto.ImagenHub}");
        foreach (var m in manifiesto.Modulos) Consola.Info($"módulo {m.Nombre,-7} {m.Imagen} v{m.Version} {m.Estado}, restartPolicy={m.Reinicio}, MODULO={m.Entorno.GetValueOrDefault("MODULO")}");
        var problemas = manifiesto.Validar();
        Consola.Info($"Validación: {(problemas.Count == 0 ? "sin problemas" : string.Join(" | ", problemas))}");

        var hub = new EdgeHubSimulado();
        var agente = new EdgeAgentSimulado(hub);
        agente.Catalogo["filtro"] = async (cliente, token) => { await new FiltroDeTemperatura(cliente).IniciarAsync(token); await Task.Delay(Timeout.Infinite, token); };
        agente.Catalogo["sensor"] = async (cliente, token) => { for (var i = 0; ; i++) { await SensorDeTemperatura.PublicarAsync(cliente, SensorDeTemperatura.Medir(i, Comun.T0), token); await Task.Delay(20, token); } };
        agente.Catalogo["inestable"] = (_, _) => throw new InvalidOperationException("no encuentra /dev/ttyUSB0");

        Consola.Paso("Primer despliegue");
        foreach (var a in await agente.AplicarAsync(manifiesto)) Consola.Info(a);
        await Task.Delay(300, ct);
        Consola.Ok($"Corriendo: {string.Join(", ", agente.Estados.Select(e => $"{e.Nombre}={e.Estado}"))} · alertas en la nube: {hub.EnLaNube.Count} (umbral del manifiesto: {hub.Reportadas("filtro")["umbral"]})");

        Consola.Paso("El mismo manifiesto otra vez: nada que hacer");
        foreach (var a in await agente.AplicarAsync(manifiesto)) Consola.Info(a);

        Consola.Paso("Versión nueva del filtro y un módulo nuevo que falla al arrancar");
        var cambiado = json.DeepClone();
        var modulos = cambiado["modulesContent"]!["$edgeAgent"]!["properties.desired"]!["modules"]!.AsObject();
        modulos["filtro"]!["settings"]!["image"] = "REGISTRO/edge-rapido:0.2.0";
        modulos["inestable"] = new JsonObject { ["version"] = "1.0", ["type"] = "docker", ["status"] = "running", ["restartPolicy"] = "on-failure", ["settings"] = new JsonObject { ["image"] = "REGISTRO/lector-serial:1.0" } };
        foreach (var a in await agente.AplicarAsync(Manifiesto.Leer(cambiado))) Consola.Info(a);
        await agente.EsperarAsync(e => e.Any(x => x.Nombre == "inestable" && x.Estado == "failed"));
        foreach (var e in agente.Estados) (e.Estado == "running" ? (Action<string>)Consola.Ok : Consola.Mal)($"{e.Nombre,-9} {e.Estado,-8} reinicios {e.Reinicios}{(e.UltimoError is null ? "" : $" · {e.UltimoError}")}");

        Consola.Paso("Sacar un módulo del manifiesto lo elimina del dispositivo");
        modulos.Remove("inestable");
        foreach (var a in await agente.AplicarAsync(Manifiesto.Leer(cambiado))) Consola.Info(a);
        await agente.DetenerTodoAsync();

        Consola.Recuerda(
            "Imágenes con versión fija (nunca :latest): edgeAgent recrea un módulo cuando cambia su imagen, su versión o su entorno.",
            "restartPolicy: never, on-failure, on-unhealthy, always. El real reintenta con espera creciente (backoff); este simulador, 3 veces.",
            "En el dispositivo: «iotedge list» muestra lo mismo que esta tabla; «iotedge logs inestable» dice por qué falla.");
    }
}
