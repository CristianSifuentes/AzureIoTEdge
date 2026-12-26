// Despliegues.cs · despliegues automáticos y por capas: qué manifiesto termina recibiendo CADA dispositivo.
using System.Text.Json.Nodes;

namespace Edge.Simulador;

/// <summary>
/// Un despliegue automático vive en IoT Hub, no en el dispositivo: un contenido, una condición de destino sobre las
/// etiquetas del gemelo del dispositivo (tags.ambiente='produccion') y una prioridad. Un despliegue POR CAPAS agrega o
/// cambia partes sueltas (properties.desired.modules.monitor) encima de un despliegue base.
/// </summary>
public sealed record Despliegue(string Nombre, int Prioridad, string CondicionDeDestino, JsonObject ModulesContent, bool PorCapas = false);

public static class Despliegues
{
    /// <summary>
    /// Lo que recibe un dispositivo con estas etiquetas:
    ///   1. solo cuentan los despliegues cuya condición de destino se cumple;
    ///   2. de los BASE (completos), gana el de mayor prioridad: no se mezclan entre sí;
    ///   3. encima se aplican las CAPAS, de menor a mayor prioridad: si dos capas tocan la misma propiedad, gana la de mayor prioridad.
    /// </summary>
    public static JsonObject Combinar(IEnumerable<Despliegue> despliegues, JsonObject etiquetas, List<string>? notas = null)
    {
        notas ??= [];
        var dispositivo = new JsonObject { ["tags"] = etiquetas.DeepClone() };
        var aplicables = despliegues.Where(d => Condicion.Parsear(d.CondicionDeDestino).Evaluar(c => Condicion.Camino(dispositivo, c))).ToList();
        foreach (var d in despliegues.Except(aplicables)) notas.Add($"{d.Nombre}: no aplica ({d.CondicionDeDestino})");

        var base_ = aplicables.Where(d => !d.PorCapas).MaxBy(d => d.Prioridad)
                    ?? throw new InvalidOperationException("Ningún despliegue base aplica a este dispositivo: sin base, las capas no tienen sobre qué ponerse.");
        foreach (var d in aplicables.Where(d => !d.PorCapas && d != base_)) notas.Add($"{d.Nombre}: base de menor prioridad ({d.Prioridad}), ignorado");
        notas.Add($"{base_.Nombre}: base (prioridad {base_.Prioridad})");

        var resultado = (JsonObject)base_.ModulesContent.DeepClone();
        var quien = new Dictionary<string, string>();
        foreach (var capa in aplicables.Where(d => d.PorCapas).OrderBy(d => d.Prioridad))
        {
            foreach (var (modulo, propiedades) in capa.ModulesContent)
                foreach (var (camino, valor) in (JsonObject)propiedades!)
                {
                    var clave = $"{modulo}/{camino}";
                    if (quien.TryGetValue(clave, out var anterior)) notas.Add($"{capa.Nombre} (prioridad {capa.Prioridad}) pisa a {anterior} en {clave}");
                    quien[clave] = capa.Nombre;
                    Poner(resultado, modulo, camino, valor!.DeepClone());
                }
            notas.Add($"{capa.Nombre}: capa (prioridad {capa.Prioridad})");
        }
        return new JsonObject { ["modulesContent"] = resultado };
    }

    /// <summary>«properties.desired.modules.monitor» dentro de $edgeAgent → resultado[$edgeAgent]["properties.desired"]["modules"]["monitor"].</summary>
    private static void Poner(JsonObject contenido, string modulo, string camino, JsonNode valor)
    {
        const string Raiz = "properties.desired";
        if (!camino.StartsWith(Raiz)) throw new FormatException($"Una capa solo puede tocar {Raiz}…, no «{camino}».");
        var nodo = (JsonObject)((contenido[modulo] ??= new JsonObject())[Raiz] ??= new JsonObject());
        var partes = camino.Length > Raiz.Length ? camino[(Raiz.Length + 1)..].Split('.') : [];
        if (partes.Length == 0) { contenido[modulo]![Raiz] = valor; return; }
        foreach (var parte in partes[..^1]) nodo = (JsonObject)(nodo[parte] ??= new JsonObject());
        nodo[partes[^1]] = valor;
    }
}
