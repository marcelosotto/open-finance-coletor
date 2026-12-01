# Data Model: Estado e agendamento

**Spec**: [spec.md](spec.md) | **Research**: [research.md](research.md) | **Base**: [modelo de dados](../../docs/04-dados/modelo-de-dados.md)

Coleções no MongoDB, gravadas com `writeConcern: majority`. Nenhuma coleção guarda documento nem conta em claro.

## `consentimentos`

Um documento por `consentId`. É a cópia mínima do [contrato de consentimentos](../../docs/01-requisitos/contrato-de-consentimentos.md).

| Campo | Tipo | Regra |
|---|---|---|
| `_id` | string | O `consentId` |
| `serverOrgId` | string (UUID) | Obrigatório |
| `endpointUriPrefix` | string | Obrigatório, URL absoluta |
| `estado` | string | `AWAITING_AUTHORISATION`, `AUTHORISED` ou `REJECTED` |
| `permissoes` | string[] | Os nomes oficiais |
| `expiraEm` | datetime? | Ausente: não vence por data |
| `atualizadoEm` | datetime | Versão do consentimento (FR-003) |
| `rejection` | `{ rejectedBy, reasonCode }`? | Só em `REJECTED` |
| `documentHash` | string | HMAC do documento (RN71) |
| `versaoDaChave` | string | Versão do pseudônimo usada |
| `contas` | `{ accountId, accountHash }[]` | Só quando o objeto traz `contas` (RN76) |
| `recursos` | `{ familia, resourceId, status }[]` | O último resultado da API de Recursos aplicado (FR-011) |
| `conferidoEm` | datetime | Quando apareceu na última leitura da lista |
| `gravadoEm` | datetime | Quando o Coletor gravou esta versão |

**Índices:** `_id`; `{ documentHash: 1, versaoDaChave: 1 }` e `{ "contas.accountHash": 1 }`, para a consulta do back-office; `{ estado: 1, conferidoEm: 1 }`, para os ausentes da lista inteira; `{ "recursos.tipo": 1, _id: 1 }`, para ligar um fluxo sobre os recursos já conhecidos.

**Gravação:** upsert condicional `atualizadoEm < novo` (research R3).

## `fluxos`

Um documento por recurso × fluxo, mais o fluxo `recursos` de cada consentimento.

| Campo | Tipo | Regra |
|---|---|---|
| `_id` | string | `transmissora:familia:resourceId:fluxo`, ou `transmissora:recursos:consentId:recursos` (FR-014) |
| `transmissora` | string | O `serverOrgId` |
| `consentId` | string | |
| `familia` | string | `recursos`, `contas`, `cartao`, `emprestimo`, `financiamento`, `adiantamento_a_depositantes`, `direitos_creditorios`, `cambio`, `renda_fixa_bancaria`, `renda_fixa_credito`, `renda_variavel`, `tesouro_direto` ou `fundos`, como na [tabela de fluxos](../../docs/01-requisitos/regras-de-negocio.md#fluxos-da-coleta-ativa) |
| `resourceId` | string | O `consentId` no fluxo `recursos` |
| `fluxo` | string | `recursos`, `transacoes`, `faturas`, `pagamentos`, `eventos` |
| `estado` | string | `ativo`, `desligado`, `bloqueado` ou `em_quarentena` |
| `motivo` | string? | `consentimento_revogado`, `consentimento_vencido`, `fluxo_desligado` etc. |
| `consentimentoAutorizado` | bool | Cópia do estado do consentimento (research R4) |
| `expiraEm` | datetime? | Cópia da expiração do consentimento |
| `recursoDisponivel` | bool | `true` só com o recurso `AVAILABLE`; sempre `true` no fluxo `recursos` |
| `statusDoRecurso` | string? | O status oficial, para a consulta |
| `periodicidade` | string | Da configuração, por exemplo `P1D` |
| `proximoVencimento` | datetime | Nasce igual à criação (já vencido) |
| `leaseDono` | string? | A instância |
| `leaseAte` | datetime? | Nulo sem lease |
| `leaseNumero` | long | Cresce a cada claim (FR-017) |
| `ultimaExecucaoEm` | datetime? | Gravado com o resultado |
| `ultimoDesfecho` | string? | O desfecho que a execução devolveu |
| `criadoEm` | datetime | |

Os campos `dataCoberta`, `falhasSeguidas` e `ultimoCodigoDeErro` do modelo de dados são da spec 005 e da spec 006, e não entram aqui.

**Índices:**
- `{ transmissora: 1, proximoVencimento: 1 }` para o claim;
- `{ consentId: 1 }` para bloquear por consentimento;
- `{ familia: 1, fluxo: 1, estado: 1 }` para ligar e desligar pela configuração;
- `{ expiraEm: 1 }` parcial, só com `estado` em `ativo` e `desligado`, para a conferência bloquear os vencidos;
- parcial `{ estado: 1, transmissora: 1 }` só com `bloqueado` e `em_quarentena`.

### Transições de `estado`

```mermaid
stateDiagram-v2
  [*] --> ativo: criado (fluxo ligado)
  [*] --> desligado: criado com o fluxo desligado
  ativo --> desligado: fluxo desligado na configuração
  desligado --> ativo: fluxo ligado na configuração
  ativo --> bloqueado: consentimento REJECTED
  desligado --> bloqueado: consentimento REJECTED
  ativo --> em_quarentena: spec 006
  bloqueado --> [*]: só sai por reativação (spec 006)
```

- `bloqueado` vence `desligado`: ligar o fluxo de novo não desbloqueia.
- A expiração tira o fluxo do claim na hora, pelo `expiraEm`. O bloqueio com o motivo `consentimento_vencido` é gravado por uma versão nova do consentimento com `expiraEm` no passado, ou pela conferência seguinte, que bloqueia os fluxos `ativo` e `desligado` com `expiraEm <= inicio da rodada` (FR-013).
- A gravação do resultado nunca muda o `estado` (FR-013).

### Elegibilidade do claim

`estado = ativo` e `consentimentoAutorizado` e `recursoDisponivel` e (`expiraEm` nulo ou `> agora`) e `proximoVencimento <= agora` e (`leaseAte` nulo ou `<= agora`).

### Próximo vencimento

`proximoVencimento = momento da gravação do resultado + periodicidade` (FR-019). A periodicidade mensal é por mês do calendário.

## `conferencias`

Uma rodada da conferência por documento (research R8).

| Campo | Tipo | Regra |
|---|---|---|
| `_id` | ObjectId | |
| `tipo` | string | `mudancas` ou `inteira` |
| `motivo` | string | `agenda`, `base_vazia`, `atraso`, `troca_da_chave` ou `diaria` |
| `atualizadoDesde` | datetime? | Só em `mudancas` |
| `inicio`, `fim` | datetime | |
| `resultado` | string | `em_andamento`, `ok` ou `falha` |
| `paginas`, `lidos`, `gravados`, `ausentes` | int | |
| `instancia` | string | Quem rodou |

**Índices:** `{ resultado: 1, tipo: 1, inicio: -1 }`. Os documentos saem por TTL depois de 30 dias.

## `travas`

| `_id` | Campos | Uso |
|---|---|---|
| `conferencia-de-consentimentos` | `dono`, `ate`, `numero` | Só uma instância confere por vez |
| `pedido-de-lista-inteira` | `pedidoEm`, `versaoDaChave` | Gravado na troca da chave (FR-007). Sai quando a leitura inteira termina com sucesso |
| `reconciliacao-de-fluxos` | `dono`, `ate`, `numero` | Só uma instância leva a configuração de fluxos aos fluxos por vez |
| `fluxos-ligados-aplicados` | `ligados` | Os fluxos ligados cuja criação já percorreu os recursos conhecidos. Um fluxo que entra aqui de novo percorre outra vez |

## Configuração `Coletor:Fluxos`

```json
{
  "Coletor": {
    "Fluxos": {
      "Ligados": [
        { "Familia": "contas", "Fluxo": "transacoes", "Periodicidade": "P1D" },
        { "Familia": "cartao", "Fluxo": "transacoes", "Periodicidade": "P6D" },
        { "Familia": "cartao", "Fluxo": "faturas", "Periodicidade": "P1M" },
        { "Familia": "emprestimo", "Fluxo": "pagamentos", "Periodicidade": "P7D" },
        { "Familia": "financiamento", "Fluxo": "pagamentos", "Periodicidade": "P7D" },
        { "Familia": "adiantamento_a_depositantes", "Fluxo": "pagamentos", "Periodicidade": "P7D" },
        { "Familia": "direitos_creditorios", "Fluxo": "pagamentos", "Periodicidade": "P7D" },
        { "Familia": "cambio", "Fluxo": "eventos", "Periodicidade": "P7D" },
        { "Familia": "renda_fixa_bancaria", "Fluxo": "transacoes", "Periodicidade": "P2D" },
        { "Familia": "renda_fixa_credito", "Fluxo": "transacoes", "Periodicidade": "P2D" },
        { "Familia": "renda_variavel", "Fluxo": "transacoes", "Periodicidade": "P6D" },
        { "Familia": "tesouro_direto", "Fluxo": "transacoes", "Periodicidade": "P2D" },
        { "Familia": "fundos", "Fluxo": "transacoes", "Periodicidade": "P2D" }
      ]
    }
  }
}
```

Um fluxo ausente de `Ligados` está desligado. O fluxo `recursos` não entra aqui: existe sempre para o consentimento `AUTHORISED` com `RESOURCES_READ` (FR-010), com a periodicidade em `Coletor:Fluxos:PeriodicidadeDeRecursos` (padrão `P1D`). Uma entrada `recursos` em `Ligados` é recusada na validação. O padrão segue a tabela de fluxos da RN12. A família de cada recurso vem do `type` da API de Recursos, e a família de cada permissão vem do prefixo oficial (`ACCOUNTS_`, `CREDIT_CARDS_ACCOUNTS_`, `LOANS_` etc.).

## Entidades do domínio

| Tipo | Onde | Papel |
|---|---|---|
| `Consentimento` | `Dominio.Consentimentos` | O objeto do contrato já lido e validado, sem documento em claro |
| `LeituraDoConsentimento` | `Dominio.Consentimentos` | Lê o objeto JSON e devolve o consentimento ou o motivo `evento_invalido` |
| `VersaoMaisNova` | `Dominio.Consentimentos` | Decide se uma versão substitui a gravada |
| `AgendaDaConferencia` | `Dominio.Consentimentos` | Decide o que rodar: nada, a do que mudou ou a lista inteira, e com que `atualizadoDesde` |
| `PlanoDeFluxos` | `Dominio.Fluxos` | Consentimento + recursos + configuração → fluxos desejados |
| `Elegibilidade` | `Dominio.Agendamento` | O filtro do claim como regra testável |
| `Vencimento` | `Dominio.Agendamento` | O próximo vencimento pela periodicidade |
