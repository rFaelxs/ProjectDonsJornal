using System.Globalization;
using Jornal.Core.Comum;
using Jornal.Core.Geracao;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using UglyToad.PdfPig;

namespace Jornal.Infrastructure.Pdf;

/// <summary>
/// PDF A4 da edição com QuestPDF (spec 07). Identidade própria (RN06): Source Serif 4 embutida,
/// só preto e cinza (RNF01), sem imagens (RNF03) e sem links clicáveis (RNF04).
/// </summary>
public class RenderizadorPdf : IEdicaoRenderer
{
    public const string Familia = "Source Serif 4";

    private const string Cinza = "#555555";
    private const string Filete = "#7A7A7A";

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly Lazy<bool> Preparado = new(Preparar);

    public Task<byte[]> RenderPdfAsync(EdicaoImpressa edicao, CancellationToken ct) =>
        Task.FromResult(Documento(edicao).GeneratePdf());

    public Task<byte[]> RenderPreviaAsync(EdicaoImpressa edicao, CancellationToken ct) =>
        Task.FromResult(Documento(edicao)
            .GenerateImages(new ImageGenerationSettings { ImageFormat = ImageFormat.Png, RasterDpi = 110 })
            .First());

    public Task<IReadOnlyList<byte[]>> RenderPaginasAsync(EdicaoImpressa edicao, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<byte[]>>(Documento(edicao)
            .GenerateImages(new ImageGenerationSettings { ImageFormat = ImageFormat.Png, RasterDpi = 130 })
            .ToList());

    public Task<int> ContarPaginasAsync(EdicaoImpressa edicao, CancellationToken ct) =>
        Task.FromResult(ContarPaginas(Documento(edicao).GeneratePdf()));

    /// <summary>Número de páginas de um PDF já gerado.</summary>
    public static int ContarPaginas(byte[] pdf)
    {
        using var documento = PdfDocument.Open(pdf);
        return documento.NumberOfPages;
    }

    /// <summary>
    /// Licença Community (uso individual e acadêmico) e as fontes embutidas no assembly. Roda uma
    /// vez por processo.
    /// </summary>
    private static bool Preparar()
    {
        QuestPDF.Settings.License = LicenseType.Community;

        var assembly = typeof(RenderizadorPdf).Assembly;
        foreach (var recurso in assembly.GetManifestResourceNames().Where(n => n.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)))
        {
            using var fluxo = assembly.GetManifestResourceStream(recurso)!;
            FontManager.RegisterFontFromStream(fluxo);
        }

        return true;
    }

    private static IDocument Documento(EdicaoImpressa e)
    {
        _ = Preparado.Value;

        return Document
            .Create(documento => documento.Page(pagina => Pagina(pagina, e)))
            .WithMetadata(new DocumentMetadata
            {
                Title = $"{e.NomeJornal} · edição nº {e.Numero}",
                Author = e.NomeJornal,
                Creator = "Jornal Personalizado",
                Language = "pt-BR"
            });
    }

    private static void Pagina(PageDescriptor p, EdicaoImpressa e)
    {
        p.Size(PageSizes.A4);
        p.MarginHorizontal(18, Unit.Millimetre);
        p.MarginVertical(15, Unit.Millimetre);
        p.PageColor(Colors.White);
        p.DefaultTextStyle(x => x.FontFamily(Familia).FontSize(10.5f).LineHeight(1.3f).FontColor(Colors.Black));

        var principal = e.Materias.FirstOrDefault(m => m.Tipo == TipoMateria.Principal);
        var resto = e.Materias.Where(m => !ReferenceEquals(m, principal)).ToList();

        p.Content().Column(coluna =>
        {
            coluna.Item().Element(c => Cabecalho(c, e));

            if (principal is not null)
                coluna.Item().PaddingTop(10).Element(c => Materia(c, principal, destaque: true));

            if (resto.Count > 0)
                coluna.Item().PaddingTop(10).MultiColumn(colunas =>
                {
                    colunas.Columns(2);
                    colunas.Spacing(8, Unit.Millimetre);
                    colunas.BalanceHeight();
                    colunas.Content().Column(c => Corpo(c, resto));
                });

            coluna.Item().PaddingTop(10).Element(c => Fim(c, e));
        });

        p.Footer().AlignCenter().Text(t =>
        {
            t.DefaultTextStyle(x => x.FontSize(8).FontColor(Cinza));
            t.CurrentPageNumber();
            t.Span("/");
            t.TotalPages();
        });
    }

    private static void Cabecalho(IContainer container, EdicaoImpressa e)
    {
        container.Column(c =>
        {
            c.Item().Text(e.NomeJornal).FontSize(30).Bold().LetterSpacing(-0.02f);
            c.Item().PaddingTop(2).LineHorizontal(1.5f).LineColor(Colors.Black);
            c.Item().PaddingVertical(3).Row(linha =>
            {
                linha.RelativeItem().Text(Capitalizar(e.DataPorExtenso)).FontSize(9);
                linha.RelativeItem().AlignCenter().Text($"Edição nº {e.Numero}").FontSize(9).SemiBold();
                linha.RelativeItem().AlignRight().Text($"Edição fechada às {e.FechadaEm:HH:mm}").FontSize(9);
            });
            c.Item().LineHorizontal(0.5f).LineColor(Colors.Black);

            if (e.ModoExtrativo)
                c.Item().PaddingTop(3).Text("Modo extrativo: manchetes e resumos dos próprios veículos, sem redação automática.")
                    .FontSize(8).Italic().FontColor(Cinza);
        });
    }

    private static void Corpo(ColumnDescriptor c, IReadOnlyList<MateriaImpressa> materias)
    {
        c.Spacing(6);
        string? secao = null;

        foreach (var m in materias)
        {
            var abreSecao = m.Secao != secao;
            secao = m.Secao;
            var nome = m.Tipo == TipoMateria.Sugestao ? "Talvez você goste" : m.Secao;

            c.Item().ShowEntire().Column(bloco =>
            {
                if (abreSecao)
                {
                    bloco.Item().PaddingTop(4).Text(nome.ToUpper(PtBr)).FontSize(8.5f).Bold().LetterSpacing(0.08f);
                    bloco.Item().PaddingTop(1).PaddingBottom(4).LineHorizontal(1).LineColor(Colors.Black);
                }
                else
                {
                    bloco.Item().PaddingBottom(5).LineHorizontal(0.5f).LineColor(Filete);
                }

                bloco.Item().Element(x => Materia(x, m, destaque: false));
            });
        }
    }

    private static void Materia(IContainer container, MateriaImpressa m, bool destaque)
    {
        container.Column(c =>
        {
            c.Spacing(2);

            var titulo = c.Item().Text(m.Titulo).FontSize(destaque ? 24 : 14).LineHeight(1.1f);
            if (destaque) titulo.Bold(); else titulo.SemiBold();

            if (!string.IsNullOrWhiteSpace(m.LinhaFina))
                c.Item().Text(m.LinhaFina).Italic().FontSize(destaque ? 12 : 10.5f);

            if (!string.IsNullOrWhiteSpace(m.Texto))
                c.Item().PaddingTop(1).Text(m.Texto).AlignLeft();

            foreach (var r in m.Relacionados)
                c.Item().Text(t =>
                {
                    t.DefaultTextStyle(x => x.FontSize(9));
                    t.Span("Antes: ").SemiBold();
                    t.Span($"“{r.Frase}” ({r.Veiculo}, {r.Data.ToString("dd/MM", PtBr)})");
                    if (!string.IsNullOrWhiteSpace(r.Status)) t.Span($" · {r.Status}").Italic();
                });

            if (m.Fontes.Count > 0)
                c.Item().PaddingTop(1)
                    .Text("Fontes: " + string.Join(" · ", m.Fontes.Select(f => $"{f.Veiculo}, {f.Data.ToString("dd/MM", PtBr)}")))
                    .FontSize(8).FontColor(Cinza);
        });
    }

    private static void Fim(IContainer container, EdicaoImpressa e)
    {
        container.ShowEntire().Column(c =>
        {
            c.Item().LineHorizontal(0.75f).LineColor(Colors.Black);
            c.Item().PaddingTop(1.5f).LineHorizontal(0.75f).LineColor(Colors.Black);
            c.Item().PaddingTop(5).AlignCenter().Text(t =>
            {
                t.Span($"Fim da edição nº {e.Numero}. ").SemiBold();
                t.Span("Você chegou ao fim. Bom dia.").Italic();
            });

            if (!string.IsNullOrWhiteSpace(e.EnderecoAvaliacao))
                c.Item().PaddingTop(1).AlignCenter().Text($"Avalie esta edição: {e.EnderecoAvaliacao}")
                    .FontSize(8).FontColor(Cinza);
        });
    }

    private static string Capitalizar(string texto) =>
        texto.Length == 0 ? texto : char.ToUpper(texto[0], PtBr) + texto[1..];
}
