# Data Model: API do back-office

As coleções já existentes ganham campos; uma coleção é nova. Nenhum campo guarda documento, conta, pseudônimo em claro ou token.

## `configuracao` (uma por seção)

| Campo | Tipo | Regra |
|---|---|---|
| `_id` | texto | `fluxos`, `cota`, `filtro-mqd`, `semaforo`, `coleta` ou `destinos-de-alerta` |
| `versao` | inteiro longo | 1 na semente; +1 a cada mudança; a gravação é condicional à versão lida |
| `valor` | documento | O valor da seção, abaixo |
| `atualizadoEm` | data | UTC |

Valores e validação (422 com o campo em `errors`):

| Seção | Campos (padrão) | Regra |
|---|---|---|
| `fluxos` | `ligados[]` {`familia`, `fluxo`, `periodicidade`}, `periodicidadeDeRecursos`, `versoesDesligadas[]` | As regras da spec 006 |
| `cota` | `tetoDaColetaPct` (20), `paradaPeloTotalPct` (70) | De 0 a 100; `tetoDaColetaPct` ≤ `paradaPeloTotalPct` |
| `filtro-mqd` | `metodos[]` (["GET"]), `statusDe` (200), `statusAte` (299), `corpoNaoVazio` (true), `soEndpointDoCatalogo` (true) | Métodos em GET, POST, PUT, DELETE, PATCH, ao menos um; status de 100 a 599; `statusDe` ≤ `statusAte` |
| `semaforo` | `vermelhoAtrasoMinutos` (60), `amareloAtrasoMinutos` (15), `amareloTaxaDeErroPct` (5) | Maiores que zero; amarelo < vermelho; taxa abaixo de 100 |
| `coleta` | `leaseSegundos` (120), `tetoPorClaim` (50), `fracaoDoTpm` (0,9), `timeoutSegundos` (15) | Maiores que zero; `fracaoDoTpm` ≤ 1; `timeoutSegundos` ≤ 15 |
| `destinos-de-alerta` | `vermelho[]`, `amarelo[]`, `informativo[]` (vazios) | Cada item na lista `Coletor:Operacao:CanaisDeAlerta` |

A semente vem da configuração do serviço: `Coletor:Coleta:Cota` (frações viram %), `Coletor:FiltroMqd`, `Coletor:Saude:Semaforo`, `Coletor:Agendamento` e `Coletor:Coleta`, e `Coletor:Fluxos` (como na spec 006).

## `historico`

Os campos da spec 006 (`secao`, `versao`, `usuario`, `motivo`, `antes`, `depois`, `em`, `correlationId`) mais:

| Campo | Tipo | Regra |
|---|---|---|
| `chave` | texto | A seção ou o `organisationId` da transmissora |
| `acao` | texto | `semente`, `alterar`, `cadastrar_transmissora`, `alterar_transmissora` |
| `perfil` | texto ou nulo | De `X-Perfil` |
| `aprovador` | texto ou nulo | De `X-Aprovador` |
| `propostaId` | texto ou nulo | De `X-Proposta-Id` |

Índice novo: `{chave: 1, em: -1, _id: -1}`; o índice `{secao: 1, em: -1}` continua.

## `transmissoras` (nova)

| Campo | Tipo | Regra |
|---|---|---|
| `_id` | texto | `organisationId`, UUID em minúsculas |
| `nome` | texto | De 1 a 120 caracteres |
| `ativa` | booleano | Padrão verdadeiro |
| `versao` | inteiro longo | 1 no cadastro; +1 a cada mudança |
| `atualizadoEm` | data | UTC |

Sem documento na coleção, a transmissora conta como ativa e o nome é o `organisationId`.

## `auditoria`

Os campos da spec 006 mais `perfil`, `aprovador` e `propostaId` (texto ou nulo). A leitura por `fluxoId` usa o índice `{fluxoId: 1, em: -1}` que já existe.

## Consulta de consentimentos (sem coleção nova)

| Critério | Filtro em `consentimentos` | Índice |
|---|---|---|
| `documentHashes[]` | `$or` de `{documentHash, versaoDaChave}` | `{documentHash: 1, versaoDaChave: 1}` |
| `accountHashes[]` | `$or` de `{"contas.accountHash", versaoDaChave}` | `{"contas.accountHash": 1}` |
| `consentId` | `_id` | `_id` |

Mapeamento da resposta: `estado` → `status`; `permissoes` → `permissions`; `rejection.rejectedBy` e `rejection.reasonCode` → `rejection.rejectedBy` e `rejection.reason.code`; `recursos[].tipo` → `type`. Os fluxos vêm de `fluxos` por `consentId`.

## Cursor

base64url de `{rota}|{chave}`; a chave é o último `_id` (ou `em|_id` nas listas por data, da mais nova para a mais antiga).
