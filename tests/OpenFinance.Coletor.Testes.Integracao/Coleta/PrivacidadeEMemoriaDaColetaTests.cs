using System.Text.Json;
using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Testes.Compartilhado.Coleta;
using OpenFinance.Coletor.Testes.Integracao.Infraestrutura;
using Fixtures = OpenFinance.Coletor.Testes.Compartilhado.Coleta.Consentimentos;

namespace OpenFinance.Coletor.Testes.Integracao.Coleta;

/// <summary>
/// A memória é medida no processo inteiro: este teste roda sozinho, sem os outros em paralelo, para a medida ser só dele.
/// </summary>
[CollectionDefinition(nameof(SemParalelismo), DisableParallelization = true)]
public sealed class SemParalelismo;

/// <summary>Privacidade (T030, SC-005) e memória (T031, SC-004) da coleta ativa.</summary>
[Collection(nameof(SemParalelismo))]
public sealed class PrivacidadeEMemoriaDaColetaTests(ContainersFixture containers)
{
    [Fact]
    public async Task Depois_de_uma_coleta_nenhum_documento_conta_ou_token_em_claro()
    {
        var logs = new LogsEmMemoria();
        await using var ambiente = await AmbienteDaColetaAtiva.CriarAsync(containers.ConexaoDoMongo, containers.ConexaoDoRedis, logs);
        await ambiente.Execucao.ExecutarAsync(ambiente.Transacoes(), CancellationToken.None);
        ambiente.Banco.Falhar(1, new FalhaProgramada(401), new FalhaProgramada(401));
        await ambiente.Execucao.ExecutarAsync(ambiente.Transacoes(), CancellationToken.None);

        var saidas = new List<string>();
        saidas.AddRange(ambiente.Envio.Eventos.Select(e => JsonSerializer.Serialize<object>(e)));
        saidas.AddRange(ambiente.BaseDeTransacoes.Paginas.Select(p => $"{p.DocumentHash} {p.ResourceId} {System.Text.Encoding.UTF8.GetString(p.Corpo.Span)}"));
        saidas.AddRange(logs.Linhas);
        foreach (var nome in await (await ambiente.Coleta.Banco.ListCollectionNamesAsync()).ToListAsync())
        {
            saidas.AddRange((await ambiente.Coleta.Banco.GetCollection<BsonDocument>(nome).Find(FilterDefinition<BsonDocument>.Empty).ToListAsync()).Select(d => d.ToJson()));
        }

        var servidor = ambiente.Redis.GetServer(ambiente.Redis.GetEndPoints()[0]);
        foreach (var chave in servidor.Keys(pattern: $"*{ambiente.Transmissora}*"))
        {
            saidas.Add(chave.ToString());
            if (await ambiente.Redis.GetDatabase().KeyTypeAsync(chave) == StackExchange.Redis.RedisType.Hash)
            {
                saidas.AddRange((await ambiente.Redis.GetDatabase().HashGetAllAsync(chave)).Select(h => $"{h.Name}={h.Value}"));
            }
        }

        Assert.NotEmpty(saidas);
        foreach (var valor in new[] { Fixtures.DocumentoDeMariana, Fixtures.ContaDeMariana, "token-do-proxy-local" })
        {
            Assert.DoesNotContain(saidas, s => s.Contains(valor, StringComparison.Ordinal));
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task Cem_paginas_nao_aumentam_a_memoria_da_instancia()
    {
        await using var ambiente = await AmbienteDaColetaAtiva.CriarAsync(containers.ConexaoDoMongo, containers.ConexaoDoRedis);
        ambiente.Envio.Guardar = false;
        ambiente.BaseDeTransacoes.Ligada = false;
        ambiente.Opcoes.Aceite.Prazo = TimeSpan.FromMilliseconds(50);

        ambiente.Banco.Registros = 10_000;
        await ambiente.Execucao.ExecutarAsync(ambiente.Transacoes(DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1)), CancellationToken.None);
        var depoisDeDez = MemoriaRetida();

        ambiente.Banco.Registros = 100_000;
        await ambiente.Execucao.ExecutarAsync(ambiente.Transacoes(DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1)), CancellationToken.None);
        var depoisDeCem = MemoriaRetida();

        Assert.Equal(110, ambiente.Banco.Recebidas.Count);
        Assert.True(depoisDeCem - depoisDeDez < 20 * 1024 * 1024, $"a memória retida cresceu {(depoisDeCem - depoisDeDez) / 1024 / 1024} MB entre 10 e 100 páginas (SC-004).");
    }

    private static long MemoriaRetida()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        return GC.GetTotalMemory(forceFullCollection: true);
    }
}
