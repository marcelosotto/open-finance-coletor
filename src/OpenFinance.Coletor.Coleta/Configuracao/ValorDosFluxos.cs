using OpenFinance.Coletor.Dominio.Fluxos;

namespace OpenFinance.Coletor.Coleta.Configuracao;

/// <summary>A seção <c>fluxos</c> no formato da API, igual ao da ferramenta da spec 006.</summary>
public sealed record ValorDosFluxos(IReadOnlyList<ValorDoFluxoLigado> Ligados, string PeriodicidadeDeRecursos, IReadOnlyList<string> VersoesDesligadas)
{
    public static ValorDosFluxos De(ConfiguracaoDeFluxos configuracao)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        return new(
            [.. configuracao.Ligados.Select(l => new ValorDoFluxoLigado(l.Familia, l.Fluxo, l.Periodicidade))],
            configuracao.PeriodicidadeDeRecursos,
            [.. configuracao.VersoesDesligadas]);
    }

    public ConfiguracaoDeFluxos Configuracao() => new()
    {
        Ligados = [.. Ligados.Select(l => new FluxoLigado(l.Familia, l.Fluxo, l.Periodicidade))],
        PeriodicidadeDeRecursos = PeriodicidadeDeRecursos,
        VersoesDesligadas = [.. VersoesDesligadas],
    };
}

public sealed record ValorDoFluxoLigado(string Familia, string Fluxo, string Periodicidade);
