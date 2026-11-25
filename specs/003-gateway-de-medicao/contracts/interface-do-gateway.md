# Contrato: interface do gateway de medição

O que os sistemas da instituição chamam. É o mesmo formato do proxy do fornecedor de Open Finance, para a troca ser só de endereço ([ADR-010](../../../docs/05-adr/ADR-010-gateway-de-medicao.md)).

## Rota

```
{método} {endereço do gateway}{prefixo}/{consentId}/{rota do Open Finance}{?query}
Authorization: Bearer <token>
```

- `prefixo`: configurável, padrão `/gateway`.
- `rota do Open Finance`: começa por `/open-banking/`, ou é `/token` ou `/register`.
- Qualquer método, cabeçalho e corpo passam ao proxy, salvo os cabeçalhos de salto (`Connection`, `Keep-Alive`, `Proxy-Connection`, `TE`, `Trailer`, `Transfer-Encoding`, `Upgrade`) e o `Host`.

## Respostas

| Situação | O sistema recebe |
|---|---|
| O proxy respondeu | Exatamente o status, os cabeçalhos (salvo os de salto) e o corpo do proxy, no ritmo em que chegam |
| O proxy não respondeu os cabeçalhos em 15 s | 504 em `problem+json` |
| O proxy mandou os cabeçalhos e ficou 15 s sem mandar nenhum byte do corpo | A resposta é interrompida; o evento sai como `timeout` |
| O proxy está inacessível | 502 em `problem+json` |
| URL sem consentimento, sem rota ou com rota fora do formato | 400 em `problem+json`, sem chamar o proxy |

## Configuração (`Coletor:Gateway`)

| Chave | Padrão | Uso |
|---|---|---|
| `Prefixo` | `/gateway` | Prefixo da rota |
| `Proxy:Url` | — (obrigatória no papel `gateway`) | Endereço do proxy do fornecedor; no local, o Simulator ou o proxy falso |
| `TimeoutDoProxy` | `00:00:15` | Até os cabeçalhos da resposta |
| `LimiteDaFila` | 10.000 | Registros esperando o processamento |
| `TetoDoCorpo` | o de `Coletor:Envio:TetoDoCorpo` (4 MB) | Cópia para o MQD |
| `ArquivoDeConsentimentos` | `config/consentimentos-de-teste.json` | Implementação desta spec ([R6](../research.md#r6-o-registro-de-consentimentos)) |

O filtro do MQD fica em `Coletor:FiltroMqd` e as versões da chave em `Coletor:Pseudonimo:Versoes` ([data-model.md](../data-model.md)).

## Garantias

| # | Garantia | Requisito |
|---|---|---|
| G1 | A resposta ao sistema é byte a byte a do proxy | FR-002, SC-002 |
| G2 | Uma falha da medição nunca muda a resposta | FR-007, SC-006 |
| G3 | O caminho da chamada só repassa, copia até o teto e faz `TryWrite` | FR-005 |
| G4 | O token chega ao proxy e nunca aparece em evento, log, trace ou buffer | FR-014, SC-004 |
| G5 | Sem estado no caminho da chamada: várias instâncias atendem qualquer chamada | FR-006, RNF15 |
| G6 | O sistema que desiste no meio não interrompe a medição: o gateway lê o proxy até o fim | Caso de borda |
