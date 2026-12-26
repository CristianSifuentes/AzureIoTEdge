// Condicion.cs · el WHERE de una ruta y la condición de destino de un despliegue (un subconjunto).
using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Edge.Simulador;

/// <summary>
/// Un SUBCONJUNTO del lenguaje de consultas de IoT Hub, suficiente para aprender:
///   campo operador valor [AND campo operador valor …]
///   campos: una propiedad de aplicación (nivel), una del sistema ($connectionModuleId), del cuerpo JSON ($body.temperatura)
///           o una etiqueta del gemelo del dispositivo (tags.ambiente)
///   operadores: = != &lt;&gt; &lt; &gt; &lt;= &gt;=      valores: 'texto', número, true, false
/// El real también tiene OR, NOT, paréntesis y funciones (IS_DEFINED, …): si escribes eso aquí, falla diciendo qué falta.
/// </summary>
public sealed partial class Condicion
{
    [GeneratedRegex(@"^\s*([\w$.]+)\s*(=|!=|<>|<=|>=|<|>)\s*('(?:[^']*)'|-?\d+(?:\.\d+)?|true|false)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex Comparacion();

    private readonly List<(string Campo, string Operador, JsonNode Valor)> _partes = [];

    public string Texto { get; }

    private Condicion(string texto) => Texto = texto;

    public static Condicion Parsear(string texto)
    {
        var c = new Condicion(texto.Trim());
        foreach (var parte in Regex.Split(texto, @"\s+AND\s+", RegexOptions.IgnoreCase))
        {
            var m = Comparacion().Match(parte);
            if (!m.Success)
                throw new FormatException($"El simulador no entiende «{parte.Trim()}». Solo: campo op valor, unidas con AND (sin OR, NOT, paréntesis ni funciones).");
            var crudo = m.Groups[3].Value;
            JsonNode valor = crudo.StartsWith('\'') ? JsonValue.Create(crudo.Trim('\''))
                : bool.TryParse(crudo, out var b) ? JsonValue.Create(b)
                : JsonValue.Create(double.Parse(crudo, CultureInfo.InvariantCulture));
            c._partes.Add((m.Groups[1].Value, m.Groups[2].Value, valor));
        }
        return c;
    }

    /// <summary>Evalúa con un «resolvedor» que dice cuánto vale cada campo (null si no existe: entonces la comparación es falsa).</summary>
    public bool Evaluar(Func<string, JsonNode?> resolver) => _partes.All(p => Comparar(resolver(p.Campo), p.Operador, p.Valor));

    private static bool Comparar(JsonNode? actual, string op, JsonNode esperado)
    {
        if (actual is not JsonValue a) return false;
        var e = (JsonValue)esperado;
        int orden;
        if (e.TryGetValue<double>(out var numero))
        {
            if (!TryNumero(a, out var n)) return false;
            orden = n.CompareTo(numero);
        }
        else if (e.TryGetValue<bool>(out var logico))
        {
            if (!a.TryGetValue<bool>(out var l) && !bool.TryParse(a.ToString(), out l)) return false;
            orden = l == logico ? 0 : 1;
        }
        else
        {
            orden = string.CompareOrdinal(a.ToString(), e.GetValue<string>());
        }
        return op switch
        {
            "=" => orden == 0, "!=" or "<>" => orden != 0, "<" => orden < 0, ">" => orden > 0, "<=" => orden <= 0, ">=" => orden >= 0,
            _ => false,
        };
    }

    private static bool TryNumero(JsonValue v, out double n)
        => v.TryGetValue(out n) || double.TryParse(v.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out n);

    /// <summary>Navega un JSON por un camino con puntos: «a.b.c».</summary>
    public static JsonNode? Camino(JsonNode? raiz, string camino)
    {
        foreach (var parte in camino.Split('.'))
            raiz = raiz is JsonObject o ? o[parte] : null;
        return raiz;
    }
}
