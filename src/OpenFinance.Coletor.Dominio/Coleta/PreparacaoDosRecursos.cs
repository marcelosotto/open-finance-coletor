namespace OpenFinance.Coletor.Dominio.Coleta;

/// <summary>
/// O 202 da API de Recursos (RN46b, F07): a transmissora ainda prepara a lista e pode responder 202, com o corpo vazio,
/// por até 5 minutos depois da criação do consentimento; depois disso, a regra oficial manda 504. O Coletor conta o prazo
/// da criação do fluxo de recursos, que nasce depois do consentimento, e pergunta de novo com espera crescente.
/// </summary>
public static class PreparacaoDosRecursos
{
    /// <summary>O prazo oficial do 202 (F07).</summary>
    public static readonly TimeSpan Prazo = TimeSpan.FromMinutes(5);

    public static readonly TimeSpan EsperaMinima = TimeSpan.FromSeconds(30);

    public static readonly TimeSpan EsperaMaxima = TimeSpan.FromMinutes(2);

    /// <summary>Se o 202 ainda está no prazo. Sem a criação do fluxo (documento antigo), não está.</summary>
    public static bool NoPrazo(DateTimeOffset? criadoEm, DateTimeOffset agora) =>
        criadoEm is { } criado && agora - criado <= Prazo;

    /// <summary>
    /// A espera até a próxima pergunta: o tempo desde a criação do fluxo, entre 30 s e 2 min. Dobra a cada tentativa,
    /// como o retry exponencial que a orientação oficial recomenda, sem guardar contador.
    /// </summary>
    public static TimeSpan Espera(DateTimeOffset? criadoEm, DateTimeOffset agora)
    {
        var passado = criadoEm is { } criado && agora > criado ? agora - criado : TimeSpan.Zero;
        return passado < EsperaMinima ? EsperaMinima : passado > EsperaMaxima ? EsperaMaxima : passado;
    }
}
