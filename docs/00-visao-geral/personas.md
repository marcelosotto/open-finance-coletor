# Personas

Usadas em: [cenários Gherkin](../01-requisitos/gherkin/) · [casos de uso](../01-requisitos/casos-de-uso/README.md)

Servem para simular os casos de uso e escrever os cenários. Todos os nomes são fictícios.

## Quem opera e integra o Coletor

### Helena — engenheira de plataforma
Mantém o Coletor e responde por capacidade e incidentes. Quer saber, em um minuto, se a fila está andando e qual transmissora está atrasando.

### Otávio — operador Open Finance
Acompanha a saúde da coleta. Reativa recursos em quarentena depois de entender a causa, sempre com o motivo registrado.

### Lúcia — analista de conformidade e privacidade
Representa conformidade e jurídico. Aprova o que sai da biblioteca, a base de transações e a retenção. Quer a garantia de que nenhum documento de cliente sai em claro.

### Igor — desenvolvedor de um sistema que chama ou expõe APIs Open Finance
Instala a biblioteca de captura no seu serviço, como handler ou como middleware. Quer que a captura não mude a latência da chamada.

## Quem recebe o envio

### Time do Validador MQD
Recebe, no seu ingestor, o corpo das respostas `GET` 2XX e o resumo das paginações, para validar contra as regras do MQD oficial.

### Time do Validador PCM
Recebe, no seu ingestor, uma medição por chamada, nas duas pontas e sem corpo, para conferir as métricas e comparar com o que o fornecedor de Open Finance reporta à PCM oficial.

### Rafael — engenheiro do time de Open Finance
Analisa a base de transações da coleta ativa, com acesso restrito.

## Instituições usadas nos cenários
A instituição dona da plataforma é a **Instituição A**. Nos testes, as transmissoras são os bancos de perfil do Simulator, todos fictícios.

| Instituição | Papel nos cenários | Como se comporta |
|---|---|---|
| Instituição A | Dona da plataforma: receptora nas coletas e transmissora para as outras | — |
| Banco Estável | Transmissora | Dentro de todos os limites oficiais |
| Banco Lento | Transmissora | p95 acima do SLA oficial |
| Banco Instável | Transmissora | Muitos 5xx e janelas curtas fora do ar |
| Banco Timeout | Transmissora | Parte das chamadas passa dos 15 segundos |
| Banco Restritivo | Transmissora | Limites apertados e chave de paginação curta |
| Banco Alfa | Receptora que chama a Instituição A | Usado nos cenários de captura como transmissora |

## Clientes simulados
São só massa de dados do Simulator.

### Mariana Alves — pessoa física
Tem uma conta, um cartão e um empréstimo no Banco Estável, com um consentimento vigente com a Instituição A.

### Indústria Aurora Ltda — pessoa jurídica
Tem conta e cartão no Banco Lento. Usada nos cenários de volume alto e de paginação longa.
