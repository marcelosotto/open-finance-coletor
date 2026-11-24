# Quickstart: validar a fundação e o catálogo

Roteiro para provar, numa máquina limpa, que a spec 001 está pronta. Os comandos estão em PowerShell. Os formatos estão em [contracts/](contracts/), e as entidades em [data-model.md](data-model.md).

## Pré-requisitos

- .NET SDK 10.0.100 ou mais novo na mesma banda (`global.json`).
- Docker com Compose v2.
- Acesso à internet para baixar as specs (o repositório é público e não precisa de token).

## 1. Subir o ambiente local (US5, SC-006)

```powershell
docker compose up -d --wait
```

**Esperado:** `mongodb`, `redis`, `clickhouse` e `redpanda` aparecem como `healthy` em `docker compose ps`, em menos de 10 minutos numa máquina limpa (a maior parte é o download das imagens). As portas no host têm padrões próprios do Coletor (MongoDB 27117, Redis 6479, ClickHouse 18123 e 19000, Kafka 19192, Host 8180) e mudam pelas variáveis `COLETOR_PORTA_*` do `docker-compose.yml`.

## 2. Baixar e conferir as specs fixadas (US1, US4, SC-003)

```powershell
dotnet run --project tools/OpenFinance.Coletor.Ferramentas -- specs baixar
```

```powershell
dotnet run --project tools/OpenFinance.Coletor.Ferramentas -- specs verificar
```

**Esperado:** "15 contratos de 7bdb9c1… gravados" e "15 contratos conferidos".

**Prova do hash adulterado:** troque um caractere de um `sha256` em `specs.lock.json` e rode `specs verificar` de novo. Ele deve sair com código 1 e nomear o arquivo. Desfaça a troca.

## 3. Conferir o catálogo gerado (US1, SC-001)

```powershell
dotnet run --project tools/OpenFinance.Coletor.Ferramentas -- catalogo conferir
```

**Esperado:** "Catálogo igual ao gerado". O arquivo `src/OpenFinance.Coletor.Catalogo/Recursos/catalogo.json` tem as operações dos 15 contratos e nenhuma rota escrita à mão.

**Comparação com o Simulator (SC-005):** o teste `CatalogoIgualAoDoSimuladorTests` confere que o travamento e a tabela do Coletor são iguais às cópias de referência do Simulator, e que as chaves `api + metodo + caminho` do catálogo batem com as linhas da tabela. Para conferir à mão, compare os dois `specs.lock.json`: devem ser iguais.

## 4. Rodar os testes (US2, US3, US5)

```powershell
dotnet test OpenFinance.Coletor.slnx --collect:"XPlat Code Coverage"
```

```powershell
dotnet run --project tools/OpenFinance.Coletor.Ferramentas -- cobertura conferir --relatorios "tests/**/coverage.cobertura.xml"
```

**Esperado:**
- `IdentificacaoDeEndpointTests` passa para a lista gerada com todas as operações do catálogo e para as URLs desconhecidas (SC-004).
- `TabelaOficialTests` e `CoberturaDaTabelaTests` passam (SC-002).
- Os testes de arquitetura passam (US5, cenário 4).
- Os testes de integração da saúde sobem MongoDB e Redis com Testcontainers e passam.
- O projeto de aceitação roda os cenários de `docs/01-requisitos/gherkin/catalogo.feature` e todos passam.
- `cobertura conferir` mostra 100% no domínio e pelo menos 80% no total (SC-007).

**Cobertura no Windows com Controle de Aplicativo:** se o Smart App Control bloquear as DLLs instrumentadas pelo coverlet (erro 0x800711C7, "Uma política de Controle de Aplicativo bloqueou este arquivo"), rode o mesmo pipeline do CI num contêiner Linux. Os testes de integração usam o Docker do host pelo socket.

```powershell
bash tools/cobertura-no-docker.sh
```

**Prova da tabela:** mude o `slaMs` de uma linha em `config/tabela-de-endpoints.json` e rode `dotnet test --filter TabelaOficial`. Ele deve falhar nomeando o endpoint e o campo `slaMs`. Desfaça a troca.

**Prova da infraestrutura:** aponte os testes para um Docker que não existe e rode os testes de integração. Eles devem **falhar** com "infraestrutura indisponível", sem nenhum pulado.

```powershell
$env:COLETOR_DOCKER_ENDPOINT = 'tcp://127.0.0.1:1'; dotnet test tests/OpenFinance.Coletor.Testes.Integracao; Remove-Item Env:COLETOR_DOCKER_ENDPOINT
```

## 5. Ver a saúde (US5, cenário 5)

```powershell
docker compose --profile coletor up -d --wait
```

```powershell
Invoke-WebRequest http://localhost:8180/saude/pronto | Select-Object StatusCode, Content
```

**Esperado:** 200, com MongoDB, Redis e catálogo prontos. Depois de `docker compose stop redis`, a mesma chamada deve dar 503 em `application/problem+json`, nomeando o Redis. `/saude/vivo` continua 200.

## 6. Ver o portão de CI (US4, US5)

Abra um PR que muda o `commit` do `specs.lock.json` e os hashes. O resumo do job deve listar as operações novas, alteradas e removidas. Um PR que derruba a cobertura do domínio deve ficar com o job vermelho e o merge bloqueado.
