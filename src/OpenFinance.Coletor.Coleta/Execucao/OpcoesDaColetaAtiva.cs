namespace OpenFinance.Coletor.Coleta.Execucao;

/// <summary>A seção <c>Coletor:Coleta</c> (contracts/interfaces-da-coleta-ativa.md).</summary>
public sealed class OpcoesDaColetaAtiva
{
    public const string Secao = "Coletor:Coleta";

    public OpcoesDoProxyDaColeta Proxy { get; set; } = new();

    /// <summary>A organização da instituição, para o <c>clientOrgId</c> dos eventos.</summary>
    public Guid ClientOrgId { get; set; }

    /// <summary>O software statement da instituição, para o <c>clientSSId</c>.</summary>
    public Guid ClientSSId { get; set; }

    public double FracaoDoTpm { get; set; } = 0.9;

    public OpcoesDoFreio Freio { get; set; } = new();

    public OpcoesDosTetos Cota { get; set; } = new();

    public OpcoesDaPaginacao Paginacao { get; set; } = new();

    public OpcoesDoAceite Aceite { get; set; } = new();

    /// <summary>Versões desligadas para a coleta, como <c>accounts:v1</c> (RN92).</summary>
    public IList<string> VersoesDesligadas { get; } = [];

    /// <summary>O timeout oficial de cada chamada (RN39).</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>O teto de leitura de uma página.</summary>
    public long TetoDaPagina { get; set; } = 16 * 1024 * 1024;

    public IReadOnlyList<string> Validar()
    {
        var falhas = new List<string>();
        if (Proxy.Url is null || !Proxy.Url.IsAbsoluteUri)
        {
            falhas.Add($"{Secao}:Proxy:Url é obrigatória para a coleta.");
        }

        if (string.IsNullOrWhiteSpace(Proxy.Token) && (Proxy.OAuth2.Url is null || string.IsNullOrWhiteSpace(Proxy.OAuth2.ClientId)))
        {
            falhas.Add($"{Secao}:Proxy:Token ou {Secao}:Proxy:OAuth2 (Url e ClientId) é obrigatório.");
        }

        if (ClientOrgId == Guid.Empty || ClientSSId == Guid.Empty)
        {
            falhas.Add($"{Secao}:ClientOrgId e {Secao}:ClientSSId são obrigatórios.");
        }

        if (FracaoDoTpm is <= 0 or > 1 || Freio.Fator is <= 0 or > 1)
        {
            falhas.Add($"{Secao}:FracaoDoTpm e {Secao}:Freio:Fator vão de 0 a 1.");
        }

        if (Cota.TetoDaColeta is <= 0 or > 1 || Cota.TetoDaInstituicao is <= 0 or > 1)
        {
            falhas.Add($"{Secao}:Cota:TetoDaColeta e TetoDaInstituicao vão de 0 a 1.");
        }

        if (Paginacao.Repeticoes is < 0 or > 10 || Paginacao.Teto <= TimeSpan.Zero || Aceite.Prazo <= TimeSpan.Zero || Timeout <= TimeSpan.Zero)
        {
            falhas.Add($"{Secao}: Paginacao, Aceite e Timeout precisam de valores positivos.");
        }

        return falhas;
    }
}

public sealed class OpcoesDoProxyDaColeta
{
    public Uri? Url { get; set; }

    /// <summary>O token fixo do ambiente local. Nunca usar fora dele.</summary>
    public string? Token { get; set; }

    public OpcoesDoOAuth2 OAuth2 { get; set; } = new();

    public override string ToString() => $"OpcoesDoProxyDaColeta {{ Url = {Url} }}";
}

public sealed class OpcoesDoOAuth2
{
    public Uri? Url { get; set; }

    public string? ClientId { get; set; }

    public string? ClientSecret { get; set; }

    /// <summary>Renova quando falta esta fração da validade.</summary>
    public double RenovarCom { get; set; } = 0.1;

    public override string ToString() => $"OpcoesDoOAuth2 {{ Url = {Url}, ClientId = {ClientId} }}";
}

public sealed class OpcoesDoFreio
{
    public double Fator { get; set; } = 0.5;

    public TimeSpan Duracao { get; set; } = TimeSpan.FromMinutes(5);
}

public sealed class OpcoesDosTetos
{
    public double TetoDaColeta { get; set; } = 0.2;

    public double TetoDaInstituicao { get; set; } = 0.7;
}

public sealed class OpcoesDaPaginacao
{
    public TimeSpan Teto { get; set; } = TimeSpan.FromMinutes(50);

    public int Repeticoes { get; set; } = 3;

    public TimeSpan EsperaInicial { get; set; } = TimeSpan.FromSeconds(1);
}

public sealed class OpcoesDoAceite
{
    public TimeSpan Prazo { get; set; } = TimeSpan.FromMinutes(15);

    public TimeSpan Intervalo { get; set; } = TimeSpan.FromSeconds(2);
}
