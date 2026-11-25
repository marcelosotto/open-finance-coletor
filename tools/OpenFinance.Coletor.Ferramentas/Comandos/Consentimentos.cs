using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confluent.Kafka;

namespace OpenFinance.Coletor.Ferramentas.Comandos;

/// <summary>
/// <c>consentimentos exemplo</c> (contracts/ferramenta-de-consentimentos.md): eventos fictícios no formato do
/// contrato de consentimentos. Só para o ambiente local; documentos e contas fictícios, com dígito válido.
/// </summary>
internal static class ConsentimentosExemplo
{
    private const string BancoEstavel = "bbbbbbbb-2222-4222-8222-222222222222";
    private const string BancoLento = "dddddddd-4444-4444-8444-444444444444";

    public static async Task<int> Executar(Opcoes opcoes, TextWriter saida)
    {
        var eventos = Gerar(DateTimeOffset.UtcNow);
        var json = eventos.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        if (opcoes.Valor("saida") is { } caminho)
        {
            await File.WriteAllTextAsync(caminho, json).ConfigureAwait(false);
            await saida.WriteLineAsync($"{eventos.Count} eventos gravados em {caminho}").ConfigureAwait(false);
        }
        else
        {
            await saida.WriteLineAsync(json).ConfigureAwait(false);
        }

        return 0;
    }

    /// <summary>Mariana criada e autorizada, João e Carla autorizados e, por último, Mariana revogada.</summary>
    internal static JsonArray Gerar(DateTimeOffset base_)
    {
        var mariana = Objeto("urn:bancoestavel:MARIANA01", BancoEstavel, "https://api.bancoestavel.exemplo", "52998224725", "AWAITING_AUTHORISATION", base_);
        mariana["contas"] = new JsonArray(new JsonObject
        {
            ["accountId"] = "conta-mariana-1",
            ["compeCode"] = "001",
            ["branchCode"] = "0001",
            ["number"] = "94088392",
            ["checkDigit"] = "4",
        });
        var marianaAutorizada = Com(mariana, "AUTHORISED", base_.AddMinutes(1));
        var marianaRevogada = Com(mariana, "REJECTED", base_.AddMinutes(10));
        marianaRevogada["rejection"] = new JsonObject { ["rejectedBy"] = "USER", ["reason"] = new JsonObject { ["code"] = "CUSTOMER_MANUALLY_REVOKED" } };
        return
        [
            Evento("consentimento.criado", mariana, base_),
            Evento("consentimento.atualizado", marianaAutorizada, base_.AddMinutes(1)),
            Evento("consentimento.atualizado", Objeto("urn:bancoestavel:JOAO0001", BancoEstavel, "https://api.bancoestavel.exemplo", "11144477735", "AUTHORISED", base_.AddMinutes(2)), base_.AddMinutes(2)),
            Evento("consentimento.atualizado", Objeto("urn:bancolento:CARLA0001", BancoLento, "https://api.bancolento.exemplo", "39053344705", "AUTHORISED", base_.AddMinutes(3)), base_.AddMinutes(3)),
            Evento("consentimento.revogado", marianaRevogada, base_.AddMinutes(10)),
        ];
    }

    private static JsonObject Objeto(string consentId, string serverOrgId, string prefixo, string documento, string estado, DateTimeOffset atualizadoEm) => new()
    {
        ["consentId"] = consentId,
        ["serverOrgId"] = serverOrgId,
        ["endpointUriPrefix"] = prefixo,
        ["estado"] = estado,
        ["documento"] = documento,
        ["tipoDeDocumento"] = "CPF",
        ["permissoes"] = new JsonArray("ACCOUNTS_READ", "ACCOUNTS_TRANSACTIONS_READ", "RESOURCES_READ"),
        ["expiraEm"] = atualizadoEm.AddYears(1).ToString("O", CultureInfo.InvariantCulture),
        ["atualizadoEm"] = atualizadoEm.ToString("O", CultureInfo.InvariantCulture),
    };

    private static JsonObject Com(JsonObject objeto, string estado, DateTimeOffset atualizadoEm)
    {
        var copia = (JsonObject)objeto.DeepClone();
        copia["estado"] = estado;
        copia["atualizadoEm"] = atualizadoEm.ToString("O", CultureInfo.InvariantCulture);
        return copia;
    }

    private static JsonObject Evento(string tipo, JsonObject consentimento, DateTimeOffset ocorridoEm) => new()
    {
        ["tipo"] = tipo,
        ["eventoId"] = Guid.NewGuid().ToString("D"),
        ["ocorridoEm"] = ocorridoEm.ToString("O", CultureInfo.InvariantCulture),
        ["consentimento"] = consentimento.DeepClone(),
    };
}

/// <summary>
/// <c>consentimentos publicar</c>: publica os eventos de um arquivo no tópico, em ordem, com a chave
/// <c>consentId</c>. <c>--pular N</c> deixa de publicar o N-ésimo, para simular um evento perdido. O resumo traz só
/// o <c>consentId</c> e o <c>tipo</c>, nunca o documento.
/// </summary>
internal static class ConsentimentosPublicar
{
    public static async Task<int> Executar(Opcoes opcoes, TextWriter saida)
    {
        if (opcoes.Valor("arquivo") is not { } arquivo)
        {
            await saida.WriteLineAsync("FALHA falta --arquivo.").ConfigureAwait(false);
            return 1;
        }

        var eventos = JsonNode.Parse(await File.ReadAllTextAsync(arquivo).ConfigureAwait(false))?.AsArray()
            ?? throw new InvalidOperationException("o arquivo não tem uma lista de eventos.");
        var pular = int.TryParse(opcoes.Valor("pular"), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
        var topico = opcoes.Valor("topico", "consentimentos");
        using var produtor = new ProducerBuilder<string, byte[]>(new ProducerConfig
        {
            BootstrapServers = opcoes.Valor("servidores", "localhost:19192"),
            Acks = Acks.All,
            EnableIdempotence = true,
        }).Build();
        try
        {
            for (var i = 0; i < eventos.Count; i++)
            {
                var evento = eventos[i]!;
                var consentId = evento["consentimento"]?["consentId"]?.GetValue<string>() ?? string.Empty;
                var tipo = evento["tipo"]?.GetValue<string>() ?? "?";
                if (i + 1 == pular)
                {
                    await saida.WriteLineAsync($"pulado  {consentId} {tipo}").ConfigureAwait(false);
                    continue;
                }

                await produtor.ProduceAsync(topico, new Message<string, byte[]> { Key = consentId, Value = Encoding.UTF8.GetBytes(evento.ToJsonString()) })
                    .ConfigureAwait(false);
                await saida.WriteLineAsync($"publicado {consentId} {tipo}").ConfigureAwait(false);
            }
        }
        catch (ProduceException<string, byte[]> erro)
        {
            await saida.WriteLineAsync($"FALHA {erro.Error.Code}: {erro.Error.Reason}").ConfigureAwait(false);
            return 1;
        }

        produtor.Flush(TimeSpan.FromSeconds(10));
        return 0;
    }
}
