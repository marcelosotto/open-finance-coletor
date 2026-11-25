using OpenFinance.Coletor.Dominio.Agendamento;
using OpenFinance.Coletor.Dominio.Consentimentos;

namespace OpenFinance.Coletor.Dominio.Fluxos;

/// <summary>Um fluxo ligado na configuração, com a periodicidade dele.</summary>
public sealed record FluxoLigado(string Familia, string Fluxo, string Periodicidade)
{
    public string Chave => $"{Familia}:{Fluxo}";
}

/// <summary>
/// Os fluxos ligados e a periodicidade de cada um (RN12, FR-012). O fluxo <c>recursos</c> não é configurável: só a
/// periodicidade dele muda.
/// </summary>
public sealed record ConfiguracaoDeFluxos
{
    public required IReadOnlyList<FluxoLigado> Ligados { get; init; }

    public string PeriodicidadeDeRecursos { get; init; } = Familias.FluxoDeRecursos.PeriodicidadePadrao;

    /// <summary>As versões de endpoint desligadas para a coleta ativa, como <c>accounts:v1</c> (RN92). O gateway não muda.</summary>
    public IReadOnlyList<string> VersoesDesligadas { get; init; } = [];

    /// <summary>Se a versão da API está desligada para a coleta (RN92).</summary>
    public bool VersaoDesligada(string api, string versaoNaUrl)
    {
        var chave = $"{api}:{versaoNaUrl}";
        for (var i = 0; i < VersoesDesligadas.Count; i++)
        {
            if (string.Equals(VersoesDesligadas[i], chave, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A tabela da RN12, toda ligada, com as periodicidades padrão.</summary>
    public static ConfiguracaoDeFluxos Padrao()
    {
        var ligados = new List<FluxoLigado>(Familias.Tabela.Count);
        for (var i = 0; i < Familias.Tabela.Count; i++)
        {
            var f = Familias.Tabela[i];
            ligados.Add(new FluxoLigado(f.Familia, f.Fluxo, f.PeriodicidadePadrao));
        }

        return new ConfiguracaoDeFluxos { Ligados = ligados };
    }

    /// <summary>O fluxo ligado pela família e pelo nome, ou nulo se estiver desligado.</summary>
    public FluxoLigado? Ligado(string familia, string fluxo)
    {
        for (var i = 0; i < Ligados.Count; i++)
        {
            if (Ligados[i].Familia == familia && Ligados[i].Fluxo == fluxo)
            {
                return Ligados[i];
            }
        }

        return null;
    }

    /// <summary>Os problemas desta configuração, com o fluxo nomeado. Vazio quando serve.</summary>
    public IReadOnlyList<string> Validar()
    {
        var falhas = new List<string>();
        var vistos = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < Ligados.Count; i++)
        {
            var ligado = Ligados[i];
            if (ligado.Familia == Familias.Recursos)
            {
                falhas.Add("o fluxo recursos não se liga nem se desliga: ele existe sempre (FR-010). Use PeriodicidadeDeRecursos.");
            }
            else if (Familias.Fluxo(ligado.Familia, ligado.Fluxo) is null)
            {
                falhas.Add($"o fluxo {ligado.Chave} não está na tabela de fluxos (RN12).");
            }

            if (!Vencimento.Valida(ligado.Periodicidade))
            {
                falhas.Add($"a periodicidade de {ligado.Chave} é inválida: use P{{n}}D ou P{{n}}M.");
            }

            if (!vistos.Add(ligado.Chave))
            {
                falhas.Add($"o fluxo {ligado.Chave} está repetido.");
            }
        }

        if (!Vencimento.Valida(PeriodicidadeDeRecursos))
        {
            falhas.Add("a periodicidade do fluxo recursos é inválida: use P{n}D ou P{n}M.");
        }

        for (var i = 0; i < VersoesDesligadas.Count; i++)
        {
            if (!FormatoDaVersao(VersoesDesligadas[i]))
            {
                falhas.Add($"a versão desligada {VersoesDesligadas[i]} é inválida: use api:vN, como accounts:v1 (RN92).");
            }
        }

        return falhas;
    }

    private static bool FormatoDaVersao(string? texto)
    {
        var separador = texto?.IndexOf(':', StringComparison.Ordinal) ?? -1;
        if (separador <= 0 || separador + 2 >= texto!.Length || texto[separador + 1] != 'v')
        {
            return false;
        }

        for (var i = separador + 2; i < texto.Length; i++)
        {
            if (!char.IsAsciiDigit(texto[i]))
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>
/// Os fluxos que devem existir para um consentimento: o fluxo <c>recursos</c> e, para cada recurso de uma família
/// permitida, um fluxo por fluxo ligado (FR-010, FR-011, RN11).
/// </summary>
public static class PlanoDeFluxos
{
    /// <summary>
    /// O plano do consentimento. Sem <paramref name="recursos"/>, só o fluxo <c>recursos</c>. Dados Cadastrais e tipos
    /// fora da tabela não geram fluxo.
    /// </summary>
    public static IReadOnlyList<FluxoDesejado> Calcular(Consentimento consentimento, IReadOnlyList<RecursoDaApi>? recursos, ConfiguracaoDeFluxos configuracao)
    {
        ArgumentNullException.ThrowIfNull(consentimento);
        ArgumentNullException.ThrowIfNull(configuracao);
        var plano = new List<FluxoDesejado>();
        var autorizado = consentimento.Estado == EstadosDoConsentimento.Autorizado;
        var transmissora = consentimento.ServerOrgId.ToString("D");
        if (autorizado && consentimento.Permissoes.Contains(Familias.PermissaoDeRecursos))
        {
            plano.Add(new FluxoDesejado
            {
                Transmissora = transmissora,
                ConsentId = consentimento.ConsentId,
                Familia = Familias.Recursos,
                ResourceId = consentimento.ConsentId,
                Fluxo = Familias.Recursos,
                Estado = EstadosDoFluxo.Ativo,
                ConsentimentoAutorizado = true,
                ExpiraEm = consentimento.ExpiraEm,
                RecursoDisponivel = true,
                Periodicidade = configuracao.PeriodicidadeDeRecursos,
            });
        }

        if (recursos is null)
        {
            return plano;
        }

        for (var i = 0; i < recursos.Count; i++)
        {
            var recurso = recursos[i];
            if (Familias.DoTipo(recurso.Tipo) is not { } familia || !Familias.Permitida(familia, consentimento.Permissoes))
            {
                continue;
            }

            for (var j = 0; j < configuracao.Ligados.Count; j++)
            {
                var ligado = configuracao.Ligados[j];
                if (ligado.Familia != familia || Familias.Fluxo(familia, ligado.Fluxo) is not { } daTabela
                    || !consentimento.Permissoes.Contains(daTabela.Permissao))
                {
                    continue;
                }

                plano.Add(new FluxoDesejado
                {
                    Transmissora = transmissora,
                    ConsentId = consentimento.ConsentId,
                    Familia = familia,
                    ResourceId = recurso.ResourceId,
                    Fluxo = ligado.Fluxo,
                    Estado = EstadosDoFluxo.Ativo,
                    ConsentimentoAutorizado = autorizado,
                    ExpiraEm = consentimento.ExpiraEm,
                    RecursoDisponivel = recurso.EstaDisponivel,
                    StatusDoRecurso = recurso.Status,
                    Periodicidade = ligado.Periodicidade,
                });
            }
        }

        return plano;
    }
}
