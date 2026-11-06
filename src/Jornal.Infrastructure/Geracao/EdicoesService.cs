using Jornal.Core.Geracao;
using Jornal.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace Jornal.Infrastructure.Geracao;

/// <summary>Consultas das edições (spec 07, entrega na página web; RN09).</summary>
public class EdicoesService(JornalDbContext db) : IEdicoesService
{
    public async Task<IReadOnlyList<ResumoDaEdicao>> ListarAsync(Guid usuarioId, CancellationToken ct) =>
        await Resumos(db.Edicoes.Where(e => e.UsuarioId == usuarioId).OrderByDescending(e => e.DataRef))
            .ToListAsync(ct);

    public Task<Edicao?> ObterAsync(Guid usuarioId, int numero, CancellationToken ct) =>
        db.Edicoes.AsNoTracking()
            .Include(e => e.Materias).ThenInclude(m => m.Fontes).ThenInclude(f => f.Item)
            .Include(e => e.Avaliacao)
            .FirstOrDefaultAsync(e => e.UsuarioId == usuarioId && e.Numero == numero, ct);

    public Task<ResumoDaEdicao?> UltimaProntaAsync(Guid usuarioId, CancellationToken ct) =>
        Resumos(db.Edicoes
                .Where(e => e.UsuarioId == usuarioId && e.Status == StatusEdicao.Pronta)
                .OrderByDescending(e => e.DataRef))
            .FirstOrDefaultAsync(ct);

    public Task<ResumoDaEdicao?> DoDiaAsync(Guid usuarioId, DateOnly data, CancellationToken ct) =>
        Resumos(db.Edicoes.Where(e => e.UsuarioId == usuarioId && e.DataRef == data))
            .FirstOrDefaultAsync(ct);

    private static IQueryable<ResumoDaEdicao> Resumos(IQueryable<Edicao> edicoes) =>
        edicoes.AsNoTracking().Select(e => new ResumoDaEdicao(
            e.Id, e.Numero, e.DataRef, e.Status, e.Paginas, e.GeradaEm, e.PdfCaminho,
            e.Materias.Count(m => m.Verificada && m.MotivoDescarte == null),
            e.Materias.Count(m => !m.Verificada || m.MotivoDescarte != null),
            e.ModeloChat,
            e.Avaliacao != null ? e.Avaliacao.Nota : null));
}
