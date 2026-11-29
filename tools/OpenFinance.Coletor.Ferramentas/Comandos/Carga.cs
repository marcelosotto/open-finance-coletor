using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confluent.Kafka;
using OpenFinance.Coletor.Catalogo;

namespace OpenFinance.Coletor.Ferramentas.Comandos;

/// <summary>Publica eventos de consentimento no tópico; atrás de uma interface para o teste não precisar do Kafka.</summary>
internal interface IPublicadorDeConsentimentos : IDisposable
{
    Task PublicarAsync(string consentId, JsonObject evento, CancellationToken cancellationToken);

    void Concluir();
}

/// <summary>O publicador de verdade, igual ao de <c>consentimentos publicar</c>.</summary>
internal sealed class PublicadorKafka(string servidores, string topico) : IPublicadorDeConsentimentos
{
    private readonly IProducer<string, byte[]> _produtor = new ProducerBuilder<string, byte[]>(new ProducerConfig
    {
        BootstrapServers = servidores,
        Acks = Acks.All,
        EnableIdempotence = true,
        LingerMs = 20,
    }).Build();

    public async Task PublicarAsync(string consentId, JsonObject evento, CancellationToken cancellationToken) =>
        await _produtor.ProduceAsync(topico, new Message<string, byte[]> { Key = consentId, Value = Encoding.UTF8.GetBytes(evento.ToJsonString()) }, cancellationToken)
            .ConfigureAwait(false);

    public void Concluir() => _produtor.Flush(TimeSpan.FromSeconds(30));

    public void Dispose() => _produtor.Dispose();
}

/// <summary>Opções de <c>carga preparar</c> (contracts/ferramenta-de-carga.md).</summary>
internal sealed record OpcoesDaPreparacao
{
    public Uri Simulador { get; init; } = new("http://simulator:8081");

    public int Total { get; init; } = 1_000_000;

    public long Semente { get; init; } = 42;

    public int Consentimentos { get; init; } = 20_000;

    public string Perfil { get; init; } = "cliente-comum";

    public string Saida { get; init; } = "/carga/saida";

    public int Paralelo { get; init; } = 16;
}

/// <summary>Um consentimento das listas da carga: só o <c>consentId</c> e o banco, nada do cliente.</summary>
internal sealed record ConsentimentoDaCarga(string ConsentId, string Banco);

/// <summary>
/// <c>carga preparar</c>, <c>carga saude</c> e <c>carga relatorio</c> (spec 010): o roteiro de carga de ponta a ponta com
/// o Simulator, só pelas APIs de administração dele.
/// </summary>
internal static class Carga
{
    /// <summary>Os bancos fictícios de carga (research R3).</summary>
    internal static readonly string[] BancosDeCarga = ["Banco Carga Norte", "Banco Carga Sul"];

    private static readonly string[] ProdutosDosBancos = ["contas"];

    private const string Autorizado = "AUTHORISED";
    private const int PaginaDoMundo = 1000;

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static async Task<int> Preparar(Opcoes opcoes, TextWriter saida)
    {
        var preparacao = new OpcoesDaPreparacao
        {
            Simulador = new Uri(opcoes.Valor("simulador", "http://simulator:8081")),
            Total = int.Parse(opcoes.Valor("total", "1000000"), CultureInfo.InvariantCulture),
            Semente = long.Parse(opcoes.Valor("semente", "42"), CultureInfo.InvariantCulture),
            Consentimentos = int.Parse(opcoes.Valor("consentimentos", "20000"), CultureInfo.InvariantCulture),
            Perfil = opcoes.Valor("perfil", "cliente-comum"),
            Saida = opcoes.Valor("saida", "/carga/saida"),
        };
        using var cliente = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        using var publicador = new PublicadorKafka(opcoes.Valor("servidores", "redpanda:9092"), opcoes.Valor("topico", "consentimentos"));
        return await PrepararAsync(preparacao, cliente, publicador, saida, CancellationToken.None).ConfigureAwait(false);
    }

    public static async Task<int> PrepararAsync(
        OpcoesDaPreparacao preparacao, HttpClient cliente, IPublicadorDeConsentimentos publicador, TextWriter saida, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(preparacao);
        ArgumentNullException.ThrowIfNull(cliente);
        ArgumentNullException.ThrowIfNull(publicador);
        ArgumentNullException.ThrowIfNull(saida);
        var simulador = new Uri(preparacao.Simulador.AbsoluteUri.TrimEnd('/') + "/");
        try
        {
            var bancos = await GarantirBancosAsync(cliente, simulador, saida, cancellationToken).ConfigureAwait(false);
            await DefinirMundoAsync(cliente, simulador, preparacao, bancos, cancellationToken).ConfigureAwait(false);
            await saida.WriteLineAsync($"mundo virtual: {preparacao.Total} clientes, semente {preparacao.Semente}").ConfigureAwait(false);
            var ids = await LerConsentIdsAsync(cliente, simulador, preparacao.Consentimentos, cancellationToken).ConfigureAwait(false);
            var (objetos, ausentes) = await LerObjetosAsync(cliente, simulador, ids, preparacao.Paralelo, cancellationToken).ConfigureAwait(false);
            var autorizados = objetos.Where(o => o["estado"]?.GetValue<string>() == Autorizado).ToList();
            if (autorizados.Count == 0)
            {
                await saida.WriteLineAsync("FALHA nenhum consentimento autorizado no mundo virtual.").ConfigureAwait(false);
                return 1;
            }

            var gateway = autorizados.Where((_, i) => i % 2 == 0).ToList();
            var direto = autorizados.Where((_, i) => i % 2 == 1).ToList();
            var publicados = await PublicarAsync(publicador, gateway, saida, cancellationToken).ConfigureAwait(false);
            if (publicados < gateway.Count)
            {
                return 1;
            }

            Directory.CreateDirectory(preparacao.Saida);
            await Gravar(Path.Combine(preparacao.Saida, "consentimentos-gateway.json"), gateway.Select(Item).ToList(), cancellationToken).ConfigureAwait(false);
            await Gravar(Path.Combine(preparacao.Saida, "consentimentos-direto.json"), direto.Select(Item).ToList(), cancellationToken).ConfigureAwait(false);
            var mundo = new JsonObject
            {
                ["geradoEm"] = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                ["total"] = preparacao.Total,
                ["semente"] = preparacao.Semente,
                ["bancos"] = new JsonArray([.. bancos.Select(b => (JsonNode)new JsonObject { ["endereco"] = b.Endereco, ["organisationId"] = b.OrganisationId })]),
                ["lidos"] = ids.Count,
                ["ausentes"] = ausentes,
                ["autorizados"] = autorizados.Count,
                ["gateway"] = gateway.Count,
                ["direto"] = direto.Count,
                ["publicados"] = publicados,
            };
            await File.WriteAllTextAsync(Path.Combine(preparacao.Saida, "mundo.json"), mundo.ToJsonString(Json), cancellationToken).ConfigureAwait(false);
            await saida.WriteLineAsync(
                $"lidos {ids.Count}, ausentes {ausentes}, autorizados {autorizados.Count}: gateway {gateway.Count} (publicados {publicados}), direto {direto.Count}")
                .ConfigureAwait(false);
            return 0;
        }
        catch (Exception erro) when (erro is HttpRequestException or TaskCanceledException or FalhaDaCarga)
        {
            await saida.WriteLineAsync($"FALHA {erro.Message}").ConfigureAwait(false);
            return 1;
        }
    }

    private static ConsentimentoDaCarga Item(JsonObject objeto) =>
        new(objeto["consentId"]!.GetValue<string>(), objeto["banco"]?.GetValue<string>() ?? string.Empty);

    private static async Task Gravar(string caminho, IReadOnlyList<ConsentimentoDaCarga> lista, CancellationToken cancellationToken) =>
        await File.WriteAllTextAsync(caminho, JsonSerializer.Serialize(lista, Json), cancellationToken).ConfigureAwait(false);

    internal sealed record BancoDeCarga(string Endereco, string OrganisationId);

    /// <summary>Cria os bancos de carga que faltam e ajusta latência, erro, TPM e capacidade em todos (research R3).</summary>
    private static async Task<List<BancoDeCarga>> GarantirBancosAsync(HttpClient cliente, Uri simulador, TextWriter saida, CancellationToken cancellationToken)
    {
        var existentes = await LerJson(cliente, new Uri(simulador, "admin/instituicoes"), cancellationToken).ConfigureAwait(false) as JsonArray ?? [];
        var bancos = new List<BancoDeCarga>();
        foreach (var nome in BancosDeCarga)
        {
            var endereco = existentes.OfType<JsonObject>().FirstOrDefault(b => b["nome"]?.GetValue<string>() == nome)?["endereco"]?.GetValue<string>();
            if (endereco is null)
            {
                using var criado = await cliente.PostAsJsonAsync(
                    new Uri(simulador, "admin/instituicoes"),
                    new { nome, perfil = "estavel", publico = "ambos", produtos = ProdutosDosBancos },
                    cancellationToken).ConfigureAwait(false);
                await Exigir(criado, $"criar {nome}", cancellationToken).ConfigureAwait(false);
                endereco = (await criado.Content.ReadFromJsonAsync<JsonObject>(cancellationToken).ConfigureAwait(false))?["endereco"]?.GetValue<string>()
                    ?? throw new FalhaDaCarga($"o Simulator criou {nome} sem devolver o endereço.");
                await saida.WriteLineAsync($"banco criado: {nome} ({endereco})").ConfigureAwait(false);
            }

            using var pedido = new HttpRequestMessage(HttpMethod.Patch, new Uri(simulador, $"admin/instituicoes/{endereco}")) { Content = JsonContent.Create(AjusteDoBanco()) };
            using var ajustado = await cliente.SendAsync(pedido, cancellationToken).ConfigureAwait(false);
            await Exigir(ajustado, $"ajustar {nome}", cancellationToken).ConfigureAwait(false);
            var organisationId = (await ajustado.Content.ReadFromJsonAsync<JsonObject>(cancellationToken).ConfigureAwait(false))?["organisationId"]?.GetValue<string>() ?? string.Empty;
            bancos.Add(new BancoDeCarga(endereco, organisationId));
        }

        return bancos;
    }

    /// <summary>
    /// Latência baixa e estável, nenhum erro sorteado, TPM e capacidade altos, e o limite operacional mensal ligado
    /// como o oficial (research R3).
    /// </summary>
    internal static JsonObject AjusteDoBanco()
    {
        JsonObject Latencia() => new() { ["tipicoMs"] = 20, ["variacaoMs"] = 10, ["caudaLentaPct"] = 0 };
        return new JsonObject
        {
            ["comportamento"] = new JsonObject
            {
                ["latenciaPorClasse"] = new JsonObject { ["alta"] = Latencia(), ["media-alta"] = Latencia(), ["media"] = Latencia(), ["baixa"] = Latencia() },
                ["taxaDeErroPct"] = 0,
                ["pesosPorStatus"] = new JsonObject { ["500"] = 1 },
                ["recursoIndisponivelPct"] = 0,
            },
            ["limites"] = new JsonObject
            {
                ["tpm"] = new JsonObject { ["alta"] = 1_000_000, ["mediaAlta"] = 1_000_000, ["media"] = 1_000_000, ["baixa"] = 1_000_000 },
                ["capacidadeTps"] = 100_000,
                ["limiteOperacionalLigado"] = true,
            },
        };
    }

    private static async Task DefinirMundoAsync(HttpClient cliente, Uri simulador, OpcoesDaPreparacao preparacao, List<BancoDeCarga> bancos, CancellationToken cancellationToken)
    {
        var parte = Math.Round(100m / bancos.Count, 2);
        var pedido = new JsonObject
        {
            ["total"] = preparacao.Total,
            ["semente"] = preparacao.Semente,
            ["distribuicao"] = new JsonObject
            {
                ["bancos"] = new JsonObject(bancos.Select((b, i) => KeyValuePair.Create(b.Endereco, (JsonNode?)(i == 0 ? 100m - (parte * (bancos.Count - 1)) : parte)))),
                ["perfis"] = new JsonObject { [preparacao.Perfil] = 100 },
            },
            ["confirmar"] = true,
        };
        using var resposta = await cliente.PutAsJsonAsync(new Uri(simulador, "admin/massa/mundo-virtual"), pedido, cancellationToken).ConfigureAwait(false);
        await Exigir(resposta, "definir o mundo virtual", cancellationToken).ConfigureAwait(false);
    }

    private static async Task<List<string>> LerConsentIdsAsync(HttpClient cliente, Uri simulador, int quantos, CancellationToken cancellationToken)
    {
        var ids = new List<string>(quantos);
        for (long inicio = 0; ids.Count < quantos; inicio += PaginaDoMundo)
        {
            var pagina = await LerJson(cliente, new Uri(simulador, string.Create(CultureInfo.InvariantCulture, $"admin/massa/mundo-virtual/itens?inicio={inicio}&quantidade={PaginaDoMundo}")), cancellationToken)
                .ConfigureAwait(false) as JsonArray;
            if (pagina is not { Count: > 0 })
            {
                break;
            }

            foreach (var consentimento in pagina.OfType<JsonObject>().SelectMany(i => i["consentimentos"] as JsonArray ?? []).OfType<JsonObject>())
            {
                if (ids.Count < quantos && consentimento["consentId"]?.GetValue<string>() is { } id)
                {
                    ids.Add(id);
                }
            }
        }

        return ids;
    }

    private static async Task<(List<JsonObject> Objetos, int Ausentes)> LerObjetosAsync(
        HttpClient cliente, Uri simulador, List<string> ids, int paralelo, CancellationToken cancellationToken)
    {
        var objetos = new JsonObject?[ids.Count];
        await Parallel.ForAsync(0, ids.Count, new ParallelOptions { MaxDegreeOfParallelism = paralelo, CancellationToken = cancellationToken }, async (i, ct) =>
        {
            using var resposta = await cliente.GetAsync(new Uri(simulador, $"admin/proxy/consentimentos/{Uri.EscapeDataString(ids[i])}"), ct).ConfigureAwait(false);
            if (resposta.StatusCode == HttpStatusCode.NotFound)
            {
                return;
            }

            await Exigir(resposta, $"ler o consentimento {ids[i]}", ct).ConfigureAwait(false);
            objetos[i] = await resposta.Content.ReadFromJsonAsync<JsonObject>(ct).ConfigureAwait(false);
        }).ConfigureAwait(false);
        var lidos = objetos.OfType<JsonObject>().ToList();
        return (lidos, ids.Count - lidos.Count);
    }

    private static async Task<int> PublicarAsync(IPublicadorDeConsentimentos publicador, List<JsonObject> objetos, TextWriter saida, CancellationToken cancellationToken)
    {
        var publicados = 0;
        try
        {
            foreach (var objeto in objetos)
            {
                await publicador.PublicarAsync(objeto["consentId"]!.GetValue<string>(), Evento(objeto), cancellationToken).ConfigureAwait(false);
                publicados++;
            }

            publicador.Concluir();
        }
        catch (KafkaException erro)
        {
            await saida.WriteLineAsync($"FALHA publicados {publicados} de {objetos.Count}: {erro.Error.Reason}").ConfigureAwait(false);
        }

        return publicados;
    }

    /// <summary>O evento <c>consentimento.criado</c> do contrato de consentimentos, com o objeto como o Simulator devolve.</summary>
    internal static JsonObject Evento(JsonObject objeto) => new()
    {
        ["tipo"] = "consentimento.criado",
        ["eventoId"] = Guid.NewGuid().ToString("D"),
        ["ocorridoEm"] = (objeto["atualizadoEm"]?.GetValue<string>() ?? DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture)),
        ["consentimento"] = objeto.DeepClone(),
    };

    public static async Task<int> Saude(Opcoes opcoes, TextWriter saida)
    {
        if (opcoes.Valor("saida") is not { } arquivo)
        {
            await saida.WriteLineAsync("FALHA falta --saida.").ConfigureAwait(false);
            return 1;
        }

        using var cliente = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        return await SaudeAsync(new Uri(opcoes.Valor("operacao", "http://coletor:8080")), opcoes.Valor("token", "token-de-servico-local"), arquivo, cliente, saida, CancellationToken.None)
            .ConfigureAwait(false);
    }

    public static async Task<int> SaudeAsync(Uri operacao, string token, string arquivo, HttpClient cliente, TextWriter saida, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operacao);
        ArgumentNullException.ThrowIfNull(cliente);
        ArgumentNullException.ThrowIfNull(saida);
        string corpo;
        int codigo;
        try
        {
            using var pedido = new HttpRequestMessage(HttpMethod.Get, new Uri(operacao, "/api/v1/saude"));
            pedido.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            pedido.Headers.Add("X-Perfil", "engenharia");
            using var resposta = await cliente.SendAsync(pedido, cancellationToken).ConfigureAwait(false);
            corpo = await resposta.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            (corpo, codigo) = resposta.IsSuccessStatusCode ? (corpo, 0) : (new JsonObject { ["erro"] = $"a saúde respondeu {(int)resposta.StatusCode}" }.ToJsonString(), 1);
        }
        catch (Exception erro) when (erro is HttpRequestException or TaskCanceledException)
        {
            (corpo, codigo) = (new JsonObject { ["erro"] = erro.Message }.ToJsonString(), 1);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(arquivo))!);
        await File.WriteAllTextAsync(arquivo, corpo, cancellationToken).ConfigureAwait(false);
        await saida.WriteLineAsync(codigo == 0 ? $"saúde gravada em {arquivo}" : $"FALHA saúde sem leitura, gravada em {arquivo}").ConfigureAwait(false);
        return codigo;
    }

    public static async Task<int> Relatorio(Opcoes opcoes, TextWriter saida)
    {
        var pasta = opcoes.Valor("pasta", "/carga/saida");
        var esperar = TimeSpan.Parse(opcoes.Valor("esperar", "00:00:30"), CultureInfo.InvariantCulture);
        if (esperar > TimeSpan.Zero)
        {
            await saida.WriteLineAsync($"esperando {esperar} para a captura e o envio terminarem").ConfigureAwait(false);
            await Task.Delay(esperar).ConfigureAwait(false);
        }

        using var cliente = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        var contagem = await LerContagemAsync(cliente, new Uri(opcoes.Valor("ingestor-pcm", "http://ingestor-pcm:8080")), CancellationToken.None).ConfigureAwait(false);
        var dados = new DadosDoRelatorio(
            LerArquivo(pasta, "mundo.json"),
            LerArquivo(pasta, "resumo-k6.json"),
            LerArquivo(pasta, "saude-antes.json"),
            LerArquivo(pasta, "saude-depois.json"),
            contagem);
        var metas = RelatorioDeCarga.Avaliar(dados, CatalogoEmbutido.Carregar());
        var markdown = RelatorioDeCarga.Markdown(dados, metas, DateTimeOffset.UtcNow);
        var arquivo = opcoes.Valor("saida", Path.Combine(pasta, "relatorio.md"));
        await File.WriteAllTextAsync(arquivo, markdown).ConfigureAwait(false);
        await saida.WriteLineAsync(RelatorioDeCarga.TabelaDeMetas(metas)).ConfigureAwait(false);
        await saida.WriteLineAsync($"relatório gravado em {arquivo}").ConfigureAwait(false);
        return metas.All(m => m.Resultado == ResultadoDaMeta.Passou) ? 0 : 1;
    }

    internal static async Task<JsonArray?> LerContagemAsync(HttpClient cliente, Uri ingestor, CancellationToken cancellationToken)
    {
        try
        {
            return await LerJson(cliente, new Uri(ingestor, "/_falso/contagem"), cancellationToken).ConfigureAwait(false) as JsonArray;
        }
        catch (Exception erro) when (erro is HttpRequestException or TaskCanceledException or FalhaDaCarga)
        {
            return null;
        }
    }

    private static JsonObject? LerArquivo(string pasta, string nome)
    {
        var caminho = Path.Combine(pasta, nome);
        if (!File.Exists(caminho))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(File.ReadAllText(caminho)) is JsonObject objeto && objeto["erro"] is null ? objeto : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static async Task<JsonNode?> LerJson(HttpClient cliente, Uri endereco, CancellationToken cancellationToken)
    {
        using var resposta = await cliente.GetAsync(endereco, cancellationToken).ConfigureAwait(false);
        await Exigir(resposta, $"ler {endereco.AbsolutePath}", cancellationToken).ConfigureAwait(false);
        return JsonNode.Parse(await resposta.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
    }

    private static async Task Exigir(HttpResponseMessage resposta, string acao, CancellationToken cancellationToken)
    {
        if (!resposta.IsSuccessStatusCode)
        {
            var corpo = await resposta.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            throw new FalhaDaCarga($"o Simulator recusou {acao}: {(int)resposta.StatusCode} {corpo}");
        }
    }
}

/// <summary>Uma recusa do Simulator ou do ambiente que para a preparação.</summary>
internal sealed class FalhaDaCarga(string mensagem) : Exception(mensagem);
