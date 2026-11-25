# Quickstart: Gateway de medição

**Spec**: [spec.md](spec.md) · **Plano**: [plan.md](plan.md)

Roteiro para provar, de ponta a ponta, que o gateway repassa sem mudar a chamada e mede no meio. Os detalhes estão em [contracts/](contracts/) e em [data-model.md](data-model.md).

## Pré-requisitos

- O mesmo das specs [001](../001-fundacao-e-catalogo/quickstart.md) e [002](../002-contrato-e-envio/quickstart.md).
- No branch `003-gateway-de-medicao`.

## 1. Subir o ambiente

```bash
docker compose --profile coletor up -d --wait --build
```

**Esperado:** além do que já subia, o `proxy-falso` (porta 18192) e o Coletor com o papel `gateway` (porta 8180), apontando para o proxy falso.

## 2. Rodar os testes

```bash
bash tools/cobertura-no-docker.sh
```

**Esperado:**
- todos os testes passam;
- os cenários de `captura-de-trafego.feature` e `privacidade.feature` rodam, e os adiados aparecem como ignorados com o motivo;
- os cenários antes marcados com `@spec-003` nas features da spec 002 passam a rodar;
- 100% de cobertura no domínio, que agora inclui `Captura.Gateway.Dominio` e `Pseudonimo.Dominio`.

## 3. Uma chamada pelo gateway

```bash
curl -s -i -H "Authorization: Bearer token-de-teste" \
  "http://localhost:8180/gateway/c-mariana-estavel/open-banking/accounts/v2/accounts?page=1"
curl -s http://localhost:18192/_falso/recebidos | head -c 400
curl -s http://localhost:18191/_falso/recebidos | head -c 600
```

**Esperado:**
- a resposta é a do proxy falso;
- o proxy falso recebeu o mesmo token, o consentimento e a rota;
- o ingestor falso do PCM recebeu um `chamada.capturada` com o `serverOrgId` do Banco Estável e o `documentHash` de Mariana, sem token, CPF nem corpo.

## 4. Consentimento desconhecido

```bash
curl -s -o /dev/null -w "%{http_code}\n" "http://localhost:8180/gateway/c-desconhecido/open-banking/accounts/v2/accounts"
```

**Esperado:** o código do proxy falso (200), nenhum evento novo nos ingestores e o descarte `contexto_incompleto` somado na métrica.

## 5. Atraso acrescentado (SC-001)

```bash
dotnet run --project tools/OpenFinance.Coletor.Ferramentas -- gateway carga --chamadas-por-segundo 500 --duracao 00:05:00
```

**Esperado:** a ferramenta imprime o p99 da chamada direto no proxy, o p99 pelo gateway e a diferença, que fica em até 10 ms.

## 6. Trocar o proxy falso pelo Simulator

Quando a sessão do Simulator terminar e ele aceitar `{prefixo}/{consentId}/{rota}`, troque `Coletor__Gateway__Proxy__Url` no compose para o endereço do Simulator e repita os passos 3 e 4.
