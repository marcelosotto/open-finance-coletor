# syntax=docker/dockerfile:1.7
# Imagem do Host do Coletor (worker da coleta, API de operação e gateway de medição). O catálogo vai embutido no
# assembly OpenFinance.Coletor.Catalogo, então a imagem não baixa as specs (research R3).

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY config/ config/
COPY contratos/ contratos/
COPY openapi/ openapi/
COPY src/ src/
RUN dotnet restore src/OpenFinance.Coletor.Host/OpenFinance.Coletor.Host.csproj
RUN dotnet publish src/OpenFinance.Coletor.Host/OpenFinance.Coletor.Host.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "OpenFinance.Coletor.Host.dll"]
