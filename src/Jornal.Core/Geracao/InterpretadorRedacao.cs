using System.Text.Json;
using System.Text.Json.Serialization;

namespace Jornal.Core.Geracao;

/// <summary>
/// Lê o JSON do redator e do verificador (spec 06). Devolve null quando não dá para ler, para
/// quem chama tentar de novo. Tolera o JSON embrulhado em bloco de código.
/// </summary>
public static class InterpretadorRedacao
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip
    };

    private record RespostaRedator(
        [property: JsonPropertyName("titulo")] string? Titulo,
        [property: JsonPropertyName("linha_fina")] string? LinhaFina,
        [property: JsonPropertyName("texto")] string? Texto,
        [property: JsonPropertyName("fontes_usadas")] List<string>? FontesUsadas,
        [property: JsonPropertyName("relacionados")] List<RelacionadoLlm>? Relacionados,
        [property: JsonPropertyName("sem_base")] bool? SemBase);

    private record RelacionadoLlm(
        [property: JsonPropertyName("id")] string? Id,
        [property: JsonPropertyName("frase")] string? Frase,
        [property: JsonPropertyName("status")] string? Status);

    private record RespostaVerificador(
        [property: JsonPropertyName("afirmacoes")] List<AfirmacaoLlm>? Afirmacoes,
        [property: JsonPropertyName("aprovada")] bool? Aprovada);

    private record AfirmacaoLlm(
        [property: JsonPropertyName("texto")] string? Texto,
        [property: JsonPropertyName("veredito")] string? Veredito,
        [property: JsonPropertyName("trecho")] string? Trecho);

    /// <summary>A matéria proposta pelo redator, ou null se a resposta não for o JSON esperado.</summary>
    public static MateriaRascunho? LerRedator(string? resposta)
    {
        var lida = Ler<RespostaRedator>(resposta);
        if (lida is null) return null;

        if (lida.SemBase == true)
            return new MateriaRascunho("", "", "", [], [], SemBase: true);

        if (lida.Titulo is null && lida.FontesUsadas is null) return null;

        return new MateriaRascunho(
            (lida.Titulo ?? "").Trim(),
            (lida.LinhaFina ?? "").Trim(),
            (lida.Texto ?? "").Trim(),
            (lida.FontesUsadas ?? []).Where(f => !string.IsNullOrWhiteSpace(f)).Select(f => f.Trim()).Distinct().ToList(),
            (lida.Relacionados ?? [])
                .Where(r => !string.IsNullOrWhiteSpace(r.Id) && !string.IsNullOrWhiteSpace(r.Frase))
                .Select(r => new RelacionadoRascunho(r.Id!.Trim(), r.Frase!.Trim(),
                    string.IsNullOrWhiteSpace(r.Status) ? null : r.Status.Trim()))
                .ToList(),
            SemBase: false);
    }

    /// <summary>
    /// O veredito do verificador. Aprovada só quando o modelo aprova e nenhuma afirmação está
    /// não sustentada: uma resposta contraditória conta como reprovada (RN01).
    /// </summary>
    public static VerificacaoResultado? LerVerificador(string? resposta)
    {
        var lida = Ler<RespostaVerificador>(resposta);
        if (lida?.Aprovada is null) return null;

        var afirmacoes = (lida.Afirmacoes ?? [])
            .Where(a => !string.IsNullOrWhiteSpace(a.Texto))
            .Select(a => new Afirmacao(
                a.Texto!.Trim(),
                NaoSustentada(a.Veredito) ? VereditoAfirmacao.NaoSustentada : VereditoAfirmacao.Sustentada,
                string.IsNullOrWhiteSpace(a.Trecho) ? null : a.Trecho.Trim()))
            .ToList();

        var aprovada = lida.Aprovada.Value && afirmacoes.All(a => a.Veredito == VereditoAfirmacao.Sustentada);
        return new VerificacaoResultado(aprovada, afirmacoes);
    }

    private static bool NaoSustentada(string? veredito) =>
        veredito is not null && veredito.Replace("ã", "a").Contains("nao", StringComparison.OrdinalIgnoreCase);

    private static T? Ler<T>(string? resposta) where T : class
    {
        if (string.IsNullOrWhiteSpace(resposta)) return null;

        var inicio = resposta.IndexOf('{');
        var fim = resposta.LastIndexOf('}');
        if (inicio < 0 || fim <= inicio) return null;

        try
        {
            return JsonSerializer.Deserialize<T>(resposta[inicio..(fim + 1)], Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
