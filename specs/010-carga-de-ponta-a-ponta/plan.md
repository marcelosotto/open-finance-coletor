# Implementation Plan: Carga de ponta a ponta com o Simulator

**Branch**: `010-carga-de-ponta-a-ponta` | **Date**: 2026-11-28 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/010-carga-de-ponta-a-ponta/spec.md`

## Summary

Um roteiro de carga que roda na máquina, fora do CI, com o Coletor de verdade e o Simulator de verdade. Um arquivo de compose a mais (`tools/carga/docker-compose.carga.yml`) aponta o gateway para o proxy do Simulator, limita o que o ingestor falso guarda e acrescenta dois serviços de uso único: a ferramenta do Coletor num contêiner e o k6. A ferramenta ganha três comandos: `carga preparar` cria os bancos de carga no Simulator, define o mundo virtual com semente, lê os consentimentos, publica metade no tópico `consentimentos` e grava as duas listas; `carga saude` grava a saúde do Coletor; `carga relatorio` junta o resumo do k6, a saúde antes e depois e a contagem por minuto do ingestor falso, avalia as metas e escreve o relatório em Markdown. O ingestor falso ganha a contagem por origem, transmissora, endpoint e minuto. `tools/carga/rodar.sh` faz tudo em sequência. O código do serviço não muda.

## Technical Context

**Language/Version**: C# 14 em .NET 10 (ferramenta e ingestor falso); JavaScript do k6 (script de carga); Bash (roteiro)

**Primary Dependencies**: as que a ferramenta já usa (Confluent.Kafka, o catálogo do Coletor); k6 na imagem oficial `grafana/k6:1.0.0`; nenhum pacote novo

**Storage**: nenhum novo; arquivos em `tools/carga/saida/` (fora do Git)

**Testing**: xunit v3 na unidade, com `HttpMessageHandler` falso para o Simulator e a API de operação; teste do ingestor falso pela `WebApplicationFactory` que ele já usa

**Target Platform**: a máquina de desenvolvimento com Docker; tudo em contêiner, porque o Controle de Aplicativo bloqueia executáveis montados na máquina

**Project Type**: ferramenta de engenharia ao lado de um serviço web

**Performance Goals**: medir, não otimizar; padrão de 150 chamadas por segundo em cada caminho por 5 minutos, abaixo do teto do Simulator nesta máquina

**Constraints**: nenhum dado real (mundo virtual, bancos e chaves fictícios); o CI e os portões não mudam; o Simulator só pelas APIs de administração; as portas do ambiente de carga são próprias, para não brigar com o ambiente do back-office

**Scale/Scope**: 1 milhão de clientes virtuais, 20 mil consentimentos lidos, 3 comandos novos, 1 rota nova no ingestor falso, 1 script k6

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Princípio (constituição 2.0.0) | Como o plano cumpre | Situação |
|---|---|---|
| I. `docs/` é a fonte da verdade | A estratégia de testes já previa a carga com k6 contra o Simulator; ela passa a apontar para o roteiro desta spec | ✅ |
| II. Regra oficial por padrão | As metas vêm das RNF01, RNF03, RNF05 e das regras oficiais de TPM e cota (RN30 a RN32, RN37) | ✅ |
| III. Mede e envia; não julga | O relatório julga a carga, não um participante; nada vai para os Validadores | ✅ |
| IV. No caminho da chamada, com meta | A carga mede a meta de 10 ms do gateway contra o Simulator de verdade | ✅ |
| V. Contrato como única interface | Os consentimentos entram pelo evento do contrato; a saúde sai da API de operação; o Simulator só pelas APIs de administração | ✅ |
| VI. Privacidade por desenho | A contagem do ingestor não guarda pseudônimo; as listas da carga só têm `consentId` e banco; o mundo é virtual | ✅ |
| VII. Testes primeiro | Testes de unidade da preparação, das metas e da contagem antes do código | ✅ |
| VIII. Tudo roda local | Tudo em contêiner, com um comando | ✅ |
| IX. Simplicidade | Nenhum serviço novo de verdade: dois contêineres de uso único e um arquivo de compose a mais | ✅ |
| X. Anonimato | "Banco Carga Norte" e "Banco Carga Sul", fictícios; varredura antes do commit | ✅ |

**Reavaliação depois da Fase 1:** o desenho não mudou nenhuma linha. O portão passa.

## Project Structure

### Documentation (this feature)

```text
specs/010-carga-de-ponta-a-ponta/
├── spec.md
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   ├── ferramenta-de-carga.md
│   └── relatorio-de-carga.md
├── checklists/requirements.md
└── tasks.md
```

### Source Code (repository root)

```text
tools/carga/
├── docker-compose.carga.yml      # gateway → proxy do Simulator, portas próprias, ferramenta e k6
├── gateway.js                    # script k6: direto e pelo gateway, ao mesmo tempo
├── rodar.sh                      # sobe, prepara, carrega e escreve o relatório
└── saida/                        # listas, resumos e relatório (no .gitignore)

tools/OpenFinance.Coletor.Ferramentas/
├── Dockerfile                    # a ferramenta num contêiner
└── Comandos/Carga.cs             # carga preparar | saude | relatorio

tools/OpenFinance.Coletor.IngestorFalso/
├── EstadoDoFalso.cs              # contagem por minuto e teto do que guarda
└── IngestorFalsoApp.cs           # GET /_falso/contagem

tests/OpenFinance.Coletor.Testes.Unidade/Ferramentas/CargaTests.cs
tests/OpenFinance.Coletor.Testes.Integracao/IngestorFalso/ContagemTests.cs (ou junto dos testes do ingestor falso que já existem)
```

**Structure Decision**: tudo no repositório do Coletor, em `tools/`, ao lado das cargas das specs 002 e 003. O compose principal não muda; o de carga entra por cima dele com `-f`.

## Complexity Tracking

Nenhuma violação a justificar.
