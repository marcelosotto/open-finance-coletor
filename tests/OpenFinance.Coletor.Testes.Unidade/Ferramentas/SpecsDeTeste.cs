using System.Security.Cryptography;
using System.Text;
using OpenFinance.Coletor.Testes.Unidade.Comum;

namespace OpenFinance.Coletor.Testes.Unidade.Ferramentas;

/// <summary>Specs mínimas e um travamento coerente com elas, numa pasta temporária.</summary>
internal sealed class SpecsDeTeste : IDisposable
{
    public const string Commit = "0123456789abcdef0123456789abcdef01234567";
    public const string CaminhoDoCatalogo = "contracts/expansion/catalog.json";

    private readonly PastaTemporaria _pasta = new();

    public SpecsDeTeste(IReadOnlyDictionary<string, string>? specs = null, string commit = Commit)
    {
        Specs = specs ?? new Dictionary<string, string>
        {
            ["accounts"] = Yaml("accounts", "2.5.1", "/open-banking/accounts/v2", ("get", "/accounts"), ("get", "/accounts/{accountId}")),
            ["loans"] = Yaml("loans", "2.6.0", "/open-banking/loans/v2", ("get", "/contracts"), ("get", "/contracts/{contractId}")),
        };
        PastaDasSpecs = Path.Combine(_pasta.Caminho, ".specs", commit);
        var contratos = new List<string>();
        var catalogo = new List<string>();
        foreach (var (id, yaml) in Specs)
        {
            var relativo = $"contracts/expansion/snapshots/{id}.yaml";
            _pasta.Arquivo(Path.Combine(".specs", commit, relativo), yaml);
            var hash = Hash(yaml);
            contratos.Add($$"""{"id":"{{id}}","caminhoLocal":"{{relativo}}","sha256":"{{hash}}"}""");
            catalogo.Add($$"""{"id":"{{id}}","sha256":"{{hash}}"}""");
        }

        _pasta.Arquivo(Path.Combine(".specs", commit, CaminhoDoCatalogo), $$"""{"contracts":[{{string.Join(',', catalogo)}}]}""");
        Trava = _pasta.Arquivo("specs.lock.json",
            $$"""{"repositorio":"dono/specs","commit":"{{commit}}","catalogo":"{{CaminhoDoCatalogo}}","contratos":[{{string.Join(',', contratos)}}]}""");
    }

    public IReadOnlyDictionary<string, string> Specs { get; }

    public string Trava { get; }

    public string PastaDasSpecs { get; }

    public string Raiz => _pasta.Caminho;

    public static string Hash(string texto) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(texto)));

    public static string Yaml(string titulo, string versao, string servidor, params (string Metodo, string Caminho)[] operacoes)
    {
        var texto = new StringBuilder();
        texto.Append("openapi: 3.0.0\ninfo:\n  title: ").Append(titulo).Append("\n  version: '").Append(versao).Append("'\n");
        if (servidor.Length > 0)
        {
            texto.Append("servers:\n  - url: 'https://api.banco.com.br").Append(servidor).Append("'\n");
        }

        texto.Append("paths:\n");
        foreach (var grupo in operacoes.GroupBy(o => o.Caminho))
        {
            texto.Append("  '").Append(grupo.Key).Append("':\n");
            foreach (var (metodo, _) in grupo)
            {
                texto.Append("    ").Append(metodo).Append(":\n      responses:\n        '200':\n          description: ok\n");
            }
        }

        return texto.ToString();
    }

    public void Dispose() => _pasta.Dispose();
}
