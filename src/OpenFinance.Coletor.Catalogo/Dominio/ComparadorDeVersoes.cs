using System.Text;

namespace OpenFinance.Coletor.Catalogo.Dominio;

/// <summary>Operação presente nos dois commits, com a versão e o prefixo de antes e de depois.</summary>
internal sealed record OperacaoAlterada(OperacaoCompacta Antes, OperacaoCompacta Depois);

/// <summary>Operações novas, alteradas e removidas entre dois commits (FR-006, UC11).</summary>
internal sealed record DiferencaEntreVersoes(
    string CommitBase,
    string CommitNovo,
    IReadOnlyList<OperacaoCompacta> Novas,
    IReadOnlyList<OperacaoAlterada> Alteradas,
    IReadOnlyList<OperacaoCompacta> Removidas)
{
    public bool TemMudancas => Novas.Count + Alteradas.Count + Removidas.Count > 0;

    /// <summary>O relatório em Markdown para o resumo do CI.</summary>
    public string ParaMarkdown()
    {
        var texto = new StringBuilder();
        texto.Append("## Specs: ").Append(Curto(CommitBase)).Append(" → ").AppendLine(Curto(CommitNovo)).AppendLine();
        if (!TemMudancas)
        {
            texto.AppendLine("Nenhuma operação nova, alterada ou removida.").AppendLine();
        }

        Secao(texto, "Novas", Novas.Select(Descrever));
        Secao(texto, "Alteradas", Alteradas.Select(a =>
            $"{a.Depois.Chave}: {a.Antes.Versao} {a.Antes.Prefixo} → {a.Depois.Versao} {a.Depois.Prefixo}"));
        Secao(texto, "Removidas", Removidas.Select(Descrever));
        return texto.ToString();
    }

    private static string Curto(string commit) => commit.Length > 7 ? commit[..7] : commit;

    private static string Descrever(OperacaoCompacta operacao) => $"{operacao.Chave} ({operacao.Versao})";

    private static void Secao(StringBuilder texto, string titulo, IEnumerable<string> itens)
    {
        var lista = itens.ToList();
        texto.Append("### ").Append(titulo).Append(" (").Append(lista.Count).AppendLine(")");
        foreach (var item in lista)
        {
            texto.Append("- ").AppendLine(item);
        }

        texto.AppendLine();
    }
}

/// <summary>Compara as operações de dois commits pela chave API, método e caminho.</summary>
internal static class ComparadorDeVersoes
{
    public static DiferencaEntreVersoes Comparar(CatalogoCompacto anterior, CatalogoCompacto novo)
    {
        var antes = anterior.Operacoes.ToDictionary(o => o.Chave);
        var depois = novo.Operacoes.ToDictionary(o => o.Chave);
        var alteradas = novo.Operacoes
            .Where(o => antes.TryGetValue(o.Chave, out var a) && (a.Versao != o.Versao || a.Prefixo != o.Prefixo))
            .Select(o => new OperacaoAlterada(antes[o.Chave], o))
            .ToList();
        return new DiferencaEntreVersoes(
            anterior.Commit,
            novo.Commit,
            [.. novo.Operacoes.Where(o => !antes.ContainsKey(o.Chave))],
            alteradas,
            [.. anterior.Operacoes.Where(o => !depois.ContainsKey(o.Chave))]);
    }
}
