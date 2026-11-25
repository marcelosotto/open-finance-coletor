# Pesquisa: Gateway de medição

**Spec**: [spec.md](spec.md) · **Plano**: [plan.md](plan.md)

Cada item traz a decisão, o motivo e as alternativas. O contexto técnico do plano não ficou com nenhum "NEEDS CLARIFICATION" depois daqui.

## R1. Onde cada parte mora

- **Decisão:**
  - **`Host`**: o papel novo `gateway`, ao lado de `coleta` e `operacao`. Ele mapeia a rota do gateway e liga o pipeline. `Coletor:Papeis` vazio continua ligando todos os papéis.
  - **`Captura`**, pasta `Gateway`: o repasse ao proxy (`RepasseAoProxy`), a cópia da resposta (`CopiaDoCorpo`), o `RegistroDeCaptura`, a fila de registros e o `ProcessadorDeCaptura` (segundo plano). Em `Captura/Gateway/Dominio`, puras e com 100% de cobertura: `LeituraDaRota`, `FiltroDoMqd`, `MontadorDeEventos`, `MedidaDaChamada` e `ErroDoBanco`.
  - **`Pseudonimo`**: `Normalizacao` (documento e conta), `Pseudonimizador` (HMAC-SHA256 com a versão `ativa`), `VersoesDaChave` (`ativa` e `so-busca`, relidas a cada 5 minutos) e `FonteDaChave` (configuração; o cofre entra depois, Q15).
  - **`Captura`**, pasta `Consentimentos`: a interface `IRegistroDeConsentimentos` e a implementação `RegistroDeConsentimentosEmArquivo`, que lê um arquivo de dados com os consentimentos do Simulator e pseudonimiza o documento e as contas na carga.
- **Motivo:** a `Captura` já tem o envio da spec 002 e é o pipeline de medição do C4. O endpoint HTTP fica no `Host`, que já é Web, para a `Captura` não puxar o ASP.NET Core (a regra de arquitetura continua). O pseudônimo fica num pacote só, como manda o [ADR-009](../../docs/05-adr/ADR-009-componente-de-pseudonimo.md).
- **Alternativas:** um projeto `Gateway` novo (mais um projeto para o mesmo pipeline, sem ganho); o pipeline dentro do `Host` (o `Host` ficaria com regra de negócio e sem os testes de domínio a 100%).

## R2. Como repassar

- **Decisão:** `HttpClient` próprio do gateway, com `SocketsHttpHandler` (pool de conexões, `AutomaticDecompression` desligado, sem cookies nem redirecionamento automático) e `HttpCompletionOption.ResponseHeadersRead`.
  - A requisição de entrada vira uma `HttpRequestMessage` para `{proxy}/{consentId}/{rota}{query}`, com o mesmo método, os cabeçalhos (salvo os de salto e o `Host`) e o corpo em streaming.
  - Os cabeçalhos de salto não passam, nos dois sentidos: `Connection`, `Keep-Alive`, `Proxy-Connection`, `TE`, `Trailer`, `Transfer-Encoding` e `Upgrade` (RFC 9110).
  - Timeout de 15 s até os cabeçalhos da resposta, com o relógio injetado. Estourou: 504. Falha de conexão: 502.
  - Depois dos cabeçalhos, a leitura do corpo também é encerrada depois de 15 s sem nenhum byte do proxy. A resposta ao sistema é interrompida, e o evento sai como `timeout`.
- **Motivo:** sem dependência nova (princípio IX). O repasse é simples: um destino, sem balanceamento nem reescrita de rota.
- **Alternativas:** YARP, a biblioteca de proxy reverso da Microsoft (dependência nova e mais do que o necessário); um `DelegatingHandler` (não serve: o gateway é servidor de um lado e cliente do outro).

## R3. Cópia da resposta sem atrasar

- **Decisão:** a resposta do proxy é copiada para o sistema em blocos, conforme chega, por um laço com um buffer alugado do `ArrayPool`. A cada bloco, o laço:
  1. escreve o bloco na resposta ao sistema;
  2. se o corpo pode ir ao MQD (método e status já conhecidos pelos cabeçalhos), acrescenta o bloco a uma cópia em memória, até o teto do corpo. Passando do teto, a cópia para e o registro marca `corpo_grande_demais`;
  3. marca o instante do primeiro byte e, no fim, o do último byte.
  - Se o sistema desistir no meio, o laço continua lendo o proxy até o fim (medição completa), mas para de escrever.
  - Os erros 4XX e 5XX também guardam o corpo, até 64 KB, só para ler `errors[0].code` (`errorCodes`), que é descartado depois.
- **Motivo:** o sistema recebe cada bloco assim que o proxy manda, sem esperar o corpo inteiro (FR-002). A cópia acontece só quando o corpo pode ser usado, e nunca acima do teto.
- **Alternativas:** ler o corpo inteiro antes de repassar (atrasaria o sistema); duplicar o stream com uma biblioteca (dependência nova).

## R4. Fila de registros e processamento

- **Decisão:** o registro (os dados copiados, sem credenciais) vai para um `Channel` limitado (padrão de 10.000), com `TryWrite`. Com a fila cheia, o registro é descartado como `fila_cheia` e contado na métrica da spec 002. Um `ProcessadorDeCaptura` (`BackgroundService`, um ou mais leitores) faz, para cada registro:
  1. consulta o consentimento;
  2. identifica o endpoint pelo catálogo;
  3. pseudonimiza a conta, quando houver;
  4. aplica o filtro do MQD;
  5. monta os eventos e chama `IEnvioDeEventos.TentarEnfileirar` da spec 002.
- **Credenciais:** o registro é montado só com os campos de que a medição precisa (método, rota, query, `x-fapi-interaction-id` enviado e recebido, status, tamanhos, instantes, corpo quando cabe). Nenhum cabeçalho de credencial é copiado, então não há o que retirar depois (RN73).
- **Motivo:** o caminho da chamada só faz `TryWrite`. A consulta ao consentimento, que pode ir ao MongoDB na spec 004, fica fora do caminho (US3, cenário 4).

## R5. Lendo a URL do gateway

- **Decisão:** a rota do gateway é `{PrefixoDoGateway}/{consentId}/{**rota}`, com prefixo configurável (padrão `/gateway`). Uma função pura, `LeituraDaRota`, separa o `consentId` e a rota do Open Finance e recusa o que não serve: consentimento vazio, rota vazia ou rota que não começa por `/open-banking/`, salvo as rotas de token e de cadastro (`/token`, `/register`), que o proxy também atende. A recusa vira 400 em `problem+json` (FR-003).
- **`resourceId`:** quando a rota casa um template do catálogo com um parâmetro de recurso (`{accountId}`, `{creditCardAccountId}`, `{contractId}` e afins), o valor desse segmento vai em `resourceId`.

## R6. O registro de consentimentos

- **Decisão:**
  - `IRegistroDeConsentimentos.ResolverAsync(consentId)` devolve `ConsentimentoResolvido?`, com `serverOrgId`, `endpointUriPrefix` (o endereço do banco, como a PCM oficial define; nunca o do proxy), `documentHash`, `hmacKeyVersion` e as contas (`accountId` → `accountHash`).
  - A implementação desta spec lê `config/consentimentos-de-teste.json`, no formato combinado com o Simulator, e pseudonimiza o documento e as contas na carga. O documento em claro não fica em memória depois disso.
  - Um cache em memória de 5 minutos fica na frente da consulta, para a spec 004 trocar a implementação sem mudar o custo.
- **Motivo:** a spec decidiu que o banco e o cliente vêm do consentimento ([RN03a](../../docs/01-requisitos/regras-de-negocio.md#rn03a)). O arquivo vem do Simulator, que está sendo adaptado numa sessão paralela.
- **Formato:** [contracts/consentimentos-de-teste.schema.json](contracts/consentimentos-de-teste.schema.json). Se o Simulator publicar outro formato, o leitor se ajusta e o esquema muda junto.

## R7. Pseudônimo

- **Decisão:**
  - **Documento:** só os caracteres alfanuméricos, em maiúsculas. CPF tem 11 dígitos; CNPJ tem 14 caracteres, inclusive o alfanumérico. Qualquer outro tamanho é inválido, e o `documentHash` fica vazio, contado em métrica.
  - **Conta:** a normalização da [RN76](../../docs/01-requisitos/regras-de-negocio.md#rn76), com o texto `conta|{compe}|{agencia}|{numero}|{digito}`.
  - **HMAC-SHA256** com a chave da versão `ativa`, saída em hexadecimal minúsculo de 64 caracteres.
  - **Configuração:** a seção `Coletor:Pseudonimo:Versoes`, com versão, estado e chave em Base64. A relida a cada 5 minutos usa o `IOptionsMonitor` do `Host`. No `appsettings.Development.json`, a chave falsa e fixa do ambiente local, marcada como falsa.
  - **Vetores de teste fixos** com a chave falsa: os mesmos que o BFF vai conferir (SC-005).
- **Motivo:** [ADR-006](../../docs/05-adr/ADR-006-pseudonimo-hmac.md) e [ADR-009](../../docs/05-adr/ADR-009-componente-de-pseudonimo.md). O `System.Security.Cryptography.HMACSHA256` é do .NET.

## R8. Aprender a conta pelas respostas

- **Decisão:** o processador lê, em segundo plano, as respostas 2XX de `GET /accounts/v2/accounts` e `GET /accounts/v2/accounts/{accountId}` (já copiadas para o MQD) e guarda o par `accountId` → `accountHash` num cache em memória com TTL de 24 h e teto de 100.000 entradas. Uma rota com `{accountId}` usa o cache e, sem ele, as contas do consentimento.
- **Motivo:** [contrato de envio, pseudônimo da conta](../../docs/01-requisitos/contrato-de-envio.md#pseudonimo-da-conta).

## R9. Filtro do MQD sem deploy

- **Decisão:** a seção `Coletor:FiltroMqd` (`Metodos`, `StatusDe`, `StatusAte`, `ExigirCorpo`, `ExigirEndpointConhecido`), lida pelo `IOptionsMonitor`, que acompanha as mudanças do arquivo de configuração. O `FiltroDoMqd` é puro e recebe a versão atual a cada registro. A versão em uso aparece na saúde.
- **Motivo:** [RN74a](../../docs/01-requisitos/regras-de-negocio.md#rn74a) e [RNF12](../../docs/01-requisitos/requisitos.md#rnf12). A releitura do arquivo pelo `IConfiguration` leva menos de 30 s.

## R10. Atraso e carga

- **Decisão:** o comando `gateway carga` na ferramenta, contra o gateway e um proxy falso de resposta fixa. Ele mede o p99 do atraso como a diferença entre chamar o proxy direto e chamar pelo gateway (SC-001). O CI roda uma versão curta como teste de integração; a carga longa fica no quickstart.
- **Meta:** 10 ms no p99 acrescentados. A cópia de memória e o `TryWrite` custam microssegundos; o salto de rede extra é o maior custo, e no teste local é medido na mesma máquina.

## R11. Proxy falso

- **Decisão:** a ferramenta nova `tools/OpenFinance.Coletor.ProxyFalso`, uma Minimal API, no mesmo estilo do ingestor falso da spec 002:
  - atende `{prefixo}/{consentId}/{**rota}`;
  - devolve respostas programáveis (status, cabeçalhos, corpo, atraso, queda, corpo em blocos lentos);
  - registra o que recebeu (método, rota, consentimento, cabeçalhos, inclusive o `Authorization`, para o teste conferir o repasse).
  - Ele também sobe no compose, para o quickstart, até o Simulator aceitar o formato.
- **Motivo:** os testes precisam conferir o repasse fiel byte a byte e provocar timeout, queda e respostas grandes. O Simulator real é outro repositório e está sendo adaptado em paralelo.

## R12. Cenários Gherkin

- **Decisão:** o projeto de aceitação liga `captura-de-trafego.feature` e `privacidade.feature`. Os cenários que dependem de outra spec ganham, em `docs/`, a tag da spec que os cobre, e o gancho da spec 002 passa a ignorá-las com o motivo:
  - `@spec-005`: a paginação da coleta ativa, a versão desligada para a coleta, a base de transações e o exemplo da paginação completa do esquema da RN60;
  - `@spec-004` e `@spec-008`: nenhum cenário usa essas tags hoje; o gancho já as ignora para as próximas specs;
  - `@pendente-q19`: o lado `SERVER`;
  - `@pendente-lista-pcm`: a lista de endpoints aceitos pela PCM.
  - A tag `@spec-003` das features da spec 002 sai, e esses cenários passam a rodar.

## R13. Dependências

- **Decisão:** nenhuma dependência nova. O `HttpClient`, o `ArrayPool`, os `Channels` e o `HMACSHA256` são do .NET; o `IOptionsMonitor` vem do ASP.NET Core, que o `Host` já usa. O `Pseudonimo` recebe a configuração por parâmetro e não depende de pacote de opções.
