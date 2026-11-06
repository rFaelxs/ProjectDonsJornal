namespace Jornal.Core.Feedback;

/// <summary>
/// Um ajuste proposto pelo interpretador, antes de virar <see cref="AjustePerfil"/> e antes da
/// confirmação do usuário (RF39, RF40).
/// </summary>
public record AjustePerfilProposto(
    TipoAjuste Tipo,
    /// <summary>JSON conforme o tipo (ver <see cref="PayloadDeAjuste"/>), com a descrição em linguagem natural.</summary>
    string Payload,
    /// <summary>Cita o trecho do comentário que motivou o ajuste.</summary>
    string Justificativa);

/// <summary>
/// Traduz o feedback livre num conjunto fechado de operações de perfil (RF39). Nada é aplicado
/// aqui: a confirmação é um passo separado (RN10).
/// </summary>
public interface IInterpretadorFeedback
{
    Task<ResultadoDaInterpretacao> InterpretarAsync(ContextoDeFeedback contexto, CancellationToken ct);
}
