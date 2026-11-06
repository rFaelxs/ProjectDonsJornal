using FluentAssertions;
using Jornal.Core.Comum;
using Jornal.Core.Recuperacao;
using static Jornal.Core.Tests.PerfilTests;

namespace Jornal.Core.Tests;

/// <summary>
/// Critérios de aceite da spec 05 que não dependem de banco. A similaridade com o tema vem
/// pronta (é o que a busca vetorial devolve); os embeddings só decidem o agrupamento: cada
/// fato é um eixo, então trechos do mesmo fato têm cosseno 1 e de fatos diferentes, 0.
/// </summary>
public class MontadorDePautaTests
{
    private static readonly ParametrosDaPauta Parametros =
        new(LimiarSimilaridade: 0.55, LimiarMesmoFato: 0.82, MaxMaterias: 8, MaxSugestoes: 2);

    private static readonly DateTimeOffset Agora = new(2026, 11, 6, 9, 30, 0, TimeSpan.Zero);

    private static readonly Guid CatTec = Guid.NewGuid(), CatEco = Guid.NewGuid(),
        CatCar = Guid.NewGuid(), CatEsp = Guid.NewGuid();

    private static TemaDaPauta Categoria(Guid id, string nome, int prioridade = 3) =>
        new(OrigemTema.Categoria, nome, null, id, nome, prioridade, Profundidade.Normal);

    private static TemaDaPauta Especifico(string texto, Guid? categoria = null) =>
        new(OrigemTema.Especifico, texto, Guid.NewGuid(), categoria, null, 5, Profundidade.Normal);

    private static TemaDaPauta Auxiliar(string texto) =>
        new(OrigemTema.Auxiliar, texto, Guid.NewGuid(), Guid.NewGuid(), "Outra", 1, Profundidade.Normal);

    private static int _fonte;

    private static CandidatoTrecho Trecho(int fato, double sim, string? fonte = null, Guid? categoria = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), $"fato {fato}", fonte ?? $"Fonte {++_fonte}",
            $"https://exemplo.test/{Guid.NewGuid()}", Agora.AddHours(-2), categoria ?? CatTec,
            Eixo(fato, 32), sim);

    private static PautaDaEdicao Montar(params BuscaPorTema[] buscas) =>
        MontadorDePauta.Montar(Guid.NewGuid(), 1, Agora, buscas, Parametros);

    [Fact]
    public void CA_05_1_tema_com_melhor_trecho_em_050_fica_omitido_e_sem_secao()
    {
        var tec = Categoria(CatTec, "Tecnologia e IA");

        var pauta = Montar(new BuscaPorTema(tec, [Trecho(1, 0.50), Trecho(2, 0.41)]));

        pauta.Assuntos.Should().BeEmpty();
        pauta.Omitidos.Should().ContainSingle().Which.Should().Match<TemaSemMateria>(o =>
            o.Motivo == MotivosOmissao.AbaixoDoLimiar && Math.Abs(o.MelhorSimilaridade - 0.50) < 1e-9 && o.CategoriaId == CatTec);
    }

    [Fact]
    public void Categoria_usa_limiar_proprio_e_especifico_usa_o_principal()
    {
        var parametros = Parametros with { LimiarSimilaridade = 0.50, LimiarSimilaridadeCategoria = 0.45 };
        var especifico = Especifico("novidades do .NET");

        var pauta = MontadorDePauta.Montar(Guid.NewGuid(), 1, Agora,
        [
            new BuscaPorTema(Categoria(CatEsp, "Esportes"), [Trecho(1, 0.47, categoria: CatEsp)]),
            new BuscaPorTema(especifico, [Trecho(2, 0.47)])
        ], parametros);

        pauta.Assuntos.Should().ContainSingle().Which.CategoriaId.Should().Be(CatEsp);
        pauta.Omitidos.Should().ContainSingle().Which.TemaPerfilId.Should().Be(especifico.TemaPerfilId);
    }

    [Fact]
    public void Tema_sem_nenhum_trecho_na_janela_tem_motivo_proprio()
    {
        var pauta = Montar(new BuscaPorTema(Especifico("concurso do BC"), []));
        pauta.Omitidos.Single().Motivo.Should().Be(MotivosOmissao.SemTrechosNaJanela);
    }

    [Fact]
    public void CA_05_2_tres_fontes_do_mesmo_fato_viram_1_assunto_com_3_fontes()
    {
        var tec = Categoria(CatTec, "Tecnologia e IA");

        var pauta = Montar(new BuscaPorTema(tec,
        [
            Trecho(1, 0.70, "G1"), Trecho(1, 0.66, "Folha"), Trecho(1, 0.61, "Estadão")
        ]));

        var assunto = pauta.Assuntos.Should().ContainSingle().Subject;
        assunto.NumeroDeFontes.Should().Be(3);
        assunto.Relevancia.Should().BeApproximately(0.70 * 1.30, 1e-9);
    }

    [Fact]
    public void Mesmo_fato_fica_com_1_trecho_por_fonte_e_no_maximo_4_fontes()
    {
        var tec = Categoria(CatTec, "Tecnologia e IA");

        var pauta = Montar(new BuscaPorTema(tec,
        [
            Trecho(1, 0.80, "G1"), Trecho(1, 0.79, "G1"), Trecho(1, 0.78, "A"), Trecho(1, 0.77, "B"),
            Trecho(1, 0.76, "C"), Trecho(1, 0.75, "D")
        ]));

        var assunto = pauta.Assuntos.Single();
        assunto.Base.Should().HaveCount(4);
        assunto.Base.Select(b => b.Fonte).Should().OnlyHaveUniqueItems().And.Contain("G1");
        assunto.Base.Single(b => b.Fonte == "G1").Similaridade.Should().Be(0.80);
    }

    [Fact]
    public void O_mesmo_fato_nao_aparece_em_duas_secoes()
    {
        var tec = Categoria(CatTec, "Tecnologia e IA");
        var eco = Categoria(CatEco, "Economia e finanças");

        var pauta = Montar(
            new BuscaPorTema(tec, [Trecho(7, 0.70, "G1")]),
            new BuscaPorTema(eco, [Trecho(7, 0.60, "Valor", CatEco)]));

        pauta.Assuntos.Should().ContainSingle().Which.NumeroDeFontes.Should().Be(2);
        pauta.Omitidos.Should().ContainSingle().Which.Motivo.Should().Be(MotivosOmissao.AgrupadoEmOutroTema);
    }

    [Fact]
    public void CA_05_5_principal_e_de_tema_especifico_mesmo_com_categoria_mais_similar()
    {
        var tec = Categoria(CatTec, "Tecnologia e IA");
        var bc = Especifico("concurso do Banco Central");
        var dotnet = Especifico("novidades do .NET");

        var pauta = Montar(
            new BuscaPorTema(tec, [Trecho(1, 0.95)]),
            new BuscaPorTema(bc, [Trecho(2, 0.60)]),
            new BuscaPorTema(dotnet, [Trecho(3, 0.58)]));

        var principal = pauta.Assuntos[0];
        principal.Tipo.Should().Be(TipoMateria.Principal);
        principal.TemaPerfilId.Should().Be(bc.TemaPerfilId);
        principal.Secao.Should().Be(MontadorDePauta.SecaoDestaque);
        pauta.Assuntos.Should().ContainSingle(a => a.TemaPerfilId == dotnet.TemaPerfilId || a.Par != null);
    }

    [Fact]
    public void Sem_tema_especifico_com_material_a_principal_e_o_maior_score_geral()
    {
        var pauta = Montar(
            new BuscaPorTema(Categoria(CatTec, "Tecnologia e IA"), [Trecho(1, 0.70)]),
            new BuscaPorTema(Categoria(CatEco, "Economia e finanças"), [Trecho(2, 0.90, categoria: CatEco)]),
            new BuscaPorTema(Especifico("concurso do BC"), [Trecho(3, 0.30)]));

        pauta.Assuntos[0].CategoriaId.Should().Be(CatEco);
        pauta.Assuntos[0].Tipo.Should().Be(TipoMateria.Principal);
    }

    [Fact]
    public void Manchete_dupla_quando_o_segundo_especifico_chega_a_85_por_cento()
    {
        var a = Especifico("A");
        var b = Especifico("B");

        var pauta = Montar(
            new BuscaPorTema(a, [Trecho(1, 0.70)]),
            new BuscaPorTema(b, [Trecho(2, 0.62)]));

        var principal = pauta.Assuntos.Should().ContainSingle().Subject;
        principal.Formato.Should().Be(FormatoMateria.Duplo);
        principal.Par!.TemaPerfilId.Should().Be(b.TemaPerfilId);
    }

    [Fact]
    public void Sem_manchete_dupla_abaixo_de_85_por_cento()
    {
        var pauta = Montar(
            new BuscaPorTema(Especifico("A"), [Trecho(1, 0.80)]),
            new BuscaPorTema(Especifico("B"), [Trecho(2, 0.60)]));

        pauta.Assuntos.Should().HaveCount(2);
        pauta.Assuntos[0].Formato.Should().Be(FormatoMateria.Simples);
    }

    [Fact]
    public void No_maximo_1_assunto_por_tema_especifico()
    {
        var a = Especifico("A");

        var pauta = Montar(new BuscaPorTema(a, [Trecho(1, 0.80), Trecho(2, 0.79), Trecho(3, 0.78)]));

        pauta.Assuntos.Should().ContainSingle();
        pauta.Omitidos.Should().BeEmpty();
    }

    [Fact]
    public void Secoes_tem_de_1_a_2_assuntos_e_seguem_a_prioridade_da_categoria()
    {
        var tec = Categoria(CatTec, "Tecnologia e IA", prioridade: 3);
        var esp = Categoria(CatEsp, "Esportes", prioridade: 5);

        var pauta = Montar(
            new BuscaPorTema(Especifico("A"), [Trecho(9, 0.90)]),
            new BuscaPorTema(tec, [Trecho(1, 0.80), Trecho(2, 0.79), Trecho(3, 0.78)]),
            new BuscaPorTema(esp, [Trecho(4, 0.60, categoria: CatEsp)]));

        var secoes = pauta.Assuntos.Skip(1).Select(a => a.Secao).ToList();
        secoes.Should().Equal("Esportes", "Tecnologia e IA", "Tecnologia e IA");
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 1)]
    [InlineData(3, 2)]
    [InlineData(4, 3)]
    [InlineData(5, 3)]
    public void Prioridade_da_categoria_governa_o_espaco_da_secao_nao_so_a_ordem(int prioridade, int esperado)
    {
        var cat = Categoria(CatEsp, "Esportes", prioridade);

        var pauta = Montar(new BuscaPorTema(cat,
            [Trecho(1, 0.80, categoria: CatEsp), Trecho(2, 0.79, categoria: CatEsp),
             Trecho(3, 0.78, categoria: CatEsp), Trecho(4, 0.77, categoria: CatEsp)]));

        pauta.Assuntos.Count(a => a.CategoriaId == CatEsp).Should().Be(esperado);
        MontadorDePauta.LimiteDaSecao(prioridade, Parametros.MaxAssuntosPorCategoria).Should().Be(esperado);
    }

    [Fact]
    public void CA_05_6_pauta_nunca_passa_de_8_materias_mais_2_sugestoes()
    {
        var fato = 0;
        var buscas = new List<BuscaPorTema>();

        for (var i = 0; i < 6; i++)
            buscas.Add(new BuscaPorTema(Especifico($"E{i}"), [Trecho(fato++, 0.60 + i * 0.001)]));

        foreach (var (id, nome) in new[] { (CatTec, "T"), (CatEco, "E"), (CatCar, "C"), (CatEsp, "S") })
            buscas.Add(new BuscaPorTema(Categoria(id, nome),
                Enumerable.Range(0, 3).Select(_ => Trecho(fato++, 0.70, categoria: id)).ToList()));

        for (var i = 0; i < 3; i++)
            buscas.Add(new BuscaPorTema(Auxiliar($"X{i}"), [Trecho(fato++, 0.90)]));

        var pauta = MontadorDePauta.Montar(Guid.NewGuid(), 1, Agora, buscas, Parametros);

        var materias = pauta.Assuntos.Sum(a => a.Par is null ? 1 : 2);
        materias.Should().BeLessThanOrEqualTo(8);
        pauta.Sugestoes.Should().HaveCount(2).And.OnlyContain(s => s.Tipo == TipoMateria.Sugestao);

        pauta.Assuntos.Select(a => a.Secao).Should().Contain(["T", "E", "C", "S"]);
        pauta.Omitidos.Should().Contain(o => o.Motivo == MotivosOmissao.ForaDoLimite);
    }

    [Fact]
    public void Auxiliar_nunca_ocupa_secao_nem_manchete()
    {
        var pauta = Montar(
            new BuscaPorTema(Categoria(CatTec, "Tecnologia e IA"), [Trecho(1, 0.60)]),
            new BuscaPorTema(Auxiliar("Ciência"), [Trecho(2, 0.95)]));

        pauta.Assuntos.Should().ContainSingle().Which.CategoriaId.Should().Be(CatTec);
        pauta.Sugestoes.Should().ContainSingle().Which.Secao.Should().Be(MontadorDePauta.SecaoSugestoes);
    }

    [Fact]
    public void Referencias_sao_numeradas_em_ordem_e_estaveis()
    {
        var pauta = Montar(
            new BuscaPorTema(Especifico("A"), [Trecho(1, 0.80, "G1"), Trecho(1, 0.75, "Folha")]),
            new BuscaPorTema(Categoria(CatTec, "Tecnologia e IA"), [Trecho(2, 0.70)]));

        var numerada = Relacionados.NumerarReferencias(pauta);

        numerada.Assuntos.SelectMany(a => a.Base).Select(t => t.RefPrompt)
            .Should().Equal("t_1", "t_2", "t_3");
    }
}

/// <summary>Passo 4 da spec 05 (RF21, RN04), parte pura.</summary>
public class RelacionadosTests
{
    private static readonly TimeZoneInfo Fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    private static readonly DateTimeOffset Agora = new(2026, 11, 6, 9, 30, 0, TimeSpan.FromHours(-3));

    private static CandidatoTrecho Candidato(double simComCentroide, int diasAtras, Guid? item = null, Guid? duplicataDe = null) =>
        new(Guid.NewGuid(), item ?? Guid.NewGuid(), "texto", "Fonte", "https://exemplo.test",
            Agora.AddDays(-diasAtras), Guid.NewGuid(), Mistura(0, 1, simComCentroide), simComCentroide, duplicataDe);

    [Fact]
    public void CA_05_4_relacionado_nunca_e_item_do_assunto_nem_duplicata_dele()
    {
        var itemDoAssunto = Guid.NewGuid();
        var candidatos = new[]
        {
            Candidato(0.70, 3, item: itemDoAssunto),
            Candidato(0.70, 4, duplicataDe: itemDoAssunto),
            Candidato(0.65, 5)
        };

        var escolhidos = Relacionados.Selecionar(Eixo(0), candidatos, new HashSet<Guid> { itemDoAssunto },
            limiar: 0.60, limiarMesmoFato: 0.82, maximo: 2, Fuso);

        escolhidos.Should().ContainSingle().Which.ItemId.Should().Be(candidatos[2].ItemId);
    }

    [Fact]
    public void Similar_demais_e_a_mesma_noticia_e_fica_de_fora()
    {
        var escolhidos = Relacionados.Selecionar(Eixo(0),
            [Candidato(0.90, 3), Candidato(0.55, 4), Candidato(0.70, 5)],
            new HashSet<Guid>(), limiar: 0.60, limiarMesmoFato: 0.82, maximo: 2, Fuso);

        escolhidos.Should().ContainSingle().Which.Similaridade.Should().BeApproximately(0.70, 1e-6);
    }

    [Fact]
    public void No_maximo_1_por_dia_e_2_no_total()
    {
        var escolhidos = Relacionados.Selecionar(Eixo(0),
            [Candidato(0.75, 3), Candidato(0.74, 3), Candidato(0.70, 6), Candidato(0.65, 9)],
            new HashSet<Guid>(), limiar: 0.60, limiarMesmoFato: 0.82, maximo: 2, Fuso);

        escolhidos.Should().HaveCount(2);
        escolhidos.Select(e => e.PublicadoEm.Date).Should().OnlyHaveUniqueItems();
        escolhidos[0].Similaridade.Should().BeApproximately(0.75, 1e-6);
    }
}
