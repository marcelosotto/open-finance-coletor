# Riscos

| ID | Risco | Efeito | Resposta |
|---|---|---|---|
| R01 | Volume real maior que o estimado | Os ingestores e o buffer durável viram o gargalo, e a biblioteca descarta | Levantar o volume antes da meta final ([Q13](perguntas.md#q13), [RNF02](../01-requisitos/requisitos.md#rnf02)). Teste de carga com folga de 3 vezes e backpressure ([RN64](../01-requisitos/regras-de-negocio.md#rn64)) |
| R02 | A captura afetar a chamada observada | Lentidão ou erro nas APIs Open Finance da instituição | No caminho da chamada, a biblioteca só copia e enfileira. Meta de p99 e testes de custo ([RNF01](../01-requisitos/requisitos.md#rnf01), [ADR-003](../05-adr/ADR-003-captura-por-biblioteca.md)) |
| R03 | Coleta ativa gastar a cota dos produtos | O cliente recebe 423 no app | Produtos primeiro: a coleta usa no máximo 20% da cota e para em 70% do total ([RN34](../01-requisitos/regras-de-negocio.md#rn34), [RN35](../01-requisitos/regras-de-negocio.md#rn35)) |
| R04 | Dado pessoal exposto | Incidente de privacidade | Pseudônimo HMAC na biblioteca, retirada de credenciais, corpo só ao Validador MQD pelo filtro, teste de privacidade e decisão do jurídico ([Q03](perguntas.md#q03)) |
| R05 | Interpretação errada de uma regra oficial | Os Validadores aprendem um comportamento falso | Fonte citada em cada RN e aprovação por papel antes de cada UC ([PR01](../00-visao-geral/premissas.md#pr01), [aprovação](../00-visao-geral/premissas.md#aprovacao)) |
| R06 | Regras e specs oficiais mudarem | O Coletor envelhece | Specs fixadas por commit, teste da tabela oficial e revisão periódica das [referências](../00-visao-geral/referencias.md) |
| R07 | Contrato de envio divergir dos contratos de entrada | Um Validador quebra em produção | Contrato único e versionado, com testes de contrato dirigidos pelo Validador ([UC14](../01-requisitos/casos-de-uso/README.md#uc14)). Os repositórios dos Validadores ainda precisam adotar as decisões de 22/11/2026 |
| R08 | Sistema com versão antiga da biblioteca | Endpoints novos marcados como desconhecidos, ou contrato antigo depois da transição | Métrica de versão da biblioteca por sistema e prazo de transição combinado ([ADR-008](../05-adr/ADR-008-catalogo-das-specs.md)) |
| R09 | Captura incompleta (um sistema sem a biblioteca, ou um sistema que não é .NET) | Medição do Validador PCM incompleta sem ninguém perceber | O Validador PCM compara o volume medido com o que o fornecedor de Open Finance reporta, e alerta as diferenças |
| R10 | Sistema de tokens indisponível | Coleta ativa parada | Falha de token não conta como falha do fluxo nem leva à quarentena em massa. Alerta próprio |
| R11 | Nome ou dado real de terceiros em exemplo ou cenário | Exposição indevida | Só nomes fictícios e revisão antes de cada commit |
| R12 | Redis perdido | Contadores de TPM e cota zerados, com risco de chamar além do limite e receber 429 ou 423 | Limite local por instância enquanto o Redis volta, e cota reconstruída a partir do estado ([ADR-002](../05-adr/ADR-002-stack-e-execucao-local.md)) |
| R13 | Evento atrasado | O Validador PCM compara com o reporte do fornecedor tarde demais e perde o prazo de D+1 | Alerta crítico com 1 hora no buffer ([RN64a](../01-requisitos/regras-de-negocio.md#rn64a)) |
| R14 | Queda do processo de um sistema com eventos no buffer em memória | Perda sem contagem exata | Buffer pequeno e envio frequente. A diferença aparece na comparação do Validador PCM com o fornecedor ([ADR-005](../05-adr/ADR-005-buffer-de-envio.md)) |
| R15 | Acesso amplo à chave do HMAC | Todo sistema com a biblioteca lê a chave, e um vazamento permite reidentificar clientes por força bruta | Leitura auditada no cofre, rotação com versão, e a chave nunca em log ([ADR-006](../05-adr/ADR-006-pseudonimo-hmac.md)) |
