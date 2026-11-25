using OpenFinance.Coletor.Captura.Envio;
using OpenFinance.Coletor.Captura.Envio.Dominio;
using OpenFinance.Coletor.Contrato;
using OpenFinance.Coletor.Contrato.Eventos;

namespace OpenFinance.Coletor.Testes.Unidade.Envio;

/// <summary>T027: o lote fecha em 5.000, 5 MB ou 1 s; um eventType por lote (US2, cenário 2).</summary>
public class MontagemDoLoteTests
{
    private static readonly LimitesDoLote Limites = new(5_000, 5 * 1024 * 1024);

    [Fact]
    public void Sem_candidatos_o_lote_e_vazio_e_nao_sai()
    {
        Assert.Empty(MontagemDoLote.Montar([], Limites));
        Assert.False(MontagemDoLote.DeveEnviar([], Limites, Itens.Zero, TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void Fecha_em_5000_eventos()
    {
        var lote = MontagemDoLote.Montar(Itens.Varios(6_000, bytes: 10), Limites);
        Assert.Equal(5_000, lote.Count);
        Assert.True(MontagemDoLote.DeveEnviar(lote, Limites, Itens.Zero, TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void Fecha_em_5_mb()
    {
        var lote = MontagemDoLote.Montar(Itens.Varios(20, bytes: 1024 * 1024), Limites);
        Assert.Equal(4, lote.Count);
        Assert.False(MontagemDoLote.DeveEnviar(lote, Limites, Itens.Zero, TimeSpan.FromSeconds(1)));
        Assert.True(MontagemDoLote.DeveEnviar(lote, Limites, Itens.Zero, TimeSpan.FromSeconds(1), candidatosDoMesmoTipo: 20));
        Assert.False(MontagemDoLote.DeveEnviar(lote, Limites, Itens.Zero, TimeSpan.FromSeconds(1), candidatosDoMesmoTipo: 4));
        var cheio = MontagemDoLote.Montar(Itens.Varios(2, bytes: (5 * 1024 * 1024) - 1), new LimitesDoLote(5_000, 5 * 1024 * 1024));
        Assert.True(MontagemDoLote.DeveEnviar(cheio, Limites, Itens.Zero, TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void Fecha_com_1_s_desde_o_primeiro()
    {
        var lote = MontagemDoLote.Montar(Itens.Varios(3), Limites);
        Assert.False(MontagemDoLote.DeveEnviar(lote, Limites, Itens.Zero.AddMilliseconds(999), TimeSpan.FromSeconds(1)));
        Assert.True(MontagemDoLote.DeveEnviar(lote, Limites, Itens.Zero.AddSeconds(1), TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void Um_evento_maior_que_o_limite_vai_sozinho()
    {
        var grande = Itens.Item(bytes: 6 * 1024 * 1024);
        var lote = MontagemDoLote.Montar([grande, Itens.Item()], Limites);
        Assert.Same(grande, Assert.Single(lote));
    }

    [Fact]
    public void Separa_por_event_type_mantendo_a_ordem()
    {
        var a = Itens.Item(eventType: "resposta.capturada");
        var b = Itens.Item(eventType: "paginacao.concluida");
        var c = Itens.Item(eventType: "resposta.capturada");
        Assert.Equal(new[] { a, c }, MontagemDoLote.Montar([a, b, c], Limites));
    }
}

/// <summary>T028: espera entre base/2 e base, Retry-After e o prazo (RN63, research R8, SC-008).</summary>
public class PoliticaDeRepeticaoTests
{
    private static readonly TimeSpan Base = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan Teto = TimeSpan.FromSeconds(60);

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 4)]
    [InlineData(7, 60)]
    [InlineData(40, 60)]
    public void A_espera_fica_entre_metade_e_a_base(int tentativa, int baseEmSegundos)
    {
        var minima = PoliticaDeRepeticao.Espera(tentativa, Base, Teto, 0);
        var maxima = PoliticaDeRepeticao.Espera(tentativa, Base, Teto, 0.999999);
        Assert.Equal(TimeSpan.FromSeconds(baseEmSegundos / 2.0), minima);
        Assert.True(maxima <= TimeSpan.FromSeconds(baseEmSegundos) && maxima > minima);
    }

    [Fact]
    public void Retry_after_maior_vale_sem_o_teto_e_menor_nao_reduz()
    {
        Assert.Equal(TimeSpan.FromSeconds(120), PoliticaDeRepeticao.Espera(1, Base, Teto, 0.5, TimeSpan.FromSeconds(120)));
        Assert.Equal(TimeSpan.FromSeconds(3), PoliticaDeRepeticao.Espera(3, Base, Teto, 0.5, TimeSpan.FromMilliseconds(10)));
    }

    [Fact]
    public void Retry_after_em_segundos_ou_data()
    {
        var agora = Itens.Zero;
        Assert.Equal(TimeSpan.FromSeconds(10), PoliticaDeRepeticao.LerRetryAfter(TimeSpan.FromSeconds(10), null, agora));
        Assert.Equal(TimeSpan.FromSeconds(30), PoliticaDeRepeticao.LerRetryAfter(null, agora.AddSeconds(30), agora));
        Assert.Equal(TimeSpan.Zero, PoliticaDeRepeticao.LerRetryAfter(null, agora.AddSeconds(-30), agora));
        Assert.Equal(TimeSpan.Zero, PoliticaDeRepeticao.LerRetryAfter(TimeSpan.FromSeconds(-1), null, agora));
        Assert.Null(PoliticaDeRepeticao.LerRetryAfter(null, null, agora));
    }

    [Fact]
    public void Nenhuma_tentativa_depois_do_prazo()
    {
        var prazo = Itens.Zero.AddMinutes(15);
        Assert.Equal(Itens.Zero.AddMinutes(14), PoliticaDeRepeticao.ProximaTentativa(Itens.Zero.AddMinutes(13), TimeSpan.FromMinutes(1), prazo));
        Assert.Null(PoliticaDeRepeticao.ProximaTentativa(Itens.Zero.AddMinutes(14), TimeSpan.FromMinutes(1), prazo));
    }

    [Fact]
    public void Em_15_minutos_de_falha_seguida_ha_menos_de_30_tentativas()
    {
        var sorteio = new Random(42);
        var decorrido = TimeSpan.Zero;
        var tentativas = 0;
        while (decorrido < TimeSpan.FromMinutes(15))
        {
            tentativas++;
            decorrido += PoliticaDeRepeticao.Espera(tentativas, Base, Teto, sorteio.NextDouble());
        }

        Assert.InRange(tentativas, 15, 29);
    }

    [Fact]
    public void Argumentos_invalidos_sao_recusados()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PoliticaDeRepeticao.Espera(0, Base, Teto, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => PoliticaDeRepeticao.Espera(1, Base, Teto, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => PoliticaDeRepeticao.Espera(1, Base, Teto, -0.1));
    }
}

/// <summary>T029: uma linha por item da tabela do research R9 (FR-013 a FR-017, D19).</summary>
public class LeituraDaRespostaTests
{
    private static ClassificacaoDaResposta Classificar(int? status, IReadOnlyList<Recusa>? recusas = null, TimeSpan? retryAfter = null, int lote = 10) =>
        LeituraDaResposta.Classificar(new RespostaHttp(status, retryAfter, recusas is null ? null : new RespostaDoIngestor(recusas)), lote);

    [Fact]
    public void Aceitos_inteiros() =>
        Assert.IsType<ClassificacaoDaResposta.AceitoInteiro>(Classificar(202));

    [Fact]
    public void Aceito_sem_lista_vazia() =>
        Assert.IsType<ClassificacaoDaResposta.AceitoInteiro>(Classificar(202, []));

    [Theory]
    [InlineData(202)]
    [InlineData(400)]
    public void Aceite_parcial_com_a_lista(int status)
    {
        var parcial = Assert.IsType<ClassificacaoDaResposta.AceiteParcial>(Classificar(status, [new Recusa(1, "a"), new Recusa(3, "b")]));
        Assert.Equal([1, 3], parcial.Recusados.Select(r => r.Index).ToArray());
    }

    [Fact]
    public void Quatrocentos_sem_lista_e_lote_invalido()
    {
        Assert.IsType<ClassificacaoDaResposta.LoteInvalido>(Classificar(400));
        Assert.IsType<ClassificacaoDaResposta.LoteInvalido>(Classificar(400, []));
    }

    [Fact]
    public void Quatrocentos_e_um_e_credencial() =>
        Assert.IsType<ClassificacaoDaResposta.Credencial>(Classificar(401));

    [Fact]
    public void Quatrocentos_e_treze_divide() =>
        Assert.IsType<ClassificacaoDaResposta.Dividir>(Classificar(413));

    [Theory]
    [InlineData(429)]
    [InlineData(503)]
    [InlineData(500)]
    [InlineData(502)]
    public void Indisponivel_repete_sem_erro_logado(int status)
    {
        var repetir = Assert.IsType<ClassificacaoDaResposta.Repetir>(Classificar(status, retryAfter: TimeSpan.FromSeconds(10)));
        Assert.Equal(TimeSpan.FromSeconds(10), repetir.RetryAfter);
        Assert.Null(repetir.Erro);
    }

    [Fact]
    public void Falha_de_rede_ou_timeout_repete_com_erro()
    {
        var repetir = Assert.IsType<ClassificacaoDaResposta.Repetir>(LeituraDaResposta.Classificar(RespostaHttp.FalhaDeRede, 10));
        Assert.NotNull(repetir.Erro);
    }

    [Theory]
    [InlineData(403)]
    [InlineData(404)]
    [InlineData(405)]
    [InlineData(302)]
    public void Resposta_nao_esperada_repete_com_o_erro_logado(int status)
    {
        var repetir = Assert.IsType<ClassificacaoDaResposta.Repetir>(Classificar(status));
        Assert.Contains(status.ToString(System.Globalization.CultureInfo.InvariantCulture), repetir.Erro, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(-1)]
    public void Posicao_fora_do_lote_repete(int posicao) =>
        Assert.NotNull(Assert.IsType<ClassificacaoDaResposta.Repetir>(Classificar(202, [new Recusa(posicao, "x")], lote: 10)).Erro);

    [Fact]
    public void Posicao_repetida_repete() =>
        Assert.IsType<ClassificacaoDaResposta.Repetir>(Classificar(400, [new Recusa(1, "x"), new Recusa(1, "y")]));
}

/// <summary>T030: 413 divide ao meio, na ordem (FR-016).</summary>
public class DivisaoDoLoteTests
{
    [Fact]
    public void Mil_viram_dois_de_quinhentos_na_ordem()
    {
        var lote = Itens.Varios(1_000);
        var (primeira, segunda) = DivisaoDoLote.Dividir(lote)!.Value;
        Assert.Equal(500, primeira.Count);
        Assert.Equal(500, segunda.Count);
        Assert.Equal(lote, primeira.Concat(segunda));
    }

    [Fact]
    public void Um_evento_nao_se_divide()
    {
        Assert.Null(DivisaoDoLote.Dividir(Itens.Varios(1)));
        Assert.Null(DivisaoDoLote.Dividir([]));
    }

    [Fact]
    public void Lote_impar_fica_com_a_maior_parte_no_fim()
    {
        var (primeira, segunda) = DivisaoDoLote.Dividir(Itens.Varios(3))!.Value;
        Assert.Single(primeira);
        Assert.Equal(2, segunda.Count);
    }
}

/// <summary>T031: ordem por paginação (FR-011, research R6).</summary>
public class OrdemPorPaginacaoTests
{
    [Fact]
    public void Com_uma_pagina_em_voo_a_seguinte_espera_e_outra_paginacao_segue()
    {
        var p3 = Itens.Item("c-1");
        var outra = Itens.Item("c-2");
        var liberados = OrdemPorPaginacao.Liberados([p3, outra], new HashSet<string> { "c-1" });
        Assert.Equal(new[] { outra }, liberados);
    }

    [Fact]
    public void Sem_nada_em_voo_sai_so_a_primeira_de_cada_paginacao()
    {
        var p1 = Itens.Item("c-1");
        var p2 = Itens.Item("c-1");
        var q1 = Itens.Item("c-2");
        Assert.Equal(new[] { p1, q1 }, OrdemPorPaginacao.Liberados([p1, p2, q1], new HashSet<string>()));
    }

    [Fact]
    public void Sem_correlation_id_nunca_espera()
    {
        var a = Itens.Item();
        var b = Itens.Item();
        Assert.Equal(new[] { a, b }, OrdemPorPaginacao.Liberados([a, b], new HashSet<string> { "c-1" }));
    }
}

/// <summary>O destino de cada tipo (FR-007, RN60).</summary>
public class RoteamentoTests
{
    [Theory]
    [InlineData(TiposDeEvento.ChamadaCapturada, Destino.ValidadorPcm)]
    [InlineData(TiposDeEvento.RespostaCapturada, Destino.ValidadorMqd)]
    [InlineData(TiposDeEvento.PaginacaoConcluida, Destino.ValidadorMqd)]
    public void Cada_tipo_vai_ao_seu_destino(string eventType, Destino destino) =>
        Assert.Equal(destino, Roteamento.DestinoDe(eventType));

    [Fact]
    public void Tipo_desconhecido_e_recusado() =>
        Assert.Throws<ArgumentException>(() => Roteamento.DestinoDe("outro"));
}
