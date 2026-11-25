# Research: Falhas e reativação

**Spec**: [spec.md](spec.md) | **Plano**: [plan.md](plan.md)

## R1. Onde a política de desfecho roda

- **Decision:** a política é uma função pura do domínio (`PoliticaDeDesfecho.Aplicar`), chamada pela gravação do resultado no laço da transmissora, logo antes do `GravarResultadoAsync`. Ela recebe o desfecho, a contagem anterior (lida no claim e guardada no `FluxoPego`), o vencimento que a execução já calculou (o `Retry-After`, o mês seguinte) e um número sorteado entre -1 e 1, e devolve a contagem nova, o próximo vencimento, o estado novo e o motivo.
- **Rationale:** a execução da spec 005 continua só dizendo o que aconteceu; quem decide o que fazer com o fluxo é a política, testável a 100% sem relógio nem sorteio reais. A contagem anterior vem do claim, então não precisa de leitura extra.
- **Alternatives considered:** calcular na execução (mistura coleta e agenda e espalha a regra); calcular no MongoDB com pipeline (a regra sairia do domínio).

## R2. A gravação do estado com a cerca

- **Decision:** o `GravarResultadoAsync` continua uma só atualização com a cerca do lease (`leaseDono` + `leaseNumero`). O estado novo entra num update por pipeline: `bloqueado` sobrescreve `ativo` e `desligado`; `em_quarentena` só troca `ativo`. O motivo vai no campo `motivo`, que a spec 004 já usa para o bloqueio por consentimento.
- **Rationale:** a cerca garante que quem perdeu o lease não muda nada (FR-001); a regra "`bloqueado` vence `desligado`" da spec 004 continua valendo, e um fluxo desligado durante a coleta não vira quarentena.
- **Alternatives considered:** duas gravações (a segunda já não teria a cerca, porque a primeira limpa o lease).

## R3. O sorteio da variação

- **Decision:** um `Random` registrado no contêiner (`Random.Shared` em produção); os testes passam um `Random` com semente. A variação é `espera × (1 + 0,2 × s)`, com `s` em [-1, 1].
- **Rationale:** simples e reprodutível; o domínio recebe o número já sorteado.

## R4. O 401 do proxy e o 401 do banco

- **Decision:** um 401 cujo corpo tem `errors[]` (o envelope de erro do Open Finance) é do banco → `nao_autorizado`, bloqueio, sem renovar o token. Qualquer outro 401 é do proxy → renova o token uma vez e repete; na segunda recusa, `falha_transitoria` com o código `token_do_proxy_recusado` e alerta.
- **Rationale:** o contrato do proxy do Simulator responde as recusas dele em `application/problem+json`, e o banco responde no envelope oficial ([F06](../../docs/00-visao-geral/referencias.md#f06)). O fornecedor real ainda precisa confirmar ([Q18](../../docs/07-gerenciamento/perguntas.md#q18)); até lá, a pior troca é bloquear um fluxo por um 401 do proxy com envelope, que a reativação resolve.
- **Alternatives considered:** bloquear em qualquer 401 depois da renovação (um proxy com o token errado bloquearia todos os fluxos).

## R5. Os códigos de erro do corpo

- **Decision:** um leitor do domínio (`CodigosDeErro.Ler`) pega os `errors[].code` do corpo em JSON, sem falhar com corpo vazio ou fora do formato. O 403 olha os três códigos da RN53; o 422 olha `PARAMETRO_INVALIDO` e `PARAMETRO_NAO_INFORMADO`, além do `PAGINATION_KEY` que a spec 005 já trata.
- **Rationale:** os códigos são os oficiais ([F07](../../docs/00-visao-geral/referencias.md#f07), [F12](../../docs/00-visao-geral/referencias.md#f12)).

## R6. A configuração de fluxos no MongoDB

- **Decision:**
  - a coleção `configuracao` guarda a seção `fluxos` num documento `{ _id: "fluxos", versao, valor, atualizadoEm }`; o `valor` é a configuração do domínio (fluxos ligados, periodicidade de `recursos` e versões desligadas);
  - a gravação é condicional à versão lida (`versao` igual), e o histórico vai para a coleção `historico` logo depois, com o mesmo `correlationId`; se a gravação do histórico falhar, a mudança é desfeita pela versão;
  - as versões desligadas saem de `Coletor:Coleta:VersoesDesligadas` e entram na configuração de fluxos; a seção `Coletor:Fluxos` (com `VersoesDesligadas`) vira o valor inicial;
  - cada instância lê a seção a cada `Coletor:Fluxos:Releitura` (padrão 30 s); uma versão inválida é recusada com log, e a anterior continua.
- **Rationale:** o [modelo de dados](../../docs/04-dados/modelo-de-dados.md) já tem `configuracao` e `historico`, com versão por seção para o `ETag` da spec 008. A releitura por tempo cumpre a RNF12 sem depender de change streams.
- **Alternatives considered:** transação multi-documento (o MongoDB local roda em réplica de um nó, mas a transação só complica para um documento e um histórico); change streams (mais rápidos, mas exigem réplica e reconexão).

## R7. A conferência do consentimento na reativação

- **Decision:** `GET /open-banking/consents/{versão}/consents/{consentId}` pelo proxy, com o token do proxy e a ficha de TPM do endpoint, sem cota (o catálogo não dá limite mensal a esse endpoint). Lê `data.status`. Sem resposta, com erro ou status diferente de `AUTHORISED`, recusa.
- **Rationale:** [RN55](../../docs/01-requisitos/regras-de-negocio.md#rn55); o mesmo caminho da coleta, então o Simulator e o banco falso já atendem.
- **Limite desta spec:** a conferência não gera `chamada.capturada`. É uma chamada da operação, rara, feita antes da reativação; a captura dela entra com a API do back-office (spec 008), que é por onde a reativação passa a vir.

## R8. A ferramenta de operação

- **Decision:** os comandos `fluxos listar`, `fluxos reativar`, `fluxos configuracao` e `fluxos configurar` entram na ferramenta, que passa a referenciar a `Infra`. Eles montam só os serviços necessários com a mesma configuração do Coletor (`Coletor__Mongo__Conexao`, `Coletor__Coleta__Proxy__*`), por variável de ambiente ou opção.
- **Rationale:** o UC08 e o UC12 aprovados põem a operação na ferramenta até a API da spec 008, que usa os mesmos serviços.

## R9. O alerta

- **Decision:** métricas novas no medidor da coleta (`coletor.coleta.quarentenas`, `coletor.coleta.bloqueios{motivo}`, `coletor.coleta.parametros_invalidos{endpoint,codigo}`, `coletor.coleta.token_recusado`, `coletor.fluxos.reativacoes{resultado}`, `coletor.fluxos.configuracoes{resultado}`), com as regras de alerta em `docs/08-operacao/README.md`, e logs com nome próprio.
- **Rationale:** igual às specs 003 e 005; a coleção `alertas` é da spec 007.
