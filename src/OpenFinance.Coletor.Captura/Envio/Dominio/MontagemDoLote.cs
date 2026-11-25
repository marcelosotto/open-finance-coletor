namespace OpenFinance.Coletor.Captura.Envio.Dominio;

/// <summary>
/// Monta o lote (UC09): um só <c>eventType</c>, até o limite de eventos e de bytes. Um evento maior que
/// o limite de bytes vai sozinho. O lote fecha com o limite de eventos, de bytes ou de espera, o que vier
/// primeiro.
/// </summary>
public static class MontagemDoLote
{
    /// <summary>Colchetes do array e uma vírgula por evento.</summary>
    private const int CustoDoArray = 2;

    /// <summary>O lote, a partir dos candidatos em ordem. Vazio sem candidatos.</summary>
    public static IReadOnlyList<EventoNoBuffer> Montar(IReadOnlyList<EventoNoBuffer> candidatos, LimitesDoLote limites)
    {
        ArgumentNullException.ThrowIfNull(candidatos);
        ArgumentNullException.ThrowIfNull(limites);
        if (candidatos.Count == 0)
        {
            return [];
        }

        var tipo = candidatos[0].EventType;
        var lote = new List<EventoNoBuffer>();
        long bytes = CustoDoArray;
        for (var i = 0; i < candidatos.Count; i++)
        {
            var item = candidatos[i];
            if (item.EventType != tipo)
            {
                continue;
            }

            var depois = bytes + item.Bytes + (lote.Count > 0 ? 1 : 0);
            if (lote.Count > 0 && (lote.Count >= limites.MaxEventos || depois > limites.MaxBytes))
            {
                break;
            }

            lote.Add(item);
            bytes = depois;
        }

        return lote;
    }

    /// <summary>
    /// Verdadeiro quando o lote deve sair agora: cheio em eventos ou bytes, com eventos do mesmo tipo que
    /// não couberam (<paramref name="candidatosDoMesmoTipo"/> maior que o lote), ou com o mais antigo
    /// esperando o limite.
    /// </summary>
    public static bool DeveEnviar(IReadOnlyList<EventoNoBuffer> lote, LimitesDoLote limites, DateTimeOffset agora, TimeSpan maxEspera, int candidatosDoMesmoTipo = 0)
    {
        ArgumentNullException.ThrowIfNull(lote);
        ArgumentNullException.ThrowIfNull(limites);
        if (lote.Count == 0)
        {
            return false;
        }

        var bytes = CustoDoArray + lote.Sum(i => (long)i.Bytes) + lote.Count - 1;
        return lote.Count >= limites.MaxEventos
            || bytes >= limites.MaxBytes
            || candidatosDoMesmoTipo > lote.Count
            || agora - lote.Min(i => i.GravadoEm) >= maxEspera;
    }
}
