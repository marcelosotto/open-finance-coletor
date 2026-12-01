using OpenFinance.Coletor.Coleta.Consentimentos;

namespace OpenFinance.Coletor.Testes.Unidade.Coleta;

/// <summary>O motivo da falha que a Saúde mostra na última releitura (RN81a, RN88).</summary>
public sealed class MotivoDaFalhaDaConferenciaTests
{
    [Fact]
    public void A_falha_da_lista_mostra_o_proprio_texto()
    {
        var erro = new FalhaDaListaException("a página 1 da lista não respondeu (NameResolutionError).");

        Assert.Equal("a página 1 da lista não respondeu (NameResolutionError).", Conferencia.MotivoDaFalha(erro));
    }

    [Fact]
    public void As_outras_falhas_mostram_so_o_tipo_para_nao_vazar_dado_do_item()
    {
        var erro = new InvalidOperationException("documento 123.456.789-00 inválido");

        Assert.Equal(nameof(InvalidOperationException), Conferencia.MotivoDaFalha(erro));
    }
}
