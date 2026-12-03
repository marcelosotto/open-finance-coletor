using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using OpenFinance.Coletor.Captura.Consentimentos;
using OpenFinance.Coletor.Captura.Cota;
using OpenFinance.Coletor.Captura.Envio;
using OpenFinance.Coletor.Captura.Gateway.Dominio;
using OpenFinance.Coletor.Catalogo;
using OpenFinance.Coletor.Coleta.Agendamento;
using OpenFinance.Coletor.Coleta.Consentimentos;
using OpenFinance.Coletor.Coleta.Fluxos;
using OpenFinance.Coletor.Contrato;
using OpenFinance.Coletor.Contrato.Eventos;
using OpenFinance.Coletor.Dominio.Coleta;
using OpenFinance.Coletor.Dominio.Consentimentos;
using OpenFinance.Coletor.Dominio.Fluxos;

namespace OpenFinance.Coletor.Coleta.Execucao;

/// <summary>O que a espera do aceite precisa: o registro dos aceites e os avisos de desistência da spec 002.</summary>
public interface IAceitesDaPaginacao
{
    ValueTask<(int Pcm, int Mqd)> ContarAsync(string correlationId, CancellationToken cancellationToken);

    ValueTask<bool> DesistiuAsync(string correlationId, DateTimeOffset desde, CancellationToken cancellationToken);

    ValueTask ApagarAsync(string correlationId, CancellationToken cancellationToken);
}

/// <summary>
/// A execução de um fluxo da coleta ativa (UC05, UC06, FR-001 a FR-022). Chama o proxy com o token do proxy, pega a
/// ficha de TPM antes de cada requisição, reserva a cota antes da primeira página, pagina pelo <c>links.next</c>,
/// manda cada página ao buffer durável assim que chega e só avança a data coberta com o aceite dos dois ingestores.
/// </summary>
public sealed partial class ExecucaoDaColeta(
    IClienteDoProxy proxy,
    ITokenDoProxy token,
    ILimiteDeTrafego trafego,
    ICota cota,
    IBaseDeConsentimentos consentimentos,
    IQuantidadeDeConsentimentosAtivos qca,
    ICatalogo catalogo,
    IEnvioDeEventos envio,
    IAceitesDaPaginacao aceites,
    AplicacaoDeRecursos aplicacaoDeRecursos,
    IBaseDeTransacoes baseDeTransacoes,
    OpcoesDaColetaAtiva opcoes,
    MetricasDaColeta metricas,
    TimeProvider relogio,
    ILogger<ExecucaoDaColeta> log,
    OpenFinance.Coletor.Coleta.Fluxos.IConfiguracaoDeFluxosAtual? configuracao = null) : IExecucaoDeFluxo
{
    private static readonly OpcoesDoFiltroMqd FiltroDaColeta = new();

    public async Task<ResultadoDaExecucao> ExecutarAsync(FluxoPego fluxo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fluxo);
        var rastro = new RastroDaColeta();
        var resultado = await ColetarAsync(fluxo, rastro, cancellationToken).ConfigureAwait(false);
        resultado = resultado with { Endpoint = rastro.Endpoint };
        var sucesso = resultado.Desfecho == DesfechoDaColeta.Sucesso;
        if (!sucesso)
        {
            // A falha leva a chamada que a encerrou, quando houve: ela vai à tabela de execuções, e o fluxo guarda só a
            // hora (RN96, ADR-012).
            resultado = resultado with
            {
                Falha = new UltimaFalha(relogio.GetUtcNow(), resultado.Desfecho, resultado.CodigoDeErro, rastro.Coleta?.UltimaChamada?.Montar(rastro.Coleta)),
            };
        }

        await baseDeTransacoes.GravarExecucaoAsync(
            new ExecucaoRegistrada(
                relogio.GetUtcNow(),
                fluxo.Id,
                fluxo.Transmissora,
                fluxo.Familia,
                fluxo.Fluxo,
                rastro.Endpoint,
                fluxo.ConsentId,
                fluxo.ResourceId,
                resultado.Desfecho,
                sucesso ? null : resultado.CodigoDeErro,
                PoliticaDeDesfecho.ContaFalha(resultado.Desfecho),
                resultado.CorrelationId,
                resultado.Falha?.Chamada),
            cancellationToken).ConfigureAwait(false);
        metricas.Coleta(resultado.Desfecho, fluxo.Familia, fluxo.Transmissora);
        if (resultado.Desfecho != DesfechoDaColeta.Sucesso)
        {
            ColetaSemSucesso(log, fluxo.Id, resultado.Desfecho);
        }

        return resultado;
    }

    private async Task<ResultadoDaExecucao> ColetarAsync(FluxoPego fluxo, RastroDaColeta rastro, CancellationToken cancellationToken)
    {
        var agora = relogio.GetUtcNow();
        if (RotasDaColeta.Para(fluxo.Familia, fluxo.Fluxo) is not { } rota)
        {
            return Falha(DesfechoDaColeta.FalhaTransitoria, agora, codigo: "rota_desconhecida");
        }

        if (await consentimentos.ObterAsync(fluxo.ConsentId, cancellationToken).ConfigureAwait(false) is not { } consentimento
            || !consentimento.AtivoEm(agora))
        {
            return Falha(DesfechoDaColeta.FalhaTransitoria, agora, codigo: "consentimento_inativo");
        }

        var janela = CalculoDaJanela.Calcular(rota, fluxo.DataCoberta, FusoDaColeta.Hoje(agora));
        if (Operacao(rota.Api, janela.Caminho) is not { } operacao)
        {
            return Falha(DesfechoDaColeta.FalhaTransitoria, agora, codigo: "operacao_fora_do_catalogo");
        }

        var endpoint = operacao.Endpoint;
        rastro.Endpoint = endpoint;
        var classe = catalogo.ClasseDe(operacao);
        var tpm = await TpmAsync(classe, fluxo.Transmissora, cancellationToken).ConfigureAwait(false);
        var chave = new ChaveDaCota(fluxo.Transmissora, endpoint, fluxo.ResourceId, consentimento.DocumentHash, MesDaCota.Chave(agora));
        if (classe?.LimiteMensal is { } limite)
        {
            var reservada = await cota.ReservarAsync(chave, limite, cancellationToken).ConfigureAwait(false);
            metricas.Reserva(reservada ? "aceita" : "teto");
            if (!reservada)
            {
                return Falha(DesfechoDaColeta.SemCota, agora);
            }
        }

        var coleta = new Coleta(fluxo, rota, consentimento, operacao, endpoint, tpm, Guid.NewGuid().ToString("D"), classe?.LimiteMensal is not null ? chave : null);
        rastro.Coleta = coleta;
        var primeira = operacao.Prefixo + RotasDaColeta.Preencher(janela.Caminho, rota.Parametro, fluxo.ResourceId) + Consulta(rota, janela);
        var desfecho = await PaginarAsync(coleta, primeira, cancellationToken).ConfigureAwait(false);
        if (desfecho is not null)
        {
            return desfecho;
        }

        if (fluxo.Familia == Familias.Recursos)
        {
            await aplicacaoDeRecursos.AplicarAsync(fluxo.ConsentId, coleta.Recursos, cancellationToken).ConfigureAwait(false);
            return new ResultadoDaExecucao(DesfechoDaColeta.Sucesso, CorrelationId: coleta.CorrelationId);
        }

        var aceite = await EsperarAceiteAsync(coleta, cancellationToken).ConfigureAwait(false);
        return aceite
            ? new ResultadoDaExecucao(DesfechoDaColeta.Sucesso, DataCoberta: janela.Ate, CorrelationId: coleta.CorrelationId)
            : Falha(DesfechoDaColeta.FalhaNoEnvio, relogio.GetUtcNow(), coleta.CorrelationId);
    }

    /// <summary>Busca todas as páginas. Devolve nulo quando a paginação terminou completa, ou o desfecho que a parou.</summary>
    private async Task<ResultadoDaExecucao?> PaginarAsync(Coleta coleta, string primeira, CancellationToken cancellationToken)
    {
        var inicio = relogio.GetUtcNow();
        var caminho = primeira;
        var paginas = new List<PaginaDaConsulta>();
        Guid? primeiroFapi = null;
        int? total = null;
        int? totalDePaginas = null;
        for (var numero = 1; caminho is not null; numero++)
        {
            if (relogio.GetUtcNow() - inicio > opcoes.Paginacao.Teto)
            {
                await DevolverAsync(coleta).ConfigureAwait(false);
                return Falha(DesfechoDaColeta.FalhaTransitoria, relogio.GetUtcNow(), coleta.CorrelationId, "teto_da_paginacao");
            }

            var (resposta, desfecho) = await BuscarPaginaAsync(coleta, caminho, numero, cancellationToken).ConfigureAwait(false);
            if (desfecho is not null)
            {
                return desfecho;
            }

            var pagina = Ler(resposta!.Corpo, coleta.Rota.CampoDoId);
            primeiroFapi ??= resposta.Fapi;
            total ??= pagina.TotalDeclarado;
            totalDePaginas ??= pagina.PaginasDeclaradas;
            paginas.Add(new PaginaDaConsulta { Page = numero, FapiInteractionId = resposta.Fapi, Records = pagina.Registros, RecordIds = pagina.Identificadores });
            if (coleta.Fluxo.Familia == Familias.Recursos)
            {
                coleta.Recursos.AddRange(LerRecursos(resposta.Corpo));
            }
            else if (baseDeTransacoes.Ligada)
            {
                await GravarNaBaseAsync(coleta, numero, resposta.Corpo, cancellationToken).ConfigureAwait(false);
            }

            caminho = coleta.Rota.Paginada ? ProximaPagina.ParaOProxy(pagina.Next) : null;
            if (coleta.Rota.Paginada && pagina.Next is not null && caminho is null)
            {
                await DevolverAsync(coleta).ConfigureAwait(false);
                return Falha(DesfechoDaColeta.FalhaTransitoria, relogio.GetUtcNow(), coleta.CorrelationId, "next_fora_do_formato");
            }
        }

        if (coleta.Rota.Paginada && primeiroFapi is { } fapi)
        {
            if (paginas.Count > 0)
            {
                paginas[0] = paginas[0] with { TotalRecordsDeclared = total, TotalPagesDeclared = totalDePaginas };
            }

            var resumo = new PaginacaoConcluida
            {
                EventId = IdDoEvento.De(TiposDeEvento.PaginacaoConcluida, Guid.NewGuid()),
                Source = Origens.Coleta,
                Environment = envio.Identidade.Environment,
                Producer = envio.Identidade.Producer,
                ProducedAt = relogio.GetUtcNow(),
                CorrelationId = coleta.CorrelationId,
                ServerOrgId = coleta.Consentimento.ServerOrgId,
                Endpoint = coleta.Endpoint,
                ApiVersion = coleta.Operacao.VersaoNaUrl,
                Family = coleta.Operacao.Familia,
                FirstFapiInteractionId = fapi,
                Pages = paginas,
            };
            if (!await GravarEventoAsync(coleta, resumo, cancellationToken).ConfigureAwait(false))
            {
                return Falha(DesfechoDaColeta.FalhaNoEnvio, relogio.GetUtcNow(), coleta.CorrelationId);
            }
        }

        return null;
    }

    /// <summary>
    /// Uma página: ficha de TPM, chamada, captura e as repetições da RN44. Devolve a resposta 2XX ou o desfecho que
    /// encerra a coleta.
    /// </summary>
    private async Task<(Pagina? Resposta, ResultadoDaExecucao? Desfecho)> BuscarPaginaAsync(
        Coleta coleta, string caminho, int numero, CancellationToken cancellationToken)
    {
        var repeticoes = 0;
        var tokenRecusado = false;
        while (true)
        {
            await trafego.PegarFichaAsync(coleta.Fluxo.Transmissora, coleta.Endpoint, coleta.Tpm, cancellationToken).ConfigureAwait(false);
            var valor = await token.ObterAsync(cancellationToken).ConfigureAwait(false);
            var fapi = Guid.NewGuid();
            var resposta = await proxy.ChamarAsync(new RequisicaoAoProxy(coleta.Fluxo.ConsentId, caminho, valor, fapi), cancellationToken).ConfigureAwait(false);
            coleta.UltimaChamada = new ChamadaFeita(caminho, fapi, resposta, repeticoes);
            if (!await CapturarAsync(coleta, caminho, fapi, resposta, cancellationToken).ConfigureAwait(false))
            {
                await DevolverAsync(coleta).ConfigureAwait(false);
                return (null, Falha(DesfechoDaColeta.FalhaNoEnvio, relogio.GetUtcNow(), coleta.CorrelationId));
            }

            metricas.Requisicao(resposta.Timeout ? "timeout" : resposta.Status?.ToString(CultureInfo.InvariantCulture) ?? "rede", coleta.Fluxo.Transmissora);
            var status = resposta.Status;
            if (numero == 1 && coleta.ChaveDaCota is { } chave && !coleta.CotaResolvida && status is >= 200 and < 300)
            {
                // Só a 2XX da primeira página conta (RN33). Até ela, a reserva continua; sem ela, é devolvida no fim.
                coleta.CotaResolvida = true;
                await cota.ConfirmarAsync(chave, cancellationToken).ConfigureAwait(false);
            }

            switch (status)
            {
                case 202 when coleta.Fluxo.Familia == Familias.Recursos && PreparacaoDosRecursos.NoPrazo(coleta.Fluxo.CriadoEm, relogio.GetUtcNow()):
                    // A transmissora ainda prepara a lista, no prazo oficial de 5 minutos: não é falha, e o Coletor
                    // pergunta de novo com espera crescente (RN46b, F07).
                    await DevolverAsync(coleta).ConfigureAwait(false);
                    var agora = relogio.GetUtcNow();
                    return (null, new ResultadoDaExecucao(
                        DesfechoDaColeta.EmPreparacao,
                        agora + PreparacaoDosRecursos.Espera(coleta.Fluxo.CriadoEm, agora),
                        CorrelationId: coleta.CorrelationId,
                        CodigoDeErro: "202"));
                case >= 200 and < 300 when !LeituraDaPagina.TemDados(resposta.Corpo.Span):
                    // Um 2XX sem data não é página: o 202 da API de Recursos diz que a lista ainda não está pronta, e
                    // contar a página vazia como sucesso apagaria os recursos e não avançaria nada (RN46a).
                    await DevolverAsync(coleta).ConfigureAwait(false);
                    return (null, Falha(DesfechoDaColeta.FalhaTransitoria, relogio.GetUtcNow(), coleta.CorrelationId, status == 200 ? LeituraDaPagina.RespostaSemDados : status.Value.ToString(CultureInfo.InvariantCulture)));
                case >= 200 and < 300:
                    return (new Pagina(resposta.Corpo, fapi), null);
                case 401 when CodigosDeErro.TemEnvelopeDoOpenFinance(resposta.Corpo):
                    // O 401 do banco vem no envelope do Open Finance: consentimento sem validade (RN52, research R4).
                    await DevolverAsync(coleta).ConfigureAwait(false);
                    return (null, Falha(DesfechoDaColeta.NaoAutorizado, relogio.GetUtcNow(), coleta.CorrelationId, "401"));
                case 401 when !tokenRecusado:
                    tokenRecusado = true;
                    await token.InvalidarAsync(valor, cancellationToken).ConfigureAwait(false);
                    continue;
                case 401:
                    // O proxy recusou o token renovado: não é o consentimento, então não bloqueia (UC05).
                    await DevolverAsync(coleta).ConfigureAwait(false);
                    metricas.TokenRecusado();
                    TokenRecusado(log, coleta.Fluxo.Transmissora);
                    return (null, Falha(DesfechoDaColeta.FalhaTransitoria, relogio.GetUtcNow(), coleta.CorrelationId, "token_do_proxy_recusado"));
                case 403:
                    await DevolverAsync(coleta).ConfigureAwait(false);
                    return (null, Falha403(CodigosDeErro.Ler(resposta.Corpo), relogio.GetUtcNow(), coleta.CorrelationId));
                case 423:
                    await DevolverAsync(coleta).ConfigureAwait(false);
                    return (null, Falha(DesfechoDaColeta.LimiteMensal, relogio.GetUtcNow(), coleta.CorrelationId));
                case 429 when numero == 1:
                    await DevolverAsync(coleta).ConfigureAwait(false);
                    return (null, new ResultadoDaExecucao(
                        DesfechoDaColeta.AguardandoRetry,
                        DesfechoDaColeta.ProximoVencimento(DesfechoDaColeta.AguardandoRetry, relogio.GetUtcNow(), resposta.RetryAfter),
                        CorrelationId: coleta.CorrelationId));
                case 429:
                    await Task.Delay(resposta.RetryAfter ?? DesfechoDaColeta.RetryPadrao, relogio, cancellationToken).ConfigureAwait(false);
                    continue;
                case 422 when ChaveDePaginacaoRecusada(resposta.Corpo):
                    await DevolverAsync(coleta).ConfigureAwait(false);
                    return (null, Falha(DesfechoDaColeta.PaginacaoRecusada, relogio.GetUtcNow(), coleta.CorrelationId, "PAGINATION_KEY"));
                case 422 when CodigosDeErro.ParametroDo422(CodigosDeErro.Ler(resposta.Corpo)) is { } parametro:
                    // Defeito do Coletor ou do catálogo: conta falha e alerta o time (RN54).
                    await DevolverAsync(coleta).ConfigureAwait(false);
                    metricas.ParametroInvalido(coleta.Endpoint, parametro);
                    ParametroRecusado(log, coleta.Endpoint, parametro);
                    return (null, Falha(DesfechoDaColeta.ParametroInvalido, relogio.GetUtcNow(), coleta.CorrelationId, parametro));
                case 529:
                    await trafego.FrearAsync(coleta.Fluxo.Transmissora, cancellationToken).ConfigureAwait(false);
                    break;
                case null:
                case >= 500:
                    break;
                default:
                    await DevolverAsync(coleta).ConfigureAwait(false);
                    return (null, Falha(DesfechoDaColeta.FalhaTransitoria, relogio.GetUtcNow(), coleta.CorrelationId, status.Value.ToString(CultureInfo.InvariantCulture)));
            }

            // 5xx, 529, timeout ou rede: a mesma URL, até o número de repetições, com espera crescente (RN44).
            if (repeticoes >= opcoes.Paginacao.Repeticoes)
            {
                await DevolverAsync(coleta).ConfigureAwait(false);
                return (null, Falha(
                    resposta.Timeout ? DesfechoDaColeta.Timeout : DesfechoDaColeta.FalhaTransitoria,
                    relogio.GetUtcNow(),
                    coleta.CorrelationId,
                    resposta.Timeout ? "timeout" : status?.ToString(CultureInfo.InvariantCulture) ?? "rede"));
            }

            var espera = opcoes.Paginacao.EsperaInicial * Math.Pow(2, repeticoes);
            repeticoes++;
            await Task.Delay(espera, relogio, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Monta e grava os eventos da requisição no buffer durável (RN10, RN45). Falso se algum foi descartado.</summary>
    private async Task<bool> CapturarAsync(Coleta coleta, string caminhoEConsulta, Guid fapi, RespostaDoProxy resposta, CancellationToken cancellationToken)
    {
        var interrogacao = caminhoEConsulta.IndexOf('?', StringComparison.Ordinal);
        var caminho = interrogacao < 0 ? caminhoEConsulta : caminhoEConsulta[..interrogacao];
        var consulta = interrogacao < 0 ? string.Empty : caminhoEConsulta[interrogacao..];
        var registro = new RegistroDeCaptura
        {
            CaptureId = Guid.NewGuid(),
            ConsentId = coleta.Fluxo.ConsentId,
            Metodo = "GET",
            Rota = caminho,
            Query = consulta,
            FapiEnviado = fapi.ToString("D"),
            FapiRecebido = resposta.FapiRecebido,
            Timestamp = resposta.Envio,
            PrimeiroByte = resposta.Status is null ? null : resposta.Fim,
            Fim = resposta.Fim,
            Desfecho = resposta.Timeout ? DesfechoDoRepasse.Timeout : resposta.Status is null ? DesfechoDoRepasse.FalhaDeConexao : DesfechoDoRepasse.Resposta,
            Status = resposta.Status,
            BytesDaResposta = resposta.Corpo.Length,
            Corpo = resposta.Status is null ? null : resposta.Corpo,
            CorpoAcimaDoTeto = resposta.CorpoAcimaDoTeto,
        };
        var eventos = MontadorDeEventos.Montar(
            registro,
            coleta.Resolvido,
            catalogo.Identificar("GET", caminho),
            FiltroDaColeta,
            new OrigemDosEventos(opcoes.ClientOrgId, opcoes.ClientSSId, envio.Identidade.Environment, envio.Identidade.Producer, opcoes.TetoDaPagina),
            relogio.GetUtcNow(),
            null,
            coleta.CorrelationId);
        for (var i = 0; i < eventos.Count; i++)
        {
            if (!await GravarEventoAsync(coleta, eventos[i], cancellationToken).ConfigureAwait(false))
            {
                return false;
            }
        }

        return true;
    }

    private async Task<bool> GravarEventoAsync(Coleta coleta, Evento evento, CancellationToken cancellationToken)
    {
        if (!await envio.GravarAsync(evento, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        if (evento is ChamadaCapturada)
        {
            coleta.EsperadosPcm++;
        }
        else
        {
            coleta.EsperadosMqd++;
        }

        return true;
    }

    /// <summary>Espera os dois ingestores aceitarem tudo o que a coleta mandou (RN16, research R7).</summary>
    private async Task<bool> EsperarAceiteAsync(Coleta coleta, CancellationToken cancellationToken)
    {
        var inicio = relogio.GetUtcNow();
        while (relogio.GetUtcNow() - inicio <= opcoes.Aceite.Prazo)
        {
            var (pcm, mqd) = await aceites.ContarAsync(coleta.CorrelationId, cancellationToken).ConfigureAwait(false);
            if (pcm >= coleta.EsperadosPcm && mqd >= coleta.EsperadosMqd)
            {
                await aceites.ApagarAsync(coleta.CorrelationId, cancellationToken).ConfigureAwait(false);
                return true;
            }

            if (await aceites.DesistiuAsync(coleta.CorrelationId, inicio.AddMinutes(-1), cancellationToken).ConfigureAwait(false))
            {
                return false;
            }

            await Task.Delay(opcoes.Aceite.Intervalo, relogio, cancellationToken).ConfigureAwait(false);
        }

        return false;
    }

    private async Task GravarNaBaseAsync(Coleta coleta, int numero, ReadOnlyMemory<byte> corpo, CancellationToken cancellationToken)
    {
        await baseDeTransacoes.GravarAsync(
            new PaginaColetada(
                coleta.Fluxo.Transmissora, coleta.Fluxo.Familia, coleta.Fluxo.Fluxo, coleta.Fluxo.ResourceId,
                coleta.Consentimento.DocumentHash, coleta.Consentimento.VersaoDaChave, coleta.CorrelationId, numero, relogio.GetUtcNow(), corpo),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A maior versão do catálogo para a API e o caminho, tirando as desligadas para a coleta (RN92).</summary>
    private OperacaoDoCatalogo? Operacao(string api, string caminho)
    {
        OperacaoDoCatalogo? melhor = null;
        foreach (var operacao in catalogo.Operacoes)
        {
            if (operacao.Api != api || operacao.Caminho != caminho || operacao.Metodo != "GET"
                || configuracao?.Atual.VersaoDesligada(api, operacao.VersaoNaUrl) == true)
            {
                continue;
            }

            if (melhor is null || NumeroDaVersao(operacao.VersaoNaUrl) > NumeroDaVersao(melhor.VersaoNaUrl))
            {
                melhor = operacao;
            }
        }

        return melhor;
    }

    private async ValueTask<int> TpmAsync(ClasseDoEndpoint? classe, string transmissora, CancellationToken cancellationToken) => classe switch
    {
        { Tpm: Tpm.Fixo fixo } => fixo.Valor,
        { Tpm: Tpm.FaixaQca } => FaixaDeTpm.Alta(await qca.ContarAsync(transmissora, cancellationToken).ConfigureAwait(false)),
        { Frequencia: ClasseDeFrequencia.Baixa } => 1_000,
        { Frequencia: ClasseDeFrequencia.Media } => 1_500,
        { Frequencia: ClasseDeFrequencia.MediaAlta } => 2_000,
        _ => 1_000,
    };

    private static string Consulta(RotaDoFluxo rota, Janela janela)
    {
        var partes = new List<string>();
        if (janela.De is { } de && janela.Ate is { } ate)
        {
            partes.Add($"{rota.FiltroDe}={de:yyyy-MM-dd}");
            partes.Add($"{rota.FiltroAte}={ate:yyyy-MM-dd}");
        }

        if (rota.Paginada)
        {
            partes.Add("page-size=1000");
        }

        return partes.Count == 0 ? string.Empty : "?" + string.Join('&', partes);
    }

    private static ResumoDaPagina Ler(ReadOnlyMemory<byte> corpo, string campoDoId)
    {
        try
        {
            using var documento = JsonDocument.Parse(corpo);
            return LeituraDaPagina.Ler(documento.RootElement, campoDoId);
        }
        catch (JsonException)
        {
            return new ResumoDaPagina(0, [], null, null, null);
        }
    }

    private static List<RecursoDaApi> LerRecursos(ReadOnlyMemory<byte> corpo)
    {
        var recursos = new List<RecursoDaApi>();
        try
        {
            using var documento = JsonDocument.Parse(corpo);
            if (documento.RootElement.TryGetProperty("data", out var dados) && dados.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in dados.EnumerateArray())
                {
                    if (Texto(item, "type") is { } tipo && Texto(item, "resourceId") is { } id && Texto(item, "status") is { } status)
                    {
                        recursos.Add(new RecursoDaApi(tipo, id, status));
                    }
                }
            }
        }
        catch (JsonException)
        {
            // Uma página fora do formato não traz recursos.
        }

        return recursos;
    }

    private static bool ChaveDePaginacaoRecusada(ReadOnlyMemory<byte> corpo)
    {
        var texto = Encoding.UTF8.GetString(corpo.Span);
        return texto.Contains("PAGINATION_KEY", StringComparison.OrdinalIgnoreCase) || texto.Contains("PAGINACAO", StringComparison.OrdinalIgnoreCase);
    }

    private static string? Texto(JsonElement objeto, string campo) =>
        objeto.TryGetProperty(campo, out var valor) && valor.ValueKind == JsonValueKind.String ? valor.GetString() : null;

    private static int NumeroDaVersao(string versao) =>
        int.TryParse(versao.TrimStart('v', 'V'), NumberStyles.None, CultureInfo.InvariantCulture, out var numero) ? numero : 0;

    private static ResultadoDaExecucao Falha(string desfecho, DateTimeOffset agora, string? correlationId = null, string? codigo = null) =>
        new(desfecho, DesfechoDaColeta.ProximoVencimento(desfecho, agora), CorrelationId: correlationId, CodigoDeErro: codigo ?? desfecho);

    /// <summary>O desfecho do 403 pelo código do recurso (RN53), com o código que decidiu. Sem código conhecido, falha transitória.</summary>
    private static ResultadoDaExecucao Falha403(IReadOnlyList<string> codigos, DateTimeOffset agora, string correlationId)
    {
        for (var i = 0; i < codigos.Count; i++)
        {
            if (CodigosDeErro.DesfechoDo403([codigos[i]]) is { } desfecho)
            {
                return Falha(desfecho, agora, correlationId, codigos[i]);
            }
        }

        return Falha(DesfechoDaColeta.FalhaTransitoria, agora, correlationId, "403");
    }

    /// <summary>Uma reserva que ainda não virou consumo é devolvida (RN34). Depois da 2XX, não faz nada.</summary>
    private async Task DevolverAsync(Coleta coleta)
    {
        if (coleta.ChaveDaCota is { } chave && !coleta.CotaResolvida)
        {
            coleta.ChaveDaCota = null;
            await cota.DevolverAsync(chave, CancellationToken.None).ConfigureAwait(false);
        }
    }

    [LoggerMessage(EventId = 5003, EventName = "Coleta.TokenRecusado", Level = LogLevel.Error, Message = "O proxy recusou o token do proxy duas vezes na coleta da transmissora {Transmissora}; confira a credencial do proxy")]
    private static partial void TokenRecusado(ILogger logger, string transmissora);

    [LoggerMessage(EventId = 5004, EventName = "Coleta.ParametroRecusado", Level = LogLevel.Error, Message = "A transmissora recusou um parâmetro da coleta em {Endpoint} ({Codigo}): defeito do Coletor ou do catálogo (RN54)")]
    private static partial void ParametroRecusado(ILogger logger, string endpoint, string codigo);

    [LoggerMessage(EventId = 5001, EventName = "Coleta.SemSucesso", Level = LogLevel.Information, Message = "Coleta do fluxo {Fluxo} terminou com {Desfecho}")]
    private static partial void ColetaSemSucesso(ILogger logger, string fluxo, string desfecho);

    private sealed record Pagina(ReadOnlyMemory<byte> Corpo, Guid Fapi);

    /// <summary>O que a execução viu: o endpoint, quando chegou a ser escolhido, e a coleta, quando chegou a começar.</summary>
    private sealed class RastroDaColeta
    {
        public string? Endpoint { get; set; }

        public Coleta? Coleta { get; set; }
    }

    /// <summary>A última chamada ao proxy de uma coleta, para a última falha (RN96).</summary>
    private sealed record ChamadaFeita(string Caminho, Guid Fapi, RespostaDoProxy Resposta, int Repeticoes)
    {
        public ChamadaQueFalhou Montar(Coleta coleta)
        {
            var houveResposta = Resposta.Status is not null;
            var (corpo, truncado, motivo) = CorpoDaFalha.Guardar(houveResposta, Resposta.Corpo, Resposta.CorpoAcimaDoTeto);
            return new ChamadaQueFalhou(
                "GET",
                Caminho,
                coleta.Endpoint,
                Resposta.Status,
                Resposta.Timeout,
                Fapi.ToString("D"),
                Resposta.FapiRecebido,
                coleta.CorrelationId,
                Repeticoes,
                Resposta.Envio,
                Resposta.Fim >= Resposta.Envio ? (long)(Resposta.Fim - Resposta.Envio).TotalMilliseconds : null,
                houveResposta ? CodigosDeErro.Ler(Resposta.Corpo) : [],
                corpo,
                truncado,
                motivo);
        }
    }

    /// <summary>O estado de uma coleta em andamento.</summary>
    private sealed class Coleta(
        FluxoPego fluxo, RotaDoFluxo rota, Consentimento consentimento, OperacaoDoCatalogo operacao, string endpoint, int tpm, string correlationId, ChaveDaCota? chave)
    {
        public FluxoPego Fluxo { get; } = fluxo;

        public RotaDoFluxo Rota { get; } = rota;

        public Consentimento Consentimento { get; } = consentimento;

        public OperacaoDoCatalogo Operacao { get; } = operacao;

        public string Endpoint { get; } = endpoint;

        public int Tpm { get; } = tpm;

        public string CorrelationId { get; } = correlationId;

        public ChaveDaCota? ChaveDaCota { get; set; } = chave;

        public bool CotaResolvida { get; set; }

        public ChamadaFeita? UltimaChamada { get; set; }

        public int EsperadosPcm { get; set; }

        public int EsperadosMqd { get; set; }

        public List<RecursoDaApi> Recursos { get; } = [];

        public ConsentimentoResolvido Resolvido { get; } = new(
            consentimento.ConsentId,
            consentimento.ServerOrgId,
            consentimento.EndpointUriPrefix,
            consentimento.DocumentHash,
            consentimento.VersaoDaChave,
            consentimento.Contas.ToDictionary(c => c.AccountId, c => c.AccountHash, StringComparer.Ordinal));
    }
}
