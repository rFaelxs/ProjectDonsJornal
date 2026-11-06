using FluentAssertions;
using Jornal.Core.Comum;
using Jornal.Core.Perfis;

namespace Jornal.Core.Tests;

/// <summary>Regras puras da spec 03: RN07, extração de temas e sugestões auxiliares.</summary>
public class PerfilTests
{
    private static readonly Dictionary<string, string> Categorias = new()
    {
        ["carreira-emprego"] = "Carreira e emprego",
        ["tecnologia-ia"] = "Tecnologia e IA",
        ["economia-financas"] = "Economia e finanças",
        ["esportes"] = "Esportes"
    };

    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(0)]
    public void CA_03_1_contagem_diferente_de_4_viola_RN07(int quantidade)
    {
        var ids = Enumerable.Range(0, quantidade).Select(_ => Guid.NewGuid()).ToList();

        var acao = () => RegrasPerfil.ValidarCategorias(ids);

        acao.Should().Throw<RegraNegocioException>().Which.Regra.Should().Be("RN07");
    }

    [Fact]
    public void CA_03_1_categoria_repetida_nao_conta_como_duas()
    {
        var a = Guid.NewGuid();
        var ids = new[] { a, a, Guid.NewGuid(), Guid.NewGuid() };

        var acao = () => RegrasPerfil.ValidarCategorias(ids);

        acao.Should().Throw<RegraNegocioException>().Which.Regra.Should().Be("RN07");
    }

    [Fact]
    public void Quatro_categorias_distintas_passam()
    {
        var ids = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).ToList();
        var acao = () => RegrasPerfil.ValidarCategorias(ids);
        acao.Should().NotThrow();
    }

    [Fact]
    public void Prioridades_iniciais_seguem_a_tabela_RF04()
    {
        RegrasPerfil.PrioridadeInicial(TipoTema.Especifico).Should().Be(5);
        RegrasPerfil.PrioridadeInicial(TipoTema.Geral).Should().Be(3);
        RegrasPerfil.PrioridadeInicial(TipoTema.Auxiliar).Should().Be(1);
    }

    [Fact]
    public void Texto_do_embedding_e_o_proprio_tema_sem_a_categoria()
    {
        RegrasPerfil.TextoParaEmbedding("  Copa do Mundo de 2026 ").Should().Be("Copa do Mundo de 2026");
    }

    private const string JsonDaSpec = """
        {
          "temas_especificos": [
            { "texto": "concurso do Banco Central", "categoria_slug": "carreira-emprego" },
            { "texto": "novidades do .NET", "categoria_slug": "tecnologia-ia" }
          ],
          "temas_gerais": [
            { "texto": "reforma tributária", "categoria_slug": "economia-financas" }
          ]
        }
        """;

    [Fact]
    public void CA_03_2_json_de_exemplo_vira_2_especificos_e_1_geral()
    {
        var temas = InterpretadorTemasExtraidos.TentarLer(JsonDaSpec, Categorias)!;

        temas.Should().HaveCount(3);
        temas.Count(t => t.Tipo == TipoTemaExtraido.Especifico).Should().Be(2);
        temas.Should().ContainSingle(t => t.Tipo == TipoTemaExtraido.Geral)
            .Which.CategoriaSlug.Should().Be("economia-financas");
    }

    [Fact]
    public void Json_embrulhado_em_bloco_de_codigo_e_lido()
    {
        var temas = InterpretadorTemasExtraidos.TentarLer($"Claro!\n```json\n{JsonDaSpec}\n```", Categorias);
        temas.Should().HaveCount(3);
    }

    [Theory]
    [InlineData("")]
    [InlineData("não sei")]
    [InlineData("{ isto não é json }")]
    [InlineData("{ \"outra_coisa\": 1 }")]
    public void Resposta_invalida_devolve_null_para_quem_chama_tentar_de_novo(string resposta)
    {
        InterpretadorTemasExtraidos.TentarLer(resposta, Categorias).Should().BeNull();
    }

    [Fact]
    public void Slug_fora_das_4_escolhidas_vira_null_e_o_tema_continua()
    {
        const string json = """{ "temas_especificos": [ { "texto": "Fórmula 1", "categoria_slug": "automobilismo" } ] }""";

        var tema = InterpretadorTemasExtraidos.TentarLer(json, Categorias)!.Single();

        tema.Texto.Should().Be("Fórmula 1");
        tema.CategoriaSlug.Should().BeNull();
    }

    [Fact]
    public void Tema_geral_que_coincide_com_categoria_escolhida_e_descartado()
    {
        const string json = """
            { "temas_especificos": [],
              "temas_gerais": [ { "texto": "esportes", "categoria_slug": "esportes" },
                                { "texto": "Economia e Finanças", "categoria_slug": "economia-financas" },
                                { "texto": "mercado de trabalho", "categoria_slug": "carreira-emprego" } ] }
            """;

        var temas = InterpretadorTemasExtraidos.TentarLer(json, Categorias)!;

        temas.Select(t => t.Texto).Should().Equal("mercado de trabalho");
    }

    [Fact]
    public void Tema_repetido_nas_duas_listas_fica_uma_vez()
    {
        const string json = """
            { "temas_especificos": [ { "texto": "Copa do Mundo", "categoria_slug": "esportes" } ],
              "temas_gerais": [ { "texto": "copa do mundo", "categoria_slug": "esportes" } ] }
            """;

        InterpretadorTemasExtraidos.TentarLer(json, Categorias).Should().ContainSingle()
            .Which.Tipo.Should().Be(TipoTemaExtraido.Especifico);
    }

    [Fact]
    public void Fallback_quebra_por_frase_sem_partir_o_ponto_de_dotnet()
    {
        var temas = InterpretadorTemasExtraidos.Fallback(
            "Quero acompanhar o concurso do Banco Central, novidades do .NET e como anda a reforma tributária.");

        temas.Select(t => t.Texto).Should().Equal(
            "concurso do Banco Central", "novidades do .NET", "como anda a reforma tributária");
        temas.Should().OnlyContain(t => t.Tipo == TipoTemaExtraido.Especifico);
    }

    [Fact]
    public void Fallback_tira_o_artigo_do_comeco_de_cada_frase()
    {
        InterpretadorTemasExtraidos.Fallback("cibersegurança, o concurso do Banco Central")
            .Select(t => t.Texto).Should().Equal("cibersegurança", "concurso do Banco Central");
    }

    [Fact]
    public void Fallback_de_texto_vazio_nao_inventa_tema()
    {
        InterpretadorTemasExtraidos.Fallback("  ").Should().BeEmpty();
    }

    [Fact]
    public void CA_03_3_nunca_sugere_categoria_escolhida_nem_subtema_dela()
    {
        var escolhida = Guid.NewGuid();
        var outra = Guid.NewGuid();

        var catalogo = new List<ItemDoCatalogo>
        {
            new(RefTipoSugestao.Categoria, escolhida, "Tecnologia e IA", escolhida, Eixo(0)),
            new(RefTipoSugestao.Subtema, Guid.NewGuid(), "Cibersegurança", escolhida, Eixo(0)),
            new(RefTipoSugestao.Categoria, outra, "Ciência", outra, Mistura(0, 1, 0.8)),
        };

        var sugestoes = SeletorDeSugestoes.Selecionar(
            [new ConsultaDeSugestao("Tecnologia e IA", Eixo(0))],
            catalogo, new HashSet<Guid> { escolhida }, limiar: 0.5, maximo: 5);

        sugestoes.Should().ContainSingle().Which.RefId.Should().Be(outra);
        sugestoes[0].ParecidoCom.Should().Be("Tecnologia e IA");
    }

    [Fact]
    public void Sugestoes_respeitam_limiar_maximo_e_ordem()
    {
        var catalogo = Enumerable.Range(0, 8)
            .Select(i =>
            {
                var id = Guid.NewGuid();
                return new ItemDoCatalogo(RefTipoSugestao.Categoria, id, $"c{i}", id, Mistura(0, 1, 0.3 + i * 0.1));
            })
            .ToList();

        var sugestoes = SeletorDeSugestoes.Selecionar(
            [new ConsultaDeSugestao("a", Eixo(0)), new ConsultaDeSugestao("b", Eixo(0))],
            catalogo, new HashSet<Guid>(), limiar: 0.5, maximo: 5);

        sugestoes.Should().HaveCount(3);
        sugestoes.Should().BeInDescendingOrder(s => s.Similaridade);
        sugestoes.Should().OnlyContain(s => s.Similaridade >= 0.5);
    }

    [Fact]
    public void Prompt_e_lido_e_renderizado_com_lista()
    {
        var modelo = ModeloDePrompt.Ler("""
            ---
            id: teste
            versao: 2
            ---
            ## Sistema
            Seja breve.

            ## Usuário
            {{#categorias}}- {{slug}}: {{nome}}
            {{/categorias}}TEXTO: {{texto_livre}}
            """);

        modelo.Identificador.Should().Be("teste.v2");
        modelo.Sistema.Should().Be("Seja breve.");

        var texto = ModeloDePrompt.Renderizar(modelo.Usuario, new Dictionary<string, object?>
        {
            ["categorias"] = new List<IReadOnlyDictionary<string, object?>>
            {
                new Dictionary<string, object?> { ["slug"] = "a", ["nome"] = "A" },
                new Dictionary<string, object?> { ["slug"] = "b", ["nome"] = "B" }
            },
            ["texto_livre"] = "oi"
        });

        texto.Should().Be("- a: A\n- b: B\nTEXTO: oi");
    }

    internal static float[] Eixo(int i, int dimensoes = 8)
    {
        var v = new float[dimensoes];
        v[i] = 1;
        return v;
    }

    /// <summary>Vetor unitário com similaridade <paramref name="sim"/> com o eixo <paramref name="a"/>.</summary>
    internal static float[] Mistura(int a, int b, double sim, int dimensoes = 8)
    {
        var v = new float[dimensoes];
        v[a] = (float)sim;
        v[b] = (float)Math.Sqrt(1 - sim * sim);
        return v;
    }
}
