using Jornal.Core.Ciclo;
using Jornal.Core.Coleta;
using Jornal.Core.Comum;
using Jornal.Core.Geracao;
using Jornal.Core.Recuperacao;
using Jornal.Infrastructure.Pdf;
using Jornal.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Jornal.Infrastructure.Ciclo;

/// <summary>
/// O ciclo diário da spec 07: coleta → indexação → recuperação → geração → persistência →
/// renderização → entrega. Cada etapa fica registrada em <c>ciclo_execucao</c>. Se algo falhar
/// da indexação em diante, a edição do dia fica <c>falhou</c> e a entrega mostra a última pronta
/// (RN09).
///
/// A edição é gravada antes do PDF, com status <c>gerando</c>: assim o corte por espaço marca
/// as matérias no banco e uma falha na renderização deixa rastro.
/// </summary>
public class CicloDiarioService(
    JornalDbContext db,
    IColetaService coleta,
    IIndexador indexador,
    IRecuperador recuperador,
    IRedator redator,
    Diagramador diagramador,
    IEntregaEdicao entrega,
    IOptions<JornalOptions> options,
    TimeProvider relogio,
    ILogger<CicloDiarioService> log) : ICicloDiario
{
    public const string SemMaterial = "sem_material";

    public async Task<ResultadoCiclo> ExecutarAsync(PedidoDeCiclo pedido, CancellationToken ct)
    {
        var perfil = await db.Perfis.Include(p => p.Usuario)
            .FirstOrDefaultAsync(p => p.UsuarioId == pedido.UsuarioId, ct)
            ?? throw new RegraNegocioException("RF33", "Usuário sem perfil: faça o onboarding antes de gerar.");

        var fuso = Fuso(perfil.Fuso);
        var referencia = pedido.Referencia ?? relogio.GetUtcNow();
        var dataRef = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(referencia, fuso).DateTime);

        var edicao = await db.Edicoes.Include(e => e.Materias)
            .FirstOrDefaultAsync(e => e.UsuarioId == perfil.UsuarioId && e.DataRef == dataRef, ct);

        if (edicao is not null && !pedido.Refazer)
            throw new RegraNegocioException("CA-07.4",
                $"Já existe a edição nº {edicao.Numero} de {dataRef:dd/MM/yyyy}. Use --refazer para gerar de novo.");

        var ciclo = new CicloExecucao
        {
            UsuarioId = perfil.UsuarioId,
            IniciadoEm = relogio.GetUtcNow(),
            EtapaAtual = EtapaCiclo.Coleta
        };
        db.CiclosExecucao.Add(ciclo);
        await db.SaveChangesAsync(ct);

        using var escopo = log.BeginScope(new Dictionary<string, object> { ["CicloId"] = ciclo.Id });
        log.LogInformation("Ciclo de {Apelido} para {Data:dd/MM/yyyy}", perfil.Usuario!.Apelido, dataRef);

        try
        {
            if (!pedido.SemColeta)
            {
                await Etapa(ciclo, EtapaCiclo.Coleta, ct);
                var resumo = await coleta.ColetarAsync(ct);
                ciclo.ItensColetados = resumo.ItensNovos;
                if (resumo.TodosFalharam)
                    log.LogWarning("Nenhum feed respondeu; a edição usa só o acervo que já existe (RF17)");

                await Etapa(ciclo, EtapaCiclo.Indexacao, ct);
                ciclo.TrechosIndexados = await indexador.IndexarPendentesAsync(ct);
            }

            await Etapa(ciclo, EtapaCiclo.Recuperacao, ct);
            var numeroDaEdicao = edicao?.Numero
                                 ?? (await db.Edicoes.Where(e => e.UsuarioId == perfil.UsuarioId).MaxAsync(e => (int?)e.Numero, ct) ?? 0) + 1;
            var pauta = await recuperador.MontarPautaAsync(perfil, referencia, ct, numeroDaEdicao);
            if (pauta.Assuntos.Count == 0) throw new FalhaDoCiclo(SemMaterial);

            await Etapa(ciclo, EtapaCiclo.Geracao, ct);
            var rascunho = await redator.RedigirAsync(pauta, ct);

            await Etapa(ciclo, EtapaCiclo.Persistencia, ct);
            edicao ??= await NovaEdicaoAsync(perfil.UsuarioId, dataRef, ct);
            edicao.Status = StatusEdicao.Gerando;
            edicao.PdfCaminho = null;
            db.Materias.RemoveRange(edicao.Materias);
            MontadorDeEdicao.Preencher(edicao, pauta, rascunho);
            await db.SaveChangesAsync(ct);

            await Etapa(ciclo, EtapaCiclo.Renderizacao, ct);
            var gravada = await db.Edicoes.AsNoTracking()
                .Include(e => e.Materias).ThenInclude(m => m.Fontes).ThenInclude(f => f.Item)
                .FirstAsync(e => e.Id == edicao.Id, ct);

            var fechadaEm = relogio.GetUtcNow();
            var impressa = EdicaoImpressa.De(gravada, options.Value.Edicao.Nome,
                options.Value.Edicao.EnderecoAvaliacao.Replace("{numero}", edicao.Numero.ToString()), fuso, fechadaEm);
            if (impressa.Materias.Count == 0) throw new FalhaDoCiclo("todas_as_materias_descartadas");

            var diagramada = await diagramador.DiagramarAsync(impressa, ct);
            foreach (var materia in edicao.Materias.Where(m => diagramada.Cortadas.Contains(m.Id)))
                materia.MotivoDescarte = MontadorDeEdicao.MotivoSemEspaco;

            await Etapa(ciclo, EtapaCiclo.Entrega, ct);
            edicao.PdfCaminho = await entrega.EntregarAsync(edicao, perfil.Usuario.Apelido, diagramada.Pdf, ct);
            edicao.Paginas = diagramada.Paginas;
            edicao.GeradaEm = fechadaEm;
            edicao.Status = StatusEdicao.Pronta;

            ciclo.Status = StatusCiclo.Ok;
            ciclo.EdicaoId = edicao.Id;
            ciclo.TerminadoEm = relogio.GetUtcNow();
            await db.SaveChangesAsync(ct);

            log.LogInformation("Edição nº {Numero} pronta: {Paginas} página(s), {Caminho}",
                edicao.Numero, edicao.Paginas, edicao.PdfCaminho);

            return Resultado(ciclo, null);
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            var motivo = e is FalhaDoCiclo f ? f.Motivo : e.Message;
            log.LogError(e, "Ciclo falhou na etapa {Etapa}: {Motivo}", ciclo.EtapaAtual, motivo);

            db.ChangeTracker.Clear();
            await RegistrarFalhaAsync(ciclo.Id, perfil.UsuarioId, dataRef, motivo, ct);
            return Resultado(ciclo, motivo) with { Status = StatusCiclo.Falhou };
        }
    }

    /// <summary>
    /// RN09: o ciclo fica <c>falhou</c> com etapa e erro, e a edição do dia também, sem PDF. A
    /// edição pronta de outro dia não é tocada.
    /// </summary>
    private async Task RegistrarFalhaAsync(Guid cicloId, Guid usuarioId, DateOnly dataRef, string motivo, CancellationToken ct)
    {
        var ciclo = await db.CiclosExecucao.FirstAsync(c => c.Id == cicloId, ct);
        var edicao = await db.Edicoes.FirstOrDefaultAsync(e => e.UsuarioId == usuarioId && e.DataRef == dataRef, ct)
                     ?? await NovaEdicaoAsync(usuarioId, dataRef, ct);

        edicao.Status = StatusEdicao.Falhou;
        edicao.PdfCaminho = null;

        ciclo.Status = StatusCiclo.Falhou;
        ciclo.Erro = $"{ciclo.EtapaAtual}: {motivo}";
        ciclo.EdicaoId = edicao.Id;
        ciclo.TerminadoEm = relogio.GetUtcNow();
        await db.SaveChangesAsync(ct);
    }

    private async Task<Edicao> NovaEdicaoAsync(Guid usuarioId, DateOnly dataRef, CancellationToken ct)
    {
        var numero = (await db.Edicoes.Where(e => e.UsuarioId == usuarioId).MaxAsync(e => (int?)e.Numero, ct) ?? 0) + 1;
        var edicao = new Edicao { UsuarioId = usuarioId, DataRef = dataRef, Numero = numero };
        db.Edicoes.Add(edicao);
        return edicao;
    }

    private async Task Etapa(CicloExecucao ciclo, EtapaCiclo etapa, CancellationToken ct)
    {
        ciclo.EtapaAtual = etapa;
        await db.SaveChangesAsync(ct);
    }

    private static ResultadoCiclo Resultado(CicloExecucao ciclo, string? erro) =>
        new(ciclo.Id, ciclo.Status, ciclo.EtapaAtual, ciclo.EdicaoId, ciclo.ItensColetados, ciclo.TrechosIndexados, erro);

    private static TimeZoneInfo Fuso(string id)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.Utc; }
    }

    /// <summary>Falha esperada do ciclo, com um código curto em vez de exceção técnica.</summary>
    private sealed class FalhaDoCiclo(string motivo) : Exception(motivo)
    {
        public string Motivo { get; } = motivo;
    }
}
