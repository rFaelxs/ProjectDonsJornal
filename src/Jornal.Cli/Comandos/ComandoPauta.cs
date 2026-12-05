using System.Globalization;
using Jornal.Core.Recuperacao;
using Jornal.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Jornal.Cli.Comandos;

/// <summary>
/// <c>jornal pauta [--apelido x] [--data 2026-11-06[T06:30]]</c> — imprime a pauta da edição
/// (spec 05, marco M3). Não chama LLM: mostra exatamente o que o redator vai receber.
/// </summary>
public static class ComandoPauta
{
    public static async Task<int> ExecutarAsync(IServiceProvider sp, Argumentos args, CancellationToken ct)
    {
        using var escopo = sp.CreateScope();
        var db = escopo.ServiceProvider.GetRequiredService<JornalDbContext>();
        var recuperador = escopo.ServiceProvider.GetRequiredService<IRecuperador>();

        var apelido = args.Valor("apelido");
        var usuario = await db.Usuarios
            .Include(u => u.Perfil)
            .Where(u => u.Perfil != null && (apelido == null || u.Apelido == apelido))
            .OrderBy(u => u.CriadoEm)
            .FirstOrDefaultAsync(ct);

        if (usuario?.Perfil is not { } perfil)
        {
            Console.Error.WriteLine(apelido is null
                ? "Nenhum perfil cadastrado. Faça o onboarding em /perfil/novo (dotnet run --project src/Jornal.Web)."
                : $"Usuário '{apelido}' não encontrado.");
            return 1;
        }

        var fuso = TimeZoneInfo.FindSystemTimeZoneById(perfil.Fuso);
        if (!TentarLerReferencia(args.Valor("data"), perfil.HorarioGeracao, fuso, out var agora))
        {
            Console.Error.WriteLine("Data inválida. Use --data 2026-11-06 ou --data 2026-11-06T06:30.");
            return 64;
        }

        var pauta = await recuperador.MontarPautaAsync(perfil, agora, ct);
        Imprimir(pauta, usuario.Apelido, fuso);
        return 0;
    }

    /// <summary>Sem hora, a referência é o horário do ciclo naquele dia, como no ciclo real.</summary>
    public static bool TentarLerReferencia(string? valor, TimeOnly horario, TimeZoneInfo fuso, out DateTimeOffset agora)
    {
        agora = DateTimeOffset.UtcNow;
        if (string.IsNullOrWhiteSpace(valor)) return true;

        DateTime local;
        if (DateOnly.TryParseExact(valor, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia))
            local = dia.ToDateTime(horario);
        else if (!DateTime.TryParseExact(valor, ["yyyy-MM-ddTHH:mm", "yyyy-MM-dd HH:mm"],
                     CultureInfo.InvariantCulture, DateTimeStyles.None, out local))
            return false;

        agora = new DateTimeOffset(local, fuso.GetUtcOffset(local));
        return true;
    }

    private static void Imprimir(PautaDaEdicao pauta, string apelido, TimeZoneInfo fuso)
    {
        var referencia = TimeZoneInfo.ConvertTime(pauta.Referencia, fuso);
        Console.WriteLine($"Pauta de {apelido} · perfil v{pauta.PerfilVersao} · referência {referencia:dd/MM/yyyy HH:mm}");
        Console.WriteLine($"{pauta.TotalMaterias} matérias, {pauta.Sugestoes.Count} sugestões, {pauta.Omitidos.Count} temas omitidos");

        string? secaoAtual = null;
        foreach (var assunto in pauta.Assuntos)
        {
            if (assunto.Secao != secaoAtual)
            {
                secaoAtual = assunto.Secao;
                Console.WriteLine();
                Console.WriteLine($"── {secaoAtual} ".PadRight(78, '─'));
            }
            ImprimirAssunto(assunto, fuso);
        }

        if (pauta.Sugestoes.Count > 0)
        {
            Console.WriteLine();
            Console.WriteLine($"── {MontadorDePauta.SecaoSugestoes} ".PadRight(78, '─'));
            foreach (var s in pauta.Sugestoes) ImprimirAssunto(s, fuso);
        }

        if (pauta.Omitidos.Count > 0)
        {
            Console.WriteLine();
            Console.WriteLine("── Omitidos (RN03) ".PadRight(78, '─'));
            foreach (var o in pauta.Omitidos.OrderByDescending(o => o.MelhorSimilaridade))
                Console.WriteLine($"  {o.Texto,-40} {o.Motivo,-24} melhor {o.MelhorSimilaridade:F3}");
        }
    }

    private static void ImprimirAssunto(Assunto a, TimeZoneInfo fuso, string recuo = "")
    {
        var rotulo = a.Tipo switch
        {
            Jornal.Core.Comum.TipoMateria.Principal => a.Formato == FormatoMateria.Duplo ? "PRINCIPAL A+B" : "PRINCIPAL",
            Jornal.Core.Comum.TipoMateria.Sugestao => "sugestão",
            _ => "matéria"
        };

        var profundidade = Jornal.Core.Geracao.ProfundidadeDaRedacao.De(a);
        var notaDeProfundidade = profundidade == a.Profundidade ? $"{a.Profundidade}" : $"{profundidade} (base curta; perfil pede {a.Profundidade})";
        Console.WriteLine($"{recuo}  [{rotulo}] score {a.Score:F3} = prioridade {a.Prioridade} × relevância {a.Relevancia:F3} · {a.NumeroDeFontes} fonte(s) · {notaDeProfundidade}");
        foreach (var t in a.Base)
            Console.WriteLine($"{recuo}    {t.RefPrompt,-5} {t.Similaridade:F3}  {Data(t.PublicadoEm, fuso)}  {t.Fonte,-18} {Corta(t.Texto, 70)}");
        foreach (var t in a.Relacionados)
            Console.WriteLine($"{recuo}    ↳ {t.RefPrompt,-3} {t.Similaridade:F3}  {Data(t.PublicadoEm, fuso)}  {t.Fonte,-18} {Corta(t.Texto, 70)}");

        if (a.Par is { } par)
        {
            Console.WriteLine($"{recuo}    + segundo assunto da manchete dupla:");
            ImprimirAssunto(par, fuso, recuo + "    ");
        }
    }

    private static string Data(DateTimeOffset d, TimeZoneInfo fuso) =>
        TimeZoneInfo.ConvertTime(d, fuso).ToString("dd/MM HH:mm", CultureInfo.InvariantCulture);

    public static string Corta(string texto, int max)
    {
        var linha = texto.ReplaceLineEndings(" ");
        return linha.Length <= max ? linha : linha[..(max - 1)] + "…";
    }
}
