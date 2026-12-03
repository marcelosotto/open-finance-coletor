using System.Globalization;

namespace OpenFinance.Coletor.Dominio.Coleta;

/// <summary>Uma frase que explica o motivo de um desfecho e a reação do Coletor, com a regra que a decide.</summary>
public sealed record Explicacao(string Frase, string Regra);

/// <summary>
/// As frases do zoom dos erros (RN95): para cada desfecho e código, o que aconteceu e o que o Coletor fez. A tabela de
/// reações é a da <see cref="PoliticaDeDesfecho"/> (UC07).
/// </summary>
public static class ExplicacaoDoErro
{
    private const string Backoff = "reagendou com espera de 5 min, 30 min, 2 h, 6 h e 24 h, e na 5ª falha seguida o fluxo vai para a quarentena";

    public static Explicacao Para(string desfecho, string? codigo)
    {
        switch (desfecho)
        {
            case DesfechoDaColeta.Sucesso:
                return new("A coleta deu certo.", "RN51");
            case DesfechoDaColeta.EmPreparacao:
                return new("O banco ainda prepara a lista de recursos (202 com o corpo vazio, até 5 minutos depois do consentimento). Não é falha: o Coletor pergunta de novo em 30 s a 2 min.", "RN46b");
            case DesfechoDaColeta.SemCota:
                return new("A cota mensal reservada para a coleta ativa naquele endpoint, recurso e cliente acabou. Não é falha: o fluxo volta no mês seguinte.", "RN34");
            case DesfechoDaColeta.LimiteMensal:
                return new("O banco respondeu 423: o limite operacional do mês acabou. Não é falha: o fluxo volta no início do mês seguinte.", "RN37");
            case DesfechoDaColeta.AguardandoRetry:
                return new("O banco respondeu 429 na primeira página. Não é falha: o Coletor espera o Retry-After (60 s sem ele) e tenta de novo.", "RN36");
            case DesfechoDaColeta.RecursoIndisponivelTemporario:
                return new($"O banco respondeu 403 com {codigo ?? CodigosDeErro.RecursoTemporariamenteIndisponivel}: o recurso existe, mas está indisponível por enquanto. Não conta falha: o fluxo volta em 24 h.", "RN53");
            case DesfechoDaColeta.RecursoIndisponivel:
                return new("O banco respondeu 403 com STATUS_RESOURCE_UNAVAILABLE: o recurso não está mais disponível. O fluxo fica bloqueado até a reativação.", "RN53");
            case DesfechoDaColeta.NaoAutorizado:
                return new("O banco respondeu 401 no envelope do Open Finance: o consentimento não vale mais, inclusive revogado. O fluxo fica bloqueado.", "RN52");
            case DesfechoDaColeta.FalhaNoEnvio:
                return new("O banco respondeu, mas os ingestores não aceitaram os eventos no prazo de envio. Não conta falha da transmissora: a janela é coletada de novo em 5 min.", "RN63");
            case DesfechoDaColeta.PaginacaoRecusada:
                return new($"O banco recusou a pagination-key com 422, em vez de gerar uma chave nova como manda a regra oficial. Conta falha: o Coletor {Backoff}.", "RN43");
            case DesfechoDaColeta.ParametroInvalido:
                return new($"O banco recusou um parâmetro da coleta com 422 ({codigo}): defeito do Coletor ou do catálogo, alertado para o time. Conta falha: o Coletor {Backoff}.", "RN54");
            case DesfechoDaColeta.Timeout:
                return new($"O banco não respondeu em 15 s (registrado como 408). O Coletor repetiu a mesma página até 3 vezes e {Backoff}.", "RN44");
        }

        return codigo switch
        {
            "202" => new($"O banco respondeu 202 (lista em preparação) depois dos 5 minutos que a regra oficial dá para preparar a lista. É desvio do banco e conta falha: o Coletor {Backoff}.", "RN46b"),
            LeituraDaPagina.RespostaSemDados => new($"O banco respondeu 200 sem o campo data. Não vale como página: conta falha e o Coletor {Backoff}.", "RN46a"),
            "529" => new($"O banco respondeu 529: passou da própria capacidade. O Coletor reduziu o ritmo naquele banco, repetiu a página até 3 vezes e {Backoff}.", "RN38"),
            "rede" => new($"A chamada não chegou ao banco (erro de rede). O Coletor repetiu a mesma página até 3 vezes e {Backoff}.", "RN44"),
            "teto_da_paginacao" => new($"A paginação passou do teto de 50 minutos e foi encerrada antes do fim. Conta falha: o Coletor recomeça desde a primeira página e {Backoff}.", "RN42"),
            "next_fora_do_formato" => new($"O links.next do banco veio fora do formato e não dá para seguir a paginação. Conta falha: o Coletor {Backoff}.", "RN41"),
            "token_do_proxy_recusado" => new($"O proxy do fornecedor de Open Finance recusou o token duas vezes. Não é o consentimento: confira a credencial do proxy. Conta falha: o Coletor {Backoff}.", "RN50"),
            "consentimento_inativo" => new($"O consentimento não está ativo na base de consentimentos do Coletor. Conta falha: o Coletor {Backoff}.", "RN50"),
            "rota_desconhecida" or "operacao_fora_do_catalogo" => new($"O fluxo não tem rota no catálogo de endpoints ({codigo}): defeito do Coletor ou do catálogo. Conta falha: o Coletor {Backoff}.", "RN91"),
            "403" => new($"O banco respondeu 403 sem um código de recurso conhecido. Conta falha: o Coletor {Backoff}.", "RN53"),
            { } numero when int.TryParse(numero, NumberStyles.None, CultureInfo.InvariantCulture, out var status) && status >= 500 =>
                new($"O banco respondeu {numero}. O Coletor repetiu a mesma página até 3 vezes e {Backoff}.", "RN50"),
            { } outro => new($"O banco respondeu {outro}, um status sem reação própria. Conta falha: o Coletor {Backoff}.", "RN50"),
            null => new($"A coleta terminou sem sucesso. Conta falha: o Coletor {Backoff}.", "RN50"),
        };
    }
}

