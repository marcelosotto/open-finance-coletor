using OpenFinance.Coletor.Dominio.Configuracao;

namespace OpenFinance.Coletor.Coleta.Configuracao;

/// <summary>A seção pedida não existe (404).</summary>
public sealed class SecaoDesconhecidaException : Exception
{
    public SecaoDesconhecidaException()
        : base("a seção não existe.")
    {
    }

    public SecaoDesconhecidaException(string message)
        : base(message)
    {
    }

    public SecaoDesconhecidaException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>O valor recusado, com os erros por campo (422).</summary>
public sealed class ValorInvalidoException : Exception
{
    public ValorInvalidoException(IReadOnlyList<ErroDeCampo> erros)
        : base(string.Join(" ", (erros ?? throw new ArgumentNullException(nameof(erros))).Select(e => $"{e.Campo}: {e.Mensagem}")))
    {
        Erros = erros;
    }

    public ValorInvalidoException()
        : this([new ErroDeCampo("valor", "valor inválido.")])
    {
    }

    public ValorInvalidoException(string message)
        : this([new ErroDeCampo("valor", message)])
    {
    }

    public ValorInvalidoException(string message, Exception innerException)
        : base(message, innerException)
    {
        Erros = [new ErroDeCampo("valor", message)];
    }

    public IReadOnlyList<ErroDeCampo> Erros { get; }
}
