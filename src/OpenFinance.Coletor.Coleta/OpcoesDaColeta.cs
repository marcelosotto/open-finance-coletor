using System.Globalization;
using OpenFinance.Coletor.Dominio.Consentimentos;

namespace OpenFinance.Coletor.Coleta;

/// <summary>A seção <c>Coletor:Consentimentos</c> (contracts/interfaces-da-coleta.md).</summary>
public sealed class OpcoesDosConsentimentos
{
    public const string Secao = "Coletor:Consentimentos";

    public string Topico { get; set; } = "consentimentos";

    public string Grupo { get; set; } = "coletor-consentimentos";

    public OpcoesDaLista Lista { get; set; } = new();

    public OpcoesDaConferencia Conferencia { get; set; } = new();

    /// <summary>Os campos inválidos, nomeados. Vazio quando tudo está certo.</summary>
    public IReadOnlyList<string> Validar()
    {
        var falhas = new List<string>();
        if (string.IsNullOrWhiteSpace(Topico))
        {
            falhas.Add($"{Secao}:Topico é obrigatório.");
        }

        if (string.IsNullOrWhiteSpace(Grupo))
        {
            falhas.Add($"{Secao}:Grupo é obrigatório.");
        }

        if (!Uri.TryCreate(Lista.Url, UriKind.Absolute, out _))
        {
            falhas.Add($"{Secao}:Lista:Url precisa ser um endereço absoluto.");
        }

        if (Lista.Tamanho is < 1 or > 1000)
        {
            falhas.Add($"{Secao}:Lista:Tamanho vai de 1 a 1000.");
        }

        falhas.AddRange(Conferencia.Validar($"{Secao}:Conferencia"));
        return falhas;
    }
}

/// <summary>A lista paginada da conferência.</summary>
public sealed class OpcoesDaLista
{
    /// <summary>O endereço da lista, por exemplo <c>http://simulator:8081/admin/proxy/consentimentos</c>.</summary>
    public string Url { get; set; } = string.Empty;

    public int Tamanho { get; set; } = 500;
}

/// <summary>A agenda da conferência (FR-005).</summary>
public sealed class OpcoesDaConferencia
{
    public TimeSpan Intervalo { get; set; } = TimeSpan.FromHours(1);

    public TimeSpan Folga { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>A hora local da lista inteira diária, em <c>HH:mm</c>.</summary>
    public string HorarioDaInteira { get; set; } = "03:00";

    /// <summary>O fuso da hora local, em <c>±HH:mm</c>. Padrão: o de Brasília.</summary>
    public string Fuso { get; set; } = "-03:00";

    public bool SemFiltro { get; set; }

    /// <summary>De quanto em quanto tempo a instância olha a agenda.</summary>
    public TimeSpan Verificacao { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>O lease da trava da conferência; renovado a cada um terço dele.</summary>
    public TimeSpan Lease { get; set; } = TimeSpan.FromMinutes(2);

    public IReadOnlyList<string> Validar(string secao)
    {
        var falhas = new List<string>();
        if (Intervalo <= TimeSpan.Zero)
        {
            falhas.Add($"{secao}:Intervalo precisa ser positivo.");
        }

        if (Folga < TimeSpan.Zero)
        {
            falhas.Add($"{secao}:Folga não pode ser negativa.");
        }

        if (!TimeOnly.TryParseExact(HorarioDaInteira, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        {
            falhas.Add($"{secao}:HorarioDaInteira precisa estar em HH:mm.");
        }

        if (LerFuso(Fuso) is null)
        {
            falhas.Add($"{secao}:Fuso precisa estar em ±HH:mm.");
        }

        if (Verificacao <= TimeSpan.Zero)
        {
            falhas.Add($"{secao}:Verificacao precisa ser positiva.");
        }

        if (Lease < TimeSpan.FromSeconds(3))
        {
            falhas.Add($"{secao}:Lease precisa ter ao menos 3 segundos.");
        }

        return falhas;
    }

    /// <summary>As regras do domínio. Chame depois de <see cref="Validar"/>.</summary>
    public RegrasDaConferencia Regras() => new()
    {
        Intervalo = Intervalo,
        Folga = Folga,
        HorarioDaInteira = TimeOnly.ParseExact(HorarioDaInteira, "HH:mm", CultureInfo.InvariantCulture),
        Fuso = LerFuso(Fuso) ?? TimeSpan.FromHours(-3),
        SemFiltro = SemFiltro,
    };

    private static TimeSpan? LerFuso(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto) || texto.Length != 6 || (texto[0] != '+' && texto[0] != '-'))
        {
            return null;
        }

        if (!TimeSpan.TryParseExact(texto[1..], @"hh\:mm", CultureInfo.InvariantCulture, out var valor))
        {
            return null;
        }

        return texto[0] == '-' ? -valor : valor;
    }
}

/// <summary>A seção <c>Coletor:Agendamento</c> (FR-016, FR-017, FR-020).</summary>
public sealed class OpcoesDoAgendamento
{
    public const string Secao = "Coletor:Agendamento";

    public int Teto { get; set; } = 50;

    public TimeSpan Lease { get; set; } = TimeSpan.FromMinutes(2);

    public TimeSpan Renovacao { get; set; } = TimeSpan.FromSeconds(30);

    public TimeSpan Espera { get; set; } = TimeSpan.FromSeconds(5);

    public int Concorrencia { get; set; } = 4;

    public TimeSpan Supervisao { get; set; } = TimeSpan.FromSeconds(30);

    public OpenFinance.Coletor.Dominio.Agendamento.RegrasDoAgendamento Regras() => new()
    {
        Teto = Teto,
        Lease = Lease,
        Renovacao = Renovacao,
        Espera = Espera,
        Concorrencia = Concorrencia,
        Supervisao = Supervisao,
    };
}

/// <summary>Um fluxo em <c>Coletor:Fluxos:Ligados</c>.</summary>
public sealed class EntradaDoFluxo
{
    public string Familia { get; set; } = string.Empty;

    public string Fluxo { get; set; } = string.Empty;

    public string Periodicidade { get; set; } = string.Empty;
}

/// <summary>A seção <c>Coletor:Fluxos</c> (FR-012). Sem <c>Ligados</c>, vale a tabela da RN12 toda ligada.</summary>
public sealed class OpcoesDosFluxos
{
    public const string Secao = "Coletor:Fluxos";

    public IList<EntradaDoFluxo>? Ligados { get; set; }

    public string PeriodicidadeDeRecursos { get; set; } = OpenFinance.Coletor.Dominio.Fluxos.Familias.FluxoDeRecursos.PeriodicidadePadrao;

    /// <summary>As versões desligadas para a coleta, como <c>accounts:v1</c> (RN92).</summary>
    public IList<string> VersoesDesligadas { get; } = [];

    /// <summary>De quanto em quanto tempo cada instância relê a configuração no MongoDB (RNF12, spec 006).</summary>
    public TimeSpan Releitura { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>A configuração do domínio. Valide com <see cref="OpenFinance.Coletor.Dominio.Fluxos.ConfiguracaoDeFluxos.Validar"/>.</summary>
    public OpenFinance.Coletor.Dominio.Fluxos.ConfiguracaoDeFluxos Configuracao() =>
        Ligados is null
            ? OpenFinance.Coletor.Dominio.Fluxos.ConfiguracaoDeFluxos.Padrao() with { PeriodicidadeDeRecursos = PeriodicidadeDeRecursos, VersoesDesligadas = [.. VersoesDesligadas] }
            : new OpenFinance.Coletor.Dominio.Fluxos.ConfiguracaoDeFluxos
            {
                Ligados = [.. Ligados.Select(l => new OpenFinance.Coletor.Dominio.Fluxos.FluxoLigado(l.Familia, l.Fluxo, l.Periodicidade))],
                PeriodicidadeDeRecursos = PeriodicidadeDeRecursos,
                VersoesDesligadas = [.. VersoesDesligadas],
            };
}

/// <summary>Quem é esta instância, para leases e travas.</summary>
public sealed class IdentidadeDaInstancia
{
    public IdentidadeDaInstancia(string? configurada)
    {
        var base_ = string.IsNullOrWhiteSpace(configurada)
            ? Environment.GetEnvironmentVariable("HOSTNAME") is { Length: > 0 } host ? host : Environment.MachineName
            : configurada;
        Nome = $"{base_}:{Environment.ProcessId}:{Guid.NewGuid():N}";
    }

    public string Nome { get; }
}
