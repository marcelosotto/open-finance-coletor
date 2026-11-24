# Contrato: ferramenta de build

Projeto `tools/OpenFinance.Coletor.Ferramentas`, rodado com `dotnet run --project tools/OpenFinance.Coletor.Ferramentas --`. Não vai em nenhum pacote. Os comandos e as opções seguem o Simulator.

| Comando | Opções | Faz | Saída 0 | Saída 1 |
|---|---|---|---|---|
| `specs baixar` | `--lock` (padrão `specs.lock.json`), `--pasta`, `--token` (ou `SPECS_TOKEN`) | Valida o travamento e baixa do commit fixado só o `catalog.json` e os YAML travados, em `.specs/{commit}/` | "N contratos de {commit} gravados em {pasta}" | Travamento ausente ou malformado; commit não encontrado; falha HTTP. A mensagem nomeia o problema |
| `specs verificar` | `--lock`, `--pasta` | Confere o SHA-256 de cada arquivo travado e procura arquivos sobrando | "N contratos conferidos" | Uma linha por arquivo divergente, faltando ou sobrando, com o caminho e, se for o caso, os dois hashes (FR-002) |
| `specs diferencas` | `--base`, `--novo`, `--resumo` | Compara as operações dos dois commits e escreve o relatório em Markdown | Relatório com novas, alteradas e removidas (FR-006) | Algum dos travamentos inválido |
| `catalogo gerar` | `--lock`, `--pasta`, `--tabela` (padrão `config/tabela-de-endpoints.json`), `--saida` (padrão `src/OpenFinance.Coletor.Catalogo/Recursos/catalogo.json`) | Lê os YAML com `Microsoft.OpenApi` e escreve o catálogo compacto, ordenado por `api`, `caminho` e `metodo`, para o diff ser estável | "N operações gravadas" | Spec sem `servers`, prefixo fora do padrão ou operação repetida |
| `catalogo conferir` | as mesmas | Gera em memória e compara com o arquivo versionado | "Catálogo igual ao gerado" | "Catálogo desatualizado: rode `catalogo gerar`", com as operações diferentes |
| `cobertura conferir` | `--relatorios` (glob), `--dominio` (padrão: `OpenFinance.Coletor.Dominio` e o namespace `OpenFinance.Coletor.Catalogo.Dominio`) | Lê os relatórios Cobertura e aplica 100% de linhas e ramos no domínio e 80% no total | Os dois percentuais | O percentual abaixo do limite e as classes que faltam (FR-018) |

## Ordem no CI

`restore` → `format --verify-no-changes` → `build -warnaserror` → `specs baixar` → `specs verificar` → `catalogo conferir` → `specs diferencas` (só em PR que muda o travamento) → `test` com cobertura → `cobertura conferir` → `docker build`.

Qualquer passo com saída diferente de 0 bloqueia o merge (FR-018). A proteção do branch `main` exige esse job.
