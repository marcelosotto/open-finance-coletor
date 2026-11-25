using System.Collections.Concurrent;

namespace OpenFinance.Coletor.Captura.Envio;

/// <summary>Lido pela coleta ativa antes de cada chamada à transmissora (RN64).</summary>
public interface IControleDeVazao
{
    /// <summary>Verdadeiro quando o buffer passou do limite e a coleta deve desacelerar.</summary>
    bool PausarColeta();
}

/// <summary>
/// Guarda o tamanho do buffer de cada destino, atualizado pelo enviador a cada volta, e compara com o
/// limite do buffer durável. A captura do tráfego nunca lê este sinal: ela nunca espera.
/// </summary>
public sealed class ControleDeVazao(OpcoesDoEnvio opcoes) : IControleDeVazao
{
    private readonly ConcurrentDictionary<Destino, long> _tamanhos = new();

    public bool PausarColeta() => _tamanhos.Values.Sum() >= opcoes.LimiteDoBufferDuravel;

    public long Tamanho(Destino destino) => _tamanhos.GetValueOrDefault(destino);

    public void Atualizar(Destino destino, long tamanho) => _tamanhos[destino] = tamanho;
}
