#!/bin/bash
# Carga de ponta a ponta com o Simulator (spec 010): sobe o ambiente de carga, prepara o mundo virtual, roda o k6 e
# escreve o relatório com as metas. Roda na máquina, fora do CI. Tudo em contêiner.
#
# Uso, na raiz do repositório (Git Bash ou WSL):
#   bash tools/carga/rodar.sh
#   RITMO=300 DURACAO=10m TOTAL=1000000 SEMENTE=42 CONSENTIMENTOS=20000 bash tools/carga/rodar.sh
# Termina com erro se alguma meta não passou. O relatório fica em tools/carga/saida/relatorio.md.
set -uo pipefail
# Sem -e: a saúde e o relatório rodam mesmo se um passo do meio falhar; o código de saída é o do relatório.

export RITMO="${RITMO:-150}"
export DURACAO="${DURACAO:-5m}"
TOTAL="${TOTAL:-1000000}"
SEMENTE="${SEMENTE:-42}"
CONSENTIMENTOS="${CONSENTIMENTOS:-20000}"
# Tempo para o Coletor criar os fluxos dos consentimentos publicados antes da carga.
AQUECER="${AQUECER:-30}"

compose() {
  MSYS_NO_PATHCONV=1 docker compose -p open-finance-coletor-carga --env-file tools/carga/carga.env \
    -f docker-compose.yml -f tools/carga/docker-compose.carga.yml \
    --profile coletor --profile simulator --profile carga "$@"
}

mkdir -p tools/carga/saida
rm -f tools/carga/saida/resumo-k6.json tools/carga/saida/saude-*.json tools/carga/saida/relatorio.md

echo "== Subir o ambiente de carga"
compose up -d --build --wait coletor simulator ingestor-mqd ingestor-pcm || exit 1
compose build ferramenta

echo "== Preparar o mundo virtual (total $TOTAL, semente $SEMENTE, $CONSENTIMENTOS consentimentos)"
compose run --rm ferramenta carga preparar --total "$TOTAL" --semente "$SEMENTE" --consentimentos "$CONSENTIMENTOS" || exit 1
echo "== Aquecer $AQUECER s (o Coletor cria os fluxos)"
sleep "$AQUECER"

echo "== Saúde antes"
compose run --rm ferramenta carga saude --saida /carga/saida/saude-antes.json || true

echo "== Carga: $RITMO/s em cada caminho por $DURACAO"
compose run --rm -e RITMO -e DURACAO k6 run --quiet /carga/gateway.js

echo "== Saúde depois"
sleep 30
compose run --rm ferramenta carga saude --saida /carga/saida/saude-depois.json || true

echo "== Relatório"
compose run --rm ferramenta carga relatorio --esperar 00:00:00
