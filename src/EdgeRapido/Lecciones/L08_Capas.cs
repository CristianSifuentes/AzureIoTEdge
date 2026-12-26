// L08 · despliegues automáticos y por capas: una flota, no un dispositivo.
using System.Text.Json.Nodes;
using Edge.Simulador;

namespace EdgeRapido.Lecciones;

public static class L08_Capas
{
    public static Task EjecutarAsync(CancellationToken ct)
    {
        Consola.Leccion(8, "Despliegues por capas", "Para una flota no se despliega dispositivo por dispositivo: IoT Hub elige el manifiesto según las etiquetas de cada uno.");
        var base_ = (JsonObject)Comun.Leer("deployment.json")["modulesContent"]!.DeepClone();
        var monitoreo = (JsonObject)Comun.Leer("capa-monitoreo.json")["modulesContent"]!.DeepClone();
        var umbralNorte = new JsonObject { ["filtro"] = new JsonObject { ["properties.desired.umbral"] = 26 } };
        var umbralPrueba = new JsonObject { ["filtro"] = new JsonObject { ["properties.desired.umbral"] = 20 } };

        Despliegue[] despliegues =
        [
            new("base-planta", 10, "tags.ambiente='produccion'", base_),
            new("capa-monitoreo", 20, "tags.ambiente='produccion' AND tags.planta='norte'", monitoreo, PorCapas: true),
            new("capa-umbral-norte", 30, "tags.planta='norte'", umbralNorte, PorCapas: true),
            new("capa-umbral-prueba", 40, "tags.piloto=true", umbralPrueba, PorCapas: true),
        ];
        foreach (var d in despliegues) Consola.Info($"{d.Nombre,-19} {(d.PorCapas ? "capa" : "base"),-4} prioridad {d.Prioridad,2} · {d.CondicionDeDestino}");

        foreach (var (dispositivo, etiquetas) in new[]
                 {
                     ("prensa-norte-01", new JsonObject { ["ambiente"] = "produccion", ["planta"] = "norte" }),
                     ("prensa-norte-02", new JsonObject { ["ambiente"] = "produccion", ["planta"] = "norte", ["piloto"] = true }),
                     ("prensa-sur-01", new JsonObject { ["ambiente"] = "produccion", ["planta"] = "sur" }),
                 })
        {
            Consola.Paso($"{dispositivo} {etiquetas.ToJsonString()}");
            var notas = new List<string>();
            var final = Manifiesto.Leer(Despliegues.Combinar(despliegues, etiquetas, notas));
            foreach (var n in notas) Consola.Nota(n);
            Consola.Ok($"módulos: {string.Join(", ", final.Modulos.Select(m => m.Nombre))} · rutas: {final.Rutas.Count} · umbral del filtro: {final.GemelosDeseados["filtro"]["umbral"]}");
        }

        Consola.Recuerda(
            "az iot edge deployment create --deployment-id … --content … --target-condition \"tags.planta='norte'\" --priority 30 [--layered]",
            "Las etiquetas viven en el gemelo del DISPOSITIVO: cambiarlas mueve al dispositivo de despliegue, sin tocarlo.",
            "Base = el despliegue completo (con $edgeAgent y $edgeHub). Capas = piezas encima. Entre capas en conflicto gana la de mayor prioridad.");
        return Task.CompletedTask;
    }
}
