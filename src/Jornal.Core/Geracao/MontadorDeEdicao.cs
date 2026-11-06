using Jornal.Core.Comum;
using Jornal.Core.Recuperacao;

namespace Jornal.Core.Geracao;

/// <summary>
/// Transforma o rascunho do redator nas matérias da edição, na ordem da pauta (spec 06,
/// "Montagem da edição"). Puro: as fontes são ligadas pelo <c>item_id</c> dos trechos, sem
/// consultar o banco.
/// </summary>
public static class MontadorDeEdicao
{
    public const string MotivoSemBase = "sem_base";
    public const string MotivoVerificador = "verificador";
    public const string MotivoValidacao = "validacao";
    public const string MotivoSemEspaco = "sem_espaco";

    /// <summary>
    /// Substitui as matérias da edição pelas do rascunho. Descartadas ficam gravadas com
    /// <c>verificada = false</c> e o motivo (RN01). Se a principal foi descartada, o assunto
    /// aprovado de maior score assume o lugar.
    /// </summary>
    public static void Preencher(Edicao edicao, PautaDaEdicao pauta, EdicaoRascunho rascunho)
    {
        edicao.PerfilVersao = pauta.PerfilVersao;
        edicao.PromptVersao = rascunho.PromptVersao;
        edicao.ModeloChat = rascunho.ModeloChat;

        var todas = rascunho.Aprovadas.Select(m => (Rascunho: m, Motivo: (string?)null))
            .Concat(rascunho.Descartadas.Select(d => (Rascunho: d.Materia, Motivo: (string?)d.Motivo)))
            .ToList();

        var materias = new List<Materia>();
        foreach (var assunto in pauta.Assuntos.Concat(pauta.Sugestoes))
        {
            var alvos = assunto.Par is null ? new[] { assunto } : [assunto, assunto.Par];
            foreach (var alvo in alvos)
                materias.AddRange(todas
                    .Where(t => ReferenceEquals(t.Rascunho.Assunto, alvo))
                    .Select(t => Criar(t.Rascunho, alvo, t.Motivo)));
        }

        PromoverPrincipal(materias);

        for (var i = 0; i < materias.Count; i++) materias[i].Ordem = i + 1;

        edicao.Materias.Clear();
        edicao.Materias.AddRange(materias);
    }

    /// <summary>Publicada = aprovada pelo verificador e não cortada por espaço.</summary>
    public static bool Publicada(Materia m) => m.Verificada && m.MotivoDescarte is null;

    private static void PromoverPrincipal(List<Materia> materias)
    {
        if (materias.Any(m => m.Tipo == TipoMateria.Principal && Publicada(m))) return;

        var substituta = materias
            .Where(m => Publicada(m) && m.Tipo != TipoMateria.Sugestao)
            .MaxBy(m => m.Score);
        if (substituta is null) return;

        materias.Remove(substituta);
        substituta.Tipo = TipoMateria.Principal;
        substituta.Secao = MontadorDePauta.SecaoDestaque;

        var antiga = materias.FindIndex(m => m.Tipo == TipoMateria.Principal);
        if (antiga >= 0) materias[antiga].Tipo = TipoMateria.Normal;

        materias.Insert(0, substituta);
    }

    private static Materia Criar(MateriaRascunho r, Assunto alvo, string? motivo)
    {
        var aprovada = motivo is null;
        var baseDoAlvo = alvo.Formato == FormatoMateria.Duplo && alvo.Par is { } par && aprovada && r.Titulo.Contains(" + ")
            ? alvo.Base.Concat(par.Base).ToList()
            : alvo.Base.ToList();
        var relacionadosDoAlvo = alvo.Relacionados.Concat(alvo.Par?.Relacionados ?? []).ToList();

        var materia = new Materia
        {
            Secao = alvo.Secao,
            Tipo = alvo.Tipo,
            TemaPerfilId = alvo.TemaPerfilId,
            CategoriaId = alvo.TemaPerfilId is null ? alvo.CategoriaId : null,
            Titulo = Limitar(string.IsNullOrWhiteSpace(r.Titulo) ? RedatorExtrativo.TituloDe(alvo.Base[0]) : r.Titulo,
                LimitesDaMateria.TituloExtrativo)!,
            LinhaFina = Limitar(r.LinhaFina, LimitesDaMateria.LinhaFina),
            Texto = Limitar(r.Texto, LimitesDaMateria.TextoMaximo),
            Verificada = aprovada,
            MotivoDescarte = motivo,
            Score = alvo.Score
        };

        var porRef = baseDoAlvo.Concat(alvo.Par?.Base ?? []).GroupBy(t => t.RefPrompt).ToDictionary(g => g.Key, g => g.First());
        var bases = r.FontesUsadas.Where(porRef.ContainsKey).Select(id => porRef[id].ItemId).ToList();
        if (bases.Count == 0) bases.AddRange(baseDoAlvo.Take(1).Select(t => t.ItemId));

        foreach (var itemId in bases.Distinct())
            materia.Fontes.Add(new MateriaFonte { Materia = materia, ItemId = itemId, Papel = PapelFonte.Base });

        var relPorRef = relacionadosDoAlvo.GroupBy(t => t.RefPrompt).ToDictionary(g => g.Key, g => g.First());
        foreach (var rel in r.Relacionados.Where(x => relPorRef.ContainsKey(x.Ref)).DistinctBy(x => relPorRef[x.Ref].ItemId))
        {
            if (bases.Contains(relPorRef[rel.Ref].ItemId)) continue;
            materia.Fontes.Add(new MateriaFonte
            {
                Materia = materia,
                ItemId = relPorRef[rel.Ref].ItemId,
                Papel = PapelFonte.Relacionado,
                Frase = Limitar(rel.Frase, 300),
                StatusRelacionado = Limitar(rel.Status, 120)
            });
        }

        return materia;
    }

    private static string? Limitar(string? texto, int maximo)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var t = texto.Trim();
        return t.Length <= maximo ? t : t[..(maximo - 1)].TrimEnd() + "…";
    }
}
