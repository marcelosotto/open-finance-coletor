using OpenFinance.Coletor.Dominio.Saude;

namespace OpenFinance.Coletor.Coleta.Saude;

/// <summary>A configuração da saúde em <c>Coletor:Saude</c> (research R7).</summary>
public sealed class OpcoesDaSaude
{
    public const string Secao = "Coletor:Saude";

    public OpcoesDoSemaforo Semaforo { get; init; } = new();

    public OpcoesDosAlertas Alertas { get; init; } = new();

    /// <summary>De quanto em quanto tempo as contagens em memória vão para o ponto comum.</summary>
    public TimeSpan Despejo { get; init; } = TimeSpan.FromSeconds(5);

    public LimitesDoSemaforo LimitesDoSemaforo() => new(Semaforo.AtrasoVermelho, Semaforo.AtrasoAmarelo, Semaforo.TaxaDeErroAmarela);

    public LimitesDosAlertas LimitesDosAlertas() => new(Alertas.AtrasoDaColeta, Alertas.AtrasoDeEnvio, Alertas.QuarentenaEmMassa, Alertas.Janela);

    public IReadOnlyList<string> Validar()
    {
        var falhas = new List<string>(LimitesDoSemaforo().Validar(Secao + ":Semaforo"));
        falhas.AddRange(LimitesDosAlertas().Validar(Secao + ":Alertas"));
        if (Despejo <= TimeSpan.Zero)
        {
            falhas.Add($"{Secao}:Despejo deve ser maior que zero.");
        }

        return falhas;
    }
}

/// <summary>Os limites do semáforo (RN82).</summary>
public sealed class OpcoesDoSemaforo
{
    public TimeSpan AtrasoVermelho { get; init; } = TimeSpan.FromMinutes(60);

    public TimeSpan AtrasoAmarelo { get; init; } = TimeSpan.FromMinutes(15);

    public double TaxaDeErroAmarela { get; init; } = 0.05;
}

/// <summary>Os limites dos alertas do guia de operação.</summary>
public sealed class OpcoesDosAlertas
{
    public TimeSpan AtrasoDaColeta { get; init; } = TimeSpan.FromMinutes(60);

    public TimeSpan AtrasoDeEnvio { get; init; } = TimeSpan.FromSeconds(60);

    public double QuarentenaEmMassa { get; init; } = 0.01;

    public TimeSpan Janela { get; init; } = TimeSpan.FromMinutes(5);
}

/// <summary>Uma linha da tabela por transmissora (RN81).</summary>
public sealed record LinhaDaSaude(
    string OrganisationId,
    string Nome,
    Cor Cor,
    long Vencidos,
    long AtrasoMinutos,
    long ColetasUltimaHora,
    long Respostas429,
    long Respostas423,
    long Respostas529,
    double TaxaDeErro,
    long EmQuarentena,
    long Bloqueados);

/// <summary>A captura pelo gateway na última hora: chamadas por resultado e descartes por motivo.</summary>
public sealed record CapturaDaSaude(IReadOnlyDictionary<string, long> ChamadasPorResultado, IReadOnlyDictionary<string, long> DescartesPorMotivo);

/// <summary>O envio na última hora e o buffer durável da coleta agora.</summary>
public sealed record EnvioDaSaude(
    IReadOnlyDictionary<string, long> AceitesPorDestino,
    IReadOnlyDictionary<string, long> RecusasPorDestino,
    IReadOnlyDictionary<string, long> DescartesPorMotivo,
    long BufferTamanho,
    long BufferIdadeMaisAntigoSegundos);

/// <summary>A base de transações na última hora.</summary>
public sealed record BaseDaSaude(long Gravadas, long Falhas);

/// <summary>A saúde calculada na hora (RN80 a RN82, FR-006 a FR-010).</summary>
public sealed record EstadoDaSaude(
    Cor Semaforo,
    string Motivo,
    DateTimeOffset AtualizadoEm,
    IReadOnlyList<LinhaDaSaude> Transmissoras,
    CapturaDaSaude Captura,
    EnvioDaSaude Envio,
    BaseDaSaude BaseDeTransacoes,
    IReadOnlyList<Instancia> Instancias,
    int InstanciasAtivas,
    int InstanciasParadas);

/// <summary>Um minuto da série dos gráficos de 24 h.</summary>
public sealed record PontoDaSerie(DateTimeOffset Em, long Vencidos, long Coletas, long BufferTamanho, long BufferIdadeSegundos);

/// <summary>
/// O cálculo da saúde (UC10): junta as instâncias, os fluxos, o buffer e as contagens da última hora, e o domínio decide
/// as cores, o motivo e os alertas. A ferramenta usa este serviço agora; a API do back-office (spec 008), depois.
/// </summary>
public sealed class PainelDeSaude(
    IInstancias instancias,
    ILeituraDaSaude leitura,
    IContagensDaSaude contagens,
    IFotosDeSaude fotos,
    OpcoesDaSaude opcoes,
    TimeProvider relogio)
{
    public static readonly TimeSpan UltimaHora = TimeSpan.FromHours(1);

    public async Task<EstadoDaSaude> CalcularAsync(CancellationToken cancellationToken)
    {
        var agora = relogio.GetUtcNow();
        var estado = await LerAsync(agora, cancellationToken).ConfigureAwait(false);
        var hora = estado.Hora;
        var semaforo = Semaforo.Calcular(
            new EntradaDoSemaforo(estado.AtivasDeColeta, hora.Total(ChavesDaSaude.Descartes), estado.Linhas),
            opcoes.LimitesDoSemaforo(),
            agora);
        var linhas = estado.Linhas
            .Select(l => new LinhaDaSaude(
                l.OrganisationId,
                l.Nome,
                semaforo.CorPorTransmissora[l.OrganisationId],
                l.Vencidos,
                (long)l.Atraso(agora).TotalMinutes,
                l.Coletas,
                l.Respostas429,
                l.Respostas423,
                l.Respostas529,
                l.TaxaDeErro,
                l.EmQuarentena,
                l.Bloqueados))
            .ToList();
        var ativas = estado.Instancias.Count(i => i.Ativa(agora));
        return new EstadoDaSaude(
            semaforo.Cor,
            semaforo.Motivo,
            agora,
            linhas,
            new CapturaDaSaude(hora.PorPrefixo(ChavesDaSaude.Gateway), hora.PorPrefixo(ChavesDaSaude.DescartesDoGateway)),
            new EnvioDaSaude(
                hora.PorPrefixo(ChavesDaSaude.Aceites),
                hora.DescartesPorDestino(ChavesDaSaude.MotivosDeRecusa),
                hora.DescartesPorMotivo(),
                estado.Buffer.Tamanho,
                (long)(estado.Buffer.Idade(agora)?.TotalSeconds ?? 0)),
            new BaseDaSaude(hora.Valor(ChavesDaSaude.Chave(ChavesDaSaude.BaseDeTransacoes, "gravada")), hora.Valor(ChavesDaSaude.Chave(ChavesDaSaude.BaseDeTransacoes, "falha"))),
            estado.Instancias,
            ativas,
            estado.Instancias.Count - ativas);
    }

    /// <summary>A foto do minuto que terminou: a fila agora, as coletas e os descartes do minuto e o buffer (RN83).</summary>
    public async Task<FotoDeSaude> MontarFotoAsync(DateTimeOffset minuto, CancellationToken cancellationToken)
    {
        var agora = relogio.GetUtcNow();
        var fluxos = await leitura.FluxosPorTransmissoraAsync(agora, cancellationToken).ConfigureAwait(false);
        var buffer = await leitura.BufferAsync(cancellationToken).ConfigureAwait(false);
        var doMinuto = await contagens.SomarAsync(minuto, minuto.AddMinutes(1), cancellationToken).ConfigureAwait(false);
        var coletas = doMinuto.PorPrefixo(ChavesDaSaude.Coletas);
        var transmissoras = fluxos.Select(f => f.OrganisationId).Union(coletas.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal);
        var porId = fluxos.ToDictionary(f => f.OrganisationId, StringComparer.Ordinal);
        return new FotoDeSaude(
            minuto,
            transmissoras
                .Select(t => porId.TryGetValue(t, out var f)
                    ? new FotoDaTransmissora(t, f.Vencidos, f.MaisAntigoEm, coletas.GetValueOrDefault(t))
                    : new FotoDaTransmissora(t, 0, null, coletas.GetValueOrDefault(t)))
                .ToList(),
            buffer.Tamanho,
            (long)(buffer.Idade(agora)?.TotalSeconds ?? 0),
            doMinuto.Total(ChavesDaSaude.Descartes));
    }

    /// <summary>Os alertas que devem estar abertos depois do minuto que terminou (FR-014).</summary>
    public async Task<IReadOnlyList<AlertaDesejado>> AvaliarAlertasAsync(DateTimeOffset minuto, CancellationToken cancellationToken)
    {
        var agora = relogio.GetUtcNow();
        var limites = opcoes.LimitesDosAlertas();
        var estado = await LerAsync(agora, cancellationToken).ConfigureAwait(false);
        var fim = minuto.AddMinutes(1);
        var janela = await contagens.SomarAsync(fim - limites.Janela, fim, cancellationToken).ConfigureAwait(false);
        var descartes = janela.DescartesPorMotivo();
        return CondicoesDeAlerta.Avaliar(
            new EntradaDosAlertas(
                estado.AtivasDeColeta,
                descartes.Values.Sum(),
                descartes.GetValueOrDefault(ChavesDaSaude.EnvioFalhou),
                janela.DescartesPorDestino(ChavesDaSaude.MotivosDeRecusa).Values.Sum(),
                janela.Valor(ChavesDaSaude.ParametrosInvalidos),
                estado.Buffer.Idade(agora),
                estado.Linhas),
            limites,
            agora);
    }

    /// <summary>A série dos gráficos: uma linha por minuto, de todas as transmissoras ou de uma (FR-013).</summary>
    public async Task<IReadOnlyList<PontoDaSerie>> SerieAsync(DateTimeOffset de, DateTimeOffset ate, string? transmissora, CancellationToken cancellationToken)
    {
        if (JanelaDaSerie.Validar(de, ate) is { } erro)
        {
            throw new ArgumentException(erro, nameof(ate));
        }

        var lidas = await fotos.LerAsync(de, ate, cancellationToken).ConfigureAwait(false);
        return lidas
            .Select(f =>
            {
                var escolhidas = f.Transmissoras.Where(t => transmissora is null || t.OrganisationId == transmissora).ToList();
                return new PontoDaSerie(f.Em, escolhidas.Sum(t => t.Vencidos), escolhidas.Sum(t => t.Coletas), f.BufferTamanho, f.BufferIdadeSegundos);
            })
            .ToList();
    }

    private async Task<EstadoLido> LerAsync(DateTimeOffset agora, CancellationToken cancellationToken)
    {
        var lidas = await instancias.ListarAsync(cancellationToken).ConfigureAwait(false);
        var fluxos = await leitura.FluxosPorTransmissoraAsync(agora, cancellationToken).ConfigureAwait(false);
        var buffer = await leitura.BufferAsync(cancellationToken).ConfigureAwait(false);
        var nomes = await leitura.NomesDasTransmissorasAsync(cancellationToken).ConfigureAwait(false);
        var minuto = JanelaDaSerie.Minuto(agora);
        var hora = await contagens.SomarAsync(minuto - UltimaHora + TimeSpan.FromMinutes(1), minuto.AddMinutes(1), cancellationToken).ConfigureAwait(false);

        var coletas = hora.PorPrefixo(ChavesDaSaude.Coletas);
        var porId = fluxos.ToDictionary(f => f.OrganisationId, StringComparer.Ordinal);
        var linhas = porId.Keys
            .Union(coletas.Keys, StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .Select(t =>
            {
                var f = porId.GetValueOrDefault(t) ?? new FluxosDaTransmissora(t, 0, null, 0, 0, 0);
                return new LinhaDaTransmissora(
                    t,
                    nomes.GetValueOrDefault(t) ?? t,
                    f.Vencidos,
                    f.MaisAntigoEm,
                    coletas.GetValueOrDefault(t),
                    hora.Valor(ChavesDaSaude.Chave(ChavesDaSaude.Falhas, t)),
                    hora.Valor(ChavesDaSaude.Chave(ChavesDaSaude.Respostas429, t)),
                    hora.Valor(ChavesDaSaude.Chave(ChavesDaSaude.Respostas423, t)),
                    hora.Valor(ChavesDaSaude.Chave(ChavesDaSaude.Respostas529, t)),
                    f.EmQuarentena,
                    f.Bloqueados,
                    f.Total,
                    hora.Valor(ChavesDaSaude.Chave(ChavesDaSaude.Quarentenas, t)));
            })
            .ToList();
        var ativasDeColeta = lidas.Count(i => i.Ativa(agora) && i.TemPapel(Papeis.Coleta));
        return new EstadoLido(lidas, linhas, buffer, hora, ativasDeColeta);
    }

    private sealed record EstadoLido(
        IReadOnlyList<Instancia> Instancias,
        IReadOnlyList<LinhaDaTransmissora> Linhas,
        EstadoDoBuffer Buffer,
        ContagensSomadas Hora,
        int AtivasDeColeta);
}
