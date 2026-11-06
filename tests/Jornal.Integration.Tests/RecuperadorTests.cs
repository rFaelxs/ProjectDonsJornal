using FluentAssertions;
using Jornal.Core.Catalogo;
using Jornal.Core.Coleta;
using Jornal.Core.Comum;
using Jornal.Core.Perfis;
using Jornal.Core.Recuperacao;
using Jornal.Infrastructure.Recuperacao;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using static Jornal.Integration.Tests.PerfilServiceTests;

namespace Jornal.Integration.Tests;

/// <summary>
/// Spec 05 de ponta a ponta: SQL vetorial real, montador e relacionados. Os vetores usam eixos
/// altos (900+), longe dos usados pelos outros testes do mesmo banco.
/// </summary>
[Collection(BancoCollection.Nome)]
public class RecuperadorTests(BancoFixture banco)
{
    private static readonly IOptions<JornalOptions> Opcoes = Options.Create(new JornalOptions());

    private const int Tema = 900, Base = 901, Contexto = 902;

    [Fact]
    public async Task CA_05_3_e_CA_05_4_janela_da_base_e_dos_relacionados()
    {
        var agora = DateTimeOffset.UtcNow;
        await using var db = banco.CriarContexto();

        var categoria = new Categoria { Slug = "cat-recuperador", Nome = "Recuperador", Descricao = "Teste.", Embedding = Eixo(Tema) };
        var feed = new Feed { Categoria = categoria, NomeVeiculo = "Fonte A", Url = "https://exemplo.test/recuperador.xml", Ativo = true };
        db.Feeds.Add(feed);

        var vetorDaNoticia = Mistura(Tema, Base, 0.9);
        var vetorDeContexto = Mistura(Tema, Contexto, 0.82);

        var hoje = Item(feed, categoria, "hoje", agora.AddHours(-2), vetorDaNoticia);
        var ontemDemais = Item(feed, categoria, "25 horas", agora.AddHours(-25), vetorDaNoticia);
        var dezDias = Item(feed, categoria, "10 dias", agora.AddDays(-10), vetorDeContexto);
        var quarentaDias = Item(feed, categoria, "40 dias", agora.AddDays(-40), vetorDeContexto);
        db.Itens.AddRange(hoje, ontemDemais, dezDias, quarentaDias);

        var usuario = new Usuario { Apelido = "recuperador", ConsentimentoEm = agora, CriadoEm = agora };
        var perfil = new Perfil { Usuario = usuario };
        perfil.Categorias.Add(new PerfilCategoria { Categoria = categoria, Prioridade = 3 });
        perfil.Temas.Add(new TemaPerfil
        {
            Tipo = TipoTema.Especifico, Texto = "tema do teste", Prioridade = 5,
            Embedding = Eixo(Tema), ValidoAPartirDaEdicao = 1
        });
        perfil.Temas.Add(new TemaPerfil
        {
            Tipo = TipoTema.Especifico, Texto = "tema da próxima edição", Prioridade = 5,
            Embedding = Eixo(Tema), ValidoAPartirDaEdicao = 2
        });
        db.Perfis.Add(perfil);
        await db.SaveChangesAsync();

        var recuperador = new Recuperador(db, new BuscaVetorial(db), Opcoes, NullLogger<Recuperador>.Instance);
        var pauta = await recuperador.MontarPautaAsync(perfil, agora, default);

        var principal = pauta.Assuntos.Should().ContainSingle().Subject;
        principal.Tipo.Should().Be(TipoMateria.Principal);
        principal.Base.Select(b => b.ItemId).Should().Equal(hoje.Id);
        principal.Relacionados.Select(r => r.ItemId).Should().Equal(dezDias.Id);
        principal.Relacionados.Should().NotContain(r => r.ItemId == ontemDemais.Id || r.ItemId == quarentaDias.Id);
        principal.Base.Concat(principal.Relacionados).Select(t => t.RefPrompt).Should().Equal("t_1", "t_2");

        pauta.Omitidos.Should().ContainSingle(o => o.Texto == "Recuperador")
            .Which.Motivo.Should().Be(MotivosOmissao.AgrupadoEmOutroTema);
        pauta.Omitidos.Should().NotContain(o => o.Texto == "tema da próxima edição",
            "RN10: tema que vale a partir da edição 2 nem entra na edição 1");
    }

    private static Item Item(Feed feed, Categoria categoria, string titulo, DateTimeOffset publicado, float[] vetor)
    {
        var item = new Item
        {
            Feed = feed,
            Categoria = categoria,
            Fonte = feed.NomeVeiculo,
            Titulo = titulo,
            Resumo = $"Resumo {titulo}.",
            Link = $"https://exemplo.test/recuperador/{Guid.NewGuid()}",
            LinkHash = Guid.NewGuid().ToString("N"),
            PublicadoEm = publicado,
            ColetadoEm = publicado
        };
        item.Trechos.Add(new Trecho
        {
            Texto = $"{titulo}. Resumo {titulo}.",
            Embedding = vetor,
            PublicadoEm = publicado,
            Categoria = categoria,
            Fonte = feed.NomeVeiculo
        });
        return item;
    }
}
