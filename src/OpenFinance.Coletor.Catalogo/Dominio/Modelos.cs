namespace OpenFinance.Coletor.Catalogo.Dominio;

/// <summary>Operação do catálogo compacto, como sai da ferramenta de build.</summary>
internal sealed record OperacaoCompacta(
    string Api,
    string Versao,
    string VersaoNaUrl,
    string Metodo,
    string Prefixo,
    string Caminho)
{
    public ChaveDaOperacao Chave => new(Api, Metodo, Caminho);
}

/// <summary>Conteúdo do <c>catalogo.json</c> embutido.</summary>
internal sealed record CatalogoCompacto(
    string Repositorio,
    string Commit,
    IReadOnlyList<OperacaoCompacta> Operacoes);

/// <summary>Chave que liga a operação à linha da tabela: API, método e caminho.</summary>
internal readonly record struct ChaveDaOperacao(string Api, string Metodo, string Caminho)
{
    public override string ToString() => $"{Metodo} {Api}{Caminho}";
}

/// <summary>Operação deixada fora da comparação com a tabela, com motivo (FR-014).</summary>
internal sealed record Exclusao(ChaveDaOperacao Chave, string Motivo);

/// <summary>Conteúdo do <c>config/tabela-de-endpoints.json</c>.</summary>
internal sealed record TabelaDeEndpoints(
    string Fonte,
    int TimeoutSegundos,
    int Tps,
    IReadOnlyList<ClasseDoEndpoint> Endpoints,
    IReadOnlyList<Exclusao> Excluidas);
