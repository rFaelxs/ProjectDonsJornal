using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Jornal.Core.Perfis;

/// <summary>Como o LLM classificou um interesse do texto livre (spec 03, passo 4).</summary>
public enum TipoTemaExtraido { Especifico, Geral }

/// <summary>
/// Um tema candidato na tela de revisão (RF03). Mutável de propósito: o usuário renomeia,
/// troca o tipo e a categoria antes de salvar, e nada é salvo sem confirmação.
/// </summary>
public class TemaCandidato
{
    public string Texto { get; set; } = "";
    public TipoTemaExtraido Tipo { get; set; } = TipoTemaExtraido.Especifico;
    public string? CategoriaSlug { get; set; }
}

/// <summary>Resultado da extração, com a indicação de como foi obtido.</summary>
public record ExtracaoDeTemas(IReadOnlyList<TemaCandidato> Temas, bool UsouFallback);

/// <summary>
/// Leitura e pós-processamento da resposta do LLM. Puro, para que o fallback e as regras de
/// descarte sejam testáveis sem modelo.
/// </summary>
public static partial class InterpretadorTemasExtraidos
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip
    };

    private record RespostaLlm(
        [property: JsonPropertyName("temas_especificos")] List<TemaLlm>? TemasEspecificos,
        [property: JsonPropertyName("temas_gerais")] List<TemaLlm>? TemasGerais);

    private record TemaLlm(
        [property: JsonPropertyName("texto")] string? Texto,
        [property: JsonPropertyName("categoria_slug")] string? CategoriaSlug);

    /// <summary>
    /// Lê o JSON do modelo. Devolve null se não der para ler — quem chama tenta de novo e,
    /// na segunda falha, usa <see cref="Fallback"/>.
    /// </summary>
    /// <param name="categorias">As 4 escolhidas: slug → nome. Slug fora da lista vira null.</param>
    public static IReadOnlyList<TemaCandidato>? TentarLer(
        string? resposta, IReadOnlyDictionary<string, string> categorias)
    {
        if (string.IsNullOrWhiteSpace(resposta)) return null;

        var inicio = resposta.IndexOf('{');
        var fim = resposta.LastIndexOf('}');
        if (inicio < 0 || fim <= inicio) return null;

        RespostaLlm? lida;
        try
        {
            lida = JsonSerializer.Deserialize<RespostaLlm>(resposta[inicio..(fim + 1)], Json);
        }
        catch (JsonException)
        {
            return null;
        }

        if (lida is null || (lida.TemasEspecificos is null && lida.TemasGerais is null)) return null;

        var temas = new List<TemaCandidato>();
        Adicionar(lida.TemasEspecificos, TipoTemaExtraido.Especifico);
        Adicionar(lida.TemasGerais, TipoTemaExtraido.Geral);

        return AplicarRegras(temas, categorias);

        void Adicionar(List<TemaLlm>? origem, TipoTemaExtraido tipo)
        {
            foreach (var t in origem ?? [])
            {
                if (string.IsNullOrWhiteSpace(t.Texto)) continue;
                var slug = t.CategoriaSlug is not null && categorias.ContainsKey(t.CategoriaSlug)
                    ? t.CategoriaSlug
                    : null;
                temas.Add(new TemaCandidato { Texto = t.Texto.Trim(), Tipo = tipo, CategoriaSlug = slug });
            }
        }
    }

    /// <summary>
    /// Regras do passo 4: tema geral que coincide com uma categoria escolhida é descartado
    /// (a categoria já cobre), e o mesmo tema não aparece duas vezes.
    /// </summary>
    public static IReadOnlyList<TemaCandidato> AplicarRegras(
        IEnumerable<TemaCandidato> temas, IReadOnlyDictionary<string, string> categorias)
    {
        var nomesCategorias = categorias
            .SelectMany(c => new[] { RegrasPerfil.Normalizar(c.Value), RegrasPerfil.Normalizar(c.Key) })
            .ToHashSet();

        var vistos = new HashSet<string>();
        var resultado = new List<TemaCandidato>();

        foreach (var tema in temas)
        {
            var chave = RegrasPerfil.Normalizar(tema.Texto);
            if (chave.Length == 0 || !vistos.Add(chave)) continue;
            if (tema.Tipo == TipoTemaExtraido.Geral && nomesCategorias.Contains(chave)) continue;
            resultado.Add(tema);
        }

        return resultado;
    }

    /// <summary>
    /// Quando o LLM falha duas vezes: cada linha ou frase vira um tema específico candidato,
    /// para o usuário editar (spec 03, passo 4).
    /// </summary>
    public static IReadOnlyList<TemaCandidato> Fallback(string? textoLivre)
    {
        if (string.IsNullOrWhiteSpace(textoLivre)) return [];

        var pedacos = SeparadorDeFrases().Split(textoLivre)
            .Select(p => PrefixoDeIntencao().Replace(p.Trim(), "").Trim(' ', '.', ',', ';', '-'))
            .Where(p => p.Length >= 3)
            .Select(p => new TemaCandidato { Texto = p, Tipo = TipoTemaExtraido.Especifico });

        return AplicarRegras(pedacos, new Dictionary<string, string>());
    }

    [GeneratedRegex(@"[\r\n;!?]+|\.(?=\s|$)|,\s*|\s+e\s+(?=como\s|o\s|a\s|os\s|as\s)", RegexOptions.IgnoreCase)]
    private static partial Regex SeparadorDeFrases();

    /// <summary>"Quero acompanhar o …" no começo do texto e o artigo no começo de cada frase.</summary>
    [GeneratedRegex(@"^(eu\s+)?(quero|gostaria de|gosto de|tenho interesse em)\s+(acompanhar|ler sobre|saber sobre|saber|ler)?\s*(o|a|os|as)?\s+|^(o|a|os|as)\s+",
        RegexOptions.IgnoreCase)]
    private static partial Regex PrefixoDeIntencao();
}
