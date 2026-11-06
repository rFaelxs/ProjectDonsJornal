using System.Globalization;
using Jornal.Core.Comum;

namespace Jornal.Core.Geracao;

/// <summary>Uma fonte como sai no rodapé da matéria (RF31): veículo e data, por extenso.</summary>
public record FonteImpressa(string Veiculo, DateTime Data);

/// <summary>Um relacionado como sai na matéria: "Antes: frase (veículo, data) · status".</summary>
public record RelacionadoImpresso(string Frase, string Veiculo, DateTime Data, string? Status);

/// <summary>Uma matéria publicada, já com os dados das fontes resolvidos.</summary>
public record MateriaImpressa(
    Guid Id,
    TipoMateria Tipo,
    string Secao,
    string Titulo,
    string? LinhaFina,
    string? Texto,
    double Score,
    IReadOnlyList<FonteImpressa> Fontes,
    IReadOnlyList<RelacionadoImpresso> Relacionados);

/// <summary>
/// O que o renderizador precisa para desenhar a edição (spec 07). Separado da entidade para o
/// PDF não depender do EF e para o corte por espaço trabalhar em memória.
/// </summary>
public record EdicaoImpressa(
    string NomeJornal,
    int Numero,
    DateOnly Data,
    DateTime FechadaEm,
    IReadOnlyList<MateriaImpressa> Materias,
    string? EnderecoAvaliacao,
    bool ModoExtrativo)
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>"quinta-feira, 6 de novembro de 2026".</summary>
    public string DataPorExtenso => Data.ToString("dddd, d 'de' MMMM 'de' yyyy", PtBr);

    /// <summary>
    /// Monta a partir da edição gravada. Exige <c>Materias → Fontes → Item</c> carregados.
    /// Só entram as matérias publicadas (RN01), na ordem gravada.
    /// </summary>
    public static EdicaoImpressa De(
        Edicao edicao, string nomeJornal, string? enderecoAvaliacao, TimeZoneInfo fuso, DateTimeOffset fechadaEm)
    {
        DateTime Local(DateTimeOffset d) => TimeZoneInfo.ConvertTime(d, fuso).DateTime;

        var materias = edicao.Materias
            .Where(MontadorDeEdicao.Publicada)
            .OrderBy(m => m.Ordem)
            .Select(m => new MateriaImpressa(
                m.Id, m.Tipo, m.Secao, m.Titulo, m.LinhaFina, m.Texto, m.Score,
                m.Fontes.Where(f => f.Papel == PapelFonte.Base && f.Item is not null)
                    .OrderBy(f => f.Item!.PublicadoEm)
                    .Select(f => new FonteImpressa(f.Item!.Fonte, Local(f.Item.PublicadoEm)))
                    .ToList(),
                m.Fontes.Where(f => f.Papel == PapelFonte.Relacionado && f.Item is not null)
                    .OrderBy(f => f.Item!.PublicadoEm)
                    .Select(f => new RelacionadoImpresso(f.Frase ?? f.Item!.Titulo, f.Item!.Fonte,
                        Local(f.Item.PublicadoEm), f.StatusRelacionado))
                    .ToList()))
            .ToList();

        return new EdicaoImpressa(
            nomeJornal, edicao.Numero, edicao.DataRef, Local(fechadaEm), materias, enderecoAvaliacao,
            ModoExtrativo: edicao.PromptVersao == RedatorExtrativo.PromptVersao);
    }

    /// <summary>A mesma edição sem uma matéria, para o corte por espaço (RNF05).</summary>
    public EdicaoImpressa Sem(Guid materiaId) =>
        this with { Materias = Materias.Where(m => m.Id != materiaId).ToList() };
}
