using System.Text.Json;
using System.Text.Json.Serialization;
using OpenFinance.Coletor.Dominio.Configuracao;
using OpenFinance.Coletor.Dominio.Fluxos;

namespace OpenFinance.Coletor.Coleta.Configuracao;

/// <summary>Uma seção gravada: a versão, o valor em JSON e a hora (data model da spec 008).</summary>
public sealed record SecaoGravada(string Secao, long Versao, string ValorJson, DateTimeOffset AtualizadoEm);

/// <summary>Quem fez uma mudança, pelos cabeçalhos da RN86.</summary>
public sealed record Autoria(string Usuario, string? Perfil, string Motivo, string? Aprovador, string? PropostaId, string CorrelationId);

/// <summary>As seções na coleção <c>configuracao</c>, com o histórico (research R1). A gravação é condicional à versão.</summary>
public interface IRepositorioDeSecoes
{
    Task<SecaoGravada?> LerAsync(string secao, CancellationToken cancellationToken);

    /// <summary>Grava a versão 1 se a seção não existe. Falso se outra instância semeou antes.</summary>
    Task<bool> SemearAsync(string secao, string valorJson, DateTimeOffset agora, CancellationToken cancellationToken);

    /// <summary>Grava a versão seguinte à lida, com o histórico. Falso se a versão lida não é a atual.</summary>
    Task<bool> GravarAsync(string secao, long versaoLida, string valorJson, Autoria autoria, DateTimeOffset agora, CancellationToken cancellationToken);
}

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

/// <summary>O JSON das seções: nomes em camelCase, todo campo obrigatório e nenhum campo desconhecido.</summary>
public static class JsonDasSecoes
{
    public static JsonSerializerOptions Opcoes { get; } = new(JsonSerializerDefaults.Web)
    {
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        NumberHandling = JsonNumberHandling.Strict,
    };

    public static string Escrever<T>(T valor) => JsonSerializer.Serialize(valor, Opcoes);

    /// <summary>Lê o valor; <see cref="ValorInvalidoException"/> se o JSON não serve à seção.</summary>
    public static T Ler<T>(string json)
        where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, Opcoes) ?? throw new ValorInvalidoException("o valor não pode ser nulo.");
        }
        catch (JsonException erro)
        {
            var campo = string.IsNullOrEmpty(erro.Path) || erro.Path == "$" ? "valor" : erro.Path.TrimStart('$', '.');
            throw new ValorInvalidoException([new ErroDeCampo(campo, erro.Message)]);
        }
    }
}

/// <summary>A seção <c>fluxos</c> no formato da API, igual ao da ferramenta da spec 006.</summary>
public sealed record ValorDosFluxos(IReadOnlyList<ValorDoFluxoLigado> Ligados, string PeriodicidadeDeRecursos, IReadOnlyList<string> VersoesDesligadas)
{
    public static ValorDosFluxos De(ConfiguracaoDeFluxos configuracao)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        return new(
            [.. configuracao.Ligados.Select(l => new ValorDoFluxoLigado(l.Familia, l.Fluxo, l.Periodicidade))],
            configuracao.PeriodicidadeDeRecursos,
            [.. configuracao.VersoesDesligadas]);
    }

    public ConfiguracaoDeFluxos Configuracao() => new()
    {
        Ligados = [.. Ligados.Select(l => new FluxoLigado(l.Familia, l.Fluxo, l.Periodicidade))],
        PeriodicidadeDeRecursos = PeriodicidadeDeRecursos,
        VersoesDesligadas = [.. VersoesDesligadas],
    };
}

public sealed record ValorDoFluxoLigado(string Familia, string Fluxo, string Periodicidade);

/// <summary>Os valores iniciais das seções, vindos da configuração do serviço (data model, semente).</summary>
public sealed record ValoresIniciais(
    ValorDaCota Cota,
    ValorDoFiltroMqd FiltroMqd,
    ValorDoSemaforo Semaforo,
    ValorDaColeta Coleta,
    ValorDosDestinos DestinosDeAlerta)
{
    public static ValoresIniciais Padrao { get; } = new(ValorDaCota.Padrao, ValorDoFiltroMqd.Padrao, ValorDoSemaforo.Padrao, ValorDaColeta.Padrao, ValorDosDestinos.Padrao);

    /// <summary>O JSON inicial de uma seção que não é <c>fluxos</c>.</summary>
    public string Json(string secao) => secao switch
    {
        Secoes.Cota => JsonDasSecoes.Escrever(Cota),
        Secoes.FiltroMqd => JsonDasSecoes.Escrever(FiltroMqd),
        Secoes.Semaforo => JsonDasSecoes.Escrever(Semaforo),
        Secoes.Coleta => JsonDasSecoes.Escrever(Coleta),
        Secoes.DestinosDeAlerta => JsonDasSecoes.Escrever(DestinosDeAlerta),
        _ => throw new SecaoDesconhecidaException(),
    };
}

/// <summary>
/// O que vale agora nesta instância (research R1 a R3): os valores das seções e as transmissoras desligadas, trocados de
/// uma vez pela releitura. Quem lê pega uma referência imutável, sem trava.
/// </summary>
public sealed class ConfiguracaoViva(ValoresIniciais iniciais)
{
    private ValoresIniciais _valores = iniciais ?? throw new ArgumentNullException(nameof(iniciais));
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, long> _versoes = new(StringComparer.Ordinal);
    private IReadOnlySet<string> _desligadas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Avisa quem copia os valores para as opções da coleta e da saúde.</summary>
    public event EventHandler? Mudou;

    public ValorDaCota Cota => Volatile.Read(ref _valores).Cota;

    public ValorDoFiltroMqd FiltroMqd => Volatile.Read(ref _valores).FiltroMqd;

    public ValorDoSemaforo Semaforo => Volatile.Read(ref _valores).Semaforo;

    public ValorDaColeta Coleta => Volatile.Read(ref _valores).Coleta;

    public ValorDosDestinos DestinosDeAlerta => Volatile.Read(ref _valores).DestinosDeAlerta;

    /// <summary>A versão da seção em vigor nesta instância; 0 antes da primeira leitura.</summary>
    public long Versao(string secao) => _versoes.GetValueOrDefault(secao);

    /// <summary>Anota a versão aplicada de uma seção.</summary>
    public void Anotar(string secao, long versao) => _versoes[secao] = versao;

    public IReadOnlySet<string> Desligadas => Volatile.Read(ref _desligadas);

    public bool Desligada(string transmissora) => Volatile.Read(ref _desligadas).Contains(transmissora);

    /// <summary>Troca os valores e as desligadas; avisa só quando algo mudou.</summary>
    public void Trocar(ValoresIniciais valores, IReadOnlySet<string> desligadas)
    {
        ArgumentNullException.ThrowIfNull(valores);
        ArgumentNullException.ThrowIfNull(desligadas);
        var antes = Volatile.Read(ref _valores);
        var antesDesligadas = Volatile.Read(ref _desligadas);
        Volatile.Write(ref _valores, valores);
        Volatile.Write(ref _desligadas, desligadas);
        if (antes != valores || !antesDesligadas.SetEquals(desligadas))
        {
            Mudou?.Invoke(this, EventArgs.Empty);
        }
    }
}
