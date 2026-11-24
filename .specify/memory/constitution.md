# Constituição do Coletor Open Finance

## Princípios Fundamentais

### I. A documentação em docs/ é a fonte da verdade
- Toda especificação, plano e tarefa MUST partir de `docs/` e citar os IDs de origem: RN, UC, RF,
  RNF, ADR e PR.
- O código MUST NOT criar regra. Comportamento novo entra primeiro em `docs/`.

### II. Regra oficial por padrão
- Nomes, códigos, status, limites, prazos e validações MUST vir da documentação pública e vigente
  do Open Finance Brasil e do Banco Central, com a fonte citada em
  `docs/00-visao-geral/referencias.md`.
- Desvio da regra oficial MUST ter ADR com o motivo. Quando a POC diverge da regra oficial, vale a
  oficial ([confronto com a POC](../../docs/01-requisitos/confronto-com-a-poc.md)).

### III. Mede e envia; não julga
- O Coletor MUST NOT validar a qualidade nem calcular métricas regulatórias. Ele mede e envia aos
  ingestores dos Validadores.

### IV. No caminho da chamada, com meta e sem perder chamada pela medição
- O Coletor é o gateway de medição na frente do proxy do fornecedor
  ([ADR-010](../../docs/05-adr/ADR-010-gateway-de-medicao.md)). No caminho da chamada, ele MUST só
  repassar, copiar e enfileirar; identificação, pseudônimo, filtro e envio rodam em segundo plano.
- O gateway MUST acrescentar no máximo 10 ms no p99 da chamada, rodar em várias instâncias e ser
  atualizado sem parada.
- Uma falha da medição MUST NOT mudar nem derrubar a chamada repassada: só a medição se perde.
- Toda perda MUST ser contada e alertada.

### V. Contrato de envio como única interface
- O Validador MQD e o Validador PCM MUST conhecer só o contrato de envio, versionado com SemVer.
- Todo consumidor MUST aceitar e ignorar campos opcionais desconhecidos.

### VI. Privacidade por desenho
- Documento de cliente e número de conta MUST NOT sair do Coletor em claro; saem só como
  pseudônimo HMAC com versão da chave.
- Só o componente de pseudônimo ([ADR-009](../../docs/05-adr/ADR-009-componente-de-pseudonimo.md))
  lê a chave do HMAC.
- Os tokens repassados pelo gateway MUST NOT ser guardados nem logados.
- Credenciais (tokens, certificados, refresh token) MUST NOT ser enviadas nem guardadas pelo Coletor.
- O corpo MUST ir só ao Validador MQD, pelo filtro configurado.

### VII. Testes primeiro (INEGOCIÁVEL)
- Cenários Gherkin aprovados MUST existir antes da implementação e rodar no CI.
- Cobertura MUST ser de 100% no domínio e de 80% no total.
- Os testes da POC que cobrem comportamento aproveitado são ponto de partida dos cenários.

### VIII. Tudo roda local
- O ambiente inteiro MUST subir com `docker compose`, e os testes de integração MUST usar
  Testcontainers. Nenhum teste é pulado em silêncio por falta de infraestrutura.

### IX. Simplicidade
- Nenhuma dependência nova sem necessidade demonstrada. Trocar a stack exige ADR.

### X. Anonimato
- Nenhum nome real de instituição em documentação, exemplos, dados de teste, código ou commits.
  Usar "a instituição", "Instituição A" ou nomes fictícios.

## Restrições de tecnologia

- .NET 10. Kafka (Redpanda ou Kafka KRaft no local), ClickHouse (gerenciado BYOC em produção,
  contêiner no local), MongoDB para estado e buffer durável, Redis para ritmo de chamadas e cota
  ([ADR-002](../../docs/05-adr/ADR-002-stack-e-execucao-local.md)).
- Envio por HTTP com JSON gzip em lotes a um ingestor por Validador
  ([ADR-001](../../docs/05-adr/ADR-001-um-ingestor-por-modulo.md)).
- Limite de tráfego por transmissora × endpoint, num balde de fichas atômico no Redis
  ([ADR-007](../../docs/05-adr/ADR-007-tpm-e-cota.md)).

## Fluxo de desenvolvimento

- Cada spec segue a [sequência de specs](../../docs/07-gerenciamento/sequencia-de-specs.md):
  specify, clarify, plan, tasks, analyze e implement.
- Todo plano MUST passar pelo Constitution Check antes das tarefas.
- Antes de todo commit, MUST ser conferido o princípio X em todos os arquivos alterados e na
  mensagem.

## Governança

- Esta constituição prevalece sobre qualquer outra prática do repositório.
- Emendas MUST ser registradas aqui com versão SemVer: MAJOR para remover ou redefinir princípio,
  MINOR para princípio ou seção nova, PATCH para redação.
- O staff de engenharia aprova o técnico e as ADRs; conformidade e jurídico aprovam o regulatório e
  o tratamento de dado pessoal.

**Version**: 2.0.0 | **Ratified**: 2026-11-24 | **Last Amended**: 2026-11-24

**Emendas**
- 2.0.0 (2026-11-24): o princípio IV foi redefinido. O Coletor deixa de ser uma biblioteca fora do
  caminho da chamada e passa a ser o gateway de medição na frente do proxy do fornecedor, com meta
  de 10 ms no p99 ([ADR-010](../../docs/05-adr/ADR-010-gateway-de-medicao.md)). O princípio VI
  passou a dizer que só o componente de pseudônimo lê a chave e que os tokens repassados não são
  guardados.
