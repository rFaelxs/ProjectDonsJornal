using System.Text.RegularExpressions;
using Jornal.Core.Comum;
using Jornal.Core.Perfis;
using static Jornal.Core.Feedback.AlvosDoFeedback;

namespace Jornal.Core.Feedback;

/// <summary>
/// Interpretador sem LLM: entende os pedidos mais comuns ("menos futebol", "mais
/// cibersegurança", "pode tirar o .NET", "economia está muito rasa", "troca esportes por
/// ciência") por padrões de frase. É o plano de reserva quando não há chat configurado ou ele
/// falha. Propõe pouco, mas o que propõe passa pela mesma validação e pela mesma confirmação.
///
/// Passos de prioridade: 2 para categorias (uma seção inteira) e 1 para temas, dentro de 1 a 5.
/// </summary>
public static partial class InterpretadorPorRegras
{
    public const int PassoCategoria = 2;
    public const int PassoTema = 1;

    public static ResultadoDaInterpretacao Interpretar(ContextoDeFeedback ctx)
    {
        var propostos = Frases(ctx.Comentario)
            .SelectMany(frase => DaFrase(frase, ctx))
            .ToList();

        return new ResultadoDaInterpretacao(PipelineDeAjustes.Finalizar(propostos, ctx), PorRegras: true);
    }

    /// <summary>Quebra o comentário em pedidos separados por vírgula, ponto, "e" e "mas".</summary>
    public static IEnumerable<string> Frases(string? comentario) =>
        string.IsNullOrWhiteSpace(comentario)
            ? []
            : Separador().Split(comentario).Select(f => f.Trim()).Where(f => f.Length >= 4);

    private static IEnumerable<AjustePerfilProposto> DaFrase(string frase, ContextoDeFeedback ctx)
    {
        var n = RegrasPerfil.Normalizar(frase);
        var justificativa = $"“{frase}”";

        if (Troca().Match(n) is { Success: true } troca)
        {
            var sai = Resolver(troca.Groups[1].Value, ctx) as AlvoCategoria;
            var entra = Resolver(troca.Groups[2].Value, ctx) as AlvoCatalogo;
            if (sai is not null && entra is not null)
                yield return Ajuste(TipoAjuste.TrocarCategoria, justificativa,
                    new PayloadDeAjuste { SaiSlug = sai.Categoria.Slug, EntraSlug = entra.Categoria.Slug });
            yield break;
        }

        if (Aprofundar().Match(n) is { Success: true } mais)
        {
            foreach (var a in Profundidade_(mais.Groups["alvo"].Value, mais.Groups["antes"].Value, +1, justificativa, ctx)) yield return a;
            yield break;
        }

        if (Resumir().Match(n) is { Success: true } menos)
        {
            foreach (var a in Profundidade_(menos.Groups["alvo"].Value, "", -1, justificativa, ctx)) yield return a;
            yield break;
        }

        if (Remover().Match(n) is { Success: true } tira)
        {
            if (Resolver(tira.Groups[1].Value, ctx) is AlvoTema t)
                yield return Ajuste(TipoAjuste.RemoverTema, justificativa, new PayloadDeAjuste { TemaId = t.Tema.Id });
            yield break;
        }

        if (Diminuir().Match(n) is { Success: true } diminui)
        {
            foreach (var a in Prioridade(diminui.Groups[1].Value, -1, justificativa, ctx)) yield return a;
            yield break;
        }

        if (Aumentar().Match(n) is { Success: true } aumenta)
        {
            var termo = aumenta.Groups[1].Value;
            var alvo = Resolver(termo, ctx);

            if (alvo is AlvoCategoria { PeloNome: false } or SemAlvo)
            {
                var texto = TextoOriginal(frase, aumenta.Groups[1].Value);
                yield return Ajuste(TipoAjuste.AdicionarTema, justificativa, new PayloadDeAjuste
                {
                    Texto = texto,
                    CategoriaSlug = (alvo as AlvoCategoria)?.Categoria.Slug
                });
                yield break;
            }

            foreach (var a in Prioridade(termo, +1, justificativa, ctx)) yield return a;
        }
    }

    private static IEnumerable<AjustePerfilProposto> Prioridade(string termo, int sentido, string justificativa, ContextoDeFeedback ctx)
    {
        switch (Resolver(termo, ctx))
        {
            case AlvoTema t:
                yield return Ajuste(TipoAjuste.MudarPrioridade, justificativa, new PayloadDeAjuste
                {
                    Alvo = PayloadDeAjuste.AlvoTema, Id = t.Tema.Id,
                    Para = Math.Clamp(t.Tema.Prioridade + sentido * PassoTema, 1, 5).ToString()
                });
                break;
            case AlvoCategoria c:
                yield return Ajuste(TipoAjuste.MudarPrioridade, justificativa, new PayloadDeAjuste
                {
                    Alvo = PayloadDeAjuste.AlvoCategoria, Id = c.Categoria.Id,
                    Para = Math.Clamp(c.Categoria.Prioridade + sentido * PassoCategoria, 1, 5).ToString()
                });
                break;
        }
    }

    private static IEnumerable<AjustePerfilProposto> Profundidade_(
        string termo, string anterior, int sentido, string justificativa, ContextoDeFeedback ctx)
    {
        var alvo = Resolver(string.IsNullOrWhiteSpace(termo) ? anterior : termo, ctx);

        (string Tipo, Guid Id, Profundidade Atual)? encontrado = alvo switch
        {
            AlvoTema t => (PayloadDeAjuste.AlvoTema, t.Tema.Id, t.Tema.Profundidade),
            AlvoCategoria c => (PayloadDeAjuste.AlvoCategoria, c.Categoria.Id, c.Categoria.Profundidade),
            _ => null
        };
        if (encontrado is not { } e) yield break;

        var nova = (Profundidade)Math.Clamp((int)e.Atual + sentido, 0, 2);
        yield return Ajuste(TipoAjuste.MudarProfundidade, justificativa,
            new PayloadDeAjuste { Alvo = e.Tipo, Id = e.Id, Para = nova.ToString().ToLowerInvariant() });
    }

    private static AjustePerfilProposto Ajuste(TipoAjuste tipo, string justificativa, PayloadDeAjuste payload) =>
        new(tipo, payload.ParaJson(), justificativa);

    /// <summary>Recupera a grafia do leitor ("cibersegurança") a partir do termo já normalizado.</summary>
    private static string TextoOriginal(string frase, string termoNormalizado)
    {
        var palavras = termoNormalizado.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var originais = frase.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(o => palavras.Contains(RegrasPerfil.Normalizar(o)))
            .Select(o => o.Trim(',', '.', ';', '!', '?'));
        var texto = string.Join(' ', originais);
        return texto.Length > 0 ? texto : termoNormalizado;
    }

    [GeneratedRegex(@"[,;!?\r\n]+|\.(?=\s|$)|\s+e\s+(?=mais\b|menos\b|tira|nao\b)|\s+mas\s+", RegexOptions.IgnoreCase)]
    private static partial Regex Separador();

    [GeneratedRegex(@"\b(?:troc\w+|substitu\w+)\s+(.+?)\s+por\s+(.+)$")]
    private static partial Regex Troca();

    [GeneratedRegex(@"(?:\b(?:aprofund\w+|detalh\w+|mais fundo|mais profund\w+|mais completo)\s*(?:em|de|sobre|na|no)?\s*(?<alvo>.*)$)|(?<antes>.+?)\s+(?:esta |ta |ficou |e )?(?:muito |bem )?(?:raso|rasa|superficial)\b")]
    private static partial Regex Aprofundar();

    [GeneratedRegex(@"\b(?:resum\w+|mais curt\w+|mais breve\w*)\s*(?:em|de|sobre|na|no)?\s*(?<alvo>.*)$")]
    private static partial Regex Resumir();

    [GeneratedRegex(@"\b(?:tira\w*|remov\w+|exclu\w+|nao quero mais|nao quero)\s+(.+)$")]
    private static partial Regex Remover();

    [GeneratedRegex(@"\b(?:menos|diminu\w+|reduz\w+|cansei de|chega de)\s+(.+)$")]
    private static partial Regex Diminuir();

    [GeneratedRegex(@"\b(?:mais|aument\w+|quero ver|inclu\w+|acrescent\w+|adicion\w+)\s+(.+)$")]
    private static partial Regex Aumentar();
}
