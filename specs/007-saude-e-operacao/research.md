# Research: Saúde e operação

**Spec**: [spec.md](spec.md) | **Plano**: [plan.md](plan.md)

## R1. De onde vêm as contagens por minuto

- **Decision:** um `MeterListener` em cada processo escuta os contadores que as specs 002 a 006 já publicam e soma, em memória, por minuto e por chave. A cada 5 s, um serviço de fundo despeja as somas no Redis, num hash por minuto (`saude:{aaaaMMddHHmm}`), com `HINCRBY` em lote e expiração de 2 h. Os contadores ouvidos:

  | Contador | Dimensões usadas | Chave no hash |
  |---|---|---|
  | `coletor.coleta.coletas` | `transmissora` (nova), `desfecho` | `coletas\|{t}` e, se o desfecho conta falha, `falhas\|{t}` |
  | `coletor.coleta.requisicoes` | `transmissora` (nova), `resultado` | `r429\|{t}`, `r423\|{t}`, `r529\|{t}` |
  | `coletor.coleta.quarentenas` | `transmissora` | `quarentenas\|{t}` |
  | `coletor.coleta.parametros_invalidos` | — | `parametros_invalidos` |
  | `coletor.coleta.base_de_transacoes` | `resultado` | `base\|{resultado}` |
  | `coletor.gateway.chamadas` | `resultado` | `gateway\|{resultado}` |
  | `coletor.gateway.descartes` | `motivo` | `gateway_descarte\|{motivo}` |
  | `coletor.envio.aceitos` | `destino` | `aceites\|{destino}` |
  | `coletor.envio.descartes` | `destino`, `motivo` | `descartes\|{destino}\|{motivo}` |
  | `coletor.agendamento.ciclos` (novo) | — | não vai ao Redis: guarda a hora do último ciclo da instância |

- **Rationale:** nenhuma mudança no caminho quente além de duas dimensões e um contador novos; a captura (biblioteca) continua sem depender do Redis nem da Infra. O `MeterListener` recebe a medida na mesma thread, então o callback só soma num `ConcurrentDictionary`. O Redis já está em todos os processos; perder 5 s de contagem numa queda é aceitável para um painel.
- **Alternatives considered:** uma interface de contagem chamada pela captura, pela coleta e pelo envio (espalha uma dependência nova por três projetos e quebra a fronteira da biblioteca); gravar cada coleta no MongoDB (volume alto para um dado efêmero); ler as métricas do coletor de OpenTelemetry (o Coletor não tem acesso ao backend de métricas da plataforma).

## R2. O sinal de vida

- **Decision:** um serviço de fundo em todos os papéis grava, a cada 30 s, um documento por instância na coleção `instancias` (`_id` = o nome da instância), com `host`, `papeis`, `iniciadaEm`, `ultimoSinalEm`, `ultimoCicloEm` e `paradaEm`. No `StopAsync`, grava `paradaEm`. Índice TTL de 24 h em `ultimoSinalEm`. A regra de ativa é do domínio: sinal até 2 min e sem `paradaEm`.
- **Rationale:** o nome da instância já tem host, processo e um GUID (spec 004), então cada subida é uma instância nova e a antiga sai pela TTL.
- **Alternatives considered:** sinal no Redis com expiração (perde a instância parada, que o painel precisa mostrar).

## R3. A trava do minuto

- **Decision:** a foto do minuto `M` é gravada por quem conseguir inserir o documento `_id = "saude:{M}"` em `travas`, com `expiraEm` = `M` + 1 h. O insert com chave repetida perde. Um índice TTL em `expiraEm` apaga só essas travas, porque as outras não têm o campo.
- **Rationale:** a trava é de uso único; não precisa de lease, renovação nem número. O TTL do índice ignora documentos sem o campo de data, então a trava da conferência (spec 004) não é afetada.
- **Alternatives considered:** a trava com lease da spec 004 (o TTL em `ate` apagaria e zeraria o número das outras travas).

## R4. A foto e a conferência dos alertas

- **Decision:** no papel `coleta`, um serviço acorda 10 s depois de cada virada de minuto (para as contagens do minuto anterior já estarem no Redis), tenta a trava do minuto anterior e, se ganhar, grava a foto e confere os alertas. A foto é um documento por minuto em `fotos_de_saude`: `em`, `transmissoras[]` (`organisationId`, `vencidos`, `maisAntigoEm`, `coletas`) e `buffer` (`tamanho`, `idadeMaisAntigoSegundos`, `descartes`). TTL de 30 dias em `em`.
- **Rationale:** um documento por minuto deixa a série de 24 h em 1.440 leituras sequenciais, com filtro por transmissora feito na leitura.
- **Alternatives considered:** um documento por minuto e transmissora (mais documentos e a mesma informação).

## R5. Abrir e resolver alertas

- **Decision:** o domínio (`CondicoesDeAlerta.Avaliar`) recebe o estado calculado e os limites e devolve os alertas que devem estar abertos (tipo, transmissora, nível, detalhe). O repositório abre os que faltam com um insert protegido por índice único parcial `{ tipo: 1, transmissora: 1 }` só para `estado: "aberto"`, e resolve os abertos que não estão mais na lista. TTL de 90 dias em `resolvidoEm`.
- **Rationale:** o índice único garante um aberto por tipo e transmissora mesmo com duas instâncias; a regra fica testável a 100% no domínio.
- **Observação:** `nenhuma_instancia_ativa` só abre se a própria instância que confere estiver sem sinal recente (por exemplo, o MongoDB voltou depois de uma queda). Quem enxerga esse caso de fora é a plataforma, que lê o semáforo pela API da spec 008, e a orquestração, por `/saude/pronto`.

## R6. O cálculo da saúde

- **Decision:** um serviço `PainelDeSaude` (projeto `Coleta`, só com interfaces) junta: as instâncias, uma agregação dos fluxos por transmissora (vencidos na fila, o mais antigo, em quarentena, bloqueados, total), o buffer (`buffer_de_envio`: quantidade e `gravadoEm` mais antigo), os nomes das transmissoras (`transmissoras`, quando houver) e as contagens dos últimos 60 minutos (60 `HGETALL` num lote). O domínio (`Semaforo`) calcula a taxa, as cores e o motivo.
- **Rationale:** o mesmo serviço serve a ferramenta agora e a API da spec 008; a agregação usa o índice `{ transmissora, proximoVencimento }` e roda em menos de 2 s com 100 mil fluxos.
- **Alternatives considered:** ler a última foto (até 1 min atrasada e sem a quarentena nem os bloqueados).

## R7. Os limites

- **Decision:** `Coletor:Saude` com `Semaforo` (`AtrasoVermelho` 60 min, `AtrasoAmarelo` 15 min, `TaxaDeErroAmarela` 0,05) e `Alertas` (`AtrasoDaColeta` 60 min, `AtrasoDeEnvio` 60 s, `QuarentenaEmMassa` 0,01, `Janela` 5 min). Amarelo maior ou igual ao vermelho impede a subida.
- **Rationale:** a seção `semaforo` gravada pela API é da spec 008; até lá, a configuração do serviço basta.

## R8. A ferramenta

- **Decision:** `saude`, `saude series --de --ate [--transmissora]` e `saude alertas [--nivel]`, com `Coletor__Mongo__Conexao` e `Coletor__Redis__Conexao` ou por opção, como os comandos `fluxos`. Sem Redis, as contagens saem zeradas, com um aviso.
