using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta;
using OpenFinance.Coletor.Coleta.Agendamento;
using OpenFinance.Coletor.Dominio.Agendamento;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Testes.Compartilhado.Coleta;
using Reqnroll;
using Fixtures = OpenFinance.Coletor.Testes.Compartilhado.Coleta.Consentimentos;

namespace OpenFinance.Coletor.Testes.Aceitacao.Passos;

/// <summary>Os passos de RN20 a RN23 em <c>agendamento-e-lease.feature</c> (T051, T056).</summary>
[Binding]
public sealed class AgendamentoPassos(ContextoDaColeta contexto)
{
    private const string FluxoDeMariana = $"{Fixtures.BancoEstavel}:contas:conta-mariana-1:transacoes";

    private static readonly string[] Instancias = ["a", "b"];

    private readonly ConcurrentDictionary<string, string> _donos = new(StringComparer.Ordinal);
    private int _repetidos;
    private FluxoPego? _antigo;
    private ExecucaoFalsa? _execucao;
    private DateTimeOffset _estavelVenceuEm;

    // RN20

    [Given("duas instâncias fazendo claim ao mesmo tempo")]
    public static void DuasInstancias()
    {
        // As duas instâncias são os dois claims paralelos do passo seguinte.
    }

    [When("há {int} fluxos vencidos")]
    public async Task HaFluxosVencidos(int quantidade)
    {
        var ambiente = contexto.Ambiente;
        var agora = ambiente.Relogio.GetUtcNow();
        await ambiente.Fluxos.GarantirAsync([.. Enumerable.Range(0, quantidade).Select(i => Fluxo(Fixtures.BancoLento, $"r{i}"))], agora, CancellationToken.None);
        await Task.WhenAll(Instancias.Select(instancia => Task.Run(async () =>
        {
            while (await ambiente.Fluxos.PegarAsync(Fixtures.BancoLento, 7, instancia, agora, agora.AddMinutes(2), CancellationToken.None) is { Count: > 0 } pegos)
            {
                foreach (var pego in pegos)
                {
                    if (!_donos.TryAdd(pego.Id, instancia))
                    {
                        Interlocked.Increment(ref _repetidos);
                    }
                }
            }
        })));
    }

    [Then("cada fluxo deve ficar com uma só instância")]
    public void CadaFluxoComUmaSoInstancia()
    {
        Assert.Equal(100, _donos.Count);
        Assert.Equal(0, _repetidos);
    }

    [Given("que um fluxo está sendo coletado há {int} minutos")]
    public async Task FluxoSendoColetado(int minutos)
    {
        var ambiente = contexto.Ambiente;
        var execucao = new ExecucaoFalsa();
        execucao.Atrasar(Fixtures.BancoEstavel, TimeSpan.FromDays(1));
        var renovacoes = contexto.Ambiente.Medidas;
        var laco = new LacoDaTransmissora(
            Fixtures.BancoEstavel, ambiente.Fluxos, execucao, new RegrasDoAgendamento(), new IdentidadeDaInstancia("a"), ambiente.Metricas, ambiente.Relogio, NullLogger.Instance);
        contexto.Parar = new CancellationTokenSource();
        contexto.Ciclo = laco.CicloAsync(contexto.Parar.Token);
        await Esperar(() => FluxoEmLeaseAsync());

        // O relógio anda de renovação em renovação. Se o passo chega antes de o laço armar o próximo timer, aquela
        // renovação só sai no passo seguinte; por isso cada passo espera pouco e o tempo segue. Dois passos sem
        // renovação somam 60 s, bem dentro do lease de 2 min.
        var regras = new RegrasDoAgendamento();
        var passou = TimeSpan.Zero;
        var renovadas = renovacoes.Soma("coletor.leases.renovados");
        var rodadas = 0;
        while (passou < TimeSpan.FromMinutes(minutos))
        {
            ambiente.Relogio.Advance(regras.Renovacao);
            passou += regras.Renovacao;
            var antes = renovadas;
            await EsperarAte(() => renovacoes.Soma("coletor.leases.renovados") > antes, TimeSpan.FromSeconds(1));
            renovadas = renovacoes.Soma("coletor.leases.renovados");
            rodadas += renovadas > antes ? 1 : 0;
        }

        Assert.True(rodadas >= minutos, $"o lease foi renovado só {rodadas} vezes em {minutos} minutos.");
    }

    [Then("o lease dele deve continuar válido")]
    public async Task LeaseContinuaValido()
    {
        var agora = contexto.Ambiente.Relogio.GetUtcNow();
        var outra = await contexto.Ambiente.Fluxos.PegarAsync(Fixtures.BancoEstavel, 50, "outra", agora, agora.AddMinutes(2), CancellationToken.None);
        Assert.DoesNotContain(outra, f => f.Id == FluxoDeMariana);
        var fluxo = await contexto.Ambiente.FluxoAsync(FluxoDeMariana);
        Assert.True(fluxo["leaseAte"].ToUniversalTime() > agora.UtcDateTime);
        await contexto.Parar!.CancelAsync();
        await contexto.Ciclo!;
    }

    // RN21

    [Given("que a instância caiu com o fluxo em lease")]
    public async Task InstanciaCaiu()
    {
        var agora = contexto.Ambiente.Relogio.GetUtcNow();
        var pegos = await contexto.Ambiente.Fluxos.PegarAsync(Fixtures.BancoEstavel, 50, "antiga", agora, agora.AddMinutes(2), CancellationToken.None);
        _antigo = Assert.Single(pegos, f => f.Id == FluxoDeMariana);
    }

    [When("passam {int} minutos")]
    public void PassamMinutos(int minutos) => contexto.Ambiente.Relogio.Advance(TimeSpan.FromMinutes(minutos));

    [Then("outra instância deve poder pegar o fluxo")]
    public async Task OutraPodePegar()
    {
        var agora = contexto.Ambiente.Relogio.GetUtcNow();
        var pegos = await contexto.Ambiente.Fluxos.PegarAsync(Fixtures.BancoEstavel, 50, "nova", agora, agora.AddMinutes(2), CancellationToken.None);
        Assert.Contains(pegos, f => f.Id == FluxoDeMariana);
    }

    [Then("o update da instância antiga não deve valer")]
    public async Task UpdateAntigoNaoVale() =>
        Assert.False(await contexto.Ambiente.Fluxos.GravarResultadoAsync(_antigo!, new ResultadoDaExecucao("sucesso"), contexto.Ambiente.Relogio.GetUtcNow(), CancellationToken.None));

    // RN22

    [Given("que o Banco Lento demora {int} s por chamada")]
    public async Task BancoLentoDemora(int segundos)
    {
        _execucao = new ExecucaoFalsa();
        _execucao.Atrasar(Fixtures.BancoLento, TimeSpan.FromSeconds(segundos));
        var agora = DateTimeOffset.UtcNow.AddSeconds(-1);
        await contexto.Ambiente.Fluxos.GarantirAsync([.. Enumerable.Range(0, 8).Select(i => Fluxo(Fixtures.BancoLento, $"lento-{i}"))], agora, CancellationToken.None);
    }

    [When("o Coletor trabalha")]
    public async Task OColetorTrabalha()
    {
        var ambiente = contexto.Ambiente;
        var regras = new RegrasDoAgendamento { Espera = TimeSpan.FromMilliseconds(200), Supervisao = TimeSpan.FromMilliseconds(300) };
        contexto.Parar = new CancellationTokenSource();
        var supervisor = new Supervisor(ambiente.Fluxos, _execucao, regras, new IdentidadeDaInstancia("a"), ambiente.Metricas, TimeProvider.System, NullLoggerFactory.Instance);
        contexto.Supervisor = supervisor;
        await supervisor.StartAsync(contexto.Parar.Token);
        await Task.Delay(TimeSpan.FromSeconds(1));

        // O Banco Estável vence com o Banco Lento ocupado.
        _estavelVenceuEm = DateTimeOffset.UtcNow;
        await ambiente.Fluxos.GarantirAsync([.. Enumerable.Range(0, 10).Select(i => Fluxo(Fixtures.BancoEstavel, $"estavel-{i}"))], _estavelVenceuEm, CancellationToken.None);
    }

    [Then("os fluxos do Banco Estável devem seguir no ritmo normal")]
    public async Task EstavelNoRitmo()
    {
        var limite = Stopwatch.StartNew();
        while (_execucao!.Execucoes.Count(e => e.Fluxo.Transmissora == Fixtures.BancoEstavel && e.Fluxo.ResourceId.StartsWith("estavel", StringComparison.Ordinal)) < 10)
        {
            Assert.True(limite.Elapsed < TimeSpan.FromSeconds(15), "os fluxos do Banco Estável não andaram.");
            await Task.Delay(100);
        }

        Assert.All(
            _execucao.Execucoes.Where(e => e.Fluxo.ResourceId.StartsWith("estavel", StringComparison.Ordinal)),
            e => Assert.True(e.Inicio - _estavelVenceuEm <= TimeSpan.FromSeconds(10)));
        await contexto.Parar!.CancelAsync();
        await contexto.Supervisor!.StopAsync(CancellationToken.None);
    }

    // RN23

    [Given(@"que o fluxo está ""(.*)""")]
    public Task FluxoEsta(string status) =>
        contexto.Ambiente.Colecao(ColecoesDaColeta.Fluxos).UpdateOneAsync(
            Builders<BsonDocument>.Filter.Eq("_id", FluxoDeMariana),
            Builders<BsonDocument>.Update.Set("estado", status == "em quarentena" ? EstadosDoFluxo.EmQuarentena : status));

    [Then("ele não deve entrar no claim")]
    public async Task NaoEntraNoClaim()
    {
        var agora = contexto.Ambiente.Relogio.GetUtcNow();
        var pegos = await contexto.Ambiente.Fluxos.PegarAsync(Fixtures.BancoEstavel, 50, "a", agora, agora.AddMinutes(2), CancellationToken.None);
        Assert.DoesNotContain(pegos, f => f.Id == FluxoDeMariana);
    }

    private async Task<bool> FluxoEmLeaseAsync() =>
        (await contexto.Ambiente.FluxoAsync(FluxoDeMariana))["leaseDono"] is { IsString: true };

    private static FluxoDesejado Fluxo(string transmissora, string recurso) => new()
    {
        Transmissora = transmissora,
        ConsentId = $"c-{recurso}",
        Familia = Familias.Contas,
        ResourceId = recurso,
        Fluxo = "transacoes",
        Estado = EstadosDoFluxo.Ativo,
        ConsentimentoAutorizado = true,
        RecursoDisponivel = true,
        Periodicidade = "P1D",
    };

    /// <summary>Espera a condição por até <paramref name="prazo"/>, sem falhar.</summary>
    private static async Task EsperarAte(Func<bool> condicao, TimeSpan prazo)
    {
        var limite = Stopwatch.StartNew();
        while (!condicao() && limite.Elapsed < prazo)
        {
            await Task.Delay(20);
        }
    }

    private static async Task Esperar(Func<Task<bool>> condicao)
    {
        var limite = Stopwatch.StartNew();
        while (!await condicao())
        {
            Assert.True(limite.Elapsed < TimeSpan.FromSeconds(15), "a condição não aconteceu no prazo.");
            await Task.Delay(20);
        }
    }
}
