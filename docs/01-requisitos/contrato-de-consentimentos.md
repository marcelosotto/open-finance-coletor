# Contrato de consentimentos

Relacionados: [UC03](casos-de-uso/README.md#uc03) · [RN18](regras-de-negocio.md#rn18) · [RN18a](regras-de-negocio.md#rn18a) · [ADR-011](../05-adr/ADR-011-contrato-de-consentimentos.md) · [Q20](../07-gerenciamento/perguntas.md#q20)

**Situação:** proposto pelo Coletor e pendente de confirmação pelo time do sistema de consentimentos ([Q20](../07-gerenciamento/perguntas.md#q20)). No ambiente local, o Simulator atende a lista, e uma ferramenta do Coletor publica os eventos.

O sistema de consentimentos fala com o Coletor de dois jeitos:
- **por evento**, a cada mudança;
- **pela lista**, que o Coletor lê de hora em hora para pegar um evento perdido.

Os dois usam o mesmo objeto de consentimento.

## Objeto de consentimento

```json
{
  "consentId": "urn:bancoestavel:C1DD33123",
  "serverOrgId": "<organisationId do Banco Estável>",
  "endpointUriPrefix": "https://api.bancoestavel.com.br",
  "estado": "AUTHORISED",
  "documento": "<CPF ou CNPJ, só dígitos>",
  "tipoDeDocumento": "CPF",
  "permissoes": ["ACCOUNTS_READ", "ACCOUNTS_TRANSACTIONS_READ", "RESOURCES_READ"],
  "expiraEm": "2027-11-25T10:00:00Z",
  "atualizadoEm": "2026-11-25T10:00:00Z",
  "rejection": { "rejectedBy": "USER", "reason": { "code": "CUSTOMER_MANUALLY_REVOKED" } },
  "contas": [
    { "accountId": "...", "compeCode": "001", "branchCode": "0001", "number": "94088392", "checkDigit": "4" }
  ]
}
```

| Campo | Obrigatório | Sentido |
|---|---|---|
| `consentId` | Sim | O consentimento, como na API de Consentimentos oficial |
| `serverOrgId` | Sim | O `organisationId` da transmissora |
| `endpointUriPrefix` | Sim | O endereço da API da transmissora antes de `/open-banking`, como no reporte da PCM |
| `estado` | Sim | `AWAITING_AUTHORISATION`, `AUTHORISED` ou `REJECTED`, os valores oficiais |
| `documento`, `tipoDeDocumento` | Sim | CPF ou CNPJ do cliente. O Coletor faz o pseudônimo na chegada e descarta o valor em claro ([RN71](regras-de-negocio.md#rn71)) |
| `permissoes` | Sim | As permissões oficiais do consentimento. Decidem as famílias coletadas ([RN11](regras-de-negocio.md#rn11)) |
| `expiraEm` | Não | A expiração oficial. Sem ela, o consentimento não vence por data |
| `atualizadoEm` | Sim | Muda a cada mudança de estado. O Coletor guarda só a versão mais nova ([RN18a](regras-de-negocio.md#rn18a)) |
| `rejection` | Só em `REJECTED` | `rejectedBy` e `reason.code` com os nomes oficiais ([RN18](regras-de-negocio.md#rn18)) |
| `contas` | Não | As contas da família Contas, quando o sistema as conhece. Servem só ao `accountHash` do gateway ([RN76](regras-de-negocio.md#rn76)). Os recursos a coletar vêm da API de Recursos ([RN11](regras-de-negocio.md#rn11)) |

Os campos desconhecidos são ignorados, como o `banco` e o `usuarioLogado` do Simulator.

## Evento

- **Transporte:** um tópico Kafka do sistema de consentimentos, com chave `consentId`, para os eventos de um consentimento chegarem em ordem. A entrega é pelo menos uma vez. O nome do tópico e a ACL dependem da [Q20](../07-gerenciamento/perguntas.md#q20). No ambiente local, o tópico é `consentimentos`, no Redpanda.
- **Corpo:** JSON em UTF-8.

```json
{
  "tipo": "consentimento.atualizado",
  "eventoId": "5f0c2a8e-3b1d-4c8e-9f7a-1d2e3f4a5b6c",
  "ocorridoEm": "2026-11-25T10:00:00Z",
  "consentimento": { "...": "o objeto de consentimento acima" }
}
```

| `tipo` | Quando |
|---|---|
| `consentimento.criado` | O consentimento passou a existir |
| `consentimento.atualizado` | O estado ou outro campo mudou, inclusive para `AUTHORISED` |
| `consentimento.revogado` | O consentimento foi revogado ou rejeitado. O objeto vem em `REJECTED`, com o `rejection` |

O `tipo` ajuda a ler o log, mas o Coletor decide pelo objeto: o que vale é o `estado` da versão mais nova. Um evento fora do contrato é descartado, contado com o motivo `evento_invalido` e alertado ([RN66](regras-de-negocio.md#rn66)).

## Lista

`GET {base}/consentimentos?pagina=1&tamanho=500` → 200:

```json
{
  "data": [ { "...": "o objeto de consentimento acima" } ],
  "meta": { "totalRecords": 1234, "totalPages": 3 },
  "links": { "next": "{base}/consentimentos?pagina=2&tamanho=500" }
}
```

- Traz os consentimentos em todos os estados, para o Coletor ver os `REJECTED`.
- A ordem é estável, por `consentId`, para a paginação não pular nem repetir item.
- `tamanho` vai de 1 a 1000, com padrão 500. Fora disso, a resposta é 400 em `application/problem+json`.
- Sem próxima página, `links.next` fica ausente. O Coletor segue o `links.next` como veio. Um `links.next` relativo, como o do Simulator, vale a partir do endereço da lista.
- Um consentimento vencido pode vir como `REJECTED`, como no `GET /consents` oficial. O Coletor trata os dois casos do mesmo jeito: bloqueia os fluxos.
- Em produção, a autenticação é a de serviço da plataforma ([Q20](../07-gerenciamento/perguntas.md#q20)). No ambiente local, a base é a administração do Simulator (`/admin/proxy`), sem autenticação.

## O que o Coletor faz com cada versão
| Versão recebida | Ação |
|---|---|
| `AUTHORISED`, nova ou mais recente | Grava e agenda a consulta à API de Recursos ([RN11](regras-de-negocio.md#rn11)) |
| `REJECTED`, ou `expiraEm` no passado | Grava o estado e o `rejection` e bloqueia os fluxos do consentimento ([RN18](regras-de-negocio.md#rn18)) |
| `AWAITING_AUTHORISATION` | Grava, sem fluxo |
| `atualizadoEm` igual ou mais antigo que o gravado | Nada muda |
| Ativo no Coletor e ausente de uma lista completa | Tratado como revogado ([RN18a](regras-de-negocio.md#rn18a)) |

Uma lista que falhou no meio não conta como completa: o Coletor não bloqueia nada por ausência nessa rodada.
