using Jornal.Core.Comum;
using Jornal.Core.Perfis;
using Jornal.Core.Recuperacao;

namespace Jornal.Core.Geracao;

/// <summary>
/// Redator sem LLM. Cada matéria sai com a manchete do próprio veículo e o começo do resumo
/// como linha fina, sempre com a fonte no rodapé. Entra quando não há chat configurado ou quando
/// o chat falha, para a edição nunca depender de um provider externo.
///
/// Respeita o RN02 por construção: título e linha fina têm no máximo 12 palavras copiadas, e
/// não há texto corrido (formato breve). Também respeita o RN01 por construção: nada é
/// reescrito, então não há afirmação que o trecho não sustente.
/// </summary>
public class RedatorExtrativo : IRedator
{
    public const string PromptVersao = "extrativo";
    public const string Modelo = "extrativo (sem LLM)";

    public Task<EdicaoRascunho> RedigirAsync(PautaDaEdicao pauta, CancellationToken ct) =>
        Task.FromResult(Redigir(pauta));

    public static EdicaoRascunho Redigir(PautaDaEdicao pauta) =>
        new(pauta.PerfilId, pauta.PerfilVersao, pauta.Referencia,
            pauta.Assuntos.Concat(pauta.Sugestoes).SelectMany(RedigirAssunto).ToList(),
            [], PromptVersao, Modelo);

    /// <summary>
    /// Manchete dupla vira duas matérias: juntar duas manchetes num título "A + B" exige
    /// redação, que este modo não faz. A segunda aponta para o assunto par.
    /// </summary>
    public static IEnumerable<MateriaRascunho> RedigirAssunto(Assunto assunto)
    {
        yield return Redigir(assunto);
        if (assunto.Par is { } par) yield return Redigir(par);
    }

    private static MateriaRascunho Redigir(Assunto assunto)
    {
        var principal = assunto.Base[0];
        var (titulo, complemento) = DividirManchete(MancheteDe(principal));

        return new MateriaRascunho(
            Titulo: titulo,
            LinhaFina: complemento ?? LinhaFinaDe(principal),
            Texto: "",
            FontesUsadas: assunto.Base.Select(t => t.RefPrompt).ToList(),
            Relacionados: assunto.Relacionados
                .Select(r => new RelacionadoRascunho(r.RefPrompt, TituloDe(r), null))
                .ToList(),
            SemBase: false)
        {
            Assunto = assunto
        };
    }

    /// <summary>A manchete do veículo, no máximo em 100 caracteres, cortada em fronteira de oração.</summary>
    public static string TituloDe(TrechoRecuperado t) => DividirManchete(MancheteDe(t)).Titulo;

    private static string MancheteDe(TrechoRecuperado t) =>
        string.IsNullOrWhiteSpace(t.Titulo) ? PrimeiraFrase(t.Texto) : t.Titulo;

    /// <summary>Menor trecho que ainda vale como título: abaixo disso o corte vira só o assunto, sem o fato.</summary>
    public const int MinimoDoTitulo = 30;

    private static readonly string[] Fronteiras = ["; ", ": ", " - ", " – ", " — ", " | ", ", "];

    /// <summary>
    /// Cabe a manchete em <see cref="LimitesDaMateria.TituloExtrativo"/> caracteres sem perder o contexto.
    /// Cabendo inteira, fica inteira. Se não, corta na última fronteira de oração (; : , travessão)
    /// que caiba e passe de <see cref="MinimoDoTitulo"/> caracteres, e o resto da manchete vira o
    /// complemento (a linha fina), então nada do que o veículo disse se perde. Sem fronteira, corta
    /// em palavra com reticências e devolve complemento nulo.
    /// </summary>
    public static (string Titulo, string? Complemento) DividirManchete(string manchete)
    {
        var m = string.Join(' ', manchete.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (m.Length <= LimitesDaMateria.TituloExtrativo) return (m, null);

        var corte = -1;
        var tamanhoDoSeparador = 0;
        foreach (var f in Fronteiras)
        {
            var i = m.LastIndexOf(f, LimitesDaMateria.TituloExtrativo, StringComparison.Ordinal);
            if (i >= MinimoDoTitulo && i > corte)
            {
                corte = i;
                tamanhoDoSeparador = f.Length;
            }
        }

        if (corte < 0)
            return (Encurtar(m, LimitesDaMateria.TituloExtrativo, int.MaxValue), null);

        var titulo = m[..corte].TrimEnd(',', ';', ':', '-', '–', '—', '|', ' ');
        var resto = m[(corte + tamanhoDoSeparador)..].Trim();
        var complemento = resto.Length == 0
            ? null
            : Encurtar(char.ToUpper(resto[0], System.Globalization.CultureInfo.GetCultureInfo("pt-BR")) + resto[1..],
                LimitesDaMateria.LinhaFina, LimitesDaMateria.PalavrasCopiadasMaximo);

        return (titulo, EhChamadaVazia(complemento) ? null : complemento);
    }

    /// <summary>"Entenda", "Veja como…": chamada para clicar, sem informação. Uma palavra só também não informa.</summary>
    private static bool EhChamadaVazia(string? texto)
    {
        var palavras = (texto ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return palavras.Length < 2 || ChamadasVazias.Contains(RegrasPerfil.Normalizar(palavras[0]));
    }

    private static readonly HashSet<string> ChamadasVazias =
    [
        "entenda", "veja", "saiba", "confira", "descubra", "clique", "leia", "assista", "acompanhe", "fique"
    ];

    /// <summary>Menos palavras que isto não é informação: é uma chamada solta ("Entenda").</summary>
    public const int MinimoDePalavrasNaLinhaFina = 4;

    /// <summary>
    /// A primeira frase do resumo que informa algo: pula as curtas demais e as chamadas
    /// ("Entenda…", "Veja…", "Saiba…"), e corta em 140 caracteres e 12 palavras. Vazia quando o
    /// resumo só tem chamadas, porque uma linha fina de enchimento atrapalha mais que ajuda.
    /// </summary>
    public static string LinhaFinaDe(TrechoRecuperado t)
    {
        var resumo = t.Texto.Trim();
        if (!string.IsNullOrWhiteSpace(t.Titulo) && resumo.StartsWith(t.Titulo.Trim(), StringComparison.Ordinal))
            resumo = resumo[t.Titulo.Trim().Length..].TrimStart('.', ' ', '!', '?', ':');

        foreach (var frase in Frases(resumo))
        {
            var palavras = frase.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (palavras.Length < MinimoDePalavrasNaLinhaFina) continue;
            if (ChamadasVazias.Contains(RegrasPerfil.Normalizar(palavras[0]))) continue;

            return Encurtar(frase, LimitesDaMateria.LinhaFina, LimitesDaMateria.PalavrasCopiadasMaximo);
        }

        return "";
    }


    /// <summary>
    /// Corta em <paramref name="maxPalavras"/> palavras e <paramref name="maxCaracteres"/>
    /// caracteres, sempre em fim de palavra, com reticências quando cortou.
    /// </summary>
    public static string Encurtar(string texto, int maxCaracteres, int maxPalavras)
    {
        var palavras = texto.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (palavras.Count <= maxPalavras && string.Join(' ', palavras).Length <= maxCaracteres)
            return string.Join(' ', palavras);

        palavras = palavras.Take(maxPalavras).ToList();
        while (palavras.Count > 1 && string.Join(' ', palavras).Length > maxCaracteres - 1)
            palavras.RemoveAt(palavras.Count - 1);

        while (palavras.Count > 1 && PalavrasDeLigacao.Contains(palavras[^1].ToLowerInvariant()))
            palavras.RemoveAt(palavras.Count - 1);

        var resultado = string.Join(' ', palavras);
        if (resultado.Length > maxCaracteres - 1) resultado = resultado[..(maxCaracteres - 1)];

        return resultado.TrimEnd(',', ';', ':', '-', '.', ' ') + "…";
    }

    /// <summary>Artigos e preposições que não devem ficar soltos antes das reticências.</summary>
    private static readonly HashSet<string> PalavrasDeLigacao =
    [
        "a", "o", "as", "os", "e", "de", "da", "do", "das", "dos", "em", "na", "no", "nas", "nos",
        "um", "uma", "com", "para", "por", "pela", "pelo", "ao", "à", "que", "se", "sobre"
    ];


    private static IEnumerable<string> Frases(string texto)
    {
        var limpo = texto.Trim();
        var inicio = 0;

        for (var i = 0; i < limpo.Length - 1; i++)
        {
            if (limpo[i] is not ('.' or '!' or '?') || limpo[i + 1] != ' ') continue;
            yield return limpo[inicio..(i + 1)].Trim();
            inicio = i + 2;
        }

        if (inicio < limpo.Length) yield return limpo[inicio..].Trim();
    }

    private static string PrimeiraFrase(string texto) => Frases(texto).FirstOrDefault() ?? "";
}
