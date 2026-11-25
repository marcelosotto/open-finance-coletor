using System.Text.Json.Nodes;
using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Dominio.Consentimentos;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Infra.Coleta;
using Reqnroll;
using Fixtures = OpenFinance.Coletor.Testes.Compartilhado.Coleta.Consentimentos;

namespace OpenFinance.Coletor.Testes.Aceitacao.Passos;

/// <summary>Os passos de RN18 e RN18a em <c>agendamento-e-lease.feature</c> (T021).</summary>
[Binding]
public sealed class ConsentimentosPassos(ContextoDaColeta contexto)
{
    private const string Mariana = "urn:bancoestavel:MARIANA01";
    private const string Joao = "urn:bancoestavel:JOAO0001";
    private const string FluxoDeMariana = $"{Fixtures.BancoEstavel}:contas:conta-mariana-1:transacoes";

    // O dia seguinte à base, para as horas fixas do cenário de hora em hora.
    private static readonly DateTimeOffset DiaDoCenario = new(2026, 11, 26, 0, 0, 0, TimeSpan.Zero);

    [Given(@"que Mariana tem um consentimento ""(.*)"" com a Instituição A no Banco Estável")]
    public async Task MarianaTemConsentimento(string estado)
    {
        await contexto.MontarAsync();
        var objeto = Fixtures.Mariana(estado);
        contexto.Lista.Por(objeto);
        await ProcessarEventoAsync(objeto);
    }

    [Given(@"a conta dela está ""(.*)"" na API de Recursos")]
    public Task ContaNaApiDeRecursos(string status)
    {
        // O resultado da API de Recursos aplicado ao consentimento (a aplicação real entra com a US3).
        var ambiente = contexto.Ambiente;
        return ambiente.Fluxos.GarantirAsync(
            [
                new FluxoDesejado
                {
                    Transmissora = Fixtures.BancoEstavel,
                    ConsentId = Mariana,
                    Familia = "contas",
                    ResourceId = "conta-mariana-1",
                    Fluxo = "transacoes",
                    Estado = EstadosDoFluxo.Ativo,
                    ConsentimentoAutorizado = true,
                    RecursoDisponivel = status == "AVAILABLE",
                    StatusDoRecurso = status,
                    Periodicidade = "P1D",
                },
            ],
            ambiente.Relogio.GetUtcNow(),
            CancellationToken.None);
    }

    [When("o sistema de consentimentos publica o evento de revogação do consentimento de Mariana")]
    public Task PublicaRevogacao() => ProcessarEventoAsync(Fixtures.Mariana(EstadosDoConsentimento.Rejeitado, Fixtures.Base.AddMinutes(5)), "consentimento.revogado");

    [Given("que o evento de revogação do consentimento de Mariana se perdeu")]
    public void RevogacaoPerdida() => contexto.Lista.Por(Fixtures.Mariana(EstadosDoConsentimento.Rejeitado, Fixtures.Base.AddMinutes(5)));

    [Given("que o evento de criação do consentimento de João se perdeu")]
    public void CriacaoPerdida() => contexto.Lista.Por(Fixtures.Joao());

    [Given("que a lista inteira do sistema de consentimentos não traz o consentimento ativo de Mariana")]
    public void ListaSemMariana() => contexto.Lista.Tirar(Mariana);

    [Given("que o sistema de consentimentos caiu na segunda página da lista")]
    public void ListaCaiNaSegundaPagina()
    {
        contexto.Lista.Por(Fixtures.Joao());
        contexto.Lista.Por(Fixtures.Carla());
        contexto.Lista.FalharNaPagina = 2;
    }

    [When("roda a conferência periódica com o sistema de consentimentos")]
    [When("roda a conferência periódica")]
    [When("roda a conferência diária")]
    public async Task RodaAConferencia()
    {
        // Passa um dia: a conferência fica devida e as gravações do cenário ficam antes do início dela.
        contexto.Ambiente.Relogio.Advance(TimeSpan.FromDays(1));
        Assert.NotEqual(TipoDeConferencia.Nenhuma, (await contexto.RodarConferenciaAsync())!.Tipo);
    }

    [Given("que a última conferência que deu certo começou às {int}:{int}")]
    public async Task UltimaConferencia(int hora, int minuto)
    {
        var registro = contexto.Ambiente.Registro;
        var inicio = DiaDoCenario.AddHours(hora).AddMinutes(minuto);
        var id = await registro.IniciarAsync(new DecisaoDaConferencia(TipoDeConferencia.Inteira, AgendaDaConferencia.MotivoDiaria, null), "outra", inicio, CancellationToken.None);
        await registro.ConcluirAsync(id, true, new(1, 1, 1, 0, 0), inicio.AddMinutes(1), CancellationToken.None);
    }

    [Given("que só o consentimento de João mudou depois disso")]
    public void SoJoaoMudou() => contexto.Lista.Por(Fixtures.Joao(atualizadoEm: DiaDoCenario.AddHours(9).AddMinutes(30)));

    [When("roda a conferência das {int}:{int}")]
    public async Task RodaAConferenciaDas(int hora, int minuto)
    {
        contexto.Ambiente.Relogio.SetUtcNow(DiaDoCenario.AddHours(hora).AddMinutes(minuto));
        Assert.Equal(TipoDeConferencia.Mudancas, (await contexto.RodarConferenciaAsync())!.Tipo);
    }

    [Given("que o Coletor já gravou a revogação do consentimento de Mariana")]
    public Task JaGravouRevogacao() => PublicaRevogacao();

    [When("chega atrasado o evento de autorização, com atualizadoEm anterior")]
    public Task ChegaAutorizacaoAtrasada() => ProcessarEventoAsync(Fixtures.Mariana(EstadosDoConsentimento.Autorizado, Fixtures.Base.AddMinutes(1)));

    [When("o evento de autorização do consentimento de Mariana chega duas vezes")]
    public async Task AutorizacaoDuasVezes()
    {
        await ProcessarEventoAsync(Fixtures.Mariana());
        await ProcessarEventoAsync(Fixtures.Mariana());
    }

    [Then("os fluxos dele devem ficar bloqueados")]
    [Then("os fluxos dele devem continuar bloqueados")]
    public async Task FluxosBloqueados()
    {
        var fluxo = await contexto.Ambiente.FluxoAsync(FluxoDeMariana);
        Assert.Equal(EstadosDoFluxo.Bloqueado, fluxo["estado"].AsString);
        Assert.Equal(MotivosDoFluxo.ConsentimentoRevogado, fluxo["motivo"].AsString);
    }

    [Then("os fluxos dele devem continuar na fila")]
    [Then("nenhum fluxo deve ser bloqueado")]
    public async Task FluxosNaFila()
    {
        var bloqueados = await contexto.Ambiente.Colecao(ColecoesDaColeta.Fluxos)
            .CountDocumentsAsync(Builders<BsonDocument>.Filter.Eq("estado", EstadosDoFluxo.Bloqueado));
        Assert.Equal(0, bloqueados);
        Assert.Equal(EstadosDoFluxo.Ativo, (await contexto.Ambiente.FluxoAsync(FluxoDeMariana))["estado"].AsString);
    }

    [Then("a ausência deve ser contada e alertada com o consentId")]
    public async Task AusenciaAlertada()
    {
        Assert.Equal(1, (await UltimaRodadaAsync())["ausentes"].AsInt32);
        Assert.Equal(1, contexto.Ambiente.Medidas.Soma("coletor.consentimentos.ausentes"));
        Assert.Contains(contexto.Logs.Linhas, l => l.Contains("Conferencia.Ausente", StringComparison.Ordinal) && l.Contains(Mariana, StringComparison.Ordinal));
    }

    [Then("a falha deve ser contada e alertada")]
    public async Task FalhaAlertada()
    {
        Assert.Equal("falha", (await UltimaRodadaAsync())["resultado"].AsString);
        Assert.Equal(1, contexto.Ambiente.Medidas.Soma("coletor.consentimentos.conferencia.falhas"));
        Assert.Contains(contexto.Logs.Linhas, l => l.Contains("Conferencia.Falhou", StringComparison.Ordinal));
    }

    [Then("o consentimento de João deve estar no Coletor, só com o pseudônimo do documento")]
    public async Task JoaoNoColetor()
    {
        var documento = (await contexto.Ambiente.ConsentimentoAsync(Joao))!;
        Assert.Equal(64, documento["documentHash"].AsString.Length);
        Assert.DoesNotContain(Fixtures.DocumentoDeJoao, documento.ToJson(), StringComparison.Ordinal);
        Assert.DoesNotContain(Fixtures.DocumentoDeJoao, contexto.Logs.Tudo, StringComparison.Ordinal);
    }

    [Then("a lista deve ser pedida com atualizadoDesde {int}:{int}")]
    public void ListaPedidaComAtualizadoDesde(int hora, int minuto)
    {
        var desde = DiaDoCenario.AddHours(hora).AddMinutes(minuto).UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains("atualizadoDesde=" + Uri.EscapeDataString(desde), contexto.Lista.Pedidos.Last(), StringComparison.Ordinal);
    }

    [Then("só o consentimento de João deve ser regravado")]
    public async Task SoJoaoRegravado()
    {
        var rodada = await UltimaRodadaAsync();
        Assert.Equal(1, rodada["lidos"].AsInt32);
        Assert.Equal(1, rodada["gravados"].AsInt32);
        Assert.NotNull(await contexto.Ambiente.ConsentimentoAsync(Joao));
    }

    [Then("deve existir um só fluxo de transações para a conta dela")]
    public async Task UmSoFluxo()
    {
        var fluxos = await contexto.Ambiente.Colecao(ColecoesDaColeta.Fluxos).CountDocumentsAsync(
            Builders<BsonDocument>.Filter.Eq("resourceId", "conta-mariana-1") & Builders<BsonDocument>.Filter.Eq("fluxo", "transacoes"));
        Assert.Equal(1, fluxos);
        Assert.Equal(2, contexto.Ambiente.Medidas.Soma("coletor.consentimentos.versoes", ("resultado", "sem_mudanca")));
    }

    private async Task ProcessarEventoAsync(JsonObject objeto, string tipo = "consentimento.atualizado") =>
        await contexto.Ambiente.Processador.ProcessarEventoAsync(Fixtures.Json(Fixtures.Evento(objeto, tipo)), CancellationToken.None);

    private Task<BsonDocument> UltimaRodadaAsync() =>
        contexto.Ambiente.Colecao(ColecoesDaColeta.Conferencias)
            .Find(FilterDefinition<BsonDocument>.Empty)
            .Sort(Builders<BsonDocument>.Sort.Descending("_id"))
            .FirstAsync();
}
