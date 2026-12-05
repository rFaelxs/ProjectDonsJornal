using Jornal.Core.Coleta;
using Jornal.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Jornal.Cli.Comandos;

/// <summary>
/// <c>jornal limpar-acervo [--simular] [--amostra N]</c> — aplica a <see cref="LimpezaDoResumo"/>
/// aos itens coletados antes dela. O item que muda tem o resumo regravado e os trechos refeitos,
/// com embedding novo. Ninguém aponta para <c>trecho</c> (a matéria guarda o item), então refazer
/// os trechos não quebra edição antiga. Com <c>--simular</c>, só mostra o antes e o depois.
/// </summary>
public static class ComandoLimparAcervo
{
    public static async Task<int> ExecutarAsync(IServiceProvider sp, Argumentos args, CancellationToken ct)
    {
        using var escopo = sp.CreateScope();
        var db = escopo.ServiceProvider.GetRequiredService<JornalDbContext>();
        var indexador = escopo.ServiceProvider.GetRequiredService<IIndexador>();

        var simular = args.TemFlag("simular");
        var amostra = int.TryParse(args.Valor("amostra"), out var n) ? n : 8;

        var itens = await db.Itens.Where(i => i.DuplicataDe == null).ToListAsync(ct);
        var mudados = itens
            .Select(i => (Item: i, Limpo: LimpezaDoResumo.Limpar(i.Resumo)))
            .Where(x => x.Limpo != x.Item.Resumo)
            .ToList();

        var removidos = mudados.Sum(x => x.Item.Resumo.Length - x.Limpo.Length);
        Console.WriteLine($"{mudados.Count} de {itens.Count} itens têm ruído ({removidos} caracteres a remover).");

        foreach (var (item, limpo) in mudados.OrderBy(_ => Random.Shared.Next()).Take(amostra))
        {
            Console.WriteLine();
            Console.WriteLine($"── {item.Fonte} · {item.Titulo}");
            Console.WriteLine($"   antes : {item.Resumo}");
            Console.WriteLine($"   depois: {limpo}");
        }

        if (simular || mudados.Count == 0) return 0;

        var ids = mudados.Select(x => x.Item.Id).ToList();
        foreach (var (item, limpo) in mudados) item.Resumo = limpo;
        await db.SaveChangesAsync(ct);
        await db.Trechos.Where(t => ids.Contains(t.ItemId)).ExecuteDeleteAsync(ct);

        Console.WriteLine();
        Console.WriteLine("Refazendo os trechos (gera embeddings; pode demorar)...");
        var trechos = await indexador.IndexarPendentesAsync(ct);
        var duplicatas = await db.Itens.CountAsync(i => ids.Contains(i.Id) && i.DuplicataDe != null, ct);
        Console.WriteLine($"{trechos} trechos refeitos; {duplicatas} itens viraram duplicata de outro depois de limpos.");
        return 0;
    }
}
