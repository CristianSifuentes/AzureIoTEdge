// L10 · del simulador a un dispositivo real.
namespace EdgeRapido.Lecciones;

public static class L10_DispositivoReal
{
    public static Task EjecutarAsync(CancellationToken ct)
    {
        Consola.Leccion(10, "Del simulador al dispositivo", "Lo que cambia es el IClienteDeModulo (ClienteAzure) y quién lee el manifiesto. Los módulos no cambian.");
        (string Paso, string[] Comandos)[] pasos =
        [
            ("1. En Azure: un IoT Hub y la identidad del dispositivo (marcada como Edge)",
             ["az iot hub create -n <hub> -g <grupo> --sku S1", "az iot hub device-identity create -n <hub> -d prensa-norte-01 --edge-enabled"]),
            ("2. En el dispositivo (Linux): el runtime 1.6",
             ["sudo apt-get install moby-engine aziot-edge   # después de agregar el repositorio de paquetes de Microsoft para tu distribución",
              "sudo iotedge config mp --connection-string '<cadena del dispositivo>'   # para aprender; en producción, DPS + X.509",
              "sudo iotedge config apply", "sudo iotedge check   # revisa conectividad, certificados, DNS, disco y versión"]),
            ("3. La imagen de los módulos, en tu registro de contenedores",
             ["docker build -f src/Edge.Host/Dockerfile -t <registro>/edge-rapido:0.1.0 .", "docker push <registro>/edge-rapido:0.1.0",
              "# en despliegue/deployment.json: reemplaza REGISTRO; si el registro es privado, agrega registryCredentials en runtime.settings"]),
            ("4. Desplegar (un dispositivo, o la flota con despliegues automáticos)",
             ["az iot edge set-modules -n <hub> -d prensa-norte-01 --content despliegue/deployment.json"]),
            ("5. Mirar", ["sudo iotedge list", "sudo iotedge logs filtro -f", "az iot hub monitor-events -n <hub> -d prensa-norte-01",
                          "az iot hub module-twin update -n <hub> -d prensa-norte-01 -m filtro --desired '{\"umbral\": 30}'",
                          "az iot hub invoke-module-method -n <hub> -d prensa-norte-01 -m filtro --method-name Estado"]),
            ("6. Actualizar el runtime (de 1.5 a 1.6, por ejemplo)",
             ["# el paquete aziot-edge (servicio de identidad + daemon) y las imágenes edgeAgent/edgeHub van JUNTOS",
              "# 1.6 ya no soporta Debian 11; Windows usa EFLOW: revisa la tabla de plataformas antes de actualizar"]),
        ];
        foreach (var (paso, comandos) in pasos)
        {
            Consola.Paso(paso);
            foreach (var c in comandos) Consola.Info(c);
        }
        Consola.Recuerda(
            "IoT Edge o Azure IoT Operations: IoT Edge para dispositivos chicos y medianos con IoT Hub; IoT Operations sobre Kubernetes con Azure Arc, con más hardware y protocolos industriales. No hay migración directa de módulos.",
            "Empieza con «iotedge check» siempre que algo no funcione: resuelve la mitad de los problemas.",
            "Los comandos de arriba no se ejecutan aquí: necesitan una suscripción de Azure y un dispositivo.");
        return Task.CompletedTask;
    }
}
