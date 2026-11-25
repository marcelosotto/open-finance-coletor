using System.Buffers;
using OpenFinance.Coletor.Captura.Gateway.Dominio;

namespace OpenFinance.Coletor.Captura.Gateway;

/// <summary>Como a cópia do corpo terminou.</summary>
/// <param name="Bytes">Bytes lidos do proxy.</param>
/// <param name="Fim">O instante do último byte, ou de quando a leitura parou.</param>
/// <param name="Corpo">A cópia para a medição, quando pedida e dentro do teto.</param>
/// <param name="AcimaDoTeto">O corpo passou do teto da cópia.</param>
/// <param name="Desfecho">Resposta completa, timeout por 15 s sem nenhum byte, ou queda no meio.</param>
/// <param name="SistemaDesistiu">O sistema deixou de receber no meio; o proxy foi lido até o fim mesmo assim.</param>
public sealed record ResultadoDaCopia(
    long Bytes, DateTimeOffset Fim, ReadOnlyMemory<byte>? Corpo, bool AcimaDoTeto, DesfechoDoRepasse Desfecho, bool SistemaDesistiu);

/// <summary>
/// Copia a resposta do proxy para o sistema, bloco a bloco, conforme chega (research R3). O buffer vem do
/// <c>ArrayPool</c>. Guarda uma cópia para a medição até o teto. Se o sistema desistir, continua lendo o
/// proxy até o fim, sem escrever. Para depois de um intervalo sem nenhum byte do proxy.
/// </summary>
public static class CopiaDoCorpo
{
    public const int TamanhoDoBloco = 16 * 1024;

    /// <param name="origem">O corpo do proxy.</param>
    /// <param name="destino">O corpo da resposta ao sistema.</param>
    /// <param name="tetoDaCopia">Quantos bytes guardar para a medição; 0 não guarda.</param>
    /// <param name="inatividade">O maior intervalo sem nenhum byte do proxy.</param>
    /// <param name="relogio">O relógio dos instantes e do intervalo.</param>
    /// <param name="sistemaDesistiu">Cancelado quando o sistema fecha a conexão.</param>
    public static async Task<ResultadoDaCopia> CopiarAsync(
        Stream origem, Stream destino, long tetoDaCopia, TimeSpan inatividade, TimeProvider relogio, CancellationToken sistemaDesistiu)
    {
        ArgumentNullException.ThrowIfNull(origem);
        ArgumentNullException.ThrowIfNull(destino);
        ArgumentNullException.ThrowIfNull(relogio);
        var buffer = ArrayPool<byte>.Shared.Rent(TamanhoDoBloco);
        var copia = tetoDaCopia > 0 ? new MemoryStream() : null;
        var acimaDoTeto = false;
        var desistiu = false;
        long total = 0;
        using var ocioso = new CancellationTokenSource(Timeout.InfiniteTimeSpan, relogio);
        try
        {
            while (true)
            {
                ocioso.CancelAfter(inatividade);
                int lidos;
                try
                {
                    lidos = await origem.ReadAsync(buffer.AsMemory(0, TamanhoDoBloco), ocioso.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (ocioso.IsCancellationRequested)
                {
                    return Resultado(DesfechoDoRepasse.Timeout);
                }
                catch (Exception erro) when (erro is IOException or HttpRequestException)
                {
                    return Resultado(DesfechoDoRepasse.FalhaDeConexao);
                }

                if (lidos == 0)
                {
                    return Resultado(DesfechoDoRepasse.Resposta);
                }

                total += lidos;
                if (copia is not null && !acimaDoTeto)
                {
                    if (copia.Length + lidos > tetoDaCopia)
                    {
                        acimaDoTeto = true;
                        copia.SetLength(0);
                    }
                    else
                    {
                        copia.Write(buffer, 0, lidos);
                    }
                }

                if (!desistiu)
                {
                    desistiu = !await EscreverAsync(destino, buffer.AsMemory(0, lidos), sistemaDesistiu).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        ResultadoDaCopia Resultado(DesfechoDoRepasse desfecho) => new(
            total,
            relogio.GetUtcNow(),
            copia is not null && !acimaDoTeto ? copia.ToArray() : null,
            acimaDoTeto,
            desfecho,
            desistiu);
    }

    private static async Task<bool> EscreverAsync(Stream destino, ReadOnlyMemory<byte> bloco, CancellationToken sistemaDesistiu)
    {
        if (sistemaDesistiu.IsCancellationRequested)
        {
            return false;
        }

        try
        {
            await destino.WriteAsync(bloco, sistemaDesistiu).ConfigureAwait(false);
            await destino.FlushAsync(sistemaDesistiu).ConfigureAwait(false);
            return true;
        }
        catch (Exception erro) when (erro is IOException or OperationCanceledException or ObjectDisposedException or InvalidOperationException)
        {
            return false;
        }
    }
}
