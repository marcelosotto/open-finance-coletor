using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using OpenFinance.Coletor.Host;

namespace OpenFinance.Coletor.Testes.Unidade.Host;

/// <summary>FR-019 e FR-021: relógio injetável e configuração validada na subida.</summary>
public class ConfiguracaoTests
{
    [Theory]
    [InlineData(null, "localhost:6379", "Coletor:Mongo:Conexao")]
    [InlineData("mongodb://localhost", null, "Coletor:Redis:Conexao")]
    public void Sem_conexao_a_validacao_nomeia_a_chave(string? mongo, string? redis, string chave)
    {
        var app = Montar(("Coletor:Mongo:Conexao", mongo), ("Coletor:Redis:Conexao", redis));

        var erro = Assert.Throws<OptionsValidationException>(() => app.Services.GetRequiredService<IOptions<ColetorOptions>>().Value);
        Assert.Contains(chave, erro.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("coleta", true, false)]
    [InlineData("operacao", false, true)]
    public void Os_papeis_ligam_coleta_e_operacao(string papel, bool coleta, bool operacao)
    {
        var app = Montar(
            ("Coletor:Mongo:Conexao", "mongodb://localhost"),
            ("Coletor:Redis:Conexao", "localhost:6379"),
            ("Coletor:Papeis:0", papel),
            ("Coletor:Kafka:Servidores", "localhost:19192"),
            ("Coletor:Consentimentos:Lista:Url", "http://lista.exemplo/admin/proxy/consentimentos"),
            ("Coletor:Operacao:Token", "token-de-teste"));

        var opcoes = app.Services.GetRequiredService<IOptions<ColetorOptions>>().Value;
        Assert.Equal(coleta, opcoes.TemPapel("coleta"));
        Assert.Equal(operacao, opcoes.TemPapel("operacao"));
    }

    [Fact]
    public void O_papel_operacao_sem_token_nao_sobe()
    {
        var erro = Assert.Throws<OptionsValidationException>(() => Montar(
            ("Coletor:Mongo:Conexao", "mongodb://localhost"),
            ("Coletor:Redis:Conexao", "localhost:6379"),
            ("Coletor:Papeis:0", "operacao")));

        Assert.Contains("Coletor:Operacao:Token", erro.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Por_padrao_os_dois_papeis_estao_ligados()
    {
        var opcoes = new ColetorOptions();

        Assert.True(opcoes.TemPapel("coleta") && opcoes.TemPapel("operacao"));
    }

    [Fact]
    public void Papel_desconhecido_e_recusado()
    {
        var app = Montar(("Coletor:Mongo:Conexao", "mongodb://localhost"), ("Coletor:Redis:Conexao", "localhost:6379"), ("Coletor:Papeis:0", "outro"));

        var erro = Assert.Throws<OptionsValidationException>(() => app.Services.GetRequiredService<IOptions<ColetorOptions>>().Value);
        Assert.Contains("papel desconhecido: outro", erro.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void O_relogio_e_o_do_sistema_e_pode_ser_trocado()
    {
        var app = Montar(("Coletor:Mongo:Conexao", "mongodb://localhost"), ("Coletor:Redis:Conexao", "localhost:6379"));
        Assert.Same(TimeProvider.System, app.Services.GetRequiredService<TimeProvider>());

        var falso = new FakeTimeProvider(new DateTimeOffset(2026, 11, 24, 10, 0, 0, TimeSpan.Zero));
        var servicos = new ServiceCollection().AddSingleton(TimeProvider.System).AddSingleton<TimeProvider>(falso).BuildServiceProvider();
        Assert.Equal(2026, servicos.GetRequiredService<TimeProvider>().GetUtcNow().Year);
    }

    private static WebApplication Montar(params (string Chave, string? Valor)[] valores)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection(valores.Where(v => v.Valor is not null).Select(v => KeyValuePair.Create(v.Chave, v.Valor)));

        return Composicao.Montar(builder);
    }
}
