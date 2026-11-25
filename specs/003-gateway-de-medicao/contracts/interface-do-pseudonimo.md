# Contrato: interface pública do componente de pseudônimo

Projeto `OpenFinance.Coletor.Pseudonimo`, pacote próprio usado pelo Coletor e, se o time de segurança aprovar, pelo BFF ([ADR-009](../../../docs/05-adr/ADR-009-componente-de-pseudonimo.md)). Não depende de outro projeto do Coletor nem de pacote de opções.

```csharp
public enum EstadoDaVersao { Ativa, SoBusca }

public sealed record VersaoDaChave(string Versao, EstadoDaVersao Estado, byte[] Chave)
{
    public override string ToString();          // nunca mostra a chave
}

public interface IVersoesDaChave
{
    VersaoDaChave Ativa { get; }
    IReadOnlyList<VersaoDaChave> Validas { get; } // ativa e so-busca
}

public static class Normalizacao
{
    public static string? Documento(string documento);     // CPF 11 dígitos, CNPJ 14 caracteres; senão null
    public static string? Conta(string compeCode, string? branchCode, string number, string checkDigit);
}

public sealed class Pseudonimizador(IVersoesDaChave versoes)
{
    public Pseudonimo? Documento(string documento);        // com a versão ativa
    public Pseudonimo? Conta(string compeCode, string? branchCode, string number, string checkDigit);
    public IReadOnlyList<Pseudonimo> DocumentoEmTodasAsVersoes(string documento); // para a busca do BFF
}

public sealed record Pseudonimo(string Hash, string Versao);   // 64 hex minúsculos
```

## Vetores fixos (chave falsa do ambiente local)

A chave falsa é `Y29sZXRvci1jaGF2ZS1mYWxzYS1kby1hbWJpZW50ZS1sb2NhbA==` (Base64 de `coletor-chave-falsa-do-ambiente-local`), versão `local-1`. Os testes do pacote conferem:

| Entrada | Texto normalizado |
|---|---|
| Documento `900.123.456-78` | `90012345678` |
| Documento `90012345678` | `90012345678` |
| Documento `12.ABC.345/01DE-35` | `12ABC34501DE35` |
| Conta 001 / 6272 / 0094088392 / 4 | `conta\|001\|6272\|94088392\|4` |
| Conta 341 / (vazia) / 12345678 / x | `conta\|341\|\|12345678\|X` |

Os valores HMAC esperados são calculados na implementação e gravados nos testes do pacote. O BFF roda os mesmos vetores.

## Garantias

| # | Garantia |
|---|---|
| P1 | Formatações diferentes do mesmo documento dão o mesmo pseudônimo |
| P2 | Uma conta e um documento com os mesmos dígitos nunca dão o mesmo pseudônimo (prefixo `conta\|`) |
| P3 | A chave nunca aparece em `ToString()`, log nem exceção |
| P4 | Documento inválido devolve `null`, sem exceção |
