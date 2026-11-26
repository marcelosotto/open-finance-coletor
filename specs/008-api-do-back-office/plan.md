# Implementation Plan: API do back-office

**Branch**: `008-api-do-back-office` | **Date**: 2026-11-26 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/008-api-do-back-office/spec.md`

## Summary

A API de operação do Coletor, para o BFF do back-office: consulta de consentimentos pelo pseudônimo, configuração por seção com versão, histórico e `If-Match`, cadastro de transmissoras, fluxos parados com reativação e auditoria, e a saúde, as séries e os alertas da spec 007. A API roda no papel `operacao`, no prefixo `/api/v1`, atrás de um token de serviço, com erros em problem+json, paginação por cursor e a Swagger UI servindo o `openapi/coletor-operacao.yaml`. As seis seções de configuração passam a viver no MongoDB, como a seção `fluxos` da spec 006, e toda instância as relê a cada 30 s: a coleta aplica a cota e a seção `coleta`, o gateway aplica o filtro do MQD, a saúde aplica o semáforo, e o claim pula as transmissoras desligadas.

## Technical Context

**Language/Version**: C# 14 em .NET 10

**Primary Dependencies**: ASP.NET Core minimal APIs (já no Host), MongoDB.Driver 3.13, StackExchange.Redis 2.9, `Swashbuckle.AspNetCore.SwaggerUI` (só a interface, servindo o YAML do repositório; research R7), `Microsoft.OpenApi.YamlReader` 3.11 (já no repositório) no teste de contrato

**Storage**: MongoDB (`configuracao`, `historico`, `transmissoras`, `auditoria`, `consentimentos`, `fluxos`); Redis só pelo que a spec 007 já usa

**Testing**: xunit v3 (unidade), Testcontainers com MongoDB e Redis e `WebApplicationFactory` (integração), Reqnroll pt (aceitação com `api-de-operacao.feature`)

**Target Platform**: contêiner Linux; no local, o serviço `coletor` do compose na porta 8180

**Project Type**: serviço web com papéis (`coleta`, `gateway`, `operacao`)

**Performance Goals**: consulta de consentimentos em até 1 s no p95 com 100 mil consentimentos (SC-002); a releitura das seções custa uma leitura por seção a cada 30 s

**Constraints**: nenhum pseudônimo em URL, log, trace ou métrica (RN88); mudança aplicada em até 30 s (RNF12); o `Operacao` não usa MongoDB nem Redis direto (teste de arquitetura)

**Scale/Scope**: 15 rotas; 6 seções; dezenas de transmissoras; até 100 mil consentimentos e fluxos no local

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Princípio (constituição 2.0.0) | Como o plano cumpre | Situação |
|---|---|---|
| I. `docs/` é a fonte da verdade | UC16 e UC17 aprovados e o contrato ajustado antes da spec; o modelo de dados ganha `transmissoras` e as seções | ✅ |
| II. Regra oficial por padrão | `rejection`, `status` e os nomes oficiais na consulta; os tetos e o timeout seguem as regras da spec 005 | ✅ |
| III. Mede e envia; não julga | A API lê e configura; não muda evento nem contrato de envio | ✅ |
| IV. No caminho da chamada, com meta | O gateway só troca a fonte do filtro: lê uma referência em memória, que a releitura troca a cada 30 s | ✅ |
| V. Contrato como única interface | O contrato de envio não muda; a API tem o próprio contrato OpenAPI, conferido por teste | ✅ |
| VI. Privacidade por desenho | Pseudônimo só no corpo do `POST`, nunca em log; respostas sem documento nem conta; o token não é logado | ✅ |
| VII. Testes primeiro | Feature e testes antes do código em cada história; domínio a 100% | ✅ |
| VIII. Tudo roda local | MongoDB e Redis do compose e do Testcontainers; token fixo no local | ✅ |
| IX. Simplicidade | Um repositório genérico de seções no lugar de um por seção; a releitura troca referências imutáveis; sem pacote de geração de OpenAPI | ✅ |
| X. Anonimato | Bancos e pessoas fictícios; varredura antes do commit | ✅ |

**Reavaliação depois da Fase 1:** o desenho não mudou nenhuma linha. O portão passa.

## Project Structure

### Documentation (this feature)

```text
specs/008-api-do-back-office/
├── spec.md
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/interfaces-da-api.md
├── checklists/requirements.md
└── tasks.md
```

### Source Code (repository root)

```text
src/
├── OpenFinance.Coletor.Dominio/Configuracao/   # SecoesDaConfiguracao (nomes), valores por seção e validação pura; Cursor
├── OpenFinance.Coletor.Coleta/Configuracao/    # IRepositorioDeSecoes, ConfiguracaoViva<T>, ReleituraDasSecoes, ServicoDeSecoes
├── OpenFinance.Coletor.Coleta/Operacao/        # + IConsultaDeConsentimentos, ITransmissoras, IHistorico, leitura da auditoria
├── OpenFinance.Coletor.Infra/Configuracao/     # RepositorioDeSecoesMongo (generaliza o da spec 006), HistoricoMongo
├── OpenFinance.Coletor.Infra/Operacao/         # ConsultaDeConsentimentosMongo, TransmissorasMongo, leitura da auditoria
├── OpenFinance.Coletor.Operacao/Api/           # rotas /api/v1, autenticação, X-Correlation-Id, problem+json, cursor, ETag
├── OpenFinance.Coletor.Operacao/Swagger/       # o YAML embutido e a Swagger UI
└── OpenFinance.Coletor.Host/Operacao/          # ComposicaoDaOperacao; a releitura das seções em todos os papéis

tests/
├── ...Unidade/Dominio/Configuracao/            # validação das seções, cursor, ETag
├── ...Unidade/Operacao/                        # cabeçalhos, autenticação, mapeamento dos resultados
├── ...Integracao/Operacao/                     # cada grupo de rotas com WebApplicationFactory e Testcontainers
├── ...Integracao/Operacao/ContratoTests.cs     # rotas e status contra o YAML
└── ...Aceitacao/                               # + api-de-operacao.feature, OperacaoPassos
```

**Structure Decision:** as rotas ficam no `Operacao`, que passa a depender da `Coleta` só pelas interfaces; o MongoDB fica no `Infra`; a composição fica no `Host`. A regra das seções (nomes, padrões, validação) fica no `Dominio`, para a API e a releitura usarem a mesma.

## Mudanças em `docs/` deste plano

| Arquivo | Mudança |
|---|---|
| [modelo-de-dados.md](../../docs/04-dados/modelo-de-dados.md) | As seis seções em `configuracao`, os campos novos do `historico` e da `auditoria` (`perfil`, `aprovador`, `propostaId`, `acao`) e a coleção `transmissoras` |
| [docs/08-operacao/README.md](../../docs/08-operacao/README.md) | A API de operação: token, porta, Swagger, métricas e logs novos |
| [README.md](../../README.md) | A spec 008 e a API |
| [sequencia-de-specs.md](../../docs/07-gerenciamento/sequencia-de-specs.md) | O andamento |

## Riscos desta spec

| Risco | Mitigação |
|---|---|
| Uma seção inválida gravada por fora derrubar a coleta | A releitura valida e mantém o último valor válido, com log |
| O gateway ler o filtro no meio da troca | O filtro é uma referência imutável trocada de uma vez |
| O pseudônimo vazar por log do ASP.NET | O corpo da consulta nunca é logado; o teste de aceitação confere os logs e traces capturados |
| O YAML e as rotas se separarem | O teste de contrato falha no CI |
| A seção `fluxos` mudar de formato | Ela continua no documento da spec 006, com o mesmo `_id` e o mesmo valor |

## Complexity Tracking

Nenhuma violação.
