using Jornal.Core.Comum;

namespace Jornal.Core.Recuperacao;

/// <summary>
/// Passo 4 (RF21, RF22, RN04) e passo final de numeração das referências. Puro: a consulta
/// ao acervo histórico fica no recuperador, a decisão fica aqui.
/// </summary>
public static class Relacionados
{
    /// <summary>
    /// Escolhe os relacionados de um assunto entre os candidatos que a busca trouxe.
    /// </summary>
    /// <param name="itensDoAssunto">Itens da base: nunca voltam como relacionados (RN04).</param>
    /// <param name="fuso">Para "no máximo 1 por dia" contar o dia do leitor, não o UTC.</param>
    public static IReadOnlyList<TrechoRecuperado> Selecionar(
        float[] centroide,
        IEnumerable<CandidatoTrecho> candidatos,
        IReadOnlySet<Guid> itensDoAssunto,
        double limiar,
        double limiarMesmoFato,
        int maximo,
        TimeZoneInfo fuso)
    {
        return candidatos
            .Where(c => !itensDoAssunto.Contains(c.ItemId))
            .Where(c => c.DuplicataDe is not { } original || !itensDoAssunto.Contains(original))
            .Select(c => (Candidato: c, Sim: Vetores.SimilaridadeCosseno(centroide, c.Embedding)))
            .Where(x => x.Sim >= limiar && x.Sim < limiarMesmoFato)
            .OrderByDescending(x => x.Sim)
            .GroupBy(x => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(x.Candidato.PublicadoEm, fuso).DateTime))
            .Select(g => g.First())
            .OrderByDescending(x => x.Sim)
            .Take(maximo)
            .Select(x => MontadorDePauta.Recuperado(x.Candidato, x.Sim))
            .ToList();
    }

    /// <summary>
    /// Dá a cada trecho da pauta um identificador curto e estável (<c>t_1</c>, <c>t_2</c>...),
    /// que é como os prompts citam a fonte (spec 06). O mesmo trecho recebe o mesmo id.
    /// </summary>
    public static PautaDaEdicao NumerarReferencias(PautaDaEdicao pauta)
    {
        var ids = new Dictionary<Guid, string>();

        TrechoRecuperado Numerar(TrechoRecuperado t)
        {
            if (!ids.TryGetValue(t.TrechoId, out var id))
                ids[t.TrechoId] = id = $"t_{ids.Count + 1}";
            return t with { RefPrompt = id };
        }

        Assunto NumerarAssunto(Assunto a) => a with
        {
            Base = a.Base.Select(Numerar).ToList(),
            Relacionados = a.Relacionados.Select(Numerar).ToList(),
            Par = a.Par is null ? null : NumerarAssunto(a.Par)
        };

        return pauta with
        {
            Assuntos = pauta.Assuntos.Select(NumerarAssunto).ToList(),
            Sugestoes = pauta.Sugestoes.Select(NumerarAssunto).ToList()
        };
    }
}
