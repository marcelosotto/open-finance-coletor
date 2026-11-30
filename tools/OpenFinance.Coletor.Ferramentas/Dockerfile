# syntax=docker/dockerfile:1.7
# A ferramenta do Coletor num contêiner, para o roteiro de carga (spec 010) rodar na rede do compose e em máquinas em
# que o Controle de Aplicativo bloqueia executáveis montados localmente. Não vai para produção.
# Build na raiz do repositório: docker build -f tools/OpenFinance.Coletor.Ferramentas/Dockerfile .

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY config/ config/
COPY contratos/ contratos/
COPY openapi/ openapi/
COPY src/ src/
COPY tools/OpenFinance.Coletor.Ferramentas/ tools/OpenFinance.Coletor.Ferramentas/
RUN dotnet restore tools/OpenFinance.Coletor.Ferramentas/OpenFinance.Coletor.Ferramentas.csproj
RUN dotnet publish tools/OpenFinance.Coletor.Ferramentas/OpenFinance.Coletor.Ferramentas.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
ENTRYPOINT ["dotnet", "OpenFinance.Coletor.Ferramentas.dll"]
