# Contrato: proxy falso

Ferramenta `tools/OpenFinance.Coletor.ProxyFalso`. Faz o papel do proxy do fornecedor de Open Finance nos testes e no ambiente local, até o Simulator aceitar o formato ([research R11](../research.md#r11-proxy-falso)). Não vai para produção.

## Rota do proxy

| Rota | Comportamento |
|---|---|
| `{prefixo}/{consentId}/{**rota}` | Responde pelo roteiro programado; sem roteiro, 200 com um corpo JSON fixo que ecoa o consentimento e a rota |

## Rotas de controle

| Rota | Uso |
|---|---|
| `POST /_falso/roteiro` | Próximas respostas, em ordem: `{"status": 200, "cabecalhos": {...}, "corpo": "...", "corpoBase64": "...", "atrasoMs": 0, "blocos": 1, "intervaloEntreBlocosMs": 0, "queda": false, "vezes": 1}` |
| `GET /_falso/recebidos` | Cada requisição recebida: método, consentimento, rota, query, cabeçalhos (inclusive o `Authorization`) e o corpo |
| `DELETE /_falso` | Zera o roteiro e os recebidos |

`blocos` e `intervaloEntreBlocosMs` mandam o corpo em pedaços lentos, para medir o primeiro e o último byte. `queda` fecha a conexão sem responder.

## Opções

| Opção | Padrão | Uso |
|---|---|---|
| `--prefixo` | `/proxy` | Prefixo da rota |
| `--porta` | `8080` | No compose: 18192 |
