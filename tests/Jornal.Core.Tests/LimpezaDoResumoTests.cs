using FluentAssertions;
using Jornal.Core.Coleta;

namespace Jornal.Core.Tests;

/// <summary>
/// Ruído que o feed traz junto com a notícia (conferência do CA-06.6). Os casos seguem o formato
/// real de cada veículo no acervo, com o conteúdo encurtado.
/// </summary>
public class LimpezaDoResumoTests
{
    [Theory]
    [InlineData(
        "Confira os dois modelos lado a lado. O post Galaxy S26 FE x iPhone 17e: dois baratos apareceu primeiro em Olhar Digital .",
        "Confira os dois modelos lado a lado.")]
    [InlineData(
        "Raphinha brilhou, e Gordon fechou […] O post Barcelona atropela Alavés e retoma a ponta apareceu primeiro em Gazeta Esportiva .",
        "Raphinha brilhou, e Gordon fechou […]")]
    [InlineData(
        "O post do ministro gerou reação. A pasta respondeu. O post Ministro rebate críticas apareceu primeiro em Portal Alfa .",
        "O post do ministro gerou reação. A pasta respondeu.")]
    [InlineData(
        "The company cut jobs. The post Startup cuts jobs appeared first on TechSite.",
        "The company cut jobs.")]
    public void Rodape_do_wordpress_sai(string resumo, string esperado) =>
        LimpezaDoResumo.Limpar(resumo).Should().Be(esperado);

    [Theory]
    [InlineData(
        "A operação foi avaliada em 80 milhões de euros. 🗒️ Tem alguma sugestão de reportagem? Mande para o g1",
        "A operação foi avaliada em 80 milhões de euros.")]
    [InlineData(
        "O Ibope mediu a queda. 🗒️Tem alguma sugestão de reportagem? Envie para o g1 O índice voltou a subir.",
        "O Ibope mediu a queda. O índice voltou a subir.")]
    [InlineData(
        "Veja abaixo as reclamações: Initial plugin text Initial plugin text Initial plugin text",
        "Veja abaixo as reclamações:")]
    [InlineData(
        "Os times já estão rebaixados. O ge acompanha tudo em Tempo Real - clique aqui. O Londrina caiu antes.",
        "Os times já estão rebaixados. O Londrina caiu antes.")]
    [InlineData(
        "O jogo é às 21h30. O ge acompanha todos os lances em Tempo Real — clique aqui para seguir. A escalação sai às 20h.",
        "O jogo é às 21h30. A escalação sai às 20h.")]
    [InlineData(
        "O jogo é às 12h. Tempo Real: o ge acompanha todos os lances da partida (clique aqui para acessar). Transmissão: Sportv.",
        "O jogo é às 12h. Transmissão: Sportv.")]
    public void Rodape_do_portal_sai(string resumo, string esperado) =>
        LimpezaDoResumo.Limpar(resumo).Should().Be(esperado);

    [Theory]
    [InlineData(
        "O lateral cumpriu suspensão. ✅ Clique aqui e siga o canal do ge Vila Nova no WhatsApp!",
        "O lateral cumpriu suspensão.")]
    [InlineData(
        "Athletico leva virada 🗞️ Mais notícias do Athletico ✅ Clique aqui e siga o canal ge Athletico no WhatsApp 🔍 Adicione o ge nas suas fontes favoritas do Google O goleiro voltou a treinar.",
        "Athletico leva virada O goleiro voltou a treinar.")]
    [InlineData(
        "O hacker deixou uma mensagem. + Siga o canal ge São Paulo no WhatsApp O clube tirou o site do ar.",
        "O hacker deixou uma mensagem. O clube tirou o site do ar.")]
    [InlineData(
        "Vitória garante a permanência. 📲 Tudo sobre o Ceará direto no seu WhatsApp. Clique aqui! O Ceará depende de si.",
        "Vitória garante a permanência. O Ceará depende de si.")]
    [InlineData(
        "O técnico renovou. 🗞️ Leia mais notícias do Botafogo 🎧 Ouça o podcast ge Botafogo 🎧 Assista: tudo sobre o Botafogo no ge, na Globo e no sportv",
        "O técnico renovou.")]
    [InlineData(
        "O relógio tem versão com LTE. 📱 Veja as melhores promoções de hoje no WhatsApp do CT Ofertas O modelo chegou em 2025.",
        "O relógio tem versão com LTE. O modelo chegou em 2025.")]
    [InlineData(
        "Alerrandro fala sobre o novo momento. + O ge está no WhatsApp!",
        "Alerrandro fala sobre o novo momento.")]
    [InlineData(
        "O time goleou em casa. + Tudo sobre o Tricolor Veja mais notícias da região no ge.globo/ribeirao",
        "O time goleou em casa.")]
    [InlineData(
        "A prova tem transmissão da TV Globo. Acesse o canal de automobilismo do ge no WhatsApp O GP será no domingo.",
        "A prova tem transmissão da TV Globo. O GP será no domingo.")]
    [InlineData(
        "O jogo é no sábado. Receba notícias do Criciúma no canal do ge no WhatsApp O elenco se reapresenta hoje.",
        "O jogo é no sábado. O elenco se reapresenta hoje.")]
    [InlineData(
        "O meia se despediu do clube. + ge Ponte Preta tem canal no WhatsApp; clique aqui para seguir! Ele fez 200 jogos.",
        "O meia se despediu do clube. Ele fez 200 jogos.")]
    [InlineData(
        "O time divulgou os bastidores. + Alô, torcida tricolor! O ge Grêmio está no WhatsApp! O peruano foi decisivo.",
        "O time divulgou os bastidores. O peruano foi decisivo.")]
    [InlineData(
        "O jogo é às 16h. O ge mostra todos os lances em Tempo Real – clique aqui para acompanhar. O Avaí não vence há três jogos.",
        "O jogo é às 16h. O Avaí não vence há três jogos.")]
    public void Chamada_para_canal_ou_rede_sai(string resumo, string esperado) =>
        LimpezaDoResumo.Limpar(resumo).Should().Be(esperado);

    [Theory]
    [InlineData("Siga o sorteio dos confrontos do Paulistão 2027. A federação define os grupos.")]
    [InlineData("O WhatsApp começou a liberar uma ferramenta que expande fotos.")]
    [InlineData("Clique aqui não aparece. O app ganhou um botão novo no Instagram.")]
    [InlineData("Funcionários disseram à Reuters, sem dar detalhes, que a empresa vai cortar cargos.")]
    [InlineData("Documentos do Arquivo Nacional mostram a negociação de 1975.")]
    [InlineData("O ministro disse à Reuters O texto segue sem pontuação.")]
    [InlineData("Unifacisa vence por 71 a 63 pela 7ª rodada do NBB 2026/2027 Unifacisa e Corinthians jogam pela rodada do Novo Basquete Brasil (NBB) 2026/2027. As equipes vêm de vitória.")]
    [InlineData("Segundo a Reuters A empresa vai recorrer.")]
    [InlineData("O índice subiu 1,2% | O dólar caiu 0,3%.")]
    public void Texto_da_noticia_fica(string resumo) =>
        LimpezaDoResumo.Limpar(resumo).Should().Be(resumo);

    [Theory]
    [InlineData(
        "Os dois times já estão rebaixados. América-MG 1 x 0 Cuiabá | Melhores momentos | 35ª rodada | Brasileirão Série B O Londrina caiu na rodada anterior.",
        "Os dois times já estão rebaixados. O Londrina caiu na rodada anterior.")]
    [InlineData(
        "Flamengo confirma quarta vitória seguida no NBB. Brasília 87 X 91 Flamengo | Melhores momentos | 5ª rodada | NBB 2026/2027 O Brasília até esboçou uma reação.",
        "Flamengo confirma quarta vitória seguida no NBB. O Brasília até esboçou uma reação.")]
    [InlineData(
        "Antonelli admite tensão: \"Não me sinto relaxado\". Classificação do GP do México | Melhores momentos | Fórmula 1 2026 Kimi Antonelli vai largar em quarto.",
        "Antonelli admite tensão: \"Não me sinto relaxado\". Kimi Antonelli vai largar em quarto.")]
    [InlineData(
        "O clássico abre a série. Joinville 4 x 2 Jaraguá | Gols | Semifinal do Catarinense de Futsal - Vídeo: NSC Esportes O Joinville saiu na frente.",
        "O clássico abre a série. O Joinville saiu na frente.")]
    [InlineData(
        "Brasil 1 x 3 Nigéria | Copa do Mundo Feminina Sub-17 | Gols | Semifinal Coreia do Norte e Brasil disputam o terceiro lugar.",
        "Coreia do Norte e Brasil disputam o terceiro lugar.")]
    [InlineData(
        "Operário-PR 3 x 2 Sport | Melhores momentos | 37 ª rodada | Série B 2026 A derrota deixou o Sport longe do acesso.",
        "A derrota deixou o Sport longe do acesso.")]
    [InlineData(
        "Fluminense 2 x 3 Osasco | Melhores momentos | 4ª rodada | Superliga Feminina 26/27 O Osasco chegou à quarta vitória.",
        "O Osasco chegou à quarta vitória.")]
    [InlineData(
        "Bragantino 2 x 3 Ferroviária | Melhores momentos | Copa do Brasil Feminina A equipe vive uma pausa.",
        "A equipe vive uma pausa.")]
    [InlineData(
        "Osasco 3 x 0 Londrina | Melhores Momentos | 3ª rodada | Superliga feminina de vôlei Londrina e Flamengo se enfrentam hoje.",
        "Londrina e Flamengo se enfrentam hoje.")]
    [InlineData(
        "Sport perde e segue em crise. Sport 2 x 3 Operário | Melhores momentos | 36ª rodada | Copa do Nordeste Raí foi o pior em campo.",
        "Sport perde e segue em crise. Copa do Nordeste Raí foi o pior em campo.")]
    public void Nome_de_video_sai(string resumo, string esperado) =>
        LimpezaDoResumo.Limpar(resumo).Should().Be(esperado);

    [Fact]
    public void Melhores_momentos_sem_rotulo_inteiro_tambem_sai()
    {
        var limpo = LimpezaDoResumo.Limpar("O time venceu fora Avaí 2 x 1 São Bernardo | Melhores momentos e subiu na tabela.");

        limpo.Should().NotContain("Melhores momentos");
    }

    [Theory]
    [InlineData(
        "Agentes do IBGE Reprodução O Instituto descontou dos salários os dias de greve.",
        "O Instituto descontou dos salários os dias de greve.")]
    [InlineData(
        "A primeira-ministra do Japão, Sanae Takaichi, discursa durante uma coletiva em Tóquio, Japão Kiyoshi Ota/Pool Photo via AP, Arquivo O Japão anunciou nesta sexta-feira (6) um pacote emergencial.",
        "O Japão anunciou nesta sexta-feira (6) um pacote emergencial.")]
    [InlineData(
        "Ford F-150 na versão Lariat. Divulgação / Ford A Ford anunciou um recall da picape.",
        "A Ford anunciou um recall da picape.")]
    [InlineData(
        "Polícia mapeou o prejuízo das transferências Bruno Peres/Agência Brasil/Arquivo Usuários tiveram dificuldades com o PIX.",
        "Usuários tiveram dificuldades com o PIX.")]
    [InlineData(
        "Meta quer levantar US$ 35 bilhões para a IA. Jornal Nacional/ Reprodução A Meta planeja uma oferta de ações.",
        "A Meta planeja uma oferta de ações.")]
    [InlineData(
        "Bortoleto em ação durante treino na Austrália Mark Peterson/Reuters A Fórmula 1 é um laboratório de engenharia.",
        "A Fórmula 1 é um laboratório de engenharia.")]
    [InlineData(
        "Anthropic Reuters A Anthropic registrou prejuízo no semestre.",
        "A Anthropic registrou prejuízo no semestre.")]
    [InlineData(
        "IBGE Tocantins Helena Pontes/Agência IBGE Notícias As inscrições começam nesta sexta-feira (6).",
        "As inscrições começam nesta sexta-feira (6).")]
    [InlineData(
        "Imagem ilustrativa de uma codorna no Cerrado. Luíz Alberto dos Santos/ Arquivo Pessoal Quem pretende criar codornas pode consultar a cartilha.",
        "Quem pretende criar codornas pode consultar a cartilha.")]
    [InlineData(
        "Elon Musk , CEO da Tesla e da SpaceX REUTERS/Kylie Cooper A SpaceX informou que a receita dobrou.",
        "A SpaceX informou que a receita dobrou.")]
    [InlineData(
        "Elon Musk , CEO da Tesla e da SpaceX REUTERS/Kylie Cooper SpaceX informou que a receita dobrou.",
        "SpaceX informou que a receita dobrou.")]
    public void Legenda_e_credito_da_foto_de_abertura_saem(string resumo, string esperado) =>
        LimpezaDoResumo.Limpar(resumo).Should().Be(esperado);

    [Fact]
    public void Credito_sem_barra_no_meio_do_resumo_fica()
    {
        const string resumo = "O banco anunciou o resultado. Depois, a ação subiu. O presidente falou à imprensa Reprodução O texto segue.";

        LimpezaDoResumo.Limpar(resumo).Should().Be(resumo);
    }

    [Theory]
    [InlineData(
        "O time perdeu por 76 a 40 em Goiânia. ABMAC, time acreano de basquete master 30+ Divulgação/ABMAC Com dificuldades desde o início, a equipe ficou para trás.",
        "O time perdeu por 76 a 40 em Goiânia. Com dificuldades desde o início, a equipe ficou para trás.")]
    [InlineData(
        "O meia chega para a reta final. Henrique Medeiros teve passagem pelo Bahia Felipe Oliveira / EC Bahia / Divulgação Henrique disputa posição no meio.",
        "O meia chega para a reta final. Henrique disputa posição no meio.")]
    public void Legenda_com_credito_de_barra_no_meio_sai(string resumo, string esperado) =>
        LimpezaDoResumo.Limpar(resumo).Should().Be(esperado);

    [Fact]
    public void Resumo_da_coleta_ja_sai_limpo()
    {
        const string bruto = "<img src=\"x.jpg\" /><br /> Agentes do IBGE Reprodução <br />O Instituto descontou os dias de greve.<br />🗒️ Tem alguma sugestão de reportagem? Mande para o g1";

        NormalizadorItem.Resumo(bruto).Should().Be("O Instituto descontou os dias de greve.");
    }

    [Fact]
    public void Limpar_duas_vezes_da_o_mesmo_texto()
    {
        const string resumo = "Os times já estão rebaixados. América-MG 1 x 0 Cuiabá | Melhores momentos | 35ª rodada | Brasileirão Série B O Londrina caiu. ✅ Clique aqui e siga o canal do ge no WhatsApp!";

        var uma = LimpezaDoResumo.Limpar(resumo);

        LimpezaDoResumo.Limpar(uma).Should().Be(uma);
    }
}
