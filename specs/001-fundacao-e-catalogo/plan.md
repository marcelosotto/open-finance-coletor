# Implementation Plan: Fundação e catálogo

**Branch**: `001-fundacao-e-catalogo` | **Date**: 2026-11-24 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/001-fundacao-e-catalogo/spec.md`

## Summary

A spec cria a base do Coletor e o catálogo de endpoints.
- **Base:** a solução .NET 10 com os projetos do [C4 — Código](../../docs/02-arquitetura/c4/C4-codigo.md), o `docker compose` com MongoDB, Redis, ClickHouse e Redpanda, e um CI que bloqueia o merge.
- **Catálogo:** sai das specs oficiais fixadas por commit, no mesmo travamento do Simulator. Uma ferramenta de build lê os YAML e gera um catálogo compacto em JSON, que vai embutido no projeto `Catalogo` junto com a tabela oficial F02.
- **Identificação:** em tempo de execução, `ICatalogo.Identificar` transforma método e URL no template oficial com uma árvore de segmentos. É pura, sem rede e sem exceção, e marca como desconhecido o que não está no catálogo.
- **Testes:** um teste compara o catálogo com a tabela oficial, e o CI confere os hashes e lista as diferenças quando o commit muda.

## Technical Context

**Language/Version**: C# com .NET 10 (SDK 10.0.100, `rollForward: latestFeature`), como no Simulator ([ADR-002](../../docs/05-adr/ADR-002-stack-e-execucao-local.md)).

**Primary Dependencies**:
- Execução: `OpenTelemetry.Extensions.Hosting` e o exportador OTLP; `MongoDB.Driver` e `StackExchange.Redis`, só para a saúde nesta spec.
- Ferramenta de build: `Microsoft.OpenApi` e `Microsoft.OpenApi.YamlReader`.
- Testes: `xunit.v3`, `Reqnroll.xunit.v3`, `Testcontainers.MongoDb`, `Testcontainers.Redis`, `Microsoft.Extensions.TimeProvider.Testing`, `coverlet.collector`, `JsonSchema.Net` (validação dos arquivos contra os esquemas de [contracts/](contracts/)), `OpenTelemetry.Exporter.InMemory` (teste da telemetria) e `NetArchTest.Rules` 1.3.2.
- Versões iguais às do Simulator, com gestão central ([R17](research.md#r17-versões)).

**Storage**: nenhum dado gravado nesta spec. O catálogo e a tabela são arquivos versionados e embutidos ([data-model.md](data-model.md)). O MongoDB e o Redis só respondem à saúde. O ClickHouse e o Redpanda só sobem no ambiente local.

**Testing**: xUnit v3 para unidade, Testcontainers para integração, Reqnroll para aceitação (`catalogo.feature`), NetArchTest para as fronteiras, e o comando `cobertura conferir` para os limites.

**Target Platform**: contêiner Linux para o `Host`. Assembly `net10.0` para `Catalogo`, que vai dentro da biblioteca de captura nos sistemas da instituição.

**Project Type**: biblioteca (catálogo, dentro do pacote da captura), serviço web com worker (`Host`) e ferramenta de linha de comando para o build.

**Performance Goals**: identificação sem alocação além do resultado e sem regex. A meta de 1 ms no p99 do custo da biblioteca ([RNF01](../../docs/01-requisitos/requisitos.md#rnf01)) é medida na spec 003. Aqui fica só a linha de base num benchmark.

**Constraints**:
- O catálogo funciona sem rede (FR-003).
- O projeto `Catalogo` não depende de MongoDB, Redis, ClickHouse, ASP.NET Core nem `Microsoft.OpenApi` (G9).
- Nenhum teste de integração é pulado.
- Nenhum endereço ou credencial no código (FR-021).

**Scale/Scope**: 15 contratos e 75 endpoints na tabela, no commit `7bdb9c1a6c4c265d7aabcdbc662f94c61718135e`. São 9 projetos de código, 1 ferramenta e 4 projetos de teste.

Nenhum "NEEDS CLARIFICATION" ficou aberto: [research.md](research.md) resolve todos os pontos.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Princípio | Como o plano cumpre | Situação |
|---|---|---|
| I. `docs/` é a fonte da verdade | Tudo cita RN, UC, RNF, ADR e PR. "Grupo" não estava definido e entra no [glossário](../../docs/01-requisitos/glossario.md) neste mesmo commit ([R4](research.md#r4-conteúdo-de-cada-operação)) | ✅ |
| II. Regra oficial por padrão | Operações das specs oficiais fixadas. Classe, TPM, limite, SLA e timeout da F02, com teste. Timeout de 15 s, não os 30 s da POC | ✅ |
| III. Mede e envia; não julga | O catálogo só identifica e classifica. Não valida nem calcula métrica | ✅ |
| IV. Nunca no caminho crítico | `Identificar` é pura, sem exceção e sem rede. Catálogo falho dá "desconhecido" e não para a captura | ✅ |
| V. Contrato de envio como única interface | `EndpointIdentificado` usa os nomes do contrato (`endpoint`, `apiVersion`, `family`, `frequencyClass`, `unknownEndpoint`). O projeto `Contrato` nasce vazio | ✅ |
| VI. Privacidade por desenho | Nenhum dado de cliente nesta spec. A URL real nunca vira endpoint (G3) | ✅ |
| VII. Testes primeiro | Os cenários de [catalogo.feature](../../docs/01-requisitos/gherkin/catalogo.feature) rodam no CI pelo Reqnroll desde esta spec. Os testes de identificação, tabela, hash e arquitetura vêm antes do código nas tarefas. Cobertura de 100% e 80% no CI | ✅ |
| VIII. Tudo roda local | `docker compose up -d --wait` sobe tudo. Testcontainers na integração, que falha sem infraestrutura | ✅ |
| IX. Simplicidade | Mesma stack e mesmas versões do Simulator. Duas dependências novas, só nos testes: `NetArchTest.Rules` e `OpenTelemetry.Exporter.InMemory` (ver abaixo). O ClickHouse e o Redpanda não ganham cliente nem Testcontainers nesta spec | ✅ com justificativa |
| X. Anonimato | Nenhum nome de instituição. Os exemplos usam `srv.exemplo`. Varredura dos termos proibidos antes do commit | ✅ |
| Restrições de tecnologia | .NET 10, MongoDB, Redis, ClickHouse em contêiner, Redpanda no local. Sem envio nem Kafka no código, como manda o [ADR-001](../../docs/05-adr/ADR-001-um-ingestor-por-modulo.md) | ✅ |

**Reavaliação depois da Fase 1:** o desenho em [data-model.md](data-model.md) e [contracts/](contracts/) não mudou nenhuma linha da tabela acima. O portão passa.

## Project Structure

### Documentation (this feature)

```text
specs/001-fundacao-e-catalogo/
├── spec.md
├── plan.md                      # este arquivo
├── research.md                  # Fase 0
├── data-model.md                # Fase 1
├── quickstart.md                # Fase 1
├── contracts/                   # Fase 1
│   ├── interface-do-catalogo.md
│   ├── ferramenta-de-build.md
│   ├── specs-lock.schema.json
│   ├── catalogo.schema.json
│   └── tabela-de-endpoints.schema.json
├── checklists/requirements.md
└── tasks.md                     # Fase 2 (/speckit-tasks)
```

### Source Code (repository root)

```text
OpenFinance.Coletor.slnx
global.json
Directory.Build.props
Directory.Packages.props
.editorconfig
docker-compose.yml               # mongodb, redis, clickhouse, redpanda; perfil "coletor" com o Host
Dockerfile                       # imagem do Host
specs.lock.json                  # travamento (mesmo do Simulator)
config/
└── tabela-de-endpoints.json     # F02, captura de 30/10/2026
.github/workflows/ci.yml

src/
├── OpenFinance.Coletor.Dominio/       # vazio nesta spec (só o .csproj)
├── OpenFinance.Coletor.Catalogo/
│   ├── ICatalogo.cs, OperacaoDoCatalogo.cs, ClasseDoEndpoint.cs, Tpm.cs, EndpointIdentificado.cs
│   ├── CatalogoEmbutido.cs
│   ├── Dominio/                       # árvore de segmentos, normalização da URL, junção com a tabela (100%)
│   ├── Leitura/                       # leitura dos recursos embutidos com System.Text.Json
│   └── Recursos/catalogo.json         # gerado e versionado; tabela embutida por link
├── OpenFinance.Coletor.Contrato/      # vazio
├── OpenFinance.Coletor.Captura/       # vazio; referencia Contrato, Catalogo e Pseudonimo
├── OpenFinance.Coletor.Pseudonimo/    # vazio; sem referência a outro projeto
├── OpenFinance.Coletor.Coleta/        # vazio
├── OpenFinance.Coletor.Infra/         # vazio
├── OpenFinance.Coletor.Operacao/      # rotas /saude/vivo e /saude/pronto
└── OpenFinance.Coletor.Host/          # composição, papéis (coleta, operação), OpenTelemetry, TimeProvider

tools/
└── OpenFinance.Coletor.Ferramentas/   # specs baixar|verificar|diferencas, catalogo gerar|conferir, cobertura conferir

tests/
├── OpenFinance.Coletor.Testes.Unidade/       # identificação, tabela, travamento, diferenças, ferramenta
├── OpenFinance.Coletor.Testes.Integracao/    # saúde com MongoDB e Redis (Testcontainers)
├── OpenFinance.Coletor.Testes.Arquitetura/   # fronteiras do C4 (NetArchTest)
└── OpenFinance.Coletor.Testes.Aceitacao/     # Reqnroll; liga catalogo.feature de docs/ por Link
```

**Structure Decision**: os nove projetos e as regras de dependência do [C4 — Código](../../docs/02-arquitetura/c4/C4-codigo.md), com o prefixo `OpenFinance.Coletor.`. O worker e a API de operação rodam num único `Host`, como o [C2](../../docs/02-arquitetura/c4/C2-conteineres.md) permite na primeira versão, com a configuração `Coletor:Papeis` ligando um ou os dois ([R9](research.md#r9-estrutura-da-solução)). Nesta spec, só `Catalogo`, `Operacao` (saúde) e `Host` têm código. Os outros nascem com o `.csproj` e as referências permitidas, para os testes de arquitetura valerem desde o primeiro dia.

## Riscos desta spec

| Risco | Mitigação |
|---|---|
| A tabela F02 copiada do Simulator diverge da F02 atual | O arquivo traz a fonte e a data. O teste usa o arquivo esperado da F02, que muda por PR. Uma nova captura da F02 é tarefa à parte |
| O `catalogo.json` gerado fica diferente em outra máquina (ordem, fim de linha) | Ordenação fixa, `\n` e UTF-8 sem BOM na escrita. `.gitattributes` com `eol=lf` para o arquivo. O CI roda `catalogo conferir` |
| Limite de chamadas anônimas ao GitHub no CI | `SPECS_TOKEN` opcional, como no Simulator. Cache de `.specs/{commit}` pelo commit |

## Complexity Tracking

| Violation | Why Needed | Simpler Alternative Rejected Because |
|-----------|------------|-------------------------------------|
| Dependência nova `OpenTelemetry.Exporter.InMemory` (princípio IX) | FR-020: o teste precisa ver que logs, métricas e traces saem | É do mesmo projeto do OpenTelemetry já usado, e fica só nos testes. Subir um coletor OTLP no teste seria mais lento e frágil |
| Dependência nova `NetArchTest.Rules` (princípio IX) | US5, cenário 4: o CI precisa apontar o projeto que usa outro por dentro, e um pacote proibido (MongoDB, Redis, ASP.NET Core) dentro da biblioteca | Referências entre projetos já quebram no build, mas um pacote proibido não. Um analisador Roslyn próprio seria mais código para manter. A dependência fica só nos testes e não vai em nenhum pacote |
