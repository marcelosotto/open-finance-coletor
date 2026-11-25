using Microsoft.Extensions.Options;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta;
using OpenFinance.Coletor.Coleta.Consentimentos;
using OpenFinance.Coletor.Coleta.Fluxos;
using OpenFinance.Coletor.Dominio.Consentimentos;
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
        var banco = configuracao["Coletor:Mongo:Banco"] is { Length: > 0 } nome ? nome : "coletor";
        servicos.AddSingleton(sp => sp.GetRequiredService<IMongoClient>().GetDatabase(banco));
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
        return true;
    }
}
