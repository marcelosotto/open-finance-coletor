using OpenFinance.Coletor.Catalogo.Leitura;
using OpenFinance.Coletor.Catalogo.Travamento;
using OpenFinance.Coletor.Ferramentas;
using OpenFinance.Coletor.Ferramentas.Comandos;

return await Roteador.Executar(args, Console.Out).ConfigureAwait(false);

namespace OpenFinance.Coletor.Ferramentas
{
    /// <summary>Despacha os comandos da ferramenta de build (contracts/ferramenta-de-build.md).</summary>
    internal static class Roteador
    {
        public const string Ajuda = """
            Uso: dotnet run --project tools/OpenFinance.Coletor.Ferramentas -- <comando> [opções]

              specs baixar        [--lock specs.lock.json] [--pasta .specs/<commit>] [--token <token>]
              specs verificar     [--lock specs.lock.json] [--pasta .specs/<commit>]
              specs diferencas    --base <lock> --novo <lock> [--resumo <arquivo.md>] [--token <token>]
              catalogo gerar      [--lock specs.lock.json] [--pasta .specs/<commit>] [--saida <catalogo.json>]
              catalogo conferir   [--lock specs.lock.json] [--pasta .specs/<commit>] [--saida <catalogo.json>]
              cobertura conferir  --relatorios <glob> [--dominio 100] [--total 80] [--filtro-dominio "A.*;B.*"]
              envio carga         [--eventos-por-segundo 1000] [--duracao 00:10:00] [--mqd <url>] [--pcm <url>] [--parar mqd|pcm] [--parar-por 00:02:00]
              gateway carga       [--chamadas-por-segundo 200] [--duracao 00:05:00] [--gateway <url com prefixo>] [--proxy <url com prefixo>] [--consentimento <id>]
              carga preparar      [--simulador http://simulator:8081] [--total 1000000] [--semente 42] [--consentimentos 20000] [--perfil cliente-comum] [--servidores redpanda:9092] [--saida /carga/saida]
              carga saude         --saida <arquivo> [--operacao http://coletor:8080] [--token <token de serviço>]
              carga relatorio     [--pasta /carga/saida] [--ingestor-pcm http://ingestor-pcm:8080] [--esperar 00:00:30] [--saida <arquivo.md>]
              consentimentos exemplo  [--saida <eventos.json>]
              consentimentos publicar --arquivo <eventos.json> [--servidores localhost:19192] [--topico consentimentos] [--pular N]
              fluxos listar       [--transmissora <id>] [--familia <f>] [--estado em_quarentena|bloqueado] [--mongo <conexão>]
              fluxos reativar     [--transmissora <id>] [--familia <f>] [--estado ...] [--fluxos id1,id2] --usuario <u> --motivo <m> [--mongo ...] [--proxy <url>] [--token <t>] [--redis <conexão>]
              fluxos configuracao [--mongo <conexão>]
              fluxos configurar   --arquivo <config.json> --versao <n> --usuario <u> --motivo <m> [--mongo <conexão>]
              saude               [--mongo <conexão>] [--redis <conexão>]
              saude series        --de <data-hora> --ate <data-hora> [--transmissora <id>] [--mongo <conexão>]
              saude alertas       [--estado aberto|resolvido] [--nivel vermelho|amarelo|informativo] [--mongo <conexão>]
            """;

        public static async Task<int> Executar(string[] args, TextWriter saida, HttpMessageHandler? handler = null)
        {
            // "saude" sozinho é um comando de uma palavra; os outros têm duas.
            var palavras = args is ["saude", ..] && (args.Length == 1 || args[1].StartsWith("--", StringComparison.Ordinal)) ? 1 : 2;
            var comando = string.Join(' ', args.Take(palavras));
            var opcoes = new Opcoes(args.Skip(palavras));
            try
            {
                return comando switch
                {
                    "specs baixar" => await BaixarSpecs.Executar(opcoes, saida, handler).ConfigureAwait(false),
                    "specs verificar" => await VerificarSpecs.Executar(opcoes, saida).ConfigureAwait(false),
                    "specs diferencas" => await DiferencasDasSpecs.Executar(opcoes, saida, handler).ConfigureAwait(false),
                    "catalogo gerar" => await GerarCatalogo.Executar(opcoes, saida).ConfigureAwait(false),
                    "catalogo conferir" => await ConferirCatalogo.Executar(opcoes, saida).ConfigureAwait(false),
                    "cobertura conferir" => await ConferirCobertura.Executar(opcoes, saida).ConfigureAwait(false),
                    "envio carga" => await CargaDeEnvio.Executar(opcoes, saida).ConfigureAwait(false),
                    "gateway carga" => await CargaDoGateway.Executar(opcoes, saida).ConfigureAwait(false),
                    "carga preparar" => await Carga.Preparar(opcoes, saida).ConfigureAwait(false),
                    "carga saude" => await Carga.Saude(opcoes, saida).ConfigureAwait(false),
                    "carga relatorio" => await Carga.Relatorio(opcoes, saida).ConfigureAwait(false),
                    "consentimentos exemplo" => await ConsentimentosExemplo.Executar(opcoes, saida).ConfigureAwait(false),
                    "consentimentos publicar" => await ConsentimentosPublicar.Executar(opcoes, saida).ConfigureAwait(false),
                    "fluxos listar" => await Fluxos.Listar(opcoes, saida).ConfigureAwait(false),
                    "fluxos reativar" => await Fluxos.Reativar(opcoes, saida).ConfigureAwait(false),
                    "fluxos configuracao" => await Fluxos.Configuracao(opcoes, saida).ConfigureAwait(false),
                    "fluxos configurar" => await Fluxos.Configurar(opcoes, saida).ConfigureAwait(false),
                    "saude" => await ComandosDaSaude.Painel(opcoes, saida).ConfigureAwait(false),
                    "saude series" => await ComandosDaSaude.Series(opcoes, saida).ConfigureAwait(false),
                    "saude alertas" => await ComandosDaSaude.Alertas(opcoes, saida).ConfigureAwait(false),
                    _ => await MostrarAjuda(saida).ConfigureAwait(false),
                };
            }
            catch (Exception erro) when (erro is TravaInvalidaException or SpecInvalidaException or RecursoInvalidoException)
            {
                await saida.WriteLineAsync($"FALHA {erro.Message}").ConfigureAwait(false);
                return 1;
            }
        }

        private static async Task<int> MostrarAjuda(TextWriter saida)
        {
            await saida.WriteLineAsync(Ajuda).ConfigureAwait(false);
            return 1;
        }
    }
}
