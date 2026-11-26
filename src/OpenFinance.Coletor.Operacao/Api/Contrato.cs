using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace OpenFinance.Coletor.Operacao.Api;

/// <summary>O contrato OpenAPI escrito à mão, servido como está, e a Swagger UI apontando para ele (research R7).</summary>
public static class ContratoDaApi
{
    public const string Caminho = "/swagger/coletor-operacao.yaml";

    /// <summary>O YAML embutido no assembly, a partir de <c>openapi/coletor-operacao.yaml</c>.</summary>
    public static string Yaml()
    {
        using var recurso = typeof(ContratoDaApi).Assembly.GetManifestResourceStream("coletor-operacao.yaml")
            ?? throw new InvalidOperationException("o contrato coletor-operacao.yaml não foi embutido.");
        using var leitor = new StreamReader(recurso);
        return leitor.ReadToEnd();
    }

    public static void MapearContrato(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var yaml = Yaml();
        app.MapGet(Caminho, () => Results.Text(yaml, "application/yaml"));
    }

    public static IApplicationBuilder UsarSwaggerUi(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.UseSwaggerUI(o =>
        {
            o.RoutePrefix = "swagger";
            o.DocumentTitle = "API de operação do Coletor";
            o.SwaggerEndpoint(Caminho, "API de operação do Coletor");
        });
    }
}
