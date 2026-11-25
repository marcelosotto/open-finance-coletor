using System.Globalization;
using System.Text.Json;
using OpenFinance.Coletor.Catalogo;
using OpenFinance.Coletor.Coleta.Execucao;
using OpenFinance.Coletor.Coleta.Operacao;
using OpenFinance.Coletor.Dominio.Coleta;

namespace OpenFinance.Coletor.Infra.Coleta;

/// <summary>
/// Confere o consentimento na transmissora antes de reativar um fluxo bloqueado (RN55, research R7):
/// <c>GET /consents/{consentId}</c> pelo proxy, com o token do proxy e a ficha de TPM, na maior versão do catálogo.
/// Sem resposta válida, devolve nulo e a reativação daquele fluxo é recusada.
/// </summary>
public sealed class ConsentimentoNaTransmissora(
    IClienteDoProxy proxy, ITokenDoProxy token, ILimiteDeTrafego trafego, ICatalogo catalogo) : IConsentimentoNaTransmissora
{
    public const int TpmPadrao = 1_000;

    public async Task<string?> EstadoAsync(string consentId, string transmissora, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(consentId);
        if (Operacao() is not { } operacao)
        {
            return null;
        }

        var tpm = catalogo.ClasseDe(operacao)?.Tpm is Tpm.Fixo fixo ? fixo.Valor : TpmPadrao;
        await trafego.PegarFichaAsync(transmissora, operacao.Endpoint, tpm, cancellationToken).ConfigureAwait(false);
        var valor = await token.ObterAsync(cancellationToken).ConfigureAwait(false);
        var caminho = RotasDaColeta.Preencher(operacao.Endpoint, "consentId", consentId);
        var resposta = await proxy.ChamarAsync(new RequisicaoAoProxy(consentId, caminho, valor, Guid.NewGuid()), cancellationToken).ConfigureAwait(false);
        return resposta.Status is >= 200 and < 300 ? Estado(resposta.Corpo) : null;
    }

    internal static string? Estado(ReadOnlyMemory<byte> corpo)
    {
        try
        {
            using var documento = JsonDocument.Parse(corpo);
            return documento.RootElement.ValueKind == JsonValueKind.Object
                && documento.RootElement.TryGetProperty("data", out var dados)
                && dados.ValueKind == JsonValueKind.Object
                && dados.TryGetProperty("status", out var status)
                && status.ValueKind == JsonValueKind.String
                ? status.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private OperacaoDoCatalogo? Operacao()
    {
        OperacaoDoCatalogo? melhor = null;
        foreach (var operacao in catalogo.Operacoes)
        {
            if (operacao is { Api: "consents", Caminho: "/consents/{consentId}", Metodo: "GET" }
                && (melhor is null || Numero(operacao.VersaoNaUrl) > Numero(melhor.VersaoNaUrl)))
            {
                melhor = operacao;
            }
        }

        return melhor;
    }

    private static int Numero(string versao) =>
        int.TryParse(versao.TrimStart('v', 'V'), NumberStyles.None, CultureInfo.InvariantCulture, out var numero) ? numero : 0;
}
