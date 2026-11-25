using System.Collections.Concurrent;
using System.Text.Json;
using OpenFinance.Coletor.Pseudonimo.Dominio;

namespace OpenFinance.Coletor.Captura.Consentimentos;

/// <summary>O banco e o cliente de um consentimento, já pseudonimizados (RN03a). Sem documento nem conta em claro.</summary>
public sealed record ConsentimentoResolvido(
    string ConsentId,
    Guid ServerOrgId,
    string EndpointUriPrefix,
    string? DocumentHash,
    string? HmacKeyVersion,
    IReadOnlyDictionary<string, string> AccountHashPorConta);

/// <summary>Dado um <c>consentId</c>, quem é o banco e o cliente. A spec 004 entrega a implementação real.</summary>
public interface IRegistroDeConsentimentos
{
    /// <summary>Nulo quando o consentimento é desconhecido.</summary>
    ValueTask<ConsentimentoResolvido?> ResolverAsync(string consentId, CancellationToken cancellationToken);
}

/// <summary>
/// Implementação desta spec: lê os consentimentos de teste de um arquivo, no formato combinado com o
/// Simulator, e pseudonimiza o documento e as contas na carga (research R6). Quando a versão ativa da
/// chave muda, relê a fonte e pseudonimiza de novo: o documento em claro nunca fica guardado.
/// </summary>
public sealed class RegistroDeConsentimentosEmArquivo : IRegistroDeConsentimentos
{
    private readonly Func<string> _fonte;
    private readonly Pseudonimizador _pseudonimizador;
    private readonly Lock _trava = new();
    private Carga _carga;

    private RegistroDeConsentimentosEmArquivo(Func<string> fonte, Pseudonimizador pseudonimizador)
    {
        _fonte = fonte;
        _pseudonimizador = pseudonimizador;
        _carga = Carregar();
    }

    /// <summary>Lê os consentimentos do arquivo indicado.</summary>
    public static RegistroDeConsentimentosEmArquivo DeArquivo(string caminho, Pseudonimizador pseudonimizador)
    {
        ArgumentNullException.ThrowIfNull(pseudonimizador);
        return new(() => File.ReadAllText(caminho), pseudonimizador);
    }

    /// <summary>Lê os consentimentos de um texto JSON.</summary>
    public static RegistroDeConsentimentosEmArquivo DeConteudo(string json, Pseudonimizador pseudonimizador)
    {
        ArgumentNullException.ThrowIfNull(pseudonimizador);
        return new(() => json, pseudonimizador);
    }

    public int Quantidade => Volatile.Read(ref _carga).Consentimentos.Count;

    public ValueTask<ConsentimentoResolvido?> ResolverAsync(string consentId, CancellationToken cancellationToken)
    {
        var carga = Volatile.Read(ref _carga);
        if (!string.Equals(carga.Versao, _pseudonimizador.VersaoAtiva, StringComparison.Ordinal))
        {
            lock (_trava)
            {
                carga = _carga;
                if (!string.Equals(carga.Versao, _pseudonimizador.VersaoAtiva, StringComparison.Ordinal))
                {
                    carga = Carregar();
                    Volatile.Write(ref _carga, carga);
                }
            }
        }

        return ValueTask.FromResult(carga.Consentimentos.GetValueOrDefault(consentId));
    }

    private Carga Carregar()
    {
        var versao = _pseudonimizador.VersaoAtiva;
        return new Carga(versao, new Dictionary<string, ConsentimentoResolvido>(Ler(_fonte(), _pseudonimizador), StringComparer.Ordinal));
    }

    private sealed record Carga(string Versao, IReadOnlyDictionary<string, ConsentimentoResolvido> Consentimentos);

    private static IEnumerable<KeyValuePair<string, ConsentimentoResolvido>> Ler(string json, Pseudonimizador pseudonimizador)
    {
        using var documento = JsonDocument.Parse(json);
        foreach (var item in documento.RootElement.GetProperty("consentimentos").EnumerateArray())
        {
            var consentId = item.GetProperty("consentId").GetString()!;
            var pseudonimo = pseudonimizador.Documento(item.GetProperty("documento").GetString());
            var contas = new Dictionary<string, string>(StringComparer.Ordinal);
            if (item.TryGetProperty("contas", out var lista))
            {
                foreach (var conta in lista.EnumerateArray())
                {
                    var hash = pseudonimizador.Conta(
                        conta.GetProperty("compeCode").GetString(),
                        conta.TryGetProperty("branchCode", out var agencia) ? agencia.GetString() : null,
                        conta.GetProperty("number").GetString(),
                        conta.GetProperty("checkDigit").GetString());
                    if (hash is not null)
                    {
                        contas[conta.GetProperty("accountId").GetString()!] = hash.Hash;
                    }
                }
            }

            yield return new(consentId, new ConsentimentoResolvido(
                consentId,
                item.GetProperty("serverOrgId").GetGuid(),
                item.GetProperty("endpointUriPrefix").GetString()!,
                pseudonimo?.Hash,
                pseudonimo?.Versao,
                contas));
        }
    }
}

/// <summary>
/// Guarda por 5 minutos os consentimentos resolvidos, para não consultar a fonte a cada chamada (research R6).
/// Um consentimento desconhecido não fica guardado, e um guardado com outra versão da chave é consultado de novo.
/// </summary>
public sealed class RegistroComCache(IRegistroDeConsentimentos fonte, TimeProvider relogio, Func<string?>? versaoAtiva = null) : IRegistroDeConsentimentos
{
    public static readonly TimeSpan Validade = TimeSpan.FromMinutes(5);

    private readonly ConcurrentDictionary<string, (ConsentimentoResolvido Consentimento, DateTimeOffset Ate)> _guardados = new(StringComparer.Ordinal);

    public async ValueTask<ConsentimentoResolvido?> ResolverAsync(string consentId, CancellationToken cancellationToken)
    {
        var agora = relogio.GetUtcNow();
        if (_guardados.TryGetValue(consentId, out var guardado) && guardado.Ate > agora
            && (versaoAtiva is null || guardado.Consentimento.HmacKeyVersion is null
                || string.Equals(guardado.Consentimento.HmacKeyVersion, versaoAtiva(), StringComparison.Ordinal)))
        {
            return guardado.Consentimento;
        }

        var resolvido = await fonte.ResolverAsync(consentId, cancellationToken).ConfigureAwait(false);
        if (resolvido is null)
        {
            _guardados.TryRemove(consentId, out _);
            return null;
        }

        _guardados[consentId] = (resolvido, agora + Validade);
        return resolvido;
    }
}
