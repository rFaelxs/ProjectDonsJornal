using Jornal.Core.Comum;

namespace Jornal.Core.Perfis;

/// <summary>Uma categoria ou subtema do catálogo que pode ser sugerido como auxiliar.</summary>
public record ItemDoCatalogo(
    RefTipoSugestao RefTipo,
    Guid RefId,
    string Nome,
    /// <summary>A própria categoria, ou a categoria-mãe do subtema.</summary>
    Guid CategoriaId,
    float[] Embedding);

/// <summary>Um vetor de consulta do passo 5, com o nome que aparece no motivo.</summary>
public record ConsultaDeSugestao(string Origem, float[] Embedding);

/// <summary>Sugestão pronta para a tela: "parecido com <see cref="ParecidoCom"/>".</summary>
public record SugestaoProposta(
    RefTipoSugestao RefTipo,
    Guid RefId,
    string Nome,
    Guid CategoriaId,
    double Similaridade,
    string ParecidoCom);

/// <summary>
/// Passo 5 da spec 03 (RF10). O catálogo tem algumas dezenas de itens, então a busca é em
/// memória: não vale uma consulta vetorial no banco por vetor de consulta.
/// </summary>
public static class SeletorDeSugestoes
{
    public const int VizinhosPorConsulta = 3;

    /// <param name="categoriasEscolhidas">
    /// Excluídas, assim como todos os subtemas delas: a categoria escolhida já cobre os
    /// próprios subtemas, e sugerir um deles seria redundante (CA-03.3).
    /// </param>
    public static IReadOnlyList<SugestaoProposta> Selecionar(
        IEnumerable<ConsultaDeSugestao> consultas,
        IReadOnlyList<ItemDoCatalogo> catalogo,
        IReadOnlySet<Guid> categoriasEscolhidas,
        double limiar,
        int maximo)
    {
        var elegiveis = catalogo
            .Where(c => !categoriasEscolhidas.Contains(c.CategoriaId))
            .ToList();

        var melhores = new Dictionary<(RefTipoSugestao, Guid), SugestaoProposta>();

        foreach (var consulta in consultas)
        {
            var vizinhos = elegiveis
                .Select(c => (Item: c, Sim: Vetores.SimilaridadeCosseno(consulta.Embedding, c.Embedding)))
                .OrderByDescending(x => x.Sim)
                .Take(VizinhosPorConsulta);

            foreach (var (item, sim) in vizinhos)
            {
                var chave = (item.RefTipo, item.RefId);
                if (melhores.TryGetValue(chave, out var atual) && atual.Similaridade >= sim) continue;

                melhores[chave] = new SugestaoProposta(
                    item.RefTipo, item.RefId, item.Nome, item.CategoriaId, sim, consulta.Origem);
            }
        }

        return melhores.Values
            .Where(s => s.Similaridade >= limiar)
            .OrderByDescending(s => s.Similaridade)
            .Take(maximo)
            .ToList();
    }
}
