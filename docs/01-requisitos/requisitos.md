# Requisitos

Documentos relacionados: [Regras de negócio](regras-de-negocio.md) · [Casos de uso](casos-de-uso/README.md) · [Cenários Gherkin](gherkin/) · [Contrato de envio](contrato-de-envio.md) · [Glossário](glossario.md)

## Funcionais
| ID | Descrição | Caso de uso |
|---|---|---|
| <a id="rf01"></a>RF01 | O gateway de medição captura toda chamada Open Finance que a instituição faz como receptora (`CLIENT`), passando por ele a caminho do proxy do fornecedor | [UC01](casos-de-uso/README.md#uc01) |
| <a id="rf02"></a>RF02 | Pendente ([Q19](../07-gerenciamento/perguntas.md#q19)): captura das chamadas que a instituição recebe como transmissora (`SERVER`). Fora da primeira versão | [UC02](casos-de-uso/README.md#uc02) |
| <a id="rf03"></a>RF03 | O Coletor identifica o endpoint pelo template da spec oficial, com versão, família e classe | [UC01](casos-de-uso/README.md#uc01), [UC11](casos-de-uso/README.md#uc11) |
| <a id="rf04"></a>RF04 | O Coletor mantém a lista de consentimentos a partir dos eventos do sistema de consentimentos, com conferência periódica, e descobre os recursos de cada um pela API de Recursos | [UC03](casos-de-uso/README.md#uc03) |
| <a id="rf05"></a>RF05 | O Coletor agenda cada fluxo e o coleta com claim e lease, sem duplicar trabalho entre instâncias | [UC04](casos-de-uso/README.md#uc04) |
| <a id="rf06"></a>RF06 | O Coletor coleta cada fluxo respeitando a janela, o TPM e a cota mensal oficiais, com os produtos em primeiro lugar na cota | [UC05](casos-de-uso/README.md#uc05) |
| <a id="rf07"></a>RF07 | O Coletor pagina pelo `links.next` oficial e emite o resumo da paginação | [UC06](casos-de-uso/README.md#uc06) |
| <a id="rf08"></a>RF08 | O Coletor trata 401, 403, 423, 429, 529, 5xx, timeout e rede com a reação de cada um | [UC07](casos-de-uso/README.md#uc07) |
| <a id="rf09"></a>RF09 | O operador reativa um fluxo em quarentena ou bloqueado, com motivo e auditoria | [UC08](casos-de-uso/README.md#uc08) |
| <a id="rf10"></a>RF10 | O Coletor envia os eventos do contrato de envio ao ingestor do Validador MQD e ao do Validador PCM, pelo menos uma vez a partir do buffer | [UC09](casos-de-uso/README.md#uc09) |
| <a id="rf11"></a>RF11 | O operador acompanha a saúde no menu Coletor do back-office: fila, atraso, erros, quarentena, buffer e descartes | [UC10](casos-de-uso/README.md#uc10) |
| <a id="rf12"></a>RF12 | O desenvolvedor atualiza o commit das specs oficiais, e o catálogo acompanha | [UC11](casos-de-uso/README.md#uc11) |
| <a id="rf13"></a>RF13 | O operador configura fluxos, periodicidade e versões ligadas para a coleta ativa, com histórico | [UC12](casos-de-uso/README.md#uc12) |
| <a id="rf14"></a>RF14 | O Coletor pseudonimiza o cliente com a chave única da plataforma, versionada, que pode ser trocada | [UC13](casos-de-uso/README.md#uc13) |
| <a id="rf15"></a>RF15 | O contrato de envio tem versão, e uma versão nova convive com a anterior durante a transição | [UC14](casos-de-uso/README.md#uc14) |
| <a id="rf16"></a>RF16 | O BFF do back-office consulta e configura o Coletor pela API de operação: consentimentos de um cliente, saúde, fluxos, auditoria, configuração, transmissoras e alertas | [UC16](casos-de-uso/README.md#uc16), [UC17](casos-de-uso/README.md#uc17) |
| <a id="rf17"></a>RF17 | O Coletor envia o pseudônimo da conta (`accountHash`) quando conhece a conta | [UC01](casos-de-uso/README.md#uc01), [UC02](casos-de-uso/README.md#uc02) |
| <a id="rf18"></a>RF18 | O componente de pseudônimo é um pacote próprio, usado pelo Coletor e pelo BFF | [UC13](casos-de-uso/README.md#uc13) |

## Não funcionais
| ID | Descrição |
|---|---|
| <a id="rnf01"></a>RNF01 | **Atraso no caminho da chamada:** o gateway acrescenta no máximo 10 ms no p99 da chamada repassada, e uma falha da medição nunca a muda nem a derruba. O trabalho pesado roda em segundo plano ([ADR-010](../05-adr/ADR-010-gateway-de-medicao.md)) ([PR04](../00-visao-geral/premissas.md#pr04)). |
| <a id="rnf02"></a>RNF02 | **Volume:** a captura suporta o pico de tráfego Open Finance da instituição com folga de 3 vezes. O número de referência ainda não existe e será levantado no painel do proxy do fornecedor de Open Finance, no gateway ou nos números do reporte ([R01](../07-gerenciamento/riscos.md)). Ponto de partida de teste: 20 mil chamadas por segundo, o maior ritmo medido na POC. |
| <a id="rnf03"></a>RNF03 | **Atraso de envio:** em operação normal, 99% dos eventos chegam ao ingestor em até 60 s depois da chamada. |
| <a id="rnf04"></a>RNF04 | **Durabilidade:** na coleta ativa, evento aceito pelo buffer durável não se perde com a queda de uma instância. Nos sistemas da instituição, o buffer é em memória ([ADR-005](../05-adr/ADR-005-buffer-de-envio.md)). |
| <a id="rnf05"></a>RNF05 | **Perda visível:** todo descarte é contado por motivo e alerta em até 5 minutos ([RN66](regras-de-negocio.md#rn66)). |
| <a id="rnf06"></a>RNF06 | **Elasticidade:** várias instâncias dividem a fila e compartilham o TPM e a cota, sem coordenação manual. |
| <a id="rnf07"></a>RNF07 | **Memória limitada:** o consumo de memória de uma instância não cresce com o tamanho de uma paginação ([RN45](regras-de-negocio.md#rn45)). |
| <a id="rnf08"></a>RNF08 | **Privacidade:** nenhum documento de cliente nem credencial sai do Coletor em claro, nem fica na base de transações. Um teste percorre todas as saídas e falha se encontrar um ([RN71](regras-de-negocio.md#rn71), [RN73](regras-de-negocio.md#rn73)). |
| <a id="rnf09"></a>RNF09 | **Observabilidade:** logs, métricas e traces em OpenTelemetry, com o `x-fapi-interaction-id` como atributo. |
| <a id="rnf10"></a>RNF10 | **Testes:** cobertura de 100% no domínio e de 80% no total, com os cenários Gherkin rodando no CI. |
| <a id="rnf11"></a>RNF11 | **Execução local:** a plataforma inteira sobe com `docker compose`, com o Simulator no papel das transmissoras, os ingestores dos Validadores e a chave HMAC falsa. Os testes de integração usam Testcontainers ([ADR-002](../05-adr/ADR-002-stack-e-execucao-local.md)). |
| <a id="rnf12"></a>RNF12 | **Configuração sem deploy:** fluxos, periodicidade e limites começam a valer em até 30 s, sem reiniciar. Ligar um fluxo cria, em lotes, os fluxos dos recursos já conhecidos, em até 10 minutos para 600 mil consentimentos. |
| <a id="rnf13"></a>RNF13 | **Mesmo código em todo ambiente:** do Simulator para produção, mudam só endereços, certificados e credenciais ([PR08](../00-visao-geral/premissas.md#pr08)). |
| <a id="rnf14"></a>RNF14 | **Consulta rápida:** a consulta de consentimentos por `documentHash`, `accountHash` ou `consentId` responde em até 1 s no p95, com os índices do [modelo de dados](../04-dados/modelo-de-dados.md). |
| <a id="rnf15"></a>RNF15 | **Disponibilidade do gateway:** o gateway de medição roda em pelo menos duas instâncias atrás de um balanceador, é atualizado sem parada e sobe com o pico da instituição com folga ([RNF02](#rnf02)), porque os produtos dependem dele para chamar o Open Finance ([ADR-010](../05-adr/ADR-010-gateway-de-medicao.md)). |
