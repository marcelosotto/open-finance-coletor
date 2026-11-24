# syntax=docker/dockerfile:1.7
# Ingestor falso dos Validadores, para o ambiente local (spec 002, research R12). Não vai para produção.
# Build na raiz do repositório: docker build -f tools/OpenFinance.Coletor.IngestorFalso/Dockerfile .

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY contratos/ contratos/
COPY src/OpenFinance.Coletor.Contrato/ src/OpenFinance.Coletor.Contrato/
COPY tools/OpenFinance.Coletor.IngestorFalso/ tools/OpenFinance.Coletor.IngestorFalso/
RUN dotnet restore tools/OpenFinance.Coletor.IngestorFalso/OpenFinance.Coletor.IngestorFalso.csproj
RUN dotnet publish tools/OpenFinance.Coletor.IngestorFalso/OpenFinance.Coletor.IngestorFalso.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "OpenFinance.Coletor.IngestorFalso.dll"]
