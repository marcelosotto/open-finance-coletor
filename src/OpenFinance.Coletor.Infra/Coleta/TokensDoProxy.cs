using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using OpenFinance.Coletor.Coleta.Execucao;

namespace OpenFinance.Coletor.Infra.Coleta;

/// <summary>O token fixo do ambiente local, que o proxy do Simulator aceita. Nunca usar fora dele.</summary>
public sealed class TokenFixo(string token) : ITokenDoProxy
{
    public ValueTask<string> ObterAsync(CancellationToken cancellationToken) => ValueTask.FromResult(token);

    public ValueTask InvalidarAsync(string token, CancellationToken cancellationToken) => ValueTask.CompletedTask;

    public override string ToString() => "TokenFixo";
}

/// <summary>
/// O token do proxy por OAuth2 (research R4, Q21): <c>client_credentials</c>, reutilizado até faltar
/// <see cref="OpcoesDoOAuth2.RenovarCom"/> da validade e renovado pelo <c>refresh_token</c> quando o servidor devolve
/// um. Uma renovação por vez; o token e o refresh ficam só em memória e nunca são logados.
/// </summary>
public sealed class TokenOAuth2(HttpClient cliente, OpcoesDaColetaAtiva opcoes, TimeProvider relogio) : ITokenDoProxy, IDisposable
{
    private readonly SemaphoreSlim _renovacao = new(1, 1);
    private Sessao? _sessao;

    public async ValueTask<string> ObterAsync(CancellationToken cancellationToken)
    {
        if (Volatile.Read(ref _sessao) is { } atual && !atual.PertoDeVencer(relogio.GetUtcNow()))
        {
            return atual.Token;
        }

        await _renovacao.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var sessao = Volatile.Read(ref _sessao);
            if (sessao is not null && !sessao.PertoDeVencer(relogio.GetUtcNow()))
            {
                return sessao.Token;
            }

            var nova = sessao?.Refresh is { } refresh
                ? await PedirAsync([new("grant_type", "refresh_token"), new("refresh_token", refresh)], cancellationToken).ConfigureAwait(false)
                  ?? await PedirAsync(Credenciais(), cancellationToken).ConfigureAwait(false)
                : await PedirAsync(Credenciais(), cancellationToken).ConfigureAwait(false);
            Volatile.Write(ref _sessao, nova ?? throw new InvalidOperationException("o emissor do token do proxy recusou as credenciais."));
            return nova.Token;
        }
        finally
        {
            _renovacao.Release();
        }
    }

    public ValueTask InvalidarAsync(string token, CancellationToken cancellationToken)
    {
        if (Volatile.Read(ref _sessao) is { } atual && atual.Token == token)
        {
            Interlocked.CompareExchange(ref _sessao, null, atual);
        }

        return ValueTask.CompletedTask;
    }

    public void Dispose() => _renovacao.Dispose();

    public override string ToString() => "TokenOAuth2";

    private List<KeyValuePair<string, string>> Credenciais() =>
    [
        new("grant_type", "client_credentials"),
        new("client_id", opcoes.Proxy.OAuth2.ClientId ?? string.Empty),
        new("client_secret", opcoes.Proxy.OAuth2.ClientSecret ?? string.Empty),
    ];

    private async Task<Sessao?> PedirAsync(IEnumerable<KeyValuePair<string, string>> campos, CancellationToken cancellationToken)
    {
        using var conteudo = new FormUrlEncodedContent(campos);
        using var resposta = await cliente.PostAsync(opcoes.Proxy.OAuth2.Url, conteudo, cancellationToken).ConfigureAwait(false);
        if (!resposta.IsSuccessStatusCode)
        {
            return null;
        }

        await using var corpo = await resposta.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var json = await JsonDocument.ParseAsync(corpo, cancellationToken: cancellationToken).ConfigureAwait(false);
        var raiz = json.RootElement;
        if (!raiz.TryGetProperty("access_token", out var acesso) || acesso.GetString() is not { Length: > 0 } token)
        {
            return null;
        }

        var validade = raiz.TryGetProperty("expires_in", out var expira) && expira.TryGetInt32(out var segundos) ? TimeSpan.FromSeconds(segundos) : TimeSpan.FromMinutes(5);
        var refresh = raiz.TryGetProperty("refresh_token", out var r) ? r.GetString() : null;
        var agora = relogio.GetUtcNow();
        return new Sessao(token, refresh, agora + validade, agora + (validade * (1 - opcoes.Proxy.OAuth2.RenovarCom)));
    }

    private sealed record Sessao(string Token, string? Refresh, DateTimeOffset VenceEm, DateTimeOffset RenovarEm)
    {
        public bool PertoDeVencer(DateTimeOffset agora) => agora >= RenovarEm;

        public override string ToString() => $"Sessao {{ VenceEm = {VenceEm:O} }}";
    }
}
