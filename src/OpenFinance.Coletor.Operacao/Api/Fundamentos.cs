using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenFinance.Coletor.Coleta.Configuracao;
using OpenFinance.Coletor.Coleta.Fluxos;
using OpenFinance.Coletor.Coleta.Operacao;
using OpenFinance.Coletor.Dominio.Configuracao;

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

/// <summary>Os cabeçalhos da RN86 e o correlation id do pedido.</summary>
public static class Cabecalhos
{
    public const string CorrelationId = "X-Correlation-Id";
    public const string Usuario = "X-Usuario";
    public const string Perfil = "X-Perfil";
    public const string Motivo = "X-Motivo";
    public const string Aprovador = "X-Aprovador";
    public const string PropostaId = "X-Proposta-Id";
    public const string IfMatch = "If-Match";

    /// <summary>O tamanho mínimo do motivo, como no contrato.</summary>
    public const int MotivoMinimo = 10;

    public static string Correlacao(HttpContext contexto)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        return contexto.Items[CorrelationId] as string ?? contexto.TraceIdentifier;
    }

    public static string? Ler(HttpContext contexto, string nome)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var valor = contexto.Request.Headers[nome].ToString();
        return string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
    }

    /// <summary>A autoria de uma escrita; <see cref="ValorInvalidoException"/> sem <c>X-Usuario</c> ou sem <c>X-Motivo</c>.</summary>
    public static Autoria Autoria(HttpContext contexto)
    {
        var erros = new List<ErroDeCampo>();
        var usuario = Ler(contexto, Usuario);
        var motivo = Ler(contexto, Motivo);
        if (usuario is null)
        {
            erros.Add(new(Usuario, "o usuário é obrigatório em toda escrita (RN86)."));
        }

        if (motivo is null)
        {
            erros.Add(new(Motivo, "o motivo é obrigatório em toda escrita (RN86)."));
        }
        else if (motivo.Length < MotivoMinimo)
        {
            erros.Add(new(Motivo, $"o motivo precisa de ao menos {MotivoMinimo} caracteres."));
        }

        return erros.Count > 0
            ? throw new ValorInvalidoException(erros)
            : new Autoria(usuario!, Ler(contexto, Perfil), motivo!, Ler(contexto, Aprovador), Ler(contexto, PropostaId), Correlacao(contexto));
    }

    /// <summary>A versão do <c>If-Match</c>: nulo sem o cabeçalho (428); -1 mal formado (412).</summary>
    public static long? VersaoDoIfMatch(HttpContext contexto)
    {
        var valor = Ler(contexto, IfMatch);
        return valor is null ? null : EtagDaVersao.Ler(valor) ?? -1;
    }
}

/// <summary>O pedido veio sem <c>If-Match</c> (428).</summary>
public sealed class SemIfMatchException : Exception
{
    public SemIfMatchException()
        : base("a escrita exige If-Match com o ETag lido (RN87).")
    {
    }

    public SemIfMatchException(string message)
        : base(message)
    {
    }

    public SemIfMatchException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>O item pedido não existe (404).</summary>
public sealed class NaoEncontradoException : Exception
{
    public NaoEncontradoException()
        : base("o item não existe.")
    {
    }

    public NaoEncontradoException(string message)
        : base(message)
    {
    }

    public NaoEncontradoException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>O serviço pedido não roda nesta instância (503).</summary>
public sealed class IndisponivelException : Exception
{
    public IndisponivelException()
        : base("o serviço não está disponível nesta instância.")
    {
    }

    public IndisponivelException(string message)
        : base(message)
    {
    }

    public IndisponivelException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Os erros em <c>application/problem+json</c> (RFC 9457, FR-003).</summary>
public static class Problemas
{
    public static IResult Criar(HttpContext contexto, int status, string titulo, string detalhe, IReadOnlyList<ErroDeCampo>? erros = null)
    {
        var extensoes = new Dictionary<string, object?> { ["correlationId"] = Cabecalhos.Correlacao(contexto) };
        if (erros is { Count: > 0 })
        {
            extensoes["errors"] = erros.Select(e => new { campo = e.Campo, mensagem = e.Mensagem }).ToList();
        }

        return Results.Problem(detail: detalhe, statusCode: status, title: titulo, type: $"https://coletor.local/problemas/{status}", instance: contexto.Request.Path, extensions: extensoes);
    }

    /// <summary>A exceção conhecida vira o status do contrato; o resto sobe para o tratamento padrão.</summary>
    public static IResult? De(HttpContext contexto, Exception erro) => erro switch
    {
        ValorInvalidoException v => Criar(contexto, StatusCodes.Status422UnprocessableEntity, "Pedido inválido", v.Message, v.Erros),
        PedidoInvalidoException p => Criar(contexto, StatusCodes.Status422UnprocessableEntity, "Pedido inválido", p.Message, [.. p.Motivos.Select(m => new ErroDeCampo("pedido", m))]),
        CursorInvalidoException c => Criar(contexto, StatusCodes.Status422UnprocessableEntity, "Cursor inválido", c.Message, [new ErroDeCampo("cursor", c.Message)]),
        VersaoDesatualizadaException or TransmissoraDesatualizadaException => Criar(contexto, StatusCodes.Status412PreconditionFailed, "Versão diferente", erro.Message),
        SemIfMatchException => Criar(contexto, StatusCodes.Status428PreconditionRequired, "If-Match obrigatório", erro.Message),
        SecaoDesconhecidaException or NaoEncontradoException => Criar(contexto, StatusCodes.Status404NotFound, "Não encontrado", erro.Message),
        TransmissoraRepetidaException => Criar(contexto, StatusCodes.Status409Conflict, "Já existe", erro.Message),
        IndisponivelException => Criar(contexto, StatusCodes.Status503ServiceUnavailable, "Indisponível", erro.Message),
        TimeoutException or System.Net.Sockets.SocketException => Criar(contexto, StatusCodes.Status503ServiceUnavailable, "Indisponível", "o banco não respondeu."),
        _ when erro.GetType().FullName?.StartsWith("MongoDB.Driver.Mongo", StringComparison.Ordinal) == true && erro.GetType().Name.Contains("Connection", StringComparison.Ordinal)
            => Criar(contexto, StatusCodes.Status503ServiceUnavailable, "Indisponível", "o banco não respondeu."),
        _ => null,
    };
}

/// <summary>O token de serviço e o correlation id, antes das rotas (RN85, RN86, research R6).</summary>
public static partial class Portaria
{
    public static IApplicationBuilder UsarPortaria(this IApplicationBuilder app, OpcoesDaOperacao opcoes)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(opcoes);
        var esperado = Encoding.UTF8.GetBytes("Bearer " + opcoes.Token);
        var log = app.ApplicationServices.GetRequiredService<ILoggerFactory>().CreateLogger("OpenFinance.Coletor.Operacao.Api");
        return app.Use(async (contexto, proximo) =>
        {
            var correlacao = Cabecalhos.Ler(contexto, Cabecalhos.CorrelationId) ?? Guid.NewGuid().ToString("D");
            contexto.Items[Cabecalhos.CorrelationId] = correlacao;
            contexto.Response.Headers[Cabecalhos.CorrelationId] = correlacao;
            Activity.Current?.SetTag("correlation_id", correlacao);
            var caminho = contexto.Request.Path;
            if (!caminho.StartsWithSegments("/api/v1", StringComparison.Ordinal) && !caminho.StartsWithSegments("/swagger", StringComparison.Ordinal))
            {
                await proximo(contexto).ConfigureAwait(false);
                return;
            }

            var recebido = Encoding.UTF8.GetBytes(contexto.Request.Headers.Authorization.ToString());
            if (!CryptographicOperations.FixedTimeEquals(recebido, esperado))
            {
                Recusado(log, caminho.Value ?? string.Empty, correlacao);
                await Problemas.Criar(contexto, StatusCodes.Status401Unauthorized, "Não autenticado", "o pedido precisa do token de serviço (RN85).")
                    .ExecuteAsync(contexto).ConfigureAwait(false);
                return;
            }

            using (log.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = correlacao }))
            {
                await proximo(contexto).ConfigureAwait(false);
            }
        });
    }

    [LoggerMessage(EventId = 6001, EventName = "Operacao.TokenRecusado", Level = LogLevel.Warning, Message = "Pedido sem token de serviço válido em {Caminho} ({CorrelationId})")]
    private static partial void Recusado(ILogger logger, string caminho, string correlationId);
}
