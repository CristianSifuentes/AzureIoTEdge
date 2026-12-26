# Una imagen para los dos módulos (sensor y filtro); el manifiesto elige cuál con la variable MODULO.
# Construir desde la raíz del repo:
#   docker build -f src/Edge.Host/Dockerfile -t <registro>/edge-rapido:0.1.0 .
# Para ARM64 (por ejemplo, una Raspberry Pi 4/5 con un SO de 64 bits): agrega --platform linux/arm64 (con buildx).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS compilar
WORKDIR /src
COPY src/Edge.Modulos/Edge.Modulos.csproj src/Edge.Modulos/
COPY src/Edge.Host/Edge.Host.csproj src/Edge.Host/
RUN dotnet restore src/Edge.Host/Edge.Host.csproj
COPY src/Edge.Modulos/ src/Edge.Modulos/
COPY src/Edge.Host/ src/Edge.Host/
RUN dotnet publish src/Edge.Host/Edge.Host.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/runtime:10.0
WORKDIR /app
COPY --from=compilar /app .
# Sin privilegios: las imágenes de .NET traen el usuario «app».
USER app
ENTRYPOINT ["dotnet", "Edge.Host.dll"]
