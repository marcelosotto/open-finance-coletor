---

description: "Lista de tarefas da spec 002: contrato e envio"
---

# Tasks: Contrato e envio

**Input**: documentos de `specs/002-contrato-e-envio/`: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md), [contracts/](contracts/) e [quickstart.md](quickstart.md).

**Tests**: obrigatórios. A constituição manda escrever o teste primeiro (princípio VII), com 100% de cobertura no domínio e 80% no total. Os cenários de [contrato-de-envio.feature](../../docs/01-requisitos/gherkin/contrato-de-envio.feature) e [envio-aos-ingestores.feature](../../docs/01-requisitos/gherkin/envio-aos-ingestores.feature) rodam no CI. Em cada história, as tarefas de teste vêm antes do código e precisam **falhar** antes da implementação.

**Organization**: as tarefas estão agrupadas por história de usuário, para cada uma ser implementada e testada sozinha.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes e nenhuma dependência de tarefa aberta).
- **[Story]**: a história da [spec](spec.md): US1 a US5.
- Os caminhos são relativos à raiz do repositório.

## Regras que valem para todas as tarefas

- Nada de nome real de instituição em código, teste, exemplo ou commit. Os dados de teste usam a Instituição A e o Banco Estável, e as URLs usam `srv.exemplo` (princípio X).
- Hora e espera só por `TimeProvider`, inclusive `Task.Delay(espera, timeProvider)`. Nos testes, `FakeTimeProvider`. Todo teste de prazo tem limite de 10 s de relógio real.
- Sorteio só por `Random` injetado. Nos testes, uma semente fixa.
- Tipos `internal` por padrão. A fronteira pública é só o que está em [interface-do-envio.md](contracts/interface-do-envio.md).
- A biblioteca (`Contrato` e `Captura`) não usa MongoDB, Redis, ASP.NET Core nem `JsonSchema.Net`.
- Mensagens de erro, logs e nomes de teste em português, nomeando o destino, o `eventId` ou o motivo.

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: projetos, referências, esquemas no lugar final e o CI preparado para as duas features.

- [X] T001 Mover os cinco JSON Schema de `specs/002-contrato-e-envio/contracts/*.schema.json` para `contratos/envio/0.5.0/` (envelope, `chamada.capturada`, `resposta.capturada`, `paginacao.concluida` e `resposta-do-ingestor`), deixar em `contracts/` só um `README.md` que aponta para lá, e acrescentar `contratos/**/*.json text eol=lf` ao `.gitattributes` ([R3](research.md#r3-json-schema))
- [X] T002 [P] Em `src/OpenFinance.Coletor.Contrato/OpenFinance.Coletor.Contrato.csproj`, embutir `contratos/envio/0.5.0/*.schema.json` por link como `EmbeddedResource` com `LogicalName` `Esquemas/0.5.0/{arquivo}`
- [X] T003 [P] Em `src/OpenFinance.Coletor.Infra/OpenFinance.Coletor.Infra.csproj`, acrescentar a referência a `OpenFinance.Coletor.Captura`, e em `docs/02-arquitetura/c4/C4-codigo.md` conferir que a seta `inf --> cap` já está ([R1](research.md#r1-onde-cada-parte-mora))
- [X] T004 [P] Criar `tools/OpenFinance.Coletor.IngestorFalso/OpenFinance.Coletor.IngestorFalso.csproj` (SDK Web; → Contrato; pacote `JsonSchema.Net`) com `Program.cs` vazio e `public partial class Program`, e acrescentá-lo a `OpenFinance.Coletor.slnx`
- [X] T005 [P] Nos projetos de teste: Unidade → Contrato e Captura; Integração → IngestorFalso, Captura e Infra (pacote `Testcontainers.MongoDb`, já usado); Aceitação → Contrato, Captura, IngestorFalso e `Microsoft.Extensions.TimeProvider.Testing`
- [X] T006 [P] Ligar as duas features em `tests/OpenFinance.Coletor.Testes.Aceitacao/OpenFinance.Coletor.Testes.Aceitacao.csproj` com `<None Include="../../docs/01-requisitos/gherkin/contrato-de-envio.feature" Link="Features/contrato-de-envio.feature" />` e o mesmo para `envio-aos-ingestores.feature`, e em `reqnroll.json` excluir as tags `@spec-003` e `@spec-005` ([R14](research.md#r14-cenários-gherkin-desta-spec))
- [X] T007 [P] Em `.github/workflows/ci.yml` e `tools/cobertura-no-docker.sh`, passar `--filtro-dominio "OpenFinance.Coletor.Dominio.*;OpenFinance.Coletor.Catalogo.Dominio.*;OpenFinance.Coletor.Captura.Envio.Dominio.*;OpenFinance.Coletor.Contrato.Eventos.*;OpenFinance.Coletor.Contrato.IdDoEvento"` ao `cobertura conferir`. O código gerado do `JsonSerializerContext` fica fora do domínio e leva `[ExcludeFromCodeCoverage]` (T023); e acrescentar um passo que conta os cenários com `@spec-003` e `@spec-005` nos `.feature` de `docs/` e escreve "Cenários adiados: N (spec 003), M (spec 005)" no `$GITHUB_STEP_SUMMARY`
- [X] T008 Conferir `dotnet build OpenFinance.Coletor.slnx -warnaserror` sem aviso e `dotnet test` com os 157 testes da 001 verdes

**Checkpoint**: a solução compila com os projetos novos, e os testes da 001 continuam verdes.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: o ingestor falso, as opções e os tipos comuns do envio, que todas as histórias usam.

**⚠️ CRITICAL**: nenhuma história começa antes desta fase.

- [X] T009 Escrever o teste `tests/OpenFinance.Coletor.Testes.Unidade/Contrato/EsquemasTests.cs`: os cinco esquemas de `contratos/envio/0.5.0/` são JSON Schema 2020-12 válidos e resolvem as `$ref` entre si; um evento válido de cada tipo passa, e um evento inválido por regra é recusado: corpo, query e `documentHash` sem `hmacKeyVersion` em `chamada.capturada`; `clientSSId` faltando no `CLIENT`; `statusCode` 0; `producedAt` sem milissegundos; `eventId` faltando; `resposta.capturada` sem `body` e sem `bodySkipReason`, ou com os dois; `paginacao.concluida` com `pages` vazia ou `role` `SERVER`; `rejected` com `index` negativo
- [X] T010 [P] Escrever o teste `tests/OpenFinance.Coletor.Testes.Integracao/IngestorFalso/IngestorFalsoTests.cs`, contra o falso em processo com Kestrel numa porta livre ([ingestor-falso.md](contracts/ingestor-falso.md)): array com gzip válido dá 202 sem `rejected`; um evento inválido no meio dá 202 com `rejected` naquela posição e o primeiro erro do esquema; corpo que não é array dá 400 sem `rejected`; tipo de outro destino dá 404; `/_falso/roteiro` devolve 503 com `Retry-After`, 400 com `rejected`, 401, 413, atraso e queda na ordem programada; `/_falso/recebidos` e `/_falso/tentativas` listam o que chegou; `DELETE /_falso` zera
- [X] T011 Implementar o ingestor falso em `tools/OpenFinance.Coletor.IngestorFalso/Program.cs`, `Rotas.cs`, `Roteiro.cs` e `ValidadorDeEsquema.cs`, com as opções `--destino`, `--versao`, `--porta` e `--exigir-credencial`, lendo os esquemas embutidos de `Contrato`
- [X] T012 [P] Criar `tools/OpenFinance.Coletor.IngestorFalso/Dockerfile` e, em `docker-compose.yml`, os serviços `ingestor-mqd` (`--destino mqd`, porta `${COLETOR_PORTA_INGESTOR_MQD:-18190}`) e `ingestor-pcm` (`--destino pcm`, porta `${COLETOR_PORTA_INGESTOR_PCM:-18191}`), com healthcheck, e atualizar o comentário do topo
- [X] T013 [P] Escrever o teste `tests/OpenFinance.Coletor.Testes.Unidade/Envio/OpcoesDoEnvioTests.cs`: a seção `Coletor:Envio` do [R13](research.md#r13-prontidão-da-configuração) é lida com os padrões; `Prazo` ≤ `Teto`, `Teto` ≤ `Base`, `MaxBytes` ≤ `TetoDoCorpo`, valor ≤ 0 e URL inválida falham na subida, nomeando o campo; `ToString()` das opções de um destino com `Credencial` não mostra o valor (G8)
- [X] T014 Implementar `OpcoesDoEnvio`, `OpcoesDoDestino` e a validação em `src/OpenFinance.Coletor.Captura/Envio/OpcoesDoEnvio.cs`, e os tipos comuns `Destino`, `MotivoDeDescarte`, `EventoNoBuffer` e `LimitesDoLote` em `src/OpenFinance.Coletor.Captura/Envio/Tipos.cs` ([data-model.md](data-model.md#envio-projeto-captura-pasta-envio))
- [X] T015 [P] Implementar `MetricasDoEnvio` em `src/OpenFinance.Coletor.Captura/Envio/MetricasDoEnvio.cs`, com o medidor `OpenFinance.Coletor.Envio` e os instrumentos `coletor.envio.aceitos`, `coletor.envio.descartes`, `coletor.envio.tentativas`, `coletor.envio.atraso` e `coletor.envio.buffer` ([R11](research.md#r11-métricas-alertas-e-saúde)), e os `LoggerMessage` `Envio.Descarte` (Error), `Envio.Desistencia` e `Envio.CredencialRecusada` (Critical) e `Envio.RespostaNaoEsperada` (Error)

**Checkpoint**: o ingestor falso responde pelo contrato e valida contra o esquema. As opções sobem validadas.

---

## Phase 3: User Story 1 - Eventos no formato do contrato (Priority: P1) 🎯 MVP

**Goal**: os três eventos da 0.5.0 em código, com `eventId` determinístico, serializados no formato que o esquema aceita.

**Independent Test**: montar um evento de cada tipo, serializar, validar contra o esquema e conferir que um evento com campo proibido ou obrigatório faltando é recusado.

### Tests for User Story 1 ⚠️

- [X] T016 [P] [US1] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Contrato/IdDoEventoTests.cs` com os vetores do namespace `0338b241-8e4e-4b16-9f35-0eed76751e51` ([R2](research.md#r2-eventid-em-uuid-v5)): `chamada.capturada` + `11111111-2222-4333-8444-555555555555` → `5ee05bd0-eb31-561e-9b37-485cad35b25d`; `resposta.capturada` + o mesmo `captureId` → `9c0bca7d-52e9-572b-979c-8c0346d8288f`; `paginacao.concluida` + `c-0001` → `4a828e05-2bb4-5078-a2be-70238bdb7827`; o mesmo fato dá o mesmo valor, e fatos diferentes dão valores diferentes (US1, cenário 5)
- [X] T017 [P] [US1] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Contrato/SerializadorDeEventosTests.cs`: cada evento serializado passa no esquema da sua versão; `producedAt` e `timestamp` saem como `yyyy-MM-ddTHH:mm:ss.fffZ`; `statusCode` e `timeToFirstByte` vazios saem `null`, e `endpoint`, `receivedFapiInteractionId` e `query` vazios saem `""`; `correlationId`, `documentHash` e `accountHash` sem valor ficam fora; ida e volta (`ParaJson` e `DeJson`) dá o mesmo evento ([R4](research.md#r4-serialização))
- [X] T018 [P] [US1] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Contrato/EventosTests.cs`: `chamada.capturada` não tem propriedade de corpo, query, URL nem documento (por reflexão e no JSON); `resposta.capturada` com corpo de 478 KB sai com o corpo byte a byte igual, a query e os dois `x-fapi-interaction-id`; `RespostaCapturada.ComCorpo(corpo, teto)` com o corpo até o teto (4 MB) guarda o corpo inteiro, e acima do teto sai sem `body`, com `bodySkipReason` `corpo_grande_demais` e `bodyBytes` com o tamanho real (FR-004, RN74); `paginacao.concluida` traz `correlationId`, `firstFapiInteractionId` e `pages[]` com os identificadores (US1, cenários 2 a 4)
- [X] T019 [P] [US1] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/IngestorFalso/VersaoAnteriorTests.cs`: o falso com `--versao 0.4.0` aceita um `chamada.capturada` 0.5.0 com `accountHash` e um campo desconhecido, e ignora os dois (US1, cenário 6)
- [X] T020 [US1] Escrever os passos de `contrato-de-envio.feature` em `tests/OpenFinance.Coletor.Testes.Aceitacao/Passos/ContratoPassos.cs`: envelope comum, `chamada.capturada` sem corpo, `resposta.capturada` com o corpo inteiro, `paginacao.concluida`, `eventId` determinístico, versionamento (PATCH, MINOR, MAJOR e 0.x, pelas regras do UC14 numa função de teste) e o ingestor 0.4.0. O cenário do descarte contado fica para a US5 (T061)

### Implementation for User Story 1

- [X] T021 [P] [US1] Implementar `Evento`, `Origem`, `ChamadaCapturada`, `RespostaCapturada`, `PaginacaoConcluida` e `PaginaDaConsulta` em `src/OpenFinance.Coletor.Contrato/Eventos/`, com os campos do [contrato](../../docs/01-requisitos/contrato-de-envio.md), `VersaoDoContrato.Atual = "0.5.0"` e a fábrica `RespostaCapturada.ComCorpo(corpo, teto)`, que aplica o teto do corpo. A captura da 003 só chama a fábrica com o `TetoDoCorpo` da configuração
- [X] T022 [P] [US1] Implementar `IdDoEvento` (UUID v5 com SHA-1, RFC 9562) em `src/OpenFinance.Coletor.Contrato/IdDoEvento.cs`
- [X] T023 [US1] Implementar `SerializadorDeEventos` com `JsonSerializerContext` em `src/OpenFinance.Coletor.Contrato/SerializadorDeEventos.cs`, com o conversor de data-hora em milissegundos e o corpo como `JsonElement` copiado sem reformatar. A classe parcial do `JsonSerializerContext` leva `[ExcludeFromCodeCoverage]`, porque o código dela é gerado
- [X] T024 [P] [US1] Implementar `EsquemasDoContrato` em `src/OpenFinance.Coletor.Contrato/EsquemasDoContrato.cs` e `RespostaDoIngestor`/`Recusa` em `src/OpenFinance.Coletor.Contrato/RespostaDoIngestor.cs`
- [X] T025 [US1] Implementar o modo `--versao 0.4.0` do falso em `tools/OpenFinance.Coletor.IngestorFalso/ValidadorDeEsquema.cs`: esquema da 0.5.0 sem `accountHash` e aceitando `schemaVersion` 0.x
- [X] T026 [US1] Rodar T016 a T020 até ficarem verdes e conferir 100% de cobertura em `OpenFinance.Coletor.Contrato.Eventos.*` e `IdDoEvento`

**Checkpoint**: US1 sozinha entrega o contrato que a 003 e a 005 vão montar.

---

## Phase 4: User Story 2 - Enviar cada evento ao ingestor certo, pelo menos uma vez (Priority: P1)

**Goal**: o enviador com lotes, leitura das respostas, repetição com prazo de 15 minutos, destinos independentes e ordem por paginação, sobre o buffer em memória.

**Independent Test**: enfileirar eventos dos três tipos contra dois ingestores falsos, programar cada código do contrato e conferir o que chegou, o que ficou e o que foi para o descarte.

### Tests for User Story 2 ⚠️

- [X] T027 [P] [US2] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Envio/Dominio/MontagemDoLoteTests.cs`: o lote fecha em 5.000 eventos, em 5 MB ou em 1 s desde o primeiro item, o que vier primeiro; separa por `eventType`; um evento maior que `MaxBytes` vai sozinho (US2, cenário 2)
- [X] T028 [P] [US2] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Envio/Dominio/PoliticaDeRepeticaoTests.cs`: espera da tentativa n entre base/2 e base, com base = min(60 s, 2^(n−1) s); com `Retry-After` em segundos e em data HTTP, vale o maior entre o pedido e o calculado, sem o teto de 60 s; nenhuma tentativa marcada depois de `prazoAte`; em 15 minutos de falha seguida, menos de 30 tentativas (SC-008, [R8](research.md#r8-repetição-e-prazo))
- [X] T029 [P] [US2] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Envio/Dominio/LeituraDaRespostaTests.cs` com uma linha por item da tabela do [R9](research.md#r9-leitura-da-resposta-do-ingestor): 202 sem corpo, 202 com `rejected`, 400 com `rejected`, 400 sem `rejected`, 401, 413, 429, 503, 500, falha de rede, timeout, 403, 404, 405 e `rejected` com posição fora do lote ou repetida
- [X] T030 [P] [US2] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Envio/Dominio/DivisaoDoLoteTests.cs`: 413 em 1.000 dá dois lotes de 500; 413 em 1 dá descarte `evento_grande_demais`; a divisão preserva a ordem
- [X] T031 [P] [US2] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Envio/Dominio/OrdemPorPaginacaoTests.cs`: com a página 2 de `c-1` em voo, a página 3 de `c-1` espera e a página 1 de `c-2` segue; com a página 2 aceita ou recusada por validação, a página 3 é liberada; eventos sem `correlationId` nunca esperam ([R6](research.md#r6-ordem-por-paginação))
- [X] T032 [P] [US2] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Envio/ClienteHttpDeIngestorTests.cs` com `HttpMessageHandler` falso: `POST {url}/ingestao/v1/{eventType}` com `Content-Encoding: gzip` e array JSON; sem `Credencial`, nenhum `Authorization`; com `Credencial`, `Authorization` presente e ausente dos logs capturados; timeout de 30 s vira falha de rede
- [X] T033 [US2] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/Envio/EnviadorTests.cs`, contra dois falsos em processo e `FakeTimeProvider`, um teste por cenário da US2:
  - roteamento por tipo;
  - aceite e registro;
  - 503 sem `Retry-After`, 500, 404 e queda repetidos com o erro logado;
  - desistência no minuto 15 com `envio_falhou`;
  - aceite parcial de 500 com 2 recusados;
  - 400 com e sem `rejected`;
  - 401 que pausa o PCM, testa de novo em 5 minutos e não segura o MQD;
  - 413 que divide;
  - 429 com `Retry-After` 10;
  - ordem das páginas 1, 2 e 3 com a página 2 repetida;
  - o mesmo `eventId` no reenvio depois de o aceite se perder;
  - `environment` igual a `Coletor:Envio:Ambiente` e `producer` no formato `{sistema}/{versão}/{instância}` em todo evento que chega (FR-005).

  Todo evento que chega passa no esquema.
- [X] T034 [US2] Escrever os passos de `envio-aos-ingestores.feature` que não dependem do buffer durável nem das métricas em `tests/OpenFinance.Coletor.Testes.Aceitacao/Passos/EnvioPassos.cs`: `eventId` no reenvio, saída do buffer só com o aceite, aceite parcial, falha transitória, fechamento do lote, 400 com e sem lista, 401, 413 (as duas formas), desistência em 15 minutos, envio repetido sem nova coleta (com um contador falso de chamadas à transmissora) e ordem das páginas

### Implementation for User Story 2

- [X] T035 [P] [US2] Implementar `MontagemDoLote` em `src/OpenFinance.Coletor.Captura/Envio/Dominio/MontagemDoLote.cs`
- [X] T036 [P] [US2] Implementar `PoliticaDeRepeticao` em `src/OpenFinance.Coletor.Captura/Envio/Dominio/PoliticaDeRepeticao.cs`, com o `Retry-After` em segundos e em data HTTP
- [X] T037 [P] [US2] Implementar `LeituraDaResposta` e `ClassificacaoDaResposta` em `src/OpenFinance.Coletor.Captura/Envio/Dominio/LeituraDaResposta.cs`
- [X] T038 [P] [US2] Implementar `DivisaoDoLote` em `src/OpenFinance.Coletor.Captura/Envio/Dominio/DivisaoDoLote.cs` e `OrdemPorPaginacao` em `src/OpenFinance.Coletor.Captura/Envio/Dominio/OrdemPorPaginacao.cs`
- [X] T039 [US2] Implementar `IClienteDeIngestor` e `ClienteHttpDeIngestor` em `src/OpenFinance.Coletor.Captura/Envio/ClienteHttpDeIngestor.cs`, com gzip, `Authorization` só quando houver credencial, timeout configurável e um `HttpClient` por destino
- [X] T040 [US2] Implementar `IBufferDeEnvio` e uma primeira versão de `BufferEmMemoria`, sem limite, em `src/OpenFinance.Coletor.Captura/Envio/BufferEmMemoria.cs`, com `VencidosAsync` pelo `prazoAte`
- [X] T041 [US2] Implementar `EnviadorDeEventos` (`BackgroundService`, um laço por destino) em `src/OpenFinance.Coletor.Captura/Envio/EnviadorDeEventos.cs`, ligando `MontagemDoLote`, `OrdemPorPaginacao`, o cliente, `LeituraDaResposta`, `DivisaoDoLote`, `PoliticaDeRepeticao` e a desistência pelo prazo, e o estado do destino (`Ativo`, `Esperando`, `Pausado401`) do [data-model.md](data-model.md#estados-de-um-destino)
- [X] T042 [US2] Implementar `IEnvioDeEventos` e `ExtensoesDoEnvio.AdicionarEnvioDeEventos` em `src/OpenFinance.Coletor.Captura/Envio/ExtensoesDoEnvio.cs`, com o destino de cada tipo (FR-007) e o `producer` do [R13](research.md#r13-prontidão-da-configuração)
- [X] T043 [US2] Rodar T027 a T034 até ficarem verdes e conferir 100% de cobertura em `OpenFinance.Coletor.Captura.Envio.Dominio.*`

**Checkpoint**: com o buffer em memória, o envio já funciona de ponta a ponta contra os falsos.

---

## Phase 5: User Story 3 - Buffer durável da coleta ativa (Priority: P2)

**Goal**: o buffer no MongoDB que sobrevive à queda, reparte o trabalho entre instâncias sem quebrar a ordem, registra o aceite e avisa a desistência.

**Independent Test**: gravar 1.000 eventos, derrubar o processo antes do envio, subir de novo e conferir que os 1.000 chegam.

### Tests for User Story 3 ⚠️

- [X] T044 [P] [US3] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/Envio/BufferDuravelTests.cs` com Testcontainers.MongoDb (sem infraestrutura, o teste falha):
  - gravar duas vezes o mesmo evento não duplica;
  - a reserva respeita `proximaTentativaEm` e o lease, e um lease vencido é assumido por outra instância;
  - a reserva pega só o menor `sequencia` de cada `correlationId`;
  - `ConfirmarAsync` apaga e grava em `aceites`;
  - `DescartarAsync` grava em `descartes`;
  - `VencidosAsync` devolve o que passou de `prazoAte`, e a desistência grava em `desistencias`;
  - os índices do [data-model.md](data-model.md#buffer_de_envio) existem.
- [X] T045 [P] [US3] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/Envio/QuedaDeInstanciaTests.cs`: 1.000 eventos gravados, o host para antes do envio, um host novo sobe e os 1.000 chegam ao falso; duas instâncias com o mesmo buffer não mandam o mesmo `eventId` ao mesmo tempo, e as páginas de um `correlationId` chegam em ordem; com `FakeTimeProvider`, o falso do MQD fora por 10 minutos e depois de volta recebe 100% dos eventos do buffer durável, sem nenhum `eventId` que não tenha sido gravado e sem nova coleta (US3, cenários 1, 2 e 6, SC-002)
- [X] T046 [P] [US3] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/Envio/ControleDeVazaoTests.cs`:
  - acima de 100.000 documentos, `PausarColeta()` devolve `true`, e o sinal some abaixo do limite;
  - acima de 120.000, a gravação vai para o descarte como `buffer_cheio`;
  - o aceite fica registrado por destino;
  - a desistência de uma página de `c-1` aparece em `IAvisosDeDesistencia.LerAsync` (US3, cenários 3 a 5).

  Os limites do teste são reduzidos por configuração.
- [X] T047 [US3] Escrever os passos de `envio-aos-ingestores.feature` que usam o buffer durável em `tests/OpenFinance.Coletor.Testes.Aceitacao/Passos/BufferDuravelPassos.cs`: a queda da instância com 1.000 eventos e o ingestor cheio que reduz a coleta ativa sem parar a captura

### Implementation for User Story 3

- [X] T048 [US3] Implementar `BufferDuravelMongo` em `src/OpenFinance.Coletor.Infra/Envio/BufferDuravelMongo.cs`, com `_id` `{eventId}:{destino}`, `sequencia` por `correlationId`, reserva com `findOneAndUpdate` e lease por `correlationId`, `writeConcern: majority` e a criação dos índices na subida ([R7](research.md#r7-buffer-durável-no-mongodb))
- [X] T049 [P] [US3] Implementar `RegistroDeAceites` (`IRegistroDeAceites`) e `AvisosDeDesistencia` (`IAvisosDeDesistencia`) em `src/OpenFinance.Coletor.Infra/Envio/`, com os TTL de 7 dias e o de 30 dias de `descartes`
- [X] T050 [US3] Implementar `ControleDeVazao` (`IControleDeVazao`) em `src/OpenFinance.Coletor.Captura/Envio/ControleDeVazao.cs`, lendo o tamanho do buffer e os dois limites
- [X] T051 [US3] No `Host`, em `src/OpenFinance.Coletor.Host/Composicao.cs`, ligar `AdicionarEnvioDeEventos` com `UsarBufferDeEnvio<BufferDuravelMongo>` no papel `coleta`, e acrescentar a seção `Coletor:Envio` a `appsettings.json` e `appsettings.Development.json` com os falsos em 18190 e 18191
- [X] T052 [US3] Rodar T044 a T047 até ficarem verdes

**Checkpoint**: a coleta ativa da 005 já tem onde gravar, como saber o que foi aceito e como saber o que desistiu.

---

## Phase 6: User Story 4 - Buffer em memória nos sistemas da instituição (Priority: P2)

**Goal**: a fila limitada por destino, que nunca faz esperar quem enfileira.

**Independent Test**: com o falso fora do ar, encher a fila de um destino e conferir que enfileirar não espera, que o excedente é descartado e contado e que o outro destino segue.

### Tests for User Story 4 ⚠️

- [X] T053 [P] [US4] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Envio/BufferEmMemoriaTests.cs`: com a fila do MQD cheia, o evento mais novo é descartado como `fila_cheia` e `TentarEnfileirar` devolve `false`; um `chamada.capturada` entra na fila do PCM normalmente (US4, cenários 1 e 2)
- [X] T054 [P] [US4] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Envio/EnfileirarSemEsperaTests.cs`: com a fila cheia e o cliente travado, 100.000 chamadas a `TentarEnfileirar` terminam sem exceção, sem nenhuma esperar o cliente (cada uma volta sem ceder a thread) e em menos de 2 s no total, depois de um aquecimento de 10.000. O p99 de 1 ms do SC-006 é medido pelo comando de carga (T065) e registrado nas notas (T067), porque um limite de tempo tão curto num runner compartilhado do CI daria falso alarme (G1)

### Implementation for User Story 4

- [X] T055 [US4] Completar `BufferEmMemoria` com um `Channel` limitado por destino em `BoundedChannelFullMode.DropWrite`, `LimiteDaFila` da configuração e a contagem do descarte ([R5](research.md#r5-fila-em-memória-e-lote))
- [X] T056 [US4] Rodar T053 e T054 até ficarem verdes

**Checkpoint**: a biblioteca está pronta para a captura da 003 enfileirar sem pesar na chamada.

---

## Phase 7: User Story 5 - Perda e atraso visíveis (Priority: P2)

**Goal**: métrica e alerta para todo descarte e toda desistência, atraso medido por destino e os destinos na prontidão.

**Independent Test**: provocar um descarte de cada motivo, inclusive a desistência depois de 15 minutos, e conferir a métrica e o log de alerta de cada um.

### Tests for User Story 5 ⚠️

- [X] T057 [P] [US5] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/Envio/MetricasEAlertasTests.cs` com o exportador em memória do OpenTelemetry:
  - um descarte de cada um dos seis motivos soma 1 em `coletor.envio.descartes` com o destino e o motivo, e gera o log `Envio.Descarte`;
  - a desistência gera `Envio.Desistencia` em `Critical`;
  - o 401 gera `Envio.CredencialRecusada`;
  - `coletor.envio.atraso` registra o tempo do `producedAt` ao aceite por destino;
  - em todo teste com falha provocada, aceitos mais descartados é igual a enfileirados (SC-005, G7).
- [X] T058 [P] [US5] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/Saude/DestinosNaProntidaoTests.cs`: com os dois falsos, `/saude/pronto` dá 200 com `ValidadorMqd` e `ValidadorPcm` `pronto`; sem URL para um destino, ou com o destino pausado por 401, dá 503 em `problem+json` com o destino `fora`; um falso só parado, sem 401, não tira o destino da prontidão (FR-025)
- [X] T059 [P] [US5] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Envio/PrazoDeEnvioTests.cs` com `FakeTimeProvider`: um evento sem aceite há 15 minutos e 1 segundo não está mais no buffer, e existe o alerta de envio desistido (US5, cenário 2, SC-007)

### Implementation for User Story 5

- [X] T060 [US5] Ligar `MetricasDoEnvio` e os logs de alerta em todos os pontos de descarte, aceite, tentativa e desistência do `EnviadorDeEventos` e dos dois buffers, e registrar o medidor `OpenFinance.Coletor.Envio` no OpenTelemetry do Host em `src/OpenFinance.Coletor.Host/Composicao.cs`
- [X] T061 [US5] Escrever os passos de `envio-aos-ingestores.feature` e `contrato-de-envio.feature` que tratam de descarte e alerta em `tests/OpenFinance.Coletor.Testes.Aceitacao/Passos/DescartePassos.cs`: o esquema de "Todo descarte é contado e alertado" com os seis motivos, "Nenhum evento fica no buffer além do prazo de envio" e "O descarte é contado"
- [X] T062 [US5] Implementar `VerificacaoDosDestinos` (`IVerificacaoDeProntidao`) em `src/OpenFinance.Coletor.Infra/Envio/VerificacaoDosDestinos.cs` e registrá-la no Host
- [X] T063 [US5] Rodar T057 a T061 até ficarem verdes

**Checkpoint**: nenhuma perda é silenciosa, e a operação vê o estado de cada destino.

---

## Phase 8: Polish & Cross-Cutting Concerns

- [X] T064 [P] Escrever o teste `tests/OpenFinance.Coletor.Testes.Arquitetura/FronteirasTests.cs` para as regras novas: `Contrato` e `Captura` não dependem de `JsonSchema.Net` nem de MongoDB; `Infra` pode depender de `Captura`, e `Captura` não depende de `Infra` (G10)
- [X] T065 [P] Implementar o comando `envio carga` em `tools/OpenFinance.Coletor.Ferramentas/Comandos/CargaDeEnvio.cs`, com `--eventos-por-segundo`, `--duracao`, `--parar mqd|pcm` e `--parar-por`, imprimindo enfileirados, aceitos por destino, descartes por motivo, p50, p99 e máximo do atraso e o p99 do tempo de `TentarEnfileirar` (SC-006) ([R15](research.md#r15-carga))
- [X] T066 [P] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/Envio/CargaCurtaTests.cs`: 30 s a 1.000 eventos por segundo contra os falsos dão p99 até 60 s e nenhum descarte; com o MQD fora por 10 s, o p99 do PCM continua até 60 s (SC-003 e SC-004, versão do CI)
- [X] T067 Rodar o [quickstart](quickstart.md) dos passos 1 a 4 e 7, e registrar a saída da carga de 10 minutos (passo 6), com o p99 do atraso (SC-003) e o p99 de `TentarEnfileirar` (SC-006), numa seção "Notas da implementação" no fim deste arquivo
- [X] T068 [P] Atualizar `README.md` (Situação e "Rodar local" com os falsos), `docs/07-gerenciamento/sequencia-de-specs.md` (Andamento da 002) e `docs/08-operacao/README.md` (métricas `coletor.envio.*` e logs de alerta)
- [X] T069 Rodar `bash tools/cobertura-no-docker.sh` e conferir: todos os testes verdes, os cenários adiados listados, 100% no domínio e 80% no total
- [X] T070 Varrer os termos proibidos em todos os arquivos alterados e na mensagem, e fazer o commit

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Fase 1):** sem dependência.
- **Foundational (Fase 2):** depende do Setup. Bloqueia todas as histórias: o ingestor falso e as opções são usados por todas.
- **US1 (Fase 3):** depende da Fundação. As outras histórias montam eventos com os tipos dela.
- **US2 (Fase 4):** depende da US1.
- **US3 (Fase 5)** e **US4 (Fase 6):** dependem da US2 (o enviador e `IBufferDeEnvio`). Uma não depende da outra e podem andar em paralelo.
- **US5 (Fase 7):** depende da US2. Os testes de métricas do buffer durável (parte de T057) dependem também da US3.
- **Polish (Fase 8):** depende das histórias que ela mede.

### Within Each User Story

- Os testes vêm antes e falham antes do código.
- As políticas puras de `Envio/Dominio` vêm antes do enviador, que as liga.
- A história fecha quando os testes dela e os passos do Gherkin dela estão verdes.

### Parallel Opportunities

- No Setup: T002 a T007.
- Na Fundação: T010, T012, T013 e T015, depois de T009 e T011 começarem.
- Na US1: os testes T016 a T019, e T021, T022 e T024.
- Na US2: os testes T027 a T032, e as políticas T035 a T038.
- US3 e US4 inteiras, em paralelo, depois da US2.

---

## Parallel Example: User Story 2

```text
Tarefa: "Escrever MontagemDoLoteTests.cs (T027)"
Tarefa: "Escrever PoliticaDeRepeticaoTests.cs (T028)"
Tarefa: "Escrever LeituraDaRespostaTests.cs (T029)"
Tarefa: "Escrever DivisaoDoLoteTests.cs (T030)"
Tarefa: "Escrever OrdemPorPaginacaoTests.cs (T031)"
Tarefa: "Escrever ClienteHttpDeIngestorTests.cs (T032)"
```

---

## Implementation Strategy

### MVP First (User Story 1 Only)

1. Fase 1 (Setup) e Fase 2 (Foundational).
2. Fase 3 (US1): os eventos do contrato com o `eventId` e os esquemas.
3. **Parar e validar:** T016 a T020, e o ingestor falso aceitando os eventos montados.

### Incremental Delivery

1. Setup + Foundational + US1: o contrato existe em código.
2. US2: o envio ponta a ponta com o buffer em memória.
3. US3 e US4, em paralelo: o buffer durável para a 005 e a fila limitada para a 003.
4. US5: métricas, alertas e prontidão.
5. Polish: arquitetura, carga, quickstart e documentação.

Os cenários das duas features ficam vermelhos até a história de cada um terminar. Os cenários com `@spec-003` e `@spec-005` ficam excluídos e contados no resumo do CI. A spec só fecha com todos os outros verdes.

### Contagem

| Fase | Tarefas |
|---|---|
| Setup | 8 (T001–T008) |
| Foundational | 7 (T009–T015) |
| US1 | 11 (T016–T026) |
| US2 | 17 (T027–T043) |
| US3 | 9 (T044–T052) |
| US4 | 4 (T053–T056) |
| US5 | 7 (T057–T063) |
| Polish | 7 (T064–T070) |
| **Total** | **70** |

---

## Notas da implementação

- **Dependência nova na biblioteca:** `Microsoft.Extensions.Hosting.Abstractions` 10.0.14, em `Captura`. O enviador é um `BackgroundService`, e a biblioteca precisa de `ILogger` e `IServiceCollection` sem puxar o ASP.NET Core. É um pacote da própria plataforma .NET, na mesma versão do runtime. O plano dizia "nenhuma dependência nova" (R16); esta ficou como a única exceção.
- **Cenários adiados:** em vez de excluir as tags no `reqnroll.json`, os cenários com `@spec-003` e `@spec-005` param num gancho `BeforeScenario` e aparecem como **ignorados**, com o motivo, no resultado dos testes: 7 nesta spec (6 da 003 e 1 da 005). O CI também conta os dois grupos no resumo (R14).
- **Relógio falso:** o enviador expõe `ProcessarUmaVezAsync(destino)`. Os testes de integração e de aceitação dão as voltas e avançam o `FakeTimeProvider`, sem o laço em segundo plano. Os 15 minutos do prazo passam em milissegundos.
- **Buffer durável:** a reserva não espera o `MaxEspera` de 1 s: na coleta ativa, as páginas chegam uma a uma, e o que está pronto sai na volta seguinte. O tamanho do buffer é contado no MongoDB a cada gravação e a cada volta. Isso cabe no volume da coleta, e o teste de carga da 005 vai dizer se precisa de cache.
- **Lote cheio por bytes:** o lote também sai quando sobram eventos do mesmo tipo que não couberam. Sem isso, um lote de 4,4 MB com mais eventos esperando ficaria parado até o 1 s. Achado ao escrever o cenário dos 5 MB.
- **Ingestor falso:** sem instruções de nível superior no `Program`, porque o SDK Web do .NET 10 gera um `Program` público que colidia com o do Host nos testes. O projeto de integração referencia a ferramenta por `extern alias` pelo mesmo motivo.
- **Arquivos de teste:** alguns testes ficaram agrupados em arquivos maiores, com o ID da tarefa no comentário: `Contrato/ContratoTests.cs` (T009, T016 a T018), `Envio/PoliticasTests.cs` (T027 a T031), `Envio/EnvioTests.cs` (T013, T032, T053, T054, T059), `Integracao/Envio/IngestorFalsoTests.cs` (T010, T019) e `Integracao/Envio/BufferDuravelTests.cs` (T044 a T046). Os passos do Gherkin ficaram em `ContratoPassos.cs` e `EnvioPassos.cs` (T020, T034, T047, T061).
- **Windows:** o Controle de Aplicativo bloqueia as DLLs novas (`0x800711C7`). Os testes rodam no contêiner Linux com `bash tools/cobertura-no-docker.sh`, o mesmo pipeline do CI.
- **Quickstart (T067), rodado em 24/11/2026 numa máquina Windows com Docker Desktop:**
  - passo 1: os dois ingestores falsos sobem saudáveis no compose;
  - passo 3: 100 eventos/s por 30 s, 3.001 enfileirados, todos aceitos, p99 do atraso de 1,25 s;
  - passo 4, em versão curta (60 s com o MQD fora por 20 s): o PCM manteve o p99 em 1,23 s, o MQD recebeu os 3.000 eventos depois de voltar (p99 de 27,6 s), sem descarte;
  - passo 6, carga de referência: **1.000 eventos/s por 10 minutos, 600.008 enfileirados, todos aceitos, nenhum descarte, p99 do atraso de 1,24 s nos dois destinos (SC-003) e p99 de enfileirar de 0,028 ms (SC-006)**;
  - passo 7: o Coletor no contêiner responde `/saude/pronto` com os dois destinos prontos.
  - O passo 5 (desistência em 15 minutos com o ingestor real fora) não rodou à mão: é coberto pelos testes com o relógio falso.
- **Pipeline completo no contêiner Linux (T069):** 352 testes aprovados (13 de arquitetura, 235 de unidade, 47 de integração e 57 cenários Gherkin) e 7 cenários adiados como ignorados. Cobertura do domínio: 100% de linhas e de ramos. Total: 92,3% de linhas.

