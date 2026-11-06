using Jornal.Core.Geracao;

namespace Jornal.Web.Models;

/// <summary>A página /edicoes: as edições do usuário, da mais recente para a mais antiga.</summary>
public class EdicoesViewModel
{
    public required string Apelido { get; init; }
    public required IReadOnlyList<ResumoDaEdicao> Edicoes { get; init; }
}

/// <summary>A leitura de uma edição em HTML: o mesmo conteúdo do PDF e o que foi descartado.</summary>
public class EdicaoViewModel
{
    public required ResumoDaEdicao Resumo { get; init; }
    public required EdicaoImpressa Impressa { get; init; }

    /// <summary>Matérias descartadas pelo verificador (RN01) ou cortadas por espaço, com o motivo.</summary>
    public required IReadOnlyList<(string Titulo, string Motivo)> Descartadas { get; init; }

    public static string MotivoLegivel(string motivo) => motivo switch
    {
        MontadorDeEdicao.MotivoSemBase => "os trechos não sustentavam uma matéria",
        MontadorDeEdicao.MotivoVerificador => "o verificador encontrou afirmação sem fonte",
        MontadorDeEdicao.MotivoValidacao => "fora das regras de tamanho ou de cópia",
        MontadorDeEdicao.MotivoSemEspaco => "não coube nas 2 páginas",
        _ => motivo
    };
}
