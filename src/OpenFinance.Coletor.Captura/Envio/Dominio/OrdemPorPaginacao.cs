namespace OpenFinance.Coletor.Captura.Envio.Dominio;

/// <summary>
/// Ordem por paginação (FR-011, RN65, research R6): de cada <c>correlationId</c>, só o primeiro evento
/// pendente pode sair, e só se nenhum evento do mesmo <c>correlationId</c> estiver em voo. Eventos sem
/// <c>correlationId</c> nunca esperam.
/// </summary>
public static class OrdemPorPaginacao
{
    /// <param name="pendentes">Em ordem de chegada (ou de <c>sequencia</c>).</param>
    /// <param name="emVoo">Os <c>correlationId</c> com um evento enviado e ainda sem aceite nem recusa final.</param>
    public static IReadOnlyList<EventoNoBuffer> Liberados(IEnumerable<EventoNoBuffer> pendentes, IReadOnlySet<string> emVoo)
    {
        ArgumentNullException.ThrowIfNull(pendentes);
        ArgumentNullException.ThrowIfNull(emVoo);
        var vistos = new HashSet<string>(StringComparer.Ordinal);
        var liberados = new List<EventoNoBuffer>();
        foreach (var item in pendentes)
        {
            if (item.CorrelationId is not { } chave)
            {
                liberados.Add(item);
                continue;
            }

            if (vistos.Add(chave) && !emVoo.Contains(chave))
            {
                liberados.Add(item);
            }
        }

        return liberados;
    }
}
