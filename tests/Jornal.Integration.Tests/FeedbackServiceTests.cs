using FluentAssertions;
using Jornal.Core.Catalogo;
using Jornal.Core.Comum;
using Jornal.Core.Feedback;
using Jornal.Core.Geracao;
using Jornal.Core.Perfis;
using Jornal.Infrastructure.Feedback;
using Jornal.Infrastructure.Ia;
using Jornal.Infrastructure.Persistencia;
using Jornal.Integration.Tests.Apoio;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Jornal.Integration.Tests;

/// <summary>Spec 08 contra o banco real, com o interpretador por regras (sem LLM).</summary>
[Collection(BancoCollection.Nome)]
public class FeedbackServiceTests(BancoFixture banco)
{
    private static readonly IOptions<JornalOptions> Opcoes = Options.Create(new JornalOptions());

    private FeedbackService Servico(JornalDbContext db, GeradorEmbeddingFake? gerador = null) =>
        new(db, new InterpretadorFeedback(new ChatIndisponivel("sem chave"), Opcoes, NullLogger<InterpretadorFeedback>.Instance),
            gerador ?? new GeradorEmbeddingFake(), Opcoes, TimeProvider.System, NullLogger<FeedbackService>.Instance);

    private sealed record Semente(Guid UsuarioId, Guid EsportesId, Guid TecnologiaId, string Apelido);

    /// <summary>Perfil com as 4 categorias da demo, edição nº 1 pronta com matérias em duas seções.</summary>
    private async Task<Semente> SemearAsync(string apelido, int edicoesExtras = 0)
    {
        await using var db = banco.CriarContexto();

        Categoria Nova(string slug, string nome, params (string, string)[] subtemas)
        {
            var c = new Categoria { Slug = $"{slug}-{apelido}", Nome = nome, Descricao = "Teste." };
            foreach (var (n, d) in subtemas) c.Subtemas.Add(new Subtema { Slug = $"{n.ToLowerInvariant()}-{apelido}", Nome = n, Descricao = d });
            for (var i = 0; i < 2; i++) c.Feeds.Add(new Feed { NomeVeiculo = $"V{i}", Url = $"https://exemplo.test/{slug}-{apelido}-{i}.xml", Ativo = true });
            return c;
        }

        var tec = Nova("tec", "Tecnologia e IA", ("Cibersegurança", "Vazamentos, ataques e golpes digitais."));
        var esp = Nova("esp", "Esportes", ("Futebol", "Futebol brasileiro e internacional."));
        var eco = Nova("eco", "Economia e finanças", ("Investimentos", "Bolsa e renda fixa."));
        var car = Nova("car", "Carreira e emprego", ("Concursos", "Editais e provas."));

        var usuario = new Usuario { Apelido = apelido, ConsentimentoEm = DateTimeOffset.UtcNow, CriadoEm = DateTimeOffset.UtcNow };
        var perfil = new Perfil { Usuario = usuario };
        foreach (var c in new[] { tec, esp, eco, car })
            perfil.Categorias.Add(new PerfilCategoria { Perfil = perfil, Categoria = c });
        db.Perfis.Add(perfil);

        for (var numero = 1; numero <= 1 + edicoesExtras; numero++)
        {
            var edicao = new Edicao
            {
                Usuario = usuario, Numero = numero, DataRef = new DateOnly(2026, 11, 1).AddDays(numero),
                Status = numero == 1 ? StatusEdicao.Pronta : StatusEdicao.Gerando, PerfilVersao = 1, Paginas = 1, GeradaEm = DateTimeOffset.UtcNow
            };
            edicao.Materias.Add(new Materia { Edicao = edicao, Ordem = 1, Secao = "Esportes", Titulo = "Jogo", Verificada = true });
            edicao.Materias.Add(new Materia { Edicao = edicao, Ordem = 2, Secao = "Tecnologia e IA", Titulo = "Ataque", Verificada = true });
            db.Edicoes.Add(edicao);
        }

        await db.SaveChangesAsync();
        return new Semente(usuario.Id, esp.Id, tec.Id, apelido);
    }

    private static NovaAvaliacao Avaliacao(string? comentario, string? topico = null, int nota = 4) =>
        new(nota, new Dictionary<string, AvaliacaoSecao> { ["Esportes"] = AvaliacaoSecao.NaoGostei, ["Seção que não existe"] = AvaliacaoSecao.Gostei },
            comentario, topico);

    [Fact]
    public async Task CA_08_1_e_08_2_o_roteiro_da_demo_propoe_sem_alterar_o_perfil()
    {
        var s = await SemearAsync("fb-demo");
        await using var db = banco.CriarContexto();

        var registrada = await Servico(db).AvaliarAsync(s.UsuarioId, 1, Avaliacao("menos futebol, mais cibersegurança"), default);

        registrada.Ajustes.Should().HaveCount(2);
        registrada.Ajustes.Should().Contain(a => a.Tipo == TipoAjuste.MudarPrioridade && a.Descricao == "Diminuir a prioridade de Esportes (3 → 1)");
        registrada.Ajustes.Should().Contain(a => a.Tipo == TipoAjuste.AdicionarTema && a.Descricao.StartsWith("Adicionar o tema específico cibersegurança"));
        registrada.InterpretadoPorRegras.Should().BeTrue();
        registrada.Secoes.Keys.Should().Equal("Esportes");

        db.ChangeTracker.Clear();
        var perfil = await db.Perfis.Include(p => p.Categorias).Include(p => p.Temas).SingleAsync(p => p.UsuarioId == s.UsuarioId);
        perfil.Versao.Should().Be(1, "CA-08.2: nada muda sem confirmação");
        perfil.Categorias.Single(c => c.CategoriaId == s.EsportesId).Prioridade.Should().Be(3);
        perfil.Temas.Should().BeEmpty();
        registrada.Ajustes.Should().OnlyContain(a => a.Status == StatusAjuste.Proposto);
    }

    [Fact]
    public async Task Confirmar_aplica_so_os_marcados_sobe_a_versao_e_o_tema_novo_ganha_embedding()
    {
        var s = await SemearAsync("fb-confirma");
        await using var db = banco.CriarContexto();
        var servico = Servico(db);
        var registrada = await servico.AvaliarAsync(s.UsuarioId, 1, Avaliacao("menos futebol, mais cibersegurança"), default);

        var tema = registrada.Ajustes.Single(a => a.Tipo == TipoAjuste.AdicionarTema);
        var versao = await servico.ConfirmarAsync(s.UsuarioId, registrada.AvaliacaoId, [tema.Id], default);

        versao.Should().Be(2);
        db.ChangeTracker.Clear();
        var perfil = await db.Perfis.Include(p => p.Categorias).Include(p => p.Temas).SingleAsync(p => p.UsuarioId == s.UsuarioId);
        perfil.Versao.Should().Be(2);
        perfil.Categorias.Single(c => c.CategoriaId == s.EsportesId).Prioridade.Should().Be(3, "o ajuste de prioridade não foi marcado");

        var novo = perfil.Temas.Should().ContainSingle().Subject;
        novo.Texto.Should().Be("cibersegurança");
        novo.CategoriaId.Should().Be(s.TecnologiaId);
        novo.Embedding.Should().NotBeNull().And.HaveCount(1024);
        novo.ValidoAPartirDaEdicao.Should().Be(2);

        var depois = (await servico.ObterAsync(s.UsuarioId, 1, default))!;
        depois.Ajustes.Single(a => a.Id == tema.Id).Status.Should().Be(StatusAjuste.Confirmado);
        depois.Ajustes.Single(a => a.Tipo == TipoAjuste.MudarPrioridade).Status.Should().Be(StatusAjuste.Rejeitado);
        depois.Editavel.Should().BeFalse("já há ajuste confirmado");
    }

    [Fact]
    public async Task Descartar_todos_rejeita_tudo_e_nao_muda_a_versao()
    {
        var s = await SemearAsync("fb-descarta");
        await using var db = banco.CriarContexto();
        var servico = Servico(db);
        var registrada = await servico.AvaliarAsync(s.UsuarioId, 1, Avaliacao("menos futebol"), default);

        (await servico.ConfirmarAsync(s.UsuarioId, registrada.AvaliacaoId, [], default)).Should().BeNull();

        db.ChangeTracker.Clear();
        (await db.Perfis.SingleAsync(p => p.UsuarioId == s.UsuarioId)).Versao.Should().Be(1);
        (await servico.ObterAsync(s.UsuarioId, 1, default))!.Ajustes.Should().OnlyContain(a => a.Status == StatusAjuste.Rejeitado);
    }

    [Fact]
    public async Task CA_08_3_ajuste_confirmado_depois_da_edicao_seguinte_comecar_so_vale_na_outra()
    {
        var s = await SemearAsync("fb-rn10", edicoesExtras: 1);
        await using var db = banco.CriarContexto();
        var servico = Servico(db);
        var registrada = await servico.AvaliarAsync(s.UsuarioId, 1, Avaliacao(null, "Copa do Mundo"), default);
        registrada.Editavel.Should().BeFalse("a edição nº 2 já existe");

        await servico.ConfirmarAsync(s.UsuarioId, registrada.AvaliacaoId, registrada.Ajustes.Select(a => a.Id).ToList(), default);

        db.ChangeTracker.Clear();
        (await db.TemasPerfil.SingleAsync(t => t.Perfil!.UsuarioId == s.UsuarioId)).ValidoAPartirDaEdicao
            .Should().Be(3, "a edição nº 2 já começou; o tema só entra na nº 3");
    }

    [Fact]
    public async Task Avaliacao_nao_pode_ser_refeita_depois_da_proxima_edicao_e_a_nota_e_validada()
    {
        var s = await SemearAsync("fb-trava", edicoesExtras: 1);
        await using var db = banco.CriarContexto();
        var servico = Servico(db);

        await servico.AvaliarAsync(s.UsuarioId, 1, Avaliacao("gostei"), default);
        var denovo = () => servico.AvaliarAsync(s.UsuarioId, 1, Avaliacao("mudei de ideia"), default);
        (await denovo.Should().ThrowAsync<RegraNegocioException>()).Which.Message.Should().Contain("já não pode ser alterada");

        var nota = () => servico.AvaliarAsync(s.UsuarioId, 1, Avaliacao("x", nota: 6), default);
        (await nota.Should().ThrowAsync<RegraNegocioException>()).Which.Regra.Should().Be("RF36");
    }

    [Fact]
    public async Task Refazer_a_avaliacao_troca_os_ajustes_ainda_nao_decididos()
    {
        var s = await SemearAsync("fb-refaz");
        await using var db = banco.CriarContexto();
        var servico = Servico(db);

        await servico.AvaliarAsync(s.UsuarioId, 1, Avaliacao("menos futebol"), default);
        var segunda = await servico.AvaliarAsync(s.UsuarioId, 1, Avaliacao("mais cibersegurança", nota: 5), default);

        segunda.Nota.Should().Be(5);
        segunda.Ajustes.Should().ContainSingle().Which.Tipo.Should().Be(TipoAjuste.AdicionarTema);
        db.ChangeTracker.Clear();
        (await db.Avaliacoes.CountAsync(a => a.Edicao!.UsuarioId == s.UsuarioId)).Should().Be(1);
    }

    [Fact]
    public async Task Elogio_sem_comentario_nao_gera_ajuste_e_a_nota_sozinha_nao_basta()
    {
        var s = await SemearAsync("fb-elogio");
        await using var db = banco.CriarContexto();

        var r = await Servico(db).AvaliarAsync(s.UsuarioId, 1, Avaliacao(null, nota: 2), default);

        r.Ajustes.Should().BeEmpty();
    }

    [Fact]
    public async Task Historico_mostra_edicoes_e_ajustes_decididos_na_ordem_do_tempo()
    {
        var s = await SemearAsync("fb-hist");
        await using var db = banco.CriarContexto();
        var servico = Servico(db);
        var r = await servico.AvaliarAsync(s.UsuarioId, 1, Avaliacao("menos futebol"), default);
        await servico.ConfirmarAsync(s.UsuarioId, r.AvaliacaoId, r.Ajustes.Select(a => a.Id).ToList(), default);

        var historico = await servico.HistoricoAsync(s.UsuarioId, default);

        historico.Should().HaveCount(2);
        historico[0].Tipo.Should().Be(TipoDeEvento.Edicao);
        historico[0].Detalhe.Should().Contain("nota 4/5");
        historico[1].Tipo.Should().Be(TipoDeEvento.Ajuste);
        historico[1].Situacao.Should().Contain("Confirmado").And.Contain("v2");
    }

    [Fact]
    public async Task CA_08_5_exportacao_nao_tem_email_nem_telefone_e_identifica_pelo_apelido()
    {
        var s = await SemearAsync("fb-export");
        await using var db = banco.CriarContexto();
        var comentario = "Menos futebol. Me escreva em fulano.teste@exemplo.com ou (61) 99876-5432, CPF 123.456.789-09.";
        await Servico(db).AvaliarAsync(s.UsuarioId, 1, Avaliacao(comentario), default);

        var pasta = Path.Combine(Path.GetTempPath(), $"jornal-export-{Guid.NewGuid():N}");
        try
        {
            var arquivos = await new DadosDoTeste(db).ExportarAsync(pasta, default);

            arquivos.Select(Path.GetFileName).Should().BeEquivalentTo("edicoes.csv", "secoes_avaliadas.csv", "auxiliares.csv", "ajustes.csv");
            var edicoes = await File.ReadAllTextAsync(Path.Combine(pasta, "edicoes.csv"));
            edicoes.Should().Contain("fb-export").And.Contain("Menos futebol").And.Contain(AnonimizadorDeTexto.Marca);
            edicoes.Should().NotContain("fulano").And.NotContain("@").And.NotContain("99876").And.NotContain("123.456");
            (await File.ReadAllTextAsync(Path.Combine(pasta, "secoes_avaliadas.csv"))).Should().Contain("fb-export,1,Esportes,NaoGostei");
            (await File.ReadAllTextAsync(Path.Combine(pasta, "ajustes.csv"))).Should().Contain("Diminuir a prioridade de Esportes");
        }
        finally
        {
            if (Directory.Exists(pasta)) Directory.Delete(pasta, recursive: true);
        }
    }

    [Fact]
    public async Task Excluir_usuario_apaga_perfil_edicoes_e_avaliacoes_mas_nao_o_acervo()
    {
        var s = await SemearAsync("fb-exclui");
        await using var db = banco.CriarContexto();
        await Servico(db).AvaliarAsync(s.UsuarioId, 1, Avaliacao("menos futebol"), default);

        (await new DadosDoTeste(db).ExcluirUsuarioAsync("fb-exclui", default)).Should().BeTrue();
        (await new DadosDoTeste(db).ExcluirUsuarioAsync("fb-exclui", default)).Should().BeFalse();

        db.ChangeTracker.Clear();
        (await db.Usuarios.AnyAsync(u => u.Apelido == "fb-exclui")).Should().BeFalse();
        (await db.Edicoes.AnyAsync(e => e.UsuarioId == s.UsuarioId)).Should().BeFalse();
        (await db.Avaliacoes.AnyAsync(a => a.Edicao!.UsuarioId == s.UsuarioId)).Should().BeFalse();
        (await db.Categorias.AnyAsync(c => c.Slug == "esp-fb-exclui")).Should().BeTrue("o catálogo não é dado pessoal");
    }
}
