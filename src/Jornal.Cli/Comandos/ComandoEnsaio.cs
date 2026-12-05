using System.Globalization;
using System.Text;
using Jornal.Core.Geracao;
using Jornal.Core.Recuperacao;
using Jornal.Infrastructure.Comum;
using Jornal.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Jornal.Cli.Comandos;

/// <summary>
/// <c>jornal gerar --ensaio [--apelido x] [--data AAAA-MM-DD[THH:mm]] [--saida arquivo.md]</c> —
/// monta a pauta, redige e verifica com o acervo atual, sem coleta e sem gravar edição. Grava um
/// relatório com cada matéria ao lado dos trechos que a originaram, no formato da conferência do
/// CA-06.6 (<c>docs/conferencia-das-materias.md</c>). Serve para medir uma mudança de prompt sem
/// refazer as edições da demo.
/// </summary>
public static class ComandoEnsaio
{
    private static readonly TimeZoneInfo Brasilia = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    public static async Task<int> ExecutarAsync(IServiceProvider sp, Argumentos args, CancellationToken ct)
    {
        using var escopo = sp.CreateScope();
        var db = escopo.ServiceProvider.GetRequiredService<JornalDbContext>();
        var recuperador = escopo.ServiceProvider.GetRequiredService<IRecuperador>();
        var redator = escopo.ServiceProvider.GetRequiredService<IRedator>();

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

        var fuso = TimeZoneInfo.FindSystemTimeZoneById(perfil.Fuso);
        if (!ComandoPauta.TentarLerReferencia(args.Valor("data"), perfil.HorarioGeracao, fuso, out var agora))
        {
            Console.Error.WriteLine("Data inválida. Use --data 2026-11-06 ou --data 2026-11-06T06:30.");
            return 64;
        }

        Console.WriteLine($"Ensaio de {usuario.Apelido}: pauta, redação e verificação, sem gravar edição...");
        var pauta = await recuperador.MontarPautaAsync(perfil, agora, ct);
        if (pauta.Assuntos.Count == 0)
        {
            Console.Error.WriteLine("A pauta saiu vazia: não há material no acervo para este perfil.");
            return 1;
        }

        var rascunho = await redator.RedigirAsync(pauta, ct);

        var relatorio = Relatorio(usuario.Apelido, agora, rascunho);
        var arquivo = args.Valor("saida") ?? Path.Combine(
            LocalizadorDeArquivos.RaizDoProjeto(), "data", "ensaios",
            $"{usuario.Apelido.ToLowerInvariant()}-{TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Brasilia):yyyy-MM-dd-HHmm}.md");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(arquivo))!);
        await File.WriteAllTextAsync(arquivo, relatorio, ct);

        Console.WriteLine();
        Console.WriteLine($"  {rascunho.PromptVersao} · {rascunho.ModeloChat}");
        foreach (var m in rascunho.Aprovadas)
            Console.WriteLine($"  {"",-14} {m.Assunto?.Secao,-22} {ComandoPauta.Corta(m.Titulo, 70)}");
        foreach (var (m, motivo) in rascunho.Descartadas)
            Console.WriteLine($"  ✗ {motivo,-12} {m.Assunto?.Secao,-22} {ComandoPauta.Corta(m.Titulo, 70)}");
        Console.WriteLine();
        Console.WriteLine($"  Relatório: {Path.GetFullPath(arquivo)}");
        return 0;
    }

    private static string Relatorio(string apelido, DateTimeOffset agora, EdicaoRascunho r)
    {
        var sb = new StringBuilder();
        var quando = TimeZoneInfo.ConvertTime(agora, Brasilia);
        sb.AppendLine($"# Ensaio · {apelido} · {quando.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)}");
        sb.AppendLine();
        sb.AppendLine($"{r.PromptVersao} · {r.ModeloChat} · {r.Aprovadas.Count} aprovadas, {r.Descartadas.Count} descartadas.");
        sb.AppendLine("Nada foi gravado: a edição do dia continua a mesma.");

        var n = 0;
        foreach (var m in r.Aprovadas) Materia(sb, ++n, m, null);
        foreach (var (m, motivo) in r.Descartadas) Materia(sb, ++n, m, motivo);
        return sb.ToString();
    }

    private static void Materia(StringBuilder sb, int n, MateriaRascunho m, string? motivo)
    {
        var assunto = m.Assunto;
        var profundidade = assunto is null ? "" : $" · {ProfundidadeDaRedacao.De(assunto)}".ToLowerInvariant();
        sb.AppendLine();
        sb.AppendLine($"## {n}. {(motivo is null ? "" : $"[descartada: {motivo}] ")}{m.Titulo}");
        sb.AppendLine();
        sb.AppendLine($"{assunto?.Secao}{profundidade} · fontes usadas: {string.Join(", ", m.FontesUsadas)}");
        sb.AppendLine();
        sb.AppendLine($"**Linha fina:** {m.LinhaFina}");
        if (!string.IsNullOrWhiteSpace(m.Texto))
        {
            sb.AppendLine();
            sb.AppendLine($"**Texto:** {m.Texto}");
        }

        foreach (var rel in m.Relacionados)
            sb.AppendLine($"\n**Relacionado {rel.Ref}:** {rel.Frase}{(rel.Status is null ? "" : $" ({rel.Status})")}");

        if (assunto is null) return;
        sb.AppendLine();
        sb.AppendLine("Trechos:");
        foreach (var t in assunto.Base.Concat(assunto.Par?.Base ?? []).Concat(assunto.Relacionados).Concat(assunto.Par?.Relacionados ?? []))
        {
            var data = TimeZoneInfo.ConvertTime(t.PublicadoEm, Brasilia).ToString("dd/MM HH:mm", CultureInfo.InvariantCulture);
            sb.AppendLine($"- `{t.RefPrompt}` {t.Fonte}, {data}: {t.Texto.ReplaceLineEndings(" ")}");
        }
    }
}
