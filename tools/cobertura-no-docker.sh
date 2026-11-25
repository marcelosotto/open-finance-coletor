#!/bin/bash
# Roda o mesmo pipeline do CI (build, specs, catálogo, testes com cobertura e o portão de
# cobertura) dentro de um contêiner Linux. Serve para máquinas Windows em que o Controle de
# Aplicativo bloqueia as DLLs instrumentadas pelo coverlet. Os testes de integração usam o Docker
# do host pelo socket montado.
#
# Uso, na raiz do repositório (Git Bash ou WSL):
#   bash tools/cobertura-no-docker.sh
set -euo pipefail

if [ "${1:-}" != "--dentro" ]; then
  raiz="$(pwd)"
  MSYS_NO_PATHCONV=1 docker run --rm \
    -v "$raiz:/repo:ro" \
    -v /var/run/docker.sock:/var/run/docker.sock \
    -e TESTCONTAINERS_HOST_OVERRIDE=host.docker.internal \
    -e DOTNET_NOLOGO=1 \
    mcr.microsoft.com/dotnet/sdk:10.0 \
    bash /repo/tools/cobertura-no-docker.sh --dentro
  exit $?
fi

# Dentro do contêiner: copia o código sem bin/ e obj/ do Windows e roda o pipeline.
mkdir -p /src
cd /repo
tar --exclude='./.git' --exclude='*/bin' --exclude='*/obj' --exclude='*/TestResults' -cf - . | (cd /src && tar xf -)
cd /src
ferramenta="dotnet run --project tools/OpenFinance.Coletor.Ferramentas --no-build --"
dotnet restore OpenFinance.Coletor.slnx -v q
dotnet build OpenFinance.Coletor.slnx --no-restore -warnaserror -v q
[ -d .specs ] || $ferramenta specs baixar
$ferramenta specs verificar
$ferramenta catalogo conferir
dotnet test OpenFinance.Coletor.slnx --no-build --collect:"XPlat Code Coverage"
$ferramenta cobertura conferir --relatorios "tests/**/coverage.cobertura.xml" --filtro-dominio "OpenFinance.Coletor.Dominio.*;OpenFinance.Coletor.Catalogo.Dominio.*;OpenFinance.Coletor.Captura.Envio.Dominio.*;OpenFinance.Coletor.Contrato.Eventos.*;OpenFinance.Coletor.Contrato.IdDoEvento;OpenFinance.Coletor.Captura.Gateway.Dominio.*;OpenFinance.Coletor.Pseudonimo.Dominio.*"
