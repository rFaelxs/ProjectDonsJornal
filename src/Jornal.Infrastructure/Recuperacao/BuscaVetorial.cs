using Jornal.Core.Recuperacao;
using Jornal.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using Pgvector;

namespace Jornal.Infrastructure.Recuperacao;

/// <summary>
/// A consulta do passo 1 da spec 05, compartilhada pela pauta, pelos relacionados e pelo
/// <c>jornal calibrar</c>. SQL cru porque o operador <c>&lt;=&gt;</c> é o que usa o HNSW.
/// </summary>
public class BuscaVetorial(JornalDbContext db)
{
    public async Task<IReadOnlyList<CandidatoTrecho>> BuscarAsync(
        float[] consulta,
        DateTimeOffset desde,
        DateTimeOffset ate,
        IReadOnlyCollection<Guid>? categorias,
        int limite,
        CancellationToken ct)
    {
        var conexao = (NpgsqlConnection)db.Database.GetDbConnection();
        if (conexao.State != System.Data.ConnectionState.Open)
            await conexao.OpenAsync(ct);

        await using var transacao = await conexao.BeginTransactionAsync(ct);

        await using (var ajuste = new NpgsqlCommand("SET LOCAL hnsw.iterative_scan = relaxed_order", conexao, transacao))
            await ajuste.ExecuteNonQueryAsync(ct);

        await using var cmd = new NpgsqlCommand($"""
            SELECT * FROM (
                SELECT t.id, t.item_id, t.texto, t.fonte, i.link, t.publicado_em, t.categoria_id,
                       t.embedding::real[] AS vetor,
                       1 - (t.embedding <=> @q) AS sim,
                       i.duplicata_de,
                       i.titulo
                FROM trecho t
                JOIN item i ON i.id = t.item_id
                WHERE t.publicado_em >= @desde
                  AND t.publicado_em <= @ate
                  {(categorias is { Count: > 0 } ? "AND t.categoria_id = ANY(@categorias)" : "")}
                ORDER BY t.embedding <=> @q
                LIMIT @limite
            ) r
            ORDER BY r.sim DESC
            """, conexao, transacao);

        cmd.Parameters.Add(new NpgsqlParameter("q", new Vector(consulta)));
        cmd.Parameters.Add(new NpgsqlParameter("desde", desde.ToUniversalTime()));
        cmd.Parameters.Add(new NpgsqlParameter("ate", ate.ToUniversalTime()));
        cmd.Parameters.Add(new NpgsqlParameter("limite", limite));
        if (categorias is { Count: > 0 })
            cmd.Parameters.Add(new NpgsqlParameter("categorias", NpgsqlDbType.Array | NpgsqlDbType.Uuid)
            {
                Value = categorias.ToArray()
            });

        var resultado = new List<CandidatoTrecho>();
        await using (var leitor = await cmd.ExecuteReaderAsync(ct))
        {
            while (await leitor.ReadAsync(ct))
                resultado.Add(new CandidatoTrecho(
                    TrechoId: leitor.GetGuid(0),
                    ItemId: leitor.GetGuid(1),
                    Texto: leitor.GetString(2),
                    Fonte: leitor.GetString(3),
                    Link: leitor.GetString(4),
                    PublicadoEm: leitor.GetFieldValue<DateTimeOffset>(5),
                    CategoriaId: leitor.GetGuid(6),
                    Embedding: leitor.GetFieldValue<float[]>(7),
                    Similaridade: leitor.GetDouble(8),
                    DuplicataDe: leitor.IsDBNull(9) ? null : leitor.GetGuid(9),
                    Titulo: leitor.GetString(10)));
        }

        await transacao.CommitAsync(ct);
        return resultado;
    }
}
