using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta;
using OpenFinance.Coletor.Coleta.Consentimentos;
using OpenFinance.Coletor.Coleta.Fluxos;
using OpenFinance.Coletor.Dominio.Consentimentos;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Infra.Consentimentos;
using OpenFinance.Coletor.Infra.Fluxos;
using OpenFinance.Coletor.Testes.Compartilhado;
using OpenFinance.Coletor.Testes.Compartilhado.Coleta;
using Fixtures = OpenFinance.Coletor.Testes.Compartilhado.Coleta.Consentimentos;

namespace OpenFinance.Coletor.Testes.Compartilhado.Coleta;

/// <summary>
/// As peças da base de consentimentos ligadas a um banco novo no MongoDB do Testcontainers, com o relógio falso e,
/// quando dada, a lista falsa.
/// </summary>
internal sealed class AmbienteDaColeta : IDisposable
{
    public AmbienteDaColeta(string conexao, Uri? lista = null, ILoggerFactory? logs = null, IPseudonimizacao? pseudonimizacao = null, string? banco = null)
    {
        Banco = new MongoClient(conexao).GetDatabase(banco ?? $"coleta-{Guid.NewGuid():N}");
        Logs = logs ?? NullLoggerFactory.Instance;
        Metricas = new MetricasDaColeta(Medidas.Fabrica);
        Opcoes = new OpcoesDosConsentimentos { Lista = { Url = lista?.ToString() ?? "http://127.0.0.1/", Tamanho = 2 } };
        Base = new BaseDeConsentimentosMongo(Banco);
        Registro = new RegistroDeConferenciasMongo(Banco);
        Travas = new TravasMongo(Banco);
        Fluxos = new RepositorioDeFluxosMongo(Banco);
        Processador = new ProcessadorDeConsentimento(
            pseudonimizacao ?? Fixtures.Pseudonimizacao(), Base, Fluxos, Configuracao, Metricas, Relogio, Logs.CreateLogger<ProcessadorDeConsentimento>());
        Aplicacao = new AplicacaoDeRecursos(Base, Fluxos, Configuracao, Relogio);
    }

    public IMongoDatabase Banco { get; }

    public ILoggerFactory Logs { get; }

    public FakeTimeProvider Relogio { get; } = new(Fixtures.Base.AddHours(1));

    public Medidas Medidas { get; } = new();

    public MetricasDaColeta Metricas { get; private set; } = null!;

    public OpcoesDosConsentimentos Opcoes { get; }

    public BaseDeConsentimentosMongo Base { get; }

    public RegistroDeConferenciasMongo Registro { get; }

    public TravasMongo Travas { get; }

    public RepositorioDeFluxosMongo Fluxos { get; }

    public ProcessadorDeConsentimento Processador { get; }

    public ConfiguracaoDeFluxosFixa Configuracao { get; } = new(ConfiguracaoDeFluxos.Padrao());

    public AplicacaoDeRecursos Aplicacao { get; }

    public ReconciliadorDaConfiguracao Reconciliador(string instancia = "instancia-a") =>
        new(Configuracao, Fluxos, Base, Travas, new IdentidadeDaInstancia(instancia), Relogio, Logs.CreateLogger<ReconciliadorDaConfiguracao>());

    public IMongoCollection<BsonDocument> Colecao(string nome) => Banco.GetCollection<BsonDocument>(nome);

    public Conferencia Conferencia(HttpClient cliente, string instancia = "instancia-a") => new(
        new ListaHttp(cliente, Opcoes),
        Base,
        Registro,
        Travas,
        Fluxos,
        Processador,
        Opcoes,
        new IdentidadeDaInstancia(instancia),
        Metricas,
        Relogio,
        Logs.CreateLogger<Conferencia>());

    public async Task<BsonDocument?> ConsentimentoAsync(string consentId) =>
        await Colecao(ColecoesDaColeta.Consentimentos).Find(Builders<BsonDocument>.Filter.Eq("_id", consentId)).FirstOrDefaultAsync();

    public async Task<BsonDocument> FluxoAsync(string id) =>
        await Colecao(ColecoesDaColeta.Fluxos).Find(Builders<BsonDocument>.Filter.Eq("_id", id)).FirstAsync();

    public void Dispose()
    {
        Banco.Client.DropDatabase(Banco.DatabaseNamespace.DatabaseName);
        Metricas.Dispose();
        Medidas.Dispose();
    }
}
