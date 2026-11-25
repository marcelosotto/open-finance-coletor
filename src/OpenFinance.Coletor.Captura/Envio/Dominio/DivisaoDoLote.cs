namespace OpenFinance.Coletor.Captura.Envio.Dominio;

/// <summary>Divide o lote que recebeu 413 ao meio, na ordem (FR-016). Um evento sozinho não se divide.</summary>
public static class DivisaoDoLote
{
    public static (IReadOnlyList<EventoNoBuffer> Primeira, IReadOnlyList<EventoNoBuffer> Segunda)? Dividir(IReadOnlyList<EventoNoBuffer> lote)
    {
        ArgumentNullException.ThrowIfNull(lote);
        if (lote.Count <= 1)
        {
            return null;
        }

        var meio = lote.Count / 2;
        return ([.. lote.Take(meio)], [.. lote.Skip(meio)]);
    }
}
