using OpenFinance.Coletor.Contrato;

namespace OpenFinance.Coletor.Captura.Envio.Dominio;

/// <summary>Resposta HTTP do ingestor. <see cref="Status"/> nulo é falha de rede ou timeout.</summary>
public sealed record RespostaHttp(int? Status, TimeSpan? RetryAfter = null, RespostaDoIngestor? Corpo = null)
{
    public static RespostaHttp FalhaDeRede { get; } = new((int?)null);
}

/// <summary>O que fazer com o lote, pela resposta (research R9).</summary>
public abstract record ClassificacaoDaResposta
{
    public sealed record AceitoInteiro : ClassificacaoDaResposta;

    /// <summary>Os recusados, por posição, com o motivo do ingestor. Os outros foram aceitos.</summary>
    public sealed record AceiteParcial(IReadOnlyList<Recusa> Recusados) : ClassificacaoDaResposta;

    public sealed record LoteInvalido : ClassificacaoDaResposta;

    public sealed record Credencial : ClassificacaoDaResposta;

    public sealed record Dividir : ClassificacaoDaResposta;

    /// <summary>Repetir. <see cref="Erro"/> descreve a resposta não esperada, que vai para o log.</summary>
    public sealed record Repetir(TimeSpan? RetryAfter, string? Erro) : ClassificacaoDaResposta;
}

/// <summary>Classifica a resposta do ingestor (FR-013 a FR-017, D19). É pura.</summary>
public static class LeituraDaResposta
{
    public static ClassificacaoDaResposta Classificar(RespostaHttp resposta, int tamanhoDoLote)
    {
        ArgumentNullException.ThrowIfNull(resposta);
        if (resposta.Status is not { } status)
        {
            return new ClassificacaoDaResposta.Repetir(null, "falha de rede ou timeout");
        }

        var recusados = resposta.Corpo?.Rejected;
        return status switch
        {
            202 when recusados is not { Count: > 0 } => new ClassificacaoDaResposta.AceitoInteiro(),
            202 or 400 when recusados is { Count: > 0 } => Parcial(recusados, tamanhoDoLote, status),
            400 => new ClassificacaoDaResposta.LoteInvalido(),
            401 => new ClassificacaoDaResposta.Credencial(),
            413 => new ClassificacaoDaResposta.Dividir(),
            429 or 503 => new ClassificacaoDaResposta.Repetir(resposta.RetryAfter, null),
            >= 500 and <= 599 => new ClassificacaoDaResposta.Repetir(resposta.RetryAfter, null),
            _ => new ClassificacaoDaResposta.Repetir(resposta.RetryAfter, $"resposta não esperada do ingestor: {status}"),
        };
    }

    private static ClassificacaoDaResposta Parcial(IReadOnlyList<Recusa> recusados, int tamanhoDoLote, int status)
    {
        var posicoes = recusados.Select(r => r.Index).ToList();
        var validas = posicoes.All(p => p >= 0 && p < tamanhoDoLote) && posicoes.Distinct().Count() == posicoes.Count;
        return validas
            ? new ClassificacaoDaResposta.AceiteParcial(recusados)
            : new ClassificacaoDaResposta.Repetir(null, $"resposta {status} com posição de recusa inválida para um lote de {tamanhoDoLote}");
    }
}
