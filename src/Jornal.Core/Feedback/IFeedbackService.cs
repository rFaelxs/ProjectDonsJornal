using Jornal.Core.Geracao;

namespace Jornal.Core.Feedback;

/// <summary>O que o leitor preencheu na tela de avaliação (spec 08).</summary>
public record NovaAvaliacao(
    int Nota,
    IReadOnlyDictionary<string, AvaliacaoSecao> Secoes,
    string? Comentario,
    string? NovoTopico);

/// <summary>Um ajuste como a tela de confirmação o mostra.</summary>
public record AjusteParaConfirmar(
    Guid Id, TipoAjuste Tipo, string Descricao, string Justificativa, StatusAjuste Status, int? AplicadoNaVersao);

/// <summary>A avaliação gravada, com os ajustes propostos a partir dela.</summary>
public record AvaliacaoRegistrada(
    Guid AvaliacaoId,
    int NumeroDaEdicao,
    int Nota,
    string? Comentario,
    string? NovoTopico,
    IReadOnlyDictionary<string, AvaliacaoSecao> Secoes,
    IReadOnlyList<AjusteParaConfirmar> Ajustes,
    bool InterpretadoPorRegras,
    bool Editavel);

public enum TipoDeEvento { Edicao, Ajuste }

/// <summary>Uma linha da linha do tempo de <c>/historico</c> (RF41, RF42).</summary>
public record EventoDoHistorico(
    DateTimeOffset Quando,
    TipoDeEvento Tipo,
    string Titulo,
    string? Detalhe,
    string? Situacao,
    int? PerfilVersao);

/// <summary>Avaliação, interpretação, confirmação e histórico (spec 08).</summary>
public interface IFeedbackService
{
    /// <summary>
    /// Grava a avaliação da edição e propõe ajustes de perfil. Só existe uma por edição; pode ser
    /// refeita até a próxima edição ser gerada e enquanto nenhum ajuste dela foi confirmado.
    /// Os ajustes antigos ainda não confirmados são trocados pelos novos.
    /// </summary>
    Task<AvaliacaoRegistrada> AvaliarAsync(Guid usuarioId, int numeroDaEdicao, NovaAvaliacao nova, CancellationToken ct);

    Task<AvaliacaoRegistrada?> ObterAsync(Guid usuarioId, int numeroDaEdicao, CancellationToken ct);

    /// <summary>
    /// Confirma os ajustes marcados e rejeita os demais. O perfil sobe uma versão e os temas novos
    /// valem a partir da próxima edição que ainda não começou (RN10). Devolve a nova versão, ou
    /// null se nada foi confirmado (CA-08.2).
    /// </summary>
    Task<int?> ConfirmarAsync(Guid usuarioId, Guid avaliacaoId, IReadOnlyCollection<Guid> confirmados, CancellationToken ct);

    Task<IReadOnlyList<EventoDoHistorico>> HistoricoAsync(Guid usuarioId, CancellationToken ct);
}

/// <summary>Exportação para o teste de usuário e exclusão de dados (RNF06).</summary>
public interface IDadosDoTeste
{
    /// <summary>Escreve um CSV por tabela-chave em <paramref name="pasta"/> e devolve os arquivos.</summary>
    Task<IReadOnlyList<string>> ExportarAsync(string pasta, CancellationToken ct);

    /// <summary>Apaga o perfil, as avaliações e as edições do usuário. O acervo fica. Devolve false se o apelido não existe.</summary>
    Task<bool> ExcluirUsuarioAsync(string apelido, CancellationToken ct);
}
