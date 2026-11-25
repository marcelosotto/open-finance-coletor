# Quickstart: Coleta e limites

**Spec**: [spec.md](spec.md) | **Plano**: [plan.md](plan.md)

Comandos em PowerShell, da raiz do repositório. No Windows com o Controle de Aplicativo ligado, rode os testes pelo `bash tools/cobertura-no-docker.sh`.

## 1. Testes

```powershell
dotnet test
```

**Esperado:** tudo verde. Os testes de integração usam o MongoDB, o Redis, o Redpanda e o ClickHouse do Testcontainers e o banco falso. Os cenários de `cota-e-limites.feature` e `paginacao.feature` rodam, sem `@spec-005`.

## 2. Ambiente local com o Simulator

Pré-requisito: o branch do proxy do fornecedor mesclado no repositório do Simulator.

```powershell
docker compose --profile coletor --profile simulator up -d --build --wait
```

**Esperado:** a coleta aponta para o proxy do Simulator, com o token fixo, e a base de transações fica ligada no ClickHouse.

## 3. Coleta de ponta a ponta

```powershell
docker compose logs coletor --since 5m | Select-String "Coleta."
```

**Esperado:**
- os consentimentos do Simulator entram pela conferência;
- o fluxo `recursos` roda e cria os fluxos de dados;
- os fluxos de dados são coletados;
- os ingestores falsos recebem `chamada.capturada` com a origem `coleta`, `resposta.capturada` e `paginacao.concluida`;
- a data coberta avança.

## 4. Cota e TPM

```powershell
docker compose exec redis redis-cli --scan --pattern "cota:*"
```

**Esperado:** uma chave por endpoint, objeto, cliente e mês, com `coleta` e `produtos`. Uma chamada de app pelo gateway soma em `produtos`.

## 5. Base de transações

```powershell
docker compose exec clickhouse clickhouse-client --user coletor --password coletor-local --query "SELECT familia, count() FROM coletor.transacoes GROUP BY familia"
```

**Esperado:** registros por família, com o `documentHash` e sem documento em claro.
