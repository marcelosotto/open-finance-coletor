namespace OpenFinance.Coletor.Catalogo;

/// <summary>
/// Catálogo das operações Open Finance, saído das specs oficiais fixadas por commit (RN90, ADR-008).
/// </summary>
public interface ICatalogo
{
    /// <summary>Commit das specs oficiais de onde o catálogo saiu.</summary>
    string Commit { get; }

    /// <summary>Verdadeiro quando o catálogo carregou sem problema.</summary>
    bool Pronto { get; }

    /// <summary>Problemas da carga. Vazio quando <see cref="Pronto"/>.</summary>
    IReadOnlyList<string> Problemas { get; }

    /// <summary>Operações das specs fixadas, ordenadas por API, caminho e método.</summary>
    IReadOnlyList<OperacaoDoCatalogo> Operacoes { get; }

    /// <summary>Timeout comum da tabela oficial (15 s).</summary>
    TimeSpan TimeoutComum { get; }

    /// <summary>
    /// Transforma método e URL no template oficial (RN04). Nunca lança exceção: o que não está no
    /// catálogo sai com <see cref="EndpointIdentificado.UnknownEndpoint"/> verdadeiro.
    /// </summary>
    EndpointIdentificado Identificar(string? metodo, string? url);

    /// <summary>Classe de frequência e limites da operação, ou nulo se ela está nas exclusões.</summary>
    ClasseDoEndpoint? ClasseDe(OperacaoDoCatalogo operacao);
}

/// <summary>Uma operação de uma spec fixada.</summary>
/// <param name="Api">Identificador da API no travamento, como <c>accounts</c>.</param>
/// <param name="Familia">Seção da tabela oficial, como <c>Contas</c>.</param>
/// <param name="Grupo">Agrupamento do portal oficial, como <c>Operações de Crédito</c>.</param>
/// <param name="Versao">Versão completa da spec, como <c>2.5.1</c>.</param>
/// <param name="VersaoNaUrl">Versão no caminho, como <c>v2</c>.</param>
/// <param name="Metodo">Método HTTP em maiúsculas.</param>
/// <param name="Prefixo">Caminho do servidor da spec, como <c>/open-banking/accounts/v2</c>.</param>
/// <param name="Caminho">Template da spec, como <c>/accounts/{accountId}</c>.</param>
public sealed record OperacaoDoCatalogo(
    string Api,
    string Familia,
    string Grupo,
    string Versao,
    string VersaoNaUrl,
    string Metodo,
    string Prefixo,
    string Caminho)
{
    /// <summary>O endpoint do contrato de envio: prefixo mais caminho.</summary>
    public string Endpoint => Prefixo + Caminho;
}

/// <summary>Classe de frequência da tabela oficial.</summary>
public enum ClasseDeFrequencia
{
    Alta,
    MediaAlta,
    Media,
    Baixa,
}

/// <summary>TPM de um endpoint na tabela oficial.</summary>
public abstract record Tpm
{
    private Tpm()
    {
    }

    /// <summary>Verdadeiro quando o TPM depende da quantidade de consentimentos ativos.</summary>
    public bool DependeDosConsentimentosAtivos => this is FaixaQca;

    /// <summary>TPM com valor fixo.</summary>
    public sealed record Fixo(int Valor) : Tpm;

    /// <summary>TPM "Faixa QCA": o cálculo fica para a spec 005.</summary>
    public sealed record FaixaQca : Tpm;

    /// <summary>A tabela não define TPM para o endpoint.</summary>
    public sealed record NaoDefinido : Tpm;
}

/// <summary>Uma linha da tabela oficial (RN91).</summary>
public sealed record ClasseDoEndpoint(
    string Contrato,
    string Secao,
    string Metodo,
    string Caminho,
    ClasseDeFrequencia Frequencia,
    int SlaMs,
    Tpm Tpm,
    int? LimiteMensal);

/// <summary>Resultado da identificação, com os nomes do contrato de envio.</summary>
public sealed record EndpointIdentificado(
    string Endpoint,
    string Api,
    string ApiVersion,
    string Family,
    string Group,
    string FrequencyClass,
    ClasseDoEndpoint? Classe,
    bool UnknownEndpoint);
