namespace OpenFinance.Coletor.Captura.Gateway.Dominio;

/// <summary>O filtro do MQD (RN74, RN74a): seção <c>Coletor:FiltroMqd</c>.</summary>
public sealed class OpcoesDoFiltroMqd
{
    public IList<string> Metodos { get; set; } = ["GET"];

    public int StatusDe { get; set; } = 200;

    public int StatusAte { get; set; } = 299;

    public bool ExigirCorpo { get; set; } = true;

    public bool ExigirEndpointConhecido { get; set; } = true;

    /// <summary>Mostrada na saúde.</summary>
    public string Versao { get; set; } = "padrao";
}

/// <summary>Decide se a chamada vai ao MQD com o corpo. É pura.</summary>
public static class FiltroDoMqd
{
    /// <summary>Se o corpo da resposta deve ser guardado durante a cópia (antes de saber se é vazio).</summary>
    public static bool GuardarCorpo(OpcoesDoFiltroMqd filtro, string metodo, int status)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        return MetodoAceito(filtro, metodo) && status >= filtro.StatusDe && status <= filtro.StatusAte;
    }

    /// <summary>Se a chamada gera <c>resposta.capturada</c>.</summary>
    public static bool Passa(OpcoesDoFiltroMqd filtro, string metodo, int? status, long bytesDoCorpo, bool endpointConhecido)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        return status is { } s
            && GuardarCorpo(filtro, metodo, s)
            && (!filtro.ExigirCorpo || bytesDoCorpo > 0)
            && (!filtro.ExigirEndpointConhecido || endpointConhecido);
    }

    private static bool MetodoAceito(OpcoesDoFiltroMqd filtro, string metodo)
    {
        for (var i = 0; i < filtro.Metodos.Count; i++)
        {
            if (string.Equals(filtro.Metodos[i], metodo, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
