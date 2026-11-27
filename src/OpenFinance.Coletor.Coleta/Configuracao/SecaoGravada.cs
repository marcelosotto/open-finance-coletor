namespace OpenFinance.Coletor.Coleta.Configuracao;

/// <summary>Uma seção gravada: a versão, o valor em JSON e a hora (data model da spec 008).</summary>
public sealed record SecaoGravada(string Secao, long Versao, string ValorJson, DateTimeOffset AtualizadoEm);

/// <summary>Quem fez uma mudança, pelos cabeçalhos da RN86.</summary>
public sealed record Autoria(string Usuario, string? Perfil, string Motivo, string? Aprovador, string? PropostaId, string CorrelationId);

/// <summary>As seções na coleção <c>configuracao</c>, com o histórico (research R1). A gravação é condicional à versão.</summary>
public interface IRepositorioDeSecoes
{
    Task<SecaoGravada?> LerAsync(string secao, CancellationToken cancellationToken);

    /// <summary>Grava a versão 1 se a seção não existe. Falso se outra instância semeou antes.</summary>
    Task<bool> SemearAsync(string secao, string valorJson, DateTimeOffset agora, CancellationToken cancellationToken);

    /// <summary>Grava a versão seguinte à lida, com o histórico. Falso se a versão lida não é a atual.</summary>
    Task<bool> GravarAsync(string secao, long versaoLida, string valorJson, Autoria autoria, DateTimeOffset agora, CancellationToken cancellationToken);
}
