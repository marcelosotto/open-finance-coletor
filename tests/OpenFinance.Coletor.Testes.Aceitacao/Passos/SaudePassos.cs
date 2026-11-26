using System.Globalization;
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
using Reqnroll;
using StackExchange.Redis;

namespace OpenFinance.Coletor.Testes.Aceitacao.Passos;

/// <summary>
/// <c>saude-do-coletor.feature</c> (T009, T015, T018): o sinal de vida, o painel e a foto do minuto contra o MongoDB e o
/// Redis reais, com um relógio falso. "Abrir o menu Coletor no back-office" é, do lado do Coletor, calcular a saúde que a
/// API da spec 008 devolve ao BFF.
/// </summary>
[Binding]
public sealed class SaudePassos : IAsyncDisposable
{
    private readonly FakeTimeProvider _relogio;
    private IMongoDatabase? _banco;
    private ConnectionMultiplexer? _redis;
    private string _instancia = "coletor-a";
    private EstadoDaSaude? _saude;
    private DateTimeOffset _minuto;

    public SaudePassos()
    {
        // Um minuto próprio por cenário, para as contagens no Redis compartilhado não se misturarem.
        var inicio = new DateTimeOffset(2040, 1, 1, 0, 0, 0, TimeSpan.Zero).AddMinutes(Random.Shared.Next(0, 5_000_000));
        _relogio = new FakeTimeProvider(inicio.AddSeconds(30));
    }

    private DateTimeOffset Agora => _relogio.GetUtcNow();

    public async ValueTask DisposeAsync()
    {
        if (_banco is not null)
        {
            await _banco.Client.DropDatabaseAsync(_banco.DatabaseNamespace.DatabaseName);
        }

        if (_redis is not null)
        {
            await _redis.DisposeAsync();
        }
    }

    private async Task<IMongoDatabase> BancoAsync()
    {
        if (_banco is null)
        {
            _banco = new MongoClient(await MongoDaAceitacao.ConexaoAsync()).GetDatabase($"saude-{Guid.NewGuid():N}");
            await ColecoesDaSaude.CriarIndicesAsync(_banco, CancellationToken.None);
        }

        return _banco;
    }

    private async Task<ContagensRedis> ContagensAsync()
    {
        _redis ??= await ConnectionMultiplexer.ConnectAsync(await ConteineresDaColeta.RedisAsync());
        return new ContagensRedis(_redis);
    }

    private async Task<PainelDeSaude> PainelAsync()
    {
        var banco = await BancoAsync();
        return new PainelDeSaude(new InstanciasMongo(banco), new LeituraDaSaudeMongo(banco), await ContagensAsync(), new FotosMongo(banco), new OpcoesDaSaude(), _relogio);
    }

    private async Task SinalAsync(string instancia, DateTimeOffset em) =>
        await new InstanciasMongo(await BancoAsync()).GravarSinalAsync(new SinalDeVida(instancia, "host", [Papeis.Coleta], em.AddHours(-1), em, em), CancellationToken.None);

    private async Task ContarAsync(string chave, long valor) =>
        await (await ContagensAsync()).GravarAsync(new Dictionary<ChaveDoMinuto, long> { [new ChaveDoMinuto(JanelaDaSerie.Minuto(Agora), chave)] = valor });

    private async Task TransmissoraAsync(string nome, TimeSpan? atraso, long coletas = 0, long falhas = 0)
    {
        var banco = await BancoAsync();
        var id = nome.Replace(' ', '-').ToUpperInvariant();
        await banco.GetCollection<BsonDocument>(ColecoesDaSaude.Transmissoras).InsertOneAsync(new BsonDocument { ["_id"] = id, ["nome"] = nome });
        await banco.GetCollection<BsonDocument>(ColecoesDaColeta.Fluxos).InsertOneAsync(new BsonDocument
        {
            ["_id"] = Guid.NewGuid().ToString("N"),
            ["transmissora"] = id,
            ["estado"] = EstadosDoFluxo.Ativo,
            ["consentimentoAutorizado"] = true,
            ["recursoDisponivel"] = true,
            ["proximoVencimento"] = (Agora - (atraso ?? TimeSpan.FromMinutes(-10))).UtcDateTime,
            ["expiraEm"] = BsonNull.Value,
        });
        if (coletas > 0)
        {
            await ContarAsync($"coletas|{id}", coletas);
            await ContarAsync($"falhas|{id}", falhas);
        }
    }

    private static TimeSpan Duracao(string texto)
    {
        var partes = texto.Split(' ');
        var valor = int.Parse(partes[0], CultureInfo.InvariantCulture);
        return partes[1] == "s" ? TimeSpan.FromSeconds(valor) : TimeSpan.FromMinutes(valor);
    }

    // RN80

    [Given(@"^que a instância mandou o último sinal há (.+)$")]
    public Task UltimoSinal(string tempo) => SinalAsync(_instancia, Agora - Duracao(tempo));

    [When("a instância é desligada de forma normal")]
    public async Task Desligada()
    {
        var banco = await BancoAsync();
        var identidade = new IdentidadeDaInstancia("coletor-b");
        _instancia = identidade.Nome;
        var servico = new ServicoDoSinalDeVida(new InstanciasMongo(banco), banco, identidade, [Papeis.Coleta], () => null, _relogio, NullLogger<ServicoDoSinalDeVida>.Instance);
        await servico.GravarAsync(CancellationToken.None);
        await servico.StopAsync(CancellationToken.None);
        servico.Dispose();
    }

    [Then(@"^ela deve estar (ativa|parada)$")]
    public async Task Situacao(string situacao)
    {
        var instancia = (await new InstanciasMongo(await BancoAsync()).ListarAsync(CancellationToken.None)).Single(i => i.Id == _instancia);
        Assert.Equal(situacao == "ativa", instancia.Ativa(Agora));
    }

    [Then("ela deve estar parada logo em seguida")]
    public Task ParadaLogo() => Situacao("parada");

    // RN81

    [When("Otávio abre o menu Coletor no back-office")]
    public async Task AbreOMenu()
    {
        await SinalAsync("coletor-a", Agora);
        await TransmissoraAsync("Banco Estável", null, coletas: 20, falhas: 1);
        await ContarAsync("r429|BANCO-ESTÁVEL", 2);
        await ContarAsync("descartes|ValidadorPcm|fila_cheia", 1);
        await ContarAsync("descartes|ValidadorMqd|recusado_ingestor", 2);
        await (await BancoAsync()).GetCollection<BsonDocument>(BufferDuravelMongo.ColecaoDoBuffer)
            .InsertOneAsync(new BsonDocument { ["gravadoEm"] = Agora.AddSeconds(-45).UtcDateTime });
        _saude = await (await PainelAsync()).CalcularAsync(CancellationToken.None);
    }

    [Then("deve ver, por transmissora, vencidos, o mais antigo, coletas da última hora, 429, 423, 529, taxa de erro, quarentena e bloqueados")]
    public void VePorTransmissora()
    {
        var linha = Assert.Single(_saude!.Transmissoras);
        Assert.Equal(new LinhaDaSaude("BANCO-ESTÁVEL", "Banco Estável", Cor.Verde, 0, 0, 20, 2, 0, 0, 0.05, 0, 0), linha);
    }

    [Then("deve ver o tamanho do buffer durável, a idade do evento mais antigo e os descartes por motivo e por sistema")]
    public void VeOBuffer()
    {
        Assert.Equal((1L, 45L), (_saude!.Envio.BufferTamanho, _saude.Envio.BufferIdadeMaisAntigoSegundos));
        Assert.Equal(new Dictionary<string, long> { ["fila_cheia"] = 1, ["recusado_ingestor"] = 2 }, _saude.Envio.DescartesPorMotivo);
        Assert.Equal(2, _saude.Envio.RecusasPorDestino["ValidadorMqd"]);
    }

    // RN82

    [Given(@"^nenhuma instância ativa$")]
    public Task NenhumaAtiva() => SinalAsync("coletor-a", Agora.AddMinutes(-5));

    [Given(@"^o (Banco \w+) com (\d+ h|\d+ min) de atraso$")]
    public async Task ComAtraso(string banco, string atraso)
    {
        await SinalAsync("coletor-a", Agora);
        var partes = atraso.Split(' ');
        var valor = int.Parse(partes[0], CultureInfo.InvariantCulture);
        await TransmissoraAsync(banco, partes[1] == "h" ? TimeSpan.FromHours(valor) : TimeSpan.FromMinutes(valor));
    }

    [Given("um descarte na última hora")]
    public async Task UmDescarte()
    {
        await SinalAsync("coletor-a", Agora);
        await ContarAsync("descartes|ValidadorPcm|envio_falhou", 1);
    }

    [Given(@"^taxa de erro de (\d+)% na última hora$")]
    public async Task TaxaDeErro(int percentual)
    {
        await SinalAsync("coletor-a", Agora);
        await TransmissoraAsync("Banco Instável", null, coletas: 100, falhas: percentual);
    }

    [Given("todas as transmissoras em dia e sem descartes")]
    public async Task TudoEmDia()
    {
        await SinalAsync("coletor-a", Agora);
        await TransmissoraAsync("Banco Estável", TimeSpan.FromMinutes(5), coletas: 50, falhas: 0);
    }

    [Then(@"^o semáforo deve ficar ""(verde|amarelo|vermelho)""$")]
    public async Task SemaforoFica(string cor)
    {
        _saude = await (await PainelAsync()).CalcularAsync(CancellationToken.None);
        Assert.Equal(cor, _saude.Semaforo.Texto());
    }

    [Given("que o Banco Lento tem 2 h de atraso e o Banco Instável tem 1 h 10 min")]
    public async Task DoisAtrasos()
    {
        await SinalAsync("coletor-a", Agora);
        await TransmissoraAsync("Banco Lento", TimeSpan.FromHours(2));
        await TransmissoraAsync("Banco Instável", TimeSpan.FromMinutes(70));
    }

    [Then("o motivo deve citar o Banco Lento e mais 1 transmissora")]
    public async Task MotivoCita()
    {
        _saude = await (await PainelAsync()).CalcularAsync(CancellationToken.None);
        Assert.Equal("Banco Lento com 2 h de atraso (e mais 1 transmissora)", _saude.Motivo);
    }

    // RN83

    [Given(@"^(\d+) instâncias ativas$")]
    public async Task InstanciasAtivas(int quantidade)
    {
        for (var i = 0; i < quantidade; i++)
        {
            await SinalAsync($"coletor-{i}", Agora);
        }
    }

    [When("vira o minuto")]
    public async Task ViraOMinuto()
    {
        var banco = await BancoAsync();
        _minuto = JanelaDaSerie.Minuto(Agora);
        _relogio.Advance(TimeSpan.FromSeconds(40));
        var painel = await PainelAsync();
        using var metricas = new MetricasDaColeta();
        var fotos = Enumerable.Range(0, 3).Select(i => new FotoDoMinuto(
            painel,
            new FotosMongo(banco),
            new AlertasMongo(banco),
            new IdentidadeDaInstancia($"coletor-{i}"),
            metricas,
            _relogio,
            NullLogger<FotoDoMinuto>.Instance)).ToList();
        await Task.WhenAll(fotos.Select(f => f.RodarAsync(_minuto, CancellationToken.None)));
        fotos.ForEach(f => f.Dispose());
    }

    [Then("deve existir uma só foto daquele minuto")]
    public async Task UmaSoFoto()
    {
        var lidas = await new FotosMongo(await BancoAsync()).LerAsync(_minuto, _minuto.AddMinutes(1), CancellationToken.None);
        Assert.Equal(_minuto, Assert.Single(lidas).Em);
    }
}
