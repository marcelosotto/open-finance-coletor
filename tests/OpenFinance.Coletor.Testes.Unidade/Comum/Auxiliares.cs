using System.Formats.Tar;
using System.IO.Compression;
using System.Net;
using System.Text;
using OpenFinance.Coletor.Catalogo;
using OpenFinance.Coletor.Catalogo.Dominio;

namespace OpenFinance.Coletor.Testes.Unidade.Comum;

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

/// <summary>Pasta temporária apagada no fim do teste.</summary>
internal sealed class PastaTemporaria : IDisposable
{
    public PastaTemporaria()
    {
        Caminho = Path.Combine(Path.GetTempPath(), "coletor-testes", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Caminho);
    }

    public string Caminho { get; }

    public string Arquivo(string relativo, string conteudo)
    {
        var destino = Path.Combine(Caminho, relativo);
        Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
        File.WriteAllText(destino, conteudo);
        return destino;
    }

    public void Dispose()
    {
        if (Directory.Exists(Caminho))
        {
            Directory.Delete(Caminho, recursive: true);
        }
    }
}

/// <summary>Monta catálogos pequenos para os testes de domínio.</summary>
internal static class Fabrica
{
    public const string Commit = "0123456789abcdef0123456789abcdef01234567";

    public static OperacaoCompacta Op(string api, string metodo, string caminho, string versao = "2.0.0", string? prefixo = null) =>
        new(api, versao, "v2", metodo, prefixo ?? $"/open-banking/{api}/v2", caminho);

    public static ClasseDoEndpoint Classe(
        string contrato,
        string metodo,
        string caminho,
        string secao = "Contas",
        ClasseDeFrequencia frequencia = ClasseDeFrequencia.Alta,
        Tpm? tpm = null) =>
        new(contrato, secao, metodo, caminho, frequencia, 1500, tpm ?? new Tpm.Fixo(1000), 420);

    public static TabelaDeEndpoints Tabela(IEnumerable<ClasseDoEndpoint> classes, IEnumerable<Exclusao>? excluidas = null) =>
        new("teste", 15, 300, [.. classes], [.. excluidas ?? []]);

    /// <summary>Catálogo com uma linha de tabela para cada operação.</summary>
    public static CatalogoCarregado Catalogo(params (OperacaoCompacta Operacao, string Secao)[] itens) =>
        CatalogoCarregado.Criar(
            new CatalogoCompacto("dono/specs", Commit, [.. itens.Select(i => i.Operacao)]),
            Tabela(itens.Select(i => Classe(i.Operacao.Api, i.Operacao.Metodo, i.Operacao.Caminho, i.Secao))));
}

/// <summary>Monta um <c>tar.gz</c> como o do codeload do GitHub, com uma pasta raiz.</summary>
internal static class TarGz
{
    public static byte[] Montar(IReadOnlyDictionary<string, string> arquivos)
    {
        using var memoria = new MemoryStream();
        using (var gzip = new GZipStream(memoria, CompressionLevel.Fastest, leaveOpen: true))
        using (var tar = new TarWriter(gzip))
        {
            tar.WriteEntry(new PaxTarEntry(TarEntryType.Directory, "open-finance-specs-0123/"));
            foreach (var (nome, conteudo) in arquivos)
            {
                var entrada = new PaxTarEntry(TarEntryType.RegularFile, $"open-finance-specs-0123/{nome}")
                {
                    DataStream = new MemoryStream(Encoding.UTF8.GetBytes(conteudo)),
                };
                tar.WriteEntry(entrada);
            }
        }

        return memoria.ToArray();
    }
}

/// <summary>Handler HTTP falso que devolve respostas por URL e guarda os pedidos.</summary>
internal sealed class HandlerFalso(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
{
    public List<HttpRequestMessage> Pedidos { get; } = [];

    public static HandlerFalso ComStatus(HttpStatusCode status) => new(_ => new HttpResponseMessage(status));

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Pedidos.Add(request);
        return Task.FromResult(responder(request));
    }
}
