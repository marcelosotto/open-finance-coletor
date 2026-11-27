using OpenFinance.Coletor.Dominio.Configuracao;

namespace OpenFinance.Coletor.Coleta.Configuracao;

/// <summary>
/// O que vale agora nesta instância (research R1 a R3): os valores das seções e as transmissoras desligadas, trocados de
/// uma vez pela releitura. Quem lê pega uma referência imutável, sem trava.
/// </summary>
public sealed class ConfiguracaoViva(ValoresIniciais iniciais)
{
    private ValoresIniciais _valores = iniciais ?? throw new ArgumentNullException(nameof(iniciais));
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, long> _versoes = new(StringComparer.Ordinal);
    private IReadOnlySet<string> _desligadas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Avisa quem copia os valores para as opções da coleta e da saúde.</summary>
    public event EventHandler? Mudou;

    public ValorDaCota Cota => Volatile.Read(ref _valores).Cota;

    public ValorDoFiltroMqd FiltroMqd => Volatile.Read(ref _valores).FiltroMqd;

    public ValorDoSemaforo Semaforo => Volatile.Read(ref _valores).Semaforo;

    public ValorDaColeta Coleta => Volatile.Read(ref _valores).Coleta;

    public ValorDosDestinos DestinosDeAlerta => Volatile.Read(ref _valores).DestinosDeAlerta;

    /// <summary>A versão da seção em vigor nesta instância; 0 antes da primeira leitura.</summary>
    public long Versao(string secao) => _versoes.GetValueOrDefault(secao);

    /// <summary>Anota a versão aplicada de uma seção.</summary>
    public void Anotar(string secao, long versao) => _versoes[secao] = versao;

    public IReadOnlySet<string> Desligadas => Volatile.Read(ref _desligadas);

    public bool Desligada(string transmissora) => Volatile.Read(ref _desligadas).Contains(transmissora);

    /// <summary>Troca os valores e as desligadas; avisa só quando algo mudou.</summary>
    public void Trocar(ValoresIniciais valores, IReadOnlySet<string> desligadas)
    {
        ArgumentNullException.ThrowIfNull(valores);
        ArgumentNullException.ThrowIfNull(desligadas);
        var antes = Volatile.Read(ref _valores);
        var antesDesligadas = Volatile.Read(ref _desligadas);
        Volatile.Write(ref _valores, valores);
        Volatile.Write(ref _desligadas, desligadas);
        if (antes != valores || !antesDesligadas.SetEquals(desligadas))
        {
            Mudou?.Invoke(this, EventArgs.Empty);
        }
    }
}
