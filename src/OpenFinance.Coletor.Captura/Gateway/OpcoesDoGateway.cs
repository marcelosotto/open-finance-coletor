namespace OpenFinance.Coletor.Captura.Gateway;

/// <summary>A seção <c>Coletor:Gateway</c> (contracts/interface-do-gateway.md).</summary>
public sealed class OpcoesDoGateway
{
    public const string Secao = "Coletor:Gateway";

    /// <summary>O teto da cópia de um corpo de erro, só para ler o <c>errorCodes</c>.</summary>
    public const int TetoDoCorpoDeErro = 64 * 1024;

    public string Prefixo { get; set; } = "/gateway";

    public OpcoesDoProxy Proxy { get; set; } = new();

    /// <summary>Até os cabeçalhos da resposta, e também o maior intervalo sem nenhum byte do corpo.</summary>
    public TimeSpan TimeoutDoProxy { get; set; } = TimeSpan.FromSeconds(15);

    public int LimiteDaFila { get; set; } = 10_000;

    /// <summary>O teto da cópia para o MQD. Vazio usa o de <c>Coletor:Envio:TetoDoCorpo</c>.</summary>
    public long? TetoDoCorpo { get; set; }

    /// <summary>
    /// De onde o gateway lê os consentimentos: <c>base</c>, a base de consentimentos da spec 004 (padrão), ou
    /// <c>arquivo</c>, o arquivo de teste da spec 003, só para testes (FR-009).
    /// </summary>
    public string FonteDosConsentimentos { get; set; } = FonteBase;

    public const string FonteBase = "base";
    public const string FonteArquivo = "arquivo";

    public string ArquivoDeConsentimentos { get; set; } = "config/consentimentos-de-teste.json";

    /// <summary>A organização da própria instituição, para o <c>clientOrgId</c>.</summary>
    public Guid ClientOrgId { get; set; }

    /// <summary>O software statement da instituição, para o <c>clientSSId</c>.</summary>
    public Guid ClientSSId { get; set; }

    /// <summary>Quantos leitores processam a fila de registros.</summary>
    public int Processadores { get; set; } = 1;

    /// <summary>Os problemas desta configuração, com o nome de cada campo. Vazio quando serve.</summary>
    public IReadOnlyList<string> Validar()
    {
        var falhas = new List<string>();
        if (Proxy.Url is null || !Proxy.Url.IsAbsoluteUri || (Proxy.Url.Scheme != Uri.UriSchemeHttp && Proxy.Url.Scheme != Uri.UriSchemeHttps))
        {
            falhas.Add("Coletor:Gateway:Proxy:Url é obrigatória no papel gateway, com http ou https.");
        }

        if (string.IsNullOrWhiteSpace(Prefixo) || !Prefixo.StartsWith('/'))
        {
            falhas.Add("Coletor:Gateway:Prefixo precisa começar por /.");
        }

        if (TimeoutDoProxy <= TimeSpan.Zero)
        {
            falhas.Add("Coletor:Gateway:TimeoutDoProxy precisa ser positivo.");
        }

        if (LimiteDaFila < 1)
        {
            falhas.Add("Coletor:Gateway:LimiteDaFila precisa ser ao menos 1.");
        }

        if (TetoDoCorpo is < 1)
        {
            falhas.Add("Coletor:Gateway:TetoDoCorpo precisa ser positivo.");
        }

        if (FonteDosConsentimentos is not (FonteBase or FonteArquivo))
        {
            falhas.Add("Coletor:Gateway:FonteDosConsentimentos é base ou arquivo.");
        }

        if (ClientOrgId == Guid.Empty)
        {
            falhas.Add("Coletor:Gateway:ClientOrgId é obrigatório.");
        }

        if (ClientSSId == Guid.Empty)
        {
            falhas.Add("Coletor:Gateway:ClientSSId é obrigatório.");
        }

        if (Processadores < 1)
        {
            falhas.Add("Coletor:Gateway:Processadores precisa ser ao menos 1.");
        }

        return falhas;
    }
}

/// <summary>O proxy do fornecedor de Open Finance; no local, o Simulator ou o proxy falso.</summary>
public sealed class OpcoesDoProxy
{
    public Uri? Url { get; set; }
}
