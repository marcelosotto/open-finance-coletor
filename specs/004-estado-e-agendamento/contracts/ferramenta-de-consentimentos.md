# Ferramenta de consentimentos

**Spec**: [../spec.md](../spec.md) | **Research**: [R13](../research.md#r13-ferramenta-de-eventos-e-ambiente-local)

Os comandos novos de `OpenFinance.Coletor.Ferramentas` publicam eventos de teste no tópico de consentimentos (FR-024). Eles servem só ao ambiente local.

## `consentimentos exemplo`

```text
dotnet run --project tools/OpenFinance.Coletor.Ferramentas -- consentimentos exemplo --saida eventos.json
```

Gera eventos fictícios no formato do [contrato](../../../docs/01-requisitos/contrato-de-consentimentos.md#evento):
- **Mariana:** `consentimento.criado` e depois `consentimento.atualizado` em `AUTHORISED`, no Banco Estável, com uma conta.
- **João:** `consentimento.atualizado` em `AUTHORISED`, no Banco Estável.
- **Carla:** `consentimento.atualizado` em `AUTHORISED`, no Banco Lento.
- **Mariana de novo:** `consentimento.revogado` em `REJECTED`, com `rejectedBy: USER` e `reason.code: CUSTOMER_MANUALLY_REVOKED`, como último evento.

Os documentos e as contas são fictícios, com dígito verificador válido.

## `consentimentos publicar`

```text
dotnet run --project tools/OpenFinance.Coletor.Ferramentas -- consentimentos publicar --arquivo eventos.json [--servidores localhost:19192] [--topico consentimentos] [--pular 2]
```

- Publica cada evento do arquivo, em ordem, com a chave `consentId`.
- `--pular N` deixa de publicar o N-ésimo evento, para simular um evento perdido.
- Termina com 0 quando todos foram confirmados pelo broker, e com 1 e a mensagem do erro quando um falhou.
- Não loga documento nem conta: o resumo traz só o `consentId` e o `tipo`.
