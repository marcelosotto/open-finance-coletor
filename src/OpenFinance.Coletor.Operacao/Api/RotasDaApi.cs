using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using OpenFinance.Coletor.Coleta.Configuracao;
using OpenFinance.Coletor.Coleta.Consentimentos;
using OpenFinance.Coletor.Coleta.Fluxos;
using OpenFinance.Coletor.Coleta.Operacao;
using OpenFinance.Coletor.Coleta.Saude;
using OpenFinance.Coletor.Dominio.Configuracao;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Dominio.Saude;

namespace OpenFinance.Coletor.Operacao.Api;

/// <summary>As rotas de <c>/api/v1</c> (UC16, UC17, openapi/coletor-operacao.yaml).</summary>
public static class RotasDaApi
{
    public const int LimitePadrao = 100;
    public const int LimiteMaximo = 500;
    public const int TetoDaReativacao = 500;
    public const int LimitePadraoDosRegistros = 50;
    public const int LimiteMaximoDosRegistros = 200;

    public static void MapearApi(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var api = app.MapGroup("/api/v1").AddEndpointFilter(async (contexto, proximo) =>
        {
            try
            {
                return await proximo(contexto).ConfigureAwait(false);
            }
            catch (Exception erro) when (Problemas.De(contexto.HttpContext, erro) is not null)
            {
                return Problemas.De(contexto.HttpContext, erro);
            }
        });

        api.MapPost("/consentimentos/consultas", ConsultarAsync);
        api.MapGet("/saude", (Delegate)SaudeAsync);
        api.MapGet("/saude/series", SeriesAsync);
        api.MapGet("/fluxos", FluxosAsync);
        api.MapGet("/fluxos/resumo", ResumoAsync);
        api.MapGet("/fluxos/registros", RegistrosAsync);
        api.MapGet("/fluxos/falha", UltimaFalhaAsync);
        api.MapGet("/erros", ErrosAsync);
        api.MapGet("/erros/evolucao", EvolucaoDosErrosAsync);
        api.MapPost("/fluxos/reativacoes", (Delegate)ReativarAsync);
        api.MapGet("/auditoria", AuditoriaAsync);
        api.MapGet("/configuracao/historico", HistoricoAsync);
        api.MapGet("/configuracao/{secao}", LerSecaoAsync);
        api.MapPut("/configuracao/{secao}", MudarSecaoAsync);
        api.MapGet("/transmissoras", TransmissorasAsync);
        api.MapPost("/transmissoras", CadastrarAsync);
        api.MapGet("/transmissoras/{organisationId}", TransmissoraAsync);
        api.MapPatch("/transmissoras/{organisationId}", MudarTransmissoraAsync);
        api.MapGet("/alertas", AlertasAsync);
    }

    // ---------- Consentimentos (UC16)

    private sealed record HashDoPedido(string Hash, string HmacKeyVersion);

    private sealed record PedidoDeConsulta(
        IReadOnlyList<HashDoPedido>? DocumentHashes = null,
        IReadOnlyList<HashDoPedido>? AccountHashes = null,
        string? ConsentId = null,
        int? Limite = null,
        string? Cursor = null);

    private static async Task<IResult> ConsultarAsync(HttpContext contexto, IConsultaDeConsentimentos consulta, TimeProvider relogio)
    {
        // O corpo traz pseudônimos: nunca vai para log, trace nem métrica (RN88).
        var pedido = await LerCorpoAsync<PedidoDeConsulta>(contexto).ConfigureAwait(false);
        var erros = new List<ErroDeCampo>();
        var criterios = (pedido.DocumentHashes is not null ? 1 : 0) + (pedido.AccountHashes is not null ? 1 : 0) + (pedido.ConsentId is not null ? 1 : 0);
        if (criterios != 1)
        {
            erros.Add(new("criterio", "mande exatamente um critério: documentHashes, accountHashes ou consentId."));
        }

        Hashes(erros, "documentHashes", pedido.DocumentHashes);
        Hashes(erros, "accountHashes", pedido.AccountHashes);
        if (pedido.ConsentId is { } id && string.IsNullOrWhiteSpace(id))
        {
            erros.Add(new("consentId", "o consentId não pode ser vazio."));
        }

        var limite = pedido.Limite ?? LimitePadrao;
        if (limite is < 1 or > LimiteMaximo)
        {
            erros.Add(new("limite", $"o limite vai de 1 a {LimiteMaximo}."));
        }

        if (erros.Count > 0)
        {
            throw new ValorInvalidoException(erros);
        }

        const string rota = "consentimentos";
        var pagina = await consulta.ConsultarAsync(
            new CriterioDaConsulta(Converter(pedido.DocumentHashes), Converter(pedido.AccountHashes), pedido.ConsentId),
            limite,
            Cursor.Ler(rota, pedido.Cursor),
            relogio.GetUtcNow(),
            contexto.RequestAborted).ConfigureAwait(false);
        return Results.Ok(Lista(rota, pagina, c => new
        {
            consentId = c.ConsentId,
            transmissora = new { organisationId = c.OrganisationId, nome = c.NomeDaTransmissora },
            status = c.Status,
            permissions = c.Permissions,
            atualizadoEm = Data(c.AtualizadoEm),
            rejection = c.Rejection is { } r ? new { rejectedBy = r.RejectedBy, reason = new { code = r.Code } } : null,
            recursos = c.Recursos.Select(x => new { resourceId = x.ResourceId, type = x.Type, status = x.Status }),
            fluxos = c.Fluxos.Select(Fluxo),
        }, c => c.ConsentId));
    }

    private static void Hashes(List<ErroDeCampo> erros, string campo, IReadOnlyList<HashDoPedido>? hashes)
    {
        if (hashes is null)
        {
            return;
        }

        if (hashes.Count is 0 or > 10)
        {
            erros.Add(new(campo, "mande de 1 a 10 pseudônimos, um por versão da chave."));
        }

        if (hashes.Any(h => h.Hash is null || h.Hash.Length != 64 || !h.Hash.All(char.IsAsciiHexDigitLower) || string.IsNullOrWhiteSpace(h.HmacKeyVersion)))
        {
            erros.Add(new(campo, "cada item precisa de hash com 64 hexadecimais minúsculos e hmacKeyVersion."));
        }
    }

    private static List<HashComVersao>? Converter(IReadOnlyList<HashDoPedido>? hashes) => hashes?.Select(h => new HashComVersao(h.Hash, h.HmacKeyVersion)).ToList();

    // ---------- Saúde e alertas (UC10)

    private static async Task<IResult> SaudeAsync(HttpContext contexto)
    {
        var painel = contexto.RequestServices.GetService<PainelDeSaude>() ?? throw new IndisponivelException("a saúde roda nas instâncias com o papel coleta.");
        var saude = await painel.CalcularAsync(contexto.RequestAborted).ConfigureAwait(false);
        var releitura = await ReleituraAsync(contexto).ConfigureAwait(false);
        return Results.Ok(new
        {
            semaforo = saude.Semaforo.Texto(),
            motivo = saude.Motivo,
            atualizadoEm = Data(saude.AtualizadoEm),
            transmissoras = saude.Transmissoras.Select(t => new
            {
                organisationId = t.OrganisationId,
                nome = t.Nome,
                cor = t.Cor.Texto(),
                vencidos = t.Vencidos,
                atrasoMinutos = t.AtrasoMinutos,
                coletasUltimaHora = t.ColetasUltimaHora,
                respostas429 = t.Respostas429,
                respostas423 = t.Respostas423,
                respostas529 = t.Respostas529,
                taxaDeErro = t.TaxaDeErro,
                emQuarentena = t.EmQuarentena,
                bloqueados = t.Bloqueados,
            }),
            captura = new { chamadasPorResultado = saude.Captura.ChamadasPorResultado, descartesPorMotivo = saude.Captura.DescartesPorMotivo },
            envio = new
            {
                aceitesPorDestino = saude.Envio.AceitesPorDestino,
                recusasPorDestino = saude.Envio.RecusasPorDestino,
                descartesPorMotivo = saude.Envio.DescartesPorMotivo,
                bufferTamanho = saude.Envio.BufferTamanho,
                bufferIdadeMaisAntigoSegundos = saude.Envio.BufferIdadeMaisAntigoSegundos,
            },
            baseDeTransacoes = new { gravadosUltimaHora = saude.BaseDeTransacoes.Gravadas, falhasUltimaHora = saude.BaseDeTransacoes.Falhas },
            instancias = new { ativas = saude.InstanciasAtivas, paradas = saude.InstanciasParadas },
            releitura,
        });
    }

    /// <summary>A última rodada da conferência da lista e a última que deu certo (RN81a); nula onde a conferência não roda.</summary>
    private static async Task<object?> ReleituraAsync(HttpContext contexto)
    {
        if (contexto.RequestServices.GetService<IRegistroDeConferencias>() is not { } registro)
        {
            return null;
        }

        var ultima = await registro.UltimaTerminadaAsync(contexto.RequestAborted).ConfigureAwait(false);
        var (ultimaComSucesso, _) = await registro.SituacaoAsync(contexto.RequestAborted).ConfigureAwait(false);
        return new
        {
            ultima = ultima is null ? null : new
            {
                tipo = ultima.Tipo,
                inicio = Data(ultima.Inicio),
                fim = Data(ultima.Fim),
                resultado = ultima.Resultado,
                lidos = ultima.Lidos,
                gravados = ultima.Gravados,
                falha = ultima.Falha,
            },
            ultimaComSucessoEm = Data(ultimaComSucesso),
        };
    }

    private static async Task<IResult> SeriesAsync(HttpContext contexto, string? de, string? ate, string? transmissora)
    {
        var painel = contexto.RequestServices.GetService<PainelDeSaude>() ?? throw new IndisponivelException("a saúde roda nas instâncias com o papel coleta.");
        var inicio = DataDoPedido("de", de);
        var fim = DataDoPedido("ate", ate);
        if (JanelaDaSerie.Validar(inicio, fim) is { } erro)
        {
            throw new ValorInvalidoException([new ErroDeCampo("ate", erro)]);
        }

        var pontos = await painel.SerieAsync(inicio, fim, transmissora, contexto.RequestAborted).ConfigureAwait(false);
        return Results.Ok(new
        {
            itens = pontos.Select(p => new
            {
                em = Data(p.Em),
                vencidos = p.Vencidos,
                coletasPorMinuto = p.Coletas,
                bufferTamanho = p.BufferTamanho,
                bufferIdadeMaisAntigoSegundos = p.BufferIdadeSegundos,
            }),
        });
    }

    private static async Task<IResult> AlertasAsync(HttpContext contexto, IAlertasPaginados alertas, string? estado, string? nivel, string? limite, string? cursor)
    {
        if (estado is not null and not ("aberto" or "resolvido"))
        {
            throw new ValorInvalidoException([new ErroDeCampo("estado", "use aberto ou resolvido.")]);
        }

        if (nivel is not null and not ("vermelho" or "amarelo" or "informativo"))
        {
            throw new ValorInvalidoException([new ErroDeCampo("nivel", "use vermelho, amarelo ou informativo.")]);
        }

        const string rota = "alertas";
        var pagina = await alertas.ListarAsync(estado, nivel, Limite(limite), Cursor.Ler(rota, cursor), contexto.RequestAborted).ConfigureAwait(false);
        return Results.Ok(Lista(rota, pagina, a => new
        {
            alertaId = a.AlertaId,
            tipo = a.Tipo,
            nivel = a.Nivel,
            estado = a.Estado,
            abertoEm = Data(a.AbertoEm),
            resolvidoEm = Data(a.ResolvidoEm),
            transmissora = a.Transmissora,
            detalhe = a.Detalhe,
        }, a => string.Create(CultureInfo.InvariantCulture, $"{a.AbertoEm.ToUnixTimeMilliseconds()}|{a.AlertaId}")));
    }

    // ---------- Fluxos e auditoria (UC08, C-06)

    private sealed record PedidoDeReativacaoDaApi(IReadOnlyList<string> FluxoIds);

    private static async Task<IResult> FluxosAsync(
        HttpContext contexto,
        IListaDeFluxos fluxos,
        TimeProvider relogio,
        string? estado,
        string? transmissora,
        string? familia,
        string? atrasados,
        string? consentId,
        string? resourceId,
        string? ordem,
        string? limite,
        string? cursor,
        string? fluxo,
        string? desfecho,
        string? codigo,
        string? comFalha)
    {
        if (comFalha is not (null or "true" or "false"))
        {
            throw new ValorInvalidoException([new ErroDeCampo("comFalha", "use true ou false.")]);
        }

        if (estado is not (null or EstadosDoFluxo.Ativo or EstadosDoFluxo.Desligado or EstadosDoFluxo.EmQuarentena or EstadosDoFluxo.Bloqueado))
        {
            throw new ValorInvalidoException([new ErroDeCampo("estado", "use ativo, desligado, em_quarentena ou bloqueado, ou nenhum para todos.")]);
        }

        if (atrasados is not (null or "true" or "false"))
        {
            throw new ValorInvalidoException([new ErroDeCampo("atrasados", "use true ou false.")]);
        }

        if (ordem is not (null or OrdensDaLista.ProximaColeta or OrdensDaLista.UltimaFalha))
        {
            throw new ValorInvalidoException([new ErroDeCampo("ordem", "use proximaColeta ou ultimaFalha, ou nenhuma para a ordem por fluxoId.")]);
        }

        // O cursor vale só para o mesmo estado e a mesma ordem (research R6 da spec 009).
        var pelaProximaColeta = ordem is OrdensDaLista.ProximaColeta;
        var pelaUltimaFalha = ordem is OrdensDaLista.UltimaFalha;
        var rota = "fluxos:" + (ordem is not null ? ordem + ":" : string.Empty) + (estado ?? "*");
        var pedido = new PedidoDaListaDeFluxos(estado, transmissora, familia, atrasados is "true", consentId, resourceId, pelaProximaColeta, fluxo, desfecho, codigo, comFalha is "true", pelaUltimaFalha);
        var pagina = await fluxos.ListarAsync(pedido, Limite(limite), Cursor.Ler(rota, cursor), relogio.GetUtcNow(), contexto.RequestAborted).ConfigureAwait(false);
        return Results.Ok(Lista(rota, pagina, Fluxo, f =>
            pelaUltimaFalha ? new PosicaoNaAgenda(f.UltimaFalhaEm, f.FluxoId).Chave()
            : pelaProximaColeta ? new PosicaoNaAgenda(f.ProximoVencimento, f.FluxoId).Chave() : f.FluxoId));
    }

    private static async Task<IResult> ResumoAsync(HttpContext contexto, IListaDeFluxos fluxos, TimeProvider relogio)
    {
        var resumo = await fluxos.ResumirAsync(relogio.GetUtcNow(), contexto.RequestAborted).ConfigureAwait(false);
        return Results.Ok(new
        {
            atualizadoEm = Data(resumo.AtualizadoEm),
            totais = Contagem(resumo.Totais),
            itens = resumo.Itens.Select(t => new
            {
                organisationId = t.OrganisationId,
                nome = t.Nome,
                ativa = t.Ativa,
                total = t.Contagem.Total,
                ativos = t.Contagem.Ativos,
                desligados = t.Contagem.Desligados,
                emQuarentena = t.Contagem.EmQuarentena,
                bloqueados = t.Contagem.Bloqueados,
                vencidos = t.Contagem.Vencidos,
                vencidoMaisAntigoEm = Data(t.VencidoMaisAntigoEm),
                atrasoMinutos = t.AtrasoMinutos,
                ultimaColetaEm = Data(t.UltimaColetaEm),
                familias = t.Familias.Select(f => new
                {
                    familia = f.Familia,
                    total = f.Contagem.Total,
                    ativos = f.Contagem.Ativos,
                    desligados = f.Contagem.Desligados,
                    emQuarentena = f.Contagem.EmQuarentena,
                    bloqueados = f.Contagem.Bloqueados,
                    vencidos = f.Contagem.Vencidos,
                }),
            }),
        });
    }

    private static object Contagem(ContagemDeFluxos c) => new
    {
        total = c.Total,
        ativos = c.Ativos,
        desligados = c.Desligados,
        emQuarentena = c.EmQuarentena,
        bloqueados = c.Bloqueados,
        vencidos = c.Vencidos,
    };

    private static async Task<IResult> ReativarAsync(HttpContext contexto)
    {
        var autoria = Cabecalhos.Autoria(contexto);
        var pedido = await LerCorpoAsync<PedidoDeReativacaoDaApi>(contexto).ConfigureAwait(false);
        if (pedido.FluxoIds is null || pedido.FluxoIds.Count is 0 or > TetoDaReativacao || pedido.FluxoIds.Any(string.IsNullOrWhiteSpace))
        {
            throw new ValorInvalidoException([new ErroDeCampo("fluxoIds", $"mande de 1 a {TetoDaReativacao} fluxoIds, sem vazios.")]);
        }

        var reativacao = contexto.RequestServices.GetService<IReativacaoDeFluxos>()
            ?? throw new IndisponivelException("a reativação roda nas instâncias com o papel coleta e o proxy configurado.");
        var ids = pedido.FluxoIds.Distinct(StringComparer.Ordinal).ToList();
        var resultados = await reativacao.ReativarAsync(
            new PedidoDeReativacao(new FiltroDeFluxos(Ids: ids), autoria.Usuario, autoria.Motivo, autoria.CorrelationId, autoria.Perfil, autoria.Aprovador, autoria.PropostaId),
            contexto.RequestAborted).ConfigureAwait(false);
        var porId = resultados.ToDictionary(r => r.FluxoId, r => r.Resultado, StringComparer.Ordinal);
        return Results.Ok(new
        {
            resultados = ids.Select(id => new { fluxoId = id, resultado = porId.GetValueOrDefault(id) ?? ResultadosDaReativacao.NaoEncontrado }),
        });
    }

    /// <summary>
    /// O payload guardado da última coleta de um fluxo, lido da base de transações, para a busca do cliente no back-office
    /// (RN47a). O fluxo vem do MongoDB pelo id, porque o resourceId pode ter dois-pontos. O pseudônimo não sai nem vai para log.
    /// </summary>
    private static async Task<IResult> RegistrosAsync(HttpContext contexto, IFluxosDaOperacao fluxos, ILeituraDaBaseDeTransacoes baseDeTransacoes, string? id, string? limite)
    {
        var erros = new List<ErroDeCampo>();
        if (string.IsNullOrWhiteSpace(id))
        {
            erros.Add(new("id", "o id do fluxo é obrigatório."));
        }

        var quantos = LimitePadraoDosRegistros;
        if (limite is not null && !(int.TryParse(limite, NumberStyles.None, CultureInfo.InvariantCulture, out quantos) && quantos is >= 1 and <= LimiteMaximoDosRegistros))
        {
            erros.Add(new("limite", $"o limite vai de 1 a {LimiteMaximoDosRegistros}."));
        }

        if (erros.Count > 0)
        {
            // O mesmo formato de erro por campo das outras rotas, com o 400 do contrato desta rota.
            var invalido = new ValorInvalidoException(erros);
            return Problemas.Criar(contexto, StatusCodes.Status400BadRequest, "Pedido inválido", invalido.Message, invalido.Erros);
        }

        var encontrados = await fluxos.ListarAsync(new FiltroDeFluxos(Ids: [id!]), 1, contexto.RequestAborted).ConfigureAwait(false);
        var fluxo = encontrados.Count > 0 ? encontrados[0] : throw new NaoEncontradoException("o fluxo não existe.");
        UltimaColetaGuardada ultima;
        try
        {
            ultima = await baseDeTransacoes.UltimaColetaAsync(
                new RecursoNaBase(fluxo.Transmissora, fluxo.Familia, fluxo.Fluxo, fluxo.ResourceId ?? string.Empty), quantos, contexto.RequestAborted).ConfigureAwait(false);
        }
        catch (HttpRequestException erro)
        {
            throw new IndisponivelException("a base de transações não respondeu.", erro);
        }
        catch (TaskCanceledException erro) when (!contexto.RequestAborted.IsCancellationRequested)
        {
            throw new IndisponivelException("a base de transações não respondeu.", erro);
        }

        if (ultima.Desligada)
        {
            throw new IndisponivelException("a base de transações está desligada neste ambiente");
        }

        return Results.Ok(new
        {
            fluxoId = fluxo.Id,
            transmissora = fluxo.Transmissora,
            familia = fluxo.Familia,
            fluxo = fluxo.Fluxo,
            resourceId = fluxo.ResourceId,
            coletadoEm = Data(ultima.ColetadoEm),
            correlationId = ultima.CorrelationId,
            total = ultima.Total,
            registros = ultima.Registros.Select(r => new { pagina = r.Pagina, registro = Json(r.RegistroJson) }),
        });
    }

    private static async Task<IResult> AuditoriaAsync(HttpContext contexto, ILeituraDaAuditoria auditoria, string? fluxoId, string? limite, string? cursor)
    {
        if (string.IsNullOrWhiteSpace(fluxoId))
        {
            throw new ValorInvalidoException([new ErroDeCampo("fluxoId", "o fluxoId é obrigatório.")]);
        }

        var rota = "auditoria:" + fluxoId;
        var pagina = await auditoria.ListarAsync(fluxoId, Limite(limite), Cursor.Ler(rota, cursor), contexto.RequestAborted).ConfigureAwait(false);
        return Results.Ok(Lista(rota, pagina, r => new
        {
            id = r.Id,
            chave = r.FluxoId,
            acao = r.Acao,
            usuario = r.Usuario,
            perfil = r.Perfil,
            motivo = r.Motivo,
            aprovador = r.Aprovador,
            propostaId = r.PropostaId,
            correlationId = r.CorrelationId,
            antes = Json(r.AntesJson),
            depois = Json(r.DepoisJson),
            em = Data(r.Em),
        }, r => string.Create(CultureInfo.InvariantCulture, $"{r.Em.ToUnixTimeMilliseconds()}|{r.Id}")));
    }

    private static object Fluxo(FluxoConsultado f) => new
    {
        fluxoId = f.FluxoId,
        transmissora = f.Transmissora,
        consentId = f.ConsentId,
        resourceId = f.ResourceId,
        familia = f.Familia,
        fluxo = f.Fluxo,
        estado = f.Estado,
        motivo = f.Motivo,
        periodicidade = f.Periodicidade,
        dataCoberta = f.DataCoberta,
        ultimaColetaEm = Data(f.UltimaColetaEm),
        ultimoDesfecho = f.UltimoDesfecho,
        ultimoCodigoDeErro = f.UltimoCodigoDeErro,
        falhasSeguidas = f.FalhasSeguidas,
        proximoVencimento = Data(f.ProximoVencimento),
        atrasoMinutos = f.AtrasoMinutos,
        ultimoCorrelationId = f.UltimoCorrelationId,
        ultimaFalhaEm = Data(f.UltimaFalhaEm),
        faltamParaQuarentena = f.FaltamParaQuarentena,
    };

    // ---------- Zoom dos erros (RN95, RN96)

    private const string BaseDesligada = "a base de transações está desligada neste ambiente";

    /// <summary>O painel, só com a base de transações ligada: a tabela de execuções segue a mesma configuração (ADR-012).</summary>
    private static PainelDeErros PainelDeErros(HttpContext contexto)
    {
        var painel = contexto.RequestServices.GetService<PainelDeErros>() ?? throw new IndisponivelException("o zoom dos erros roda nas instâncias com o papel operacao.");
        return painel.Ligada ? painel : throw new IndisponivelException(BaseDesligada);
    }

    /// <summary>Uma leitura do ClickHouse que não respondeu vira 503, como nos registros do fluxo.</summary>
    private static async Task<T> DaBaseAsync<T>(HttpContext contexto, Func<Task<T>> leitura)
    {
        try
        {
            return await leitura().ConfigureAwait(false);
        }
        catch (HttpRequestException erro)
        {
            throw new IndisponivelException("a base de transações não respondeu.", erro);
        }
        catch (TaskCanceledException erro) when (!contexto.RequestAborted.IsCancellationRequested)
        {
            throw new IndisponivelException("a base de transações não respondeu.", erro);
        }
    }

    private static int Horas(string? horas, int padrao)
    {
        if (horas is null)
        {
            return padrao;
        }

        if (!int.TryParse(horas, NumberStyles.None, CultureInfo.InvariantCulture, out var valor) || OpenFinance.Coletor.Coleta.Saude.PainelDeErros.ValidarHoras(valor) is not null)
        {
            throw new ValorInvalidoException([new ErroDeCampo("horas", OpenFinance.Coletor.Coleta.Saude.PainelDeErros.ValidarHoras(0)!)]);
        }

        return valor;
    }

    private static async Task<IResult> ErrosAsync(HttpContext contexto, string? transmissora, string? horas)
    {
        var janela = Horas(horas, 1);
        var painel = PainelDeErros(contexto);
        var resumo = await DaBaseAsync(contexto, () => painel.ResumirAsync(transmissora, janela, contexto.RequestAborted)).ConfigureAwait(false);
        return Results.Ok(new
        {
            atualizadoEm = Data(resumo.AtualizadoEm),
            de = Data(resumo.De),
            ate = Data(resumo.Ate),
            horas = resumo.Horas,
            totais = new
            {
                coletas = resumo.Totais.Coletas,
                comFalha = resumo.Totais.ComFalha,
                semSucesso = resumo.Totais.SemSucesso,
                taxaDeErro = Math.Round(resumo.Totais.TaxaDeErro, 4),
            },
            itens = resumo.Itens.Select(i => new
            {
                transmissora = i.Chave.Transmissora,
                nome = i.Nome,
                familia = i.Chave.Familia,
                fluxo = i.Chave.Fluxo,
                endpoint = i.Chave.Endpoint,
                desfecho = i.Chave.Desfecho,
                codigo = i.Chave.Codigo,
                contaFalha = i.ContaFalha,
                ocorrencias = i.Ocorrencias,
                coletasDoEndpoint = i.ColetasDoEndpoint,
                fluxosAfetados = i.FluxosAfetados,
                ultimaEm = Data(i.UltimaEm),
                aindaAcontecendo = i.AindaAcontecendo,
                explicacao = i.Explicacao.Frase,
                regra = i.Explicacao.Regra,
            }),
        });
    }

    private static async Task<IResult> EvolucaoDosErrosAsync(
        HttpContext contexto, string? transmissora, string? familia, string? fluxo, string? endpoint, string? desfecho, string? codigo, string? horas)
    {
        var janela = Horas(horas, 24);
        var painel = PainelDeErros(contexto);
        var evolucao = await DaBaseAsync(contexto, () => painel.EvolucaoAsync(new FiltroDosErros(transmissora, familia, fluxo, endpoint, desfecho, codigo), janela, contexto.RequestAborted)).ConfigureAwait(false);
        return Results.Ok(new
        {
            de = Data(evolucao.De),
            ate = Data(evolucao.Ate),
            horas = evolucao.Horas,
            itens = evolucao.Itens.Select(h => new { hora = Data(h.Hora), coletas = h.Coletas, comFalha = h.ComFalha, ocorrencias = h.Ocorrencias }),
            inicioDoProblema = Data(evolucao.InicioDoProblema),
            comecouAntesDaJanela = evolucao.ComecouAntesDaJanela,
            ultimaEm = Data(evolucao.UltimaEm),
            aindaAcontecendo = evolucao.AindaAcontecendo,
        });
    }

    /// <summary>
    /// A última falha do fluxo, com a chamada que falhou (RN96): o estado do fluxo vem do MongoDB pelo id, e a falha, da
    /// tabela de execuções da base de transações (ADR-012). Com a base desligada, 503.
    /// </summary>
    private static async Task<IResult> UltimaFalhaAsync(HttpContext contexto, ILeituraDoFluxo leitura, TimeProvider relogio, string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            var invalido = new ValorInvalidoException([new ErroDeCampo("id", "o id do fluxo é obrigatório.")]);
            return Problemas.Criar(contexto, StatusCodes.Status400BadRequest, "Pedido inválido", invalido.Message, invalido.Erros);
        }

        var f = await leitura.ObterAsync(id, relogio.GetUtcNow(), contexto.RequestAborted).ConfigureAwait(false)
            ?? throw new NaoEncontradoException("o fluxo não existe.");
        var execucoes = contexto.RequestServices.GetService<ILeituraDasExecucoes>() is { Ligada: true } ligada ? ligada : throw new IndisponivelException(BaseDesligada);
        var falha = await DaBaseAsync(contexto, () => execucoes.UltimaFalhaAsync(new ChaveDoFluxo(f.FluxoId, f.Transmissora, f.Familia, f.Fluxo), contexto.RequestAborted)).ConfigureAwait(false);
        var explicacao = falha is null ? null : OpenFinance.Coletor.Dominio.Coleta.ExplicacaoDoErro.Para(falha.Desfecho, falha.Codigo);
        return Results.Ok(new
        {
            fluxoId = f.FluxoId,
            transmissora = f.Transmissora,
            consentId = f.ConsentId,
            resourceId = f.ResourceId,
            familia = f.Familia,
            fluxo = f.Fluxo,
            estado = f.Estado,
            falhasSeguidas = f.FalhasSeguidas,
            faltamParaQuarentena = f.FaltamParaQuarentena,
            proximoVencimento = Data(f.ProximoVencimento),
            ultimaFalha = falha is null ? null : new
            {
                em = Data(falha.Em),
                desfecho = falha.Desfecho,
                codigo = falha.Codigo,
                explicacao = explicacao!.Frase,
                regra = explicacao.Regra,
                chamada = falha.Chamada is not { } c ? null : new
                {
                    metodo = c.Metodo,
                    url = c.Url,
                    endpoint = c.Endpoint,
                    status = c.Status,
                    timeout = c.Timeout,
                    fapiInteractionId = c.FapiInteractionId,
                    fapiRecebido = c.FapiRecebido,
                    correlationId = c.CorrelationId,
                    repeticoes = c.Repeticoes,
                    inicioEm = Data(c.InicioEm),
                    duracaoMs = c.DuracaoMs,
                    errosOficiais = c.ErrosOficiais,
                    corpo = c.Corpo,
                    corpoTruncado = c.CorpoTruncado,
                    motivoSemCorpo = c.MotivoSemCorpo,
                },
            },
        });
    }

    // ---------- Configuração (UC17)

    private static async Task<IResult> LerSecaoAsync(HttpContext contexto, IServicoDeSecoes secoes, string secao)
    {
        var gravada = await secoes.LerAsync(secao, contexto.RequestAborted).ConfigureAwait(false);
        return Secao(contexto, gravada);
    }

    private static async Task<IResult> MudarSecaoAsync(HttpContext contexto, IServicoDeSecoes secoes, string secao)
    {
        if (!Secoes.Existe(secao))
        {
            throw new SecaoDesconhecidaException();
        }

        var autoria = Cabecalhos.Autoria(contexto);
        var versao = Cabecalhos.VersaoDoIfMatch(contexto) ?? throw new SemIfMatchException();
        using var leitor = new StreamReader(contexto.Request.Body);
        var corpo = await leitor.ReadToEndAsync(contexto.RequestAborted).ConfigureAwait(false);
        if (versao < 0)
        {
            throw new VersaoDesatualizadaException("o If-Match não é uma versão desta seção.");
        }

        var gravada = await secoes.MudarAsync(secao, versao, corpo, autoria, contexto.RequestAborted).ConfigureAwait(false);
        return Secao(contexto, gravada);
    }

    private static IResult Secao(HttpContext contexto, SecaoGravada gravada)
    {
        contexto.Response.Headers.ETag = EtagDaVersao.Formatar(gravada.Versao);
        return Results.Content(gravada.ValorJson, "application/json");
    }

    private static async Task<IResult> HistoricoAsync(HttpContext contexto, IHistoricoDaConfiguracao historico, string? secao, string? limite, string? cursor)
    {
        if (secao is not null && !Secoes.Existe(secao) && secao != Secoes.Transmissoras)
        {
            throw new ValorInvalidoException([new ErroDeCampo("secao", "seção desconhecida.")]);
        }

        var rota = "historico:" + (secao ?? "*");
        var pagina = await historico.ListarAsync(secao, Limite(limite), Cursor.Ler(rota, cursor), contexto.RequestAborted).ConfigureAwait(false);
        return Results.Ok(Lista(rota, pagina, r => new
        {
            id = r.Id,
            chave = r.Chave,
            secao = r.Secao,
            versao = r.Versao,
            acao = r.Acao,
            usuario = r.Usuario,
            perfil = r.Perfil,
            motivo = r.Motivo,
            aprovador = r.Aprovador,
            propostaId = r.PropostaId,
            correlationId = r.CorrelationId,
            antes = r.AntesJson is null ? null : Json(r.AntesJson),
            depois = Json(r.DepoisJson),
            em = Data(r.Em),
        }, r => string.Create(CultureInfo.InvariantCulture, $"{r.Em.ToUnixTimeMilliseconds()}|{r.Id}")));
    }

    // ---------- Transmissoras (UC17, C-08)

    private sealed record TransmissoraDoPedido(string OrganisationId, string Nome, bool? Ativa = null);

    private static async Task<IResult> TransmissorasAsync(HttpContext contexto, ITransmissoras transmissoras, string? limite, string? cursor)
    {
        const string rota = "transmissoras";
        var pagina = await transmissoras.ListarAsync(Limite(limite), Cursor.Ler(rota, cursor), contexto.RequestAborted).ConfigureAwait(false);
        return Results.Ok(Lista(rota, pagina, Transmissora, t => t.OrganisationId));
    }

    private static async Task<IResult> TransmissoraAsync(HttpContext contexto, ITransmissoras transmissoras, string organisationId)
    {
        var transmissora = await transmissoras.ObterAsync(organisationId, contexto.RequestAborted).ConfigureAwait(false) ?? throw new NaoEncontradoException("a transmissora não está cadastrada.");
        contexto.Response.Headers.ETag = EtagDaVersao.Formatar(transmissora.Versao);
        return Results.Ok(Transmissora(transmissora));
    }

    private static async Task<IResult> CadastrarAsync(HttpContext contexto, ITransmissoras transmissoras)
    {
        var autoria = Cabecalhos.Autoria(contexto);
        var pedido = await LerCorpoAsync<TransmissoraDoPedido>(contexto).ConfigureAwait(false);
        var erros = new List<ErroDeCampo>();
        if (!Guid.TryParse(pedido.OrganisationId, out _))
        {
            erros.Add(new("organisationId", "o organisationId é um UUID."));
        }

        Nome(erros, pedido.Nome);
        if (erros.Count > 0)
        {
            throw new ValorInvalidoException(erros);
        }

        var criada = await transmissoras.CadastrarAsync(pedido.OrganisationId, pedido.Nome.Trim(), pedido.Ativa ?? true, autoria, contexto.RequestAborted).ConfigureAwait(false);
        contexto.Response.Headers.ETag = EtagDaVersao.Formatar(criada.Versao);
        return Results.Created($"/api/v1/transmissoras/{criada.OrganisationId}", Transmissora(criada));
    }

    private static async Task<IResult> MudarTransmissoraAsync(HttpContext contexto, ITransmissoras transmissoras, string organisationId)
    {
        var autoria = Cabecalhos.Autoria(contexto);
        var versao = Cabecalhos.VersaoDoIfMatch(contexto) ?? throw new SemIfMatchException();
        var corpo = await JsonNode.ParseAsync(contexto.Request.Body, cancellationToken: contexto.RequestAborted).ConfigureAwait(false) as JsonObject
            ?? throw new ValorInvalidoException([new ErroDeCampo("corpo", "mande um objeto JSON (merge patch).")]);
        var erros = new List<ErroDeCampo>();
        string? nome = null;
        bool? ativa = null;
        foreach (var (campo, valor) in corpo)
        {
            switch (campo)
            {
                case "nome" when valor is JsonValue v && v.TryGetValue<string>(out var texto):
                    nome = texto.Trim();
                    Nome(erros, nome);
                    break;
                case "ativa" when valor is JsonValue v && v.TryGetValue<bool>(out var ligada):
                    ativa = ligada;
                    break;
                case "organisationId" when valor is JsonValue v && v.TryGetValue<string>(out var id) && string.Equals(id, organisationId, StringComparison.OrdinalIgnoreCase):
                    break;
                default:
                    erros.Add(new(campo, "só nome e ativa podem mudar."));
                    break;
            }
        }

        if (erros.Count > 0)
        {
            throw new ValorInvalidoException(erros);
        }

        if (versao < 0)
        {
            throw new TransmissoraDesatualizadaException();
        }

        var nova = await transmissoras.MudarAsync(organisationId, versao, nome, ativa, autoria, contexto.RequestAborted).ConfigureAwait(false)
            ?? throw new NaoEncontradoException("a transmissora não está cadastrada.");
        contexto.Response.Headers.ETag = EtagDaVersao.Formatar(nova.Versao);
        return Results.Ok(Transmissora(nova));
    }

    private static void Nome(List<ErroDeCampo> erros, string? nome)
    {
        if (string.IsNullOrWhiteSpace(nome) || nome.Trim().Length > 120)
        {
            erros.Add(new("nome", "o nome vai de 1 a 120 caracteres."));
        }
    }

    private static object Transmissora(Transmissora t) => new { organisationId = t.OrganisationId, nome = t.Nome, ativa = t.Ativa };

    // ---------- Comuns

    private static object Lista<T>(string rota, Pagina<T> pagina, Func<T, object> item, Func<T, string> chave) => new
    {
        itens = pagina.Itens.Select(item),
        proximoCursor = pagina.ProximaChave is null || pagina.Itens.Count == 0 ? null : Cursor.Codificar(rota, chave(pagina.Itens[^1])),
    };

    private static int Limite(string? texto)
    {
        if (texto is null)
        {
            return LimitePadrao;
        }

        return int.TryParse(texto, NumberStyles.None, CultureInfo.InvariantCulture, out var limite) && limite is >= 1 and <= LimiteMaximo
            ? limite
            : throw new ValorInvalidoException([new ErroDeCampo("limite", $"o limite vai de 1 a {LimiteMaximo}.")]);
    }

    private static DateTimeOffset DataDoPedido(string campo, string? texto) =>
        DateTimeOffset.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var data)
            ? data
            : throw new ValorInvalidoException([new ErroDeCampo(campo, "data em ISO 8601 obrigatória.")]);

    private static string? Data(DateTimeOffset? data) => data?.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    private static JsonNode? Json(string json) => JsonNode.Parse(json);

    private static async Task<T> LerCorpoAsync<T>(HttpContext contexto)
        where T : class
    {
        try
        {
            return await JsonSerializer.DeserializeAsync<T>(contexto.Request.Body, JsonDasSecoes.Opcoes, contexto.RequestAborted).ConfigureAwait(false)
                ?? throw new ValorInvalidoException([new ErroDeCampo("corpo", "o corpo é obrigatório.")]);
        }
        catch (JsonException erro)
        {
            var campo = string.IsNullOrEmpty(erro.Path) || erro.Path == "$" ? "corpo" : erro.Path.TrimStart('$', '.');
            throw new ValorInvalidoException([new ErroDeCampo(campo, "o corpo não segue o contrato.")]);
        }
    }
}
