# Research: Coleta e limites

**Spec**: [spec.md](spec.md) | **Plano**: [plan.md](plan.md)

Cada decisão traz o motivo e as alternativas. Nenhum ponto ficou como "NEEDS CLARIFICATION".

## R1. Onde fica cada parte

- **Decisão:**
  - **`Dominio.Coleta`:** a janela, a rota de cada fluxo, a tradução do `links.next` para o proxy, a regra do próximo vencimento por desfecho, a faixa de TPM pelo QCA, os tetos da cota e o fuso do mês.
  - **`Coleta.Execucao`:** a `ExecucaoDaColeta`, que implementa a `IExecucaoDeFluxo` da spec 004, mais as interfaces do token, do TPM, da cota, da base de transações e da chamada ao proxy.
  - **`Infra`:** o cliente HTTP do proxy, o token, o TPM e a cota no Redis, a base de transações no ClickHouse pela interface HTTP, e o QCA no MongoDB.
  - **`Captura`:** o gateway conta o consumo dos produtos pela interface `IContagemDeConsumo`, implementada no `Infra`.
- **Motivo:** as mesmas fronteiras das specs 002 a 004, já testadas em `FronteirasTests`.

## R2. A chamada passa pelo proxy, não pelo gateway do próprio Coletor

- **Decisão:** a coleta chama o proxy direto, no formato `{proxy}/{consentId}/{rota}`, monta o `RegistroDeCaptura` de cada requisição e usa o `MontadorDeEventos` da spec 003 com a origem `coleta` e o `correlationId`. Os eventos vão ao buffer durável pelo `IEnvioDeEventos.GravarAsync`.
- **Motivo:** passar pelo próprio gateway faria a coleta depender do papel `gateway` no mesmo processo e de um salto HTTP a mais. O montador já produz os eventos certos; só ganha o parâmetro do `correlationId`.
- **Alternativas:** chamar o gateway do Coletor e deixar a captura acontecer lá. Descartada pelo salto a mais e porque o buffer do gateway é em memória, e a coleta precisa do durável ([RNF04](../../docs/01-requisitos/requisitos.md#rnf04)).

## R3. O `links.next` pelo proxy

- **Decisão:** o `links.next` do banco aponta para o endereço do banco, que só o proxy alcança. O Coletor mantém do `next` o caminho a partir de `/open-banking/` e a consulta **sem mudar nada**, e chama esse mesmo caminho pelo proxy: `{proxy}/{consentId}{caminho a partir de /open-banking}{consulta}`. Um `next` sem `/open-banking/` encerra a paginação com `falha_transitoria`.
- **Motivo:** a RN41 manda não montar URL nem mudar filtros. O que chega ao banco é exatamente o `next` dele; só o endereço de entrada é o do proxy, como em toda chamada ([ADR-010](../../docs/05-adr/ADR-010-gateway-de-medicao.md)). No Simulator, o `next` vem como `/{banco}/open-banking/...`, e a chave de paginação vale nos dois endereços.
- **Documento:** uma nota no ADR-010 entra neste plano.

## R4. Token do proxy

- **Decisão:**
  - **Interface:** `ITokenDoProxy`, com `ObterAsync()` e `InvalidarAsync(token)`.
  - **Token fixo:** `TokenFixo`, lido de `Coletor:Coleta:Proxy:Token`, para o local e o Simulator.
  - **OAuth2:** `TokenOAuth2`, que usa `client_credentials` com renovação por `refresh_token` quando o servidor devolve um. Ele renova quando falta 10% da validade, com uma só renovação por vez (`SemaphoreSlim`), e fica só em memória.
  - **401:** com 401 do proxy, a execução invalida o token, pede um novo uma vez e repete. Um segundo 401 termina com `nao_autorizado`.
- **Motivo:** é o esquema decidido na [Q21](../../docs/07-gerenciamento/perguntas.md#q21): um só token, reutilizado e renovado. O formato exato fica para o fornecedor, por isso a interface.
- **Alternativas:** uma biblioteca de OAuth foi descartada; o fluxo é pequeno e o `HttpClient` basta (princípio IX).

## R5. TPM no Redis

- **Decisão:**
  - **Contador:** um contador por **minuto cheio** no Redis, `tpm:{transmissora}:{endpoint}:{yyyyMMddHHmm}`, com `INCR` e expiração de 2 minutos. A ficha sai quando o valor fica em até `floor(TPM × fração)`. Acima disso, a execução espera o minuto seguinte e tenta de novo.
  - **529:** grava `freio:{transmissora}` com o fator de redução (padrão 50%) e expiração configurável (padrão 5 min). O limite daquela transmissora é multiplicado pelo fator enquanto a chave existe.
  - **TPM da alta:** vem das faixas oficiais pelo QCA. O QCA é a contagem de consentimentos `AUTHORISED` da transmissora na base, com cache de 1 hora.
- **Motivo:** a RN32 define a janela como o minuto cheio, e o contador por minuto é exatamente isso, compartilhado entre as instâncias ([RNF06](../../docs/01-requisitos/requisitos.md#rnf06)).
- **Documento:** o [ADR-007](../../docs/05-adr/ADR-007-tpm-e-cota.md) falava em token bucket com rajada de 1 s. Ele é ajustado neste plano para o contador por minuto, que segue a RN32 ao pé da letra e não precisa de script.
- **Alternativas:** o token bucket do ADR-007 foi descartado. Ele espalha as chamadas dentro do minuto, mas precisa de um script Lua e não muda o teto por minuto.

## R6. Cota no Redis

- **Decisão:**
  - **Chave:** `cota:{transmissora}:{endpoint}:{objeto}:{cliente}:{yyyyMM}`, um hash com `coleta`, `produtos` e `reservado`, com expiração de 40 dias.
  - **Reserva:** um script Lua atômico. Ele confere `coleta + reservado + 1 <= floor(limite × 20%)` e `coleta + produtos + reservado + 1 <= floor(limite × 70%)`, e só então soma 1 em `reservado`.
  - **Confirmação:** com 2XX na primeira página, `reservado -1` e `coleta +1`. Sem 2XX, `reservado -1`.
  - **Produtos:** o gateway faz `HINCRBY produtos 1` em segundo plano.
  - **Objeto e cliente:** o objeto é o `resourceId` (ou o `consentId` no fluxo `recursos`), e o cliente é o `documentHash` do consentimento.
  - **Mês:** o civil de Brasília (-03:00).
  - **Sem limite:** um endpoint sem `LimiteMensal` no catálogo não reserva.
- **Motivo:** a reserva precisa ser atômica entre instâncias, e o Redis já é a escolha da [ADR-007](../../docs/05-adr/ADR-007-tpm-e-cota.md).
- **Alternativas:** guardar a cota no MongoDB foi descartado: é mais lento e não traz nada.

## R7. Aceite antes de avançar a data coberta

- **Decisão:** depois da última página e do `paginacao.concluida`, a execução consulta o `IRegistroDeAceites.ContarAsync(correlationId)` a cada 2 s.
  - **Esperado:** o Validador PCM aceitou um `chamada.capturada` por página, e o Validador MQD aceitou um `resposta.capturada` por página mais o resumo.
  - **Com o aceite:** a data coberta avança e os registros do aceite são apagados.
  - **Desistência:** um aviso de desistência daquele `correlationId`, ou o prazo de 15 minutos sem aceite, termina com `falha_no_envio`, sem avançar.

  O lease continua renovado enquanto espera.
- **Motivo:** a RN16 exige o aceite dos dois ingestores. O registro de aceites da spec 002 foi feito para isso.
- **Alternativas:** terminar a execução e avançar a data coberta depois, num processo à parte. Descartada por exigir mais um estado no fluxo; a espera curta dentro do lease é mais simples.

## R8. Paginação

- **Decisão:**
  - **Sequência:** primeira página com `page-size=1000`, a ficha antes de cada requisição, e a página no buffer antes da seguinte.
  - **Repetição:** 5xx, timeout ou erro de rede repetem a mesma URL até 3 vezes, com espera de 1, 2 e 4 s (configurável). Um 429 espera o `Retry-After` e repete sem contar como repetição. Um 422 com código de chave termina com `paginacao_recusada`.
  - **Teto:** a paginação passa de 50 minutos → encerra.
  - **Leitura:** cada página é lida inteira, com teto de 16 MB. Com o tamanho oficial de 1000 registros, isso dá poucos MB, e a memória não cresce com o número de páginas ([RNF07](../../docs/01-requisitos/requisitos.md#rnf07)).
  - **Resumo:** o `paginacao.concluida` leva as páginas, os registros e os identificadores. O identificador de cada família é `transactionId`, `billId`, `paymentId` ou `eventSequenceNumber` (Câmbio), conforme o contrato.
- **Motivo:** [RN40](../../docs/01-requisitos/regras-de-negocio.md#rn40) a [RN46](../../docs/01-requisitos/regras-de-negocio.md#rn46).

## R9. Janela e rotas

- **Decisão:** a regra da janela e as rotas ficam numa tabela do domínio:

  | Família:fluxo | Rota | Filtros | Variante recente |
  |---|---|---|---|
  | `contas:transacoes` | `/open-banking/accounts/{v}/accounts/{accountId}/transactions` | `fromBookingDate` / `toBookingDate` | `/transactions-current` nos últimos 7 dias |
  | `cartao:transacoes` | `/open-banking/credit-cards-accounts/{v}/accounts/{creditCardAccountId}/transactions` | `fromTransactionDate` / `toTransactionDate` | `/transactions-current` |
  | `cartao:faturas` | `.../accounts/{creditCardAccountId}/bills` | `fromDueDate` / `toDueDate` | — |
  | `emprestimo:pagamentos` | `/open-banking/loans/{v}/contracts/{contractId}/payments` | — (foto) | — |
  | `financiamento:pagamentos` | `/open-banking/financings/{v}/contracts/{contractId}/payments` | — (foto) | — |
  | `adiantamento_a_depositantes:pagamentos` | `/open-banking/unarranged-accounts-overdraft/{v}/contracts/{contractId}/payments` | — (foto) | — |
  | `direitos_creditorios:pagamentos` | `/open-banking/invoice-financings/{v}/contracts/{contractId}/payments` | — (foto) | — |
  | `cambio:eventos` | `/open-banking/exchanges/{v}/operations/{operationId}/events` | — (foto paginada) | — |
  | `renda_fixa_bancaria:transacoes`, `renda_fixa_credito:transacoes`, `renda_variavel:transacoes`, `tesouro_direto:transacoes` | `/open-banking/{api}/{v}/investments/{investmentId}/transactions` | `fromTransactionDate` / `toTransactionDate` | `/transactions-current` |
  | `fundos:transacoes` | `/open-banking/funds/{v}/investments/{investmentId}/transactions` | `fromTransactionConversionDate` / `toTransactionConversionDate` | `/transactions-current` |
  | `recursos:recursos` | `/open-banking/resources/{v}/resources` | — | — |

  - **Versão:** é a maior do catálogo para a API, tirando as desligadas em `Coletor:Coleta:VersoesDesligadas` ([RN92](../../docs/01-requisitos/regras-de-negocio.md#rn92)).
  - **Datas:** são do dia, no fuso de Brasília.
  - **Famílias de 01/12/2026:** Financiamento, Adiantamento a Depositantes, Direitos Creditórios Descontados, Câmbio e os cinco investimentos entraram pelos contratos fixados no `specs.lock.json` (financings 2.4.0, unarranged-accounts-overdraft 2.5.0, invoice-financings 2.4.0, exchanges 1.1.0, bank-fixed-incomes 1.1.0, credit-fixed-incomes 1.1.0, variable-incomes 1.3.0, treasure-titles 1.1.0 e funds 1.1.0). Os pagamentos só têm o `contractId`, sem datas nem paginação; os eventos de câmbio têm `page`, `page-size` e `pagination-key`, sem datas; as transações de investimento têm o par de datas e a variante `/transactions-current` de D-6, como Contas.
- **Motivo:** [RN13](../../docs/01-requisitos/regras-de-negocio.md#rn13) a [RN15](../../docs/01-requisitos/regras-de-negocio.md#rn15) e a tabela de fluxos.

## R10. Base de transações

- **Decisão:**
  - **Gravação:** pela interface HTTP do ClickHouse (`INSERT ... FORMAT JSONEachRow`), com o `HttpClient`. Desde 01/12/2026, o INSERT vai como insert assíncrono (`async_insert=1&wait_for_async_insert=1`): o ClickHouse junta as páginas num lote e grava um part só ([ADR-004](../../docs/05-adr/ADR-004-base-de-transacoes-para-engenharia.md#revisão-de-01122026-gravação-em-lote)).
  - **Tabela:** `transacoes`, com `MergeTree`, `PARTITION BY toYYYYMM(coletadoEm)`, `TTL coletadoEm + INTERVAL {dias} DAY` e as colunas `transmissora`, `familia`, `fluxo`, `resourceId`, `documentHash`, `versaoDaChave`, `correlationId`, `pagina`, `coletadoEm` e `registro` (o item de `data[]` em JSON).
  - **Criação:** a tabela é criada na subida, quando a base está ligada.
  - **Falha:** uma falha é contada e logada, e a coleta segue.
- **Motivo:** não precisa de dependência nova: o ClickHouse aceita JSON por HTTP (princípio IX). A partição e o TTL seguem a [ADR-004](../../docs/05-adr/ADR-004-base-de-transacoes-para-engenharia.md).
- **Privacidade:** o item de `data[]` das famílias coletadas não traz o documento do cliente. Mesmo assim, o teste de privacidade percorre a tabela em busca dos documentos e contas conhecidos (SC-005).
- **Alternativas:** um cliente ADO.NET do ClickHouse foi descartado como dependência sem necessidade.

## R11. Contagem dos produtos no gateway

- **Decisão:** o `ProcessadorDeCaptura` da spec 003, já em segundo plano, chama `IContagemDeConsumo.ContarAsync(...)` quando o evento é de tráfego, o status é 2XX, o endpoint tem `LimiteMensal` e há `documentHash` e objeto. O objeto é o `resourceId` da rota, ou o `consentId`. Uma falha é contada em `coletor.gateway.falhas_na_medicao{etapa="cota"}` e não muda nada.
- **Motivo:** a [ADR-007](../../docs/05-adr/ADR-007-tpm-e-cota.md) e a [RN35](../../docs/01-requisitos/regras-de-negocio.md#rn35).

## R12. Periodicidade contra a cota

- **Decisão:** a validação da configuração de fluxos ganha a regra da RN17. Para cada fluxo ligado, o número de chamadas no mês pela periodicidade (30 / dias, ou 1 por mês) precisa caber em 20% do `LimiteMensal` do endpoint que a rotina do fluxo usa. Esse endpoint é a variante recente quando existe: o `/transactions-current` tem cota de 240, e o `/transactions`, de 8, só é chamado quando a coleta está atrasada. Uma configuração que não cabe é recusada com o fluxo nomeado.
- **Motivo:** [RN17](../../docs/01-requisitos/regras-de-negocio.md#rn17). O catálogo da spec 001 já tem o limite.

## R13. Banco falso nos testes

- **Decisão:** `tests/Compartilhado/Coleta/BancoFalso.cs`, um servidor HTTP em memória no formato do proxy do Simulator (`/{prefixo}/{consentId}/open-banking/...`). Ele:
  - responde transações, faturas, pagamentos e recursos com paginação;
  - põe no `links.next` o endereço do banco (`/{banco}/open-banking/...`);
  - simula 429, 423, 529, 5xx, timeout, 422 de chave e 401 do proxy, numa página escolhida;
  - guarda as requisições recebidas.

  Um emissor de token OAuth2 falso cobre a renovação.
- **Motivo:** o proxy falso da spec 003 só ecoa. O Simulator ainda não foi mesclado, e o CI não tem o repositório dele (princípio VIII).

## R14. Cenários Gherkin

- **Decisão:** `cota-e-limites.feature` e `paginacao.feature` entram no projeto de aceitação. A tag `@spec-005` sai dos cenários das outras features, que passam a rodar. O cenário de RN38 já não conta falha (ajustado na spec).
