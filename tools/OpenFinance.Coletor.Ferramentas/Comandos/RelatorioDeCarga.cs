using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using OpenFinance.Coletor.Catalogo;

namespace OpenFinance.Coletor.Ferramentas.Comandos;

/// <summary>O que o relatório lê: os arquivos da pasta de saída e a contagem do ingestor falso. Nulo é "sem leitura".</summary>
internal sealed record DadosDoRelatorio(JsonObject? Mundo, JsonObject? Resumo, JsonObject? SaudeAntes, JsonObject? SaudeDepois, JsonArray? Contagem);

internal enum ResultadoDaMeta
{
    Passou,
    NaoPassou,
    SemLeitura,
}

/// <summary>Uma linha da tabela de metas (contracts/relatorio-de-carga.md).</summary>
internal sealed record Meta(string Nome, string Valor, string Limite, ResultadoDaMeta Resultado, string Detalhe = "");

/// <summary>Avalia as metas da carga e escreve o relatório (spec 010, FR-009 e FR-010).</summary>
internal static class RelatorioDeCarga
{
    /// <summary>TPM da alta frequência na faixa de QCA até 1 milhão, porque a carga tem menos que isso (research R4).</summary>
    internal const int TpmDaAltaNaCarga = 2500;

    private const double FracaoDoTpm = 0.9;
    // Números no jeito brasileiro sem depender de cultura instalada: a imagem roda em modo invariante.
    private static readonly NumberFormatInfo Br = new() { NumberGroupSeparator = ".", NumberDecimalSeparator = "," };

    public static IReadOnlyList<Meta> Avaliar(DadosDoRelatorio dados, ICatalogo catalogo)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(catalogo);
        var gateway = dados.Resumo?["caminhos"]?["gateway"] as JsonObject;
        var direto = dados.Resumo?["caminhos"]?["direto"] as JsonObject;
        return
        [
            Vazao(dados.Resumo, gateway),
            P99Acrescentado(gateway, direto),
            ErroAcrescentado(gateway, direto),
            Tpm(dados.Contagem, catalogo),
            Cota(dados.Mundo, dados.SaudeDepois),
            ColetaAcompanha(dados.Mundo, dados.SaudeDepois),
            EnvioEmDia(dados.SaudeDepois),
            PerdaVisivel(gateway, dados.SaudeAntes, dados.SaudeDepois),
        ];
    }

    private static Meta Vazao(JsonObject? resumo, JsonObject? gateway)
    {
        const string Nome = "Vazão pelo gateway";
        if (resumo is null || gateway is null || Numero(resumo["ritmoPedido"]) is not { } ritmo || Numero(resumo["duracaoSegundos"]) is not { } duracao || duracao <= 0)
        {
            return new Meta(Nome, "—", "≥ 95% do pedido", ResultadoDaMeta.SemLeitura, "falta o resumo do k6");
        }

        var alcancado = (Numero(gateway["chamadas"]) ?? 0) / duracao;
        var limite = 0.95 * ritmo;
        return new Meta(Nome, $"{Formatar(alcancado)}/s", $"≥ {Formatar(limite)}/s (95% de {Formatar(ritmo)}/s)", Resultado(alcancado >= limite),
            Numero(gateway["naoSaiu"]) is > 0 and var naoSaiu ? $"{Formatar(naoSaiu)} chamadas não saíram" : string.Empty);
    }

    private static Meta P99Acrescentado(JsonObject? gateway, JsonObject? direto)
    {
        const string Nome = "p99 acrescentado";
        if (Numero(gateway?["p99"]) is not { } p99Gateway || Numero(direto?["p99"]) is not { } p99Direto)
        {
            return new Meta(Nome, "—", "≤ 10 ms", ResultadoDaMeta.SemLeitura, "falta o resumo do k6");
        }

        var acrescimo = p99Gateway - p99Direto;
        return new Meta(Nome, $"{Formatar(acrescimo)} ms", "≤ 10 ms", Resultado(acrescimo <= 10), $"direto {Formatar(p99Direto)} ms, gateway {Formatar(p99Gateway)} ms");
    }

    private static Meta ErroAcrescentado(JsonObject? gateway, JsonObject? direto)
    {
        const string Nome = "Erro acrescentado";
        if (Taxa(gateway) is not { } taxaGateway || Taxa(direto) is not { } taxaDireto)
        {
            return new Meta(Nome, "—", "≤ 0,5 p.p.", ResultadoDaMeta.SemLeitura, "falta o resumo do k6");
        }

        var diferenca = taxaGateway - taxaDireto;
        return new Meta(Nome, $"{Formatar(diferenca)} p.p.", "≤ 0,5 p.p.", Resultado(diferenca <= 0.5), $"direto {Formatar(taxaDireto)}%, gateway {Formatar(taxaGateway)}%");
    }

    private static double? Taxa(JsonObject? caminho) =>
        Numero(caminho?["chamadas"]) is > 0 and var chamadas ? 100 * (Numero(caminho!["erros"]) ?? 0) / chamadas : null;

    private static Meta Tpm(JsonArray? contagem, ICatalogo catalogo)
    {
        const string Nome = "TPM respeitado pela coleta";
        const string Limite = "≤ 90% do TPM oficial por minuto";
        if (contagem is null)
        {
            return new Meta(Nome, "—", Limite, ResultadoDaMeta.SemLeitura, "sem a contagem do ingestor do PCM");
        }

        var picos = contagem.OfType<JsonObject>()
            .Where(c => Texto(c["source"]) == "coleta")
            .GroupBy(c => (Banco: Texto(c["serverOrgId"]), Endpoint: Texto(c["endpoint"])))
            .Select(g => g.MaxBy(c => Numero(c["eventos"]) ?? 0)!)
            .Select(c => (Linha: c, Teto: TetoDoTpm(Texto(c["endpoint"]), catalogo)))
            .Where(p => p.Teto is not null)
            .ToList();
        if (picos.Count == 0)
        {
            return new Meta(Nome, "nenhuma chamada da coleta", Limite, ResultadoDaMeta.SemLeitura, "a coleta não mandou nada medível");
        }

        var maior = picos.Max(p => (Numero(p.Linha["eventos"]) ?? 0) / p.Teto!.Value);
        var acima = picos.Where(p => (Numero(p.Linha["eventos"]) ?? 0) > p.Teto!.Value).ToList();
        var detalhe = acima.Count == 0
            ? $"{picos.Count} pares transmissora × endpoint"
            : string.Join("; ", acima.Select(p => $"{Texto(p.Linha["serverOrgId"])} {Texto(p.Linha["endpoint"])} às {Texto(p.Linha["minuto"])}: {Numero(p.Linha["eventos"])} de {p.Teto}"));
        return new Meta(Nome, $"{Formatar(100 * maior)}% do teto", Limite, Resultado(acima.Count == 0), detalhe);
    }

    /// <summary>90% do TPM oficial do endpoint; nulo quando o catálogo não conhece o endpoint ou não define TPM.</summary>
    internal static int? TetoDoTpm(string endpoint, ICatalogo catalogo)
    {
        if (string.IsNullOrEmpty(endpoint))
        {
            return null;
        }

        int? tpm = catalogo.Identificar("GET", "https://carga.local" + endpoint).Classe?.Tpm switch
        {
            Catalogo.Tpm.Fixo fixo => fixo.Valor,
            Catalogo.Tpm.FaixaQca => TpmDaAltaNaCarga,
            _ => null,
        };
        return tpm is { } valor ? (int)Math.Floor(valor * FracaoDoTpm) : null;
    }

    private static Meta Cota(JsonObject? mundo, JsonObject? saude)
    {
        const string Nome = "Cota respeitada pela coleta";
        if (Transmissoras(mundo, saude) is not { } linhas)
        {
            return new Meta(Nome, "—", "0 respostas 423", ResultadoDaMeta.SemLeitura, "sem a saúde de depois");
        }

        var total = linhas.Sum(l => Numero(l.Saude?["respostas423"]) ?? 0);
        return new Meta(Nome, $"{Formatar(total)} respostas 423", "0 respostas 423", Resultado(total == 0),
            string.Join("; ", linhas.Where(l => Numero(l.Saude?["respostas423"]) is > 0).Select(l => $"{l.Nome}: {Numero(l.Saude!["respostas423"])}")));
    }

    private static Meta ColetaAcompanha(JsonObject? mundo, JsonObject? saude)
    {
        const string Nome = "Coleta acompanha";
        const string Limite = "coletas na última hora e nenhuma vermelha";
        if (Transmissoras(mundo, saude) is not { } linhas)
        {
            return new Meta(Nome, "—", Limite, ResultadoDaMeta.SemLeitura, "sem a saúde de depois");
        }

        var problemas = linhas
            .Select(l => l.Saude is null ? $"{l.Nome}: fora da saúde"
                : (Numero(l.Saude["coletasUltimaHora"]) ?? 0) <= 0 ? $"{l.Nome}: nenhuma coleta na última hora"
                : Texto(l.Saude["cor"]) == "vermelho" ? $"{l.Nome}: vermelho"
                : null)
            .OfType<string>()
            .ToList();
        var valor = string.Join(", ", linhas.Select(l => $"{l.Nome} {Formatar(Numero(l.Saude?["coletasUltimaHora"]) ?? 0)}/h"));
        return new Meta(Nome, valor, Limite, Resultado(problemas.Count == 0), string.Join("; ", problemas));
    }

    private static Meta EnvioEmDia(JsonObject? saude)
    {
        const string Nome = "Envio em dia";
        if (Numero(saude?["envio"]?["bufferIdadeMaisAntigoSegundos"]) is not { } idade)
        {
            return new Meta(Nome, "—", "≤ 60 s", ResultadoDaMeta.SemLeitura, "sem a saúde de depois");
        }

        return new Meta(Nome, $"{Formatar(idade)} s", "≤ 60 s", Resultado(idade <= 60),
            $"buffer com {Formatar(Numero(saude!["envio"]!["bufferTamanho"]) ?? 0)} eventos");
    }

    private static Meta PerdaVisivel(JsonObject? gateway, JsonObject? antes, JsonObject? depois)
    {
        const string Nome = "Perda visível";
        if (Numero(gateway?["chamadas"]) is not > 0 || antes is null || depois is null)
        {
            return new Meta(Nome, "—", "≥ 99% das chamadas", ResultadoDaMeta.SemLeitura, "falta o resumo do k6 ou a saúde");
        }

        double Total(JsonObject saude) => Somar(saude["captura"]?["chamadasPorResultado"]) + Somar(saude["captura"]?["descartesPorMotivo"]);
        var vistas = Total(depois) - Total(antes);
        var chamadas = Numero(gateway!["chamadas"])!.Value;
        var fracao = vistas / chamadas;
        return new Meta(Nome, $"{Formatar(100 * fracao)}%", "≥ 99% das chamadas", Resultado(fracao >= 0.99),
            $"{Formatar(vistas)} capturadas ou descartadas com motivo, de {Formatar(chamadas)} chamadas");
    }

    private static double Somar(JsonNode? mapa) => mapa is JsonObject objeto ? objeto.Sum(p => Numero(p.Value) ?? 0) : 0;

    /// <summary>As transmissoras de carga do mundo, com a linha da saúde de cada uma (nula se a saúde não a tem).</summary>
    private static List<(string Nome, JsonObject? Saude)>? Transmissoras(JsonObject? mundo, JsonObject? saude)
    {
        if (saude?["transmissoras"] is not JsonArray linhas)
        {
            return null;
        }

        var bancos = (mundo?["bancos"] as JsonArray)?.OfType<JsonObject>().Select(b => (Endereco: Texto(b["endereco"]), Id: Texto(b["organisationId"]))).ToList();
        if (bancos is not { Count: > 0 })
        {
            return [.. linhas.OfType<JsonObject>().Select(l => (Texto(l["nome"]), (JsonObject?)l))];
        }

        return [.. bancos.Select(b =>
        {
            var linha = linhas.OfType<JsonObject>().FirstOrDefault(l => string.Equals(Texto(l["organisationId"]), b.Id, StringComparison.OrdinalIgnoreCase));
            var nome = linha is null ? string.Empty : Texto(linha["nome"]);
            return (nome.Length == 0 || string.Equals(nome, b.Id, StringComparison.OrdinalIgnoreCase) ? b.Endereco : nome, linha);
        })];
    }

    public static string TabelaDeMetas(IReadOnlyList<Meta> metas)
    {
        ArgumentNullException.ThrowIfNull(metas);
        var texto = new StringBuilder();
        texto.AppendLine("| Meta | Valor | Limite | Resultado | Detalhe |");
        texto.AppendLine("|---|---|---|---|---|");
        foreach (var meta in metas)
        {
            texto.AppendLine(CultureInfo.InvariantCulture, $"| {meta.Nome} | {meta.Valor} | {meta.Limite} | {Rotulo(meta.Resultado)} | {meta.Detalhe} |");
        }

        return texto.ToString();
    }

    public static string Markdown(DadosDoRelatorio dados, IReadOnlyList<Meta> metas, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(metas);
        var texto = new StringBuilder();
        var passou = metas.All(m => m.Resultado == ResultadoDaMeta.Passou);
        texto.AppendLine("# Relatório de carga de ponta a ponta");
        texto.AppendLine();
        texto.AppendLine(CultureInfo.InvariantCulture, $"**Resultado:** {(passou ? "todas as metas passaram" : "alguma meta não passou ou ficou sem leitura")}");
        texto.AppendLine();
        texto.AppendLine(CultureInfo.InvariantCulture, $"- Gerado em: {agora.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture)}");
        if (dados.Mundo is { } mundo)
        {
            var bancos = string.Join(", ", (mundo["bancos"] as JsonArray ?? []).OfType<JsonObject>().Select(b => Texto(b["endereco"])));
            texto.AppendLine(CultureInfo.InvariantCulture, $"- Mundo virtual: {Formatar(Numero(mundo["total"]) ?? 0)} clientes, semente {Texto(mundo["semente"])}, bancos {bancos}");
            texto.AppendLine(CultureInfo.InvariantCulture, $"- Consentimentos: {Texto(mundo["gateway"])} pelo gateway (na base do Coletor), {Texto(mundo["direto"])} direto");
        }

        if (dados.Resumo is { } resumo)
        {
            texto.AppendLine(CultureInfo.InvariantCulture, $"- Ritmo pedido: {Texto(resumo["ritmoPedido"])} chamadas/s em cada caminho, por {Texto(resumo["duracaoSegundos"])} s");
        }

        texto.AppendLine();
        texto.AppendLine("## Metas");
        texto.AppendLine();
        texto.Append(TabelaDeMetas(metas));
        texto.AppendLine();
        texto.AppendLine("## Percentis por caminho");
        texto.AppendLine();
        texto.AppendLine("| Caminho | Chamadas | Não saíram | Erros | p50 (ms) | p95 (ms) | p99 (ms) | Status |");
        texto.AppendLine("|---|---|---|---|---|---|---|---|");
        foreach (var nome in new[] { "direto", "gateway" })
        {
            if (dados.Resumo?["caminhos"]?[nome] is JsonObject c)
            {
                var status = string.Join(", ", (c["porStatus"] as JsonObject ?? []).Select(p => $"{p.Key}: {Formatar(Numero(p.Value) ?? 0)}"));
                texto.AppendLine(CultureInfo.InvariantCulture,
                    $"| {nome} | {Formatar(Numero(c["chamadas"]) ?? 0)} | {Formatar(Numero(c["naoSaiu"]) ?? 0)} | {Formatar(Numero(c["erros"]) ?? 0)} | {Formatar(Numero(c["p50"]) ?? 0)} | {Formatar(Numero(c["p95"]) ?? 0)} | {Formatar(Numero(c["p99"]) ?? 0)} | {status} |");
            }
        }

        if (Transmissoras(dados.Mundo, dados.SaudeDepois) is { } linhas)
        {
            texto.AppendLine();
            texto.AppendLine("## Saúde do Coletor depois da carga (informativo)");
            texto.AppendLine();
            texto.AppendLine("| Transmissora | Cor | Coletas/h | Vencidos | Atraso (min) | 429 | 423 | 529 | Erro |");
            texto.AppendLine("|---|---|---|---|---|---|---|---|---|");
            foreach (var (nome, saude) in linhas)
            {
                texto.AppendLine(CultureInfo.InvariantCulture,
                    $"| {nome} | {Texto(saude?["cor"])} | {Texto(saude?["coletasUltimaHora"])} | {Texto(saude?["vencidos"])} | {Texto(saude?["atrasoMinutos"])} | {Texto(saude?["respostas429"])} | {Texto(saude?["respostas423"])} | {Texto(saude?["respostas529"])} | {Texto(saude?["taxaDeErro"])} |");
            }
        }

        return texto.ToString();
    }

    private static string Rotulo(ResultadoDaMeta resultado) => resultado switch
    {
        ResultadoDaMeta.Passou => "passou",
        ResultadoDaMeta.NaoPassou => "não passou",
        _ => "sem leitura",
    };

    private static ResultadoDaMeta Resultado(bool passou) => passou ? ResultadoDaMeta.Passou : ResultadoDaMeta.NaoPassou;

    private static string Formatar(double valor) => valor.ToString(Math.Abs(valor % 1) < 0.005 ? "N0" : "N1", Br);

    /// <summary>O número, venha ele de um arquivo lido ou de um valor criado em memória (int, long, decimal ou double).</summary>
    private static double? Numero(JsonNode? no) =>
        no is JsonValue valor && valor.GetValueKind() == System.Text.Json.JsonValueKind.Number
            && double.TryParse(valor.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var numero)
            ? numero
            : null;

    private static string Texto(JsonNode? no) => no switch
    {
        null => string.Empty,
        JsonValue valor when valor.TryGetValue<string>(out var texto) => texto,
        _ => no.ToJsonString(),
    };
}
