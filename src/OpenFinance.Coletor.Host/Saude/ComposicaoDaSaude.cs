using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta;
using OpenFinance.Coletor.Coleta.Consentimentos;
using OpenFinance.Coletor.Coleta.Saude;
using OpenFinance.Coletor.Dominio.Saude;
using OpenFinance.Coletor.Host.Coleta;
using OpenFinance.Coletor.Infra.Consentimentos;
using OpenFinance.Coletor.Infra.Saude;
using StackExchange.Redis;

namespace OpenFinance.Coletor.Host.Saude;

/// <summary>
/// A saúde (spec 007): em todos os papéis, o ouvinte das métricas, o despejo das contagens no Redis e o sinal de vida;
/// no papel <c>coleta</c>, o painel, a foto do minuto e os alertas.
/// </summary>
internal static class ComposicaoDaSaude
{
    public static void Adicionar(WebApplicationBuilder builder, bool coleta, bool gateway, bool operacao)
    {
        var opcoes = builder.Configuration.GetSection(OpcoesDaSaude.Secao).Get<OpcoesDaSaude>() ?? new OpcoesDaSaude();
        if (opcoes.Validar() is { Count: > 0 } falhas)
        {
            throw new OptionsValidationException(OpcoesDaSaude.Secao, typeof(OpcoesDaSaude), falhas);
        }

        var papeis = new List<string>();
        if (coleta)
        {
            papeis.Add(Papeis.Coleta);
        }

        if (gateway)
        {
            papeis.Add(Papeis.Gateway);
        }

        if (operacao)
        {
            papeis.Add(Papeis.Operacao);
        }

        var servicos = builder.Services;
        ComposicaoDaColeta.AdicionarBanco(builder);
        servicos.TryAddSingleton(new IdentidadeDaInstancia(builder.Configuration["Coletor:Instancia"]));
        servicos.AddSingleton(opcoes);
        servicos.AddSingleton(sp => new OuvinteDasMetricas(sp.GetRequiredService<TimeProvider>()));
        servicos.AddSingleton(sp => new ContagensRedis(sp.GetRequiredService<IConnectionMultiplexer>()));
        servicos.AddSingleton<IContagensDaSaude>(sp => sp.GetRequiredService<ContagensRedis>());
        servicos.AddSingleton<IContagensDosErros>(sp => sp.GetRequiredService<ContagensRedis>());
        servicos.AddSingleton<IInstancias, InstanciasMongo>();
        servicos.AddHostedService(sp => new DespejoDasContagens(
            sp.GetRequiredService<OuvinteDasMetricas>(),
            sp.GetRequiredService<ContagensRedis>(),
            opcoes.Despejo,
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<DespejoDasContagens>>()));
        servicos.AddHostedService(sp =>
        {
            var ouvinte = sp.GetRequiredService<OuvinteDasMetricas>();
            return new ServicoDoSinalDeVida(
                sp.GetRequiredService<IInstancias>(),
                sp.GetRequiredService<IMongoDatabase>(),
                sp.GetRequiredService<IdentidadeDaInstancia>(),
                papeis,
                () => ouvinte.UltimoCicloEm,
                sp.GetRequiredService<TimeProvider>(),
                sp.GetRequiredService<ILogger<ServicoDoSinalDeVida>>());
        });

        // O painel também no papel operacao, para a API da spec 008 (research R10); a foto e os alertas, só na coleta.
        if (coleta || operacao)
        {
            servicos.TryAddSingleton<ILeituraDaSaude, LeituraDaSaudeMongo>();
            servicos.TryAddSingleton<IFotosDeSaude, FotosMongo>();
            servicos.TryAddSingleton<IAlertas, AlertasMongo>();
            servicos.TryAddSingleton<PainelDeSaude>();
            // O zoom dos erros (RN95): as contagens dos desfechos e os fluxos pelo último desfecho.
            servicos.TryAddSingleton<IFluxosComFalha>(sp => new OpenFinance.Coletor.Infra.Configuracao.ListaDeFluxosMongo(sp.GetRequiredService<IMongoDatabase>()));
            servicos.TryAddSingleton<PainelDeErros>();
            // Só lê as rodadas da conferência para a linha da releitura (RN81a), onde quer que ela rode.
            servicos.TryAddSingleton<IRegistroDeConferencias, RegistroDeConferenciasMongo>();
        }

        if (coleta)
        {
            servicos.AddHostedService<FotoDoMinuto>();
        }
    }
}
