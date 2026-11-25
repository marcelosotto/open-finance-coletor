---

description: "Lista de tarefas da spec 003: gateway de medição"
---

# Tasks: Gateway de medição

**Input**: documentos de `specs/003-gateway-de-medicao/`: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md), [contracts/](contracts/) e [quickstart.md](quickstart.md).

**Tests**: obrigatórios (princípio VII), com 100% de cobertura no domínio e 80% no total. Os cenários de [captura-de-trafego.feature](../../docs/01-requisitos/gherkin/captura-de-trafego.feature) e [privacidade.feature](../../docs/01-requisitos/gherkin/privacidade.feature) rodam no CI, e os dois cenários da spec 002 que estavam com `@spec-003` passam a rodar. Em cada história, os testes vêm antes e falham antes do código.

**Organization**: tarefas agrupadas por história, para cada uma ser implementada e testada sozinha.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência aberta).
- **[Story]**: a história da [spec](spec.md): US1 a US5.
- Caminhos relativos à raiz do repositório.

## Regras que valem para todas as tarefas

- Nada de nome real de instituição nem do fornecedor de Open Finance. Bancos e clientes fictícios (Banco Estável, Banco Alfa, Mariana) e URLs `srv.exemplo` (princípio X).
- Hora e espera só por `TimeProvider`. Sorteio só por `Random` injetado.
- Nenhum teste de CI com limite de tempo de relógio apertado: a meta de 10 ms é medida pela carga (T060) e registrada nas notas. Os testes provam a ausência de espera por estrutura (um proxy que trava, um ingestor fora do ar) e por timeout generoso do teste.
- Laços do domínio com índice em vez de `foreach` sobre LINQ, e código gerado com `[ExcludeFromCodeCoverage]`, para a cobertura de ramos ficar em 100% (lições da spec 002).
- Nenhum cabeçalho de credencial copiado para o registro; nenhum cabeçalho nem URL com query em log.
- Tipos `internal` por padrão. A fronteira pública é a de [contracts/](contracts/).

---

## Phase 1: Setup (Shared Infrastructure)

- [X] T001 Em `.github/workflows/ci.yml`, `tools/cobertura-no-docker.sh` e no padrão de `tools/OpenFinance.Coletor.Ferramentas/Comandos/ConferirCobertura.cs`, acrescentar `OpenFinance.Coletor.Captura.Gateway.Dominio.*` e `OpenFinance.Coletor.Pseudonimo.Dominio.*` ao filtro de domínio
- [X] T002 [P] Criar `tools/OpenFinance.Coletor.ProxyFalso/OpenFinance.Coletor.ProxyFalso.csproj` (SDK Web, sem referência a projeto do Coletor), com `PontoDeEntrada.Main` (sem instruções de nível superior) e um `Dockerfile`, e acrescentar o projeto a `OpenFinance.Coletor.slnx` ([R11](research.md#r11-proxy-falso))
- [X] T003 [P] Nos projetos de teste: Unidade → Pseudonimo; Integração → Pseudonimo e ProxyFalso; Aceitação → Pseudonimo, ProxyFalso, Host e `Microsoft.AspNetCore.Mvc.Testing`, mais os links de `captura-de-trafego.feature` e `privacidade.feature`
- [X] T004 [P] No `docker-compose.yml`, o serviço `proxy-falso` (porta `${COLETOR_PORTA_PROXY:-18192}`, healthcheck pelo próprio binário) e, no serviço `coletor`, `Coletor__Gateway__Proxy__Url=http://proxy-falso:8080/proxy`; no `.github/workflows/ci.yml`, o build da imagem do proxy falso
- [X] T005 [P] Criar `config/consentimentos-de-teste.json` com consentimentos fictícios no formato de [consentimentos-de-teste.schema.json](contracts/consentimentos-de-teste.schema.json) (Mariana no Banco Estável com duas contas, uma empresa com CNPJ alfanumérico no Banco Alfa), cada um com o `endpointUriPrefix` do banco (`https://api.bancoestavel.exemplo/...`) e acrescentar `config/*.json` ao `.gitattributes` se faltar
- [X] T006 Em `tests/OpenFinance.Coletor.Testes.Aceitacao/Passos/ContextoDoEnvio.cs`, acrescentar ao gancho as tags `spec-004`, `spec-008`, `pendente-q19` e `pendente-lista-pcm`, cada uma com o motivo; no `ci.yml`, contar essas tags no resumo dos cenários adiados
- [X] T007 Conferir `dotnet build OpenFinance.Coletor.slnx -warnaserror` sem aviso

**Checkpoint**: a solução compila com os projetos novos.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: o componente de pseudônimo, o proxy falso, o registro de consentimentos e o motivo de descarte novo, que todas as histórias usam.

**⚠️ CRITICAL**: nenhuma história começa antes desta fase.

- [X] T008 [P] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Pseudonimo/NormalizacaoTests.cs` com a tabela de [interface-do-pseudonimo.md](contracts/interface-do-pseudonimo.md): CPF com e sem máscara, CNPJ alfanumérico, tamanhos inválidos (devolve `null`), contas com e sem agência, número com zeros à esquerda e dígito minúsculo
- [X] T009 [P] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Pseudonimo/PseudonimizadorTests.cs`: vetores fixos com a chave falsa `local-1` (os valores esperados são gravados no teste na primeira implementação e nunca mais mudam), formatações diferentes do mesmo documento dão o mesmo hash (P1), conta e documento com os mesmos dígitos dão hashes diferentes (P2), `ToString()` da versão não mostra a chave (P3), documento inválido devolve `null` (P4), `DocumentoEmTodasAsVersoes` traz a `ativa` e a `so-busca`, e uma configuração sem exatamente uma `ativa` é recusada
- [X] T010 Implementar `Normalizacao`, `Pseudonimo`, `VersaoDaChave` e `EstadoDaVersao` em `src/OpenFinance.Coletor.Pseudonimo/Dominio/`, e `Pseudonimizador` e `IVersoesDaChave` em `src/OpenFinance.Coletor.Pseudonimo/` ([R7](research.md#r7-pseudônimo))
- [X] T011 [P] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/Gateway/ProxyFalsoTests.cs`: rota `{prefixo}/{consentId}/{**rota}` ecoa consentimento e rota; o roteiro devolve status, cabeçalhos, corpo, corpo em blocos lentos, atraso e queda na ordem; `/_falso/recebidos` traz método, rota, query, cabeçalhos (com o `Authorization`) e corpo; `DELETE /_falso` zera ([proxy-falso.md](contracts/proxy-falso.md))
- [X] T012 Implementar o proxy falso em `tools/OpenFinance.Coletor.ProxyFalso/` (`ProxyFalsoApp.Criar`, `IniciarAsync` numa porta livre, roteiro e recebidos em memória)
- [X] T013 [P] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Gateway/RegistroDeConsentimentosEmArquivoTests.cs`: o arquivo de teste passa no esquema; um consentimento conhecido resolve `serverOrgId`, `endpointUriPrefix` (o do banco), `documentHash`, `hmacKeyVersion` e as contas com `accountHash`; um desconhecido devolve vazio; o documento e o número da conta em claro não ficam em nenhum campo do objeto carregado (busca por reflexão)
- [X] T014 Implementar `IRegistroDeConsentimentos`, `ConsentimentoResolvido` e `RegistroDeConsentimentosEmArquivo` (com cache de 5 minutos) em `src/OpenFinance.Coletor.Captura/Consentimentos/` ([R6](research.md#r6-o-registro-de-consentimentos))
- [X] T015 [P] Acrescentar `ContextoIncompleto` (`contexto_incompleto`) a `MotivoDeDescarte` em `src/OpenFinance.Coletor.Captura/Envio/Tipos.cs`, com o teste dos textos em `tests/OpenFinance.Coletor.Testes.Unidade/Envio/EnvioTests.cs`, e a linha nova na tabela de métricas de `docs/08-operacao/README.md`

**Checkpoint**: pseudônimo com vetores fixos, proxy falso no ar, consentimentos resolvidos.

---

## Phase 3: User Story 1 - Os sistemas chamam o Open Finance pelo gateway (Priority: P1) 🎯 MVP

**Goal**: o repasse fiel ao proxy, em streaming, com os erros 400, 502 e 504.

**Independent Test**: um cliente de teste contra o gateway e o proxy falso, comparando com a resposta direta do proxy.

### Tests for User Story 1 ⚠️

- [X] T016 [P] [US1] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Gateway/Dominio/LeituraDaRotaTests.cs`: separa `consentId`, rota e query; aceita `/open-banking/...`, `/token` e `/register`; recusa consentimento vazio, rota vazia e rota fora do formato; tira o `resourceId` dos templates com parâmetro de recurso ([R5](research.md#r5-lendo-a-url-do-gateway))
- [X] T017 [P] [US1] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/Gateway/RepasseTests.cs` com o `Host` no papel `gateway` (`WebApplicationFactory`) e o proxy falso:
  - GET com query, POST com corpo e cabeçalhos próprios chegam ao proxy iguais, com o mesmo `Authorization`;
  - a resposta (status, cabeçalhos sem os de salto, corpo binário de 3 MB e corpo gzip) chega ao cliente byte a byte igual;
  - 4XX e 5XX do proxy voltam iguais;
  - o proxy que trava os cabeçalhos dá 504 em 15 s de relógio falso;
  - o proxy que manda os cabeçalhos e trava no meio do corpo tem a leitura encerrada depois de 15 s sem nenhum byte, e o evento sai como `timeout`;
  - a queda do proxy dá 502;
  - URL sem consentimento ou fora do formato dá 400 em `problem+json` e o proxy não recebe nada;
  - os cabeçalhos de salto não passam nos dois sentidos (US1, cenários 1 a 4; G1)
- [X] T018 [P] [US1] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/Gateway/StreamingTests.cs`: com o proxy mandando o corpo em 5 blocos com 200 ms entre eles, o cliente recebe o primeiro bloco antes de o proxy mandar o último (o gateway não espera o corpo inteiro); com o cliente desistindo no meio, o proxy é lido até o fim (G6)

### Implementation for User Story 1

- [X] T019 [P] [US1] Implementar `LeituraDaRota` em `src/OpenFinance.Coletor.Captura/Gateway/Dominio/LeituraDaRota.cs`
- [X] T020 [US1] Implementar `RepasseAoProxy` em `src/OpenFinance.Coletor.Captura/Gateway/RepasseAoProxy.cs`: `HttpClient` próprio com `SocketsHttpHandler` (sem descompressão, cookies nem redirecionamento), `ResponseHeadersRead`, timeout de 15 s com o relógio injetado, cabeçalhos de salto filtrados ([R2](research.md#r2-como-repassar))
- [X] T021 [US1] Implementar `CopiaDoCorpo` em `src/OpenFinance.Coletor.Captura/Gateway/CopiaDoCorpo.cs`: laço com buffer do `ArrayPool`, escrita ao cliente bloco a bloco, cópia para o MQD até o teto, instantes do primeiro e do último byte, leitura até o fim quando o cliente desiste, e encerramento depois de 15 s sem nenhum byte do proxy ([R2](research.md#r2-como-repassar), [R3](research.md#r3-cópia-da-resposta-sem-atrasar))
- [X] T022 [US1] No `Host`: papel `gateway` em `ValidacaoDoColetor`, seção `Coletor:Gateway` com validação (proxy obrigatório no papel), rota `{Prefixo}/{consentId}/{**rota}` que usa `LeituraDaRota`, `RepasseAoProxy` e `CopiaDoCorpo`, e as respostas 400, 502 e 504 em `problem+json`, em `src/OpenFinance.Coletor.Host/Gateway/RotaDoGateway.cs` e `Composicao.cs`
- [X] T023 [US1] Rodar T016 a T018 até ficarem verdes

**Checkpoint**: os sistemas já podem trocar o endereço do proxy pelo do gateway.

---

## Phase 4: User Story 2 - Medir cada chamada como a PCM oficial (Priority: P1)

**Goal**: cada chamada repassada vira `chamada.capturada` e, pelo filtro, `resposta.capturada`, com banco e cliente pelo consentimento.

**Independent Test**: chamadas conhecidas pelo gateway, conferindo os eventos nos ingestores falsos.

### Tests for User Story 2 ⚠️

- [X] T024 [P] [US2] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Gateway/Dominio/MedidaDaChamadaTests.cs`: com envio às 10:00:00.000, primeiro byte às .200 e último às .900, `timestamp` é 10:00:00.000, `processTimespan` 900 e `timeToFirstByte` 200; timeout dá 408, `processTimespan` igual ao esperado e `timeToFirstByte` vazio; falha de conexão dá `connection-failure` sem status ([RN06](../../docs/01-requisitos/regras-de-negocio.md#rn06), [RN06a](../../docs/01-requisitos/regras-de-negocio.md#rn06a))
- [X] T025 [P] [US2] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Gateway/Dominio/MontadorDeEventosTests.cs`: um registro e um consentimento resolvido dão um `chamada.capturada` com `role` `CLIENT`, `clientOrgId` e `clientSSId` da configuração, `serverOrgId`, `endpointUriPrefix` (o do banco, nunca o do proxy) e `documentHash` do consentimento, endpoint do catálogo e o mesmo `eventId` para o mesmo `captureId`; URL fora do catálogo dá `endpoint` vazio e `unknownEndpoint`; `x-fapi-interaction-id` diferente sai como veio; com o filtro aprovando, sai também `resposta.capturada` com o corpo; `consentId` e `resourceId` saem; todo evento montado passa no JSON Schema da spec 002
- [X] T026 [P] [US2] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Gateway/Dominio/ErroDoBancoTests.cs`: `errors[0].code` de um corpo 4XX ou 5XX vai para `additionalInfo.errorCodes`; corpo sem `errors`, vazio ou que não é JSON não preenche nada e não lança
- [X] T027 [US2] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/Gateway/MedicaoTests.cs` com o gateway, o proxy falso e os dois ingestores falsos:
  - 10 GET 200 com o consentimento de Mariana dão 10 `chamada.capturada` no PCM e 10 `resposta.capturada` no MQD;
  - Token, Consentimentos, Recursos e dados dão `chamada.capturada`;
  - o proxy que trava dá um evento com `outcome` `timeout` e status 408, e a queda dá `connection-failure` sem status (FR-008);
  - um consentimento desconhecido é respondido normalmente, não gera evento e soma `contexto_incompleto`;
  - todo evento que chega passa no esquema (US2, cenários 1 a 6)
- [X] T028 [US2] Escrever os passos de `captura-de-trafego.feature` em `tests/OpenFinance.Coletor.Testes.Aceitacao/Passos/CapturaPassos.cs` e retomar o esquema "Cada chamada vira os eventos certos" de `envio-aos-ingestores.feature` (antes `@spec-003`) em `EnvioPassos.cs`, agora pelo gateway

### Implementation for User Story 2

- [X] T029 [P] [US2] Implementar `MedidaDaChamada` em `src/OpenFinance.Coletor.Captura/Gateway/Dominio/MedidaDaChamada.cs`
- [X] T030 [P] [US2] Implementar `ErroDoBanco` em `src/OpenFinance.Coletor.Captura/Gateway/Dominio/ErroDoBanco.cs`
- [X] T031 [US2] Implementar `MontadorDeEventos` em `src/OpenFinance.Coletor.Captura/Gateway/Dominio/MontadorDeEventos.cs`, com a fábrica `RespostaCapturada.ComCorpo` da spec 002 para o teto do corpo
- [X] T032 [US2] Implementar `RegistroDeCaptura` e `FilaDeCaptura` (`Channel` limitado, `TryWrite`) em `src/OpenFinance.Coletor.Captura/Gateway/`, e ligar a cópia ao registro no fim do laço de `CopiaDoCorpo` ([R4](research.md#r4-fila-de-registros-e-processamento))
- [X] T033 [US2] Implementar `ProcessadorDeCaptura` (`BackgroundService`) em `src/OpenFinance.Coletor.Captura/Gateway/ProcessadorDeCaptura.cs`: consentimento, catálogo, montagem e `IEnvioDeEventos.TentarEnfileirar`, com o descarte `contexto_incompleto` contado e alertado
- [X] T034 [US2] Rodar T024 a T028 até ficarem verdes

**Checkpoint**: o Coletor tem dados reais de tráfego chegando aos Validadores.

---

## Phase 5: User Story 3 - Uma falha da medição nunca muda a chamada (Priority: P1)

**Goal**: fila cheia, falha ao montar, ingestores fora e consentimento lento não afetam a resposta.

**Independent Test**: falhas provocadas durante chamadas, conferindo que as respostas não mudam.

### Tests for User Story 3 ⚠️

- [X] T035 [US3] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/Gateway/FalhaIsoladaTests.cs`:
  - com um montador que lança, o cliente recebe a resposta do proxy e a falha vira log e métrica;
  - com a fila de registros cheia, a medição vai para o descarte `fila_cheia` e a resposta não muda;
  - com os ingestores fora do ar, 100 chamadas respondem normalmente;
  - com um registro de consentimentos que trava, as chamadas respondem normalmente (a consulta é em segundo plano).

  Todos com timeout de teste de 30 s: se alguma chamada esperasse a medição, o teste travaria (US3, cenários 1 a 4; G2, G3)

### Implementation for User Story 3

- [X] T036 [US3] Isolar as falhas: `try` no fim do laço de `CopiaDoCorpo` (montagem do registro e `TryWrite`) e por registro no `ProcessadorDeCaptura`, com log `Gateway.FalhaNaMedicao` e métrica, em `src/OpenFinance.Coletor.Captura/Gateway/`
- [X] T037 [US3] Rodar T035 até ficar verde

**Checkpoint**: o gateway é seguro para ficar no caminho das chamadas.

---

## Phase 6: User Story 4 - Nenhum documento nem credencial em claro (Priority: P1)

**Goal**: tokens repassados e nunca guardados; documento e conta só como pseudônimo.

**Independent Test**: chamadas com tokens, documentos e contas conhecidos, procurando os valores em claro em todas as saídas.

### Tests for User Story 4 ⚠️

- [X] T038 [P] [US4] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Gateway/CacheDeContasTests.cs`: aprende `accountId` → `accountHash` de uma resposta 200 de `/accounts/v2/accounts` e de `/accounts/v2/accounts/{accountId}`; expira em 24 h com relógio falso; respeita o teto de entradas; sem o par, devolve vazio ([R8](research.md#r8-aprender-a-conta-pelas-respostas))
- [X] T039 [US4] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/Gateway/PrivacidadeTests.cs`:
  - chamadas com `Authorization`, `Cookie`, `client_secret` (num POST `/token`) e `client_assertion` chegam ao proxy com esses valores, e nenhum deles aparece nos eventos recebidos pelos ingestores falsos, nos logs capturados, nos traces em memória nem no buffer;
  - o CPF e o número da conta do arquivo de consentimentos também não aparecem;
  - o `accountHash` da conta `acc-1` aparece depois de a lista de contas passar pelo gateway (US4, cenários 1 a 4; SC-004, RNF08)
- [X] T040 [US4] Escrever os passos de `privacidade.feature` em `tests/OpenFinance.Coletor.Testes.Aceitacao/Passos/PrivacidadePassos.cs` e retomar o cenário do `accountHash` de `contrato-de-envio.feature` (antes `@spec-003`) em `ContratoPassos.cs`

### Implementation for User Story 4

- [X] T041 [US4] Implementar `CacheDeContas` em `src/OpenFinance.Coletor.Captura/Gateway/CacheDeContas.cs` e ligá-lo ao `ProcessadorDeCaptura`
- [X] T042 [US4] Implementar `VersoesDaChave.De(entradas)` em `src/OpenFinance.Coletor.Pseudonimo/`, que interpreta as versões e as chaves em Base64 e recusa configuração sem exatamente uma `ativa`. O `Host` só passa a seção `Coletor:Pseudonimo:Versoes`, relida pelo `IOptionsMonitor`, sem ler nem guardar a chave ele mesmo (princípio VI). Acrescentar a chave falsa `local-1` ao `appsettings.Development.json`, marcada como falsa ([R7](research.md#r7-pseudônimo))
- [X] T042a [US4] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/Gateway/TrocaDaChaveTests.cs`: com uma configuração recarregável, a troca da versão `ativa` de `local-1` para `local-2` faz os pseudônimos novos saírem com `local-2` depois da releitura, sem reiniciar (US4, cenário 5; FR-016)
- [X] T043 [US4] Garantir que o log do repasse e do processador não registra cabeçalhos, a URL com query nem o corpo, em `src/OpenFinance.Coletor.Captura/Gateway/`
- [X] T044 [US4] Rodar T038 a T040 até ficarem verdes

**Checkpoint**: a privacidade está provada por um teste que percorre todas as saídas.

---

## Phase 7: User Story 5 - O filtro do MQD sem deploy (Priority: P2)

**Goal**: o filtro vem da configuração e vale em até 30 s depois de uma mudança.

**Independent Test**: chamadas que passam e que não passam no filtro, mudando a configuração com o Coletor no ar.

### Tests for User Story 5 ⚠️

- [X] T045 [P] [US5] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Gateway/Dominio/FiltroDoMqdTests.cs` com os quatro casos do cenário 1 (GET 200 conhecido passa; POST 201, GET 404 e GET 200 fora do catálogo não passam), mais corpo vazio e a faixa de status configurada
- [X] T046 [P] [US5] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/Gateway/FiltroSemDeployTests.cs`: com o teto de 2 MB, uma resposta de 3 MB chega inteira ao cliente e `resposta.capturada` sai com `corpo_grande_demais`; mudando `Coletor:FiltroMqd` para incluir 404 numa configuração em memória recarregável, a próxima GET 404 com corpo gera `resposta.capturada`, sem reiniciar; a saúde mostra a versão do filtro

### Implementation for User Story 5

- [X] T047 [US5] Implementar `FiltroDoMqd` e `OpcoesDoFiltroMqd` em `src/OpenFinance.Coletor.Captura/Gateway/Dominio/FiltroDoMqd.cs`, ligar ao `ProcessadorDeCaptura` pela versão atual de um provedor injetado, e no `Host` ler `Coletor:FiltroMqd` pelo `IOptionsMonitor` e mostrar a versão em `/saude/pronto` ([R9](research.md#r9-filtro-do-mqd-sem-deploy))
- [X] T048 [US5] Rodar T045 e T046 até ficarem verdes

**Checkpoint**: o MQD recebe só o que valida, e o filtro muda sem release.

---

## Phase 8: Polish & Cross-Cutting Concerns

- [X] T049 [P] Em `tests/OpenFinance.Coletor.Testes.Arquitetura/FronteirasTests.cs`: `Captura` e `Pseudonimo` não dependem de ASP.NET Core nem de MongoDB; `Pseudonimo` não depende de nenhum outro projeto do Coletor
- [X] T050 [P] Implementar o comando `gateway carga` em `tools/OpenFinance.Coletor.Ferramentas/Comandos/CargaDoGateway.cs`, com `--chamadas-por-segundo`, `--duracao`, `--gateway` e `--proxy`, imprimindo o p50 e o p99 direto no proxy, pelo gateway, e a diferença ([R10](research.md#r10-atraso-e-carga))
- [X] T051 [P] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/Gateway/CargaCurtaDoGatewayTests.cs`: 15 s a 200 chamadas por segundo contra o proxy falso, todas as respostas iguais às do proxy e todos os eventos aceitos ou contados. O p99 é impresso no resultado do teste, sem asserção de tempo (regras gerais). Num segundo caso, duas instâncias do gateway atendem chamadas alternadas e as duas medem sem diferença, provando que não há estado no caminho da chamada (FR-006, RNF15)
- [X] T052 Rodar o [quickstart](quickstart.md) dos passos 1 a 5 e registrar o p99 da carga de 5 minutos (SC-001) em "Notas da implementação" no fim deste arquivo
- [X] T053 [P] Atualizar `README.md` ("Rodar local" com o gateway e o proxy falso), `docs/07-gerenciamento/sequencia-de-specs.md` (Andamento da 003) e `docs/08-operacao/README.md` (métricas do gateway e o log `Gateway.FalhaNaMedicao`)
- [X] T054 Rodar `bash tools/cobertura-no-docker.sh` e conferir: todos os testes verdes, os adiados listados, 100% no domínio e 80% no total
- [ ] T055 Varrer os termos proibidos e o nome do fornecedor em todos os arquivos alterados e na mensagem, e fazer o commit

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Fase 1):** sem dependência.
- **Foundational (Fase 2):** depende do Setup e bloqueia as histórias.
- **US1 (Fase 3):** depende da Fundação.
- **US2 (Fase 4):** depende da US1 (o registro sai do laço de cópia).
- **US3 (Fase 5)** e **US4 (Fase 6):** dependem da US2. Uma não depende da outra.
- **US5 (Fase 7):** depende da US2.
- **Polish (Fase 8):** depende das histórias que mede.

### Within Each User Story

- Os testes vêm antes e falham antes do código.
- As funções puras de `Gateway/Dominio` vêm antes do processador, que as liga.

### Parallel Opportunities

- Setup: T002 a T005.
- Fundação: T008, T009, T011, T013 e T015.
- US1: os testes T016 a T018.
- US2: os testes T024 a T026, e T029 e T030.
- US3, US4 e US5 em paralelo, depois da US2.

---

## Parallel Example: User Story 2

```text
Tarefa: "Escrever MedidaDaChamadaTests.cs (T024)"
Tarefa: "Escrever MontadorDeEventosTests.cs (T025)"
Tarefa: "Escrever ErroDoBancoTests.cs (T026)"
```

---

## Implementation Strategy

### MVP First (User Story 1 Only)

1. Setup e Fundação.
2. US1: o repasse fiel.
3. **Parar e validar:** T016 a T018; um cliente trocando o endereço do proxy pelo do gateway não percebe diferença.

### Incremental Delivery

1. US1: o gateway repassa.
2. US2: o gateway mede.
3. US3, US4 e US5: isolamento de falhas, privacidade e filtro.
4. Polish: carga, quickstart e documentação.

Quando a sessão do Simulator terminar, o compose troca o proxy falso pelo Simulator (quickstart, passo 6). Os testes continuam com o proxy falso, que permite provocar os erros.

### Contagem

| Fase | Tarefas |
|---|---|
| Setup | 7 (T001–T007) |
| Foundational | 8 (T008–T015) |
| US1 | 8 (T016–T023) |
| US2 | 11 (T024–T034) |
| US3 | 3 (T035–T037) |
| US4 | 8 (T038–T044, com T042a) |
| US5 | 4 (T045–T048) |
| Polish | 7 (T049–T055) |
| **Total** | **56** |

---

## Notas da implementação

- **Carga de 5 minutos (SC-001, T052):** `gateway carga --chamadas-por-segundo 500 --duracao 00:05:00`, num contêiner na rede do compose, contra o Coletor (imagem de Release) e o proxy falso. 150.022 chamadas, metade direto no proxy e metade pelo gateway, sem erro. Direto no proxy: p50 0,28 ms, p99 3,07 ms. Pelo gateway: p50 0,67 ms, p99 6,59 ms. **Acréscimo no p99: 3,52 ms**, dentro da meta de 10 ms. Os ingestores falsos receberam 75.011 `chamada.capturada` e 75.011 `resposta.capturada`, um par por chamada pelo gateway, sem descarte.
- **Suíte (T054):** unidade 396, integração 82, arquitetura 14 e aceitação 112, todos verdes; 8 cenários adiados aparecem como ignorados com o motivo. Cobertura: 100% de linhas e ramos no domínio, 92,5% no total.
- **Desfecho `cancelled-before-send`:** quando o sistema desiste antes do repasse, o gateway não chama o proxy e mede a chamada com esse desfecho (RN06a).
- **Troca da chave:** o registro de consentimentos em arquivo relê a fonte quando a versão ativa muda, e o cache de 5 minutos descarta o consentimento pseudonimizado com outra versão. O documento em claro nunca fica guardado.
- **Repasse fiel:** o gateway não acrescenta cabeçalho, nem o `traceparent` do trace do processo.
- **Gherkin:** no cenário RN03 de `captura-de-trafego.feature`, o `x-fapi-interaction-id` de exemplo virou um UUID, como o contrato e a especificação FAPI exigem. O cenário do atraso de 10 ms ganhou a tag `@medido-pela-carga`, contada no resumo do CI: a meta é provada pela carga acima, não por tempo de relógio no CI.
- **Simulator:** a sessão paralela deixou o Simulator atendendo `{prefixo}/{consentId}/{rota}` num branch local do repositório dele, sem push. O compose continua com o proxy falso até esse branch entrar (quickstart, passo 6).
