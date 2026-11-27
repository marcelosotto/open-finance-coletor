using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OpenFinance.Coletor.Coleta.Configuracao;
using OpenFinance.Coletor.Coleta.Fluxos;
using OpenFinance.Coletor.Coleta.Operacao;
using OpenFinance.Coletor.Dominio.Configuracao;

namespace OpenFinance.Coletor.Operacao.Api;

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
        _ when contexto.RequestServices?.GetService<IClassificadorDeFalhas>()?.BancoIndisponivel(erro) == true
            => Criar(contexto, StatusCodes.Status503ServiceUnavailable, "Indisponível", "o banco não respondeu."),
        _ => null,
    };
}
