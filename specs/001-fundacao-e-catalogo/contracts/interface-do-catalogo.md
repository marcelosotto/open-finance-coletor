# Contrato: interface pública do catálogo

Projeto `OpenFinance.Coletor.Catalogo`. É o que a biblioteca de captura (spec 003) e a coleta ativa (spec 005) usam. Todo o resto do projeto é `internal`. Os nomes podem mudar na implementação, mas as garantias abaixo não mudam sem atualizar este arquivo.

## Tipos

```csharp
public interface ICatalogo
{
    string Commit { get; }
    bool Pronto { get; }
    IReadOnlyList<string> Problemas { get; }
    IReadOnlyList<OperacaoDoCatalogo> Operacoes { get; }

    EndpointIdentificado Identificar(string metodo, string url);
    ClasseDoEndpoint? ClasseDe(OperacaoDoCatalogo operacao);
    TimeSpan TimeoutComum { get; }   // 15 s, da tabela oficial
}

public sealed record OperacaoDoCatalogo(
    string Api, string Familia, string Grupo, string Versao, string VersaoNaUrl,
    string Metodo, string Prefixo, string Caminho)
{
    public string Endpoint => Prefixo + Caminho;
}

public sealed record ClasseDoEndpoint(
    string Contrato, string Secao, string Metodo, string Caminho,
    ClasseDeFrequencia Frequencia, int SlaMs, Tpm Tpm, int? LimiteMensal);

public enum ClasseDeFrequencia { Alta, MediaAlta, Media, Baixa }

public abstract record Tpm
{
    public sealed record Fixo(int Valor) : Tpm;
    public sealed record FaixaQca : Tpm;
    public sealed record NaoDefinido : Tpm;
}

public sealed record EndpointIdentificado(
    string Endpoint, string Api, string ApiVersion, string Family, string Group,
    string FrequencyClass, ClasseDoEndpoint? Classe, bool UnknownEndpoint);

public static class CatalogoEmbutido
{
    public static ICatalogo Carregar();   // lê os recursos embutidos, sem rede
}
```

## Garantias

| # | Garantia | Origem |
|---|---|---|
| G1 | `Identificar` nunca lança exceção, para nenhuma entrada (nula, vazia, URL inválida). Entrada que não identifica dá `UnknownEndpoint = true` e campos vazios | FR-008, princípio IV |
| G2 | `Identificar` é pura: sem rede, sem estado mutável, sem relógio. Pode ser chamada de várias threads ao mesmo tempo | FR-010 |
| G3 | O `Endpoint` devolvido é sempre um template do catálogo, nunca a URL real | FR-007, [RN04](../../../docs/01-requisitos/regras-de-negocio.md#rn04) |
| G4 | Esquema, host, porta, query string, fragmento, barra final e o prefixo do servidor antes de `/open-banking/` não mudam o resultado | Edge cases da spec |
| G5 | Segmento literal vence segmento com parâmetro no mesmo nível | FR-009 |
| G6 | Caminhos iguais em APIs diferentes resolvem cada um pela sua API | FR-012, US2 cenário 3 |
| G7 | Versão na URL que não está no catálogo dá desconhecido | Edge case `v9` |
| G8 | `CatalogoEmbutido.Carregar()` não acessa a rede. Se um recurso falta ou é inválido, devolve um catálogo com `Pronto = false` e `Problemas` preenchido, sem exceção | FR-003, US1 cenário 2 |
| G9 | O assembly não referencia MongoDB, Redis, ClickHouse, ASP.NET Core nem `Microsoft.OpenApi` | [C4 — Código](../../../docs/02-arquitetura/c4/C4-codigo.md), [R10](../research.md#r10-fronteiras-verificadas-no-ci) |

## Exemplos

| Método e URL | `Endpoint` | `ApiVersion` | `Family` | `UnknownEndpoint` |
|---|---|---|---|---|
| `GET https://srv.exemplo/open-banking/accounts/v2/accounts/abc-123/transactions?page=2` | `/open-banking/accounts/v2/accounts/{accountId}/transactions` | `v2` | `Contas` | `false` |
| `GET https://srv.exemplo/gw/x/open-banking/accounts/v2/accounts/` | `/open-banking/accounts/v2/accounts` | `v2` | `Contas` | `false` |
| `GET https://srv.exemplo/open-banking/credit-cards-accounts/v2/accounts` | `/open-banking/credit-cards-accounts/v2/accounts` | `v2` | `Cartão de Crédito` | `false` |
| `GET https://srv.exemplo/open-banking/accounts/v2/accounts/abc/transactions-current` | `/open-banking/accounts/v2/accounts/{accountId}/transactions-current` | `v2` | `Contas` | `false` |
| `GET https://srv.exemplo/open-banking/accounts/v9/accounts` | `""` | `v9` | `""` | `true` |
| `GET https://srv.exemplo/qualquer/coisa` | `""` | `""` | `""` | `true` |

Os caminhos e as versões exatas vêm das specs no commit fixado. A lista completa de URLs de teste (SC-004) é gerada a partir do próprio catálogo: para cada operação, uma URL com valores de exemplo nos parâmetros, um prefixo de servidor e uma query string.
