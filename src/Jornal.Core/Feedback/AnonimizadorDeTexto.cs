using System.Text.RegularExpressions;

namespace Jornal.Core.Feedback;

/// <summary>
/// Remoção simples de dados pessoais do comentário livre antes da exportação (RNF06): e-mails,
/// CPFs e telefones, por expressão regular. Não pretende achar tudo, só o que a spec 08 pede.
/// </summary>
public static partial class AnonimizadorDeTexto
{
    public const string Marca = "[removido]";

    public static string? Anonimizar(string? texto)
    {
        if (string.IsNullOrEmpty(texto)) return texto;

        var t = Email().Replace(texto, Marca);
        t = Cpf().Replace(t, Marca);
        return Telefone().Replace(t, Marca);
    }

    [GeneratedRegex(@"[\w.+-]+@[\w-]+(?:\.[\w-]+)+")]
    private static partial Regex Email();

    [GeneratedRegex(@"\b\d{3}\.?\d{3}\.?\d{3}-?\d{2}\b")]
    private static partial Regex Cpf();

    [GeneratedRegex(@"(?<!\d)(?:\+?55[\s.-]?)?\(?\d{2}\)?[\s.-]?9?\d{4}[\s.-]?\d{4}(?!\d)")]
    private static partial Regex Telefone();
}
