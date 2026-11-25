using System.Security.Cryptography;
using System.Text;

namespace OpenFinance.Coletor.Pseudonimo.Dominio;

/// <summary>Estado de uma versão da chave (RN77).</summary>
public enum EstadoDaVersao
{
    Ativa,
    SoBusca,
}

/// <summary>Uma versão da chave do HMAC. A chave nunca aparece em <see cref="ToString"/> (P3).</summary>
public sealed record VersaoDaChave(string Versao, EstadoDaVersao Estado, byte[] Chave)
{
    public override string ToString() => $"VersaoDaChave {{ Versao = {Versao}, Estado = {Estado} }}";
}

/// <summary>Um pseudônimo: 64 caracteres hexadecimais minúsculos e a versão da chave usada.</summary>
public sealed record Pseudonimo(string Hash, string Versao);

/// <summary>As versões válidas da chave: uma <c>ativa</c> e as <c>so-busca</c>.</summary>
public interface IVersoesDaChave
{
    VersaoDaChave Ativa { get; }

    IReadOnlyList<VersaoDaChave> Validas { get; }
}

/// <summary>Uma configuração de versões já conferida: exatamente uma <c>ativa</c>.</summary>
public sealed class VersoesDaChave : IVersoesDaChave
{
    private VersoesDaChave(IReadOnlyList<VersaoDaChave> validas)
    {
        Validas = validas;
        Ativa = validas.Single(v => v.Estado == EstadoDaVersao.Ativa);
    }

    public VersaoDaChave Ativa { get; }

    public IReadOnlyList<VersaoDaChave> Validas { get; }

    /// <summary>
    /// Interpreta as versões da configuração. O estado é <c>ativa</c> ou <c>so-busca</c>, e a chave vem em
    /// Base64. Só este componente lê a chave (princípio VI).
    /// </summary>
    public static VersoesDaChave De(IEnumerable<(string Versao, string Estado, string ChaveEmBase64)> entradas)
    {
        ArgumentNullException.ThrowIfNull(entradas);
        var versoes = new List<VersaoDaChave>();
        foreach (var (versao, estado, chave) in entradas)
        {
            if (string.IsNullOrWhiteSpace(versao))
            {
                throw new ArgumentException("versão da chave sem nome.", nameof(entradas));
            }

            var estadoLido = estado switch
            {
                "ativa" => EstadoDaVersao.Ativa,
                "so-busca" => EstadoDaVersao.SoBusca,
                _ => throw new ArgumentException($"estado desconhecido na versão {versao}: use ativa ou so-busca.", nameof(entradas)),
            };
            byte[] bytes;
            try
            {
                bytes = Convert.FromBase64String(chave ?? string.Empty);
            }
            catch (FormatException)
            {
                throw new ArgumentException($"a chave da versão {versao} não está em Base64.", nameof(entradas));
            }

            if (bytes.Length < 16)
            {
                throw new ArgumentException($"a chave da versão {versao} tem menos de 16 bytes.", nameof(entradas));
            }

            versoes.Add(new VersaoDaChave(versao, estadoLido, bytes));
        }

        if (versoes.Count(v => v.Estado == EstadoDaVersao.Ativa) != 1)
        {
            throw new ArgumentException("a configuração precisa de exatamente uma versão ativa.", nameof(entradas));
        }

        if (versoes.Select(v => v.Versao).Distinct(StringComparer.Ordinal).Count() != versoes.Count)
        {
            throw new ArgumentException("há versões da chave repetidas.", nameof(entradas));
        }

        return new VersoesDaChave(versoes);
    }
}

/// <summary>Versões trocadas sem reiniciar: o host chama <see cref="Atualizar"/> quando a configuração muda.</summary>
public sealed class VersoesRecarregaveis(VersoesDaChave inicial) : IVersoesDaChave
{
    private VersoesDaChave _atual = inicial;

    public VersaoDaChave Ativa => Volatile.Read(ref _atual).Ativa;

    public IReadOnlyList<VersaoDaChave> Validas => Volatile.Read(ref _atual).Validas;

    public void Atualizar(VersoesDaChave novas) => Volatile.Write(ref _atual, novas ?? throw new ArgumentNullException(nameof(novas)));
}

/// <summary>HMAC-SHA256 do documento e da conta normalizados (ADR-006, ADR-009, RN71, RN76).</summary>
public sealed class Pseudonimizador(IVersoesDaChave versoes)
{
    /// <summary>A versão usada nos pseudônimos novos.</summary>
    public string VersaoAtiva => versoes.Ativa.Versao;

    /// <summary>O pseudônimo do documento com a versão ativa, ou nulo se o documento for inválido (P4).</summary>
    public Pseudonimo? Documento(string? documento) =>
        Normalizacao.Documento(documento) is { } texto ? Calcular(texto, versoes.Ativa) : null;

    /// <summary>O pseudônimo da conta com a versão ativa, ou nulo se algum campo for inválido.</summary>
    public Pseudonimo? Conta(string? compeCode, string? branchCode, string? number, string? checkDigit) =>
        Normalizacao.Conta(compeCode, branchCode, number, checkDigit) is { } texto ? Calcular(texto, versoes.Ativa) : null;

    /// <summary>O pseudônimo do documento em todas as versões válidas, para a busca do back-office.</summary>
    public IReadOnlyList<Pseudonimo> DocumentoEmTodasAsVersoes(string? documento) =>
        Normalizacao.Documento(documento) is { } texto ? [.. versoes.Validas.Select(v => Calcular(texto, v))] : [];

    private static Pseudonimo Calcular(string texto, VersaoDaChave versao) =>
        new(Convert.ToHexStringLower(HMACSHA256.HashData(versao.Chave, Encoding.UTF8.GetBytes(texto))), versao.Versao);
}
