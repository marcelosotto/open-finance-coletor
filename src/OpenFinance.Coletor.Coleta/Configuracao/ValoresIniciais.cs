using OpenFinance.Coletor.Dominio.Configuracao;

namespace OpenFinance.Coletor.Coleta.Configuracao;

/// <summary>Os valores iniciais das seções, vindos da configuração do serviço (data model, semente).</summary>
public sealed record ValoresIniciais(
    ValorDaCota Cota,
    ValorDoFiltroMqd FiltroMqd,
    ValorDoSemaforo Semaforo,
    ValorDaColeta Coleta,
    ValorDosDestinos DestinosDeAlerta)
{
    public static ValoresIniciais Padrao { get; } = new(ValorDaCota.Padrao, ValorDoFiltroMqd.Padrao, ValorDoSemaforo.Padrao, ValorDaColeta.Padrao, ValorDosDestinos.Padrao);

    /// <summary>O JSON inicial de uma seção que não é <c>fluxos</c>.</summary>
    public string Json(string secao) => secao switch
    {
        Secoes.Cota => JsonDasSecoes.Escrever(Cota),
        Secoes.FiltroMqd => JsonDasSecoes.Escrever(FiltroMqd),
        Secoes.Semaforo => JsonDasSecoes.Escrever(Semaforo),
        Secoes.Coleta => JsonDasSecoes.Escrever(Coleta),
        Secoes.DestinosDeAlerta => JsonDasSecoes.Escrever(DestinosDeAlerta),
        _ => throw new SecaoDesconhecidaException(),
    };
}
