# Contracts: Fluxos e resumo por transmissora

O contrato HTTP é o [OpenAPI 3.1](../../../openapi/coletor-operacao.yaml), versão 0.3.0.

## HTTP

### `GET /api/v1/fluxos` (mudada)

- `estado` opcional: `ativo`, `desligado`, `em_quarentena` ou `bloqueado`. Sem ele, todos. Outro valor: 422 (`estado`).
- `transmissora`, `familia`, `limite` e `cursor` como na 0.2.0.
- Cada item do `Fluxo` ganha `motivo` (texto ou `null`); `estado` aceita `desligado`.

### `GET /api/v1/fluxos/resumo` (nova)

```json
{
  "atualizadoEm": "2026-11-27T10:42:30.000Z",
  "totais": { "total": 7, "ativos": 5, "desligados": 0, "emQuarentena": 1, "bloqueados": 1, "vencidos": 2 },
  "itens": [
    {
      "organisationId": "22222222-2222-4222-8222-222222222222",
      "nome": "Banco Lento",
      "ativa": true,
      "total": 3, "ativos": 2, "desligados": 0, "emQuarentena": 0, "bloqueados": 1, "vencidos": 2,
      "vencidoMaisAntigoEm": "2026-11-27T09:12:30.000Z",
      "atrasoMinutos": 90,
      "ultimaColetaEm": null,
      "familias": [ { "familia": "contas", "total": 3, "ativos": 2, "desligados": 0, "emQuarentena": 0, "bloqueados": 1, "vencidos": 2 } ]
    }
  ]
}
```

Erros: 401 sem token; 503 com o MongoDB fora.

## Dominio (`OpenFinance.Coletor.Dominio.Fluxos`)

```csharp
public sealed record ContagemDeFluxos(long Total, long Ativos, long Desligados, long EmQuarentena, long Bloqueados, long Vencidos)
{
    public static readonly ContagemDeFluxos Zero;
    public ContagemDeFluxos Mais(ContagemDeFluxos outra);
}
public sealed record GrupoDeFluxos(string OrganisationId, string Familia, ContagemDeFluxos Contagem, DateTimeOffset? VencidoMaisAntigoEm, DateTimeOffset? UltimaColetaEm);
public sealed record CadastroDaTransmissora(string OrganisationId, string Nome, bool Ativa);
public sealed record ResumoDaFamilia(string Familia, ContagemDeFluxos Contagem);
public sealed record ResumoDaTransmissora(string OrganisationId, string Nome, bool Ativa, ContagemDeFluxos Contagem,
    DateTimeOffset? VencidoMaisAntigoEm, long AtrasoMinutos, DateTimeOffset? UltimaColetaEm, IReadOnlyList<ResumoDaFamilia> Familias);
public sealed record ResumoDosFluxos(DateTimeOffset AtualizadoEm, ContagemDeFluxos Totais, IReadOnlyList<ResumoDaTransmissora> Itens);

public static class ResumoDosFluxosCalculo
{
    public static ResumoDosFluxos Montar(IEnumerable<GrupoDeFluxos> grupos, IEnumerable<CadastroDaTransmissora> cadastros, DateTimeOffset agora);
}
```

## Coleta (`OpenFinance.Coletor.Coleta.Operacao`)

```csharp
// era IFluxosParados
public interface IListaDeFluxos
{
    Task<Pagina<FluxoConsultado>> ListarAsync(string? estado, string? transmissora, string? familia, int limite, string? depoisDe, DateTimeOffset agora, CancellationToken ct);
    Task<ResumoDosFluxos> ResumirAsync(DateTimeOffset agora, CancellationToken ct);
}
// FluxoConsultado ganha string? Motivo
```
