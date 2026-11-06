using FluentAssertions;
using Jornal.Core.Catalogo;
using Jornal.Core.Comum;
using Jornal.Core.Feedback;
using Jornal.Core.Geracao;
using Jornal.Core.Perfis;

namespace Jornal.Core.Tests;

/// <summary>
/// Os enums do domínio precisam cobrir exatamente os valores escritos na spec 01. Se alguém
/// renomear um membro, o banco passa a gravar outra string e o histórico fica inconsistente —
/// este teste trava isso.
/// </summary>
public class ContratoDoDominioTests
{
    [Theory]
    [InlineData(typeof(FormatoFeed), "Rss,Atom,Invalido")]
    [InlineData(typeof(TipoTema), "Especifico,Auxiliar,Geral")]
    [InlineData(typeof(Profundidade), "Breve,Normal,Detalhada")]
    [InlineData(typeof(StatusEdicao), "Gerando,Pronta,Falhou")]
    [InlineData(typeof(TipoMateria), "Principal,Normal,Sugestao")]
    [InlineData(typeof(PapelFonte), "Base,Relacionado")]
    [InlineData(typeof(RespostaSugestao), "Pendente,Aceito,Recusado")]
    [InlineData(typeof(TipoAjuste),
        "AdicionarTema,RemoverTema,MudarPrioridade,MudarProfundidade,TrocarCategoria")]
    [InlineData(typeof(StatusAjuste), "Proposto,Confirmado,Rejeitado")]
    public void Enum_tem_exatamente_os_membros_da_spec(Type tipo, string esperados)
    {
        Enum.GetNames(tipo).Should().BeEquivalentTo(esperados.Split(','));
    }

    [Fact]
    public void RegraNegocioException_carrega_o_id_da_regra()
    {
        var ex = new RegraNegocioException("RN07");

        ex.Regra.Should().Be("RN07");
        ex.Message.Should().Contain("RN07");
    }

    [Fact]
    public void Score_do_assunto_e_prioridade_vezes_relevancia()
    {
        var assunto = new Recuperacao.Assunto(
            Secao: "Tecnologia e IA",
            Tipo: TipoMateria.Normal,
            TemaPerfilId: Guid.NewGuid(),
            CategoriaId: null,
            Relevancia: 0.8,
            Prioridade: 5,
            Profundidade: Profundidade.Normal,
            Base: [],
            Relacionados: []);

        assunto.Score.Should().BeApproximately(4.0, 1e-9);
    }
}
