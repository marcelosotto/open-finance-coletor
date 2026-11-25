using System.Text.Json;
using System.Text.Json.Nodes;
using OpenFinance.Coletor.Dominio.Consentimentos;
using OpenFinance.Coletor.Testes.Compartilhado.Coleta;
using Fixtures = OpenFinance.Coletor.Testes.Compartilhado.Coleta.Consentimentos;

namespace OpenFinance.Coletor.Testes.Unidade.Dominio.Consentimentos;

/// <summary>A leitura do objeto e do evento do contrato de consentimentos (T007, FR-001, FR-004).</summary>
public class LeituraDoConsentimentoTests
{
    private static readonly IPseudonimizacao Pseudonimizacao = Fixtures.Pseudonimizacao();

    [Fact]
    public void O_objeto_completo_e_lido_com_pseudonimo_e_sem_documento_em_claro()
    {
        var expira = Fixtures.Base.AddYears(1);
        var leitura = LeituraDoConsentimento.LerObjeto(Fixtures.Json(Fixtures.Mariana(expiraEm: expira)), Pseudonimizacao);

        Assert.True(leitura.Valido);
        var c = leitura.Consentimento!;
        Assert.Equal("urn:bancoestavel:MARIANA01", c.ConsentId);
        Assert.Equal(new Guid(Fixtures.BancoEstavel), c.ServerOrgId);
        Assert.Equal("https://api.bancoestavel.exemplo", c.EndpointUriPrefix);
        Assert.Equal(EstadosDoConsentimento.Autorizado, c.Estado);
        Assert.Equal(["ACCOUNTS_READ", "ACCOUNTS_TRANSACTIONS_READ", "RESOURCES_READ"], c.Permissoes);
        Assert.Equal(expira, c.ExpiraEm);
        Assert.Equal(Fixtures.Base, c.AtualizadoEm);
        Assert.Null(c.Rejeicao);
        Assert.Equal(64, c.DocumentHash.Length);
        Assert.Equal("local-1", c.VersaoDaChave);
        var conta = Assert.Single(c.Contas);
        Assert.Equal("conta-mariana-1", conta.AccountId);
        Assert.Equal(64, conta.AccountHash.Length);
        var texto = c.ToString();
        Assert.DoesNotContain(Fixtures.DocumentoDeMariana, texto, StringComparison.Ordinal);
        Assert.DoesNotContain(Fixtures.ContaDeMariana, texto, StringComparison.Ordinal);
        Assert.True(c.AtivoEm(Fixtures.Base));
        Assert.False(c.VencidoEm(Fixtures.Base));
        Assert.True(c.VencidoEm(expira));
        Assert.False(c.AtivoEm(expira));
    }

    [Fact]
    public void O_rejected_traz_o_rejection_oficial()
    {
        var c = LeituraDoConsentimento.LerObjeto(Fixtures.Json(Fixtures.Mariana(EstadosDoConsentimento.Rejeitado)), Pseudonimizacao).Consentimento!;

        Assert.Equal(new Rejeicao("USER", "CUSTOMER_MANUALLY_REVOKED"), c.Rejeicao);
        Assert.False(c.AtivoEm(Fixtures.Base));
    }

    [Fact]
    public void Sem_expiracao_o_consentimento_nao_vence()
    {
        var c = LeituraDoConsentimento.LerObjeto(Fixtures.Json(Fixtures.Joao()), Pseudonimizacao).Consentimento!;

        Assert.Null(c.ExpiraEm);
        Assert.Empty(c.Contas);
        Assert.False(c.VencidoEm(DateTimeOffset.MaxValue));
        Assert.True(c.AtivoEm(DateTimeOffset.MaxValue));
    }

    [Fact]
    public void Um_endereco_http_tambem_vale()
    {
        var objeto = Fixtures.Mariana();
        objeto["endpointUriPrefix"] = "http://api.bancoestavel.exemplo";

        Assert.True(LeituraDoConsentimento.LerObjeto(Fixtures.Json(objeto), Pseudonimizacao).Valido);
    }

    [Fact]
    public void Um_campo_de_texto_que_vem_como_numero_da_evento_invalido()
    {
        var objeto = Fixtures.Mariana();
        objeto["consentId"] = 123;

        AssertInvalido(LeituraDoConsentimento.LerObjeto(Fixtures.Json(objeto), Pseudonimizacao), "consentId");
    }

    [Theory]
    [InlineData("consentId")]
    [InlineData("serverOrgId")]
    [InlineData("endpointUriPrefix")]
    [InlineData("estado")]
    [InlineData("tipoDeDocumento")]
    [InlineData("documento")]
    [InlineData("permissoes")]
    [InlineData("atualizadoEm")]
    public void Faltar_um_campo_obrigatorio_da_evento_invalido(string campo)
    {
        var objeto = Fixtures.Mariana();
        objeto.Remove(campo);

        AssertInvalido(LeituraDoConsentimento.LerObjeto(Fixtures.Json(objeto), Pseudonimizacao), campo);
    }

    [Theory]
    [InlineData("serverOrgId", "nao-e-uuid")]
    [InlineData("endpointUriPrefix", "/relativo")]
    [InlineData("endpointUriPrefix", "sem esquema nem host")]
    [InlineData("endpointUriPrefix", "ftp://api.bancoestavel.exemplo")]
    [InlineData("estado", "CONSUMED")]
    [InlineData("tipoDeDocumento", "RG")]
    [InlineData("documento", "123")]
    [InlineData("atualizadoEm", "ontem")]
    [InlineData("expiraEm", "amanha")]
    [InlineData("consentId", "   ")]
    public void Um_valor_fora_do_contrato_da_evento_invalido(string campo, string valor)
    {
        var objeto = Fixtures.Mariana();
        objeto[campo] = valor;

        AssertInvalido(LeituraDoConsentimento.LerObjeto(Fixtures.Json(objeto), Pseudonimizacao), campo);
    }

    [Fact]
    public void Expiracao_nula_vale_como_ausente()
    {
        var objeto = Fixtures.Mariana();
        objeto["expiraEm"] = null;

        Assert.Null(LeituraDoConsentimento.LerObjeto(Fixtures.Json(objeto), Pseudonimizacao).Consentimento!.ExpiraEm);
    }

    [Fact]
    public void Expiracao_que_nao_e_texto_da_evento_invalido()
    {
        var objeto = Fixtures.Mariana();
        objeto["expiraEm"] = 42;

        AssertInvalido(LeituraDoConsentimento.LerObjeto(Fixtures.Json(objeto), Pseudonimizacao), "expiraEm");
    }

    [Theory]
    [InlineData("""{"permissoes": "ACCOUNTS_READ"}""")]
    [InlineData("""{"permissoes": ["ACCOUNTS_READ", 1]}""")]
    [InlineData("""{"permissoes": ["ACCOUNTS_READ", " "]}""")]
    public void Permissoes_fora_do_contrato_dao_evento_invalido(string trecho)
    {
        var objeto = Fixtures.Mariana();
        objeto["permissoes"] = JsonNode.Parse(trecho)!["permissoes"]!.DeepClone();

        AssertInvalido(LeituraDoConsentimento.LerObjeto(Fixtures.Json(objeto), Pseudonimizacao), "permissoes");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("""[]""")]
    [InlineData("""{"reason": {"code": "X"}}""")]
    [InlineData("""{"rejectedBy": "USER"}""")]
    [InlineData("""{"rejectedBy": "USER", "reason": "X"}""")]
    [InlineData("""{"rejectedBy": "USER", "reason": {}}""")]
    public void Rejected_sem_rejection_completo_da_evento_invalido(string? rejection)
    {
        var objeto = Fixtures.Mariana(EstadosDoConsentimento.Rejeitado);
        objeto.Remove("rejection");
        if (rejection is not null)
        {
            objeto["rejection"] = JsonNode.Parse(rejection);
        }

        AssertInvalido(LeituraDoConsentimento.LerObjeto(Fixtures.Json(objeto), Pseudonimizacao), "rejection");
    }

    [Fact]
    public void Contas_incompletas_ou_invalidas_ficam_de_fora()
    {
        var objeto = Fixtures.Mariana();
        objeto["contas"] = JsonNode.Parse("""
            [
              "nao-e-objeto",
              { "compeCode": "001", "number": "1", "checkDigit": "1" },
              { "accountId": "sem-numero", "compeCode": "001", "checkDigit": "1" },
              { "accountId": "sem-agencia", "compeCode": "001", "number": "12345", "checkDigit": "6" }
            ]
            """);

        var conta = Assert.Single(LeituraDoConsentimento.LerObjeto(Fixtures.Json(objeto), Pseudonimizacao).Consentimento!.Contas);
        Assert.Equal("sem-agencia", conta.AccountId);
    }

    [Fact]
    public void Contas_que_nao_sao_lista_sao_ignoradas()
    {
        var objeto = Fixtures.Mariana();
        objeto["contas"] = "nenhuma";

        Assert.Empty(LeituraDoConsentimento.LerObjeto(Fixtures.Json(objeto), Pseudonimizacao).Consentimento!.Contas);
    }

    [Fact]
    public void Um_objeto_que_nao_e_objeto_da_evento_invalido()
    {
        AssertInvalido(LeituraDoConsentimento.LerObjeto(JsonSerializer.SerializeToElement(1), Pseudonimizacao), "consentimento");
    }

    [Theory]
    [InlineData("consentimento.criado")]
    [InlineData("consentimento.atualizado")]
    [InlineData("consentimento.revogado")]
    public void O_evento_do_contrato_e_lido(string tipo)
    {
        var leitura = LeituraDoConsentimento.LerEvento(Fixtures.Json(Fixtures.Evento(Fixtures.Mariana(), tipo)), Pseudonimizacao);

        Assert.True(leitura.Valido);
    }

    [Theory]
    [InlineData("tipo", "consentimento.apagado")]
    [InlineData("tipo", null)]
    [InlineData("eventoId", null)]
    [InlineData("ocorridoEm", "agora")]
    [InlineData("consentimento", null)]
    public void Um_envelope_fora_do_contrato_da_evento_invalido(string campo, string? valor)
    {
        var evento = Fixtures.Evento(Fixtures.Mariana());
        evento.Remove(campo);
        if (valor is not null)
        {
            evento[campo] = valor;
        }

        AssertInvalido(LeituraDoConsentimento.LerEvento(Fixtures.Json(evento), Pseudonimizacao), campo);
    }

    [Fact]
    public void Um_evento_que_nao_e_objeto_da_evento_invalido()
    {
        AssertInvalido(LeituraDoConsentimento.LerEvento(JsonSerializer.SerializeToElement("texto"), Pseudonimizacao), "evento");
    }

    [Fact]
    public void A_leitura_exige_a_pseudonimizacao()
    {
        var json = Fixtures.Json(Fixtures.Mariana());
        Assert.Throws<ArgumentNullException>(() => LeituraDoConsentimento.LerObjeto(json, null!));
        Assert.Throws<ArgumentNullException>(() => LeituraDoConsentimento.LerEvento(json, null!));
    }

    private static void AssertInvalido(ResultadoDaLeitura leitura, string campo)
    {
        Assert.False(leitura.Valido);
        Assert.Equal(ResultadoDaLeitura.EventoInvalido, leitura.Motivo);
        Assert.Equal(campo, leitura.Detalhe);
    }
}
