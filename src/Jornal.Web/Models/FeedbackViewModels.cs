using Jornal.Core.Feedback;

namespace Jornal.Web.Models;

/// <summary>Os campos da tela de avaliação. As seções chegam como texto ("Gostei", "Neutro", "NaoGostei") ou vazias.</summary>
public class FormularioAvaliacao
{
    public int Nota { get; set; }
    public Dictionary<string, string?> Secoes { get; set; } = [];
    public string? Comentario { get; set; }
    public string? NovoTopico { get; set; }

    public IReadOnlyDictionary<string, AvaliacaoSecao> SecoesLidas() =>
        Secoes.Where(s => Enum.TryParse<AvaliacaoSecao>(s.Value, out _))
            .ToDictionary(s => s.Key, s => Enum.Parse<AvaliacaoSecao>(s.Value!));
}

public class AvaliarViewModel
{
    public required int Numero { get; init; }
    public required string DataDaEdicao { get; init; }
    public required IReadOnlyList<string> SecoesDaEdicao { get; init; }
    public AvaliacaoRegistrada? Existente { get; init; }
    public string? Erro { get; init; }
}

public class AjustesViewModel
{
    public required AvaliacaoRegistrada Avaliacao { get; init; }
}

public class HistoricoViewModel
{
    public required string Apelido { get; init; }
    public required IReadOnlyList<EventoDoHistorico> Eventos { get; init; }
}
