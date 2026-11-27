# Quickstart: Fluxos e resumo por transmissora

## Testes

```bash
dotnet test tests/OpenFinance.Coletor.Testes.Unidade --filter "FullyQualifiedName~ResumoDosFluxos"
dotnet test tests/OpenFinance.Coletor.Testes.Integracao --filter "FullyQualifiedName~FluxosTests"
dotnet test tests/OpenFinance.Coletor.Testes.Aceitacao --filter "FullyQualifiedName~ApiDeOperacao"
bash tools/cobertura-no-docker.sh   # todos os portões, como no CI
```

## Na mão, com o compose

```bash
docker compose up -d
TOKEN=token-de-teste-local   # o da configuração local do serviço
curl -s -H "Authorization: Bearer $TOKEN" "http://localhost:8180/api/v1/fluxos?limite=5"
curl -s -H "Authorization: Bearer $TOKEN" "http://localhost:8180/api/v1/fluxos?estado=ativo&limite=5"
curl -s -H "Authorization: Bearer $TOKEN" "http://localhost:8180/api/v1/fluxos/resumo"
```

Esperado:
- a primeira lista traz fluxos de vários estados, cada um com `motivo`;
- a segunda só `ativo`;
- o resumo traz uma linha por banco do Simulator, com os números somando os `totais`;
- `estado=parado` responde 422.
