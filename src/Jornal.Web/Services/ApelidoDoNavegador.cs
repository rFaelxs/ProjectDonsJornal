namespace Jornal.Web.Services;

/// <summary>
/// Lembra, num cookie, qual perfil este navegador criou ou editou por último. O MVP não tem
/// login (spec 09), mas o teste de usuário tem mais de um participante na mesma máquina.
/// Sem cookie, as páginas mostram o primeiro perfil cadastrado.
/// </summary>
public static class ApelidoDoNavegador
{
    public const string Cookie = "jornal-apelido";

    /// <summary>O apelido da URL (<c>?apelido=</c>) tem precedência sobre o do cookie.</summary>
    public static string? Ler(HttpRequest requisicao) =>
        requisicao.Query["apelido"].FirstOrDefault() is { Length: > 0 } daUrl
            ? daUrl
            : requisicao.Cookies[Cookie];

    public static void Gravar(HttpResponse resposta, string apelido) =>
        resposta.Cookies.Append(Cookie, apelido, new CookieOptions
        {
            HttpOnly = true,
            IsEssential = true,
            SameSite = SameSiteMode.Lax,
            Expires = DateTimeOffset.UtcNow.AddYears(1)
        });
}
