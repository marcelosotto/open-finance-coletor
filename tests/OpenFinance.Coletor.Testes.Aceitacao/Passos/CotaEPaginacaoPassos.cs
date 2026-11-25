using System.Globalization;
using Microsoft.Extensions.Time.Testing;
using OpenFinance.Coletor.Captura.Cota;
using OpenFinance.Coletor.Coleta;
using OpenFinance.Coletor.Coleta.Agendamento;
using OpenFinance.Coletor.Coleta.Execucao;
using OpenFinance.Coletor.Contrato.Eventos;
using OpenFinance.Coletor.Dominio.Coleta;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Testes.Compartilhado.Coleta;
using Reqnroll;
using StackExchange.Redis;

namespace OpenFinance.Coletor.Testes.Aceitacao.Passos;

/// <summary>Os passos de <c>cota-e-limites.feature</c> e <c>paginacao.feature</c> (T018, T023, T026).</summary>
[Binding]
public sealed class CotaEPaginacaoPassos(ContextoDaColetaAtiva contexto)
{
    private static readonly string Transacoes = EndpointDe("accounts", "/accounts/{accountId}/transactions-current");
    private static readonly string Faturas = EndpointDe("credit-cards-accounts", "/accounts/{creditCardAccountId}/bills");

    private Task? _pendente;
    private long _qca;
    private int _fichas;
    private FakeTimeProvider? _relogio;
    private LimiteDeTrafegoRedis? _limite;
    private readonly string _transmissoraDoTpm = Guid.NewGuid().ToString("N");

    // RN30

    [Given(@"^que ""(.*)"" do Banco Estável chegou ao ritmo máximo no minuto$")]
    public async Task EndpointNoMaximo(string endpoint)
    {
        var limite = await LimiteAsync();
        for (var i = 0; i < 9; i++)
        {
            await limite.PegarFichaAsync(_transmissoraDoTpm, endpoint, 10, CancellationToken.None);
        }
    }

    [When(@"^o Coletor quer chamar ""(.*)"" no mesmo minuto$")]
    public async Task QuerChamarNoMesmoMinuto(string endpoint) =>
        _pendente = (await LimiteAsync()).PegarFichaAsync(_transmissoraDoTpm, endpoint, 10, CancellationToken.None).AsTask();

    [Then("a chamada deve ter ficha")]
    public async Task ChamadaTemFicha() => await _pendente!.WaitAsync(TimeSpan.FromSeconds(5));

    [When("o Coletor busca uma coleta de 3 páginas com uma repetição")]
    public async Task ColetaComUmaRepeticao()
    {
        (await contexto.AmbienteAsync()).Banco.Falhar(2, new FalhaProgramada(500));
        await contexto.ColetarAsync();
    }

    [Then("deve pedir {int} fichas")]
    public async Task DevePedirFichas(int fichas)
    {
        var ambiente = await contexto.AmbienteAsync();
        Assert.Equal(fichas, ambiente.Banco.Recebidas.Count);
        Assert.Equal(fichas, await SomaDoTpmAsync(ambiente));
    }

    // RN31

    [Given("que a Instituição A tem {long} consentimentos ativos com o Banco Estável")]
    public void QcaDaInstituicao(long qca) => _qca = qca;

    [Then("o TPM de um endpoint de classe alta deve ser {int}")]
    public void TpmDaAlta(int tpm) => Assert.Equal(tpm, FaixaDeTpm.Alta(_qca));

    // RN32

    [Given("que o endpoint tem TPM {int} e a fração configurada é {int}%")]
    public async Task TpmEFracao(int tpm, int fracao)
    {
        var limite = await LimiteAsync(fracao / 100.0);
        _pendente = Task.Run(async () =>
        {
            for (var i = 0; i <= tpm; i++)
            {
                await limite.PegarFichaAsync(_transmissoraDoTpm, "/accounts", tpm, CancellationToken.None);
                Interlocked.Increment(ref _fichas);
            }
        });
    }

    [When("o Coletor chama no mesmo minuto")]
    public async Task ChamaNoMesmoMinuto()
    {
        // Espera a contagem parar: o minuto falso não vira, então só cabem as fichas do teto.
        var anterior = -1;
        while (Volatile.Read(ref _fichas) != anterior)
        {
            anterior = Volatile.Read(ref _fichas);
            await Task.Delay(1_000);
        }
    }

    [Then("deve parar em {int} chamadas")]
    public void DevePararEm(int chamadas)
    {
        Assert.Equal(chamadas, Volatile.Read(ref _fichas));
        Assert.False(_pendente!.IsCompleted);
    }

    [Given(@"^que o ritmo chegou ao máximo às (\d+)h(\d+)m(\d+)s$")]
    public async Task RitmoNoMaximoAs(int hora, int minuto, int segundo)
    {
        _relogio = new FakeTimeProvider(new DateTimeOffset(2026, 11, 22, hora, minuto, segundo, TimeSpan.Zero));
        var limite = await LimiteAsync();
        for (var i = 0; i < 9; i++)
        {
            await limite.PegarFichaAsync(_transmissoraDoTpm, "/accounts", 10, CancellationToken.None);
        }
    }

    [When(@"^o Coletor tenta às (\d+)h(\d+)m(\d+)s$")]
    public async Task TentaAs(int hora, int minuto, int segundo)
    {
        _relogio!.SetUtcNow(new DateTimeOffset(2026, 11, 22, hora, minuto, segundo, TimeSpan.Zero));
        _pendente = (await LimiteAsync()).PegarFichaAsync(_transmissoraDoTpm, "/accounts", 10, CancellationToken.None).AsTask();
    }

    // RN33 e RN34

    [Given("que a primeira página respondeu {int}")]
    public async Task PrimeiraPaginaRespondeu(int status)
    {
        var ambiente = await contexto.AmbienteAsync();
        if (status != 200)
        {
            ambiente.Banco.Falhar(1, Enumerable.Repeat(new FalhaProgramada(status, RetryAfter: status == 429 ? 1 : null), 4).ToArray());
        }

        await contexto.ColetarAsync();
    }

    [Then("o consumo da cota deve somar {int}")]
    [Then("o consumo da cota deve continuar {int}")]
    public async Task ConsumoDaCota(int soma) => Assert.Equal(soma, (await LerCotaAsync(Transacoes)).Coleta);

    [When("o Coletor busca uma consulta de {int} páginas")]
    public async Task ConsultaDePaginas(int paginas)
    {
        (await contexto.AmbienteAsync()).Banco.Registros = paginas * 1000;
        await contexto.ColetarAsync();
    }

    [Given("que a cota mensal do endpoint é {int}")]
    public static void CotaMensal(int cota) => Assert.Equal(30, cota);

    [Given("a coleta ativa já recebeu {int} respostas 2XX no mês para esse objeto e cliente")]
    public async Task ColetaJaRecebeu(int respostas) => await GravarCotaAsync(Faturas, respostas, 0);

    [Given("a coleta ativa recebeu {int} respostas 2XX e os produtos receberam {int} no mês")]
    public async Task ColetaEProdutos(int coleta, int produtos) => await GravarCotaAsync(Faturas, coleta, produtos);

    [When("chega o próximo vencimento do fluxo")]
    public async Task ChegaOVencimento() => await contexto.ColetarAsync(FaturasDeMariana);

    [Then("o Coletor não deve chamar")]
    public async Task NaoDeveChamar()
    {
        Assert.Equal(DesfechoDaColeta.SemCota, contexto.Ultimo.Desfecho);
        Assert.Empty((await contexto.AmbienteAsync()).Banco.Recebidas);
    }

    [Then("o fluxo deve voltar no início do mês seguinte")]
    public void VoltaNoMesSeguinte() => Assert.Equal(MesDaCota.InicioDoMesSeguinte(DateTimeOffset.UtcNow), contexto.Ultimo.ProximoVencimento);

    [Given("que a cota é {int}, a coleta recebeu {int} respostas 2XX e a última coleta falhou")]
    public async Task CotaColetaEFalha(int cota, int coleta)
    {
        Assert.Equal(30, cota);
        await GravarCotaAsync(Faturas, coleta, 0);
    }

    [When("o Coletor repete a coleta")]
    public async Task RepeteAColeta() => await contexto.ColetarAsync(FaturasDeMariana);

    [Then("a repetição deve caber nos 20% da coleta")]
    public async Task RepeticaoCabe()
    {
        Assert.Equal(DesfechoDaColeta.Sucesso, contexto.Ultimo.Desfecho);
        Assert.Equal(6, (await LerCotaAsync(Faturas)).Coleta);
        await contexto.ColetarAsync(FaturasDeMariana);
        Assert.Equal(DesfechoDaColeta.SemCota, contexto.Ultimo.Desfecho);
    }

    [Given("que o Coletor reservou a cota")]
    public static void ReservouACota()
    {
        // A reserva acontece na coleta do passo seguinte, antes da primeira página.
    }

    [When("a primeira página responde {int}")]
    public async Task PrimeiraPaginaResponde(int status)
    {
        (await contexto.AmbienteAsync()).Banco.Falhar(1, Enumerable.Repeat(new FalhaProgramada(status), 4).ToArray());
        await contexto.ColetarAsync();
    }

    [Then("a reserva deve ser devolvida")]
    public async Task ReservaDevolvida() => Assert.Equal((0L, 0L, 0L), await LerCotaAsync(Transacoes));

    // RN35

    [Given(@"^que o gateway mediu (\d+) respostas 2XX de um app da Instituição A em ""(.*)"" para a conta de Mariana no mês$")]
    public async Task GatewayMediu(int respostas, string caminho)
    {
        var ambiente = await contexto.AmbienteAsync();
        var chave = await ChaveAsync(EndpointDe("accounts", caminho));
        for (var i = 0; i < respostas; i++)
        {
            await ambiente.Cota.ContarAsync(chave, CancellationToken.None);
        }
    }

    [When("o Coletor calcula a cota disponível desse endpoint, objeto e cliente")]
    public static void CalculaACota()
    {
        // A conta é lida no passo seguinte, na mesma chave que a reserva usa.
    }

    [Then("deve somar as {int} respostas ao consumo total")]
    public async Task SomaAoConsumoTotal(int respostas)
    {
        var (coleta, produtos, _) = await LerCotaAsync(EndpointDe("accounts", "/accounts/{accountId}/balances"));
        Assert.Equal(respostas, coleta + produtos);
    }

    // RN36 a RN39

    [Given(@"^que o Banco Restritivo responde 429 com ""Retry-After"" (.*)$")]
    public async Task Responde429(string retry)
    {
        (await contexto.AmbienteAsync()).Banco.Falhar(1, new FalhaProgramada(429, RetryAfter: retry == "ausente" ? null : int.Parse(retry, CultureInfo.InvariantCulture)));
        await contexto.ColetarAsync();
    }

    [Then(@"^o fluxo deve voltar em (\d+) s$")]
    public void VoltaEm(int segundos)
    {
        Assert.Equal(DesfechoDaColeta.AguardandoRetry, contexto.Ultimo.Desfecho);
        Assert.InRange(contexto.Ultimo.ProximoVencimento!.Value - DateTimeOffset.UtcNow, TimeSpan.FromSeconds(segundos - 5), TimeSpan.FromSeconds(segundos));
    }

    [Then("a contagem de falhas não deve mudar")]
    public void FalhasNaoMudam()
    {
        Assert.Contains(contexto.Ultimo.Desfecho, new[] { DesfechoDaColeta.AguardandoRetry, DesfechoDaColeta.LimiteMensal });
        Assert.False(PoliticaDeDesfecho.ContaFalha(contexto.Ultimo.Desfecho));
    }

    [Given(@"^que o Banco Restritivo responde 423 em (\d{4}-\d{2}-\d{2})$")]
    public async Task Responde423(string data)
    {
        (await contexto.AmbienteAsync()).Banco.Falhar(1, new FalhaProgramada(423));
        await contexto.ColetarAsync();
        Assert.Equal(DesfechoDaColeta.LimiteMensal, contexto.Ultimo.Desfecho);
        _relogio = new FakeTimeProvider(DateTimeOffset.Parse(data + "T15:00:00Z", CultureInfo.InvariantCulture));
    }

    [Then("o fluxo deve voltar no início de dezembro")]
    public void VoltaEmDezembro() =>
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 0, 0, 0, FusoDaColeta.Brasilia), DesfechoDaColeta.ProximoVencimento(DesfechoDaColeta.LimiteMensal, _relogio!.GetUtcNow()));

    [Given("que o Banco Instável responde 529")]
    public async Task Responde529()
    {
        (await contexto.AmbienteAsync()).Banco.Falhar(1, Enumerable.Repeat(new FalhaProgramada(529), 4).ToArray());
        await contexto.ColetarAsync();
    }

    [Then(@"^a coleta deve terminar com o desfecho ""(.*)""$")]
    [Then(@"^a chamada deve terminar com o desfecho ""(.*)""$")]
    public void TerminaCom(string desfecho) => Assert.Equal(desfecho, contexto.Ultimo.Desfecho);

    [Then("o Coletor deve reduzir o ritmo no Banco Instável pelo tempo configurado")]
    public async Task ReduzORitmo()
    {
        var ambiente = await contexto.AmbienteAsync();
        var freio = await ambiente.Redis.GetDatabase().KeyTimeToLiveAsync($"freio:{ambiente.Transmissora}");
        Assert.InRange(freio!.Value, TimeSpan.FromMinutes(4), TimeSpan.FromMinutes(5));
    }

    [When("o Banco Lento não responde em {int} s")]
    public async Task NaoRespondeEm(int segundos)
    {
        var ambiente = await contexto.AmbienteAsync();
        Assert.Equal(15, segundos);
        ambiente.Opcoes.Timeout = TimeSpan.FromMilliseconds(300);
        ambiente.Banco.Falhar(1, Enumerable.Repeat(new FalhaProgramada(200, Atraso: TimeSpan.FromSeconds(2)), 4).ToArray());
        await contexto.ColetarAsync();
    }

    [Then(@"^ser registrada com o ""statusCode"" (\d+)$")]
    public async Task RegistradaCom(int status) =>
        Assert.Contains((await contexto.AmbienteAsync()).Eventos<ChamadaCapturada>(), c => c.StatusCode == status);

    // Paginação

    [When(@"^o Coletor chama ""/transactions""$")]
    public async Task ChamaTransactions() => await contexto.ColetarAsync();

    [Then(@"^a URL deve ter ""page-size=1000""$")]
    public async Task UrlComPageSize() =>
        Assert.Contains("page-size=1000", (await contexto.AmbienteAsync()).Banco.Recebidas[0].Consulta, StringComparison.Ordinal);

    [Given("que o Banco Restritivo entrega no máximo {int} por página")]
    public async Task MaximoPorPagina(int maximo) => (await contexto.AmbienteAsync()).Banco.MaximoPorPagina = maximo;

    [When("o Coletor pagina")]
    [When("a paginação termina")]
    [When("a última página chega")]
    public async Task OColetorPagina() => await contexto.ColetarAsync();

    [Then("deve aceitar páginas de {int}")]
    public async Task AceitaPaginasDe(int tamanho)
    {
        Assert.Equal(DesfechoDaColeta.Sucesso, contexto.Ultimo.Desfecho);
        var resumo = Assert.Single((await contexto.AmbienteAsync()).Eventos<PaginacaoConcluida>());
        Assert.All(resumo.Pages, p => Assert.Equal(tamanho, p.Records));
    }

    [Given(@"^que a primeira página tem ""links.next"" com a ""pagination-key"" ""(.*)""$")]
    public static void NextComChave(string chave) => Assert.Equal("k1", chave);

    [When("o Coletor busca a página seguinte")]
    public async Task BuscaAPaginaSeguinte() => await contexto.ColetarAsync();

    [Then(@"^deve chamar exatamente a URL de ""links.next""$")]
    public async Task ChamaONext()
    {
        var segunda = (await contexto.AmbienteAsync()).Banco.Recebidas[1];
        Assert.Equal("/open-banking/accounts/v2/accounts/conta-mariana-1/transactions-current", segunda.Caminho);
        Assert.Equal("?page=2&page-size=1000&pagination-key=k1", segunda.Consulta);
    }

    [Given(@"^que a página (\d+) não tem ""links.next""$")]
    public async Task PaginaSemNext(int pagina)
    {
        (await contexto.AmbienteAsync()).Banco.Registros = pagina * 1000;
        await contexto.ColetarAsync();
    }

    [Then("o Coletor não deve chamar mais páginas")]
    public async Task NaoChamaMais() => Assert.Equal(3, (await contexto.AmbienteAsync()).Banco.Recebidas.Count);

    [Given("que o teto de duração é {int} minutos")]
    public async Task TetoDeDuracao(int minutos)
    {
        Assert.Equal(50, minutos);
        var ambiente = await contexto.AmbienteAsync();
        ambiente.Opcoes.Paginacao.Teto = TimeSpan.FromMilliseconds(5);
        ambiente.Banco.Falhar(1, new FalhaProgramada(500));
    }

    [When("a paginação passa de {int} minutos")]
    public async Task PassaDoTeto(int minutos) => await contexto.ColetarAsync();

    [Then("o Coletor deve encerrá-la")]
    public async Task EncerraAPaginacao()
    {
        Assert.Equal(DesfechoDaColeta.FalhaTransitoria, contexto.Ultimo.Desfecho);
        Assert.Empty((await contexto.AmbienteAsync()).Eventos<PaginacaoConcluida>());
    }

    [Then("a próxima coleta deve começar pela página {int}")]
    public async Task ProximaComecaPela(int pagina)
    {
        var ambiente = await contexto.AmbienteAsync();
        ambiente.Opcoes.Paginacao.Teto = TimeSpan.FromMinutes(50);
        var antes = ambiente.Banco.Recebidas.Count;
        await contexto.ColetarAsync();
        Assert.Equal(1, pagina);
        Assert.DoesNotContain("page=", ambiente.Banco.Recebidas[antes].Consulta, StringComparison.Ordinal);
    }

    [Given(@"^que o Banco Restritivo responde 422 ""(.*)"" na página (\d+)$")]
    public async Task Responde422(string codigo, int pagina)
    {
        var banco = (await contexto.AmbienteAsync()).Banco;
        banco.Registros = Math.Max(banco.Registros, (pagina * 1000) + 500);
        banco.Falhar(pagina, new FalhaProgramada(422, Corpo: $$"""{"errors":[{"code":"{{codigo}}","title":"t","detail":"d"}]}"""));
        await contexto.ColetarAsync();
    }

    [Then("a página não deve ser repetida")]
    public async Task PaginaNaoRepetida() =>
        Assert.Single((await contexto.AmbienteAsync()).Banco.Recebidas, r => r.Consulta.Contains("page=4", StringComparison.Ordinal));

    [Then(@"^o evento ""chamada.capturada"" do 422 deve ser entregue$")]
    public async Task ChamadaDo422Entregue() =>
        Assert.Contains((await contexto.AmbienteAsync()).Eventos<ChamadaCapturada>(), c => c.StatusCode == 422);

    [Given("que o Banco Estável responde 200 com uma chave nova para uma chave expirada")]
    public async Task ChaveNovaParaExpirada() => await contexto.ColetarAsync();

    [Then("o Coletor deve seguir a paginação normalmente")]
    public void SegueNormalmente() => Assert.Equal(DesfechoDaColeta.Sucesso, contexto.Ultimo.Desfecho);

    [Given(@"^que a página (\d+) responde (500|timeout) nas (\d+) primeiras tentativas$")]
    public async Task PaginaFalhaNasTentativas(int pagina, string falha, int vezes)
    {
        var ambiente = await contexto.AmbienteAsync();
        ambiente.Opcoes.Timeout = TimeSpan.FromMilliseconds(300);
        var resposta = falha == "500" ? new FalhaProgramada(500) : new FalhaProgramada(200, Atraso: TimeSpan.FromSeconds(2));
        ambiente.Banco.Falhar(pagina, Enumerable.Repeat(resposta, vezes).ToArray());
        await contexto.ColetarAsync();
    }

    [Then("o Coletor deve seguir com a página 2 na terceira tentativa")]
    public async Task SegueNaTerceira()
    {
        Assert.Equal(DesfechoDaColeta.Sucesso, contexto.Ultimo.Desfecho);
        Assert.Equal(3, (await contexto.AmbienteAsync()).Banco.Recebidas.Count(r => r.Consulta.Contains("page=2", StringComparison.Ordinal)));
    }

    [Then("o Coletor deve encerrar a paginação")]
    public void EncerraAPaginacaoPorTimeout() => Assert.Equal(DesfechoDaColeta.Timeout, contexto.Ultimo.Desfecho);

    [Given("que a página {int} foi repetida {int} vezes")]
    public async Task PaginaRepetida(int pagina, int vezes)
    {
        (await contexto.AmbienteAsync()).Banco.Falhar(pagina, Enumerable.Repeat(new FalhaProgramada(500), vezes).ToArray());
        await contexto.ColetarAsync();
    }

    [Then("o Coletor deve ter pedido uma ficha de TPM para cada repetição")]
    public async Task FichaPorRepeticao()
    {
        var ambiente = await contexto.AmbienteAsync();
        Assert.Equal(ambiente.Banco.Recebidas.Count, await SomaDoTpmAsync(ambiente));
    }

    [Given(@"^que a página (\d+) responde 429 com ""Retry-After"" (\d+)$")]
    public async Task PaginaResponde429(int pagina, int segundos)
    {
        (await contexto.AmbienteAsync()).Banco.Falhar(pagina, new FalhaProgramada(429, RetryAfter: segundos));
        await contexto.ColetarAsync();
    }

    [Then(@"^o Coletor deve esperar (\d+) s e repetir a página (\d+)$")]
    public async Task EsperaERepete(int segundos, int pagina)
    {
        var chamadas = (await contexto.AmbienteAsync()).Banco.Recebidas.Where(r => r.Consulta.Contains($"page={pagina}", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, chamadas.Count);
        Assert.True(chamadas[1].Em - chamadas[0].Em >= TimeSpan.FromSeconds(segundos - 0.2));
        Assert.Equal(DesfechoDaColeta.Sucesso, contexto.Ultimo.Desfecho);
    }

    [Given(@"^uma paginação de (\d+) páginas da Indústria Aurora no Banco Lento$")]
    public async Task PaginacaoDeDez(int paginas) => (await contexto.AmbienteAsync()).Banco.Registros = paginas * 1000;

    [When("a página 1 chega")]
    public async Task APaginaUmChega() => await contexto.ColetarAsync();

    [Then(@"^o evento ""resposta.capturada"" da página 1 deve ir para o buffer antes de a página 2 ser pedida$")]
    public async Task PaginaUmAntesDaDois()
    {
        var ambiente = await contexto.AmbienteAsync();
        var resposta = ambiente.Envio.Momentos.First(m => m.Evento is RespostaCapturada);
        var pedidoDaDois = ambiente.Banco.Recebidas.First(r => r.Consulta.Contains("page=2", StringComparison.Ordinal));
        Assert.True(resposta.Em <= pedidoDaDois.Em);
    }

    [Then("os registros da página 1 devem ir para a base de transações")]
    public async Task RegistrosNaBase() =>
        Assert.Contains((await contexto.AmbienteAsync()).BaseDeTransacoes.Paginas, p => p.Pagina == 1);

    [Given(@"^uma paginação de (\d+) páginas com ""meta.totalRecords"" (\d+)$")]
    public async Task PaginacaoComTotal(int paginas, int total)
    {
        Assert.Equal(paginas, (total + 999) / 1000);
        (await contexto.AmbienteAsync()).Banco.Registros = total;
    }

    [Then(@"^deve sair um evento ""paginacao.concluida"" com (\d+) páginas, (\d+) declarados, os registros recebidos e os identificadores de cada página$")]
    public async Task SaiOResumo(int paginas, int declarados)
    {
        var resumo = Assert.Single((await contexto.AmbienteAsync()).Eventos<PaginacaoConcluida>());
        Assert.Equal(paginas, resumo.Pages.Count);
        Assert.Equal(declarados, resumo.Pages[0].TotalRecordsDeclared);
        Assert.Equal(declarados, resumo.Pages.Sum(p => p.Records));
        Assert.All(resumo.Pages, p => Assert.Equal(p.Records, p.RecordIds.Count));
    }

    [Given(@"^um endpoint cujo contrato não declara ""meta.totalRecords""$")]
    public async Task SemTotalDeclarado() => (await contexto.AmbienteAsync()).Banco.SemTotalDeclarado = true;

    [Then(@"^o evento ""paginacao.concluida"" deve sair sem o total declarado$")]
    public async Task ResumoSemTotal() =>
        Assert.Null(Assert.Single((await contexto.AmbienteAsync()).Eventos<PaginacaoConcluida>()).Pages[0].TotalRecordsDeclared);

    [Given(@"^que a paginação terminou com ""paginacao_recusada""$")]
    public async Task TerminouRecusada()
    {
        (await contexto.AmbienteAsync()).Banco.Falhar(2, new FalhaProgramada(422, Corpo: """{"errors":[{"code":"PAGINATION_KEY_EXPIRED","title":"t","detail":"d"}]}"""));
        await contexto.ColetarAsync();
        Assert.Equal(DesfechoDaColeta.PaginacaoRecusada, contexto.Ultimo.Desfecho);
    }

    [Then(@"^não deve sair evento ""paginacao.concluida""$")]
    public async Task SemResumo() => Assert.Empty((await contexto.AmbienteAsync()).Eventos<PaginacaoConcluida>());

    private static FluxoPego FaturasDeMariana(AmbienteDaColetaAtiva ambiente) =>
        ambiente.Transacoes(familia: Familias.Cartao, fluxo: "faturas", resourceId: "cartao-mariana-1");

    /// <summary>O endpoint (prefixo e caminho) da maior versão do catálogo, como a coleta escolhe.</summary>
    private static string EndpointDe(string api, string caminho) =>
        AmbienteDaColetaAtiva.Catalogo.Operacoes
            .Where(o => o.Api == api && o.Caminho == caminho && o.Metodo == "GET")
            .OrderByDescending(o => int.Parse(o.VersaoNaUrl.TrimStart('v'), CultureInfo.InvariantCulture))
            .First().Endpoint;

    private async Task<LimiteDeTrafegoRedis> LimiteAsync(double fracao = 0.9)
    {
        if (_limite is not null && Math.Abs(fracao - 0.9) < 0.0001)
        {
            return _limite;
        }

        var ambiente = await contexto.AmbienteAsync();
        _relogio ??= new FakeTimeProvider(new DateTimeOffset(2026, 11, 22, 10, 25, 0, TimeSpan.Zero));
        _limite = new LimiteDeTrafegoRedis(ambiente.Redis, new OpcoesDaColetaAtiva { FracaoDoTpm = fracao }, ambiente.Coleta.Metricas, _relogio);
        return _limite;
    }

    private static async Task<long> SomaDoTpmAsync(AmbienteDaColetaAtiva ambiente)
    {
        var servidor = ambiente.Redis.GetServer(ambiente.Redis.GetEndPoints()[0]);
        long soma = 0;
        foreach (var chave in servidor.Keys(pattern: $"tpm:{ambiente.Transmissora}:*"))
        {
            soma += (long)await ambiente.Redis.GetDatabase().StringGetAsync(chave);
        }

        return soma;
    }

    private async Task<ChaveDaCota> ChaveAsync(string endpoint, string objeto = "conta-mariana-1")
    {
        var ambiente = await contexto.AmbienteAsync();
        var consentimento = (await ambiente.Coleta.ConsentimentoAsync("urn:bancoestavel:MARIANA01"))!;
        return new ChaveDaCota(ambiente.Transmissora, endpoint, objeto, consentimento["documentHash"].AsString, MesDaCota.Chave(DateTimeOffset.UtcNow));
    }

    private async Task<(long Coleta, long Produtos, long Reservado)> LerCotaAsync(string endpoint) =>
        await (await contexto.AmbienteAsync()).Cota.LerAsync(await ChaveAsync(endpoint, endpoint == Faturas ? "cartao-mariana-1" : "conta-mariana-1"));

    private async Task GravarCotaAsync(string endpoint, int coleta, int produtos)
    {
        var ambiente = await contexto.AmbienteAsync();
        var chave = CotaRedis.Chave(await ChaveAsync(endpoint, "cartao-mariana-1"));
        await ambiente.Redis.GetDatabase().HashSetAsync(chave, [new HashEntry("coleta", coleta), new HashEntry("produtos", produtos)]);
    }
}
