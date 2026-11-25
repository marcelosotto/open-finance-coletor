# Quickstart: Contrato e envio

**Spec**: [spec.md](spec.md) · **Plano**: [plan.md](plan.md)

Roteiro para provar, de ponta a ponta, que a spec funciona. Os detalhes estão em [data-model.md](data-model.md) e em [contracts/](contracts/).

## Pré-requisitos

- O mesmo da [spec 001](../001-fundacao-e-catalogo/quickstart.md): Docker Desktop e o SDK do .NET 10.
- Na raiz do repositório, no branch `002-contrato-e-envio`.

## 1. Subir o ambiente com os ingestores falsos

```bash
docker compose up -d --wait
```

**Esperado:** além do MongoDB, do Redis, do ClickHouse e do Redpanda, ficam saudáveis o `ingestor-mqd` (porta 18190) e o `ingestor-pcm` (porta 18191).

## 2. Rodar os testes

```bash
dotnet test OpenFinance.Coletor.slnx
```

Ou, numa máquina Windows com o Controle de Aplicativo bloqueando DLLs, o pipeline inteiro do CI num contêiner Linux:

```bash
bash tools/cobertura-no-docker.sh
```

**Esperado:**
- todos os testes passam;
- os cenários de `contrato-de-envio.feature` e `envio-aos-ingestores.feature` rodam;
- o resumo lista os cenários excluídos por `@spec-003` e `@spec-005`;
- a cobertura do domínio, que agora inclui `Captura.Envio.Dominio`, `Contrato.Eventos` e `IdDoEvento`, fica em 100%.

## 3. Ver o envio funcionando

```bash
dotnet run --project tools/OpenFinance.Coletor.Ferramentas -- envio carga --eventos-por-segundo 100 --duracao 00:00:30
curl -s http://localhost:18191/_falso/recebidos | head -c 600
```

**Esperado:**
- a ferramenta imprime o total enfileirado, os aceitos por destino, o p99 do atraso (bem abaixo de 60 s) e zero descartes;
- o ingestor do PCM lista eventos `chamada.capturada`, e o do MQD lista `resposta.capturada`. A carga não gera `paginacao.concluida`: esse evento é coberto pelos testes de aceitação.

## 4. Ingestor fora do ar e de volta (SC-002, SC-004)

```bash
dotnet run --project tools/OpenFinance.Coletor.Ferramentas -- envio carga --eventos-por-segundo 100 --duracao 00:05:00 --parar mqd --parar-por 00:02:00
```

**Esperado:**
- durante os 2 minutos, o atraso do PCM continua abaixo de 60 s;
- quando o MQD volta, todos os eventos dele chegam, sem descarte;
- o número de `eventId` diferentes recebidos é igual ao de enfileirados.

## 5. Desistência depois do prazo (SC-007, SC-008)

```bash
dotnet run --project tools/OpenFinance.Coletor.Ferramentas -- envio carga --eventos-por-segundo 10 --duracao 00:20:00 --parar mqd --parar-por 00:18:00
```

**Esperado:**
- no minuto 15 de cada evento sem aceite, ele sai como descarte `envio_falhou`, com o log `Envio.Desistencia` em nível crítico;
- `GET /_falso/tentativas` do MQD mostra menos de 30 tentativas por lote.

O passo é longo e roda à mão. O CI cobre o mesmo comportamento com o relógio falso, em segundos.

## 6. Carga de referência (SC-003)

```bash
dotnet run --project tools/OpenFinance.Coletor.Ferramentas -- envio carga --eventos-por-segundo 1000 --duracao 00:10:00
```

**Esperado:** p99 do atraso até 60 s e nenhum descarte. O CI roda uma versão de 30 s.

## 7. Prontidão com os destinos

```bash
docker compose --profile coletor up -d --wait
curl -s http://localhost:8180/saude/pronto
docker compose stop ingestor-pcm
curl -s -i http://localhost:8180/saude/pronto
```

**Esperado:**
- com os dois ingestores no ar, `200` com os dois destinos `pronto`;
- sem URL configurada para um destino, ou com o destino pausado por 401, `503` em `problem+json` com o destino `fora`.

Um ingestor parado sem 401 não tira o destino da prontidão: é falha transitória, coberta pela repetição.
