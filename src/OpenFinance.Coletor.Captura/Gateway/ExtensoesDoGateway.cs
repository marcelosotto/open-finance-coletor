using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OpenFinance.Coletor.Captura.Consentimentos;
using OpenFinance.Coletor.Captura.Gateway.Dominio;
using OpenFinance.Coletor.Pseudonimo.Dominio;

namespace OpenFinance.Coletor.Captura.Gateway;

/// <summary>Registro do gateway no contêiner de serviços. O envio da spec 002 precisa estar registrado.</summary>
public static class ExtensoesDoGateway
{
    /// <summary>
    /// Liga o repasse, a fila, o processador, o cache de contas e o registro de consentimentos em arquivo,
    /// com cache de 5 minutos. As versões da chave e o filtro do MQD vêm do host.
    /// </summary>
    public static IServiceCollection AdicionarGateway(this IServiceCollection servicos, OpcoesDoGateway opcoes)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(opcoes);
        var falhas = opcoes.Validar();
        if (falhas.Count > 0)
        {
            throw new ArgumentException(string.Join(" ", falhas), nameof(opcoes));
        }

        servicos.AddSingleton(opcoes);
        servicos.TryAddSingleton(TimeProvider.System);
        servicos.TryAddSingleton(sp => new MetricasDoGateway(sp.GetService<IMeterFactory>()));
        servicos.TryAddSingleton<IFiltroMqdAtual>(new FiltroMqdFixo(new OpcoesDoFiltroMqd()));
        servicos.TryAddSingleton(sp => new Pseudonimizador(sp.GetRequiredService<IVersoesDaChave>()));
        servicos.TryAddSingleton(sp => new CacheDeContas(sp.GetRequiredService<Pseudonimizador>(), sp.GetRequiredService<TimeProvider>()));
        servicos.TryAddSingleton<IRegistroDeConsentimentos>(sp => new RegistroComCache(
            RegistroDeConsentimentosEmArquivo.DeArquivo(Caminho(opcoes.ArquivoDeConsentimentos), sp.GetRequiredService<Pseudonimizador>()),
            sp.GetRequiredService<TimeProvider>(),
            () => sp.GetRequiredService<Pseudonimizador>().VersaoAtiva));
        servicos.TryAddSingleton(sp => new RepasseAoProxy(opcoes, sp.GetRequiredService<TimeProvider>()));
        servicos.TryAddSingleton<FilaDeCaptura>();
        servicos.TryAddSingleton<ProcessadorDeCaptura>();
        servicos.AddHostedService(sp => sp.GetRequiredService<ProcessadorDeCaptura>());
        return servicos;
    }

    /// <summary>Um caminho relativo vale a partir da pasta atual ou, se não existir lá, da pasta do programa.</summary>
    internal static string Caminho(string arquivo)
    {
        if (Path.IsPathRooted(arquivo) || File.Exists(arquivo))
        {
            return arquivo;
        }

        var aoLadoDoPrograma = Path.Combine(AppContext.BaseDirectory, arquivo);
        return File.Exists(aoLadoDoPrograma) ? aoLadoDoPrograma : arquivo;
    }
}
