# Interfaces da coleta ativa

**Spec**: [../spec.md](../spec.md) | **Research**: [R1](../research.md#r1-onde-fica-cada-parte)

A `Coleta` define as interfaces, e o `Infra` as implementa. As assinaturas exatas ficam no código, em `src/OpenFinance.Coletor.Coleta/Execucao/Interfaces.cs`.

```csharp
/// O token do proxy: um só, reutilizado e renovado (RN19, Q21).
public interface ITokenDoProxy
{
    ValueTask<string> ObterAsync(CancellationToken ct);
    /// Descarta o token recusado; o próximo ObterAsync pede outro.
    ValueTask InvalidarAsync(string token, CancellationToken ct);
}

/// A ficha de TPM por transmissora × endpoint, no minuto cheio (RN30 a RN32).
public interface ILimiteDeTrafego
{
    /// Espera até ter a ficha.
    ValueTask PegarFichaAsync(string transmissora, string endpoint, int tpm, CancellationToken ct);
    /// Reduz o ritmo da transmissora depois de um 529 (RN38).
    ValueTask FrearAsync(string transmissora, CancellationToken ct);
}

/// A cota mensal compartilhada (RN33 a RN35).
public interface ICota
{
    ValueTask<bool> ReservarAsync(ChaveDaCota chave, int limiteMensal, CancellationToken ct);
    ValueTask ConfirmarAsync(ChaveDaCota chave, CancellationToken ct);
    ValueTask DevolverAsync(ChaveDaCota chave, CancellationToken ct);
}

/// Transmissora, endpoint, objeto, cliente e mês.
public sealed record ChaveDaCota(string Transmissora, string Endpoint, string Objeto, string Cliente, string Mes);

/// Uma requisição ao proxy e a resposta lida inteira, com teto.
public interface IClienteDoProxy
{
    Task<RespostaDoProxy> ChamarAsync(RequisicaoAoProxy requisicao, CancellationToken ct);
}

/// A base de transações, ligada por configuração (RN47).
public interface IBaseDeTransacoes
{
    bool Ligada { get; }
    Task GravarAsync(PaginaColetada pagina, CancellationToken ct);
}

/// A quantidade de consentimentos ativos de uma transmissora (RN31).
public interface IQuantidadeDeConsentimentosAtivos
{
    ValueTask<long> ContarAsync(string transmissora, CancellationToken ct);
}
```

E, na `Captura`, para o gateway:

```csharp
/// Soma uma resposta 2XX de um produto ao consumo da cota (RN35). Nunca lança: uma falha é contada.
public interface IContagemDeConsumo
{
    ValueTask ContarAsync(ChaveDaCota chave, CancellationToken ct);
}
```

## Resultado da execução

O `ResultadoDaExecucao` da spec 004 ganha o próximo vencimento e a data coberta:

```csharp
public sealed record ResultadoDaExecucao(string Desfecho, DateTimeOffset? ProximoVencimento = null, DateOnly? DataCoberta = null, string? CorrelationId = null);
```

E o `FluxoPego` ganha a `DataCoberta` atual do fluxo.

## Desfechos (FR-007)

| Desfecho | Quando | Próximo vencimento | Data coberta |
|---|---|---|---|
| `sucesso` | Paginação completa e aceita pelos dois ingestores | A periodicidade | Hoje (dia de Brasília) |
| `sem_cota` | A reserva bateu num teto | Início do mês seguinte | Não muda |
| `limite_mensal` | 423 da transmissora | Início do mês seguinte | Não muda |
| `aguardando_retry` | 429 na primeira página | `Retry-After` (sem ele, 60 s) | Não muda |
| `falha_transitoria` | 5xx, 529, rede ou a repetição esgotada | 5 min | Não muda |
| `timeout` | 15 s sem resposta, repetição esgotada | 5 min | Não muda |
| `paginacao_recusada` | 422 de chave de paginação | 5 min | Não muda |
| `nao_autorizado` | 401 do proxy duas vezes | 5 min | Não muda |
| `falha_no_envio` | Desistência do envio ou 15 min sem aceite | 5 min | Não muda |

Um 429 numa página seguinte espera o `Retry-After` e repete a mesma página, sem desfecho próprio (RN44).

## Configuração

| Chave | Padrão | Uso |
|---|---|---|
| `Coletor:Coleta:Proxy:Url` | — | Obrigatória para a coleta. No local, `http://simulator:8080/proxy` |
| `Coletor:Coleta:Proxy:Token` | — | O token fixo do local. Sem ele, vale o OAuth2 |
| `Coletor:Coleta:Proxy:OAuth2:Url`, `ClientId`, `ClientSecret` | — | O emissor do token do proxy (Q21) |
| `Coletor:Coleta:FracaoDoTpm` | `0.9` | RN32 |
| `Coletor:Coleta:Freio:Fator`, `Coletor:Coleta:Freio:Duracao` | `0.5`, `00:05:00` | RN38 |
| `Coletor:Coleta:Cota:TetoDaColeta`, `TetoDaInstituicao` | `0.2`, `0.7` | RN34 |
| `Coletor:Coleta:Paginacao:Teto` | `00:50:00` | RN42 |
| `Coletor:Coleta:Paginacao:Repeticoes` | `3` | RN44 |
| `Coletor:Coleta:Aceite:Prazo` | `00:15:00` | RN63 |
| `Coletor:Coleta:VersoesDesligadas` | vazio | RN92, como `accounts:v1` |
| `Coletor:BaseDeTransacoes:Ligada` | `false` | RN47; ligada no compose e nos testes |
| `Coletor:BaseDeTransacoes:Url`, `Usuario`, `Senha`, `Banco` | — | O ClickHouse |
| `Coletor:BaseDeTransacoes:RetencaoEmDias` | `90` | Até o jurídico (Q12) |
