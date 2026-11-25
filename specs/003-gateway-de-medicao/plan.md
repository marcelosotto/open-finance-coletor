# Implementation Plan: Gateway de medição

**Branch**: `003-gateway-de-medicao` | **Date**: 2026-11-24 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/003-gateway-de-medicao/spec.md`

## Summary

O Coletor ganha o papel `gateway`. Os sistemas da instituição passam a chamá-lo no formato do proxy do fornecedor, `{gateway}/{consentId}/{rota}`. Ele repassa ao proxy (no local, ao Simulator ou ao proxy falso), devolve a resposta sem mudança e mede no meio, como manda o [ADR-010](../../docs/05-adr/ADR-010-gateway-de-medicao.md).
- **No caminho da chamada:** repasse em streaming, cópia do corpo até o teto e um `TryWrite` numa fila. Nada mais.
- **Em segundo plano:**
  - consulta do consentimento, que dá o banco e o cliente;
  - identificação do endpoint pelo catálogo;
  - pseudônimo da conta;
  - filtro do MQD;
  - montagem dos eventos da spec 002 e envio.
- **Pseudônimo:** o projeto `Pseudonimo` ganha o código: normalização, HMAC e versões da chave.
- **Registro de consentimentos:** atrás de uma interface, com uma implementação por arquivo nesta spec e a real na 004.

## Technical Context

**Language/Version**: C# com .NET 10, como nas specs 001 e 002.

**Primary Dependencies**: nenhuma nova ([R13](research.md#r13-dependências)). `HttpClient` com `SocketsHttpHandler`, `ArrayPool`, `Channels` e `HMACSHA256`, do .NET; `IOptionsMonitor`, do ASP.NET Core do `Host`. O envio, o catálogo e os ingestores falsos vêm das specs 001 e 002.

**Storage**: nenhuma coleção nova. Os consentimentos vêm de `config/consentimentos-de-teste.json` nesta spec; o MongoDB entra com a spec 004.

**Testing**:
- **Unidade:** leitura da rota, filtro do MQD, montador de eventos, medida da chamada, normalização e vetores do pseudônimo, leitura de `errorCodes`.
- **Integração:** o gateway no `Host` (`WebApplicationFactory`) contra o proxy falso e os ingestores falsos, com o repasse byte a byte, timeout, queda, corpo grande, sistema que desiste no meio, carga curta e falhas provocadas.
- **Aceitação:** Reqnroll com `captura-de-trafego.feature` e `privacidade.feature`.
- **Arquitetura:** `Captura` e `Pseudonimo` sem ASP.NET Core nem MongoDB.

**Target Platform**: contêiner Linux para o `Host` com o papel `gateway`, em várias instâncias.

**Project Type**: serviço web (gateway) e bibliotecas (`Captura`, `Pseudonimo`), mais a ferramenta `ProxyFalso`.

**Performance Goals**: no máximo 10 ms acrescentados no p99 da chamada ([RNF01](../../docs/01-requisitos/requisitos.md#rnf01)). O caminho da chamada não aloca por bloco (buffer alugado) e não espera nada além do proxy.

**Constraints**:
- Resposta ao sistema byte a byte igual à do proxy.
- Nenhum token, documento nem conta em claro em evento, log, trace ou buffer.
- Uma falha da medição nunca muda a resposta.
- Sem estado no caminho da chamada, para rodar em várias instâncias.

**Scale/Scope**: 1 rota de gateway, 3 projetos com código novo (`Captura`, `Pseudonimo`, `Host`), 1 ferramenta nova (`ProxyFalso`) e 2 features Gherkin.

Nenhum "NEEDS CLARIFICATION" ficou aberto: [research.md](research.md) resolve todos os pontos.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Princípio (constituição 2.0.0) | Como o plano cumpre | Situação |
|---|---|---|
| I. `docs/` é a fonte da verdade | Tudo cita o ADR-010, RN01 a RN09, RN03a, RN71 a RN77, RN74a e RNF01. O formato do arquivo de consentimentos e as tags novas das features entram neste commit | ✅ |
| II. Regra oficial por padrão | Instantes da PCM 2026D, timeout de 15 s com 408, nomes oficiais no evento, normalização do documento e da conta pela RN76 | ✅ |
| III. Mede e envia; não julga | O gateway repassa e mede; não corrige nem valida o que passa (RN07) | ✅ |
| IV. No caminho da chamada, com meta | No caminho: repasse em streaming, cópia até o teto e `TryWrite`. Meta de 10 ms no p99 medida pela carga. Falha da medição isolada com `try` no laço de cópia e no processador. Sem estado no caminho | ✅ |
| V. Contrato como única interface | Os eventos são os da spec 002, versão 0.5.0, sem campo novo | ✅ |
| VI. Privacidade por desenho | O registro nunca copia cabeçalhos de credencial. O documento vira pseudônimo na carga dos consentimentos. Só o `Pseudonimo` lê a chave. Teste que procura valores em claro em todas as saídas | ✅ |
| VII. Testes primeiro | Os testes vêm antes do código nas tarefas. As duas features rodam no CI, com os adiados marcados. Domínio a 100% | ✅ |
| VIII. Tudo roda local | O proxy falso sobe no compose, e o Simulator entra quando aceitar o formato. Testcontainers onde há banco | ✅ |
| IX. Simplicidade | Nenhuma dependência nova. Sem YARP: o repasse é de um destino só | ✅ |
| X. Anonimato | Bancos e clientes fictícios; o fornecedor nunca é nomeado. Varredura antes do commit | ✅ |

**Reavaliação depois da Fase 1:** o desenho em [data-model.md](data-model.md) e [contracts/](contracts/) não mudou nenhuma linha da tabela acima. O portão passa.

## Project Structure

### Documentation (this feature)

```text
specs/003-gateway-de-medicao/
├── spec.md
├── plan.md                                  # este arquivo
├── research.md                              # Fase 0
├── data-model.md                            # Fase 1
├── quickstart.md                            # Fase 1
├── contracts/                               # Fase 1
│   ├── interface-do-gateway.md              # rota, repasse, erros e configuração
│   ├── interface-do-pseudonimo.md           # API pública do pacote e vetores
│   ├── proxy-falso.md                       # ferramenta de teste
│   └── consentimentos-de-teste.schema.json  # formato do arquivo de dados
├── checklists/requirements.md
└── tasks.md                                 # Fase 2 (/speckit-tasks)
```

### Source Code (repository root)

```text
config/consentimentos-de-teste.json          # consentimentos fictícios, no formato do Simulator

src/
├── OpenFinance.Coletor.Pseudonimo/          # Normalizacao, Pseudonimizador, VersoesDaChave (100% em Dominio)
├── OpenFinance.Coletor.Captura/
│   ├── Gateway/
│   │   ├── RepasseAoProxy.cs, CopiaDoCorpo.cs, RegistroDeCaptura.cs
│   │   ├── FilaDeCaptura.cs, ProcessadorDeCaptura.cs, CacheDeContas.cs, OpcoesDoGateway.cs
│   │   └── Dominio/                          # LeituraDaRota, FiltroDoMqd, MontadorDeEventos, MedidaDaChamada, ErroDoBanco
│   └── Consentimentos/                       # IRegistroDeConsentimentos, RegistroDeConsentimentosEmArquivo
└── OpenFinance.Coletor.Host/                 # papel "gateway": rota, opções, saúde do filtro

tools/
├── OpenFinance.Coletor.ProxyFalso/           # novo (R11)
└── OpenFinance.Coletor.Ferramentas/          # + "gateway carga" (R10)

tests/                                        # + Gateway/ e Pseudonimo/ em cada projeto; passos das duas features
docker-compose.yml                            # + proxy-falso (18192); gateway no perfil coletor
```

**Structure Decision**: o pipeline de medição fica na `Captura`, ao lado do envio da spec 002. O endpoint HTTP fica no `Host`, que já é Web, com o papel novo `gateway`. Assim a `Captura` continua sem ASP.NET Core. O pseudônimo fica no `Pseudonimo`, o pacote que o BFF também vai usar ([ADR-009](../../docs/05-adr/ADR-009-componente-de-pseudonimo.md)). Os filtros de domínio da cobertura ganham `OpenFinance.Coletor.Captura.Gateway.Dominio.*` e `OpenFinance.Coletor.Pseudonimo.Dominio.*`.

## Mudanças em `docs/` deste plano

| Arquivo | Mudança |
|---|---|
| [captura-de-trafego.feature](../../docs/01-requisitos/gherkin/captura-de-trafego.feature) e [privacidade.feature](../../docs/01-requisitos/gherkin/privacidade.feature) | Tags `@spec-004`, `@spec-005`, `@spec-008` e `@pendente-lista-pcm` nos cenários que dependem de outras specs ([R12](research.md#r12-cenários-gherkin)) |
| [envio-aos-ingestores.feature](../../docs/01-requisitos/gherkin/envio-aos-ingestores.feature) e [contrato-de-envio.feature](../../docs/01-requisitos/gherkin/contrato-de-envio.feature) | A tag `@spec-003` sai: o roteamento por chamada e o `accountHash` passam a rodar |

## Riscos desta spec

| Risco | Mitigação |
|---|---|
| O Simulator não aceitar o formato do proxy a tempo | O proxy falso cobre os testes e o quickstart. A sessão paralela adapta o Simulator; quando ela terminar, o compose troca o proxy falso pelo Simulator |
| A meta de 10 ms estourar sob carga | O caminho só copia em memória e faz `TryWrite`; a carga curta no CI pega regressão grosseira, e a longa no quickstart mede o p99 |
| Um token aparecer num log por engano (cabeçalhos repassados ou exceção do `HttpClient`) | O registro nunca copia cabeçalhos de credencial; o log do repasse não registra cabeçalhos nem URL com query; o teste de privacidade procura o token em todas as saídas |
| O arquivo de consentimentos do Simulator vir em outro formato | O leitor fica isolado e o esquema muda junto, no mesmo PR |

## Complexity Tracking

Nenhuma violação da constituição. A ferramenta nova (`ProxyFalso`) usa só pacotes já presentes e não vai para produção.
