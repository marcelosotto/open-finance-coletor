using System.Globalization;
using OpenFinance.Coletor.Contrato.Eventos;

namespace OpenFinance.Coletor.IngestorFalso;

/// <summary>Opções da linha de comando (contracts/ingestor-falso.md).</summary>
public sealed record OpcoesDoFalso
{
    /// <summary><c>mqd</c> ou <c>pcm</c>.</summary>
    public string Destino { get; init; } = "mqd";

    /// <summary><c>0.5.0</c> ou <c>0.4.0</c>.</summary>
    public string Versao { get; init; } = VersaoDoContrato.Atual;

    /// <summary>0 escolhe uma porta livre.</summary>
    public int Porta { get; init; } = 8080;

    /// <summary>Endereço de escuta. Nos testes, só a máquina local.</summary>
    public string Endereco { get; init; } = "0.0.0.0";

    public bool ExigirCredencial { get; init; }

    /// <summary>Teto de eventos guardados em <c>/_falso/recebidos</c>, para a carga não encher a memória (spec 010).</summary>
    public int? GuardarAte { get; init; }

    /// <summary>Os tipos que este destino aceita.</summary>
    public IReadOnlyList<string> TiposAceitos => Destino == "pcm"
        ? [TiposDeEvento.ChamadaCapturada]
        : [TiposDeEvento.RespostaCapturada, TiposDeEvento.PaginacaoConcluida];

    public static OpcoesDoFalso Ler(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var opcoes = new OpcoesDoFalso();
        for (var i = 0; i < args.Length; i++)
        {
            string Valor() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"falta o valor de {args[i]}.");
            opcoes = args[i] switch
            {
                "--destino" => opcoes with { Destino = Valor() },
                "--versao" => opcoes with { Versao = Valor() },
                "--porta" => opcoes with { Porta = int.Parse(Valor(), CultureInfo.InvariantCulture) },
                "--endereco" => opcoes with { Endereco = Valor() },
                "--exigir-credencial" => opcoes with { ExigirCredencial = true },
                "--guardar-ate" => opcoes with { GuardarAte = int.Parse(Valor(), CultureInfo.InvariantCulture) },
                _ => throw new ArgumentException($"opção desconhecida: {args[i]}."),
            };
        }

        if (opcoes.Destino is not ("mqd" or "pcm"))
        {
            throw new ArgumentException($"--destino deve ser mqd ou pcm, não {opcoes.Destino}.");
        }

        return opcoes;
    }
}
