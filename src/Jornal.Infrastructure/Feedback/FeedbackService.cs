using Jornal.Core.Comum;
using Jornal.Core.Feedback;
using Jornal.Core.Geracao;
using Jornal.Core.Perfis;
using Jornal.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Jornal.Infrastructure.Feedback;

/// <summary>
/// Avaliação, interpretação, confirmação e histórico (spec 08). A confirmação é o único ponto
/// que muda o perfil, e só muda o que o leitor marcou (RN10, CA-08.2).
/// </summary>
public class FeedbackService(
    JornalDbContext db,
    IInterpretadorFeedback interpretador,
    IEmbeddingGenerator<string, Embedding<float>> gerador,
    IOptions<JornalOptions> options,
    TimeProvider relogio,
    ILogger<FeedbackService> log) : IFeedbackService
{
    public async Task<AvaliacaoRegistrada> AvaliarAsync(
        Guid usuarioId, int numeroDaEdicao, NovaAvaliacao nova, CancellationToken ct)
    {
        if (nova.Nota is < 1 or > 5) throw new RegraNegocioException("RF36", "A nota vai de 1 a 5.");

        var edicao = await db.Edicoes.Include(e => e.Materias).Include(e => e.Avaliacao).ThenInclude(a => a!.Ajustes)
            .FirstOrDefaultAsync(e => e.UsuarioId == usuarioId && e.Numero == numeroDaEdicao, ct)
            ?? throw new RegraNegocioException("RF36", $"A edição nº {numeroDaEdicao} não existe.");

        if (edicao.Status != StatusEdicao.Pronta)
            throw new RegraNegocioException("RF36", "Só dá para avaliar uma edição pronta.");

        var avaliacao = edicao.Avaliacao;
        if (avaliacao is not null && !await EditavelAsync(usuarioId, edicao, avaliacao, ct))
            throw new RegraNegocioException("RF36",
                "Esta avaliação já não pode ser alterada: a próxima edição foi gerada ou ajustes dela já foram confirmados.");

        var secoes = nova.Secoes
            .Where(s => edicao.Materias.Any(m => m.Secao == s.Key && MontadorDeEdicao.Publicada(m)))
            .ToDictionary(s => s.Key, s => s.Value);

        var contexto = await ContextoAsync(usuarioId, nova with { Secoes = secoes }, ct);
        var interpretacao = await interpretador.InterpretarAsync(contexto, ct);

        if (avaliacao is null)
        {
            avaliacao = new Avaliacao { EdicaoId = edicao.Id, CriadaEm = relogio.GetUtcNow() };
            db.Avaliacoes.Add(avaliacao);
        }
        else
        {
            db.AjustesPerfil.RemoveRange(avaliacao.Ajustes.Where(a => a.Status == StatusAjuste.Proposto));
        }

        avaliacao.Nota = nova.Nota;
        avaliacao.Comentario = Limpar(nova.Comentario);
        avaliacao.NovoTopico = Limpar(nova.NovoTopico);
        avaliacao.SecoesAvaliadas = secoes;

        foreach (var proposto in interpretacao.Ajustes)
            db.AjustesPerfil.Add(new AjustePerfil
            {
                Avaliacao = avaliacao,
                Tipo = proposto.Tipo,
                Payload = proposto.Payload,
                Justificativa = proposto.Justificativa
            });

        await db.SaveChangesAsync(ct);
        log.LogInformation("Edição nº {Numero} avaliada com {Nota}: {Ajustes} ajuste(s) proposto(s) ({Origem})",
            numeroDaEdicao, nova.Nota, interpretacao.Ajustes.Count, interpretacao.PorRegras ? "regras" : "LLM");

        return (await ObterAsync(usuarioId, numeroDaEdicao, ct))! with { InterpretadoPorRegras = interpretacao.PorRegras };
    }

    public async Task<AvaliacaoRegistrada?> ObterAsync(Guid usuarioId, int numeroDaEdicao, CancellationToken ct)
    {
        var edicao = await db.Edicoes.AsNoTracking().Include(e => e.Avaliacao).ThenInclude(a => a!.Ajustes)
            .FirstOrDefaultAsync(e => e.UsuarioId == usuarioId && e.Numero == numeroDaEdicao, ct);
        if (edicao?.Avaliacao is not { } a) return null;

        return new AvaliacaoRegistrada(
            a.Id, numeroDaEdicao, a.Nota, a.Comentario, a.NovoTopico, a.SecoesAvaliadas,
            a.Ajustes.OrderBy(x => x.Status).ThenBy(x => x.Tipo)
                .Select(x => new AjusteParaConfirmar(
                    x.Id, x.Tipo, PayloadDeAjuste.Ler(x.Payload)?.Descricao ?? x.Tipo.ToString(),
                    x.Justificativa, x.Status, x.AplicadoNaVersao))
                .ToList(),
            InterpretadoPorRegras: false,
            Editavel: await EditavelAsync(usuarioId, edicao, a, ct));
    }

    public async Task<int?> ConfirmarAsync(
        Guid usuarioId, Guid avaliacaoId, IReadOnlyCollection<Guid> confirmados, CancellationToken ct)
    {
        var avaliacao = await db.Avaliacoes.Include(a => a.Ajustes).Include(a => a.Edicao)
            .FirstOrDefaultAsync(a => a.Id == avaliacaoId && a.Edicao!.UsuarioId == usuarioId, ct)
            ?? throw new RegraNegocioException("RF40", "Avaliação não encontrada.");

        var pendentes = avaliacao.Ajustes.Where(a => a.Status == StatusAjuste.Proposto).ToList();
        if (pendentes.Count == 0) return null;

        var marcados = pendentes.Where(a => confirmados.Contains(a.Id)).ToList();
        foreach (var rejeitado in pendentes.Except(marcados)) rejeitado.Status = StatusAjuste.Rejeitado;

        if (marcados.Count == 0)
        {
            await db.SaveChangesAsync(ct);
            return null;
        }

        var perfil = await db.Perfis.Include(p => p.Categorias).Include(p => p.Temas)
            .FirstAsync(p => p.UsuarioId == usuarioId, ct);
        var categorias = await db.Categorias.AsNoTracking().ToDictionaryAsync(c => c.Slug, c => c.Id, ct);
        var proximaEdicao = (await db.Edicoes.Where(e => e.UsuarioId == usuarioId).MaxAsync(e => (int?)e.Numero, ct) ?? 0) + 1;

        var novos = AplicadorDeAjustes.Aplicar(perfil, marcados, categorias, proximaEdicao);

        if (novos.Count > 0)
        {
            var vetores = await gerador.GenerateAsync(novos.Select(t => RegrasPerfil.TextoParaEmbedding(t.Texto)).ToList(), cancellationToken: ct);
            for (var i = 0; i < novos.Count; i++) novos[i].Embedding = vetores[i].Vector.ToArray();
        }

        foreach (var ajuste in marcados)
            ajuste.Status = ajuste.AplicadoNaVersao is null ? StatusAjuste.Rejeitado : StatusAjuste.Confirmado;

        await db.SaveChangesAsync(ct);
        log.LogInformation("{Confirmados} ajuste(s) confirmados; perfil na versão {Versao}, valendo a partir da edição nº {Proxima}",
            marcados.Count(a => a.Status == StatusAjuste.Confirmado), perfil.Versao, proximaEdicao);

        return marcados.Any(a => a.Status == StatusAjuste.Confirmado) ? perfil.Versao : null;
    }

    public async Task<IReadOnlyList<EventoDoHistorico>> HistoricoAsync(Guid usuarioId, CancellationToken ct)
    {
        var edicoes = await db.Edicoes.AsNoTracking().Include(e => e.Avaliacao).ThenInclude(a => a!.Ajustes)
            .Where(e => e.UsuarioId == usuarioId).OrderBy(e => e.Numero).ToListAsync(ct);

        var eventos = new List<EventoDoHistorico>();
        foreach (var e in edicoes)
        {
            var nota = e.Avaliacao is { } av ? $"nota {av.Nota}/5" : "sem avaliação";
            eventos.Add(new EventoDoHistorico(
                e.GeradaEm ?? new DateTimeOffset(e.DataRef.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
                TipoDeEvento.Edicao, $"Edição nº {e.Numero} de {e.DataRef:dd/MM/yyyy}",
                $"{nota} · perfil v{e.PerfilVersao}", e.Status.ToString(), e.PerfilVersao));

            foreach (var a in e.Avaliacao?.Ajustes.Where(a => a.Status != StatusAjuste.Proposto) ?? [])
                eventos.Add(new EventoDoHistorico(
                    e.Avaliacao!.CriadaEm, TipoDeEvento.Ajuste,
                    PayloadDeAjuste.Ler(a.Payload)?.Descricao ?? a.Tipo.ToString(),
                    a.Justificativa,
                    a.Status == StatusAjuste.Confirmado ? $"Confirmado (perfil v{a.AplicadoNaVersao})" : "Rejeitado",
                    a.AplicadoNaVersao));
        }

        return eventos.OrderBy(e => e.Quando).ThenBy(e => e.Tipo).ToList();
    }

    /// <summary>Editável até a próxima edição ser gerada e enquanto nenhum ajuste dela foi confirmado (spec 08).</summary>
    private async Task<bool> EditavelAsync(Guid usuarioId, Edicao edicao, Avaliacao avaliacao, CancellationToken ct) =>
        avaliacao.Ajustes.All(a => a.Status != StatusAjuste.Confirmado) &&
        !await db.Edicoes.AnyAsync(e => e.UsuarioId == usuarioId && e.Numero > edicao.Numero, ct);

    private async Task<ContextoDeFeedback> ContextoAsync(Guid usuarioId, NovaAvaliacao nova, CancellationToken ct)
    {
        var perfil = await db.Perfis.AsNoTracking()
            .Include(p => p.Categorias).ThenInclude(c => c.Categoria!).ThenInclude(c => c.Subtemas)
            .Include(p => p.Temas)
            .FirstAsync(p => p.UsuarioId == usuarioId, ct);

        var minimo = options.Value.Perfil.MinimoFeedsAtivosPorCategoria;
        var catalogo = await db.Categorias.AsNoTracking().Where(c => c.Ativa)
            .Select(c => new CatalogoNoContexto(c.Id, c.Slug, c.Nome, c.Feeds.Count(f => f.Ativo) >= minimo))
            .ToListAsync(ct);

        return new ContextoDeFeedback(
            nova.Nota, Limpar(nova.Comentario), Limpar(nova.NovoTopico), nova.Secoes,
            perfil.Categorias.Select(c => new CategoriaNoContexto(
                c.CategoriaId, c.Categoria!.Slug, c.Categoria.Nome, c.Prioridade, c.Profundidade,
                c.Categoria.Subtemas.Select(s => new SubtemaNoContexto(s.Nome, s.Descricao)).ToList())).ToList(),
            perfil.Temas.Where(t => t.Ativo)
                .Select(t => new TemaNoContexto(t.Id, t.Texto, t.Tipo, t.CategoriaId, t.Prioridade, t.Profundidade)).ToList(),
            catalogo);
    }

    private static string? Limpar(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
}
