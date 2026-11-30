# 01 — Captura de uma chamada

O diagrama vale para as duas pontas. No `CLIENT`, a biblioteca é um handler do `HttpClient`. No `SERVER`, é um middleware ASP.NET Core, e a outra participante ocupa o lugar do sistema chamador ([UC02](../../01-requisitos/casos-de-uso/README.md#uc02)).

```mermaid
sequenceDiagram
  participant S as Sistema chamador
  participant H as Biblioteca (handler)
  participant T as Transmissora
  participant B as Biblioteca (segundo plano)
  participant FP as Fila do Validador PCM
  participant FM as Fila do Validador MQD
  participant IP as Ingestor do Validador PCM
  participant IM as Ingestor do Validador MQD
  participant O as API de operação

  S->>H: GET /accounts/{id}/balances
  H->>T: Mesma chamada, sem alteração
  T-->>H: 200 + corpo
  H-->>S: 200 + corpo, sem esperar a captura
  H->>H: Copia dados e instantes, enfileira
  alt Fila cheia
    H->>H: Descarta e conta (RN05)
  else Com espaço
    B->>B: Retira credenciais, identifica o endpoint, calcula o pseudônimo
    B->>B: Monta chamada.capturada e, se GET 2XX com corpo, resposta.capturada
    B->>FP: chamada.capturada (sem corpo)
    opt Passou no filtro do MQD
      B->>FM: resposta.capturada (com corpo)
    end
    opt CLIENT, 2XX, endpoint com limite operacional
      B->>B: Soma na contagem do minuto (RN35)
    end
    par Envio independente por destino
      FP->>IP: Lote gzip (até 5.000 eventos)
      IP-->>FP: 202 + recusas por posição
    and
      FM->>IM: Lote gzip
      IM-->>FM: 202 + recusas por posição
    end
    B-->>O: Contagem de 2XX do minuto (a cada minuto)
  end
```

<!-- svg: 03-design--sequencia--01-captura-de-chamada--1.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/03-design--sequencia--01-captura-de-chamada--1.svg)</sub>

- O documento vira pseudônimo dentro do processo, em segundo plano, e é descartado ([RN71](../../01-requisitos/regras-de-negocio.md#rn71)).
- Com um ingestor fora do ar, a biblioteca tenta de novo com backoff, dentro do limite da fila daquele destino. O outro destino segue ([RN05](../../01-requisitos/regras-de-negocio.md#rn05)).
- No `SERVER`, não há contagem de cota, porque a cota é da receptora.
