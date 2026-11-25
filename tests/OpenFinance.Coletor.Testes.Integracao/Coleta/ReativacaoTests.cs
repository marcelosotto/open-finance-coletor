using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta.Operacao;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Infra.Fluxos;
using OpenFinance.Coletor.Testes.Compartilhado.Coleta;
using OpenFinance.Coletor.Testes.Integracao.Infraestrutura;

namespace OpenFinance.Coletor.Testes.Integracao.Coleta;

/// <summary>A reativação de fluxos com o MongoDB e o banco falso respondendo o consentimento (T012, US3).</summary>
public sealed class ReativacaoTests(ContainersFixture containers) : IAsyncLifetime
{
    private const string Mariana = "urn:bancoestavel:MARIANA01";

    private AmbienteDaColetaAtiva _ambiente = null!;

    public async ValueTask InitializeAsync()
    {
        _ambiente = await AmbienteDaColetaAtiva.CriarAsync(containers.ConexaoDoMongo, containers.ConexaoDoRedis);
        await Indices.CriarAsync(_ambiente.Coleta.Banco, CancellationToken.None);
    }

    public async ValueTask DisposeAsync() => await _ambiente.DisposeAsync();

    private IMongoCollection<BsonDocument> Fluxos => _ambiente.Coleta.Banco.GetCollection<BsonDocument>(ColecoesDaColeta.Fluxos);

    private IMongoCollection<BsonDocument> Auditoria => _ambiente.Coleta.Banco.GetCollection<BsonDocument>(ColecoesDaColeta.Auditoria);

    private ReativacaoDeFluxos Reativacao() => new(
        _ambiente.Coleta.Fluxos,
        _ambiente.Coleta.Base,
        new ConsentimentoNaTransmissora(new ClienteDoProxy(new HttpClient(), _ambiente.Opcoes, TimeProvider.System), _ambiente.Token, _ambiente.Trafego, AmbienteDaColetaAtiva.Catalogo),
        new AuditoriaMongo(_ambiente.Coleta.Banco),
        _ambiente.Coleta.Configuracao,
        _ambiente.Coleta.Metricas,
        TimeProvider.System,
        NullLogger<ReativacaoDeFluxos>.Instance);

    private async Task<List<string>> FluxosAsync(int quantidade, string estado, string consentId = Mariana, string fluxo = "transacoes")
    {
        var desejados = Enumerable.Range(0, quantidade).Select(i => new FluxoDesejado
        {
            Transmissora = _ambiente.Transmissora,
            ConsentId = consentId,
            Familia = Familias.Contas,
            ResourceId = $"conta-{estado}-{i}",
            Fluxo = fluxo,
            Estado = EstadosDoFluxo.Ativo,
            ConsentimentoAutorizado = true,
            RecursoDisponivel = true,
            Periodicidade = "P1D",
        }).ToList();
        await _ambiente.Coleta.Fluxos.GarantirAsync(desejados, DateTimeOffset.UtcNow, CancellationToken.None);
        var ids = desejados.ConvertAll(d => d.Id);
        await Fluxos.UpdateManyAsync(
            Builders<BsonDocument>.Filter.In("_id", ids),
            Builders<BsonDocument>.Update.Combine(
                Builders<BsonDocument>.Update.Set("estado", estado),
                Builders<BsonDocument>.Update.Set("falhasSeguidas", 5),
                Builders<BsonDocument>.Update.Set("motivo", estado == EstadosDoFluxo.Bloqueado ? MotivosDoFluxo.NaoAutorizado : MotivosDoFluxo.FalhasSeguidas)));
        return ids;
    }

    private async Task<BsonDocument> FluxoAsync(string id) => await Fluxos.Find(Builders<BsonDocument>.Filter.Eq("_id", id)).FirstAsync();

    private static PedidoDeReativacao Pedido(FiltroDeFluxos filtro, string? usuario = "otavio", string? motivo = "janela fora do ar encerrada") =>
        new(filtro, usuario, motivo, "correlacao-1");

    [Theory]
    [InlineData(null, "janela fora do ar encerrada")]
    [InlineData("otavio", "  ")]
    public async Task Sem_usuario_ou_motivo_recusa_tudo(string? usuario, string? motivo)
    {
        var ids = await FluxosAsync(3, EstadosDoFluxo.EmQuarentena);

        var erro = await Assert.ThrowsAsync<PedidoInvalidoException>(() => Reativacao().ReativarAsync(Pedido(new FiltroDeFluxos(_ambiente.Transmissora), usuario, motivo), CancellationToken.None));

        Assert.NotEmpty(erro.Motivos);
        Assert.Equal(EstadosDoFluxo.EmQuarentena, (await FluxoAsync(ids[0]))["estado"].AsString);
        Assert.Equal(0, await Auditoria.CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty));
    }

    [Fact]
    public async Task Quarenta_em_quarentena_voltam_com_zero_falhas_e_auditoria()
    {
        var ids = await FluxosAsync(40, EstadosDoFluxo.EmQuarentena);
        var antes = DateTimeOffset.UtcNow;

        var resultados = await Reativacao().ReativarAsync(Pedido(new FiltroDeFluxos(_ambiente.Transmissora, Familias.Contas, EstadosDoFluxo.EmQuarentena)), CancellationToken.None);

        Assert.Equal(40, resultados.Count(r => r.Resultado == ResultadosDaReativacao.Reativado));
        var fluxo = await FluxoAsync(ids[7]);
        Assert.Equal((EstadosDoFluxo.Ativo, 0), (fluxo["estado"].AsString, fluxo["falhasSeguidas"].AsInt32));
        Assert.True(fluxo["motivo"].IsBsonNull);
        Assert.True(fluxo["proximoVencimento"].ToUniversalTime() >= antes.UtcDateTime.AddSeconds(-1));
        var registro = await Auditoria.Find(Builders<BsonDocument>.Filter.Eq("fluxoId", ids[7])).SingleAsync();
        Assert.Equal(("reativar", "otavio", "janela fora do ar encerrada", "correlacao-1"), (registro["acao"].AsString, registro["usuario"].AsString, registro["motivo"].AsString, registro["correlationId"].AsString));
        Assert.Equal((EstadosDoFluxo.EmQuarentena, 5), (registro["antes"]["estado"].AsString, registro["antes"]["falhasSeguidas"].AsInt32));
        Assert.Equal((EstadosDoFluxo.Ativo, 0), (registro["depois"]["estado"].AsString, registro["depois"]["falhasSeguidas"].AsInt32));
        Assert.Equal(40, _ambiente.Coleta.Medidas.Soma("coletor.fluxos.reativacoes", ("resultado", ResultadosDaReativacao.Reativado)));
    }

    [Theory]
    [InlineData("AUTHORISED", ResultadosDaReativacao.Reativado, EstadosDoFluxo.Ativo)]
    [InlineData("REJECTED", ResultadosDaReativacao.ConsentimentoNaoAutorizado, EstadosDoFluxo.Bloqueado)]
    [InlineData(null, ResultadosDaReativacao.SemResposta, EstadosDoFluxo.Bloqueado)]
    public async Task O_bloqueado_so_volta_com_o_consentimento_autorizado_na_transmissora(string? status, string resultado, string estado)
    {
        var ids = await FluxosAsync(1, EstadosDoFluxo.Bloqueado);
        _ambiente.Banco.EstadoDoConsentimento = status;

        var resultados = await Reativacao().ReativarAsync(Pedido(new FiltroDeFluxos(Ids: ids)), CancellationToken.None);

        Assert.Equal([new ResultadoDaReativacao(ids[0], resultado)], resultados);
        Assert.Equal(estado, (await FluxoAsync(ids[0]))["estado"].AsString);
        var consulta = Assert.Single(_ambiente.Banco.Recebidas);
        Assert.Equal(Mariana, consulta.ConsentId);
        Assert.StartsWith("/open-banking/consents/v3/consents/", consulta.Caminho, StringComparison.Ordinal);
    }

    [Fact]
    public async Task O_consentimento_revogado_na_base_recusa_sem_chamar_a_transmissora()
    {
        var ids = await FluxosAsync(1, EstadosDoFluxo.Bloqueado, consentId: "urn:bancoestavel:DESCONHECIDO");

        var resultados = await Reativacao().ReativarAsync(Pedido(new FiltroDeFluxos(Ids: ids)), CancellationToken.None);

        Assert.Equal(ResultadosDaReativacao.ConsentimentoRevogado, Assert.Single(resultados).Resultado);
        Assert.Empty(_ambiente.Banco.Recebidas);
    }

    [Fact]
    public async Task O_fluxo_ativo_nao_e_reativado_e_nao_vai_para_a_auditoria()
    {
        var ids = await FluxosAsync(1, EstadosDoFluxo.Ativo);

        var resultados = await Reativacao().ReativarAsync(Pedido(new FiltroDeFluxos(Ids: ids)), CancellationToken.None);

        Assert.Equal(ResultadosDaReativacao.NaoReativavel, Assert.Single(resultados).Resultado);
        Assert.Equal(0, await Auditoria.CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty));
    }

    [Fact]
    public async Task O_fluxo_desligado_na_configuracao_volta_desligado()
    {
        var ids = await FluxosAsync(1, EstadosDoFluxo.EmQuarentena);
        _ambiente.Coleta.Configuracao.Atual = new ConfiguracaoDeFluxos { Ligados = [new FluxoLigado(Familias.Cartao, "faturas", "P1M")] };

        await Reativacao().ReativarAsync(Pedido(new FiltroDeFluxos(Ids: ids)), CancellationToken.None);

        var fluxo = await FluxoAsync(ids[0]);
        Assert.Equal((EstadosDoFluxo.Desligado, MotivosDoFluxo.FluxoDesligado), (fluxo["estado"].AsString, fluxo["motivo"].AsString));
    }

    [Fact]
    public async Task Duas_reativacoes_ao_mesmo_tempo_dao_uma_so_auditoria()
    {
        var ids = await FluxosAsync(1, EstadosDoFluxo.EmQuarentena);
        var pedido = Pedido(new FiltroDeFluxos(Ids: ids));

        var resultados = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Reativacao().ReativarAsync(pedido, CancellationToken.None)));

        Assert.Equal(1, resultados.SelectMany(r => r).Count(r => r.Resultado == ResultadosDaReativacao.Reativado));
        Assert.Equal(1, await Auditoria.CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty));
    }

    [Fact]
    public async Task A_listagem_sem_estado_traz_os_parados()
    {
        await FluxosAsync(2, EstadosDoFluxo.EmQuarentena);
        await FluxosAsync(1, EstadosDoFluxo.Bloqueado);
        await FluxosAsync(1, EstadosDoFluxo.Ativo);

        var parados = await _ambiente.Coleta.Fluxos.ListarAsync(new FiltroDeFluxos(_ambiente.Transmissora), 100, CancellationToken.None);

        Assert.Equal(3, parados.Count);
        Assert.All(parados, f => Assert.Equal(5, f.FalhasSeguidas));
    }
}
