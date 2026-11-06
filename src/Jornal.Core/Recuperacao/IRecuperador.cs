using Jornal.Core.Perfis;

namespace Jornal.Core.Recuperacao;

/// <summary>Monta a pauta da edição a partir do acervo e do perfil (spec 05).</summary>
public interface IRecuperador
{
    /// <param name="numeroDaEdicao">
    /// O número da edição que está sendo montada. Decide quais temas já valem (RN10). Sem ele, é o
    /// seguinte à última edição gravada.
    /// </param>
    Task<PautaDaEdicao> MontarPautaAsync(
        Perfil perfil, DateTimeOffset agora, CancellationToken ct, int? numeroDaEdicao = null);
}
