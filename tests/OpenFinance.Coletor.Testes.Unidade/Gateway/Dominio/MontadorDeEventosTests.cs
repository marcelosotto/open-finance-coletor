using System.IO.Compression;
using System.Text;
using System.Text.Json;
using OpenFinance.Coletor.Captura.Consentimentos;
using OpenFinance.Coletor.Captura.Gateway.Dominio;
using OpenFinance.Coletor.Catalogo;
using OpenFinance.Coletor.Contrato;
using OpenFinance.Coletor.Contrato.Eventos;
using OpenFinance.Coletor.Contrato.Serializacao;
using OpenFinance.Coletor.IngestorFalso;

namespace OpenFinance.Coletor.Testes.Unidade.Gateway.Dominio;

/// <summary>T025: a montagem dos eventos a partir do registro e do consentimento (US2).</summary>
public sealed class MontadorDeEventosTests
{
    private static readonly ICatalogo Catalogo = CatalogoEmbutido.Carregar();
    private static readonly ValidadorDeEsquema Validador = new();
    private static readonly DateTimeOffset Envio = new(2026, 11, 24, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid Instituicao = new("aaaaaaaa-1111-4111-8111-111111111111");
    private static readonly Guid Software = new("cccccccc-3333-4333-8333-333333333333");
    private static readonly Guid Banco = new("bbbbbbbb-2222-4222-8222-222222222222");
    private static readonly OrigemDosEventos Origem = new(Instituicao, Software, "teste", "coletor/0.3.0/teste", 4 * 1024 * 1024);
    private static readonly OpcoesDoFiltroMqd Filtro = new();
    private static readonly string Doc = new('d', 64);
    private static readonly string HashDaConta = new('a', 64);

    private static readonly ConsentimentoResolvido Mariana = new(
        "c-mariana", Banco, "https://api.bancoestavel.exemplo/", Doc, "local-1", new Dictionary<string, string> { ["acc-1"] = HashDaConta });

    private const string CorpoDaLista = """{"data":[{"accountId":"acc-1"}],"links":{"self":"https://api.bancoestavel.exemplo/x"},"meta":{"totalRecords":1,"totalPages":1}}""";

    private static RegistroDeCaptura Registro(
        string rota = "/open-banking/accounts/v2/accounts",
        string metodo = "GET",
        int? status = 200,
        string? corpo = CorpoDaLista,
        DesfechoDoRepasse desfecho = DesfechoDoRepasse.Resposta,
        string query = "?page=2") => new()
        {
            CaptureId = new Guid("11111111-2222-4333-8444-555555555555"),
            ConsentId = "c-mariana",
            Metodo = metodo,
            Rota = rota,
            Query = query,
            FapiEnviado = "d6f4b5e2-6a3f-4c4d-9a51-1f0a2a6b7c8d",
            FapiRecebido = "0b5e7f3e-1c2d-4e5f-8a9b-0c1d2e3f4a5b",
            Timestamp = Envio,
            PrimeiroByte = Envio.AddMilliseconds(200),
            Fim = Envio.AddMilliseconds(900),
            Desfecho = desfecho,
            Status = status,
            BytesDaResposta = corpo is null ? 0 : Encoding.UTF8.GetByteCount(corpo),
            Corpo = corpo is null ? null : Encoding.UTF8.GetBytes(corpo),
        };

    private static IReadOnlyList<Evento> Montar(RegistroDeCaptura registro, ConsentimentoResolvido? consentimento = null, Func<string, string?>? cache = null, OrigemDosEventos? origem = null) =>
        MontadorDeEventos.Montar(registro, consentimento ?? Mariana, Catalogo.Identificar(registro.Metodo, registro.Rota), Filtro, origem ?? Origem, Envio.AddSeconds(1), cache);

    [Fact]
    public void Get_200_conhecido_da_chamada_e_resposta_com_os_dados_do_consentimento_e_da_configuracao()
    {
        var eventos = Montar(Registro());
        Assert.Equal(2, eventos.Count);
        var chamada = Assert.IsType<ChamadaCapturada>(eventos[0]);
        Assert.Equal(Papeis.Client, chamada.Role);
        Assert.Equal(Origens.Trafego, chamada.Source);
        Assert.Equal(Instituicao, chamada.ClientOrgId);
        Assert.Equal(Software, chamada.ClientSSId);
        Assert.Equal(Banco, chamada.ServerOrgId);
        Assert.Equal("https://api.bancoestavel.exemplo", chamada.EndpointUriPrefix);
        Assert.Equal(Doc, chamada.DocumentHash);
        Assert.Equal("local-1", chamada.HmacKeyVersion);
        Assert.Equal("/open-banking/accounts/v2/accounts", chamada.Endpoint);
        Assert.False(chamada.UnknownEndpoint);
        Assert.Equal("v2", chamada.ApiVersion);
        Assert.Equal(new Guid("d6f4b5e2-6a3f-4c4d-9a51-1f0a2a6b7c8d"), chamada.FapiInteractionId);
        Assert.Equal("0b5e7f3e-1c2d-4e5f-8a9b-0c1d2e3f4a5b", chamada.ReceivedFapiInteractionId);
        Assert.Equal(IdDoEvento.De(TiposDeEvento.ChamadaCapturada, Registro().CaptureId), chamada.EventId);
        Assert.Equal((Envio, 900L, 200L), (chamada.Timestamp, chamada.ProcessTimespan, chamada.TimeToFirstByte!.Value));
        Assert.Equal("c-mariana", chamada.AdditionalInfo.GetProperty("consentId").GetString());
        Assert.False(chamada.AdditionalInfo.TryGetProperty("errorCodes", out _));

        var resposta = Assert.IsType<RespostaCapturada>(eventos[1]);
        Assert.Equal(IdDoEvento.De(TiposDeEvento.RespostaCapturada, Registro().CaptureId), resposta.EventId);
        Assert.Equal("c-mariana", resposta.ConsentId);
        Assert.Equal("page=2", resposta.Query);
        Assert.Equal(2, resposta.Page);
        Assert.Equal("acc-1", resposta.Body!.Value.GetProperty("data")[0].GetProperty("accountId").GetString());
        Assert.All(eventos, e => Assert.Null(Validar(e)));
    }

    [Fact]
    public void O_mesmo_capture_id_da_o_mesmo_event_id() =>
        Assert.Equal(Montar(Registro()).Select(e => e.EventId), Montar(Registro()).Select(e => e.EventId));

    [Fact]
    public void Url_fora_do_catalogo_da_endpoint_vazio_e_nao_vai_ao_mqd()
    {
        var eventos = Montar(Registro(rota: "/open-banking/nao-existe/v9/coisas"));
        var chamada = Assert.IsType<ChamadaCapturada>(Assert.Single(eventos));
        Assert.Equal(string.Empty, chamada.Endpoint);
        Assert.True(chamada.UnknownEndpoint);
        Assert.Equal("/open-banking/nao-existe/v9/coisas", chamada.Path);
        Assert.Null(Validar(chamada));
    }

    [Fact]
    public void Recurso_e_conta_saem_pelo_consentimento_e_o_cache_tem_preferencia()
    {
        var rota = "/open-banking/accounts/v2/accounts/acc-1/transactions";
        var corpo = """{"data":[],"links":{"self":"https://x.exemplo"},"meta":{"totalRecords":0,"totalPages":0}}""";
        var pelaConta = Montar(Registro(rota: rota, corpo: corpo));
        Assert.Equal(HashDaConta, ((ChamadaCapturada)pelaConta[0]).AccountHash);
        Assert.Equal("acc-1", ((RespostaCapturada)pelaConta[1]).ResourceId);
        Assert.Equal(HashDaConta, ((RespostaCapturada)pelaConta[1]).AccountHash);

        var doCache = new string('b', 64);
        Assert.Equal(doCache, ((ChamadaCapturada)Montar(Registro(rota: rota, corpo: corpo), cache: _ => doCache)[0]).AccountHash);

        var outra = Montar(Registro(rota: "/open-banking/accounts/v2/accounts/acc-9/transactions", corpo: corpo), cache: _ => null);
        Assert.Null(((ChamadaCapturada)outra[0]).AccountHash);
        Assert.All(outra, e => Assert.Null(Validar(e)));
    }

    [Fact]
    public void Token_e_cadastro_tem_a_url_inteira_do_banco_e_sem_fapi_valido_usam_o_capture_id()
    {
        var registro = Registro(rota: "/token", metodo: "post", status: 201, corpo: null, query: string.Empty) with { FapiEnviado = null, FapiRecebido = "nao-e-uuid" };
        var chamada = Assert.IsType<ChamadaCapturada>(Assert.Single(Montar(registro)));
        Assert.Equal("https://api.bancoestavel.exemplo/token", chamada.EndpointUriPrefix);
        Assert.Equal("POST", chamada.HttpMethod);
        Assert.Equal(registro.CaptureId, chamada.FapiInteractionId);
        Assert.Equal(string.Empty, chamada.ReceivedFapiInteractionId);
        Assert.Equal("https://api.bancoestavel.exemplo/register", MontadorDeEventos.PrefixoDoBanco("https://api.bancoestavel.exemplo", "/register"));
        Assert.Null(Validar(chamada));
    }

    [Fact]
    public void Erro_do_banco_vai_para_error_codes_e_o_corpo_nao_vai_ao_mqd()
    {
        var eventos = Montar(Registro(status: 422, corpo: """{"errors":[{"code":"PARAMETRO_INVALIDO","title":"t","detail":"d"}]}"""));
        var chamada = Assert.IsType<ChamadaCapturada>(Assert.Single(eventos));
        Assert.Equal("PARAMETRO_INVALIDO", chamada.AdditionalInfo.GetProperty("errorCodes")[0].GetString());
        Assert.Null(Validar(chamada));
    }

    [Fact]
    public void Timeout_e_queda_saem_so_como_chamada()
    {
        var timeout = Assert.IsType<ChamadaCapturada>(Assert.Single(Montar(Registro(desfecho: DesfechoDoRepasse.Timeout, status: null, corpo: null))));
        Assert.Equal((Desfechos.Timeout, 408), (timeout.Outcome, timeout.StatusCode!.Value));
        var queda = Assert.IsType<ChamadaCapturada>(Assert.Single(Montar(Registro(desfecho: DesfechoDoRepasse.FalhaDeConexao, status: null, corpo: null))));
        Assert.Equal(Desfechos.ConnectionFailure, queda.Outcome);
        Assert.Null(queda.StatusCode);
        Assert.Null(Validar(timeout));
        Assert.Null(Validar(queda));
    }

    [Fact]
    public void Corpo_acima_do_teto_sai_sem_body_com_o_motivo()
    {
        var registro = Registro() with { Corpo = null, CorpoAcimaDoTeto = true, BytesDaResposta = 5_000_000 };
        var resposta = Assert.IsType<RespostaCapturada>(Montar(registro)[1]);
        Assert.Null(resposta.Body);
        Assert.Equal(RespostaCapturada.CorpoGrandeDemais, resposta.BodySkipReason);
        Assert.Equal(5_000_000, resposta.BodyBytes);

        var pequeno = Origem with { TetoDoCorpo = 10 };
        var cortado = Assert.IsType<RespostaCapturada>(Montar(Registro(), origem: pequeno)[1]);
        Assert.Equal(RespostaCapturada.CorpoGrandeDemais, cortado.BodySkipReason);
        Assert.Null(Validar(resposta));
    }

    [Fact]
    public void Corpo_sem_copia_ou_que_nao_e_json_fica_so_na_chamada()
    {
        Assert.Single(Montar(Registro() with { Corpo = null }));
        Assert.Single(Montar(Registro(corpo: "<html>ok</html>")));
    }

    [Theory]
    [InlineData("gzip")]
    [InlineData("x-gzip")]
    [InlineData("deflate")]
    [InlineData("br")]
    public void Corpo_comprimido_e_descomprimido_para_o_mqd(string codificacao)
    {
        var comprimido = Comprimir(Encoding.UTF8.GetBytes(CorpoDaLista), codificacao);
        var registro = Registro() with { Corpo = comprimido, BytesDaResposta = comprimido.Length, CodificacaoDoCorpo = codificacao };
        var resposta = Assert.IsType<RespostaCapturada>(Montar(registro)[1]);
        Assert.Equal("acc-1", resposta.Body!.Value.GetProperty("data")[0].GetProperty("accountId").GetString());
    }

    [Fact]
    public void Codificacao_identity_desconhecida_corrompida_ou_que_estoura_o_teto()
    {
        Assert.Equal(2, Montar(Registro() with { CodificacaoDoCorpo = "identity" }).Count);
        Assert.Single(Montar(Registro() with { CodificacaoDoCorpo = "zstd" }));
        Assert.Single(Montar(Registro() with { CodificacaoDoCorpo = "gzip" }));

        var grande = Encoding.UTF8.GetBytes("{\"data\":\"" + new string('x', 50_000) + "\"}");
        var comprimido = Comprimir(grande, "gzip");
        var registro = Registro() with { Corpo = comprimido, BytesDaResposta = comprimido.Length, CodificacaoDoCorpo = "gzip" };
        var resposta = Assert.IsType<RespostaCapturada>(Montar(registro, origem: Origem with { TetoDoCorpo = 20_000 })[1]);
        Assert.Equal(RespostaCapturada.CorpoGrandeDemais, resposta.BodySkipReason);
    }

    [Fact]
    public void Argumentos_nulos_sao_recusados()
    {
        var endpoint = Catalogo.Identificar("GET", "/open-banking/accounts/v2/accounts");
        Assert.Throws<ArgumentNullException>(() => MontadorDeEventos.Montar(null!, Mariana, endpoint, Filtro, Origem, Envio));
        Assert.Throws<ArgumentNullException>(() => MontadorDeEventos.Montar(Registro(), null!, endpoint, Filtro, Origem, Envio));
        Assert.Throws<ArgumentNullException>(() => MontadorDeEventos.Montar(Registro(), Mariana, null!, Filtro, Origem, Envio));
        Assert.Throws<ArgumentNullException>(() => MontadorDeEventos.Montar(Registro(), Mariana, endpoint, Filtro, null!, Envio));
        Assert.Throws<ArgumentNullException>(() => MontadorDeEventos.PrefixoDoBanco(null!, "/token"));
    }

    private static byte[] Comprimir(byte[] dados, string codificacao)
    {
        using var saida = new MemoryStream();
        using (Stream compressor = codificacao switch
        {
            "deflate" => new ZLibStream(saida, CompressionLevel.Fastest, leaveOpen: true),
            "br" => new BrotliStream(saida, CompressionLevel.Fastest, leaveOpen: true),
            _ => new GZipStream(saida, CompressionLevel.Fastest, leaveOpen: true),
        })
        {
            compressor.Write(dados);
        }

        return saida.ToArray();
    }

    private static string? Validar(Evento evento) =>
        Validador.Validar(evento.EventType, JsonDocument.Parse(SerializadorDeEventos.ParaJson(evento)).RootElement.Clone());
}
