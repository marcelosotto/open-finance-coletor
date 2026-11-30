# Modelo de domínio

Relacionados: [glossário](../../01-requisitos/glossario.md) · [modelo de dados](../../04-dados/modelo-de-dados.md) · [C4 — Código](../../02-arquitetura/c4/C4-codigo.md) · [contrato de envio](../../01-requisitos/contrato-de-envio.md)

```mermaid
classDiagram
  class Instituicao {
    organisationId
    nome
  }
  class Chamada {
    papel
    origem
    metodo
    url
    status
    desfecho
    enviadoEm
    concluidoEm
    tamanho
    interacaoEnviada
    interacaoRecebida
    query
  }
  class Endpoint {
    template
    versao
    familia
    grupo
    classe
    desconhecido
  }
  class ClasseDeFrequencia {
    nome
    tpm
    cotaMensal
    slaMs
  }
  class Cliente {
    pseudonimo
    versaoDaChave
  }
  class Consentimento {
    consentId
    status
    permissoes
  }
  class Recurso {
    resourceId
    tipo
    status
  }
  class Fluxo {
    nome
    familia
    estado
    dataCoberta
    proximoVencimento
    falhasSeguidas
    ultimoDesfecho
  }
  class Lease {
    dono
    ate
  }
  class Coleta {
    tipoDeChamada
    janelaDe
    janelaAte
    paginas
    registros
    desfecho
  }
  class Paginacao {
    correlationId
    firstFapiInteractionId
    totalDeclarado
    registrosRecebidos
    completa
  }
  class Evento {
    eventId
    eventType
    schemaVersion
    timestamp
    producedAt
  }
  class RegistroDeTransacao {
    familia
    recordId
    pseudonimo
    registro
  }
  class Reativacao {
    usuario
    motivo
    em
  }

  Chamada --> Instituicao : contraparte
  Chamada --> Endpoint
  Endpoint --> ClasseDeFrequencia
  Chamada --> Cliente
  Chamada --> Consentimento
  Consentimento "1" --> "*" Recurso
  Consentimento --> Cliente
  Recurso "1" --> "*" Fluxo
  Fluxo --> Instituicao : transmissora
  Fluxo "1" --> "0..1" Lease
  Fluxo "1" --> "*" Coleta
  Coleta "1" --> "1..*" Chamada
  Coleta "1" --> "0..1" Paginacao
  Chamada "1" --> "1..2" Evento : chamada (PCM) e resposta (MQD)
  Paginacao "1" --> "0..1" Evento : paginacao.concluida
  Fluxo "1" --> "*" Reativacao
  Coleta "1" --> "*" RegistroDeTransacao : base da engenharia
```

<!-- svg: 03-design--classes--modelo-de-dominio--1.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/03-design--classes--modelo-de-dominio--1.svg)</sub>

## Entidades e invariantes
| Entidade | Invariantes | Regras |
|---|---|---|
| **Chamada** | Tem papel e origem (`trafego` ou `coleta`). Sem status quando o desfecho é `connection-failure` ou `cancelled-before-send`; com 408 no `timeout`. Nunca carrega credencial nem documento em claro depois do pipeline. | [RN01](../../01-requisitos/regras-de-negocio.md#rn01), [RN03](../../01-requisitos/regras-de-negocio.md#rn03), [RN06](../../01-requisitos/regras-de-negocio.md#rn06), [RN73](../../01-requisitos/regras-de-negocio.md#rn73) |
| **Endpoint** | Identificado pelo template oficial e pela versão. Desconhecido quando a URL não casa com o catálogo. | [RN04](../../01-requisitos/regras-de-negocio.md#rn04), [RN90](../../01-requisitos/regras-de-negocio.md#rn90) |
| **Cliente** | Só existe como pseudônimo, com a versão da chave. | [RN71](../../01-requisitos/regras-de-negocio.md#rn71), [RN72](../../01-requisitos/regras-de-negocio.md#rn72) |
| **Fluxo** | Um por recurso × fluxo coletado. Estado `ativo`, `bloqueado` ou `em quarentena`. A data coberta só avança com a coleta completa e aceita pelos dois ingestores. No máximo um lease válido. | [RN16](../../01-requisitos/regras-de-negocio.md#rn16), [RN20](../../01-requisitos/regras-de-negocio.md#rn20), [RN23](../../01-requisitos/regras-de-negocio.md#rn23) |
| **Coleta** | Uma execução de um fluxo: uma janela, uma ou mais chamadas, um desfecho. | [RN13](../../01-requisitos/regras-de-negocio.md#rn13), [RN50](../../01-requisitos/regras-de-negocio.md#rn50) |
| **Paginação** | Só é completa sem `links.next` pendente. Só a completa gera evento. | [RN46](../../01-requisitos/regras-de-negocio.md#rn46) |
| **Evento** | `eventId` determinístico. Imutável depois de montado. Tem um destino: `chamada.capturada` vai ao Validador PCM, sem corpo; `resposta.capturada` e `paginacao.concluida` vão ao Validador MQD. | [RN61](../../01-requisitos/regras-de-negocio.md#rn61), [RN62](../../01-requisitos/regras-de-negocio.md#rn62) |
| **Registro de transação** | Só da coleta ativa. Leva o pseudônimo, nunca o documento. Lido só pelo time de engenharia de Open Finance. | [RN47](../../01-requisitos/regras-de-negocio.md#rn47) |
| **Reativação** | Sempre com usuário e motivo. Fluxo bloqueado só reativa com consentimento `AUTHORISED`. | [RN55](../../01-requisitos/regras-de-negocio.md#rn55) |

## Máquina de estados do fluxo

```mermaid
stateDiagram-v2
  [*] --> Ativo : consentimento AUTHORISED
  Ativo --> Ativo : sucesso, 429, 423, 403 temporário, falha abaixo de 5
  Ativo --> EmQuarentena : 5 falhas seguidas
  Ativo --> Bloqueado : 401, 403 STATUS_RESOURCE_UNAVAILABLE, consentimento revogado
  EmQuarentena --> Ativo : reativação com motivo
  Bloqueado --> Ativo : reativação com consentimento AUTHORISED
  Bloqueado --> [*] : consentimento encerrado
```

<!-- svg: 03-design--classes--modelo-de-dominio--2.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/03-design--classes--modelo-de-dominio--2.svg)</sub>
