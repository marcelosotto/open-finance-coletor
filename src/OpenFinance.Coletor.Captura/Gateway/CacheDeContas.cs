using System.Collections.Concurrent;
using System.Text.Json;
using OpenFinance.Coletor.Pseudonimo.Dominio;

namespace OpenFinance.Coletor.Captura.Gateway;

/// <summary>
/// Aprende <c>accountId</c> → <c>accountHash</c> das respostas 2XX de <c>GET /accounts/v{n}/accounts</c> e
/// <c>GET /accounts/v{n}/accounts/{accountId}</c> (research R8). TTL de 24 h e teto de entradas. Guarda só o
/// pseudônimo: o número da conta lido do corpo é descartado logo depois do cálculo.
/// </summary>
public sealed class CacheDeContas(Pseudonimizador pseudonimizador, TimeProvider relogio, int teto = CacheDeContas.TetoPadrao)
{
    public const int TetoPadrao = 100_000;

    public static readonly TimeSpan Validade = TimeSpan.FromHours(24);

    private readonly ConcurrentDictionary<string, (string Hash, DateTimeOffset Ate)> _contas = new(StringComparer.Ordinal);

    public int Quantidade => _contas.Count;

    /// <summary>O pseudônimo da conta no banco, ou nulo.</summary>
    public string? Buscar(Guid serverOrgId, string accountId)
    {
        if (_contas.TryGetValue(Chave(serverOrgId, accountId), out var guardada))
        {
            if (guardada.Ate > relogio.GetUtcNow())
            {
                return guardada.Hash;
            }

            _contas.TryRemove(Chave(serverOrgId, accountId), out _);
        }

        return null;
    }

    /// <summary>Lê o corpo de uma resposta e guarda as contas, quando a rota e o status servem. Nunca lança.</summary>
    public void Aprender(Guid serverOrgId, string metodo, string rota, int? status, ReadOnlySpan<byte> corpo)
    {
        if (!string.Equals(metodo, "GET", StringComparison.OrdinalIgnoreCase) || status is not (>= 200 and <= 299) || corpo.IsEmpty)
        {
            return;
        }

        var partes = rota.Split('/');
        if (partes.Length is not (5 or 6) || partes[1] != "open-banking" || partes[2] != "accounts" || partes[4] != "accounts"
            || partes[3].Length < 2 || partes[3][0] != 'v')
        {
            return;
        }

        try
        {
            var leitor = new Utf8JsonReader(corpo);
            using var documento = JsonDocument.ParseValue(ref leitor);
            if (!documento.RootElement.TryGetProperty("data", out var dados))
            {
                return;
            }

            if (partes.Length == 6 && dados.ValueKind == JsonValueKind.Object)
            {
                Guardar(serverOrgId, Uri.UnescapeDataString(partes[5]), dados);
            }
            else if (partes.Length == 5 && dados.ValueKind == JsonValueKind.Array)
            {
                foreach (var conta in dados.EnumerateArray())
                {
                    if (conta.ValueKind == JsonValueKind.Object && Texto(conta, "accountId") is { } id)
                    {
                        Guardar(serverOrgId, id, conta);
                    }
                }
            }
        }
        catch (JsonException)
        {
            // Corpo que não é JSON: nada a aprender.
        }
    }

    private static string Chave(Guid serverOrgId, string accountId) => string.Concat(serverOrgId.ToString("N"), "|", accountId);

    private static string? Texto(JsonElement objeto, string nome) =>
        objeto.TryGetProperty(nome, out var valor) && valor.ValueKind == JsonValueKind.String ? valor.GetString() : null;

    private void Guardar(Guid serverOrgId, string accountId, JsonElement conta)
    {
        var hash = pseudonimizador.Conta(Texto(conta, "compeCode"), Texto(conta, "branchCode"), Texto(conta, "number"), Texto(conta, "checkDigit"));
        if (hash is null || string.IsNullOrEmpty(accountId))
        {
            return;
        }

        var agora = relogio.GetUtcNow();
        if (_contas.Count >= teto)
        {
            foreach (var (chave, guardada) in _contas)
            {
                if (guardada.Ate <= agora)
                {
                    _contas.TryRemove(chave, out _);
                }
            }

            if (_contas.Count >= teto)
            {
                return;
            }
        }

        _contas[Chave(serverOrgId, accountId)] = (hash.Hash, agora + Validade);
    }
}
