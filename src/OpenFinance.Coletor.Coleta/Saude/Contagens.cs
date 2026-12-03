using OpenFinance.Coletor.Dominio.Coleta;

namespace OpenFinance.Coletor.Coleta.Saude;

/// <summary>
/// As chaves das contagens por minuto (research R1). Cada chave é um prefixo e, quando houver, as dimensões separadas
/// por <c>|</c>: <c>coletas|{transmissora}</c>, <c>descartes|{destino}|{motivo}</c>.
/// </summary>
public static class ChavesDaSaude
{
    public const string Separador = "|";
    public const string Coletas = "coletas";
    public const string Falhas = "falhas";
    public const string Respostas429 = "r429";
    public const string Respostas423 = "r423";
    public const string Respostas529 = "r529";
    public const string Quarentenas = "quarentenas";
    public const string ParametrosInvalidos = "parametros_invalidos";
    public const string BaseDeTransacoes = "base";
    public const string Gateway = "gateway";
    public const string DescartesDoGateway = "gateway_descarte";
    public const string Aceites = "aceites";
    public const string Descartes = "descartes";

    /// <summary>
    /// Uma coleta terminada por fluxo, endpoint, desfecho e código, inclusive o sucesso (RN95):
    /// <c>desfechos|{transmissora}|{familia}|{fluxo}|{endpoint}|{desfecho}|{codigo}</c>, com <c>-</c> no que falta.
    /// É a única chave que vai também às contagens por hora.
    /// </summary>
    public const string Desfechos = "desfechos";

    /// <summary>Os motivos de descarte que são recusa por validação de um ingestor (RN63).</summary>
    public static readonly IReadOnlySet<string> MotivosDeRecusa = new HashSet<string>(StringComparer.Ordinal) { "recusado_ingestor", "lote_invalido" };

    /// <summary>O motivo do descarte depois do prazo de envio (RN64a).</summary>
    public const string EnvioFalhou = "envio_falhou";

    public static string Chave(string prefixo, params string[] dimensoes) =>
        dimensoes.Length == 0 ? prefixo : prefixo + Separador + string.Join(Separador, dimensoes);

    /// <summary>As chaves de uma coleta terminada: sempre a coleta e, se o desfecho conta falha no UC07, a falha.</summary>
    public static IEnumerable<string> DaColeta(string transmissora, string desfecho, string? familia = null, string? fluxo = null, string? endpoint = null, string? codigo = null)
    {
        yield return Chave(Coletas, transmissora);
        if (PoliticaDeDesfecho.ContaFalha(desfecho))
        {
            yield return Chave(Falhas, transmissora);
        }

        if (familia is not null && fluxo is not null)
        {
            yield return Chave(Desfechos, transmissora, familia, fluxo, Dimensao(endpoint), Dimensao(desfecho), Dimensao(codigo));
        }
    }

    /// <summary>Uma dimensão da chave: o separador não pode aparecer nela, e o vazio vira <c>-</c>.</summary>
    public static string Dimensao(string? valor) =>
        string.IsNullOrEmpty(valor) ? "-" : valor.Replace(Separador, "/", StringComparison.Ordinal);

    /// <summary>A chave de uma requisição ao proxy, só para o 429, o 423 e o 529; nula para os outros resultados.</summary>
    public static string? DaRequisicao(string transmissora, string resultado) => resultado switch
    {
        "429" => Chave(Respostas429, transmissora),
        "423" => Chave(Respostas423, transmissora),
        "529" => Chave(Respostas529, transmissora),
        _ => null,
    };
}

/// <summary>A soma das contagens de um intervalo.</summary>
public sealed class ContagensSomadas
{
    private readonly Dictionary<string, long> _valores;

    public ContagensSomadas(IReadOnlyDictionary<string, long>? valores = null)
    {
        _valores = new Dictionary<string, long>(valores ?? new Dictionary<string, long>(), StringComparer.Ordinal);
    }

    public static ContagensSomadas Vazias { get; } = new();

    public IReadOnlyDictionary<string, long> Valores => _valores;

    public long Valor(string chave) => _valores.GetValueOrDefault(chave);

    /// <summary>As chaves que começam com <paramref name="prefixo"/>, pelo resto da chave.</summary>
    public IReadOnlyDictionary<string, long> PorPrefixo(string prefixo)
    {
        var inicio = prefixo + ChavesDaSaude.Separador;
        return _valores
            .Where(v => v.Key.StartsWith(inicio, StringComparison.Ordinal))
            .ToDictionary(v => v.Key[inicio.Length..], v => v.Value, StringComparer.Ordinal);
    }

    /// <summary>O total das chaves de um prefixo.</summary>
    public long Total(string prefixo) => PorPrefixo(prefixo).Values.Sum();

    /// <summary>Os descartes (<c>descartes|{destino}|{motivo}</c>) somados por motivo.</summary>
    public IReadOnlyDictionary<string, long> DescartesPorMotivo() => Agrupar(1);

    /// <summary>Os descartes somados por destino, só dos motivos dados.</summary>
    public IReadOnlyDictionary<string, long> DescartesPorDestino(IReadOnlySet<string> motivos) =>
        PorPrefixo(ChavesDaSaude.Descartes)
            .Select(d => (Partes: d.Key.Split(ChavesDaSaude.Separador), d.Value))
            .Where(d => d.Partes.Length == 2 && motivos.Contains(d.Partes[1]))
            .GroupBy(d => d.Partes[0], StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Sum(d => d.Value), StringComparer.Ordinal);

    private Dictionary<string, long> Agrupar(int parte) =>
        PorPrefixo(ChavesDaSaude.Descartes)
            .Select(d => (Partes: d.Key.Split(ChavesDaSaude.Separador), d.Value))
            .Where(d => d.Partes.Length == 2)
            .GroupBy(d => d.Partes[parte], StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Sum(d => d.Value), StringComparer.Ordinal);
}
