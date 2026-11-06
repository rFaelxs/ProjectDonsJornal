using Jornal.Core.Perfis;

namespace Jornal.Web.Models;

/// <summary>Os passos do assistente, na ordem do fluxo da spec 03. O passo 7 é a ação de salvar.</summary>
public enum PassoOnboarding
{
    Consentimento = 1,
    Categorias = 2,
    TextoLivre = 3,
    Temas = 4,
    Sugestoes = 5,
    Horario = 6
}

/// <summary>Tudo que o assistente acumulou até aqui. Viaja protegido entre os passos.</summary>
public class EstadoOnboarding
{
    /// <summary>True quando o assistente foi aberto a partir de um perfil existente (/perfil/editar).</summary>
    public bool Edicao { get; set; }

    /// <summary>O passo que a tela atual mostra. Vem do estado protegido, nunca do formulário.</summary>
    public PassoOnboarding Passo { get; set; } = PassoOnboarding.Consentimento;

    public string Apelido { get; set; } = "";
    public DateTimeOffset ConsentimentoEm { get; set; }
    public List<EscolhaDeCategoria> Categorias { get; set; } = [];
    public string? TextoLivre { get; set; }

    /// <summary>O texto livre que gerou <see cref="Temas"/>; mudou, extrai de novo.</summary>
    public string? TextoExtraido { get; set; }

    public bool ExtracaoUsouFallback { get; set; }

    /// <summary>True quando o Ollama não respondeu ao calcular as sugestões do passo 5.</summary>
    public bool SugestoesIndisponiveis { get; set; }
    public List<TemaConfirmado> Temas { get; set; } = [];
    public List<RespostaDeSugestao> Sugestoes { get; set; } = [];
    public TimeOnly Horario { get; set; } = new(6, 30);
}

/// <summary>
/// Os campos que qualquer passo pode enviar. Cada formulário preenche só os seus; o
/// controller lê os que importam para o passo atual.
/// </summary>
public class FormularioOnboarding
{
    /// <summary><c>avancar</c> ou <c>voltar</c>.</summary>
    public string Acao { get; set; } = "avancar";

    public string? Estado { get; set; }

    public string? Apelido { get; set; }
    public bool Consentimento { get; set; }

    public List<Guid> CategoriasIds { get; set; } = [];
    public List<Guid> SubtemasIds { get; set; } = [];

    public string? TextoLivre { get; set; }

    public List<LinhaDeTema> Temas { get; set; } = [];

    /// <summary>Chave: <c>{RefTipo}:{RefId}</c>. Valor: Aceito, Recusado ou Pendente.</summary>
    public Dictionary<string, RespostaSugestao> Respostas { get; set; } = [];

    public TimeOnly? Horario { get; set; }
}

/// <summary>Uma linha editável da revisão de temas (RF03).</summary>
public class LinhaDeTema
{
    public string? Texto { get; set; }
    public TipoTemaExtraido Tipo { get; set; } = TipoTemaExtraido.Especifico;
    public Guid? CategoriaId { get; set; }
    public bool Remover { get; set; }
}

/// <summary>O que a view do assistente precisa para desenhar qualquer passo.</summary>
public class OnboardingViewModel
{
    public required PassoOnboarding Passo { get; init; }
    public required EstadoOnboarding Estado { get; init; }
    public required string EstadoProtegido { get; init; }

    /// <summary>Catálogo para o passo 2 e para traduzir ids em nomes nos outros.</summary>
    public IReadOnlyList<CategoriaDoOnboarding> Catalogo { get; init; } = [];

    public int CategoriasExigidas { get; init; } = 4;

    public string NomeDaCategoria(Guid? id) =>
        id is { } c ? Catalogo.FirstOrDefault(x => x.Id == c)?.Nome ?? "?" : "Sem categoria";

    /// <summary>As 4 categorias escolhidas, para os seletores de categoria do passo 4.</summary>
    public IEnumerable<CategoriaDoOnboarding> Escolhidas =>
        Catalogo.Where(c => Estado.Categorias.Any(e => e.CategoriaId == c.Id));

    /// <summary>Chave do campo de resposta de uma sugestão no formulário.</summary>
    public static string ChaveDaSugestao(SugestaoProposta s) => $"{s.RefTipo}:{s.RefId}";

    public static readonly IReadOnlyList<(PassoOnboarding Passo, string Nome)> Etapas =
    [
        (PassoOnboarding.Consentimento, "Consentimento"),
        (PassoOnboarding.Categorias, "Categorias"),
        (PassoOnboarding.TextoLivre, "Seus interesses"),
        (PassoOnboarding.Temas, "Revisar temas"),
        (PassoOnboarding.Sugestoes, "Sugestões"),
        (PassoOnboarding.Horario, "Horário")
    ];
}

/// <summary>A página /perfil: o perfil salvo, em leitura.</summary>
public class PerfilViewModel
{
    public required PerfilAtual Perfil { get; init; }
    public required IReadOnlyList<CategoriaDoOnboarding> Catalogo { get; init; }

    public string NomeDaCategoria(Guid? id) =>
        id is { } c ? Catalogo.FirstOrDefault(x => x.Id == c)?.Nome ?? "?" : "Sem categoria";

    public IEnumerable<string> NomesDosSubtemas(EscolhaDeCategoria escolha) =>
        Catalogo.FirstOrDefault(c => c.Id == escolha.CategoriaId)?.Subtemas
            .Where(s => escolha.SubtemasIds.Contains(s.Id))
            .Select(s => s.Nome) ?? [];
}

/// <summary>A página inicial.</summary>
public class InicioViewModel
{
    public PerfilAtual? Perfil { get; init; }
    public int CategoriasDisponiveis { get; init; }

    /// <summary>A edição de hoje, pronta ou falha. Null se ainda não saiu.</summary>
    public Jornal.Core.Geracao.ResumoDaEdicao? EdicaoDeHoje { get; init; }

    /// <summary>A última edição pronta, mostrada quando a de hoje falha (RN09).</summary>
    public Jornal.Core.Geracao.ResumoDaEdicao? UltimaPronta { get; init; }
}
