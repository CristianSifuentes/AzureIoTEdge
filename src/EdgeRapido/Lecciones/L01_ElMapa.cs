// L01 · el mapa: quién es quién en un dispositivo IoT Edge.
using Edge.Modulos;
using Edge.Simulador;

namespace EdgeRapido.Lecciones;

public static class L01_ElMapa
{
    public static async Task EjecutarAsync(CancellationToken ct)
    {
        Consola.Leccion(1, "El mapa", "La nube (IoT Hub) dice QUÉ debe correr; el dispositivo lo hace correr y decide en el sitio. Cinco piezas.");
        Consola.Bloque("""
          ┌──────────────── Azure IoT Hub ────────────────┐
          │ gemelos · manifiesto de despliegue · métodos  │
          └───────────────────────▲───────────────────────┘
                                  │ AMQP / MQTT (sale; no hay que abrir puertos de entrada)
┌─────────────────────── dispositivo IoT Edge ─────────────────────────┐
│ aziot-edged   identidad, certificados, arranque (servicio del SO)     │
│ edgeAgent     lee el manifiesto y RECONCILIA los contenedores         │
│ edgeHub       broker local: rutas, gemelos, guarda sin conexión       │
│ sensor ──temperatura──▶ [ruta] ──▶ filtro ──alertas──▶ [ruta] ──▶ ☁   │
└───────────────────────────────────────────────────────────────────────┘
""");

        Consola.Paso("Lo mismo, corriendo: 14 lecturas entran, solo las alertas suben");
        var (hub, sensor, filtro) = await Comun.ArmarAsync();
        for (var i = 0; i < 14; i++) await SensorDeTemperatura.PublicarAsync(sensor, SensorDeTemperatura.Medir(i, Comun.T0.AddSeconds(5 * i)), ct);
        Consola.Ok($"El filtro recibió {filtro.Recibidas} lecturas; a la nube subieron {hub.EnLaNube.Count} mensajes (umbral {filtro.Umbral} °C).");
        foreach (var m in hub.EnLaNube) Consola.Info($"☁ {Comun.Corto(m)}");

        Consola.Recuerda(
            "IoT Edge 1.6 LTS es la versión con soporte (hasta noviembre de 2028). 1.5 LTS terminó el 10 de noviembre de 2026.",
            "Ahorro de ancho de banda y menor latencia: se decide en el sitio y solo sube lo que importa.",
            "El dispositivo inicia la conexión hacia IoT Hub: no hace falta exponerlo a internet.");
    }
}
