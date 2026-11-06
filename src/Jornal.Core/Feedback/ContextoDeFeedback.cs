using Jornal.Core.Comum;
using Jornal.Core.Perfis;

namespace Jornal.Core.Feedback;

public record SubtemaNoContexto(string Nome, string Descricao);

public record CategoriaNoContexto(
    Guid Id, string Slug, string Nome, int Prioridade, Profundidade Profundidade,
    IReadOnlyList<SubtemaNoContexto> Subtemas);

public record TemaNoContexto(
    Guid Id, string Texto, TipoTema Tipo, Guid? CategoriaId, int Prioridade, Profundidade Profundidade);

/// <summary>Uma categoria do catálogo, escolhida ou não, e se pode ser escolhida (RN08).</summary>
public record CatalogoNoContexto(Guid Id, string Slug, string Nome, bool Disponivel);

/// <summary>
/// Tudo que o interpretador e o validador precisam saber, sem depender do banco: o perfil atual,
/// o catálogo e o que o leitor disse (spec 08).
/// </summary>
public record ContextoDeFeedback(
    int Nota,
    string? Comentario,
    string? NovoTopico,
    IReadOnlyDictionary<string, AvaliacaoSecao> Secoes,
    IReadOnlyList<CategoriaNoContexto> Categorias,
    IReadOnlyList<TemaNoContexto> Temas,
    IReadOnlyList<CatalogoNoContexto> Catalogo);

/// <summary>Os ajustes propostos e como foram obtidos: pelo LLM ou pelas regras locais.</summary>
public record ResultadoDaInterpretacao(IReadOnlyList<AjustePerfilProposto> Ajustes, bool PorRegras);
