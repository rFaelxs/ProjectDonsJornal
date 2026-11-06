using Jornal.Core.Comum;
using Jornal.Core.Perfis;
using Jornal.Core.Recuperacao;
using Jornal.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Jornal.Infrastructure.Recuperacao;

/// <summary>
/// Spec 05: busca no acervo por tema, entrega ao <see cref="MontadorDePauta"/> e completa
/// com os relacionados. O LLM não participa: a pauta é determinística.
/// </summary>
public class Recuperador(
    JornalDbContext db,
    BuscaVetorial busca,
    IOptions<JornalOptions> options,
    ILogger<Recuperador> log) : IRecuperador
{
    /// <summary>Candidatos históricos por assunto antes do filtro de RN04.</summary>
    private const int CandidatosRelacionados = 20;

    public async Task<PautaDaEdicao> MontarPautaAsync(
        Perfil perfil, DateTimeOffset agora, CancellationToken ct, int? numeroDaEdicao = null)
    {
        var o = options.Value;

        var completo = await db.Perfis.AsNoTracking()
            .Include(p => p.Categorias).ThenInclude(c => c.Categoria!).ThenInclude(c => c.Subtemas)
            .Include(p => p.Temas).ThenInclude(t => t.Categoria)
            .FirstAsync(p => p.Id == perfil.Id, ct);

        var proximaEdicao = numeroDaEdicao ?? (await db.Edicoes
            .Where(e => e.UsuarioId == completo.UsuarioId)
            .MaxAsync(e => (int?)e.Numero, ct) ?? 0) + 1;

        var consultas = MontarConsultas(completo, proximaEdicao);

        var desde = agora.AddHours(-o.Recuperacao.JanelaHoras);
        var buscas = new List<BuscaPorTema>();

        foreach (var (tema, vetor) in consultas)
        {
            Guid[]? filtro = tema.Origem is OrigemTema.Categoria or OrigemTema.Geral && tema.CategoriaId is { } c
                ? [c]
                : null;

            var candidatos = await busca.BuscarAsync(vetor, desde, agora, filtro, o.Recuperacao.TopKPorTema, ct);
            buscas.Add(new BuscaPorTema(tema, candidatos));
        }

        var pauta = MontadorDePauta.Montar(
            completo.Id, completo.Versao, agora, buscas, ParametrosDaPauta.De(o));

        var fuso = Fuso(completo.Fuso);
        var assuntos = new List<Assunto>();
        foreach (var assunto in pauta.Assuntos)
            assuntos.Add(await ComRelacionadosAsync(assunto, agora, fuso, ct));

        pauta = Relacionados.NumerarReferencias(pauta with { Assuntos = assuntos });

        foreach (var omitido in pauta.Omitidos)
            log.LogInformation("Tema sem matéria: {Tema} ({Motivo}, melhor {Sim:F3})",
                omitido.Texto, omitido.Motivo, omitido.MelhorSimilaridade);

        return pauta;
    }

    /// <summary>Um vetor de consulta por tema; categoria com subtemas faz uma consulta por subtema.</summary>
    public static List<(TemaDaPauta Tema, float[] Vetor)> MontarConsultas(Perfil perfil, int proximaEdicao)
    {
        var consultas = new List<(TemaDaPauta, float[])>();

        foreach (var pc in perfil.Categorias)
        {
            var categoria = pc.Categoria!;
            var tema = new TemaDaPauta(OrigemTema.Categoria, categoria.Nome, null, categoria.Id,
                categoria.Nome, pc.Prioridade, pc.Profundidade);

            var subtemas = categoria.Subtemas
                .Where(s => pc.SubtemasIds.Contains(s.Id) && s.Embedding is not null)
                .ToList();

            if (subtemas.Count > 0)
                consultas.AddRange(subtemas.Select(s => (tema, s.Embedding!)));
            else if (categoria.Embedding is not null)
                consultas.Add((tema, categoria.Embedding));
        }

        foreach (var t in perfil.Temas.Where(t => t.Ativo && t.Embedding is not null && t.ValidoAPartirDaEdicao <= proximaEdicao))
        {
            var origem = t.Tipo switch
            {
                TipoTema.Especifico => OrigemTema.Especifico,
                TipoTema.Geral => OrigemTema.Geral,
                _ => OrigemTema.Auxiliar
            };

            consultas.Add((new TemaDaPauta(origem, t.Texto, t.Id, t.CategoriaId, t.Categoria?.Nome,
                t.Prioridade, t.Profundidade), t.Embedding!));
        }

        return consultas;
    }

    /// <summary>Passo 4: só assuntos de tema específico ganham relacionados (RF21).</summary>
    private async Task<Assunto> ComRelacionadosAsync(
        Assunto assunto, DateTimeOffset agora, TimeZoneInfo fuso, CancellationToken ct)
    {
        var par = assunto.Par is null ? null : await ComRelacionadosAsync(assunto.Par, agora, fuso, ct);
        var comPar = assunto with { Par = par };

        var centroide = assunto.Centroide;
        if (centroide is null || !assunto.DeTemaEspecifico) return comPar;

        var r = options.Value.Recuperacao;
        var candidatos = await busca.BuscarAsync(
            centroide,
            desde: agora.AddDays(-r.RelacionadosDias),
            ate: agora.AddHours(-r.JanelaHoras),
            categorias: null,
            CandidatosRelacionados, ct);

        var relacionados = Relacionados.Selecionar(
            centroide, candidatos,
            assunto.Base.Select(b => b.ItemId).ToHashSet(),
            r.LimiarRelacionados, r.LimiarMesmoFato, r.RelacionadosMax, fuso);

        return comPar with { Relacionados = relacionados };
    }

    private static TimeZoneInfo Fuso(string id)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.Utc; }
    }
}
