# Insumo da constituição

Texto de partida para `/speckit-constitution`. A constituição em `.specify/memory/constitution.md` só será ratificada depois da revisão das [premissas](../00-visao-geral/premissas.md) e das [perguntas](perguntas.md).

Princípios propostos:
1. **A documentação em `docs/` é a fonte da verdade.** Toda spec cita os IDs de origem (RN, UC, RF, RNF, ADR e PR).
2. **Regra oficial por padrão.** O desvio só existe com ADR ([PR01](../00-visao-geral/premissas.md#pr01), [PR03](../00-visao-geral/premissas.md#pr03)).
3. **Mede e envia; não julga.** Sem validação de qualidade e sem cálculo de métrica regulatória ([PR02](../00-visao-geral/premissas.md#pr02)).
4. **Nunca no caminho crítico** da chamada observada: a biblioteca só copia e enfileira ([PR04](../00-visao-geral/premissas.md#pr04)).
5. **O contrato de envio é a única interface,** versionada ([PR05](../00-visao-geral/premissas.md#pr05)).
6. **Privacidade por desenho:** pseudônimo calculado só na biblioteca, corpo só ao Validador MQD, nenhuma credencial e perda sempre visível ([PR06](../00-visao-geral/premissas.md#pr06)).
7. **Testes primeiro,** com Gherkin no CI e cobertura de 100% no domínio e de 80% no total.
8. **Tudo roda local** com `docker compose` e Testcontainers.
9. **Simplicidade:** nenhuma dependência nova sem necessidade, e trocar a stack exige ADR.
10. **Anonimato:** nenhum nome real de instituição em documentação, exemplos, dados de teste, código ou commits; usar "a instituição" ou nomes fictícios.
