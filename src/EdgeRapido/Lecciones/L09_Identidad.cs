// L09 · identidad y seguridad: cómo se presenta un dispositivo ante IoT Hub.
using Edge.Simulador;

namespace EdgeRapido.Lecciones;

public static class L09_Identidad
{
    public static Task EjecutarAsync(CancellationToken ct)
    {
        Consola.Leccion(9, "Identidad", "Cada dispositivo y cada módulo tiene identidad propia en IoT Hub. Clave simétrica para aprender; X.509 para producción.");

        Consola.Paso("Clave simétrica: un token SAS firmado con HMAC-SHA256");
        var clave = Convert.ToBase64String("clave-de-ejemplo-de-32-bytes!!!!"u8.ToArray()); // de ejemplo: nunca escribas una clave real en el código
        var recurso = "mi-hub.azure-devices.net/devices/prensa-norte-01/modules/filtro";
        var token = Sas.Token(recurso, clave, Comun.T0.AddHours(1));
        Consola.Info(token);
        Consola.Mal($"Mismo recurso, una hora más: otra firma → {Sas.Token(recurso, clave, Comun.T0.AddHours(2))[^20..]}");
        Consola.Nota("Quien tiene la clave fabrica tokens. Por eso en IoT Edge los MÓDULOS no ven la clave: piden tokens al servicio de identidad.");

        Consola.Paso("Las opciones, de menos a más seguras");
        Consola.Info("1. Clave simétrica en /etc/aziot/config.toml        → para aprender y pruebas");
        Consola.Info("2. Certificado X.509 (CA propia o comercial)         → producción");
        Consola.Info("3. X.509 o TPM con la clave en hardware (HSM/TPM)    → producción, la clave no se puede copiar");
        Consola.Info("DPS (Device Provisioning Service): el dispositivo se registra solo al arrancar, con su certificado; sin registrar uno por uno.");

        Consola.Paso("La configuración del dispositivo (config.toml), en su forma mínima");
        Consola.Bloque("""
[provisioning]
source = "dps"
global_endpoint = "https://global.azure-devices-provisioning.net"
id_scope = "<id scope de tu DPS>"
[provisioning.attestation]
method = "x509"
registration_id = "prensa-norte-01"
identity_cert = "file:///var/secrets/prensa-norte-01.pem"
identity_pk = "file:///var/secrets/prensa-norte-01.key.pem"
""");
        Consola.Info("Después: sudo iotedge config apply");

        Consola.Recuerda(
            "Rota certificados antes de que venzan: un dispositivo con el certificado vencido no se conecta y hay que ir a verlo.",
            "Nunca subas config.toml ni llaves al repositorio.",
            "Los módulos hablan con edgeHub por TLS con certificados que emite el runtime; tú no manejas esas claves.");
        return Task.CompletedTask;
    }
}
