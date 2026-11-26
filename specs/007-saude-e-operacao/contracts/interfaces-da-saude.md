# Interfaces da saúde

As interfaces ficam em `OpenFinance.Coletor.Coleta.Saude`, sem MongoDB nem Redis; as implementações, em `OpenFinance.Coletor.Infra.Saude`. A API da spec 008 usa o `PainelDeSaude` e as mesmas leituras.

```csharp
// Sinal de vida (FR-001 a FR-003)
public interface IInstancias
{
    Task GravarSinalAsync(SinalDeVida sinal, CancellationToken ct);
    Task MarcarParadaAsync(string instancia, DateTimeOffset em, CancellationToken ct);
    Task<IReadOnlyList<Instancia>> ListarAsync(CancellationToken ct);
}

// Contagens por minuto (FR-004)
public interface IContagensDaSaude
{
    // Soma das chaves nos minutos [de, ate).
    Task<ContagensSomadas> SomarAsync(DateTimeOffset de, DateTimeOffset ate, CancellationToken ct);
}

// Estado do MongoDB para a saúde (FR-006, FR-010)
public interface ILeituraDaSaude
{
    Task<IReadOnlyList<FluxosDaTransmissora>> FluxosPorTransmissoraAsync(DateTimeOffset agora, CancellationToken ct);
    Task<EstadoDoBuffer> BufferAsync(DateTimeOffset agora, CancellationToken ct);
    Task<IReadOnlyDictionary<string, string>> NomesDasTransmissorasAsync(CancellationToken ct);
}

// Fotos (FR-011 a FR-013)
public interface IFotosDeSaude
{
    Task<bool> PegarMinutoAsync(DateTimeOffset minuto, string dono, CancellationToken ct);
    Task GravarAsync(FotoDeSaude foto, CancellationToken ct);
    Task<IReadOnlyList<FotoDeSaude>> LerAsync(DateTimeOffset de, DateTimeOffset ate, CancellationToken ct);
}

// Alertas (FR-014 a FR-016)
public interface IAlertas
{
    // Abre os desejados que não estão abertos e resolve os abertos que não estão na lista; devolve o que mudou.
    Task<MudancasDeAlertas> AplicarAsync(IReadOnlyList<AlertaDesejado> desejados, DateTimeOffset agora, CancellationToken ct);
    Task<IReadOnlyList<Alerta>> ListarAsync(string? estado, string? nivel, int teto, CancellationToken ct);
}

// O cálculo (FR-006 a FR-010, FR-017)
public sealed class PainelDeSaude
{
    Task<Saude> CalcularAsync(CancellationToken ct);
    Task<IReadOnlyList<PontoDaSerie>> SerieAsync(DateTimeOffset de, DateTimeOffset ate, string? transmissora, CancellationToken ct); // ArgumentException fora da janela
}
```

## Comandos da ferramenta

| Comando | Saída |
|---|---|
| `saude` | `SEMAFORO {cor} {motivo}`, uma linha por transmissora, as instâncias, o envio, a captura e a base de transações |
| `saude series --de {iso} --ate {iso} [--transmissora {id}]` | uma linha por minuto: `em vencidos coletas bufferTamanho bufferIdade` |
| `saude alertas [--nivel {nivel}] [--estado {estado}]` | uma linha por alerta: `abertoEm nivel tipo transmissora detalhe` |

Saída 0 quando lê; 1 com intervalo inválido.
