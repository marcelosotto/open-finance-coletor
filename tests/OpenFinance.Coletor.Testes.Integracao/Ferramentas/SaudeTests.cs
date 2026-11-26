extern alias ferramentas;
using ferramentas::OpenFinance.Coletor.Ferramentas;
using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta.Saude;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Dominio.Saude;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Infra.Saude;
using OpenFinance.Coletor.Testes.Integracao.Infraestrutura;

namespace OpenFinance.Coletor.Testes.Integracao.Ferramentas;

/// <summary>Os comandos <c>saude</c> da ferramenta contra o MongoDB e o Redis (T014, T018, T021).</summary>
public sealed class SaudeTests(ContainersFixture containers) : IDisposable
{
    private readonly string _nome = $"saude-ferramenta-{Guid.NewGuid():N}";

    private IMongoDatabase Banco => new MongoClient(containers.ConexaoDoMongo).GetDatabase(_nome);

    public void Dispose() => Banco.Client.DropDatabase(_nome);

    private async Task<(int Codigo, string Saida)> ExecutarAsync(params string[] argumentos)
    {
        using var saida = new StringWriter();
        var codigo = await Roteador.Executar([.. argumentos, "--mongo", containers.ConexaoDoMongo, "--banco", _nome], saida);
        return (codigo, saida.ToString());
    }

    [Fact]
    public async Task Saude_mostra_o_semaforo_a_tabela_e_as_instancias()
    {
        var agora = DateTimeOffset.UtcNow;
        await new InstanciasMongo(Banco).GravarSinalAsync(new SinalDeVida("coletor-a", "host", [Papeis.Coleta], agora.AddHours(-1), agora, agora), CancellationToken.None);
        await Banco.GetCollection<BsonDocument>(ColecoesDaSaude.Transmissoras).InsertOneAsync(new BsonDocument { ["_id"] = "lento", ["nome"] = "Banco-Lento" });
        await Banco.GetCollection<BsonDocument>(ColecoesDaColeta.Fluxos).InsertOneAsync(new BsonDocument
        {
            ["_id"] = "f1",
            ["transmissora"] = "lento",
            ["estado"] = EstadosDoFluxo.Ativo,
            ["consentimentoAutorizado"] = true,
            ["recursoDisponivel"] = true,
            ["proximoVencimento"] = agora.AddHours(-2).UtcDateTime,
            ["expiraEm"] = BsonNull.Value,
        });

        var (codigo, saida) = await ExecutarAsync("saude", "--redis", containers.ConexaoDoRedis);

        Assert.Equal(0, codigo);
        Assert.Contains("SEMAFORO vermelho", saida, StringComparison.Ordinal);
        Assert.Contains("Banco-Lento vermelho 1 120 0 0 0 0 0 0 0", saida, StringComparison.Ordinal);
        Assert.Contains("INSTANCIAS ativas 1 paradas 0", saida, StringComparison.Ordinal);
        Assert.Contains("coletor-a ativa coleta ultimo_ciclo", saida, StringComparison.Ordinal);
        Assert.Contains("BUFFER tamanho 0", saida, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Saude_sem_redis_avisa_e_mostra_o_resto()
    {
        var (codigo, saida) = await ExecutarAsync("saude", "--redis", "127.0.0.1:1,connectTimeout=200");

        Assert.Equal(0, codigo);
        Assert.Contains("AVISO sem Redis", saida, StringComparison.Ordinal);
        Assert.Contains("SEMAFORO vermelho Nenhuma instância de coleta ativa", saida, StringComparison.Ordinal);
        Assert.Contains("ENVIO aceites - recusas - descartes -", saida, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Series_lista_um_minuto_por_linha_e_recusa_o_intervalo_invalido()
    {
        var minuto = new DateTimeOffset(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);
        await new FotosMongo(Banco).GravarAsync(new FotoDeSaude(minuto, [new FotoDaTransmissora("lento", 3, null, 2), new FotoDaTransmissora("estavel", 1, null, 4)], 5, 30, 0), CancellationToken.None);

        var todas = await ExecutarAsync("saude", "series", "--de", "2026-11-25T08:30:00Z", "--ate", "2026-11-25T09:30:00Z");
        var uma = await ExecutarAsync("saude", "series", "--de", "2026-11-25T08:30:00Z", "--ate", "2026-11-25T09:30:00Z", "--transmissora", "lento");
        var longa = await ExecutarAsync("saude", "series", "--de", "2026-11-24T08:00:00Z", "--ate", "2026-11-25T09:00:00Z");
        var sem = await ExecutarAsync("saude", "series");

        Assert.Equal(0, todas.Codigo);
        Assert.Contains("2026-11-25T09:00Z 4 6 5 30", todas.Saida, StringComparison.Ordinal);
        Assert.Contains("2026-11-25T09:00Z 3 2 5 30", uma.Saida, StringComparison.Ordinal);
        Assert.Contains("1 minutos", uma.Saida, StringComparison.Ordinal);
        Assert.Equal((1, true), (longa.Codigo, longa.Saida.Contains("RECUSADO", StringComparison.Ordinal)));
        Assert.Equal(1, sem.Codigo);
    }

    [Fact]
    public async Task Alertas_lista_filtrando_por_estado_e_nivel()
    {
        await ColecoesDaSaude.CriarIndicesAsync(Banco, CancellationToken.None);
        var alertas = new AlertasMongo(Banco);
        var agora = new DateTimeOffset(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);
        await alertas.AplicarAsync(
            [
                new AlertaDesejado(TiposDeAlerta.AtrasoDaColeta, "lento", NiveisDeAlerta.Amarelo, "Banco Lento com 1 h 1 min de atraso"),
                new AlertaDesejado(TiposDeAlerta.Descarte, null, NiveisDeAlerta.Vermelho, "2 descartes nos últimos 5 min"),
            ],
            agora,
            CancellationToken.None);

        var amarelos = await ExecutarAsync("saude", "alertas", "--estado", "aberto", "--nivel", "amarelo");
        var todos = await ExecutarAsync("saude", "alertas");

        Assert.Equal(0, amarelos.Codigo);
        Assert.Contains("2026-11-25T09:00Z aberto amarelo atraso_da_coleta lento Banco Lento com 1 h 1 min de atraso", amarelos.Saida, StringComparison.Ordinal);
        Assert.Contains("1 alertas", amarelos.Saida, StringComparison.Ordinal);
        Assert.Contains("descarte - 2 descartes", todos.Saida, StringComparison.Ordinal);
        Assert.Contains("2 alertas", todos.Saida, StringComparison.Ordinal);
    }
}
