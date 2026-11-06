using Jornal.Core.Comum;
using Jornal.Core.Perfis;
using Jornal.Infrastructure.Comum;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Jornal.Infrastructure.Perfis;

/// <summary>
/// Passo 4 da spec 03: o LLM separa o texto livre em temas específicos e gerais, com o prompt
/// <c>prompts/extrair-temas.v1.md</c>. Duas tentativas; na segunda falha, fallback por frase.
/// </summary>
public class ExtratorDeTemas(
    IChatClient chat,
    IOptions<JornalOptions> options,
    ILogger<ExtratorDeTemas> log) : IExtratorDeTemas
{
    public const int Tentativas = 2;

    public async Task<ExtracaoDeTemas> ExtrairAsync(
        string? textoLivre,
        IReadOnlyDictionary<string, string> categorias,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(textoLivre)) return new ExtracaoDeTemas([], UsouFallback: false);

        var modelo = ModeloDePrompt.Ler(
            await File.ReadAllTextAsync(LocalizadorDeArquivos.Resolver(options.Value.Prompts.ExtrairTemas), ct));

        var usuario = ModeloDePrompt.Renderizar(modelo.Usuario, new Dictionary<string, object?>
        {
            ["categorias"] = categorias
                .Select(c => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>
                {
                    ["slug"] = c.Key,
                    ["nome"] = c.Value
                })
                .ToList(),
            ["texto_livre"] = textoLivre.Trim()
        });

        var mensagens = new List<ChatMessage>
        {
            new(ChatRole.System, modelo.Sistema),
            new(ChatRole.User, usuario)
        };

        var opcoes = new Microsoft.Extensions.AI.ChatOptions { ResponseFormat = ChatResponseFormat.Json, Temperature = 0 };

        for (var tentativa = 1; tentativa <= Tentativas; tentativa++)
        {
            try
            {
                var resposta = await chat.GetResponseAsync(mensagens, opcoes, ct);
                var temas = InterpretadorTemasExtraidos.TentarLer(resposta.Text, categorias);

                if (temas is not null) return new ExtracaoDeTemas(temas, UsouFallback: false);

                log.LogWarning("Extração de temas: JSON inválido na tentativa {Tentativa}: {Resposta}",
                    tentativa, resposta.Text);
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                log.LogWarning(e, "Extração de temas: o LLM falhou na tentativa {Tentativa}", tentativa);
                break;
            }
        }

        return new ExtracaoDeTemas(InterpretadorTemasExtraidos.Fallback(textoLivre), UsouFallback: true);
    }
}
