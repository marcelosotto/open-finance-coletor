using System.IO.Compression;
using System.Text.Json;
using OpenFinance.Coletor.Captura.Consentimentos;
using OpenFinance.Coletor.Catalogo;
using OpenFinance.Coletor.Contrato;
using OpenFinance.Coletor.Contrato.Eventos;

namespace OpenFinance.Coletor.Captura.Gateway.Dominio;

/// <summary>O que vem da configuração para todo evento do gateway.</summary>
/// <param name="ClientOrgId">A organização da instituição.</param>
/// <param name="ClientSSId">O software statement da instituição.</param>
/// <param name="Environment">O <c>environment</c> do envio.</param>
/// <param name="Producer">O <c>producer</c> do envio.</param>
/// <param name="TetoDoCorpo">O teto do corpo no <c>resposta.capturada</c>.</param>
public sealed record OrigemDosEventos(Guid ClientOrgId, Guid ClientSSId, string Environment, string Producer, long TetoDoCorpo);

/// <summary>
/// Monta os eventos do contrato de envio a partir do registro da chamada e do consentimento resolvido
/// (US2). É pura: o relógio, o catálogo e o cache de contas chegam como valores.
/// </summary>
public static class MontadorDeEventos
{
    /// <summary>Um <c>chamada.capturada</c> e, se o filtro do MQD aprovar, um <c>resposta.capturada</c>.</summary>
    /// <param name="registro">O registro da chamada.</param>
    /// <param name="consentimento">O banco e o cliente do consentimento.</param>
    /// <param name="endpoint">O endpoint identificado pelo catálogo.</param>
    /// <param name="filtro">O filtro do MQD em vigor.</param>
    /// <param name="origem">Os dados da configuração.</param>
    /// <param name="agora">O <c>producedAt</c>.</param>
    /// <param name="contaDoCache">O <c>accountHash</c> aprendido das respostas; sem ele, vale o das contas do consentimento (research R8).</param>
    public static IReadOnlyList<Evento> Montar(
        RegistroDeCaptura registro,
        ConsentimentoResolvido consentimento,
        EndpointIdentificado endpoint,
        OpcoesDoFiltroMqd filtro,
        OrigemDosEventos origem,
        DateTimeOffset agora,
        Func<string, string?>? contaDoCache = null,
        string? correlationId = null)
    {
        ArgumentNullException.ThrowIfNull(registro);
        ArgumentNullException.ThrowIfNull(consentimento);
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(origem);

        var medida = MedidaDaChamada.Calcular(registro.Desfecho, registro.Status, registro.Timestamp, registro.PrimeiroByte, registro.Fim);
        var metodo = registro.Metodo.ToUpperInvariant();
        var conhecido = !endpoint.UnknownEndpoint;
        var recurso = conhecido ? LeituraDaRota.Recurso(endpoint.Endpoint, registro.Rota) : null;
        var conta = recurso is null
            ? null
            : contaDoCache?.Invoke(recurso) ?? consentimento.AccountHashPorConta.GetValueOrDefault(recurso);
        var fapi = Guid.TryParse(registro.FapiEnviado, out var enviado) ? enviado : registro.CaptureId;
        var recebido = Guid.TryParse(registro.FapiRecebido, out _) ? registro.FapiRecebido! : string.Empty;
        var corpo = Descomprimir(registro.Corpo, registro.CodificacaoDoCorpo, origem.TetoDoCorpo, out var corpoAcimaDoTeto);
        var erro = medida.StatusCode >= 400 && corpo is { } c ? ErroDoBanco.Codigo(c.Span) : null;

        var chamada = new ChamadaCapturada
        {
            EventId = IdDoEvento.De(TiposDeEvento.ChamadaCapturada, registro.CaptureId),
            Source = correlationId is null ? Origens.Trafego : Origens.Coleta,
            CorrelationId = correlationId,
            Environment = origem.Environment,
            Producer = origem.Producer,
            ProducedAt = agora,
            Role = Papeis.Client,
            FapiInteractionId = fapi,
            ReceivedFapiInteractionId = recebido,
            ClientOrgId = origem.ClientOrgId,
            ClientSSId = origem.ClientSSId,
            ServerOrgId = consentimento.ServerOrgId,
            Endpoint = conhecido ? endpoint.Endpoint : string.Empty,
            UnknownEndpoint = endpoint.UnknownEndpoint,
            Path = registro.Rota,
            ApiVersion = endpoint.ApiVersion,
            Family = endpoint.Family,
            FrequencyClass = endpoint.FrequencyClass,
            HttpMethod = metodo,
            EndpointUriPrefix = PrefixoDoBanco(consentimento.EndpointUriPrefix, registro.Rota),
            StatusCode = medida.StatusCode,
            Outcome = medida.Outcome,
            Timestamp = medida.Timestamp,
            ProcessTimespan = medida.ProcessTimespan,
            TimeToFirstByte = medida.TimeToFirstByte,
            ResponseBytes = registro.BytesDaResposta,
            AdditionalInfo = InformacaoAdicional(registro.ConsentId, erro),
            DocumentHash = consentimento.DocumentHash,
            AccountHash = conta,
            HmacKeyVersion = consentimento.HmacKeyVersion,
        };

        var passa = medida.Outcome == Desfechos.Response
            && FiltroDoMqd.Passa(filtro, metodo, medida.StatusCode, registro.BytesDaResposta, conhecido)
            && (corpo is not null || registro.CorpoAcimaDoTeto || corpoAcimaDoTeto);
        if (!passa)
        {
            return [chamada];
        }

        var resposta = new RespostaCapturada
        {
            EventId = IdDoEvento.De(TiposDeEvento.RespostaCapturada, registro.CaptureId),
            Source = correlationId is null ? Origens.Trafego : Origens.Coleta,
            CorrelationId = correlationId,
            Environment = origem.Environment,
            Producer = origem.Producer,
            ProducedAt = agora,
            Role = Papeis.Client,
            FapiInteractionId = fapi,
            ReceivedFapiInteractionId = recebido,
            ClientOrgId = origem.ClientOrgId,
            ServerOrgId = consentimento.ServerOrgId,
            Endpoint = endpoint.Endpoint,
            ApiVersion = endpoint.ApiVersion,
            Family = endpoint.Family,
            FrequencyClass = endpoint.FrequencyClass,
            HttpMethod = metodo,
            StatusCode = medida.StatusCode,
            Timestamp = medida.Timestamp,
            DocumentHash = consentimento.DocumentHash,
            AccountHash = conta,
            HmacKeyVersion = consentimento.HmacKeyVersion,
            Query = registro.Query.TrimStart('?'),
            ConsentId = registro.ConsentId,
            ResourceId = recurso,
            Page = LeituraDaRota.Pagina(registro.Query),
        };

        if (registro.CorpoAcimaDoTeto || corpoAcimaDoTeto || corpo is null)
        {
            return [chamada, resposta with { BodyBytes = registro.BytesDaResposta, BodySkipReason = RespostaCapturada.CorpoGrandeDemais }];
        }

        try
        {
            return [chamada, resposta.ComCorpo(corpo.Value.Span, origem.TetoDoCorpo)];
        }
        catch (JsonException)
        {
            // O corpo não é JSON: o MQD não tem o que validar, e a medição da chamada segue.
            return [chamada];
        }
    }

    /// <summary>
    /// O <c>endpointUriPrefix</c> oficial: o endereço do banco antes de <c>/open-banking</c>. Em <c>/token</c>
    /// e <c>/register</c>, a URL inteira. Nunca o endereço do proxy.
    /// </summary>
    public static string PrefixoDoBanco(string endpointUriPrefix, string rota)
    {
        ArgumentNullException.ThrowIfNull(endpointUriPrefix);
        var banco = endpointUriPrefix.TrimEnd('/');
        return rota is "/token" or "/register" ? banco + rota : banco;
    }

    private static JsonElement InformacaoAdicional(string consentId, string? codigoDeErro)
    {
        using var memoria = new MemoryStream();
        using (var escritor = new Utf8JsonWriter(memoria))
        {
            escritor.WriteStartObject();
            escritor.WriteString("consentId", consentId);
            if (codigoDeErro is not null)
            {
                escritor.WriteStartArray("errorCodes");
                escritor.WriteStringValue(codigoDeErro);
                escritor.WriteEndArray();
            }

            escritor.WriteEndObject();
        }

        using var documento = JsonDocument.Parse(memoria.ToArray());
        return documento.RootElement.Clone();
    }

    /// <summary>Descomprime a cópia do corpo pelo <c>Content-Encoding</c>, sem passar do teto.</summary>
    private static ReadOnlyMemory<byte>? Descomprimir(ReadOnlyMemory<byte>? corpo, string? codificacao, long teto, out bool acimaDoTeto)
    {
        acimaDoTeto = false;
        if (corpo is not { } bytes || string.IsNullOrWhiteSpace(codificacao) || codificacao.Equals("identity", StringComparison.OrdinalIgnoreCase))
        {
            return corpo;
        }

        using var entrada = new MemoryStream(bytes.ToArray(), writable: false);
        using Stream? descompressor = codificacao.Trim().ToLowerInvariant() switch
        {
            "gzip" or "x-gzip" => new GZipStream(entrada, CompressionMode.Decompress),
            "deflate" => new ZLibStream(entrada, CompressionMode.Decompress),
            "br" => new BrotliStream(entrada, CompressionMode.Decompress),
            _ => null,
        };
        if (descompressor is null)
        {
            return null;
        }

        try
        {
            using var saida = new MemoryStream();
            var bloco = new byte[16 * 1024];
            int lidos;
            while ((lidos = descompressor.Read(bloco, 0, bloco.Length)) > 0)
            {
                if (saida.Length + lidos > teto)
                {
                    acimaDoTeto = true;
                    return null;
                }

                saida.Write(bloco, 0, lidos);
            }

            return saida.ToArray();
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }
}
