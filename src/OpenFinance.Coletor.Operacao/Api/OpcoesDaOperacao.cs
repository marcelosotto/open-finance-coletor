namespace OpenFinance.Coletor.Operacao.Api;

/// <summary>A seção <c>Coletor:Operacao</c> (contracts/interfaces-da-api.md).</summary>
public sealed class OpcoesDaOperacao
{
    public const string Secao = "Coletor:Operacao";

    /// <summary>O token de serviço do BFF e das ferramentas (RN85). Obrigatório no papel <c>operacao</c>.</summary>
    public string Token { get; set; } = string.Empty;

    /// <summary>Os canais aceitos na seção <c>destinos-de-alerta</c> (RN89, research R11).</summary>
    public IList<string> CanaisDeAlerta { get; } = [];

    /// <summary>O intervalo da releitura das seções e das transmissoras desligadas (RNF12).</summary>
    public TimeSpan Releitura { get; set; } = TimeSpan.FromSeconds(30);

    public IReadOnlyList<string> Validar() =>
        string.IsNullOrWhiteSpace(Token) ? [$"{Secao}:Token é obrigatório no papel operacao."] : [];
}
