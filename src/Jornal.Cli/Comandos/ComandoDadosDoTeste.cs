using Jornal.Core.Feedback;
using Jornal.Infrastructure.Comum;
using Microsoft.Extensions.DependencyInjection;

namespace Jornal.Cli.Comandos;

/// <summary>
/// <c>exportar-teste [--saida pasta]</c> e <c>excluir-usuario &lt;apelido&gt; --confirmar</c>
/// (spec 08, RNF06). A exclusão é irreversível, então só roda com <c>--confirmar</c>.
/// </summary>
public static class ComandoDadosDoTeste
{
    public static async Task<int> ExportarAsync(IServiceProvider sp, Argumentos args, CancellationToken ct)
    {
        using var escopo = sp.CreateScope();
        var dados = escopo.ServiceProvider.GetRequiredService<IDadosDoTeste>();

        var pasta = LocalizadorDeArquivos.NoProjeto(args.Valor("saida") ?? Path.Combine("data", "demo", "exportacao"));
        var arquivos = await dados.ExportarAsync(pasta, ct);

        Console.WriteLine($"Exportado em {pasta}:");
        foreach (var a in arquivos) Console.WriteLine($"  {Path.GetFileName(a),-24} {File.ReadAllLines(a).Length - 1} linha(s)");
        Console.WriteLine("Comentários passam pela remoção de e-mails, telefones e CPFs.");
        return 0;
    }

    public static async Task<int> ExcluirAsync(IServiceProvider sp, Argumentos args, CancellationToken ct)
    {
        var apelido = args.Posicional();
        if (string.IsNullOrWhiteSpace(apelido))
        {
            Console.Error.WriteLine("Uso: jornal excluir-usuario <apelido> --confirmar");
            return 64;
        }

        if (!args.TemFlag("confirmar"))
        {
            Console.Error.WriteLine($"Isto apaga o perfil, as avaliações, as edições e os PDFs de {apelido}. O acervo de notícias fica.");
            Console.Error.WriteLine("Rode de novo com --confirmar para prosseguir.");
            return 1;
        }

        using var escopo = sp.CreateScope();
        var excluiu = await escopo.ServiceProvider.GetRequiredService<IDadosDoTeste>().ExcluirUsuarioAsync(apelido, ct);

        Console.WriteLine(excluiu ? $"{apelido} foi excluído." : $"Usuário {apelido} não encontrado.");
        return excluiu ? 0 : 1;
    }
}
