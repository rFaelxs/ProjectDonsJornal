using FluentAssertions;
using Jornal.Core.Comum;

namespace Jornal.Core.Tests;

public class LadoALadoTests
{
    [Fact]
    public void Quebra_em_palavras_inteiras_dentro_da_largura()
    {
        var linhas = LadoALado.Quebrar("um dois três quatro cinco seis", 12);

        linhas.Should().Equal("um dois três", "quatro cinco", "seis");
        linhas.Should().OnlyContain(l => l.Length <= 12);
    }

    [Fact]
    public void Palavra_maior_que_a_largura_fica_inteira_e_paragrafos_sao_preservados()
    {
        LadoALado.Quebrar("anticonstitucionalissimamente\nfim", 10)
            .Should().Equal("anticonstitucionalissimamente", "fim");
    }

    [Fact]
    public void Colunas_alinha_os_dois_lados_mesmo_com_tamanhos_diferentes()
    {
        var texto = LadoALado.Colunas("SEM", "uma resposta curta", "COM", "uma resposta bem mais longa que precisa quebrar em várias linhas", largura: 20);

        var linhas = texto.Split('\n');
        linhas.Should().HaveCountGreaterThan(3);
        linhas.Should().OnlyContain(l => l.Contains(" │ "));
        linhas[0].Should().StartWith("SEM").And.Contain("│ COM");
        linhas.Select(l => l.IndexOf('│')).Distinct().Should().ContainSingle("a coluna da direita começa sempre no mesmo ponto");
    }
}
