# Research: Fluxos e resumo por transmissora

## R1. Mudar `/fluxos` ou criar uma rota nova para "todos"

- **Decision:** mudar a mesma rota: `estado` passa a ser opcional e aceita também `ativo` e `desligado`.
- **Rationale:** o BFF já chama `/fluxos` com `transmissora`, `familia` e cursor; o pedido antigo continua igual, então é MINOR.
- **Alternatives considered:** `/fluxos/todos` (duas rotas com a mesma resposta); `estado` repetido para vários valores (sem pedido da tela).

## R2. Onde fica o resumo

- **Decision:** `GET /api/v1/fluxos/resumo`.
- **Rationale:** são números de fluxos; `/transmissoras/resumo` se confundiria com `/transmissoras/{organisationId}` no contrato.
- **Alternatives considered:** pôr os números em `GET /transmissoras` (mistura cadastro com estado e obriga paginação); usar a `GET /saude` (precisa do papel `coleta` e das contagens do Redis, e a saúde já tem o seu formato).

## R3. Como contar

- **Decision:** uma agregação `$group` por `transmissora` e `familia`, com `$sum` condicional por estado e a condição "na fila" da saúde, e `$max` de `ultimaExecucaoEm`; o domínio dobra os grupos em linhas, junta o cadastro e calcula os totais.
- **Rationale:** uma ida ao banco; os 100 mil fluxos do local cabem no tempo, como na saúde da spec 007.
- **Alternatives considered:** contadores mantidos a cada mudança de estado (coleção nova, risco de divergir); cache (o número precisa ser o da hora).

## R4. A condição de vencido

- **Decision:** a condição da saúde (ativo, consentimento autorizado, recurso disponível, sem vencimento do consentimento ou vencimento no futuro, e `proximoVencimento` já passado) sai do `LeituraDaSaudeMongo` para uma função compartilhada no `Infra`, usada pela saúde e pelo resumo.
- **Rationale:** o FR-008 pede a mesma definição; uma fonte só evita divergência.

## R5. Índice da lista

- **Decision:** índice `lista` `{ estado: 1, _id: 1 }` em `fluxos`.
- **Rationale:** a lista filtra por estado e ordena por `_id`; sem estado, usa o índice do `_id`. O `fora_de_acao` é parcial e não cobre `ativo` nem `desligado`.
- **Alternatives considered:** `{ transmissora: 1, estado: 1, _id: 1 }` (a tela começa pelo estado; com transmissora, o volume já é pequeno).

## R6. Cursor

- **Decision:** a chave da rota no cursor inclui o estado pedido (`fluxos:<estado ou *>`), então um cursor de um filtro não vale em outro (422).
- **Rationale:** o cursor da spec 008 já é ligado à rota; misturar filtros pularia fluxos.
