// Lo que cada lección afirma, comprobado contra el simulador; y el manifiesto real, validado.
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Edge.Modulos;
using Edge.Simulador;

namespace Edge.Tests;

public class RutasTests
{
    [Theory]
    [InlineData("/*", true)]
    [InlineData("/messages/*", true)]
    [InlineData("/messages/modules/sensor/*", true)]
    [InlineData("/messages/modules/sensor/outputs/temperatura", true)]
    [InlineData("/messages/modules/sensor/outputs/humedad", false)]
    [InlineData("/messages/modules/filtro/*", false)]
    public void La_fuente_cubre_con_comodin_o_exacta(string fuente, bool cubre)
        => Assert.Equal(cubre, Ruta.Parsear("r", $"FROM {fuente} INTO $upstream").Cubre("/messages/modules/sensor/outputs/temperatura"));

    [Fact]
    public void Una_ruta_a_un_modulo_dice_modulo_y_entrada()
        => Assert.Equal(("filtro", "entrada"), Ruta.Parsear("r", "FROM /* INTO BrokeredEndpoint(\"/modules/filtro/inputs/entrada\")").Entrada);

    [Theory]
    [InlineData("FROM /* TO $upstream")]
    [InlineData("FROM /* INTO /modules/filtro")]
    [InlineData("FROM /* WHERE a = 1 OR b = 2 INTO $upstream")]
    public void Lo_mal_escrito_falla_al_leerlo(string texto) => Assert.Throws<FormatException>(() => Ruta.Parsear("r", texto));

    [Fact]
    public void La_condicion_mira_propiedades_cuerpo_y_origen()
    {
        var c = Condicion.Parsear("nivel = 'critica' AND $body.temperatura >= 30 AND $connectionModuleId <> 'sensor'");
        JsonNode? Resolver(string campo) => campo switch
        {
            "nivel" => "critica", "$body.temperatura" => 31.5, "$connectionModuleId" => "filtro", _ => null,
        };
        Assert.True(c.Evaluar(Resolver));
        Assert.False(c.Evaluar(campo => campo == "$body.temperatura" ? 29 : Resolver(campo)));
        Assert.False(c.Evaluar(_ => null)); // un campo que no existe no cumple
    }
}

public class EdgeHubTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 26, 8, 0, 0, TimeSpan.Zero);

    private static async Task<(EdgeHubSimulado Hub, IClienteDeModulo Sensor, FiltroDeTemperatura Filtro)> Armar(TimeProvider? reloj = null)
    {
        var hub = new EdgeHubSimulado(reloj);
        hub.DefinirRutas(Manifiesto.Leer(ManifiestoTests.Repo()).Rutas);
        var filtro = new FiltroDeTemperatura(hub.Conectar("filtro"));
        await filtro.IniciarAsync();
        return (hub, hub.Conectar("sensor"), filtro);
    }

    [Fact]
    public async Task Solo_sube_lo_que_pasa_el_umbral()
    {
        var (hub, sensor, filtro) = await Armar();
        foreach (var t in new[] { 20.0, 25.0, 25.1, 40.0 }) await SensorDeTemperatura.PublicarAsync(sensor, new Lectura("p", t, T0));

        Assert.Equal(4, filtro.Recibidas);
        Assert.Equal([25.1, 40.0], hub.EnLaNube.Select(m => m.Leer<Alerta>()!.Temperatura));
        Assert.Equal(["alta", "critica"], hub.EnLaNube.Select(m => m.Propiedades["nivel"]));
        Assert.All(hub.EnLaNube, m => Assert.Equal("filtro", m.ModuloOrigen));
    }

    [Fact]
    public async Task Un_mensaje_espera_en_la_entrada_hasta_que_el_modulo_se_conecta()
    {
        var hub = new EdgeHubSimulado();
        hub.DefinirRutas([new("r", "FROM /messages/modules/sensor/* INTO BrokeredEndpoint(\"/modules/filtro/inputs/entrada\")")]);
        await SensorDeTemperatura.PublicarAsync(hub.Conectar("sensor"), new Lectura("p", 30, T0));

        var filtro = new FiltroDeTemperatura(hub.Conectar("filtro"));
        await filtro.IniciarAsync();

        Assert.Equal(1, filtro.Recibidas);
    }

    [Fact]
    public async Task Cada_ruta_que_cubre_entrega_y_lo_que_ninguna_cubre_se_descarta()
    {
        var hub = new EdgeHubSimulado();
        hub.DefinirRutas([new("a", "FROM /messages/* INTO $upstream"), new("b", "FROM /messages/modules/x/outputs/o INTO $upstream")]);
        await hub.Conectar("x").EnviarAsync("o", new Mensaje([1]));
        Assert.Equal(2, hub.EnLaNube.Count);

        hub.DefinirRutas([new("b", "FROM /messages/modules/x/outputs/o INTO $upstream")]);
        await hub.Conectar("x").EnviarAsync("otra", new Mensaje([1]));
        Assert.Equal(1, hub.Descartados);
    }

    [Fact]
    public async Task Un_mensaje_invalido_se_completa_y_se_cuenta()
    {
        var (hub, sensor, filtro) = await Armar();
        await sensor.EnviarAsync(SensorDeTemperatura.Salida, new Mensaje("no es json"u8.ToArray()));
        Assert.Equal((0, 1), (filtro.Recibidas, filtro.Invalidas));
        Assert.Empty(hub.EnLaNube);
    }

    [Fact] // Regresión: un parche armado en código trae el número como int, no como JsonElement
    public async Task El_umbral_cambia_con_el_gemelo_sea_entero_o_decimal_y_lo_absurdo_se_ignora()
    {
        var (hub, _, filtro) = await Armar();
        await hub.ActualizarDeseadasAsync("filtro", new JsonObject { ["umbral"] = 28 });
        Assert.Equal(28, filtro.Umbral);
        await hub.ActualizarDeseadasAsync("filtro", JsonNode.Parse("""{"umbral": 26.5}""")!.AsObject());
        Assert.Equal(26.5, filtro.Umbral);
        await hub.ActualizarDeseadasAsync("filtro", new JsonObject { ["umbral"] = 999 });
        Assert.Equal(26.5, filtro.Umbral);
        Assert.Equal(26.5, hub.Reportadas("filtro")["umbral"]!.GetValue<double>());
        Assert.Equal(4, hub.Deseadas("filtro")["$version"]!.GetValue<int>());
    }

    [Fact]
    public void Un_parche_mezcla_por_propiedad_y_null_borra()
    {
        var gemelo = JsonNode.Parse("""{"umbral":25,"red":{"wifi":"a","apn":"b"}}""")!.AsObject();
        Gemelos.Mezclar(gemelo, JsonNode.Parse("""{"umbral":null,"red":{"wifi":"c"},"$version":9}""")!.AsObject());
        Assert.Equal("""{"red":{"wifi":"c","apn":"b"}}""", gemelo.ToJsonString());
    }

    [Fact]
    public async Task Metodos_200_501_504_y_404()
    {
        var (hub, _, _) = await Armar();
        Assert.Equal(200, (await hub.InvocarMetodoAsync("filtro", "Estado")).Estado);
        Assert.Equal(501, (await hub.InvocarMetodoAsync("filtro", "NoExiste")).Estado);
        await hub.Conectar("lento").AlLlamarMetodoAsync("M", async _ => { await Task.Delay(1000); return RespuestaDeMetodo.Ok(1); });
        Assert.Equal(504, (await hub.InvocarMetodoAsync("lento", "M", espera: TimeSpan.FromMilliseconds(50))).Estado);
        hub.Desconectar();
        Assert.Equal(404, (await hub.InvocarMetodoAsync("filtro", "Estado")).Estado);
    }

    [Fact]
    public async Task Sin_conexion_guarda_en_orden_y_descarta_lo_que_vence()
    {
        var reloj = new RelojManual(T0);
        var (hub, sensor, _) = await Armar(reloj);
        hub.TiempoDeVida = TimeSpan.FromHours(2);
        hub.Desconectar();
        for (var i = 0; i < 6; i++)
        {
            await SensorDeTemperatura.PublicarAsync(sensor, new Lectura("p", 30 + i, reloj.GetUtcNow()));
            reloj.Avanzar(TimeSpan.FromMinutes(35));
        }
        Assert.Empty(hub.EnLaNube);

        Assert.Equal(3, hub.Reconectar());
        Assert.Equal(3, hub.Caducados);
        Assert.Equal([33.0, 34.0, 35.0], hub.EnLaNube.Select(m => m.Leer<Alerta>()!.Temperatura));
    }
}

public class ManifiestoTests
{
    public static JsonNode Repo(string archivo = "deployment.json") => JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "despliegue", archivo)))!;

    [Fact]
    public void El_manifiesto_del_repo_es_valido_y_usa_el_runtime_1_6()
    {
        var m = Manifiesto.Leer(Repo());
        Assert.Empty(m.Validar());
        Assert.Equal("mcr.microsoft.com/azureiotedge-agent:1.6", m.ImagenAgente);
        Assert.Equal("mcr.microsoft.com/azureiotedge-hub:1.6", m.ImagenHub);
        Assert.Equal(["sensor", "filtro"], m.Modulos.Select(x => x.Nombre));
    }

    [Fact]
    public void Validar_encuentra_lo_que_IoT_Hub_acepta_y_falla_en_el_dispositivo()
    {
        var json = Repo();
        var desired = json["modulesContent"]!["$edgeAgent"]!["properties.desired"]!;
        desired["modules"]!["filtro"]!["settings"]!["image"] = "REGISTRO/edge-rapido:latest";
        desired["modules"]!["filtro"]!["restartPolicy"] = "siempre";
        json["modulesContent"]!["$edgeHub"]!["properties.desired"]!["routes"]!["aFantasma"] = "FROM /* INTO BrokeredEndpoint(\"/modules/fantasma/inputs/x\")";
        json["modulesContent"]!["otro"] = new JsonObject { ["properties.desired"] = new JsonObject { ["a"] = 1 } };

        var problemas = Manifiesto.Leer(json).Validar();

        Assert.Equal(4, problemas.Count);
        Assert.Contains(problemas, p => p.Contains("fantasma"));
        Assert.Contains(problemas, p => p.Contains("latest"));
        Assert.Contains(problemas, p => p.Contains("siempre"));
        Assert.Contains(problemas, p => p.Contains("«otro»"));
    }
}

public class EdgeAgentTests
{
    private static EdgeAgentSimulado Agente(EdgeHubSimulado hub)
    {
        var a = new EdgeAgentSimulado(hub);
        a.Catalogo["filtro"] = async (c, ct) => { await new FiltroDeTemperatura(c).IniciarAsync(ct); await Task.Delay(Timeout.Infinite, ct); };
        a.Catalogo["sensor"] = (_, ct) => Task.Delay(Timeout.Infinite, ct);
        a.Catalogo["roto"] = (_, _) => throw new InvalidOperationException("falla");
        return a;
    }

    [Fact]
    public async Task Reconciliar_crea_no_repite_recrea_y_elimina()
    {
        var hub = new EdgeHubSimulado();
        var agente = Agente(hub);
        var json = ManifiestoTests.Repo();

        Assert.Contains("crear     filtro", string.Join("\n", await agente.AplicarAsync(Manifiesto.Leer(json))));
        Assert.DoesNotContain(await agente.AplicarAsync(Manifiesto.Leer(json)), a => a.StartsWith("crear") || a.StartsWith("recrear"));

        var modulos = json["modulesContent"]!["$edgeAgent"]!["properties.desired"]!["modules"]!.AsObject();
        modulos["filtro"]!["env"]!["MODULO"]!["value"] = "filtro-v2";
        modulos.Remove("sensor");
        var acciones = await agente.AplicarAsync(Manifiesto.Leer(json));

        Assert.Contains(acciones, a => a.StartsWith("recrear   filtro"));
        Assert.Contains(acciones, a => a.StartsWith("eliminar  sensor"));
        Assert.Equal(28, hub.Deseadas("filtro")["umbral"]!.GetValue<int>()); // el gemelo del manifiesto llegó
        await agente.DetenerTodoAsync();
    }

    [Theory]
    [InlineData("on-failure", "failed", EdgeAgentSimulado.MaximoDeReinicios)]
    [InlineData("never", "failed", 0)]
    public async Task Un_modulo_que_falla_se_reinicia_segun_su_politica(string politica, string estado, int reinicios)
    {
        var agente = Agente(new EdgeHubSimulado());
        var json = ManifiestoTests.Repo();
        json["modulesContent"]!["$edgeAgent"]!["properties.desired"]!["modules"]!["roto"] = new JsonObject
        {
            ["status"] = "running", ["restartPolicy"] = politica, ["settings"] = new JsonObject { ["image"] = "r/roto:1" },
        };
        await agente.AplicarAsync(Manifiesto.Leer(json));
        await agente.EsperarAsync(e => e.Any(x => x.Nombre == "roto" && x.Estado == "failed"));

        var roto = agente.Estados.Single(e => e.Nombre == "roto");
        Assert.Equal((estado, reinicios), (roto.Estado, roto.Reinicios));
        await agente.DetenerTodoAsync();
    }
}

public class DesplieguesTests
{
    private static Despliegue Base(int prioridad, string condicion = "tags.ambiente='produccion'")
        => new($"base-{prioridad}", prioridad, condicion, (JsonObject)ManifiestoTests.Repo()["modulesContent"]!.DeepClone());

    private static Despliegue Umbral(string nombre, int prioridad, string condicion, int umbral)
        => new(nombre, prioridad, condicion, new JsonObject { ["filtro"] = new JsonObject { ["properties.desired.umbral"] = umbral } }, PorCapas: true);

    private static readonly JsonObject Norte = new() { ["ambiente"] = "produccion", ["planta"] = "norte" };

    [Fact]
    public void Entre_capas_en_conflicto_gana_la_de_mayor_prioridad_sin_importar_el_orden()
    {
        var a = Umbral("a", 30, "tags.planta='norte'", 26);
        var b = Umbral("b", 40, "tags.planta='norte'", 20);
        foreach (var orden in new[] { new[] { Base(10), a, b }, [b, a, Base(10)] })
            Assert.Equal(20, Manifiesto.Leer(Despliegues.Combinar(orden, (JsonObject)Norte.DeepClone())).GemelosDeseados["filtro"]["umbral"]!.GetValue<int>());
    }

    [Fact]
    public void Una_capa_agrega_un_modulo_y_una_ruta_al_base()
    {
        var capa = new Despliegue("monitoreo", 20, "tags.planta='norte'", (JsonObject)ManifiestoTests.Repo("capa-monitoreo.json")["modulesContent"]!.DeepClone(), PorCapas: true);
        var final = Manifiesto.Leer(Despliegues.Combinar([Base(10), capa], (JsonObject)Norte.DeepClone()));

        Assert.Equal(["sensor", "filtro", "monitor"], final.Modulos.Select(m => m.Nombre));
        Assert.True(final.Rutas.ContainsKey("lecturasAlMonitor"));
        Assert.Empty(final.Validar());
    }

    [Fact]
    public void Los_base_no_se_mezclan_gana_el_de_mayor_prioridad_y_sin_base_no_hay_despliegue()
    {
        var notas = new List<string>();
        Despliegues.Combinar([Base(10), Base(50)], (JsonObject)Norte.DeepClone(), notas);
        Assert.Contains(notas, n => n.StartsWith("base-50: base"));
        Assert.Contains(notas, n => n.StartsWith("base-10: base de menor prioridad"));

        Assert.Throws<InvalidOperationException>(() => Despliegues.Combinar([Base(10, "tags.ambiente='pruebas'")], (JsonObject)Norte.DeepClone()));
    }
}

public class SasTests
{
    [Fact]
    public void El_token_tiene_la_forma_y_la_firma_que_IoT_Hub_verifica()
    {
        var clave = Convert.ToBase64String("clave-de-prueba-de-32-bytes-!!!!"u8.ToArray());
        var vence = new DateTimeOffset(2026, 12, 26, 9, 0, 0, TimeSpan.Zero);
        var token = Sas.Token("hub.azure-devices.net/devices/d1", clave, vence);

        var partes = token["SharedAccessSignature ".Length..].Split('&').Select(p => p.Split('=', 2)).ToDictionary(p => p[0], p => p[1]);
        Assert.Equal("hub.azure-devices.net%2Fdevices%2Fd1", partes["sr"]);
        Assert.Equal(vence.ToUnixTimeSeconds().ToString(), partes["se"]);
        using var hmac = new HMACSHA256(Convert.FromBase64String(clave));
        var esperada = Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes($"{partes["sr"]}\n{partes["se"]}")));
        Assert.Equal(esperada, Uri.UnescapeDataString(partes["sig"]));
        Assert.NotEqual(token, Sas.Token("hub.azure-devices.net/devices/d1", clave, vence.AddHours(1)));
    }
}
