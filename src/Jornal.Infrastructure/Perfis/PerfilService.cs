using Jornal.Core.Catalogo;
using Jornal.Core.Comum;
using Jornal.Core.Perfis;
using Jornal.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Jornal.Infrastructure.Perfis;

/// <summary>
/// Onboarding e edição do perfil (spec 03). As regras ficam em <see cref="RegrasPerfil"/> e
/// <see cref="SeletorDeSugestoes"/>; aqui só se lê e grava.
/// </summary>
public class PerfilService(
    JornalDbContext db,
    IExtratorDeTemas extrator,
    IEmbeddingGenerator<string, Embedding<float>> gerador,
    IOptions<JornalOptions> options,
    TimeProvider relogio,
    ILogger<PerfilService> log) : IPerfilService
{
    private JornalOptions Opcoes => options.Value;

    public async Task<IReadOnlyList<CategoriaDoOnboarding>> ListarCategoriasAsync(CancellationToken ct)
    {
        var minimo = Opcoes.Perfil.MinimoFeedsAtivosPorCategoria;

        var categorias = await db.Categorias
            .AsNoTracking()
            .Where(c => c.Ativa)
            .OrderBy(c => c.Nome)
            .Select(c => new
            {
                c.Id, c.Slug, c.Nome, c.Descricao,
                Subtemas = c.Subtemas.OrderBy(s => s.Nome).Select(s => new SubtemaDoOnboarding(s.Id, s.Nome)).ToList(),
                FeedsAtivos = c.Feeds.Count(f => f.Ativo)
            })
            .ToListAsync(ct);

        return categorias
            .Select(c => new CategoriaDoOnboarding(
                c.Id, c.Slug, c.Nome, c.Descricao, c.Subtemas, c.FeedsAtivos,
                Disponivel: c.FeedsAtivos >= minimo,
                MotivoIndisponivel: c.FeedsAtivos >= minimo
                    ? null
                    : $"Ainda sem fontes suficientes ({c.FeedsAtivos} de {minimo})."))
            .OrderByDescending(c => c.Disponivel)
            .ThenBy(c => c.Nome)
            .ToList();
    }

    public async Task<ExtracaoDeTemas> ExtrairTemasAsync(
        string? textoLivre, IReadOnlyList<Guid> categoriasIds, CancellationToken ct)
    {
        var categorias = await db.Categorias
            .AsNoTracking()
            .Where(c => categoriasIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Slug, c => c.Nome, ct);

        return await extrator.ExtrairAsync(textoLivre, categorias, ct);
    }

    public async Task<IReadOnlyList<SugestaoProposta>> SugerirAuxiliaresAsync(
        IReadOnlyList<EscolhaDeCategoria> categorias,
        IReadOnlyList<TemaConfirmado> temas,
        CancellationToken ct)
    {
        var catalogo = await CarregarCatalogoAsync(ct);
        var escolhidas = categorias.Select(c => c.CategoriaId).ToHashSet();

        var consultas = catalogo
            .Where(c => c.RefTipo == RefTipoSugestao.Categoria && escolhidas.Contains(c.RefId))
            .Select(c => new ConsultaDeSugestao(c.Nome, c.Embedding))
            .ToList();

        var especificos = temas.Where(t => t.Tipo == TipoTemaExtraido.Especifico).ToList();
        if (especificos.Count > 0)
        {
            var vetores = await GerarAsync(especificos
                .Select(t => RegrasPerfil.TextoParaEmbedding(t.Texto))
                .ToList(), ct);

            consultas.AddRange(especificos.Select((t, i) => new ConsultaDeSugestao(t.Texto, vetores[i])));
        }

        return SeletorDeSugestoes.Selecionar(
            consultas, catalogo, escolhidas,
            Opcoes.Perfil.LimiarSugestaoAuxiliar,
            Opcoes.Perfil.MaxSugestoesAuxiliares);
    }

    public async Task<PerfilAtual> SalvarAsync(PerfilRascunho rascunho, CancellationToken ct)
    {
        var ids = rascunho.Categorias.Select(c => c.CategoriaId).ToList();

        RegrasPerfil.ValidarCategorias(ids, Opcoes.Perfil.CategoriasExigidas);

        if (string.IsNullOrWhiteSpace(rascunho.Apelido))
            throw new RegraNegocioException("RNF06", "Escolha um apelido.");

        var disponiveis = (await ListarCategoriasAsync(ct))
            .Where(c => c.Disponivel)
            .ToDictionary(c => c.Id);

        if (ids.Any(id => !disponiveis.ContainsKey(id)))
            throw new RegraNegocioException("RN08", "Uma das categorias escolhidas não tem fontes suficientes.");

        var agora = relogio.GetUtcNow();
        var apelido = rascunho.Apelido.Trim();

        var usuario = await db.Usuarios
            .Include(u => u.Perfil!).ThenInclude(p => p.Categorias)
            .Include(u => u.Perfil!).ThenInclude(p => p.Temas)
            .Include(u => u.Perfil!).ThenInclude(p => p.SugestoesAuxiliares)
            .FirstOrDefaultAsync(u => u.Apelido == apelido, ct);

        Perfil perfil;
        if (usuario is null)
        {
            usuario = new Usuario { Apelido = apelido, ConsentimentoEm = rascunho.ConsentimentoEm, CriadoEm = agora };
            perfil = new Perfil { Usuario = usuario, Versao = 1 };
            db.Usuarios.Add(usuario);
            db.Perfis.Add(perfil);
        }
        else
        {
            perfil = usuario.Perfil ?? new Perfil { Usuario = usuario, Versao = 0 };
            if (usuario.Perfil is null) db.Perfis.Add(perfil);
            perfil.Versao++;
        }

        var proximaEdicao = (await db.Edicoes
            .Where(e => e.UsuarioId == usuario.Id)
            .MaxAsync(e => (int?)e.Numero, ct) ?? 0) + 1;

        perfil.TextoLivreOriginal = string.IsNullOrWhiteSpace(rascunho.TextoLivre) ? null : rascunho.TextoLivre.Trim();
        perfil.HorarioGeracao = rascunho.Horario;

        AplicarCategorias(perfil, rascunho.Categorias, disponiveis);
        await AplicarTemasAsync(perfil, rascunho.Temas, ids, proximaEdicao, ct);
        await AplicarSugestoesAsync(perfil, rascunho.Sugestoes, proximaEdicao, agora, ct);

        await db.SaveChangesAsync(ct);

        log.LogInformation("Perfil de {Apelido} salvo na versão {Versao}", apelido, perfil.Versao);
        return (await ObterAsync(apelido, ct))!;
    }

    public async Task<PerfilAtual?> ObterAsync(string? apelido, CancellationToken ct)
    {
        var consulta = db.Usuarios
            .AsNoTracking()
            .Include(u => u.Perfil!).ThenInclude(p => p.Categorias)
            .Include(u => u.Perfil!).ThenInclude(p => p.Temas)
            .Include(u => u.Perfil!).ThenInclude(p => p.SugestoesAuxiliares)
            .Where(u => u.Perfil != null);

        var usuario = string.IsNullOrWhiteSpace(apelido)
            ? await consulta.OrderBy(u => u.CriadoEm).FirstOrDefaultAsync(ct)
            : await consulta.FirstOrDefaultAsync(u => u.Apelido == apelido.Trim(), ct);

        if (usuario?.Perfil is not { } perfil) return null;

        var catalogo = (await CarregarCatalogoAsync(ct)).ToDictionary(c => (c.RefTipo, c.RefId));

        return new PerfilAtual(
            usuario.Id, perfil.Id, usuario.Apelido, usuario.ConsentimentoEm, perfil.Versao,
            perfil.Categorias
                .OrderByDescending(c => c.Prioridade)
                .Select(c => new EscolhaDeCategoria(c.CategoriaId, c.SubtemasIds))
                .ToList(),
            perfil.TextoLivreOriginal,
            perfil.Temas
                .Where(t => t.Ativo && t.Tipo != TipoTema.Auxiliar)
                .OrderByDescending(t => t.Prioridade).ThenBy(t => t.Texto)
                .Select(t => new TemaConfirmado(
                    t.Texto,
                    t.Tipo == TipoTema.Geral ? TipoTemaExtraido.Geral : TipoTemaExtraido.Especifico,
                    t.CategoriaId))
                .ToList(),
            perfil.SugestoesAuxiliares
                .Where(s => catalogo.ContainsKey((s.RefTipo, s.RefId)))
                .OrderByDescending(s => s.Similaridade)
                .Select(s =>
                {
                    var item = catalogo[(s.RefTipo, s.RefId)];
                    return new RespostaDeSugestao(
                        new SugestaoProposta(s.RefTipo, s.RefId, item.Nome, item.CategoriaId, s.Similaridade, ""),
                        s.Resposta, s.SugeridoEm, s.RespondidoEm);
                })
                .ToList(),
            perfil.HorarioGeracao);
    }

    public async Task<int> RegerarEmbeddingsAsync(CancellationToken ct)
    {
        var temas = await db.TemasPerfil
            .Where(t => t.Ativo && t.Tipo != TipoTema.Auxiliar)
            .ToListAsync(ct);

        if (temas.Count == 0) return 0;

        var vetores = await GerarAsync(temas.Select(t => RegrasPerfil.TextoParaEmbedding(t.Texto)).ToList(), ct);
        for (var i = 0; i < temas.Count; i++) temas[i].Embedding = vetores[i];

        await db.SaveChangesAsync(ct);
        return temas.Count;
    }

    private static void AplicarCategorias(
        Perfil perfil,
        IReadOnlyList<EscolhaDeCategoria> escolhas,
        IReadOnlyDictionary<Guid, CategoriaDoOnboarding> disponiveis)
    {
        var anteriores = perfil.Categorias.ToDictionary(c => c.CategoriaId);
        perfil.Categorias.RemoveAll(c => escolhas.All(e => e.CategoriaId != c.CategoriaId));

        foreach (var escolha in escolhas)
        {
            var validos = disponiveis[escolha.CategoriaId].Subtemas.Select(s => s.Id).ToHashSet();
            var subtemas = escolha.SubtemasIds.Where(validos.Contains).Distinct().ToArray();

            if (anteriores.TryGetValue(escolha.CategoriaId, out var existente))
            {
                existente.SubtemasIds = subtemas;
                continue;
            }

            perfil.Categorias.Add(new PerfilCategoria
            {
                Perfil = perfil,
                CategoriaId = escolha.CategoriaId,
                SubtemasIds = subtemas,
                Prioridade = RegrasPerfil.PrioridadeCategoria
            });
        }
    }

    private async Task AplicarTemasAsync(
        Perfil perfil,
        IReadOnlyList<TemaConfirmado> confirmados,
        IReadOnlyList<Guid> categorias,
        int proximaEdicao,
        CancellationToken ct)
    {
        var catalogo = await CarregarCatalogoAsync(ct);
        var vetoresCategorias = catalogo
            .Where(c => c.RefTipo == RefTipoSugestao.Categoria && categorias.Contains(c.RefId))
            .ToList();

        var normalizados = confirmados
            .Where(t => !string.IsNullOrWhiteSpace(t.Texto))
            .Select(t => t with
            {
                Texto = t.Texto.Trim(),
                CategoriaId = t.CategoriaId is { } c && categorias.Contains(c) ? c : null
            })
            .DistinctBy(t => (RegrasPerfil.Normalizar(t.Texto), t.Tipo))
            .ToList();

        var ativos = perfil.Temas.Where(t => t.Ativo && t.Tipo != TipoTema.Auxiliar).ToList();
        var pendentes = new List<(TemaPerfil Tema, string Texto)>();

        foreach (var confirmado in normalizados)
        {
            var tipo = confirmado.Tipo == TipoTemaExtraido.Geral ? TipoTema.Geral : TipoTema.Especifico;
            var existente = ativos.FirstOrDefault(t =>
                t.Tipo == tipo && RegrasPerfil.Normalizar(t.Texto) == RegrasPerfil.Normalizar(confirmado.Texto));

            if (existente is not null)
            {
                ativos.Remove(existente);
                existente.CategoriaId = confirmado.CategoriaId;
                if (existente.Texto == confirmado.Texto && existente.Embedding is not null) continue;

                existente.Texto = confirmado.Texto;
                pendentes.Add((existente, confirmado.Texto));
                continue;
            }

            var novo = new TemaPerfil
            {
                Perfil = perfil,
                Tipo = tipo,
                Texto = confirmado.Texto,
                CategoriaId = confirmado.CategoriaId,
                Prioridade = RegrasPerfil.PrioridadeInicial(tipo),
                ValidoAPartirDaEdicao = proximaEdicao
            };
            perfil.Temas.Add(novo);
            pendentes.Add((novo, confirmado.Texto));
        }

        foreach (var removido in ativos) removido.Ativo = false;

        if (pendentes.Count == 0) return;

        var vetores = await GerarAsync(pendentes
            .Select(p => RegrasPerfil.TextoParaEmbedding(p.Texto))
            .ToList(), ct);

        for (var i = 0; i < pendentes.Count; i++)
        {
            var tema = pendentes[i].Tema;
            tema.Embedding = vetores[i];

            if (tema.Tipo == TipoTema.Geral && tema.CategoriaId is null)
                tema.CategoriaId = vetoresCategorias
                    .MaxBy(c => Vetores.SimilaridadeCosseno(vetores[i], c.Embedding))?.RefId;
        }

        foreach (var geral in perfil.Temas.Where(t => t.Ativo && t.Tipo == TipoTema.Geral && t.CategoriaId is null && t.Embedding is not null))
            geral.CategoriaId = vetoresCategorias
                .MaxBy(c => Vetores.SimilaridadeCosseno(geral.Embedding!, c.Embedding))?.RefId;
    }

    /// <summary>
    /// Grava cada resposta em <c>sugestao_auxiliar</c> (RF11, RF42) e mantém os temas auxiliares
    /// iguais ao conjunto de aceitos. O embedding do auxiliar é o do próprio item do catálogo.
    /// </summary>
    private async Task AplicarSugestoesAsync(
        Perfil perfil,
        IReadOnlyList<RespostaDeSugestao> respostas,
        int proximaEdicao,
        DateTimeOffset agora,
        CancellationToken ct)
    {
        var catalogo = (await CarregarCatalogoAsync(ct)).ToDictionary(c => (c.RefTipo, c.RefId));
        var escolhidas = perfil.Categorias.Select(c => c.CategoriaId).ToHashSet();

        foreach (var resposta in respostas)
        {
            var s = resposta.Sugestao;
            if (!catalogo.TryGetValue((s.RefTipo, s.RefId), out var item)) continue;

            if (escolhidas.Contains(item.CategoriaId)) continue;

            var registro = perfil.SugestoesAuxiliares.FirstOrDefault(x => x.RefTipo == s.RefTipo && x.RefId == s.RefId);
            if (registro is null)
            {
                registro = new SugestaoAuxiliar
                {
                    Perfil = perfil,
                    RefTipo = s.RefTipo,
                    RefId = s.RefId,
                    Similaridade = s.Similaridade,
                    SugeridoEm = resposta.SugeridoEm
                };
                perfil.SugestoesAuxiliares.Add(registro);
            }

            if (registro.Resposta != resposta.Resposta)
            {
                registro.Resposta = resposta.Resposta;
                registro.RespondidoEm = resposta.Resposta == RespostaSugestao.Pendente
                    ? null
                    : resposta.RespondidoEm ?? agora;
            }
        }

        var aceitos = perfil.SugestoesAuxiliares
            .Where(x => x.Resposta == RespostaSugestao.Aceito && catalogo.ContainsKey((x.RefTipo, x.RefId)))
            .Select(x => catalogo[(x.RefTipo, x.RefId)])
            .Where(i => !escolhidas.Contains(i.CategoriaId))
            .ToList();

        var auxiliares = perfil.Temas.Where(t => t.Ativo && t.Tipo == TipoTema.Auxiliar).ToList();

        foreach (var tema in auxiliares.Where(t => aceitos.All(a => a.Nome != t.Texto)))
            tema.Ativo = false;

        foreach (var aceito in aceitos.Where(a => auxiliares.All(t => t.Texto != a.Nome)))
            perfil.Temas.Add(new TemaPerfil
            {
                Perfil = perfil,
                Tipo = TipoTema.Auxiliar,
                Texto = aceito.Nome,
                CategoriaId = aceito.CategoriaId,
                Prioridade = RegrasPerfil.PrioridadeAuxiliar,
                Embedding = aceito.Embedding,
                ValidoAPartirDaEdicao = proximaEdicao
            });
    }

    private async Task<List<ItemDoCatalogo>> CarregarCatalogoAsync(CancellationToken ct)
    {
        var categorias = await db.Categorias.AsNoTracking()
            .Where(c => c.Ativa && c.Embedding != null)
            .Select(c => new ItemDoCatalogo(RefTipoSugestao.Categoria, c.Id, c.Nome, c.Id, c.Embedding!))
            .ToListAsync(ct);

        var subtemas = await db.Subtemas.AsNoTracking()
            .Where(s => s.Categoria!.Ativa && s.Embedding != null)
            .Select(s => new ItemDoCatalogo(RefTipoSugestao.Subtema, s.Id, s.Nome, s.CategoriaId, s.Embedding!))
            .ToListAsync(ct);

        return [.. categorias, .. subtemas];
    }

    private async Task<IReadOnlyList<float[]>> GerarAsync(IReadOnlyList<string> textos, CancellationToken ct)
    {
        var gerados = await gerador.GenerateAsync(textos, cancellationToken: ct);
        if (gerados.Count != textos.Count)
            throw new InvalidOperationException(
                $"O gerador devolveu {gerados.Count} embeddings para {textos.Count} textos.");
        return gerados.Select(g => g.Vector.ToArray()).ToList();
    }
}
