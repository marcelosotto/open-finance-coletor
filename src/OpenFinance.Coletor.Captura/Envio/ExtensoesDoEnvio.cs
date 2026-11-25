using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace OpenFinance.Coletor.Captura.Envio;

/// <summary>Registro do envio no contêiner de serviços (contracts/interface-do-envio.md).</summary>
public static class ExtensoesDoEnvio
{
    /// <summary>
    /// Liga o envio com o buffer em memória, o padrão dos sistemas da instituição. Uma configuração
    /// inválida para a subida, nomeando os campos.
    /// </summary>
    public static IServiceCollection AdicionarEnvioDeEventos(this IServiceCollection servicos, OpcoesDoEnvio opcoes)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(opcoes);
        var falhas = opcoes.Validar();
        if (falhas.Count > 0)
        {
            throw new OpcoesDoEnvioInvalidasException(falhas);
        }

        servicos.AddSingleton(opcoes);
        servicos.TryAddSingleton(TimeProvider.System);
        servicos.TryAddSingleton(new SorteioDoEnvio(Random.Shared.NextDouble));
        servicos.TryAddSingleton(sp => new MetricasDoEnvio(sp.GetService<IMeterFactory>()));
        servicos.TryAddSingleton<IBufferDeEnvio, BufferEmMemoria>();
        servicos.TryAddSingleton<IClienteDeIngestor>(sp => new ClienteHttpDeIngestor(opcoes, sp.GetRequiredService<TimeProvider>()));
        servicos.TryAddSingleton<ControleDeVazao>();
        servicos.TryAddSingleton<IControleDeVazao>(sp => sp.GetRequiredService<ControleDeVazao>());
        servicos.TryAddSingleton<EnviadorDeEventos>();
        servicos.TryAddSingleton<IEstadoDoEnvio>(sp => sp.GetRequiredService<EnviadorDeEventos>());
        servicos.AddHostedService(sp => sp.GetRequiredService<EnviadorDeEventos>());
        servicos.TryAddSingleton<IEnvioDeEventos, EnvioDeEventos>();
        return servicos;
    }

    /// <summary>Troca o buffer em memória por outra implementação, como o buffer durável de <c>Infra</c>.</summary>
    public static IServiceCollection UsarBufferDeEnvio<TBuffer>(this IServiceCollection servicos)
        where TBuffer : class, IBufferDeEnvio
    {
        servicos.RemoveAll<IBufferDeEnvio>();
        servicos.AddSingleton<IBufferDeEnvio, TBuffer>();
        return servicos;
    }
}
