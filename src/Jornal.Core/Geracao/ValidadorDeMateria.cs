using Jornal.Core.Comum;
using Jornal.Core.Perfis;
using Jornal.Core.Recuperacao;

namespace Jornal.Core.Geracao;

/// <summary>Limites de tamanho da matéria (spec 06) e de cópia literal (RN02).</summary>
public static class LimitesDaMateria
{
    public const int Titulo = 70;

    /// <summary>
    /// Título que o modo extrativo aceita: a manchete do próprio veículo. A mediana das manchetes
    /// reais é 75 caracteres e 93% cabem em 100; o limite de 70 vale para o que o LLM escreve.
    /// </summary>
    public const int TituloExtrativo = 100;
    public const int LinhaFina = 140;
    public const int TextoMinimo = 150;
    public const int TextoMaximo = 450;

    /// <summary>Mais do que isto, em sequência e igual a um trecho, é cópia (RN02).</summary>
    public const int PalavrasCopiadasMaximo = 12;
}

/// <summary>
/// Validação local da matéria, antes do verificador e sem LLM (spec 06). Devolve os problemas
/// em português, porque eles voltam para o redator na nova tentativa.
/// </summary>
public static class ValidadorDeMateria
{
    public static IReadOnlyList<string> Validar(
        MateriaRascunho m,
        IReadOnlyCollection<TrechoRecuperado> base_,
        IReadOnlyCollection<TrechoRecuperado> relacionados,
        Profundidade profundidade,
        FormatoMateria formato)
    {
        var problemas = new List<string>();
        var idsBase = base_.Select(t => t.RefPrompt).ToHashSet();
        var idsRelacionados = relacionados.Select(t => t.RefPrompt).ToHashSet();

        if (m.FontesUsadas.Count == 0)
            problemas.Add("fontes_usadas está vazio");

        foreach (var id in m.FontesUsadas.Where(id => !idsBase.Contains(id) && !idsRelacionados.Contains(id)))
            problemas.Add($"fontes_usadas cita {id}, que não está entre os trechos fornecidos");

        if (m.FontesUsadas.Count > 0 && !m.FontesUsadas.Any(idsBase.Contains))
            problemas.Add("fontes_usadas precisa citar pelo menos um dos TRECHOS");

        foreach (var r in m.Relacionados.Where(r => !idsRelacionados.Contains(r.Ref)))
            problemas.Add($"relacionados cita {r.Ref}, que não está entre os RELACIONADOS fornecidos");

        if (string.IsNullOrWhiteSpace(m.Titulo))
            problemas.Add("o título está vazio");
        else if (m.Titulo.Length > LimitesDaMateria.Titulo)
            problemas.Add($"o título tem {m.Titulo.Length} caracteres; o máximo é {LimitesDaMateria.Titulo}");

        if (string.IsNullOrWhiteSpace(m.LinhaFina))
            problemas.Add("a linha fina está vazia");
        else if (m.LinhaFina.Length > LimitesDaMateria.LinhaFina)
            problemas.Add($"a linha fina tem {m.LinhaFina.Length} caracteres; o máximo é {LimitesDaMateria.LinhaFina}");

        var texto = m.Texto?.Trim() ?? "";
        if (texto.Length > LimitesDaMateria.TextoMaximo)
            problemas.Add($"o texto tem {texto.Length} caracteres; o máximo é {LimitesDaMateria.TextoMaximo}");
        else if (profundidade != Profundidade.Breve && texto.Length < LimitesDaMateria.TextoMinimo)
            problemas.Add($"o texto tem {texto.Length} caracteres; o mínimo é {LimitesDaMateria.TextoMinimo}");

        if (formato == FormatoMateria.Duplo && Ocorrencias(m.Titulo ?? "", " + ") != 1)
            problemas.Add("manchete dupla: o título precisa ter exatamente um \" + \"");

        var ngramas = Ngramas(base_.Concat(relacionados).Select(t => t.Texto));
        var campos = new List<(string Nome, string? Valor)>
        {
            ("o título", m.Titulo), ("a linha fina", m.LinhaFina), ("o texto", m.Texto)
        };
        campos.AddRange(m.Relacionados.Select(r => ($"a frase do relacionado {r.Ref}", (string?)r.Frase)));

        foreach (var (nome, valor) in campos.Where(c => CopiaLiteral(c.Valor, ngramas)))
            problemas.Add($"{nome} copia mais de {LimitesDaMateria.PalavrasCopiadasMaximo} palavras seguidas de um trecho; reescreva");

        return problemas;
    }

    /// <summary>True se o texto tem uma sequência de 13+ palavras igual a algum trecho (RN02).</summary>
    public static bool CopiaLiteral(string? texto, IReadOnlySet<string> ngramasDosTrechos)
    {
        if (string.IsNullOrWhiteSpace(texto)) return false;
        return JanelasDe(Palavras(texto)).Any(ngramasDosTrechos.Contains);
    }

    /// <summary>Todas as sequências de 13 palavras dos trechos, normalizadas.</summary>
    public static IReadOnlySet<string> Ngramas(IEnumerable<string> trechos) =>
        trechos.SelectMany(t => JanelasDe(Palavras(t))).ToHashSet();

    private static IEnumerable<string> JanelasDe(string[] palavras)
    {
        var tamanho = LimitesDaMateria.PalavrasCopiadasMaximo + 1;
        for (var i = 0; i + tamanho <= palavras.Length; i++)
            yield return string.Join(' ', palavras, i, tamanho);
    }

    private static string[] Palavras(string texto) =>
        RegrasPerfil.Normalizar(texto).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    private static int Ocorrencias(string texto, string trecho)
    {
        var total = 0;
        for (var i = texto.IndexOf(trecho, StringComparison.Ordinal); i >= 0; i = texto.IndexOf(trecho, i + trecho.Length, StringComparison.Ordinal))
            total++;
        return total;
    }
}
