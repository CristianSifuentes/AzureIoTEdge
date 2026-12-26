// Ruta.cs · FROM <fuente> [WHERE <condición>] INTO <destino>: la regla con la que edgeHub mueve cada mensaje.
using System.Text.RegularExpressions;

namespace Edge.Simulador;

public sealed partial record Ruta(string Nombre, string Fuente, Condicion? Donde, string Destino)
{
    [GeneratedRegex(@"^\s*FROM\s+(\S+)(?:\s+WHERE\s+(.+?))?\s+INTO\s+(.+?)\s*$", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex Sintaxis();

    [GeneratedRegex(@"^BrokeredEndpoint\(\s*""/modules/([^/""]+)/inputs/([^/""]+)""\s*\)$", RegexOptions.IgnoreCase)]
    private static partial Regex Brokered();

    public const string Nube = "$upstream";

    /// <summary>Si el destino es la entrada de un módulo: (módulo, entrada). Si es la nube: null.</summary>
    public (string Modulo, string Entrada)? Entrada =>
        Brokered().Match(Destino) is { Success: true } m ? (m.Groups[1].Value, m.Groups[2].Value) : null;

    public static Ruta Parsear(string nombre, string texto)
    {
        var m = Sintaxis().Match(texto);
        if (!m.Success) throw new FormatException($"Ruta «{nombre}»: se esperaba FROM <fuente> [WHERE <condición>] INTO <destino>.");
        var ruta = new Ruta(nombre, m.Groups[1].Value, m.Groups[2].Success ? Condicion.Parsear(m.Groups[2].Value) : null, m.Groups[3].Value.Trim());
        if (ruta.Destino != Nube && ruta.Entrada is null)
            throw new FormatException($"Ruta «{nombre}»: el destino debe ser $upstream o BrokeredEndpoint(\"/modules/<módulo>/inputs/<entrada>\").");
        return ruta;
    }

    /// <summary>
    /// ¿La fuente cubre este camino? Las fuentes terminan en un nombre exacto o en «/*»:
    ///   /*  ·  /messages/*  ·  /messages/modules/*  ·  /messages/modules/sensor/*  ·  /messages/modules/sensor/outputs/temperatura
    /// </summary>
    public bool Cubre(string camino) => Fuente.EndsWith("/*") ? camino.StartsWith(Fuente[..^1], StringComparison.Ordinal) : camino == Fuente;
}
