# Constituição do Coletor Open Finance

> **Não ratificada.** Rascunho a partir do [insumo da constituição](../../docs/07-gerenciamento/insumo-da-constituicao.md). Será gerada por `/speckit-constitution` depois da aprovação das premissas pelo staff de engenharia.

## Princípios Fundamentais

### I. A documentação em docs/ é a fonte da verdade
- Toda especificação, plano e tarefa MUST partir de `docs/` e citar os IDs de origem: RN, UC, RF, RNF, ADR e PR.
- O código MUST NOT criar regra. Comportamento novo entra primeiro em `docs/`.

### II. Regra oficial por padrão
- Nomes, códigos, status, limites, prazos e validações MUST vir da documentação pública e vigente do Open Finance Brasil e do Banco Central, com a fonte citada em `docs/00-visao-geral/referencias.md`.
- Desvio da regra oficial MUST ter ADR com o motivo.

### III. Mede e envia; não julga
- O Coletor MUST NOT validar a qualidade nem calcular métricas regulatórias. Ele mede e envia aos ingestores dos Validadores.

### IV. Nunca no caminho crítico
- A captura MUST NOT bloquear, atrasar além da meta nem derrubar a chamada observada. No caminho da chamada, a biblioteca só copia e enfileira.
- Toda perda MUST ser contada e alertada.

### V. Contrato de envio como única interface
- O Validador MQD e o Validador PCM MUST conhecer só o contrato de envio, que é versionado com SemVer.

### VI. Privacidade por desenho
- Documento de cliente e credenciais MUST NOT sair da biblioteca em claro. Só a biblioteca lê a chave do HMAC.
- O corpo MUST ir só ao Validador MQD, pelo filtro configurado.

### VII. Testes primeiro (INEGOCIÁVEL)
- Cenários Gherkin aprovados MUST existir antes da implementação e rodar no CI.
- Cobertura MUST ser de 100% no domínio e de 80% no total.

### VIII. Tudo roda local
- O ambiente inteiro MUST subir com `docker compose`, e os testes de integração MUST usar Testcontainers.

### IX. Simplicidade
- Nenhuma dependência nova sem necessidade demonstrada. Trocar a stack exige ADR.

### X. Anonimato
- Nenhum nome real de instituição em documentação, exemplos, dados de teste, código ou commits. Usar "a instituição", "Instituição A" ou nomes fictícios.

**Version**: 0.1.0 (rascunho) | **Ratified**: — | **Last Amended**: 2026-11-22
