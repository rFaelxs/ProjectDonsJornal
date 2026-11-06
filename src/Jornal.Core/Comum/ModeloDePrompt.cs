using System.Text.RegularExpressions;

namespace Jornal.Core.Comum;

/// <summary>
/// Um template de <c>prompts/*.md</c> (RF28): cabeçalho com <c>id</c> e <c>versao</c>, e as
/// seções <c>## Sistema</c> e <c>## Usuário</c>. Os marcadores seguem um subconjunto de
/// Mustache: <c>{{nome}}</c> e listas <c>{{#lista}}...{{/lista}}</c>.
/// </summary>
public partial record ModeloDePrompt(string Id, int Versao, string Sistema, string Usuario, string? Exemplos = null)
{
    /// <summary>"extrair-temas.v1", para gravar junto da edição qual versão gerou o quê.</summary>
    public string Identificador => $"{Id}.v{Versao}";

    /// <summary>A mensagem de sistema com os exemplos few-shot, quando o arquivo tem a seção.</summary>
    public string SistemaComExemplos =>
        string.IsNullOrWhiteSpace(Exemplos) ? Sistema : $"{Sistema}\n\nEXEMPLOS\n{Exemplos}";

    public static ModeloDePrompt Ler(string conteudo)
    {
        var texto = conteudo.Replace("\r\n", "\n");
        string id = "", versao = "1";

        var cabecalho = Cabecalho().Match(texto);
        if (cabecalho.Success)
        {
            foreach (var linha in cabecalho.Groups[1].Value.Split('\n'))
            {
                var partes = linha.Split(':', 2, StringSplitOptions.TrimEntries);
                if (partes.Length != 2) continue;
                if (partes[0] == "id") id = partes[1];
                if (partes[0] == "versao") versao = partes[1];
            }
            texto = texto[cabecalho.Length..];
        }

        var sistema = Secao(texto, "Sistema")
            ?? throw new FormatException("O prompt não tem a seção '## Sistema'.");
        var usuario = Secao(texto, "Usuário")
            ?? throw new FormatException("O prompt não tem a seção '## Usuário'.");

        return new ModeloDePrompt(id, int.Parse(versao), sistema, usuario, Secao(texto, "Exemplos"));
    }

    /// <summary>
    /// Substitui os marcadores. Valores de lista são sequências de dicionários; cada item
    /// repete o bloco com os seus campos.
    /// </summary>
    public static string Renderizar(string modelo, IReadOnlyDictionary<string, object?> valores)
    {
        var comListas = BlocoDeLista().Replace(modelo, m =>
        {
            if (!valores.TryGetValue(m.Groups[1].Value, out var lista) ||
                lista is not IEnumerable<IReadOnlyDictionary<string, object?>> itens)
                return "";

            return string.Concat(itens.Select(item => Variaveis(m.Groups[2].Value, item)));
        });

        return Variaveis(comListas, valores);
    }

    private static string Variaveis(string texto, IReadOnlyDictionary<string, object?> valores) =>
        Variavel().Replace(texto, m =>
            valores.TryGetValue(m.Groups[1].Value, out var v) ? v?.ToString() ?? "" : m.Value);

    private static string? Secao(string texto, string nome)
    {
        var marcador = $"## {nome}\n";
        var inicio = texto.IndexOf(marcador, StringComparison.Ordinal);
        if (inicio < 0) return null;

        inicio += marcador.Length;
        var fim = texto.IndexOf("\n## ", inicio, StringComparison.Ordinal);
        return (fim < 0 ? texto[inicio..] : texto[inicio..fim]).Trim();
    }

    [GeneratedRegex(@"^---\n(.*?)\n---\n", RegexOptions.Singleline)]
    private static partial Regex Cabecalho();

    [GeneratedRegex(@"\{\{#(\w+)\}\}(.*?)\{\{/\1\}\}", RegexOptions.Singleline)]
    private static partial Regex BlocoDeLista();

    [GeneratedRegex(@"\{\{(\w+)\}\}")]
    private static partial Regex Variavel();
}
