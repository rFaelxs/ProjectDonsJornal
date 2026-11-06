using FluentAssertions;
using Jornal.Core.Catalogo;
using Jornal.Core.Ciclo;
using Jornal.Core.Coleta;
using Jornal.Core.Comum;
using Jornal.Core.Geracao;
using Jornal.Core.Perfis;
using Jornal.Core.Recuperacao;
using Jornal.Infrastructure.Ciclo;
using Jornal.Infrastructure.Entrega;
using Jornal.Infrastructure.Geracao;
using Jornal.Infrastructure.Pdf;
using Jornal.Infrastructure.Persistencia;
using Jornal.Infrastructure.Recuperacao;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using static Jornal.Integration.Tests.PerfilServiceTests;

namespace Jornal.Integration.Tests;

/// <summary>
/// O ciclo diário da spec 07 contra o banco real: pauta, redação extrativa, PDF e entrega numa
/// pasta temporária. Coleta e indexação ficam de fora (<c>SemColeta</c>), porque já têm testes
/// próprios.
/// </summary>
[Collection(BancoCollection.Nome)]
public class CicloDiarioTests(BancoFixture banco) : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), $"jornal-edicoes-{Guid.NewGuid():N}");
    private static int _proximoEixo = 960;

    public void Dispose()
    {
        if (Directory.Exists(_pasta)) Directory.Delete(_pasta, recursive: true);
    }

    private sealed class SemColeta : IColetaService, IIndexador
    {
        public Task<ColetaResumo> ColetarAsync(CancellationToken ct) => throw new InvalidOperationException("coleta não deveria rodar");
        public Task<int> IndexarPendentesAsync(CancellationToken ct) => throw new InvalidOperationException("indexação não deveria rodar");
    }

    private sealed class RedatorQueFalha : IRedator
    {
        public Task<EdicaoRascunho> RedigirAsync(PautaDaEdicao pauta, CancellationToken ct) =>
            throw new InvalidOperationException("redator fora do ar");
    }

    private CicloDiarioService Ciclo(JornalDbContext db, IRedator? redator = null)
    {
        var opcoes = new JornalOptions();
        opcoes.Entrega.Pasta = _pasta;
        var o = Options.Create(opcoes);
        var semColeta = new SemColeta();

        return new CicloDiarioService(db, semColeta, semColeta,
            new Recuperador(db, new BuscaVetorial(db), o, NullLogger<Recuperador>.Instance),
            redator ?? new RedatorExtrativo(),
            new Diagramador(new RenderizadorPdf(), o),
            new EntregaEmPasta(o), o, TimeProvider.System, NullLogger<CicloDiarioService>.Instance);
    }

    /// <summary>Um usuário com um tema específico e notícias do tema nos instantes pedidos.</summary>
    private async Task<Guid> SemearAsync(string apelido, params DateTimeOffset[] publicacoes)
    {
        var eixo = Interlocked.Add(ref _proximoEixo, 2) - 2;
        await using var db = banco.CriarContexto();

        var categoria = new Categoria { Slug = $"cat-{apelido}", Nome = $"Categoria {apelido}", Descricao = "Teste.", Embedding = Eixo(eixo) };
        var feed = new Feed { Categoria = categoria, NomeVeiculo = "Veículo Teste", Url = $"https://exemplo.test/{apelido}.xml", Ativo = true };
        db.Feeds.Add(feed);

        for (var i = 0; i < publicacoes.Length; i++)
        {
            var item = new Item
            {
                Feed = feed, Categoria = categoria, Fonte = "Veículo Teste",
                Titulo = $"Notícia {i + 1} do tema de {apelido}",
                Resumo = "Resumo curto da notícia de teste, com uma frase só.",
                Link = $"https://exemplo.test/{apelido}/{i}", LinkHash = Guid.NewGuid().ToString("N"),
                PublicadoEm = publicacoes[i], ColetadoEm = publicacoes[i]
            };
            item.Trechos.Add(new Trecho
            {
                Texto = $"{item.Titulo}. {item.Resumo}", Embedding = Mistura(eixo, eixo + 1, 0.9),
                PublicadoEm = publicacoes[i], Categoria = categoria, Fonte = item.Fonte
            });
            db.Itens.Add(item);
        }

        var usuario = new Usuario { Apelido = apelido, ConsentimentoEm = DateTimeOffset.UtcNow, CriadoEm = DateTimeOffset.UtcNow };
        var perfil = new Perfil { Usuario = usuario };
        perfil.Categorias.Add(new PerfilCategoria { Categoria = categoria });
        perfil.Temas.Add(new TemaPerfil { Tipo = TipoTema.Especifico, Texto = $"tema de {apelido}", Prioridade = 5, Embedding = Eixo(eixo), ValidoAPartirDaEdicao = 1 });
        db.Perfis.Add(perfil);

        await db.SaveChangesAsync();
        return usuario.Id;
    }

    [Fact]
    public async Task Gera_a_edicao_pronta_com_pdf_entregue_e_fontes_rastreaveis()
    {
        var agora = DateTimeOffset.UtcNow;
        var usuario = await SemearAsync("ciclo-ok", agora.AddHours(-2));
        await using var db = banco.CriarContexto();

        var resultado = await Ciclo(db).ExecutarAsync(new PedidoDeCiclo(usuario, agora, SemColeta: true), default);

        resultado.Sucesso.Should().BeTrue(resultado.Erro);
        db.ChangeTracker.Clear();
        var edicao = await db.Edicoes.Include(e => e.Materias).ThenInclude(m => m.Fontes).SingleAsync(e => e.UsuarioId == usuario);

        edicao.Status.Should().Be(StatusEdicao.Pronta);
        edicao.Numero.Should().Be(1);
        edicao.Paginas.Should().Be(1);
        edicao.PdfCaminho.Should().EndWith($"-n1.pdf");
        File.Exists(Path.Combine(_pasta, "ciclo-ok", Path.GetFileName(edicao.PdfCaminho!))).Should().BeTrue();
        File.Exists(Path.Combine(_pasta, "ciclo-ok", "ultima.pdf")).Should().BeTrue();
        edicao.Materias.Where(MontadorDeEdicao.Publicada).Should().NotBeEmpty()
            .And.OnlyContain(m => m.Fontes.Any(f => f.Papel == PapelFonte.Base));

        var ciclo = await db.CiclosExecucao.SingleAsync(c => c.Id == resultado.CicloId);
        ciclo.Status.Should().Be(StatusCiclo.Ok);
        ciclo.EdicaoId.Should().Be(edicao.Id);
    }

    [Fact]
    public async Task CA_07_4_nao_gera_duas_edicoes_no_mesmo_dia_e_refazer_mantem_o_numero()
    {
        var agora = DateTimeOffset.UtcNow;
        var usuario = await SemearAsync("ciclo-dia", agora.AddHours(-2));
        await using var db = banco.CriarContexto();
        var ciclo = Ciclo(db);

        (await ciclo.ExecutarAsync(new PedidoDeCiclo(usuario, agora, SemColeta: true), default)).Sucesso.Should().BeTrue();

        var deNovo = () => ciclo.ExecutarAsync(new PedidoDeCiclo(usuario, agora.AddMinutes(5), SemColeta: true), default);
        (await deNovo.Should().ThrowAsync<RegraNegocioException>()).Which.Regra.Should().Be("CA-07.4");

        (await ciclo.ExecutarAsync(new PedidoDeCiclo(usuario, agora.AddMinutes(5), SemColeta: true, Refazer: true), default))
            .Sucesso.Should().BeTrue();

        db.ChangeTracker.Clear();
        (await db.Edicoes.Where(e => e.UsuarioId == usuario).Select(e => e.Numero).ToListAsync()).Should().Equal(1);
    }

    [Fact]
    public async Task CA_07_3_falha_registra_o_erro_e_a_entrega_mostra_a_ultima_edicao_pronta()
    {
        var agora = DateTimeOffset.UtcNow;
        var ontem = agora.AddDays(-1);
        var usuario = await SemearAsync("ciclo-falha", agora.AddHours(-2), ontem.AddHours(-2));

        await using (var dbOntem = banco.CriarContexto())
            (await Ciclo(dbOntem).ExecutarAsync(new PedidoDeCiclo(usuario, ontem, SemColeta: true), default))
                .Sucesso.Should().BeTrue();

        await using var db = banco.CriarContexto();
        var resultado = await Ciclo(db, new RedatorQueFalha()).ExecutarAsync(new PedidoDeCiclo(usuario, agora, SemColeta: true), default);

        resultado.Sucesso.Should().BeFalse();
        resultado.Erro.Should().Contain("redator fora do ar");

        db.ChangeTracker.Clear();
        var deHoje = await db.Edicoes.SingleAsync(e => e.UsuarioId == usuario && e.Numero == 2);
        deHoje.Status.Should().Be(StatusEdicao.Falhou);
        deHoje.PdfCaminho.Should().BeNull();

        var ciclo = await db.CiclosExecucao.SingleAsync(c => c.Id == resultado.CicloId);
        ciclo.Status.Should().Be(StatusCiclo.Falhou);
        ciclo.Erro.Should().StartWith("Geracao");

        var ultima = await new EdicoesService(db).UltimaProntaAsync(usuario, default);
        ultima!.Numero.Should().Be(1, "RN09: a entrega volta para a última edição pronta");
    }

    [Fact]
    public async Task Sem_material_na_janela_o_ciclo_falha_com_motivo_proprio()
    {
        var agora = DateTimeOffset.UtcNow;
        var usuario = await SemearAsync("ciclo-vazio", agora.AddDays(-5));
        await using var db = banco.CriarContexto();

        var resultado = await Ciclo(db).ExecutarAsync(new PedidoDeCiclo(usuario, agora, SemColeta: true), default);

        resultado.Sucesso.Should().BeFalse();
        resultado.Erro.Should().Be(CicloDiarioService.SemMaterial);
    }
}
