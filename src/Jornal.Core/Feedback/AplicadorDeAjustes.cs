using Jornal.Core.Comum;
using Jornal.Core.Perfis;

namespace Jornal.Core.Feedback;

/// <summary>
/// Aplica os ajustes confirmados ao perfil (spec 08, RN10). Puro: muda as entidades em memória
/// e devolve os temas novos, que ainda precisam de embedding (CA-03.4). Só chame depois da
/// confirmação do leitor: nada muda no perfil sem ela (CA-08.2).
/// </summary>
public static class AplicadorDeAjustes
{
    /// <param name="ajustes">Os confirmados. Cada um ganha <c>AplicadoNaVersao</c>.</param>
    /// <param name="categoriasPorSlug">Catálogo, para o <c>categoria_slug</c> e o <c>entra_slug</c>.</param>
    /// <param name="proximaEdicao">
    /// O número da primeira edição que ainda não começou a ser gerada: os temas novos valem a
    /// partir dela (RN10, CA-08.3).
    /// </param>
    /// <returns>Os temas criados, sem embedding. A versão do perfil sobe uma vez, se algo foi aplicado.</returns>
    public static IReadOnlyList<TemaPerfil> Aplicar(
        Perfil perfil,
        IReadOnlyCollection<AjustePerfil> ajustes,
        IReadOnlyDictionary<string, Guid> categoriasPorSlug,
        int proximaEdicao)
    {
        var novos = new List<TemaPerfil>();
        var aplicados = new List<AjustePerfil>();

        foreach (var ajuste in ajustes)
        {
            if (PayloadDeAjuste.Ler(ajuste.Payload) is not { } p) continue;

            var ok = ajuste.Tipo switch
            {
                TipoAjuste.AdicionarTema => AdicionarTema(perfil, p, categoriasPorSlug, proximaEdicao, novos),
                TipoAjuste.RemoverTema => RemoverTema(perfil, p),
                TipoAjuste.MudarPrioridade => MudarPrioridade(perfil, p),
                TipoAjuste.MudarProfundidade => MudarProfundidade(perfil, p),
                TipoAjuste.TrocarCategoria => TrocarCategoria(perfil, p, categoriasPorSlug),
                _ => false
            };

            if (ok) aplicados.Add(ajuste);
        }

        if (aplicados.Count == 0) return novos;

        perfil.Versao++;
        foreach (var a in aplicados) a.AplicadoNaVersao = perfil.Versao;
        return novos;
    }

    private static bool AdicionarTema(
        Perfil perfil, PayloadDeAjuste p, IReadOnlyDictionary<string, Guid> categorias, int proximaEdicao, List<TemaPerfil> novos)
    {
        if (string.IsNullOrWhiteSpace(p.Texto)) return false;

        var existente = perfil.Temas.FirstOrDefault(t =>
            t.Ativo && RegrasPerfil.Normalizar(t.Texto) == RegrasPerfil.Normalizar(p.Texto));
        if (existente is not null) return false;

        var tema = new TemaPerfil
        {
            Perfil = perfil,
            Tipo = TipoTema.Especifico,
            Texto = p.Texto.Trim(),
            CategoriaId = p.CategoriaSlug is not null && categorias.TryGetValue(p.CategoriaSlug, out var id) ? id : null,
            Prioridade = RegrasPerfil.PrioridadeEspecifico,
            ValidoAPartirDaEdicao = proximaEdicao
        };

        perfil.Temas.Add(tema);
        novos.Add(tema);
        return true;
    }

    private static bool RemoverTema(Perfil perfil, PayloadDeAjuste p)
    {
        var tema = perfil.Temas.FirstOrDefault(t => t.Id == p.TemaId && t.Ativo);
        if (tema is null) return false;
        tema.Ativo = false;
        return true;
    }

    private static bool MudarPrioridade(Perfil perfil, PayloadDeAjuste p)
    {
        if (p.ParaComoInteiro is not { } para || para is < 1 or > 5) return false;

        if (p.Alvo == PayloadDeAjuste.AlvoTema && perfil.Temas.FirstOrDefault(t => t.Id == p.Id && t.Ativo) is { } tema)
        {
            tema.Prioridade = para;
            return true;
        }

        if (p.Alvo == PayloadDeAjuste.AlvoCategoria && perfil.Categorias.FirstOrDefault(c => c.CategoriaId == p.Id) is { } categoria)
        {
            categoria.Prioridade = para;
            return true;
        }

        return false;
    }

    private static bool MudarProfundidade(Perfil perfil, PayloadDeAjuste p)
    {
        if (!Enum.TryParse<Profundidade>(p.Para, ignoreCase: true, out var para)) return false;

        if (p.Alvo == PayloadDeAjuste.AlvoTema && perfil.Temas.FirstOrDefault(t => t.Id == p.Id && t.Ativo) is { } tema)
        {
            tema.Profundidade = para;
            return true;
        }

        if (p.Alvo == PayloadDeAjuste.AlvoCategoria && perfil.Categorias.FirstOrDefault(c => c.CategoriaId == p.Id) is { } categoria)
        {
            categoria.Profundidade = para;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Troca mantendo 4 (RN07). Temas específicos da categoria que saiu continuam, sem categoria
    /// (recuperados no acervo todo); temas gerais dela deixam de valer, porque dependem da seção.
    /// </summary>
    private static bool TrocarCategoria(Perfil perfil, PayloadDeAjuste p, IReadOnlyDictionary<string, Guid> categorias)
    {
        if (p.SaiSlug is null || p.EntraSlug is null) return false;
        if (!categorias.TryGetValue(p.SaiSlug, out var saiId) || !categorias.TryGetValue(p.EntraSlug, out var entraId)) return false;

        var sai = perfil.Categorias.FirstOrDefault(c => c.CategoriaId == saiId);
        if (sai is null || perfil.Categorias.Any(c => c.CategoriaId == entraId)) return false;

        perfil.Categorias.Remove(sai);
        perfil.Categorias.Add(new PerfilCategoria { Perfil = perfil, CategoriaId = entraId, Prioridade = RegrasPerfil.PrioridadeCategoria });

        foreach (var tema in perfil.Temas.Where(t => t.Ativo && t.CategoriaId == saiId))
        {
            if (tema.Tipo == TipoTema.Geral) tema.Ativo = false;
            else tema.CategoriaId = null;
        }

        return true;
    }
}
