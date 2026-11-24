namespace OpenFinance.Coletor.Testes.Aceitacao.Passos;

/// <summary>Caminhos do repositório, a partir da pasta do teste.</summary>
internal static class Repositorio
{
    public static string Raiz { get; } = Achar();

    public static string Caminho(params string[] partes) => Path.Combine([Raiz, .. partes]);

    private static string Achar()
    {
        var pasta = new DirectoryInfo(AppContext.BaseDirectory);
        while (pasta is not null && !File.Exists(Path.Combine(pasta.FullName, "OpenFinance.Coletor.slnx")))
        {
            pasta = pasta.Parent;
        }

        return pasta?.FullName ?? throw new InvalidOperationException("raiz do repositório não encontrada.");
    }
}
