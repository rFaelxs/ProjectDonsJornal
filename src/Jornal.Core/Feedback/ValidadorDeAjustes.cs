using Jornal.Core.Comum;

namespace Jornal.Core.Feedback;

/// <summary>
/// Validação local dos ajustes (spec 08): IDs existentes, prioridade de 1 a 5 em passos de 1 ou
/// 2, e <c>trocar_categoria</c> sempre mantendo exatamente 4 categorias (RN07, RN08). Ajuste
/// inválido é descartado; ajuste parcialmente certo é normalizado (o "de" vira o valor real).
/// </summary>
public static class ValidadorDeAjustes
{
    public const int PassoMaximo = 2;

    /// <summary>O ajuste normalizado, ou null com o motivo do descarte.</summary>
    public static AjustePerfilProposto? Validar(AjustePerfilProposto a, ContextoDeFeedback ctx, out string? motivo)
    {
        motivo = null;
        var p = PayloadDeAjuste.Ler(a.Payload);
        if (p is null)
        {
            motivo = "payload ilegível";
            return null;
        }

        var normalizado = a.Tipo switch
        {
            TipoAjuste.AdicionarTema => AdicionarTema(p, ctx, out motivo),
            TipoAjuste.RemoverTema => RemoverTema(p, ctx, out motivo),
            TipoAjuste.MudarPrioridade => MudarPrioridade(p, ctx, out motivo),
            TipoAjuste.MudarProfundidade => MudarProfundidade(p, ctx, out motivo),
            TipoAjuste.TrocarCategoria => TrocarCategoria(p, ctx, out motivo),
            _ => Rejeitar(out motivo, "tipo desconhecido")
        };

        return normalizado is null ? null : a with { Payload = normalizado.ParaJson() };
    }

    private static PayloadDeAjuste? AdicionarTema(PayloadDeAjuste p, ContextoDeFeedback ctx, out string? motivo)
    {
        motivo = null;
        var texto = p.Texto?.Trim();
        if (string.IsNullOrEmpty(texto) || texto.Length > 200) return Rejeitar(out motivo, "texto do tema vazio ou longo demais");

        var existe = ctx.Temas.Any(t => Perfis.RegrasPerfil.Normalizar(t.Texto) == Perfis.RegrasPerfil.Normalizar(texto));
        if (existe) return Rejeitar(out motivo, "o tema já existe no perfil");

        var slug = ctx.Categorias.FirstOrDefault(c => c.Slug == p.CategoriaSlug)?.Slug;
        p.Texto = texto;
        p.CategoriaSlug = slug;
        return p;
    }

    private static PayloadDeAjuste? RemoverTema(PayloadDeAjuste p, ContextoDeFeedback ctx, out string? motivo)
    {
        motivo = null;
        return ctx.Temas.Any(t => t.Id == p.TemaId) ? p : Rejeitar(out motivo, "tema inexistente");
    }

    private static PayloadDeAjuste? MudarPrioridade(PayloadDeAjuste p, ContextoDeFeedback ctx, out string? motivo)
    {
        motivo = null;
        var atual = PrioridadeAtual(p, ctx);
        if (atual is null || p.ParaComoInteiro is not { } para) return Rejeitar(out motivo, "alvo inexistente ou prioridade ausente");

        para = Math.Clamp(para, Math.Max(1, atual.Value - PassoMaximo), Math.Min(5, atual.Value + PassoMaximo));
        if (para == atual) return Rejeitar(out motivo, "a prioridade não muda");

        p.De = atual.Value.ToString();
        p.Para = para.ToString();
        return p;
    }

    private static PayloadDeAjuste? MudarProfundidade(PayloadDeAjuste p, ContextoDeFeedback ctx, out string? motivo)
    {
        motivo = null;
        var atual = ProfundidadeAtual(p, ctx);
        if (atual is null || !Enum.TryParse<Profundidade>(p.Para, ignoreCase: true, out var para))
            return Rejeitar(out motivo, "alvo inexistente ou profundidade inválida");
        if (para == atual) return Rejeitar(out motivo, "a profundidade não muda");

        p.De = atual.Value.ToString().ToLowerInvariant();
        p.Para = para.ToString().ToLowerInvariant();
        return p;
    }

    private static PayloadDeAjuste? TrocarCategoria(PayloadDeAjuste p, ContextoDeFeedback ctx, out string? motivo)
    {
        motivo = null;
        var sai = ctx.Categorias.FirstOrDefault(c => c.Slug == p.SaiSlug);
        var entra = ctx.Catalogo.FirstOrDefault(c => c.Slug == p.EntraSlug);

        if (sai is null) return Rejeitar(out motivo, "a categoria que sai não está no perfil: sobrariam 5");
        if (entra is null) return Rejeitar(out motivo, "a categoria que entra não existe");
        if (ctx.Categorias.Any(c => c.Slug == entra.Slug)) return Rejeitar(out motivo, "a categoria que entra já está no perfil: sobrariam 3");
        if (!entra.Disponivel) return Rejeitar(out motivo, "a categoria que entra não tem fontes suficientes (RN08)");
        return p;
    }

    private static int? PrioridadeAtual(PayloadDeAjuste p, ContextoDeFeedback ctx) => p.Alvo switch
    {
        PayloadDeAjuste.AlvoTema => ctx.Temas.FirstOrDefault(t => t.Id == p.Id)?.Prioridade,
        PayloadDeAjuste.AlvoCategoria => ctx.Categorias.FirstOrDefault(c => c.Id == p.Id)?.Prioridade,
        _ => null
    };

    private static Profundidade? ProfundidadeAtual(PayloadDeAjuste p, ContextoDeFeedback ctx) => p.Alvo switch
    {
        PayloadDeAjuste.AlvoTema => ctx.Temas.FirstOrDefault(t => t.Id == p.Id)?.Profundidade,
        PayloadDeAjuste.AlvoCategoria => ctx.Categorias.FirstOrDefault(c => c.Id == p.Id)?.Profundidade,
        _ => null
    };

    private static PayloadDeAjuste? Rejeitar(out string? motivo, string texto)
    {
        motivo = texto;
        return null;
    }
}
