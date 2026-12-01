# C1 — Contexto

Níveis: [C2 — Contêineres](C2-conteineres.md) · [C3 — Componentes](C3-componentes.md) · [C4 — Código](C4-codigo.md)

Este nível mostra três coisas:
- onde a biblioteca de captura do Coletor mede;
- quem a coleta ativa chama;
- para onde os eventos vão.

O Coletor não tem API de ingestão. A biblioteca envia direto ao ingestor de cada Validador ([ADR-001](../../05-adr/ADR-001-um-ingestor-por-modulo.md)).

```mermaid
flowchart TB
  ext["<b>Outras participantes</b><br/><small>Ex.: Banco Alfa, que chama a Instituição A</small>"]
  sc["<b>Sistemas que chamam</b><br/><small>Produtos da instituição como receptora<br/>com a biblioteca (handler CLIENT)</small>"]
  api["<b>APIs que respondem</b><br/><small>APIs da instituição como transmissora<br/>com a biblioteca (middleware SERVER)</small>"]
  gc["<b>Sistema de consentimentos</b><br/><small>Eventos de criação e revogação</small>"]
  tk["<b>Sistema de tokens</b><br/><small>Token de acesso pedido na hora</small>"]
  op(["<b>Operador e engenheiro</b><br/><small>Menu Coletor no back-office, pelo BFF</small>"])
  eng(["<b>Time de engenharia de Open Finance</b><br/><small>Análise da base de transações</small>"])

  col["<b>Coletor Open Finance</b><br/><small>Biblioteca de captura + coleta ativa<br/>Captura e envia; não julga</small>"]

  tx["<b>Transmissoras</b><br/><small>Chamadas pela coleta ativa<br/>Em teste: Simulator</small>"]
  specs["<b>open-finance-specs</b><br/><small>Specs oficiais fixadas por commit</small>"]
  vault["<b>Cofre de segredos</b><br/><small>Chave HMAC e certificados</small>"]
  mqd["<b>Validador MQD</b><br/><small>Ingestor próprio · corpo e paginações</small>"]
  pcm["<b>Validador PCM</b><br/><small>Ingestor próprio · só metadados</small>"]
  forn["<b>Fornecedor de Open Finance</b><br/><small>Reporta à PCM oficial</small>"]
  obs["<b>Observabilidade</b><br/><small>OTLP</small>"]

  sc -->|"APIs Open Finance"| ext
  ext -->|"APIs Open Finance"| api
  sc -. "biblioteca" .- col
  api -. "biblioteca" .- col
  gc -->|"Eventos de consentimento"| col
  col -->|"Conferência periódica"| gc
  col -->|"Pede token"| tk
  op --> col
  eng --> col
  col -->|"APIs Open Finance, mTLS"| tx
  specs -->|"Catálogo"| col
  vault -.->|"Chave e certificados"| col
  col -->|"resposta.capturada, paginacao.concluida"| mqd
  col -->|"chamada.capturada"| pcm
  forn -.->|"Lote e resposta oficial (a combinar)"| pcm
  col --> obs
```

<!-- svg: 02-arquitetura--c4--C1-contexto--1.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/02-arquitetura--c4--C1-contexto--1.svg)</sub>

| Relação | Observação |
|---|---|
| Sistemas que chamam e APIs que respondem → Coletor | A biblioteca mede as duas pontas do mesmo jeito: um handler no lado `CLIENT` e um middleware no lado `SERVER`. Ela nunca fica no caminho da chamada ([RN01](../../01-requisitos/regras-de-negocio.md#rn01), [ADR-003](../../05-adr/ADR-003-captura-por-biblioteca.md)). |
| Sistema de consentimentos → Coletor | Avisa por evento a criação e a revogação. O Coletor confere a lista periodicamente ([RN18](../../01-requisitos/regras-de-negocio.md#rn18)). |
| Coletor → Proxy do fornecedor | A coleta ativa chama as transmissoras pelo proxy, com o token do proxy. O proxy cuida do mTLS e do token do consentimento. O Coletor não guarda token nem refresh token ([RN19](../../01-requisitos/regras-de-negocio.md#rn19), [ADR-010](../../05-adr/ADR-010-gateway-de-medicao.md)). |
| Coletor → Transmissoras | Faz a coleta ativa, como qualquer receptora, dentro dos limites oficiais. Nos ambientes de teste, a transmissora é o Simulator ([PR08](../../00-visao-geral/premissas.md#pr08)). |
| Coletor → Validadores | Envia ao ingestor de cada Validador. O Validador PCM nunca recebe o corpo ([contrato de envio](../../01-requisitos/contrato-de-envio.md), [PR05](../../00-visao-geral/premissas.md#pr05)). |
| Fornecedor de Open Finance → Validador PCM | Não passa pelo Coletor. O Validador PCM compara a medição da biblioteca com o que o fornecedor reporta à PCM oficial. |
| Time de engenharia → Coletor | Lê a base de transações da coleta ativa, com acesso restrito ([ADR-004](../../05-adr/ADR-004-base-de-transacoes-para-engenharia.md)). |

O envio ao MQD oficial continua no sistema atual. O Coletor não encaminha nada a ele.
