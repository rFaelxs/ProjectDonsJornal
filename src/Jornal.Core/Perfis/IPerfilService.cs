using Jornal.Core.Comum;

namespace Jornal.Core.Perfis;

/// <summary>Cartão do passo 2 do onboarding. Categoria sem feeds suficientes aparece desabilitada (RN08).</summary>
public record CategoriaDoOnboarding(
    Guid Id,
    string Slug,
    string Nome,
    string Descricao,
    IReadOnlyList<SubtemaDoOnboarding> Subtemas,
    int FeedsAtivos,
    bool Disponivel,
    string? MotivoIndisponivel);

public record SubtemaDoOnboarding(Guid Id, string Nome);

/// <summary>Uma categoria marcada no passo 2, com os subtemas opcionais.</summary>
public record EscolhaDeCategoria(Guid CategoriaId, IReadOnlyList<Guid> SubtemasIds);

/// <summary>Tema confirmado na revisão (passo 4), já com a edição do usuário.</summary>
public record TemaConfirmado(string Texto, TipoTemaExtraido Tipo, Guid? CategoriaId);

/// <summary>Resposta dada a uma sugestão do passo 5 (RF11).</summary>
public record RespostaDeSugestao(
    SugestaoProposta Sugestao,
    RespostaSugestao Resposta,
    DateTimeOffset SugeridoEm,
    DateTimeOffset? RespondidoEm);

/// <summary>Tudo que o onboarding junta até o passo 7.</summary>
public record PerfilRascunho(
    string Apelido,
    DateTimeOffset ConsentimentoEm,
    IReadOnlyList<EscolhaDeCategoria> Categorias,
    string? TextoLivre,
    IReadOnlyList<TemaConfirmado> Temas,
    IReadOnlyList<RespostaDeSugestao> Sugestoes,
    TimeOnly Horario);

/// <summary>O perfil atual, no formato que a tela de edição precisa para se preencher.</summary>
public record PerfilAtual(
    Guid UsuarioId,
    Guid PerfilId,
    string Apelido,
    DateTimeOffset ConsentimentoEm,
    int Versao,
    IReadOnlyList<EscolhaDeCategoria> Categorias,
    string? TextoLivre,
    IReadOnlyList<TemaConfirmado> Temas,
    /// <summary>Respostas já dadas a sugestões auxiliares; os aceitos são os auxiliares do perfil.</summary>
    IReadOnlyList<RespostaDeSugestao> Sugestoes,
    TimeOnly Horario);

/// <summary>Onboarding e edição do perfil (spec 03).</summary>
public interface IPerfilService
{
    /// <summary>Todas as categorias ativas, marcando as indisponíveis por RN08.</summary>
    Task<IReadOnlyList<CategoriaDoOnboarding>> ListarCategoriasAsync(CancellationToken ct);

    /// <summary>Passo 4. Nunca lança por falha do LLM: na segunda falha cai no fallback.</summary>
    Task<ExtracaoDeTemas> ExtrairTemasAsync(
        string? textoLivre, IReadOnlyList<Guid> categoriasIds, CancellationToken ct);

    /// <summary>Passo 5 (RF10). Nada é gravado aqui; as respostas vão no <see cref="SalvarAsync"/>.</summary>
    Task<IReadOnlyList<SugestaoProposta>> SugerirAuxiliaresAsync(
        IReadOnlyList<EscolhaDeCategoria> categorias,
        IReadOnlyList<TemaConfirmado> temas,
        CancellationToken ct);

    /// <summary>
    /// Passo 7. Cria o perfil na versão 1, ou, se o apelido já existe, aplica como nova versão
    /// (spec 03, "Editar perfil depois"). Lança <see cref="RegraNegocioException"/> com RN07
    /// se não houver exatamente 4 categorias.
    /// </summary>
    Task<PerfilAtual> SalvarAsync(PerfilRascunho rascunho, CancellationToken ct);

    /// <summary>O perfil do MVP (um usuário). Null se ninguém fez o onboarding.</summary>
    Task<PerfilAtual?> ObterAsync(string? apelido, CancellationToken ct);

    /// <summary>
    /// Regera o embedding de todos os temas específicos e gerais ativos. Usado quando muda o
    /// modelo de embedding ou a forma do texto embutido. Devolve quantos foram regerados.
    /// </summary>
    Task<int> RegerarEmbeddingsAsync(CancellationToken ct);
}

/// <summary>Passo 4 da spec 03, isolado para trocar o LLM por um fake nos testes.</summary>
public interface IExtratorDeTemas
{
    Task<ExtracaoDeTemas> ExtrairAsync(
        string? textoLivre,
        IReadOnlyDictionary<string, string> categorias,
        CancellationToken ct);
}
