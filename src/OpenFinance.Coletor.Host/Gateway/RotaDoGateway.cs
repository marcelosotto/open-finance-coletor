using System.Globalization;
using Microsoft.AspNetCore.Http.Features;
using OpenFinance.Coletor.Captura.Gateway;
using OpenFinance.Coletor.Captura.Gateway.Dominio;

namespace OpenFinance.Coletor.Host.Gateway;

/// <summary>
/// A rota do gateway, <c>{Prefixo}/{consentId}/{**rota}</c> (contracts/interface-do-gateway.md). Repassa ao
/// proxy, devolve a resposta sem mudança e deixa a medição na fila. O caminho da chamada não espera nada
/// além do proxy (G3).
/// </summary>
internal static class RotaDoGateway
{
    public static void MapearGateway(this WebApplication app, OpcoesDoGateway opcoes)
    {
        var prefixo = opcoes.Prefixo.TrimEnd('/');
        app.Map(prefixo + "/{consentId}/{**rota}", Atender);
        app.Map(prefixo + "/{**resto}", (HttpContext contexto) => Recusar(contexto));
    }

    private static async Task Atender(
        HttpContext contexto,
        string consentId,
        string? rota,
        RepasseAoProxy repasse,
        FilaDeCaptura fila,
        IFiltroMqdAtual filtro,
        OpcoesDoGateway opcoes,
        TimeProvider relogio,
        MetricasDoGateway metricas,
        ILogger<RepasseAoProxy> log)
    {
        var caminho = LeituraDaRota.Validar(consentId, rota);
        if (caminho is null)
        {
            await Recusar(contexto).ConfigureAwait(false);
            return;
        }

        var requisicao = contexto.Request;
        var metodo = requisicao.Method;
        var temCorpo = contexto.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody ?? false;
        var pedido = new PedidoAoProxy(
            metodo,
            AlvoBruto(contexto, opcoes.Prefixo.TrimEnd('/')),
            requisicao.Headers.Select(h => KeyValuePair.Create(h.Key, (IEnumerable<string>)h.Value!)),
            temCorpo ? requisicao.Body : null);
        var fapiEnviado = requisicao.Headers["x-fapi-interaction-id"].ToString();
        var query = requisicao.QueryString.Value ?? string.Empty;

        if (contexto.RequestAborted.IsCancellationRequested)
        {
            var agora = relogio.GetUtcNow();
            Medir(fila, metricas, log, () => new RegistroDeCaptura
            {
                CaptureId = Guid.NewGuid(),
                ConsentId = consentId,
                Metodo = metodo,
                Rota = caminho,
                Query = query,
                FapiEnviado = fapiEnviado,
                Timestamp = agora,
                Fim = agora,
                Desfecho = DesfechoDoRepasse.CanceladaAntesDoEnvio,
            });
            return;
        }

        using var resposta = await repasse.EnviarAsync(pedido).ConfigureAwait(false);
        if (resposta.Mensagem is not { } mensagem)
        {
            var timeout = resposta.Desfecho == DesfechoDoRepasse.Timeout;
            metricas.Chamada(timeout ? "timeout" : "rede");
            Medir(fila, metricas, log, () => new RegistroDeCaptura
            {
                CaptureId = Guid.NewGuid(),
                ConsentId = consentId,
                Metodo = metodo,
                Rota = caminho,
                Query = query,
                FapiEnviado = fapiEnviado,
                Timestamp = resposta.Envio,
                Fim = resposta.Fim,
                Desfecho = resposta.Desfecho,
            });
            await Results.Problem(
                statusCode: timeout ? StatusCodes.Status504GatewayTimeout : StatusCodes.Status502BadGateway,
                title: timeout ? "O proxy não respondeu a tempo" : "O proxy está inacessível",
                detail: timeout ? $"Sem os cabeçalhos da resposta em {opcoes.TimeoutDoProxy.TotalSeconds:0} s." : "Falha de conexão com o proxy.")
                .ExecuteAsync(contexto).ConfigureAwait(false);
            return;
        }

        var status = (int)mensagem.StatusCode;
        metricas.Chamada(status.ToString(CultureInfo.InvariantCulture));
        var saida = contexto.Response;
        saida.StatusCode = status;
        Copiar(mensagem.Headers, saida.Headers);
        Copiar(mensagem.Content.Headers, saida.Headers);
        contexto.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();

        var origem = await mensagem.Content.ReadAsStreamAsync(CancellationToken.None).ConfigureAwait(false);
        await using (origem.ConfigureAwait(false))
        {
            var teto = TetoDaCopia(filtro.Atual, metodo, status, caminho, opcoes);
            if (!contexto.RequestAborted.IsCancellationRequested)
            {
                try
                {
                    await saida.StartAsync(contexto.RequestAborted).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    // O sistema desistiu: a cópia lê o proxy até o fim (G6).
                }
            }

            var copia = await CopiaDoCorpo.CopiarAsync(origem, saida.Body, teto, opcoes.TimeoutDoProxy, relogio, contexto.RequestAborted).ConfigureAwait(false);
            Medir(fila, metricas, log, () => new RegistroDeCaptura
            {
                CaptureId = Guid.NewGuid(),
                ConsentId = consentId,
                Metodo = metodo,
                Rota = caminho,
                Query = query,
                FapiEnviado = fapiEnviado,
                FapiRecebido = mensagem.Headers.TryGetValues("x-fapi-interaction-id", out var recebido) ? recebido.FirstOrDefault() : null,
                Timestamp = resposta.Envio,
                PrimeiroByte = resposta.Fim,
                Fim = copia.Fim,
                Desfecho = copia.Desfecho,
                Status = status,
                BytesDaResposta = copia.Bytes,
                Corpo = copia.Corpo,
                CorpoAcimaDoTeto = copia.AcimaDoTeto,
                CodificacaoDoCorpo = mensagem.Content.Headers.ContentEncoding.Count > 0 ? string.Join(',', mensagem.Content.Headers.ContentEncoding) : null,
            });
            if (copia.Desfecho != DesfechoDoRepasse.Resposta)
            {
                contexto.Abort();
            }
        }
    }

    /// <summary>
    /// Quanto do corpo guardar: até o teto quando o filtro do MQD pode aprovar ou é a lista de contas (research
    /// R8); até 64 KB num 4XX ou 5XX, só para o <c>errorCodes</c>; nada no resto.
    /// </summary>
    internal static long TetoDaCopia(OpcoesDoFiltroMqd filtro, string metodo, int status, string caminho, OpcoesDoGateway opcoes)
    {
        var teto = opcoes.TetoDoCorpo ?? 4 * 1024 * 1024;
        if (FiltroDoMqd.GuardarCorpo(filtro, metodo, status)
            || (HttpMethods.IsGet(metodo) && status is >= 200 and <= 299 && caminho.StartsWith("/open-banking/accounts/", StringComparison.Ordinal)))
        {
            return teto;
        }

        return status >= 400 ? OpcoesDoGateway.TetoDoCorpoDeErro : 0;
    }

    /// <summary>O caminho e a query depois do prefixo, como vieram do sistema.</summary>
    private static string AlvoBruto(HttpContext contexto, string prefixo)
    {
        var bruto = contexto.Features.Get<IHttpRequestFeature>()?.RawTarget;
        if (string.IsNullOrEmpty(bruto) || !bruto.StartsWith('/'))
        {
            bruto = contexto.Request.PathBase.Add(contexto.Request.Path).ToUriComponent() + contexto.Request.QueryString.ToUriComponent();
        }

        return bruto.StartsWith(prefixo + "/", StringComparison.OrdinalIgnoreCase) ? bruto[prefixo.Length..] : bruto;
    }

    private static void Copiar(System.Net.Http.Headers.HttpHeaders origem, IHeaderDictionary destino)
    {
        foreach (var (nome, valores) in origem)
        {
            if (!CabecalhosDeSalto.EhDeSalto(nome))
            {
                destino[nome] = valores.ToArray();
            }
        }
    }

    /// <summary>Põe o registro na fila. Uma falha aqui nunca muda a resposta (US3, G2).</summary>
    private static void Medir(FilaDeCaptura fila, MetricasDoGateway metricas, ILogger log, Func<RegistroDeCaptura> registro)
    {
        try
        {
            fila.TentarGravar(registro());
        }
#pragma warning disable CA1031 // A medição nunca derruba a chamada (FR-007).
        catch (Exception erro)
#pragma warning restore CA1031
        {
            metricas.FalhaNaMedicao("registro");
            LogDoGateway.FalhaNaMedicao(log, "registro", erro.GetType().Name);
        }
    }

    private static Task Recusar(HttpContext contexto) =>
        Results.Problem(
            statusCode: StatusCodes.Status400BadRequest,
            title: "URL do gateway fora do formato",
            detail: "Use {prefixo}/{consentId}/{rota do Open Finance}, com a rota começando por /open-banking/, ou /token ou /register.")
        .ExecuteAsync(contexto);
}
