# Modelo de dados: Fundação e catálogo

**Spec**: [spec.md](spec.md) · **Pesquisa**: [research.md](research.md)

Nesta spec, nada é gravado em banco. Os dados são arquivos versionados no repositório e objetos em memória no projeto `OpenFinance.Coletor.Catalogo`. As coleções do MongoDB e as tabelas do ClickHouse do [modelo de dados](../../docs/04-dados/modelo-de-dados.md) entram nas specs seguintes.

## Arquivos

| Arquivo | Quem escreve | Quem lê | Esquema |
|---|---|---|---|
| `specs.lock.json` | Engenheiro, por PR | Ferramenta (`specs baixar`, `specs verificar`, `specs diferencas`, `catalogo gerar`) | [specs-lock.schema.json](contracts/specs-lock.schema.json) |
| `.specs/{commit}/…` | `specs baixar` | `specs verificar`, `catalogo gerar` | Os YAML oficiais. Fora do git (`.gitignore`) |
| `src/OpenFinance.Coletor.Catalogo/Recursos/catalogo.json` | `catalogo gerar` | `Catalogo`, em tempo de execução (recurso embutido) | [catalogo.schema.json](contracts/catalogo.schema.json) |
| `config/tabela-de-endpoints.json` | Engenheiro, por PR | `Catalogo` (recurso embutido) e os testes | [tabela-de-endpoints.schema.json](contracts/tabela-de-endpoints.schema.json) |
| `tests/OpenFinance.Coletor.Testes.Unidade/Catalogo/dados/f02-30-10-2026.json` | Engenheiro, por PR, a partir da F02 | `TabelaOficialTests` | Mesmo esquema da tabela |

## Entidades

### TravaDasSpecs

O arquivo de travamento ([RN90](../../docs/01-requisitos/regras-de-negocio.md#rn90)).

| Campo | Tipo | Regra |
|---|---|---|
| `repositorio` | texto | `dono/nome`. Começa como `marcelosotto/open-finance-specs`, como no Simulator |
| `commit` | texto | 40 caracteres hexadecimais em minúsculas |
| `catalogo` | texto | Caminho do `catalog.json` dentro do repositório de specs |
| `contratos` | lista de `ContratoTravado` | Pelo menos um. `id` único |

**ContratoTravado:** `id` (o nome da API, como `accounts`), `caminhoLocal` (o YAML dentro do repositório) e `sha256` (64 hexadecimais em minúsculas).

**Validação:** arquivo ausente, JSON inválido, campo faltando, `commit` ou `sha256` fora do formato, ou `id` repetido fazem a ferramenta falhar antes de baixar, nomeando o problema (edge case "travamento ausente ou malformado").

### ConferenciaDeHash

Resultado de `specs verificar` (FR-002).

| Campo | Tipo |
|---|---|
| `divergentes` | lista de `{ caminhoLocal, esperado, encontrado }` |
| `faltando` | lista de `caminhoLocal` |
| `sobrando` | lista de caminhos presentes em `.specs/{commit}/` que não estão no travamento |
| `ok` | verdadeiro só com as três listas vazias |

### OperacaoDoCatalogo

Uma operação de uma spec fixada (FR-005).

| Campo | Tipo | Exemplo | Origem |
|---|---|---|---|
| `api` | texto | `accounts` | `id` do travamento |
| `familia` | texto | `Contas` | `secao` da tabela oficial |
| `grupo` | texto | `Contas` | Agrupamento do portal oficial ([R4](research.md#r4-conteúdo-de-cada-operação)) |
| `versao` | texto SemVer | `2.5.1` | `info.version` da spec |
| `versaoNaUrl` | texto | `v2` | Último segmento de `servers[0].url` |
| `metodo` | texto | `GET` | Operação da spec, em maiúsculas |
| `prefixo` | texto | `/open-banking/accounts/v2` | Caminho de `servers[0].url` |
| `caminho` | texto | `/accounts/{accountId}/transactions` | Chave de `paths` da spec |
| `endpoint` | texto, derivado | `/open-banking/accounts/v2/accounts/{accountId}/transactions` | `prefixo + caminho` |

**Chave:** `api + metodo + caminho`. É a mesma chave da tabela (`contrato + metodo + caminho`).

**Validação na geração:** duas operações com a mesma chave, `servers` vazio, ou prefixo sem `/open-banking/` fazem `catalogo gerar` falhar, nomeando a spec.

### ClasseDoEndpoint

Uma linha da tabela oficial (FR-011, [RN91](../../docs/01-requisitos/regras-de-negocio.md#rn91)).

| Campo | Tipo | Regra |
|---|---|---|
| `contrato` | texto | Igual a `api` da operação |
| `secao` | texto | Vira `familia` da operação |
| `metodo` | texto | Maiúsculas |
| `caminho` | texto | Igual ao `caminho` da operação |
| `frequencia` | enumeração | `alta`, `media-alta`, `media`, `baixa` |
| `slaMs` | inteiro | Maior que zero |
| `tpm` | inteiro, `null` ou `"faixa-qca"` | `null` quando a tabela não define TPM para o endpoint (consentimento e recursos). `"faixa-qca"` marca o TPM que depende dos consentimentos ativos (US3, cenário 4) |
| `limiteMensal` | inteiro ou `null` | `null` quando a tabela não define limite |

Mais os campos do arquivo: `fonte` (texto, obrigatório), `timeoutSegundos` (15), `tps` (300) e `excluidas`.

**TPM no código:** `Tpm` é um tipo com três formas: `Fixo(int)`, `FaixaQca` e `NaoDefinido`. O cálculo da faixa fica para a spec 005.

### Exclusao

Operação das specs deixada fora da comparação com a tabela, com motivo (FR-014).

| Campo | Tipo | Regra |
|---|---|---|
| `contrato`, `metodo`, `caminho` | texto | Mesma chave da operação |
| `motivo` | texto | Obrigatório, não vazio |

No commit inicial a lista está vazia: os contratos de pagamentos nem entram no travamento ([R2](research.md#r2-formato-do-arquivo-de-travamento)).

### EndpointIdentificado

O resultado de `ICatalogo.Identificar(metodo, url)` (FR-007, FR-008).

| Campo | Tipo | Conhecido | Desconhecido |
|---|---|---|---|
| `endpoint` | texto | `prefixo + caminho` | `""` |
| `api` | texto | da operação | `""` |
| `apiVersion` | texto | `versaoNaUrl` | a versão lida da URL, se houver; senão `""` |
| `family` | texto | `familia` | `""` |
| `group` | texto | `grupo` | `""` |
| `frequencyClass` | texto | `frequencia` da classe | `""` |
| `classe` | `ClasseDoEndpoint` ou nulo | da tabela | nulo |
| `unknownEndpoint` | booleano | `false` | `true` |

Os nomes em inglês (`endpoint`, `apiVersion`, `family`, `frequencyClass`, `unknownEndpoint`) são os do [contrato de envio](../../docs/01-requisitos/contrato-de-envio.md), para a spec 003 copiar direto para o evento.

### DiferencaEntreVersoes

O relatório de `specs diferencas` (FR-006, [UC11](../../docs/01-requisitos/casos-de-uso/README.md#uc11)).

| Campo | Tipo |
|---|---|
| `commitBase`, `commitNovo` | texto |
| `novas` | lista de chaves de operação |
| `removidas` | lista de chaves de operação |
| `alteradas` | lista de `{ chave, antes: { versao, prefixo }, depois: { versao, prefixo } }` |

## Estados

O catálogo carregado tem dois estados:
- **Pronto:** o recurso embutido foi lido, e toda operação tem classe ou está na lista de exclusões.
- **Falho:** o recurso faltou ou estava inválido. `Identificar` devolve desconhecido para tudo, sem exceção, e `/saude/pronto` responde 503 nomeando o catálogo. A captura nunca para por causa do catálogo (princípio IV).
