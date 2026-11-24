using OpenFinance.Coletor.Host;

var app = Composicao.Montar(WebApplication.CreateBuilder(args));
await app.RunAsync().ConfigureAwait(false);

/// <summary>Ponto de entrada; visível para os testes com <c>WebApplicationFactory</c>.</summary>
public partial class Program
{
    protected Program()
    {
    }
}
