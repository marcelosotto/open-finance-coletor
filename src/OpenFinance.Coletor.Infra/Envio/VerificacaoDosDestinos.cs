using OpenFinance.Coletor.Captura.Envio;
using OpenFinance.Coletor.Operacao.Saude;

namespace OpenFinance.Coletor.Infra.Envio;

/// <summary>
/// Um destino na prontidão (FR-025): fora sem URL configurada ou pausado por 401. Um ingestor só fora do
/// ar não tira o destino da prontidão: é falha transitória, coberta pela repetição.
/// </summary>
public sealed class VerificacaoDoDestino(Destino destino, IEstadoDoEnvio estado) : IVerificacaoDeProntidao
{
    public string Nome => destino.Texto();

    public Task<bool> VerificarAsync(CancellationToken cancellationToken) =>
        Task.FromResult(estado.Situacao(destino) is not (SituacaoDoDestino.SemUrl or SituacaoDoDestino.Pausado401));
}
