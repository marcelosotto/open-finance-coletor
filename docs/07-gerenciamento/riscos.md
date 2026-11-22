# Riscos

| ID | Risco | Efeito | Resposta |
|---|---|---|---|
| R01 | Volume real maior que o estimado | Caixa de saída e ingestão viram o gargalo; descarte na captura | Medir o pico em produção antes da meta final ([RNF02](../01-requisitos/requisitos.md#rnf02)); teste de carga com folga de 3 vezes; backpressure ([RN64](../01-requisitos/regras-de-negocio.md#rn64)) |
| R02 | A captura afetar a chamada observada | Lentidão ou erro nas APIs Open Finance da instituição | Adaptador assíncrono, com meta de p99 e testes de custo ([RNF01](../01-requisitos/requisitos.md#rnf01), [ADR-003](../05-adr/ADR-003-captura-por-adaptadores.md)) |
| R03 | Coleta ativa gastar a cota dos produtos | Cliente recebe 423 no app | Fração do limite, soma do consumo capturado e decisão de prioridade ([RN35](../01-requisitos/regras-de-negocio.md#rn35), [Q11](perguntas.md#q11)) |
| R04 | Dado pessoal exposto pela saída | Incidente de privacidade | Pseudônimo HMAC, retirada de credenciais, teste de privacidade e decisão sobre o corpo ([Q03](perguntas.md#q03)) |
| R05 | Interpretação errada de uma regra oficial | MQD e PCM aprendem um comportamento falso | Fonte citada em cada RN e revisão humana antes de aprovar cada UC ([PR01](../00-visao-geral/premissas.md#pr01)) |
| R06 | Regras e specs oficiais mudarem | O Coletor envelhece | Specs fixadas por commit, teste da tabela oficial e revisão periódica das [referências](../00-visao-geral/referencias.md) |
| R07 | Contrato de saída divergir dos consumidores | MQD ou PCM quebram em produção | Contrato único, versionado, com testes de contrato dirigidos pelo consumidor ([UC14](../01-requisitos/casos-de-uso/README.md#uc14)) |
| R08 | Ingestão sem dono | Ninguém responde pela capacidade e pela fila | Decidir [Q10](perguntas.md#q10) antes da spec de entrega |
| R09 | Captura incompleta (um sistema sem adaptador) | Métrica do PCM errada sem ninguém perceber | Comparar o volume capturado com o do gateway e alertar diferenças |
| R10 | Token do consentimento indisponível | Coleta ativa parada | Integração com o gestor de consentimentos definida em [Q06](perguntas.md#q06); falha de token sem quarentena em massa |
| R11 | Nome ou dado real de terceiros em exemplo ou cenário | Exposição indevida | Só nomes fictícios e revisão antes de cada commit |
| R12 | Redis perdido | Contadores de TPM e cota zerados; risco de chamar além do limite e receber 429 ou 423 | Limite local por instância enquanto o Redis volta, cota reconstruída do estado ([ADR-002](../05-adr/ADR-002-stack-dotnet-mongodb-redis.md)) |
| R13 | Evento atrasado além do prazo do PCM | Reporte oficial recusado (mais de 7 dias) e meta de D+1 perdida | Alerta crítico com 6 dias na caixa de saída ([RN64a](../01-requisitos/regras-de-negocio.md#rn64a)) |
