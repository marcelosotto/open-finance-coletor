using System.Runtime.CompilerServices;
using System.Text.Json;
using Confluent.Kafka;
using Microsoft.Extensions.Logging;
using OpenFinance.Coletor.Coleta;
using OpenFinance.Coletor.Coleta.Consentimentos;

namespace OpenFinance.Coletor.Infra.Consentimentos;

/// <summary>Onde estão os eventos de consentimento.</summary>
public sealed class OpcoesDoKafka
{
    public const string Secao = "Coletor:Kafka";

    public string Servidores { get; set; } = string.Empty;
}

/// <summary>
/// Os eventos de consentimento do Kafka (research R2). A posição só é guardada depois de <c>Concluir</c>, ou seja,
/// depois da gravação (FR-001). A chave <c>consentId</c> mantém a ordem de cada consentimento. Um erro do broker é
/// contado e logado; o cliente reconecta sozinho.
/// </summary>
public sealed partial class FonteKafka(
    OpcoesDoKafka kafka,
    OpcoesDosConsentimentos consentimentos,
    MetricasDaColeta metricas,
    ILogger<FonteKafka> log) : IFonteDeEventosDeConsentimento
{
    public async IAsyncEnumerable<EventoRecebido> LerAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kafka);
        ArgumentNullException.ThrowIfNull(consentimentos);
        var configuracao = new ConsumerConfig
        {
            BootstrapServers = kafka.Servidores,
            GroupId = consentimentos.Grupo,
            EnableAutoCommit = true,
            EnableAutoOffsetStore = false,
            AutoOffsetReset = AutoOffsetReset.Earliest,
        };
        using var consumidor = new ConsumerBuilder<Ignore, byte[]>(configuracao)
            .SetErrorHandler((_, erro) =>
            {
                metricas.FalhaDoConsumo();
                ErroDoBroker(log, erro.Code.ToString(), erro.IsFatal);
            })
            .Build();
        consumidor.Subscribe(consentimentos.Topico);
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var resultado = await Task.Run(() => consumidor.Consume(cancellationToken), cancellationToken).ConfigureAwait(false);
                if (resultado?.Message is null || resultado.IsPartitionEOF)
                {
                    continue;
                }

                var lido = resultado;
                yield return new EventoRecebido(Ler(lido.Message.Value), () =>
                {
                    consumidor.StoreOffset(lido);
                    return ValueTask.CompletedTask;
                });
            }
        }
        finally
        {
            consumidor.Close();
        }
    }

    /// <summary>O JSON da mensagem, ou nulo se ela nem for JSON (vira <c>evento_invalido</c>).</summary>
    internal static JsonElement? Ler(byte[]? valor)
    {
        if (valor is null || valor.Length == 0)
        {
            return null;
        }

        try
        {
            using var documento = JsonDocument.Parse(valor);
            return documento.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    [LoggerMessage(EventId = 4030, EventName = "Consentimentos.ErroDoBroker", Level = LogLevel.Error, Message = "Erro do Kafka na leitura dos consentimentos: {Codigo} (fatal: {Fatal})")]
    private static partial void ErroDoBroker(ILogger logger, string codigo, bool fatal);
}
