using Jornal.Core.Ciclo;
using Jornal.Core.Comum;
using Jornal.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Jornal.Infrastructure.Ciclo;

/// <summary>
/// Agendador do ciclo diário, hospedado no Jornal.Web (spec 07). A cada intervalo, confere os
/// perfis cujo horário já passou hoje e que ainda não têm edição de hoje, e roda um ciclo por
/// vez. Se a máquina estava desligada no horário, gera ao subir no mesmo dia; dias anteriores
/// ficam sem edição. A edição única por dia vem do banco, então reiniciar não duplica (CA-07.4).
/// </summary>
public class AgendadorEdicaoService(
    IServiceScopeFactory escopos,
    IOptions<JornalOptions> options,
    TimeProvider relogio,
    ILogger<AgendadorEdicaoService> log) : BackgroundService
{
    private readonly SemaphoreSlim _umCicloPorVez = new(1, 1);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var intervalo = TimeSpan.FromSeconds(Math.Max(10, options.Value.Agendador.IntervaloSegundos));
        log.LogInformation("Agendador do ciclo diário ligado, conferindo a cada {Segundos} s", intervalo.TotalSeconds);

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await VerificarAsync(ct);
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                log.LogError(e, "Agendador: falha ao conferir os perfis");
            }

            try
            {
                await Task.Delay(intervalo, relogio, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    /// <summary>Uma rodada: gera a edição de cada perfil que precisa, um de cada vez.</summary>
    public async Task VerificarAsync(CancellationToken ct)
    {
        await _umCicloPorVez.WaitAsync(ct);
        try
        {
            foreach (var usuarioId in await PerfisQuePrecisamGerarAsync(ct))
            {
                using var escopo = escopos.CreateScope();
                var ciclo = escopo.ServiceProvider.GetRequiredService<ICicloDiario>();

                try
                {
                    var resultado = await ciclo.ExecutarAsync(new PedidoDeCiclo(usuarioId), ct);
                    log.LogInformation("Agendador: ciclo de {Usuario} terminou {Status} {Erro}",
                        usuarioId, resultado.Status, resultado.Erro);
                }
                catch (RegraNegocioException e)
                {
                    log.LogInformation("Agendador: {Usuario} pulado: {Motivo}", usuarioId, e.Message);
                }
            }
        }
        finally
        {
            _umCicloPorVez.Release();
        }
    }

    private async Task<List<Guid>> PerfisQuePrecisamGerarAsync(CancellationToken ct)
    {
        using var escopo = escopos.CreateScope();
        var db = escopo.ServiceProvider.GetRequiredService<JornalDbContext>();

        var perfis = await db.Perfis.AsNoTracking()
            .Select(p => new { p.UsuarioId, p.HorarioGeracao, p.Fuso })
            .ToListAsync(ct);

        var agora = relogio.GetUtcNow();
        var resultado = new List<Guid>();

        foreach (var p in perfis)
        {
            var agoraLocal = TimeZoneInfo.ConvertTime(agora, Fuso(p.Fuso)).DateTime;
            var hoje = DateOnly.FromDateTime(agoraLocal);
            var jaTem = await db.Edicoes.AnyAsync(e => e.UsuarioId == p.UsuarioId && e.DataRef == hoje, ct);

            if (RegrasDoAgendador.PrecisaGerar(p.HorarioGeracao, agoraLocal, jaTem))
                resultado.Add(p.UsuarioId);
        }

        return resultado;
    }

    private static TimeZoneInfo Fuso(string id)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.Utc; }
    }
}
