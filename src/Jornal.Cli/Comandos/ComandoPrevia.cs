using Jornal.Core.Comum;
using Jornal.Core.Geracao;
using Jornal.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Jornal.Cli.Comandos;

/// <summary>
/// <c>jornal previa [--apelido x] [--numero N] [--saida pasta] [--pdf]</c> — grava cada página da
/// edição em PNG, com o mesmo renderizador do PDF. Sem <c>--numero</c>, usa a última edição pronta;
/// sem <c>--saida</c>, grava ao lado do PDF (<c>2026-11-06-n1-p1.png</c>). Com <c>--pdf</c>, também
/// regrava o PDF da edição com o renderizador atual, sem chamar o LLM: serve depois de mudar o design.
/// </summary>
public static class ComandoPrevia
{
    public static async Task<int> ExecutarAsync(IServiceProvider sp, Argumentos args, CancellationToken ct)
    {
        using var escopo = sp.CreateScope();
        var db = escopo.ServiceProvider.GetRequiredService<JornalDbContext>();
        var edicoes = escopo.ServiceProvider.GetRequiredService<IEdicoesService>();
        var renderizador = escopo.ServiceProvider.GetRequiredService<IEdicaoRenderer>();
        var opcoes = escopo.ServiceProvider.GetRequiredService<IOptions<JornalOptions>>().Value;

        var apelido = args.Valor("apelido");
        var usuario = await db.Usuarios.Include(u => u.Perfil)
            .Where(u => u.Perfil != null && (apelido == null || u.Apelido == apelido))
            .OrderBy(u => u.CriadoEm)
            .FirstOrDefaultAsync(ct);

        if (usuario?.Perfil is not { } perfil)
        {
            Console.Error.WriteLine(apelido is null ? "Nenhum perfil cadastrado." : $"Usuário '{apelido}' não encontrado.");
            return 1;
        }

        int numero;
        if (args.Valor("numero") is { } texto)
        {
            if (!int.TryParse(texto, out numero))
            {
                Console.Error.WriteLine("Número inválido. Use --numero 3.");
                return 64;
            }
        }
        else if (await edicoes.UltimaProntaAsync(usuario.Id, ct) is { } ultima)
        {
            numero = ultima.Numero;
        }
        else
        {
            Console.Error.WriteLine($"{usuario.Apelido} ainda não tem edição pronta.");
            return 1;
        }

        if (await edicoes.ObterAsync(usuario.Id, numero, ct) is not { Status: StatusEdicao.Pronta } edicao)
        {
            Console.Error.WriteLine($"A edição nº {numero} de {usuario.Apelido} não existe ou não está pronta.");
            return 1;
        }

        var fuso = TimeZoneInfo.FindSystemTimeZoneById(perfil.Fuso);
        var impressa = EdicaoImpressa.De(edicao, opcoes.Edicao.Nome,
            opcoes.Edicao.EnderecoAvaliacao.Replace("{numero}", numero.ToString()), fuso,
            edicao.GeradaEm ?? DateTimeOffset.UtcNow);

        var pasta = args.Valor("saida") ?? Path.Combine(RaizDoRepositorio(), opcoes.Entrega.Pasta, usuario.Apelido.ToLowerInvariant());
        Directory.CreateDirectory(pasta);

        var paginas = await renderizador.RenderPaginasAsync(impressa, ct);
        for (var i = 0; i < paginas.Count; i++)
        {
            var arquivo = Path.Combine(pasta, $"{edicao.DataRef:yyyy-MM-dd}-n{numero}-p{i + 1}.png");
            await File.WriteAllBytesAsync(arquivo, paginas[i], ct);
            Console.WriteLine(arquivo);
        }

        if (args.TemFlag("pdf") && edicao.PdfCaminho is { } caminho)
        {
            var arquivo = Path.Combine(RaizDoRepositorio(), caminho);
            await File.WriteAllBytesAsync(arquivo, await renderizador.RenderPdfAsync(impressa, ct), ct);
            await db.Edicoes.Where(x => x.Id == edicao.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Paginas, paginas.Count), ct);
            Console.WriteLine($"{arquivo} ({paginas.Count} {(paginas.Count == 1 ? "página" : "páginas")})");
        }

        return 0;
    }

    /// <summary>A pasta do <c>Jornal.slnx</c>, a mesma raiz em que a entrega grava os PDFs.</summary>
    private static string RaizDoRepositorio()
    {
        var pasta = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (pasta is not null && !File.Exists(Path.Combine(pasta.FullName, "Jornal.slnx")))
            pasta = pasta.Parent;
        return pasta?.FullName ?? Directory.GetCurrentDirectory();
    }
}
