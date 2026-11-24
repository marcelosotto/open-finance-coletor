namespace OpenFinance.Coletor.Catalogo.Dominio;

/// <summary>
/// Catálogo em memória: operações das specs juntadas à tabela oficial pela chave
/// API + método + caminho. Fica Falho quando falta algo, e então tudo sai desconhecido (princípio IV).
/// </summary>
internal sealed class CatalogoCarregado : ICatalogo
{
    private static readonly EndpointIdentificado Desconhecido = new(
        string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, null, UnknownEndpoint: true);

    private readonly Dictionary<ChaveDaOperacao, ClasseDoEndpoint> _classes;
    private readonly Dictionary<string, ArvoreDeCaminhos> _arvores = new(StringComparer.Ordinal);

    private CatalogoCarregado(
        string commit,
        IReadOnlyList<OperacaoDoCatalogo> operacoes,
        Dictionary<ChaveDaOperacao, ClasseDoEndpoint> classes,
        TimeSpan timeoutComum,
        IReadOnlyList<string> problemas)
    {
        Commit = commit;
        Operacoes = operacoes;
        _classes = classes;
        TimeoutComum = timeoutComum;
        Problemas = problemas;
        if (problemas.Count > 0)
        {
            return;
        }

        foreach (var operacao in operacoes)
        {
            if (!_arvores.TryGetValue(operacao.Prefixo, out var arvore))
            {
                arvore = _arvores[operacao.Prefixo] = new ArvoreDeCaminhos();
            }

            arvore.Adicionar(operacao);
        }
    }

    public string Commit { get; }

    public bool Pronto => Problemas.Count == 0;

    public IReadOnlyList<string> Problemas { get; }

    public IReadOnlyList<OperacaoDoCatalogo> Operacoes { get; }

    public TimeSpan TimeoutComum { get; }

    /// <summary>Normalizador da URL. Só os testes trocam, para provar a garantia G1.</summary>
    internal Func<string?, CaminhoNormalizado?> Normalizador { get; set; } = NormalizadorDeUrl.Normalizar;

    /// <summary>Junta o catálogo compacto e a tabela, e lista o que não fecha (FR-014).</summary>
    public static CatalogoCarregado Criar(CatalogoCompacto compacto, TabelaDeEndpoints tabela)
    {
        var problemas = new List<string>();
        var classes = new Dictionary<ChaveDaOperacao, ClasseDoEndpoint>();
        foreach (var classe in tabela.Endpoints)
        {
            var chave = new ChaveDaOperacao(classe.Contrato, classe.Metodo, classe.Caminho);
            if (!classes.TryAdd(chave, classe))
            {
                problemas.Add($"linha repetida na tabela oficial: {chave}");
            }
        }

        var excluidas = tabela.Excluidas.ToDictionary(e => e.Chave);
        foreach (var exclusao in tabela.Excluidas.Where(e => string.IsNullOrWhiteSpace(e.Motivo)))
        {
            problemas.Add($"exclusão sem motivo: {exclusao.Chave}");
        }

        var operacoes = new List<OperacaoDoCatalogo>();
        var vistas = new HashSet<ChaveDaOperacao>();
        foreach (var compacta in compacto.Operacoes
                     .OrderBy(o => o.Api, StringComparer.Ordinal)
                     .ThenBy(o => o.Caminho, StringComparer.Ordinal)
                     .ThenBy(o => o.Metodo, StringComparer.Ordinal))
        {
            var chave = compacta.Chave;
            if (!vistas.Add(chave))
            {
                problemas.Add($"operação repetida no catálogo: {chave}");
                continue;
            }

            var familia = string.Empty;
            var grupo = string.Empty;
            if (classes.TryGetValue(chave, out var classe))
            {
                familia = classe.Secao;
                grupo = Grupos.De(familia) ?? string.Empty;
                if (grupo.Length == 0)
                {
                    problemas.Add($"seção sem grupo: {familia} ({chave})");
                }
            }
            else if (!excluidas.ContainsKey(chave))
            {
                problemas.Add($"operação sem linha na tabela oficial: {chave}");
            }

            operacoes.Add(new OperacaoDoCatalogo(
                compacta.Api, familia, grupo, compacta.Versao, compacta.VersaoNaUrl, compacta.Metodo, compacta.Prefixo, compacta.Caminho));
        }

        foreach (var chave in classes.Keys)
        {
            if (!vistas.Contains(chave))
            {
                problemas.Add($"linha da tabela oficial sem operação: {chave}");
            }
        }

        return new CatalogoCarregado(
            compacto.Commit, operacoes, classes, TimeSpan.FromSeconds(tabela.TimeoutSegundos), problemas);
    }

    /// <summary>Catálogo vazio e não pronto, para quando os recursos faltam (G8).</summary>
    public static CatalogoCarregado Falho(IReadOnlyList<string> problemas) =>
        new(string.Empty, [], [], TimeSpan.Zero, problemas);

    public ClasseDoEndpoint? ClasseDe(OperacaoDoCatalogo operacao)
    {
        ArgumentNullException.ThrowIfNull(operacao);
        return _classes.GetValueOrDefault(new ChaveDaOperacao(operacao.Api, operacao.Metodo, operacao.Caminho));
    }

    public EndpointIdentificado Identificar(string? metodo, string? url)
    {
        try
        {
            return IdentificarSemProtecao(metodo, url);
        }
#pragma warning disable CA1031 // G1: a identificação nunca lança exceção.
        catch (Exception)
#pragma warning restore CA1031
        {
            return Desconhecido;
        }
    }

    private EndpointIdentificado IdentificarSemProtecao(string? metodo, string? url)
    {
        if (string.IsNullOrWhiteSpace(metodo) || Normalizador(url) is not { } caminho)
        {
            return Desconhecido;
        }

        var versaoLida = EhVersao(caminho.VersaoNaUrl) ? caminho.VersaoNaUrl : string.Empty;
        if (!_arvores.TryGetValue(caminho.Prefixo, out var arvore)
            || arvore.Procurar(metodo.Trim().ToUpperInvariant(), caminho.Segmentos, 2) is not { } operacao)
        {
            return Desconhecido with { ApiVersion = versaoLida };
        }

        var classe = ClasseDe(operacao);
        return new EndpointIdentificado(
            operacao.Endpoint,
            operacao.Api,
            operacao.VersaoNaUrl,
            operacao.Familia,
            operacao.Grupo,
            classe is null ? string.Empty : NomeDaFrequencia(classe.Frequencia),
            classe,
            UnknownEndpoint: false);
    }

    /// <summary>O nome da classe no contrato de envio e na tabela oficial.</summary>
    internal static string NomeDaFrequencia(ClasseDeFrequencia frequencia) => frequencia switch
    {
        ClasseDeFrequencia.Alta => "alta",
        ClasseDeFrequencia.MediaAlta => "media-alta",
        ClasseDeFrequencia.Media => "media",
        _ => "baixa",
    };

    private static bool EhVersao(string segmento) =>
        segmento.Length > 1 && segmento[0] == 'v' && segmento.AsSpan(1).IndexOfAnyExceptInRange('0', '9') < 0;
}
