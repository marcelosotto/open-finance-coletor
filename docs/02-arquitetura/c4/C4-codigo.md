# C4 — Código

Níveis: [C1 — Contexto](C1-contexto.md) · [C2 — Contêineres](C2-conteineres.md) · [C3 — Componentes](C3-componentes.md)

Mostra as classes e interfaces principais dos componentes críticos. É uma **proposta** para as specs. Os nomes podem mudar no `/speckit-plan`, mas as responsabilidades e as fronteiras não mudam sem atualizar este documento. Stack decidida em 23/11/2026 ([Q07](../../07-gerenciamento/perguntas.md#q07), [ADR-002](../../05-adr/ADR-002-stack-e-execucao-local.md)): .NET 10, MongoDB, Redis e ClickHouse BYOC. As classes de `Infra` não dependem de onde o Coletor roda em produção ([Q14](../../07-gerenciamento/perguntas.md#q14)).

## Projetos e namespaces

```mermaid
flowchart TB
  dom["<b>OpenFinance.Coletor.Dominio</b><br/><small>Entidades, regras e políticas puras<br/>Sem I/O · 100% de cobertura</small>"]
  cat["<b>OpenFinance.Coletor.Catalogo</b><br/><small>Specs fixadas e tabela oficial</small>"]
  con["<b>OpenFinance.Coletor.Contrato</b><br/><small>Tipos do contrato de envio, versionados<br/>Publicado para os Validadores</small>"]
  cap["<b>OpenFinance.Coletor.Captura</b><br/><small>Pipeline de medição do gateway:<br/>repasse, filtro e enviador</small>"]
  pse["<b>OpenFinance.Coletor.Pseudonimo</b><br/><small>Normalização, HMAC, chave e versões válidas<br/>NuGet · usado também pelo BFF</small>"]
  col["<b>OpenFinance.Coletor.Coleta</b><br/><small>Worker, planejador, paginador, base de transações</small>"]
  inf["<b>OpenFinance.Coletor.Infra</b><br/><small>MongoDB, Redis, ClickHouse, HTTP mTLS</small>"]
  ops["<b>OpenFinance.Coletor.Operacao</b><br/><small>API de operação (OpenAPI 3.1): consultas, saúde,<br/>reativação, configuração, transmissoras, alertas</small>"]
  host["<b>OpenFinance.Coletor.Host</b><br/><small>Composição e Minimal API</small>"]

  host --> col & ops & inf
  col --> cap & dom & cat
  cap --> con & cat & pse
  col --> pse
  ops --> dom
  inf --> dom & cap
```

<!-- svg: 02-arquitetura--c4--C4-codigo--1.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/02-arquitetura--c4--C4-codigo--1.svg)</sub>

| Projeto | Regra de dependência |
|---|---|
| `Dominio` | Não depende de nenhum outro. Recebe relógio e sorteio injetados. |
| `Contrato` | Só tipos e serializadores. É o único pacote que os Validadores podem referenciar ([PR05](../../00-visao-geral/premissas.md#pr05)). |
| `Captura` | O pipeline de medição que roda no gateway ([ADR-010](../../05-adr/ADR-010-gateway-de-medicao.md)): repasse ao proxy, cópia, identificação, filtro e envio. Depende só de `Contrato`, `Catalogo` e `Pseudonimo`. Não puxa MongoDB, Redis nem ClickHouse: o registro de consentimentos e o buffer durável entram por interfaces que `Infra` implementa. |
| `Pseudonimo` | Único código que lê a chave do HMAC. Não depende de nenhum outro projeto do Coletor, para o BFF poder usá-lo sozinho ([ADR-009](../../05-adr/ADR-009-componente-de-pseudonimo.md)). |
| `Operacao` | Implementa a [API de operação](../../01-requisitos/api-de-operacao.md). Os filtros de cabeçalho, `ETag` e `problem+json` ficam aqui, fora do domínio. |
| `Infra` | Implementa as portas declaradas no domínio e o buffer durável. Referencia `Captura` só para implementar `IBufferDeEnvio`; o contrário é proibido. |

## Captura

> **Revisto pelo [ADR-010](../../05-adr/ADR-010-gateway-de-medicao.md):** o `CapturaHandler` passa a ser o repasse do gateway de medição, que recebe `{consentId}/{rota}` dos sistemas e chama o proxy do fornecedor. O banco e o cliente vêm do registro de consentimentos, e não de um contexto informado pelo sistema. O `CapturaMiddleware` (lado `SERVER`) fica pendente ([Q19](../../07-gerenciamento/perguntas.md#q19)). O desenho detalhado sai no plano da spec 003.

```mermaid
classDiagram
  class CapturaHandler {
    <<DelegatingHandler · CLIENT>>
    -IFilaDeCaptura fila
    +SendAsync(request, ct) HttpResponseMessage
  }
  class CapturaMiddleware {
    <<ASP.NET Core · SERVER>>
    -IFilaDeCaptura fila
    +InvokeAsync(context)
  }
  class IFilaDeCaptura {
    <<interface>>
    +TentarEnfileirar(RegistroDeCaptura) bool
    +Descartados long
  }
  class RegistroDeCaptura {
    Role role
    Origem origem
    string metodo
    string url
    int status
    Instante timestamp
    Instante primeiroByte
    Instante ultimoByte
    long tamanho
    string fapiEnviado
    string fapiRecebido
    string documento
    string query
    byte[] corpo
    Desfecho desfecho
  }
  class ProcessadorDeCaptura {
    <<BackgroundService>>
    +ExecuteAsync(ct)
  }
  class FiltroDeCredenciais {
    +Limpar(cabecalhos) Cabecalhos
  }
  class ICatalogo {
    <<interface>>
    +Identificar(metodo, url) EndpointIdentificado
  }
  class IPseudonimizador {
    <<interface>>
    +Calcular(documento) Pseudonimo
  }
  class MontadorDeEventos {
    +Montar(registro, endpoint, pseudonimo) Evento[]
  }
  class FiltroDeDestino {
    +ParaPcm(Evento) bool
    +ParaMqd(registro, endpoint) bool
  }
  class ContadorDeCotaDosProdutos {
    +Somar(chaveDeCota)
    +EnviarPorMinutoAsync(ct)
  }
  class IBufferDeEnvio {
    <<interface>>
    +GravarAsync(destino, eventos, ct)
  }

  CapturaHandler --> IFilaDeCaptura
  CapturaMiddleware --> IFilaDeCaptura
  IFilaDeCaptura o-- RegistroDeCaptura
  ProcessadorDeCaptura --> IFilaDeCaptura
  ProcessadorDeCaptura --> FiltroDeCredenciais
  ProcessadorDeCaptura --> ICatalogo
  ProcessadorDeCaptura --> IPseudonimizador
  ProcessadorDeCaptura --> MontadorDeEventos
  ProcessadorDeCaptura --> FiltroDeDestino
  ProcessadorDeCaptura --> ContadorDeCotaDosProdutos
  ProcessadorDeCaptura --> IBufferDeEnvio
```

<!-- svg: 02-arquitetura--c4--C4-codigo--2.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/02-arquitetura--c4--C4-codigo--2.svg)</sub>

- `CapturaHandler` e `CapturaMiddleware` só copiam os dados e enfileiram. Eles nunca lançam exceção nem esperam: `TentarEnfileirar` devolve `false` e conta o descarte ([RN05](../../01-requisitos/regras-de-negocio.md#rn05)).
- `ProcessadorDeCaptura` roda em segundo plano, no mesmo processo. A credencial sai antes de qualquer outra etapa ([RN73](../../01-requisitos/regras-de-negocio.md#rn73)), e o documento vira pseudônimo e é descartado ([RN71](../../01-requisitos/regras-de-negocio.md#rn71)).
- `MontadorDeEventos` é puro: o mesmo registro gera sempre os mesmos `eventId` ([RN61](../../01-requisitos/regras-de-negocio.md#rn61)).
- `FiltroDeDestino` aplica o filtro configurável do MQD: por padrão, `GET`, 2XX, corpo não vazio e endpoint conhecido ([RN74](../../01-requisitos/regras-de-negocio.md#rn74)).
- `ContadorDeCotaDosProdutos` só age no `CLIENT` e fora da coleta ativa ([RN35](../../01-requisitos/regras-de-negocio.md#rn35)).

## Coleta ativa

```mermaid
classDiagram
  class WorkerDeColeta {
    <<BackgroundService>>
    +ExecuteAsync(ct)
    -LacoDaTransmissoraAsync(transmissora, ct)
  }
  class IRepositorioDeFluxos {
    <<interface>>
    +ClaimAsync(transmissora, limite, dono, ate) Fluxo[]
    +RenovarAsync(ids, dono, ate)
    +ConcluirAsync(Fluxo, MudancaDeFluxo, dono)
  }
  class RenovadorDeLease {
    <<BackgroundService>>
  }
  class ExecutorDeColeta {
    +ColetarAsync(Fluxo, ct) ResultadoDaColeta
  }
  class Planejador {
    +Planejar(Fluxo, hoje) PlanoDeChamada
  }
  class PlanoDeChamada {
    TipoDeChamada tipo
    string rota
    Data de
    Data ate
    int pageSize
  }
  class Paginador {
    +PaginarAsync(primeira, ct) ResultadoDaPaginacao
  }
  class IProvedorDeToken {
    <<interface>>
    +TokenDoConsentimentoAsync(consentId) Token
  }
  class ILimitadorDeTrafego {
    <<interface>>
    +AguardarFichaAsync(transmissora, endpoint, ct)
  }
  class IGuardaDeCota {
    <<interface>>
    +Reservar(ChaveDeCota, tentativa) Reserva
    +Confirmar(Reserva)
    +Devolver(Reserva)
  }
  class PoliticaDeDesfecho {
    +Decidir(Fluxo, Desfecho, agora) MudancaDeFluxo
  }
  class Backoff {
    +Proximo(falhas, sorteio) TimeSpan
  }
  class ClienteTransmissora {
    <<HttpClient mTLS + CapturaHandler>>
  }

  WorkerDeColeta --> IRepositorioDeFluxos
  WorkerDeColeta --> ExecutorDeColeta
  RenovadorDeLease --> IRepositorioDeFluxos
  ExecutorDeColeta --> Planejador
  ExecutorDeColeta --> IProvedorDeToken
  ExecutorDeColeta --> IGuardaDeCota
  ExecutorDeColeta --> Paginador
  ExecutorDeColeta --> PoliticaDeDesfecho
  Planejador --> PlanoDeChamada
  Paginador --> ILimitadorDeTrafego
  Paginador --> ClienteTransmissora
  PoliticaDeDesfecho --> Backoff
  Paginador --> IBaseDeTransacoes
  class IBaseDeTransacoes {
    <<interface>>
    +GravarAsync(pagina, ct)
  }
```

<!-- svg: 02-arquitetura--c4--C4-codigo--3.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/02-arquitetura--c4--C4-codigo--3.svg)</sub>

- `Planejador`, `PoliticaDeDesfecho` e `Backoff` ficam em `Dominio` e são puros: relógio e sorteio entram por parâmetro.
- O `ClienteTransmissora` usa o mesmo `CapturaHandler` dos sistemas chamadores, com origem `coleta` e o buffer durável. A coleta ativa não tem um caminho próprio de captura ([RN10](../../01-requisitos/regras-de-negocio.md#rn10)).
- O `Paginador` não guarda páginas: cada uma vai para o envio e para a base de transações assim que chega ([RN45](../../01-requisitos/regras-de-negocio.md#rn45), [RN47](../../01-requisitos/regras-de-negocio.md#rn47)). Ele mantém só os contadores e os identificadores para `paginacao.concluida`.
- `ConcluirAsync` só é chamado depois que os dois ingestores aceitaram todas as páginas ([RN16](../../01-requisitos/regras-de-negocio.md#rn16)), e a atualização filtra pelo dono do lease ([RN21](../../01-requisitos/regras-de-negocio.md#rn21)).

### Política de desfecho

```mermaid
classDiagram
  class Desfecho {
    <<enumeration>>
    Sucesso
    LimiteDeTrafego429
    LimiteOperacional423
    Capacidade529
    ErroServidor
    Timeout
    Rede
    PaginacaoEncerrada
    PaginacaoRecusada
    NaoAutorizado401
    RecursoTemporariamenteIndisponivel403
    RecursoIndisponivel403
    ParametroInvalido422
  }
  class MudancaDeFluxo {
    Data novaDataCoberta
    Instante proximoVencimento
    int falhasSeguidas
    EstadoDoFluxo estado
    string ultimoDesfecho
  }
  class EstadoDoFluxo {
    <<enumeration>>
    Ativo
    Bloqueado
    EmQuarentena
  }
  PoliticaDeDesfecho ..> Desfecho
  PoliticaDeDesfecho ..> MudancaDeFluxo
  MudancaDeFluxo --> EstadoDoFluxo
```

<!-- svg: 02-arquitetura--c4--C4-codigo--4.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/02-arquitetura--c4--C4-codigo--4.svg)</sub>

| Desfecho | Mudança | Regra |
|---|---|---|
| `Sucesso` | Avança a data coberta, zera falhas, vencimento pela periodicidade | [RN16](../../01-requisitos/regras-de-negocio.md#rn16), [RN17](../../01-requisitos/regras-de-negocio.md#rn17) |
| `LimiteDeTrafego429` | Vencimento = agora + `Retry-After`; não conta falha | [RN36](../../01-requisitos/regras-de-negocio.md#rn36) |
| `LimiteOperacional423` | Vencimento = início do mês seguinte; não conta falha | [RN37](../../01-requisitos/regras-de-negocio.md#rn37) |
| `Capacidade529`, `ErroServidor`, `Timeout`, `Rede`, `PaginacaoEncerrada`, `PaginacaoRecusada` | +1 falha, backoff; na 5ª, quarentena | [RN38](../../01-requisitos/regras-de-negocio.md#rn38), [RN43](../../01-requisitos/regras-de-negocio.md#rn43), [RN50](../../01-requisitos/regras-de-negocio.md#rn50), [RN51](../../01-requisitos/regras-de-negocio.md#rn51) |
| `NaoAutorizado401`, `RecursoIndisponivel403` | Bloqueado | [RN52](../../01-requisitos/regras-de-negocio.md#rn52), [RN53](../../01-requisitos/regras-de-negocio.md#rn53) |
| `RecursoTemporariamenteIndisponivel403` | Maior passo do backoff; não conta falha | [RN53](../../01-requisitos/regras-de-negocio.md#rn53) |
| `ParametroInvalido422` | +1 falha e alerta | [RN54](../../01-requisitos/regras-de-negocio.md#rn54) |

## Limites

```mermaid
classDiagram
  class ILimitadorDeTrafego {
    <<interface>>
    +AguardarFichaAsync(transmissora, endpoint, ct)
    +Reduzir(transmissora, duracao)
  }
  class BaldeDeFichasRedis {
    -script Lua atômico
    -relógio do Redis
  }
  class CalculadoraDeTpm {
    +Tpm(classe, qca) int
  }
  class IGuardaDeCota {
    <<interface>>
    +Reservar(ChaveDeCota, tentativa) Reserva
    +Confirmar(Reserva)
    +Devolver(Reserva)
    +RegistrarUsoDosProdutos(ChaveDeCota, quantidade)
  }
  class CotaRedis
  class ChaveDeCota {
    string transmissora
    string endpoint
    string objeto
    string pseudonimo
    string mes
  }
  class Reserva {
    ChaveDeCota chave
    bool usouReserva
  }
  ILimitadorDeTrafego <|.. BaldeDeFichasRedis
  BaldeDeFichasRedis --> CalculadoraDeTpm
  IGuardaDeCota <|.. CotaRedis
  IGuardaDeCota ..> ChaveDeCota
  IGuardaDeCota ..> Reserva
```

<!-- svg: 02-arquitetura--c4--C4-codigo--5.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/02-arquitetura--c4--C4-codigo--5.svg)</sub>

- `CalculadoraDeTpm` aplica as faixas oficiais da alta pelo QCA ([RN31](../../01-requisitos/regras-de-negocio.md#rn31)) e fica em `Dominio`.
- `Reservar` recusa quando a coleta chegou a 20% da cota ou quando o total da instituição chegou a 70% ([RN34](../../01-requisitos/regras-de-negocio.md#rn34)). `RegistrarUsoDosProdutos` soma as respostas 2XX dos produtos contadas pelo gateway ([RN35](../../01-requisitos/regras-de-negocio.md#rn35)).
- Com o Redis fora, o limitador espera e conta o tempo de espera em métrica. Ele não libera chamadas sem ficha ([ADR-007](../../05-adr/ADR-007-tpm-e-cota.md)).

## Envio

```mermaid
classDiagram
  class IBufferDeEnvio {
    <<interface>>
    +GravarAsync(destino, eventos, ct)
    +ReservarLoteAsync(destino, tamanho) Evento[]
    +ConfirmarAsync(destino, eventIds)
    +DescartarAsync(destino, eventId, motivo)
    +Tamanho(destino) long
  }
  class BufferEmMemoria {
    -fila limitada por destino
  }
  class BufferDuravelMongo {
    -lease de envio
  }
  class EnviadorDeEventos {
    <<BackgroundService>>
    +ExecuteAsync(ct)
  }
  class IClienteDeIngestor {
    <<interface>>
    +EnviarAsync(destino, Lote, ct) RespostaDoIngestor
  }
  class Destino {
    <<enumeration>>
    ValidadorMqd
    ValidadorPcm
  }
  class RespostaDoIngestor {
    string[] aceitos
    Recusa[] recusados
    TimeSpan retryAfter
  }
  class ControleDeVazao {
    +Ajustar(destino, RespostaDoIngestor)
    +PausarColeta() bool
  }
  class Evento {
    string eventId
    string eventType
    string schemaVersion
    string source
    string environment
    string producer
    Instante producedAt
    object dados
  }
  IBufferDeEnvio <|.. BufferEmMemoria
  IBufferDeEnvio <|.. BufferDuravelMongo
  EnviadorDeEventos --> IBufferDeEnvio
  EnviadorDeEventos --> IClienteDeIngestor
  EnviadorDeEventos --> ControleDeVazao
  IClienteDeIngestor ..> Destino
  IClienteDeIngestor ..> RespostaDoIngestor
  IBufferDeEnvio o-- Evento
```

<!-- svg: 02-arquitetura--c4--C4-codigo--6.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/02-arquitetura--c4--C4-codigo--6.svg)</sub>

- `BufferEmMemoria` é o padrão nos sistemas da instituição. `BufferDuravelMongo` mora em `Infra` e é usado só pela coleta ativa ([ADR-005](../../05-adr/ADR-005-buffer-de-envio.md)).
- O enviador trata cada destino separadamente. Um ingestor lento ou fora do ar não segura o outro.
- `ReservarLoteAsync` do buffer durável usa o mesmo padrão de lease dos fluxos, para várias instâncias não mandarem o mesmo lote ao mesmo tempo. Se mandarem, a idempotência do ingestor resolve ([RN61](../../01-requisitos/regras-de-negocio.md#rn61)).
- `ControleDeVazao.PausarColeta` é lido pelo worker. Com o buffer durável acima do limite, a coleta ativa espera. A captura nunca espera ([RN64](../../01-requisitos/regras-de-negocio.md#rn64)).
- `Evento` e seus `dados` vêm do projeto `Contrato`, que segue o [contrato de envio](../../01-requisitos/contrato-de-envio.md).

## Pseudônimo

```mermaid
classDiagram
  class IPseudonimizador {
    <<interface>>
    +Calcular(documento) Pseudonimo
  }
  class PseudonimizadorHmac {
    -IProvedorDeChave chaves
    +Calcular(documento) Pseudonimo
  }
  class NormalizadorDeDocumento {
    +Normalizar(documento) string
  }
  class IProvedorDeChave {
    <<interface>>
    +ChaveAtual() ChaveVersionada
  }
  class ChaveVersionada {
    string versao
    byte[] material
  }
  class Pseudonimo {
    string valor
    string versaoDaChave
  }
  IPseudonimizador <|.. PseudonimizadorHmac
  PseudonimizadorHmac --> NormalizadorDeDocumento
  PseudonimizadorHmac --> IProvedorDeChave
  IProvedorDeChave ..> ChaveVersionada
  PseudonimizadorHmac ..> Pseudonimo
```

<!-- svg: 02-arquitetura--c4--C4-codigo--7.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/02-arquitetura--c4--C4-codigo--7.svg)</sub>

- `NormalizadorDeDocumento` deixa só os dígitos do CPF (11) e os caracteres do CNPJ, inclusive o alfanumérico (14), em maiúsculas.
- O material da chave nunca é logado e fica só em memória. Só o componente de pseudônimo lê a chave no cofre, e no ambiente local a chave é falsa ([ADR-006](../../05-adr/ADR-006-pseudonimo-hmac.md)).
