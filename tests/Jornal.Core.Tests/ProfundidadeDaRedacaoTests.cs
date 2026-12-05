using FluentAssertions;
using Jornal.Core.Comum;
using Jornal.Core.Geracao;

namespace Jornal.Core.Tests;

/// <summary>
/// Base curta vira matéria breve (conferência do CA-06.6): sem texto para resumir, o modelo
/// completava com o que não estava nos trechos.
/// </summary>
public class ProfundidadeDaRedacaoTests
{
    private const string Curto = "Fabricante agora prioriza data centers depois de a IA impulsionar a receita do trimestre.";

    private static readonly string Longo = string.Join(' ', Enumerable.Repeat(
        "O Japão apresentou um pacote emergencial de cibersegurança que prevê equipes de resposta.", 4));

    [Fact]
    public void Base_com_texto_mantem_a_profundidade_do_perfil()
    {
        var assunto = GeracaoTests.Assunto("Tecnologia e IA", TipoMateria.Normal, 0.8,
            GeracaoTests.Trecho("t_1", "Japão lança pacote de cibersegurança", Longo));

        ProfundidadeDaRedacao.De(assunto).Should().Be(Profundidade.Normal);
    }

    [Fact]
    public void Base_so_com_manchete_e_uma_frase_vira_breve()
    {
        var assunto = GeracaoTests.Assunto("Tecnologia e IA", TipoMateria.Normal, 0.8,
            GeracaoTests.Trecho("t_1", "AMD foca em data centers", Curto));

        ProfundidadeDaRedacao.De(assunto).Should().Be(Profundidade.Breve);
    }

    [Fact]
    public void Duas_fontes_curtas_somam()
    {
        var assunto = GeracaoTests.Assunto("Tecnologia e IA", TipoMateria.Normal, 0.8,
            GeracaoTests.Trecho("t_1", "AMD foca em data centers", Curto + " " + Curto),
            GeracaoTests.Trecho("t_2", "AMD muda prioridade", Curto + " " + Curto));

        ProfundidadeDaRedacao.De(assunto).Should().Be(Profundidade.Normal);
    }

    [Fact]
    public void A_manchete_nao_conta_como_texto()
    {
        var manchete = string.Join(' ', Enumerable.Repeat("Manchete comprida sobre o mesmo assunto", 8));
        var trecho = GeracaoTests.Trecho("t_1", manchete, Curto);

        ProfundidadeDaRedacao.ConteudoAlemDaManchete([trecho]).Should().Be(Curto.Length);
    }

    [Fact]
    public void Sugestao_e_sempre_breve()
    {
        var assunto = GeracaoTests.Assunto("Talvez você goste", TipoMateria.Sugestao, 0.8,
            GeracaoTests.Trecho("t_1", "Japão lança pacote de cibersegurança", Longo));

        ProfundidadeDaRedacao.De(assunto).Should().Be(Profundidade.Breve);
    }
}

/// <summary>A matéria conta o fato; não fala da fonte (conferência do CA-06.6, rodada 4).</summary>
public class MateriaQueFalaDaFonteTests
{
    [Theory]
    [InlineData("A matéria indica que, a partir da LOA, já foram publicados editais.", "a materia indica")]
    [InlineData("Segundo o texto, o dólar caiu.", "segundo o texto")]
    [InlineData("Segundo a matéria, a empresa vai cortar cargos.", "segundo a materia")]
    [InlineData("O artigo indica vagas previstas nas áreas de segurança e saúde.", "o artigo indica")]
    public void Expressao_sobre_a_fonte_e_recusada(string texto, string esperada) =>
        ValidadorDeMateria.FalaDoTrecho(texto).Should().Be(esperada);

    [Theory]
    [InlineData("As obras no trecho da BR-116 terminam em outubro.")]
    [InlineData("A LOA prevê recursos para concursos, sem número de vagas.")]
    [InlineData("A matéria-prima subiu 3% no trimestre.")]
    [InlineData("A matéria segue para o Senado depois da votação.")]
    [InlineData("O artigo 37 da Constituição diz que o cargo efetivo exige concurso.")]
    public void Texto_que_conta_o_fato_passa(string texto) =>
        ValidadorDeMateria.FalaDoTrecho(texto).Should().BeNull();
}
