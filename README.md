# AzureIoTEdge

Azure IoT Edge 1.6 LTS en C#, para acortar la curva de aprendizaje: 10 lecciones que corren **sin dispositivo ni
suscripción de Azure** sobre un simulador de edgeHub y edgeAgent, los **mismos módulos** listos para un contenedor real
(`ModuleClient`, Dockerfile), el **mismo manifiesto** que se le da a IoT Hub y 28 pruebas.

```bash
dotnet run --project src/EdgeRapido -- --todas    # las 10 lecciones
dotnet run --project src/EdgeRapido -- 6          # una sola
dotnet test                                       # 28 pruebas
```

Si solo tienes otra versión del runtime: `export DOTNET_ROLL_FORWARD=Major`.

## El estado a diciembre de 2026

| Tema | Dato |
|---|---|
| Versión soportada | **IoT Edge 1.6 LTS** (julio de 2026), con soporte hasta el 14/11/2028 |
| Versión anterior | 1.5 LTS: el soporte **terminó el 10/11/2026** (iba atada a .NET 8). Sin parches de seguridad. |
| De 1.5 a 1.6 | Sin cambios mayores. Se actualizan **juntos** el paquete `aziot-edge` y las imágenes de edgeAgent/edgeHub. 1.6 ya no soporta Debian 11. |
| Windows | Con EFLOW (IoT Edge for Linux on Windows); revisa la tabla de plataformas antes de planear Windows o ARM64. |
| Imágenes del runtime | `mcr.microsoft.com/azureiotedge-agent:1.6` y `azureiotedge-hub:1.6` (1.6.8 al escribir esto) |
| SDK de .NET para módulos | `Microsoft.Azure.Devices.Client` **1.43.0** estable; la 2.0 (`IotHubModuleClient`) sigue en release candidate |
| ¿IoT Edge o Azure IoT Operations? | IoT Edge: dispositivos chicos y medianos con IoT Hub. IoT Operations: el borde sobre Kubernetes con Azure Arc, más hardware, protocolos industriales y Device Registry. No hay migración directa de módulos. |

## El modelo mental: cinco piezas

```
Azure IoT Hub        gemelos (dispositivo y módulos) · manifiesto de despliegue · métodos directos
      ▲  el dispositivo inicia la conexión (AMQP/MQTT): no hay que abrir puertos de entrada
aziot-edged          identidad, certificados y arranque (servicio del sistema operativo)
edgeAgent            lee el manifiesto y RECONCILIA: crea, recrea y elimina contenedores; los reinicia si caen
edgeHub              broker local: rutas entre módulos y hacia la nube; guarda lo que no puede subir
módulos              tus contenedores: entradas y salidas con nombre, gemelo, métodos directos
```

| Necesitas… | Usa | Lección |
|---|---|---|
| Mover datos | Mensajes por salidas y entradas, cableados con **rutas** | 2, 3 |
| Configurar sin redesplegar | **Propiedades deseadas** del gemelo del módulo | 4 |
| Saber qué hace el módulo sin preguntarle | **Propiedades reportadas** | 4 |
| Una orden con respuesta inmediata | **Método directo** | 5 |
| Seguir funcionando sin internet | Store and forward de edgeHub (`timeToLiveSecs`) | 6 |
| Cambiar qué corre en el dispositivo | El **manifiesto** (edgeAgent reconcilia) | 7 |
| Lo mismo para una flota | **Despliegues automáticos y por capas** (etiquetas + prioridad) | 8 |

## Las lecciones

| # | Lección | Lo que muestra |
|---|---|---|
| 1 | El mapa | 14 lecturas entran, 6 alertas suben: decidir en el sitio y subir solo lo que importa. |
| 2 | Un módulo | El contrato con edgeHub y su equivalente en `ModuleClient`; un mensaje que espera a que el módulo arranque; uno inválido. |
| 3 | Rutas | `FROM … WHERE … INTO …`; una alerta que cumple dos rutas se entrega dos veces; lo que ninguna cubre se pierde. |
| 4 | El gemelo | Cambiar el umbral desde la nube; un valor absurdo ignorado y visible; `null` borra. |
| 5 | Métodos directos | 200, 501 (no existe), 504 (no contestó), 404 (desconectado). |
| 6 | Sin conexión | 3 horas sin red: el filtro sigue, edgeHub guarda, al volver sube en orden y descarta lo vencido. |
| 7 | edgeAgent y el manifiesto | `despliegue/deployment.json`: crear, nada que hacer, recrear por versión nueva, un módulo que falla, eliminar. |
| 8 | Despliegues por capas | Tres dispositivos, cuatro despliegues: qué manifiesto recibe cada uno y quién gana un conflicto. |
| 9 | Identidad | El token SAS (HMAC-SHA256), X.509, TPM y DPS; `config.toml` mínimo. |
| 10 | Del simulador al dispositivo | Los comandos de `az` e `iotedge`, en orden, para hacerlo de verdad. |

## Estructura

```
src/Edge.Modulos      IClienteDeModulo (la forma de ModuleClient), SensorDeTemperatura, FiltroDeTemperatura
src/Edge.Simulador    EdgeHubSimulado, EdgeAgentSimulado, Ruta, Condicion, Manifiesto (+ validación), Despliegues, Sas
src/Edge.Host         El contenedor real: ClienteAzure (el adaptador a ModuleClient), Program.cs y Dockerfile
src/EdgeRapido        Las lecciones
despliegue/           deployment.json (el manifiesto real) y capa-monitoreo.json (un despliegue por capas)
tests/Edge.Tests      28 pruebas: rutas, condiciones, gemelos, métodos, sin conexión, manifiesto, edgeAgent, capas, SAS
```

El módulo solo conoce `IClienteDeModulo`. En las lecciones y pruebas lo implementa el simulador; en el dispositivo,
`ClienteAzure` sobre `ModuleClient`. Por eso el filtro que se prueba aquí es **el mismo** que corre en el contenedor.

## Para llevarlo a un dispositivo

```bash
docker build -f src/Edge.Host/Dockerfile -t <registro>/edge-rapido:0.1.0 .
docker push <registro>/edge-rapido:0.1.0
# reemplaza REGISTRO en despliegue/deployment.json (y agrega registryCredentials si el registro es privado)
az iot edge set-modules -n <hub> -d <dispositivo> --content despliegue/deployment.json
sudo iotedge list && sudo iotedge logs filtro -f
```

`Edge.Host` compila contra `Microsoft.Azure.Devices.Client` 1.43.0. La imagen de Docker no se construyó al preparar
este repo (no había imágenes base de .NET descargadas): pruébala en tu máquina antes de mandarla a un dispositivo.

## Lo que el simulador no hace

Es para aprender el modelo, no para reemplazar el runtime: no habla MQTT/AMQP, no persiste en disco, no autentica,
no reentrega los mensajes Abandonados, no implementa prioridades de rutas ni el lenguaje de consultas completo (solo
comparaciones unidas con `AND`), y en vez del retroceso exponencial de edgeAgent reinicia hasta 3 veces.

## Fuentes

- [IoT Edge version history and release notes](https://learn.microsoft.com/azure/iot-edge/version-history)
- [IoT Edge supported platforms](https://learn.microsoft.com/azure/iot-edge/support)
- [Update IoT Edge version on devices](https://learn.microsoft.com/azure/iot-edge/how-to-update-iot-edge)
- [Azure IoT Operations FAQ](https://learn.microsoft.com/azure/iot-operations/troubleshoot/iot-operations-faq)
- [Microsoft.Azure.Devices.Client en NuGet](https://www.nuget.org/packages/Microsoft.Azure.Devices.Client/)
