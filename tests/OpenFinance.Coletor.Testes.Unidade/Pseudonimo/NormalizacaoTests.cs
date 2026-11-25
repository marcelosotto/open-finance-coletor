using OpenFinance.Coletor.Pseudonimo.Dominio;

namespace OpenFinance.Coletor.Testes.Unidade.Pseudonimo;

/// <summary>T008: a normalização antes do HMAC (contracts/interface-do-pseudonimo.md).</summary>
public sealed class NormalizacaoTests
{
    [Theory]
    [InlineData("900.123.456-78", "90012345678")]
    [InlineData("90012345678", "90012345678")]
    [InlineData(" 900 123 456 78 ", "90012345678")]
    [InlineData("12.ABC.345/01DE-35", "12ABC34501DE35")]
    [InlineData("12.abc.345/01de-35", "12ABC34501DE35")]
    [InlineData("12.345.678/0001-95", "12345678000195")]
    public void Documento_valido_fica_so_com_letras_e_digitos_em_maiusculas(string entrada, string esperado) =>
        Assert.Equal(esperado, Normalizacao.Documento(entrada));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("1234567890")]
    [InlineData("123456789012")]
    [InlineData("9001234567A")]
    [InlineData("12.ABC.345/01DE-3X")]
    [InlineData("123456789012345")]
    public void Documento_invalido_devolve_nulo(string? entrada) => Assert.Null(Normalizacao.Documento(entrada));

    [Theory]
    [InlineData("001", "6272", "0094088392", "4", "conta|001|6272|94088392|4")]
    [InlineData("1", "62", "94088392", "4", "conta|001|0062|94088392|4")]
    [InlineData("341", null, "12345678", "x", "conta|341||12345678|X")]
    [InlineData("341", "", "12345678", "x", "conta|341||12345678|X")]
    [InlineData(" 341 ", " ", " 12345678 ", " x ", "conta|341||12345678|X")]
    [InlineData("341", "1", "0000", "0", "conta|341|0001|0|0")]
    public void Conta_valida_segue_a_rn76(string compe, string? agencia, string numero, string digito, string esperado) =>
        Assert.Equal(esperado, Normalizacao.Conta(compe, agencia, numero, digito));

    [Theory]
    [InlineData(null, "1", "123", "4")]
    [InlineData("", "1", "123", "4")]
    [InlineData("1234", "1", "123", "4")]
    [InlineData("0A1", "1", "123", "4")]
    [InlineData("001", "12345", "123", "4")]
    [InlineData("001", "12A", "123", "4")]
    [InlineData("001", "1", "", "4")]
    [InlineData("001", "1", null, "4")]
    [InlineData("001", "1", "12-3", "4")]
    [InlineData("001", "1", "123", "")]
    [InlineData("001", "1", "123", null)]
    [InlineData("001", "1", "123", "45")]
    [InlineData("001", "1", "123", "-")]
    public void Conta_com_campo_invalido_devolve_nulo(string? compe, string? agencia, string? numero, string? digito) =>
        Assert.Null(Normalizacao.Conta(compe, agencia, numero, digito));
}
