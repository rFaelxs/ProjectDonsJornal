namespace Jornal.Infrastructure.Comum;

/// <summary>
/// Acha arquivos do repositório (<c>prompts/</c>, <c>data/</c>) por caminho relativo. O CLI roda
/// da raiz, mas o Web roda com o content root em <c>src/Jornal.Web</c> e os testes no
/// <c>bin/</c>; subir pelos diretórios-pai resolve os três sem configuração extra.
/// </summary>
public static class LocalizadorDeArquivos
{
    public static string Resolver(string caminho)
    {
        if (Path.IsPathRooted(caminho)) return caminho;

        foreach (var inicio in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            for (var dir = new DirectoryInfo(inicio); dir is not null; dir = dir.Parent)
            {
                var candidato = Path.Combine(dir.FullName, caminho);
                if (File.Exists(candidato)) return candidato;
            }
        }

        throw new FileNotFoundException(
            $"'{caminho}' não encontrado a partir de {Directory.GetCurrentDirectory()}.", caminho);
    }
}
