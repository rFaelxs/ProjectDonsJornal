using System.ClientModel;
using Jornal.Core.Comum;
using Microsoft.Extensions.AI;
using OllamaSharp;
using OpenAI;

namespace Jornal.Infrastructure.Ia;

/// <summary>
/// Cria o <see cref="IChatClient"/> a partir de <c>Jornal:Ai:Chat</c> (spec 00). O resto do
/// sistema só conhece a interface, então trocar de provider é só configuração.
/// </summary>
public static class FabricaDeChat
{
    public const string Ollama = "Ollama";
    public const string OpenAICompatible = "OpenAICompatible";

    /// <summary>
    /// <c>Ollama</c> usa o servidor local. <c>OpenAICompatible</c> serve para qualquer API no
    /// formato da OpenAI (Groq, OpenAI, OpenRouter...), com <c>Endpoint</c>, <c>Model</c> e
    /// <c>ApiKey</c>. Sem chave, devolve um <see cref="ChatIndisponivel"/> em vez de falhar na
    /// partida: o site e o CLI continuam de pé e quem chamar o chat recebe o motivo.
    /// </summary>
    public static IChatClient Criar(Jornal.Core.Comum.ChatOptions opcoes) => opcoes.Provider switch
    {
        Ollama => new OllamaApiClient(
            new HttpClient
            {
                BaseAddress = new Uri(opcoes.Endpoint),
                Timeout = TimeSpan.FromSeconds(opcoes.TimeoutSegundos)
            },
            opcoes.Model),

        OpenAICompatible when string.IsNullOrWhiteSpace(opcoes.ApiKey) => new ChatIndisponivel(
            $"Jornal:Ai:Chat:ApiKey não configurada para {opcoes.Endpoint}. " +
            "Defina com: dotnet user-secrets set \"Jornal:Ai:Chat:ApiKey\" \"<sua chave>\" --project src/Jornal.Web"),

        OpenAICompatible => new OpenAI.Chat.ChatClient(
                opcoes.Model,
                new ApiKeyCredential(opcoes.ApiKey!),
                new OpenAIClientOptions
                {
                    Endpoint = new Uri(opcoes.Endpoint),
                    NetworkTimeout = TimeSpan.FromSeconds(opcoes.TimeoutSegundos)
                })
            .AsIChatClient(),

        _ => throw new NotSupportedException(
            $"Provider de chat '{opcoes.Provider}' desconhecido. Use '{Ollama}' ou '{OpenAICompatible}'.")
    };
}

/// <summary>
/// Chat configurado pela metade (falta a chave). Toda chamada falha com a instrução de como
/// configurar; a extração de temas cai no fallback e o <c>jornal status</c> mostra o motivo.
/// </summary>
public sealed class ChatIndisponivel(string motivo) : IChatClient
{
    public string Motivo { get; } = motivo;

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, Microsoft.Extensions.AI.ChatOptions? options = null,
        CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException(Motivo);

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, Microsoft.Extensions.AI.ChatOptions? options = null,
        CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException(Motivo);

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceType.IsInstanceOfType(this) ? this : null;

    public void Dispose() { }
}
