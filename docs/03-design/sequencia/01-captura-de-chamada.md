# 01 — Captura de uma chamada

Vale para as duas pontas: na de transmissora, o exportador do gateway ocupa o lugar do adaptador ([UC02](../../01-requisitos/casos-de-uso/README.md#uc02)).

```mermaid
sequenceDiagram
  participant S as Sistema chamador
  participant A as Adaptador
  participant T as Transmissora
  participant C as API de captura
  participant K as Catálogo
  participant P as Pseudonimizador
  participant L as Limites
  participant X as Caixa de saída

  S->>A: GET /accounts/{id}/balances
  A->>T: Mesma chamada, sem alteração
  T-->>A: 200 + corpo
  A-->>S: 200 + corpo, sem esperar a captura
  A->>A: Mede, retira credenciais, enfileira
  alt Buffer cheio
    A->>A: Descarta e conta (RN05)
  else Com espaço
    A->>C: Lote de registros (HTTP/2)
    C->>K: Identificar(método, URL)
    K-->>C: Template, versão, família, classe
    C->>P: Calcular(documento)
    P-->>C: Pseudônimo + versão da chave
    opt 2XX de endpoint com limite operacional
      C->>L: Registrar uso externo da cota (RN35)
    end
    C->>C: Monta chamada.capturada e, em 2XX, resposta.capturada
    C->>X: Grava os eventos
    X-->>C: Gravado
    C-->>A: Lote aceito
  end
```

- O documento chega à API de captura só para virar pseudônimo e nunca é gravado ([RN71](../../01-requisitos/regras-de-negocio.md#rn71)).
- Com a API de captura fora do ar, o adaptador tenta de novo com backoff dentro do limite do buffer ([RN05](../../01-requisitos/regras-de-negocio.md#rn05)).
