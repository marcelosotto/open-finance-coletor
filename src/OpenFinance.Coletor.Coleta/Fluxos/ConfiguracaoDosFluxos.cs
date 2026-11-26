using OpenFinance.Coletor.Catalogo;
using OpenFinance.Coletor.Coleta.Execucao;
using OpenFinance.Coletor.Coleta.Operacao;
using OpenFinance.Coletor.Dominio.Fluxos;

namespace OpenFinance.Coletor.Coleta.Fluxos;

/// <summary>Uma versão gravada da configuração de fluxos (data model da spec 006).</summary>
public sealed record VersaoDaConfiguracao(long Versao, ConfiguracaoDeFluxos Valor, DateTimeOffset AtualizadoEm);

/// <summary>Uma mudança da configuração de fluxos, com a versão lida, o usuário e o motivo (UC12).</summary>
public sealed record MudancaDeConfiguracao(
    long VersaoLida,
    ConfiguracaoDeFluxos Nova,
    string? Usuario,
    string? Motivo,
    string CorrelationId,
    string? Perfil = null,
    string? Aprovador = null,
    string? PropostaId = null);

/// <summary>A versão lida não é mais a atual: outra pessoa mudou a configuração antes (UC12, futuro 412 da spec 008).</summary>
public sealed class VersaoDesatualizadaException : Exception
{
    public VersaoDesatualizadaException()
        : base("a configuração mudou depois da leitura: leia a versão atual e mande de novo.")
    {
    }

    public VersaoDesatualizadaException(string message)
        : base(message)
    {
    }

    public VersaoDesatualizadaException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>A seção <c>fluxos</c> da coleção <c>configuracao</c>, com o histórico (research R6).</summary>
public interface IRepositorioDaConfiguracao
{
    Task<VersaoDaConfiguracao?> LerAsync(CancellationToken cancellationToken);

    /// <summary>Grava a versão 1 se a seção não existe. Falso se outra instância semeou antes.</summary>
    Task<bool> SemearAsync(ConfiguracaoDeFluxos inicial, DateTimeOffset agora, CancellationToken cancellationToken);

    /// <summary>Grava a versão seguinte à lida, com o histórico. Falso se a versão lida não é a atual.</summary>
    Task<bool> GravarAsync(MudancaDeConfiguracao mudanca, DateTimeOffset agora, CancellationToken cancellationToken);
}

/// <summary>A validação da configuração de fluxos: a da spec 004, a cota (RN17) e as versões do catálogo (RN92).</summary>
public static class ValidacaoDosFluxos
{
    public static IReadOnlyList<string> Validar(ConfiguracaoDeFluxos configuracao, ICatalogo catalogo, double tetoDaColeta)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        ArgumentNullException.ThrowIfNull(catalogo);
        var falhas = new List<string>(configuracao.Validar());
        falhas.AddRange(CotaDosFluxos.Validar(configuracao, catalogo, tetoDaColeta));
        foreach (var versao in configuracao.VersoesDesligadas)
        {
            var partes = versao?.Split(':') ?? [];
            if (partes.Length == 2 && !catalogo.Operacoes.Any(o => string.Equals(o.Api, partes[0], StringComparison.OrdinalIgnoreCase) && string.Equals(o.VersaoNaUrl, partes[1], StringComparison.OrdinalIgnoreCase)))
            {
                falhas.Add($"a versão {versao} não está no catálogo (RN92).");
            }
        }

        return falhas;
    }
}

/// <summary>Muda a configuração de fluxos com versão, validação e histórico (UC12). A API da spec 008 usa a mesma.</summary>
public interface IConfiguracaoDosFluxos
{
    Task<VersaoDaConfiguracao?> LerAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Grava a mudança. <see cref="PedidoInvalidoException"/> sem usuário, sem motivo ou com a configuração inválida;
    /// <see cref="VersaoDesatualizadaException"/> se a versão lida não for a atual.
    /// </summary>
    Task<VersaoDaConfiguracao> MudarAsync(MudancaDeConfiguracao mudanca, CancellationToken cancellationToken);
}

public sealed class ConfiguracaoDosFluxos(
    IRepositorioDaConfiguracao repositorio, ICatalogo catalogo, OpcoesDaColetaAtiva coletaAtiva, MetricasDaColeta metricas, TimeProvider relogio)
    : IConfiguracaoDosFluxos
{
    public Task<VersaoDaConfiguracao?> LerAsync(CancellationToken cancellationToken) => repositorio.LerAsync(cancellationToken);

    public async Task<VersaoDaConfiguracao> MudarAsync(MudancaDeConfiguracao mudanca, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mudanca);
        var falhas = new List<string>();
        if (string.IsNullOrWhiteSpace(mudanca.Usuario))
        {
            falhas.Add("o usuário é obrigatório.");
        }

        if (string.IsNullOrWhiteSpace(mudanca.Motivo))
        {
            falhas.Add("o motivo é obrigatório.");
        }

        falhas.AddRange(ValidacaoDosFluxos.Validar(mudanca.Nova, catalogo, coletaAtiva.Cota.TetoDaColeta));
        if (falhas.Count > 0)
        {
            metricas.Configuracao("recusada");
            throw new PedidoInvalidoException(falhas);
        }

        if (!await repositorio.GravarAsync(mudanca, relogio.GetUtcNow(), cancellationToken).ConfigureAwait(false))
        {
            metricas.Configuracao("versao_antiga");
            throw new VersaoDesatualizadaException();
        }

        metricas.Configuracao("gravada");
        return await repositorio.LerAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("a configuração gravada não foi encontrada.");
    }
}
