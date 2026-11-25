using Confluent.Kafka;
using Testcontainers.Redpanda;

namespace OpenFinance.Coletor.Testes.Integracao.Infraestrutura;

/// <summary>
/// Sobe o Redpanda com Testcontainers, só para os testes que leem eventos (research R2). Sem Docker, falha com
/// "infraestrutura indisponível": nada é pulado em silêncio.
/// </summary>
public sealed class RedpandaFixture : IAsyncLifetime
{
    private readonly RedpandaContainer _redpanda = new RedpandaBuilder("redpandadata/redpanda:v25.2.9").Build();

    public string Servidores => _redpanda.GetBootstrapAddress();

    public async ValueTask InitializeAsync()
    {
        try
        {
            await _redpanda.StartAsync();
        }
        catch (Exception erro)
        {
            throw new InvalidOperationException($"infraestrutura indisponível: {erro.Message}", erro);
        }
    }

    public ValueTask DisposeAsync() => _redpanda.DisposeAsync();

    /// <summary>Publica as mensagens no tópico, com a chave dada, e espera a confirmação do broker.</summary>
    public async Task PublicarAsync(string topico, IEnumerable<(string Chave, byte[] Valor)> mensagens)
    {
        using var produtor = new ProducerBuilder<string, byte[]>(new ProducerConfig { BootstrapServers = Servidores, Acks = Acks.All }).Build();
        foreach (var (chave, valor) in mensagens)
        {
            await produtor.ProduceAsync(topico, new Message<string, byte[]> { Key = chave, Value = valor });
        }

        produtor.Flush(TimeSpan.FromSeconds(10));
    }
}
