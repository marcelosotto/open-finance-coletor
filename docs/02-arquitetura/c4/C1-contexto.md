# C1 — Contexto

Níveis: [C2 — Contêineres](C2-conteineres.md) · [C3 — Componentes](C3-componentes.md) · [C4 — Código](C4-codigo.md)

Mostra quem alimenta o Coletor, quem ele chama e quem consome a saída.

```mermaid
flowchart TB
  sc["<b>Sistemas chamadores</b><br/><small>Sistemas da instituição que chamam<br/>outras participantes como receptora</small>"]
  gw["<b>Gateway da instituição</b><br/><small>Onde a instituição responde<br/>como transmissora</small>"]
  ext["<b>Outras participantes</b><br/><small>Ex.: Banco Alfa, que chama a Instituição A</small>"]
  gc["<b>Gestor de consentimentos</b><br/><small>Consentimentos, recursos e tokens (Q06)</small>"]
  op(["<b>Operador e engenheiro</b><br/><small>Saúde, reativação e configuração</small>"])

  col["<b>Coletor Open Finance</b><br/><small>Captura todo o tráfego e coleta ativamente<br/>Produtor único do contrato de saída</small>"]

  tx["<b>Transmissoras</b><br/><small>Instituições chamadas pela coleta ativa<br/>Em teste: Simulator</small>"]
  specs["<b>open-finance-specs</b><br/><small>Specs oficiais fixadas por commit</small>"]
  ing["<b>API de ingestão</b><br/><small>Fila, lotes, validação e ClickHouse (ADR-001)</small>"]
  mqd["<b>MQD</b><br/><small>Qualidade das respostas</small>"]
  pcm["<b>PCM</b><br/><small>Métricas de cada chamada</small>"]
  obs["<b>Observabilidade</b><br/><small>OTLP</small>"]
  vault["<b>Cofre</b><br/><small>Chave do pseudônimo e certificados</small>"]

  ext -->|"APIs Open Finance"| gw
  sc -->|"Registros de captura (adaptador)"| col
  gw -->|"Registros de captura (exportador)"| col
  gc -->|"Consentimentos e tokens"| col
  op --> col
  col -->|"APIs Open Finance, mTLS"| tx
  specs -->|"Catálogo"| col
  vault -.->|"Chaves"| col
  col -->|"Eventos em lote"| ing
  ing --> mqd
  ing --> pcm
  col --> obs
```

| Relação | Observação |
|---|---|
| Sistemas chamadores e gateway → Coletor | Capturam as duas pontas do tráfego ([RN01](../../01-requisitos/regras-de-negocio.md#rn01)). Onde os adaptadores ficam depende de [Q02](../../07-gerenciamento/perguntas.md#q02) ([ADR-003](../../05-adr/ADR-003-captura-por-adaptadores.md)). |
| Gestor de consentimentos → Coletor | Diz o que coletar e entrega o token de acesso; o Coletor não guarda refresh token ([RN18](../../01-requisitos/regras-de-negocio.md#rn18), [RN19](../../01-requisitos/regras-de-negocio.md#rn19), [Q06](../../07-gerenciamento/perguntas.md#q06)). |
| Coletor → Transmissoras | A coleta ativa, como qualquer receptora, dentro dos limites oficiais. Nos ambientes de teste, a transmissora é o Simulator ([PR08](../../00-visao-geral/premissas.md#pr08)). |
| Coletor → API de ingestão | A única saída. MQD e PCM só conhecem o [contrato de saída](../../01-requisitos/contrato-de-saida.md) ([PR05](../../00-visao-geral/premissas.md#pr05), [ADR-001](../../05-adr/ADR-001-entrega-por-api-de-ingestao.md)). O dono da ingestão é [Q10](../../07-gerenciamento/perguntas.md#q10). |
