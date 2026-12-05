using FluentAssertions;
using Jornal.Core.Ciclo;
using Jornal.Core.Comum;
using Jornal.Core.Geracao;
using Jornal.Core.Recuperacao;

namespace Jornal.Core.Tests;

/// <summary>Regras puras da spec 06 (geração) e do agendador da spec 07.</summary>
public class GeracaoTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 6, 9, 30, 0, TimeSpan.FromHours(-3));

    private const string ResumoLongo =
        "O Fundo Garantidor de Créditos informou nesta quinta que um ataque expôs nomes, CPFs e telefones " +
        "de investidores cadastrados e orientou os clientes a desconfiar de mensagens pedindo dados bancários.";

    internal static TrechoRecuperado Trecho(string id, string titulo = "FGC sofre invasão e notifica investidores sobre dados vazados",
        string resumo = ResumoLongo, string fonte = "Tecnoblog") =>
        new(Guid.NewGuid(), Guid.NewGuid(), id, $"{titulo}. {resumo}", fonte, "https://exemplo.test", Agora.AddHours(-3), 0.7)
        {
            Titulo = titulo
        };

    internal static Assunto Assunto(string secao, TipoMateria tipo, double relevancia, params TrechoRecuperado[] base_) =>
        new(secao, tipo, Guid.NewGuid(), null, relevancia, 3, Profundidade.Normal, base_, []);

    private static MateriaRascunho Rascunho(string titulo, string linhaFina, string texto, params string[] fontes) =>
        new(titulo, linhaFina, texto, fontes, [], false);

    private const string TextoBom =
        "Um ataque ao fundo que protege depósitos bancários deixou expostos dados cadastrais de investidores. " +
        "A instituição avisou os clientes e recomendou atenção redobrada com contatos que peçam informações financeiras.";

    [Fact]
    public void Materia_dentro_das_regras_passa()
    {
        var t1 = Trecho("t_1");
        var problemas = ValidadorDeMateria.Validar(
            Rascunho("Ataque ao FGC expõe dados de investidores", "Fundo avisa clientes e pede cuidado com golpes.", TextoBom, "t_1"),
            [t1], [], Profundidade.Normal, FormatoMateria.Simples);

        problemas.Should().BeEmpty();
    }

    [Fact]
    public void CA_06_1_fonte_que_nao_foi_fornecida_e_rejeitada()
    {
        var problemas = ValidadorDeMateria.Validar(
            Rascunho("Ataque ao FGC expõe dados de investidores", "Fundo avisa clientes.", TextoBom, "t_1", "t_99"),
            [Trecho("t_1")], [], Profundidade.Normal, FormatoMateria.Simples);

        problemas.Should().ContainSingle().Which.Should().Contain("t_99");
    }

    [Fact]
    public void Sem_nenhuma_fonte_da_base_e_rejeitada()
    {
        var problemas = ValidadorDeMateria.Validar(Rascunho("Título", "Linha fina.", TextoBom),
            [Trecho("t_1")], [], Profundidade.Normal, FormatoMateria.Simples);

        problemas.Should().Contain(p => p.Contains("vazio"));
    }

    [Fact]
    public void Limites_de_tamanho_sao_conferidos()
    {
        var problemas = ValidadorDeMateria.Validar(
            Rascunho(new string('a', 71), new string('b', 141), "curto", "t_1"),
            [Trecho("t_1")], [], Profundidade.Normal, FormatoMateria.Simples);

        problemas.Should().Contain(p => p.Contains("título tem 71"))
            .And.Contain(p => p.Contains("linha fina tem 141"))
            .And.Contain(p => p.Contains("mínimo é 150"));
    }

    [Fact]
    public void Breve_dispensa_o_texto()
    {
        ValidadorDeMateria.Validar(Rascunho("Ataque ao FGC expõe dados", "Fundo avisa clientes.", "", "t_1"),
                [Trecho("t_1")], [], Profundidade.Breve, FormatoMateria.Simples)
            .Should().BeEmpty();
    }

    [Fact]
    public void Manchete_dupla_precisa_de_exatamente_um_mais()
    {
        ValidadorDeMateria.Validar(Rascunho("Ataque ao FGC e concurso do Bacen", "Duas notícias.", TextoBom, "t_1"),
                [Trecho("t_1")], [], Profundidade.Normal, FormatoMateria.Duplo)
            .Should().Contain(p => p.Contains("manchete dupla"));
    }

    [Fact]
    public void Copia_de_mais_de_12_palavras_seguidas_e_rejeitada_e_12_nao()
    {
        var t1 = Trecho("t_1");
        var treze = "um ataque expôs nomes, CPFs e telefones de investidores cadastrados e orientou os";
        var doze = "um ataque expôs nomes, CPFs e telefones de investidores cadastrados e orientou";

        ValidadorDeMateria.Validar(Rascunho("Título curto", treze, "", "t_1"), [t1], [], Profundidade.Breve, FormatoMateria.Simples)
            .Should().Contain(p => p.Contains("copia mais de 12"));
        ValidadorDeMateria.Validar(Rascunho("Título curto", doze, "", "t_1"), [t1], [], Profundidade.Breve, FormatoMateria.Simples)
            .Should().BeEmpty();
    }

    [Fact]
    public void Redator_le_json_valido_e_sem_base()
    {
        var m = InterpretadorRedacao.LerRedator("""
            ```json
            {"titulo": "T", "linha_fina": "L", "texto": "X", "fontes_usadas": ["t_1", "t_1"],
             "relacionados": [{"id": "t_9", "frase": "antes", "status": "inscrições abertas"}], "sem_base": false}
            ```
            """)!;

        m.FontesUsadas.Should().Equal("t_1");
        m.Relacionados.Should().ContainSingle().Which.Status.Should().Be("inscrições abertas");
        InterpretadorRedacao.LerRedator("""{"sem_base": true}""")!.SemBase.Should().BeTrue();
        InterpretadorRedacao.LerRedator("não sei").Should().BeNull();
    }

    [Fact]
    public void Verificador_contraditorio_conta_como_reprovado()
    {
        var r = InterpretadorRedacao.LerVerificador("""
            {"afirmacoes": [{"texto": "A", "veredito": "sustentada", "trecho": "t_1"},
                            {"texto": "B", "veredito": "nao_sustentada", "trecho": null}], "aprovada": true}
            """)!;

        r.Aprovada.Should().BeFalse();
        r.NaoSustentadas.Should().ContainSingle().Which.Texto.Should().Be("B");
        InterpretadorRedacao.LerVerificador("""{"afirmacoes": []}""").Should().BeNull();
    }

    [Fact]
    public void Verificador_v2_com_evidencia_e_lido_como_o_v1()
    {
        var r = InterpretadorRedacao.LerVerificador("""
            {"afirmacoes": [{"texto": "A bolsa cai para 98 mil pontos", "evidencia": "fechou aos 98.430 pontos", "veredito": "sustentada", "trecho": "t_1"},
                            {"texto": "O índice perde 98 mil pontos", "evidencia": "", "veredito": "nao_sustentada", "trecho": "t_1"}], "aprovada": false}
            """)!;

        r.Aprovada.Should().BeFalse();
        r.NaoSustentadas.Should().ContainSingle().Which.Texto.Should().Be("O índice perde 98 mil pontos");
    }

    [Fact]
    public void Prompts_v3_carregam_com_exemplos_versao_e_as_regras_da_conferencia()
    {
        var manchetes = ModeloDePrompt.Ler(LerPrompt("manchetes.v3.md"));
        var verificador = ModeloDePrompt.Ler(LerPrompt("verificador.v3.md"));

        manchetes.Versao.Should().Be(3);
        verificador.Versao.Should().Be(3);
        verificador.Exemplos.Should().Contain("\"evidencia\"");
        verificador.Usuario.Should().Contain("{{#trechos}}");
        manchetes.SistemaComExemplos.Should().Contain("ex-presidente").And.Contain("críticas do setor");
        verificador.SistemaComExemplos.Should().Contain("ex-presidente").And.Contain("como total");
    }

    /// <summary>Lê <c>prompts/{arquivo}</c> subindo da pasta do teste até a raiz do repositório (a do <c>Jornal.slnx</c>).</summary>
    private static string LerPrompt(string arquivo)
    {
        var pasta = new DirectoryInfo(AppContext.BaseDirectory);
        while (pasta is not null && !File.Exists(Path.Combine(pasta.FullName, "Jornal.slnx")))
            pasta = pasta.Parent;

        return File.ReadAllText(Path.Combine(pasta!.FullName, "prompts", arquivo));
    }

    private const string ManchetePequena = "Concurso Público: 11 editais publicados nesta quinta-feira (5/11) somam 30.370 vagas";

    private const string MancheteLonga =
        "Concurso do Banco Central terá edital até janeiro, mas a escolaridade exigida para técnico ainda depende de decisão do governo e da banca";

    [Fact]
    public void Manchete_que_cabe_em_100_caracteres_fica_inteira_com_o_contexto()
    {
        ManchetePequena.Length.Should().BeGreaterThan(LimitesDaMateria.Titulo, "é maior que o limite do LLM, de propósito");

        var (titulo, complemento) = RedatorExtrativo.DividirManchete(ManchetePequena);

        titulo.Should().Be(ManchetePequena);
        complemento.Should().BeNull();
    }

    [Fact]
    public void Manchete_maior_que_100_e_cortada_na_oracao_e_o_resto_vira_linha_fina()
    {
        var (titulo, complemento) = RedatorExtrativo.DividirManchete(MancheteLonga);

        titulo.Should().Be("Concurso do Banco Central terá edital até janeiro");
        titulo.Should().NotEndWith("…");
        complemento.Should().StartWith("Mas a escolaridade exigida para técnico");
        complemento!.Length.Should().BeLessThanOrEqualTo(LimitesDaMateria.LinhaFina);
    }

    [Fact]
    public void Chamada_no_fim_da_manchete_nao_vira_linha_fina()
    {
        var (titulo, complemento) = RedatorExtrativo.DividirManchete(
            "Ações de gigantes da tecnologia derretem com dúvidas sobre o futuro da IA após eleições nos EUA; entenda");

        titulo.Should().Be("Ações de gigantes da tecnologia derretem com dúvidas sobre o futuro da IA após eleições nos EUA");
        complemento.Should().BeNull();
    }

    [Fact]
    public void Corte_que_deixaria_so_o_assunto_nao_e_feito_e_a_manchete_e_cortada_em_palavra()
    {
        var (titulo, complemento) = RedatorExtrativo.DividirManchete(
            "Concurso Público: 11 editais publicados nesta quinta-feira somam mais de trinta mil vagas em todo o país, segundo levantamento");

        titulo.Should().StartWith("Concurso Público: 11 editais").And.EndWith("…");
        titulo.Length.Should().BeLessThanOrEqualTo(LimitesDaMateria.TituloExtrativo);
        complemento.Should().BeNull();
    }

    [Fact]
    public void Extrativo_usa_a_manchete_do_veiculo_e_o_complemento_como_linha_fina()
    {
        var assunto = Assunto("Destaque", TipoMateria.Principal, 0.7,
            Trecho("t_1", titulo: MancheteLonga), Trecho("t_2", fonte: "Agência Brasil"));

        var m = RedatorExtrativo.RedigirAssunto(assunto).Single();

        m.Titulo.Should().Be("Concurso do Banco Central terá edital até janeiro");
        m.LinhaFina.Should().StartWith("Mas a escolaridade");
        m.LinhaFina.Split(' ').Length.Should().BeLessThanOrEqualTo(LimitesDaMateria.PalavrasCopiadasMaximo);
        m.FontesUsadas.Should().Equal("t_1", "t_2");
        ReferenceEquals(m.Assunto, assunto).Should().BeTrue();
    }

    [Theory]
    [InlineData("Entenda. Bolsas globais caem após vitória democrata nos EUA e temor sobre o setor de tecnologia.",
        "Bolsas globais caem após vitória democrata nos EUA e temor…")]
    [InlineData("Entenda o que faz o preço do dólar subir ou cair", "")]
    [InlineData("Veja os detalhes. Saiba mais.", "")]
    [InlineData("Mirassol sai atrás, mas consegue a virada e rebaixa a Chapecoense. O jogo foi na quinta.",
        "Mirassol sai atrás, mas consegue a virada e rebaixa a Chapecoense.")]
    public void Linha_fina_pula_chamadas_e_frases_curtas_e_fica_vazia_sem_informacao(string resumo, string esperada)
    {
        var trecho = new TrechoRecuperado(Guid.NewGuid(), Guid.NewGuid(), "t_1", resumo, "Veículo", "https://exemplo.test", Agora, 0.7);

        RedatorExtrativo.LinhaFinaDe(trecho).Should().Be(esperada);
    }

    [Fact]
    public void Encurtar_corta_em_palavra_inteira_e_nao_deixa_preposicao_solta()
    {
        RedatorExtrativo.Encurtar("Ações de gigantes da tecnologia derretem com dúvidas sobre o futuro da inteligência artificial",
                LimitesDaMateria.Titulo, LimitesDaMateria.PalavrasCopiadasMaximo)
            .Should().Be("Ações de gigantes da tecnologia derretem com dúvidas sobre o futuro…");
        RedatorExtrativo.Encurtar("Manchete curta que cabe", LimitesDaMateria.Titulo, LimitesDaMateria.PalavrasCopiadasMaximo)
            .Should().Be("Manchete curta que cabe");
    }

    [Fact]
    public void Extrativo_separa_a_manchete_dupla_em_duas_materias()
    {
        var par = Assunto("Destaque", TipoMateria.Normal, 0.6, Trecho("t_2", titulo: "Concurso do Bacen terá edital até janeiro"));
        var principal = Assunto("Destaque", TipoMateria.Principal, 0.7, Trecho("t_1")) with { Formato = FormatoMateria.Duplo, Par = par };

        var materias = RedatorExtrativo.RedigirAssunto(principal).ToList();

        materias.Should().HaveCount(2);
        ReferenceEquals(materias[1].Assunto, par).Should().BeTrue();
    }

    private static PautaDaEdicao Pauta(params Assunto[] assuntos) =>
        new(Guid.NewGuid(), 3, Agora, assuntos, [], []);

    [Fact]
    public void CA_06_4_toda_materia_publicada_tem_fonte_base_e_descartadas_ficam_gravadas()
    {
        var a = Assunto("Destaque", TipoMateria.Principal, 0.8, Trecho("t_1"), Trecho("t_2", fonte: "Agência Brasil"));
        var b = Assunto("Economia e finanças", TipoMateria.Normal, 0.6, Trecho("t_3"));
        var pauta = Pauta(a, b);

        var rascunho = new EdicaoRascunho(pauta.PerfilId, 3, Agora,
            [Rascunho("Ataque ao FGC expõe dados", "Fundo avisa clientes.", TextoBom, "t_1", "t_2") with { Assunto = a }],
            [(Rascunho("", "", "", "t_3") with { Assunto = b, SemBase = true }, MontadorDeEdicao.MotivoSemBase)],
            "manchetes.v1", "modelo");

        var edicao = new Edicao();
        MontadorDeEdicao.Preencher(edicao, pauta, rascunho);

        edicao.Materias.Should().HaveCount(2);
        var publicada = edicao.Materias.Single(MontadorDeEdicao.Publicada);
        publicada.Fontes.Where(f => f.Papel == PapelFonte.Base).Should().HaveCount(2);
        publicada.Score.Should().BeApproximately(a.Score, 1e-9);

        var descartada = edicao.Materias.Single(m => !MontadorDeEdicao.Publicada(m));
        descartada.Verificada.Should().BeFalse();
        descartada.MotivoDescarte.Should().Be("sem_base");
        descartada.Titulo.Should().NotBeNullOrWhiteSpace();
        edicao.PerfilVersao.Should().Be(3);
        edicao.PromptVersao.Should().Be("manchetes.v1");
    }

    [Fact]
    public void Principal_descartada_cede_o_lugar_ao_maior_score_aprovado()
    {
        var principal = Assunto("Destaque", TipoMateria.Principal, 0.9, Trecho("t_1"));
        var menor = Assunto("Esportes", TipoMateria.Normal, 0.4, Trecho("t_2"));
        var maior = Assunto("Economia e finanças", TipoMateria.Normal, 0.7, Trecho("t_3"));
        var pauta = Pauta(principal, menor, maior);

        var rascunho = new EdicaoRascunho(pauta.PerfilId, 1, Agora,
            [RedatorExtrativo.RedigirAssunto(menor).Single(), RedatorExtrativo.RedigirAssunto(maior).Single()],
            [(RedatorExtrativo.RedigirAssunto(principal).Single(), MontadorDeEdicao.MotivoVerificador)],
            "manchetes.v1", "modelo");

        var edicao = new Edicao();
        MontadorDeEdicao.Preencher(edicao, pauta, rascunho);

        var primeira = edicao.Materias.OrderBy(m => m.Ordem).First();
        primeira.Tipo.Should().Be(TipoMateria.Principal);
        primeira.Secao.Should().Be(MontadorDePauta.SecaoDestaque);
        primeira.Score.Should().BeApproximately(maior.Score, 1e-9);
        edicao.Materias.Count(m => m.Tipo == TipoMateria.Principal).Should().Be(1);
    }

    [Theory]
    [InlineData("06:29", false, false)]
    [InlineData("06:30", false, true)]
    [InlineData("23:00", false, true)]
    [InlineData("23:00", true, false)]
    public void Agendador_gera_depois_do_horario_e_uma_vez_por_dia(string agora, bool jaTem, bool esperado)
    {
        var agoraLocal = new DateOnly(2026, 11, 6).ToDateTime(TimeOnly.Parse(agora));
        RegrasDoAgendador.PrecisaGerar(new TimeOnly(6, 30), agoraLocal, jaTem).Should().Be(esperado);
    }
}
