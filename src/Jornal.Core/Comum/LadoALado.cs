using System.Text;

namespace Jornal.Core.Comum;

/// <summary>
/// Imprime dois textos em colunas no terminal, quebrando em palavras, para o
/// <c>comparar-rag</c> da demo (spec 09): o modelo sozinho de um lado, com os trechos do outro.
/// </summary>
public static class LadoALado
{
    public static string Colunas(string tituloEsquerda, string esquerda, string tituloDireita, string direita, int largura = 58)
    {
        var e = Quebrar($"{tituloEsquerda}\n{new string('─', Math.Min(largura, tituloEsquerda.Length))}\n{esquerda}", largura);
        var d = Quebrar($"{tituloDireita}\n{new string('─', Math.Min(largura, tituloDireita.Length))}\n{direita}", largura);

        var sb = new StringBuilder();
        for (var i = 0; i < Math.Max(e.Count, d.Count); i++)
        {
            var esq = i < e.Count ? e[i] : "";
            var dir = i < d.Count ? d[i] : "";
            sb.Append(esq.PadRight(largura)).Append(" │ ").AppendLine(dir.TrimEnd());
        }

        return sb.ToString().TrimEnd();
    }

    /// <summary>Quebra em linhas de até <paramref name="largura"/> caracteres, sem partir palavras. Palavra maior que a largura fica inteira.</summary>
    public static List<string> Quebrar(string texto, int largura)
    {
        var linhas = new List<string>();

        foreach (var paragrafo in texto.ReplaceLineEndings("\n").Split('\n'))
        {
            var atual = new StringBuilder();
            foreach (var palavra in paragrafo.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (atual.Length > 0 && atual.Length + 1 + palavra.Length > largura)
                {
                    linhas.Add(atual.ToString());
                    atual.Clear();
                }

                if (atual.Length > 0) atual.Append(' ');
                atual.Append(palavra);
            }

            linhas.Add(atual.ToString());
        }

        return linhas;
    }
}
