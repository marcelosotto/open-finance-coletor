# C4 — Código

Níveis: [C1 — Contexto](C1-contexto.md) · [C2 — Contêineres](C2-conteineres.md) · [C3 — Componentes](C3-componentes.md)

Mostra as classes e interfaces principais dos componentes críticos. É uma **proposta** para as specs. Os nomes podem mudar no `/speckit-plan`, mas as responsabilidades e as fronteiras não mudam sem atualizar este documento. Stack pendente de [Q07](../../07-gerenciamento/perguntas.md#q07) ([ADR-002](../../05-adr/ADR-002-stack-dotnet-mongodb-redis.md)).

## Projetos e namespaces

```mermaid
flowchart TB
  dom["<b>OpenFinance.Coletor.Dominio</b><br/><small>Entidades, regras e políticas puras<br/>Sem I/O · 100% de cobertura</small>"]
  cat["<b>OpenFinance.Coletor.Catalogo</b><br/><small>Leitura das specs fixadas e da tabela oficial</small>"]
  cap["<b>OpenFinance.Coletor.Captura</b><br/><small>Pipeline da API de captura</small>"]
  ada["<b>OpenFinance.Coletor.Adaptador</b><br/><small>Biblioteca NuGet para os sistemas chamadores<br/>Sem dependência do resto</small>"]
  col["<b>OpenFinance.Coletor.Coleta</b><br/><small>Worker, planejador, paginador</small>"]
  sai["<b>OpenFinance.Coletor.Saida</b><br/><small>Caixa de saída e enviador</small>"]
  inf["<b>OpenFinance.Coletor.Infra</b><br/><small>MongoDB, Redis, cofre, HTTP mTLS</small>"]
  ops["<b>OpenFinance.Coletor.Operacao</b><br/><small>API de operação, saúde, reativação</small>"]
  host["<b>OpenFinance.Coletor.Host</b><br/><small>Composição e Minimal API</small>"]
  con["<b>OpenFinance.Coletor.Contrato</b><br/><small>Tipos do contrato de saída, versionados<br/>Publicado para MQD e PCM</small>"]

  host --> cap & col & sai & ops & inf
  cap --> dom & cat & con
  col --> dom & cat
  sai --> con
  ops --> dom
  inf --> dom
  ada --> con
```

| Projeto | Regra de dependência |
|---|---|
| `Dominio` | Não depende de nenhum outro. Recebe relógio e sorteio injetados. |
| `Contrato` | Só tipos e serializadores. É o único pacote que MQD e PCM podem referenciar ([PR05](../../00-visao-geral/premissas.md#pr05)). |
| `Adaptador` | Depende só de `Contrato` (o formato do registro de captura). Não pode puxar MongoDB, Redis nem o domínio para dentro dos sistemas chamadores. |
| `Infra` | Implementa as portas declaradas no domínio. |

## Captura

```mermaid
classDiagram
  class CapturaHandler {
    <<DelegatingHandler>>
    -IBufferDeCaptura buffer
    +SendAsync(request, ct) HttpResponseMessage
  }
  class FiltroDeCredenciais {
    +Limpar(cabecalhos) Cabecalhos
  }
  class IBufferDeCaptura {
    <<interface>>
    +TentarEnfileirar(RegistroDeCaptura) bool
    +Descartados long
  }
  class EnviadorDeRegistros {
    <<BackgroundService>>
    +ExecuteAsync(ct)
  }
  class RegistroDeCaptura {
    Papel papel
    string contraparte
    string metodo
    string url
    int status
    Instante enviadoEm
    Instante concluidoEm
    long tamanho
    string interacaoEnviada
    string interacaoRecebida
    string consentId
    string documento
    string query
    byte[] corpo
    Origem origem
    Desfecho desfecho
  }
  class PipelineDeCaptura {
    +ProcessarAsync(lote) ResultadoDoLote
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
  class IContadorDeCota {
    <<interface>>
    +RegistrarUsoExterno(chaveDeCota)
  }
  class ICaixaDeSaida {
    <<interface>>
    +GravarAsync(eventos, ct)
  }

  CapturaHandler --> FiltroDeCredenciais
  CapturaHandler --> IBufferDeCaptura
  EnviadorDeRegistros --> IBufferDeCaptura
  IBufferDeCaptura o-- RegistroDeCaptura
  PipelineDeCaptura --> ICatalogo
  PipelineDeCaptura --> IPseudonimizador
  PipelineDeCaptura --> MontadorDeEventos
  PipelineDeCaptura --> IContadorDeCota
  PipelineDeCaptura --> ICaixaDeSaida
```

- `CapturaHandler` é o adaptador para `HttpClient`. Ele nunca lança exceção nem espera: `TentarEnfileirar` devolve `false` e conta o descarte ([RN05](../../01-requisitos/regras-de-negocio.md#rn05)).
- `FiltroDeCredenciais` roda dentro do processo chamador, antes do buffer ([RN73](../../01-requisitos/regras-de-negocio.md#rn73)).
- `MontadorDeEventos` é puro: o mesmo registro gera sempre os mesmos `eventId` ([RN61](../../01-requisitos/regras-de-negocio.md#rn61)).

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
```

- `Planejador`, `PoliticaDeDesfecho` e `Backoff` ficam em `Dominio` e são puros: relógio e sorteio entram por parâmetro.
- O `ClienteTransmissora` usa o mesmo `CapturaHandler` dos sistemas chamadores, com origem `coleta`. A coleta ativa não tem um caminho próprio de captura ([RN10](../../01-requisitos/regras-de-negocio.md#rn10)).
- O `Paginador` não guarda páginas: cada uma vai para a captura assim que chega ([RN45](../../01-requisitos/regras-de-negocio.md#rn45)). Ele mantém só os contadores e os identificadores para `paginacao.concluida`.
- `ConcluirAsync` só é chamado depois que a caixa de saída confirmou todas as páginas ([RN16](../../01-requisitos/regras-de-negocio.md#rn16)), e a atualização filtra pelo dono do lease ([RN21](../../01-requisitos/regras-de-negocio.md#rn21)).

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
    +RegistrarUsoExterno(ChaveDeCota)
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

- `CalculadoraDeTpm` aplica as faixas oficiais da alta pelo QCA ([RN31](../../01-requisitos/regras-de-negocio.md#rn31)) e fica em `Dominio`.
- `Reservar` aceita até 80% da cota na primeira tentativa e até 100% nas repetições ([RN34](../../01-requisitos/regras-de-negocio.md#rn34)). `RegistrarUsoExterno` soma as respostas 2XX de outros sistemas, vindas da captura ([RN35](../../01-requisitos/regras-de-negocio.md#rn35)).
- Com o Redis fora, o limitador espera e conta o tempo de espera em métrica. Ele não libera chamadas sem ficha ([ADR-007](../../05-adr/ADR-007-tpm-e-cota.md)).

## Saída

```mermaid
classDiagram
  class ICaixaDeSaida {
    <<interface>>
    +GravarAsync(eventos, ct)
    +ReservarLoteAsync(tamanho, dono, ate) Evento[]
    +ConfirmarAsync(eventIds)
    +DescartarAsync(eventId, motivo)
    +Tamanho() long
  }
  class CaixaDeSaidaMongo
  class EnviadorDeEventos {
    <<BackgroundService>>
    +ExecuteAsync(ct)
  }
  class IClienteDeIngestao {
    <<interface>>
    +EnviarAsync(Lote, ct) RespostaDaIngestao
  }
  class RespostaDaIngestao {
    string[] aceitos
    Recusa[] recusados
    TimeSpan retryAfter
  }
  class ControleDeVazao {
    +Ajustar(RespostaDaIngestao)
    +PausarColeta() bool
  }
  class Evento {
    string eventId
    string eventType
    string schemaVersion
    Instante timestamp
    Instante producedAt
    string source
    string environment
    object dados
  }
  ICaixaDeSaida <|.. CaixaDeSaidaMongo
  EnviadorDeEventos --> ICaixaDeSaida
  EnviadorDeEventos --> IClienteDeIngestao
  EnviadorDeEventos --> ControleDeVazao
  IClienteDeIngestao ..> RespostaDaIngestao
  ICaixaDeSaida o-- Evento
```

- `ReservarLoteAsync` usa o mesmo padrão de lease dos fluxos, para várias instâncias do enviador não mandarem o mesmo lote ao mesmo tempo. Se mandarem, a idempotência da ingestão resolve ([RN61](../../01-requisitos/regras-de-negocio.md#rn61)).
- `ControleDeVazao.PausarColeta` é lido pelo worker: com a caixa acima do limite, a coleta ativa espera, e a captura nunca ([RN64](../../01-requisitos/regras-de-negocio.md#rn64)).
- `Evento` e seus `dados` vêm do projeto `Contrato`, que segue o [contrato de saída](../../01-requisitos/contrato-de-saida.md).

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

- `NormalizadorDeDocumento` deixa só os dígitos do CPF (11) e os caracteres do CNPJ, inclusive o alfanumérico (14), em maiúsculas.
- O material da chave nunca é logado e fica só em memória ([ADR-006](../../05-adr/ADR-006-pseudonimo-hmac.md)).
