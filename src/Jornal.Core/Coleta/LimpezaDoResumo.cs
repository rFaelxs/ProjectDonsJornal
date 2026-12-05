using System.Text.RegularExpressions;

namespace Jornal.Core.Coleta;

/// <summary>
/// Tira do resumo o que o feed traz junto com a notícia e não é notícia: legenda e crédito da foto
/// de abertura, nome de vídeo, chamadas para WhatsApp e redes, e rodapés como "O post … apareceu
/// primeiro em". Na conferência do CA-06.6, esse ruído virou fato: a legenda de uma foto de arquivo
/// virou anúncio em coletiva, e o "Melhores momentos" do vídeo virou avaliação do jogo.
///
/// Trabalha sobre o texto já sem HTML e com os espaços colapsados. Assim a mesma função serve na
/// coleta e para limpar o acervo que já existe (<c>jornal limpar-acervo</c>). Na dúvida, deixa o
/// texto como está: apagar uma frase da notícia é pior do que manter uma chamada.
/// </summary>
public static partial class LimpezaDoResumo
{
    private const string Emoji = @"(?:\p{Cs}{2}|\p{So})\uFE0F?";

    /// <summary>Créditos que aparecem sozinhos depois da legenda: "Divulgação", "Reuters".</summary>
    private const string CreditoForte =
        "Divulgação|Reprodução|Arquivo [Pp]essoal|Foto de arquivo|Ilustração|Reuters|REUTERS|AFP|AP Photo|" +
        "Pool Photo via AP|Getty Images|Agência Brasil|Agência Senado|Agência Câmara|Agência Estado|" +
        "Folhapress|Estadão Conteúdo|Unsplash|Freepik|Pexels|Shutterstock|iStock|AGIF";

    /// <summary>Créditos que só valem junto de um nome: "Bruno Peres/Agência Brasil/Arquivo".</summary>
    private const string CreditoFraco = "Arquivo|AP|EFE|Bloomberg|Canva";

    /// <summary>Nome de fotógrafo ou agência: só letras, para "(NBB) 2026/2027" não virar crédito.</summary>
    private const string NomeDoCredito = @"\p{Lu}[\p{L}'’.&_-]*(?:\s(?:(?:de|da|do|dos|das|via)\s)?\p{L}[\p{L}'’.&_-]*){0,3}";

    /// <summary>
    /// Palavra que abre a frase seguinte e por isso não continua o nome do fotógrafo:
    /// "REUTERS/Kylie Cooper A SpaceX…" termina em "Cooper".
    /// </summary>
    private const string AberturaDeFrase =
        "A|O|As|Os|Em|No|Na|Nos|Nas|De|Do|Da|Um|Uma|Para|Por|Com|Segundo|Após|Ao|Aos|E|É|Se|Mas|" +
        "Nesta|Neste|Nessa|Nesse|Desde|Durante|Quando|Como|Ele|Ela|Eles|Elas|Este|Esta|Esse|Essa";

    /// <summary>O que vem depois da barra no crédito: "Divulgação/Fafs", "REUTERS/Kylie Cooper".</summary>
    private const string NomeDepoisDaBarra = $@"\p{{L}}[\p{{L}}'’.&_-]*(?:\s(?!(?:{AberturaDeFrase})\b)\p{{Lu}}[\p{{L}}'’.&_-]*){{0,2}}";

    private const string Credito =
        $@"(?:(?:{NomeDoCredito}\s?/\s?)*(?:{CreditoForte})|(?:{NomeDoCredito}\s?/\s?)+(?:{CreditoFraco}))" +
        $@"(?:\s?[/,]\s?(?:{CreditoForte}|{CreditoFraco}|{NomeDepoisDaBarra}))*";

    /// <summary>
    /// Na abertura do g1, o crédito também vem só com nomes: "Helena Pontes/Agência IBGE Notícias".
    /// </summary>
    private const string CreditoDeAbertura = $@"(?:{Credito}|{NomeDoCredito}\s?/\s?{NomeDepoisDaBarra})";

    /// <summary>
    /// Crédito não vem depois de preposição ou artigo: "disse à Reuters" é frase da notícia.
    /// </summary>
    private const string NaoDepoisDePreposicao =
        @"(?<!\b(?:de|da|do|dos|das|a|o|à|ao|aos|as|os|pela|pelo|segundo|com|para|em|na|no|e|à)\s)";

    /// <summary>Ano ou temporada depois do nome da competição: "Série B 2026", "Feminina 26/27".</summary>
    private const string Temporada = @"(?:\s(?:(?:19|20)\d{2}(?:/(?:19|20)?\d{2})?|\d{2}/\d{2}))?";

    /// <summary>
    /// "O post X apareceu primeiro em Veículo." no fim dos feeds em WordPress. Começa no último
    /// "O post", para não levar junto uma frase da notícia que fale de um post.
    /// </summary>
    [GeneratedRegex(@"\s*\b(?:O post|The post)\s(?:(?!\b(?:O|The) post\s).)+?\s(?:apareceu primeiro em|appeared first on)\s[^.]*\.?\s*$")]
    private static partial Regex RodapeDoPost();

    [GeneratedRegex(@"(?:\s*Initial plugin text)+")]
    private static partial Regex PluginVazio();

    [GeneratedRegex($@"(?:{Emoji}\s*)?(?:Tem alguma sugestão de reportagem\?(?:\s*(?:Mande|Envie) para o g1\.?)?|Favorite o g1 no Google e acompanhe as principais notícias do dia)|\bAgora no g1\b|Assista: tudo sobre [oa] [^.!?+]{{0,40}}?no ge, na Globo e no sportv|(?:Tempo Real:\s*)?\b[Oo] ge (?:acompanha|mostra)[^.!?()]{{0,60}}?(?:\s*[-—–]\s*|\s*\()clique aqui[^.!?)]{{0,30}}\)?\.?")]
    private static partial Regex RodapeDoPortal();

    /// <summary>
    /// Chamada para canal, rede ou podcast: começa com "+" ou emoji (ou com "Clique aqui") e termina
    /// no nome da rede. Sem o fim reconhecível, só sai a chamada seguida de outra chamada.
    /// </summary>
    [GeneratedRegex(
        $@"(?:(?:\+\s*|{Emoji}\s*)+(?:Clique aqui|[Ss]iga o|[Ss]iga a|[Aa]dicione o ge|Leia mais|Mais notícias|Veja mais notícias|Ouça o podcast|Assista:|Tudo sobre o|Tudo sobre a|Veja as melhores promoções|O ge está)|Clique aqui|Acesse o canal|Receba (?:as )?notícias)" +
        @"[^.!?+]{0,120}?(?:no ge, na Globo e no sportv|WhatsApp do CT Ofertas|WhatsApp|Instagram|fontes favoritas do Google|YouTube|sportv|no ge\.globo/\S+|\bno ge\b(?!\.))" +
        @"(?:[.!;,]?\s*[Cc]lique aqui[^.!?]{0,20})?!?" +
        @"|\+\s*[^.?+]{0,80}?\bno WhatsApp(?:[;,]?\s*[Cc]lique aqui[^.!?]{0,20})?!?" +
        $@"|(?:\+\s*|{Emoji}\s*)+(?:Leia mais|Mais notícias|Veja mais|Ouça o podcast)[^.!?+]{{0,60}}?(?=\s*(?:\+|{Emoji}|$))")]
    private static partial Regex Chamada();

    /// <summary>Emoji que sobrou sozinho depois de sair a chamada.</summary>
    [GeneratedRegex($@"(?<=^|\s){Emoji}(?=\s|$)")]
    private static partial Regex EmojiSolto();

    [GeneratedRegex(@"Veja também:\s*Todas as notícias da Gazeta Esportiva[^\[]*")]
    private static partial Regex VejaTambemDaGazeta();

    /// <summary>
    /// Nome de vídeo do ge: "Avaí 2 x 1 São Bernardo | Melhores momentos | 37ª rodada | Série B".
    /// O último segmento só sai quando termina num ano ou numa série; senão, sai até a última barra.
    /// </summary>
    [GeneratedRegex(@"(?:(?<=[.!?…""”]\s)|^)[^.!?|]{2,80}?(?:\s\|\s[^.!?|]{1,60})+\s\|\s(?:[^.!?|]{0,60}?\s-\sVídeo:\s\S+(?:\s(?:Esportes|Esporte|TV|Sports))?|[^.!?|]{0,40}?(?:\b(?:19|20)\d{2}(?:/(?:19|20)?\d{2})?\b|\bSérie [A-D]\b|\bFutsal\b|\b(?:Semifinal|Final|Quartas de final|Oitavas de final)\b|\b[Ff]eminin[ao](?: de (?:vôlei|basquete|futsal|handebol))?\b|\b[Mm]asculin[ao](?: de (?:vôlei|basquete|futsal|handebol))?\b))" + Temporada)]
    private static partial Regex RotuloDeVideoCompleto();

    [GeneratedRegex(@"(?:(?<=[.!?…""”]\s)|^)[^.!?|]{2,80}?(?:\s\|\s[^.!?|]{1,60})+\s\|\s")]
    private static partial Regex RotuloDeVideoAteABarra();

    [GeneratedRegex(@"\s\|\s[Mm]elhores [Mm]omentos\b|\s-\sVídeo:\s\S+(?:\s(?:Esportes|Esporte|TV|Sports))?")]
    private static partial Regex RestoDeVideo();

    /// <summary>
    /// Legenda e crédito da foto de abertura, no começo do resumo do g1: "Agentes do IBGE Reprodução
    /// O Instituto…". Só no começo, e só com um crédito conhecido seguido de maiúscula.
    /// </summary>
    [GeneratedRegex($@"^[^.!?]{{3,300}}?[.!?]?\s{NaoDepoisDePreposicao}{CreditoDeAbertura}(?=\s[\p{{Lu}}""“‘'])")]
    private static partial Regex LegendaDeAbertura();

    /// <summary>
    /// Legenda no meio do resumo, como as do ge: "ABMAC, time de basquete Divulgação/ABMAC Com
    /// dificuldades…". No meio, só com o crédito de barra, que não aparece em frase de notícia.
    /// </summary>
    [GeneratedRegex(
        $@"(?<=[.!?…""”]\s)[^.!?]{{12,200}}?\s{NaoDepoisDePreposicao}" +
        $@"(?:(?:{NomeDoCredito}\s?/\s?)+(?:{CreditoForte}|{CreditoFraco})|(?:{CreditoForte})(?:\s?/\s?{NomeDepoisDaBarra})+)" +
        $@"(?:\s?[/,]\s?(?:{CreditoForte}|{CreditoFraco}|{NomeDepoisDaBarra}))*(?=\s[\p{{Lu}}""“‘'])")]
    private static partial Regex LegendaNoMeio();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex Espacos();

    public static string Limpar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return string.Empty;

        var limpo = RodapeDoPost().Replace(texto, "");
        limpo = PluginVazio().Replace(limpo, " ");
        limpo = RodapeDoPortal().Replace(limpo, " ");
        limpo = Chamada().Replace(limpo, " ");
        limpo = VejaTambemDaGazeta().Replace(limpo, " ");
        limpo = EmojiSolto().Replace(limpo, " ");
        limpo = Colapsar(limpo);

        limpo = RotuloDeVideoCompleto().Replace(limpo, " ");
        limpo = RotuloDeVideoAteABarra().Replace(limpo, " ");
        limpo = RestoDeVideo().Replace(limpo, " ");
        limpo = Colapsar(limpo);

        limpo = LegendaDeAbertura().Replace(limpo, "", 1);
        limpo = LegendaNoMeio().Replace(limpo, "");
        return Colapsar(limpo);
    }

    private static string Colapsar(string texto) => Espacos().Replace(texto, " ").Trim();
}
