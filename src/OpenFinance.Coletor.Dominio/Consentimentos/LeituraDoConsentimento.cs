using System.Text.Json;

namespace OpenFinance.Coletor.Dominio.Consentimentos;

/// <summary>
/// O resultado da leitura: o consentimento, ou o motivo do descarte com o campo que falhou. O detalhe nunca traz
/// o valor lido, só o nome do campo (princípio VI).
/// </summary>
public sealed record ResultadoDaLeitura(Consentimento? Consentimento, string? Motivo, string? Detalhe)
{
    public const string EventoInvalido = "evento_invalido";

    public bool Valido => Consentimento is not null;

    public static ResultadoDaLeitura Ok(Consentimento consentimento) => new(consentimento, null, null);

    public static ResultadoDaLeitura Invalido(string detalhe) => new(null, EventoInvalido, detalhe);
}

/// <summary>
/// Lê o evento e o objeto de consentimento do contrato de consentimentos (FR-001, FR-004, ADR-011). Campos
/// desconhecidos são ignorados. O documento e as contas viram pseudônimo aqui e não saem em claro.
/// </summary>
public static class LeituraDoConsentimento
{
    public static readonly IReadOnlySet<string> TiposDeEvento = new HashSet<string>(StringComparer.Ordinal)
    {
        "consentimento.criado",
        "consentimento.atualizado",
        "consentimento.revogado",
    };

    /// <summary>Lê o envelope do evento e o consentimento dentro dele.</summary>
    public static ResultadoDaLeitura LerEvento(JsonElement evento, IPseudonimizacao pseudonimizacao)
    {
        ArgumentNullException.ThrowIfNull(pseudonimizacao);
        if (evento.ValueKind != JsonValueKind.Object)
        {
            return ResultadoDaLeitura.Invalido("evento");
        }

        if (Texto(evento, "tipo") is not { } tipo || !TiposDeEvento.Contains(tipo))
        {
            return ResultadoDaLeitura.Invalido("tipo");
        }

        if (Texto(evento, "eventoId") is null)
        {
            return ResultadoDaLeitura.Invalido("eventoId");
        }

        if (Instante(evento, "ocorridoEm") is null)
        {
            return ResultadoDaLeitura.Invalido("ocorridoEm");
        }

        return evento.TryGetProperty("consentimento", out var objeto)
            ? LerObjeto(objeto, pseudonimizacao)
            : ResultadoDaLeitura.Invalido("consentimento");
    }

    /// <summary>Lê um objeto de consentimento, vindo do evento ou da lista.</summary>
    public static ResultadoDaLeitura LerObjeto(JsonElement objeto, IPseudonimizacao pseudonimizacao)
    {
        ArgumentNullException.ThrowIfNull(pseudonimizacao);
        if (objeto.ValueKind != JsonValueKind.Object)
        {
            return ResultadoDaLeitura.Invalido("consentimento");
        }

        if (Texto(objeto, "consentId") is not { } consentId)
        {
            return ResultadoDaLeitura.Invalido("consentId");
        }

        if (Texto(objeto, "serverOrgId") is not { } textoOrg || !Guid.TryParse(textoOrg, out var serverOrgId))
        {
            return ResultadoDaLeitura.Invalido("serverOrgId");
        }

        if (Texto(objeto, "endpointUriPrefix") is not { } prefixo || !EnderecoAbsoluto(prefixo))
        {
            return ResultadoDaLeitura.Invalido("endpointUriPrefix");
        }

        var estado = Texto(objeto, "estado");
        if (!EstadosDoConsentimento.Valido(estado))
        {
            return ResultadoDaLeitura.Invalido("estado");
        }

        if (Texto(objeto, "tipoDeDocumento") is not ("CPF" or "CNPJ"))
        {
            return ResultadoDaLeitura.Invalido("tipoDeDocumento");
        }

        if (pseudonimizacao.Documento(Texto(objeto, "documento")) is not { } documento)
        {
            return ResultadoDaLeitura.Invalido("documento");
        }

        if (Permissoes(objeto) is not { } permissoes)
        {
            return ResultadoDaLeitura.Invalido("permissoes");
        }

        if (Instante(objeto, "atualizadoEm") is not { } atualizadoEm)
        {
            return ResultadoDaLeitura.Invalido("atualizadoEm");
        }

        DateTimeOffset? expiraEm = null;
        if (Presente(objeto, "expiraEm"))
        {
            expiraEm = Instante(objeto, "expiraEm");
            if (expiraEm is null)
            {
                return ResultadoDaLeitura.Invalido("expiraEm");
            }
        }

        Rejeicao? rejeicao = null;
        if (estado == EstadosDoConsentimento.Rejeitado)
        {
            rejeicao = LerRejeicao(objeto);
            if (rejeicao is null)
            {
                return ResultadoDaLeitura.Invalido("rejection");
            }
        }

        return ResultadoDaLeitura.Ok(new Consentimento
        {
            ConsentId = consentId,
            ServerOrgId = serverOrgId,
            EndpointUriPrefix = prefixo,
            Estado = estado!,
            Permissoes = permissoes,
            ExpiraEm = expiraEm,
            AtualizadoEm = atualizadoEm,
            Rejeicao = rejeicao,
            DocumentHash = documento.Hash,
            VersaoDaChave = documento.Versao,
            Contas = Contas(objeto, pseudonimizacao),
        });
    }

    private static Rejeicao? LerRejeicao(JsonElement objeto)
    {
        if (!objeto.TryGetProperty("rejection", out var rejection) || rejection.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var por = Texto(rejection, "rejectedBy");
        var codigo = rejection.TryGetProperty("reason", out var motivo) && motivo.ValueKind == JsonValueKind.Object
            ? Texto(motivo, "code")
            : null;
        return por is null || codigo is null ? null : new Rejeicao(por, codigo);
    }

    private static List<string>? Permissoes(JsonElement objeto)
    {
        if (!objeto.TryGetProperty("permissoes", out var lista) || lista.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var permissoes = new List<string>(lista.GetArrayLength());
        foreach (var item in lista.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(item.GetString()))
            {
                return null;
            }

            permissoes.Add(item.GetString()!);
        }

        return permissoes;
    }

    /// <summary>As contas com pseudônimo. Uma conta incompleta fica de fora: as contas são opcionais e só servem ao gateway.</summary>
    private static List<ContaDoConsentimento> Contas(JsonElement objeto, IPseudonimizacao pseudonimizacao)
    {
        var contas = new List<ContaDoConsentimento>();
        if (!objeto.TryGetProperty("contas", out var lista) || lista.ValueKind != JsonValueKind.Array)
        {
            return contas;
        }

        foreach (var conta in lista.EnumerateArray())
        {
            if (conta.ValueKind != JsonValueKind.Object || Texto(conta, "accountId") is not { } accountId)
            {
                continue;
            }

            var hash = pseudonimizacao.Conta(
                Texto(conta, "compeCode"), Texto(conta, "branchCode"), Texto(conta, "number"), Texto(conta, "checkDigit"));
            if (hash is not null)
            {
                contas.Add(new ContaDoConsentimento(accountId, hash.Hash));
            }
        }

        return contas;
    }

    private static bool Presente(JsonElement objeto, string campo) =>
        objeto.TryGetProperty(campo, out var valor) && valor.ValueKind != JsonValueKind.Null;

    private static string? Texto(JsonElement objeto, string campo) =>
        objeto.TryGetProperty(campo, out var valor) && valor.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(valor.GetString())
            ? valor.GetString()
            : null;

    private static DateTimeOffset? Instante(JsonElement objeto, string campo) =>
        objeto.TryGetProperty(campo, out var valor) && valor.ValueKind == JsonValueKind.String && valor.TryGetDateTimeOffset(out var instante)
            ? instante
            : null;

    private static bool EnderecoAbsoluto(string texto) =>
        Uri.TryCreate(texto, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);
}
