# syntax=docker/dockerfile:1.7
# Proxy falso do fornecedor de Open Finance, para o ambiente local (spec 003, research R11). Não vai para produção.
# Build na raiz do repositório: docker build -f tools/OpenFinance.Coletor.ProxyFalso/Dockerfile .

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY tools/OpenFinance.Coletor.ProxyFalso/ tools/OpenFinance.Coletor.ProxyFalso/
RUN dotnet restore tools/OpenFinance.Coletor.ProxyFalso/OpenFinance.Coletor.ProxyFalso.csproj
RUN dotnet publish tools/OpenFinance.Coletor.ProxyFalso/OpenFinance.Coletor.ProxyFalso.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "OpenFinance.Coletor.ProxyFalso.dll"]
