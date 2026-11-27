using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;
using MongoDB.Driver.Core.Clusters;
using MongoDB.Driver.Core.Connections;
using MongoDB.Driver.Core.Servers;
using OpenFinance.Coletor.Coleta.Operacao;
using OpenFinance.Coletor.Infra.Configuracao;
using OpenFinance.Coletor.Operacao.Api;

namespace OpenFinance.Coletor.Testes.Unidade.Operacao;

/// <summary>O banco fora do ar vira 503 pelos tipos do driver, não pelo nome da classe.</summary>
public class ProblemasTests
{
    private static readonly ConnectionId Conexao = new(new ServerId(new ClusterId(), new DnsEndPoint("mongo", 27017)));

    public static TheoryData<Exception> ErrosDoBancoFora => new()
    {
        new MongoConnectionException(Conexao, "conexão recusada"),
        new MongoConnectionClosedException(Conexao),
        new MongoNotPrimaryException(Conexao, new BsonDocument("find", "x"), new BsonDocument("ok", 0)),
        new MongoNodeIsRecoveringException(Conexao, new BsonDocument("find", "x"), new BsonDocument("ok", 0)),
    };

    [Theory]
    [MemberData(nameof(ErrosDoBancoFora))]
    public void O_classificador_reconhece_o_banco_fora(Exception erro) =>
        Assert.True(new ClassificadorDeFalhasMongo().BancoIndisponivel(erro));

    [Fact]
    public void O_classificador_nao_confunde_outros_erros()
    {
        var classificador = new ClassificadorDeFalhasMongo();
        Assert.False(classificador.BancoIndisponivel(new InvalidOperationException("MongoConnection no nome não conta")));
        Assert.False(classificador.BancoIndisponivel(new MongoClientException("configuração errada")));
    }

    [Fact]
    public void Com_o_classificador_o_banco_fora_vira_503()
    {
        var contexto = Contexto(new ClassificadorDeFalhasMongo());

        var resultado = Problemas.De(contexto, new MongoConnectionException(Conexao, "conexão recusada"));

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, Assert.IsAssignableFrom<IStatusCodeHttpResult>(resultado).StatusCode);
    }

    [Fact]
    public void Sem_classificador_o_erro_sobe()
    {
        Assert.Null(Problemas.De(Contexto(null), new MongoConnectionException(Conexao, "conexão recusada")));
        Assert.Null(Problemas.De(new DefaultHttpContext(), new InvalidOperationException("outro")));
    }

    [Fact]
    public void Timeout_e_socket_viram_503_sem_classificador()
    {
        var contexto = new DefaultHttpContext();
        Assert.Equal(503, Assert.IsAssignableFrom<IStatusCodeHttpResult>(Problemas.De(contexto, new TimeoutException())).StatusCode);
        Assert.Equal(503, Assert.IsAssignableFrom<IStatusCodeHttpResult>(Problemas.De(contexto, new System.Net.Sockets.SocketException())).StatusCode);
    }

    private static DefaultHttpContext Contexto(IClassificadorDeFalhas? classificador)
    {
        var servicos = new ServiceCollection();
        if (classificador is not null)
        {
            servicos.AddSingleton(classificador);
        }

        return new DefaultHttpContext { RequestServices = servicos.BuildServiceProvider() };
    }
}
