namespace Jornal.Infrastructure.Comum;

/// <summary>
/// Acha arquivos do repositório (<c>prompts/</c>, <c>data/</c>) por caminho relativo. O CLI roda
/// da raiz, mas o Web roda com o content root em <c>src/Jornal.Web</c> e os testes no
/// <c>bin/</c>; subir pelos diretórios-pai resolve os três sem configuração extra.
/// </summary>
public static class LocalizadorDeArquivos
{
    private const string MarcaDaRaiz = "Jornal.slnx";

    public static string Resolver(string caminho)
    {
        if (Path.IsPathRooted(caminho)) return caminho;

        foreach (var dir in Ancestrais())
        {
            var candidato = Path.Combine(dir.FullName, caminho);
            if (File.Exists(candidato)) return candidato;
        }

        throw new FileNotFoundException(
            $"'{caminho}' não encontrado a partir de {Directory.GetCurrentDirectory()}.", caminho);
    }

    /// <summary>
    /// A pasta que tem o <c>Jornal.slnx</c>. É a base das pastas de saída, como
    /// <c>data/edicoes</c>, para o Web e o CLI gravarem no mesmo lugar.
    /// </summary>
    public static string RaizDoProjeto() =>
        Ancestrais().FirstOrDefault(d => File.Exists(Path.Combine(d.FullName, MarcaDaRaiz)))?.FullName
        ?? Directory.GetCurrentDirectory();

    /// <summary>Caminho absoluto de um caminho relativo à raiz do projeto.</summary>
    public static string NoProjeto(string relativo) =>
        Path.IsPathRooted(relativo) ? relativo : Path.Combine(RaizDoProjeto(), relativo);

    private static IEnumerable<DirectoryInfo> Ancestrais()
    {
        foreach (var inicio in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            for (var dir = new DirectoryInfo(inicio); dir is not null; dir = dir.Parent)
                yield return dir;
    }
}
