using System.Text;
using OpenFinance.Coletor.Contrato;
using OpenFinance.Coletor.Contrato.Eventos;

namespace OpenFinance.Coletor.Testes.Compartilhado;

/// <summary>
/// Eventos de exemplo da Instituição A chamando o Banco Estável (princípio X). Compartilhado pelos
/// projetos de teste por link.
/// </summary>
internal static class Exemplos
{
    public static readonly Guid InstituicaoA = new("aaaaaaaa-1111-4111-8111-111111111111");
    public static readonly Guid BancoEstavel = new("bbbbbbbb-2222-4222-8222-222222222222");
    public static readonly Guid SoftwareDaInstituicaoA = new("cccccccc-3333-4333-8333-333333333333");
    public static readonly DateTimeOffset Instante = new(2026, 11, 24, 10, 0, 0, 123, TimeSpan.Zero);

    public const string Ambiente = "teste";
    public const string Produtor = "coletor/0.2.0/teste";

    public static ChamadaCapturada Chamada(Guid? captureId = null, string? correlationId = null, int statusCode = 200) => new()
    {
        EventId = IdDoEvento.De(TiposDeEvento.ChamadaCapturada, captureId ?? Guid.NewGuid()),
        Source = correlationId is null ? Origens.Trafego : Origens.Coleta,
        Environment = Ambiente,
        Producer = Produtor,
        ProducedAt = Instante,
        Role = Papeis.Client,
        FapiInteractionId = Guid.NewGuid(),
        ReceivedFapiInteractionId = Guid.NewGuid().ToString("D"),
        CorrelationId = correlationId,
        ClientOrgId = InstituicaoA,
        ClientSSId = SoftwareDaInstituicaoA,
        ServerOrgId = BancoEstavel,
        Endpoint = "/open-banking/accounts/v2/accounts",
        Path = "/open-banking/accounts/v2/accounts",
        ApiVersion = "v2",
        Family = "Contas",
        FrequencyClass = "Alta",
        HttpMethod = "GET",
        EndpointUriPrefix = "https://srv.exemplo",
        StatusCode = statusCode,
        Outcome = Desfechos.Response,
        Timestamp = Instante,
        ProcessTimespan = 320,
        TimeToFirstByte = 100,
        ResponseBytes = 1024,
    };

    public static RespostaCapturada Resposta(Guid? captureId = null, string? correlationId = null, int page = 1, string corpo = """{"data":[]}""") => new RespostaCapturada
    {
        EventId = IdDoEvento.De(TiposDeEvento.RespostaCapturada, captureId ?? Guid.NewGuid()),
        Source = correlationId is null ? Origens.Trafego : Origens.Coleta,
        Environment = Ambiente,
        Producer = Produtor,
        ProducedAt = Instante,
        Role = Papeis.Client,
        FapiInteractionId = Guid.NewGuid(),
        ReceivedFapiInteractionId = Guid.NewGuid().ToString("D"),
        CorrelationId = correlationId,
        ClientOrgId = InstituicaoA,
        ServerOrgId = BancoEstavel,
        Endpoint = "/open-banking/accounts/v2/accounts/{accountId}/transactions",
        ApiVersion = "v2",
        Family = "Contas",
        FrequencyClass = "Alta",
        HttpMethod = "GET",
        StatusCode = 200,
        Timestamp = Instante,
        Query = $"page={page}&page-size=1000",
        Page = page,
    }.ComCorpo(Encoding.UTF8.GetBytes(corpo), 4 * 1024 * 1024);

    public static PaginacaoConcluida Paginacao(string correlationId, int paginas = 3) => new()
    {
        EventId = IdDoEvento.DaPaginacao(correlationId),
        Source = Origens.Coleta,
        Environment = Ambiente,
        Producer = Produtor,
        ProducedAt = Instante,
        CorrelationId = correlationId,
        ServerOrgId = BancoEstavel,
        Endpoint = "/open-banking/accounts/v2/accounts/{accountId}/transactions",
        ApiVersion = "v2",
        Family = "Contas",
        FirstFapiInteractionId = Guid.NewGuid(),
        Pages = [.. Enumerable.Range(1, paginas).Select(p => new PaginaDaConsulta
        {
            Page = p,
            FapiInteractionId = Guid.NewGuid(),
            Records = 2,
            TotalRecordsDeclared = paginas * 2,
            TotalPagesDeclared = paginas,
            RecordIds = [$"t-{p}-1", $"t-{p}-2"],
        })],
    };

    /// <summary>Um corpo JSON de transações com cerca de <paramref name="kb"/> KB.</summary>
    public static string CorpoDeTransacoes(int kb)
    {
        var construtor = new StringBuilder("""{"data":[""");
        var i = 0;
        while (construtor.Length < kb * 1024)
        {
            if (i > 0)
            {
                construtor.Append(',');
            }

            construtor.Append(System.Globalization.CultureInfo.InvariantCulture, $$"""{"transactionId":"t-{{i}}","amount":"{{i}}.00","creditDebitType":"DEBITO"}""");
            i++;
        }

        construtor.Append("""],"links":{"self":"https://srv.exemplo/x"},"meta":{"totalRecords":1}}""");
        return construtor.ToString();
    }
}
