# Coletor Open Finance

Captura todo o tráfego Open Finance da instituição, como receptora e como transmissora, coleta ativamente os dados dos consentimentos vigentes dentro dos limites oficiais e entrega tudo num contrato de saída versionado para o **MQD** (qualidade das respostas) e para o **PCM** (métricas de cada chamada). O objetivo é encontrar não conformidades antes do regulador.

## Situação
Fase de documentação: não há código. Tudo está em **rascunho**, aguardando as respostas das [perguntas em aberto](docs/07-gerenciamento/perguntas.md).

## Documentação
| Pasta | Conteúdo |
|---|---|
| [00-visao-geral](docs/00-visao-geral/) | [Termo de abertura](docs/00-visao-geral/termo-de-abertura.md), [personas](docs/00-visao-geral/personas.md), [premissas](docs/00-visao-geral/premissas.md), [referências](docs/00-visao-geral/referencias.md) |
| [01-requisitos](docs/01-requisitos/) | [Requisitos](docs/01-requisitos/requisitos.md), [regras de negócio](docs/01-requisitos/regras-de-negocio.md), [glossário](docs/01-requisitos/glossario.md), [casos de uso](docs/01-requisitos/casos-de-uso/README.md), [Gherkin](docs/01-requisitos/gherkin/), [**contrato de saída**](docs/01-requisitos/contrato-de-saida.md), [confronto com a POC](docs/01-requisitos/confronto-com-a-poc.md) |
| [02-arquitetura](docs/02-arquitetura/c4/) | C4: [C1](docs/02-arquitetura/c4/C1-contexto.md), [C2](docs/02-arquitetura/c4/C2-conteineres.md), [C3](docs/02-arquitetura/c4/C3-componentes.md), [C4](docs/02-arquitetura/c4/C4-codigo.md) |
| [03-design](docs/03-design/) | [Modelo de domínio](docs/03-design/classes/modelo-de-dominio.md), [diagramas de sequência](docs/03-design/sequencia/README.md) |
| [04-dados](docs/04-dados/modelo-de-dados.md) | MER e armazenamento |
| [05-adr](docs/05-adr/README.md) | Decisões de arquitetura |
| [06-testes](docs/06-testes/estrategia-de-testes.md) | Estratégia de testes |
| [07-gerenciamento](docs/07-gerenciamento/README.md) | Perguntas, riscos, sequência de specs e insumo da constituição |
| [08-operacao](docs/08-operacao/README.md) | Painel de saúde, alertas e configuração |

## Plataforma
O Coletor é o produtor. O MQD e o PCM consomem a saída dele, e o Simulator faz o papel das transmissoras nos ambientes de teste.

## Spec Kit
As specs seguem a [sequência de specs](docs/07-gerenciamento/sequencia-de-specs.md), no fluxo `/speckit-specify` → `/speckit-clarify` → `/speckit-plan` → `/speckit-tasks` → `/speckit-analyze` → `/speckit-implement`.
