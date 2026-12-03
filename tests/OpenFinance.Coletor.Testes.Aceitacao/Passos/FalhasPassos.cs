using System.Globalization;
using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta;
using OpenFinance.Coletor.Coleta.Agendamento;
using OpenFinance.Coletor.Coleta.Execucao;
using OpenFinance.Coletor.Coleta.Fluxos;
using OpenFinance.Coletor.Coleta.Operacao;
using OpenFinance.Coletor.Dominio.Coleta;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Infra.Fluxos;
using OpenFinance.Coletor.Testes.Compartilhado.Coleta;
using Reqnroll;

namespace OpenFinance.Coletor.Testes.Aceitacao.Passos;

/// <summary>
/// <c>falhas-e-quarentena.feature</c> (T008, T011, T015): a coleta contra o banco falso, a política de desfecho e a
/// gravação no MongoDB, e a reativação com a auditoria.
/// </summary>
[Binding]
public sealed class FalhasPassos(ContextoDaColetaAtiva contexto)
{
    private const string Mariana = "urn:bancoestavel:MARIANA01";
    private const string RecusaDoProxy = """{"type":"urn:proxy:token-recusado","title":"Token do proxy recusado"}""";

    private readonly List<string> _ids = [];
    private int _falhas;
    private bool _desligarDurante;
    private DateTimeOffset _gravadoEm;
    private int _criadoHaMinutos;
    private ReacaoAoDesfecho? _reacao;
    private PedidoInvalidoException? _recusa;
    private IReadOnlyList<ResultadoDaReativacao> _resultados = [];

    private static string Estado(string texto) => texto switch
    {
        "em quarentena" => EstadosDoFluxo.EmQuarentena,
        _ => texto,
    };

    private async Task<IMongoCollection<BsonDocument>> FluxosAsync() =>
        (await contexto.AmbienteAsync()).Coleta.Banco.GetCollection<BsonDocument>(ColecoesDaColeta.Fluxos);

    private async Task<BsonDocument> FluxoAsync(string? id = null) =>
        await (await FluxosAsync()).Find(Builders<BsonDocument>.Filter.Eq("_id", id ?? _ids[0])).FirstAsync();

    /// <summary>Cria os fluxos de Mariana no estado e com as falhas dadas; o primeiro é o fluxo coletado pelo cenário.</summary>
    private async Task PrepararAsync(int falhas, string estado = EstadosDoFluxo.Ativo, int quantidade = 1, string consentId = Mariana)
    {
        var ambiente = await contexto.AmbienteAsync();
        await Indices.CriarAsync(ambiente.Coleta.Banco, CancellationToken.None);
        var desejados = Enumerable.Range(0, quantidade).Select(i => new FluxoDesejado
        {
            Transmissora = ambiente.Transmissora,
            ConsentId = consentId,
            Familia = Familias.Contas,
            ResourceId = i == 0 ? "conta-mariana-1" : $"conta-mariana-{i + 1}",
            Fluxo = "transacoes",
            Estado = EstadosDoFluxo.Ativo,
            ConsentimentoAutorizado = true,
            RecursoDisponivel = true,
            Periodicidade = "P1D",
        }).ToList();
        await ambiente.Coleta.Fluxos.GarantirAsync(desejados, DateTimeOffset.UtcNow, CancellationToken.None);
        _ids.AddRange(desejados.Select(d => d.Id));
        await (await FluxosAsync()).UpdateManyAsync(
            Builders<BsonDocument>.Filter.In("_id", desejados.Select(d => d.Id)),
            Builders<BsonDocument>.Update.Combine(
                Builders<BsonDocument>.Update.Set("falhasSeguidas", falhas),
                Builders<BsonDocument>.Update.Set("estado", estado)));
        _falhas = falhas;
    }

    /// <summary>Coleta o fluxo de Mariana como o laço faz: executa, aplica a política e grava com a cerca.</summary>
    private async Task ColetarAsync(ResultadoDaExecucao? programado = null)
    {
        if (_ids.Count == 0)
        {
            await PrepararAsync(0);
        }

        var ambiente = await contexto.AmbienteAsync();
        var pego = ambiente.Transacoes(FusoDaColeta.Hoje(DateTimeOffset.UtcNow).AddDays(-1)) with { FalhasSeguidas = _falhas };
        var resultado = programado ?? await ambiente.Execucao.ExecutarAsync(pego, CancellationToken.None);
        contexto.Resultados.Add(resultado);
        var colecao = await FluxosAsync();
        await colecao.UpdateOneAsync(
            Builders<BsonDocument>.Filter.Eq("_id", _ids[0]),
            Builders<BsonDocument>.Update.Combine(
                Builders<BsonDocument>.Update.Set("leaseDono", pego.LeaseDono),
                Builders<BsonDocument>.Update.Set("leaseNumero", pego.LeaseNumero)));
        if (_desligarDurante)
        {
            await colecao.UpdateOneAsync(Builders<BsonDocument>.Filter.Eq("_id", _ids[0]), Builders<BsonDocument>.Update.Set("estado", EstadosDoFluxo.Desligado));
        }

        _gravadoEm = DateTimeOffset.UtcNow;
        var reacao = PoliticaDeDesfecho.Aplicar(resultado.Desfecho, pego.FalhasSeguidas, _gravadoEm, resultado.ProximoVencimento, 0);
        Assert.True(await ambiente.Coleta.Fluxos.GravarResultadoAsync(pego, resultado with { Reacao = reacao }, _gravadoEm, CancellationToken.None));
        _falhas = reacao.FalhasSeguidas;
    }

    private async Task<ReativacaoDeFluxos> ReativacaoAsync()
    {
        var ambiente = await contexto.AmbienteAsync();
        return new ReativacaoDeFluxos(
            ambiente.Coleta.Fluxos,
            ambiente.Coleta.Base,
            new ConsentimentoNaTransmissora(new ClienteDoProxy(new HttpClient(), ambiente.Opcoes, TimeProvider.System), ambiente.Token, ambiente.Trafego, AmbienteDaColetaAtiva.Catalogo),
            new AuditoriaMongo(ambiente.Coleta.Banco),
            ambiente.Coleta.Configuracao,
            ambiente.Coleta.Metricas,
            TimeProvider.System,
            NullLogger<ReativacaoDeFluxos>.Instance);
    }

    private async Task ReativarAsync(FiltroDeFluxos filtro, string? motivo)
    {
        try
        {
            _resultados = await (await ReativacaoAsync()).ReativarAsync(new PedidoDeReativacao(filtro, "otavio", motivo, "correlacao-1"), CancellationToken.None);
        }
        catch (PedidoInvalidoException erro)
        {
            _recusa = erro;
        }
    }

    // RN50 e RN51

    [Given(@"^que o fluxo do Banco Instável tem (\d+) falhas seguidas$")]
    [Given(@"^que o fluxo tem (\d+) falhas seguidas$")]
    public Task FluxoComFalhas(int falhas) => PrepararAsync(falhas);

    [When("a coleta falha com 500")]
    [When("a coleta falha de novo")]
    public async Task ColetaFalha()
    {
        (await contexto.AmbienteAsync()).Banco.Falhar(1, Enumerable.Repeat(new FalhaProgramada(500), 4).ToArray());
        await ColetarAsync();
    }

    [When(@"^a coleta termina com ""timeout""$")]
    public Task ColetaComTimeout() => ColetarAsync(new ResultadoDaExecucao(DesfechoDaColeta.Timeout, CodigoDeErro: "timeout"));

    [When("a coleta termina com sucesso")]
    public Task ColetaComSucesso() => ColetarAsync();

    [Then(@"^o próximo vencimento deve ser em (\d+) (min|h), com variação de até 20%$")]
    public async Task VencimentoComVariacao(int quantidade, string unidade)
    {
        var espera = unidade == "min" ? TimeSpan.FromMinutes(quantidade) : TimeSpan.FromHours(quantidade);
        var vencimento = new DateTimeOffset((await FluxoAsync())["proximoVencimento"].ToUniversalTime(), TimeSpan.Zero);
        Assert.InRange(vencimento, _gravadoEm + (espera * 0.8) - TimeSpan.FromSeconds(1), _gravadoEm + (espera * 1.2) + TimeSpan.FromSeconds(1));
    }

    [Then(@"^o próximo vencimento deve ser em (\d+) min$")]
    public async Task VencimentoExato(int minutos)
    {
        var vencimento = (await FluxoAsync())["proximoVencimento"].ToUniversalTime();
        Assert.Equal(_gravadoEm.AddMinutes(minutos).UtcDateTime, vencimento, TimeSpan.FromSeconds(1));
    }

    [Then("a execução deve ir à base de transações com o status 500, a URL e o correlationId da coleta")]
    public async Task ExecucaoNaBase()
    {
        var ambiente = await contexto.AmbienteAsync();
        var execucao = ambiente.BaseDeTransacoes.Execucoes.Last();
        Assert.Equal(DesfechoDaColeta.FalhaTransitoria, execucao.Desfecho);
        Assert.Equal("500", execucao.Codigo);
        Assert.True(execucao.ContaFalha);
        Assert.Equal(_ids[0], execucao.FluxoId);
        var chamada = execucao.Chamada!;
        Assert.Equal(500, chamada.Status);
        Assert.Contains("/accounts/v2/accounts/conta-mariana-1/transactions", chamada.Url, StringComparison.Ordinal);
        Assert.Equal(contexto.Resultados[^1].CorrelationId, chamada.CorrelationId);
    }

    [Then("o fluxo deve guardar só a hora da última falha")]
    public async Task SoAHoraNoFluxo()
    {
        var fluxo = await FluxoAsync();
        Assert.True(fluxo["ultimaFalhaEm"].IsValidDateTime);
        Assert.False(fluxo.Contains("ultimaFalha"));
    }

    // RN46b
    [Given(@"^que o fluxo de recursos de Mariana foi criado há (\d+) minutos? e tem (\d+) falhas seguidas$")]
    public void FluxoDeRecursos(int minutos, int falhas)
    {
        _criadoHaMinutos = minutos;
        _falhas = falhas;
    }

    [When("o Banco Estável responde 202 sem corpo na API de Recursos")]
    public async Task Responde202()
    {
        var ambiente = await contexto.AmbienteAsync();
        ambiente.Banco.Falhar(1, new FalhaProgramada(202, Corpo: string.Empty));
        var criadoEm = DateTimeOffset.UtcNow.AddMinutes(-_criadoHaMinutos);
        var pego = ambiente.Transacoes(familia: Familias.Recursos, fluxo: Familias.Recursos, resourceId: Mariana, criadoEm: criadoEm) with { FalhasSeguidas = _falhas };
        var resultado = await ambiente.Execucao.ExecutarAsync(pego, CancellationToken.None);
        _gravadoEm = DateTimeOffset.UtcNow;
        _reacao = PoliticaDeDesfecho.Aplicar(resultado.Desfecho, _falhas, _gravadoEm, resultado.ProximoVencimento, 0);
        contexto.Resultados.Add(resultado);
    }

    [Then(@"^o desfecho deve ser ""em_preparacao"", sem contar falha$")]
    public void EmPreparacao()
    {
        Assert.Equal(DesfechoDaColeta.EmPreparacao, contexto.Resultados[^1].Desfecho);
        Assert.Equal(_falhas, _reacao!.FalhasSeguidas);
    }

    [Then(@"^a nova tentativa deve ser em até (\d+) min$")]
    public void NovaTentativa(int minutos) =>
        Assert.InRange(_reacao!.ProximoVencimento!.Value, _gravadoEm.AddSeconds(-1), _gravadoEm.AddMinutes(minutos).AddSeconds(1));

    [Then(@"^o desfecho deve ser ""falha_transitoria"" com o código ""(.*)"", com (\d+) falhas seguidas$")]
    public void FalhaDoDesvio(string codigo, int falhas)
    {
        Assert.Equal(DesfechoDaColeta.FalhaTransitoria, contexto.Resultados[^1].Desfecho);
        Assert.Equal(codigo, contexto.Resultados[^1].CodigoDeErro);
        Assert.Equal(falhas, _reacao!.FalhasSeguidas);
    }

    [Given("qualquer quantidade de falhas")]
    public void QualquerQuantidade() => _falhas = 0;

    [Then("o próximo vencimento nunca deve passar de 24 h, mais a variação")]
    public static void NuncaPassaDoTeto()
    {
        var agora = DateTimeOffset.UtcNow;
        for (var falhas = 0; falhas < PoliticaDeDesfecho.FalhasParaQuarentena - 1; falhas++)
        {
            var reacao = PoliticaDeDesfecho.Aplicar(DesfechoDaColeta.FalhaTransitoria, falhas, agora, null, 1);
            Assert.True(reacao.ProximoVencimento <= agora + (TimeSpan.FromHours(24) * 1.2));
        }

        Assert.Equal(TimeSpan.FromHours(24), PoliticaDeDesfecho.Espera(100));
    }

    [Then(@"^o fluxo deve ficar ""(.*)""$")]
    public async Task FluxoFica(string estado) => Assert.Equal(Estado(estado), (await FluxoAsync())["estado"].AsString);

    [Then(@"^a contagem de falhas deve ser (\d+)$")]
    public async Task ContagemDeFalhas(int falhas) => Assert.Equal(falhas, (await FluxoAsync()).GetValue("falhasSeguidas", 0).ToInt32());

    [Given("o fluxo é desligado na configuração durante a coleta")]
    public void DesligadoDurante() => _desligarDurante = true;

    // RN52 a RN54

    [Given("que o Banco Estável responde 401 para o consentimento de Mariana")]
    public async Task Responde401()
    {
        (await contexto.AmbienteAsync()).Banco.Falhar(1, new FalhaProgramada(401));
        await ColetarAsync();
    }

    [Then("não deve ser repetido sozinho")]
    public async Task NaoRepete()
    {
        var ambiente = await contexto.AmbienteAsync();
        var depois = DateTimeOffset.UtcNow.AddDays(400);
        Assert.Empty(await ambiente.Coleta.Fluxos.PegarAsync(ambiente.Transmissora, 10, "outra", depois, depois.AddMinutes(1), CancellationToken.None));
    }

    [Given("que o proxy recusa o token duas vezes")]
    public async Task ProxyRecusa()
    {
        (await contexto.AmbienteAsync()).Banco.Falhar(1, new FalhaProgramada(401, Corpo: RecusaDoProxy), new FalhaProgramada(401, Corpo: RecusaDoProxy));
        await ColetarAsync();
    }

    [Then("deve sair um alerta de token recusado")]
    public async Task AlertaDeToken() => Assert.True((await contexto.AmbienteAsync()).Coleta.Medidas.Soma("coletor.coleta.token_recusado") >= 1);

    [Given(@"^que o Banco Estável responde 403 com ""(.*)""$")]
    public async Task Responde403(string codigo)
    {
        (await contexto.AmbienteAsync()).Banco.Falhar(1, new FalhaProgramada(403, Corpo: $$"""{"errors":[{"code":"{{codigo}}","title":"x","detail":"x"}]}"""));
        await ColetarAsync();
    }

    [Then("o fluxo deve voltar em 24 h, sem contar falha")]
    public async Task VoltaEm24h()
    {
        var fluxo = await FluxoAsync();
        Assert.Equal(_gravadoEm.AddHours(24).UtcDateTime, fluxo["proximoVencimento"].ToUniversalTime(), TimeSpan.FromSeconds(1));
        Assert.Equal((EstadosDoFluxo.Ativo, 0), (fluxo["estado"].AsString, fluxo["falhasSeguidas"].ToInt32()));
    }

    [Then("o fluxo deve ficar bloqueado")]
    public async Task FicaBloqueado() => Assert.Equal(EstadosDoFluxo.Bloqueado, (await FluxoAsync())["estado"].AsString);

    [Given(@"^que o Banco Estável responde 422 ""(.*)""$")]
    public async Task Responde422(string codigo)
    {
        (await contexto.AmbienteAsync()).Banco.Falhar(1, new FalhaProgramada(422, Corpo: $$"""{"errors":[{"code":"{{codigo}}","title":"x","detail":"x"}]}"""));
        await ColetarAsync();
    }

    [Then("o fluxo deve somar uma falha")]
    public Task SomaUmaFalha() => ContagemDeFalhas(1);

    [Then("deve sair um alerta para o time")]
    public async Task AlertaParaOTime() => Assert.True((await contexto.AmbienteAsync()).Coleta.Medidas.Soma("coletor.coleta.parametros_invalidos") >= 1);

    // UC07

    [When("os ingestores não aceitam a paginação a tempo")]
    public async Task IngestoresNaoAceitam()
    {
        var ambiente = await contexto.AmbienteAsync();
        ambiente.Opcoes.Aceite.Prazo = TimeSpan.FromMilliseconds(300);
        ambiente.Aceites.FaltamNoMqd = 1;
        await ColetarAsync();
    }

    // RN55

    [Given("que Otávio seleciona 40 fluxos em quarentena do Banco Instável")]
    public Task QuarentaEmQuarentena() => PrepararAsync(5, EstadosDoFluxo.EmQuarentena, 40);

    [When("ele reativa sem motivo")]
    public async Task ReativaSemMotivo() => await ReativarAsync(new FiltroDeFluxos((await contexto.AmbienteAsync()).Transmissora), null);

    [When(@"^Otávio reativa 40 fluxos com o motivo ""(.*)""$")]
    public async Task ReativaQuarenta(string motivo)
    {
        if (_ids.Count == 0)
        {
            await PrepararAsync(5, EstadosDoFluxo.EmQuarentena, 40);
        }

        await ReativarAsync(new FiltroDeFluxos((await contexto.AmbienteAsync()).Transmissora), motivo);
    }

    [Then("os fluxos devem voltar para a fila com 0 falhas")]
    public async Task VoltamComZero()
    {
        Assert.Equal(40, _resultados.Count(r => r.Resultado == ResultadosDaReativacao.Reativado));
        foreach (var id in _ids)
        {
            var fluxo = await FluxoAsync(id);
            Assert.Equal((EstadosDoFluxo.Ativo, 0), (fluxo["estado"].AsString, fluxo["falhasSeguidas"].ToInt32()));
        }
    }

    [Then("a auditoria deve ter usuário, data, motivo, antes e depois")]
    public async Task AuditoriaCompleta()
    {
        var registros = await (await contexto.AmbienteAsync()).Coleta.Banco.GetCollection<BsonDocument>(ColecoesDaColeta.Auditoria).Find(FilterDefinition<BsonDocument>.Empty).ToListAsync();
        Assert.Equal(_ids.Count, registros.Count);
        Assert.All(registros, r =>
        {
            Assert.Equal("otavio", r["usuario"].AsString);
            Assert.False(string.IsNullOrWhiteSpace(r["motivo"].AsString));
            Assert.True(r["em"].IsValidDateTime);
            Assert.Equal(EstadosDoFluxo.EmQuarentena, r["antes"]["estado"].AsString);
            Assert.Equal(EstadosDoFluxo.Ativo, r["depois"]["estado"].AsString);
        });
    }

    [Given(@"^que o fluxo de Mariana está (ativo|bloqueado|em quarentena)$")]
    public Task FluxoDeMariana(string estado) => PrepararAsync(estado == "ativo" ? 0 : 5, Estado(estado));

    [Given(@"^o ""GET /consents/\{consentId\}"" no Banco Estável devolve ""(.*)""$")]
    public async Task ConsentimentoNaTransmissora(string status) => (await contexto.AmbienteAsync()).Banco.EstadoDoConsentimento = status;

    [When("Otávio reativa o fluxo com motivo")]
    public Task ReativaOFluxo() => ReativarAsync(new FiltroDeFluxos(Ids: [_ids[0]]), "consentimento conferido");

    [Then(@"^a reativação deve ser (aceita|recusada)$")]
    public void ReativacaoE(string resultado)
    {
        var aceita = _recusa is null && _resultados.Count > 0 && _resultados.All(r => r.Resultado == ResultadosDaReativacao.Reativado);
        Assert.Equal(resultado == "aceita", aceita);
    }

    [Then("a reativação deve ser recusada para esse fluxo")]
    public void RecusadaParaOFluxo() =>
        Assert.Equal(new ResultadoDaReativacao(_ids[0], ResultadosDaReativacao.NaoReativavel), Assert.Single(_resultados));

    [Then("a auditoria não deve ter registro desse fluxo")]
    public async Task SemAuditoria() =>
        Assert.Equal(0, await (await contexto.AmbienteAsync()).Coleta.Banco.GetCollection<BsonDocument>(ColecoesDaColeta.Auditoria)
            .CountDocumentsAsync(Builders<BsonDocument>.Filter.Eq("fluxoId", _ids[0])));

    [Given("o fluxo de transações está desligado na configuração")]
    public async Task TransacoesDesligadas()
    {
        var configuracao = (await contexto.AmbienteAsync()).Coleta.Configuracao;
        configuracao.Atual = configuracao.Atual with { Ligados = [.. configuracao.Atual.Ligados.Where(l => !(l.Familia == Familias.Contas && l.Fluxo == "transacoes"))] };
    }
}

/// <summary>Os cenários de configuração com versão e histórico de <c>agendamento-e-lease.feature</c> (T020, UC12).</summary>
[Binding]
public sealed class ConfiguracaoPassos(ContextoDaColetaAtiva contexto)
{
    private ConfiguracaoDosFluxos? _servico;
    private bool _recusada;
    private string _usuario = "rafael";

    private async Task<ConfiguracaoDosFluxos> ServicoAsync()
    {
        var banco = (await contexto.AmbienteAsync()).Coleta.Banco;
        return _servico ??= new ConfiguracaoDosFluxos(new RepositorioDaConfiguracaoMongo(banco), AmbienteDaColetaAtiva.Catalogo, new OpcoesDaColetaAtiva(), new MetricasDaColeta(), TimeProvider.System);
    }

    private async Task<IMongoCollection<BsonDocument>> HistoricoAsync() =>
        (await contexto.AmbienteAsync()).Coleta.Banco.GetCollection<BsonDocument>(ColecoesDaColeta.Historico);

    private async Task MudarAsync(long versao, string usuario, string periodicidade)
    {
        var servico = await ServicoAsync();
        var atual = (await servico.LerAsync(CancellationToken.None))!.Valor;
        var nova = atual with { Ligados = [.. atual.Ligados.Select(l => l.Fluxo == "faturas" ? l with { Periodicidade = periodicidade } : l)] };
        await servico.MudarAsync(new MudancaDeConfiguracao(versao, nova, usuario, $"faturas em {periodicidade}", "correlacao-1"), CancellationToken.None);
    }

    [Given(@"^a configuração de fluxos na versão (\d+)$")]
    public async Task NaVersao(int versao)
    {
        var banco = (await contexto.AmbienteAsync()).Coleta.Banco;
        await new RepositorioDaConfiguracaoMongo(banco).SemearAsync(ConfiguracaoDeFluxos.Padrao(), DateTimeOffset.UtcNow, CancellationToken.None);
        for (var v = 1; v < versao; v++)
        {
            await MudarAsync(v, "helena", string.Create(CultureInfo.InvariantCulture, $"P{v + 1}M"));
        }
    }

    [When(@"^Rafael muda a periodicidade das faturas com a versão (\d+) e um motivo$")]
    public Task RafaelMuda(int versao) => MudarAsync(versao, "rafael", "P6M");

    /// <summary>O cenário da RN84 de <c>saude-do-coletor.feature</c>: a mesma mudança da spec 006, por Otávio.</summary>
    [When("Otávio muda a periodicidade do fluxo de faturas")]
    public async Task OtavioMuda()
    {
        await NaVersao(1);
        _usuario = "otavio";
        await MudarAsync(1, "otavio", "P6M");
    }

    [When(@"^alguém muda a configuração com a versão (\d+)$")]
    public async Task AlguemMuda(int versao)
    {
        try
        {
            await MudarAsync(versao, "alguem", "P4M");
        }
        catch (VersaoDesatualizadaException)
        {
            _recusada = true;
        }
    }

    [Then(@"^a configuração deve ficar na versão (\d+)$")]
    public async Task FicaNaVersao(int versao) => Assert.Equal(versao, (await (await ServicoAsync()).LerAsync(CancellationToken.None))!.Versao);

    [Then("o histórico deve ter usuário, data, motivo, antes e depois")]
    public async Task HistoricoCompleto()
    {
        var ultimo = await (await HistoricoAsync()).Find(FilterDefinition<BsonDocument>.Empty).Sort(Builders<BsonDocument>.Sort.Descending("versao")).FirstAsync();
        Assert.Equal(_usuario, ultimo["usuario"].AsString);
        Assert.False(string.IsNullOrWhiteSpace(ultimo["motivo"].AsString));
        Assert.True(ultimo["em"].IsValidDateTime);
        Assert.True(ultimo["antes"].IsBsonDocument);
        Assert.Contains(ultimo["depois"]["ligados"].AsBsonArray, l => l["fluxo"] == "faturas" && l["periodicidade"] == "P6M");
    }

    [Then("a mudança deve ser recusada")]
    public void MudancaRecusada() => Assert.True(_recusada);
}
