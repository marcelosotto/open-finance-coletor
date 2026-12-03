using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OpenFinance.Coletor.Captura.Envio;
using OpenFinance.Coletor.Catalogo;
using OpenFinance.Coletor.Coleta.Agendamento;
using OpenFinance.Coletor.Coleta.Execucao;
using OpenFinance.Coletor.Contrato.Eventos;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Infra.Coleta;
using StackExchange.Redis;
using Fixtures = OpenFinance.Coletor.Testes.Compartilhado.Coleta.Consentimentos;

namespace OpenFinance.Coletor.Testes.Compartilhado.Coleta;

/// <summary>O envio visto pela coleta: guarda os eventos em ordem. Pode recusar para simular o descarte.</summary>
internal sealed class EnvioFalso : IEnvioDeEventos
{
    public ConcurrentQueue<Evento> Eventos { get; } = new();

    /// <summary>Quando cada evento entrou no buffer, para conferir que a página vai antes de a seguinte ser pedida (RN45).</summary>
    public ConcurrentQueue<(Evento Evento, DateTimeOffset Em)> Momentos { get; } = new();

    public bool Recusar { get; set; }

    /// <summary>Falso: aceita e descarta, para medir a memória sem o próprio falso guardar os eventos.</summary>
    public bool Guardar { get; set; } = true;

    public IdentidadeDoProdutor Identidade { get; } = new(Exemplos.Ambiente, Exemplos.Produtor);

    public bool TentarEnfileirar(Evento evento)
    {
        Eventos.Enqueue(evento);
        return true;
    }

    public ValueTask<bool> GravarAsync(Evento evento, CancellationToken cancellationToken)
    {
        if (Recusar)
        {
            return ValueTask.FromResult(false);
        }

        if (!Guardar)
        {
            return ValueTask.FromResult(true);
        }

        Eventos.Enqueue(evento);
        Momentos.Enqueue((evento, DateTimeOffset.UtcNow));
        return ValueTask.FromResult(true);
    }
}

/// <summary>Os aceites dos ingestores: aceitam tudo na hora, salvo quando o teste segura ou desiste.</summary>
internal sealed class AceitesFalsos(EnvioFalso envio) : IAceitesDaPaginacao
{
    public bool Segurar { get; set; }

    public bool Desistir { get; set; }

    /// <summary>Quantos eventos o Validador MQD ainda não aceitou.</summary>
    public int FaltamNoMqd { get; set; }

    public ConcurrentQueue<string> Apagados { get; } = new();

    public ValueTask<(int Pcm, int Mqd)> ContarAsync(string correlationId, CancellationToken cancellationToken)
    {
        if (Segurar)
        {
            return ValueTask.FromResult((0, 0));
        }

        var eventos = envio.Eventos.ToList();
        var pcm = eventos.OfType<ChamadaCapturada>().Count(e => e.CorrelationId == correlationId);
        var mqd = eventos.OfType<RespostaCapturada>().Count(e => e.CorrelationId == correlationId)
            + eventos.OfType<PaginacaoConcluida>().Count(e => e.CorrelationId == correlationId);
        return ValueTask.FromResult((pcm, mqd - FaltamNoMqd));
    }

    public ValueTask<bool> DesistiuAsync(string correlationId, DateTimeOffset desde, CancellationToken cancellationToken) => ValueTask.FromResult(Desistir);

    public ValueTask ApagarAsync(string correlationId, CancellationToken cancellationToken)
    {
        Apagados.Enqueue(correlationId);
        return ValueTask.CompletedTask;
    }
}

/// <summary>A base de transações em memória, para os testes que não sobem o ClickHouse.</summary>
internal sealed class BaseDeTransacoesEmMemoria : IBaseDeTransacoes
{
    public bool Ligada { get; set; } = true;

    public ConcurrentQueue<PaginaColetada> Paginas { get; } = new();

    public ConcurrentQueue<ExecucaoRegistrada> Execucoes { get; } = new();

    public Task GravarAsync(PaginaColetada pagina, CancellationToken cancellationToken)
    {
        Paginas.Enqueue(pagina);
        return Task.CompletedTask;
    }

    public Task GravarExecucaoAsync(ExecucaoRegistrada execucao, CancellationToken cancellationToken)
    {
        Execucoes.Enqueue(execucao);
        return Task.CompletedTask;
    }
}

/// <summary>
/// A execução da coleta ligada ao banco falso, ao Redis e ao MongoDB do Testcontainers, com o envio e os aceites
/// falsos. A base de consentimentos tem Mariana, João e Carla autorizados.
/// </summary>
internal sealed class AmbienteDaColetaAtiva : IAsyncDisposable
{
    private readonly HttpClient _cliente = new();

    private AmbienteDaColetaAtiva(AmbienteDaColeta coleta, BancoFalso banco, IConnectionMultiplexer redis, ILoggerFactory logs)
    {
        Coleta = coleta;
        Banco = banco;
        Redis = redis;
        Aceites = new AceitesFalsos(Envio);
        Opcoes = new OpcoesDaColetaAtiva
        {
            Proxy = { Url = banco.Proxy, Token = "token-do-proxy-local" },
            ClientOrgId = Exemplos.InstituicaoA,
            ClientSSId = Exemplos.SoftwareDaInstituicaoA,
            Paginacao = { EsperaInicial = TimeSpan.FromMilliseconds(10) },
            Aceite = { Intervalo = TimeSpan.FromMilliseconds(20), Prazo = TimeSpan.FromSeconds(5) },
            Timeout = TimeSpan.FromSeconds(2),
        };
        Token = new TokenFixo("token-do-proxy-local");
        Cota = new CotaRedis(redis, Opcoes);
        Trafego = new LimiteDeTrafegoRedis(redis, Opcoes, coleta.Metricas, TimeProvider.System);
        Execucao = new ExecucaoDaColeta(
            new ClienteDoProxy(_cliente, Opcoes, TimeProvider.System),
            Token,
            Trafego,
            Cota,
            coleta.Base,
            new QcaMongo(coleta.Banco, TimeProvider.System),
            Catalogo,
            Envio,
            Aceites,
            coleta.Aplicacao,
            BaseDeTransacoes,
            Opcoes,
            coleta.Metricas,
            TimeProvider.System,
            logs.CreateLogger<ExecucaoDaColeta>(),
            coleta.Configuracao);
    }

    public static ICatalogo Catalogo { get; } = CatalogoEmbutido.Carregar();

    public AmbienteDaColeta Coleta { get; }

    public BancoFalso Banco { get; }

    public IConnectionMultiplexer Redis { get; }

    public EnvioFalso Envio { get; } = new();

    public AceitesFalsos Aceites { get; }

    public BaseDeTransacoesEmMemoria BaseDeTransacoes { get; } = new();

    public OpcoesDaColetaAtiva Opcoes { get; }

    public ITokenDoProxy Token { get; }

    public CotaRedis Cota { get; }

    public LimiteDeTrafegoRedis Trafego { get; }

    public ExecucaoDaColeta Execucao { get; }

    /// <summary>Uma transmissora própria por ambiente, para os contadores do Redis não se misturarem entre testes.</summary>
    public string Transmissora { get; private init; } = Fixtures.BancoEstavel;

    public static async Task<AmbienteDaColetaAtiva> CriarAsync(string conexaoDoMongo, string conexaoDoRedis, ILoggerFactory? logs = null)
    {
        var banco = await BancoFalso.IniciarAsync();
        var coleta = new AmbienteDaColeta(conexaoDoMongo, logs: logs);
        var redis = await ConnectionMultiplexer.ConnectAsync(conexaoDoRedis);
        var transmissora = Guid.NewGuid().ToString("D");
        var mariana = Fixtures.Mariana(expiraEm: DateTimeOffset.UtcNow.AddYears(1));
        mariana["serverOrgId"] = transmissora;
        await coleta.Processador.ProcessarItemAsync(Fixtures.Json(mariana), CancellationToken.None);
        return new AmbienteDaColetaAtiva(coleta, banco, redis, logs ?? NullLoggerFactory.Instance) { Transmissora = transmissora };
    }

    /// <summary>Desliga a versão da API para a coleta, pela configuração de fluxos (RN92).</summary>
    public void DesligarVersao(string versao) =>
        Coleta.Configuracao.Atual = Coleta.Configuracao.Atual with { VersoesDesligadas = [.. Coleta.Configuracao.Atual.VersoesDesligadas, versao] };

    /// <summary>O fluxo de transações da conta de Mariana, pego por claim, com a data coberta dada.</summary>
    public FluxoPego Transacoes(
        DateOnly? dataCoberta = null, string familia = Familias.Contas, string fluxo = "transacoes", string resourceId = "conta-mariana-1", DateTimeOffset? criadoEm = null) =>
        new($"{Transmissora}:{familia}:{resourceId}:{fluxo}", Transmissora, "urn:bancoestavel:MARIANA01", familia, resourceId, fluxo, "P1D", "teste", 1, dataCoberta, CriadoEm: criadoEm);

    public IReadOnlyList<T> Eventos<T>()
        where T : Evento => [.. Envio.Eventos.OfType<T>()];

    public async ValueTask DisposeAsync()
    {
        _cliente.Dispose();
        Coleta.Dispose();
        await Banco.DisposeAsync();
        await Redis.DisposeAsync();
    }
}
