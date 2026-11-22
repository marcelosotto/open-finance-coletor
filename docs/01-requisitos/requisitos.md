# Requisitos

Documentos relacionados: [Regras de negócio](regras-de-negocio.md) · [Casos de uso](casos-de-uso/README.md) · [Cenários Gherkin](gherkin/) · [Contrato de saída](contrato-de-saida.md) · [Glossário](glossario.md)

## Funcionais
| ID | Descrição | Caso de uso |
|---|---|---|
| <a id="rf01"></a>RF01 | O Coletor captura toda chamada Open Finance que a instituição faz como receptora | [UC01](casos-de-uso/README.md#uc01) |
| <a id="rf02"></a>RF02 | O Coletor captura toda chamada Open Finance que a instituição recebe como transmissora | [UC02](casos-de-uso/README.md#uc02) |
| <a id="rf03"></a>RF03 | O Coletor identifica o endpoint pelo template da spec oficial, com versão, família e classe | [UC01](casos-de-uso/README.md#uc01), [UC11](casos-de-uso/README.md#uc11) |
| <a id="rf04"></a>RF04 | O Coletor mantém a lista de recursos a coletar a partir dos consentimentos vigentes | [UC03](casos-de-uso/README.md#uc03) |
| <a id="rf05"></a>RF05 | O Coletor agenda cada fluxo e o coleta com claim e lease, sem duplicar trabalho entre instâncias | [UC04](casos-de-uso/README.md#uc04) |
| <a id="rf06"></a>RF06 | O Coletor coleta cada fluxo respeitando a janela, o TPM e a cota mensal oficiais | [UC05](casos-de-uso/README.md#uc05) |
| <a id="rf07"></a>RF07 | O Coletor pagina pelo `links.next` oficial e emite o resumo da paginação | [UC06](casos-de-uso/README.md#uc06) |
| <a id="rf08"></a>RF08 | O Coletor trata 401, 403, 423, 429, 529, 5xx, timeout e rede com a reação de cada um | [UC07](casos-de-uso/README.md#uc07) |
| <a id="rf09"></a>RF09 | O operador reativa um fluxo em quarentena ou bloqueado, com motivo e auditoria | [UC08](casos-de-uso/README.md#uc08) |
| <a id="rf10"></a>RF10 | O Coletor entrega os eventos do contrato de saída à API de ingestão, pelo menos uma vez | [UC09](casos-de-uso/README.md#uc09) |
| <a id="rf11"></a>RF11 | O operador acompanha a saúde: fila, atraso, erros, quarentena, caixa de saída e descartes | [UC10](casos-de-uso/README.md#uc10) |
| <a id="rf12"></a>RF12 | O desenvolvedor atualiza o commit das specs oficiais, e o catálogo acompanha | [UC11](casos-de-uso/README.md#uc11) |
| <a id="rf13"></a>RF13 | O operador configura fluxos, periodicidade e versões ligadas para a coleta ativa, com histórico | [UC12](casos-de-uso/README.md#uc12) |
| <a id="rf14"></a>RF14 | O Coletor pseudonimiza o cliente com chave versionada, que pode ser trocada | [UC13](casos-de-uso/README.md#uc13) |
| <a id="rf15"></a>RF15 | O contrato de saída tem versão, e uma versão nova convive com a anterior durante a transição | [UC14](casos-de-uso/README.md#uc14) |

## Não funcionais
| ID | Descrição |
|---|---|
| <a id="rnf01"></a>RNF01 | **Sem impacto na chamada:** o adaptador de captura acrescenta no máximo 1 ms no p99 da chamada observada e nunca a bloqueia nem a derruba ([PR04](../00-visao-geral/premissas.md#pr04)). |
| <a id="rnf02"></a>RNF02 | **Volume:** a captura suporta o pico de tráfego Open Finance da instituição com folga de 3 vezes. O número de referência depende de medição em produção ([R01](../07-gerenciamento/riscos.md)). Ponto de partida de teste: 20 mil chamadas por segundo, como o maior ritmo medido na POC. |
| <a id="rnf03"></a>RNF03 | **Atraso de entrega:** em operação normal, 99% dos eventos chegam à ingestão em até 60 s depois da chamada. |
| <a id="rnf04"></a>RNF04 | **Durabilidade:** evento aceito pela caixa de saída não se perde com a queda de uma instância. |
| <a id="rnf05"></a>RNF05 | **Perda visível:** todo descarte é contado por motivo e alerta em até 5 minutos ([RN66](regras-de-negocio.md#rn66)). |
| <a id="rnf06"></a>RNF06 | **Elasticidade:** várias instâncias dividem a fila e compartilham o TPM e a cota, sem coordenação manual. |
| <a id="rnf07"></a>RNF07 | **Memória limitada:** o consumo de memória de uma instância não cresce com o tamanho de uma paginação ([RN45](regras-de-negocio.md#rn45)). |
| <a id="rnf08"></a>RNF08 | **Privacidade:** nenhum documento de cliente nem credencial sai do Coletor em claro. Um teste percorre todas as saídas e falha se encontrar um ([RN71](regras-de-negocio.md#rn71), [RN73](regras-de-negocio.md#rn73)). |
| <a id="rnf09"></a>RNF09 | **Observabilidade:** logs, métricas e traces em OpenTelemetry, com o `x-fapi-interaction-id` como atributo. |
| <a id="rnf10"></a>RNF10 | **Testes:** cobertura de 100% no domínio e de 80% no total, com os cenários Gherkin rodando no CI. |
| <a id="rnf11"></a>RNF11 | **Execução local:** o ambiente completo, com o Simulator como transmissora, sobe com Docker Compose. |
| <a id="rnf12"></a>RNF12 | **Configuração sem deploy:** fluxos, periodicidade e limites valem em até 30 s, sem reiniciar. |
| <a id="rnf13"></a>RNF13 | **Mesmo código em todo ambiente:** do Simulator para produção, mudam só endereços, certificados e credenciais ([PR08](../00-visao-geral/premissas.md#pr08)). |
