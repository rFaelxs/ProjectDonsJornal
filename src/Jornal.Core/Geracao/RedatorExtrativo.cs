using Jornal.Core.Comum;
using Jornal.Core.Recuperacao;

namespace Jornal.Core.Geracao;

/// <summary>
/// Redator sem LLM. Cada matéria sai com a manchete do próprio veículo e o começo do resumo
/// como linha fina, sempre com a fonte no rodapé. Entra quando não há chat configurado ou quando
/// o chat falha, para a edição nunca depender de um provider externo.
///
/// Respeita o RN02 por construção: título e linha fina têm no máximo 12 palavras copiadas, e
/// não há texto corrido (formato breve). Também respeita o RN01 por construção: nada é
/// reescrito, então não há afirmação que o trecho não sustente.
/// </summary>
public class RedatorExtrativo : IRedator
{
    public const string PromptVersao = "extrativo";
    public const string Modelo = "extrativo (sem LLM)";

    public Task<EdicaoRascunho> RedigirAsync(PautaDaEdicao pauta, CancellationToken ct) =>
        Task.FromResult(Redigir(pauta));

    public static EdicaoRascunho Redigir(PautaDaEdicao pauta) =>
        new(pauta.PerfilId, pauta.PerfilVersao, pauta.Referencia,
            pauta.Assuntos.Concat(pauta.Sugestoes).SelectMany(RedigirAssunto).ToList(),
            [], PromptVersao, Modelo);

    /// <summary>
    /// Manchete dupla vira duas matérias: juntar duas manchetes num título "A + B" exige
    /// redação, que este modo não faz. A segunda aponta para o assunto par.
    /// </summary>
    public static IEnumerable<MateriaRascunho> RedigirAssunto(Assunto assunto)
    {
        yield return Redigir(assunto);
        if (assunto.Par is { } par) yield return Redigir(par);
    }

    private static MateriaRascunho Redigir(Assunto assunto)
    {
        var principal = assunto.Base[0];

        return new MateriaRascunho(
            Titulo: TituloDe(principal),
            LinhaFina: LinhaFinaDe(principal),
            Texto: "",
            FontesUsadas: assunto.Base.Select(t => t.RefPrompt).ToList(),
            Relacionados: assunto.Relacionados
                .Select(r => new RelacionadoRascunho(r.RefPrompt, TituloDe(r), null))
                .ToList(),
            SemBase: false)
        {
            Assunto = assunto
        };
    }

    /// <summary>A manchete do veículo, cortada em 70 caracteres e 12 palavras.</summary>
    public static string TituloDe(TrechoRecuperado t)
    {
        var manchete = string.IsNullOrWhiteSpace(t.Titulo) ? PrimeiraFrase(t.Texto) : t.Titulo;
        return Encurtar(manchete, LimitesDaMateria.Titulo, LimitesDaMateria.PalavrasCopiadasMaximo);
    }

    /// <summary>A primeira frase do resumo, cortada em 140 caracteres e 12 palavras.</summary>
    public static string LinhaFinaDe(TrechoRecuperado t)
    {
        var resumo = t.Texto.Trim();
        if (!string.IsNullOrWhiteSpace(t.Titulo) && resumo.StartsWith(t.Titulo.Trim(), StringComparison.Ordinal))
            resumo = resumo[t.Titulo.Trim().Length..].TrimStart('.', ' ', '!', '?', ':');

        var frase = PrimeiraFrase(resumo);
        return frase.Length == 0
            ? $"Notícia publicada por {t.Fonte}."
            : Encurtar(frase, LimitesDaMateria.LinhaFina, LimitesDaMateria.PalavrasCopiadasMaximo);
    }

    /// <summary>
    /// Corta em <paramref name="maxPalavras"/> palavras e <paramref name="maxCaracteres"/>
    /// caracteres, sempre em fim de palavra, com reticências quando cortou.
    /// </summary>
    public static string Encurtar(string texto, int maxCaracteres, int maxPalavras)
    {
        var palavras = texto.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (palavras.Count <= maxPalavras && string.Join(' ', palavras).Length <= maxCaracteres)
            return string.Join(' ', palavras);

        palavras = palavras.Take(maxPalavras).ToList();
        while (palavras.Count > 1 && string.Join(' ', palavras).Length > maxCaracteres - 1)
            palavras.RemoveAt(palavras.Count - 1);

        while (palavras.Count > 1 && PalavrasDeLigacao.Contains(palavras[^1].ToLowerInvariant()))
            palavras.RemoveAt(palavras.Count - 1);

        var resultado = string.Join(' ', palavras);
        if (resultado.Length > maxCaracteres - 1) resultado = resultado[..(maxCaracteres - 1)];

        return resultado.TrimEnd(',', ';', ':', '-', '.', ' ') + "…";
    }

    /// <summary>Artigos e preposições que não devem ficar soltos antes das reticências.</summary>
    private static readonly HashSet<string> PalavrasDeLigacao =
    [
        "a", "o", "as", "os", "e", "de", "da", "do", "das", "dos", "em", "na", "no", "nas", "nos",
        "um", "uma", "com", "para", "por", "pela", "pelo", "ao", "à", "que", "se", "sobre"
    ];

    private static string PrimeiraFrase(string texto)
    {
        var limpo = texto.Trim();
        for (var i = 0; i < limpo.Length - 1; i++)
            if (limpo[i] is '.' or '!' or '?' && limpo[i + 1] == ' ')
                return limpo[..(i + 1)];
        return limpo;
    }
}
