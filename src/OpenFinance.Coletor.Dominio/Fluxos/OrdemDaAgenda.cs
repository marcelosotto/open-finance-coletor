using System.Globalization;
using OpenFinance.Coletor.Dominio.Configuracao;

namespace OpenFinance.Coletor.Dominio.Fluxos;

/// <summary>As ordens da lista de fluxos da API: sem ordem, por <c>fluxoId</c>; com <c>proximaColeta</c>, pela agenda.</summary>
public static class OrdensDaLista
{
    public const string ProximaColeta = "proximaColeta";

    /// <summary>Da última falha mais nova para a mais velha, para o zoom dos erros (RN95); a mesma chave de cursor.</summary>
    public const string UltimaFalha = "ultimaFalha";
}

/// <summary>
/// A posição de um fluxo na ordem pela próxima coleta: <c>proximoVencimento</c> crescente, com o <c>fluxoId</c> no
/// desempate. Sem vencimento, o fluxo vem antes dos que têm, como o MongoDB ordena o nulo. A chave vai dentro do
/// cursor opaco: <c>{milissegundos}|{fluxoId}</c>, ou <c>-|{fluxoId}</c> sem vencimento.
/// </summary>
public sealed record PosicaoNaAgenda(DateTimeOffset? ProximoVencimento, string FluxoId)
{
    private const string SemVencimento = "-";

    public string Chave() =>
        (ProximoVencimento is { } vencimento ? vencimento.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture) : SemVencimento)
        + "|" + FluxoId;

    /// <summary>A posição da chave; <see cref="CursorInvalidoException"/> se ela não é de um cursor desta ordem.</summary>
    public static PosicaoNaAgenda Ler(string chave)
    {
        ArgumentNullException.ThrowIfNull(chave);
        var partes = chave.Split('|', 2);
        if (partes.Length != 2 || partes[1].Length == 0)
        {
            throw new CursorInvalidoException();
        }

        if (partes[0] == SemVencimento)
        {
            return new PosicaoNaAgenda(null, partes[1]);
        }

        return long.TryParse(partes[0], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var ms)
            && ms >= DateTimeOffset.MinValue.ToUnixTimeMilliseconds() && ms <= DateTimeOffset.MaxValue.ToUnixTimeMilliseconds()
            ? new PosicaoNaAgenda(DateTimeOffset.FromUnixTimeMilliseconds(ms), partes[1])
            : throw new CursorInvalidoException();
    }
}
