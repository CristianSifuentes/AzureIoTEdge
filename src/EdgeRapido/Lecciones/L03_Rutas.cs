// L03 · rutas: FROM, WHERE, INTO.
using Edge.Modulos;
using Edge.Simulador;

namespace EdgeRapido.Lecciones;

public static class L03_Rutas
{
    public static async Task EjecutarAsync(CancellationToken ct)
    {
        Consola.Leccion(3, "Rutas", "edgeHub compara cada mensaje con TODAS las rutas. Cada ruta que lo cubre lo entrega; si ninguna lo cubre, se pierde.");
        var hub = new EdgeHubSimulado();
        hub.DefinirRutas([
            new("todoAlFiltro", "FROM /messages/modules/sensor/outputs/* INTO BrokeredEndpoint(\"/modules/filtro/inputs/entrada\")"),
            new("criticasDirecto", "FROM /messages/modules/filtro/outputs/alertas WHERE nivel = 'critica' INTO $upstream"),
            new("calientesPorCuerpo", "FROM /messages/modules/filtro/outputs/alertas WHERE $body.temperatura >= 30 INTO BrokeredEndpoint(\"/modules/registro/inputs/calientes\")"),
        ]);
        foreach (var r in hub.Rutas) Consola.Info($"{r.Nombre,-18} FROM {r.Fuente}{(r.Donde is null ? "" : $" WHERE {r.Donde.Texto}")} INTO {r.Destino}");

        var registro = new List<Mensaje>();
        await hub.Conectar("registro").AlRecibirAsync("calientes", m => { registro.Add(m); return Task.FromResult(Resultado.Completado); });
        var filtro = hub.Conectar("filtro");

        Consola.Paso("Tres alertas: una crítica (35 °C), una alta de 30.5 °C y una alta de 26 °C");
        await filtro.EnviarAsync("alertas", Mensaje.Json(new Alerta("prensa-1", 35, 25, Comun.T0), new Dictionary<string, string> { ["nivel"] = "critica" }), ct);
        await filtro.EnviarAsync("alertas", Mensaje.Json(new Alerta("prensa-2", 30.5, 25, Comun.T0), new Dictionary<string, string> { ["nivel"] = "alta" }), ct);
        await filtro.EnviarAsync("alertas", Mensaje.Json(new Alerta("prensa-2", 26, 25, Comun.T0), new Dictionary<string, string> { ["nivel"] = "alta" }), ct);
        foreach (var linea in hub.Bitacora) Consola.Info(linea);
        Consola.Ok($"A la nube: {hub.EnLaNube.Count} · al registro: {registro.Count} · descartados: {hub.Descartados}");
        Consola.Nota("La de 35 °C cumple las dos rutas y se entrega DOS veces: las rutas no son excluyentes.");

        Consola.Paso("El orden de los campos del WHERE");
        Consola.Info("nivel = 'critica'        → propiedad de aplicación (Message.Properties)");
        Consola.Info("$connectionModuleId = 'x' → propiedad del sistema: quién lo envió");
        Consola.Info("$body.temperatura >= 30   → el cuerpo; solo si el mensaje es JSON con ContentType y ContentEncoding (utf-8)");

        Consola.Recuerda(
            "Una ruta mal escrita no falla al desplegar: falla en silencio en el dispositivo. Valida el manifiesto (lección 7).",
            "Filtrar en la ruta (WHERE) es más barato que filtrar en un módulo, pero solo mira propiedades y cuerpo.",
            "Este simulador entiende un subconjunto (AND y comparaciones); el real tiene OR, NOT, paréntesis y funciones.");
    }
}
