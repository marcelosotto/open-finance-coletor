# Implementation Plan: Contrato e envio

**Branch**: `002-contrato-e-envio` | **Date**: 2026-11-24 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/002-contrato-e-envio/spec.md`

## Summary

A spec entrega o contrato de envio em código e o caminho do evento até os ingestores.
- **Contrato:** os três eventos da versão 0.5.0 viram tipos no projeto `Contrato`, com serializador, `eventId` em UUID v5 e um JSON Schema por evento em `contratos/envio/0.5.0/`.
- **Envio:** a biblioteca `Captura` ganha a pasta `Envio`:
  - uma fila por destino;
  - lotes de 5.000 eventos, 5 MB ou 1 s;
  - leitura de cada resposta do ingestor, inclusive o 400 com a lista dos recusados ([D19](../../docs/01-requisitos/contrato-de-envio.md#divergencias));
  - repetição com espera crescente por no máximo 15 minutos, e depois a desistência;
  - ordem garantida dentro de cada paginação.
- **Buffers:** em memória na biblioteca, com descarte contado quando enche. Durável no MongoDB, em `Infra`, para a coleta ativa, com o registro do aceite e o aviso de desistência.
- **Testes:** um ingestor falso valida cada evento recebido contra o JSON Schema. Os cenários de `contrato-de-envio.feature` e `envio-aos-ingestores.feature` rodam no CI com o relógio falso.

## Technical Context

**Language/Version**: C# com .NET 10, como na spec 001.

**Primary Dependencies**:
- Biblioteca: só o .NET (`System.Threading.Channels`, `System.IO.Compression`, `System.Text.Json` com gerador de código, `System.Diagnostics.Metrics`, `HttpClient`).
- `Infra`: `MongoDB.Driver`, já usado.
- Ingestor falso e testes: `JsonSchema.Net`, `Testcontainers.MongoDb`, `Microsoft.Extensions.TimeProvider.Testing`, `Reqnroll.xunit.v3` e `Microsoft.AspNetCore.Mvc.Testing`, já usados.
- Uma dependência nova, da própria plataforma: `Microsoft.Extensions.Hosting.Abstractions`, em `Captura`, para o enviador ser um `BackgroundService` sem puxar o ASP.NET Core. Foi decidida na implementação ([notas](tasks.md#notas-da-implementação)). Fora dela, nenhuma ([R16](research.md#r16-dependências)).

**Storage**: MongoDB, em três coleções novas: `buffer_de_envio` (já prevista no modelo de dados), `aceites` e `desistencias`. A coleção `descartes` já estava prevista ([data-model.md](data-model.md)). Nada vai para o ClickHouse nem para o Kafka: o Kafka fica atrás dos ingestores ([ADR-001](../../docs/05-adr/ADR-001-um-ingestor-por-modulo.md)).

**Testing**:
- **Unidade:** políticas puras (lote, espera, prazo, divisão, leitura da resposta), `eventId`, serialização e JSON Schema.
- **Integração:** enviador contra dois ingestores falsos em processo; buffer durável com Testcontainers.MongoDb, inclusive a queda de instância e duas instâncias.
- **Aceitação:** Reqnroll com as duas features de `docs/`.
- **Arquitetura:** `Captura` sem MongoDB, `Contrato` isolado e `Infra` → `Captura` permitido.

**Target Platform**: assembly `net10.0` para `Contrato` e `Captura` (pacotes NuGet). Contêiner Linux para o `Host` e para o ingestor falso.

**Project Type**: bibliotecas (`Contrato`, `Captura`), serviço (`Host`) e duas ferramentas (`Ferramentas`, `IngestorFalso`).

**Performance Goals**:
- 99% dos eventos aceitos em até 60 s com 1.000 eventos por segundo ([SC-003](spec.md#measurable-outcomes), [RNF03](../../docs/01-requisitos/requisitos.md#rnf03)).
- Enfileirar em até 1 ms no p99, mesmo com a fila cheia e o ingestor fora do ar (SC-006). `TryWrite` num canal não espera.

**Constraints**:
- A biblioteca não puxa MongoDB, Redis nem ASP.NET Core.
- Nenhum evento fica no buffer mais de 15 minutos.
- A credencial, quando houver, nunca vai para log, métrica ou trace.
- Nenhum teste de integração é pulado.

**Scale/Scope**: 3 eventos, 1 versão de contrato, 2 destinos, 6 motivos de descarte e 2 implementações de buffer. São 2 projetos ganhando código (`Contrato` e `Captura`), 2 ganhando partes (`Infra` e `Host`) e 1 ferramenta nova (`IngestorFalso`).

Nenhum "NEEDS CLARIFICATION" ficou aberto: [research.md](research.md) resolve todos os pontos.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Princípio | Como o plano cumpre | Situação |
|---|---|---|
| I. `docs/` é a fonte da verdade | Tudo cita UC09, UC14, RN60 a RN66 e o contrato. O que o plano precisou fixar entra primeiro em `docs/`, neste mesmo commit: o namespace e o nome do UUID v5 ([R2](research.md#r2-eventid-em-uuid-v5)), o formato `rejected` da resposta ([R9](research.md#r9-leitura-da-resposta-do-ingestor)), a coleção `desistencias`, a seta `Infra` → `Captura` no C4 e as tags `@spec-003` nas features | ✅ |
| II. Regra oficial por padrão | Os nomes dos campos da PCM seguem o reporte oficial. O lote de 5.000 é o limite do lote oficial. O resto do envio é regra de produto, já em `docs/` | ✅ |
| III. Mede e envia; não julga | O envio só entrega. Quem valida é o ingestor. O JSON Schema confere só o formato, nunca a qualidade | ✅ |
| IV. Nunca no caminho crítico | Enfileirar é `TryWrite`, sem espera nem exceção. Todo descarte é contado e alertado | ✅ |
| V. Contrato como única interface | Os tipos e os esquemas ficam em `Contrato`, versionados com SemVer. Os esquemas aceitam campo desconhecido, e o ingestor falso prova o caso 0.4.0 com um evento 0.5.0 | ✅ |
| VI. Privacidade por desenho | `chamada.capturada` nega corpo, query, URL e documento no esquema. O corpo vai só no evento do MQD. Nesta spec não há credencial; quando houver, nunca vai para log | ✅ |
| VII. Testes primeiro | As duas features já estão aprovadas e rodam no CI. Os testes vêm antes do código nas tarefas. A cobertura do domínio inclui `Captura.Envio.Dominio`, `Contrato.Eventos` e `IdDoEvento`; o código gerado do serializador fica fora | ✅ |
| VIII. Tudo roda local | O compose ganha os dois ingestores falsos. A integração usa Testcontainers. Os cenários adiados são excluídos por tag, com a contagem no resumo do CI, e não pulados em silêncio | ✅ |
| IX. Simplicidade | Uma dependência nova, da plataforma (`Microsoft.Extensions.Hosting.Abstractions`), com a necessidade registrada nas notas das tarefas. O ingestor falso é uma Minimal API pequena, com os pacotes já usados | ✅ com justificativa |
| X. Anonimato | Nenhum nome de instituição. Os dados de teste usam a Instituição A e o Banco Estável. Varredura antes do commit | ✅ |
| Restrições de tecnologia | Envio por HTTP com JSON gzip em lotes, a um ingestor por Validador ([ADR-001](../../docs/05-adr/ADR-001-um-ingestor-por-modulo.md)). Buffer durável no MongoDB ([ADR-005](../../docs/05-adr/ADR-005-buffer-de-envio.md)) | ✅ |

**Reavaliação depois da Fase 1:** o desenho em [data-model.md](data-model.md) e [contracts/](contracts/) não mudou nenhuma linha da tabela acima. O portão passa.

## Project Structure

### Documentation (this feature)

```text
specs/002-contrato-e-envio/
├── spec.md
├── plan.md                               # este arquivo
├── research.md                           # Fase 0
├── data-model.md                         # Fase 1
├── quickstart.md                         # Fase 1
├── contracts/                            # Fase 1
│   ├── interface-do-envio.md             # API pública da biblioteca e garantias
│   ├── ingestor-falso.md                 # rotas da ferramenta de teste
│   ├── envelope.schema.json              # movidos para contratos/envio/0.5.0/ nas tarefas
│   ├── chamada.capturada.schema.json
│   ├── resposta.capturada.schema.json
│   ├── paginacao.concluida.schema.json
│   └── resposta-do-ingestor.schema.json
├── checklists/requirements.md
└── tasks.md                              # Fase 2 (/speckit-tasks)
```

### Source Code (repository root)

```text
contratos/envio/0.5.0/                    # JSON Schema publicados (R3)

src/
├── OpenFinance.Coletor.Contrato/
│   ├── Eventos/                          # Envelope, ChamadaCapturada, RespostaCapturada, PaginacaoConcluida
│   ├── IdDoEvento.cs                     # UUID v5 (R2)
│   ├── SerializadorDeEventos.cs          # System.Text.Json com gerador de código
│   ├── RespostaDoIngestor.cs             # rejected[] (R9)
│   └── Esquemas/                         # contratos/envio/0.5.0 embutido por link
├── OpenFinance.Coletor.Captura/
│   └── Envio/
│       ├── IBufferDeEnvio.cs, BufferEmMemoria.cs, EnviadorDeEventos.cs
│       ├── IClienteDeIngestor.cs, ClienteHttpDeIngestor.cs, ControleDeVazao.cs
│       ├── MetricasDoEnvio.cs, OpcoesDoEnvio.cs
│       └── Dominio/                      # Lote, PoliticaDeRepeticao, Prazo, Divisao, LeituraDaResposta, OrdemPorPaginacao (100%)
├── OpenFinance.Coletor.Infra/
│   └── Envio/                            # BufferDuravelMongo, RegistroDeAceites, AvisoDeDesistencia, VerificacaoDosDestinos
└── OpenFinance.Coletor.Host/             # composição da seção Coletor:Envio

tools/
├── OpenFinance.Coletor.Ferramentas/      # + comando "envio carga" (R15)
└── OpenFinance.Coletor.IngestorFalso/    # Minimal API de teste (R12)

tests/
├── OpenFinance.Coletor.Testes.Unidade/       # + Contrato/, Envio/
├── OpenFinance.Coletor.Testes.Integracao/    # + Envio/ (ingestores falsos, MongoDB)
├── OpenFinance.Coletor.Testes.Arquitetura/   # + Infra → Captura, Contrato isolado
└── OpenFinance.Coletor.Testes.Aceitacao/     # + as duas features de docs/

docker-compose.yml                        # + ingestor-mqd (18190) e ingestor-pcm (18191)
```

**Structure Decision**: segue o [C4 — Código](../../docs/02-arquitetura/c4/C4-codigo.md#envio). O enviador é o mesmo para os dois buffers ([ADR-005](../../docs/05-adr/ADR-005-buffer-de-envio.md)) e mora na biblioteca, porque os sistemas da instituição também enviam. O buffer durável mora em `Infra` e implementa `IBufferDeEnvio`. Por isso, `Infra` passa a referenciar `Captura` ([R1](research.md#r1-onde-cada-parte-mora)). Os filtros de domínio da cobertura ganham `OpenFinance.Coletor.Captura.Envio.Dominio.*`, `OpenFinance.Coletor.Contrato.Eventos.*` e `OpenFinance.Coletor.Contrato.IdDoEvento`. O código gerado do `JsonSerializerContext` leva `[ExcludeFromCodeCoverage]`.

## Mudanças em `docs/` deste plano

| Arquivo | Mudança |
|---|---|
| [contrato-de-envio.md](../../docs/01-requisitos/contrato-de-envio.md) | Namespace e nome do UUID v5. Formato `rejected` do 202 e do 400. Local dos JSON Schema: `contratos/envio/0.5.0/` |
| [modelo-de-dados.md](../../docs/04-dados/modelo-de-dados.md) | Coleção `desistencias`. Campos `sequencia`, `prazoAte` e `correlationId` em `buffer_de_envio` |
| [C4-codigo.md](../../docs/02-arquitetura/c4/C4-codigo.md) | Seta `inf --> cap` e a regra de `Infra` |
| [envio-aos-ingestores.feature](../../docs/01-requisitos/gherkin/envio-aos-ingestores.feature) e [contrato-de-envio.feature](../../docs/01-requisitos/gherkin/contrato-de-envio.feature) | Tag `@spec-003` no esquema da RN60 e no cenário do `accountHash` |

## Riscos desta spec

| Risco | Mitigação |
|---|---|
| Os Validadores não concordam com o formato `rejected` ou com o UUID v5 | Os dois entram no aviso da 0.5.0. Uma mudança combinada sobe a versão do contrato pelas regras do UC14 |
| A reserva por `correlationId` no MongoDB fica lenta com muitas paginações | Índice `{ destino: 1, leaseAte: 1, correlationId: 1, sequencia: 1 }`. A carga de 10 minutos (R15) mede. O limite do buffer durável segura o volume |
| O relógio real entra num teste de prazo e deixa o teste lento ou instável | Todo tempo passa pelo `TimeProvider` injetado, inclusive as esperas (`Task.Delay(espera, timeProvider)`). Os testes de prazo usam `FakeTimeProvider` e têm um limite de 10 s de relógio real: se o relógio real entrar, o teste falha em vez de esperar 15 minutos |
| O canal em memória perde eventos numa queda do processo, sem contagem exata | É a consequência aceita no [ADR-005](../../docs/05-adr/ADR-005-buffer-de-envio.md) e no risco [R14](../../docs/07-gerenciamento/riscos.md). A fila é pequena e o lote fecha em 1 s |

## Complexity Tracking

Nenhuma violação da constituição. A ferramenta nova (`IngestorFalso`) usa só pacotes já presentes e não entra em nenhum pacote distribuído.
