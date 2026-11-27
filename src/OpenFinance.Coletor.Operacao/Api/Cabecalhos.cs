using Microsoft.AspNetCore.Http;
using OpenFinance.Coletor.Coleta.Configuracao;
using OpenFinance.Coletor.Dominio.Configuracao;

namespace OpenFinance.Coletor.Operacao.Api;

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
