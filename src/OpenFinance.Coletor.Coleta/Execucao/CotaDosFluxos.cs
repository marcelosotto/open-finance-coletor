using OpenFinance.Coletor.Catalogo;
using OpenFinance.Coletor.Dominio.Coleta;
using OpenFinance.Coletor.Dominio.Fluxos;

namespace OpenFinance.Coletor.Coleta.Execucao;

/// <summary>
/// A periodicidade de cada fluxo ligado precisa caber no teto da coleta da cota mensal do endpoint (RN17, research
/// R12). O limite vem do catálogo, do endpoint que a rotina do fluxo usa: a variante recente quando existe.
/// </summary>
public static class CotaDosFluxos
{
    public static IReadOnlyList<string> Validar(ConfiguracaoDeFluxos configuracao, ICatalogo catalogo, double tetoDaColeta)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        ArgumentNullException.ThrowIfNull(catalogo);
        var falhas = new List<string>();
        var fluxos = configuracao.Ligados.Select(l => (l.Familia, l.Fluxo, l.Periodicidade))
            .Append((Familias.Recursos, Familias.Recursos, configuracao.PeriodicidadeDeRecursos));
        foreach (var (familia, fluxo, periodicidade) in fluxos)
        {
            if (RotasDaColeta.Para(familia, fluxo) is not { } rota || !Vencimento(periodicidade))
            {
                continue;
            }

            // Na rotina, a coleta usa a variante recente quando ela existe (RN13): é a cota dela que a periodicidade gasta.
            var limite = Limite(catalogo, rota.Api, rota.CaminhoRecente ?? rota.Caminho);
            if (!TetosDaCota.Cabe(periodicidade, limite, tetoDaColeta))
            {
                falhas.Add($"a periodicidade {periodicidade} de {familia}:{fluxo} agenda {TetosDaCota.ColetasNoMes(periodicidade)} coletas no mês, acima de {TetosDaCota.DaColeta(limite!.Value, tetoDaColeta)} ({tetoDaColeta:P0} da cota mensal de {limite}) (RN17).");
            }
        }

        return falhas;
    }

    private static bool Vencimento(string periodicidade) => OpenFinance.Coletor.Dominio.Agendamento.Vencimento.Valida(periodicidade);

    private static int? Limite(ICatalogo catalogo, string api, string caminho)
    {
        int? limite = null;
        foreach (var operacao in catalogo.Operacoes)
        {
            if (operacao.Api == api && operacao.Caminho == caminho && operacao.Metodo == "GET" && catalogo.ClasseDe(operacao)?.LimiteMensal is { } valor)
            {
                limite = limite is null ? valor : Math.Min(limite.Value, valor);
            }
        }

        return limite;
    }
}
