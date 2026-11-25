# Contrato: interface pública do envio

Projetos `OpenFinance.Coletor.Contrato` e `OpenFinance.Coletor.Captura` (pasta `Envio`). É o que a captura (spec 003) e a coleta ativa (spec 005) usam para entregar eventos. Todo o resto é `internal`. Os nomes podem mudar na implementação, mas as garantias abaixo não mudam sem atualizar este arquivo.

## Tipos do contrato (`Contrato`)

```csharp
public abstract record Evento
{
    public required Guid EventId { get; init; }
    public abstract string EventType { get; }
    public string SchemaVersion { get; init; } = VersaoDoContrato.Atual;   // "0.5.0"
    public required string Source { get; init; }                          // Origens: trafego | coleta | carga
    public required string Environment { get; init; }
    public required string Producer { get; init; }
    public required DateTimeOffset ProducedAt { get; init; }
    [JsonIgnore] public abstract string? ChaveDeOrdem { get; }             // o correlationId, para a ordem (RN65)
}

public sealed record ChamadaCapturada : Evento { /* campos da seção chamada.capturada */ }
public sealed record RespostaCapturada : Evento { /* ...; JsonElement? Body; string? BodySkipReason */ }
public sealed record PaginacaoConcluida : Evento { /* ...; IReadOnlyList<PaginaDaConsulta> Pages */ }

public static class IdDoEvento
{
    public static Guid De(string eventType, Guid captureId);
    public static Guid DaPaginacao(string correlationId);
}

// Namespace OpenFinance.Coletor.Contrato.Serializacao
public static class SerializadorDeEventos
{
    public static byte[] ParaJson(Evento evento);                  // UTF-8, sem BOM
    public static Evento DeJson(ReadOnlySpan<byte> json);
}

public static class EsquemasDoContrato
{
    public static string Versao { get; }                            // "0.5.0"
    public static Stream Abrir(string nome);                       // envelope, chamada.capturada, ...
}

public sealed record RespostaDoIngestor(IReadOnlyList<Recusa> Rejected);
public sealed record Recusa(int Index, string Reason);
```

## Envio (`Captura`)

```csharp
public enum Destino { ValidadorMqd, ValidadorPcm }

public interface IEnvioDeEventos
{
    /// Para o buffer em memória. Nunca espera nem lança exceção. Falso quando o evento foi para o descarte.
    bool TentarEnfileirar(Evento evento);

    /// Para o buffer durável: volta depois de o evento estar gravado.
    ValueTask<bool> GravarAsync(Evento evento, CancellationToken ct);

    /// O environment e o producer que todo evento leva (FR-005).
    IdentidadeDoProdutor Identidade { get; }
}

public interface IBufferDeEnvio
{
    ValueTask<MotivoDeDescarte?> GravarAsync(EventoNoBuffer item, CancellationToken ct);
    ValueTask<IReadOnlyList<EventoNoBuffer>> ReservarLoteAsync(Destino destino, LimitesDoLote limites, TimeSpan maxEspera, DateTimeOffset agora, CancellationToken ct);
    ValueTask ConfirmarAsync(Destino destino, IReadOnlyList<EventoNoBuffer> aceitos, DateTimeOffset agora, CancellationToken ct);
    ValueTask DescartarAsync(Destino destino, IReadOnlyList<EventoNoBuffer> itens, MotivoDeDescarte motivo, string? motivoDoIngestor, DateTimeOffset agora, CancellationToken ct);
    ValueTask DevolverAsync(Destino destino, IReadOnlyList<EventoNoBuffer> itens, DateTimeOffset proximaTentativa, CancellationToken ct);
    ValueTask<IReadOnlyList<EventoNoBuffer>> VencidosAsync(Destino destino, DateTimeOffset agora, CancellationToken ct);
    ValueTask<long> TamanhoAsync(Destino destino, CancellationToken ct);
}

public interface IControleDeVazao
{
    /// Lido pela coleta ativa antes de cada chamada à transmissora (RN64).
    bool PausarColeta();
}

public interface IEstadoDoEnvio
{
    /// Ativo, Esperando, Pausado401 ou SemUrl. A prontidão usa (FR-025).
    SituacaoDoDestino Situacao(Destino destino);
}

public static class ExtensoesDoEnvio
{
    /// Buffer em memória, o padrão dos sistemas da instituição. Configuração inválida para a subida.
    public static IServiceCollection AdicionarEnvioDeEventos(this IServiceCollection servicos, OpcoesDoEnvio opcoes);
    /// Troca o buffer, como pelo buffer durável de Infra.
    public static IServiceCollection UsarBufferDeEnvio<TBuffer>(this IServiceCollection servicos) where TBuffer : class, IBufferDeEnvio;
}
```

O `EnviadorDeEventos` é um `BackgroundService` com um laço por destino. `ProcessarUmaVezAsync(destino)` dá uma volta: desiste do que venceu, reserva um lote, envia e trata a resposta. Os testes chamam esse método com o relógio falso.

## Buffer durável (`Infra`)

```csharp
public sealed class BufferDuravelMongo : IBufferDeEnvio { }

public interface IRegistroDeAceites
{
    /// Para a coleta (spec 005): os aceites de cada destino de uma paginação.
    ValueTask<IReadOnlyDictionary<Destino, int>> ContarAsync(string correlationId, CancellationToken ct);
    ValueTask ApagarAsync(string correlationId, CancellationToken ct);
}

public interface IAvisosDeDesistencia
{
    /// Para a coleta (spec 005): as paginações cujo envio desistiu.
    ValueTask<IReadOnlyList<string>> LerAsync(DateTimeOffset desde, CancellationToken ct);
}
```

## Garantias

| # | Garantia | Requisito |
|---|---|---|
| G1 | `TentarEnfileirar` nunca espera nem lança exceção. Com a fila cheia, devolve `false`, e o descarte é contado como `fila_cheia` | FR-018, RN05 |
| G2 | Todo evento sai pelo destino do seu tipo, e por nenhum outro | FR-007 |
| G3 | Um destino em espera, pausado ou fora do ar não atrasa o outro | FR-008 |
| G4 | O mesmo fato tem o mesmo `eventId` em todo reenvio, porque o `eventId` vem no evento e o buffer não o recalcula | FR-003, RN61 |
| G5 | Dentro de um `correlationId` e de um destino, um evento só sai depois do aceite ou da recusa final do anterior | FR-011, RN65 |
| G6 | Nenhum evento fica no buffer além de `prazoAte`. Ao vencer, vai para o descarte como `envio_falhou`, com alerta crítico | FR-017a, FR-023 |
| G7 | Enviados aceitos mais descartados contados é igual a enfileirados, salvo numa queda do processo com o buffer em memória | SC-005, RN66 |
| G8 | A credencial, quando houver, nunca aparece em log, métrica, trace nem `ToString()` | FR-010 |
| G9 | Nos testes, todo evento produzido passa no JSON Schema da sua versão, conferido pelo ingestor falso. Em produção, a biblioteca não valida o esquema, para não carregar o validador nem o custo dele nos sistemas da instituição: quem valida é o ingestor, e uma recusa vira `recusado_ingestor` | FR-002, R3 |
| G10 | `Captura` e `Contrato` não dependem de MongoDB, Redis, ASP.NET Core nem de outro projeto do Coletor além dos previstos no C4 | C4 |
