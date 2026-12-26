// L04 · el gemelo del módulo: configuración remota con estado reportado.
using System.Text.Json.Nodes;

namespace EdgeRapido.Lecciones;

public static class L04_Gemelo
{
    public static async Task EjecutarAsync(CancellationToken ct)
    {
        Consola.Leccion(4, "El gemelo del módulo", "Deseadas: lo que la nube quiere. Reportadas: lo que el módulo dice que hace. Configurar sin redesplegar.");
        var (hub, _, filtro) = await Comun.ArmarAsync();

        Consola.Paso("Estado inicial");
        Consola.Info($"deseadas:   {hub.Deseadas("filtro").ToJsonString()}");
        Consola.Info($"reportadas: {hub.Reportadas("filtro").ToJsonString()}");

        Consola.Paso("La nube cambia el umbral a 28 °C");
        await hub.ActualizarDeseadasAsync("filtro", new JsonObject { ["umbral"] = 28 });
        Consola.Ok($"El módulo recibió el parche y ahora usa {filtro.Umbral} °C · reportadas: {hub.Reportadas("filtro")["umbral"]}");
        Consola.Info($"deseadas: {hub.Deseadas("filtro").ToJsonString()}  ($version subió)");

        Consola.Paso("Un valor absurdo: el módulo lo ignora y lo dice");
        await hub.ActualizarDeseadasAsync("filtro", new JsonObject { ["umbral"] = 999 });
        Consola.Mal($"deseadas.umbral = {hub.Deseadas("filtro")["umbral"]} · reportadas.umbral = {hub.Reportadas("filtro")["umbral"]}");
        Consola.Nota("Deseadas ≠ reportadas es una señal: la nube puede alertar sin preguntarle nada al dispositivo.");

        Consola.Paso("null BORRA una propiedad");
        await hub.ActualizarDeseadasAsync("filtro", new JsonObject { ["umbral"] = null });
        Consola.Info($"deseadas: {hub.Deseadas("filtro").ToJsonString()}");

        Consola.Recuerda(
            "El parche trae solo lo que cambió; al arrancar, lee el gemelo completo (pudo cambiar mientras estaba apagado).",
            "Gemelo para configuración y estado (lento, persistente); mensajes para datos; métodos para órdenes con respuesta.",
            "El gemelo tiene límite de tamaño: no es una base de datos.");
    }
}
