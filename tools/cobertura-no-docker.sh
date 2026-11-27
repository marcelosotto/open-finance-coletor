#!/bin/bash
# Roda na máquina os mesmos portões do CI: formatação, build, specs, catálogo, diferenças das
# specs, testes com cobertura, portão de cobertura e as três imagens. É o portão antes do merge;
# o CI do GitHub só roda na main e pelo botão manual.
#
# O pipeline roda num contêiner Linux, que também serve para máquinas Windows em que o Controle de
# Aplicativo bloqueia as DLLs instrumentadas pelo coverlet. Os testes de integração usam o Docker
# do host pelo socket montado. As imagens são montadas pelo Docker do host no fim.
#
# Uso, na raiz do repositório (Git Bash ou WSL):
#   bash tools/cobertura-no-docker.sh               # tudo
#   bash tools/cobertura-no-docker.sh --sem-imagens # pula as imagens
set -euo pipefail

if [ "${1:-}" != "--dentro" ]; then
  raiz="$(pwd)"
  imagens=1
  [ "${1:-}" = "--sem-imagens" ] && imagens=0

  # O specs.lock.json da main, para listar as operações que mudam quando o commit fixado muda.
  base="$(mktemp -d)"
  trap 'rm -rf "$base"' EXIT
  git fetch -q origin main 2>/dev/null || true
  git show origin/main:specs.lock.json > "$base/base.lock.json" 2>/dev/null || rm -f "$base/base.lock.json"

  MSYS_NO_PATHCONV=1 docker run --rm \
    -v "$raiz:/repo:ro" \
    -v "$base:/base:ro" \
    -v /var/run/docker.sock:/var/run/docker.sock \
    -e TESTCONTAINERS_HOST_OVERRIDE=host.docker.internal \
    -e DOTNET_NOLOGO=1 \
    mcr.microsoft.com/dotnet/sdk:10.0 \
    bash /repo/tools/cobertura-no-docker.sh --dentro

  if [ "$imagens" = 1 ]; then
    echo "== Imagens"
    docker build -q -t coletor-portoes:local .
    docker build -q -t coletor-portoes-ingestor:local -f tools/OpenFinance.Coletor.IngestorFalso/Dockerfile .
    docker build -q -t coletor-portoes-proxy:local -f tools/OpenFinance.Coletor.ProxyFalso/Dockerfile .
  fi
  echo "== Portões verdes"
  exit 0
fi

# Dentro do contêiner: copia o código sem bin/ e obj/ do Windows, com fim de linha LF como no
# checkout do CI, e roda o pipeline.
mkdir -p /src
cd /repo
tar --exclude='./.git' --exclude='./.claude' --exclude='*/bin' --exclude='*/obj' --exclude='*/TestResults' -cf - . | (cd /src && tar xf -)
cd /src
# As specs oficiais em .specs ficam como vieram: o SHA-256 delas é conferido byte a byte.
find . -path ./.specs -prune -o -type f \( -name '*.cs' -o -name '*.csproj' -o -name '*.props' -o -name '*.targets' -o -name '*.slnx' \
  -o -name '*.json' -o -name '*.feature' -o -name '*.yaml' -o -name '*.yml' -o -name '.editorconfig' \) \
  -print0 | xargs -0 -r sed -i 's/\r$//'

ferramenta="dotnet run --project tools/OpenFinance.Coletor.Ferramentas --no-build --"
echo "== Restaurar"
dotnet restore OpenFinance.Coletor.slnx -v q
echo "== Formatação"
dotnet format OpenFinance.Coletor.slnx --verify-no-changes --no-restore
echo "== Build e análise estática"
dotnet build OpenFinance.Coletor.slnx --no-restore -warnaserror -v q
echo "== Specs e catálogo"
[ -d .specs ] || $ferramenta specs baixar
$ferramenta specs verificar
$ferramenta catalogo conferir
if [ -f /base/base.lock.json ] && ! cmp -s /base/base.lock.json specs.lock.json; then
  $ferramenta specs diferencas --base /base/base.lock.json --novo specs.lock.json --resumo /dev/stdout
fi
echo "== Testes"
dotnet test OpenFinance.Coletor.slnx --no-build --collect:"XPlat Code Coverage"
echo "== Cobertura"
$ferramenta cobertura conferir --relatorios "tests/**/coverage.cobertura.xml" --filtro-dominio "OpenFinance.Coletor.Dominio.*;OpenFinance.Coletor.Catalogo.Dominio.*;OpenFinance.Coletor.Captura.Envio.Dominio.*;OpenFinance.Coletor.Contrato.Eventos.*;OpenFinance.Coletor.Contrato.IdDoEvento;OpenFinance.Coletor.Captura.Gateway.Dominio.*;OpenFinance.Coletor.Pseudonimo.Dominio.*"
resumo="Cenários adiados (aparecem como ignorados no resultado dos testes):"
for tag in spec-005 spec-008 pendente-q19 pendente-lista-pcm medido-pela-carga; do
  n=$(grep -rh -A2 "@$tag" docs/01-requisitos/gherkin/*.feature | grep -cE "Cenário|Exemplos" || true)
  resumo="$resumo $tag=$n"
done
echo "$resumo"
