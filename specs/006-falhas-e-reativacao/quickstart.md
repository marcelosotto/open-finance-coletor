# Quickstart: Falhas e reativação

**Spec**: [spec.md](spec.md) | **Plano**: [plan.md](plan.md)

No Windows com o Controle de Aplicativo ligado, rode os testes pelo `bash tools/cobertura-no-docker.sh`.

## 1. Testes

```powershell
dotnet test
```

**Esperado:** tudo verde, com `falhas-e-quarentena.feature` rodando no projeto de aceitação.

## 2. Ambiente local

```powershell
docker compose --profile coletor --profile simulator up -d --build --wait
```

**Esperado:** na subida, a coleção `configuracao` ganha a seção `fluxos` na versão 1.

```powershell
dotnet run --project tools/OpenFinance.Coletor.Ferramentas -- fluxos configuracao --mongo "mongodb://localhost:27017/?replicaSet=rs0&directConnection=true"
```

## 3. Quarentena e reativação

1. Ligue no Simulator uma regra de status 500 para o Banco Instável (`/admin/cenarios`).
2. Espere as cinco coletas, ou adiante o `proximoVencimento` dos fluxos no MongoDB.
3. Liste os fluxos parados:

   ```powershell
   dotnet run --project tools/OpenFinance.Coletor.Ferramentas -- fluxos listar --estado em_quarentena
   ```

4. Tire a regra e reative:

   ```powershell
   dotnet run --project tools/OpenFinance.Coletor.Ferramentas -- fluxos reativar --estado em_quarentena --usuario otavio --motivo "janela fora do ar encerrada"
   ```

**Esperado:** uma linha `reativado` por fluxo, os fluxos ativos com 0 falhas, e um documento na `auditoria` por fluxo.

## 4. Mudança de configuração

```powershell
dotnet run --project tools/OpenFinance.Coletor.Ferramentas -- fluxos configurar --arquivo config.json --versao 1 --usuario rafael --motivo "desliga a v2 das faturas"
```

**Esperado:** a versão 2 gravada, um registro no `historico` com antes e depois, e a coleta sem a versão desligada em até 30 s. Repetir com `--versao 1` é recusado.
