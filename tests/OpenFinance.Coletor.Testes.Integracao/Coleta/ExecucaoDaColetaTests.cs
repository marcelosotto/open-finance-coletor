using OpenFinance.Coletor.Captura.Cota;
using OpenFinance.Coletor.Contrato.Eventos;
using OpenFinance.Coletor.Dominio.Coleta;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Testes.Compartilhado.Coleta;
using OpenFinance.Coletor.Testes.Integracao.Infraestrutura;

namespace OpenFinance.Coletor.Testes.Integracao.Coleta;

/// <summary>A execução da coleta contra o banco falso, o MongoDB e o Redis (T011, T014, T024, US1, US2, US5).</summary>
public sealed class ExecucaoDaColetaTests(ContainersFixture containers) : IAsyncLifetime
{
    private AmbienteDaColetaAtiva _ambiente = null!;
    private LogsEmMemoria _logs = null!;

    private static DateOnly Hoje => FusoDaColeta.Hoje(DateTimeOffset.UtcNow);

    public async ValueTask InitializeAsync()
    {
        _logs = new LogsEmMemoria();
        _ambiente = await AmbienteDaColetaAtiva.CriarAsync(containers.ConexaoDoMongo, containers.ConexaoDoRedis, _logs);
    }

    public async ValueTask DisposeAsync() => await _ambiente.DisposeAsync();

    [Fact]
    public async Task Sem_data_coberta_coleta_doze_meses_em_tres_paginas_e_avanca_com_o_aceite()
    {
        var resultado = await _ambiente.Execucao.ExecutarAsync(_ambiente.Transacoes(), CancellationToken.None);

        Assert.Equal(DesfechoDaColeta.Sucesso, resultado.Desfecho);
        Assert.Equal(Hoje, resultado.DataCoberta);
        Assert.Null(resultado.ProximoVencimento);
        var recebidas = _ambiente.Banco.Recebidas;
        Assert.Equal(3, recebidas.Count);
        Assert.Equal("/open-banking/accounts/v2/accounts/conta-mariana-1/transactions", recebidas[0].Caminho);
        Assert.Contains($"fromBookingDate={Hoje.AddMonths(-12):yyyy-MM-dd}&toBookingDate={Hoje:yyyy-MM-dd}&page-size=1000", recebidas[0].Consulta, StringComparison.Ordinal);
        Assert.Contains("pagination-key=k1", recebidas[1].Consulta, StringComparison.Ordinal);
        Assert.All(recebidas, r => Assert.Equal("Bearer token-do-proxy-local", r.Autorizacao));
        Assert.Equal(3, recebidas.Select(r => r.Fapi).Distinct().Count());

        var chamadas = _ambiente.Eventos<ChamadaCapturada>();
        Assert.Equal(3, chamadas.Count);
        Assert.All(chamadas, c => Assert.Equal(Origens.Coleta, c.Source));
        Assert.Single(chamadas.Select(c => c.CorrelationId).Distinct());
        Assert.Equal(3, _ambiente.Eventos<RespostaCapturada>().Count);
        var resumo = Assert.Single(_ambiente.Eventos<PaginacaoConcluida>());
        Assert.Equal(3, resumo.Pages.Count);
        Assert.Equal(2500, resumo.Pages[0].TotalRecordsDeclared);
        Assert.Equal(2500, resumo.Pages.Sum(p => p.Records));
        Assert.Equal(resultado.CorrelationId, resumo.CorrelationId);
        Assert.Contains(resultado.CorrelationId, _ambiente.Aceites.Apagados);
        Assert.Equal(3, _ambiente.BaseDeTransacoes.Paginas.Count);
    }

    [Fact]
    public async Task Com_a_data_coberta_recente_usa_o_transactions_current()
    {
        var resultado = await _ambiente.Execucao.ExecutarAsync(_ambiente.Transacoes(Hoje.AddDays(-1)), CancellationToken.None);

        Assert.Equal(DesfechoDaColeta.Sucesso, resultado.Desfecho);
        Assert.EndsWith("/transactions-current", _ambiente.Banco.Recebidas[0].Caminho, StringComparison.Ordinal);
        Assert.Contains($"fromBookingDate={Hoje.AddDays(-1):yyyy-MM-dd}", _ambiente.Banco.Recebidas[0].Consulta, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sem_o_aceite_a_data_coberta_nao_avanca()
    {
        _ambiente.Aceites.Segurar = true;
        _ambiente.Opcoes.Aceite.Prazo = TimeSpan.FromMilliseconds(200);

        var resultado = await _ambiente.Execucao.ExecutarAsync(_ambiente.Transacoes(), CancellationToken.None);

        Assert.Equal(DesfechoDaColeta.FalhaNoEnvio, resultado.Desfecho);
        Assert.Null(resultado.DataCoberta);
        Assert.NotNull(resultado.ProximoVencimento);
    }

    [Fact]
    public async Task Pagamentos_sao_uma_foto_sem_datas_nem_resumo()
    {
        var resultado = await _ambiente.Execucao.ExecutarAsync(
            _ambiente.Transacoes(familia: Familias.Emprestimo, fluxo: "pagamentos", resourceId: "contrato-1"), CancellationToken.None);

        Assert.Equal(DesfechoDaColeta.Sucesso, resultado.Desfecho);
        var unica = Assert.Single(_ambiente.Banco.Recebidas);
        Assert.Equal("/open-banking/loans/v2/contracts/contrato-1/payments", unica.Caminho);
        Assert.Equal(string.Empty, unica.Consulta);
        Assert.Empty(_ambiente.Eventos<PaginacaoConcluida>());
    }

    [Theory]
    [InlineData("financiamento", "pagamentos", "/open-banking/financings/v2/contracts/contrato-1/payments")]
    [InlineData("adiantamento_a_depositantes", "pagamentos", "/open-banking/unarranged-accounts-overdraft/v2/contracts/contrato-1/payments")]
    [InlineData("direitos_creditorios", "pagamentos", "/open-banking/invoice-financings/v2/contracts/contrato-1/payments")]
    public async Task Os_pagamentos_dos_contratos_de_credito_sao_uma_foto_sem_data_coberta(string familia, string fluxo, string caminho)
    {
        var resultado = await _ambiente.Execucao.ExecutarAsync(_ambiente.Transacoes(familia: familia, fluxo: fluxo, resourceId: "contrato-1"), CancellationToken.None);

        Assert.Equal(DesfechoDaColeta.Sucesso, resultado.Desfecho);
        Assert.Null(resultado.DataCoberta);
        var unica = Assert.Single(_ambiente.Banco.Recebidas);
        Assert.Equal(caminho, unica.Caminho);
        Assert.Equal(string.Empty, unica.Consulta);
        Assert.Empty(_ambiente.Eventos<PaginacaoConcluida>());
        Assert.All(_ambiente.BaseDeTransacoes.Paginas, p => Assert.Equal(familia, p.Familia));
    }

    [Fact]
    public async Task Os_eventos_de_cambio_paginam_sem_filtro_de_data_e_sem_data_coberta()
    {
        _ambiente.Banco.Registros = 30;

        var resultado = await _ambiente.Execucao.ExecutarAsync(
            _ambiente.Transacoes(familia: Familias.Cambio, fluxo: "eventos", resourceId: "operacao-1"), CancellationToken.None);

        Assert.Equal(DesfechoDaColeta.Sucesso, resultado.Desfecho);
        Assert.Null(resultado.DataCoberta);
        var primeira = _ambiente.Banco.Recebidas[0];
        Assert.Equal("/open-banking/exchanges/v1/operations/operacao-1/events", primeira.Caminho);
        Assert.Equal("?page-size=1000", primeira.Consulta);
        var resumo = Assert.Single(_ambiente.Eventos<PaginacaoConcluida>());
        Assert.Equal("/open-banking/exchanges/v1/operations/{operationId}/events", resumo.Endpoint);
        Assert.Equal(30, resumo.Pages.Sum(p => p.Records));
        Assert.Contains("eventSequenceNumber-0", resumo.Pages[0].RecordIds);
    }

    [Theory]
    [InlineData("renda_fixa_bancaria", "bank-fixed-incomes", "fromTransactionDate", "toTransactionDate")]
    [InlineData("renda_fixa_credito", "credit-fixed-incomes", "fromTransactionDate", "toTransactionDate")]
    [InlineData("renda_variavel", "variable-incomes", "fromTransactionDate", "toTransactionDate")]
    [InlineData("tesouro_direto", "treasure-titles", "fromTransactionDate", "toTransactionDate")]
    [InlineData("fundos", "funds", "fromTransactionConversionDate", "toTransactionConversionDate")]
    public async Task As_transacoes_de_investimento_andam_pela_data_coberta(string familia, string api, string de, string ate)
    {
        var inicial = await _ambiente.Execucao.ExecutarAsync(
            _ambiente.Transacoes(familia: familia, resourceId: "investimento-1"), CancellationToken.None);
        var primeira = _ambiente.Banco.Recebidas[0];
        _ambiente.Banco.Limpar();
        var rotina = await _ambiente.Execucao.ExecutarAsync(
            _ambiente.Transacoes(Hoje.AddDays(-2), familia, resourceId: "investimento-1"), CancellationToken.None);

        Assert.Equal(DesfechoDaColeta.Sucesso, inicial.Desfecho);
        Assert.Equal(Hoje, inicial.DataCoberta);
        Assert.Equal($"/open-banking/{api}/v1/investments/investimento-1/transactions", primeira.Caminho);
        Assert.Contains($"{de}={Hoje.AddMonths(-12):yyyy-MM-dd}&{ate}={Hoje:yyyy-MM-dd}&page-size=1000", primeira.Consulta, StringComparison.Ordinal);
        Assert.Equal(DesfechoDaColeta.Sucesso, rotina.Desfecho);
        Assert.Equal(Hoje, rotina.DataCoberta);
        Assert.Equal($"/open-banking/{api}/v1/investments/investimento-1/transactions-current", _ambiente.Banco.Recebidas[0].Caminho);
        Assert.Contains($"{de}={Hoje.AddDays(-2):yyyy-MM-dd}", _ambiente.Banco.Recebidas[0].Consulta, StringComparison.Ordinal);
        Assert.Contains(_ambiente.Eventos<PaginacaoConcluida>(), r => r.Endpoint == $"/open-banking/{api}/v1/investments/{{investmentId}}/transactions-current");
    }

    [Fact]
    public async Task O_202_sem_corpo_da_api_de_recursos_fora_do_prazo_e_falha_e_nao_apaga_os_recursos()
    {
        _ambiente.Banco.Recursos.Add(("ACCOUNT", "conta-mariana-1", "AVAILABLE"));
        var recursos = _ambiente.Transacoes(familia: Familias.Recursos, fluxo: Familias.Recursos, resourceId: "urn:bancoestavel:MARIANA01");
        Assert.Equal(DesfechoDaColeta.Sucesso, (await _ambiente.Execucao.ExecutarAsync(recursos, CancellationToken.None)).Desfecho);
        _ambiente.Banco.Falhar(1, new FalhaProgramada(202, Corpo: string.Empty));

        var resultado = await _ambiente.Execucao.ExecutarAsync(recursos, CancellationToken.None);

        Assert.Equal(DesfechoDaColeta.FalhaTransitoria, resultado.Desfecho);
        Assert.Equal("202", resultado.CodigoDeErro);
        Assert.NotNull(resultado.ProximoVencimento);
        var fluxo = await _ambiente.Coleta.FluxoAsync($"{_ambiente.Transmissora}:contas:conta-mariana-1:transacoes");
        Assert.True(fluxo["recursoDisponivel"].AsBoolean);
        Assert.Equal("ativo", fluxo["estado"].AsString);
    }

    [Fact]
    public async Task O_202_da_api_de_recursos_no_prazo_de_preparacao_nao_e_falha()
    {
        var criado = DateTimeOffset.UtcNow.AddSeconds(-50);
        var recursos = _ambiente.Transacoes(familia: Familias.Recursos, fluxo: Familias.Recursos, resourceId: "urn:bancoestavel:MARIANA01", criadoEm: criado);
        _ambiente.Banco.Falhar(1, new FalhaProgramada(202, Corpo: string.Empty));
        var antes = DateTimeOffset.UtcNow;

        var resultado = await _ambiente.Execucao.ExecutarAsync(recursos, CancellationToken.None);

        Assert.Equal(DesfechoDaColeta.EmPreparacao, resultado.Desfecho);
        Assert.Equal("202", resultado.CodigoDeErro);
        Assert.False(PoliticaDeDesfecho.ContaFalha(resultado.Desfecho));
        Assert.InRange(resultado.ProximoVencimento!.Value, antes.AddSeconds(49), DateTimeOffset.UtcNow.AddSeconds(60));
        var chamada = resultado.Falha!.Chamada!;
        Assert.Equal(202, chamada.Status);
        Assert.Equal(CorpoDaFalha.Vazio, chamada.MotivoSemCorpo);
        Assert.Equal("/open-banking/resources/v3/resources", chamada.Endpoint);
    }

    [Fact]
    public async Task O_500_guarda_a_chamada_com_o_envelope_e_as_repeticoes()
    {
        const string envelope = """{"errors":[{"code":"INTERNAL_ERROR","title":"Erro interno","detail":"Falha simulada"}],"meta":{"requestDateTime":"2026-12-03T22:00:00Z"}}""";
        _ambiente.Banco.Falhar(1, Enumerable.Repeat(new FalhaProgramada(500, Corpo: envelope), 10).ToArray());

        var resultado = await _ambiente.Execucao.ExecutarAsync(_ambiente.Transacoes(Hoje.AddDays(-1)), CancellationToken.None);

        Assert.Equal(DesfechoDaColeta.FalhaTransitoria, resultado.Desfecho);
        Assert.Equal("/open-banking/accounts/v2/accounts/{accountId}/transactions-current", resultado.Endpoint);
        var falha = resultado.Falha!;
        Assert.Equal("500", falha.Codigo);
        var chamada = falha.Chamada!;
        Assert.Equal(500, chamada.Status);
        Assert.False(chamada.Timeout);
        Assert.StartsWith("/open-banking/accounts/v2/accounts/conta-mariana-1/transactions-current?", chamada.Url, StringComparison.Ordinal);
        Assert.Equal(resultado.CorrelationId, chamada.CorrelationId);
        Assert.Equal(_ambiente.Banco.Recebidas[^1].Fapi, chamada.FapiInteractionId);
        Assert.Equal(_ambiente.Opcoes.Paginacao.Repeticoes, chamada.Repeticoes);
        Assert.Equal(["INTERNAL_ERROR"], chamada.ErrosOficiais);
        Assert.Equal(envelope, chamada.Corpo);
        var execucao = Assert.Single(_ambiente.BaseDeTransacoes.Execucoes);
        Assert.Equal("500", execucao.Codigo);
        Assert.True(execucao.ContaFalha);
        Assert.Equal(resultado.Endpoint, execucao.Endpoint);
        Assert.Same(chamada, execucao.Chamada);
    }

    [Fact]
    public async Task O_corpo_de_dados_da_ultima_chamada_nao_e_guardado()
    {
        _ambiente.Aceites.Segurar = true;
        _ambiente.Opcoes.Aceite.Prazo = TimeSpan.FromMilliseconds(200);

        var resultado = await _ambiente.Execucao.ExecutarAsync(_ambiente.Transacoes(), CancellationToken.None);

        Assert.Equal(DesfechoDaColeta.FalhaNoEnvio, resultado.Desfecho);
        var chamada = resultado.Falha!.Chamada!;
        Assert.Equal(200, chamada.Status);
        Assert.Null(chamada.Corpo);
        Assert.Equal(CorpoDaFalha.ForaDoEnvelope, chamada.MotivoSemCorpo);
    }

    [Fact]
    public async Task O_sucesso_nao_traz_ultima_falha()
    {
        var resultado = await _ambiente.Execucao.ExecutarAsync(_ambiente.Transacoes(), CancellationToken.None);

        Assert.Equal(DesfechoDaColeta.Sucesso, resultado.Desfecho);
        Assert.Null(resultado.Falha);
        Assert.Equal("/open-banking/accounts/v2/accounts/{accountId}/transactions", resultado.Endpoint);
        var execucao = Assert.Single(_ambiente.BaseDeTransacoes.Execucoes);
        Assert.Equal("sucesso", execucao.Desfecho);
        Assert.Null(execucao.Codigo);
        Assert.Null(execucao.Chamada);
        Assert.False(execucao.ContaFalha);
    }

    [Theory]
    [InlineData(200, "{\"links\":{\"self\":\"x\"},\"meta\":{}}", "resposta_sem_dados")]
    [InlineData(200, "não é json", "resposta_sem_dados")]
    [InlineData(204, "", "204")]
    public async Task Um_2xx_sem_data_nao_avanca_a_data_coberta(int status, string corpo, string codigo)
    {
        _ambiente.Banco.Falhar(1, new FalhaProgramada(status, Corpo: corpo));

        var resultado = await _ambiente.Execucao.ExecutarAsync(_ambiente.Transacoes(Hoje.AddDays(-1)), CancellationToken.None);

        Assert.Equal(DesfechoDaColeta.FalhaTransitoria, resultado.Desfecho);
        Assert.Equal(codigo, resultado.CodigoDeErro);
        Assert.Null(resultado.DataCoberta);
        Assert.Empty(_ambiente.Eventos<PaginacaoConcluida>());
        Assert.Empty(_ambiente.BaseDeTransacoes.Paginas);
    }

    [Fact]
    public async Task O_fluxo_recursos_chama_a_api_de_recursos_e_aplica_o_resultado()
    {
        _ambiente.Banco.Recursos.Add(("ACCOUNT", "conta-mariana-1", "AVAILABLE"));
        _ambiente.Banco.Recursos.Add(("ACCOUNT", "conta-mariana-2", "TEMPORARILY_UNAVAILABLE"));
        var recursos = _ambiente.Transacoes(familia: Familias.Recursos, fluxo: Familias.Recursos, resourceId: "urn:bancoestavel:MARIANA01");

        var resultado = await _ambiente.Execucao.ExecutarAsync(recursos, CancellationToken.None);

        Assert.Equal(DesfechoDaColeta.Sucesso, resultado.Desfecho);
        Assert.Equal("/open-banking/resources/v3/resources", _ambiente.Banco.Recebidas[0].Caminho);
        Assert.True((await _ambiente.Coleta.FluxoAsync($"{_ambiente.Transmissora}:contas:conta-mariana-1:transacoes"))["recursoDisponivel"].AsBoolean);
        Assert.False((await _ambiente.Coleta.FluxoAsync($"{_ambiente.Transmissora}:contas:conta-mariana-2:transacoes"))["recursoDisponivel"].AsBoolean);
        Assert.Empty(_ambiente.BaseDeTransacoes.Paginas);
    }

    [Fact]
    public async Task O_banco_com_maximo_menor_e_aceito_pagina_por_pagina()
    {
        _ambiente.Banco.MaximoPorPagina = 500;

        var resultado = await _ambiente.Execucao.ExecutarAsync(_ambiente.Transacoes(), CancellationToken.None);

        Assert.Equal(DesfechoDaColeta.Sucesso, resultado.Desfecho);
        Assert.Equal(5, _ambiente.Banco.Recebidas.Count);
        Assert.Equal(5, Assert.Single(_ambiente.Eventos<PaginacaoConcluida>()).Pages.Count);
    }

    [Fact]
    public async Task Uma_pagina_com_500_e_repetida_na_mesma_url_e_a_cota_conta_uma_vez()
    {
        _ambiente.Banco.Falhar(2, new FalhaProgramada(500), new FalhaProgramada(500));

        var resultado = await _ambiente.Execucao.ExecutarAsync(_ambiente.Transacoes(), CancellationToken.None);

        Assert.Equal(DesfechoDaColeta.Sucesso, resultado.Desfecho);
        var pagina2 = _ambiente.Banco.Recebidas.Where(r => r.Consulta.Contains("page=2", StringComparison.Ordinal)).ToList();
        Assert.Equal(3, pagina2.Count);
        Assert.Single(pagina2.Select(r => r.Consulta).Distinct());
        Assert.Equal((1, 0, 0), await LerCotaAsync());
    }

    [Fact]
    public async Task Timeout_em_todas_as_tentativas_encerra_com_timeout()
    {
        _ambiente.Opcoes.Timeout = TimeSpan.FromMilliseconds(300);
        var lento = new FalhaProgramada(200, Atraso: TimeSpan.FromSeconds(2));
        _ambiente.Banco.Falhar(2, lento, lento, lento, lento);

        var resultado = await _ambiente.Execucao.ExecutarAsync(_ambiente.Transacoes(), CancellationToken.None);

        Assert.Equal(DesfechoDaColeta.Timeout, resultado.Desfecho);
        Assert.Contains(_ambiente.Eventos<ChamadaCapturada>(), c => c.StatusCode == 408);
        Assert.Empty(_ambiente.Eventos<PaginacaoConcluida>());
    }

    [Fact]
    public async Task Chave_recusada_com_422_encerra_sem_repetir_e_o_422_e_capturado()
    {
        _ambiente.Banco.Falhar(2, new FalhaProgramada(422, Corpo: """{"errors":[{"code":"PAGINATION_KEY_EXPIRED","title":"x","detail":"x"}]}"""));

        var resultado = await _ambiente.Execucao.ExecutarAsync(_ambiente.Transacoes(), CancellationToken.None);

        Assert.Equal(DesfechoDaColeta.PaginacaoRecusada, resultado.Desfecho);
        Assert.Single(_ambiente.Banco.Recebidas, r => r.Consulta.Contains("page=2", StringComparison.Ordinal));
        Assert.Contains(_ambiente.Eventos<ChamadaCapturada>(), c => c.StatusCode == 422);
        Assert.Empty(_ambiente.Eventos<PaginacaoConcluida>());
    }

    [Fact]
    public async Task Um_429_na_primeira_pagina_volta_no_retry_after_e_devolve_a_reserva()
    {
        _ambiente.Banco.Falhar(1, new FalhaProgramada(429, RetryAfter: 30));
        var antes = DateTimeOffset.UtcNow;

        var resultado = await _ambiente.Execucao.ExecutarAsync(_ambiente.Transacoes(), CancellationToken.None);

        Assert.Equal(DesfechoDaColeta.AguardandoRetry, resultado.Desfecho);
        Assert.InRange(resultado.ProximoVencimento!.Value, antes.AddSeconds(29), DateTimeOffset.UtcNow.AddSeconds(31));
        Assert.Equal((0, 0, 0), await LerCotaAsync());
    }

    [Fact]
    public async Task Um_429_numa_pagina_seguinte_espera_e_repete_a_mesma_pagina()
    {
        _ambiente.Banco.Falhar(3, new FalhaProgramada(429, RetryAfter: 1));

        var resultado = await _ambiente.Execucao.ExecutarAsync(_ambiente.Transacoes(), CancellationToken.None);

        Assert.Equal(DesfechoDaColeta.Sucesso, resultado.Desfecho);
        var pagina3 = _ambiente.Banco.Recebidas.Where(r => r.Consulta.Contains("page=3", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, pagina3.Count);
        Assert.True(pagina3[1].Em - pagina3[0].Em >= TimeSpan.FromMilliseconds(900));
    }

    [Fact]
    public async Task Um_423_leva_ao_mes_seguinte()
    {
        _ambiente.Banco.Falhar(1, new FalhaProgramada(423));

        var resultado = await _ambiente.Execucao.ExecutarAsync(_ambiente.Transacoes(), CancellationToken.None);

        Assert.Equal(DesfechoDaColeta.LimiteMensal, resultado.Desfecho);
        Assert.Equal(MesDaCota.InicioDoMesSeguinte(DateTimeOffset.UtcNow), resultado.ProximoVencimento);
    }

    private const string RecusaDoProxy = """{"type":"urn:proxy:token-recusado","title":"Token do proxy recusado"}""";

    [Fact]
    public async Task Um_401_do_proxy_pede_token_novo_uma_vez_e_nao_bloqueia()
    {
        _ambiente.Banco.Falhar(1, new FalhaProgramada(401, Corpo: RecusaDoProxy), new FalhaProgramada(401, Corpo: RecusaDoProxy));

        var resultado = await _ambiente.Execucao.ExecutarAsync(_ambiente.Transacoes(), CancellationToken.None);

        Assert.Equal((DesfechoDaColeta.FalhaTransitoria, "token_do_proxy_recusado"), (resultado.Desfecho, resultado.CodigoDeErro));
        Assert.Equal(2, _ambiente.Banco.Recebidas.Count);
    }

    [Fact]
    public async Task Um_401_do_proxy_seguido_de_sucesso_coleta()
    {
        _ambiente.Banco.Falhar(1, new FalhaProgramada(401, Corpo: RecusaDoProxy));

        var resultado = await _ambiente.Execucao.ExecutarAsync(_ambiente.Transacoes(), CancellationToken.None);

        Assert.Equal(DesfechoDaColeta.Sucesso, resultado.Desfecho);
    }

    [Fact]
    public async Task Um_401_do_banco_no_envelope_do_open_finance_e_consentimento_sem_validade()
    {
        _ambiente.Banco.Falhar(1, new FalhaProgramada(401));

        var resultado = await _ambiente.Execucao.ExecutarAsync(_ambiente.Transacoes(), CancellationToken.None);

        Assert.Equal((DesfechoDaColeta.NaoAutorizado, "401"), (resultado.Desfecho, resultado.CodigoDeErro));
        Assert.Single(_ambiente.Banco.Recebidas);
    }

    [Theory]
    [InlineData("STATUS_RESOURCE_TEMPORARILY_UNAVAILABLE", DesfechoDaColeta.RecursoIndisponivelTemporario, "STATUS_RESOURCE_TEMPORARILY_UNAVAILABLE")]
    [InlineData("STATUS_RESOURCE_PENDING_AUTHORISATION", DesfechoDaColeta.RecursoIndisponivelTemporario, "STATUS_RESOURCE_PENDING_AUTHORISATION")]
    [InlineData("STATUS_RESOURCE_UNAVAILABLE", DesfechoDaColeta.RecursoIndisponivel, "STATUS_RESOURCE_UNAVAILABLE")]
    [InlineData("FORBIDDEN", DesfechoDaColeta.FalhaTransitoria, "403")]
    public async Task O_403_depende_do_estado_do_recurso(string codigo, string desfecho, string codigoGravado)
    {
        _ambiente.Banco.Falhar(1, new FalhaProgramada(403, Corpo: $$"""{"errors":[{"code":"{{codigo}}","title":"x","detail":"x"}]}"""));

        var resultado = await _ambiente.Execucao.ExecutarAsync(_ambiente.Transacoes(), CancellationToken.None);

        Assert.Equal((desfecho, codigoGravado), (resultado.Desfecho, resultado.CodigoDeErro));
        Assert.Single(_ambiente.Banco.Recebidas);
    }

    [Theory]
    [InlineData("PARAMETRO_INVALIDO")]
    [InlineData("PARAMETRO_NAO_INFORMADO")]
    public async Task O_422_de_parametro_e_defeito_nosso_e_alerta(string codigo)
    {
        _ambiente.Banco.Falhar(1, new FalhaProgramada(422, Corpo: $$"""{"errors":[{"code":"{{codigo}}","title":"x","detail":"x"}]}"""));

        var resultado = await _ambiente.Execucao.ExecutarAsync(_ambiente.Transacoes(), CancellationToken.None);

        Assert.Equal((DesfechoDaColeta.ParametroInvalido, codigo), (resultado.Desfecho, resultado.CodigoDeErro));
        Assert.Equal(1, _ambiente.Coleta.Medidas.Soma("coletor.coleta.parametros_invalidos", ("codigo", codigo)));
    }

    [Fact]
    public async Task Outro_status_e_falha_transitoria_com_o_codigo()
    {
        _ambiente.Banco.Falhar(1, new FalhaProgramada(404));

        var resultado = await _ambiente.Execucao.ExecutarAsync(_ambiente.Transacoes(), CancellationToken.None);

        Assert.Equal((DesfechoDaColeta.FalhaTransitoria, "404"), (resultado.Desfecho, resultado.CodigoDeErro));
    }

    [Fact]
    public async Task Sem_cota_nao_chama()
    {
        var chave = Chave("/open-banking/accounts/v2/accounts/{accountId}/transactions");
        // A cota do /transactions é 8: a coleta só pode usar 1 no mês (20%).
        Assert.True(await _ambiente.Cota.ReservarAsync(chave, 8, CancellationToken.None));
        await _ambiente.Cota.ConfirmarAsync(chave, CancellationToken.None);

        var resultado = await _ambiente.Execucao.ExecutarAsync(_ambiente.Transacoes(), CancellationToken.None);

        Assert.Equal(DesfechoDaColeta.SemCota, resultado.Desfecho);
        Assert.Empty(_ambiente.Banco.Recebidas);
    }

    [Fact]
    public async Task Uma_versao_desligada_nao_e_usada()
    {
        _ambiente.DesligarVersao("accounts:v2");

        var resultado = await _ambiente.Execucao.ExecutarAsync(_ambiente.Transacoes(), CancellationToken.None);

        // O catálogo só tem a v2 de Contas: desligada, não há versão para a coleta, e nada é chamado.
        Assert.Equal(DesfechoDaColeta.FalhaTransitoria, resultado.Desfecho);
        Assert.Empty(_ambiente.Banco.Recebidas);
    }

    [Fact]
    public async Task Nenhum_token_vai_para_os_eventos_nem_os_logs()
    {
        await _ambiente.Execucao.ExecutarAsync(_ambiente.Transacoes(), CancellationToken.None);

        var eventos = string.Join('\n', _ambiente.Envio.Eventos.Select(e => System.Text.Json.JsonSerializer.Serialize<object>(e)));
        Assert.DoesNotContain("token-do-proxy-local", eventos, StringComparison.Ordinal);
        Assert.DoesNotContain("token-do-proxy-local", _logs.Tudo, StringComparison.Ordinal);
    }

    private ChaveDaCota Chave(string endpoint)
    {
        var consentimento = _ambiente.Coleta.ConsentimentoAsync("urn:bancoestavel:MARIANA01").GetAwaiter().GetResult()!;
        return new ChaveDaCota(_ambiente.Transmissora, endpoint, "conta-mariana-1", consentimento["documentHash"].AsString, MesDaCota.Chave(DateTimeOffset.UtcNow));
    }

    private async Task<(long, long, long)> LerCotaAsync() =>
        await _ambiente.Cota.LerAsync(Chave("/open-banking/accounts/v2/accounts/{accountId}/transactions"));
}
