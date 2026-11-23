# Confronto da POC com as regras

Compara o coletor da POC (repositório OpenToken, commit `d3fe839`: `src/OpenFinance.Collector`, `src/OpenFinance.Collector.Store`, `src/OpenFinance.LoadWorker`, `src/OpenFinance.FakeProxy`, `tests/OpenFinance.Collector.Tests` e `k6/`) com as [fontes oficiais](../00-visao-geral/referencias.md) e com as [regras](regras-de-negocio.md) deste projeto. A comparação foi feita pela leitura do código, sem executar a POC. A interpretação das regras ainda precisa de revisão humana.

Quando a POC diverge da documentação oficial, vale a oficial ([PR01](../00-visao-geral/premissas.md#pr01)).

**Resumo:** a POC acerta a mecânica de coleta: claim com lease, cota atômica, paginação por `links.next`, escrita em duas fases e quarentena. Ela erra na chave do TPM, no timeout e no tratamento de 403 e de chave de paginação. Também perde dados por desenho, guarda dado pessoal sem máscara nem expurgo e não tem segurança. Ela só vê a ponta receptora. E não tem contrato de envio: o MQD rodava no mesmo processo, e o PCM não existia.

| Situação | O que significa |
|---|---|
| ✅ Conforme | Igual à regra |
| ⚠️ Parcial | Existe, mas falta parte da regra |
| ❌ Diverge | Faz diferente da regra |
| ➖ Ausente | Não existe na POC |

## Escopo e captura
| Tema | POC | Regra | Situação | Regra |
|---|---|---|---|---|
| Ponta receptora | `TelemetryHandler` no `HttpClient` de quem chama | Toda chamada de saída | ⚠️ Só nos processos que usam o handler | [RN01](regras-de-negocio.md#rn01) |
| Ponta transmissora | Nenhuma captura de chamada recebida | Toda chamada recebida, pelo middleware da biblioteca | ➖ | [RN01](regras-de-negocio.md#rn01) |
| Endpoint pelo template | Casa a URL com o cadastro | Template da spec oficial | ✅ | [RN04](regras-de-negocio.md#rn04) |
| URL fora do cadastro | Marcada e contada | Entregue com `desconhecido` | ✅ | [RN04](regras-de-negocio.md#rn04) |
| Versão desligada | A chamada é **bloqueada** pelo handler (`skipped`) | A captura nunca bloqueia a chamada | ❌ A captura interfere na chamada | [PR04](../00-visao-geral/premissas.md#pr04), [RN92](regras-de-negocio.md#rn92) |
| Perda | Canais limitados descartam e contam | Perda contada e alertada | ⚠️ Conta, mas não alerta, e `collector_runs` descarta sem métrica visível | [RN66](regras-de-negocio.md#rn66) |

## Coleta ativa
| Tema | POC | Regra | Situação | Regra |
|---|---|---|---|---|
| Lista de recursos | Só por seed | Consentimentos `AUTHORISED` e recursos `AVAILABLE` | ➖ | [RN11](regras-de-negocio.md#rn11), [RN18](regras-de-negocio.md#rn18) |
| Fluxos | 9 fixos no código | Configuração, sem deploy | ❌ | [RN12](regras-de-negocio.md#rn12) |
| Janela inicial | 12 meses | 12 meses | ✅ | [RN13](regras-de-negocio.md#rn13) |
| `/transactions-current` | Até 6 dias | 7 dias (D-6) | ✅ | [RN13](regras-de-negocio.md#rn13) |
| Par de datas | Sempre | Sempre | ✅ | [RN14](regras-de-negocio.md#rn14) |
| Duplicatas | `ReplacingMergeTree` por `transaction_id` | O Coletor não deduplica; ID provisório pode mudar | ⚠️ A chave ignora a troca do ID provisório | [RN15](regras-de-negocio.md#rn15) |
| Paginação em memória | Todas as páginas antes de gravar | Página a página | ❌ Risco de falta de memória em recursos grandes | [RN45](regras-de-negocio.md#rn45) |
| Escrita em duas fases | ClickHouse e depois MongoDB | Aceite dos dois ingestores e depois data coberta | ✅ A ideia fica; muda o destino | [RN16](regras-de-negocio.md#rn16) |

## Limites
| Tema | POC | Regra oficial | Situação | Regra |
|---|---|---|---|---|
| Chave do TPM | Transmissora × **classe** | Por **endpoint** e por origem | ❌ | [RN30](regras-de-negocio.md#rn30), [ADR-007](../05-adr/ADR-007-tpm-e-cota.md) |
| Ficha antes de cada requisição | Sim, inclusive as repetições | Igual | ✅ | [RN30](regras-de-negocio.md#rn30) |
| TPM da alta | Do cadastro manual | Pelo QCA | ⚠️ Não calcula o QCA | [RN31](regras-de-negocio.md#rn31) |
| Minuto | Relógio do Redis, em balde contínuo | Minuto cheio | ⚠️ O balde contínuo pode dobrar na virada do minuto, mas a fração de 90% absorve | [RN32](regras-de-negocio.md#rn32) |
| Cota | Por recurso × fluxo × tipo de chamada | Por endpoint, objeto, cliente e receptora | ✅ Equivalente, porque objeto = recurso | [RN33](regras-de-negocio.md#rn33) |
| Só 2XX conta | Devolve a reserva no 429 da primeira página | Toda resposta que não é 2XX não conta | ⚠️ Não devolve em 5xx nem em timeout | [RN34](regras-de-negocio.md#rn34) |
| Cota compartilhada com os produtos | Ignora | A cota é da receptora | ➖ | [RN35](regras-de-negocio.md#rn35) |
| Mês da cota | 300 s no appsettings e no compose | Mês civil | ❌ Ferramenta de teste ligada por padrão | [RN37](regras-de-negocio.md#rn37) |
| Timeout | 30 s | 15 s oficial | ❌ Espera o dobro sem ganho | [RN39](regras-de-negocio.md#rn39) |

## Paginação
| Tema | POC | Regra oficial | Situação | Regra |
|---|---|---|---|---|
| `page-size` | 1.000 | Máximo 1.000 | ✅ | [RN40](regras-de-negocio.md#rn40) |
| `links.next` como veio | Sim | Sim | ✅ | [RN41](regras-de-negocio.md#rn41) |
| Teto de duração | 50 min | Chave vale 60 min | ✅ | [RN42](regras-de-negocio.md#rn42) |
| Chave inválida | Espera 422 e aborta | A transmissora responde sucesso com chave nova | ⚠️ A POC assume o desvio da transmissora simulada da POC; a reação continua útil como defesa | [RN43](regras-de-negocio.md#rn43) |
| Repetição de página | Até 3 vezes na mesma URL | Igual | ✅ | [RN44](regras-de-negocio.md#rn44) |
| Fim da paginação | Regras entre páginas só se houver erro | Sempre emite `paginacao.concluida` | ⚠️ O MQD não vê as paginações sem erro | [RN46](regras-de-negocio.md#rn46) |

## Falhas
| Tema | POC | Regra | Situação | Regra |
|---|---|---|---|---|
| Backoff e quarentena | 5 min a 24 h, ±20%, quarentena em 5 | Igual | ✅ | [RN50](regras-de-negocio.md#rn50), [RN51](regras-de-negocio.md#rn51) |
| 401 | Bloqueia | Bloqueia | ✅ | [RN52](regras-de-negocio.md#rn52) |
| 403 | Bloqueia sempre | Depende do `STATUS_RESOURCE_*` | ❌ Recurso temporariamente indisponível fica bloqueado para sempre | [RN53](regras-de-negocio.md#rn53) |
| Reativação | Usuário e motivo, consentimento conferido | Igual | ✅ | [RN55](regras-de-negocio.md#rn55) |

## Envio e destinos
| Tema | POC | Regra | Situação | Regra |
|---|---|---|---|---|
| Contrato de envio | Nenhum; o MQD roda no mesmo processo | Contrato versionado | ➖ | [contrato de envio](contrato-de-envio.md) |
| Medição para o Validador PCM | Não existe | `chamada.capturada`, nas duas pontas, pela biblioteca | ➖ | [RN60](regras-de-negocio.md#rn60) |
| Transporte | Canal em memória | A biblioteca envia ao ingestor de cada Validador | ❌ | [ADR-001](../05-adr/ADR-001-um-ingestor-por-modulo.md) |
| Durabilidade | Perda aceita por desenho | Pelo menos uma vez | ❌ | [RN62](regras-de-negocio.md#rn62), [ADR-005](../05-adr/ADR-005-buffer-de-envio.md) |
| Base de transações | Tabela sem consumidor, sem TTL | Base só da coleta ativa, com pseudônimo, acesso restrito à engenharia, partição e TTL | ❌ | [ADR-004](../05-adr/ADR-004-base-de-transacoes-para-engenharia.md) |
| `amount` | `Float64` | Valor monetário como texto, como na spec | ❌ Perde precisão | [RN07](regras-de-negocio.md#rn07) |

## Segurança e privacidade
| Tema | POC | Regra | Situação | Regra |
|---|---|---|---|---|
| Token | Fixo (`Bearer poc-token`) | Token do consentimento | ❌ | [RN19](regras-de-negocio.md#rn19) |
| mTLS e FAPI | Ausentes; HTTP puro | Obrigatórios | ➖ | [RN19](regras-de-negocio.md#rn19) |
| Cabeçalhos próprios | `x-of-institution`, `x-of-consent-id`, `x-of-client-id` para um proxy de fornecedor | Endereço da transmissora pelo Diretório; contexto pelo token | ❌ | [RNF13](requisitos.md#rnf13) |
| Pseudônimo | SHA-256 com sal fixo, e HMAC por cima no handler | HMAC único, com chave versionada | ❌ O mesmo cliente tem dois pseudônimos | [RN71](regras-de-negocio.md#rn71), [ADR-006](../05-adr/ADR-006-pseudonimo-hmac.md) |
| Segredos | Sal e chaves no appsettings | Cofre | ❌ | [RN71](regras-de-negocio.md#rn71) |
| Corpo com dado pessoal | Registro cru, sem máscara nem TTL | Só ao Validador MQD, pelo filtro; tratamento no log pendente do jurídico (Q03) | ❌ | [RN74](regras-de-negocio.md#rn74) |
| Identificador de conta interna | Gravado em claro no estado | Fora do estado | ❌ | [RN71](regras-de-negocio.md#rn71) |

## Saúde
| Tema | POC | Regra | Situação | Regra |
|---|---|---|---|---|
| Sinal de vida | 30 s, parada em 2 min | Igual | ✅ | [RN80](regras-de-negocio.md#rn80) |
| Semáforo | Atraso e erro | Mais o buffer e os descartes | ⚠️ | [RN82](regras-de-negocio.md#rn82) |
| Foto por minuto | Com trava, 30 dias | Igual | ✅ | [RN83](regras-de-negocio.md#rn83) |

## Testes e carga
| Tema | POC | Proposta | Situação |
|---|---|---|---|
| Testes do coletor | ~91 casos: claim, cota, paginação, lote, backoff, saúde e reativação | Manter como base | ✅ |
| Testes pulados sem infraestrutura | Pulados em silêncio | Testcontainers obrigatório no CI | ⚠️ |
| Sem teste | Laço do worker, renovação de lease, jobs de fundo, seed, extrator de registros e segurança | Cobrir | ➖ |
| k6 | Não exercita o coletor | Carga da biblioteca e da coleta contra o Simulator | ➖ |

## O que aproveitar da POC
- Claim com lease condicional, renovado, e o laço por transmissora
- Cota atômica com reserva e devolução, e a cota por tipo de chamada
- Escrita em duas fases: o estado só avança depois do aceite confirmado
- Paginação por `links.next`, com repetição na mesma URL e teto de duração
- Política de desfecho, backoff com variação e quarentena
- Sinal de vida, foto por minuto com trava e semáforo com o motivo
- Reativação com motivo e auditoria, conferindo o consentimento
- Os testes do coletor, como ponto de partida dos cenários
