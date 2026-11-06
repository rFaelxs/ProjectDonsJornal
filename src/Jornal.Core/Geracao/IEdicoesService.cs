namespace Jornal.Core.Geracao;

/// <summary>Uma linha da página <c>/edicoes</c> e do aviso da página inicial (RN09).</summary>
public record ResumoDaEdicao(
    Guid Id,
    int Numero,
    DateOnly DataRef,
    StatusEdicao Status,
    int Paginas,
    DateTimeOffset? GeradaEm,
    string? PdfCaminho,
    int MateriasPublicadas,
    int MateriasDescartadas,
    string? ModeloChat,
    int? Nota);

/// <summary>Consultas das edições de um usuário, para a página web e o CLI.</summary>
public interface IEdicoesService
{
    Task<IReadOnlyList<ResumoDaEdicao>> ListarAsync(Guid usuarioId, CancellationToken ct);

    /// <summary>A edição com matérias, fontes e itens carregados, ou null.</summary>
    Task<Edicao?> ObterAsync(Guid usuarioId, int numero, CancellationToken ct);

    /// <summary>A última edição pronta: é o que a entrega mostra quando a de hoje falha (RN09).</summary>
    Task<ResumoDaEdicao?> UltimaProntaAsync(Guid usuarioId, CancellationToken ct);

    Task<ResumoDaEdicao?> DoDiaAsync(Guid usuarioId, DateOnly data, CancellationToken ct);
}
