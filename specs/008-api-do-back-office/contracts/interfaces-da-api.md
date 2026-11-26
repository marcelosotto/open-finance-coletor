# Contracts: API do back-office

O contrato HTTP é o [OpenAPI 3.1](../../../openapi/coletor-operacao.yaml), versão 0.2.0; as regras comuns estão na [API de operação](../../../docs/01-requisitos/api-de-operacao.md). Este arquivo descreve as interfaces internas novas e o que muda nas das specs anteriores.

## Dominio (`OpenFinance.Coletor.Dominio.Configuracao`)

```csharp
public static class Secoes          // nomes: Fluxos, Cota, FiltroMqd, Semaforo, Coleta, DestinosDeAlerta; Todas; Existe(nome)
public sealed record ValorDaCota(double TetoDaColetaPct, double ParadaPeloTotalPct);
public sealed record ValorDoFiltroMqd(IReadOnlyList<string> Metodos, int StatusDe, int StatusAte, bool CorpoNaoVazio, bool SoEndpointDoCatalogo);
public sealed record ValorDoSemaforo(int VermelhoAtrasoMinutos, int AmareloAtrasoMinutos, double AmareloTaxaDeErroPct);
public sealed record ValorDaColeta(int LeaseSegundos, int TetoPorClaim, double FracaoDoTpm, int TimeoutSegundos);
public sealed record ValorDosDestinos(IReadOnlyList<string> Vermelho, IReadOnlyList<string> Amarelo, IReadOnlyList<string> Informativo);
public sealed record ErroDeCampo(string Campo, string Mensagem);
public static class ValidacaoDasSecoes  // Validar(valor[, canais]) → IReadOnlyList<ErroDeCampo>, uma por seção
public static class EtagDaVersao        // Formatar(long) → "\"7\""; Ler(string?) → long? (nulo se mal formado)
public static class Cursor              // Codificar(rota, chave); Ler(rota, texto) → chave ou exceção de cursor inválido
```

## Coleta (`OpenFinance.Coletor.Coleta.Configuracao`)

```csharp
public sealed record SecaoGravada(string Secao, long Versao, JsonObject Valor, DateTimeOffset AtualizadoEm);
public sealed record Autoria(string Usuario, string? Perfil, string Motivo, string? Aprovador, string? PropostaId, string CorrelationId);

public interface IRepositorioDeSecoes
{
    Task<SecaoGravada?> LerAsync(string secao, CancellationToken ct);
    Task<bool> SemearAsync(string secao, JsonObject valor, DateTimeOffset agora, CancellationToken ct);
    // false quando a versão lida não é mais a atual
    Task<bool> GravarAsync(string secao, long versaoLida, JsonObject novo, Autoria autoria, DateTimeOffset agora, CancellationToken ct);
}

public sealed class ConfiguracaoViva<T>(T inicial) { public T Atual { get; } internal void Trocar(T novo); }

public interface IServicoDeSecoes   // a regra da API: lê com semente, valida e grava
{
    Task<SecaoGravada> LerAsync(string secao, CancellationToken ct);
    Task<SecaoGravada> MudarAsync(string secao, long versaoLida, JsonObject novo, Autoria autoria, CancellationToken ct);
    // PedidoInvalidoException com os ErroDeCampo; VersaoDesatualizadaException; SecaoDesconhecidaException
}

public sealed class ReleituraDasSecoes : BackgroundService  // a cada 30 s; publica nas ConfiguracaoViva; mantém o último válido
```

A seção `fluxos` continua com `IConfiguracaoDosFluxos` da spec 006; o `ServicoDeSecoes` delega a ela, convertendo o valor.

## Coleta (`OpenFinance.Coletor.Coleta.Operacao`), novos

```csharp
public sealed record Pagina<T>(IReadOnlyList<T> Itens, string? ProximaChave);

public sealed record CriterioDaConsulta(IReadOnlyList<HashComVersao>? Documentos, IReadOnlyList<HashComVersao>? Contas, string? ConsentId);
public sealed record HashComVersao(string Hash, string Versao);
public interface IConsultaDeConsentimentos
{
    Task<Pagina<ConsentimentoConsultado>> ConsultarAsync(CriterioDaConsulta criterio, int limite, string? depoisDe, DateTimeOffset agora, CancellationToken ct);
}

public sealed record Transmissora(string OrganisationId, string Nome, bool Ativa, long Versao, DateTimeOffset AtualizadoEm);
public interface ITransmissoras
{
    Task<Pagina<Transmissora>> ListarAsync(int limite, string? depoisDe, CancellationToken ct);
    Task<Transmissora?> ObterAsync(string organisationId, CancellationToken ct);
    Task<Transmissora> CadastrarAsync(string organisationId, string nome, bool ativa, Autoria autoria, CancellationToken ct);  // TransmissoraRepetidaException
    Task<Transmissora?> MudarAsync(string organisationId, long versaoLida, string? nome, bool? ativa, Autoria autoria, CancellationToken ct); // null = não existe; VersaoDesatualizadaException
    Task<IReadOnlySet<string>> DesligadasAsync(CancellationToken ct);
}

public interface IHistoricoDaConfiguracao { Task<Pagina<RegistroDoHistorico>> ListarAsync(string? chave, int limite, string? depoisDe, CancellationToken ct); }
public interface ILeituraDaAuditoria   { Task<Pagina<RegistroDeAuditoria>> ListarAsync(string fluxoId, int limite, string? depoisDe, CancellationToken ct); }
```

## Mudanças em interfaces das specs anteriores

| Interface | Mudança |
|---|---|
| `IFluxosDaOperacao.ListarAsync` | ganha `limite` e `depoisDe` e devolve `Pagina<FluxoDaOperacao>`; `FluxoDaOperacao` ganha `ResourceId`, `ConsentId`, `DataCoberta`, `UltimaColetaEm`, `ProximoVencimento` |
| `PedidoDeReativacao` | ganha `Perfil`, `Aprovador` e `PropostaId` (opcionais) |
| `RegistroDeAuditoria` | ganha `Perfil`, `Aprovador` e `PropostaId` (opcionais) |
| `ResultadosDaReativacao` | ganha `NaoEncontrado = "nao_encontrado"` |
| `IAlertas.ListarAsync` | ganha `depoisDe` e devolve a próxima chave |
| `LacoDaTransmissora` | lê `Teto` e `Lease` da `ConfiguracaoViva<ValorDaColeta>` a cada rodada e pula a transmissora desligada |
| `LimitesNoRedis`, `ClienteDoProxy`, `ExecucaoDaColeta` | leem os tetos, a fração do TPM e o timeout das `ConfiguracaoViva` |
| `PainelDeSaude` | lê os limites da `ConfiguracaoViva<ValorDoSemaforo>` |
| `IFiltroMqdAtual` (gateway) | nova implementação sobre a `ConfiguracaoViva<ValorDoFiltroMqd>` |

## Operacao (`OpenFinance.Coletor.Operacao.Api`)

```csharp
public static class RotasDaApi { public static void MapearApi(this WebApplication app); }   // /api/v1 e /swagger
public sealed class OpcoesDaOperacao { public string Token; public IList<string> CanaisDeAlerta; }  // Coletor:Operacao
```

Middlewares: `X-Correlation-Id` (todas as rotas), token (`/api/v1` e `/swagger`). Filtro de escrita: `X-Usuario` e `X-Motivo`. Toda exceção conhecida vira problem+json: `PedidoInvalidoException` → 422, `VersaoDesatualizadaException` → 412, sem `If-Match` → 428, `SecaoDesconhecidaException`/não existe → 404, `TransmissoraRepetidaException` → 409, `MongoException` → 503.

## Configuração do serviço

| Chave | Padrão | Uso |
|---|---|---|
| `Coletor:Operacao:Token` | — (obrigatório no papel `operacao`) | Token de serviço |
| `Coletor:Operacao:CanaisDeAlerta` | `[]` | Canais aceitos em `destinos-de-alerta` |
| `Coletor:Operacao:Releitura` | `00:00:30` | Intervalo da releitura das seções e das transmissoras desligadas |
