using System.Globalization;
using Jornal.Core.Comum;
using Jornal.Infrastructure.Persistencia;
using Jornal.Infrastructure.Recuperacao;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Jornal.Cli.Comandos;

/// <summary>
/// Calibração dos limiares com dados reais (spec 09, marco M3).
/// <list type="bullet">
///   <item><c>calibrar --tema "texto"</c>: os N trechos mais próximos da janela, com a
///   similaridade, para escolher <c>LimiarSimilaridade</c>.</item>
///   <item><c>calibrar --pares</c>: pares de trechos de fontes diferentes por similaridade,
///   para escolher <c>LimiarMesmoFato</c> e conferir <c>LimiarDuplicata</c>.</item>
/// </list>
/// </summary>
public static class ComandoCalibrar
{
    public static async Task<int> ExecutarAsync(IServiceProvider sp, Argumentos args, CancellationToken ct)
    {
        using var escopo = sp.CreateScope();
        var s = escopo.ServiceProvider;

        var horas = int.TryParse(args.Valor("horas"), out var h) ? h : 24;
        var ate = DateTimeOffset.UtcNow;
        var desde = ate.AddHours(-horas);

        if (args.TemFlag("pares"))
            return await ParesAsync(s.GetRequiredService<JornalDbContext>(), desde, ate, args, ct);

        var tema = args.Valor("tema");
        if (string.IsNullOrWhiteSpace(tema))
        {
            Console.Error.WriteLine("Uso: jornal calibrar --tema \"texto\" [--categoria slug] [--horas 24] [--top 20]");
            Console.Error.WriteLine("     jornal calibrar --pares [--min 0.75] [--horas 24]");
            return 64;
        }

        var db = s.GetRequiredService<JornalDbContext>();
        var gerador = s.GetRequiredService<IEmbeddingGenerator<string, Embedding<float>>>();
        var busca = s.GetRequiredService<BuscaVetorial>();
        var opcoes = s.GetRequiredService<IOptions<JornalOptions>>().Value.Recuperacao;
        var top = int.TryParse(args.Valor("top"), out var t) ? t : 20;

        Guid[]? categorias = null;
        if (args.Valor("categoria") is { } slug)
        {
            var id = await db.Categorias.Where(c => c.Slug == slug).Select(c => (Guid?)c.Id).FirstOrDefaultAsync(ct);
            if (id is null)
            {
                Console.Error.WriteLine($"Categoria '{slug}' não existe.");
                return 64;
            }
            categorias = [id.Value];
        }

        var vetor = (await gerador.GenerateAsync([tema], cancellationToken: ct))[0].Vector.ToArray();
        var trechos = await busca.BuscarAsync(vetor, desde, ate, categorias, top, ct);

        Console.WriteLine($"\"{tema}\" · últimas {horas}h · {trechos.Count} trechos · limiar atual {opcoes.LimiarSimilaridade:F2}");
        Console.WriteLine();

        var fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
        var marcouLimiar = false;
        foreach (var c in trechos)
        {
            if (!marcouLimiar && c.Similaridade < opcoes.LimiarSimilaridade)
            {
                Console.WriteLine($"  ─ ─ ─ limiar {opcoes.LimiarSimilaridade:F2} ─ ─ ─");
                marcouLimiar = true;
            }
            var data = TimeZoneInfo.ConvertTime(c.PublicadoEm, fuso).ToString("dd/MM HH:mm", CultureInfo.InvariantCulture);
            Console.WriteLine($"  {c.Similaridade:F3}  {data}  {ComandoPauta.Corta(c.Fonte, 18),-18} {ComandoPauta.Corta(c.Texto, 80)}");
        }

        return 0;
    }

    private static async Task<int> ParesAsync(
        JornalDbContext db, DateTimeOffset desde, DateTimeOffset ate, Argumentos args, CancellationToken ct)
    {
        var minimo = double.TryParse(args.Valor("min"), CultureInfo.InvariantCulture, out var m) ? m : 0.75;

        var trechos = await db.Trechos.AsNoTracking()
            .Where(t => t.PublicadoEm >= desde && t.PublicadoEm <= ate && t.Embedding != null)
            .Select(t => new { t.Texto, t.Fonte, t.Embedding })
            .ToListAsync(ct);

        var pares = new List<(double Sim, string A, string FonteA, string B, string FonteB)>();
        for (var i = 0; i < trechos.Count; i++)
        for (var j = i + 1; j < trechos.Count; j++)
        {
            if (trechos[i].Fonte == trechos[j].Fonte) continue;
            var sim = Vetores.SimilaridadeCosseno(trechos[i].Embedding!, trechos[j].Embedding!);
            if (sim >= minimo)
                pares.Add((sim, trechos[i].Texto, trechos[i].Fonte, trechos[j].Texto, trechos[j].Fonte));
        }

        Console.WriteLine($"{trechos.Count} trechos na janela · {pares.Count} pares de fontes diferentes com similaridade ≥ {minimo:F2}");
        Console.WriteLine();

        double[] faixas = [minimo, 0.80, 0.82, 0.85, 0.90, 0.93, 1.01];
        for (var f = 0; f < faixas.Length - 1; f++)
        {
            if (faixas[f + 1] <= faixas[f]) continue;
            var n = pares.Count(p => p.Sim >= faixas[f] && p.Sim < faixas[f + 1]);
            Console.WriteLine($"  [{faixas[f]:F2}, {Math.Min(faixas[f + 1], 1):F2}) {n,5}");
        }

        Console.WriteLine();
        foreach (var p in pares.OrderByDescending(p => p.Sim).Take(int.TryParse(args.Valor("top"), out var t) ? t : 25))
        {
            Console.WriteLine($"  {p.Sim:F3}  {ComandoPauta.Corta(p.FonteA, 16),-16} {ComandoPauta.Corta(p.A, 70)}");
            Console.WriteLine($"         {ComandoPauta.Corta(p.FonteB, 16),-16} {ComandoPauta.Corta(p.B, 70)}");
        }

        return 0;
    }
}
