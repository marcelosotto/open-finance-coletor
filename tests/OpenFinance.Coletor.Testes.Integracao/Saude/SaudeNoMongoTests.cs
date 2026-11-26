using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta;
using OpenFinance.Coletor.Coleta.Saude;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Dominio.Saude;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Infra.Envio;
using OpenFinance.Coletor.Infra.Saude;
using OpenFinance.Coletor.Testes.Integracao.Infraestrutura;

namespace OpenFinance.Coletor.Testes.Integracao.Saude;

/// <summary>O sinal de vida, a leitura dos fluxos e do buffer, as fotos com a trava do minuto e os alertas no MongoDB (T007, T012, T016, T019).</summary>
public sealed class SaudeNoMongoTests(ContainersFixture containers) : IDisposable
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 25, 9, 0, 30, TimeSpan.Zero);
    private static readonly DateTimeOffset Minuto = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);
    private static readonly string[] Donos = ["a", "b", "c"];

    private readonly IMongoDatabase _banco = new MongoClient(containers.ConexaoDoMongo).GetDatabase($"saude-{Guid.NewGuid():N}");

    public void Dispose() => _banco.Client.DropDatabase(_banco.DatabaseNamespace.DatabaseName);

    private IMongoCollection<BsonDocument> Colecao(string nome) => _banco.GetCollection<BsonDocument>(nome);

    [Fact]
    public async Task O_servico_grava_o_sinal_com_os_papeis_e_marca_a_parada_ao_desligar()
    {
        var relogio = new FakeTimeProvider(Agora);
        var instancias = new InstanciasMongo(_banco);
        var identidade = new IdentidadeDaInstancia("coletor-a");
        var servico = new ServicoDoSinalDeVida(instancias, _banco, identidade, [Papeis.Coleta, Papeis.Gateway], () => Agora.AddSeconds(-5), relogio, NullLogger<ServicoDoSinalDeVida>.Instance);

        await servico.StartAsync(CancellationToken.None);
        await Esperar(async () => (await instancias.ListarAsync(CancellationToken.None)).Count == 1);
        var viva = (await instancias.ListarAsync(CancellationToken.None)).Single();
        // Avança aos poucos: o serviço pode ainda não ter agendado a espera seguinte.
        await Esperar(async () =>
        {
            relogio.Advance(TimeSpan.FromSeconds(5));
            return (await instancias.ListarAsync(CancellationToken.None)).Single().UltimoSinalEm >= Agora.AddSeconds(30);
        });
        await servico.StopAsync(CancellationToken.None);
        servico.Dispose();

        Assert.Equal(identidade.Nome, viva.Id);
        Assert.Equal([Papeis.Coleta, Papeis.Gateway], viva.Papeis);
        Assert.Equal((Agora, Agora.AddSeconds(-5)), (viva.IniciadaEm, viva.UltimoCicloEm));
        Assert.True(viva.Ativa(Agora));
        var parada = (await instancias.ListarAsync(CancellationToken.None)).Single();
        Assert.NotNull(parada.ParadaEm);
        Assert.False(parada.Ativa(Agora.AddSeconds(31)));
        var indices = await (await Colecao(ColecoesDaSaude.Instancias).Indexes.ListAsync()).ToListAsync();
        Assert.Contains(indices, i => i["name"] == "retencao" && i["expireAfterSeconds"].ToInt64() == 86_400);
    }

    [Fact]
    public async Task A_parada_sem_mongodb_so_loga()
    {
        var quebrado = new MongoClient("mongodb://127.0.0.1:1/?serverSelectionTimeoutMS=200&connectTimeoutMS=200").GetDatabase("x");
        var servico = new ServicoDoSinalDeVida(new InstanciasMongo(quebrado), quebrado, new IdentidadeDaInstancia("b"), [], () => null, TimeProvider.System, NullLogger<ServicoDoSinalDeVida>.Instance);

        await servico.StartAsync(CancellationToken.None);
        await Task.Delay(300);
        await servico.StopAsync(CancellationToken.None);
        servico.Dispose();
    }

    [Fact]
    public async Task A_leitura_agrega_os_fluxos_por_transmissora_o_buffer_e_os_nomes()
    {
        await Colecao(ColecoesDaColeta.Fluxos).InsertManyAsync(
        [
            Fluxo("lento", EstadosDoFluxo.Ativo, Agora.AddHours(-2)),
            Fluxo("lento", EstadosDoFluxo.Ativo, Agora.AddMinutes(-10)),
            Fluxo("lento", EstadosDoFluxo.Ativo, Agora.AddMinutes(10)),
            Fluxo("lento", EstadosDoFluxo.Ativo, Agora.AddHours(-5), autorizado: false),
            Fluxo("lento", EstadosDoFluxo.Ativo, Agora.AddHours(-6), expiraEm: Agora.AddDays(-1)),
            Fluxo("lento", EstadosDoFluxo.Ativo, Agora.AddMinutes(-1), expiraEm: Agora.AddDays(1)),
            Fluxo("lento", EstadosDoFluxo.EmQuarentena, Agora.AddHours(-9)),
            Fluxo("lento", EstadosDoFluxo.Bloqueado, Agora.AddHours(-9)),
            Fluxo("estavel", EstadosDoFluxo.Desligado, Agora.AddHours(-9)),
        ]);
        await Colecao(BufferDuravelMongo.ColecaoDoBuffer).InsertManyAsync(
        [
            new BsonDocument { ["gravadoEm"] = Agora.AddSeconds(-40).UtcDateTime },
            new BsonDocument { ["gravadoEm"] = Agora.AddSeconds(-90).UtcDateTime },
        ]);
        await Colecao(ColecoesDaSaude.Transmissoras).InsertManyAsync(
        [
            new BsonDocument { ["_id"] = "lento", ["nome"] = "Banco Lento" },
            new BsonDocument { ["_id"] = "sem-nome" },
        ]);
        var leitura = new LeituraDaSaudeMongo(_banco);

        var fluxos = await leitura.FluxosPorTransmissoraAsync(Agora, CancellationToken.None);
        var buffer = await leitura.BufferAsync(CancellationToken.None);
        var nomes = await leitura.NomesDasTransmissorasAsync(CancellationToken.None);

        Assert.Equal(new FluxosDaTransmissora("estavel", 0, null, 0, 0, 1), fluxos[0]);
        Assert.Equal(new FluxosDaTransmissora("lento", 3, Agora.AddHours(-2), 1, 1, 8), fluxos[1]);
        Assert.Equal(new EstadoDoBuffer(2, Agora.AddSeconds(-90)), buffer);
        Assert.Equal(new Dictionary<string, string> { ["lento"] = "Banco Lento" }, nomes);
        Assert.Equal(new EstadoDoBuffer(0, null), await new LeituraDaSaudeMongo(_banco.Client.GetDatabase($"vazio-{Guid.NewGuid():N}")).BufferAsync(CancellationToken.None));
    }

    [Fact]
    public async Task A_agregacao_de_10_mil_fluxos_responde_em_menos_de_2_segundos()
    {
        await Indices.CriarAsync(_banco, CancellationToken.None);
        var fluxos = Enumerable.Range(0, 10_000).Select(i => Fluxo($"banco-{i % 20}", EstadosDoFluxo.Ativo, Agora.AddMinutes(-(i % 90)))).ToList();
        await Colecao(ColecoesDaColeta.Fluxos).InsertManyAsync(fluxos);
        var leitura = new LeituraDaSaudeMongo(_banco);
        await leitura.FluxosPorTransmissoraAsync(Agora, CancellationToken.None);

        var tempo = Stopwatch.StartNew();
        var resultado = await leitura.FluxosPorTransmissoraAsync(Agora, CancellationToken.None);
        tempo.Stop();

        Assert.Equal(20, resultado.Count);
        Assert.Equal(10_000, resultado.Sum(r => r.Total));
        Assert.True(tempo.Elapsed < TimeSpan.FromSeconds(2), $"levou {tempo.Elapsed}");
    }

    [Fact]
    public async Task Tres_instancias_no_mesmo_minuto_gravam_uma_so_foto()
    {
        await ColecoesDaSaude.CriarIndicesAsync(_banco, CancellationToken.None);
        var fotos = new FotosMongo(_banco);

        var pegas = await Task.WhenAll(Donos.Select(dono => fotos.PegarMinutoAsync(Minuto, dono, CancellationToken.None)));
        await fotos.GravarAsync(new FotoDeSaude(Minuto, [new FotoDaTransmissora("lento", 3, Agora.AddHours(-2), 2)], 5, 30, 1), CancellationToken.None);
        await fotos.GravarAsync(new FotoDeSaude(Minuto.AddMinutes(1), [], 0, 0, 0), CancellationToken.None);

        Assert.Single(pegas, p => p);
        var lidas = await fotos.LerAsync(Minuto, Minuto.AddMinutes(1), CancellationToken.None);
        Assert.Equal(new FotoDeSaude(Minuto, lidas[0].Transmissoras, 5, 30, 1), Assert.Single(lidas));
        Assert.Equal(new FotoDaTransmissora("lento", 3, Agora.AddHours(-2), 2), lidas[0].Transmissoras.Single());
        var trava = await Colecao(ColecoesDaColeta.Travas).Find(Builders<BsonDocument>.Filter.Eq("_id", FotosMongo.NomeDaTrava(Minuto))).SingleAsync();
        Assert.Equal(Minuto.AddHours(1).UtcDateTime, trava["expiraEm"].ToUniversalTime());
        var indices = await (await Colecao(ColecoesDaSaude.Fotos).Indexes.ListAsync()).ToListAsync();
        Assert.Contains(indices, i => i["name"] == "retencao" && i["expireAfterSeconds"].ToInt64() == 30 * 86_400);
    }

    [Fact]
    public async Task O_alerta_abre_uma_vez_e_resolve_quando_a_condicao_passa()
    {
        await ColecoesDaSaude.CriarIndicesAsync(_banco, CancellationToken.None);
        var a = new AlertasMongo(_banco);
        var b = new AlertasMongo(_banco);
        var atraso = new AlertaDesejado(TiposDeAlerta.AtrasoDaColeta, "lento", NiveisDeAlerta.Amarelo, "Banco Lento com 1 h 1 min de atraso");
        var descarte = new AlertaDesejado(TiposDeAlerta.Descarte, null, NiveisDeAlerta.Vermelho, "2 descartes nos últimos 5 min");

        var primeiras = await Task.WhenAll(a.AplicarAsync([atraso, descarte], Agora, CancellationToken.None), b.AplicarAsync([atraso, descarte], Agora, CancellationToken.None));
        var repetida = await a.AplicarAsync([atraso, descarte], Agora.AddMinutes(1), CancellationToken.None);
        var resolucao = await a.AplicarAsync([atraso], Agora.AddMinutes(2), CancellationToken.None);

        Assert.Equal(2, primeiras.Sum(m => m.Abertos.Count));
        Assert.Empty(repetida.Abertos);
        Assert.Empty(repetida.Resolvidos);
        var resolvido = Assert.Single(resolucao.Resolvidos);
        Assert.Equal((TiposDeAlerta.Descarte, EstadosDoAlerta.Resolvido, (DateTimeOffset?)Agora.AddMinutes(2)), (resolvido.Tipo, resolvido.Estado, resolvido.ResolvidoEm));
        var abertos = await a.ListarAsync(EstadosDoAlerta.Aberto, null, 10, CancellationToken.None);
        Assert.Equal(("lento", NiveisDeAlerta.Amarelo, Agora), (abertos.Single().Transmissora, abertos.Single().Nivel, abertos.Single().AbertoEm));
        Assert.Single(await a.ListarAsync(null, NiveisDeAlerta.Vermelho, 10, CancellationToken.None));
        Assert.Equal(2, (await a.ListarAsync(null, null, 10, CancellationToken.None)).Count);

        var novo = await a.AplicarAsync([atraso, descarte], Agora.AddMinutes(3), CancellationToken.None);
        Assert.Equal(TiposDeAlerta.Descarte, Assert.Single(novo.Abertos).Tipo);
    }

    private static BsonDocument Fluxo(string transmissora, string estado, DateTimeOffset vencimento, bool autorizado = true, DateTimeOffset? expiraEm = null) => new()
    {
        ["_id"] = Guid.NewGuid().ToString("N"),
        ["transmissora"] = transmissora,
        ["estado"] = estado,
        ["consentimentoAutorizado"] = autorizado,
        ["recursoDisponivel"] = true,
        ["proximoVencimento"] = vencimento.UtcDateTime,
        ["expiraEm"] = expiraEm is { } e ? new BsonDateTime(e.UtcDateTime) : BsonNull.Value,
    };

    private static async Task Esperar(Func<Task<bool>> condicao)
    {
        for (var i = 0; i < 100; i++)
        {
            if (await condicao())
            {
                return;
            }

            await Task.Delay(50);
        }

        Assert.Fail("a condição não chegou a valer");
    }
}
