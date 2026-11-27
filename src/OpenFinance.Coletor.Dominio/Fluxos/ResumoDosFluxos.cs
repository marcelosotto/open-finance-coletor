namespace OpenFinance.Coletor.Dominio.Fluxos;

/// <summary>Os números de um conjunto de fluxos (RN94).</summary>
public sealed record ContagemDeFluxos(long Total, long Ativos, long Desligados, long EmQuarentena, long Bloqueados, long Vencidos)
{
    public static readonly ContagemDeFluxos Zero = new(0, 0, 0, 0, 0, 0);

    public ContagemDeFluxos Mais(ContagemDeFluxos outra)
    {
        ArgumentNullException.ThrowIfNull(outra);
        return new(
            Total + outra.Total,
            Ativos + outra.Ativos,
            Desligados + outra.Desligados,
            EmQuarentena + outra.EmQuarentena,
            Bloqueados + outra.Bloqueados,
            Vencidos + outra.Vencidos);
    }
}

/// <summary>Os fluxos de uma transmissora numa família, como o banco os agrupa.</summary>
public sealed record GrupoDeFluxos(string OrganisationId, string Familia, ContagemDeFluxos Contagem, DateTimeOffset? VencidoMaisAntigoEm, DateTimeOffset? UltimaColetaEm);

/// <summary>O que o cadastro diz de uma transmissora.</summary>
public sealed record CadastroDaTransmissora(string OrganisationId, string Nome, bool Ativa);

public sealed record ResumoDaFamilia(string Familia, ContagemDeFluxos Contagem);

public sealed record ResumoDaTransmissora(
    string OrganisationId,
    string Nome,
    bool Ativa,
    ContagemDeFluxos Contagem,
    DateTimeOffset? VencidoMaisAntigoEm,
    long AtrasoMinutos,
    DateTimeOffset? UltimaColetaEm,
    IReadOnlyList<ResumoDaFamilia> Familias);

public sealed record ResumoDosFluxos(DateTimeOffset AtualizadoEm, ContagemDeFluxos Totais, IReadOnlyList<ResumoDaTransmissora> Itens);

/// <summary>
/// Monta o resumo por transmissora (RN94): uma linha por transmissora com fluxo ou cadastro, os números por família,
/// o atraso do vencido mais antigo e os totais.
/// </summary>
public static class ResumoDosFluxosCalculo
{
    public static ResumoDosFluxos Montar(IEnumerable<GrupoDeFluxos> grupos, IEnumerable<CadastroDaTransmissora> cadastros, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(grupos);
        ArgumentNullException.ThrowIfNull(cadastros);
        var porTransmissora = grupos.GroupBy(g => g.OrganisationId, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var cadastroPorId = cadastros.ToDictionary(c => c.OrganisationId, StringComparer.Ordinal);
        var itens = porTransmissora.Keys.Union(cadastroPorId.Keys, StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .Select(id => Linha(id, porTransmissora.GetValueOrDefault(id) ?? [], cadastroPorId.GetValueOrDefault(id), agora))
            .ToList();
        var totais = itens.Aggregate(ContagemDeFluxos.Zero, (acumulado, item) => acumulado.Mais(item.Contagem));
        return new ResumoDosFluxos(agora, totais, itens);
    }

    private static ResumoDaTransmissora Linha(string id, List<GrupoDeFluxos> grupos, CadastroDaTransmissora? cadastro, DateTimeOffset agora)
    {
        var familias = grupos
            .GroupBy(g => g.Familia, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new ResumoDaFamilia(g.Key, g.Aggregate(ContagemDeFluxos.Zero, (acumulado, x) => acumulado.Mais(x.Contagem))))
            .ToList();
        var contagem = familias.Aggregate(ContagemDeFluxos.Zero, (acumulado, f) => acumulado.Mais(f.Contagem));
        var maisAntigo = grupos.Select(g => g.VencidoMaisAntigoEm).Where(d => d is not null).Min();
        var ultimaColeta = grupos.Select(g => g.UltimaColetaEm).Where(d => d is not null).Max();
        return new ResumoDaTransmissora(
            id,
            cadastro?.Nome ?? id,
            cadastro?.Ativa ?? true,
            contagem,
            maisAntigo,
            Atraso(maisAntigo, agora),
            ultimaColeta,
            familias);
    }

    /// <summary>Minutos inteiros desde o vencido mais antigo; zero sem vencido ou com o vencimento no futuro.</summary>
    public static long Atraso(DateTimeOffset? vencidoMaisAntigoEm, DateTimeOffset agora) =>
        vencidoMaisAntigoEm is { } desde && agora > desde ? (long)(agora - desde).TotalMinutes : 0;
}
