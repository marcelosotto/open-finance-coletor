using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using OpenFinance.Coletor.Captura.Consentimentos;
using OpenFinance.Coletor.Captura.Cota;
using OpenFinance.Coletor.Captura.Gateway;
using OpenFinance.Coletor.Captura.Gateway.Dominio;
using OpenFinance.Coletor.Host.Coleta;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Infra.Consentimentos;
using OpenFinance.Coletor.Operacao.Saude;
using OpenFinance.Coletor.Pseudonimo.Dominio;

namespace OpenFinance.Coletor.Host.Gateway;

/// <summary>Uma versão da chave em <c>Coletor:Pseudonimo:Versoes</c>.</summary>
public sealed class EntradaDaVersao
{
    public string Versao { get; set; } = string.Empty;

    /// <summary><c>ativa</c> ou <c>so-busca</c>.</summary>
    public string Estado { get; set; } = string.Empty;

    /// <summary>Em Base64. O host não interpreta: só o componente de pseudônimo lê (princípio VI).</summary>
    public string Chave { get; set; } = string.Empty;

    public override string ToString() => $"EntradaDaVersao {{ Versao = {Versao}, Estado = {Estado} }}";
}

/// <summary>A seção <c>Coletor:Pseudonimo</c>.</summary>
public sealed class OpcoesDoPseudonimo
{
    public const string Secao = "Coletor:Pseudonimo";

    public IList<EntradaDaVersao> Versoes { get; } = [];
}

/// <summary>O filtro do MQD pelo <c>IOptionsMonitor</c>: muda sem reiniciar (research R9).</summary>
internal sealed class FiltroMqdDaConfiguracao(IOptionsMonitor<OpcoesDoFiltroMqd> monitor) : IFiltroMqdAtual
{
    public OpcoesDoFiltroMqd Atual => monitor.CurrentValue;
}

/// <summary>Mostra na saúde a versão do filtro do MQD em uso.</summary>
internal sealed class VerificacaoDoFiltroMqd(IFiltroMqdAtual filtro) : IVerificacaoDeProntidao
{
    public string Nome => $"Filtro do MQD: {filtro.Atual.Versao}";

    public Task<bool> VerificarAsync(CancellationToken cancellationToken) => Task.FromResult(true);
}

/// <summary>O papel <c>gateway</c> no host.</summary>
internal static partial class ComposicaoDoGateway
{
    /// <summary>
    /// Liga o gateway quando o papel está listado em <c>Coletor:Papeis</c>, ou quando a lista está vazia e o
    /// endereço do proxy está configurado. Listado sem configuração válida, a subida falha nomeando os campos.
    /// </summary>
    public static bool Adicionar(WebApplicationBuilder builder, ColetorOptions papeis)
    {
        var secao = builder.Configuration.GetSection(OpcoesDoGateway.Secao);
        var explicito = papeis.Papeis.Contains("gateway", StringComparer.OrdinalIgnoreCase);
        if (!explicito && (papeis.Papeis.Count > 0 || string.IsNullOrWhiteSpace(secao["Proxy:Url"])))
        {
            return false;
        }

        var opcoes = secao.Get<OpcoesDoGateway>() ?? new OpcoesDoGateway();
        var falhas = opcoes.Validar();
        if (falhas.Count > 0)
        {
            throw new OptionsValidationException(OpcoesDoGateway.Secao, typeof(OpcoesDoGateway), falhas);
        }

        var servicos = builder.Services;
        servicos.AddOptions<OpcoesDoFiltroMqd>()
            .Configure(f => f.Metodos.Clear())
            .Bind(builder.Configuration.GetSection("Coletor:FiltroMqd"))
            .PostConfigure(f =>
            {
                if (f.Metodos.Count == 0)
                {
                    f.Metodos.Add("GET");
                }
            });
        servicos.AddSingleton<IFiltroMqdAtual, FiltroMqdDaConfiguracao>();
        AdicionarVersoesDaChave(builder);
        if (opcoes.FonteDosConsentimentos == OpcoesDoGateway.FonteBase)
        {
            // A base de consentimentos da spec 004, com o cache de 5 minutos da spec 003 (FR-009).
            ComposicaoDaColeta.AdicionarBanco(builder);
            servicos.AddSingleton<IRegistroDeConsentimentos>(sp => new RegistroComCache(
                new RegistroDeConsentimentosMongo(sp.GetRequiredService<IMongoDatabase>()),
                sp.GetRequiredService<TimeProvider>(),
                () => sp.GetRequiredService<IVersoesDaChave>().Ativa.Versao));
        }

        // A contagem do consumo dos produtos na cota da instituição (spec 005, RN35).
        if (!string.Equals(builder.Configuration["Coletor:Gateway:ContarConsumo"], "false", StringComparison.OrdinalIgnoreCase))
        {
            servicos.TryAddSingleton<IContagemDeConsumo>(sp => new CotaRedis(sp.GetRequiredService<StackExchange.Redis.IConnectionMultiplexer>(), new OpenFinance.Coletor.Coleta.Execucao.OpcoesDaColetaAtiva()));
        }

        servicos.AdicionarGateway(opcoes);
        servicos.AdicionarVerificacao<VerificacaoDoFiltroMqd>();
        return true;
    }

    /// <summary>
    /// A seção <c>Coletor:Pseudonimo</c> e as versões da chave, uma vez só, para o gateway e a coleta (spec 004).
    /// </summary>
    internal static void AdicionarVersoesDaChave(WebApplicationBuilder builder)
    {
        if (builder.Services.Any(s => s.ServiceType == typeof(IVersoesDaChave)))
        {
            return;
        }

        builder.Services.AddOptions<OpcoesDoPseudonimo>().Bind(builder.Configuration.GetSection(OpcoesDoPseudonimo.Secao));
        builder.Services.AddSingleton<IVersoesDaChave>(Versoes);
    }

    /// <summary>
    /// As versões da chave, relidas a cada mudança da configuração. Uma configuração nova inválida é recusada
    /// com log, e as versões anteriores continuam valendo.
    /// </summary>
    private static VersoesRecarregaveis Versoes(IServiceProvider servicos)
    {
        var monitor = servicos.GetRequiredService<IOptionsMonitor<OpcoesDoPseudonimo>>();
        var log = servicos.GetRequiredService<ILoggerFactory>().CreateLogger("OpenFinance.Coletor.Pseudonimo");
        var versoes = new VersoesRecarregaveis(Ler(monitor.CurrentValue));
        monitor.OnChange(novas =>
        {
            try
            {
                versoes.Atualizar(Ler(novas));
                VersoesTrocadas(log, versoes.Ativa.Versao);
            }
            catch (ArgumentException erro)
            {
                VersoesRecusadas(log, erro.Message);
            }
        });
        return versoes;
    }

    private static VersoesDaChave Ler(OpcoesDoPseudonimo opcoes) =>
        VersoesDaChave.De(opcoes.Versoes.Select(v => (v.Versao, v.Estado, v.Chave)));

    [LoggerMessage(EventId = 3020, EventName = "Pseudonimo.VersoesTrocadas", Level = LogLevel.Information, Message = "Versões da chave relidas; ativa: {Versao}")]
    private static partial void VersoesTrocadas(ILogger logger, string versao);

    [LoggerMessage(EventId = 3021, EventName = "Pseudonimo.VersoesRecusadas", Level = LogLevel.Error, Message = "Configuração nova das versões da chave recusada: {Motivo}. As anteriores continuam valendo")]
    private static partial void VersoesRecusadas(ILogger logger, string motivo);
}
