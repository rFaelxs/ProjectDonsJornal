using Jornal.Core.Perfis;

namespace Jornal.Core.Feedback;

/// <summary>
/// Descobre de que o leitor está falando ("futebol", "o .NET", "economia") comparando o termo
/// com os temas, as categorias, os subtemas e o catálogo. A comparação é por palavras
/// inteiras, sem acento nem pontuação: "net" não casa com "internet".
/// </summary>
public static class AlvosDoFeedback
{
    public abstract record Alvo;
    public sealed record AlvoTema(TemaNoContexto Tema) : Alvo;

    /// <param name="PeloNome">True quando o termo é o nome da categoria; false quando veio de um subtema.</param>
    public sealed record AlvoCategoria(CategoriaNoContexto Categoria, bool PeloNome) : Alvo;
    public sealed record AlvoCatalogo(CatalogoNoContexto Categoria) : Alvo;
    public sealed record SemAlvo : Alvo;

    private static readonly HashSet<string> Vazias =
    [
        "o", "a", "os", "as", "um", "uma", "de", "do", "da", "dos", "das", "em", "no", "na", "nos", "nas",
        "sobre", "noticia", "noticias", "materia", "materias", "conteudo", "coisa", "coisas", "tema", "assunto", "e"
    ];

    public static Alvo Resolver(string termo, ContextoDeFeedback ctx)
    {
        var palavras = Palavras(termo);
        if (palavras.Count == 0) return new SemAlvo();

        var tema = ctx.Temas.FirstOrDefault(t => Contem(Palavras(t.Texto), palavras));
        if (tema is not null) return new AlvoTema(tema);

        var porNome = ctx.Categorias.FirstOrDefault(c => Contem(Palavras(c.Nome), palavras) || Contem(Palavras(c.Slug), palavras));
        if (porNome is not null) return new AlvoCategoria(porNome, PeloNome: true);

        var porSubtema = ctx.Categorias.FirstOrDefault(c => c.Subtemas.Any(s => Contem(Palavras(s.Nome), palavras)))
                         ?? ctx.Categorias.FirstOrDefault(c => c.Subtemas.Any(s => Contem(Palavras(s.Descricao), palavras)));
        if (porSubtema is not null) return new AlvoCategoria(porSubtema, PeloNome: false);

        var catalogo = ctx.Catalogo.FirstOrDefault(c => Contem(Palavras(c.Nome), palavras) || Contem(Palavras(c.Slug), palavras));
        return catalogo is not null ? new AlvoCatalogo(catalogo) : new SemAlvo();
    }

    /// <summary>Palavras com conteúdo do termo, normalizadas.</summary>
    public static HashSet<string> Palavras(string texto) =>
        RegrasPerfil.Normalizar(texto).Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => !Vazias.Contains(p))
            .ToHashSet();

    private static bool Contem(HashSet<string> candidato, HashSet<string> termo) =>
        candidato.Count > 0 && termo.All(candidato.Contains);
}
