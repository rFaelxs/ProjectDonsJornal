using System.Text.Json;
using System.Text.Json.Nodes;

namespace Jornal.Core.Feedback;

/// <summary>
/// O <c>payload</c> de um ajuste (spec 08), lido e escrito como JSON de campos soltos, porque o
/// formato varia por tipo e o LLM pode mandar número ou texto no mesmo campo.
/// </summary>
public class PayloadDeAjuste
{
    public string? Descricao { get; set; }

    public string? Texto { get; set; }
    public string? CategoriaSlug { get; set; }

    public Guid? TemaId { get; set; }

    public string? Alvo { get; set; }
    public Guid? Id { get; set; }
    public string? De { get; set; }
    public string? Para { get; set; }

    public string? SaiSlug { get; set; }
    public string? EntraSlug { get; set; }

    public const string AlvoTema = "tema";
    public const string AlvoCategoria = "categoria";

    public int? ParaComoInteiro => int.TryParse(Para, out var n) ? n : null;
    public int? DeComoInteiro => int.TryParse(De, out var n) ? n : null;

    /// <summary>Lê o JSON, ignorando campos desconhecidos. Null se não for um objeto JSON.</summary>
    public static PayloadDeAjuste? Ler(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;

        try
        {
            if (JsonNode.Parse(json) is not JsonObject o) return null;

            string? Texto(string chave) => o[chave] is JsonValue v ? v.ToString() : null;
            Guid? Guid_(string chave) => Guid.TryParse(Texto(chave), out var g) ? g : null;

            return new PayloadDeAjuste
            {
                Descricao = Texto("descricao"),
                Texto = Texto("texto"),
                CategoriaSlug = Texto("categoria_slug"),
                TemaId = Guid_("tema_id"),
                Alvo = Texto("alvo")?.ToLowerInvariant(),
                Id = Guid_("id"),
                De = Texto("de")?.ToLowerInvariant(),
                Para = Texto("para")?.ToLowerInvariant(),
                SaiSlug = Texto("sai_slug"),
                EntraSlug = Texto("entra_slug")
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Escreve só os campos preenchidos, com os nomes da spec 08.</summary>
    public string ParaJson()
    {
        var o = new JsonObject();
        void Poe(string chave, string? valor) { if (!string.IsNullOrWhiteSpace(valor)) o[chave] = valor; }

        Poe("texto", Texto);
        if (Texto is not null) o["tipo"] = "especifico";
        Poe("categoria_slug", CategoriaSlug);
        if (TemaId is { } t) o["tema_id"] = t.ToString();
        Poe("alvo", Alvo);
        if (Id is { } id) o["id"] = id.ToString();
        if (DeComoInteiro is { } de) o["de"] = de; else Poe("de", De);
        if (ParaComoInteiro is { } para) o["para"] = para; else Poe("para", Para);
        Poe("sai_slug", SaiSlug);
        Poe("entra_slug", EntraSlug);
        Poe("descricao", Descricao);

        return o.ToJsonString(new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }
}
