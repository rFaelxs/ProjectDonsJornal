using System.Globalization;
using System.Text;
using Jornal.Core.Comum;

namespace Jornal.Core.Perfis;

/// <summary>
/// Regras puras do perfil (spec 03). Ficam fora do serviço de persistência para que a UI,
/// o serviço e os testes apliquem exatamente a mesma regra.
/// </summary>
public static class RegrasPerfil
{
    public const int PrioridadeEspecifico = 5;
    public const int PrioridadeCategoria = 3;
    public const int PrioridadeGeral = 3;
    public const int PrioridadeAuxiliar = 1;

    /// <summary>RN07: exatamente <paramref name="exigidas"/> categorias, sem repetição.</summary>
    public static void ValidarCategorias(IReadOnlyCollection<Guid> categorias, int exigidas = 4)
    {
        var distintas = categorias.Distinct().Count();

        if (distintas != categorias.Count)
            throw new RegraNegocioException("RN07", "A mesma categoria foi escolhida duas vezes.");

        if (distintas != exigidas)
            throw new RegraNegocioException("RN07",
                $"Escolha exatamente {exigidas} categorias (foram {distintas}).");
    }

    /// <summary>Prioridade inicial de cada origem (spec 03, tabela de prioridades, RF04).</summary>
    public static int PrioridadeInicial(TipoTema tipo) => tipo switch
    {
        TipoTema.Especifico => PrioridadeEspecifico,
        TipoTema.Geral => PrioridadeGeral,
        TipoTema.Auxiliar => PrioridadeAuxiliar,
        _ => throw new ArgumentOutOfRangeException(nameof(tipo), tipo, null)
    };

    /// <summary>
    /// Texto que vira o embedding do tema (spec 03, passo 7): o próprio texto, sem a categoria.
    /// A calibração de 06/11/2026 mostrou que o sufixo "(categoria)" puxa o vetor para o assunto
    /// genérico da categoria e piora todos os acertos (docs/calibracao.md, medição 2).
    /// </summary>
    public static string TextoParaEmbedding(string texto) => texto.Trim();

    /// <summary>
    /// Forma de comparação: minúsculas, sem acento, sem pontuação e com espaços colapsados.
    /// Usada para decidir se um tema geral "coincide" com uma categoria (spec 03, passo 4).
    /// </summary>
    public static string Normalizar(string texto)
    {
        var decomposto = texto.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposto.Length);

        foreach (var c in decomposto)
        {
            var categoria = CharUnicodeInfo.GetUnicodeCategory(c);
            if (categoria == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        }

        return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}
