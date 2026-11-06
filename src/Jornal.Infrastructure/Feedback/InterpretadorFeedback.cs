using System.Text.Json.Nodes;
using Jornal.Core.Comum;
using Jornal.Core.Feedback;
using Jornal.Infrastructure.Comum;
using Jornal.Infrastructure.Ia;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpcoesDeChat = Microsoft.Extensions.AI.ChatOptions;

namespace Jornal.Infrastructure.Feedback;

/// <summary>
/// Interpreta o feedback com o LLM e o prompt <c>Prompts:InterpretarFeedback</c> (RF39). Sem chat
/// configurado, ou se ele falhar duas vezes, cai nas regras locais: o feedback nunca fica
/// parado por causa de um provider. Nos dois caminhos, o resultado passa pelo mesmo pipeline
/// de validação (descarta o inválido, escreve a descrição e garante o novo tópico).
/// </summary>
public class InterpretadorFeedback(
    IChatClient chat,
    IOptions<JornalOptions> options,
    ILogger<InterpretadorFeedback> log) : IInterpretadorFeedback
{
    public const int Tentativas = 2;

    public async Task<ResultadoDaInterpretacao> InterpretarAsync(ContextoDeFeedback ctx, CancellationToken ct)
    {
        if (chat is ChatIndisponivel || !TemAlgoParaInterpretar(ctx))
            return InterpretadorPorRegras.Interpretar(ctx);

        try
        {
            var modelo = ModeloDePrompt.Ler(await File.ReadAllTextAsync(
                LocalizadorDeArquivos.Resolver(options.Value.Prompts.InterpretarFeedback), ct));

            var mensagens = new List<ChatMessage>
            {
                new(ChatRole.System, modelo.SistemaComExemplos),
                new(ChatRole.User, ModeloDePrompt.Renderizar(modelo.Usuario, Valores(ctx)))
            };

            for (var tentativa = 1; tentativa <= Tentativas; tentativa++)
            {
                var resposta = await chat.GetResponseAsync(mensagens,
                    new OpcoesDeChat { ResponseFormat = ChatResponseFormat.Json, Temperature = 0 }, ct);

                if (LerAjustes(resposta.Text) is { } propostos)
                    return new ResultadoDaInterpretacao(
                        PipelineDeAjustes.Finalizar(propostos, ctx, (a, motivo) =>
                            log.LogInformation("Ajuste {Tipo} descartado: {Motivo}", a.Tipo, motivo)),
                        PorRegras: false);

                log.LogWarning("Interpretador devolveu JSON inválido na tentativa {Tentativa}", tentativa);
            }
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            log.LogWarning(e, "O chat falhou ao interpretar o feedback; usando as regras locais");
        }

        return InterpretadorPorRegras.Interpretar(ctx);
    }

    /// <summary>A nota sozinha não gera ajuste (spec 08): sem comentário nem tópico, não há o que perguntar ao LLM.</summary>
    private static bool TemAlgoParaInterpretar(ContextoDeFeedback ctx) =>
        !string.IsNullOrWhiteSpace(ctx.Comentario) || !string.IsNullOrWhiteSpace(ctx.NovoTopico);

    private static Dictionary<string, object?> Valores(ContextoDeFeedback ctx)
    {
        static string Texto(Profundidade p) => p.ToString().ToLowerInvariant();
        static IReadOnlyDictionary<string, object?> Linha(params (string, object?)[] c) =>
            c.ToDictionary(x => x.Item1, x => x.Item2);

        return new Dictionary<string, object?>
        {
            ["categorias"] = ctx.Categorias.Select(c => Linha(
                ("slug", c.Slug), ("id", c.Id), ("prioridade", c.Prioridade), ("profundidade", Texto(c.Profundidade)))).ToList(),
            ["temas"] = ctx.Temas.Select(t => Linha(
                ("tipo", t.Tipo.ToString().ToLowerInvariant()), ("texto", t.Texto), ("id", t.Id),
                ("prioridade", t.Prioridade), ("profundidade", Texto(t.Profundidade)))).ToList(),
            ["secoes"] = ctx.Secoes.Select(s => Linha(("nome", s.Key), ("avaliacao", s.Value.ToString()))).ToList(),
            ["catalogo"] = ctx.Catalogo.Where(c => c.Disponivel).Select(c => Linha(("slug", c.Slug), ("nome", c.Nome))).ToList(),
            ["nota"] = ctx.Nota,
            ["comentario"] = ctx.Comentario ?? "",
            ["novo_topico"] = ctx.NovoTopico ?? ""
        };
    }

    /// <summary>Lê <c>{"ajustes": [...]}</c>. Tipo fora do conjunto fechado é ignorado. Null se não for o JSON pedido.</summary>
    public static IReadOnlyList<AjustePerfilProposto>? LerAjustes(string? resposta)
    {
        if (string.IsNullOrWhiteSpace(resposta)) return null;

        var inicio = resposta.IndexOf('{');
        var fim = resposta.LastIndexOf('}');
        if (inicio < 0 || fim <= inicio) return null;

        try
        {
            if (JsonNode.Parse(resposta[inicio..(fim + 1)]) is not JsonObject raiz || raiz["ajustes"] is not JsonArray lista)
                return null;

            var resultado = new List<AjustePerfilProposto>();
            foreach (var item in lista.OfType<JsonObject>())
            {
                if (!TentarTipo(item["tipo"]?.ToString(), out var tipo) || item["payload"] is not JsonObject payload) continue;
                resultado.Add(new AjustePerfilProposto(tipo, payload.ToJsonString(), item["justificativa"]?.ToString() ?? ""));
            }

            return resultado;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    private static bool TentarTipo(string? texto, out TipoAjuste tipo)
    {
        tipo = default;
        return !string.IsNullOrWhiteSpace(texto) &&
               Enum.TryParse(texto.Replace("_", ""), ignoreCase: true, out tipo) &&
               Enum.IsDefined(tipo);
    }
}
