// Gemelos.cs · la regla de los parches de un gemelo: se mezclan por propiedad, y null BORRA.
using System.Text.Json.Nodes;

namespace Edge.Simulador;

public static class Gemelos
{
    /// <summary>
    /// Aplica un parche como lo hace IoT Hub: los objetos se mezclan propiedad por propiedad, los valores se reemplazan,
    /// y una propiedad en null se elimina. Las que empiezan con $ ($version, $metadata) las administra el servicio.
    /// </summary>
    public static void Mezclar(JsonObject destino, JsonObject parche)
    {
        foreach (var (clave, valor) in parche)
        {
            if (clave.StartsWith('$')) continue;
            if (valor is null) destino.Remove(clave);
            else if (valor is JsonObject sub && destino[clave] is JsonObject actual) Mezclar(actual, sub);
            else destino[clave] = valor.DeepClone();
        }
    }
}
