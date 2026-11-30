# Quickstart: Carga de ponta a ponta com o Simulator

**Spec**: [spec.md](spec.md) · **Plano**: [plan.md](plan.md)

Roteiro para medir o Coletor contra o Simulator de verdade, com volume alto. Roda na máquina, fora do CI. Tudo em contêiner: não precisa instalar k6 nem .NET.

## Pré-requisitos

- Docker com uns 8 GB livres para os contêineres.
- O repositório do Simulator ao lado deste (`../open-finance-simulator`) ou em `COLETOR_SIMULATOR_DIR`.
- As portas 28080, 28081, 28180 e 28190 a 28192 livres. O ambiente do back-office pode continuar no ar.

## Um comando

```bash
bash tools/carga/rodar.sh
```

Com outro ritmo, outra duração ou outro mundo:

```bash
RITMO=300 DURACAO=10m TOTAL=1000000 SEMENTE=42 CONSENTIMENTOS=20000 bash tools/carga/rodar.sh
```

**Esperado:** no fim, a tabela de metas no terminal e o relatório em `tools/carga/saida/relatorio.md`. O comando termina com erro se alguma meta não passou.

## Passo a passo (o que o `rodar.sh` faz)

```bash
export COMPOSE="docker compose -p open-finance-coletor-carga --env-file tools/carga/carga.env -f docker-compose.yml -f tools/carga/docker-compose.carga.yml --profile coletor --profile simulator --profile carga"
$COMPOSE up -d --build --wait coletor simulator ingestor-mqd ingestor-pcm
$COMPOSE run --rm ferramenta carga preparar --total 1000000 --semente 42 --consentimentos 20000
$COMPOSE run --rm ferramenta carga saude --saida /carga/saida/saude-antes.json
$COMPOSE run --rm -e RITMO=150 -e DURACAO=5m k6 run /carga/gateway.js
$COMPOSE run --rm ferramenta carga saude --saida /carga/saida/saude-depois.json
$COMPOSE run --rm ferramenta carga relatorio
```

**Esperado em cada passo:**
1. O ambiente sobe com o gateway apontando para `http://simulator:8080/proxy`.
2. A preparação imprime os bancos de carga, quantos consentimentos leu, quantos autorizados, o tamanho de cada lista e quantos eventos publicou.
3. A saúde de antes é gravada.
4. O k6 mostra os dois cenários (`direto` e `gateway`) e grava `resumo-k6.json`.
5. A saúde de depois é gravada.
6. O relatório sai com a tabela de metas.

## O que esperar nesta máquina

Medido em 2026-11-29 ([research R10](research.md#r10-o-que-as-rodadas-mostraram-2026-11-29)): a 150 por segundo em cada caminho, todas as metas passam e o gateway acrescenta uns 5 ms no p99. A partir de umas 370 por segundo no total, o Simulator enfileira e as duas medidas sobem juntas; o relatório mostra isso como vazão e p99 que não passam, nos dois caminhos.

## Repetível

Rode a preparação duas vezes com a mesma semente e compare:

```bash
cp tools/carga/saida/consentimentos-gateway.json /tmp/a.json
$COMPOSE run --rm ferramenta carga preparar --total 1000000 --semente 42 --consentimentos 20000
cmp /tmp/a.json tools/carga/saida/consentimentos-gateway.json && echo "mesma lista"
```

## Desligar

```bash
$COMPOSE down -v
```
