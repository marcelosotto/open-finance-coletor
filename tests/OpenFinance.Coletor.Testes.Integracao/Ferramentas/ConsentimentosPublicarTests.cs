extern alias ferramentas;
using System.Text.Json;
using Confluent.Kafka;
using ferramentas::OpenFinance.Coletor.Ferramentas;
using ferramentas::OpenFinance.Coletor.Ferramentas.Comandos;
using OpenFinance.Coletor.Dominio.Consentimentos;
using OpenFinance.Coletor.Testes.Integracao.Infraestrutura;
using Fixtures = OpenFinance.Coletor.Testes.Compartilhado.Coleta.Consentimentos;

namespace OpenFinance.Coletor.Testes.Integracao.Ferramentas;

/// <summary>A ferramenta de consentimentos do ambiente local (T057, FR-024).</summary>
public sealed class ConsentimentosPublicarTests(RedpandaFixture redpanda) : IClassFixture<RedpandaFixture>
{
    [Fact]
    public void Os_eventos_de_exemplo_seguem_o_contrato()
    {
        var eventos = ConsentimentosExemplo.Gerar(Fixtures.Base);

        Assert.Equal(5, eventos.Count);
        Assert.All(eventos, e => Assert.True(LeituraDoConsentimento.LerEvento(Fixtures.Json(e!), Fixtures.Pseudonimizacao()).Valido));
        Assert.Equal("consentimento.revogado", eventos[^1]!["tipo"]!.GetValue<string>());
    }

    [Fact(Timeout = 120_000)]
    public async Task Publica_em_ordem_com_a_chave_e_pula_o_pedido_sem_mostrar_documento()
    {
        var pasta = Directory.CreateTempSubdirectory("consentimentos-");
        var arquivo = Path.Combine(pasta.FullName, "eventos.json");
        var topico = $"consentimentos-{Guid.NewGuid():N}";
        using var saida = new StringWriter();

        Assert.Equal(0, await Roteador.Executar(["consentimentos", "exemplo", "--saida", arquivo], saida));
        Assert.Equal(0, await Roteador.Executar(["consentimentos", "publicar", "--arquivo", arquivo, "--servidores", redpanda.Servidores, "--topico", topico, "--pular", "2"], saida));

        Assert.Contains("pulado  urn:bancoestavel:MARIANA01 consentimento.atualizado", saida.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Fixtures.DocumentoDeMariana, saida.ToString(), StringComparison.Ordinal);
        using var consumidor = new ConsumerBuilder<string, byte[]>(new ConsumerConfig
        {
            BootstrapServers = redpanda.Servidores,
            GroupId = $"teste-{Guid.NewGuid():N}",
            AutoOffsetReset = AutoOffsetReset.Earliest,
        }).Build();
        consumidor.Subscribe(topico);
        var chaves = new List<string>();
        var limite = DateTime.UtcNow.AddSeconds(30);
        while (chaves.Count < 4 && DateTime.UtcNow < limite)
        {
            if (consumidor.Consume(TimeSpan.FromSeconds(1)) is { Message: { } mensagem })
            {
                chaves.Add(mensagem.Key);
                JsonDocument.Parse(mensagem.Value).Dispose();
            }
        }

        consumidor.Close();
        Assert.Equal(4, chaves.Count);
        Assert.Equal(2, chaves.Count(c => c == "urn:bancoestavel:MARIANA01"));
        Assert.Contains("urn:bancoestavel:JOAO0001", chaves);
        Assert.Contains("urn:bancolento:CARLA0001", chaves);
        pasta.Delete(true);
    }

    [Fact]
    public async Task Sem_arquivo_falha_com_a_mensagem()
    {
        using var saida = new StringWriter();

        Assert.Equal(1, await Roteador.Executar(["consentimentos", "publicar"], saida));
        Assert.Contains("falta --arquivo", saida.ToString(), StringComparison.Ordinal);
    }
}
