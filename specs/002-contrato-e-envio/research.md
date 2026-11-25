# Pesquisa: Contrato e envio

**Spec**: [spec.md](spec.md) · **Plano**: [plan.md](plan.md)

Cada item traz a decisão, o motivo e as alternativas. O contexto técnico do plano não ficou com nenhum "NEEDS CLARIFICATION" depois daqui.

## R1. Onde cada parte mora

- **Decisão:**
  - **`Contrato`**: os tipos dos três eventos e do envelope, o serializador, o cálculo do `eventId`, os JSON Schema embutidos e o tipo da resposta do ingestor. É o único pacote que os Validadores podem referenciar ([PR05](../../docs/00-visao-geral/premissas.md#pr05)).
  - **`Captura`**, pasta `Envio`: `IBufferDeEnvio`, `BufferEmMemoria`, `EnviadorDeEventos`, `IClienteDeIngestor` e o cliente HTTP, `ControleDeVazao` e as políticas puras em `Envio/Dominio` (lote, repetição, prazo, divisão no 413, leitura da resposta), com 100% de cobertura.
  - **`Infra`**: `BufferDuravelMongo`, o registro de aceites e o aviso de desistência, e a verificação de prontidão dos destinos.
  - **`Host`**: a composição. No papel `coleta`, liga o buffer durável ao enviador.
- **Motivo:** é a divisão do [C4 — Código](../../docs/02-arquitetura/c4/C4-codigo.md#envio). A biblioteca não pode puxar MongoDB, então o buffer durável fica em `Infra` e implementa a interface da biblioteca.
- **Mudança no C4:** `Infra` passa a referenciar `Captura`, para implementar `IBufferDeEnvio`. O diagrama de projetos ganha a seta `inf --> cap`, e o teste de arquitetura continua proibindo o contrário.
- **Alternativas:** a interface do buffer em `Contrato` (poria código de envio no pacote dos Validadores); o enviador em `Coleta` (os sistemas da instituição não teriam enviador).

## R2. `eventId` em UUID v5

- **Decisão:** UUID v5 (RFC 9562, SHA-1) com o namespace fixo do Coletor `0338b241-8e4e-4b16-9f35-0eed76751e51`. O nome é o texto UTF-8 `{eventType}:{captureId}`, com o `captureId` em minúsculas e com hífens; em `paginacao.concluida`, `{eventType}:{correlationId}`. O cálculo tem cerca de 20 linhas em `Contrato`, sem pacote novo.
- **Motivo:** o contrato pede UUID v5 ([chave de idempotência](../../docs/01-requisitos/contrato-de-envio.md#chave-de-idempotência)), mas não fixava o namespace nem o formato do nome. Sem isso, dois produtores calculariam valores diferentes para o mesmo fato. O namespace e o formato entram no contrato neste mesmo commit (princípio I).
- **Alternativas:** um pacote de UUID (dependência nova, princípio IX); UUID v8 com SHA-256 (o contrato já diz v5).

## R3. JSON Schema

- **Decisão:** draft 2020-12. Um arquivo por evento e por versão em `contratos/envio/0.5.0/{eventType}.schema.json`, mais `resposta-do-ingestor.schema.json`. Os arquivos vão embutidos em `Contrato` por link. O desenho fica em [contracts/](contracts/), e as tarefas movem os arquivos para `contratos/envio/0.5.0/`, que vira a única cópia.
  - `additionalProperties` fica liberado no envelope e nos eventos, porque todo consumidor aceita campo opcional desconhecido ([princípio V](../../.specify/memory/constitution.md)).
  - Os campos proibidos são negados um a um: em `chamada.capturada`, `body`, `query`, `url` e `document` não podem aparecer ([RN73](../../docs/01-requisitos/regras-de-negocio.md#rn73)).
- **Validação no CI:** o ingestor falso (R12) valida cada evento recebido contra o esquema da versão do evento e recusa por posição o que não passa. Como todo teste de envio passa pelo ingestor falso, todo evento produzido nos testes é validado (FR-002). Um teste de unidade valida também cada evento montado direto.
- **Ferramenta:** `JsonSchema.Net`, que já é dependência de teste. No ingestor falso, ela passa a rodar numa ferramenta, nunca na biblioteca.
- **Alternativas:** gerar os esquemas a partir das classes C# (o contrato é dos três módulos e deve ser revisável à mão); OpenAPI (o contrato não é uma API do Coletor).

## R4. Serialização

- **Decisão:** `System.Text.Json` com gerador de código (`JsonSerializerContext`), nomes em camelCase e data-hora UTC com milissegundos (`yyyy-MM-ddTHH:mm:ss.fffZ`).
  - **Campo obrigatório que pode vir vazio:** texto vazio vira `""` (`endpoint`, `receivedFapiInteractionId`, `query`), e número vazio vira `null` (`statusCode`, `timeToFirstByte`). O campo sempre aparece.
  - **Campo opcional sem valor** (`correlationId`, `documentHash`, `accountHash`, `consentId`): fica fora do JSON. O corpo de `resposta.capturada` vai como `JsonElement`, copiado sem reformatar. O lote é um array JSON comprimido com `GZipStream`, com `Content-Encoding: gzip`.
- **Motivo:** sem dependência nova. O gerador de código evita reflexão e custo na subida, o que importa dentro dos sistemas da instituição.
- **Alternativas:** Newtonsoft (dependência nova); serializar o corpo como texto (dobraria o escape e mudaria o JSON).

## R5. Fila em memória e lote

- **Decisão:** `System.Threading.Channels`, um canal limitado por destino com `BoundedChannelFullMode.DropWrite`: com o canal cheio, `TryWrite` devolve `false`, o evento mais novo é descartado e a contagem de `fila_cheia` sobe (FR-018). Enfileirar nunca espera.
  - Um laço por destino lê o canal e fecha o lote em 5.000 eventos, 5 MB ou 1 s, separado por `eventType`, porque cada tipo vai num `POST` próprio.
  - O tamanho é medido no JSON serializado antes da compressão.
- **Padrões configuráveis:** fila de 10.000 eventos por destino. O número final sai do teste de carga ([R01](../../docs/07-gerenciamento/riscos.md)).
- **Alternativas:** `ConcurrentQueue` com contagem à mão (o canal já resolve limite e espera); `BlockingCollection` (bloqueia quem enfileira).

## R6. Ordem por paginação

- **Decisão:** o enviador mantém, por destino, o conjunto dos `correlationId` com evento em voo. Um evento cujo `correlationId` está em voo espera numa fila lateral daquele `correlationId` e só entra num lote depois do aceite ou da recusa final do anterior. Eventos sem `correlationId` não esperam.
- **No buffer durável:** cada documento tem `sequencia`, crescente por `correlationId` na gravação. A reserva de lote só pega, de cada `correlationId`, o documento de menor `sequencia` que não esteja reservado, e o lease vale para todos os documentos daquele `correlationId`. Assim, uma paginação fica com uma instância só (FR-011).
- **Motivo:** a clarificação 1 da spec exige que a página seguinte espere o aceite da anterior. Na coleta ativa, as páginas já chegam uma a uma, então o custo é pequeno.
- **Alternativas:** ordenar só dentro do lote (uma repetição inverteria a chegada); travar a paginação inteira até o resumo (prende eventos já prontos).

## R7. Buffer durável no MongoDB

- **Decisão:** coleção `buffer_de_envio`, um documento por evento × destino, com `_id` = `{eventId}:{destino}`, `destino`, `eventType`, `correlationId`, `sequencia`, `gravadoEm`, `prazoAte`, `leaseAte`, `dono`, `tentativas`, `proximaTentativaEm` e `evento` (o JSON do evento, como texto). Gravação com `writeConcern: majority` ([RNF04](../../docs/01-requisitos/requisitos.md#rnf04)).
  - A reserva usa `findOneAndUpdate` com lease, no mesmo padrão dos fluxos. Uma instância que cai perde o lease, e outra assume depois de `leaseAte`.
  - O aceite apaga o documento e grava em `aceites` (`eventId`, destino, `correlationId`, hora), com TTL de segurança de 7 dias.
  - A desistência apaga o documento, grava em `descartes` com o motivo `envio_falhou` e grava em `desistencias` o `correlationId`, que a coleta lê na spec 005.
- **Motivo:** o evento como texto evita mapear o contrato para BSON e preserva os bytes. `_id` por evento × destino torna a gravação idempotente.
- **Limite:** padrão de 100.000 documentos (configurável). Acima dele, `ControleDeVazao.PausarColeta()` devolve `true`. Se a gravação passar de 120% do limite, o evento vai para o descarte como `buffer_cheio`.
- **Alternativas:** um documento por lote (o aceite parcial quebraria o lote); BSON tipado (dois mapeamentos para manter).

## R8. Repetição e prazo

- **Decisão:**
  - Espera da tentativa `n` (a partir de 1): base = min(60 s, 1 s × 2^(n−1)), e espera = base/2 + sorteio entre 0 e base/2. O sorteio vem de um `Random` injetado.
  - Com `Retry-After` em segundos ou em data HTTP, a espera é a maior entre a pedida e a calculada, sem o teto de 60 s.
  - O prazo de envio é de 15 minutos desde a entrada do evento no buffer (`prazoAte`). Nenhuma tentativa começa depois do prazo. Ao vencer, o evento é descartado como `envio_falhou` (FR-017a).
  - Em 15 minutos, isso dá cerca de 25 tentativas por lote, abaixo das 30 do SC-008.
- **Motivo:** a variação evita que várias instâncias batam juntas quando o ingestor volta. A metade fixa garante que a espera nunca é zero.
- **Alternativas:** variação total, de 0 até a base (pode dar espera quase zero e mais tentativas); repetição sem prazo (descartada no clarify).

## R9. Leitura da resposta do ingestor

- **Decisão:** a resposta é classificada por uma função pura, em `Envio/Dominio`:

| Resposta | Classificação |
|---|---|
| 202 sem corpo ou sem `rejected` | Aceito inteiro |
| 202 com `rejected` | Aceite parcial |
| 400 com `rejected` | Aceite parcial ([D19](../../docs/01-requisitos/contrato-de-envio.md#divergencias)) |
| 400 sem `rejected` | Lote inválido: descarte de todos como `lote_invalido` |
| 401 | Credencial: pausa o destino e testa de novo em 5 minutos |
| 413 | Dividir: metade e metade; um evento sozinho vai para o descarte como `evento_grande_demais` |
| 429, 503, outro 5xx, falha de rede, timeout | Repetir |
| Qualquer outra (como 403, 404 ou 405) | Repetir, com o erro logado ([RN63](../../docs/01-requisitos/regras-de-negocio.md#rn63)) |
| `rejected` com posição fora do lote ou repetida | Repetir o lote e logar como erro do ingestor |

- **Formato de `rejected`:** `{"rejected": [{"index": 0, "reason": "..."}]}`, com a posição a partir de 0. Os nomes seguem a regra do contrato para campos próprios: inglês, em camelCase. O formato entra no contrato de envio neste commit e vai junto com o aviso da 0.5.0 aos Validadores. Esquema: [contratos/envio/0.5.0/resposta-do-ingestor.schema.json](../../contratos/envio/0.5.0/resposta-do-ingestor.schema.json).
- **Timeout do envio:** 30 s por requisição (configurável). Um timeout conta como falha de rede.

## R10. Envio sem autenticação

- **Decisão:** o cliente HTTP manda o cabeçalho `Authorization` só se a configuração do destino tiver `Credencial`. Nesta spec ela fica vazia. O valor nunca é logado: o tipo da opção sobrescreve `ToString()`, e o log do cliente não registra cabeçalhos.
- **Motivo:** a clarificação 2 da spec. O token de serviço e o mTLS entram quando o time de infra definir o cofre ([Q15](../../docs/07-gerenciamento/perguntas.md#q15)).

## R11. Métricas, alertas e saúde

- **Decisão:** `System.Diagnostics.Metrics`, com o medidor `OpenFinance.Coletor.Envio`, exportado pelo OpenTelemetry que o Host já tem:
  - `coletor.envio.aceitos`: contador, com `destino` e `event_type`;
  - `coletor.envio.descartes`: contador, com `destino` e `motivo`;
  - `coletor.envio.tentativas`: contador, com `destino` e `resultado`;
  - `coletor.envio.atraso`: histograma em segundos, do `producedAt` ao aceite, com `destino` (FR-024);
  - `coletor.envio.buffer`: medidor observável do tamanho do buffer, com `destino`.
- **Alerta:** nesta spec, um alerta é um log estruturado com `EventId` próprio e severidade:
  - `Envio.Descarte`, nível `Error`;
  - `Envio.Desistencia` e `Envio.CredencialRecusada`, nível `Critical`.
  - O log sai na hora, e a métrica é exportada a cada 60 s, dentro dos 5 minutos da [RNF05](../../docs/01-requisitos/requisitos.md#rnf05).
  - A gravação na coleção `alertas` e os níveis da plataforma ficam para a spec 007.
- **Saúde:** `VerificacaoDosDestinos`, em `Infra`, entra em `/saude/pronto`. O destino aparece como `fora` sem URL configurada ou pausado por 401 (FR-025).
- **Motivo:** sem dependência nova. A biblioteca só usa `System.Diagnostics`, e quem exporta é o sistema que a hospeda.

## R12. Ingestor falso

- **Decisão:** a ferramenta `tools/OpenFinance.Coletor.IngestorFalso`, uma Minimal API ASP.NET Core:
  - recebe `POST /ingestao/v1/{eventType}` com gzip;
  - valida cada evento contra o JSON Schema da versão que ele declara e devolve o aceite parcial no formato do R9;
  - guarda em memória os eventos aceitos e os `eventId` vistos;
  - tem uma rota de controle, `/_falso/roteiro`, para programar as próximas respostas (503, 400, 401, 413, 429 com `Retry-After`, atraso, queda) e `/_falso/recebidos` para consultar o que chegou.
- **Uso:** nos testes de integração e de aceitação, em processo com Kestrel numa porta livre, um para cada destino. No `docker-compose.yml`, dois serviços com a mesma imagem (`ingestor-mqd` e `ingestor-pcm`), para o quickstart. Um modo `--versao-maxima 0.4.0` aceita um evento 0.5.0 e ignora o campo novo (cenário 6 da US1).
- **Motivo:** os ingestores reais ainda não existem, e a spec pede testes contra ingestores falsos que seguem o contrato. Uma ferramenta própria, com o mesmo esquema do contrato, testa o envio de ponta a ponta sem rede externa.
- **Alternativas:** WireMock.NET (dependência nova, e não valida o JSON Schema); `HttpMessageHandler` falso (não exercita gzip, timeout e porta real).

## R13. Prontidão da configuração

- **Decisão:** a seção `Coletor:Envio` é validada na subida, como a `Coletor` da 001:

```json
{
  "Coletor": {
    "Envio": {
      "Produtor": { "Sistema": "coletor" },
      "Ambiente": "local",
      "Destinos": {
        "ValidadorMqd": { "Url": "http://localhost:18190", "Credencial": null },
        "ValidadorPcm": { "Url": "http://localhost:18191", "Credencial": null }
      },
      "Lote": { "MaxEventos": 5000, "MaxBytes": 5242880, "MaxEspera": "00:00:01" },
      "Repeticao": { "Base": "00:00:01", "Teto": "00:01:00", "Prazo": "00:15:00", "TesteDeCredencial": "00:05:00", "TimeoutDaRequisicao": "00:00:30" },
      "LimiteDaFila": 10000,
      "LimiteDoBufferDuravel": 100000,
      "TetoDoCorpo": 4194304
    }
  }
}
```

  - Sem URL de um destino, o Host sobe, mas `/saude/pronto` dá 503 e nomeia o destino.
  - `producer` = `{Sistema}/{versão informativa do assembly Captura}/{instância}`. A instância vem de `HOSTNAME` ou do nome da máquina.
  - `environment` vem de `Ambiente` ([RN09](../../docs/01-requisitos/regras-de-negocio.md#rn09)).
- **Teto do corpo:** 4 MB por padrão, abaixo do lote de 5 MB. Acima dele, `resposta.capturada` sai sem `body` e com `bodySkipReason` `corpo_grande_demais` ([RN74](../../docs/01-requisitos/regras-de-negocio.md#rn74)).

## R14. Cenários Gherkin desta spec

- **Decisão:** o projeto de aceitação liga `contrato-de-envio.feature` e `envio-aos-ingestores.feature` de `docs/`, como fez com `catalogo.feature`. Os cenários que dependem de specs seguintes ganham, em `docs/`, a tag da spec que os cobre: `@spec-003` no esquema da RN60 e no cenário do `accountHash`, e `@spec-005` no da data coberta, que já existe.
  - O `reqnroll.json` exclui essas tags, e o CI lista o total de cenários excluídos no resumo, para a exclusão nunca ser silenciosa (princípio VIII).
  - Na spec que cobre o cenário, a tag sai.
- **Os passos** usam o relógio falso (`FakeTimeProvider`) e o ingestor falso. Os cenários de 15 minutos rodam em milissegundos.

## R15. Carga

- **Decisão:** um comando novo na ferramenta, `envio carga --eventos-por-segundo 1000 --duracao 00:10:00`. Ele produz eventos sintéticos contra os ingestores falsos do compose e imprime o p50, o p99 e o máximo do atraso, além dos descartes.
  - Mede o SC-003 e o SC-004: com `--parar mqd`, o ingestor do MQD cai no meio da carga e o atraso do PCM continua sendo medido.
  - O CI roda uma versão curta, de 30 s, como teste de integração com limite de p99. A carga de 10 minutos é manual e fica no quickstart.
- **Motivo:** dez minutos por PR deixariam o CI lento demais. A versão curta pega uma regressão grosseira.

## R16. Dependências

- **Decisão:** nenhuma dependência nova. Tudo vem do .NET 10 (`System.Threading.Channels`, `System.IO.Compression`, `System.Text.Json`, `System.Diagnostics.Metrics`, `HttpClient`) ou de pacotes que a 001 já usa: `MongoDB.Driver` em `Infra`, `JsonSchema.Net` no ingestor falso e nos testes, `Testcontainers.MongoDb` e `FakeTimeProvider` nos testes.
- **Motivo:** princípio IX.
