using Jornal.Core.Comum;
using Jornal.Core.Geracao;
using Microsoft.Extensions.Options;

namespace Jornal.Infrastructure.Pdf;

/// <summary>O PDF final e o que precisou sair para ele caber.</summary>
public record ResultadoDiagramacao(EdicaoImpressa Edicao, byte[] Pdf, int Paginas, IReadOnlyList<Guid> Cortadas);

/// <summary>
/// Garante o limite de páginas (RF32, RNF05): renderiza, e enquanto passar de
/// <c>Edicao:MaxPaginas</c>, tira a matéria de menor score que não seja a principal nem a única
/// da seção, e renderiza de novo (spec 06, "Montagem da edição").
/// </summary>
public class Diagramador(IEdicaoRenderer renderizador, IOptions<JornalOptions> options)
{
    public async Task<ResultadoDiagramacao> DiagramarAsync(EdicaoImpressa edicao, CancellationToken ct)
    {
        var maximo = options.Value.Edicao.MaxPaginas;
        var atual = edicao;
        var cortadas = new List<Guid>();

        while (true)
        {
            var pdf = await renderizador.RenderPdfAsync(atual, ct);
            var paginas = RenderizadorPdf.ContarPaginas(pdf);
            if (paginas <= maximo) return new ResultadoDiagramacao(atual, pdf, paginas, cortadas);

            var corte = EscolherCorte(atual);
            if (corte is null) return new ResultadoDiagramacao(atual, pdf, paginas, cortadas);

            cortadas.Add(corte.Id);
            atual = atual.Sem(corte.Id);
        }
    }

    /// <summary>
    /// A próxima matéria a sair. Primeiro respeita "nem a principal nem a única da seção"; se só
    /// sobraram seções de uma matéria, o limite de páginas vence e qualquer uma menos a principal
    /// pode sair.
    /// </summary>
    public static MateriaImpressa? EscolherCorte(EdicaoImpressa e)
    {
        var candidatas = e.Materias.Where(m => m.Tipo != TipoMateria.Principal).ToList();

        return candidatas.Where(m => e.Materias.Count(o => o.Secao == m.Secao) > 1).MinBy(m => m.Score)
               ?? candidatas.MinBy(m => m.Score);
    }
}
