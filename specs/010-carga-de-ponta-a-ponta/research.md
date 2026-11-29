# Research: Carga de ponta a ponta com o Simulator

## R1. Repositório e lugar

- **Decision:** repositório do Coletor, em `tools/carga/`.
- **Rationale:** quem é medido é o Coletor; o Simulator é só leitura e entra pelas APIs de administração. As cargas das specs 002 e 003 já moram em `tools/`.
- **Alternatives considered:** repositório próprio de carga (mais um repositório, sem ordem para criar); dentro do Simulator (só leitura).

## R2. Como os consentimentos do mundo virtual chegam ao Coletor

- **Decision:** a preparação lê os `consentId` em `GET /admin/massa/mundo-virtual/itens`, pega o objeto de cada um em `GET /admin/proxy/consentimentos/{consentId}` e publica `consentimento.criado` no tópico `consentimentos`.
- **Rationale:** a lista `/admin/proxy/consentimentos` do Simulator só percorre a massa gravada; o mundo virtual fica fora dela. O item por `consentId` e o proxy resolvem os dois. O evento é a entrada oficial do Coletor (contrato de consentimentos), então nada no Coletor muda.
- **Alternatives considered:** gravar massa persistida do tamanho da carga (lento e pesado no Simulator); pedir ao Simulator que a lista inclua o mundo virtual (o repositório é só leitura; fica como sugestão para quem cuida dele).

## R3. Bancos de carga

- **Decision:** a preparação cria, se faltarem, "Banco Carga Norte" e "Banco Carga Sul", e ajusta em cada um, por `PATCH /admin/instituicoes/{endereco}`: latência de 20 ms típica e 10 ms de variação em todas as classes, sem cauda lenta, sem erro sorteado, sem recurso indisponível; TPM de 1 milhão por classe; capacidade de 100 mil por segundo; limite operacional ligado com os valores oficiais. O mundo virtual usa só esses dois bancos, meio a meio.
- **Rationale:** com a latência do perfil "estavel" (200 ms ± 600 ms), o p99 varia mais que os 10 ms medidos. TPM e capacidade padrão (2.500 por minuto e 300 por segundo) cortariam o tráfego dos produtos com 429 e 529 antes de medir o gateway. Os bancos que já existem ficam como estão.
- **Alternatives considered:** usar os bancos que existem (mudaria o que outras pessoas usam); desligar o limite operacional (a meta de cota perderia sentido).

## R4. Medir o TPM da coleta

- **Decision:** o ingestor falso conta os eventos aceitos por `source`, `serverOrgId`, `endpoint` e minuto cheio do `timestamp` da chamada, em `GET /_falso/contagem`. O relatório pega o maior minuto de cada transmissora × endpoint na origem `coleta` e compara com 90% do TPM oficial do catálogo do Coletor; na alta, a faixa de QCA até 1 milhão (2.500), porque a carga tem menos de 1 milhão de consentimentos ativos.
- **Rationale:** com o TPM do Simulator alto, uma 429 nunca aparece, e a meta precisa olhar o que o Coletor mandou. O Coletor conta só o próprio consumo no TPM ([ADR-007](../../docs/05-adr/ADR-007-tpm-e-cota.md)), então o teto dele é a medida certa.
- **Alternatives considered:** contar as 429 da saúde (só valem com o TPM do Simulator baixo, e aí o tráfego dos produtos também apanha); ler o Redis do contador (mede a ficha pedida, não a chamada feita).

## R5. Os dois caminhos

- **Decision:** dois cenários k6 de ritmo constante (`constant-arrival-rate`), ao mesmo tempo, com a mesma taxa: `direto` no proxy do Simulator e `gateway` pelo gateway. As listas se alternam na ordem do mundo: índices pares no gateway, ímpares no direto. As rotas sorteadas são as mesmas nos dois: a lista de contas e a lista de recursos.
- **Rationale:** mesma máquina, mesmo instante, mesmo banco: a diferença dos p99 é o gateway. Consentimentos separados porque o consumo de cota do caminho direto não passa pelo gateway e o Coletor não o veria.
- **Alternatives considered:** a ferramenta `gateway carga` da spec 003 (um consentimento só, sem mundo grande, e em .NET local, que o Controle de Aplicativo bloqueia nesta máquina).

## R6. Onde rodam a ferramenta e o k6

- **Decision:** os dois em contêiner, na rede do compose: a ferramenta por um `Dockerfile` novo e o k6 pela imagem `grafana/k6:1.0.0`, como serviços de perfil `carga` no compose de carga, chamados com `docker compose run --rm`.
- **Rationale:** sem instalar nada e sem executável montado na máquina; os endereços internos (`coletor:8080`, `simulator:8080`) evitam medir a rede do Docker Desktop.
- **Alternatives considered:** k6 instalado na máquina (mais um passo e mede o encaminhamento de portas do Windows).

## R7. Portas do ambiente de carga

- **Decision:** o compose de carga sobe com o nome de projeto `open-finance-coletor-carga` e portas na faixa 28xxx (Coletor em 28180, Simulator em 28080 e 28081, Redpanda em 28192, ingestores em 28190 e 28191).
- **Rationale:** o ambiente do back-office ocupa 8180, 8081 e 18080; a carga não pode derrubá-lo.

## R8. Perda visível

- **Decision:** a meta compara as chamadas `gateway` do k6 com a diferença, entre o depois e o antes, de `captura.chamadasPorResultado` mais `captura.descartesPorMotivo` da saúde. Passa com pelo menos 99%, porque a saúde agrega por janela e a última fração de segundo pode ficar fora.
- **Rationale:** a saúde é da última hora; a carga dura minutos, e a leitura de antes desconta o que veio antes.

## R9. Volume-alvo

- **Decision:** ritmo configurável, padrão 150 por segundo em cada caminho, 5 minutos; a vazão passa com 95% do pedido.
- **Rationale:** a RNF02 não tem número de produção, e 20 mil por segundo não cabe numa máquina com o ambiente inteiro. O padrão começou em 500 e caiu para 150 depois da medida (R10). O relatório deixa claro o que mediu.

## R10. O que as rodadas mostraram (2026-11-29)

- **500 por segundo em cada caminho, pool padrão do Simulator:** 59% de respostas 500 nos dois caminhos, por fila de conexões do MongoDB cheia no Simulator. Daí o `maxPoolSize=1000` no compose de carga.
- **500 por segundo, pool maior:** nenhum erro, mas o Simulator atendeu umas 370 chamadas por segundo no total, com p50 de 2,1 s; 63% das chamadas nem saíram do k6. A vazão e o p99 não passaram, nos dois caminhos igualmente: o teto é o do Simulator.
- **150 por segundo em cada caminho, 3 minutos:** todas as metas passaram. p99 direto 210,3 ms, pelo gateway 215,6 ms: 5,3 ms acrescentados. Nenhum erro, nenhuma 423, a coleta no teto exato de 90% do TPM da lista de contas (900 por minuto), envio sem fila e 100% das chamadas capturadas.
- **Também apareceu:** o proxy do Simulator exige o `x-fapi-interaction-id`, como a spec oficial; sem ele, responde 400. O k6 manda um por chamada.
- **Para subir o teto local:** o gargalo é o Simulator (repositório só leitura). Fica como sugestão para quem cuida dele: medir a rota do proxy com o mundo virtual e o pool do MongoDB.
