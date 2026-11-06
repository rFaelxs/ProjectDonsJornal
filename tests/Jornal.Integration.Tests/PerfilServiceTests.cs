using FluentAssertions;
using Jornal.Core.Catalogo;
using Jornal.Core.Comum;
using Jornal.Core.Perfis;
using Jornal.Infrastructure.Perfis;
using Jornal.Infrastructure.Persistencia;
using Jornal.Integration.Tests.Apoio;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Jornal.Integration.Tests;

/// <summary>Critérios de aceite da spec 03 contra o banco real.</summary>
[Collection(BancoCollection.Nome)]
public class PerfilServiceTests(BancoFixture banco)
{
    private static readonly IOptions<JornalOptions> Opcoes = Options.Create(new JornalOptions());

    /// <summary>Cada catálogo semeado usa 5 eixos próprios, para não competir com os de outros testes.</summary>
    private static int _proximoEixo = 100;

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

    private PerfilService CriarServico(JornalDbContext db, IChatClient? chat = null) =>
        new(db,
            new ExtratorDeTemas(chat ?? new ChatFake(JsonDaSpec), Opcoes, NullLogger<ExtratorDeTemas>.Instance),
            new GeradorEmbeddingFake(),
            Opcoes,
            TimeProvider.System,
            NullLogger<PerfilService>.Instance);

    /// <summary>
    /// Cinco categorias com 2 feeds ativos cada. Slugs da spec, com sufixo para não colidir com
    /// outros testes. A categoria "ciencia" fica parecida com "tecnologia" para gerar sugestão.
    /// </summary>
    private async Task<Dictionary<string, Categoria>> SemearCatalogoAsync(string sufixo)
    {
        await using var db = banco.CriarContexto();
        var b = Interlocked.Add(ref _proximoEixo, 5) - 5;

        var vetores = new Dictionary<string, float[]>
        {
            ["carreira-emprego"] = Eixo(b),
            ["tecnologia-ia"] = Eixo(b + 1),
            ["economia-financas"] = Eixo(b + 2),
            ["esportes"] = Eixo(b + 3),
            ["ciencia"] = Mistura(b + 1, b + 4, 0.8)
        };

        var categorias = new Dictionary<string, Categoria>();
        foreach (var (slug, vetor) in vetores)
        {
            var categoria = new Categoria
            {
                Slug = $"{slug}-{sufixo}",
                Nome = slug switch
                {
                    "carreira-emprego" => "Carreira e emprego",
                    "tecnologia-ia" => "Tecnologia e IA",
                    "economia-financas" => "Economia e finanças",
                    "esportes" => "Esportes",
                    _ => "Ciência"
                },
                Descricao = $"Categoria {slug} dos testes de perfil.",
                Embedding = vetor
            };
            categoria.Subtemas.Add(new Subtema
            {
                Slug = $"sub-{slug}-{sufixo}",
                Nome = $"Subtema de {slug}",
                Descricao = "Subtema de teste.",
                Embedding = vetor
            });
            for (var i = 0; i < 2; i++)
                categoria.Feeds.Add(new Feed { NomeVeiculo = $"V{i}", Url = $"https://exemplo.test/{slug}-{sufixo}-{i}.xml", Ativo = true });

            db.Categorias.Add(categoria);
            categorias[slug] = categoria;
        }

        await db.SaveChangesAsync();
        return categorias;
    }

    private static PerfilRascunho Rascunho(string apelido, IEnumerable<Categoria> categorias, params TemaConfirmado[] temas) =>
        new(apelido, DateTimeOffset.UtcNow,
            categorias.Select(c => new EscolhaDeCategoria(c.Id, [])).ToList(),
            "texto livre", temas, [], new TimeOnly(6, 30));

    private static IEnumerable<Categoria> AsQuatro(Dictionary<string, Categoria> c) =>
        new[] { c["carreira-emprego"], c["tecnologia-ia"], c["economia-financas"], c["esportes"] };

    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    public async Task CA_03_1_servico_recusa_perfil_sem_exatamente_4_categorias(int quantidade)
    {
        var categorias = await SemearCatalogoAsync($"rn07-{quantidade}");
        await using var db = banco.CriarContexto();

        var acao = () => CriarServico(db).SalvarAsync(
            Rascunho($"rn07-{quantidade}", categorias.Values.Take(quantidade)), default);

        (await acao.Should().ThrowAsync<RegraNegocioException>()).Which.Regra.Should().Be("RN07");
        (await db.Usuarios.AnyAsync(u => u.Apelido == $"rn07-{quantidade}")).Should().BeFalse();
    }

    [Fact]
    public async Task CA_03_2_extracao_mostra_2_especificos_e_1_geral_e_a_edicao_do_usuario_e_o_que_fica()
    {
        var categorias = await SemearCatalogoAsync("ca032");
        await using var db = banco.CriarContexto();

        var chat = new ChatFake(JsonDaSpec.Replace("carreira-emprego", "carreira-emprego-ca032")
            .Replace("tecnologia-ia", "tecnologia-ia-ca032").Replace("economia-financas", "economia-financas-ca032"));
        var servico = CriarServico(db, chat);

        var extracao = await servico.ExtrairTemasAsync(
            "concurso do BC, .NET e reforma tributária", AsQuatro(categorias).Select(c => c.Id).ToList(), default);

        extracao.UsouFallback.Should().BeFalse();
        extracao.Temas.Count(t => t.Tipo == TipoTemaExtraido.Especifico).Should().Be(2);
        extracao.Temas.Count(t => t.Tipo == TipoTemaExtraido.Geral).Should().Be(1);

        var editados = new[]
        {
            new TemaConfirmado("concurso do Bacen 2026", TipoTemaExtraido.Especifico, categorias["carreira-emprego"].Id),
            new TemaConfirmado("reforma tributária", TipoTemaExtraido.Geral, categorias["economia-financas"].Id),
            new TemaConfirmado("Copa do Mundo", TipoTemaExtraido.Especifico, categorias["esportes"].Id)
        };

        await servico.SalvarAsync(Rascunho("ca032", AsQuatro(categorias), editados), default);

        db.ChangeTracker.Clear();
        var salvos = await db.TemasPerfil.Where(t => t.Perfil!.Usuario!.Apelido == "ca032").ToListAsync();
        salvos.Select(t => (t.Texto, t.Tipo, t.Prioridade)).Should().BeEquivalentTo(new[]
        {
            ("concurso do Bacen 2026", TipoTema.Especifico, 5),
            ("reforma tributária", TipoTema.Geral, 3),
            ("Copa do Mundo", TipoTema.Especifico, 5)
        });
    }

    [Fact]
    public async Task Extracao_tenta_de_novo_e_cai_no_fallback_quando_o_llm_falha_duas_vezes()
    {
        var categorias = await SemearCatalogoAsync("fallback");
        await using var db = banco.CriarContexto();
        var chat = new ChatFake("isto não é json", new HttpRequestException("Ollama fora"));

        var extracao = await CriarServico(db, chat).ExtrairTemasAsync(
            "concurso do Banco Central. Novidades do .NET", AsQuatro(categorias).Select(c => c.Id).ToList(), default);

        chat.Chamadas.Should().Be(2);
        extracao.UsouFallback.Should().BeTrue();
        extracao.Temas.Select(t => t.Texto).Should().Equal("concurso do Banco Central", "Novidades do .NET");
    }

    [Fact]
    public async Task CA_03_3_sugestoes_nunca_incluem_escolhidas_e_cada_resposta_fica_registrada_com_data()
    {
        var categorias = await SemearCatalogoAsync("ca033");
        await using var db = banco.CriarContexto();
        var servico = CriarServico(db);
        var escolhidas = AsQuatro(categorias).ToList();

        var sugestoes = await servico.SugerirAuxiliaresAsync(
            escolhidas.Select(c => new EscolhaDeCategoria(c.Id, [])).ToList(), [], default);

        var idsEscolhidos = escolhidas.Select(c => c.Id).ToHashSet();
        sugestoes.Should().NotBeEmpty();
        sugestoes.Should().OnlyContain(s => !idsEscolhidos.Contains(s.CategoriaId));
        sugestoes.Should().Contain(s => s.RefId == categorias["ciencia"].Id && s.ParecidoCom == "Tecnologia e IA");

        var agora = DateTimeOffset.UtcNow;
        var respostas = sugestoes
            .Select((s, i) => new RespostaDeSugestao(s, i == 0 ? RespostaSugestao.Aceito : RespostaSugestao.Recusado, agora, agora))
            .ToList();

        await servico.SalvarAsync(Rascunho("ca033", escolhidas) with { Sugestoes = respostas }, default);

        db.ChangeTracker.Clear();
        var registradas = await db.SugestoesAuxiliares.Where(s => s.Perfil!.Usuario!.Apelido == "ca033").ToListAsync();
        registradas.Should().HaveCount(sugestoes.Count);
        registradas.Should().OnlyContain(s => s.RespondidoEm != null && s.Resposta != RespostaSugestao.Pendente);

        var auxiliares = await db.TemasPerfil
            .Where(t => t.Perfil!.Usuario!.Apelido == "ca033" && t.Tipo == TipoTema.Auxiliar).ToListAsync();
        auxiliares.Should().ContainSingle().Which.Prioridade.Should().Be(1);
    }

    [Fact]
    public async Task CA_03_4_todos_os_temas_ativos_tem_embedding_depois_de_salvar()
    {
        var categorias = await SemearCatalogoAsync("ca034");
        await using var db = banco.CriarContexto();

        await CriarServico(db).SalvarAsync(Rascunho("ca034", AsQuatro(categorias),
            new TemaConfirmado("concurso do Banco Central", TipoTemaExtraido.Especifico, null),
            new TemaConfirmado("mercado de trabalho remoto", TipoTemaExtraido.Geral, null)), default);

        db.ChangeTracker.Clear();
        var temas = await db.TemasPerfil.Where(t => t.Perfil!.Usuario!.Apelido == "ca034" && t.Ativo).ToListAsync();

        temas.Should().HaveCount(2).And.OnlyContain(t => t.Embedding != null && t.Embedding.Length == 1024);
        temas.Single(t => t.Tipo == TipoTema.Geral).CategoriaId.Should().NotBeNull(
            "tema geral sem categoria vai para a categoria escolhida mais próxima");
    }

    [Fact]
    public async Task Editar_sobe_a_versao_e_desativa_o_tema_removido_sem_apagar()
    {
        var categorias = await SemearCatalogoAsync("edicao");
        await using var db = banco.CriarContexto();
        var servico = CriarServico(db);

        await servico.SalvarAsync(Rascunho("edicao", AsQuatro(categorias),
            new TemaConfirmado("A", TipoTemaExtraido.Especifico, null),
            new TemaConfirmado("B", TipoTemaExtraido.Especifico, null)), default);

        var atual = await servico.SalvarAsync(Rascunho("edicao", AsQuatro(categorias),
            new TemaConfirmado("A", TipoTemaExtraido.Especifico, null)), default);

        atual.Versao.Should().Be(2);
        atual.Temas.Select(t => t.Texto).Should().Equal("A");

        db.ChangeTracker.Clear();
        var b = await db.TemasPerfil.SingleAsync(t => t.Perfil!.Usuario!.Apelido == "edicao" && t.Texto == "B");
        b.Ativo.Should().BeFalse();
    }

    [Fact]
    public async Task RN08_categoria_sem_feeds_suficientes_aparece_indisponivel_e_nao_pode_ser_escolhida()
    {
        var categorias = await SemearCatalogoAsync("rn08");
        await using (var ajuste = banco.CriarContexto())
        {
            await ajuste.Feeds.Where(f => f.CategoriaId == categorias["esportes"].Id)
                .Take(1).ExecuteUpdateAsync(f => f.SetProperty(x => x.Ativo, false));
        }

        await using var db = banco.CriarContexto();
        var servico = CriarServico(db);

        var lista = await servico.ListarCategoriasAsync(default);
        var esportes = lista.Single(c => c.Id == categorias["esportes"].Id);
        esportes.Disponivel.Should().BeFalse();
        esportes.MotivoIndisponivel.Should().Contain("1 de 2");

        var acao = () => servico.SalvarAsync(Rascunho("rn08", AsQuatro(categorias)), default);
        (await acao.Should().ThrowAsync<RegraNegocioException>()).Which.Regra.Should().Be("RN08");
    }

    internal static float[] Eixo(int i)
    {
        var v = new float[1024];
        v[i] = 1;
        return v;
    }

    internal static float[] Mistura(int a, int b, double sim)
    {
        var v = new float[1024];
        v[a] = (float)sim;
        v[b] = (float)Math.Sqrt(1 - sim * sim);
        return v;
    }
}
