using Jornal.Core.Comum;

namespace Jornal.Core.Recuperacao;

/// <summary>De onde vem um tema da pauta. Decide a vaga que ele pode ocupar (spec 05, passo 3).</summary>
public enum OrigemTema
{
    /// <summary>Tema específico: manchetes, incluindo a principal.</summary>
    Especifico,
    /// <summary>Uma das 4 categorias escolhidas: seções.</summary>
    Categoria,
    /// <summary>Subtema livre do texto livre: reforça a seção da sua categoria.</summary>
    Geral,
    /// <summary>Tema auxiliar aceito: só o bloco de sugestões (RF30).</summary>
    Auxiliar
}

/// <summary>Um tema ativo do perfil, pronto para consulta.</summary>
public record TemaDaPauta(
    OrigemTema Origem,
    string Texto,
    Guid? TemaPerfilId,
    /// <summary>A categoria do tema. Para categoria e geral, é a seção onde o assunto cai.</summary>
    Guid? CategoriaId,
    string? NomeCategoria,
    int Prioridade,
    Profundidade Profundidade)
{
    /// <summary>Identidade do tema na pauta: o id do tema do perfil, ou o da categoria.</summary>
    public Guid Chave => TemaPerfilId ?? CategoriaId
        ?? throw new InvalidOperationException("Tema sem id de tema nem de categoria.");
}

/// <summary>Um trecho devolvido pela busca vetorial, antes de qualquer filtro.</summary>
public record CandidatoTrecho(
    Guid TrechoId,
    Guid ItemId,
    string Texto,
    string Fonte,
    string Link,
    DateTimeOffset PublicadoEm,
    Guid CategoriaId,
    float[] Embedding,
    double Similaridade,
    /// <summary>O <c>duplicata_de</c> do item, usado só no filtro dos relacionados (RN04).</summary>
    Guid? DuplicataDe = null,
    /// <summary>Manchete original do item.</summary>
    string? Titulo = null);

/// <summary>Os candidatos que a busca trouxe para um tema, sem corte de limiar.</summary>
public record BuscaPorTema(TemaDaPauta Tema, IReadOnlyList<CandidatoTrecho> Candidatos);

public record ParametrosDaPauta(
    double LimiarSimilaridade,
    double LimiarMesmoFato,
    int MaxMaterias,
    int MaxSugestoes,
    int MaxFontesPorAssunto = 4,
    int MaxAssuntosPorCategoria = 2,
    double BonusPorFonte = 0.15,
    double FracaoMancheteDupla = 0.85,
    double? LimiarSimilaridadeCategoria = null)
{
    public static ParametrosDaPauta De(JornalOptions o) => new(
        o.Recuperacao.LimiarSimilaridade,
        o.Recuperacao.LimiarMesmoFato,
        o.Edicao.MaxMaterias,
        o.Edicao.MaxSugestoes,
        LimiarSimilaridadeCategoria: o.Recuperacao.LimiarSimilaridadeCategoria);

    /// <summary>
    /// Categoria e tema geral já filtram pelos feeds da categoria e usam o limiar próprio;
    /// específico e auxiliar buscam no acervo todo e usam o principal.
    /// </summary>
    public double LimiarPara(OrigemTema origem) =>
        origem is OrigemTema.Categoria or OrigemTema.Geral
            ? LimiarSimilaridadeCategoria ?? LimiarSimilaridade
            : LimiarSimilaridade;
}

/// <summary>Motivos de <see cref="TemaSemMateria"/>, como aparecem no log e na pauta.</summary>
public static class MotivosOmissao
{
    /// <summary>Nenhum trecho publicado na janela de 24h.</summary>
    public const string SemTrechosNaJanela = "sem_trechos_na_janela";
    /// <summary>Havia trechos, mas nenhum chegou ao limiar (RN03).</summary>
    public const string AbaixoDoLimiar = "abaixo_do_limiar";
    /// <summary>Os trechos do tema eram o mesmo fato de um tema mais prioritário (RF20).</summary>
    public const string AgrupadoEmOutroTema = "agrupado_em_outro_tema";
    /// <summary>Tinha assunto, mas perdeu a vaga no limite de matérias ou de sugestões.</summary>
    public const string ForaDoLimite = "fora_do_limite";
}

/// <summary>
/// Passos 1 a 3 da spec 05: limiar, agrupamento do mesmo fato e seleção. Puro: recebe o que
/// a busca vetorial trouxe e devolve a pauta, sem banco nem LLM. Os relacionados (passo 4)
/// dependem de outra consulta e são preenchidos depois, pelo recuperador.
/// </summary>
public static class MontadorDePauta
{
    public const string SecaoDestaque = "Destaque";
    public const string SecaoSugestoes = "Sugestões";

    public static PautaDaEdicao Montar(
        Guid perfilId,
        int perfilVersao,
        DateTimeOffset referencia,
        IReadOnlyList<BuscaPorTema> buscas,
        ParametrosDaPauta p)
    {
        var omitidos = new List<TemaSemMateria>();

        var porTema = buscas
            .GroupBy(b => b.Tema.Chave)
            .Select(g => (Tema: g.First().Tema, Candidatos: g.SelectMany(b => b.Candidatos).ToList()))
            .ToList();

        var aceitos = new List<(TemaDaPauta Tema, CandidatoTrecho Trecho)>();

        foreach (var (tema, candidatos) in porTema)
        {
            var melhor = candidatos.Count == 0 ? 0 : candidatos.Max(c => c.Similaridade);
            var acima = candidatos.Where(c => c.Similaridade >= p.LimiarPara(tema.Origem)).ToList();

            if (acima.Count == 0)
            {
                omitidos.Add(Omitido(tema,
                    candidatos.Count == 0 ? MotivosOmissao.SemTrechosNaJanela : MotivosOmissao.AbaixoDoLimiar,
                    melhor));
                continue;
            }

            aceitos.AddRange(acima.Select(c => (tema, c)));
        }

        var grupos = Agrupar(aceitos, p.LimiarMesmoFato);
        var assuntos = grupos.Select(g => CriarAssunto(g, p)).ToList();

        var (pauta, sugestoes) = Selecionar(assuntos, porTema.Select(t => t.Tema).ToList(), p);

        var naPauta = pauta.Concat(sugestoes)
            .SelectMany(a => a.Par is null ? [a.Assunto] : new[] { a.Assunto, a.Par })
            .Select(a => a.TemaPerfilId ?? a.CategoriaId)
            .ToHashSet();
        var comAssunto = assuntos.Select(a => a.Tema.Chave).ToHashSet();

        foreach (var (tema, candidatos) in porTema)
        {
            if (naPauta.Contains(tema.Chave) || omitidos.Any(o => Chave(o) == tema.Chave)) continue;

            omitidos.Add(Omitido(tema,
                comAssunto.Contains(tema.Chave) ? MotivosOmissao.ForaDoLimite : MotivosOmissao.AgrupadoEmOutroTema,
                candidatos.Max(c => c.Similaridade)));
        }

        return new PautaDaEdicao(
            perfilId, perfilVersao, referencia,
            pauta.Select(a => a.Assunto).ToList(),
            sugestoes.Select(a => a.Assunto).ToList(),
            omitidos);
    }

    private sealed class Grupo
    {
        public List<(CandidatoTrecho Trecho, List<(TemaDaPauta Tema, double Sim)> Hits)> Trechos { get; } = [];
        private double[]? _soma;

        public float[] Centroide()
        {
            var c = new float[_soma!.Length];
            for (var i = 0; i < c.Length; i++) c[i] = (float)(_soma[i] / Trechos.Count);
            return c;
        }

        public void Adicionar(CandidatoTrecho trecho, List<(TemaDaPauta, double)> hits)
        {
            _soma ??= new double[trecho.Embedding.Length];
            for (var i = 0; i < _soma.Length; i++) _soma[i] += trecho.Embedding[i];
            Trechos.Add((trecho, hits));
        }
    }

    private static List<Grupo> Agrupar(
        List<(TemaDaPauta Tema, CandidatoTrecho Trecho)> aceitos, double limiarMesmoFato)
    {
        var trechos = aceitos
            .GroupBy(a => a.Trecho.TrechoId)
            .Select(g => (
                Trecho: g.First().Trecho,
                Hits: g.Select(a => (a.Tema, a.Trecho.Similaridade)).ToList()))
            .OrderByDescending(t => t.Hits.Max(h => h.Similaridade))
            .ThenBy(t => t.Trecho.TrechoId)
            .ToList();

        var grupos = new List<Grupo>();

        foreach (var (trecho, hits) in trechos)
        {
            var destino = grupos.FirstOrDefault(g =>
                Vetores.SimilaridadeCosseno(g.Centroide(), trecho.Embedding) >= limiarMesmoFato);

            if (destino is null)
            {
                destino = new Grupo();
                grupos.Add(destino);
            }

            destino.Adicionar(trecho, hits);
        }

        return grupos;
    }

    private sealed record AssuntoInterno(Assunto Assunto, TemaDaPauta Tema)
    {
        public Guid Chave => Tema.Chave;
        public double Score => Assunto.Score;
        public Assunto? Par => Assunto.Par;
    }

    private static AssuntoInterno CriarAssunto(Grupo grupo, ParametrosDaPauta p)
    {
        var dono = grupo.Trechos
            .SelectMany(t => t.Hits)
            .OrderByDescending(h => h.Tema.Prioridade * h.Sim)
            .First().Tema;

        double SimComDono(CandidatoTrecho t, List<(TemaDaPauta Tema, double Sim)> hits) =>
            hits.Where(h => h.Tema.Chave == dono.Chave).Select(h => h.Sim).DefaultIfEmpty(hits.Max(h => h.Sim)).Max();

        var base_ = grupo.Trechos
            .Select(t => (t.Trecho, Sim: SimComDono(t.Trecho, t.Hits)))
            .GroupBy(t => t.Trecho.Fonte)
            .Select(g => g.OrderByDescending(t => t.Sim).First())
            .OrderByDescending(t => t.Sim)
            .Take(p.MaxFontesPorAssunto)
            .ToList();

        var maxSim = base_[0].Sim;
        var relevancia = maxSim * (1 + p.BonusPorFonte * (base_.Count - 1));

        var assunto = new Assunto(
            Secao: dono.Origem switch
            {
                OrigemTema.Especifico => SecaoDestaque,
                OrigemTema.Auxiliar => SecaoSugestoes,
                _ => dono.NomeCategoria ?? SecaoDestaque
            },
            Tipo: dono.Origem == OrigemTema.Auxiliar ? TipoMateria.Sugestao : TipoMateria.Normal,
            TemaPerfilId: dono.TemaPerfilId,
            CategoriaId: dono.CategoriaId,
            Relevancia: relevancia,
            Prioridade: dono.Prioridade,
            Profundidade: dono.Profundidade,
            Base: base_.Select(t => Recuperado(t.Trecho, t.Sim)).ToList(),
            Relacionados: [])
        {
            Centroide = Vetores.Centroide(base_.Select(t => t.Trecho.Embedding).ToList()),
            DeTemaEspecifico = dono.Origem == OrigemTema.Especifico
        };

        return new AssuntoInterno(assunto, dono);
    }

    public static TrechoRecuperado Recuperado(CandidatoTrecho t, double sim) =>
        new(t.TrechoId, t.ItemId, RefPrompt: "", t.Texto, t.Fonte, t.Link, t.PublicadoEm, sim) { Titulo = t.Titulo };

    private static (List<AssuntoInterno> Pauta, List<AssuntoInterno> Sugestoes) Selecionar(
        List<AssuntoInterno> assuntos, List<TemaDaPauta> temas, ParametrosDaPauta p)
    {
        var ordenados = assuntos
            .Where(a => a.Tema.Origem != OrigemTema.Auxiliar)
            .OrderByDescending(a => a.Score)
            .ToList();

        var sugestoes = assuntos
            .Where(a => a.Tema.Origem == OrigemTema.Auxiliar)
            .OrderByDescending(a => a.Score)
            .Take(p.MaxSugestoes)
            .ToList();

        if (ordenados.Count == 0) return ([], sugestoes);

        var principal = ordenados.FirstOrDefault(a => a.Tema.Origem == OrigemTema.Especifico)
                        ?? ordenados[0];

        var selecionados = new List<AssuntoInterno> { principal };

        var manchetes = ordenados
            .Where(a => a.Tema.Origem == OrigemTema.Especifico && a != principal && a.Chave != principal.Chave)
            .GroupBy(a => a.Chave)
            .Select(g => g.First());
        selecionados.AddRange(manchetes);

        var categorias = OrdemDasSecoes(temas);
        foreach (var categoriaId in categorias)
        {
            var jaTem = principal.Tema.Origem != OrigemTema.Especifico && principal.Assunto.CategoriaId == categoriaId ? 1 : 0;
            var limite = LimiteDaSecao(PrioridadeDaCategoria(temas, categoriaId), p.MaxAssuntosPorCategoria);
            selecionados.AddRange(ordenados
                .Where(a => a != principal && DaSecao(a, categoriaId))
                .Take(Math.Max(0, limite - jaTem)));
        }

        while (selecionados.Count > p.MaxMaterias)
        {
            var cortavel = selecionados
                .Where(a => a != principal)
                .Where(a => a.Tema.Origem == OrigemTema.Especifico ||
                            selecionados.Count(o => o != principal && DaSecao(o, a.Assunto.CategoriaId)) > 1)
                .OrderBy(a => a.Score)
                .FirstOrDefault();

            if (cortavel is null) break;
            selecionados.Remove(cortavel);
        }

        var segundo = selecionados.Where(a => a != principal).OrderByDescending(a => a.Score).FirstOrDefault();
        var principalFinal = principal.Assunto with { Tipo = TipoMateria.Principal, Secao = SecaoDestaque };

        if (principal.Tema.Origem == OrigemTema.Especifico &&
            segundo is { Tema.Origem: OrigemTema.Especifico } &&
            segundo.Score >= p.FracaoMancheteDupla * principal.Score)
        {
            selecionados.Remove(segundo);
            principalFinal = principalFinal with { Formato = FormatoMateria.Duplo, Par = segundo.Assunto };
        }

        var resultado = new List<AssuntoInterno> { principal with { Assunto = principalFinal } };
        resultado.AddRange(selecionados
            .Where(a => a != principal && a.Tema.Origem == OrigemTema.Especifico)
            .OrderByDescending(a => a.Score));
        foreach (var categoriaId in categorias)
            resultado.AddRange(selecionados
                .Where(a => a != principal && DaSecao(a, categoriaId))
                .OrderByDescending(a => a.Score));

        return (resultado, sugestoes.Select(s => s with { Assunto = s.Assunto with { Tipo = TipoMateria.Sugestao } }).ToList());
    }

    private static bool DaSecao(AssuntoInterno a, Guid? categoriaId) =>
        a.Tema.Origem is OrigemTema.Categoria or OrigemTema.Geral && a.Assunto.CategoriaId == categoriaId;

    /// <summary>As categorias do perfil, da maior para a menor prioridade.</summary>
    private static int PrioridadeDaCategoria(List<TemaDaPauta> temas, Guid categoriaId) =>
        temas.Where(t => t.Origem == OrigemTema.Categoria && t.CategoriaId == categoriaId)
            .Select(t => t.Prioridade).DefaultIfEmpty(3).Max();

    /// <summary>
    /// Quantos assuntos a seção pode ter. A prioridade da categoria governa o espaço, não só a
    /// ordem: 1 ou 2 abre só 1 assunto, 3 abre o padrão (<paramref name="padrao"/>, 2) e 4 ou 5
    /// abrem mais um. Sem isso, "menos futebol" não mudaria nada visível na edição seguinte.
    /// </summary>
    public static int LimiteDaSecao(int prioridade, int padrao) => prioridade switch
    {
        <= 2 => Math.Max(1, padrao - 1),
        3 => padrao,
        _ => padrao + 1
    };

    private static List<Guid> OrdemDasSecoes(List<TemaDaPauta> temas) =>
        temas
            .Where(t => t.Origem == OrigemTema.Categoria && t.CategoriaId is not null)
            .Select((t, i) => (t, i))
            .OrderByDescending(x => x.t.Prioridade)
            .ThenBy(x => x.i)
            .Select(x => x.t.CategoriaId!.Value)
            .Distinct()
            .ToList();

    private static TemaSemMateria Omitido(TemaDaPauta tema, string motivo, double melhor) =>
        new(tema.TemaPerfilId, tema.Origem == OrigemTema.Categoria ? tema.CategoriaId : null,
            tema.Texto, motivo, melhor);

    private static Guid Chave(TemaSemMateria o) => o.TemaPerfilId ?? o.CategoriaId ?? Guid.Empty;
}
