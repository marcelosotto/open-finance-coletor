# C2 — Contêineres

Níveis: [C1 — Contexto](C1-contexto.md) · [C3 — Componentes](C3-componentes.md) · [C4 — Código](C4-codigo.md)

Stack proposta, pendente de [Q07](../../07-gerenciamento/perguntas.md#q07) ([ADR-002](../../05-adr/ADR-002-stack-dotnet-mongodb-redis.md)).

```mermaid
flowchart TB
  sc["<b>Sistema chamador</b>"]
  gw["<b>Gateway da instituição</b>"]
  gc["<b>Gestor de consentimentos</b>"]
  user(["<b>Operador e engenheiro</b>"])
  tx["<b>Transmissoras</b>"]
  ing["<b>API de ingestão</b><br/><small>ADR-001</small>"]

  subgraph col["Coletor Open Finance"]
    ad["<b>Adaptador de captura</b><br/><small>Biblioteca .NET · no processo que chama<br/>Buffer limitado, nunca bloqueia</small>"]
    ex["<b>Exportador do gateway</b><br/><small>Plugin ou leitor de log · Q02</small>"]
    cap["<b>API de captura</b><br/><small>.NET 10 · N instâncias<br/>Normaliza, pseudonimiza, grava eventos</small>"]
    wk["<b>Worker de coleta</b><br/><small>.NET 10 · N instâncias<br/>Claim, cota, TPM, paginação</small>"]
    env["<b>Enviador</b><br/><small>.NET 10 · N instâncias<br/>Caixa de saída → ingestão</small>"]
    adm["<b>API de operação</b><br/><small>.NET 10 · saúde, reativação, configuração</small>"]
    pn["<b>Painel</b><br/><small>Saúde e recursos com atenção</small>"]
    mongo[("<b>MongoDB</b><br/><small>Fluxos, caixa de saída, configuração,<br/>auditoria, sinal de vida, fotos</small>")]
    redis[("<b>Redis</b><br/><small>Fichas de TPM e cota mensal</small>")]
  end
  specs["<b>open-finance-specs</b>"]
  vault["<b>Cofre</b>"]

  sc --- ad
  ad -->|"HTTP/2, lotes"| cap
  gw --- ex
  ex -->|"HTTP/2, lotes"| cap
  gc -->|"Consentimentos"| wk
  wk -->|"Token de acesso"| gc
  wk -->|"HTTPS mTLS"| tx
  wk -->|"Registros da coleta"| cap
  cap --> mongo
  cap -->|"Cota gasta por outros sistemas"| redis
  wk --> mongo
  wk --> redis
  env --> mongo
  env -->|"Lotes"| ing
  user --> pn --> adm --> mongo
  specs -.->|"Empacotadas na imagem"| cap
  specs -.-> wk
  vault -.->|"Chave HMAC, certificados"| cap
  vault -.-> wk
```

| Contêiner | Por quê |
|---|---|
| Adaptador de captura | A captura precisa acontecer onde a chamada acontece, sem estar no caminho dela ([RN02](../../01-requisitos/regras-de-negocio.md#rn02), [RN05](../../01-requisitos/regras-de-negocio.md#rn05), [ADR-003](../../05-adr/ADR-003-captura-por-adaptadores.md)) |
| Exportador do gateway | A ponta transmissora passa pelo gateway, não por um processo nosso ([UC02](../../01-requisitos/casos-de-uso/README.md#uc02)) |
| API de captura | Um só lugar para catálogo, pseudônimo e formato do evento: as duas pontas e a coleta ativa saem iguais ([RN04](../../01-requisitos/regras-de-negocio.md#rn04), [RN71](../../01-requisitos/regras-de-negocio.md#rn71)) |
| Worker de coleta | Laço contínuo por transmissora, que escala sozinho ([RN20](../../01-requisitos/regras-de-negocio.md#rn20) a [RN23](../../01-requisitos/regras-de-negocio.md#rn23)) |
| Enviador | Separa a entrega da captura: a ingestão lenta não segura a captura ([RN62](../../01-requisitos/regras-de-negocio.md#rn62) a [RN64](../../01-requisitos/regras-de-negocio.md#rn64), [ADR-005](../../05-adr/ADR-005-caixa-de-saida-duravel.md)) |
| API de operação e painel | Reativação com auditoria e saúde ([UC08](../../01-requisitos/casos-de-uso/README.md#uc08), [UC10](../../01-requisitos/casos-de-uso/README.md#uc10)) |
| MongoDB | Estado com atualização condicional (claim, lease) e a caixa de saída durável ([ADR-002](../../05-adr/ADR-002-stack-dotnet-mongodb-redis.md)) |
| Redis | Contadores por minuto e por mês, compartilhados entre as instâncias ([ADR-007](../../05-adr/ADR-007-tpm-e-cota.md)) |

Na primeira versão, a API de captura, o worker, o enviador e a API de operação podem ser um único processo com módulos separados, escalados juntos. O adaptador é uma biblioteca à parte, porque roda dentro de outros sistemas.

Não há armazenamento de transações: o corpo sai no evento ([ADR-004](../../05-adr/ADR-004-sem-armazenamento-de-transacoes.md), [Q12](../../07-gerenciamento/perguntas.md#q12)).
