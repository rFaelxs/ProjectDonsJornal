using System.Globalization;
using Jornal.Core.Comum;
using Jornal.Core.Perfis;

namespace Jornal.Core.Feedback;

/// <summary>
/// O que todo interpretador faz depois de propor: valida (descartando o inválido), tira
/// repetição, escreve a descrição em linguagem natural (RF40) e garante que o novo tópico
/// sempre vira um <c>adicionar_tema</c> (RF38).
/// </summary>
public static class PipelineDeAjustes
{
    public static IReadOnlyList<AjustePerfilProposto> Finalizar(
        IEnumerable<AjustePerfilProposto> propostos, ContextoDeFeedback ctx, Action<AjustePerfilProposto, string>? aoDescartar = null)
    {
        var resultado = new List<AjustePerfilProposto>();
        var vistos = new HashSet<string>();

        foreach (var proposto in propostos.Concat(DoNovoTopico(propostos, ctx)))
        {
            if (Validador(proposto, ctx, out var motivo) is not { } valido)
            {
                aoDescartar?.Invoke(proposto, motivo ?? "");
                continue;
            }

            var p = PayloadDeAjuste.Ler(valido.Payload)!;
            if (!vistos.Add(Chave(valido.Tipo, p))) continue;

            p.Descricao = Descricao.De(valido.Tipo, p, ctx);
            resultado.Add(valido with { Payload = p.ParaJson() });
        }

        return resultado;
    }

    private static AjustePerfilProposto? Validador(AjustePerfilProposto a, ContextoDeFeedback ctx, out string? motivo) =>
        ValidadorDeAjustes.Validar(a, ctx, out motivo);

    private static IEnumerable<AjustePerfilProposto> DoNovoTopico(IEnumerable<AjustePerfilProposto> ja, ContextoDeFeedback ctx)
    {
        var topico = ctx.NovoTopico?.Trim();
        if (string.IsNullOrEmpty(topico)) yield break;

        var chave = RegrasPerfil.Normalizar(topico);
        var jaPropoe = ja.Any(a => a.Tipo == TipoAjuste.AdicionarTema &&
                                   RegrasPerfil.Normalizar(PayloadDeAjuste.Ler(a.Payload)?.Texto ?? "") == chave);
        if (jaPropoe) yield break;

        var categoria = AlvosDoFeedback.Resolver(topico, ctx) is AlvosDoFeedback.AlvoCategoria c ? c.Categoria.Slug : null;
        yield return new AjustePerfilProposto(TipoAjuste.AdicionarTema,
            new PayloadDeAjuste { Texto = topico, CategoriaSlug = categoria }.ParaJson(),
            $"novo tópico: “{topico}”");
    }

    private static string Chave(TipoAjuste tipo, PayloadDeAjuste p) =>
        $"{tipo}|{p.Alvo}|{p.Id}|{p.TemaId}|{RegrasPerfil.Normalizar(p.Texto ?? "")}|{p.SaiSlug}|{p.EntraSlug}";

    /// <summary>As frases mostradas na tela de confirmação (RF40).</summary>
    public static class Descricao
    {
        public static string De(TipoAjuste tipo, PayloadDeAjuste p, ContextoDeFeedback ctx)
        {
            var alvo = NomeDoAlvo(p, ctx);

            return tipo switch
            {
                TipoAjuste.AdicionarTema =>
                    $"Adicionar o tema específico {p.Texto}" +
                    (ctx.Categorias.FirstOrDefault(c => c.Slug == p.CategoriaSlug) is { } c ? $" em {c.Nome}" : ""),
                TipoAjuste.RemoverTema =>
                    $"Remover o tema {ctx.Temas.FirstOrDefault(t => t.Id == p.TemaId)?.Texto}",
                TipoAjuste.MudarPrioridade =>
                    $"{(p.ParaComoInteiro > p.DeComoInteiro ? "Aumentar" : "Diminuir")} a prioridade de {alvo} ({p.De} → {p.Para})",
                TipoAjuste.MudarProfundidade =>
                    $"{(Ordem(p.Para) > Ordem(p.De) ? "Aprofundar" : "Resumir")} {alvo} ({p.De} → {p.Para})",
                TipoAjuste.TrocarCategoria =>
                    $"Trocar {NomeDaCategoria(p.SaiSlug, ctx)} por {NomeDaCategoria(p.EntraSlug, ctx)}",
                _ => ""
            };
        }

        private static int Ordem(string? profundidade) =>
            Enum.TryParse<Profundidade>(profundidade, true, out var p) ? (int)p : 0;

        private static string NomeDoAlvo(PayloadDeAjuste p, ContextoDeFeedback ctx) => p.Alvo switch
        {
            PayloadDeAjuste.AlvoTema => ctx.Temas.FirstOrDefault(t => t.Id == p.Id)?.Texto ?? "",
            _ => ctx.Categorias.FirstOrDefault(c => c.Id == p.Id)?.Nome ?? ""
        };

        private static string NomeDaCategoria(string? slug, ContextoDeFeedback ctx) =>
            ctx.Catalogo.FirstOrDefault(c => c.Slug == slug)?.Nome ?? slug ?? "";
    }
}
