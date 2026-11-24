namespace OpenFinance.Coletor.Catalogo.Dominio;

/// <summary>
/// Árvore de segmentos de um prefixo (research R5). Montada uma vez na carga e só lida depois.
/// Em cada nível, o segmento literal é tentado antes do parâmetro (FR-009).
/// </summary>
internal sealed class ArvoreDeCaminhos
{
    private readonly No _raiz = new();

    public void Adicionar(OperacaoDoCatalogo operacao)
    {
        var no = _raiz;
        foreach (var segmento in operacao.Caminho.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            no = EhParametro(segmento)
                ? no.Parametro ??= new No()
                : no.Literais.TryGetValue(segmento, out var filho) ? filho : no.Literais[segmento] = new No();
        }

        no.PorMetodo[operacao.Metodo] = operacao;
    }

    /// <summary>A operação do método e dos segmentos, ou nula.</summary>
    public OperacaoDoCatalogo? Procurar(string metodo, IReadOnlyList<string> segmentos, int inicio) =>
        Procurar(_raiz, metodo, segmentos, inicio);

    private static OperacaoDoCatalogo? Procurar(No no, string metodo, IReadOnlyList<string> segmentos, int indice)
    {
        if (indice == segmentos.Count)
        {
            return no.PorMetodo.GetValueOrDefault(metodo);
        }

        if (no.Literais.TryGetValue(segmentos[indice], out var literal)
            && Procurar(literal, metodo, segmentos, indice + 1) is { } achada)
        {
            return achada;
        }

        return no.Parametro is null ? null : Procurar(no.Parametro, metodo, segmentos, indice + 1);
    }

    private static bool EhParametro(string segmento) =>
        segmento.StartsWith('{') && segmento.EndsWith('}');

    private sealed class No
    {
        public Dictionary<string, No> Literais { get; } = new(StringComparer.Ordinal);

        public No? Parametro { get; set; }

        public Dictionary<string, OperacaoDoCatalogo> PorMetodo { get; } = new(StringComparer.Ordinal);
    }
}
