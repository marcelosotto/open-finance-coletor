# API de operação

> **Rascunho, versão 0.1.0.** É a API de consulta e configuração do Coletor. O contrato está em [OpenAPI 3.1](../../openapi/coletor-operacao.yaml), com Swagger UI em `/swagger`.

Relacionados: [regras de negócio](regras-de-negocio.md#api-de-operação) · [contrato de envio](contrato-de-envio.md) · [modelo de dados](../04-dados/modelo-de-dados.md) · [operação](../08-operacao/README.md) · [ADR-009](../05-adr/ADR-009-componente-de-pseudonimo.md)

**Quem chama:**
- o **BFF do back-office**, que fica na frente das APIs de cada módulo e serve as telas no portal interno da instituição. Ele tem três perfis: `atendimento`, `configuracao` e `engenharia`;
- as ferramentas do próprio Coletor: a biblioteca de captura, que lê o filtro do MQD e envia a contagem de cota dos produtos ([RN74a](regras-de-negocio.md#rn74a), [ADR-007](../05-adr/ADR-007-tpm-e-cota.md)).

Nenhuma tela chama esta API direto. O perfil chega em `X-Perfil` só para registro: quem decide o que cada perfil vê é o BFF.

**Origem do pedido:** a lista "APIs necessárias dos módulos" do repositório do back-office, no commit `a18e389`, com os pedidos T-01 a T-11 (para todos os módulos) e C-01 a C-10 (para o Coletor). As rotas de lá eram proposta, e o Coletor decidiu o caminho final abaixo.

## <a id="regras-comuns"></a>Regras comuns
| Regra | Como fica no Coletor | Pedido |
|---|---|---|
| Contrato | OpenAPI 3.1 em `openapi/coletor-operacao.yaml`, versionado com o código. Swagger UI em `/swagger`, atrás da mesma autenticação | T-01 |
| Autenticação | Só o BFF e as ferramentas do Coletor. mTLS interno ou token de serviço, conforme o time de infra ([Q15](../07-gerenciamento/perguntas.md#q15)). No ambiente local, um token de teste fixo | T-02 |
| Cabeçalhos | `X-Correlation-Id` em todo pedido (o Coletor gera um se faltar e devolve na resposta). `X-Usuario` e `X-Perfil` em todo pedido. Nas escritas, também `X-Motivo` (obrigatório), `X-Aprovador` e `X-Proposta-Id`. Os valores vão para a auditoria e o histórico, com o antes e o depois ([RN86](regras-de-negocio.md#rn86)) | T-03 |
| Concorrência | Todo item de configuração e toda transmissora saem com `ETag`. Toda escrita nesses itens exige `If-Match`: 412 se a versão mudou, 428 sem o cabeçalho ([RN87](regras-de-negocio.md#rn87)) | T-04 |
| Erros | `application/problem+json` (RFC 9457), com `errors[]` por campo no 422 | T-05 |
| Paginação | Por cursor: `limite` (padrão 100, até 500) e `cursor` opaco. Resposta `{ "itens": [], "proximoCursor": "..." }` | T-06 |
| Tempo | UTC, ISO 8601 com milissegundos. Período `de` (incluso) e `ate` (excluso) | T-07 |
| Privacidade | `documentHash` e `accountHash` só no corpo de um `POST` de consulta, nunca na URL. O Coletor não grava em log o corpo dessas consultas. Nenhuma resposta traz documento ou conta em claro ([RN88](regras-de-negocio.md#rn88)) | T-08 |
| Desempenho | A consulta de consentimentos responde em até 1 s no p95 ([RNF14](requisitos.md#rnf14)). Consentimento não é série no tempo, então a janela de 90 dias não se aplica a ela | T-09 |
| Saúde do processo | `GET /saude/vivo` e `GET /saude/pronto`, fora do prefixo `/api/v1` e sem autenticação, para a orquestração | T-10 |
| Nomes | Nome oficial onde existe: `consentId`, `status`, `permissions`, `rejection`, `resourceId`, `type`, `organisationId`, `documentHash`, `accountHash`, `hmacKeyVersion`. Os campos próprios desta API ficam em português, como o BFF pediu (`familia`, `dataCoberta`, `estado`) | T-11 |

## Rotas
Prefixo `/api/v1`. "Perfil" é o perfil que o BFF usa para chamar a rota; o Coletor só registra.

| Método e rota | O que faz | Perfil no BFF | Pedido |
|---|---|---|---|
| `POST /consentimentos/consultas` | Consentimentos, recursos e fluxos de um cliente, por `documentHashes[]`, `accountHashes[]` ou `consentId`. Um critério por vez | atendimento, engenharia | C-04 |
| `GET /saude` | Semáforo e motivo, tabela por transmissora, captura, envio, buffer, base de transações e instâncias ([RN80](regras-de-negocio.md#rn80) a [RN82](regras-de-negocio.md#rn82)) | configuracao, engenharia | C-05 |
| `GET /saude/series?transmissora=&de=&ate=` | Fotos por minuto para os gráficos de 24 h ([RN83](regras-de-negocio.md#rn83)). Janela de até 24 h por pedido | configuracao, engenharia | C-05 |
| `GET /fluxos?estado=&transmissora=&familia=&cursor=` | Fluxos `em_quarentena` ou `bloqueado` | engenharia | C-06 |
| `POST /fluxos/reativacoes` | Reativa até 500 fluxos, com `motivo`. Resposta por fluxo ([RN55](regras-de-negocio.md#rn55)) | engenharia | C-06 |
| `GET /auditoria?fluxoId=&cursor=` | Auditoria de um fluxo ([RN84](regras-de-negocio.md#rn84)) | engenharia | C-06 |
| `GET /configuracao/{secao}` e `PUT /configuracao/{secao}` | Seções `cota`, `filtro-mqd`, `familias`, `semaforo`, `coleta` e `destinos-de-alerta` | configuracao, engenharia | C-07, C-09 |
| `GET /configuracao/historico?secao=&cursor=` | Histórico das mudanças, com antes e depois | configuracao, engenharia | C-07 |
| `GET /transmissoras` e `GET /transmissoras/{organisationId}` | Instituições chamadas pela coleta ativa | configuracao, engenharia | C-08 |
| `POST /transmissoras` e `PATCH /transmissoras/{organisationId}` | Cria ou muda `nome`, `urlBase`, `qca`, `referenciaDoCertificado` e `ativa` | configuracao | C-08 |
| `GET /alertas?estado=&nivel=&cursor=` | Alertas do Coletor, nos três níveis da plataforma ([RN89](regras-de-negocio.md#rn89)) | configuracao, engenharia | C-10 |
| `GET /biblioteca/configuracao` | Filtro do MQD em vigor, lido pela biblioteca com `If-None-Match` ([RN74a](regras-de-negocio.md#rn74a)) | só a biblioteca | Decisão do Coletor |
| `POST /biblioteca/uso-dos-produtos` | Contagem de 2XX por minuto dos produtos ([ADR-007](../05-adr/ADR-007-tpm-e-cota.md)) | só a biblioteca | Já previsto no ADR-007 |

### <a id="consulta-de-consentimentos"></a>Consulta de consentimentos (C-04)
Pedido:
- `documentHashes[]`, com `hash` e `hmacKeyVersion` em cada item, até 10 (uma por versão válida da chave);
- ou `accountHashes[]`, no mesmo formato;
- ou `consentId`;
- mais `limite` e `cursor`.

Mais de um critério, ou nenhum, responde 422.

Resposta, por consentimento:
- `consentId`, `transmissora` (`organisationId` e `nome`), `status`, `permissions` e `atualizadoEm`;
- `rejection`, como na API de Consentimentos oficial: `rejectedBy` (`USER`, `ASPSP` ou `TPP`) e `reason.code` ([F12](../00-visao-geral/referencias.md#f12));
- `recursos[]`: `resourceId`, `type` e `status` (`AVAILABLE`, `UNAVAILABLE`, `TEMPORARILY_UNAVAILABLE`, `PENDING_AUTHORISATION`);
- `fluxos[]`: `fluxoId`, `familia`, `fluxo`, `estado` (`ativo`, `bloqueado`, `em_quarentena`), `dataCoberta`, `ultimaColetaEm`, `ultimoDesfecho`, `ultimoCodigoDeErro`, `falhasSeguidas`, `proximoVencimento` e `atrasoMinutos`.

O Coletor conhece só os consentimentos da coleta ativa, que vêm do sistema de consentimentos ([RN18](regras-de-negocio.md#rn18)).

### Configuração (C-07 e C-09)
| Seção | Conteúdo | Validação (422) |
|---|---|---|
| `cota` | `tetoDaColetaPct` (padrão 20) e `paradaPeloTotalPct` (padrão 70) ([RN34](regras-de-negocio.md#rn34)) | De 0 a 100, e o teto da coleta não pode passar da parada pelo total |
| `filtro-mqd` | Métodos, faixa de status, corpo não vazio e endpoint do catálogo ([RN74](regras-de-negocio.md#rn74)) | O filtro nunca deixa passar corpo ao Validador PCM |
| `familias` | Famílias da coleta ativa ligadas ([RN12](regras-de-negocio.md#rn12)) | Só famílias do catálogo |
| `semaforo` | Limites de vermelho e amarelo ([RN82](regras-de-negocio.md#rn82)) | Amarelo abaixo do vermelho |
| `coleta` | Lease, teto por claim, fração do TPM, timeout, backoff, falhas até a quarentena ([RN20](regras-de-negocio.md#rn20), [RN22](regras-de-negocio.md#rn22), [RN32](regras-de-negocio.md#rn32), [RN39](regras-de-negocio.md#rn39), [RN50](regras-de-negocio.md#rn50), [RN51](regras-de-negocio.md#rn51)) | Fração do TPM até 1; timeout até 15 s |
| `destinos-de-alerta` | Por nível (`vermelho`, `amarelo`, `informativo`), só referências a canais, nunca endereço ou credencial ([RN89](regras-de-negocio.md#rn89)) | Referência conhecida |

A mudança vale em até 30 s, sem reiniciar ([RNF12](requisitos.md#rnf12)).

### Transmissoras (C-08)
- Campos: `organisationId`, `nome`, `urlBase`, `qca`, `referenciaDoCertificado` e `ativa`.
- `referenciaDoCertificado` é o nome do segredo no cofre. A API confere que ele existe, sem ler o certificado. Referência inexistente responde 422; cofre fora do ar responde 503.
- Não há `DELETE`: uma transmissora sai da coleta com `ativa = false`, e os fluxos dela param de entrar no claim. O histórico fica.

### Alertas (C-09 e C-10)
| Severidade no Coletor | Nível na plataforma |
|---|---|
| Crítica | `vermelho` |
| Alta | `amarelo` |
| Média | `informativo` |

Cada alerta tem `alertaId`, `tipo`, `nivel`, `estado` (`aberto` ou `resolvido`), `abertoEm`, `resolvidoEm`, `transmissora` quando houver, e um `detalhe` sem dado de cliente. A lista de alertas está no [guia de operação](../08-operacao/README.md#alertas).

## <a id="decisoes"></a>O que o Coletor aceitou, alterou ou recusou
| Pedido | Situação | O que mudou em relação ao pedido |
|---|---|---|
| T-01 a T-03, T-05 a T-08, T-10 | ✅ Aceito | `X-Correlation-Id` gerado pelo Coletor quando falta. `X-Motivo` obrigatório em toda escrita |
| T-04 | ✏️ Alterado | `If-Match` vale para configuração e transmissoras. A reativação de fluxos não usa `If-Match`: ela só age sobre fluxos que ainda estão em quarentena ou bloqueados, e responde por fluxo |
| T-09 | ✏️ Alterado | p95 de 1 s na consulta de consentimentos. A janela de 90 dias não se aplica |
| T-11 | ✅ Aceito | Campos próprios em português, como o BFF pediu. O contrato de envio continua com campos próprios em inglês |
| C-01 | ✅ Aceito | `accountHash` no contrato de envio 0.5.0, só para a família Contas ([RN76](regras-de-negocio.md#rn76)) |
| C-02 | ✅ Aceito, pendente do time de segurança | Pacote `OpenFinance.Coletor.Pseudonimo` ([ADR-009](../05-adr/ADR-009-componente-de-pseudonimo.md), [Q16](../07-gerenciamento/perguntas.md#q16)) |
| C-03 | ✏️ Alterado | A rejeição fica como `rejection.rejectedBy` e `rejection.reason.code`, a estrutura oficial da API de Consentimentos, no lugar de `rejectedBy` e `rejectionReason` soltos |
| C-04 | ✏️ Alterado | `rejection` no formato oficial; `fluxoId` em cada fluxo, para a reativação |
| C-05, C-06 | ✅ Aceito | Rotas como pedidas. Série limitada a 24 h por pedido |
| C-07 | ✅ Aceito | A biblioteca recebe o filtro novo lendo `GET /biblioteca/configuracao` a cada 30 s ([RN74a](regras-de-negocio.md#rn74a)) |
| C-08 | ✏️ Alterado | Sem `DELETE`: `ativa = false` |
| C-09 | ✅ Aceito | `destinos-de-alerta` é uma seção de `/configuracao/{secao}` |
| C-10 | ✅ Aceito | |

Nada foi recusado.
