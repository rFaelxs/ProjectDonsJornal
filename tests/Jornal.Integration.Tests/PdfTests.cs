using FluentAssertions;
using Jornal.Core.Comum;
using Jornal.Core.Geracao;
using Jornal.Infrastructure.Pdf;
using Microsoft.Extensions.Options;
using UglyToad.PdfPig;

namespace Jornal.Integration.Tests;

/// <summary>PDF A4 da spec 07: limite de páginas, sem links e marca de fim. Não usa banco.</summary>
public class PdfTests
{
    private static readonly RenderizadorPdf Renderizador = new();

    private const string TextoLongo =
        "Texto de teste com tamanho de matéria normal, perto do máximo permitido pela spec 06, para que " +
        "várias matérias juntas passem com folga de duas páginas A4 e obriguem o diagramador a cortar as " +
        "de menor pontuação, sempre preservando a principal e uma matéria por seção quando possível, como " +
        "pede a regra de montagem da edição.";

    private static MateriaImpressa Materia(TipoMateria tipo, string secao, double score, string titulo) =>
        new(Guid.NewGuid(), tipo, secao, titulo, "Linha fina de teste, com uma frase só.", TextoLongo, score,
            [new FonteImpressa("Veículo Exemplo", new DateTime(2026, 11, 5, 10, 0, 0))],
            [new RelacionadoImpresso("Contexto anterior do assunto.", "Outro Veículo", new DateTime(2026, 10, 30, 9, 0, 0), "inscrições abertas")]);

    private static EdicaoImpressa Edicao(params MateriaImpressa[] materias) =>
        new("O Seu Jornal", 7, new DateOnly(2026, 11, 6), new DateTime(2026, 11, 6, 6, 35, 0), materias,
            "http://localhost:5204/edicoes/7", ModoExtrativo: false);

    [Fact]
    public async Task CA_07_2_pdf_nao_tem_anotacao_de_link_e_CA_06_5_termina_com_a_marca_de_fim()
    {
        var edicao = Edicao(Materia(TipoMateria.Principal, "Destaque", 4, "Única matéria que sobreviveu"));

        var pdf = await Renderizador.RenderPdfAsync(edicao, default);

        using var documento = PdfDocument.Open(pdf);
        documento.GetPages().SelectMany(p => p.GetAnnotations()).Should().BeEmpty();

        var texto = string.Join(" ", documento.GetPages().Select(p => p.Text));
        texto.Should().Contain("Fim da edição nº 7").And.Contain("Fontes: Veículo Exemplo, 05/11");
        texto.Should().Contain("Antes:").And.Contain("inscrições abertas");
    }

    [Fact]
    public async Task CA_07_1_pauta_longa_cabe_em_2_paginas_e_a_principal_sobrevive()
    {
        var principal = Materia(TipoMateria.Principal, "Destaque", 0.1, "A principal tem o menor score de propósito");
        var outras = Enumerable.Range(1, 14)
            .Select(i => Materia(TipoMateria.Normal, $"Seção {i % 4}", i, $"Matéria número {i} da pauta longa"))
            .ToArray();
        var edicao = Edicao([principal, .. outras]);

        var opcoes = Options.Create(new JornalOptions());
        var resultado = await new Diagramador(Renderizador, opcoes).DiagramarAsync(edicao, default);

        resultado.Paginas.Should().BeLessThanOrEqualTo(2);
        resultado.Cortadas.Should().NotBeEmpty().And.NotContain(principal.Id);
        resultado.Edicao.Materias.Should().Contain(m => m.Id == principal.Id);
        RenderizadorPdf.ContarPaginas(resultado.Pdf).Should().Be(resultado.Paginas);

        foreach (var secao in outras.Select(o => o.Secao).Distinct())
            resultado.Edicao.Materias.Should().Contain(m => m.Secao == secao, "cada seção mantém pelo menos 1 matéria");
    }

    [Fact]
    public void Corte_escolhe_o_menor_score_que_nao_seja_principal_nem_unica_da_secao()
    {
        var principal = Materia(TipoMateria.Principal, "Destaque", 0.1, "Principal");
        var unica = Materia(TipoMateria.Normal, "Esportes", 0.2, "Única de Esportes");
        var fraca = Materia(TipoMateria.Normal, "Economia", 0.3, "Economia fraca");
        var forte = Materia(TipoMateria.Normal, "Economia", 0.9, "Economia forte");

        Diagramador.EscolherCorte(Edicao(principal, unica, fraca, forte))!.Id.Should().Be(fraca.Id);
        Diagramador.EscolherCorte(Edicao(principal, unica))!.Id.Should().Be(unica.Id, "o limite de páginas vence a regra da seção");
        Diagramador.EscolherCorte(Edicao(principal)).Should().BeNull();
    }

    [Fact]
    public async Task Previa_em_png_da_primeira_pagina()
    {
        var png = await Renderizador.RenderPreviaAsync(Edicao(Materia(TipoMateria.Principal, "Destaque", 1, "Prévia")), default);

        png.Take(4).Should().Equal(0x89, 0x50, 0x4E, 0x47);
    }
}
