// Program.cs · el índice de lecciones. Cada lección es un archivo en Lecciones/ y se corre sola.
using System.Text;
using EdgeRapido.Lecciones;

Console.OutputEncoding = Encoding.UTF8;

(int Numero, string Nombre, Func<CancellationToken, Task> Ejecutar)[] lecciones =
[
    (1, "El mapa", L01_ElMapa.EjecutarAsync),
    (2, "Un módulo", L02_UnModulo.EjecutarAsync),
    (3, "Rutas", L03_Rutas.EjecutarAsync),
    (4, "El gemelo del módulo", L04_Gemelo.EjecutarAsync),
    (5, "Métodos directos", L05_Metodos.EjecutarAsync),
    (6, "Sin conexión", L06_SinConexion.EjecutarAsync),
    (7, "edgeAgent y el manifiesto", L07_EdgeAgent.EjecutarAsync),
    (8, "Despliegues por capas", L08_Capas.EjecutarAsync),
    (9, "Identidad", L09_Identidad.EjecutarAsync),
    (10, "Del simulador al dispositivo", L10_DispositivoReal.EjecutarAsync),
];

using var cancelar = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancelar.Cancel(); };

if (args is ["--todas"])
{
    foreach (var l in lecciones) await l.Ejecutar(cancelar.Token);
}
else if (args is [var n] && int.TryParse(n, out var numero) && lecciones.FirstOrDefault(l => l.Numero == numero) is { Ejecutar: not null } elegida)
{
    await elegida.Ejecutar(cancelar.Token);
}
else
{
    Console.WriteLine("Azure IoT Edge 1.6, en 10 lecciones que corren sin dispositivo ni suscripción de Azure.\n");
    foreach (var l in lecciones) Console.WriteLine($"  dotnet run --project src/EdgeRapido -- {l.Numero,-2}  {l.Nombre}");
    Console.WriteLine("  dotnet run --project src/EdgeRapido -- --todas");
}
