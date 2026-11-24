namespace OpenFinance.Coletor.Captura.Envio;

/// <summary>A seção <c>Coletor:Envio</c> (research R13). Os padrões são os do UC09 e da RN63.</summary>
public sealed class OpcoesDoEnvio
{
    public const string Secao = "Coletor:Envio";

    public OpcoesDoProdutor Produtor { get; set; } = new();

    /// <summary>A marca do ambiente (RN09).</summary>
    public string Ambiente { get; set; } = "local";

    public OpcoesDosDestinos Destinos { get; set; } = new();

    public OpcoesDoLote Lote { get; set; } = new();

    public OpcoesDaRepeticao Repeticao { get; set; } = new();

    /// <summary>Fila em memória, por destino (research R5).</summary>
    public int LimiteDaFila { get; set; } = 10_000;

    /// <summary>Buffer durável: acima, a coleta desacelera (RN64).</summary>
    public long LimiteDoBufferDuravel { get; set; } = 100_000;

    /// <summary>Buffer durável: acima, o evento novo vai para o descarte como <c>buffer_cheio</c> (RN64).</summary>
    public long LimiteRigidoDoBufferDuravel { get; set; } = 120_000;

    /// <summary>Acima, <c>resposta.capturada</c> sai sem o corpo (RN74).</summary>
    public long TetoDoCorpo { get; set; } = 4 * 1024 * 1024;

    /// <summary>Lease de um lote reservado no buffer durável (research R7).</summary>
    public TimeSpan Lease { get; set; } = TimeSpan.FromSeconds(60);

    public LimitesDoLote LimitesDoLote => new(Lote.MaxEventos, Lote.MaxBytes);

    /// <summary>Os problemas da configuração, cada um nomeando o campo. Vazio quando está certa.</summary>
    public IReadOnlyList<string> Validar()
    {
        var falhas = new List<string>();
        void Exigir(bool condicao, string mensagem)
        {
            if (!condicao)
            {
                falhas.Add(mensagem);
            }
        }

        Exigir(!string.IsNullOrWhiteSpace(Ambiente), "Coletor:Envio:Ambiente é obrigatório.");
        Exigir(!string.IsNullOrWhiteSpace(Produtor.Sistema), "Coletor:Envio:Produtor:Sistema é obrigatório.");
        Exigir(Lote.MaxEventos > 0, "Coletor:Envio:Lote:MaxEventos deve ser maior que zero.");
        Exigir(Lote.MaxBytes > 0, "Coletor:Envio:Lote:MaxBytes deve ser maior que zero.");
        Exigir(Lote.MaxEspera > TimeSpan.Zero, "Coletor:Envio:Lote:MaxEspera deve ser maior que zero.");
        Exigir(Repeticao.Base > TimeSpan.Zero, "Coletor:Envio:Repeticao:Base deve ser maior que zero.");
        Exigir(Repeticao.Teto > Repeticao.Base, "Coletor:Envio:Repeticao:Teto deve ser maior que a Base.");
        Exigir(Repeticao.Prazo > Repeticao.Teto, "Coletor:Envio:Repeticao:Prazo deve ser maior que o Teto.");
        Exigir(Repeticao.TesteDeCredencial > TimeSpan.Zero, "Coletor:Envio:Repeticao:TesteDeCredencial deve ser maior que zero.");
        Exigir(Repeticao.TimeoutDaRequisicao > TimeSpan.Zero, "Coletor:Envio:Repeticao:TimeoutDaRequisicao deve ser maior que zero.");
        Exigir(LimiteDaFila > 0, "Coletor:Envio:LimiteDaFila deve ser maior que zero.");
        Exigir(LimiteDoBufferDuravel > 0, "Coletor:Envio:LimiteDoBufferDuravel deve ser maior que zero.");
        Exigir(LimiteRigidoDoBufferDuravel >= LimiteDoBufferDuravel, "Coletor:Envio:LimiteRigidoDoBufferDuravel deve ser maior ou igual ao LimiteDoBufferDuravel.");
        Exigir(TetoDoCorpo > 0, "Coletor:Envio:TetoDoCorpo deve ser maior que zero.");
        Exigir(Lote.MaxBytes > TetoDoCorpo, "Coletor:Envio:Lote:MaxBytes deve ser maior que o TetoDoCorpo.");
        Exigir(Lease > Repeticao.TimeoutDaRequisicao, "Coletor:Envio:Lease deve ser maior que o TimeoutDaRequisicao.");
        foreach (var (nome, destino) in new[] { ("ValidadorMqd", Destinos.ValidadorMqd), ("ValidadorPcm", Destinos.ValidadorPcm) })
        {
            Exigir(
                string.IsNullOrEmpty(destino.Url) || (Uri.TryCreate(destino.Url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"),
                $"Coletor:Envio:Destinos:{nome}:Url não é uma URL http ou https válida.");
        }

        return falhas;
    }
}

public sealed class OpcoesDoProdutor
{
    /// <summary>O sistema que usa a biblioteca, que vai no <c>producer</c>.</summary>
    public string Sistema { get; set; } = "coletor";
}

public sealed class OpcoesDosDestinos
{
    public OpcoesDoDestino ValidadorMqd { get; set; } = new();

    public OpcoesDoDestino ValidadorPcm { get; set; } = new();

    public OpcoesDoDestino De(Destino destino) => destino == Destino.ValidadorMqd ? ValidadorMqd : ValidadorPcm;
}

/// <summary>URL e credencial de um ingestor. A credencial é opcional nesta spec (research R10).</summary>
public sealed class OpcoesDoDestino
{
    public string? Url { get; set; }

    /// <summary>Vai em <c>Authorization: Bearer</c>. Nunca aparece em log, métrica, trace nem <see cref="ToString"/> (G8).</summary>
    public string? Credencial { get; set; }

    public override string ToString() =>
        $"Url={Url ?? "(vazia)"}, Credencial={(string.IsNullOrEmpty(Credencial) ? "(nenhuma)" : "(definida)")}";
}

public sealed class OpcoesDoLote
{
    public int MaxEventos { get; set; } = 5_000;

    public long MaxBytes { get; set; } = 5 * 1024 * 1024;

    public TimeSpan MaxEspera { get; set; } = TimeSpan.FromSeconds(1);
}

public sealed class OpcoesDaRepeticao
{
    public TimeSpan Base { get; set; } = TimeSpan.FromSeconds(1);

    public TimeSpan Teto { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>Prazo de envio (RN63): passado, o evento vai para o descarte como <c>envio_falhou</c>.</summary>
    public TimeSpan Prazo { get; set; } = TimeSpan.FromMinutes(15);

    public TimeSpan TesteDeCredencial { get; set; } = TimeSpan.FromMinutes(5);

    public TimeSpan TimeoutDaRequisicao { get; set; } = TimeSpan.FromSeconds(30);
}

/// <summary>Configuração do envio inválida, com os problemas encontrados.</summary>
public sealed class OpcoesDoEnvioInvalidasException : Exception
{
    public OpcoesDoEnvioInvalidasException(IReadOnlyList<string> falhas)
        : base("Configuração do envio inválida: " + string.Join(" ", falhas ?? []))
    {
        Falhas = falhas ?? [];
    }

    public OpcoesDoEnvioInvalidasException()
        : this([])
    {
    }

    public OpcoesDoEnvioInvalidasException(string message)
        : base(message)
    {
        Falhas = [message];
    }

    public OpcoesDoEnvioInvalidasException(string message, Exception innerException)
        : base(message, innerException)
    {
        Falhas = [message];
    }

    public IReadOnlyList<string> Falhas { get; } = [];
}
