using System.Security.Cryptography;
using System.Text.Json;
using Jornal.Web.Models;
using Microsoft.AspNetCore.DataProtection;

namespace Jornal.Web.Services;

/// <summary>
/// Leva o estado do assistente de onboarding entre os passos num campo oculto, cifrado e
/// assinado pelo Data Protection. Nada vai para o banco antes do "Salvar" (spec 03, RF03), e
/// o navegador não consegue alterar o estado sem invalidá-lo.
/// </summary>
public class ProtetorDeEstado(IDataProtectionProvider provedor)
{
    private readonly IDataProtector _protetor = provedor.CreateProtector("Jornal.Web.Onboarding.v1");

    /// <summary>Serializa e protege o estado para o campo oculto <c>Estado</c>.</summary>
    public string Proteger(EstadoOnboarding estado) =>
        _protetor.Protect(JsonSerializer.Serialize(estado));

    /// <summary>
    /// Recupera o estado. Devolve null se o campo estiver vazio, adulterado ou vier de uma
    /// chave antiga; quem chama recomeça o assistente.
    /// </summary>
    public EstadoOnboarding? Abrir(string? protegido)
    {
        if (string.IsNullOrWhiteSpace(protegido)) return null;

        try
        {
            return JsonSerializer.Deserialize<EstadoOnboarding>(_protetor.Unprotect(protegido));
        }
        catch (Exception e) when (e is CryptographicException or JsonException)
        {
            return null;
        }
    }
}
