# Quickstart: Estado e agendamento

**Spec**: [spec.md](spec.md) | **Plano**: [plan.md](plan.md)

Roteiro para conferir a spec 004 de ponta a ponta. Os comandos estão em PowerShell, a partir da raiz do repositório.

## Pré-requisitos

- Docker em execução.
- .NET 10 SDK.
- Para os passos 4 a 7: o repositório do Simulator ao lado deste (`../open-finance-simulator`), com a rota `/admin/proxy/consentimentos` e o filtro `atualizadoDesde`, que estão no branch `claude/011-proxy-do-fornecedor` até serem mesclados. Outro caminho vai em `COLETOR_SIMULATOR_DIR`.

## 1. Testes

```powershell
dotnet test
```

**Esperado:** tudo verde. Os testes de integração sobem o MongoDB e o Redpanda pelo Testcontainers e usam a lista falsa. Os cenários de `agendamento-e-lease.feature` marcados `@spec-005` aparecem como pulados com o motivo, e os outros passam.

## 2. Cobertura do domínio

O CI roda o comando `cobertura conferir` da ferramenta sobre os relatórios do `dotnet test`, com o filtro de domínio, que já inclui `OpenFinance.Coletor.Dominio.*`.

**Esperado:** 100% no domínio e 80% no total.

## 3. Claim sem duplicar (SC-001)

```powershell
dotnet test tests/OpenFinance.Coletor.Testes.Integracao --filter "FullyQualifiedName~Coleta.AgendamentoTests"
```

**Esperado:** 3 agendadores contra o mesmo MongoDB e 10.000 fluxos vencidos, sem nenhum fluxo trabalhado por dois ao mesmo tempo. Os mesmos testes cobrem o lease (SC-002, com lease curto) e a transmissora lenta (SC-005, passo 8). No Windows com o Controle de Aplicativo ligado, rode os testes pelo `bash tools/cobertura-no-docker.sh`.

## 4. Ambiente local com o Simulator

```powershell
docker compose --profile coletor --profile simulator up -d --build --wait
```

**Esperado:** todos os serviços `healthy`, com o tópico `consentimentos` criado no Redpanda.

## 5. Eventos e base

```powershell
dotnet run --project tools/OpenFinance.Coletor.Ferramentas -- consentimentos exemplo --saida "$env:TEMP\eventos.json"
dotnet run --project tools/OpenFinance.Coletor.Ferramentas -- consentimentos publicar --arquivo "$env:TEMP\eventos.json" --pular 2
docker compose exec mongodb mongosh coletor --quiet --eval "db.consentimentos.find({}, {documentHash: 1, estado: 1}).toArray()"
```

**Esperado:** os consentimentos dos eventos publicados aparecem, cada um com `documentHash` e nenhum documento em claro. O evento pulado está ausente.

## 6. Conferência

Reinicie o Coletor com a base cheia e a última conferência com mais de 1 hora, ou mude `Coletor__Consentimentos__Conferencia__Intervalo` para `00:01:00`.

**Esperado:**
- um documento novo em `conferencias`, com `tipo: mudancas` e `resultado: ok`;
- os consentimentos do Simulator que faltavam na base, gravados;
- um consentimento revogado no Simulator, com os fluxos `bloqueado`.

## 7. Gateway com a base real

```powershell
Invoke-WebRequest "http://localhost:8180/gateway/<consentId do Simulator>/open-banking/accounts/v2/accounts"
```

**Esperado:** o `chamada.capturada` no ingestor falso do PCM traz o `serverOrgId` e o `documentHash` da base.

## 8. Transmissora lenta (SC-005)

```powershell
dotnet test tests/OpenFinance.Coletor.Testes.Integracao --filter "FullyQualifiedName~Uma_transmissora_lenta_nao_segura_as_outras"
```

**Esperado:** com 10 s por fluxo no Banco Lento, os fluxos do Banco Estável são pegos em até 10 s depois do vencimento.

## 9. Carga da lista inteira (SC-004)

```powershell
$env:COLETOR_CARGA = "1"; dotnet test tests/OpenFinance.Coletor.Testes.Integracao --filter "Category=carga"
```

**Esperado:** a lista com 600.000 consentimentos é lida em até 30 minutos, a do que mudou com 10.000 em até 1 minuto, e ligar um fluxo para 600.000 consentimentos leva até 10 minutos. Sem `COLETOR_CARGA=1`, os testes aparecem como ignorados, com o motivo: no CI eles não rodam.
