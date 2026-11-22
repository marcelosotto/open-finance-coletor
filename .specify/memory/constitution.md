# Constituição do Coletor Open Finance

> **Não ratificada.** Rascunho a partir do [insumo da constituição](../../docs/07-gerenciamento/insumo-da-constituicao.md). Será gerada por `/speckit-constitution` depois da revisão das premissas e das perguntas em aberto.

## Princípios Fundamentais

### I. A documentação em docs/ é a fonte da verdade
- Toda especificação, plano e tarefa MUST partir de `docs/` e citar os IDs de origem: RN, UC, RF, RNF, ADR e PR.
- O código MUST NOT criar regra. Comportamento novo entra primeiro em `docs/`.

### II. Regra oficial por padrão
- Nomes, códigos, status, limites, prazos e validações MUST vir da documentação pública e vigente do Open Finance Brasil e do Banco Central, com a fonte citada em `docs/00-visao-geral/referencias.md`.
- Desvio da regra oficial MUST ter ADR com o motivo.

### III. Registra; não julga
- O Coletor MUST NOT validar a qualidade nem calcular métricas regulatórias. Ele registra e entrega.

### IV. Nunca no caminho crítico
- A captura MUST NOT bloquear, atrasar além da meta nem derrubar a chamada observada.
- Toda perda MUST ser contada e alertada.

### V. Contrato de saída como única interface
- Consumidores MUST conhecer só o contrato de saída, que é versionado com SemVer.

### VI. Privacidade por desenho
- Documento de cliente e credenciais MUST NOT sair do Coletor em claro.

### VII. Testes primeiro (INEGOCIÁVEL)
- Cenários Gherkin aprovados MUST existir antes da implementação e rodar no CI.
- Cobertura MUST ser de 100% no domínio e de 80% no total.

### VIII. Simplicidade
- Nenhuma dependência nova sem necessidade demonstrada. Trocar a stack exige ADR.

### IX. Anonimato
- Nenhum nome real de instituição em documentação, exemplos, dados de teste, código ou commits. Usar "a instituição", "Instituição A" ou nomes fictícios.

**Version**: 0.1.0 (rascunho) | **Ratified**: — | **Last Amended**: 2026-11-22
