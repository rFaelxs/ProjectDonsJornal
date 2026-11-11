namespace Jornal.Core.Geracao;

/// <summary>Gera o PDF A4 e a prévia em PNG da página 1 (spec 07).</summary>
public interface IEdicaoRenderer
{
    Task<byte[]> RenderPdfAsync(EdicaoImpressa edicao, CancellationToken ct);

    /// <summary>PNG da página 1, usado na página web e no plano B da demo.</summary>
    Task<byte[]> RenderPreviaAsync(EdicaoImpressa edicao, CancellationToken ct);

    /// <summary>PNG de cada página, na ordem, para conferir o PDF sem abrir um leitor (<c>jornal previa</c>).</summary>
    Task<IReadOnlyList<byte[]>> RenderPaginasAsync(EdicaoImpressa edicao, CancellationToken ct);

    /// <summary>Quantas páginas o PDF ocupa, para o corte de RNF05 sem gravar arquivo.</summary>
    Task<int> ContarPaginasAsync(EdicaoImpressa edicao, CancellationToken ct);
}

/// <summary>
/// Entrega a edição pronta. No MVP há duas formas ativas: pasta local e página web, que lê o
/// arquivo da pasta. E-mail e impressão automática entram como novas implementações (RF35).
/// </summary>
public interface IEntregaEdicao
{
    /// <summary>Grava o PDF e devolve o caminho relativo à raiz do projeto.</summary>
    Task<string> EntregarAsync(Edicao edicao, string apelido, byte[] pdf, CancellationToken ct);
}
