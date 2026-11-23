# C2 — Contêineres

Níveis: [C1 — Contexto](C1-contexto.md) · [C3 — Componentes](C3-componentes.md) · [C4 — Código](C4-codigo.md)

A stack é proposta e depende do time de infra ([Q07](../../07-gerenciamento/perguntas.md#q07), [ADR-002](../../05-adr/ADR-002-stack-e-execucao-local.md)). O ambiente inteiro roda local com `docker compose`.

```mermaid
flowchart TB
  sc["<b>Sistema que chama</b>"]
  api["<b>API que responde</b>"]
  gc["<b>Sistema de consentimentos</b>"]
  tk["<b>Sistema de tokens</b>"]
  user(["<b>Operador e engenheiro</b>"])
  eng(["<b>Time de engenharia</b>"])
  tx["<b>Transmissoras</b>"]
  bo["<b>Back-office comum</b><br/><small>Menu Coletor</small>"]
  imqd["<b>Ingestor do Validador MQD</b>"]
  ipcm["<b>Ingestor do Validador PCM</b>"]

  subgraph col["Coletor Open Finance"]
    lib["<b>Biblioteca de captura</b><br/><small>NuGet .NET · dentro de cada sistema<br/>Mede, pseudonimiza, filtra, envia em segundo plano</small>"]
    wk["<b>Worker de coleta</b><br/><small>.NET 10 · N instâncias<br/>Claim, cota, TPM, paginação<br/>Usa a biblioteca com buffer durável</small>"]
    adm["<b>API de operação</b><br/><small>.NET 10 · saúde, reativação, configuração,<br/>consumo de cota dos produtos</small>"]
    mongo[("<b>MongoDB</b><br/><small>Fluxos, consentimentos, buffer durável,<br/>configuração, auditoria, sinal de vida</small>")]
    redis[("<b>Redis</b><br/><small>Fichas de TPM e cota mensal</small>")]
    ch[("<b>ClickHouse</b><br/><small>Base de transações da engenharia</small>")]
  end
  specs["<b>open-finance-specs</b>"]
  vault["<b>Cofre de segredos</b>"]

  sc --- lib
  api --- lib
  lib -->|"HTTP, JSON gzip, lotes"| imqd
  lib -->|"HTTP, JSON gzip, lotes"| ipcm
  lib -->|"Contagem de 2XX por minuto"| adm
  gc -->|"Eventos de consentimento"| wk
  wk -->|"Conferência periódica"| gc
  wk -->|"Pede token"| tk
  wk -->|"HTTPS mTLS"| tx
  wk --> mongo
  wk --> redis
  wk -->|"Registros das páginas"| ch
  adm --> mongo
  adm --> redis
  user --> bo --> adm
  eng -->|"Consulta restrita"| ch
  specs -.->|"Empacotadas na biblioteca"| lib
  vault -.->|"Chave HMAC"| lib
  vault -.->|"Certificados"| wk
```

| Contêiner | Por quê |
|---|---|
| Biblioteca de captura | A medição acontece onde a chamada acontece, nas duas pontas, sem ficar no caminho dela. Só a biblioteca lê a chave do HMAC ([RN02](../../01-requisitos/regras-de-negocio.md#rn02), [RN05](../../01-requisitos/regras-de-negocio.md#rn05), [ADR-003](../../05-adr/ADR-003-captura-por-biblioteca.md), [ADR-006](../../05-adr/ADR-006-pseudonimo-hmac.md)) |
| Worker de coleta | Roda um laço contínuo por transmissora e escala sozinho ([RN20](../../01-requisitos/regras-de-negocio.md#rn20) a [RN23](../../01-requisitos/regras-de-negocio.md#rn23)). Chama as transmissoras pela mesma biblioteca, com o buffer durável ([ADR-005](../../05-adr/ADR-005-buffer-de-envio.md)) |
| API de operação | Faz a reativação com auditoria e mostra a saúde, pelo menu Coletor no back-office comum ([UC08](../../01-requisitos/casos-de-uso/README.md#uc08), [UC10](../../01-requisitos/casos-de-uso/README.md#uc10)). Recebe também a contagem de cota dos produtos ([ADR-007](../../05-adr/ADR-007-tpm-e-cota.md)) |
| MongoDB | Guarda o estado com atualização condicional (claim e lease) e o buffer durável da coleta ([ADR-002](../../05-adr/ADR-002-stack-e-execucao-local.md)) |
| Redis | Guarda os contadores por minuto e por mês, compartilhados entre as instâncias ([ADR-007](../../05-adr/ADR-007-tpm-e-cota.md)) |
| ClickHouse | Guarda a base de transações, só para análise da engenharia ([ADR-004](../../05-adr/ADR-004-base-de-transacoes-para-engenharia.md)) |

Na primeira versão, o worker e a API de operação podem ser um único processo, com módulos separados e escalados juntos. A biblioteca é um pacote à parte, porque roda dentro de outros sistemas, e não depende de MongoDB, Redis nem ClickHouse.
