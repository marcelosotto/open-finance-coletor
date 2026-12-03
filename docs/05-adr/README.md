# ADRs

Modelo: [template](template.md).

Todas ficam como **Proposto** até a aprovação. O staff de engenharia aprova as decisões técnicas. Conformidade e jurídico aprovam o que é regulatório ou trata dado pessoal. O time de segurança aprova quem lê a chave do HMAC.

| ID | Título | Status |
|---|---|---|
| [001](ADR-001-um-ingestor-por-modulo.md) | Envio a um ingestor por módulo | Proposto |
| [002](ADR-002-stack-e-execucao-local.md) | .NET 10, MongoDB, Redis e execução 100% local | Proposto. Stack decidida em 23/11/2026; produção e serviços de apoio dependem do time de infra |
| [003](ADR-003-captura-por-biblioteca.md) | Captura por biblioteca nos dois lados da chamada | Substituído em parte pelo ADR-010 |
| [004](ADR-004-base-de-transacoes-para-engenharia.md) | Base de transações só para análise da engenharia | Proposto, depende do jurídico |
| [005](ADR-005-buffer-de-envio.md) | Buffer de envio em memória nos sistemas e durável na coleta ativa | Proposto |
| [006](ADR-006-pseudonimo-hmac.md) | Pseudônimo do cliente por HMAC com uma chave única da plataforma | Proposto |
| [007](ADR-007-tpm-e-cota.md) | TPM por transmissora × endpoint e cota com prioridade dos produtos | Proposto |
| [008](ADR-008-catalogo-das-specs.md) | Catálogo de endpoints a partir das specs oficiais fixadas por commit | Proposto |
| [009](ADR-009-componente-de-pseudonimo.md) | Componente de pseudônimo em pacote próprio, usado também pelo BFF | Proposto, depende do time de segurança |
| [010](ADR-010-gateway-de-medicao.md) | O Coletor como gateway de medição na frente do proxy do fornecedor | Proposto, depende do staff de engenharia e do time de segurança |
| [011](ADR-011-contrato-de-consentimentos.md) | O Coletor propõe o contrato de consentimentos | Proposto, depende do time do sistema de consentimentos |
| [012](ADR-012-execucoes-da-coleta-no-clickhouse.md) | As execuções da coleta e a chamada que falhou no ClickHouse | Aceito; a retenção depende do jurídico |
