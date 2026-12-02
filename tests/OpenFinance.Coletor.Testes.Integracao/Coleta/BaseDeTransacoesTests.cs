using System.Net.Http.Headers;
using System.Text;
using OpenFinance.Coletor.Coleta;
using OpenFinance.Coletor.Coleta.Execucao;
using OpenFinance.Coletor.Coleta.Operacao;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Testes.Compartilhado;
using OpenFinance.Coletor.Testes.Compartilhado.Coleta;
using Testcontainers.ClickHouse;

namespace OpenFinance.Coletor.Testes.Integracao.Coleta;

/// <summary>O ClickHouse do Testcontainers, só para a base de transações.</summary>
public sealed class ClickHouseFixture : IAsyncLifetime
{
    private readonly ClickHouseContainer _clickhouse = new ClickHouseBuilder("clickhouse/clickhouse-server:25.8").WithUsername("coletor").WithPassword("coletor-local").Build();

    public Uri Url => new($"http://{_clickhouse.Hostname}:{_clickhouse.GetMappedPublicPort(8123)}/");

    public async ValueTask InitializeAsync()
    {
        try
        {
            await _clickhouse.StartAsync();
        }
        catch (Exception erro)
        {
            throw new InvalidOperationException($"infraestrutura indisponível: {erro.Message}", erro);
        }
    }

    public ValueTask DisposeAsync() => _clickhouse.DisposeAsync();
}

/// <summary>A base de transações no ClickHouse (T027, US6, RN47).</summary>
public sealed class BaseDeTransacoesTests(ClickHouseFixture clickhouse) : IClassFixture<ClickHouseFixture>
{
    private const string Corpo = """{"data":[{"transactionId":"t1","amount":{"amount":"1.00"}},{"transactionId":"t2"}],"meta":{"totalRecords":2},"links":{}}""";

    private (BaseDeTransacoesClickHouse Base, OpcoesDaBaseDeTransacoes Opcoes, Medidas Medidas, MetricasDaColeta Metricas, HttpClient Cliente) Criar(string banco, Uri? url = null)
    {
        var opcoes = new OpcoesDaBaseDeTransacoes { Ligada = true, Url = url ?? clickhouse.Url, Usuario = "coletor", Senha = "coletor-local", Banco = banco, RetencaoEmDias = 90 };
        var medidas = new Medidas();
        var metricas = new MetricasDaColeta(medidas.Fabrica);
        var cliente = new HttpClient();
        return (new BaseDeTransacoesClickHouse(cliente, opcoes, metricas, Microsoft.Extensions.Logging.Abstractions.NullLogger<BaseDeTransacoesClickHouse>.Instance), opcoes, medidas, metricas, cliente);
    }

    private static PaginaColetada Pagina(DateTimeOffset em) =>
        new("bbbbbbbb-2222-4222-8222-222222222222", "contas", "transacoes", "conta-1", "hash-do-cliente", "local-1", "corr-1", 1, em, Encoding.UTF8.GetBytes(Corpo));

    [Fact]
    public async Task A_pagina_e_gravada_com_o_pseudonimo_na_tabela_particionada_com_ttl()
    {
        var ct = TestContext.Current.CancellationToken;
        var banco = $"t{Guid.NewGuid():N}";
        var (baseDeTransacoes, _, medidas, metricas, cliente) = Criar(banco);
        using (medidas)
        using (metricas)
        using (cliente)
        {
            await baseDeTransacoes.CriarAsync(ct);
            await baseDeTransacoes.CriarAsync(ct);
            await baseDeTransacoes.GravarAsync(Pagina(DateTimeOffset.UtcNow), ct);

            Assert.Equal("2", (await ConsultarAsync($"SELECT count() FROM {banco}.transacoes WHERE documentHash = 'hash-do-cliente'")).Trim());
            var tabela = await ConsultarAsync($"SHOW CREATE TABLE {banco}.transacoes");
            Assert.Contains("PARTITION BY toYYYYMM(coletadoEm)", tabela, StringComparison.Ordinal);
            Assert.Contains("TTL", tabela, StringComparison.Ordinal);
            Assert.Contains("toIntervalDay(90)", tabela, StringComparison.Ordinal);
            Assert.Equal(1, medidas.Soma("coletor.coleta.base_de_transacoes", ("resultado", "gravada")));
            Assert.True(baseDeTransacoes.Ligada);
        }
    }

    [Fact]
    public async Task Paginas_ao_mesmo_tempo_viram_um_lote_e_nao_um_part_por_pagina()
    {
        var ct = TestContext.Current.CancellationToken;
        var banco = $"t{Guid.NewGuid():N}";
        var (baseDeTransacoes, _, medidas, metricas, cliente) = Criar(banco);
        using (medidas)
        using (metricas)
        using (cliente)
        {
            await baseDeTransacoes.CriarAsync(ct);
            await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => baseDeTransacoes.GravarAsync(Pagina(DateTimeOffset.UtcNow), ct)));

            // Com a espera do lote, as linhas já estão lá quando a gravação volta.
            Assert.Equal("40", (await ConsultarAsync($"SELECT count() FROM {banco}.transacoes")).Trim());

            // Os parts de nível 0 são os que os INSERTs criaram, antes de qualquer fusão. Sem o lote, seriam 20.
            var parts = int.Parse((await ConsultarAsync($"SELECT count() FROM system.parts WHERE database = '{banco}' AND table = 'transacoes' AND level = 0")).Trim(), System.Globalization.CultureInfo.InvariantCulture);
            Assert.True(parts <= 5, $"{parts} parts para 20 páginas");
            Assert.Equal(20, medidas.Soma("coletor.coleta.base_de_transacoes", ("resultado", "gravada")));
        }
    }

    [Fact]
    public async Task A_particao_vencida_sai_pela_retencao()
    {
        var ct = TestContext.Current.CancellationToken;
        var banco = $"t{Guid.NewGuid():N}";
        var (baseDeTransacoes, opcoes, medidas, metricas, cliente) = Criar(banco);
        using (medidas)
        using (metricas)
        using (cliente)
        {
            opcoes.RetencaoEmDias = 30;
            await baseDeTransacoes.CriarAsync(ct);
            await baseDeTransacoes.GravarAsync(Pagina(DateTimeOffset.UtcNow.AddDays(-60)), ct);
            await baseDeTransacoes.GravarAsync(Pagina(DateTimeOffset.UtcNow), ct);

            await ConsultarAsync($"OPTIMIZE TABLE {banco}.transacoes FINAL");

            Assert.Equal("2", (await ConsultarAsync($"SELECT count() FROM {banco}.transacoes")).Trim());
        }
    }

    [Fact]
    public async Task Uma_falha_na_gravacao_e_contada_e_nao_lanca()
    {
        var ct = TestContext.Current.CancellationToken;
        var (baseDeTransacoes, _, medidas, metricas, cliente) = Criar("inexistente", new Uri("http://127.0.0.1:1/"));
        using (medidas)
        using (metricas)
        using (cliente)
        {
            await baseDeTransacoes.GravarAsync(Pagina(DateTimeOffset.UtcNow), ct);

            Assert.Equal(1, medidas.Soma("coletor.coleta.base_de_transacoes", ("resultado", "falha")));
        }
    }

    [Fact]
    public async Task Desligada_nada_e_gravado()
    {
        var desligada = new BaseDeTransacoesDesligada();

        await desligada.GravarAsync(Pagina(DateTimeOffset.UtcNow), CancellationToken.None);

        Assert.False(desligada.Ligada);
        Assert.Equal(string.Empty, BaseDeTransacoesClickHouse.Linhas(Pagina(DateTimeOffset.UtcNow) with { Corpo = Encoding.UTF8.GetBytes("""{"meta":{}}""") }));
    }

    [Fact]
    public async Task A_leitura_traz_a_ultima_coleta_do_recurso_pela_pagina_e_ignora_a_mais_antiga()
    {
        var ct = TestContext.Current.CancellationToken;
        var banco = $"t{Guid.NewGuid():N}";
        var (baseDeTransacoes, _, medidas, metricas, cliente) = Criar(banco);
        using (medidas)
        using (metricas)
        using (cliente)
        {
            await baseDeTransacoes.CriarAsync(ct);
            var agora = new DateTimeOffset(2026, 12, 2, 14, 22, 47, 578, TimeSpan.Zero);
            // O resourceId com dois-pontos, barra invertida e aspas chega igual pelos parâmetros da consulta.
            const string recurso = "urn:hml:p-c0x0\\'x";
            PaginaColetada Fatura(string correlationId, int pagina, DateTimeOffset em, string resourceId = recurso) =>
                new("bbbbbbbb-2222-4222-8222-222222222222", "cartao", "faturas", resourceId, "hash-do-cliente", "local-1", correlationId, pagina, em,
                    Encoding.UTF8.GetBytes($$"""{"data":[{"billId":"{{correlationId}}-{{pagina}}-a"},{"billId":"{{correlationId}}-{{pagina}}-b"}]}"""));

            await baseDeTransacoes.GravarAsync(Fatura("corr-antiga", 1, agora.AddDays(-1)), ct);
            await baseDeTransacoes.GravarAsync(Fatura("corr-nova", 2, agora), ct);
            await baseDeTransacoes.GravarAsync(Fatura("corr-nova", 1, agora.AddSeconds(-3)), ct);
            await baseDeTransacoes.GravarAsync(Fatura("corr-de-outro", 1, agora.AddHours(1), "outro-recurso"), ct);

            var ultima = await baseDeTransacoes.UltimaColetaAsync(new RecursoNaBase("bbbbbbbb-2222-4222-8222-222222222222", "cartao", "faturas", recurso), 3, ct);
            var todos = await baseDeTransacoes.UltimaColetaAsync(new RecursoNaBase("bbbbbbbb-2222-4222-8222-222222222222", "cartao", "faturas", recurso), 200, ct);

            Assert.False(ultima.Desligada);
            Assert.Equal("corr-nova", ultima.CorrelationId);
            Assert.Equal(agora, ultima.ColetadoEm);
            Assert.Equal(4, ultima.Total);
            Assert.Equal([1, 1, 2], ultima.Registros.Select(r => r.Pagina));
            Assert.Equal(4, todos.Registros.Count);
            Assert.All(todos.Registros, r => Assert.Contains("corr-nova", r.RegistroJson, StringComparison.Ordinal));
            Assert.Equal(["corr-nova-2-a", "corr-nova-2-b"], todos.Registros.Where(r => r.Pagina == 2).Select(r => System.Text.Json.Nodes.JsonNode.Parse(r.RegistroJson)!["billId"]!.GetValue<string>()).Order());
        }
    }

    [Fact]
    public async Task A_leitura_sem_registro_do_recurso_vem_vazia()
    {
        var ct = TestContext.Current.CancellationToken;
        var banco = $"t{Guid.NewGuid():N}";
        var (baseDeTransacoes, _, medidas, metricas, cliente) = Criar(banco);
        using (medidas)
        using (metricas)
        using (cliente)
        {
            await baseDeTransacoes.CriarAsync(ct);
            await baseDeTransacoes.GravarAsync(Pagina(DateTimeOffset.UtcNow), ct);

            var ultima = await baseDeTransacoes.UltimaColetaAsync(new RecursoNaBase("bbbbbbbb-2222-4222-8222-222222222222", "contas", "transacoes", "conta-2"), 50, ct);

            Assert.Same(UltimaColetaGuardada.SemRegistro, ultima);
        }
    }

    private async Task<string> ConsultarAsync(string consulta)
    {
        using var cliente = new HttpClient();
        using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri(clickhouse.Url, "?query=" + Uri.EscapeDataString(consulta)));
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes("coletor:coletor-local")));
        using var resposta = await cliente.SendAsync(pedido);
        resposta.EnsureSuccessStatusCode();
        return await resposta.Content.ReadAsStringAsync();
    }
}
