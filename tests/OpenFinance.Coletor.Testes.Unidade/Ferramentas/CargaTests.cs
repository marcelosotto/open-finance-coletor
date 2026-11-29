using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenFinance.Coletor.Catalogo;
using OpenFinance.Coletor.Ferramentas.Comandos;

namespace OpenFinance.Coletor.Testes.Unidade.Ferramentas;

/// <summary>Spec 010: a preparação do mundo de carga, a leitura da saúde e as metas do relatório.</summary>
public sealed class CargaTests : IDisposable
{
    private const string Norte = "aaaaaaaa-0000-4000-8000-000000000001";
    private const string Sul = "aaaaaaaa-0000-4000-8000-000000000002";
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "carga-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_pasta))
        {
            Directory.Delete(_pasta, recursive: true);
        }
    }

    [Fact]
    public async Task Preparar_cria_o_banco_que_falta_define_o_mundo_divide_as_listas_e_publica_so_o_gateway()
    {
        var simulador = new SimuladorFalso(existentes: ["Banco Carga Norte"]);
        using var cliente = new HttpClient(simulador);
        using var publicador = new PublicadorFalso();
        var saida = new StringWriter();

        var codigo = await Carga.PrepararAsync(Opcoes(consentimentos: 7), cliente, publicador, saida, TestContext.Current.CancellationToken);

        Assert.Equal(0, codigo);
        Assert.Equal(["Banco Carga Sul"], simulador.Criados);
        Assert.Equal(["banco-carga-norte", "banco-carga-sul"], simulador.Ajustados);
        var mundo = simulador.Mundo!;
        Assert.Equal(1000, mundo["total"]!.GetValue<int>());
        Assert.Equal(42, mundo["semente"]!.GetValue<long>());
        Assert.True(mundo["confirmar"]!.GetValue<bool>());
        Assert.Equal(100m, mundo["distribuicao"]!["bancos"]!.AsObject().Sum(p => p.Value!.GetValue<decimal>()));
        Assert.Equal(100, mundo["distribuicao"]!["perfis"]!["cliente-comum"]!.GetValue<int>());

        // 7 lidos: c-5 sumiu (404) e c-3 está rejeitado; sobram 5 autorizados, pares no gateway e ímpares no direto.
        var gateway = Lista("consentimentos-gateway.json");
        var direto = Lista("consentimentos-direto.json");
        Assert.Equal(["v-c0", "v-c2", "v-c6"], gateway);
        Assert.Equal(["v-c1", "v-c4"], direto);
        Assert.Equal(gateway, publicador.Publicados.Select(p => p.ConsentId));
        Assert.True(publicador.Concluido);
        var evento = publicador.Publicados[0].Evento;
        Assert.Equal("consentimento.criado", evento["tipo"]!.GetValue<string>());
        Assert.True(Guid.TryParse(evento["eventoId"]!.GetValue<string>(), out _));
        Assert.Equal("v-c0", evento["consentimento"]!["consentId"]!.GetValue<string>());
        Assert.Equal("AUTHORISED", evento["consentimento"]!["estado"]!.GetValue<string>());

        var resumo = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(_pasta, "mundo.json"), TestContext.Current.CancellationToken))!;
        Assert.Equal(7, resumo["lidos"]!.GetValue<int>());
        Assert.Equal(1, resumo["ausentes"]!.GetValue<int>());
        Assert.Equal(5, resumo["autorizados"]!.GetValue<int>());
        Assert.Equal(3, resumo["publicados"]!.GetValue<int>());
        Assert.Equal(Norte, resumo["bancos"]![0]!["organisationId"]!.GetValue<string>());
        Assert.Contains("autorizados 5", saida.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("documento", await File.ReadAllTextAsync(Path.Combine(_pasta, "consentimentos-gateway.json"), TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_mesma_entrada_da_as_mesmas_listas()
    {
        using var publicador = new PublicadorFalso();
        using (var cliente = new HttpClient(new SimuladorFalso()))
        {
            await Carga.PrepararAsync(Opcoes(consentimentos: 2500), cliente, publicador, TextWriter.Null, TestContext.Current.CancellationToken);
        }

        var primeira = await File.ReadAllTextAsync(Path.Combine(_pasta, "consentimentos-gateway.json"), TestContext.Current.CancellationToken);
        using (var cliente = new HttpClient(new SimuladorFalso()))
        {
            await Carga.PrepararAsync(Opcoes(consentimentos: 2500), cliente, publicador, TextWriter.Null, TestContext.Current.CancellationToken);
        }

        Assert.Equal(primeira, await File.ReadAllTextAsync(Path.Combine(_pasta, "consentimentos-gateway.json"), TestContext.Current.CancellationToken));
        Assert.True(Lista("consentimentos-gateway.json").Count > 1000);
    }

    [Fact]
    public async Task Simulator_que_recusa_o_mundo_para_sem_gravar_as_listas()
    {
        using var cliente = new HttpClient(new SimuladorFalso { RecusarMundo = true });
        using var publicador = new PublicadorFalso();
        var saida = new StringWriter();

        var codigo = await Carga.PrepararAsync(Opcoes(), cliente, publicador, saida, TestContext.Current.CancellationToken);

        Assert.Equal(1, codigo);
        Assert.Contains("FALHA", saida.ToString(), StringComparison.Ordinal);
        Assert.Contains("banco desconhecido", saida.ToString(), StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(_pasta, "consentimentos-gateway.json")));
        Assert.Empty(publicador.Publicados);
    }

    [Fact]
    public async Task Simulator_fora_do_ar_para_com_mensagem()
    {
        using var cliente = new HttpClient(new FalhaDeRede());
        using var publicador = new PublicadorFalso();
        var saida = new StringWriter();

        Assert.Equal(1, await Carga.PrepararAsync(Opcoes(), cliente, publicador, saida, TestContext.Current.CancellationToken));
        Assert.StartsWith("FALHA", saida.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Mundo_sem_autorizados_para()
    {
        using var cliente = new HttpClient(new SimuladorFalso { TodosRejeitados = true });
        using var publicador = new PublicadorFalso();
        var saida = new StringWriter();

        Assert.Equal(1, await Carga.PrepararAsync(Opcoes(consentimentos: 3), cliente, publicador, saida, TestContext.Current.CancellationToken));
        Assert.Contains("nenhum consentimento autorizado", saida.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Publicacao_que_falha_no_meio_diz_quantos_foram()
    {
        using var cliente = new HttpClient(new SimuladorFalso());
        using var publicador = new PublicadorFalso { FalharDepoisDe = 1 };
        var saida = new StringWriter();

        Assert.Equal(1, await Carga.PrepararAsync(Opcoes(consentimentos: 7), cliente, publicador, saida, TestContext.Current.CancellationToken));
        Assert.Contains("publicados 1 de 3", saida.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void O_ajuste_dos_bancos_baixa_a_latencia_e_sobe_tpm_e_capacidade_com_o_limite_ligado()
    {
        var ajuste = Carga.AjusteDoBanco();

        Assert.Equal(20, ajuste["comportamento"]!["latenciaPorClasse"]!["alta"]!["tipicoMs"]!.GetValue<int>());
        Assert.Equal(0, ajuste["comportamento"]!["taxaDeErroPct"]!.GetValue<int>());
        Assert.Equal(1_000_000, ajuste["limites"]!["tpm"]!["alta"]!.GetValue<int>());
        Assert.Equal(100_000, ajuste["limites"]!["capacidadeTps"]!.GetValue<int>());
        Assert.True(ajuste["limites"]!["limiteOperacionalLigado"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Saude_grava_o_corpo_com_o_token_e_o_perfil()
    {
        var arquivo = Path.Combine(_pasta, "saude.json");
        var operacao = new Responde(HttpStatusCode.OK, """{"semaforo":"verde"}""");
        using var cliente = new HttpClient(operacao);

        var codigo = await Carga.SaudeAsync(new Uri("http://coletor:8080"), "t1", arquivo, cliente, TextWriter.Null, TestContext.Current.CancellationToken);

        Assert.Equal(0, codigo);
        Assert.Equal("""{"semaforo":"verde"}""", await File.ReadAllTextAsync(arquivo, TestContext.Current.CancellationToken));
        Assert.Equal("/api/v1/saude", operacao.Ultimo!.RequestUri!.AbsolutePath);
        Assert.Equal("Bearer t1", operacao.Ultimo.Headers.Authorization!.ToString());
        Assert.Equal("engenharia", operacao.Ultimo.Headers.GetValues("X-Perfil").Single());
    }

    [Fact]
    public async Task Saude_que_recusa_ou_cai_grava_o_erro_e_sai_com_1()
    {
        var arquivo = Path.Combine(_pasta, "saude.json");
        using (var cliente = new HttpClient(new Responde(HttpStatusCode.Unauthorized, "{}")))
        {
            Assert.Equal(1, await Carga.SaudeAsync(new Uri("http://coletor:8080"), "t", arquivo, cliente, TextWriter.Null, TestContext.Current.CancellationToken));
        }

        Assert.Contains("401", await File.ReadAllTextAsync(arquivo, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        using (var cliente = new HttpClient(new FalhaDeRede()))
        {
            Assert.Equal(1, await Carga.SaudeAsync(new Uri("http://coletor:8080"), "t", arquivo, cliente, TextWriter.Null, TestContext.Current.CancellationToken));
        }

        Assert.Contains("erro", await File.ReadAllTextAsync(arquivo, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Contagem_do_ingestor_fora_do_ar_vira_nula()
    {
        using var cliente = new HttpClient(new FalhaDeRede());
        Assert.Null(await Carga.LerContagemAsync(cliente, new Uri("http://ingestor:8080"), TestContext.Current.CancellationToken));
        using var outro = new HttpClient(new Responde(HttpStatusCode.OK, """[{"source":"coleta"}]"""));
        Assert.Single((await Carga.LerContagemAsync(outro, new Uri("http://ingestor:8080"), TestContext.Current.CancellationToken))!);
    }

    [Fact]
    public void Metas_que_passam()
    {
        var metas = RelatorioDeCarga.Avaliar(Dados(), Catalogo);

        Assert.All(metas, m => Assert.Equal(ResultadoDaMeta.Passou, m.Resultado));
        Assert.Equal(8, metas.Count);
        var p99 = metas.Single(m => m.Nome == "p99 acrescentado");
        Assert.Equal("6 ms", p99.Valor);
        Assert.Equal("≤ 10 ms", p99.Limite);
    }

    [Fact]
    public void Vazao_abaixo_de_95_por_cento_nao_passa_e_mostra_o_que_nao_saiu()
    {
        var meta = Avaliar(Dados(gatewayChamadas: 120_000, naoSaiu: 30_000), "Vazão pelo gateway");

        Assert.Equal(ResultadoDaMeta.NaoPassou, meta.Resultado);
        Assert.Contains("não saíram", meta.Detalhe, StringComparison.Ordinal);
    }

    [Fact]
    public void P99_acima_de_10_ms_e_erro_acrescentado_nao_passam()
    {
        var dados = Dados(p99Gateway: 60, errosGateway: 3000);

        Assert.Equal(ResultadoDaMeta.NaoPassou, Avaliar(dados, "p99 acrescentado").Resultado);
        Assert.Equal(ResultadoDaMeta.NaoPassou, Avaliar(dados, "Erro acrescentado").Resultado);
    }

    [Fact]
    public void Minuto_da_coleta_acima_do_teto_cita_transmissora_endpoint_e_minuto()
    {
        // Lista de contas tem TPM 1.000 na tabela oficial: 90% = 900 por minuto.
        var meta = Avaliar(Dados(eventosNoPico: 950), "TPM respeitado pela coleta");

        Assert.Equal(ResultadoDaMeta.NaoPassou, meta.Resultado);
        Assert.Contains(Norte, meta.Detalhe, StringComparison.Ordinal);
        Assert.Contains("/open-banking/accounts/v2/accounts", meta.Detalhe, StringComparison.Ordinal);
        Assert.Contains("2026-11-28T10:01:00", meta.Detalhe, StringComparison.Ordinal);
    }

    [Fact]
    public void O_teto_vem_do_catalogo()
    {
        Assert.Equal(900, RelatorioDeCarga.TetoDoTpm("/open-banking/accounts/v2/accounts", Catalogo));
        Assert.Null(RelatorioDeCarga.TetoDoTpm("/nao/existe", Catalogo));
        Assert.Null(RelatorioDeCarga.TetoDoTpm(string.Empty, Catalogo));
    }

    [Fact]
    public void Resposta_423_transmissora_vermelha_e_buffer_velho_nao_passam()
    {
        var dados = Dados(respostas423: 3, corSul: "vermelho", idadeDoBuffer: 90);

        var cota = Avaliar(dados, "Cota respeitada pela coleta");
        Assert.Equal(ResultadoDaMeta.NaoPassou, cota.Resultado);
        Assert.Contains("Banco Carga Norte: 3", cota.Detalhe, StringComparison.Ordinal);
        Assert.Contains("vermelho", Avaliar(dados, "Coleta acompanha").Detalhe, StringComparison.Ordinal);
        Assert.Equal(ResultadoDaMeta.NaoPassou, Avaliar(dados, "Envio em dia").Resultado);
    }

    [Fact]
    public void Transmissora_sem_coleta_ou_fora_da_saude_nao_passa()
    {
        var dados = Dados(coletasSul: 0);
        Assert.Contains("nenhuma coleta", Avaliar(dados, "Coleta acompanha").Detalhe, StringComparison.Ordinal);

        var semSul = Dados();
        semSul.SaudeDepois!["transmissoras"]!.AsArray().RemoveAt(1);
        Assert.Contains("fora da saúde", Avaliar(semSul, "Coleta acompanha").Detalhe, StringComparison.Ordinal);
    }

    [Fact]
    public void Perda_visivel_compara_as_chamadas_com_o_que_a_saude_viu()
    {
        Assert.Equal(ResultadoDaMeta.NaoPassou, Avaliar(Dados(capturadasDepois: 100_000), "Perda visível").Resultado);
    }

    [Fact]
    public void Sem_arquivos_tudo_fica_sem_leitura()
    {
        var metas = RelatorioDeCarga.Avaliar(new DadosDoRelatorio(null, null, null, null, null), Catalogo);

        Assert.All(metas, m => Assert.Equal(ResultadoDaMeta.SemLeitura, m.Resultado));
        Assert.Contains("sem leitura", RelatorioDeCarga.TabelaDeMetas(metas), StringComparison.Ordinal);
    }

    [Fact]
    public void Coleta_sem_chamada_medivel_fica_sem_leitura_e_sem_mundo_usa_todas_as_transmissoras()
    {
        var dados = Dados() with { Contagem = [], Mundo = null };

        Assert.Equal(ResultadoDaMeta.SemLeitura, Avaliar(dados, "TPM respeitado pela coleta").Resultado);
        Assert.Equal(ResultadoDaMeta.Passou, Avaliar(dados, "Coleta acompanha").Resultado);
    }

    [Fact]
    public void O_markdown_traz_contexto_metas_percentis_e_saude()
    {
        var dados = Dados();
        var texto = RelatorioDeCarga.Markdown(dados, RelatorioDeCarga.Avaliar(dados, Catalogo), new DateTimeOffset(2026, 11, 28, 10, 30, 0, TimeSpan.Zero));

        Assert.Contains("todas as metas passaram", texto, StringComparison.Ordinal);
        Assert.Contains("2026-11-28 10:30 UTC", texto, StringComparison.Ordinal);
        Assert.Contains("semente 42", texto, StringComparison.Ordinal);
        Assert.Contains("| gateway |", texto, StringComparison.Ordinal);
        Assert.Contains("200: ", texto, StringComparison.Ordinal);
        Assert.Contains("| Banco Carga Sul |", texto, StringComparison.Ordinal);

        var falho = RelatorioDeCarga.Markdown(new DadosDoRelatorio(null, null, null, null, null), RelatorioDeCarga.Avaliar(new DadosDoRelatorio(null, null, null, null, null), Catalogo), DateTimeOffset.UnixEpoch);
        Assert.Contains("alguma meta não passou", falho, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Relatorio_le_a_pasta_grava_o_markdown_e_sai_com_1_quando_falta_leitura()
    {
        Directory.CreateDirectory(_pasta);
        var dados = Dados();
        await File.WriteAllTextAsync(Path.Combine(_pasta, "mundo.json"), dados.Mundo!.ToJsonString(), TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(_pasta, "resumo-k6.json"), dados.Resumo!.ToJsonString(), TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(_pasta, "saude-antes.json"), """{"erro":"fora do ar"}""", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(_pasta, "saude-depois.json"), "não é json", TestContext.Current.CancellationToken);
        var saida = new StringWriter();

        var codigo = await OpenFinance.Coletor.Ferramentas.Roteador.Executar(
            ["carga", "relatorio", "--pasta", _pasta, "--esperar", "00:00:00", "--ingestor-pcm", "http://127.0.0.1:1"], saida);

        Assert.Equal(1, codigo);
        Assert.True(File.Exists(Path.Combine(_pasta, "relatorio.md")));
        Assert.Contains("sem leitura", saida.ToString(), StringComparison.Ordinal);
        Assert.Contains("| p99 acrescentado | 6 ms |", saida.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Saude_sem_saida_e_argumentos_nulos_sao_recusados()
    {
        var saida = new StringWriter();
        Assert.Equal(1, await OpenFinance.Coletor.Ferramentas.Roteador.Executar(["carga", "saude"], saida));
        Assert.Contains("falta --saida", saida.ToString(), StringComparison.Ordinal);

        using var cliente = new HttpClient();
        using var publicador = new PublicadorFalso();
        await Assert.ThrowsAsync<ArgumentNullException>(() => Carga.PrepararAsync(null!, cliente, publicador, TextWriter.Null, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentNullException>(() => Carga.PrepararAsync(Opcoes(), null!, publicador, TextWriter.Null, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentNullException>(() => Carga.PrepararAsync(Opcoes(), cliente, null!, TextWriter.Null, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentNullException>(() => Carga.PrepararAsync(Opcoes(), cliente, publicador, null!, CancellationToken.None));
        Assert.Throws<ArgumentNullException>(() => RelatorioDeCarga.Avaliar(null!, Catalogo));
        Assert.Throws<ArgumentNullException>(() => RelatorioDeCarga.Avaliar(Dados(), null!));
        Assert.Throws<ArgumentNullException>(() => RelatorioDeCarga.TabelaDeMetas(null!));
        Assert.Throws<ArgumentNullException>(() => RelatorioDeCarga.Markdown(null!, [], DateTimeOffset.UnixEpoch));
        Assert.Throws<ArgumentNullException>(() => RelatorioDeCarga.Markdown(Dados(), null!, DateTimeOffset.UnixEpoch));
    }

    private static readonly ICatalogo Catalogo = CatalogoEmbutido.Carregar();

    private OpcoesDaPreparacao Opcoes(int consentimentos = 4) => new()
    {
        Simulador = new Uri("http://simulator:8081"),
        Total = 1000,
        Semente = 42,
        Consentimentos = consentimentos,
        Saida = _pasta,
    };

    private List<string> Lista(string nome) =>
        [.. JsonNode.Parse(File.ReadAllText(Path.Combine(_pasta, nome)))!.AsArray().Select(i => i!["consentId"]!.GetValue<string>())];

    private static Meta Avaliar(DadosDoRelatorio dados, string nome) => RelatorioDeCarga.Avaliar(dados, Catalogo).Single(m => m.Nome == nome);

    /// <summary>Uma rodada que passa em tudo; cada parâmetro estraga uma meta.</summary>
    private static DadosDoRelatorio Dados(
        double gatewayChamadas = 150_000, double naoSaiu = 0, double p99Gateway = 36, double errosGateway = 0, int eventosNoPico = 850,
        int respostas423 = 0, string corSul = "verde", int coletasSul = 80, int idadeDoBuffer = 5, int capturadasDepois = 151_000)
    {
        JsonObject Caminho(double chamadas, double p99, double erros) => new()
        {
            ["chamadas"] = chamadas,
            ["naoSaiu"] = naoSaiu,
            ["erros"] = erros,
            ["p50"] = 22.0,
            ["p95"] = 26.0,
            ["p99"] = p99,
            ["porStatus"] = new JsonObject { ["200"] = chamadas },
        };
        var resumo = new JsonObject
        {
            ["ritmoPedido"] = 500,
            ["duracaoSegundos"] = 300,
            ["caminhos"] = new JsonObject { ["direto"] = Caminho(150_000, 30, 0), ["gateway"] = Caminho(gatewayChamadas, p99Gateway, errosGateway) },
        };
        var mundo = new JsonObject
        {
            ["total"] = 1_000_000,
            ["semente"] = 42,
            ["gateway"] = 9000,
            ["direto"] = 9000,
            ["bancos"] = new JsonArray(
                new JsonObject { ["endereco"] = "banco-carga-norte", ["organisationId"] = Norte },
                new JsonObject { ["endereco"] = "banco-carga-sul", ["organisationId"] = Sul }),
        };
        JsonObject Saude(int capturadas, string cor, int coletas) => new()
        {
            ["transmissoras"] = new JsonArray(
                new JsonObject { ["organisationId"] = Norte, ["nome"] = "Banco Carga Norte", ["cor"] = "verde", ["coletasUltimaHora"] = 90, ["respostas423"] = respostas423 },
                new JsonObject { ["organisationId"] = Sul, ["nome"] = "Banco Carga Sul", ["cor"] = cor, ["coletasUltimaHora"] = coletas, ["respostas423"] = 0 }),
            ["captura"] = new JsonObject { ["chamadasPorResultado"] = new JsonObject { ["response"] = capturadas }, ["descartesPorMotivo"] = new JsonObject { ["contexto_incompleto"] = 0 } },
            ["envio"] = new JsonObject { ["bufferIdadeMaisAntigoSegundos"] = idadeDoBuffer, ["bufferTamanho"] = 12 },
        };
        var contagem = new JsonArray(
            new JsonObject { ["source"] = "coleta", ["serverOrgId"] = Norte, ["endpoint"] = "/open-banking/accounts/v2/accounts", ["minuto"] = "2026-11-28T10:00:00+00:00", ["eventos"] = 700 },
            new JsonObject { ["source"] = "coleta", ["serverOrgId"] = Norte, ["endpoint"] = "/open-banking/accounts/v2/accounts", ["minuto"] = "2026-11-28T10:01:00+00:00", ["eventos"] = eventosNoPico },
            new JsonObject { ["source"] = "trafego", ["serverOrgId"] = Norte, ["endpoint"] = "/open-banking/accounts/v2/accounts", ["minuto"] = "2026-11-28T10:01:00+00:00", ["eventos"] = 15_000 },
            new JsonObject { ["source"] = "coleta", ["serverOrgId"] = Sul, ["endpoint"] = "/desconhecido", ["minuto"] = "2026-11-28T10:01:00+00:00", ["eventos"] = 99_999 });
        return new DadosDoRelatorio(mundo, resumo, Saude(1000, "verde", 80), Saude(capturadasDepois, corSul, coletasSul), contagem);
    }

    /// <summary>O Simulator pelas APIs de administração: instituições, mundo virtual, itens e o item do consentimento.</summary>
    private sealed class SimuladorFalso(string[]? existentes = null) : HttpMessageHandler
    {
        private readonly List<string> _existentes = [.. existentes ?? []];

        public List<string> Criados { get; } = [];

        public List<string> Ajustados { get; } = [];

        public JsonObject? Mundo { get; private set; }

        public bool RecusarMundo { get; init; }

        public bool TodosRejeitados { get; init; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var caminho = request.RequestUri!.AbsolutePath;
            var corpo = request.Content is null ? null : JsonNode.Parse(await request.Content.ReadAsStringAsync(cancellationToken));
            lock (Criados)
            {
                switch (request.Method.Method, caminho)
                {
                    case ("GET", "/admin/instituicoes"):
                        return Json(new JsonArray([.. _existentes.Select(n => (JsonNode)new JsonObject { ["nome"] = n, ["endereco"] = Endereco(n) })]));
                    case ("POST", "/admin/instituicoes"):
                        var nome = corpo!["nome"]!.GetValue<string>();
                        Criados.Add(nome);
                        return Json(new JsonObject { ["endereco"] = Endereco(nome) }, HttpStatusCode.Created);
                    case ("PATCH", _) when caminho.StartsWith("/admin/instituicoes/", StringComparison.Ordinal):
                        var endereco = caminho["/admin/instituicoes/".Length..];
                        Ajustados.Add(endereco);
                        return Json(new JsonObject { ["endereco"] = endereco, ["organisationId"] = endereco.EndsWith("norte", StringComparison.Ordinal) ? Norte : Sul });
                    case ("PUT", "/admin/massa/mundo-virtual"):
                        Mundo = corpo!.AsObject();
                        return RecusarMundo ? Json(new JsonObject { ["erros"] = new JsonArray("banco desconhecido: x") }, HttpStatusCode.UnprocessableEntity) : Json(Mundo);
                    case ("GET", "/admin/massa/mundo-virtual/itens"):
                        return Json(Itens(request.RequestUri.Query));
                    case ("GET", _) when caminho.StartsWith("/admin/proxy/consentimentos/", StringComparison.Ordinal):
                        var id = Uri.UnescapeDataString(caminho["/admin/proxy/consentimentos/".Length..]);
                        return id == "v-c5" ? new HttpResponseMessage(HttpStatusCode.NotFound) : Json(Objeto(id));
                    default:
                        return new HttpResponseMessage(HttpStatusCode.NotFound);
                }
            }
        }

        private static string Endereco(string nome) => nome.ToLowerInvariant().Replace(' ', '-');

        /// <summary>Cada item é um cliente com dois consentimentos, numerados na ordem do mundo.</summary>
        private static JsonArray Itens(string consulta)
        {
            var parametros = System.Web.HttpUtility.ParseQueryString(consulta);
            var inicio = long.Parse(parametros["inicio"]!, System.Globalization.CultureInfo.InvariantCulture);
            var quantidade = long.Parse(parametros["quantidade"]!, System.Globalization.CultureInfo.InvariantCulture);
            var fim = Math.Min(inicio + quantidade, 2000);
            return new JsonArray([.. Enumerable.Range((int)inicio, (int)Math.Max(0, fim - inicio)).Select(i => (JsonNode)new JsonObject
            {
                ["consentimentos"] = new JsonArray(new JsonObject { ["consentId"] = $"v-c{2 * i}" }, new JsonObject { ["consentId"] = $"v-c{(2 * i) + 1}" }),
            })]);
        }

        private JsonObject Objeto(string id) => new()
        {
            ["consentId"] = id,
            ["banco"] = int.Parse(id[3..], System.Globalization.CultureInfo.InvariantCulture) % 2 == 0 ? "banco-carga-norte" : "banco-carga-sul",
            ["serverOrgId"] = Norte,
            ["estado"] = TodosRejeitados || id == "v-c3" ? "REJECTED" : "AUTHORISED",
            ["documento"] = "52998224725",
            ["atualizadoEm"] = "2026-11-28T10:00:00Z",
        };

        private static HttpResponseMessage Json(JsonNode corpo, HttpStatusCode status = HttpStatusCode.OK) =>
            new(status) { Content = new StringContent(corpo.ToJsonString(), Encoding.UTF8, "application/json") };
    }

    private sealed class PublicadorFalso : IPublicadorDeConsentimentos
    {
        public List<(string ConsentId, JsonObject Evento)> Publicados { get; } = [];

        public bool Concluido { get; private set; }

        public int? FalharDepoisDe { get; init; }

        public Task PublicarAsync(string consentId, JsonObject evento, CancellationToken cancellationToken)
        {
            if (Publicados.Count == FalharDepoisDe)
            {
                throw new Confluent.Kafka.KafkaException(new Confluent.Kafka.Error(Confluent.Kafka.ErrorCode.BrokerNotAvailable, "fora do ar"));
            }

            Publicados.Add((consentId, evento));
            return Task.CompletedTask;
        }

        public void Concluir() => Concluido = true;

        public void Dispose()
        {
        }
    }

    private sealed class Responde(HttpStatusCode status, string corpo) : HttpMessageHandler
    {
        public HttpRequestMessage? Ultimo { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Ultimo = request;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(corpo, Encoding.UTF8, "application/json") });
        }
    }

    private sealed class FalhaDeRede : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("conexão recusada");
    }
}
