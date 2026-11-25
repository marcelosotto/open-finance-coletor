# Interfaces da coleta

**Spec**: [../spec.md](../spec.md) | **Research**: [R1](../research.md#r1-onde-fica-cada-parte)

O projeto `Coleta` define as interfaces, e o `Infra` as implementa. Os blocos abaixo dão a forma; as assinaturas exatas estão em `src/OpenFinance.Coletor.Coleta/*/Interfaces.cs`. Na implementação da US1, o evento e a lista passam o `JsonElement` cru, e o processador da coleta faz a leitura do domínio. O formato externo dos consentimentos está no [contrato de consentimentos](../../../docs/01-requisitos/contrato-de-consentimentos.md) e não se repete aqui.

## Fontes de consentimentos (FR-008)

```csharp
/// Um objeto de consentimento lido de uma fonte, ainda com o JSON do contrato.
public sealed record ConsentimentoRecebido(string ConsentId, JsonElement Objeto);

/// Os eventos do tópico. Confirma o evento só depois de Concluir.
public interface IFonteDeEventosDeConsentimento
{
    IAsyncEnumerable<EventoRecebido> LerAsync(CancellationToken ct);
}

public sealed record EventoRecebido(ConsentimentoRecebido? Consentimento, string? MotivoDoDescarte, Func<ValueTask> Concluir);

/// A lista paginada da conferência.
public interface IListaDeConsentimentos
{
    /// Página por página, seguindo links.next. Sem atualizadoDesde, a lista inteira.
    /// Uma falha no meio lança FalhaDaListaException: a rodada não conta como sucesso.
    IAsyncEnumerable<IReadOnlyList<ConsentimentoRecebido>> LerAsync(DateTimeOffset? atualizadoDesde, CancellationToken ct);
}
```

## Base e fluxos

```csharp
public interface IBaseDeConsentimentos
{
    /// Grava se for mais nova (FR-003). Devolve Gravado ou SemMudanca.
    Task<ResultadoDaGravacao> GravarAsync(Consentimento consentimento, DateTimeOffset conferidoEm, CancellationToken ct);
    Task<IReadOnlyList<string>> AtivosNaoConferidosDesdeAsync(DateTimeOffset inicio, CancellationToken ct);
    Task<bool> VaziaAsync(CancellationToken ct);
}

public interface IRepositorioDeFluxos
{
    Task GarantirAsync(IReadOnlyCollection<FluxoDesejado> fluxos, CancellationToken ct);
    Task AtualizarConsentimentoAsync(Consentimento consentimento, CancellationToken ct);
    /// Bloqueia com consentimento_vencido os fluxos com expiraEm anterior ao instante (FR-013).
    Task<long> BloquearVencidosAsync(DateTimeOffset ate, CancellationToken ct);
    Task<IReadOnlyList<FluxoPego>> PegarAsync(string transmissora, int teto, Lease lease, CancellationToken ct);
    Task<int> RenovarAsync(IReadOnlyCollection<FluxoPego> fluxos, DateTimeOffset ate, CancellationToken ct);
    /// Falso quando o lease não é mais desta instância com este número (FR-018).
    Task<bool> GravarResultadoAsync(FluxoPego fluxo, ResultadoDaExecucao resultado, CancellationToken ct);
    Task<IReadOnlyList<string>> TransmissorasComFluxoAsync(CancellationToken ct);
}
```

## Aplicar o resultado de Recursos (FR-011)

```csharp
/// Chamado pela execução do fluxo `recursos` (spec 005), e nos testes.
public interface IAplicacaoDeRecursos
{
    Task AplicarAsync(string consentId, IReadOnlyCollection<RecursoDaApi> recursos, CancellationToken ct);
}

/// type, resourceId e status da API de Recursos oficial.
public sealed record RecursoDaApi(string Tipo, string ResourceId, string Status);
```

## Execução de um fluxo (FR-021)

```csharp
/// A spec 005 entrega a implementação real. Sem registro, o agendador não sobe.
public interface IExecucaoDeFluxo
{
    Task<ResultadoDaExecucao> ExecutarAsync(FluxoPego fluxo, CancellationToken ct);
}

public sealed record FluxoPego(string Id, string Transmissora, string ConsentId, string Familia, string ResourceId,
    string Fluxo, string Periodicidade, string LeaseDono, long LeaseNumero);

public sealed record ResultadoDaExecucao(string Desfecho);
```

O `CancellationToken` da execução é cancelado quando a instância perde o lease (uma renovação devolve 0) ou quando o processo para.

## Configuração

| Chave | Padrão | Uso |
|---|---|---|
| `Coletor:Instancia` | host + processo | O `leaseDono` |
| `Coletor:Consentimentos:Topico` | `consentimentos` | O tópico de eventos |
| `Coletor:Consentimentos:Grupo` | `coletor-consentimentos` | O grupo de consumo |
| `Coletor:Kafka:Servidores` | — | Obrigatório no papel `coleta` |
| `Coletor:Consentimentos:Lista:Url` | — | Obrigatório no papel `coleta`. No local, `http://simulator:8081/admin/proxy/consentimentos` |
| `Coletor:Consentimentos:Lista:Tamanho` | 500 | De 1 a 1000 |
| `Coletor:Consentimentos:Conferencia:Intervalo` | `01:00:00` | A do que mudou |
| `Coletor:Consentimentos:Conferencia:Folga` | `00:10:00` | Subtraída do `atualizadoDesde` |
| `Coletor:Consentimentos:Conferencia:HorarioDaInteira` | `03:00` | Hora local da lista inteira diária |
| `Coletor:Consentimentos:Conferencia:Fuso` | `-03:00` | O fuso da hora local, o de Brasília sem horário de verão. O processo roda com globalização invariante, então o fuso é um deslocamento fixo |
| `Coletor:Consentimentos:Conferencia:Verificacao` | `00:01:00` | De quanto em quanto tempo cada instância olha a agenda |
| `Coletor:Consentimentos:Conferencia:Lease` | `00:02:00` | O lease da trava da conferência, renovado a cada um terço dele |
| `Coletor:Mongo:Banco` | `coletor` | O banco das coleções da coleta |
| `Coletor:Consentimentos:Conferencia:SemFiltro` | `false` | Com `true`, a rodada de hora em hora lê a lista inteira, para uma fonte sem `atualizadoDesde` |
| `Coletor:Agendamento:Teto` | 50 | Fluxos por claim |
| `Coletor:Agendamento:Lease` | `00:02:00` | |
| `Coletor:Agendamento:Renovacao` | `00:00:30` | |
| `Coletor:Agendamento:Espera` | `00:00:05` | Sem fluxo vencido |
| `Coletor:Agendamento:Concorrencia` | 4 | Execuções ao mesmo tempo por transmissora |
| `Coletor:Fluxos:Ligados` | a tabela da RN12, sem `recursos` | Ver [data-model](../data-model.md#configuração-coletorfluxos) |
| `Coletor:Fluxos:PeriodicidadeDeRecursos` | `P1D` | O fluxo `recursos`, que não se desliga (FR-010) |
| `Coletor:Gateway:FonteDosConsentimentos` | `base` | De onde o gateway lê os consentimentos: `base`, a base desta spec, ou `arquivo`, o arquivo de teste da spec 003, só para testes (FR-009) |

Os valores inválidos fazem a subida falhar com o nome do campo, como nas specs anteriores.
