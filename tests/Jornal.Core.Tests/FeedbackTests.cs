using FluentAssertions;
using Jornal.Core.Comum;
using Jornal.Core.Feedback;
using Jornal.Core.Perfis;

namespace Jornal.Core.Tests;

/// <summary>Regras puras da spec 08: interpretação, validação, aplicação e anonimização.</summary>
public class FeedbackTests
{
    private static readonly Guid Tec = Guid.NewGuid(), Esp = Guid.NewGuid(), Eco = Guid.NewGuid(), Car = Guid.NewGuid();
    private static readonly Guid Ciencia = Guid.NewGuid(), Sem = Guid.NewGuid();
    private static readonly Guid TemaNet = Guid.NewGuid(), TemaBc = Guid.NewGuid();

    private static ContextoDeFeedback Contexto(string? comentario = null, string? novoTopico = null) => new(
        4, comentario, novoTopico, new Dictionary<string, AvaliacaoSecao>(),
        [
            new(Tec, "tecnologia-ia", "Tecnologia e IA", 3, Profundidade.Normal,
                [new("Cibersegurança", "Vazamentos de dados, ataques e golpes digitais."), new("Inteligência artificial", "Modelos de IA.")]),
            new(Esp, "esportes", "Esportes", 3, Profundidade.Normal,
                [new("Futebol", "Futebol brasileiro e internacional."), new("Outras modalidades", "Vôlei, basquete e surf.")]),
            new(Eco, "economia-financas", "Economia e finanças", 3, Profundidade.Normal, [new("Investimentos", "Bolsa e renda fixa.")]),
            new(Car, "carreira-emprego", "Carreira e emprego", 3, Profundidade.Normal, [new("Concursos públicos", "Editais e provas.")])
        ],
        [
            new(TemaNet, "novidades do .NET", TipoTema.Especifico, Tec, 5, Profundidade.Normal),
            new(TemaBc, "concurso do Banco Central", TipoTema.Especifico, Car, 5, Profundidade.Normal)
        ],
        [
            new(Tec, "tecnologia-ia", "Tecnologia e IA", true), new(Esp, "esportes", "Esportes", true),
            new(Eco, "economia-financas", "Economia e finanças", true), new(Car, "carreira-emprego", "Carreira e emprego", true),
            new(Ciencia, "ciencia", "Ciência", true), new(Sem, "saude", "Saúde", false)
        ]);

    private static PayloadDeAjuste Payload(AjustePerfilProposto a) => PayloadDeAjuste.Ler(a.Payload)!;

    [Fact]
    public void CA_08_1_menos_futebol_mais_ciberseguranca_gera_prioridade_de_esportes_e_o_tema_novo()
    {
        var r = InterpretadorPorRegras.Interpretar(Contexto("menos futebol, mais cibersegurança"));

        r.PorRegras.Should().BeTrue();
        r.Ajustes.Should().HaveCount(2);

        var prioridade = r.Ajustes.Single(a => a.Tipo == TipoAjuste.MudarPrioridade);
        Payload(prioridade).Id.Should().Be(Esp);
        Payload(prioridade).Alvo.Should().Be("categoria");
        Payload(prioridade).DeComoInteiro.Should().Be(3);
        Payload(prioridade).ParaComoInteiro.Should().Be(1);
        Payload(prioridade).Descricao.Should().Be("Diminuir a prioridade de Esportes (3 → 1)");
        prioridade.Justificativa.Should().Contain("menos futebol");

        var tema = r.Ajustes.Single(a => a.Tipo == TipoAjuste.AdicionarTema);
        Payload(tema).Texto.Should().Be("cibersegurança");
        Payload(tema).CategoriaSlug.Should().Be("tecnologia-ia");
        Payload(tema).Descricao.Should().Be("Adicionar o tema específico cibersegurança em Tecnologia e IA");
    }

    [Fact]
    public void Pode_tirar_o_net_remove_o_tema_e_net_nao_casa_com_internet()
    {
        var r = InterpretadorPorRegras.Interpretar(Contexto("pode tirar o .NET"));

        Payload(r.Ajustes.Single()).TemaId.Should().Be(TemaNet);
        r.Ajustes.Single().Tipo.Should().Be(TipoAjuste.RemoverTema);

        AlvosDoFeedback.Resolver("internet", Contexto()).Should().BeOfType<AlvosDoFeedback.SemAlvo>();
    }

    [Fact]
    public void Economia_muito_rasa_aprofunda_a_categoria()
    {
        var r = InterpretadorPorRegras.Interpretar(Contexto("a economia está muito rasa"));

        var a = r.Ajustes.Single();
        a.Tipo.Should().Be(TipoAjuste.MudarProfundidade);
        Payload(a).Id.Should().Be(Eco);
        Payload(a).Para.Should().Be("detalhada");
    }

    [Fact]
    public void Troca_esportes_por_ciencia_e_proposta_mantendo_4()
    {
        var r = InterpretadorPorRegras.Interpretar(Contexto("troca esportes por ciência"));

        var a = r.Ajustes.Single();
        a.Tipo.Should().Be(TipoAjuste.TrocarCategoria);
        Payload(a).SaiSlug.Should().Be("esportes");
        Payload(a).EntraSlug.Should().Be("ciencia");
        Payload(a).Descricao.Should().Be("Trocar Esportes por Ciência");
    }

    [Theory]
    [InlineData("")]
    [InlineData("gostei muito, parabéns")]
    [InlineData("ótima edição")]
    public void Elogio_ou_comentario_vazio_nao_gera_ajuste(string comentario)
    {
        InterpretadorPorRegras.Interpretar(Contexto(comentario)).Ajustes.Should().BeEmpty();
    }

    [Fact]
    public void Novo_topico_sempre_gera_adicionar_tema_mesmo_sem_comentario()
    {
        var r = InterpretadorPorRegras.Interpretar(Contexto(null, "Copa do Mundo de 2026"));

        var a = r.Ajustes.Single();
        a.Tipo.Should().Be(TipoAjuste.AdicionarTema);
        Payload(a).Texto.Should().Be("Copa do Mundo de 2026");
        Payload(a).CategoriaSlug.Should().BeNull();
    }

    [Fact]
    public void Novo_topico_ja_proposto_pelo_comentario_nao_duplica()
    {
        var r = InterpretadorPorRegras.Interpretar(Contexto("mais cibersegurança", "cibersegurança"));
        r.Ajustes.Count(a => a.Tipo == TipoAjuste.AdicionarTema).Should().Be(1);
    }

    private static AjustePerfilProposto Proposto(TipoAjuste tipo, PayloadDeAjuste p) => new(tipo, p.ParaJson(), "teste");

    [Fact]
    public void CA_08_4_troca_que_deixaria_3_ou_5_categorias_e_descartada()
    {
        var ctx = Contexto();

        var cinco = Proposto(TipoAjuste.TrocarCategoria, new() { SaiSlug = "ciencia", EntraSlug = "saude" });
        var tres = Proposto(TipoAjuste.TrocarCategoria, new() { SaiSlug = "esportes", EntraSlug = "tecnologia-ia" });
        var indisponivel = Proposto(TipoAjuste.TrocarCategoria, new() { SaiSlug = "esportes", EntraSlug = "saude" });
        var boa = Proposto(TipoAjuste.TrocarCategoria, new() { SaiSlug = "esportes", EntraSlug = "ciencia" });

        ValidadorDeAjustes.Validar(cinco, ctx, out var m1).Should().BeNull();
        m1.Should().Contain("5");
        ValidadorDeAjustes.Validar(tres, ctx, out var m2).Should().BeNull();
        m2.Should().Contain("3");
        ValidadorDeAjustes.Validar(indisponivel, ctx, out var m3).Should().BeNull();
        m3.Should().Contain("RN08");
        ValidadorDeAjustes.Validar(boa, ctx, out _).Should().NotBeNull();
    }

    [Fact]
    public void Prioridade_pedida_demais_e_cortada_no_passo_maximo_e_o_de_vem_do_perfil()
    {
        var ctx = Contexto();
        var a = Proposto(TipoAjuste.MudarPrioridade, new() { Alvo = "tema", Id = TemaNet, De = "1", Para = "1" });

        var v = ValidadorDeAjustes.Validar(a, ctx, out _)!;

        Payload(v).DeComoInteiro.Should().Be(5);
        Payload(v).ParaComoInteiro.Should().Be(3);
    }

    [Fact]
    public void Ids_inexistentes_e_prioridade_igual_a_atual_sao_descartados()
    {
        var ctx = Contexto();
        ValidadorDeAjustes.Validar(Proposto(TipoAjuste.RemoverTema, new() { TemaId = Guid.NewGuid() }), ctx, out _).Should().BeNull();
        ValidadorDeAjustes.Validar(Proposto(TipoAjuste.MudarPrioridade, new() { Alvo = "categoria", Id = Guid.NewGuid(), Para = "1" }), ctx, out _).Should().BeNull();
        ValidadorDeAjustes.Validar(Proposto(TipoAjuste.MudarPrioridade, new() { Alvo = "categoria", Id = Esp, Para = "3" }), ctx, out _).Should().BeNull();
    }

    [Fact]
    public void Tema_com_categoria_fora_das_4_perde_a_categoria_e_tema_repetido_e_descartado()
    {
        var ctx = Contexto();
        var v = ValidadorDeAjustes.Validar(Proposto(TipoAjuste.AdicionarTema, new() { Texto = "Fórmula 1", CategoriaSlug = "automobilismo" }), ctx, out _)!;
        Payload(v).CategoriaSlug.Should().BeNull();

        ValidadorDeAjustes.Validar(Proposto(TipoAjuste.AdicionarTema, new() { Texto = "novidades do .NET" }), ctx, out var motivo).Should().BeNull();
        motivo.Should().Contain("já existe");
    }

    [Fact]
    public void Pipeline_registra_os_descartados_e_tira_repeticao()
    {
        var descartados = new List<string>();
        var repetido = Proposto(TipoAjuste.RemoverTema, new() { TemaId = TemaBc });

        var r = PipelineDeAjustes.Finalizar(
            [repetido, repetido, Proposto(TipoAjuste.RemoverTema, new() { TemaId = Guid.NewGuid() })],
            Contexto(), (_, motivo) => descartados.Add(motivo));

        r.Should().ContainSingle();
        descartados.Should().ContainSingle().Which.Should().Contain("inexistente");
    }

    private static (Perfil Perfil, Dictionary<string, Guid> Catalogo) PerfilDeTeste()
    {
        var perfil = new Perfil { Versao = 2 };
        foreach (var id in new[] { Tec, Esp, Eco, Car })
            perfil.Categorias.Add(new PerfilCategoria { Perfil = perfil, CategoriaId = id });
        perfil.Temas.Add(new TemaPerfil { Id = TemaNet, Perfil = perfil, Texto = "novidades do .NET", Prioridade = 5, CategoriaId = Tec });
        perfil.Temas.Add(new TemaPerfil { Id = Guid.NewGuid(), Perfil = perfil, Texto = "mercado de trabalho", Tipo = TipoTema.Geral, Prioridade = 3, CategoriaId = Esp });

        var catalogo = new Dictionary<string, Guid>
        {
            ["tecnologia-ia"] = Tec, ["esportes"] = Esp, ["economia-financas"] = Eco, ["carreira-emprego"] = Car, ["ciencia"] = Ciencia
        };
        return (perfil, catalogo);
    }

    private static AjustePerfil Ajuste(TipoAjuste tipo, PayloadDeAjuste p) => new() { Tipo = tipo, Payload = p.ParaJson(), Justificativa = "teste" };

    [Fact]
    public void Sem_ajustes_confirmados_o_perfil_e_a_versao_nao_mudam()
    {
        var (perfil, catalogo) = PerfilDeTeste();

        var novos = AplicadorDeAjustes.Aplicar(perfil, [], catalogo, 4);

        novos.Should().BeEmpty();
        perfil.Versao.Should().Be(2);
    }

    [Fact]
    public void Aplicar_sobe_a_versao_uma_vez_e_marca_cada_ajuste()
    {
        var (perfil, catalogo) = PerfilDeTeste();
        var prioridade = Ajuste(TipoAjuste.MudarPrioridade, new() { Alvo = "categoria", Id = Esp, Para = "1" });
        var tema = Ajuste(TipoAjuste.AdicionarTema, new() { Texto = "cibersegurança", CategoriaSlug = "tecnologia-ia" });
        var profundidade = Ajuste(TipoAjuste.MudarProfundidade, new() { Alvo = "categoria", Id = Eco, Para = "detalhada" });

        var novos = AplicadorDeAjustes.Aplicar(perfil, [prioridade, tema, profundidade], catalogo, proximaEdicao: 4);

        perfil.Versao.Should().Be(3);
        perfil.Categorias.Single(c => c.CategoriaId == Esp).Prioridade.Should().Be(1);
        perfil.Categorias.Single(c => c.CategoriaId == Eco).Profundidade.Should().Be(Profundidade.Detalhada);
        new[] { prioridade, tema, profundidade }.Should().OnlyContain(a => a.AplicadoNaVersao == 3);

        var criado = novos.Should().ContainSingle().Subject;
        criado.Texto.Should().Be("cibersegurança");
        criado.Tipo.Should().Be(TipoTema.Especifico);
        criado.Prioridade.Should().Be(5);
        criado.CategoriaId.Should().Be(Tec);
        criado.ValidoAPartirDaEdicao.Should().Be(4, "CA-08.3: vale a partir da edição que ainda não começou");
        criado.Embedding.Should().BeNull("o serviço gera o embedding");
    }

    [Fact]
    public void Remover_tema_desativa_sem_apagar()
    {
        var (perfil, catalogo) = PerfilDeTeste();

        AplicadorDeAjustes.Aplicar(perfil, [Ajuste(TipoAjuste.RemoverTema, new() { TemaId = TemaNet })], catalogo, 4);

        perfil.Temas.Single(t => t.Id == TemaNet).Ativo.Should().BeFalse();
    }

    [Fact]
    public void Trocar_categoria_mantem_4_e_ajusta_os_temas_da_que_saiu()
    {
        var (perfil, catalogo) = PerfilDeTeste();
        var especifico = new TemaPerfil { Perfil = perfil, Texto = "Copa", Prioridade = 5, CategoriaId = Esp };
        perfil.Temas.Add(especifico);

        AplicadorDeAjustes.Aplicar(perfil, [Ajuste(TipoAjuste.TrocarCategoria, new() { SaiSlug = "esportes", EntraSlug = "ciencia" })], catalogo, 4);

        perfil.Categorias.Should().HaveCount(4);
        perfil.Categorias.Select(c => c.CategoriaId).Should().Contain(Ciencia).And.NotContain(Esp);
        especifico.Ativo.Should().BeTrue();
        especifico.CategoriaId.Should().BeNull();
        perfil.Temas.Single(t => t.Tipo == TipoTema.Geral).Ativo.Should().BeFalse();
    }

    [Fact]
    public void Ajuste_que_nao_se_aplica_nao_sobe_a_versao()
    {
        var (perfil, catalogo) = PerfilDeTeste();

        AplicadorDeAjustes.Aplicar(perfil, [Ajuste(TipoAjuste.RemoverTema, new() { TemaId = Guid.NewGuid() })], catalogo, 4);

        perfil.Versao.Should().Be(2);
    }

    [Fact]
    public void CA_08_5_exportacao_remove_email_telefone_e_cpf_do_comentario()
    {
        var texto = "Falem comigo em rafael.teste@exemplo.com ou (61) 99876-5432, meu CPF é 123.456.789-09. Gostei da edição 7.";

        var limpo = AnonimizadorDeTexto.Anonimizar(texto)!;

        limpo.Should().NotContain("@").And.NotContain("99876").And.NotContain("123.456");
        limpo.Should().Contain("Gostei da edição 7").And.Contain(AnonimizadorDeTexto.Marca);
        AnonimizadorDeTexto.Anonimizar(null).Should().BeNull();
    }

    [Fact]
    public void Payload_aceita_numero_ou_texto_nos_campos_de_prioridade()
    {
        var p = PayloadDeAjuste.Ler("""{"alvo": "Categoria", "id": "%ID%", "de": 3, "para": "1"}""".Replace("%ID%", Esp.ToString()))!;

        p.Alvo.Should().Be("categoria");
        p.DeComoInteiro.Should().Be(3);
        p.ParaComoInteiro.Should().Be(1);
        PayloadDeAjuste.Ler("não é json").Should().BeNull();
    }
}
