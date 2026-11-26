using System.Globalization;
using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta.Operacao;
using OpenFinance.Coletor.Coleta.Saude;
using OpenFinance.Coletor.Dominio.Configuracao;
using OpenFinance.Coletor.Infra.Saude;

namespace OpenFinance.Coletor.Infra.Configuracao;

/// <summary>Os alertas da spec 007 paginados por <c>abertoEm</c> e <c>_id</c>, do mais novo para o mais antigo.</summary>
public sealed class AlertasPaginadosMongo(IMongoDatabase banco) : IAlertasPaginados
{
    private readonly IMongoCollection<BsonDocument> _colecao = (banco ?? throw new ArgumentNullException(nameof(banco))).GetCollection<BsonDocument>(ColecoesDaSaude.Alertas);

    public async Task<Pagina<Alerta>> ListarAsync(string? estado, string? nivel, int limite, string? depoisDe, CancellationToken cancellationToken)
    {
        var f = Builders<BsonDocument>.Filter;
        var filtro = f.Empty;
        if (estado is not null)
        {
            filtro &= f.Eq("estado", estado);
        }

        if (nivel is not null)
        {
            filtro &= f.Eq("nivel", nivel);
        }

        if (depoisDe is not null)
        {
            var partes = depoisDe.Split('|', 2);
            if (partes.Length != 2 || !long.TryParse(partes[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ms))
            {
                throw new CursorInvalidoException();
            }

            var em = DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime;
            filtro &= f.Lt("abertoEm", em) | (f.Eq("abertoEm", em) & f.Lt("_id", partes[1]));
        }

        var documentos = await _colecao.Find(filtro).Sort(Builders<BsonDocument>.Sort.Descending("abertoEm").Descending("_id")).Limit(limite + 1)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var itens = documentos.Take(limite).Select(d => new Alerta(
            d["_id"].AsString,
            d["tipo"].AsString,
            d["nivel"].AsString,
            d["estado"].AsString,
            d["transmissora"].IsBsonNull ? null : d["transmissora"].AsString,
            d["detalhe"].AsString,
            ColecoesDaSaude.Data(d, "abertoEm")!.Value,
            ColecoesDaSaude.Data(d, "resolvidoEm"))).ToList();
        var proxima = documentos.Count > limite
            ? string.Create(CultureInfo.InvariantCulture, $"{itens[^1].AbertoEm.ToUnixTimeMilliseconds()}|{itens[^1].AlertaId}")
            : null;
        return new Pagina<Alerta>(itens, proxima);
    }
}
