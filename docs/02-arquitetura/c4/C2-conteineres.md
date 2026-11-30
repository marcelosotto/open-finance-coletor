# C2 — Contêineres

Níveis: [C1 — Contexto](C1-contexto.md) · [C3 — Componentes](C3-componentes.md) · [C4 — Código](C4-codigo.md)

A stack foi decidida em 23/11/2026 ([Q07](../../07-gerenciamento/perguntas.md#q07), [ADR-002](../../05-adr/ADR-002-stack-e-execucao-local.md)). Onde ela roda em produção e os serviços de apoio, como o cofre de segredos, ainda dependem do time de infra ([Q14](../../07-gerenciamento/perguntas.md#q14), [Q15](../../07-gerenciamento/perguntas.md#q15)). O ambiente inteiro roda local com `docker compose`.

```mermaid
flowchart TB
  sc["<b>Sistema que chama</b>"]
  api["<b>API que responde</b>"]
  gc["<b>Sistema de consentimentos</b>"]
  tk["<b>Sistema de tokens</b>"]
  user(["<b>Operador e engenheiro</b>"])
  eng(["<b>Time de engenharia</b>"])
  tx["<b>Transmissoras</b>"]
  bo["<b>BFF do back-office</b><br/><small>Portal interno · menu Coletor</small>"]
  imqd["<b>Ingestor do Validador MQD</b>"]
  ipcm["<b>Ingestor do Validador PCM</b>"]
  kafka[("<b>Kafka da plataforma</b><br/><small>Tópicos, ACL e retenção por módulo</small>")]

  subgraph col["Coletor Open Finance"]
    lib["<b>Gateway de medição</b><br/><small>.NET 10 · N instâncias atrás de um balanceador<br/>Repassa ao proxy, mede, pseudonimiza, filtra, envia em segundo plano</small>"]
    wk["<b>Worker de coleta</b><br/><small>.NET 10 · N instâncias<br/>Claim, cota, TPM, paginação<br/>Chama pelo gateway, com buffer durável</small>"]
    adm["<b>API de operação</b><br/><small>.NET 10 · saúde, reativação, configuração,<br/>consumo de cota dos produtos</small>"]
    mongo[("<b>MongoDB</b><br/><small>Fluxos, consentimentos, buffer durável,<br/>configuração, auditoria, sinal de vida</small>")]
    redis[("<b>Redis</b><br/><small>Fichas de TPM e cota mensal</small>")]
    ch[("<b>ClickHouse</b><br/><small>BYOC · base de transações da engenharia</small>")]
  end
  specs["<b>open-finance-specs</b>"]
  vault["<b>Cofre de segredos</b>"]

  sc -->|"{consentId}/{rota}, token"| lib
  lib -->|"Repassa a chamada"| proxy["<b>Proxy do fornecedor</b><br/><small>Simulator no ambiente local</small>"]
  proxy --> tx
  lib -->|"HTTP, JSON gzip, lotes"| imqd
  lib -->|"HTTP, JSON gzip, lotes"| ipcm
  imqd -.->|"Log com releitura de 30 dias"| kafka
  ipcm -.->|"Log com releitura de 30 dias"| kafka
  gc -->|"Eventos de consentimento"| wk
  wk -->|"Conferência periódica"| gc
  wk -->|"Pede token"| tk
  wk -->|"Pelo gateway"| lib
  wk --> mongo
  wk --> redis
  wk -->|"Registros das páginas"| ch
  adm --> mongo
  adm --> redis
  user --> bo --> adm
  eng -->|"Consulta restrita"| ch
  specs -.->|"Catálogo embutido"| lib
  vault -.->|"Chave HMAC"| lib
  vault -.->|"Chave HMAC (pendente da segurança)"| bo
  vault -.->|"Certificados"| wk
```

<!-- svg: 02-arquitetura--c4--C2-conteineres--1.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/02-arquitetura--c4--C2-conteineres--1.svg)</sub>

| Contêiner | Por quê |
|---|---|
| Gateway de medição | Mede num ponto único todas as chamadas que a instituição faz ao Open Finance, repassando ao proxy do fornecedor. Fica no caminho da chamada, com meta de 10 ms no p99 e alta disponibilidade ([RN02](../../01-requisitos/regras-de-negocio.md#rn02), [RN05](../../01-requisitos/regras-de-negocio.md#rn05), [RNF15](../../01-requisitos/requisitos.md#rnf15), [ADR-010](../../05-adr/ADR-010-gateway-de-medicao.md), [ADR-006](../../05-adr/ADR-006-pseudonimo-hmac.md)) |
| Worker de coleta | Roda um laço contínuo por transmissora e escala sozinho ([RN20](../../01-requisitos/regras-de-negocio.md#rn20) a [RN23](../../01-requisitos/regras-de-negocio.md#rn23)). Chama as transmissoras pelo gateway, com o buffer durável ([ADR-005](../../05-adr/ADR-005-buffer-de-envio.md)) |
| API de operação | Faz a reativação com auditoria e mostra a saúde, pelo BFF do back-office. Atende também a consulta de consentimentos, a configuração, as transmissoras e os alertas ([API de operação](../../01-requisitos/api-de-operacao.md)) ([UC08](../../01-requisitos/casos-de-uso/README.md#uc08), [UC10](../../01-requisitos/casos-de-uso/README.md#uc10)) |
| MongoDB | Guarda o estado com atualização condicional (claim e lease) e o buffer durável da coleta ([ADR-002](../../05-adr/ADR-002-stack-e-execucao-local.md)) |
| Redis | Guarda os contadores por minuto e por mês, compartilhados entre as instâncias ([ADR-007](../../05-adr/ADR-007-tpm-e-cota.md)) |
| ClickHouse | Guarda a base de transações, só para análise da engenharia. Gerenciado no modelo BYOC, dentro da conta de nuvem da instituição ([ADR-004](../../05-adr/ADR-004-base-de-transacoes-para-engenharia.md), [ADR-002](../../05-adr/ADR-002-stack-e-execucao-local.md)) |
| Kafka da plataforma (fora do Coletor) | Fica atrás do ingestor de cada Validador. O Coletor não publica nele: ele só fala HTTP com os ingestores ([ADR-001](../../05-adr/ADR-001-um-ingestor-por-modulo.md)) |

Na primeira versão, o gateway, o worker e a API de operação podem ser um único processo, com papéis ligados por configuração. O gateway pode subir sozinho, em mais instâncias, porque fica no caminho das chamadas dos produtos.
