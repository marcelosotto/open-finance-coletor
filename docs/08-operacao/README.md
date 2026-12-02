# Operação e saúde do Coletor

A operação fica no menu **Coletor** do back-office da plataforma, dentro do portal interno da instituição. As telas falam com o BFF do back-office, e o BFF chama a [API de operação](../01-requisitos/api-de-operacao.md) do Coletor.

Relacionados: [regras de saúde](../01-requisitos/regras-de-negocio.md#saúde-e-operação) · [UC08](../01-requisitos/casos-de-uso/README.md#uc08) · [UC10](../01-requisitos/casos-de-uso/README.md#uc10) · [saude-do-coletor.feature](../01-requisitos/gherkin/saude-do-coletor.feature)

## Painel de saúde
- **Semáforo** com o motivo em destaque, que nomeia o pior caso, por exemplo "Banco Lento com 2h de atraso (e mais 1 banco)" ([RN82](../01-requisitos/regras-de-negocio.md#rn82)).
- **Tabela por transmissora:** vencidos, atraso, coletas na última hora, 429, 423 e 529, taxa de erro, quarentena e bloqueados ([RN81](../01-requisitos/regras-de-negocio.md#rn81)). A linha tem a cor do semáforo.
- **Captura:** chamadas por segundo pelo gateway, atraso acrescentado (p99), respostas do proxy por status, URLs fora do catálogo, consentimentos desconhecidos e descartes por motivo.
- **Envio:** ritmo de aceite e recusas por ingestor. No buffer durável da coleta: tamanho, idade do evento mais antigo e descartes por motivo.
- **Base de transações:** registros gravados por hora e falhas de gravação.
- **Instâncias:** ativas e paradas, com a hora do último ciclo ([RN80](../01-requisitos/regras-de-negocio.md#rn80)).
- **Gráficos de 24 h:** fila e ritmo, com filtro por transmissora ([RN83](../01-requisitos/regras-de-negocio.md#rn83)).
- Atualiza a cada 30 s e mostra a hora da última atualização.

## Fluxos com atenção
Abas **Em quarentena** e **Bloqueados**, com filtros por transmissora e família e paginação. "Reativar" por linha ou em lote, sempre com diálogo de motivo obrigatório ([RN55](../01-requisitos/regras-de-negocio.md#rn55)).

## Alertas
A severidade vira um dos três níveis da plataforma ([RN89](../01-requisitos/regras-de-negocio.md#rn89)). Os alertas saem em `GET /api/v1/alertas`, e os destinos de cada nível ficam na seção `destinos-de-alerta`.

| Alerta | Quando | Severidade | Nível |
|---|---|---|---|
| Nenhuma instância ativa | Sem sinal de vida por mais de 2 minutos | Crítica | `vermelho` |
| Descarte | Qualquer descarte em 5 minutos ([RN66](../01-requisitos/regras-de-negocio.md#rn66)) | Crítica | `vermelho` |
| Atraso de envio | Evento mais antigo do buffer da coleta com mais de 60 s ([RNF03](../01-requisitos/requisitos.md#rnf03)); o p99 segue na métrica `coletor.envio.atraso` | Alta | `amarelo` |
| Envio desistido | Prazo de envio de 15 minutos esgotado, com descarte `envio_falhou` ([RN63](../01-requisitos/regras-de-negocio.md#rn63), [RN64a](../01-requisitos/regras-de-negocio.md#rn64a)) | Crítica | `vermelho` |
| Ingestor recusando | Recusa por validação em qualquer lote ([RN63](../01-requisitos/regras-de-negocio.md#rn63)) | Alta | `amarelo` |
| Atraso da coleta | Vencido mais antigo acima de 60 minutos | Alta | `amarelo` |
| 422 de parâmetro | Qualquer ocorrência ([RN54](../01-requisitos/regras-de-negocio.md#rn54)) | Média | `informativo` |
| Quarentena em massa | Mais de 1% dos fluxos de uma transmissora numa hora | Média | `informativo` |

## Configuração
| Opção | Padrão | Regra |
|---|---|---|
| Lease | 2 min, renovado a cada 40 s | [RN20](../01-requisitos/regras-de-negocio.md#rn20) |
| Teto por claim | 1.000 fluxos por transmissora | [RN22](../01-requisitos/regras-de-negocio.md#rn22) |
| Fração do TPM | 0,9 | [RN32](../01-requisitos/regras-de-negocio.md#rn32) |
| Teto da coleta na cota | 20% da cota mensal | [RN34](../01-requisitos/regras-de-negocio.md#rn34) |
| Parada pelo total | 70% da cota mensal, somando a coleta e os produtos | [RN34](../01-requisitos/regras-de-negocio.md#rn34), [RN35](../01-requisitos/regras-de-negocio.md#rn35) |
| Filtro do MQD | `GET`, 2XX, corpo não vazio, endpoint conhecido | [RN74](../01-requisitos/regras-de-negocio.md#rn74) |
| Famílias da coleta | Todas as da API de Recursos: transações (Contas, Cartão e investimentos), faturas, pagamentos dos contratos de crédito e eventos de câmbio | [RN12](../01-requisitos/regras-de-negocio.md#rn12) |
| Timeout | 15 s, registrado como 408 | [RN39](../01-requisitos/regras-de-negocio.md#rn39) |
| Teto de paginação | 50 min | [RN42](../01-requisitos/regras-de-negocio.md#rn42) |
| Repetições por página | 3 | [RN44](../01-requisitos/regras-de-negocio.md#rn44) |
| Backoff | 5 min, 30 min, 2 h, 6 h, 24 h, ±20% | [RN50](../01-requisitos/regras-de-negocio.md#rn50) |
| Falhas até a quarentena | 5 | [RN51](../01-requisitos/regras-de-negocio.md#rn51) |
| Semáforo | vermelho 60 min; amarelo 15 min ou 5% de erro | [RN82](../01-requisitos/regras-de-negocio.md#rn82) |
| Destinos de alerta | Por nível, só referências a canais | [RN89](../01-requisitos/regras-de-negocio.md#rn89) |

Cada opção pertence a uma seção de `/api/v1/configuracao/{secao}` (`cota`, `filtro-mqd`, `familias`, `semaforo`, `coleta`, `destinos-de-alerta`). Toda mudança passa por `If-Match` e fica no histórico ([RN87](../01-requisitos/regras-de-negocio.md#rn87)).

## Métricas e alertas do envio
O envio (spec 002) publica o medidor `OpenFinance.Coletor.Envio`, exportado pelo OpenTelemetry do processo:

| Métrica | Tipo | Dimensões |
|---|---|---|
| `coletor.envio.aceitos` | contador | `destino`, `event_type` |
| `coletor.envio.descartes` | contador | `destino`, `motivo` (`fila_cheia`, `buffer_cheio`, `recusado_ingestor`, `lote_invalido`, `evento_grande_demais`, `envio_falhou`, `contexto_incompleto`) |
| `coletor.envio.tentativas` | contador | `destino`, `resultado` (status HTTP ou `rede`) |
| `coletor.envio.atraso` | histograma, em segundos, do `producedAt` ao aceite | `destino` |
| `coletor.envio.buffer` | medidor, eventos no buffer | `destino` |

Até a spec 007, os alertas são logs com nome próprio: `Envio.Descarte` (erro), `Envio.Desistencia` e `Envio.CredencialRecusada` (críticos) e `Envio.RespostaNaoEsperada` (erro). O descarte por fila cheia sai no primeiro e, depois, no máximo a cada 10 s, com a soma do período.

## Métricas e alertas do gateway
O gateway (spec 003) publica o medidor `OpenFinance.Coletor.Gateway`:

| Métrica | Tipo | Dimensões |
|---|---|---|
| `coletor.gateway.chamadas` | contador | `resultado` (status do proxy, `timeout` ou `rede`) |
| `coletor.gateway.descartes` | contador | `motivo` (`fila_cheia`, `contexto_incompleto`) |
| `coletor.gateway.falhas_na_medicao` | contador | `etapa` (`registro` ou `processamento`) |
| `coletor.gateway.fila` | medidor, registros esperando o processamento | — |

Os descartes do gateway também somam em `coletor.envio.descartes`, no destino `ValidadorPcm`. Os logs com nome próprio são `Gateway.FalhaNaMedicao` (erro: a medição de uma chamada falhou e a resposta ao sistema não mudou), `Envio.Descarte` (erro, com o motivo `fila_cheia` ou `contexto_incompleto`), `Pseudonimo.VersoesTrocadas` (informação) e `Pseudonimo.VersoesRecusadas` (erro: a configuração nova da chave foi recusada e a anterior continua valendo). Nenhum log leva cabeçalho, URL com query, corpo nem documento.

O filtro do MQD fica na seção `Coletor:FiltroMqd` e muda sem reiniciar. A versão em uso aparece em `/saude/pronto`, na dependência `Filtro do MQD: {versão}`.

## Métricas e alertas da base de consentimentos
O papel `coleta` (spec 004) publica o medidor `OpenFinance.Coletor.Coleta`:

| Métrica | Tipo | Dimensões |
|---|---|---|
| `coletor.consentimentos.versoes` | contador, versões de consentimento lidas | `resultado` (`gravado`, `sem_mudanca`, `evento_invalido`), `origem` (`evento` ou `lista`) |
| `coletor.consentimentos.conferencia.duracao` | histograma, em segundos, de cada rodada | `tipo` (`mudancas` ou `inteira`) |
| `coletor.consentimentos.conferencia.falhas` | contador, rodadas que falharam | `tipo` |
| `coletor.consentimentos.ausentes` | contador, ativos ausentes da lista inteira | — |
| `coletor.consentimentos.consumo.falhas` | contador, falhas do Kafka ou da gravação de um evento | — |

Os logs com nome próprio são:
- `Consentimentos.EventoInvalido` (aviso): uma versão fora do contrato foi descartada, com o `consentId` e o campo;
- `Consentimentos.FonteFalhou`, `Consentimentos.GravacaoFalhou` e `Consentimentos.ErroDoBroker` (erro): o consumo tenta de novo sozinho;
- `Conferencia.Falhou` (erro): a lista falhou no meio, nada foi bloqueado por ausência, e a rodada seguinte repete o intervalo;
- `Conferencia.Ausente` e `Conferencia.Ausentes` (aviso): consentimentos ativos que sumiram da lista inteira. Os fluxos seguem, e alguém confere na fonte. Até 100 `consentId` vão para o log; o total vai na métrica.

Nenhum log leva o documento, a conta nem o objeto do consentimento.

O mesmo medidor traz as métricas dos fluxos e do agendador:

| Métrica | Tipo | Dimensões |
|---|---|---|
| `coletor.consentimentos.por_estado` | medidor, consentimentos na base, contados a cada 60 s | `estado` |
| `coletor.fluxos.vencidos` | medidor, fluxos na fila e vencidos, contados a cada 60 s | `transmissora` |
| `coletor.fluxos.pegos` | contador, fluxos pegos por claim | `transmissora` |
| `coletor.leases.renovados` | contador | — |
| `coletor.leases.perdidos` | contador, posses perdidas no meio da execução | — |
| `coletor.fluxos.gravacoes_recusadas` | contador, gravações recusadas pelo número do lease ([RN21](../01-requisitos/regras-de-negocio.md#rn21)) | `transmissora` |
| `coletor.fluxos.falhas_na_execucao` | contador | `transmissora` |

Os logs com nome próprio do agendador e dos fluxos são:
- `Agendamento.GravacaoRecusada` e `Agendamento.LeasePerdido` (aviso): uma instância perdeu a posse de um fluxo; outra o pegou;
- `Agendamento.ExecucaoFalhou` e `Agendamento.CicloFalhou` (erro): o lease vence e o fluxo volta à fila;
- `Agendamento.SemExecucao` (aviso): o processo subiu sem a execução de fluxo, que é da spec 005, e o agendador não roda;
- `Fluxos.Ligado` e `Fluxos.ConfiguracaoAplicada` (informação), `Fluxos.ConfiguracaoRecusada` e `Fluxos.ReconciliacaoFalhou` (erro), `Fluxos.LeituraDaConfiguracaoFalhou` (aviso): a configuração de fluxos vive no MongoDB, na seção `fluxos` da coleção `configuracao`, com versão e histórico (spec 006). `Coletor:Fluxos` é só o valor inicial, gravado como versão 1 na primeira subida. Cada instância relê a seção a cada `Coletor:Fluxos:Releitura` (30 s); uma versão inválida é recusada e a anterior continua;
- `Pseudonimo.ListaInteiraPedida` (informação): a base tem pseudônimos de outra versão da chave, e a lista inteira foi pedida para regravá-los.

A coleta ativa (spec 005) soma ao mesmo medidor:

| Métrica | Tipo | Dimensões |
|---|---|---|
| `coletor.coleta.coletas` | contador, coletas terminadas | `desfecho` (`sucesso`, `sem_cota`, `limite_mensal`, `aguardando_retry`, `falha_transitoria`, `timeout`, `paginacao_recusada`, `parametro_invalido`, `recurso_indisponivel_temporario`, `recurso_indisponivel`, `nao_autorizado`, `falha_no_envio`), `familia`, `transmissora` |
| `coletor.coleta.requisicoes` | contador, requisições ao proxy | `resultado` (status, `timeout` ou `rede`), `transmissora` |
| `coletor.coleta.esperas_de_ficha` | contador, esperas pelo minuto seguinte por falta de ficha de TPM | — |
| `coletor.coleta.reservas` | contador, reservas de cota | `resultado` (`aceita`, `teto`) |
| `coletor.coleta.base_de_transacoes` | contador, páginas na base de transações | `resultado` (`gravada`, `falha`) |

As falhas e a reativação (spec 006) somam ao mesmo medidor:

| Métrica | Tipo | Dimensões |
|---|---|---|
| `coletor.coleta.quarentenas` | contador, fluxos que entraram em quarentena na quinta falha seguida ([RN51](../01-requisitos/regras-de-negocio.md#rn51)) | `transmissora` |
| `coletor.coleta.bloqueios` | contador, fluxos bloqueados pela coleta | `motivo` (`nao_autorizado`, `recurso_indisponivel`) |
| `coletor.coleta.parametros_invalidos` | contador, 422 de parâmetro: defeito do Coletor ou do catálogo ([RN54](../01-requisitos/regras-de-negocio.md#rn54)) | `endpoint`, `codigo` |
| `coletor.coleta.token_recusado` | contador, coletas em que o proxy recusou o token duas vezes | — |
| `coletor.fluxos.reativacoes` | contador, fluxos na reativação | `resultado` (`reativado`, `nao_reativavel`, `consentimento_revogado`, `consentimento_nao_autorizado`, `sem_resposta`, `pedido_recusado`) |
| `coletor.fluxos.configuracoes` | contador, mudanças da configuração de fluxos | `resultado` (`gravada`, `recusada`, `versao_antiga`) |

Cada fluxo guarda `falhasSeguidas`, `ultimoCodigoDeErro` e o `motivo` do bloqueio ou da quarentena. A reativação grava na coleção `auditoria`, e a mudança de configuração, na `historico`, com usuário, data, motivo, antes, depois e `correlationId`. Os logs são `Fluxos.EmQuarentena` e `Fluxos.Bloqueado` (aviso), `Coleta.TokenRecusado` e `Coleta.ParametroRecusado` (erro) e `Fluxos.Reativado` (informação).

Até a API do back-office (spec 008), a operação usa a ferramenta, com a mesma configuração do Coletor (`Coletor__Mongo__Conexao`, `Coletor__Coleta__Proxy__*`, `Coletor__Redis__Conexao`) ou por opção:

```powershell
dotnet run --project tools/OpenFinance.Coletor.Ferramentas -- fluxos listar --estado em_quarentena
dotnet run --project tools/OpenFinance.Coletor.Ferramentas -- fluxos reativar --transmissora <id> --estado em_quarentena --usuario otavio --motivo "janela fora do ar encerrada"
dotnet run --project tools/OpenFinance.Coletor.Ferramentas -- fluxos configuracao
dotnet run --project tools/OpenFinance.Coletor.Ferramentas -- fluxos configurar --arquivo config.json --versao 3 --usuario rafael --motivo "desliga a v2 das faturas"
```

Sem `--proxy`, os fluxos bloqueados não são reativados, porque o consentimento não pode ser conferido na transmissora ([RN55](../01-requisitos/regras-de-negocio.md#rn55)).

O gateway conta o consumo dos produtos na cota da instituição e, numa falha, soma em `coletor.gateway.falhas_na_medicao{etapa="cota"}`. Os logs com nome próprio são `Coleta.SemSucesso` (informação, com o fluxo e o desfecho) e `Coleta.BaseDeTransacoesFalhou` (erro). Nenhum log leva o token do proxy.

Alertas sugeridos até a spec 007: qualquer `coletor.consentimentos.conferencia.falhas` em duas rodadas seguidas; `coletor.consentimentos.ausentes` acima de zero; `coletor.consentimentos.versoes` com `evento_invalido`; `coletor.fluxos.gravacoes_recusadas` crescendo; `coletor.fluxos.vencidos` de uma transmissora parado em alta; `coletor.coleta.coletas` com `falha_no_envio`; `coletor.coleta.esperas_de_ficha` crescendo sem parar; qualquer `coletor.coleta.parametros_invalidos` (defeito nosso, alerta o time na hora); qualquer `coletor.coleta.token_recusado` (credencial do proxy); `coletor.coleta.quarentenas` de uma transmissora acima do normal; `coletor.coleta.bloqueios` com `nao_autorizado` em muitos fluxos de uma transmissora.

## Saúde do Coletor (spec 007)
O lado do Coletor no [UC10](../01-requisitos/casos-de-uso/README.md#uc10): o que ele grava e calcula. As telas ficam no back-office, que lê pela API de operação (`GET /api/v1/saude`, `/saude/series` e `/alertas`, abaixo), com o mesmo cálculo.

- **Sinal de vida:** toda instância, em qualquer papel, grava `instancias` a cada 30 s, com os papéis e a hora do último ciclo do agendador. No desligamento normal, grava `paradaEm`. Ativa é sinal há até 2 minutos e sem parada ([RN80](../01-requisitos/regras-de-negocio.md#rn80)).
- **Contagens por minuto:** cada processo ouve os próprios contadores (tabelas acima) e soma, a cada 5 s, no hash `saude:{minuto}` do Redis, que expira em 2 h. Por isso `coletor.coleta.coletas` e `coletor.coleta.requisicoes` ganharam a dimensão `transmissora`, e o laço soma `coletor.agendamento.ciclos`. Com o Redis fora, as somas esperam na memória e as colunas da última hora saem zeradas; a coleta não para.
- **Taxa de erro:** coletas da última hora com desfecho que conta falha no [UC07](../01-requisitos/casos-de-uso/README.md#uc07) (`falha_transitoria`, `timeout`, `paginacao_recusada`, `parametro_invalido`) divididas pelas coletas terminadas.
- **Semáforo:** vermelho sem instância de `coleta` ativa, com atraso acima de 60 min ou com descarte na última hora; amarelo com atraso acima de 15 min ou taxa acima de 5%. Atraso é a idade do vencido mais antigo na fila. O nome da transmissora vem da coleção `transmissoras`; sem cadastro, sai o `organisationId`.
- **Foto do minuto e alertas:** no papel `coleta`, 10 s depois de cada virada, a instância que inserir a trava `saude:{minuto}` em `travas` grava a foto em `fotos_de_saude` (30 dias) e confere os alertas da tabela acima. Tipos: `nenhuma_instancia_ativa`, `descarte`, `envio_desistido`, `atraso_de_envio`, `ingestor_recusando`, `atraso_da_coleta`, `parametro_invalido` e `quarentena_em_massa`. Um índice único garante um só alerta aberto por tipo e transmissora; ele passa a `resolvido` quando a condição some e sai depois de 90 dias. Mandar o alerta ao canal de cada nível é da plataforma de alertas.

| Opção | Padrão |
|---|---|
| `Coletor:Saude:Semaforo:AtrasoVermelho` / `AtrasoAmarelo` / `TaxaDeErroAmarela` | `01:00:00` / `00:15:00` / `0.05` |
| `Coletor:Saude:Alertas:AtrasoDaColeta` / `AtrasoDeEnvio` / `QuarentenaEmMassa` / `Janela` | `01:00:00` / `00:01:00` / `0.01` / `00:05:00` |
| `Coletor:Saude:Despejo` | `00:00:05` |

O amarelo maior ou igual ao vermelho impede a subida. As métricas novas são `coletor.saude.alertas` (`tipo`, `nivel`, `acao`) e `coletor.saude.fotos`. Os logs com nome próprio são `Saude.AlertaAberto` (aviso), `Saude.AlertaResolvido` (informação), `Saude.FotoFalhou` (erro), `Saude.ContagemAdiada` e `Saude.SinalFalhou` (aviso). Nenhum registro da saúde leva documento, conta, pseudônimo ou token.

A ferramenta também mostra a saúde, com `Coletor__Mongo__Conexao` e `Coletor__Redis__Conexao` ou por opção:

```powershell
dotnet run --project tools/OpenFinance.Coletor.Ferramentas -- saude
dotnet run --project tools/OpenFinance.Coletor.Ferramentas -- saude series --de 2026-11-25T08:00:00Z --ate 2026-11-25T09:00:00Z --transmissora <id>
dotnet run --project tools/OpenFinance.Coletor.Ferramentas -- saude alertas --estado aberto --nivel vermelho
```

## API de operação (spec 008)
A API do [UC16](../01-requisitos/casos-de-uso/README.md#uc16) e do [UC17](../01-requisitos/casos-de-uso/README.md#uc17), para o BFF do back-office. O contrato é o [OpenAPI](../../openapi/coletor-operacao.yaml), servido em `/swagger/coletor-operacao.yaml`, com a Swagger UI em `/swagger`.

- **Onde roda:** nas instâncias com o papel `operacao`, no prefixo `/api/v1`. Listado em `Coletor:Papeis`, o papel exige `Coletor:Operacao:Token`; com a lista vazia, a API só sobe com o token configurado. No compose, na porta 8180, com o token `token-de-servico-local`.
- **Autenticação:** `Authorization: Bearer` com o token em `/api/v1` e `/swagger`; sem ele, 401 em problem+json. `/saude/vivo` e `/saude/pronto` continuam sem autenticação. A troca por mTLS é do time de infra ([Q15](../07-gerenciamento/perguntas.md#q15)).
- **Seções da configuração:** `fluxos`, `cota`, `filtro-mqd`, `semaforo`, `coleta` e `destinos-de-alerta`, no MongoDB com versão e histórico. Toda instância relê a cada `Coletor:Operacao:Releitura` (30 s) e aplica sem reiniciar:
  - a coleta usa os tetos da cota, a fração do TPM, o timeout, o teto por rodada e o lease;
  - o gateway usa o filtro do MQD; até a primeira leitura da seção `filtro-mqd`, usa `Coletor:FiltroMqd`;
  - a saúde usa os limites do semáforo.

  Uma seção inválida gravada por fora é recusada com log, e o valor anterior continua.
- **Transmissoras:** `ativa` falso tira os fluxos da transmissora do claim em até 30 s; a coleta em curso termina.
- **Canais de alerta:** `Coletor:Operacao:CanaisDeAlerta` lista as referências aceitas em `destinos-de-alerta`.
- **Reativação:** a da spec 006. Numa instância sem o proxy da coleta, os bloqueados voltam `sem_resposta`.

| Opção | Padrão |
|---|---|
| `Coletor:Operacao:Token` | — (obrigatório no papel `operacao`) |
| `Coletor:Operacao:CanaisDeAlerta` | `[]` |
| `Coletor:Operacao:Releitura` | `00:00:30` |

Os logs com nome próprio são `Configuracao.SecaoAplicada` (informação), `Configuracao.SecaoRecusada` (erro), `Configuracao.LeituraFalhou` e `Operacao.TokenRecusado` (aviso). O corpo da consulta de consentimentos nunca vai para log nem trace ([RN88](../01-requisitos/regras-de-negocio.md#rn88)), e o token nunca é logado.

```powershell
curl.exe -H "Authorization: Bearer token-de-servico-local" -H "X-Usuario: helena" -H "X-Perfil: configuracao" http://localhost:8180/api/v1/configuracao/cota
```

## Saúde do processo e portão de merge
- `/saude/vivo` responde 200 enquanto o processo está de pé. `/saude/pronto` responde 200 só com o MongoDB, o Redis, o catálogo e os dois destinos do envio prontos (um destino fica fora sem URL configurada ou pausado por 401); senão, 503 em `application/problem+json`, com o estado de cada dependência ([RN85](../01-requisitos/regras-de-negocio.md#rn85)). As duas rotas ficam sem autenticação, para a orquestração.
- O branch `main` exige o job "Portões de qualidade" de `.github/workflows/ci.yml` antes do merge: formatação, análise estática, hashes das specs, catálogo gerado, testes com os cenários Gherkin, cobertura de 100% no domínio e 80% no total, e a imagem ([RNF10](../01-requisitos/requisitos.md#rnf10)). Quem configura a proteção é o dono do repositório.
