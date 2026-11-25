using OpenFinance.Coletor.Captura.Gateway.Dominio;
using OpenFinance.Coletor.Contrato.Eventos;

namespace OpenFinance.Coletor.Testes.Unidade.Gateway.Dominio;

/// <summary>T024 e T026: a medida da chamada (RN06, RN06a) e o código de erro do banco.</summary>
public sealed class MedidaEErroTests
{
    private static readonly DateTimeOffset Envio = new(2026, 11, 24, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Resposta_mede_do_envio_ao_ultimo_byte_e_ao_primeiro_byte()
    {
        var medida = MedidaDaChamada.Calcular(DesfechoDoRepasse.Resposta, 200, Envio, Envio.AddMilliseconds(200), Envio.AddMilliseconds(900));
        Assert.Equal(new Medida(Envio, 200, Desfechos.Response, 900, 200), medida);
    }

    [Fact]
    public void Timeout_da_408_sem_primeiro_byte()
    {
        var medida = MedidaDaChamada.Calcular(DesfechoDoRepasse.Timeout, null, Envio, null, Envio.AddSeconds(15));
        Assert.Equal(new Medida(Envio, 408, Desfechos.Timeout, 15_000, null), medida);
    }

    [Fact]
    public void Timeout_no_meio_do_corpo_tambem_da_408_sem_primeiro_byte()
    {
        var medida = MedidaDaChamada.Calcular(DesfechoDoRepasse.Timeout, 200, Envio, Envio.AddMilliseconds(30), Envio.AddSeconds(16));
        Assert.Equal(408, medida.StatusCode);
        Assert.Null(medida.TimeToFirstByte);
    }

    [Fact]
    public void Falha_de_conexao_fica_sem_status()
    {
        var medida = MedidaDaChamada.Calcular(DesfechoDoRepasse.FalhaDeConexao, null, Envio, null, Envio.AddMilliseconds(3));
        Assert.Equal(new Medida(Envio, null, Desfechos.ConnectionFailure, 3, null), medida);
    }

    [Fact]
    public void Cancelada_antes_do_envio_fica_sem_status()
    {
        var medida = MedidaDaChamada.Calcular(DesfechoDoRepasse.CanceladaAntesDoEnvio, null, Envio, null, Envio);
        Assert.Equal(new Medida(Envio, null, Desfechos.CancelledBeforeSend, 1, null), medida);
    }

    [Fact]
    public void Tempo_nunca_fica_abaixo_de_1_ms_nem_negativo()
    {
        var medida = MedidaDaChamada.Calcular(DesfechoDoRepasse.Resposta, 204, Envio, Envio.AddMilliseconds(-1), Envio);
        Assert.Equal(1, medida.ProcessTimespan);
        Assert.Equal(0, medida.TimeToFirstByte);
    }

    [Theory]
    [InlineData("""{"errors":[{"code":"NAO_INFORMADO","title":"x"}]}""", "NAO_INFORMADO")]
    [InlineData("""{"errors":[{"code":"A"},{"code":"B"}]}""", "A")]
    [InlineData("""{"errors":[]}""", null)]
    [InlineData("""{"errors":{"code":"A"}}""", null)]
    [InlineData("""{"errors":["A"]}""", null)]
    [InlineData("""{"errors":[{"code":1}]}""", null)]
    [InlineData("""{"errors":[{"title":"x"}]}""", null)]
    [InlineData("""{"data":{}}""", null)]
    [InlineData("""[1,2]""", null)]
    [InlineData("<html>erro</html>", null)]
    [InlineData("", null)]
    public void Le_o_codigo_de_erro_sem_lancar(string corpo, string? esperado) =>
        Assert.Equal(esperado, ErroDoBanco.Codigo(System.Text.Encoding.UTF8.GetBytes(corpo)));
}
