// L06 · sin conexión: store and forward y tiempo de vida.
using Edge.Modulos;
using Edge.Simulador;

namespace EdgeRapido.Lecciones;

public static class L06_SinConexion
{
    public static async Task EjecutarAsync(CancellationToken ct)
    {
        Consola.Leccion(6, "Sin conexión", "Sin internet, el dispositivo sigue decidiendo. edgeHub guarda lo que va a la nube y lo envía en orden al volver.");
        var reloj = new RelojManual(Comun.T0);
        var (hub, sensor, filtro) = await Comun.ArmarAsync(reloj);
        hub.TiempoDeVida = TimeSpan.FromHours(2);

        Consola.Paso("Se cae la conexión 3 horas; hay un pico de temperatura cada 35 minutos");
        hub.Desconectar();
        for (var i = 0; i < 6; i++)
        {
            await SensorDeTemperatura.PublicarAsync(sensor, new Lectura("prensa-1", 32 + i, reloj.GetUtcNow()), ct);
            reloj.Avanzar(TimeSpan.FromMinutes(35));
        }
        Consola.Info($"El filtro siguió trabajando: {filtro.Alertas} alertas. En la nube: {hub.EnLaNube.Count}. Guardadas: {hub.PendientesParaLaNube}.");

        Consola.Paso("Vuelve la conexión");
        var enviadas = hub.Reconectar();
        Consola.Ok($"Enviadas {enviadas}, en el orden en que ocurrieron: {string.Join(" → ", hub.EnLaNube.Select(m => m.Leer<Alerta>()!.Temperatura + "°"))}");
        Consola.Mal($"Caducadas {hub.Caducados}: esperaron más que el tiempo de vida (2 h) y se descartaron.");

        Consola.Recuerda(
            "storeAndForwardConfiguration.timeToLiveSecs en $edgeHub: 7200 s por defecto. Súbelo si las caídas son largas.",
            "Lo guardado vive en el disco del contenedor de edgeHub: monta un volumen (createOptions) o se pierde al recrearlo.",
            "Calcula el espacio: mensajes por segundo × tamaño × tiempo de vida.");
    }
}
