using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using OpenFinance.Coletor.Captura.Gateway;
using OpenFinance.Coletor.Captura.Gateway.Dominio;
using OpenFinance.Coletor.Coleta;
using OpenFinance.Coletor.Coleta.Configuracao;
using OpenFinance.Coletor.Coleta.Execucao;
using OpenFinance.Coletor.Coleta.Fluxos;
using OpenFinance.Coletor.Coleta.Operacao;
using OpenFinance.Coletor.Coleta.Saude;
using OpenFinance.Coletor.Dominio.Configuracao;
using OpenFinance.Coletor.Host.Coleta;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Infra.Configuracao;
using OpenFinance.Coletor.Infra.Fluxos;
using OpenFinance.Coletor.Operacao.Api;

namespace OpenFinance.Coletor.Host.Operacao;

/// <summary>
/// As seções da spec 008 em todos os papéis (releitura a cada 30 s e aplicação na coleta, no gateway e na saúde) e a
/// API de operação no papel <c>operacao</c> (research R1, R2, R10).
/// </summary>
internal static class ComposicaoDaOperacao
{
    /// <summary>A releitura das seções e das transmissoras desligadas, em toda instância.</summary>
    public static void AdicionarSecoes(WebApplicationBuilder builder)
    {
        var configuracao = builder.Configuration;
        var servicos = builder.Services;
        ComposicaoDaColeta.AdicionarBanco(builder);
        var operacao = LerOpcoes(builder);
        var iniciais = Iniciais(configuracao);
        servicos.TryAddSingleton(operacao);
        servicos.TryAddSingleton(iniciais);
        servicos.TryAddSingleton(sp => new ConfiguracaoViva(sp.GetRequiredService<ValoresIniciais>()));
        servicos.TryAddSingleton(sp => new RepositorioDeSecoesMongo(sp.GetRequiredService<IMongoDatabase>()));
        servicos.TryAddSingleton<IRepositorioDeSecoes>(sp => sp.GetRequiredService<RepositorioDeSecoesMongo>());
        servicos.TryAddSingleton<IHistoricoDaConfiguracao>(sp => sp.GetRequiredService<RepositorioDeSecoesMongo>());
        servicos.TryAddSingleton<ITransmissoras>(sp => new TransmissorasMongo(sp.GetRequiredService<IMongoDatabase>(), sp.GetRequiredService<TimeProvider>()));
        servicos.AddSingleton(sp => new ReleituraDasSecoes(
            sp.GetRequiredService<IRepositorioDeSecoes>(),
            sp.GetRequiredService<ITransmissoras>(),
            sp.GetRequiredService<ConfiguracaoViva>(),
            iniciais,
            [.. operacao.CanaisDeAlerta],
            operacao.Releitura,
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<ReleituraDasSecoes>>()));
        servicos.AddHostedService(sp => sp.GetRequiredService<ReleituraDasSecoes>());
        servicos.AddHostedService<AplicacaoDasSecoes>();
    }

    /// <summary>A API no papel <c>operacao</c>. Sem token configurado, o processo não sobe (RN85).</summary>
    public static void AdicionarApi(WebApplicationBuilder builder)
    {
        var configuracao = builder.Configuration;
        var servicos = builder.Services;
        var operacao = LerOpcoes(builder);
        if (operacao.Validar() is { Count: > 0 } falhas)
        {
            throw new OptionsValidationException(OpcoesDaOperacao.Secao, typeof(OpcoesDaOperacao), falhas);
        }

        // Os serviços da coleta que a API usa, também numa instância só com o papel operacao (research R10).
        var coletaAtiva = configuracao.GetSection(OpcoesDaColetaAtiva.Secao).Get<OpcoesDaColetaAtiva>() ?? new OpcoesDaColetaAtiva();
        var fluxos = configuracao.GetSection(OpcoesDosFluxos.Secao).Get<OpcoesDosFluxos>() ?? new OpcoesDosFluxos();
        servicos.TryAddSingleton(coletaAtiva);
        servicos.TryAddSingleton(sp => new MetricasDaColeta(sp.GetService<System.Diagnostics.Metrics.IMeterFactory>()));
        servicos.TryAddSingleton<IRepositorioDaConfiguracao, RepositorioDaConfiguracaoMongo>();
        servicos.TryAddSingleton<IConfiguracaoDosFluxos, ConfiguracaoDosFluxos>();
        servicos.TryAddSingleton<IConsultaDeConsentimentos>(sp => new ConsultaDeConsentimentosMongo(sp.GetRequiredService<IMongoDatabase>()));
        servicos.TryAddSingleton<IListaDeFluxos>(sp => new ListaDeFluxosMongo(sp.GetRequiredService<IMongoDatabase>()));
        servicos.TryAddSingleton<ILeituraDoFluxo>(sp => new ListaDeFluxosMongo(sp.GetRequiredService<IMongoDatabase>()));
        servicos.TryAddSingleton<IFluxosComFalha>(sp => new ListaDeFluxosMongo(sp.GetRequiredService<IMongoDatabase>()));
        servicos.TryAddSingleton<IAlertasPaginados>(sp => new AlertasPaginadosMongo(sp.GetRequiredService<IMongoDatabase>()));
        servicos.TryAddSingleton<ILeituraDaAuditoria>(sp => new AuditoriaMongo(sp.GetRequiredService<IMongoDatabase>()));
        servicos.TryAddSingleton<IClassificadorDeFalhas, ClassificadorDeFalhasMongo>();
        // A reativação da spec 006. Sem o proxy configurado, os bloqueados voltam sem_resposta (research R9).
        servicos.TryAddSingleton<IFluxosDaOperacao>(sp => new RepositorioDeFluxosMongo(sp.GetRequiredService<IMongoDatabase>()));
        servicos.TryAddSingleton<OpenFinance.Coletor.Coleta.Consentimentos.IBaseDeConsentimentos>(sp => new OpenFinance.Coletor.Infra.Consentimentos.BaseDeConsentimentosMongo(sp.GetRequiredService<IMongoDatabase>()));
        servicos.TryAddSingleton<IConsentimentoNaTransmissora, SemConferenciaNaTransmissora>();
        servicos.TryAddSingleton<IAuditoria>(sp => new AuditoriaMongo(sp.GetRequiredService<IMongoDatabase>()));
        servicos.TryAddSingleton<IConfiguracaoDeFluxosAtual>(_ => new ConfiguracaoDeFluxosFixa(fluxos.Configuracao()));
        servicos.TryAddSingleton<IReativacaoDeFluxos, ReativacaoDeFluxos>();
        AdicionarLeituraDaBaseDeTransacoes(builder);
        servicos.TryAddSingleton<IServicoDeSecoes>(sp => new ServicoDeSecoes(
            sp.GetRequiredService<IRepositorioDeSecoes>(),
            sp.GetRequiredService<IRepositorioDaConfiguracao>(),
            sp.GetRequiredService<IConfiguracaoDosFluxos>(),
            fluxos.Configuracao(),
            sp.GetRequiredService<ValoresIniciais>(),
            [.. operacao.CanaisDeAlerta],
            sp.GetRequiredService<TimeProvider>()));
    }

    /// <summary>
    /// A leitura da base de transações para o back-office (RN47a). Desligada por configuração, como em produção até a
    /// Q12, a rota responde 503. Ligada, lê pelo mesmo cliente HTTP da gravação; a tabela é criada pelo papel coleta.
    /// </summary>
    private static void AdicionarLeituraDaBaseDeTransacoes(WebApplicationBuilder builder)
    {
        var servicos = builder.Services;
        var opcoes = builder.Configuration.GetSection(OpcoesDaBaseDeTransacoes.Secao).Get<OpcoesDaBaseDeTransacoes>() ?? new OpcoesDaBaseDeTransacoes();
        servicos.TryAddSingleton(opcoes);
        // O zoom dos erros lê a tabela de execuções da mesma base, com a mesma chave (ADR-012).
        servicos.TryAddSingleton<PainelDeErros>();
        if (!opcoes.Ligada)
        {
            servicos.TryAddSingleton<ILeituraDaBaseDeTransacoes, BaseDeTransacoesDesligada>();
            servicos.TryAddSingleton<ILeituraDasExecucoes, BaseDeTransacoesDesligada>();
            return;
        }

        if (!servicos.Any(s => s.ServiceType == typeof(BaseDeTransacoesClickHouse)))
        {
            servicos.AddHttpClient<BaseDeTransacoesClickHouse>();
        }

        servicos.TryAddSingleton<ILeituraDaBaseDeTransacoes>(sp => sp.GetRequiredService<BaseDeTransacoesClickHouse>());
        servicos.TryAddSingleton<ILeituraDasExecucoes>(sp => sp.GetRequiredService<BaseDeTransacoesClickHouse>());
    }

    /// <summary>A portaria, o contrato, a Swagger UI e as rotas, no papel <c>operacao</c>.</summary>
    public static void MapearApi(WebApplication app)
    {
        var opcoes = app.Services.GetRequiredService<OpcoesDaOperacao>();
        app.UsarPortaria(opcoes);
        app.UsarSwaggerUi();
        app.MapearContrato();
        app.MapearApi();
    }

    private static OpcoesDaOperacao LerOpcoes(WebApplicationBuilder builder)
    {
        var secao = builder.Configuration.GetSection(OpcoesDaOperacao.Secao);
        var opcoes = secao.Get<OpcoesDaOperacao>() ?? new OpcoesDaOperacao();
        foreach (var canal in secao.GetSection("CanaisDeAlerta").Get<string[]>() ?? [])
        {
            if (!opcoes.CanaisDeAlerta.Contains(canal))
            {
                opcoes.CanaisDeAlerta.Add(canal);
            }
        }

        return opcoes;
    }

    /// <summary>Os valores iniciais das seções, da configuração do serviço (data model, semente).</summary>
    internal static ValoresIniciais Iniciais(IConfiguration configuracao)
    {
        var coleta = configuracao.GetSection(OpcoesDaColetaAtiva.Secao).Get<OpcoesDaColetaAtiva>() ?? new OpcoesDaColetaAtiva();
        var agendamento = configuracao.GetSection(OpcoesDoAgendamento.Secao).Get<OpcoesDoAgendamento>() ?? new OpcoesDoAgendamento();
        var saude = configuracao.GetSection(OpcoesDaSaude.Secao).Get<OpcoesDaSaude>() ?? new OpcoesDaSaude();
        var filtro = new OpcoesDoFiltroMqd();
        filtro.Metodos.Clear();
        configuracao.GetSection("Coletor:FiltroMqd").Bind(filtro);
        if (filtro.Metodos.Count == 0)
        {
            filtro.Metodos.Add("GET");
        }

        return new ValoresIniciais(
            new ValorDaCota(Math.Round(coleta.Cota.TetoDaColeta * 100, 4), Math.Round(coleta.Cota.TetoDaInstituicao * 100, 4)),
            new ValorDoFiltroMqd([.. filtro.Metodos], filtro.StatusDe, filtro.StatusAte, filtro.ExigirCorpo, filtro.ExigirEndpointConhecido),
            new ValorDoSemaforo((int)saude.Semaforo.AtrasoVermelho.TotalMinutes, (int)saude.Semaforo.AtrasoAmarelo.TotalMinutes, Math.Round(saude.Semaforo.TaxaDeErroAmarela * 100, 4)),
            new ValorDaColeta((int)agendamento.Lease.TotalSeconds, agendamento.Teto, coleta.FracaoDoTpm, (int)coleta.Timeout.TotalSeconds),
            ValorDosDestinos.Padrao);
    }
}

/// <summary>Sem o proxy nesta instância, a conferência do consentimento na transmissora não responde (UC08).</summary>
internal sealed class SemConferenciaNaTransmissora : IConsentimentoNaTransmissora
{
    public Task<string?> EstadoAsync(string consentId, string transmissora, CancellationToken cancellationToken) => Task.FromResult<string?>(null);
}

/// <summary>
/// Copia os valores vivos para as opções que a coleta e a saúde leem a cada uso: os tetos da cota, a fração do TPM, o
/// timeout e os limites do semáforo (research R2). Cada troca é de uma referência ou de um valor de 8 bytes.
/// </summary>
internal sealed class AplicacaoDasSecoes(ConfiguracaoViva viva, IServiceProvider servicos) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        viva.Mudou += Aplicar;
        Aplicar(viva, EventArgs.Empty);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        viva.Mudou -= Aplicar;
        return Task.CompletedTask;
    }

    private void Aplicar(object? origem, EventArgs args)
    {
        if (servicos.GetService<OpcoesDaColetaAtiva>() is { } coleta)
        {
            coleta.Cota = new OpcoesDosTetos { TetoDaColeta = viva.Cota.TetoDaColetaPct / 100, TetoDaInstituicao = viva.Cota.ParadaPeloTotalPct / 100 };
            coleta.FracaoDoTpm = viva.Coleta.FracaoDoTpm;
            coleta.Timeout = TimeSpan.FromSeconds(viva.Coleta.TimeoutSegundos);
        }

        if (servicos.GetService<OpcoesDaSaude>() is { } saude)
        {
            saude.Semaforo = new OpcoesDoSemaforo
            {
                AtrasoVermelho = TimeSpan.FromMinutes(viva.Semaforo.VermelhoAtrasoMinutos),
                AtrasoAmarelo = TimeSpan.FromMinutes(viva.Semaforo.AmareloAtrasoMinutos),
                TaxaDeErroAmarela = viva.Semaforo.AmareloTaxaDeErroPct / 100,
            };
        }
    }
}

/// <summary>
/// O filtro do MQD do gateway pela seção <c>filtro-mqd</c>, trocado de uma vez (RN74a, research R2). Até a primeira
/// leitura da seção no MongoDB, vale o filtro da configuração do serviço, relido sem reiniciar como na spec 003.
/// </summary>
internal sealed class FiltroMqdVivo(ConfiguracaoViva viva, Microsoft.Extensions.Options.IOptionsMonitor<OpcoesDoFiltroMqd> doServico) : IFiltroMqdAtual
{
    private Cache? _cache;

    public OpcoesDoFiltroMqd Atual
    {
        get
        {
            if (viva.Versao(Secoes.FiltroMqd) == 0)
            {
                return doServico.CurrentValue;
            }

            var valor = viva.FiltroMqd;
            var cache = Volatile.Read(ref _cache);
            if (cache is not null && ReferenceEquals(cache.Valor, valor))
            {
                return cache.Opcoes;
            }

            var opcoes = new OpcoesDoFiltroMqd
            {
                StatusDe = valor.StatusDe,
                StatusAte = valor.StatusAte,
                ExigirCorpo = valor.CorpoNaoVazio,
                ExigirEndpointConhecido = valor.SoEndpointDoCatalogo,
                Versao = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"filtro-mqd:{viva.Versao(Secoes.FiltroMqd)}"),
            };
            opcoes.Metodos.Clear();
            foreach (var metodo in valor.Metodos)
            {
                opcoes.Metodos.Add(metodo);
            }

            Volatile.Write(ref _cache, new Cache(valor, opcoes));
            return opcoes;
        }
    }

    private sealed record Cache(ValorDoFiltroMqd Valor, OpcoesDoFiltroMqd Opcoes);
}
