using OpenFinance.Coletor.Coleta.Fluxos;
using OpenFinance.Coletor.Coleta.Operacao;
using OpenFinance.Coletor.Dominio.Configuracao;
using OpenFinance.Coletor.Dominio.Fluxos;

namespace OpenFinance.Coletor.Coleta.Configuracao;

/// <summary>Lê e muda uma seção pela API (UC17): semente, validação, versão e histórico.</summary>
public interface IServicoDeSecoes
{
    /// <summary><see cref="SecaoDesconhecidaException"/> se a seção não existe.</summary>
    Task<SecaoGravada> LerAsync(string secao, CancellationToken cancellationToken);

    /// <summary>
    /// <see cref="ValorInvalidoException"/> com os campos; <see cref="VersaoDesatualizadaException"/> se a versão lida não
    /// é a atual; <see cref="SecaoDesconhecidaException"/> se a seção não existe.
    /// </summary>
    Task<SecaoGravada> MudarAsync(string secao, long versaoLida, string valorJson, Autoria autoria, CancellationToken cancellationToken);
}

/// <summary>
/// As seções da spec 008 no repositório genérico; a seção <c>fluxos</c> continua com o serviço da spec 006, com o
/// valor convertido para o formato da API.
/// </summary>
public sealed class ServicoDeSecoes(
    IRepositorioDeSecoes repositorio,
    IRepositorioDaConfiguracao repositorioDosFluxos,
    IConfiguracaoDosFluxos fluxos,
    ConfiguracaoDeFluxos fluxosIniciais,
    ValoresIniciais iniciais,
    IReadOnlyCollection<string> canaisConhecidos,
    TimeProvider relogio) : IServicoDeSecoes
{
    public async Task<SecaoGravada> LerAsync(string secao, CancellationToken cancellationToken)
    {
        if (!Secoes.Existe(secao))
        {
            throw new SecaoDesconhecidaException();
        }

        if (secao == Secoes.Fluxos)
        {
            var lida = await repositorioDosFluxos.LerAsync(cancellationToken).ConfigureAwait(false);
            if (lida is null)
            {
                await repositorioDosFluxos.SemearAsync(fluxosIniciais, relogio.GetUtcNow(), cancellationToken).ConfigureAwait(false);
                lida = await repositorioDosFluxos.LerAsync(cancellationToken).ConfigureAwait(false)
                    ?? throw new InvalidOperationException("a seção fluxos não foi semeada.");
            }

            return new SecaoGravada(secao, lida.Versao, JsonDasSecoes.Escrever(ValorDosFluxos.De(lida.Valor)), lida.AtualizadoEm);
        }

        var gravada = await repositorio.LerAsync(secao, cancellationToken).ConfigureAwait(false);
        if (gravada is not null)
        {
            return gravada;
        }

        await repositorio.SemearAsync(secao, iniciais.Json(secao), relogio.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        return await repositorio.LerAsync(secao, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"a seção {secao} não foi semeada.");
    }

    public async Task<SecaoGravada> MudarAsync(string secao, long versaoLida, string valorJson, Autoria autoria, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(autoria);
        if (!Secoes.Existe(secao))
        {
            throw new SecaoDesconhecidaException();
        }

        if (secao == Secoes.Fluxos)
        {
            var valor = JsonDasSecoes.Ler<ValorDosFluxos>(valorJson);
            try
            {
                var gravada = await fluxos.MudarAsync(
                    new MudancaDeConfiguracao(versaoLida, valor.Configuracao(), autoria.Usuario, autoria.Motivo, autoria.CorrelationId, autoria.Perfil, autoria.Aprovador, autoria.PropostaId),
                    cancellationToken).ConfigureAwait(false);
                return new SecaoGravada(secao, gravada.Versao, JsonDasSecoes.Escrever(ValorDosFluxos.De(gravada.Valor)), gravada.AtualizadoEm);
            }
            catch (PedidoInvalidoException erro)
            {
                throw new ValorInvalidoException([.. erro.Motivos.Select(m => new ErroDeCampo("ligados", m))]);
            }
        }

        var normalizado = Validar(secao, valorJson);
        if (!await repositorio.GravarAsync(secao, versaoLida, normalizado, autoria, relogio.GetUtcNow(), cancellationToken).ConfigureAwait(false))
        {
            throw new VersaoDesatualizadaException();
        }

        return await repositorio.LerAsync(secao, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"a seção {secao} gravada não foi encontrada.");
    }

    /// <summary>Lê, valida e devolve o JSON normalizado da seção.</summary>
    private string Validar(string secao, string json)
    {
        (IReadOnlyList<ErroDeCampo> Erros, string Json) resultado = secao switch
        {
            Secoes.Cota => Com(JsonDasSecoes.Ler<ValorDaCota>(json), ValidacaoDasSecoes.Validar),
            Secoes.FiltroMqd => Com(JsonDasSecoes.Ler<ValorDoFiltroMqd>(json), ValidacaoDasSecoes.Validar),
            Secoes.Semaforo => Com(JsonDasSecoes.Ler<ValorDoSemaforo>(json), ValidacaoDasSecoes.Validar),
            Secoes.Coleta => Com(JsonDasSecoes.Ler<ValorDaColeta>(json), ValidacaoDasSecoes.Validar),
            Secoes.DestinosDeAlerta => Com(JsonDasSecoes.Ler<ValorDosDestinos>(json), v => ValidacaoDasSecoes.Validar(v, canaisConhecidos)),
            _ => throw new SecaoDesconhecidaException(),
        };
        return resultado.Erros.Count > 0 ? throw new ValorInvalidoException(resultado.Erros) : resultado.Json;
    }

    private static (IReadOnlyList<ErroDeCampo>, string) Com<T>(T valor, Func<T, IReadOnlyList<ErroDeCampo>> validar) => (validar(valor), JsonDasSecoes.Escrever(valor));
}
