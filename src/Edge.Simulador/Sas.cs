// Sas.cs · el token SAS con el que un dispositivo con clave simétrica se presenta ante IoT Hub.
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace Edge.Simulador;

public static class Sas
{
    /// <summary>
    /// SharedAccessSignature sr={recurso}&amp;sig={firma}&amp;se={vencimiento}: la firma es HMAC-SHA256, con la clave (en
    /// base64) del dispositivo, de «recurso codificado + \n + vencimiento en segundos Unix». Quien tiene la clave puede
    /// fabricar tokens: por eso en producción se prefieren certificados X.509 y, en IoT Edge, la clave vive en el
    /// servicio de identidad (aziot-identityd/keyd, idealmente en un TPM o HSM), no en los módulos.
    /// </summary>
    public static string Token(string recurso, string claveBase64, DateTimeOffset vence, string? politica = null)
    {
        var sr = WebUtility.UrlEncode(recurso);
        var se = vence.ToUnixTimeSeconds();
        using var hmac = new HMACSHA256(Convert.FromBase64String(claveBase64));
        var firma = Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes($"{sr}\n{se}")));
        return $"SharedAccessSignature sr={sr}&sig={WebUtility.UrlEncode(firma)}&se={se}" + (politica is null ? "" : $"&skn={politica}");
    }
}
