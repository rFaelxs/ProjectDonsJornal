using Jornal.Core.Comum;
using Jornal.Core.Recuperacao;

namespace Jornal.Core.Geracao;

/// <summary>
/// Com que profundidade o redator escreve cada assunto (spec 06). Parte da preferência do perfil e
/// desce para breve, só título e linha fina, quando a base não tem com o que preencher o texto.
/// </summary>
public static class ProfundidadeDaRedacao
{
    /// <summary>
    /// Caracteres que a base precisa trazer além das manchetes para a matéria ter texto. O texto
    /// pedido tem de 220 a 420; com uma base menor que isso, o modelo completava com o que não
    /// estava nela: "anunciou", "para monitoramento" (conferência do CA-06.6).
    /// </summary>
    public const int BaseMinimaParaTexto = 250;

    public static Profundidade De(Assunto assunto)
    {
        if (assunto.Tipo == TipoMateria.Sugestao) return Profundidade.Breve;

        var base_ = assunto.Base.Concat(assunto.Par?.Base ?? []);
        return ConteudoAlemDaManchete(base_) < BaseMinimaParaTexto ? Profundidade.Breve : assunto.Profundidade;
    }

    /// <summary>
    /// O que os trechos dizem além da manchete. A manchete já vira título e linha fina; é o resto
    /// que sustenta o texto. Itens repetidos contam uma vez.
    /// </summary>
    public static int ConteudoAlemDaManchete(IEnumerable<TrechoRecuperado> trechos) =>
        trechos
            .DistinctBy(t => (t.ItemId, t.Texto))
            .Sum(t => SemManchete(t).Length);

    private static string SemManchete(TrechoRecuperado t)
    {
        var texto = t.Texto.Trim();
        if (t.Titulo is not { Length: > 0 } titulo || !texto.StartsWith(titulo.Trim(), StringComparison.Ordinal))
            return texto;

        return texto[titulo.Trim().Length..].TrimStart('.', ' ');
    }
}
