// RelojManual.cs · un TimeProvider que avanza cuando se le dice: horas sin conexión en milisegundos.
namespace Edge.Simulador;

public sealed class RelojManual(DateTimeOffset inicio) : TimeProvider
{
    private DateTimeOffset _ahora = inicio;
    public override DateTimeOffset GetUtcNow() => _ahora;
    public void Avanzar(TimeSpan cuanto) => _ahora += cuanto;
}
