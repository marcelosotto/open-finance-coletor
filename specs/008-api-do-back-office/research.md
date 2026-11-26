# Research: API do back-office

## R1. Onde as seções vivem e como mudam sem reiniciar

- **Decision:** as seis seções ficam na coleção `configuracao`, uma por documento (`_id` = nome da seção, `versao`, `valor`, `atualizadoEm`), como a seção `fluxos` da spec 006. O `RepositorioDaConfiguracaoMongo` vira genérico por seção (`RepositorioDeSecoesMongo`), com o valor em BSON e a mesma gravação condicional à versão e o mesmo histórico. Um serviço de fundo em toda instância (`ReleituraDasSecoes`) lê as seções a cada 30 s, valida cada uma e publica o valor numa `ConfiguracaoViva<T>`, que guarda uma referência imutável trocada de uma vez. Sem documento, a releitura semeia a versão 1 com o valor da configuração do serviço.
- **Rationale:** o padrão já existe e foi testado na spec 006; uma referência imutável deixa o gateway e a coleta lerem sem trava; semear na primeira leitura dá um `ETag` a toda seção.
- **Alternatives considered:** `IOptionsMonitor` com um provedor de configuração do MongoDB (mais peças, sem versão nem histórico); um repositório por seção (repetição); mudar as propriedades das opções no lugar (corrida entre campos da mesma seção).

## R2. Quem aplica cada seção

- **Decision:**
  - `cota` → os tetos da cota, lidos por `LimitesNoRedis` a cada claim de cota: as opções `OpcoesDosTetos` passam a vir de `ConfiguracaoViva<ValorDaCota>`;
  - `coleta` → `FracaoDoTpm` e `Timeout` na execução e no cliente do proxy; `Teto` e `Lease` no laço da transmissora, lidos a cada rodada;
  - `filtro-mqd` → um `IFiltroMqdAtual` novo, que lê a `ConfiguracaoViva<ValorDoFiltroMqd>`, no lugar do que lê o `IOptionsMonitor`;
  - `semaforo` → `PainelDeSaude` pega os limites da `ConfiguracaoViva<ValorDoSemaforo>`;
  - `destinos-de-alerta` → guardada e servida; a plataforma de alertas é quem lê;
  - `fluxos` → continua com o serviço da spec 006, que já relê a cada 30 s.
- **Rationale:** cada consumidor já lê o valor a cada uso, exceto o laço da transmissora, que hoje guarda as regras na construção; ele passa a pedir o valor a cada rodada.
- **Alternatives considered:** reiniciar os laços ao mudar a seção (perde leases em andamento).

## R3. A transmissora desligada fora do claim

- **Decision:** a coleção `transmissoras` (`_id` = `organisationId`, `nome`, `ativa`, `versao`, `atualizadoEm`). Uma `ConfiguracaoViva` das desligadas é relida a cada 30 s junto com as seções. O laço da transmissora confere antes de cada claim: desligada, ele espera a próxima rodada sem pegar fluxos. Sem cadastro, conta como ativa.
- **Rationale:** uma checagem em memória por rodada, sem mudar a consulta do claim nem o índice; a coleta em curso termina.
- **Alternatives considered:** filtrar no claim do MongoDB (consulta com `$nin`, que cresce com a lista); parar o laço (o supervisor da spec 004 o recriaria).

## R4. A consulta de consentimentos

- **Decision:** por `documentHashes`, um `$or` de pares `{documentHash, versaoDaChave}` no índice que já existe; por `accountHashes`, `{"contas.accountHash", versaoDaChave}` no índice que já existe; por `consentId`, o `_id`. Ordenação por `_id`, cursor pelo último `_id`. Os fluxos vêm numa segunda leitura por `consentId` (índice da spec 004), e os nomes das transmissoras de `transmissoras`. O `rejection` gravado (`rejectedBy`, `reasonCode`) sai no formato oficial `{rejectedBy, reason: {code}}`. O atraso do fluxo é `agora - proximoVencimento` quando vencido, senão zero.
- **Rationale:** três consultas indexadas por página; cabe em 1 s com 100 mil documentos.
- **Alternatives considered:** `$lookup` (mais lento e mais difícil de paginar).

## R5. ETag, If-Match e concorrência

- **Decision:** o `ETag` é a versão entre aspas (`"7"`). O `If-Match` é lido como número entre aspas; qualquer outro formato conta como versão diferente (412). A gravação é condicional à versão no MongoDB; a perdedora de uma corrida recebe 412.
- **Rationale:** reaproveita a gravação condicional da spec 006; o ETag fraco não faz sentido para escrita.
- **Alternatives considered:** hash do valor (não ordena e não explica o histórico).

## R6. Autenticação e cabeçalhos

- **Decision:** um middleware para `/api/v1` e `/swagger` confere `Authorization: Bearer {token}` contra `Coletor:Operacao:Token`, com `CryptographicOperations.FixedTimeEquals`; sem token configurado, o papel `operacao` não sobe a API (falha de validação na subida). Outro middleware lê ou gera o `X-Correlation-Id` (GUID), devolve na resposta e o põe no escopo de log. As escritas conferem `X-Usuario` e `X-Motivo` (422 com os dois nomes em `errors`). Nenhum cabeçalho `Authorization` vai para log.
- **Rationale:** um único token configurado basta para o local e para o primeiro ambiente; a troca por mTLS é do time de infra (Q15). Minimal APIs com filtros e middlewares, sem o pacote de autenticação do ASP.NET.
- **Alternatives considered:** `AddAuthentication` com um handler próprio (mais código para o mesmo efeito).

## R7. Swagger UI e o contrato

- **Decision:** o `openapi/coletor-operacao.yaml` entra embutido no projeto `Operacao` e é servido em `/swagger/coletor-operacao.yaml`; a Swagger UI (`Swashbuckle.AspNetCore.SwaggerUI`) aponta para ele. Um teste de integração lê o YAML com `Microsoft.OpenApi.YamlReader` e confere que cada rota e método do YAML existe no serviço, e vice-versa, e que os status de erro testados estão declarados.
- **Rationale:** o contrato escrito à mão é a fonte, como no resto do projeto; gerar o YAML pelo código inverteria isso.
- **Alternatives considered:** `Microsoft.AspNetCore.OpenApi` gerando o documento (o YAML deixaria de ser a fonte).

## R8. Paginação

- **Decision:** cursor opaco em base64url de `{rota}|{chave}` (a chave é o `_id`, ou `em|_id` nas listas por data). Cursor de outra rota ou que não decodifica → 422. `limite` de 1 a 500, padrão 100; a resposta busca `limite + 1` para saber se há próxima página.
- **Rationale:** estável com inserções, sem contagem total.
- **Alternatives considered:** `skip` (lento e instável).

## R9. A reativação pela API

- **Decision:** `IReativacaoDeFluxos` ganha o pedido por lista de `fluxoIds` (o filtro da spec 006 já aceita `fluxos`), e a API acrescenta `nao_encontrado` para os ids que não voltam. O motivo vem de `X-Motivo`; o perfil, o aprovador e a proposta entram no `PedidoDeReativacao` e no `RegistroDeAuditoria`. Sem o proxy configurado, os bloqueados voltam `sem_resposta`, como na ferramenta sem `--proxy`.
- **Rationale:** a mesma regra da ferramenta; nada muda no que já foi aprovado na spec 006.
- **Alternatives considered:** uma reativação nova para a API (duas regras para o mesmo caso de uso).

## R10. O papel `operacao` sem o papel `coleta`

- **Decision:** a `ComposicaoDaOperacao` registra com `TryAdd` o que a API precisa (repositórios, painel de saúde, alertas, reativação) mesmo quando a instância não tem o papel `coleta`. A releitura das seções roda em todos os papéis.
- **Rationale:** em produção, a API pode rodar separada da coleta.
- **Alternatives considered:** exigir o papel `coleta` junto (acopla o deploy).

## R11. Canais conhecidos

- **Decision:** `Coletor:Operacao:CanaisDeAlerta` lista as referências aceitas (por exemplo `plataforma-de-alertas:plantao`). A seção `destinos-de-alerta` só aceita nomes dessa lista, sem endereço nem credencial. No local, a lista tem dois canais fictícios.
- **Rationale:** a regra RN89 pede "referência conhecida"; o Coletor não entrega o alerta.
- **Alternatives considered:** aceitar qualquer texto (perde a validação).
