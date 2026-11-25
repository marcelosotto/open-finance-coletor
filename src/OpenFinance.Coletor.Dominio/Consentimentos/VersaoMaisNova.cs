namespace OpenFinance.Coletor.Dominio.Consentimentos;

/// <summary>O que fazer com uma versão recebida de um consentimento.</summary>
public enum DecisaoDaVersao
{
    /// <summary>Grava: é nova ou mais nova que a gravada.</summary>
    Gravar,

    /// <summary>Igual ou mais antiga que a gravada: nada muda (FR-003).</summary>
    SemMudanca,

    /// <summary>
    /// Mais nova, mas sai de <c>REJECTED</c> para outro estado. A rejeição é final pela regra oficial, então a
    /// versão é tratada como evento fora do contrato (caso de borda da spec).
    /// </summary>
    ForaDoContrato,
}

/// <summary>A versão gravada de um consentimento: o que a decisão precisa saber dela.</summary>
public sealed record VersaoGravada(DateTimeOffset AtualizadoEm, string Estado);

/// <summary>Vale só a versão mais nova de cada consentimento, pelo <c>atualizadoEm</c> (RN18a).</summary>
public static class VersaoMaisNova
{
    public static DecisaoDaVersao Decidir(VersaoGravada? gravada, Consentimento nova)
    {
        ArgumentNullException.ThrowIfNull(nova);
        if (gravada is null)
        {
            return DecisaoDaVersao.Gravar;
        }

        if (nova.AtualizadoEm <= gravada.AtualizadoEm)
        {
            return DecisaoDaVersao.SemMudanca;
        }

        return gravada.Estado == EstadosDoConsentimento.Rejeitado && nova.Estado != EstadosDoConsentimento.Rejeitado
            ? DecisaoDaVersao.ForaDoContrato
            : DecisaoDaVersao.Gravar;
    }
}
