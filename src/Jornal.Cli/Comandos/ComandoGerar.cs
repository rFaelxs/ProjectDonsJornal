using System.Globalization;
using Jornal.Core.Ciclo;
using Jornal.Core.Comum;
using Jornal.Core.Geracao;
using Jornal.Infrastructure.Comum;
using Jornal.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Jornal.Cli.Comandos;

/// <summary>
/// <c>jornal gerar [--apelido x] [--data AAAA-MM-DD] [--sem-coleta] [--refazer]</c> — roda o
/// ciclo diário na hora (spec 07). <c>--data</c> gera a "edição seguinte" da demo sem esperar
/// o dia virar (spec 09).
/// </summary>
public static class ComandoGerar
{
    public static async Task<int> ExecutarAsync(IServiceProvider sp, Argumentos args, CancellationToken ct)
    {
        using var escopo = sp.CreateScope();
        var db = escopo.ServiceProvider.GetRequiredService<JornalDbContext>();
        var ciclo = escopo.ServiceProvider.GetRequiredService<ICicloDiario>();
        var edicoes = escopo.ServiceProvider.GetRequiredService<IEdicoesService>();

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

        DateTimeOffset? referencia = null;
        if (args.Valor("data") is { } data)
        {
            if (!DateOnly.TryParseExact(data, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia))
            {
                Console.Error.WriteLine("Data inválida. Use --data 2026-11-07.");
                return 64;
            }

            var fuso = TimeZoneInfo.FindSystemTimeZoneById(perfil.Fuso);
            var local = dia.ToDateTime(perfil.HorarioGeracao);
            referencia = new DateTimeOffset(local, fuso.GetUtcOffset(local));
        }

        var pedido = new PedidoDeCiclo(usuario.Id, referencia, args.TemFlag("sem-coleta"), args.TemFlag("refazer"));
        Console.WriteLine($"Gerando a edição de {usuario.Apelido}" +
                          (pedido.SemColeta ? " com o acervo atual (sem coleta)..." : " (coleta, indexação, pauta, redação, PDF)..."));

        ResultadoCiclo resultado;
        try
        {
            resultado = await ciclo.ExecutarAsync(pedido, ct);
        }
        catch (RegraNegocioException e)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }

        if (!resultado.Sucesso)
        {
            Console.Error.WriteLine($"Falhou na etapa {resultado.EtapaFinal}: {resultado.Erro}");
            if (await edicoes.UltimaProntaAsync(usuario.Id, ct) is { } ultima)
                Console.Error.WriteLine($"A entrega continua mostrando a edição nº {ultima.Numero} de {ultima.DataRef:dd/MM} (RN09).");
            return 1;
        }

        var edicao = await db.Edicoes.AsNoTracking().Include(e => e.Materias)
            .FirstAsync(e => e.Id == resultado.EdicaoId, ct);

        Console.WriteLine();
        Console.WriteLine($"  Edição nº {edicao.Numero} de {edicao.DataRef:dd/MM/yyyy} · {edicao.Paginas} página(s) · {edicao.ModeloChat}");
        foreach (var m in edicao.Materias.OrderBy(m => m.Ordem))
        {
            var situacao = MontadorDeEdicao.Publicada(m) ? "  " : $"✗ {m.MotivoDescarte}";
            Console.WriteLine($"  {situacao,-14} {m.Secao,-22} {ComandoPauta.Corta(m.Titulo, 70)}");
        }

        Console.WriteLine();
        Console.WriteLine($"  PDF: {LocalizadorDeArquivos.NoProjeto(edicao.PdfCaminho!)}");
        if (resultado.ItensColetados > 0 || resultado.TrechosIndexados > 0)
            Console.WriteLine($"  Coleta: {resultado.ItensColetados} itens novos, {resultado.TrechosIndexados} trechos indexados");

        return 0;
    }
}
