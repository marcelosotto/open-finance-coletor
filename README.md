# Coletor Open Finance

O Coletor faz três coisas:
- mede todo o tráfego Open Finance que a instituição faz como receptora, como gateway de medição na frente do proxy do fornecedor ([ADR-010](docs/05-adr/ADR-010-gateway-de-medicao.md));
- coleta ativamente os dados dos consentimentos vigentes, dentro dos limites oficiais;
- envia tudo, num contrato de envio versionado, ao ingestor do **Validador MQD** (qualidade das respostas) e ao do **Validador PCM** (métricas de cada chamada).

O objetivo é encontrar não conformidades antes do regulador.

## Situação
A [spec 001](specs/001-fundacao-e-catalogo/spec.md) (fundação e catálogo) está implementada: a solução .NET 10, o ambiente local, o CI e o catálogo de endpoints. A [spec 002](specs/002-contrato-e-envio/spec.md) (contrato e envio) também: os eventos do contrato 0.5.0 com JSON Schema em `contratos/envio/`, o envio aos ingestores com o buffer em memória e o durável, e um ingestor falso para os testes e o ambiente local. A [spec 003](specs/003-gateway-de-medicao/spec.md) (gateway de medição) também. A [spec 004](specs/004-estado-e-agendamento/spec.md) (estado e agendamento) também: a base de consentimentos por evento e conferência, os fluxos por recurso e o agendador com claim e lease. A [spec 005](specs/005-coleta-e-limites/spec.md) (coleta e limites) também: a coleta pelo proxy do fornecedor, com o TPM, a cota, a paginação oficial e a base de transações. A [spec 006](specs/006-falhas-e-reativacao/spec.md) (falhas e reativação) também: o backoff, a quarentena e o bloqueio por desfecho, a reativação auditada e a configuração de fluxos no MongoDB, com versão e histórico. A [spec 007](specs/007-saude-e-operacao/spec.md) (saúde e operação) também: o sinal de vida das instâncias, as contagens por minuto, a foto do minuto, o semáforo com o motivo, os alertas abertos e resolvidos e os comandos `saude`. A [spec 008](specs/008-api-do-back-office/spec.md) (API do back-office) também: a API de operação com token de serviço, Swagger, consulta de consentimentos pelo pseudônimo, configuração por seção com versão e histórico, transmissoras, fluxos parados e saúde. A [spec 009](specs/009-fluxos-e-resumo/spec.md) (fluxos e resumo) também: a lista de fluxos em qualquer estado, com o motivo, e o resumo dos fluxos por transmissora, na versão 0.3.0 da API. A [spec 011](specs/011-zoom-dos-erros/spec.md) (zoom dos erros) também: na 0.7.0 da API, as coletas sem sucesso por banco, endpoint e código, a evolução por hora, os fluxos pelo último desfecho e a última falha guardada no fluxo, com a chamada; o 202 da API de Recursos no prazo de preparação deixou de contar falha ([RN46b](docs/01-requisitos/regras-de-negocio.md#rn46b)). Desde a 0.5.0 da API, a coleta ativa cobre todas as famílias que aparecem na API de Recursos: transações de Contas, de Cartão e dos cinco investimentos, faturas, pagamentos de Empréstimo, Financiamento, Adiantamento a Depositantes e Direitos Creditórios Descontados e eventos de Câmbio ([tabela de fluxos](docs/01-requisitos/regras-de-negocio.md#fluxos-da-coleta-ativa)). O resto da documentação continua em **rascunho**. As [perguntas](docs/07-gerenciamento/perguntas.md) foram respondidas, com quatro exceções:
- o tratamento do corpo, a retenção e a base de transações dependem do jurídico;
- onde o Coletor roda em produção e os serviços de apoio dependem do time de infra ([Q14](docs/07-gerenciamento/perguntas.md#q14), [Q15](docs/07-gerenciamento/perguntas.md#q15));
- o volume ainda precisa ser levantado;
- a leitura da chave do HMAC pelo BFF depende do time de segurança ([Q16](docs/07-gerenciamento/perguntas.md#q16)).

## Rodar local
Pré-requisitos: .NET SDK 10 e Docker com Compose v2. O roteiro completo, com as provas de cada portão, está nos quickstarts da [spec 001](specs/001-fundacao-e-catalogo/quickstart.md), da [spec 002](specs/002-contrato-e-envio/quickstart.md) e da [spec 003](specs/003-gateway-de-medicao/quickstart.md). O `docker compose` sobe também os ingestores falsos dos Validadores, nas portas 18190 (MQD) e 18191 (PCM), e o proxy falso do fornecedor, na porta 18192.

O gateway de medição ([ADR-010](docs/05-adr/ADR-010-gateway-de-medicao.md)) fica no perfil `coletor`, na porta 8180. Os sistemas chamam `/gateway/{consentId}/{rota do Open Finance}` com o token no `Authorization`, como chamariam o proxy. O gateway repassa ao proxy falso, devolve a resposta sem mudança e manda as medições aos ingestores falsos. O gateway lê os consentimentos da base de consentimentos (spec 004), e a chave do pseudônimo é a falsa do ambiente local.

A base de consentimentos vem do tópico `consentimentos` no Redpanda e da lista do Simulator, no perfil `simulator`, construído do repositório dele ao lado deste (ou de `COLETOR_SIMULATOR_DIR`). A ferramenta publica eventos fictícios no tópico. O roteiro está no [quickstart da spec 004](specs/004-estado-e-agendamento/quickstart.md).

```powershell
docker compose --profile coletor --profile simulator up -d --build --wait
```

```powershell
dotnet run --project tools/OpenFinance.Coletor.Ferramentas -- consentimentos exemplo --saida eventos.json
```

```powershell
dotnet run --project tools/OpenFinance.Coletor.Ferramentas -- consentimentos publicar --arquivo eventos.json
```

```powershell
docker compose up -d --wait
```

```powershell
dotnet run --project tools/OpenFinance.Coletor.Ferramentas -- specs baixar
```

```powershell
dotnet test OpenFinance.Coletor.slnx
```

Antes de mesclar, rode os portões na máquina. É o mesmo pipeline do CI, num contêiner Linux: formatação, build, specs, catálogo, testes com cobertura e as imagens. O CI do GitHub só roda na `main` e pelo botão manual da aba Actions.

```powershell
bash tools/cobertura-no-docker.sh
```

| Pasta | Conteúdo |
|---|---|
| `src/` | Os projetos do [C4 — Código](docs/02-arquitetura/c4/C4-codigo.md): `Catalogo`, `Contrato`, `Captura` (envio e gateway), `Pseudonimo`, `Dominio` e `Coleta` (consentimentos, fluxos e agendador), `Operacao` (saúde), `Infra` e `Host` |
| `tools/OpenFinance.Coletor.Ferramentas` | `specs baixar`, `specs verificar`, `specs diferencas`, `catalogo gerar`, `catalogo conferir`, `cobertura conferir`, `envio carga`, `gateway carga`, `consentimentos exemplo`, `consentimentos publicar`, `fluxos listar`, `fluxos reativar`, `fluxos configuracao`, `fluxos configurar`, `saude`, `saude series` e `saude alertas` |
| `tools/OpenFinance.Coletor.IngestorFalso` e `tools/OpenFinance.Coletor.ProxyFalso` | Os ingestores falsos dos Validadores e o proxy falso do fornecedor, para os testes e o ambiente local |
| `tests/` | Unidade, integração (Testcontainers), arquitetura e aceitação (Reqnroll com os `.feature` de `docs/`) |
| `specs.lock.json` e `config/tabela-de-endpoints.json` | As specs oficiais fixadas por commit e a tabela oficial F02, iguais às do Simulator |

## Documentação
| Pasta | Conteúdo |
|---|---|
| [00-visao-geral](docs/00-visao-geral/) | [Termo de abertura](docs/00-visao-geral/termo-de-abertura.md), [personas](docs/00-visao-geral/personas.md), [premissas](docs/00-visao-geral/premissas.md), [referências](docs/00-visao-geral/referencias.md) |
| [01-requisitos](docs/01-requisitos/) | [Requisitos](docs/01-requisitos/requisitos.md), [regras de negócio](docs/01-requisitos/regras-de-negocio.md), [glossário](docs/01-requisitos/glossario.md), [casos de uso](docs/01-requisitos/casos-de-uso/README.md), [Gherkin](docs/01-requisitos/gherkin/), [**contrato de envio**](docs/01-requisitos/contrato-de-envio.md), [**API de operação**](docs/01-requisitos/api-de-operacao.md), [confronto com a POC](docs/01-requisitos/confronto-com-a-poc.md) |
| [02-arquitetura](docs/02-arquitetura/c4/) | C4: [C1](docs/02-arquitetura/c4/C1-contexto.md), [C2](docs/02-arquitetura/c4/C2-conteineres.md), [C3](docs/02-arquitetura/c4/C3-componentes.md), [C4](docs/02-arquitetura/c4/C4-codigo.md) |
| [03-design](docs/03-design/) | [Modelo de domínio](docs/03-design/classes/modelo-de-dominio.md), [diagramas de sequência](docs/03-design/sequencia/README.md) |
| [04-dados](docs/04-dados/modelo-de-dados.md) | MER e armazenamento |
| [05-adr](docs/05-adr/README.md) | Decisões de arquitetura |
| [06-testes](docs/06-testes/estrategia-de-testes.md) | Estratégia de testes |
| [07-gerenciamento](docs/07-gerenciamento/README.md) | Perguntas, riscos, sequência de specs e insumo da constituição |
| [08-operacao](docs/08-operacao/README.md) | Painel de saúde, alertas e configuração |
| [openapi](openapi/coletor-operacao.yaml) | Contrato OpenAPI 3.1 da API de operação, chamada pelo BFF do back-office |

## Plataforma
O Coletor é quem captura e envia. O Validador MQD e o Validador PCM têm cada um o seu ingestor e recebem os eventos direto do Coletor. O Simulator faz o papel do proxy do fornecedor e das transmissoras nos ambientes de teste. Tudo aparece no back-office da plataforma, dentro do portal interno da instituição, com um menu por módulo. As telas falam com um BFF único, que chama a [API de operação](docs/01-requisitos/api-de-operacao.md) do Coletor.

## Spec Kit
As specs seguem a [sequência de specs](docs/07-gerenciamento/sequencia-de-specs.md), no fluxo `/speckit-specify` → `/speckit-clarify` → `/speckit-plan` → `/speckit-tasks` → `/speckit-analyze` → `/speckit-implement`.
