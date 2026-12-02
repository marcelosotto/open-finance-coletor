using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using OpenFinance.Coletor.Coleta;
using OpenFinance.Coletor.Coleta.Operacao;
using OpenFinance.Coletor.Infra.Coleta;

namespace OpenFinance.Coletor.Testes.Unidade.Coleta;

/// <summary>A leitura da base de transações para o back-office, sem o ClickHouse (RN47a).</summary>
public sealed class LeituraDaBaseDeTransacoesTests
{
    private static readonly RecursoNaBase Recurso = new("bbbbbbbb-2222-4222-8222-222222222222", "cartao", "faturas", "urn:hml:p-c0x0' OR 1=1 --");

    [Fact]
    public async Task Os_valores_vao_como_parametros_da_consulta_e_nunca_na_sql()
    {
        var clickhouse = new ClickHouseGravado(
            """{"correlationId":"corr-2","em":1764685367578,"total":3}""",
            """
            {"pagina":1,"registro":"{\"billId\":\"b1\"}"}
            {"pagina":2,"registro":"{\"billId\":\"b2\"}"}
            """);
        using var cliente = new HttpClient(clickhouse);
        using var metricas = new MetricasDaColeta();
        var opcoes = new OpcoesDaBaseDeTransacoes { Ligada = true, Url = new Uri("http://clickhouse.local:8123/"), Banco = "coletor" };
        var leitura = new BaseDeTransacoesClickHouse(cliente, opcoes, metricas, NullLogger<BaseDeTransacoesClickHouse>.Instance);

        var ultima = await leitura.UltimaColetaAsync(Recurso, 2, TestContext.Current.CancellationToken);

        Assert.False(ultima.Desligada);
        Assert.Equal("corr-2", ultima.CorrelationId);
        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(1764685367578), ultima.ColetadoEm);
        Assert.Equal(3, ultima.Total);
        Assert.Equal([1, 2], ultima.Registros.Select(r => r.Pagina));
        Assert.Equal("""{"billId":"b2"}""", ultima.Registros[1].RegistroJson);

        Assert.Equal(2, clickhouse.Pedidos.Count);
        foreach (var (endereco, sql) in clickhouse.Pedidos)
        {
            Assert.DoesNotContain(Recurso.ResourceId, sql, StringComparison.Ordinal);
            Assert.DoesNotContain(Recurso.Transmissora, sql, StringComparison.Ordinal);
            Assert.DoesNotContain("documentHash", sql, StringComparison.Ordinal);
            Assert.Contains("resourceId = {resourceId:String}", sql, StringComparison.Ordinal);
            Assert.Contains("param_resourceId=" + Recurso.ResourceId, Uri.UnescapeDataString(endereco), StringComparison.Ordinal);
            Assert.Contains("output_format_json_quote_64bit_integers=0", endereco, StringComparison.Ordinal);
        }

        Assert.Contains("correlationId = {correlationId:String}", clickhouse.Pedidos[1].Sql, StringComparison.Ordinal);
        Assert.Contains("LIMIT {limite:UInt32}", clickhouse.Pedidos[1].Sql, StringComparison.Ordinal);
        Assert.Contains("param_correlationId=corr-2", clickhouse.Pedidos[1].Endereco, StringComparison.Ordinal);
        Assert.Contains("param_limite=2", clickhouse.Pedidos[1].Endereco, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sem_registro_vem_vazio_e_com_uma_consulta_so()
    {
        var clickhouse = new ClickHouseGravado(string.Empty);
        using var cliente = new HttpClient(clickhouse);
        using var metricas = new MetricasDaColeta();
        var opcoes = new OpcoesDaBaseDeTransacoes { Ligada = true, Url = new Uri("http://clickhouse.local:8123/") };
        var leitura = new BaseDeTransacoesClickHouse(cliente, opcoes, metricas, NullLogger<BaseDeTransacoesClickHouse>.Instance);

        var ultima = await leitura.UltimaColetaAsync(Recurso, 50, TestContext.Current.CancellationToken);

        Assert.Same(UltimaColetaGuardada.SemRegistro, ultima);
        Assert.Single(clickhouse.Pedidos);
    }

    [Fact]
    public async Task O_clickhouse_com_erro_sobe_como_falha_http()
    {
        var clickhouse = new ClickHouseGravado { Status = HttpStatusCode.NotFound };
        using var cliente = new HttpClient(clickhouse);
        using var metricas = new MetricasDaColeta();
        var opcoes = new OpcoesDaBaseDeTransacoes { Ligada = true, Url = new Uri("http://clickhouse.local:8123/") };
        var leitura = new BaseDeTransacoesClickHouse(cliente, opcoes, metricas, NullLogger<BaseDeTransacoesClickHouse>.Instance);

        var erro = await Assert.ThrowsAsync<HttpRequestException>(() => leitura.UltimaColetaAsync(Recurso, 50, TestContext.Current.CancellationToken));

        Assert.Equal(HttpStatusCode.NotFound, erro.StatusCode);
    }

    [Fact]
    public async Task Desligada_a_leitura_responde_que_esta_desligada()
    {
        var ultima = await new BaseDeTransacoesDesligada().UltimaColetaAsync(Recurso, 50, CancellationToken.None);

        Assert.Same(UltimaColetaGuardada.BaseDesligada, ultima);
        Assert.True(ultima.Desligada);
        Assert.Empty(ultima.Registros);
    }

    [Theory]
    [InlineData("urn:hml:p-c0x0", "urn:hml:p-c0x0")]
    [InlineData("a\\b", "a\\\\b")]
    [InlineData("a\tb\nc\rd", "a\\tb\\nc\\rd")]
    public void O_parametro_vai_no_formato_escapado_do_clickhouse(string valor, string esperado) =>
        Assert.Equal(esperado, BaseDeTransacoesClickHouse.Escapar(valor));

    /// <summary>Responde as consultas em ordem e guarda o endereço e a SQL de cada pedido.</summary>
    private sealed class ClickHouseGravado(params string[] respostas) : HttpMessageHandler
    {
        public HttpStatusCode Status { get; init; } = HttpStatusCode.OK;

        public List<(string Endereco, string Sql)> Pedidos { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var sql = await request.Content!.ReadAsStringAsync(cancellationToken);
            Pedidos.Add((request.RequestUri!.Query, sql));
            var corpo = Pedidos.Count <= respostas.Length ? respostas[Pedidos.Count - 1] : string.Empty;
            return new HttpResponseMessage(Status) { Content = new StringContent(corpo, Encoding.UTF8) };
        }
    }
}
