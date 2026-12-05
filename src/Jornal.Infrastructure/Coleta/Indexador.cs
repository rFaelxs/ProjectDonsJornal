using Jornal.Core.Coleta;
using Jornal.Core.Comum;
using Jornal.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Pgvector;

namespace Jornal.Infrastructure.Coleta;

/// <summary>
/// Gera embeddings e trechos dos itens pendentes (RF14) e aplica a etapa 2 da deduplicação,
/// por similaridade de conteúdo (RF15).
///
/// Idempotente: processa só itens sem trechos e sem <c>duplicata_de</c>, então rodar duas
/// vezes não duplica nada.
///
/// Uma indexação por vez, entre processos: a coleta diária do Agendador do Windows e o ciclo
/// do site podem coincidir, e os dois liam os mesmos pendentes; o segundo a gravar batia no
/// índice único <c>(item_id, ordem)</c> e o ciclo do dia falhava. Um <c>pg_advisory_lock</c>
/// faz o segundo esperar o primeiro e indexar só o que sobrou.
/// </summary>
public class Indexador(
    JornalDbContext db,
    IEmbeddingGenerator<string, Embedding<float>> gerador,
    IOptions<JornalOptions> options,
    ILogger<Indexador> log) : IIndexador
{
    /// <summary>Chave do <c>pg_advisory_lock</c> da indexação; vale para o banco inteiro.</summary>
    private const long ChaveDaIndexacao = 4_042_000_014;

    public async Task<int> IndexarPendentesAsync(CancellationToken ct)
    {
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            await TravarAsync(ct);
            try
            {
                return await IndexarAsync(ct);
            }
            finally
            {
                await db.Database.ExecuteSqlAsync(
                    $"SELECT pg_advisory_unlock({ChaveDaIndexacao})", CancellationToken.None);
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    /// <summary>
    /// Tenta a trava sem esperar; se outro processo estiver indexando, avisa e espera por ele.
    /// A trava é da sessão, por isso a conexão fica aberta até o <c>pg_advisory_unlock</c>.
    /// </summary>
    private async Task TravarAsync(CancellationToken ct)
    {
        var livre = await db.Database
            .SqlQuery<bool>($"SELECT pg_try_advisory_lock({ChaveDaIndexacao}) AS \"Value\"")
            .SingleAsync(ct);

        if (livre) return;

        log.LogInformation("Outra indexação está em andamento; esperando ela terminar.");
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_lock({ChaveDaIndexacao})", ct);
    }

    private async Task<int> IndexarAsync(CancellationToken ct)
    {
        var opcoes = options.Value;

        var pendentes = await db.Itens
            .Where(i => i.DuplicataDe == null && i.Trechos.Count == 0)
            .OrderBy(i => i.PublicadoEm)
            .ToListAsync(ct);

        if (pendentes.Count == 0)
        {
            log.LogInformation("Nenhum item pendente de indexação.");
            return 0;
        }

        log.LogInformation("Indexando {Total} itens pendentes", pendentes.Count);

        var trechosGravados = 0;
        var duplicatas = 0;

        foreach (var lote in pendentes.Chunk(opcoes.Ai.Embedding.TamanhoLote))
        {
            ct.ThrowIfCancellationRequested();

            var textos = new List<string>();
            var donos = new List<(Item Item, int Ordem)>();

            foreach (var item in lote)
            {
                var divididos = DivisorDeTrechos.Dividir(item.Titulo, item.Resumo);
                for (var ordem = 0; ordem < divididos.Count; ordem++)
                {
                    textos.Add(divididos[ordem]);
                    donos.Add((item, ordem));
                }
            }

            if (textos.Count == 0) continue;

            var vetores = await gerador.GenerateAsync(textos, cancellationToken: ct);

            if (vetores.Count != textos.Count)
                throw new InvalidOperationException(
                    $"O gerador devolveu {vetores.Count} embeddings para {textos.Count} textos.");

            var aceitosNoLote = new List<(Guid ItemId, float[] Vetor)>();

            for (var i = 0; i < donos.Count; i++)
            {
                var (item, ordem) = donos[i];
                var vetor = vetores[i].Vector.ToArray();

                if (vetor.Length != JornalDbContext.DimensoesEmbedding)
                    throw new InvalidOperationException(
                        $"O modelo devolveu {vetor.Length} dimensões, mas o schema espera " +
                        $"{JornalDbContext.DimensoesEmbedding}. Confira Jornal:Ai:Embedding:Model.");

                if (ordem == 0)
                {
                    var original = AcharMuitoSimilarNoLote(vetor, aceitosNoLote)
                                   ?? await AcharMuitoSimilarAsync(vetor, item, ct);

                    if (original is { } originalId)
                    {
                        item.DuplicataDe = originalId;
                        duplicatas++;
                        log.LogDebug(
                            "Item {Titulo} marcado como duplicata de {Original}",
                            item.Titulo, originalId);
                        continue;
                    }

                    aceitosNoLote.Add((item.Id, vetor));
                }

                if (item.DuplicataDe is not null) continue;

                db.Trechos.Add(new Trecho
                {
                    ItemId = item.Id,
                    Ordem = ordem,
                    Texto = textos[i],
                    Embedding = vetor,
                    PublicadoEm = item.PublicadoEm,
                    CategoriaId = item.CategoriaId,
                    Fonte = item.Fonte
                });

                trechosGravados++;
            }

            await db.SaveChangesAsync(ct);
        }

        log.LogInformation(
            "Indexação: {Trechos} trechos gravados, {Duplicatas} itens marcados como duplicata",
            trechosGravados, duplicatas);

        return trechosGravados;
    }

    /// <summary>
    /// Compara com os itens já aceitos no lote corrente, que ainda não foram gravados.
    /// Comparar em memória aqui é barato: o lote tem no máximo <c>TamanhoLote</c> itens.
    /// </summary>
    private Guid? AcharMuitoSimilarNoLote(
        float[] vetor, List<(Guid ItemId, float[] Vetor)> aceitos)
    {
        var limiar = options.Value.Coleta.LimiarDuplicata;

        foreach (var (itemId, outro) in aceitos)
            if (Vetores.SimilaridadeCosseno(vetor, outro) >= limiar)
                return itemId;

        return null;
    }

    /// <summary>
    /// Procura um trecho já indexado com similaridade de cosseno ≥ <c>LimiarDuplicata</c>
    /// dentro da janela de comparação (RF15).
    ///
    /// SQL cru porque é consulta vetorial: o operador <c>&lt;=&gt;</c> do pgvector é o que
    /// usa o índice HNSW, e nenhuma tradução do EF chega nele.
    /// </summary>
    private async Task<Guid?> AcharMuitoSimilarAsync(float[] vetor, Item item, CancellationToken ct)
    {
        var opcoes = options.Value.Coleta;
        var desde = item.ColetadoEm.AddHours(-opcoes.DuplicataJanelaHoras);

        var conexao = db.Database.GetDbConnection();
        if (conexao.State != System.Data.ConnectionState.Open)
            await conexao.OpenAsync(ct);

        await using var cmd = conexao.CreateCommand();
        cmd.CommandText = """
            SELECT t.item_id, 1 - (t.embedding <=> @vetor) AS sim
            FROM trecho t
            WHERE t.publicado_em >= @desde
              AND t.item_id <> @itemId
            ORDER BY t.embedding <=> @vetor
            LIMIT 1
            """;

        cmd.Parameters.Add(new NpgsqlParameter("vetor", new Vector(vetor)));
        cmd.Parameters.Add(new NpgsqlParameter("desde", desde));
        cmd.Parameters.Add(new NpgsqlParameter("itemId", item.Id));

        await using var leitor = await cmd.ExecuteReaderAsync(ct);
        if (!await leitor.ReadAsync(ct)) return null;

        var itemId = leitor.GetGuid(0);
        var similaridade = leitor.GetDouble(1);

        return similaridade >= opcoes.LimiarDuplicata ? itemId : null;
    }
}
