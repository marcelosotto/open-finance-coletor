using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using Microsoft.OpenApi.Reader;
using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta.Configuracao;
using OpenFinance.Coletor.Coleta.Consentimentos;
using OpenFinance.Coletor.Coleta.Saude;
using OpenFinance.Coletor.Dominio.Consentimentos;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Infra.Fluxos;
using OpenFinance.Coletor.Infra.Saude;
using OpenFinance.Coletor.Operacao.Api;
using OpenFinance.Coletor.Testes.Integracao.Infraestrutura;

namespace OpenFinance.Coletor.Testes.Integracao.Operacao;

/// <summary>As regras comuns e o contrato (US1, T011, T012).</summary>
public sealed class RegrasComunsTests(ContainersFixture containers)
{
    [Fact]
    public async Task Sem_token_a_api_e_o_swagger_respondem_401_e_a_orquestracao_entra()
    {
        await using var ambiente = new AmbienteDaApi(containers);
        using var semToken = ambiente.SemToken();

        foreach (var rota in new[] { "/api/v1/saude", "/api/v1/alertas", "/api/v1/fluxos/resumo", "/swagger/index.html", ContratoDaApi.Caminho })
        {
            var resposta = await semToken.GetAsync(new Uri(rota, UriKind.Relative), TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
            Assert.Equal("application/problem+json", resposta.Content.Headers.ContentType?.MediaType);
        }

        semToken.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "token-errado");
        Assert.Equal(HttpStatusCode.Unauthorized, (await semToken.GetAsync(new Uri("/api/v1/alertas", UriKind.Relative), TestContext.Current.CancellationToken)).StatusCode);

        var pronto = await ambiente.SemToken().GetAsync(new Uri("/saude/pronto", UriKind.Relative), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, pronto.StatusCode);
    }

    [Fact]
    public async Task O_correlation_id_e_gerado_ou_devolvido()
    {
        await using var ambiente = new AmbienteDaApi(containers);

        var gerado = await ambiente.GetAsync("/api/v1/alertas");
        Assert.Equal(200, gerado.Status);
        Assert.True(Guid.TryParse(gerado.Resposta.Headers.GetValues("X-Correlation-Id").Single(), out _));

        var pedido = AmbienteDaApi.Pedido(HttpMethod.Get, "/api/v1/alertas", motivo: null);
        pedido.Headers.Add("X-Correlation-Id", "c-123");
        var devolvido = await ambiente.EnviarAsync(pedido);
        Assert.Equal("c-123", devolvido.Resposta.Headers.GetValues("X-Correlation-Id").Single());
    }

    [Fact]
    public async Task O_swagger_serve_o_contrato_do_repositorio()
    {
        await using var ambiente = new AmbienteDaApi(containers);

        var yaml = await ambiente.Cliente.GetStringAsync(new Uri(ContratoDaApi.Caminho, UriKind.Relative), TestContext.Current.CancellationToken);
        var pagina = await ambiente.Cliente.GetAsync(new Uri("/swagger/index.html", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Contains("openapi: 3.1.0", yaml, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, pagina.StatusCode);
    }

    [Fact]
    public async Task As_rotas_do_servico_batem_com_o_contrato()
    {
        await using var ambiente = new AmbienteDaApi(containers);
        var configuracao = new OpenApiReaderSettings();
        configuracao.AddYamlReader();
        var leitura = OpenApiDocument.Parse(ContratoDaApi.Yaml(), "yaml", configuracao);
        var doContrato = leitura.Document!.Paths
            .SelectMany(p => p.Value.Operations!.Keys.Select(m => $"{m.Method.ToUpperInvariant()} {p.Key}"))
            .ToHashSet(StringComparer.Ordinal);
        var doServico = ambiente.Servicos.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText is { } r && (r.StartsWith("/api/v1", StringComparison.Ordinal) || r.StartsWith("/saude", StringComparison.Ordinal)))
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? []).Select(m => $"{m} {e.RoutePattern.RawText}"))
            .ToHashSet(StringComparer.Ordinal);

        Assert.Empty(doContrato.Except(doServico));
        Assert.Empty(doServico.Except(doContrato));
    }

    [Fact]
    public async Task Escrita_sem_usuario_ou_sem_motivo_e_recusada()
    {
        await using var ambiente = new AmbienteDaApi(containers);

        var semMotivo = await ambiente.EnviarAsync(AmbienteDaApi.Pedido(HttpMethod.Put, "/api/v1/configuracao/cota", "{}", motivo: null, ifMatch: "\"1\""));
        Assert.Equal(422, semMotivo.Status);
        Assert.Contains(semMotivo.Corpo!["errors"]!.AsArray(), e => e!["campo"]!.GetValue<string>() == "X-Motivo");
        Assert.NotNull(semMotivo.Corpo!["correlationId"]);

        var curto = await ambiente.EnviarAsync(AmbienteDaApi.Pedido(HttpMethod.Put, "/api/v1/configuracao/cota", "{}", motivo: "curto", ifMatch: "\"1\""));
        Assert.Equal(422, curto.Status);

        var pedido = AmbienteDaApi.Pedido(HttpMethod.Post, "/api/v1/transmissoras", "{}");
        pedido.Headers.Remove("X-Usuario");
        using var semUsuario = ambiente.SemToken();
        semUsuario.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", AmbienteDaApi.Token);
        var resposta = await semUsuario.SendAsync(pedido, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, resposta.StatusCode);
        Assert.Contains("X-Usuario", await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Limite_e_cursor_invalidos_sao_recusados()
    {
        await using var ambiente = new AmbienteDaApi(containers);

        Assert.Equal(422, (await ambiente.GetAsync("/api/v1/transmissoras?limite=0")).Status);
        Assert.Equal(422, (await ambiente.GetAsync("/api/v1/transmissoras?limite=501")).Status);
        Assert.Equal(422, (await ambiente.GetAsync("/api/v1/transmissoras?cursor=lixo")).Status);
        Assert.Equal(422, (await ambiente.GetAsync("/api/v1/alertas?nivel=roxo")).Status);
        Assert.Equal(422, (await ambiente.GetAsync("/api/v1/alertas?estado=talvez")).Status);
    }
}

/// <summary>A consulta de consentimentos (US2, T014).</summary>
public sealed class ConsultaDeConsentimentosTests(ContainersFixture containers)
{
    [Fact]
    public async Task Pelo_pseudonimo_em_duas_versoes_vem_o_consentimento_com_recursos_e_fluxos()
    {
        await using var ambiente = new AmbienteDaApi(containers);
        await ambiente.ConsentimentoAsync("c-mariana", AmbienteDaApi.BancoEstavel, AmbienteDaApi.Hash('a'), "1");
        await ambiente.ConsentimentoAsync("c-mariana-nova", AmbienteDaApi.BancoEstavel, AmbienteDaApi.Hash('b'), "2");
        await ambiente.ConsentimentoAsync("c-outra", AmbienteDaApi.BancoEstavel, AmbienteDaApi.Hash('a'), "2");
        await ambiente.FluxoAsync("f-1", AmbienteDaApi.BancoEstavel, "c-mariana", "ativo", DateTime.UtcNow.AddMinutes(-30));
        await ambiente.Banco.GetCollection<BsonDocument>("transmissoras").InsertOneAsync(
            new BsonDocument { ["_id"] = AmbienteDaApi.BancoEstavel, ["nome"] = "Banco Estável", ["ativa"] = true, ["versao"] = 1L },
            cancellationToken: TestContext.Current.CancellationToken);

        var corpo = $$"""{"documentHashes":[{"hash":"{{AmbienteDaApi.Hash('a')}}","hmacKeyVersion":"1"},{"hash":"{{AmbienteDaApi.Hash('b')}}","hmacKeyVersion":"2"}]}""";
        var resposta = await ambiente.EnviarAsync(AmbienteDaApi.Pedido(HttpMethod.Post, "/api/v1/consentimentos/consultas", corpo, motivo: null));

        Assert.Equal(200, resposta.Status);
        var itens = resposta.Corpo!["itens"]!.AsArray();
        Assert.Equal(["c-mariana", "c-mariana-nova"], itens.Select(i => i!["consentId"]!.GetValue<string>()));
        var mariana = itens[0]!;
        Assert.Equal("Banco Estável", mariana["transmissora"]!["nome"]!.GetValue<string>());
        Assert.Equal("AUTHORISED", mariana["status"]!.GetValue<string>());
        Assert.Equal("ACCOUNT", mariana["recursos"]![0]!["type"]!.GetValue<string>());
        var fluxo = mariana["fluxos"]![0]!;
        Assert.Equal("f-1", fluxo["fluxoId"]!.GetValue<string>());
        Assert.Equal("2026-11-25", fluxo["dataCoberta"]!.GetValue<string>());
        Assert.InRange(fluxo["atrasoMinutos"]!.GetValue<int>(), 29, 31);
        Assert.Null(fluxo["motivo"]);
        Assert.Null(resposta.Corpo!["proximoCursor"]);
        Assert.DoesNotContain(ambiente.Logs.Registros, r => r.Mensagem.Contains(AmbienteDaApi.Hash('a'), StringComparison.Ordinal));
    }

    [Fact]
    public async Task O_consentimento_com_todas_as_familias_traz_um_fluxo_de_cada_familia()
    {
        await using var ambiente = new AmbienteDaApi(containers);
        (string Tipo, string Id)[] recursos =
        [
            ("ACCOUNT", "conta-1"), ("CREDIT_CARD_ACCOUNT", "cartao-1"), ("LOAN", "emprestimo-1"), ("FINANCING", "financiamento-1"),
            ("UNARRANGED_ACCOUNT_OVERDRAFT", "adiantamento-1"), ("INVOICE_FINANCING", "direitos-1"), ("EXCHANGE", "cambio-1"),
            ("BANK_FIXED_INCOME", "rfb-1"), ("CREDIT_FIXED_INCOME", "rfc-1"), ("VARIABLE_INCOME", "rv-1"), ("TREASURE_TITLE", "td-1"), ("FUND", "fundo-1"),
        ];
        string[] permissoes =
        [
            "RESOURCES_READ", "ACCOUNTS_READ", "ACCOUNTS_TRANSACTIONS_READ", "CREDIT_CARDS_ACCOUNTS_READ", "CREDIT_CARDS_ACCOUNTS_TRANSACTIONS_READ",
            "CREDIT_CARDS_ACCOUNTS_BILLS_READ", "LOANS_READ", "LOANS_PAYMENTS_READ", "FINANCINGS_READ", "FINANCINGS_PAYMENTS_READ",
            "UNARRANGED_ACCOUNTS_OVERDRAFT_READ", "UNARRANGED_ACCOUNTS_OVERDRAFT_PAYMENTS_READ", "INVOICE_FINANCINGS_READ",
            "INVOICE_FINANCINGS_PAYMENTS_READ", "EXCHANGES_READ", "BANK_FIXED_INCOMES_READ", "CREDIT_FIXED_INCOMES_READ",
            "VARIABLE_INCOMES_READ", "TREASURE_TITLES_READ", "FUNDS_READ",
        ];
        await ambiente.Banco.GetCollection<BsonDocument>("consentimentos").InsertOneAsync(
            new BsonDocument
            {
                ["_id"] = "c-completo",
                ["serverOrgId"] = AmbienteDaApi.BancoEstavel,
                ["endpointUriPrefix"] = "http://banco.local",
                ["estado"] = "AUTHORISED",
                ["permissoes"] = new BsonArray(permissoes),
                ["atualizadoEm"] = new BsonDateTime(DateTime.UtcNow),
                ["rejection"] = BsonNull.Value,
                ["documentHash"] = AmbienteDaApi.Hash('9'),
                ["versaoDaChave"] = "1",
                ["contas"] = new BsonArray(),
                ["recursos"] = new BsonArray(recursos.Select(r => new BsonDocument { ["tipo"] = r.Tipo, ["resourceId"] = r.Id, ["status"] = "AVAILABLE" })),
            },
            cancellationToken: TestContext.Current.CancellationToken);
        var consentimento = new Consentimento
        {
            ConsentId = "c-completo",
            ServerOrgId = Guid.Parse(AmbienteDaApi.BancoEstavel),
            EndpointUriPrefix = "http://banco.local",
            Estado = EstadosDoConsentimento.Autorizado,
            Permissoes = permissoes,
            AtualizadoEm = DateTimeOffset.UtcNow,
            DocumentHash = AmbienteDaApi.Hash('9'),
            VersaoDaChave = "1",
        };
        var plano = PlanoDeFluxos.Calcular(consentimento, [.. recursos.Select(r => new RecursoDaApi(r.Tipo, r.Id, RecursoDaApi.Disponivel))], ConfiguracaoDeFluxos.Padrao());
        await new RepositorioDeFluxosMongo(ambiente.Banco).GarantirAsync(plano, DateTimeOffset.UtcNow, TestContext.Current.CancellationToken);

        var resposta = await ambiente.EnviarAsync(AmbienteDaApi.Pedido(HttpMethod.Post, "/api/v1/consentimentos/consultas", """{"consentId":"c-completo"}""", motivo: null));

        Assert.Equal(200, resposta.Status);
        var item = Assert.Single(resposta.Corpo!["itens"]!.AsArray())!;
        Assert.Equal(12, item["recursos"]!.AsArray().Count);
        var fluxos = item["fluxos"]!.AsArray()
            .Where(f => f!["familia"]!.GetValue<string>() != Familias.Recursos)
            .Select(f => $"{f!["familia"]!.GetValue<string>()}:{f["fluxo"]!.GetValue<string>()}")
            .Order(StringComparer.Ordinal);
        Assert.Equal(Familias.Tabela.Select(t => t.Chave).Order(StringComparer.Ordinal), fluxos);
        Assert.All(item["fluxos"]!.AsArray(), f => Assert.Equal("ativo", f!["estado"]!.GetValue<string>()));
        var cambio = item["fluxos"]!.AsArray().Single(f => f!["familia"]!.GetValue<string>() == Familias.Cambio)!;
        Assert.Equal("eventos", cambio["fluxo"]!.GetValue<string>());
        Assert.Equal("P7D", cambio["periodicidade"]!.GetValue<string>());
        Assert.Null(cambio["dataCoberta"]);
    }

    [Fact]
    public async Task Pela_conta_e_pelo_consent_id_com_a_rejeicao_oficial()
    {
        await using var ambiente = new AmbienteDaApi(containers);
        await ambiente.ConsentimentoAsync("c-conta", AmbienteDaApi.BancoEstavel, AmbienteDaApi.Hash('c'), "1", accountHash: AmbienteDaApi.Hash('d'));
        await ambiente.ConsentimentoAsync(
            "c-revogado", AmbienteDaApi.BancoLento, AmbienteDaApi.Hash('e'), "1", "REJECTED",
            rejection: new BsonDocument { ["rejectedBy"] = "USER", ["reasonCode"] = "CUSTOMER_MANUALLY_REVOKED" });

        var conta = await ambiente.EnviarAsync(AmbienteDaApi.Pedido(HttpMethod.Post, "/api/v1/consentimentos/consultas", $$"""{"accountHashes":[{"hash":"{{AmbienteDaApi.Hash('d')}}","hmacKeyVersion":"1"}]}""", motivo: null));
        var revogado = await ambiente.EnviarAsync(AmbienteDaApi.Pedido(HttpMethod.Post, "/api/v1/consentimentos/consultas", """{"consentId":"c-revogado"}""", motivo: null));
        var nada = await ambiente.EnviarAsync(AmbienteDaApi.Pedido(HttpMethod.Post, "/api/v1/consentimentos/consultas", """{"consentId":"nao-existe"}""", motivo: null));

        Assert.Equal("c-conta", conta.Corpo!["itens"]![0]!["consentId"]!.GetValue<string>());
        var item = revogado.Corpo!["itens"]![0]!;
        Assert.Equal("REJECTED", item["status"]!.GetValue<string>());
        Assert.Equal("USER", item["rejection"]!["rejectedBy"]!.GetValue<string>());
        Assert.Equal("CUSTOMER_MANUALLY_REVOKED", item["rejection"]!["reason"]!["code"]!.GetValue<string>());
        Assert.Equal(AmbienteDaApi.BancoLento, item["transmissora"]!["nome"]!.GetValue<string>());
        Assert.Equal(200, nada.Status);
        Assert.Empty(nada.Corpo!["itens"]!.AsArray());
    }

    [Theory]
    [InlineData("""{"consentId":"c","documentHashes":[]}""")]
    [InlineData("""{}""")]
    [InlineData("""{"documentHashes":[{"hash":"curto","hmacKeyVersion":"1"}]}""")]
    [InlineData("""{"consentId":"c","limite":501}""")]
    [InlineData("""{"consentId":"c","outro":1}""")]
    [InlineData("""não é json""")]
    public async Task Pedido_fora_do_contrato_e_recusado(string corpo)
    {
        await using var ambiente = new AmbienteDaApi(containers);

        var resposta = await ambiente.EnviarAsync(AmbienteDaApi.Pedido(HttpMethod.Post, "/api/v1/consentimentos/consultas", corpo, motivo: null));

        Assert.Equal(422, resposta.Status);
    }

    [Fact]
    public async Task A_paginacao_nao_repete()
    {
        await using var ambiente = new AmbienteDaApi(containers);
        for (var i = 0; i < 5; i++)
        {
            await ambiente.ConsentimentoAsync($"c-{i}", AmbienteDaApi.BancoEstavel, AmbienteDaApi.Hash('f'), "1");
        }

        var vistos = new List<string>();
        string? cursor = null;
        do
        {
            var corpo = new JsonObject
            {
                ["documentHashes"] = new JsonArray(new JsonObject { ["hash"] = AmbienteDaApi.Hash('f'), ["hmacKeyVersion"] = "1" }),
                ["limite"] = 2,
            };
            if (cursor is not null)
            {
                corpo["cursor"] = cursor;
            }

            var resposta = await ambiente.EnviarAsync(AmbienteDaApi.Pedido(HttpMethod.Post, "/api/v1/consentimentos/consultas", corpo.ToJsonString(), motivo: null));
            vistos.AddRange(resposta.Corpo!["itens"]!.AsArray().Select(i => i!["consentId"]!.GetValue<string>()));
            cursor = resposta.Corpo!["proximoCursor"]?.GetValue<string>();
        }
        while (cursor is not null);

        Assert.Equal(["c-0", "c-1", "c-2", "c-3", "c-4"], vistos);
    }

    [Fact]
    public async Task Cem_mil_consentimentos_respondem_em_ate_1_s()
    {
        await using var ambiente = new AmbienteDaApi(containers);
        var colecao = ambiente.Banco.GetCollection<BsonDocument>("consentimentos");
        await OpenFinance.Coletor.Infra.Coleta.Indices.CriarAsync(ambiente.Banco, TestContext.Current.CancellationToken);
        for (var lote = 0; lote < 10; lote++)
        {
            await colecao.InsertManyAsync(
                Enumerable.Range(lote * 10_000, 10_000).Select(i => new BsonDocument
                {
                    ["_id"] = $"c-{i:D6}",
                    ["serverOrgId"] = AmbienteDaApi.BancoEstavel,
                    ["estado"] = "AUTHORISED",
                    ["permissoes"] = new BsonArray(),
                    ["documentHash"] = i.ToString("x64", System.Globalization.CultureInfo.InvariantCulture),
                    ["versaoDaChave"] = "1",
                    ["contas"] = new BsonArray(),
                }),
                cancellationToken: TestContext.Current.CancellationToken);
        }

        var corpo = $$"""{"documentHashes":[{"hash":"{{77_777.ToString("x64", System.Globalization.CultureInfo.InvariantCulture)}}","hmacKeyVersion":"1"}]}""";
        await ambiente.EnviarAsync(AmbienteDaApi.Pedido(HttpMethod.Post, "/api/v1/consentimentos/consultas", corpo, motivo: null));
        var tempos = new List<TimeSpan>();
        for (var i = 0; i < 20; i++)
        {
            var inicio = System.Diagnostics.Stopwatch.GetTimestamp();
            var resposta = await ambiente.EnviarAsync(AmbienteDaApi.Pedido(HttpMethod.Post, "/api/v1/consentimentos/consultas", corpo, motivo: null));
            tempos.Add(System.Diagnostics.Stopwatch.GetElapsedTime(inicio));
            Assert.Single(resposta.Corpo!["itens"]!.AsArray());
        }

        Assert.True(tempos.Order().ElementAt(18) < TimeSpan.FromSeconds(1), $"p95 de {tempos.Order().ElementAt(18)}");
    }
}

/// <summary>A configuração por seção (US3, T017, T018).</summary>
public sealed class ConfiguracaoTests(ContainersFixture containers)
{
    [Fact]
    public async Task A_escrita_exige_a_versao_lida()
    {
        await using var ambiente = new AmbienteDaApi(containers);

        var lida = await ambiente.GetAsync("/api/v1/configuracao/cota");
        Assert.Equal(200, lida.Status);
        Assert.Equal("\"1\"", lida.Resposta.Headers.ETag!.Tag);
        Assert.Equal(20, lida.Corpo!["tetoDaColetaPct"]!.GetValue<double>());

        var ok = await ambiente.EnviarAsync(AmbienteDaApi.Pedido(HttpMethod.Put, "/api/v1/configuracao/cota", """{"tetoDaColetaPct":15,"paradaPeloTotalPct":70}""", ifMatch: "\"1\""));
        var velha = await ambiente.EnviarAsync(AmbienteDaApi.Pedido(HttpMethod.Put, "/api/v1/configuracao/cota", """{"tetoDaColetaPct":10,"paradaPeloTotalPct":70}""", ifMatch: "\"1\""));
        var sem = await ambiente.EnviarAsync(AmbienteDaApi.Pedido(HttpMethod.Put, "/api/v1/configuracao/cota", """{"tetoDaColetaPct":10,"paradaPeloTotalPct":70}"""));
        var malFormado = await ambiente.EnviarAsync(AmbienteDaApi.Pedido(HttpMethod.Put, "/api/v1/configuracao/cota", """{"tetoDaColetaPct":10,"paradaPeloTotalPct":70}""", ifMatch: "*"));
        var invalida = await ambiente.EnviarAsync(AmbienteDaApi.Pedido(HttpMethod.Put, "/api/v1/configuracao/cota", """{"tetoDaColetaPct":80,"paradaPeloTotalPct":70}""", ifMatch: "\"2\""));

        Assert.Equal(200, ok.Status);
        Assert.Equal("\"2\"", ok.Resposta.Headers.ETag!.Tag);
        Assert.Equal(15, ok.Corpo!["tetoDaColetaPct"]!.GetValue<double>());
        Assert.Equal(412, velha.Status);
        Assert.Equal(428, sem.Status);
        Assert.Equal(412, malFormado.Status);
        Assert.Equal(422, invalida.Status);
        Assert.Equal("tetoDaColetaPct", invalida.Corpo!["errors"]![0]!["campo"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("semaforo", """{"vermelhoAtrasoMinutos":10,"amareloAtrasoMinutos":20,"amareloTaxaDeErroPct":5}""", "amareloAtrasoMinutos")]
    [InlineData("coleta", """{"leaseSegundos":120,"tetoPorClaim":50,"fracaoDoTpm":1.5,"timeoutSegundos":15}""", "fracaoDoTpm")]
    [InlineData("coleta", """{"leaseSegundos":120,"tetoPorClaim":50,"fracaoDoTpm":0.9,"timeoutSegundos":30}""", "timeoutSegundos")]
    [InlineData("filtro-mqd", """{"metodos":["HEAD"],"statusDe":200,"statusAte":299,"corpoNaoVazio":true,"soEndpointDoCatalogo":true}""", "metodos")]
    [InlineData("destinos-de-alerta", """{"vermelho":["canal-que-nao-existe"],"amarelo":[],"informativo":[]}""", "vermelho")]
    [InlineData("cota", """{"tetoDaColetaPct":20}""", null)]
    [InlineData("fluxos", """{"ligados":[{"familia":"contas","fluxo":"inexistente","periodicidade":"P1D"}],"periodicidadeDeRecursos":"P1D","versoesDesligadas":[]}""", "ligados")]
    public async Task Cada_secao_valida_os_campos(string secao, string corpo, string? campo)
    {
        await using var ambiente = new AmbienteDaApi(containers);
        var lida = await ambiente.GetAsync($"/api/v1/configuracao/{secao}");

        var resposta = await ambiente.EnviarAsync(AmbienteDaApi.Pedido(HttpMethod.Put, $"/api/v1/configuracao/{secao}", corpo, ifMatch: lida.Resposta.Headers.ETag!.Tag));

        Assert.Equal(422, resposta.Status);
        if (campo is not null)
        {
            Assert.Equal(campo, resposta.Corpo!["errors"]![0]!["campo"]!.GetValue<string>());
        }
    }

    [Fact]
    public async Task Secao_desconhecida_e_404()
    {
        await using var ambiente = new AmbienteDaApi(containers);

        Assert.Equal(404, (await ambiente.GetAsync("/api/v1/configuracao/familias")).Status);
        Assert.Equal(404, (await ambiente.EnviarAsync(AmbienteDaApi.Pedido(HttpMethod.Put, "/api/v1/configuracao/familias", "{}", ifMatch: "\"1\""))).Status);
    }

    [Fact]
    public async Task O_historico_guarda_quem_pediu_e_quem_aprovou()
    {
        await using var ambiente = new AmbienteDaApi(containers);
        await ambiente.GetAsync("/api/v1/configuracao/cota");
        var pedido = AmbienteDaApi.Pedido(HttpMethod.Put, "/api/v1/configuracao/cota", """{"tetoDaColetaPct":15,"paradaPeloTotalPct":70}""", motivo: "teto menor no fim do mês", ifMatch: "\"1\"");
        pedido.Headers.Add("X-Aprovador", "otavio");
        pedido.Headers.Add("X-Proposta-Id", "p-42");
        Assert.Equal(200, (await ambiente.EnviarAsync(pedido)).Status);

        var historico = await ambiente.GetAsync("/api/v1/configuracao/historico?secao=cota");

        var itens = historico.Corpo!["itens"]!.AsArray();
        var ultima = itens[0]!;
        Assert.Equal("alterar", ultima["acao"]!.GetValue<string>());
        Assert.Equal("helena", ultima["usuario"]!.GetValue<string>());
        Assert.Equal("engenharia", ultima["perfil"]!.GetValue<string>());
        Assert.Equal("otavio", ultima["aprovador"]!.GetValue<string>());
        Assert.Equal("p-42", ultima["propostaId"]!.GetValue<string>());
        Assert.Equal("teto menor no fim do mês", ultima["motivo"]!.GetValue<string>());
        Assert.Equal(20, ultima["antes"]!["tetoDaColetaPct"]!.GetValue<double>());
        Assert.Equal(15, ultima["depois"]!["tetoDaColetaPct"]!.GetValue<double>());
        Assert.Equal("semente", itens[1]!["acao"]!.GetValue<string>());

        var pagina = await ambiente.GetAsync("/api/v1/configuracao/historico?secao=cota&limite=1");
        var resto = await ambiente.GetAsync($"/api/v1/configuracao/historico?secao=cota&limite=1&cursor={pagina.Corpo!["proximoCursor"]!.GetValue<string>()}");
        Assert.Equal("semente", resto.Corpo!["itens"]![0]!["acao"]!.GetValue<string>());
        Assert.Equal(422, (await ambiente.GetAsync("/api/v1/configuracao/historico?secao=outra")).Status);
    }

    [Fact]
    public async Task A_secao_fluxos_usa_a_gravacao_da_spec_006()
    {
        await using var ambiente = new AmbienteDaApi(containers);
        var lida = await ambiente.GetAsync("/api/v1/configuracao/fluxos");
        var valor = lida.Corpo!.AsObject();
        valor["versoesDesligadas"] = new JsonArray("accounts:v2");

        var resposta = await ambiente.EnviarAsync(AmbienteDaApi.Pedido(HttpMethod.Put, "/api/v1/configuracao/fluxos", valor.ToJsonString(), ifMatch: lida.Resposta.Headers.ETag!.Tag));

        Assert.Equal(200, resposta.Status);
        Assert.Equal("accounts:v2", resposta.Corpo!["versoesDesligadas"]![0]!.GetValue<string>());
        var historico = await ambiente.GetAsync("/api/v1/configuracao/historico?secao=fluxos");
        Assert.Equal("engenharia", historico.Corpo!["itens"]![0]!["perfil"]!.GetValue<string>());
    }

    [Fact]
    public async Task Duas_mudancas_na_mesma_versao_so_uma_grava()
    {
        await using var ambiente = new AmbienteDaApi(containers);
        await ambiente.GetAsync("/api/v1/configuracao/semaforo");

        var respostas = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => ambiente.EnviarAsync(
            AmbienteDaApi.Pedido(HttpMethod.Put, "/api/v1/configuracao/semaforo", $$"""{"vermelhoAtrasoMinutos":{{60 + i}},"amareloAtrasoMinutos":15,"amareloTaxaDeErroPct":5}""", ifMatch: "\"1\""))));

        Assert.Equal(1, respostas.Count(r => r.Status == 200));
        Assert.Equal(5, respostas.Count(r => r.Status == 412));
    }

    [Fact]
    public async Task A_mudanca_vale_na_instancia_sem_reiniciar()
    {
        await using var ambiente = new AmbienteDaApi(containers);
        await ambiente.GetAsync("/api/v1/configuracao/semaforo");
        var viva = ambiente.Servicos.GetRequiredService<ConfiguracaoViva>();

        await ambiente.EnviarAsync(AmbienteDaApi.Pedido(HttpMethod.Put, "/api/v1/configuracao/semaforo", """{"vermelhoAtrasoMinutos":90,"amareloAtrasoMinutos":30,"amareloTaxaDeErroPct":2}""", ifMatch: "\"1\""));
        var limite = DateTime.UtcNow.AddSeconds(10);
        while (viva.Semaforo.VermelhoAtrasoMinutos != 90 && DateTime.UtcNow < limite)
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        Assert.Equal(90, viva.Semaforo.VermelhoAtrasoMinutos);
        var opcoes = ambiente.Servicos.GetRequiredService<OpcoesDaSaude>();
        Assert.Equal(TimeSpan.FromMinutes(90), opcoes.Semaforo.AtrasoVermelho);
        Assert.Equal(0.02, opcoes.Semaforo.TaxaDeErroAmarela, 6);
    }

    [Fact]
    public async Task O_destino_de_alerta_aceita_o_canal_conhecido()
    {
        await using var ambiente = new AmbienteDaApi(containers);
        await ambiente.GetAsync("/api/v1/configuracao/destinos-de-alerta");

        var resposta = await ambiente.EnviarAsync(AmbienteDaApi.Pedido(
            HttpMethod.Put, "/api/v1/configuracao/destinos-de-alerta", $$"""{"vermelho":["{{AmbienteDaApi.Canal}}"],"amarelo":[],"informativo":[]}""", ifMatch: "\"1\""));

        Assert.Equal(200, resposta.Status);
    }
}

/// <summary>Os fluxos parados, a reativação e a auditoria (US4, T021).</summary>
public sealed class FluxosTests(ContainersFixture containers)
{
    [Fact]
    public async Task Lista_os_parados_com_filtro_e_cursor()
    {
        await using var ambiente = new AmbienteDaApi(containers);
        await ambiente.FluxoAsync("f-a", AmbienteDaApi.BancoEstavel, "c-1", "em_quarentena");
        await ambiente.FluxoAsync("f-b", AmbienteDaApi.BancoEstavel, "c-1", "em_quarentena");
        await ambiente.FluxoAsync("f-c", AmbienteDaApi.BancoLento, "c-2", "em_quarentena");
        await ambiente.FluxoAsync("f-d", AmbienteDaApi.BancoEstavel, "c-1", "ativo");

        var primeira = await ambiente.GetAsync($"/api/v1/fluxos?estado=em_quarentena&transmissora={AmbienteDaApi.BancoEstavel}&limite=1");
        var segunda = await ambiente.GetAsync($"/api/v1/fluxos?estado=em_quarentena&transmissora={AmbienteDaApi.BancoEstavel}&limite=1&cursor={primeira.Corpo!["proximoCursor"]!.GetValue<string>()}");

        Assert.Equal("f-a", primeira.Corpo!["itens"]![0]!["fluxoId"]!.GetValue<string>());
        Assert.Equal(5, primeira.Corpo!["itens"]![0]!["falhasSeguidas"]!.GetValue<int>());
        Assert.Equal("f-b", segunda.Corpo!["itens"]![0]!["fluxoId"]!.GetValue<string>());
        Assert.Null(segunda.Corpo!["proximoCursor"]);
    }

    [Fact]
    public async Task Sem_estado_lista_todos_os_fluxos_em_paginas_com_o_motivo()
    {
        await using var ambiente = new AmbienteDaApi(containers);
        await ambiente.FluxoAsync("f-a", AmbienteDaApi.BancoEstavel, "c-1", "ativo");
        await ambiente.FluxoAsync("f-b", AmbienteDaApi.BancoEstavel, "c-1", "desligado", extras: new BsonDocument("motivo", "fluxo_desligado"));
        await ambiente.FluxoAsync("f-c", AmbienteDaApi.BancoLento, "c-2", "em_quarentena", extras: new BsonDocument("motivo", "falhas_seguidas"));
        await ambiente.FluxoAsync("f-d", AmbienteDaApi.BancoLento, "c-2", "bloqueado", extras: new BsonDocument("motivo", "consentimento_revogado"));
        await ambiente.FluxoAsync("f-e", AmbienteDaApi.BancoLento, "c-2", "ativo");

        var vistos = new List<JsonNode>();
        string? cursor = null;
        do
        {
            var pagina = await ambiente.GetAsync("/api/v1/fluxos?limite=2" + (cursor is null ? string.Empty : "&cursor=" + cursor));
            Assert.Equal(200, pagina.Status);
            vistos.AddRange(pagina.Corpo!["itens"]!.AsArray().Select(i => i!));
            cursor = pagina.Corpo!["proximoCursor"]?.GetValue<string>();
        }
        while (cursor is not null);

        Assert.Equal(["f-a", "f-b", "f-c", "f-d", "f-e"], vistos.Select(f => f["fluxoId"]!.GetValue<string>()));
        Assert.Equal(["ativo", "desligado", "em_quarentena", "bloqueado", "ativo"], vistos.Select(f => f["estado"]!.GetValue<string>()));
        Assert.Equal("fluxo_desligado", vistos[1]["motivo"]!.GetValue<string>());
        Assert.Equal("consentimento_revogado", vistos[3]["motivo"]!.GetValue<string>());
        Assert.Null(vistos[0]["motivo"]);
    }

    [Fact]
    public async Task Filtra_por_estado_ativo_ou_desligado_e_recusa_estado_desconhecido()
    {
        await using var ambiente = new AmbienteDaApi(containers);
        await ambiente.FluxoAsync("f-a", AmbienteDaApi.BancoEstavel, "c-1", "ativo");
        await ambiente.FluxoAsync("f-b", AmbienteDaApi.BancoLento, "c-2", "ativo");
        await ambiente.FluxoAsync("f-c", AmbienteDaApi.BancoEstavel, "c-1", "desligado");
        await ambiente.FluxoAsync("f-d", AmbienteDaApi.BancoEstavel, "c-1", "em_quarentena");

        var ativos = await ambiente.GetAsync($"/api/v1/fluxos?estado=ativo&transmissora={AmbienteDaApi.BancoEstavel}");
        var desligados = await ambiente.GetAsync("/api/v1/fluxos?estado=desligado");
        var invalido = await ambiente.GetAsync("/api/v1/fluxos?estado=parado");

        Assert.Equal(["f-a"], ativos.Corpo!["itens"]!.AsArray().Select(i => i!["fluxoId"]!.GetValue<string>()));
        Assert.Equal(["f-c"], desligados.Corpo!["itens"]!.AsArray().Select(i => i!["fluxoId"]!.GetValue<string>()));
        Assert.Equal(422, invalido.Status);
        Assert.Contains(invalido.Corpo!["errors"]!.AsArray(), e => e!["campo"]!.GetValue<string>() == "estado");
        Assert.Empty((await ambiente.GetAsync("/api/v1/fluxos?familia=inexistente")).Corpo!["itens"]!.AsArray());
    }

    [Fact]
    public async Task O_cursor_de_um_estado_nao_vale_em_outro()
    {
        await using var ambiente = new AmbienteDaApi(containers);
        await ambiente.FluxoAsync("f-a", AmbienteDaApi.BancoEstavel, "c-1", "ativo");
        await ambiente.FluxoAsync("f-b", AmbienteDaApi.BancoEstavel, "c-1", "ativo");

        var primeira = await ambiente.GetAsync("/api/v1/fluxos?estado=ativo&limite=1");
        var cursor = primeira.Corpo!["proximoCursor"]!.GetValue<string>();

        Assert.Equal(422, (await ambiente.GetAsync("/api/v1/fluxos?limite=1&cursor=" + cursor)).Status);
        Assert.Equal(422, (await ambiente.GetAsync("/api/v1/fluxos?estado=bloqueado&limite=1&cursor=" + cursor)).Status);
    }

    [Fact]
    public async Task Cada_fluxo_traz_a_periodicidade_gravada()
    {
        await using var ambiente = new AmbienteDaApi(containers);
        await ambiente.FluxoAsync("f-a", AmbienteDaApi.BancoEstavel, "c-1", "ativo");
        await ambiente.FluxoAsync("f-b", AmbienteDaApi.BancoEstavel, "c-1", "ativo", extras: new BsonDocument("periodicidade", "P1M"));
        await ambiente.FluxoAsync("f-c", AmbienteDaApi.BancoEstavel, "c-1", "ativo", extras: new BsonDocument("periodicidade", "P6D"));

        var porId = await ambiente.GetAsync("/api/v1/fluxos");
        var pelaAgenda = await ambiente.GetAsync("/api/v1/fluxos?ordem=proximaColeta");

        Assert.Equal(["P1D", "P1M", "P6D"], porId.Corpo!["itens"]!.AsArray().Select(i => i!["periodicidade"]!.GetValue<string>()));
        Assert.All(pelaAgenda.Corpo!["itens"]!.AsArray(), i => Assert.NotNull(i!["periodicidade"]));
    }

    [Fact]
    public async Task Atrasados_sao_so_os_ativos_com_vencimento_passado()
    {
        await using var ambiente = new AmbienteDaApi(containers);
        await ambiente.FluxoAsync("f-a", AmbienteDaApi.BancoEstavel, "c-1", "ativo", DateTime.UtcNow.AddMinutes(-30));
        await ambiente.FluxoAsync("f-b", AmbienteDaApi.BancoEstavel, "c-1", "ativo", DateTime.UtcNow.AddHours(1));
        await ambiente.FluxoAsync("f-c", AmbienteDaApi.BancoEstavel, "c-1", "em_quarentena", DateTime.UtcNow.AddHours(-3));
        await ambiente.FluxoAsync("f-d", AmbienteDaApi.BancoLento, "c-2", "desligado", DateTime.UtcNow.AddHours(-1));
        await ambiente.FluxoAsync("f-e", AmbienteDaApi.BancoLento, "c-2", "ativo", DateTime.UtcNow.AddHours(-2));

        var atrasados = await ambiente.GetAsync("/api/v1/fluxos?atrasados=true");
        var doEstavel = await ambiente.GetAsync($"/api/v1/fluxos?atrasados=true&transmissora={AmbienteDaApi.BancoEstavel}");
        var semFiltro = await ambiente.GetAsync("/api/v1/fluxos?atrasados=false");
        var emQuarentena = await ambiente.GetAsync("/api/v1/fluxos?atrasados=true&estado=em_quarentena");
        var pelaAgenda = await ambiente.GetAsync("/api/v1/fluxos?atrasados=true&ordem=proximaColeta");
        var invalido = await ambiente.GetAsync("/api/v1/fluxos?atrasados=talvez");

        Assert.Equal(["f-a", "f-e"], Ids(atrasados));
        Assert.All(atrasados.Corpo!["itens"]!.AsArray(), i => Assert.True(i!["atrasoMinutos"]!.GetValue<int>() >= 29));
        Assert.Equal(["f-a"], Ids(doEstavel));
        Assert.Equal(["f-a", "f-b", "f-c", "f-d", "f-e"], Ids(semFiltro));
        Assert.Empty(Ids(emQuarentena));
        Assert.Equal(["f-e", "f-a"], Ids(pelaAgenda));
        Assert.Equal(422, invalido.Status);
        Assert.Contains(invalido.Corpo!["errors"]!.AsArray(), e => e!["campo"]!.GetValue<string>() == "atrasados");
    }

    [Fact]
    public async Task Filtra_por_consentimento_e_por_recurso()
    {
        await using var ambiente = new AmbienteDaApi(containers);
        await ambiente.FluxoAsync("f-a", AmbienteDaApi.BancoEstavel, "c-1", "ativo");
        await ambiente.FluxoAsync("f-b", AmbienteDaApi.BancoEstavel, "c-1", "ativo", extras: new BsonDocument("resourceId", "conta-2"));
        await ambiente.FluxoAsync("f-c", AmbienteDaApi.BancoLento, "c-2", "bloqueado");
        await ambiente.FluxoAsync("f-d", AmbienteDaApi.BancoLento, "c-10", "ativo", extras: new BsonDocument("resourceId", "conta-10"));

        Assert.Equal(["f-a", "f-b"], Ids(await ambiente.GetAsync("/api/v1/fluxos?consentId=c-1")));
        Assert.Equal(["f-a", "f-c"], Ids(await ambiente.GetAsync("/api/v1/fluxos?resourceId=conta-1")));
        Assert.Equal(["f-a"], Ids(await ambiente.GetAsync("/api/v1/fluxos?consentId=c-1&resourceId=conta-1")));
        Assert.Equal(["f-c"], Ids(await ambiente.GetAsync("/api/v1/fluxos?resourceId=conta-1&estado=bloqueado")));
        Assert.Empty(Ids(await ambiente.GetAsync("/api/v1/fluxos?consentId=c")));
    }

    [Fact]
    public async Task Pela_proxima_coleta_as_paginas_nao_repetem_nem_pulam_com_empates()
    {
        await using var ambiente = new AmbienteDaApi(containers);
        var marco = new DateTime(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);

        // Os _id fora da ordem dos vencimentos, três empates no mesmo milissegundo e um fluxo sem vencimento.
        await ambiente.FluxoAsync("f-1", AmbienteDaApi.BancoEstavel, "c-1", "ativo", marco.AddMinutes(30));
        await ambiente.FluxoAsync("f-2", AmbienteDaApi.BancoEstavel, "c-1", "ativo", marco);
        await ambiente.FluxoAsync("f-3", AmbienteDaApi.BancoLento, "c-2", "em_quarentena", marco.AddMinutes(10));
        await ambiente.FluxoAsync("f-4", AmbienteDaApi.BancoLento, "c-2", "ativo", marco.AddMinutes(10));
        await ambiente.FluxoAsync("f-5", AmbienteDaApi.BancoEstavel, "c-1", "desligado", marco.AddMinutes(-90));
        await ambiente.FluxoAsync("f-6", AmbienteDaApi.BancoEstavel, "c-1", "ativo", marco.AddMinutes(10));
        await ambiente.FluxoAsync("f-7", AmbienteDaApi.BancoLento, "c-2", "ativo", extras: new BsonDocument("proximoVencimento", BsonNull.Value));
        await ambiente.FluxoAsync("f-8", AmbienteDaApi.BancoLento, "c-2", "ativo", marco.AddDays(2));

        foreach (var limite in new[] { 1, 2, 3, 500 })
        {
            Assert.Equal(["f-7", "f-5", "f-2", "f-3", "f-4", "f-6", "f-1", "f-8"], await TodasAsPaginasAsync(ambiente, "/api/v1/fluxos?ordem=proximaColeta", limite));
        }

        Assert.Equal(["f-7", "f-2", "f-4", "f-6", "f-1", "f-8"], await TodasAsPaginasAsync(ambiente, "/api/v1/fluxos?ordem=proximaColeta&estado=ativo", 2));
        Assert.Equal(["f-7", "f-3", "f-4", "f-8"], await TodasAsPaginasAsync(ambiente, $"/api/v1/fluxos?ordem=proximaColeta&transmissora={AmbienteDaApi.BancoLento}&consentId=c-2&resourceId=conta-1", 1));
        Assert.Equal(["f-1", "f-2", "f-3", "f-4", "f-5", "f-6", "f-7", "f-8"], await TodasAsPaginasAsync(ambiente, "/api/v1/fluxos", 3));
    }

    [Fact]
    public async Task Ordem_desconhecida_e_cursor_de_outra_ordem_sao_recusados()
    {
        await using var ambiente = new AmbienteDaApi(containers);
        await ambiente.FluxoAsync("f-a", AmbienteDaApi.BancoEstavel, "c-1", "ativo");
        await ambiente.FluxoAsync("f-b", AmbienteDaApi.BancoEstavel, "c-1", "ativo");

        var desconhecida = await ambiente.GetAsync("/api/v1/fluxos?ordem=fluxoId");
        var porId = (await ambiente.GetAsync("/api/v1/fluxos?limite=1")).Corpo!["proximoCursor"]!.GetValue<string>();
        var pelaAgenda = (await ambiente.GetAsync("/api/v1/fluxos?ordem=proximaColeta&limite=1")).Corpo!["proximoCursor"]!.GetValue<string>();

        Assert.Equal(422, desconhecida.Status);
        Assert.Equal("application/problem+json", desconhecida.Resposta.Content.Headers.ContentType?.MediaType);
        Assert.Contains(desconhecida.Corpo!["errors"]!.AsArray(), e => e!["campo"]!.GetValue<string>() == "ordem");
        Assert.Equal(422, (await ambiente.GetAsync("/api/v1/fluxos?ordem=proximaColeta&limite=1&cursor=" + porId)).Status);
        Assert.Equal(422, (await ambiente.GetAsync("/api/v1/fluxos?limite=1&cursor=" + pelaAgenda)).Status);
        Assert.Equal(422, (await ambiente.GetAsync("/api/v1/fluxos?ordem=proximaColeta&estado=ativo&limite=1&cursor=" + pelaAgenda)).Status);
        Assert.Equal(200, (await ambiente.GetAsync("/api/v1/fluxos?ordem=proximaColeta&limite=1&cursor=" + pelaAgenda)).Status);
    }

    private static List<string> Ids((int Status, JsonNode? Corpo, HttpResponseMessage Resposta) pagina)
    {
        Assert.Equal(200, pagina.Status);
        return [.. pagina.Corpo!["itens"]!.AsArray().Select(i => i!["fluxoId"]!.GetValue<string>())];
    }

    /// <summary>Lê página a página pelo cursor; cada página vem cheia ou é a última.</summary>
    private static async Task<List<string>> TodasAsPaginasAsync(AmbienteDaApi ambiente, string rota, int limite)
    {
        var vistos = new List<string>();
        var separador = rota.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        string? cursor = null;
        do
        {
            var pagina = await ambiente.GetAsync($"{rota}{separador}limite={limite}" + (cursor is null ? string.Empty : "&cursor=" + cursor));
            var ids = Ids(pagina);
            cursor = pagina.Corpo!["proximoCursor"]?.GetValue<string>();
            Assert.True(cursor is null || ids.Count == limite);
            vistos.AddRange(ids);
        }
        while (cursor is not null);

        return vistos;
    }

    [Fact]
    public async Task O_resumo_soma_por_transmissora_e_familia_numa_instancia_so_de_operacao()
    {
        await using var ambiente = new AmbienteDaApi(containers);
        var naFila = new BsonDocument { ["consentimentoAutorizado"] = true, ["recursoDisponivel"] = true };
        var coletou = new BsonDateTime(DateTime.UtcNow.AddMinutes(-5));
        await ambiente.FluxoAsync("e-1", AmbienteDaApi.BancoEstavel, "c-1", "ativo", extras: new BsonDocument(naFila) { ["ultimaExecucaoEm"] = coletou });
        await ambiente.FluxoAsync("e-2", AmbienteDaApi.BancoEstavel, "c-1", "ativo", familia: "cartoes", extras: naFila);
        await ambiente.FluxoAsync("e-3", AmbienteDaApi.BancoEstavel, "c-1", "ativo", extras: naFila);
        await ambiente.FluxoAsync("e-4", AmbienteDaApi.BancoEstavel, "c-1", "em_quarentena", DateTime.UtcNow.AddHours(-3), extras: naFila);
        await ambiente.FluxoAsync("l-1", AmbienteDaApi.BancoLento, "c-2", "ativo", DateTime.UtcNow.AddMinutes(-90).AddSeconds(-20), extras: naFila);
        await ambiente.FluxoAsync("l-2", AmbienteDaApi.BancoLento, "c-2", "ativo", DateTime.UtcNow.AddMinutes(-10), extras: naFila);
        await ambiente.FluxoAsync("l-3", AmbienteDaApi.BancoLento, "c-2", "bloqueado", extras: naFila);
        // Ativo e vencido, mas com o consentimento sem validade: fora da fila, não conta como vencido.
        await ambiente.FluxoAsync("l-4", AmbienteDaApi.BancoLento, "c-3", "ativo", DateTime.UtcNow.AddHours(-5), extras: new BsonDocument(naFila) { ["consentimentoAutorizado"] = false });
        var transmissoras = ambiente.Banco.GetCollection<BsonDocument>("transmissoras");
        await transmissoras.InsertOneAsync(new BsonDocument { ["_id"] = AmbienteDaApi.BancoEstavel, ["nome"] = "Banco Estável", ["ativa"] = true, ["versao"] = 1L }, cancellationToken: TestContext.Current.CancellationToken);
        await transmissoras.InsertOneAsync(new BsonDocument { ["_id"] = BancoAlfa, ["nome"] = "Banco Alfa", ["ativa"] = false, ["versao"] = 1L }, cancellationToken: TestContext.Current.CancellationToken);

        var resposta = await ambiente.GetAsync("/api/v1/fluxos/resumo");

        Assert.Equal(200, resposta.Status);
        var itens = resposta.Corpo!["itens"]!.AsArray().ToDictionary(i => i!["organisationId"]!.GetValue<string>(), i => i!);
        Assert.Equal(3, itens.Count);
        var estavel = itens[AmbienteDaApi.BancoEstavel];
        Assert.Equal("Banco Estável", estavel["nome"]!.GetValue<string>());
        Assert.Equal(4, estavel["total"]!.GetValue<long>());
        Assert.Equal(3, estavel["ativos"]!.GetValue<long>());
        Assert.Equal(1, estavel["emQuarentena"]!.GetValue<long>());
        Assert.Equal(0, estavel["vencidos"]!.GetValue<long>());
        Assert.Equal(0, estavel["atrasoMinutos"]!.GetValue<long>());
        Assert.NotNull(estavel["ultimaColetaEm"]);
        Assert.Equal(["cartoes", "contas"], estavel["familias"]!.AsArray().Select(f => f!["familia"]!.GetValue<string>()));
        var lento = itens[AmbienteDaApi.BancoLento];
        Assert.Equal(AmbienteDaApi.BancoLento, lento["nome"]!.GetValue<string>());
        Assert.True(lento["ativa"]!.GetValue<bool>());
        Assert.Equal(4, lento["total"]!.GetValue<long>());
        Assert.Equal(2, lento["vencidos"]!.GetValue<long>());
        Assert.Equal(1, lento["bloqueados"]!.GetValue<long>());
        Assert.InRange(lento["atrasoMinutos"]!.GetValue<long>(), 90, 91);
        Assert.Null(lento["ultimaColetaEm"]);
        var alfa = itens[BancoAlfa];
        Assert.False(alfa["ativa"]!.GetValue<bool>());
        Assert.Equal(0, alfa["total"]!.GetValue<long>());
        var totais = resposta.Corpo!["totais"]!;
        Assert.Equal(8, totais["total"]!.GetValue<long>());
        Assert.Equal(6, totais["ativos"]!.GetValue<long>());
        Assert.Equal(2, totais["vencidos"]!.GetValue<long>());

        // Os vencidos do resumo são os mesmos da saúde (FR-008).
        var saude = await new LeituraDaSaudeMongo(ambiente.Banco).FluxosPorTransmissoraAsync(DateTimeOffset.UtcNow, TestContext.Current.CancellationToken);
        Assert.Equal(saude.Sum(s => s.Vencidos), totais["vencidos"]!.GetValue<long>());
    }

    [Fact]
    public async Task Sem_fluxo_nem_cadastro_o_resumo_vem_vazio()
    {
        await using var ambiente = new AmbienteDaApi(containers);

        var resposta = await ambiente.GetAsync("/api/v1/fluxos/resumo");

        Assert.Equal(200, resposta.Status);
        Assert.Empty(resposta.Corpo!["itens"]!.AsArray());
        Assert.Equal(0, resposta.Corpo!["totais"]!["total"]!.GetValue<long>());
    }

    [Fact]
    public async Task O_resumo_com_100_mil_fluxos_responde_e_o_tempo_fica_no_log()
    {
        await using var ambiente = new AmbienteDaApi(containers);
        var agora = DateTime.UtcNow;
        var lotes = Enumerable.Range(0, 100_000).Select(i => new BsonDocument
        {
            ["_id"] = $"f-{i:D6}",
            ["transmissora"] = $"{i % 200:D8}-0000-4000-8000-000000000000",
            ["familia"] = (i % 3) switch { 0 => "contas", 1 => "cartoes", _ => "emprestimos" },
            ["estado"] = (i % 10) switch { 0 => "em_quarentena", 1 => "bloqueado", 2 => "desligado", _ => "ativo" },
            ["consentimentoAutorizado"] = true,
            ["recursoDisponivel"] = true,
            ["proximoVencimento"] = new BsonDateTime(agora.AddMinutes((i % 7) - 3)),
        }).Chunk(10_000);
        foreach (var lote in lotes)
        {
            await ambiente.Banco.GetCollection<BsonDocument>("fluxos").InsertManyAsync(lote, cancellationToken: TestContext.Current.CancellationToken);
        }

        await ambiente.GetAsync("/api/v1/fluxos/resumo");
        var tempos = new List<TimeSpan>();
        for (var i = 0; i < 5; i++)
        {
            var relogio = System.Diagnostics.Stopwatch.StartNew();
            var resposta = await ambiente.GetAsync("/api/v1/fluxos/resumo");
            tempos.Add(relogio.Elapsed);
            Assert.Equal(100_000, resposta.Corpo!["totais"]!["total"]!.GetValue<long>());
            Assert.Equal(200, resposta.Corpo!["itens"]!.AsArray().Count);
        }

        // SC-003: a mediana fica no log do teste. O limite aqui é folgado porque o contêiner varia muito de máquina para máquina.
        var mediana = tempos.Order().ElementAt(2);
        TestContext.Current.SendDiagnosticMessage($"resumo com 100 mil fluxos: mediana de {mediana.TotalMilliseconds:F0} ms");
        Assert.True(mediana < TimeSpan.FromSeconds(5), $"mediana de {mediana}");
    }

    private const string BancoAlfa = "44444444-4444-4444-8444-444444444444";

    [Fact]
    public async Task A_reativacao_responde_por_fluxo_e_audita()
    {
        await using var ambiente = new AmbienteDaApi(containers);
        await ambiente.FluxoAsync("f-1", AmbienteDaApi.BancoEstavel, "c-1", "em_quarentena");
        await ambiente.FluxoAsync("f-2", AmbienteDaApi.BancoEstavel, "c-1", "ativo");
        await ambiente.FluxoAsync("f-4", AmbienteDaApi.BancoEstavel, "c-sem-base", "bloqueado");

        var pedido = AmbienteDaApi.Pedido(HttpMethod.Post, "/api/v1/fluxos/reativacoes", """{"fluxoIds":["f-1","f-2","f-3","f-4"]}""", motivo: "janela fora do ar encerrada");
        pedido.Headers.Add("X-Aprovador", "otavio");
        pedido.Headers.Add("X-Proposta-Id", "p-7");
        var resposta = await ambiente.EnviarAsync(pedido);

        Assert.Equal(200, resposta.Status);
        var resultados = resposta.Corpo!["resultados"]!.AsArray().ToDictionary(r => r!["fluxoId"]!.GetValue<string>(), r => r!["resultado"]!.GetValue<string>());
        Assert.Equal("reativado", resultados["f-1"]);
        Assert.Equal("nao_reativavel", resultados["f-2"]);
        Assert.Equal("nao_encontrado", resultados["f-3"]);
        Assert.Equal("consentimento_revogado", resultados["f-4"]);

        var auditoria = await ambiente.GetAsync("/api/v1/auditoria?fluxoId=f-1");
        var registro = auditoria.Corpo!["itens"]![0]!;
        Assert.Equal("reativar", registro["acao"]!.GetValue<string>());
        Assert.Equal("engenharia", registro["perfil"]!.GetValue<string>());
        Assert.Equal("otavio", registro["aprovador"]!.GetValue<string>());
        Assert.Equal("p-7", registro["propostaId"]!.GetValue<string>());
        Assert.Equal("em_quarentena", registro["antes"]!["estado"]!.GetValue<string>());
        Assert.Equal(422, (await ambiente.GetAsync("/api/v1/auditoria")).Status);
    }

    [Theory]
    [InlineData("""{"fluxoIds":[]}""")]
    [InlineData("""{}""")]
    public async Task Reativacao_sem_fluxo_ou_com_mais_de_500_e_recusada(string corpo)
    {
        await using var ambiente = new AmbienteDaApi(containers);

        Assert.Equal(422, (await ambiente.EnviarAsync(AmbienteDaApi.Pedido(HttpMethod.Post, "/api/v1/fluxos/reativacoes", corpo))).Status);
        var muitos = new JsonObject { ["fluxoIds"] = new JsonArray([.. Enumerable.Range(0, 501).Select(i => (JsonNode)JsonValue.Create($"f-{i}"))]) };
        Assert.Equal(422, (await ambiente.EnviarAsync(AmbienteDaApi.Pedido(HttpMethod.Post, "/api/v1/fluxos/reativacoes", muitos.ToJsonString()))).Status);
    }
}

/// <summary>O cadastro das transmissoras (US5, T024).</summary>
public sealed class TransmissorasTests(ContainersFixture containers)
{
    [Fact]
    public async Task Cadastra_muda_com_versao_e_guarda_o_historico()
    {
        await using var ambiente = new AmbienteDaApi(containers);
        var corpo = $$"""{"organisationId":"{{AmbienteDaApi.BancoLento.ToUpperInvariant()}}","nome":"Banco Lento"}""";

        var criada = await ambiente.EnviarAsync(AmbienteDaApi.Pedido(HttpMethod.Post, "/api/v1/transmissoras", corpo));
        var repetida = await ambiente.EnviarAsync(AmbienteDaApi.Pedido(HttpMethod.Post, "/api/v1/transmissoras", corpo));
        var mudada = await ambiente.EnviarAsync(AmbienteDaApi.Pedido(HttpMethod.Patch, $"/api/v1/transmissoras/{AmbienteDaApi.BancoLento}", """{"ativa":false}""", ifMatch: "\"1\"", tipo: "application/merge-patch+json"));
        var velha = await ambiente.EnviarAsync(AmbienteDaApi.Pedido(HttpMethod.Patch, $"/api/v1/transmissoras/{AmbienteDaApi.BancoLento}", """{"nome":"X"}""", ifMatch: "\"1\"", tipo: "application/merge-patch+json"));
        var sem = await ambiente.EnviarAsync(AmbienteDaApi.Pedido(HttpMethod.Patch, $"/api/v1/transmissoras/{AmbienteDaApi.BancoLento}", """{"nome":"X"}""", tipo: "application/merge-patch+json"));
        var inexistente = await ambiente.EnviarAsync(AmbienteDaApi.Pedido(HttpMethod.Patch, $"/api/v1/transmissoras/{AmbienteDaApi.BancoEstavel}", """{"nome":"X"}""", ifMatch: "\"1\"", tipo: "application/merge-patch+json"));
        var campoProibido = await ambiente.EnviarAsync(AmbienteDaApi.Pedido(HttpMethod.Patch, $"/api/v1/transmissoras/{AmbienteDaApi.BancoLento}", """{"urlBase":"http://x"}""", ifMatch: "\"2\"", tipo: "application/merge-patch+json"));

        Assert.Equal(201, criada.Status);
        Assert.Equal("\"1\"", criada.Resposta.Headers.ETag!.Tag);
        Assert.Equal(AmbienteDaApi.BancoLento, criada.Corpo!["organisationId"]!.GetValue<string>());
        Assert.True(criada.Corpo!["ativa"]!.GetValue<bool>());
        Assert.Equal(409, repetida.Status);
        Assert.Equal(200, mudada.Status);
        Assert.False(mudada.Corpo!["ativa"]!.GetValue<bool>());
        Assert.Equal("\"2\"", mudada.Resposta.Headers.ETag!.Tag);
        Assert.Equal(412, velha.Status);
        Assert.Equal(428, sem.Status);
        Assert.Equal(404, inexistente.Status);
        Assert.Equal(422, campoProibido.Status);
        Assert.Equal(404, (await ambiente.GetAsync($"/api/v1/transmissoras/{AmbienteDaApi.BancoEstavel}")).Status);
        var lida = await ambiente.GetAsync($"/api/v1/transmissoras/{AmbienteDaApi.BancoLento}");
        Assert.Equal("\"2\"", lida.Resposta.Headers.ETag!.Tag);
        Assert.Single((await ambiente.GetAsync("/api/v1/transmissoras")).Corpo!["itens"]!.AsArray());

        var historico = await ambiente.GetAsync("/api/v1/configuracao/historico?secao=transmissoras");
        Assert.Equal(["alterar_transmissora", "cadastrar_transmissora"], historico.Corpo!["itens"]!.AsArray().Select(i => i!["acao"]!.GetValue<string>()));
        Assert.Equal(AmbienteDaApi.BancoLento, historico.Corpo!["itens"]![0]!["chave"]!.GetValue<string>());
        Assert.False(historico.Corpo!["itens"]![0]!["depois"]!["ativa"]!.GetValue<bool>());

        var viva = ambiente.Servicos.GetRequiredService<ConfiguracaoViva>();
        var limite = DateTime.UtcNow.AddSeconds(10);
        while (!viva.Desligada(AmbienteDaApi.BancoLento) && DateTime.UtcNow < limite)
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        Assert.True(viva.Desligada(AmbienteDaApi.BancoLento));
    }

    [Theory]
    [InlineData("""{"organisationId":"nao-e-uuid","nome":"Banco"}""")]
    [InlineData("""{"organisationId":"33333333-3333-4333-8333-333333333333","nome":""}""")]
    [InlineData("""{"organisationId":"33333333-3333-4333-8333-333333333333","nome":"Banco","referenciaDoCertificado":"cert"}""")]
    public async Task Cadastro_fora_do_contrato_e_recusado(string corpo)
    {
        await using var ambiente = new AmbienteDaApi(containers);

        Assert.Equal(422, (await ambiente.EnviarAsync(AmbienteDaApi.Pedido(HttpMethod.Post, "/api/v1/transmissoras", corpo))).Status);
    }
}

/// <summary>A saúde, as séries e os alertas pela API (US6, T027).</summary>
public sealed class SaudeDaApiTests(ContainersFixture containers)
{
    [Fact]
    public async Task A_saude_e_igual_a_do_painel()
    {
        await using var ambiente = new AmbienteDaApi(containers);
        var painel = await ambiente.Servicos.GetRequiredService<PainelDeSaude>().CalcularAsync(TestContext.Current.CancellationToken);

        var saude = await ambiente.GetAsync("/api/v1/saude");

        Assert.Equal(200, saude.Status);
        Assert.Equal(painel.Motivo, saude.Corpo!["motivo"]!.GetValue<string>());
        Assert.Equal(OpenFinance.Coletor.Dominio.Saude.Cores.Texto(painel.Semaforo), saude.Corpo!["semaforo"]!.GetValue<string>());
        Assert.NotNull(saude.Corpo!["instancias"]!["ativas"]);
    }

    [Fact]
    public async Task A_saude_traz_a_ultima_releitura_da_lista_e_a_ultima_que_deu_certo()
    {
        await using var ambiente = new AmbienteDaApi(containers);
        var ct = TestContext.Current.CancellationToken;
        var registro = ambiente.Servicos.GetRequiredService<IRegistroDeConferencias>();

        var antes = await ambiente.GetAsync("/api/v1/saude");
        Assert.Null(antes.Corpo!["releitura"]!["ultima"]);
        Assert.Null(antes.Corpo!["releitura"]!["ultimaComSucessoEm"]);

        var mudancas = new DecisaoDaConferencia(TipoDeConferencia.Mudancas, "agenda", new DateTimeOffset(2026, 11, 30, 21, 0, 0, TimeSpan.Zero));
        var ok = new DateTimeOffset(2026, 11, 30, 21, 26, 0, TimeSpan.Zero);
        var certa = await registro.IniciarAsync(mudancas, "i-1", ok, ct);
        await registro.ConcluirAsync(certa, true, new ContagemDaConferencia(1, 12, 10, 2, 0), null, ok.AddSeconds(1), ct);
        var falhou = ok.AddMinutes(3);
        var errada = await registro.IniciarAsync(mudancas, "i-1", falhou, ct);
        await registro.ConcluirAsync(errada, false, new ContagemDaConferencia(0, 0, 0, 0, 0), "a página 1 da lista não respondeu (NameResolutionError).", falhou.AddSeconds(9), ct);
        await registro.IniciarAsync(mudancas, "i-1", falhou.AddMinutes(1), ct);

        var depois = await ambiente.GetAsync("/api/v1/saude");

        var releitura = depois.Corpo!["releitura"]!;
        Assert.Equal("2026-11-30T21:26:00.000Z", releitura["ultimaComSucessoEm"]!.GetValue<string>());
        var ultima = releitura["ultima"]!;
        Assert.Equal("mudancas", ultima["tipo"]!.GetValue<string>());
        Assert.Equal("falha", ultima["resultado"]!.GetValue<string>());
        Assert.Equal("2026-11-30T21:29:00.000Z", ultima["inicio"]!.GetValue<string>());
        Assert.Equal("2026-11-30T21:29:09.000Z", ultima["fim"]!.GetValue<string>());
        Assert.Equal("a página 1 da lista não respondeu (NameResolutionError).", ultima["falha"]!.GetValue<string>());
        Assert.Equal(0, ultima["lidos"]!.GetValue<int>());
    }

    [Fact]
    public async Task A_serie_aceita_ate_24_h()
    {
        await using var ambiente = new AmbienteDaApi(containers);
        var fim = DateTimeOffset.UtcNow;

        var dia = await ambiente.GetAsync($"/api/v1/saude/series?de={Uri.EscapeDataString(fim.AddHours(-24).ToString("O"))}&ate={Uri.EscapeDataString(fim.ToString("O"))}");
        var longa = await ambiente.GetAsync($"/api/v1/saude/series?de={Uri.EscapeDataString(fim.AddHours(-25).ToString("O"))}&ate={Uri.EscapeDataString(fim.ToString("O"))}");
        var invertida = await ambiente.GetAsync($"/api/v1/saude/series?de={Uri.EscapeDataString(fim.ToString("O"))}&ate={Uri.EscapeDataString(fim.AddHours(-1).ToString("O"))}");

        Assert.Equal(200, dia.Status);
        Assert.Equal(422, longa.Status);
        Assert.Equal(422, invertida.Status);
        Assert.Equal(422, (await ambiente.GetAsync("/api/v1/saude/series")).Status);
    }

    [Fact]
    public async Task Os_alertas_vem_por_nivel_com_cursor()
    {
        await using var ambiente = new AmbienteDaApi(containers);
        var colecao = ambiente.Banco.GetCollection<BsonDocument>("alertas");
        var agora = DateTime.UtcNow;
        foreach (var (id, tipo, nivel, minutos) in new[] { ("a-1", "descarte", "vermelho", 3), ("a-2", "atraso_de_envio", "amarelo", 2), ("a-3", "envio_desistido", "vermelho", 1) })
        {
            await colecao.InsertOneAsync(
                new BsonDocument
                {
                    ["_id"] = id,
                    ["tipo"] = tipo,
                    ["nivel"] = nivel,
                    ["estado"] = "aberto",
                    ["transmissora"] = BsonNull.Value,
                    ["detalhe"] = "descarte nos últimos 5 min",
                    ["abertoEm"] = new BsonDateTime(agora.AddMinutes(-minutos)),
                    ["resolvidoEm"] = BsonNull.Value,
                },
                cancellationToken: TestContext.Current.CancellationToken);
        }

        var primeira = await ambiente.GetAsync("/api/v1/alertas?nivel=vermelho&limite=1");
        var segunda = await ambiente.GetAsync($"/api/v1/alertas?nivel=vermelho&limite=1&cursor={primeira.Corpo!["proximoCursor"]!.GetValue<string>()}");

        Assert.Equal("a-3", primeira.Corpo!["itens"]![0]!["alertaId"]!.GetValue<string>());
        Assert.Equal("a-1", segunda.Corpo!["itens"]![0]!["alertaId"]!.GetValue<string>());
        Assert.Null(segunda.Corpo!["proximoCursor"]);
        Assert.Equal(3, (await ambiente.GetAsync("/api/v1/alertas?estado=aberto")).Corpo!["itens"]!.AsArray().Count);
    }
}
