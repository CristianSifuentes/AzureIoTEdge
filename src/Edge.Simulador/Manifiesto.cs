// Manifiesto.cs · leer el manifiesto de despliegue (el JSON que se le da a IoT Hub) y validarlo antes de mandarlo.
using System.Text.Json.Nodes;

namespace Edge.Simulador;

/// <summary>Un módulo como lo pide el manifiesto ($edgeAgent → properties.desired.modules.&lt;nombre&gt;).</summary>
public sealed record ModuloDeseado(string Nombre, string Imagen, string Version, string Estado, string Reinicio, IReadOnlyDictionary<string, string> Entorno)
{
    /// <summary>Lo que, si cambia, obliga a recrear el contenedor.</summary>
    public string Huella => $"{Imagen}|{Version}|{string.Join(",", Entorno.OrderBy(e => e.Key).Select(e => $"{e.Key}={e.Value}"))}";
}

public sealed record Manifiesto(
    IReadOnlyList<ModuloDeseado> Modulos,
    IReadOnlyDictionary<string, string> Rutas,
    TimeSpan TiempoDeVida,
    IReadOnlyDictionary<string, JsonObject> GemelosDeseados,
    string ImagenAgente,
    string ImagenHub)
{
    public static Manifiesto Leer(JsonNode json)
    {
        var contenido = json["modulesContent"] as JsonObject ?? throw new FormatException("Falta modulesContent.");
        var agente = contenido["$edgeAgent"]?["properties.desired"] as JsonObject ?? throw new FormatException("Falta $edgeAgent.properties.desired.");
        var hub = contenido["$edgeHub"]?["properties.desired"] as JsonObject ?? throw new FormatException("Falta $edgeHub.properties.desired.");

        var modulos = (agente["modules"] as JsonObject ?? []).Select(m => new ModuloDeseado(
            m.Key,
            m.Value?["settings"]?["image"]?.GetValue<string>() ?? throw new FormatException($"El módulo {m.Key} no tiene settings.image."),
            m.Value["version"]?.GetValue<string>() ?? "1.0",
            m.Value["status"]?.GetValue<string>() ?? "running",
            m.Value["restartPolicy"]?.GetValue<string>() ?? "always",
            (m.Value["env"] as JsonObject ?? []).ToDictionary(e => e.Key, e => e.Value?["value"]?.ToString() ?? ""))).ToList();

        var rutas = (hub["routes"] as JsonObject ?? []).ToDictionary(r => r.Key,
            r => r.Value is JsonObject o ? o["route"]!.GetValue<string>() : r.Value!.GetValue<string>()); // schema 1.1 acepta {route, priority, timeToLiveSecs}
        var ttl = hub["storeAndForwardConfiguration"]?["timeToLiveSecs"]?.GetValue<int>() ?? 7200;

        var gemelos = contenido.Where(c => !c.Key.StartsWith('$') && c.Value?["properties.desired"] is JsonObject)
                               .ToDictionary(c => c.Key, c => (JsonObject)c.Value!["properties.desired"]!.DeepClone());

        return new Manifiesto(modulos, rutas, TimeSpan.FromSeconds(ttl), gemelos,
            agente["systemModules"]?["edgeAgent"]?["settings"]?["image"]?.GetValue<string>() ?? "",
            agente["systemModules"]?["edgeHub"]?["settings"]?["image"]?.GetValue<string>() ?? "");
    }

    /// <summary>
    /// Los errores que IoT Hub acepta sin quejarse y que se descubren en el dispositivo: una ruta que no parsea, una ruta
    /// hacia un módulo que no existe, un gemelo de un módulo que no está, una política de reinicio inválida.
    /// </summary>
    public IReadOnlyList<string> Validar()
    {
        var problemas = new List<string>();
        var nombres = Modulos.Select(m => m.Nombre).ToHashSet();
        foreach (var (nombre, texto) in Rutas)
        {
            Ruta ruta;
            try { ruta = Ruta.Parsear(nombre, texto); }
            catch (FormatException e) { problemas.Add(e.Message); continue; }
            if (ruta.Entrada is var (modulo, _) && !nombres.Contains(modulo)) problemas.Add($"Ruta «{nombre}»: el módulo «{modulo}» no está en el manifiesto.");
            if (ruta.Fuente.Split('/') is [_, "messages", "modules", var origen, ..] && origen != "*" && !nombres.Contains(origen))
                problemas.Add($"Ruta «{nombre}»: la fuente es el módulo «{origen}», que no está en el manifiesto.");
        }
        foreach (var gemelo in GemelosDeseados.Keys.Where(g => !nombres.Contains(g)))
            problemas.Add($"Hay propiedades deseadas para «{gemelo}», que no está en el manifiesto.");
        foreach (var m in Modulos.Where(m => m.Reinicio is not ("never" or "on-failure" or "on-unhealthy" or "always")))
            problemas.Add($"El módulo «{m.Nombre}» tiene restartPolicy «{m.Reinicio}» (válidas: never, on-failure, on-unhealthy, always).");
        foreach (var m in Modulos.Where(m => m.Imagen.EndsWith(":latest") || !m.Imagen.Contains(':')))
            problemas.Add($"El módulo «{m.Nombre}» usa una imagen sin versión fija ({m.Imagen}): dos dispositivos podrían correr cosas distintas.");
        return problemas;
    }
}
