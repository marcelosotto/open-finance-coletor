# Quickstart: API do back-office

## Pré-requisitos

- O compose do Coletor de pé com o perfil `simulator` (`docker compose --profile simulator up -d --build`).
- O token local `token-de-servico-local`, que o compose passa em `Coletor__Operacao__Token`.

As chamadas abaixo rodam de um contêiner na rede `open-finance-coletor_default`, ou do computador em `http://localhost:8180`.

## 1. Autenticação e correlação

```bash
curl -i http://localhost:8180/api/v1/saude                          # 401, application/problem+json
curl -i http://localhost:8180/saude/pronto                          # 200, sem token
curl -i -H "Authorization: Bearer token-de-servico-local" http://localhost:8180/api/v1/alertas
# 200 com um X-Correlation-Id gerado
```

## 2. Configuração com versão

```bash
H='-H "Authorization: Bearer token-de-servico-local" -H "X-Usuario: helena" -H "X-Perfil: configuracao"'
curl -i $H http://localhost:8180/api/v1/configuracao/cota           # ETag "1", tetoDaColetaPct 20
curl -i $H -X PUT -H 'If-Match: "1"' -H 'X-Motivo: teto menor no fim do mês' -H 'X-Aprovador: otavio' \
     -H 'Content-Type: application/json' -d '{"tetoDaColetaPct":15,"paradaPeloTotalPct":70}' \
     http://localhost:8180/api/v1/configuracao/cota                 # 200, ETag "2"
# repetir com If-Match "1" → 412; sem If-Match → 428; tetoDaColetaPct 80 → 422
curl $H 'http://localhost:8180/api/v1/configuracao/historico?secao=cota'   # antes 20, depois 15, otavio
```

Esperado: em até 30 s, `coletor.coleta.sem_cota` sobe para os fluxos que passam de 15% da cota.

## 3. Transmissoras

```bash
curl -i $H -X POST -H 'X-Motivo: cadastro do banco de teste' -H 'Content-Type: application/json' \
     -d '{"organisationId":"<uuid do Banco Lento>","nome":"Banco Lento","ativa":true}' http://localhost:8180/api/v1/transmissoras   # 201, ETag "1"
curl -i $H -X PATCH -H 'If-Match: "1"' -H 'X-Motivo: banco instável' -H 'Content-Type: application/merge-patch+json' \
     -d '{"ativa":false}' http://localhost:8180/api/v1/transmissoras/<uuid>                                                       # 200, ETag "2"
```

Esperado: em até 30 s, nenhum fluxo do Banco Lento é coletado; a saúde mostra "Banco Lento" no lugar do UUID.

## 4. Consentimentos pelo pseudônimo

```bash
curl $H -X POST -H 'Content-Type: application/json' \
     -d '{"consentId":"urn:p:c0x0"}' http://localhost:8180/api/v1/consentimentos/consultas
```

Esperado: o consentimento com a transmissora, os recursos e os fluxos; nenhum log do serviço com o corpo.

## 5. Fluxos parados

```bash
curl $H 'http://localhost:8180/api/v1/fluxos?estado=bloqueado'
curl $H -X POST -H 'X-Motivo: consentimento conferido' -H 'Content-Type: application/json' \
     -d '{"fluxoIds":["<id>","nao-existe"]}' http://localhost:8180/api/v1/fluxos/reativacoes   # reativado, nao_encontrado
curl $H 'http://localhost:8180/api/v1/auditoria?fluxoId=<id>'
```

## 6. Swagger

Abrir `http://localhost:8180/swagger` com o token (o navegador pede o cabeçalho pela extensão ou pelo botão Authorize da interface): a interface mostra as rotas do `coletor-operacao.yaml`.

## Testes

```bash
bash tools/cobertura-no-docker.sh       # unidade, integração, aceitação e cobertura
```
