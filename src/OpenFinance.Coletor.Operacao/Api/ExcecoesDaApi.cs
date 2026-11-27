namespace OpenFinance.Coletor.Operacao.Api;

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
