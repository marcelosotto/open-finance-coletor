using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta;
using OpenFinance.Coletor.Coleta.Execucao;
using OpenFinance.Coletor.Contrato.Eventos;
using OpenFinance.Coletor.Dominio.Coleta;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Testes.Compartilhado;
using Reqnroll;

namespace OpenFinance.Coletor.Testes.Aceitacao.Passos;

/// <summary>
/// Os cenários que eram <c>@spec-005</c> em <c>agendamento-e-lease.feature</c>, <c>captura-de-trafego.feature</c>,
/// <c>envio-aos-ingestores.feature</c> e <c>privacidade.feature</c> (T013, T026, T029).
/// </summary>
[Binding]
public sealed class ColetaAtivaPassos(ContextoDaColetaAtiva contexto, ContextoDoGateway gateway)
{
    private DateOnly? _hoje;
    private DateOnly? _dataCoberta;
    private Janela? _janela;
    private int _contagemAntes;
    private bool _periodicidadeAceita = true;

    // RN10 e RN05a

    [When("o Coletor coleta as transações da conta de Mariana")]
    [Given("que a coleta ativa busca 3 páginas de transações de Mariana no Banco Estável")]
    [When("o Coletor precisa chamar o Banco Estável")]
    public async Task ColetaAsTransacoes() => await contexto.ColetarAsync();

    [Then(@"^deve existir um evento ""chamada.capturada"" com a origem ""(.*)""$")]
    public async Task EventoComOrigem(string origem) =>
        Assert.Contains((await contexto.AmbienteAsync()).Eventos<ChamadaCapturada>(), c => c.Source == origem);

    [Then(@"^as 3 requisições devem ter ""x-fapi-interaction-id"" diferentes, todos UUID$")]
    public async Task FapiDiferentes()
    {
        var fapis = (await contexto.AmbienteAsync()).Banco.Recebidas.Select(r => r.Fapi).ToList();
        Assert.Equal(3, fapis.Count);
        Assert.Equal(3, fapis.Distinct().Count());
        Assert.All(fapis, f => Assert.True(Guid.TryParse(f, out _)));
    }

    [Then(@"^as 3 devem ter o mesmo ""correlationId""$")]
    public async Task MesmoCorrelationId() =>
        Assert.Single((await contexto.AmbienteAsync()).Eventos<ChamadaCapturada>().Select(c => c.CorrelationId).Distinct());

    // RN13 a RN15

    [Given(@"^que hoje é (\d{4}-\d{2}-\d{2})$")]
    public void HojeE(string hoje) => _hoje = DateOnly.Parse(hoje, CultureInfo.InvariantCulture);

    [Given("a data coberta do fluxo é {word}")]
    [Given("que a data coberta é {word}")]
    public void DataCoberta(string coberta) => _dataCoberta = coberta == "vazia" ? null : DateOnly.Parse(coberta, CultureInfo.InvariantCulture);

    [When("o Coletor coleta o fluxo")]
    public async Task ColetaOFluxo()
    {
        if (_hoje is { } hoje)
        {
            _janela = CalculoDaJanela.Calcular(RotasDaColeta.Para(Familias.Contas, "transacoes")!, _dataCoberta, hoje);
            return;
        }

        await contexto.ColetarAsync(a => a.Transacoes(_dataCoberta));
    }

    [Then(@"^deve chamar ""(.*)"" de (\d{4}-\d{2}-\d{2}) até (\d{4}-\d{2}-\d{2})$")]
    public void DeveChamar(string chamada, string de, string ate)
    {
        Assert.EndsWith(chamada, _janela!.Caminho, StringComparison.Ordinal);
        Assert.Equal(DateOnly.Parse(de, CultureInfo.InvariantCulture), _janela.De);
        Assert.Equal(DateOnly.Parse(ate, CultureInfo.InvariantCulture), _janela.Ate);
    }

    [Then(@"^a janela deve começar em (\d{4}-\d{2}-\d{2})$")]
    public async Task JanelaComecaEm(string data) =>
        Assert.Contains($"fromBookingDate={data}", (await contexto.AmbienteAsync()).Banco.Recebidas[0].Consulta, StringComparison.Ordinal);

    [When(@"^o Coletor chama ""/transactions"" da conta de Mariana$")]
    public async Task ChamaTransactionsDaConta() => await contexto.ColetarAsync();

    [Then(@"^a URL deve ter ""fromBookingDate"" e ""toBookingDate""$")]
    public async Task UrlComOParDeDatas()
    {
        var consulta = (await contexto.AmbienteAsync()).Banco.Recebidas[0].Consulta;
        Assert.Contains("fromBookingDate=", consulta, StringComparison.Ordinal);
        Assert.Contains("toBookingDate=", consulta, StringComparison.Ordinal);
    }

    [Given("que Mariana tem um empréstimo no Banco Estável")]
    public static void MarianaTemEmprestimo()
    {
        // O banco falso responde os pagamentos do contrato; o fluxo é o do passo seguinte.
    }

    [When(@"^o Coletor coleta o fluxo ""pagamentos""$")]
    public async Task ColetaPagamentos() =>
        await contexto.ColetarAsync(a => a.Transacoes(familia: Familias.Emprestimo, fluxo: "pagamentos", resourceId: "contrato-1"));

    [Then(@"^a chamada deve ser ""(.*)"" sem datas$")]
    public async Task ChamadaSemDatas(string modelo)
    {
        var unica = Assert.Single((await contexto.AmbienteAsync()).Banco.Recebidas);
        Assert.EndsWith(modelo.Replace("{contractId}", "contrato-1", StringComparison.Ordinal), unica.Caminho, StringComparison.Ordinal);
        Assert.Equal(string.Empty, unica.Consulta);
    }

    [Given(@"^que uma transação veio com identificador provisório em ""TRANSACAO_PROCESSANDO""$")]
    public async Task IdentificadorProvisorio() => await contexto.ColetarAsync();

    [Given(@"^no dia seguinte veio ""TRANSACAO_EFETIVADA"" com o identificador definitivo$")]
    public async Task IdentificadorDefinitivo() => await contexto.ColetarAsync(a => a.Transacoes(FusoDaColeta.Hoje(DateTimeOffset.UtcNow).AddDays(-1)));

    [Then("o Coletor deve entregar as duas respostas como vieram")]
    public async Task EntregaAsDuas()
    {
        Assert.All(contexto.Resultados, r => Assert.Equal(DesfechoDaColeta.Sucesso, r.Desfecho));
        Assert.Equal(2, (await contexto.AmbienteAsync()).Eventos<PaginacaoConcluida>().Count);
    }

    // RN16

    [Given("uma coleta de 3 páginas")]
    [Given("que o Validador PCM aceitou todas as páginas de uma coleta")]
    public async Task UmaColetaDeTres() => (await contexto.AmbienteAsync()).Opcoes.Aceite.Prazo = TimeSpan.FromMilliseconds(300);

    [Given("a página 3 ainda não foi aceita pelos dois ingestores")]
    [Given("o Validador MQD ainda não aceitou a última página")]
    public async Task UltimaPaginaSemAceite()
    {
        (await contexto.AmbienteAsync()).Aceites.FaltamNoMqd = 1;
        await contexto.ColetarAsync();
    }

    [Then("a data coberta não deve avançar")]
    public void DataCobertaNaoAvanca()
    {
        Assert.Equal(DesfechoDaColeta.FalhaNoEnvio, contexto.Ultimo.Desfecho);
        Assert.Null(contexto.Ultimo.DataCoberta);
    }

    [Given("que a instância caiu depois da página 2")]
    public async Task CaiuDepoisDaPaginaDois()
    {
        var ambiente = await contexto.AmbienteAsync();
        ambiente.Banco.Falhar(3, Enumerable.Repeat(new Compartilhado.Coleta.FalhaProgramada(500), 4).ToArray());
        await contexto.ColetarAsync();
        _contagemAntes = ambiente.Banco.Recebidas.Count;
    }

    [When("o fluxo é coletado de novo")]
    public async Task ColetadoDeNovo() => await contexto.ColetarAsync();

    [Then("a coleta deve começar pela página 1 da mesma janela")]
    public async Task ComecaPelaPaginaUm()
    {
        var recebidas = (await contexto.AmbienteAsync()).Banco.Recebidas;
        Assert.Equal(recebidas[0].Consulta, recebidas[_contagemAntes].Consulta);
        Assert.Equal(DesfechoDaColeta.Sucesso, contexto.Ultimo.Desfecho);
    }

    // RN17

    [Given("que o endpoint tem cota mensal de {int}")]
    public void EndpointComCota(int cota) => _contagemAntes = cota;

    [When("o engenheiro configura a periodicidade diária")]
    public void ConfiguraDiaria() => _periodicidadeAceita = TetosDaCota.Cabe("P1D", _contagemAntes, new OpcoesDaColetaAtiva().Cota.TetoDaColeta);

    [Then("a configuração deve ser recusada")]
    public void ConfiguracaoRecusada() => Assert.False(_periodicidadeAceita);

    // RN19

    [Then("deve chamar o proxy do fornecedor com o token do proxy")]
    public async Task ChamaComOTokenDoProxy() =>
        Assert.All((await contexto.AmbienteAsync()).Banco.Recebidas, r => Assert.Equal("Bearer token-do-proxy-local", r.Autorizacao));

    [Then("nenhum token de consentimento nem refresh token deve ser gravado")]
    public async Task NenhumTokenGravado()
    {
        var ambiente = await contexto.AmbienteAsync();
        foreach (var nome in await (await ambiente.Coleta.Banco.ListCollectionNamesAsync()).ToListAsync())
        {
            var documentos = await ambiente.Coleta.Banco.GetCollection<BsonDocument>(nome).Find(FilterDefinition<BsonDocument>.Empty).ToListAsync();
            Assert.All(documentos, d => Assert.DoesNotContain("token", d.ToJson(), StringComparison.OrdinalIgnoreCase));
        }

        Assert.DoesNotContain("token-do-proxy-local", contexto.Logs.Tudo, StringComparison.Ordinal);
    }

    // RN92

    [Given(@"^que a versão ""(.*)"" de ""(.*)"" está desligada para a coleta ativa$")]
    public async Task VersaoDesligada(string versao, string caminho)
    {
        Assert.Equal("/accounts/{accountId}/transactions", caminho);
        (await contexto.AmbienteAsync()).Opcoes.VersoesDesligadas.Add($"accounts:{versao}");
    }

    [When("um sistema da Instituição A chama essa versão no Banco Estável")]
    public async Task SistemaChamaAVersao()
    {
        await gateway.ChamarAsync(AmbienteDoGateway.Mariana, "GET", "/open-banking/accounts/v1/accounts/acc-1/transactions");
        await contexto.ColetarAsync();
    }

    [Then("a coleta ativa não deve usar essa versão")]
    public async Task ColetaNaoUsaAVersao() =>
        Assert.DoesNotContain((await contexto.AmbienteAsync()).Banco.Recebidas, r => r.Caminho.Contains("/v1/", StringComparison.Ordinal));

    [Then("a chamada deve ser capturada")]
    public async Task ChamadaCapturada()
    {
        var evento = Assert.Single(await gateway.NoPcmAsync());
        Assert.Contains("/v1/", evento.GetProperty("path").GetString(), StringComparison.Ordinal);
    }

    // RN60, exemplo da paginação completa

    [Then(@"^o Validador MQD deve receber ""resposta.capturada"" e ""paginacao.concluida""$")]
    public async Task MqdRecebeRespostasEResumo()
    {
        var ambiente = await contexto.AmbienteAsync();
        Assert.NotEmpty(ambiente.Eventos<RespostaCapturada>());
        Assert.Single(ambiente.Eventos<PaginacaoConcluida>());
    }

    // RN47

    [Given("que o prazo de retenção da base de transações passou para um mês")]
    public async Task RetencaoPassou()
    {
        var url = await ConteineresDaColeta.ClickHouseAsync();
        var banco = $"t{Guid.NewGuid():N}";
        var opcoes = new OpcoesDaBaseDeTransacoes { Ligada = true, Url = url, Usuario = "coletor", Senha = "coletor-local", Banco = banco, RetencaoEmDias = 30 };
        using var cliente = new HttpClient();
        using var medidas = new Medidas();
        using var metricas = new MetricasDaColeta(medidas.Fabrica);
        var baseDeTransacoes = new BaseDeTransacoesClickHouse(cliente, opcoes, metricas, Microsoft.Extensions.Logging.Abstractions.NullLogger<BaseDeTransacoesClickHouse>.Instance);
        await baseDeTransacoes.CriarAsync(CancellationToken.None);
        var corpo = Encoding.UTF8.GetBytes("""{"data":[{"transactionId":"t1"}]}""");
        await baseDeTransacoes.GravarAsync(new PaginaColetada("b", "contas", "transacoes", "r", "h", "local-1", "c", 1, DateTimeOffset.UtcNow.AddMonths(-2), corpo), CancellationToken.None);
        await baseDeTransacoes.GravarAsync(new PaginaColetada("b", "contas", "transacoes", "r", "h", "local-1", "c", 1, DateTimeOffset.UtcNow, corpo), CancellationToken.None);
        await ConsultarAsync(url, $"OPTIMIZE TABLE {banco}.transacoes FINAL");
        _contagemAntes = int.Parse((await ConsultarAsync(url, $"SELECT count() FROM {banco}.transacoes WHERE coletadoEm < now() - INTERVAL 31 DAY")).Trim(), CultureInfo.InvariantCulture);
    }

    [Then("a partição daquele mês deve ter sido apagada")]
    public void ParticaoApagada() => Assert.Equal(0, _contagemAntes);

    private static async Task<string> ConsultarAsync(Uri url, string consulta)
    {
        using var cliente = new HttpClient();
        using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri(url, "?query=" + Uri.EscapeDataString(consulta)));
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes("coletor:coletor-local")));
        using var resposta = await cliente.SendAsync(pedido);
        resposta.EnsureSuccessStatusCode();
        return await resposta.Content.ReadAsStringAsync();
    }
}
