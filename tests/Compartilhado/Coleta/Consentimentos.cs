using System.Text.Json;
using System.Text.Json.Nodes;
using OpenFinance.Coletor.Dominio.Consentimentos;
using OpenFinance.Coletor.Pseudonimo.Dominio;

namespace OpenFinance.Coletor.Testes.Compartilhado.Coleta;

/// <summary>
/// Consentimentos fictícios no formato do contrato de consentimentos (princípio X). Mariana e João no Banco
/// Estável, Carla no Banco Lento. Os documentos e as contas são fictícios, com dígito válido.
/// </summary>
internal static class Consentimentos
{
    public const string BancoEstavel = "bbbbbbbb-2222-4222-8222-222222222222";
    public const string BancoLento = "dddddddd-4444-4444-8444-444444444444";

    public const string DocumentoDeMariana = "52998224725";
    public const string DocumentoDeJoao = "11144477735";
    public const string DocumentoDeCarla = "39053344705";
    public const string ContaDeMariana = "94088392";

    public static readonly DateTimeOffset Base = new(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);

    /// <summary>A chave fictícia do ambiente local. Nunca usar fora dos testes.</summary>
    public static Pseudonimizador Pseudonimizador() => new(VersoesDaChave.De([("local-1", "ativa", "Y29sZXRvci1jaGF2ZS1mYWxzYS1kby1hbWJpZW50ZS1sb2NhbA==")]));

    public static IPseudonimizacao Pseudonimizacao() => new PseudonimizacaoDeTeste(Pseudonimizador());

    /// <summary>Depois da troca: <c>local-2</c> ativa e <c>local-1</c> só para busca (RN77).</summary>
    public static VersoesDaChave VersoesDepoisDaTroca() => VersoesDaChave.De([
        ("local-1", "so-busca", "Y29sZXRvci1jaGF2ZS1mYWxzYS1kby1hbWJpZW50ZS1sb2NhbA=="),
        ("local-2", "ativa", "b3V0cmEtY2hhdmUtZmFsc2EtZG8tYW1iaWVudGUtbG9jYWw="),
    ]);

    public static IPseudonimizacao Pseudonimizacao(IVersoesDaChave versoes) => new PseudonimizacaoDeTeste(new Pseudonimizador(versoes));

    public static JsonObject Mariana(string estado = EstadosDoConsentimento.Autorizado, DateTimeOffset? atualizadoEm = null, DateTimeOffset? expiraEm = null) =>
        Objeto("urn:bancoestavel:MARIANA01", BancoEstavel, "https://api.bancoestavel.exemplo", DocumentoDeMariana, estado, atualizadoEm ?? Base, expiraEm, comConta: true);

    public static JsonObject Joao(string estado = EstadosDoConsentimento.Autorizado, DateTimeOffset? atualizadoEm = null) =>
        Objeto("urn:bancoestavel:JOAO0001", BancoEstavel, "https://api.bancoestavel.exemplo", DocumentoDeJoao, estado, atualizadoEm ?? Base, null, comConta: false);

    public static JsonObject Carla(string estado = EstadosDoConsentimento.Autorizado, DateTimeOffset? atualizadoEm = null) =>
        Objeto("urn:bancolento:CARLA0001", BancoLento, "https://api.bancolento.exemplo", DocumentoDeCarla, estado, atualizadoEm ?? Base, null, comConta: false);

    public static string ConsentId(JsonObject objeto) => objeto["consentId"]!.GetValue<string>();

    public static JsonObject Objeto(
        string consentId, string serverOrgId, string prefixo, string documento, string estado, DateTimeOffset atualizadoEm, DateTimeOffset? expiraEm, bool comConta)
    {
        var objeto = new JsonObject
        {
            ["consentId"] = consentId,
            ["serverOrgId"] = serverOrgId,
            ["endpointUriPrefix"] = prefixo,
            ["estado"] = estado,
            ["documento"] = documento,
            ["tipoDeDocumento"] = "CPF",
            ["permissoes"] = new JsonArray("ACCOUNTS_READ", "ACCOUNTS_TRANSACTIONS_READ", "RESOURCES_READ"),
            ["atualizadoEm"] = atualizadoEm.ToString("O"),
            ["banco"] = "campo desconhecido, ignorado",
        };
        if (expiraEm is { } expira)
        {
            objeto["expiraEm"] = expira.ToString("O");
        }

        if (estado == EstadosDoConsentimento.Rejeitado)
        {
            objeto["rejection"] = new JsonObject { ["rejectedBy"] = "USER", ["reason"] = new JsonObject { ["code"] = "CUSTOMER_MANUALLY_REVOKED" } };
        }

        if (comConta)
        {
            objeto["contas"] = new JsonArray(new JsonObject
            {
                ["accountId"] = "conta-mariana-1",
                ["compeCode"] = "001",
                ["branchCode"] = "0001",
                ["number"] = ContaDeMariana,
                ["checkDigit"] = "4",
            });
        }

        return objeto;
    }

    /// <summary>O envelope do evento do contrato.</summary>
    public static JsonObject Evento(JsonObject consentimento, string tipo = "consentimento.atualizado") => new()
    {
        ["tipo"] = tipo,
        ["eventoId"] = Guid.NewGuid().ToString("D"),
        ["ocorridoEm"] = Base.ToString("O"),
        ["consentimento"] = consentimento.DeepClone(),
    };

    public static JsonElement Json(JsonNode no) => JsonSerializer.SerializeToElement(no);

    private sealed class PseudonimizacaoDeTeste(Pseudonimizador pseudonimizador) : IPseudonimizacao
    {
        public PseudonimoCalculado? Documento(string? documento) =>
            pseudonimizador.Documento(documento) is { } p ? new PseudonimoCalculado(p.Hash, p.Versao) : null;

        public PseudonimoCalculado? Conta(string? compeCode, string? branchCode, string? number, string? checkDigit) =>
            pseudonimizador.Conta(compeCode, branchCode, number, checkDigit) is { } p ? new PseudonimoCalculado(p.Hash, p.Versao) : null;
    }
}
