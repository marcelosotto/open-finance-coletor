# Pesquisa: Fundação e catálogo

**Spec**: [spec.md](spec.md) · **Plano**: [plan.md](plan.md)

Cada item traz a decisão, o motivo e as alternativas. O contexto técnico do plano não ficou com nenhum "NEEDS CLARIFICATION" depois daqui.

## R1. Acesso ao repositório de specs

- **Decisão:** baixar o `tar.gz` do commit fixado em `codeload.github.com/{repositorio}/tar.gz/{commit}`, sem token. Um token opcional (`SPECS_TOKEN`) só é usado se existir, para fugir do limite de chamadas anônimas no CI.
- **Motivo:** o repositório `open-finance-specs` é público (conferido em 24/11/2026), o que confirma a premissa da spec. O Simulator baixa do mesmo jeito.
- **Alternativas:** submódulo git (prende o repositório inteiro e complica o CI); copiar os YAML para dentro do repositório (o hash continuaria conferível, mas duplicaria as specs e esconderia a troca de commit no PR).

## R2. Formato do arquivo de travamento

- **Decisão:** `specs.lock.json` na raiz, no **mesmo formato do Simulator**: `repositorio`, `commit`, `catalogo` (o `catalog.json` do repositório de specs) e `contratos[]` com `id`, `caminhoLocal` e `sha256`. O arquivo começa como cópia do arquivo do Simulator no commit `7bdb9c1a6c4c265d7aabcdbc662f94c61718135e`, com 15 contratos: `consents`, `resources`, `customers`, `accounts`, `credit-cards-accounts`, `loans`, `financings`, `unarranged-accounts-overdraft`, `invoice-financings`, `bank-fixed-incomes`, `credit-fixed-incomes`, `variable-incomes`, `treasure-titles`, `funds` e `exchanges`.
- **Motivo:** com o mesmo formato e o mesmo commit, a comparação com o Simulator (SC-005) vira uma comparação de arquivos: os testes guardam uma cópia de referência do travamento e da tabela do Simulator e conferem que são iguais. Os contratos de pagamentos não entram no travamento ([PR01](../../docs/00-visao-geral/premissas.md#pr01)).
- **Alternativas:** um formato próprio (sem ganho, e a comparação ficaria mais difícil); fixar só o commit, sem os hashes (não detecta adulteração, FR-002).
- **Esquema:** [contracts/specs-lock.schema.json](contracts/specs-lock.schema.json).

## R3. Onde o YAML é lido: no build, não na biblioteca

- **Decisão:** uma ferramenta de build (`tools/OpenFinance.Coletor.Ferramentas`) lê os YAML com `Microsoft.OpenApi` e gera um **catálogo compacto** em JSON (`catalogo.json`), que vai como recurso embutido no projeto `OpenFinance.Coletor.Catalogo`. Em tempo de execução, a biblioteca só lê esse JSON com `System.Text.Json`.
- **Motivo:** a biblioteca roda dentro dos sistemas da instituição ([ADR-003](../../docs/05-adr/ADR-003-captura-por-biblioteca.md)) e deve ter o mínimo de dependências (princípio IX). O parser de OpenAPI e os YAML ficam fora do pacote. Sem rede, o catálogo é o mesmo (cenário 2 da US1).
- **Alternativas:** embutir os YAML e ler com `Microsoft.OpenApi` na subida (pacote maior, uma dependência a mais nos sistemas e subida mais lenta); gerar código C# com as rotas (difícil de revisar num PR e de comparar com o Simulator).
- **Regra de reprodução:** o `catalogo.json` gerado é versionado, e o CI gera de novo e compara. Uma diferença quebra o build. A troca de commit aparece no diff do PR.

## R4. Conteúdo de cada operação

- **Decisão:** a operação tem `api` (o `id` do travamento, como `accounts`), `familia` (a seção da tabela oficial, como "Contas" ou "Empréstimo"), `grupo`, `versao` (a versão completa da spec, como `2.5.1`), `versaoNaUrl` (como `v2`), `metodo`, `prefixo` (o caminho do `servers[0].url` da spec, como `/open-banking/accounts/v2`) e `caminho` (o template da spec, como `/accounts/{accountId}/transactions`). O endpoint do contrato de envio é `prefixo + caminho`.
- **Grupo:** é o agrupamento das famílias no portal oficial: Consentimento, Recursos, Dados Cadastrais, Contas, Cartão de Crédito, Operações de Crédito (Empréstimo, Financiamento, Adiantamento a Depositantes e Direitos Creditórios Descontados), Investimentos (Renda Fixa Bancária, Renda Fixa Crédito, Renda Variável, Tesouro Direto e Fundos) e Câmbio. O termo não estava definido em `docs/`, e este plano o registra no [glossário](../../docs/01-requisitos/glossario.md) (princípio I).
- **Motivo:** [RN04](../../docs/01-requisitos/regras-de-negocio.md#rn04) pede template, versão, família, grupo e classe. O contrato de envio usa `endpoint`, `apiVersion`, `family` e `frequencyClass`.
- **Alternativas:** família igual ao `id` técnico da API (não bate com o uso de "família Contas" em [RN76](../../docs/01-requisitos/regras-de-negocio.md#rn76)).

## R5. Algoritmo de identificação

- **Decisão:** uma árvore de segmentos por método, montada uma vez na carga.
  1. Tirar esquema, host, porta, query string e fragmento. Tirar a barra final.
  2. Achar `/open-banking/` no caminho e ignorar o que vem antes (o prefixo do servidor). Sem `/open-banking/`, a URL é desconhecida.
  3. Os dois segmentos seguintes (`{api-no-caminho}/{vN}`) escolhem o prefixo exato do catálogo. Prefixo desconhecido, ou versão que não existe (`v9`), dá desconhecido.
  4. O resto do caminho desce a árvore do prefixo. Em cada nível, o segmento literal vem antes do parâmetro. Assim `/transactions-current` vence `/{id}` (FR-009).
  5. Sem casamento completo, a URL é desconhecida: `endpoint` vazio e `unknownEndpoint = true`, sem exceção (FR-008).
- **Motivo:** o caminho da spec já separa as APIs pelo prefixo, então `/accounts` de Contas e de Cartão nunca se misturam (US2, cenário 3). Uma árvore não tem regex, não aloca na busca além do resultado e é pura (FR-010). A meta de 1 ms no p99 ([RNF01](../../docs/01-requisitos/requisitos.md#rnf01)) é medida na spec 003. Aqui um benchmark só registra a linha de base.
- **Comparação de caminho:** os segmentos literais são comparados como na spec, com diferença de maiúsculas e minúsculas. Só o host é normalizado. Segmentos com `%` são decodificados antes.
- **Alternativas:** lista de regex em ordem (lenta e com empate difícil de explicar); `Microsoft.AspNetCore.Routing` (puxa o ASP.NET Core para dentro da biblioteca, que também roda em `CLIENT`).

## R6. Tabela oficial

- **Decisão:** `config/tabela-de-endpoints.json`, copiado do arquivo do Simulator, com `fonte` (F02, captura de 30/10/2026), `timeoutSegundos` (15), `tps` (300), `endpoints[]` com `contrato`, `secao`, `metodo`, `caminho`, `frequencia`, `slaMs`, `tpm` (número, `null` ou `"faixa-qca"`) e `limiteMensal`, e `excluidas[]` com `contrato`, `metodo`, `caminho` e `motivo`. São 75 linhas no commit fixado. O arquivo vai embutido no projeto `Catalogo`, junto com o catálogo compacto.
- **Chave:** `contrato + metodo + caminho`, que distingue os caminhos iguais em APIs diferentes (FR-012).
- **Motivo:** o arquivo do Simulator já foi conferido contra a F02 ([confronto com a POC](../../docs/01-requisitos/confronto-com-a-poc.md)). Usar o mesmo arquivo mantém os dois projetos iguais.
- **Alternativas:** ler a tabela do `official-table.json` do repositório de specs (é uma raspagem do portal, mas sem a conferência manual feita no Simulator); um arquivo YAML (o resto da configuração já é JSON).
- **Esquema:** [contracts/tabela-de-endpoints.schema.json](contracts/tabela-de-endpoints.schema.json).

## R7. Testes da tabela, da cobertura e dos hashes

- **Decisão:**
  - `TabelaOficialTests`: para cada operação, procura a linha pela chave e confere `frequencia`, `tpm`, `limiteMensal` e `slaMs` contra os valores esperados da F02, mantidos num arquivo de teste (`tests/.../dados/f02-30-10-2026.json`). A mensagem de falha nomeia o endpoint e o campo.
  - `CoberturaDaTabelaTests`: operação sem linha, ou linha sem operação, falha, salvo se estiver em `excluidas` com motivo não vazio (FR-014).
  - `specs verificar` (ferramenta): falha nomeando cada arquivo com hash diferente, faltando ou sobrando (FR-002).
- **Motivo:** o arquivo esperado é a única cópia "à mão" da F02, e é revisado em PR quando a F02 muda. A tabela embutida é o que a biblioteca usa. Os dois precisam bater.
- **Alternativas:** comparar a tabela com ela mesma (não detecta erro); raspar a F02 no CI (depende de rede e de um site fora do controle).

## R8. Relatório de troca de commit

- **Decisão:** `specs diferencas --base <lock> --novo <lock> --resumo <arquivo>` gera em Markdown as operações novas, alteradas (mudou a versão ou o prefixo) e removidas. No CI, roda só quando o `specs.lock.json` do PR é diferente do branch de destino, e escreve no `$GITHUB_STEP_SUMMARY`.
- **Motivo:** [UC11](../../docs/01-requisitos/casos-de-uso/README.md#uc11). É o mesmo mecanismo do Simulator.
- **Alternativas:** comentar o relatório no PR (exige permissão de escrita no token do CI).

## R9. Estrutura da solução

- **Decisão:** os projetos do [C4 — Código](../../docs/02-arquitetura/c4/C4-codigo.md): `Dominio`, `Catalogo`, `Contrato`, `Captura`, `Pseudonimo`, `Coleta`, `Infra`, `Operacao` e `Host`, todos com o prefixo `OpenFinance.Coletor.`. Nesta spec, só `Catalogo` e `Host` (saúde) têm código. Os outros nascem com o `.csproj`, as referências permitidas e um teste de arquitetura.
- **Um processo, dois papéis:** o `Host` compõe o worker da coleta e a API de operação, como o [C2](../../docs/02-arquitetura/c4/C2-conteineres.md) permite na primeira versão. A configuração `Coletor:Papeis` liga um, o outro ou os dois.
- **`Catalogo` é dependência da biblioteca**, então segue a mesma restrição: não pode puxar MongoDB, Redis, ClickHouse, ASP.NET Core nem `Microsoft.OpenApi`.
- **Alternativas:** um projeto só, com pastas (a fronteira deixa de ser verificável no build).

## R10. Fronteiras verificadas no CI

- **Decisão:** testes de arquitetura com `NetArchTest.Rules`, um por regra da tabela do C4. Por exemplo: `Captura` e `Catalogo` não dependem de `MongoDB.*`, `StackExchange.Redis`, `ClickHouse.*`, `Microsoft.AspNetCore.*` nem `Microsoft.OpenApi`; `Dominio` não depende de nenhum outro projeto; `Pseudonimo` não depende de nenhum outro projeto do Coletor. Os tipos internos ficam `internal`, e a fronteira pública de cada projeto é o que ele expõe.
- **Motivo:** US5, cenário 4. Referência proibida entre projetos já quebra no build, mas uso de pacote proibido só aparece num teste.
- **Alternativas:** só revisão de código (não bloqueia o merge); analisador Roslyn próprio (mais código para manter).
- **Dependência nova:** `NetArchTest.Rules` só nos testes. Justificativa no Constitution Check.

## R11. Cobertura

- **Decisão:** `coverlet.collector` em todos os projetos de teste e um comando `cobertura conferir` na ferramenta, que lê os relatórios Cobertura e exige 100% de linhas e ramos nos assemblies de domínio (`Dominio` e as pastas `Dominio/` de `Catalogo`) e 80% no total. Como no Simulator.
- **Motivo:** [RNF10](../../docs/01-requisitos/requisitos.md#rnf10). O `coverlet` sozinho não sabe aplicar dois limites diferentes.
- **Alternativas:** `ReportGenerator` com limites (mais uma dependência, e o limite por assembly é menos claro).

## R12. Testes de integração que falham sem infraestrutura

- **Decisão:** Testcontainers. Nesta spec, só `Testcontainers.MongoDb` e `Testcontainers.Redis`, que a saúde usa. Os módulos de ClickHouse e Redpanda entram quando uma spec precisar deles (princípio IX). Uma fixture compartilhada sobe os contêineres. Se o Docker não responde, a fixture lança exceção com a mensagem "infraestrutura indisponível" e o teste **falha**. Nenhum `Skip` condicional.
- **Motivo:** FR-017 e a [estratégia de testes](../../docs/06-testes/estrategia-de-testes.md). A POC pulava esses testes em silêncio.
- **Alternativas:** o `docker compose` do CI (mais lento e compartilhado entre testes).

## R13. Ambiente local

- **Decisão:** `docker-compose.yml` na raiz com `mongodb` (8.x, replica set de um nó, para transações), `redis` (7.x), `clickhouse` (`clickhouse/clickhouse-server`, no lugar do BYOC) e `redpanda` (`redpandadata/redpanda`, compatível com Kafka), todos com `healthcheck`. Um perfil `coletor` acrescenta o `Host`. Comando único: `docker compose up -d --wait`.
- **Motivo:** [ADR-002](../../docs/05-adr/ADR-002-stack-e-execucao-local.md) e FR-016. O Simulator e os ingestores entram nas specs 002 e 005, como diz a spec.
- **Por que o Redpanda já entra:** a spec pede o log durável no ambiente (US5, cenário 1). Ele fica atrás dos ingestores, e o Coletor não publica nele ([ADR-001](../../docs/05-adr/ADR-001-um-ingestor-por-modulo.md)).
- **Alternativas:** Kafka KRaft (imagem maior e subida mais lenta; continua aceito pelo ADR-002).

## R14. Saúde e observabilidade

- **Decisão:** `/saude/vivo` responde 200 se o processo está de pé. `/saude/pronto` usa os health checks do ASP.NET Core e responde 200 só se o MongoDB e o Redis respondem e o catálogo carregou sem problema; senão, 503 com o estado de cada item. O formato segue o [OpenAPI da API de operação](../../openapi/coletor-operacao.yaml). OpenTelemetry com `OpenTelemetry.Extensions.Hosting` e exportador OTLP, configurado por variável de ambiente.
- **Motivo:** FR-020 e [RN85](../../docs/01-requisitos/regras-de-negocio.md#rn85) (rotas sem autenticação, fora de `/api/v1`).
- **Alternativas:** um pacote de health check de terceiros para cada banco (mais dependências; uma chamada `ping` em cada cliente basta).

## R15. Relógio injetável e configuração

- **Decisão:** `TimeProvider` do .NET em todo código que lê a hora, e `FakeTimeProvider` (`Microsoft.Extensions.TimeProvider.Testing`) nos testes. Endereços, certificados e credenciais vêm de `IConfiguration` (arquivo `appsettings.json` sem segredo, e variáveis de ambiente), validados na subida com `ValidateOnStart`.
- **Motivo:** FR-019 e FR-021. O `TimeProvider` é da própria plataforma, sem dependência nova.
- **Alternativas:** uma interface `IRelogio` própria (o C4 cita "relógio injetado", e o `TimeProvider` cumpre isso).

## R16. Gherkin no CI

- **Decisão:** um projeto `OpenFinance.Coletor.Testes.Aceitacao` com `Reqnroll.xunit.v3`, que liga os `.feature` de `docs/01-requisitos/gherkin/` como arquivos ligados (link). Nesta spec, liga `catalogo.feature`, com os cenários do catálogo que saíram de `captura-de-trafego.feature`. As specs seguintes ligam os seus.
- **Motivo:** os `.feature` ficam em `docs/` (princípio I) e não são copiados. O princípio VII exige que os cenários aprovados existam e rodem antes da implementação.
- **Alternativas:** copiar os `.feature` para o projeto de testes (duas cópias divergiriam).

## R17. Versões

- **Decisão:** as mesmas versões do Simulator em `Directory.Packages.props` (gestão central). SDK `10.0.100` com `rollForward: latestFeature` em `global.json`. `TreatWarningsAsErrors`, `AnalysisLevel latest-recommended` e `EnforceCodeStyleInBuild`, como no Simulator.
- **Novos em relação ao Simulator:** `NetArchTest.Rules` 1.3.2 e `OpenTelemetry.Exporter.InMemory` (mesma versão do OpenTelemetry), só nos testes. `JsonSchema.Net` 9.6.0 já está no Simulator.
- **Motivo:** mesmas versões nos dois projetos, menos surpresa.
