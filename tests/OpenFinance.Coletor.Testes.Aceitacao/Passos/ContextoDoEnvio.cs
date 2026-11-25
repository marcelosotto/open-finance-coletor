using OpenFinance.Coletor.Testes.Compartilhado;
using Reqnroll;
using Reqnroll.UnitTestProvider;
using Testcontainers.MongoDb;

namespace OpenFinance.Coletor.Testes.Aceitacao.Passos;

/// <summary>Estado de um cenário do envio, compartilhado pelos passos por injeção de contexto.</summary>
public sealed class ContextoDoEnvio : IAsyncDisposable
{
    internal AmbienteDeEnvio? Ambiente { get; set; }

    internal Medidas? Medidas { get; set; }

    /// <summary>Chamadas à transmissora feitas pelo envio. O envio nunca chama: fica em zero (RN63).</summary>
    public int ChamadasATransmissora { get; set; }

    public bool PausouAColeta { get; set; }

    internal AmbienteDeEnvio Exigir() => Ambiente ?? throw new InvalidOperationException("o cenário não montou o ambiente.");

    public async ValueTask DisposeAsync()
    {
        if (Ambiente is not null)
        {
            await Ambiente.DisposeAsync();
        }

        Medidas?.Dispose();
    }
}

/// <summary>
/// O MongoDB dos cenários do buffer durável, com Testcontainers. Sem Docker, o cenário falha com
/// "infraestrutura indisponível": nada é pulado em silêncio (princípio VIII).
/// </summary>
internal static class MongoDaAceitacao
{
    private static readonly Lazy<Task<MongoDbContainer>> Conteiner = new(async () =>
    {
        var conteiner = new MongoDbBuilder("mongo:8.0").WithReplicaSet().Build();
        try
        {
            await conteiner.StartAsync();
        }
        catch (Exception erro)
        {
            throw new InvalidOperationException($"infraestrutura indisponível: {erro.Message}", erro);
        }

        return conteiner;
    });

    public static async Task<string> ConexaoAsync() => (await Conteiner.Value).GetConnectionString();
}

/// <summary>Ganchos dos cenários do envio.</summary>
[Binding]
public sealed class GanchosDoEnvio(ContextoDoEnvio contexto, IUnitTestRuntimeProvider testes)
{
    /// <summary>
    /// Os cenários que dependem de specs seguintes aparecem como ignorados, com o motivo, e o CI conta
    /// quantos são (research R14). Não somem em silêncio.
    /// </summary>
    [BeforeScenario("spec-003")]
    public void AdiadoParaA003() => testes.TestIgnore("Adiado: depende da captura e do pseudônimo da spec 003.");

    [BeforeScenario("spec-005")]
    public void AdiadoParaA005() => testes.TestIgnore("Adiado: depende da coleta ativa da spec 005.");

    [BeforeScenario("spec-004")]
    public void AdiadoParaA004() => testes.TestIgnore("Adiado: depende do registro real de consentimentos da spec 004.");

    [BeforeScenario("spec-008")]
    public void AdiadoParaA008() => testes.TestIgnore("Adiado: depende da API de operação da spec 008.");

    [BeforeScenario("pendente-q19")]
    public void PendenteQ19() => testes.TestIgnore("Pendente: o lado SERVER não passa pelo gateway (Q19).");

    [BeforeScenario("pendente-lista-pcm")]
    public void PendenteListaPcm() => testes.TestIgnore("Pendente: falta a captura da lista de endpoints aceitos pela PCM (RN93).");

    [BeforeScenario("medido-pela-carga")]
    public void MedidoPelaCarga() => testes.TestIgnore("Medido pela carga do gateway (quickstart da spec 003, SC-001), não no CI: tempo de relógio no CI é instável.");

    [AfterScenario]
    public async Task Encerrar() => await contexto.DisposeAsync();
}
