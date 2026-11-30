# Contrato: comandos de carga da ferramenta

Os três comandos rodam dentro do contêiner `ferramenta` do compose de carga; os padrões são os endereços da rede do compose. Saída 0 quando deu certo, 1 quando não.

## `carga preparar`

```
carga preparar [--simulador http://simulator:8081] [--total 1000000] [--semente 42] [--consentimentos 20000]
               [--servidores redpanda:9092] [--topico consentimentos] [--saida /carga/saida]
```

1. Cria "Banco Carga Norte" e "Banco Carga Sul" com `POST /admin/instituicoes` quando faltarem (perfil `estavel`, público `ambos`, produtos `contas`), e ajusta cada um com `PATCH /admin/instituicoes/{endereco}` (ver [research R3](../research.md#r3-bancos-de-carga)).
2. `PUT /admin/massa/mundo-virtual` com `{ total, semente, distribuicao: { bancos: { norte: 50, sul: 50 }, perfis: <os perfis de dados do Simulator, em partes iguais> }, confirmar: true }`.
3. Percorre `GET /admin/massa/mundo-virtual/itens?inicio=i&quantidade=1000` até juntar `--consentimentos` `consentId`.
4. Para cada um, `GET /admin/proxy/consentimentos/{consentId}`, até 16 de cada vez. O que voltar 404 é contado e pulado.
5. Divide os `AUTHORISED` em pares (gateway) e ímpares (direto); publica no tópico, com chave `consentId`, um `consentimento.criado` por consentimento da lista do gateway.
6. Grava `mundo.json`, `consentimentos-gateway.json` e `consentimentos-direto.json`, e imprime uma linha de resumo.

Falha, sem gravar as listas, quando o Simulator não responde, quando o mundo não aceita o pedido (mostra os `erros` do Simulator) ou quando nenhum consentimento autorizado sobra. Se a publicação falhar no meio, imprime quantos foram e sai com 1.

## `carga saude`

```
carga saude --saida <arquivo> [--operacao http://coletor:8080] [--token <token de serviço>]
```

Grava o corpo de `GET /api/v1/saude`, com `Authorization: Bearer <token>` e `X-Perfil: engenharia`. Sai com 1 se a resposta não for 200; nesse caso grava `{"erro": "<motivo>"}`, para o relatório marcar "sem leitura".

## `carga relatorio`

```
carga relatorio [--pasta /carga/saida] [--ingestor-pcm http://ingestor-pcm:8080] [--esperar 00:00:30] [--saida <pasta>/relatorio.md]
```

Espera `--esperar` (para a captura e o envio terminarem o que veio da carga), lê `GET /_falso/contagem` do ingestor do PCM e os arquivos da pasta (`mundo.json`, `resumo-k6.json`, `saude-antes.json`, `saude-depois.json`), avalia as metas do [relatório](relatorio-de-carga.md), grava o Markdown e imprime a tabela de metas. Sai com 1 se alguma meta não passou ou ficou sem leitura.
