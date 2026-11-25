using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Captura.Envio;
using OpenFinance.Coletor.Contrato.Eventos;
using OpenFinance.Coletor.Infra.Envio;
using OpenFinance.Coletor.IngestorFalso;
using OpenFinance.Coletor.Testes.Compartilhado;
using OpenFinance.Coletor.Testes.Integracao.Infraestrutura;

namespace OpenFinance.Coletor.Testes.Integracao.Envio;

/// <summary>T044: o buffer durável no MongoDB (research R7). Sem Docker, falha em vez de pular.</summary>
public sealed class BufferDuravelTests(ContainersFixture containers)
{
    private static readonly LimitesDoLote Limites = new(100, 5 * 1024 * 1024);
    private static readonly DateTimeOffset Agora = Exemplos.Instante;

    [Fact]
    public async Task Gravar_duas_vezes_o_mesmo_evento_nao_duplica()
    {
        using var buffer = Novo(out _);
        var ct = TestContext.Current.CancellationToken;
        var item = Item("c-1", 1);
        Assert.Null(await buffer.GravarAsync(item, ct));
        Assert.Null(await buffer.GravarAsync(item, ct));
        Assert.Equal(1, await buffer.TamanhoAsync(Destino.ValidadorMqd, ct));
    }

    [Fact]
    public async Task A_reserva_respeita_a_tentativa_o_lease_e_a_cabeca_da_paginacao()
    {
        using var buffer = Novo(out var banco);
        using var outra = new BufferDuravelMongo(new MongoClient(containers.ConexaoDoMongo), Opcoes(), new OpcoesDoBufferDuravel { Banco = banco, Instancia = "outra" });
        var ct = TestContext.Current.CancellationToken;
        var p1 = Item("c-1", 1);
        var p2 = Item("c-1", 2);
        var solto = Item(null, 3);
        foreach (var item in new[] { p1, p2, solto })
        {
            await buffer.GravarAsync(item, ct);
        }

        var lote = await buffer.ReservarLoteAsync(Destino.ValidadorMqd, Limites, TimeSpan.Zero, Agora, ct);
        Assert.Equal(new[] { p1.EventId, solto.EventId }, lote.Select(i => i.EventId).ToArray());
        Assert.Empty(await outra.ReservarLoteAsync(Destino.ValidadorMqd, Limites, TimeSpan.Zero, Agora, ct));

        await buffer.DevolverAsync(Destino.ValidadorMqd, lote, Agora.AddSeconds(5), ct);
        Assert.Empty(await outra.ReservarLoteAsync(Destino.ValidadorMqd, Limites, TimeSpan.Zero, Agora.AddSeconds(1), ct));
        var depois = await outra.ReservarLoteAsync(Destino.ValidadorMqd, Limites, TimeSpan.Zero, Agora.AddSeconds(5), ct);
        Assert.Equal(new[] { p1.EventId, solto.EventId }, depois.Select(i => i.EventId).ToArray());
        Assert.Equal(1, depois[0].Tentativas);

        var depoisDoLease = await buffer.ReservarLoteAsync(Destino.ValidadorMqd, Limites, TimeSpan.Zero, Agora.AddMinutes(2), ct);
        Assert.Equal(new[] { p1.EventId, solto.EventId }, depoisDoLease.Select(i => i.EventId).ToArray());
    }

    [Fact]
    public async Task Confirmar_registra_o_aceite_e_descartar_registra_o_descarte_e_a_desistencia()
    {
        using var buffer = Novo(out var banco);
        var ct = TestContext.Current.CancellationToken;
        var cliente = new MongoClient(containers.ConexaoDoMongo);
        var aceites = new RegistroDeAceites(cliente, new OpcoesDoBufferDuravel { Banco = banco });
        var avisos = new AvisosDeDesistencia(cliente, new OpcoesDoBufferDuravel { Banco = banco });
        var p1 = Item("c-1", 1);
        var p2 = Item("c-1", 2);
        var outro = Item("c-2", 3);
        foreach (var item in new[] { p1, p2, outro })
        {
            await buffer.GravarAsync(item, ct);
        }

        await buffer.ConfirmarAsync(Destino.ValidadorMqd, [p1], Agora, ct);
        await buffer.DescartarAsync(Destino.ValidadorMqd, [p2], MotivoDeDescarte.RecusadoIngestor, "campo x", Agora, ct);
        await buffer.DescartarAsync(Destino.ValidadorMqd, [outro], MotivoDeDescarte.EnvioFalhou, null, Agora, ct);

        Assert.Equal(0, await buffer.TamanhoAsync(Destino.ValidadorMqd, ct));
        Assert.Equal(1, (await aceites.ContarAsync("c-1", ct))[Destino.ValidadorMqd]);
        Assert.Equal(0, (await aceites.ContarAsync("c-1", ct))[Destino.ValidadorPcm]);
        Assert.Equal(["c-2"], await avisos.LerAsync(Agora.AddMinutes(-1), ct));
        var descartes = await cliente.GetDatabase(banco).GetCollection<BsonDocument>("descartes").Find(FilterDefinition<BsonDocument>.Empty).ToListAsync(ct);
        Assert.Equal(["envio_falhou", "recusado_ingestor"], descartes.Select(d => d["motivo"].AsString).Order(StringComparer.Ordinal).ToArray());

        await aceites.ApagarAsync("c-1", ct);
        Assert.Equal(0, (await aceites.ContarAsync("c-1", ct))[Destino.ValidadorMqd]);
    }

    [Fact]
    public async Task Vencidos_sao_os_que_passaram_do_prazo_e_os_indices_existem()
    {
        using var buffer = Novo(out var banco);
        var ct = TestContext.Current.CancellationToken;
        var item = Item("c-1", 1);
        await buffer.GravarAsync(item, ct);

        Assert.Empty(await buffer.VencidosAsync(Destino.ValidadorMqd, item.PrazoAte.AddSeconds(-1), ct));
        Assert.Empty(await buffer.ReservarLoteAsync(Destino.ValidadorMqd, Limites, TimeSpan.Zero, item.PrazoAte, ct));
        Assert.Equal(item.EventId, Assert.Single(await buffer.VencidosAsync(Destino.ValidadorMqd, item.PrazoAte, ct)).EventId);

        var nomes = await (await new MongoClient(containers.ConexaoDoMongo).GetDatabase(banco).GetCollection<BsonDocument>("buffer_de_envio").Indexes.ListAsync(ct)).ToListAsync(ct);
        Assert.Superset(new HashSet<string> { "reserva", "ordem", "prazo" }, nomes.Select(i => i["name"].AsString).ToHashSet());
    }

    [Fact]
    public async Task Acima_do_limite_rigido_o_evento_vai_para_o_descarte_como_buffer_cheio()
    {
        using var buffer = Novo(out _, o =>
        {
            o.LimiteDoBufferDuravel = 2;
            o.LimiteRigidoDoBufferDuravel = 3;
        });
        var ct = TestContext.Current.CancellationToken;
        for (var i = 0; i < 3; i++)
        {
            Assert.Null(await buffer.GravarAsync(Item(null, i), ct));
        }

        Assert.Equal(MotivoDeDescarte.BufferCheio, await buffer.GravarAsync(Item(null, 9), ct));
    }

    [Fact]
    public async Task Com_duas_instancias_o_ingestor_fora_10_minutos_e_de_volta_tudo_chega_em_ordem()
    {
        await using var a = await AmbienteDeEnvio.CriarAsync(conexaoDoMongo: containers.ConexaoDoMongo);
        var banco = a.Servicos.GetRequiredService<OpcoesDoBufferDuravel>().Banco;
        a.Mqd.Estado.Programar([new PassoDoRoteiro { Status = 503, Vezes = 1_000 }]);
        for (var pagina = 1; pagina <= 3; pagina++)
        {
            Assert.True(await a.Envio.GravarAsync(Exemplos.Resposta(correlationId: "c-volta", page: pagina), TestContext.Current.CancellationToken));
        }

        await a.ProcessarAsync(Destino.ValidadorMqd, TimeSpan.FromMinutes(10), passo: TimeSpan.FromSeconds(10));
        Assert.Empty(a.Mqd.Estado.Recebidos());
        a.Mqd.Estado.Zerar();

        await a.ProcessarAsync(Destino.ValidadorMqd, TimeSpan.FromMinutes(2), passo: TimeSpan.FromSeconds(5));

        var recebidos = a.Mqd.Estado.Recebidos();
        Assert.Equal([1, 2, 3], recebidos.Select(r => r.Page!.Value).ToArray());
        Assert.Equal(3, recebidos.Select(r => r.EventId).Distinct().Count());
        Assert.Equal(0, await a.Buffer.TamanhoAsync(Destino.ValidadorMqd, TestContext.Current.CancellationToken));
        Assert.Equal(3, (await a.Servicos.GetRequiredService<IRegistroDeAceites>().ContarAsync("c-volta", TestContext.Current.CancellationToken))[Destino.ValidadorMqd]);
        Assert.NotEmpty(banco);
    }

    [Fact]
    public async Task Mil_eventos_gravados_chegam_depois_que_a_instancia_cai_e_outra_sobe()
    {
        string banco;
        var ct = TestContext.Current.CancellationToken;
        await using (var primeira = await AmbienteDeEnvio.CriarAsync(conexaoDoMongo: containers.ConexaoDoMongo))
        {
            banco = primeira.Servicos.GetRequiredService<OpcoesDoBufferDuravel>().Banco;
            for (var i = 0; i < 1_000; i++)
            {
                await primeira.Envio.GravarAsync(Exemplos.Chamada(), ct);
            }
        }

        await using var segunda = await AmbienteDeEnvio.CriarAsync(conexaoDoMongo: containers.ConexaoDoMongo, bancoDoMongo: banco);
        await segunda.ProcessarAsync(Destino.ValidadorPcm, TimeSpan.FromSeconds(10));

        Assert.Equal(1_000, segunda.Pcm.Estado.Recebidos().Select(r => r.EventId).Distinct().Count());
        Assert.Equal(0, await segunda.Buffer.TamanhoAsync(Destino.ValidadorPcm, ct));
    }

    [Fact]
    public async Task Acima_do_limite_a_coleta_desacelera_e_o_sinal_some_abaixo()
    {
        await using var ambiente = await AmbienteDeEnvio.CriarAsync(o => o.LimiteDoBufferDuravel = 5, conexaoDoMongo: containers.ConexaoDoMongo);
        var vazao = ambiente.Servicos.GetRequiredService<IControleDeVazao>();
        var ct = TestContext.Current.CancellationToken;
        ambiente.Pcm.Estado.Programar([new PassoDoRoteiro { Status = 503 }]);
        for (var i = 0; i < 6; i++)
        {
            await ambiente.Envio.GravarAsync(Exemplos.Chamada(), ct);
        }

        await ambiente.UmaVoltaAsync(Destino.ValidadorPcm);
        Assert.True(vazao.PausarColeta());

        await ambiente.ProcessarAsync(Destino.ValidadorPcm, TimeSpan.FromSeconds(10));
        await ambiente.UmaVoltaAsync(Destino.ValidadorPcm);
        Assert.False(vazao.PausarColeta());
    }

    private BufferDuravelMongo Novo(out string banco, Action<OpcoesDoEnvio>? ajustar = null)
    {
        banco = "buffer_" + Guid.NewGuid().ToString("N")[..12];
        var opcoes = Opcoes();
        ajustar?.Invoke(opcoes);
        return new BufferDuravelMongo(new MongoClient(containers.ConexaoDoMongo), opcoes, new OpcoesDoBufferDuravel { Banco = banco, Instancia = "teste" });
    }

    private static OpcoesDoEnvio Opcoes() => new();

    private static EventoNoBuffer Item(string? correlationId, long sequencia) => new()
    {
        EventId = Guid.NewGuid(),
        Destino = Destino.ValidadorMqd,
        EventType = TiposDeEvento.RespostaCapturada,
        CorrelationId = correlationId,
        Sequencia = sequencia,
        Json = """{"x":1}"""u8.ToArray(),
        ProducedAt = Agora,
        GravadoEm = Agora.AddMilliseconds(sequencia),
        PrazoAte = Agora.AddMinutes(15),
        ProximaTentativaEm = Agora,
    };
}
