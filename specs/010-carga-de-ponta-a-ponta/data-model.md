# Data Model: Carga de ponta a ponta com o Simulator

Tudo vive em arquivos de `tools/carga/saida/`, fora do Git, e na memória do ingestor falso. Nada é gravado nas bases do Coletor além do que o evento de consentimento já grava.

## Mundo de carga (`mundo.json`)

| Campo | Tipo | Regra |
|---|---|---|
| `geradoEm` | data-hora UTC | |
| `total` | inteiro | De 1 ao teto do Simulator |
| `semente` | inteiro | Fixa; mesma semente e mesmo total, mesmas listas |
| `bancos` | lista de `{ endereco, organisationId }` | Só os bancos de carga |
| `lidos` | inteiro | Consentimentos lidos do mundo |
| `autorizados` | inteiro | Os `AUTHORISED` entre os lidos |
| `gateway`, `direto` | inteiro | Tamanho de cada lista |
| `publicados` | inteiro | Eventos aceitos pelo tópico |

## Listas da carga (`consentimentos-gateway.json`, `consentimentos-direto.json`)

Lista de `{ consentId, banco }`, na ordem do mundo virtual. Só autorizados. Os pares (0, 2, 4…) vão para o gateway, os ímpares para o direto. Nenhum documento, conta ou pseudônimo.

## Resumo da carga (`resumo-k6.json`)

O que o `handleSummary` do k6 grava, com estes campos lidos pelo relatório, por caminho (`direto`, `gateway`):

| Campo | Sentido |
|---|---|
| `ritmoPedido` | Chamadas por segundo pedidas |
| `duracaoSegundos` | Duração pedida |
| `chamadas` | Chamadas feitas |
| `naoSaiu` | Chamadas que o k6 não conseguiu iniciar (`dropped_iterations`) |
| `erros` | Falha de rede, timeout ou 5XX |
| `p50`, `p95`, `p99` | Milissegundos |
| `porStatus` | Contagem por status HTTP |

## Leitura da saúde (`saude-antes.json`, `saude-depois.json`)

O corpo de `GET /api/v1/saude`, como está no [contrato](../../openapi/coletor-operacao.yaml), sem mudança.

## Contagem por minuto (ingestor falso, `GET /_falso/contagem`)

Lista de `{ source, serverOrgId, endpoint, minuto, eventos }`. `minuto` é o `timestamp` da chamada truncado no minuto cheio, em UTC. Só eventos `chamada.capturada`. Sem pseudônimo nem `consentId`. Zera junto com `/_falso/limpar`.

## Relatório (`relatorio.md`)

Cabeçalho com data, semente, total, bancos, tamanho das listas, ritmo e duração. Uma tabela de metas:

| Coluna | Sentido |
|---|---|
| Meta | Nome curto |
| Valor | O medido |
| Limite | O que precisa |
| Resultado | `passou`, `não passou` ou `sem leitura` |
| Detalhe | O que falhou, com transmissora, endpoint e minuto quando houver |

Depois, a tabela dos percentis por caminho e a tabela por transmissora da saúde depois. O comando termina com 1 se alguma meta não for `passou`.
