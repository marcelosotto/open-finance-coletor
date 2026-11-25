using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using OpenFinance.Coletor.Catalogo;
using OpenFinance.Coletor.Coleta;
using OpenFinance.Coletor.Coleta.Agendamento;
using OpenFinance.Coletor.Coleta.Consentimentos;
using OpenFinance.Coletor.Coleta.Execucao;
using OpenFinance.Coletor.Coleta.Fluxos;
using OpenFinance.Coletor.Dominio.Consentimentos;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Host.Gateway;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Infra.Consentimentos;
using OpenFinance.Coletor.Infra.Fluxos;
using OpenFinance.Coletor.Pseudonimo.Dominio;

namespace OpenFinance.Coletor.Host.Coleta;

/// <summary>A base de consentimentos e a conferência no papel <c>coleta</c> (spec 004, FR-023).</summary>
internal static class ComposicaoDaColeta
{
    /// <summary>
    /// Liga a base de consentimentos quando o papel <c>coleta</c> está listado em <c>Coletor:Papeis</c>, ou quando a
    /// lista está vazia e o Kafka e a lista estão configurados. Listado sem configuração válida, a subida falha
    /// nomeando os campos.
    /// </summary>
    public static bool Adicionar(WebApplicationBuilder builder, ColetorOptions papeis)
    {
        var configuracao = builder.Configuration;
        var explicito = papeis.Papeis.Contains("coleta", StringComparer.OrdinalIgnoreCase);
        var kafka = configuracao.GetSection(OpcoesDoKafka.Secao).Get<OpcoesDoKafka>() ?? new OpcoesDoKafka();
        var consentimentos = configuracao.GetSection(OpcoesDosConsentimentos.Secao).Get<OpcoesDosConsentimentos>() ?? new OpcoesDosConsentimentos();
        if (!explicito && (papeis.Papeis.Count > 0 || string.IsNullOrWhiteSpace(kafka.Servidores) || string.IsNullOrWhiteSpace(consentimentos.Lista.Url)))
        {
            return false;
        }

        var falhas = new List<string>(consentimentos.Validar());
        if (string.IsNullOrWhiteSpace(kafka.Servidores))
        {
            falhas.Add($"{OpcoesDoKafka.Secao}:Servidores é obrigatório no papel coleta.");
        }

        if (falhas.Count > 0)
        {
            throw new OptionsValidationException(OpcoesDosConsentimentos.Secao, typeof(OpcoesDosConsentimentos), falhas);
        }

        var servicos = builder.Services;
        AdicionarBanco(builder);
        servicos.AddSingleton(kafka);
        servicos.AddSingleton(consentimentos);
        servicos.AddSingleton(new IdentidadeDaInstancia(configuracao["Coletor:Instancia"]));
        servicos.AddSingleton(sp => new MetricasDaColeta(sp.GetService<System.Diagnostics.Metrics.IMeterFactory>()));

        ComposicaoDoGateway.AdicionarVersoesDaChave(builder);
        servicos.AddSingleton<IPseudonimizacao>(sp => new PseudonimizacaoDoComponente(new Pseudonimizador(sp.GetRequiredService<IVersoesDaChave>())));

        servicos.AddSingleton<IBaseDeConsentimentos, BaseDeConsentimentosMongo>();
        servicos.AddSingleton<IRegistroDeConferencias, RegistroDeConferenciasMongo>();
        servicos.AddSingleton<ITravas, TravasMongo>();
        servicos.AddSingleton<IRepositorioDeFluxos, RepositorioDeFluxosMongo>();
        servicos.AddSingleton<ProcessadorDeConsentimento>();
        servicos.AddSingleton<IFonteDeEventosDeConsentimento, FonteKafka>();
        servicos.AddHttpClient<IListaDeConsentimentos, ListaHttp>(c => c.Timeout = TimeSpan.FromSeconds(60));

        servicos.AddHostedService<CriacaoDosIndices>();
        servicos.AddHostedService<ConsumoDeEventos>();
        servicos.AddHostedService<Conferencia>();
        servicos.AddHostedService<AvisoDaTrocaDaChave>();
        servicos.AddHostedService<ContagemPeriodica>();

        // A configuração de fluxos, relida sem reiniciar (FR-012). Inválida na subida, o processo não sobe.
        servicos.AddOptions<OpcoesDosFluxos>().Bind(configuracao.GetSection(OpcoesDosFluxos.Secao));
        var fluxos = configuracao.GetSection(OpcoesDosFluxos.Secao).Get<OpcoesDosFluxos>() ?? new OpcoesDosFluxos();
        var coletaAtiva = configuracao.GetSection(OpcoesDaColetaAtiva.Secao).Get<OpcoesDaColetaAtiva>() ?? new OpcoesDaColetaAtiva();
        if (ConfiguracaoDeFluxosDaConfiguracao.Validar(fluxos.Configuracao(), CatalogoEmbutido.Carregar(), coletaAtiva.Cota.TetoDaColeta) is { Count: > 0 } falhasDosFluxos)
        {
            throw new OptionsValidationException(OpcoesDosFluxos.Secao, typeof(OpcoesDosFluxos), falhasDosFluxos);
        }

        servicos.AddSingleton(coletaAtiva);
        AdicionarExecucao(builder, coletaAtiva);

        servicos.AddSingleton<IConfiguracaoDeFluxosAtual, ConfiguracaoDeFluxosDaConfiguracao>();
        servicos.AddSingleton<AplicacaoDeRecursos>();
        servicos.AddHostedService<ReconciliadorDaConfiguracao>();

        // O agendador (FR-015 a FR-021). Sem IExecucaoDeFluxo registrada, ele loga e não sobe: a execução é da spec 005.
        var agendamento = (configuracao.GetSection(OpcoesDoAgendamento.Secao).Get<OpcoesDoAgendamento>() ?? new OpcoesDoAgendamento()).Regras();
        if (agendamento.Validar(OpcoesDoAgendamento.Secao) is { Count: > 0 } falhasDoAgendamento)
        {
            throw new OptionsValidationException(OpcoesDoAgendamento.Secao, typeof(OpcoesDoAgendamento), falhasDoAgendamento);
        }

        servicos.AddSingleton(agendamento);
        servicos.AddSingleton(sp => new Supervisor(
            sp.GetRequiredService<IRepositorioDeFluxos>(),
            sp.GetService<IExecucaoDeFluxo>(),
            agendamento,
            sp.GetRequiredService<IdentidadeDaInstancia>(),
            sp.GetRequiredService<MetricasDaColeta>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILoggerFactory>()));
        servicos.AddHostedService(sp => sp.GetRequiredService<Supervisor>());
        return true;
    }

    /// <summary>
    /// A execução da coleta ativa (spec 005). Só entra com <c>Coletor:Coleta:Proxy:Url</c> configurada; sem ela, o
    /// agendador não sobe (FR-021). Com a URL, a configuração inválida impede a subida, nomeando os campos.
    /// </summary>
    private static void AdicionarExecucao(WebApplicationBuilder builder, OpcoesDaColetaAtiva coletaAtiva)
    {
        var servicos = builder.Services;
        var baseDeTransacoes = builder.Configuration.GetSection(OpcoesDaBaseDeTransacoes.Secao).Get<OpcoesDaBaseDeTransacoes>() ?? new OpcoesDaBaseDeTransacoes();
        servicos.AddSingleton(baseDeTransacoes);
        if (baseDeTransacoes.Ligada)
        {
            servicos.AddHttpClient<BaseDeTransacoesClickHouse>();
            servicos.AddSingleton<IBaseDeTransacoes>(sp => sp.GetRequiredService<BaseDeTransacoesClickHouse>());
            servicos.AddHostedService<CriacaoDaBaseDeTransacoes>();
        }
        else
        {
            servicos.AddSingleton<IBaseDeTransacoes, BaseDeTransacoesDesligada>();
        }

        if (coletaAtiva.Proxy.Url is null)
        {
            return;
        }

        if (coletaAtiva.Validar() is { Count: > 0 } falhas)
        {
            throw new OptionsValidationException(OpcoesDaColetaAtiva.Secao, typeof(OpcoesDaColetaAtiva), falhas);
        }

        if (!string.IsNullOrWhiteSpace(coletaAtiva.Proxy.Token))
        {
            servicos.AddSingleton<ITokenDoProxy>(new TokenFixo(coletaAtiva.Proxy.Token));
        }
        else
        {
            servicos.AddHttpClient<TokenOAuth2>();
            servicos.AddSingleton<ITokenDoProxy>(sp => sp.GetRequiredService<TokenOAuth2>());
        }

        servicos.AddHttpClient<IClienteDoProxy, ClienteDoProxy>(c => c.Timeout = Timeout.InfiniteTimeSpan);
        servicos.AddSingleton<ILimiteDeTrafego, LimiteDeTrafegoRedis>();
        servicos.AddSingleton<CotaRedis>();
        servicos.AddSingleton<ICota>(sp => sp.GetRequiredService<CotaRedis>());
        servicos.AddSingleton<IQuantidadeDeConsentimentosAtivos, QcaMongo>();
        servicos.AddSingleton<IAceitesDaPaginacao, AceitesDaPaginacao>();
        servicos.AddSingleton<IExecucaoDeFluxo, ExecucaoDaColeta>();
    }

    /// <summary>O banco das coleções da coleta, em <c>Coletor:Mongo:Banco</c> (padrão <c>coletor</c>), uma vez só.</summary>
    public static void AdicionarBanco(WebApplicationBuilder builder)
    {
        var banco = builder.Configuration["Coletor:Mongo:Banco"] is { Length: > 0 } nome ? nome : "coletor";
        builder.Services.TryAddSingleton(sp => sp.GetRequiredService<IMongoClient>().GetDatabase(banco));
    }
}

/// <summary>
/// A configuração de fluxos pelo <c>IOptionsMonitor</c>: muda sem reiniciar. Uma configuração nova inválida é
/// recusada com log, e a anterior continua valendo.
/// </summary>
internal sealed partial class ConfiguracaoDeFluxosDaConfiguracao : IConfiguracaoDeFluxosAtual, IDisposable
{
    private readonly IDisposable? _assinatura;
    private ConfiguracaoDeFluxos _atual;

    public ConfiguracaoDeFluxosDaConfiguracao(
        IOptionsMonitor<OpcoesDosFluxos> monitor, ICatalogo catalogo, OpcoesDaColetaAtiva coletaAtiva, ILogger<ConfiguracaoDeFluxosDaConfiguracao> log)
    {
        _atual = monitor.CurrentValue.Configuracao();
        _assinatura = monitor.OnChange(novas =>
        {
            var nova = novas.Configuracao();
            if (Validar(nova, catalogo, coletaAtiva.Cota.TetoDaColeta) is { Count: > 0 } falhas)
            {
                Recusada(log, string.Join(" ", falhas));
                return;
            }

            Volatile.Write(ref _atual, nova);
        });
    }

    public ConfiguracaoDeFluxos Atual => Volatile.Read(ref _atual);

    /// <summary>A configuração vale se for válida e se cada periodicidade couber na cota do endpoint (RN17).</summary>
    public static IReadOnlyList<string> Validar(ConfiguracaoDeFluxos configuracao, ICatalogo catalogo, double tetoDaColeta) =>
        [.. configuracao.Validar(), .. CotaDosFluxos.Validar(configuracao, catalogo, tetoDaColeta)];

    public void Dispose() => _assinatura?.Dispose();

    [LoggerMessage(EventId = 4052, EventName = "Fluxos.ConfiguracaoRecusada", Level = LogLevel.Error, Message = "Configuração nova de fluxos recusada: {Motivo}. A anterior continua valendo")]
    private static partial void Recusada(ILogger logger, string motivo);
}

/// <summary>Cria a tabela da base de transações na subida, quando ela está ligada (RN47).</summary>
internal sealed class CriacaoDaBaseDeTransacoes(BaseDeTransacoesClickHouse baseDeTransacoes) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) => baseDeTransacoes.CriarAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
