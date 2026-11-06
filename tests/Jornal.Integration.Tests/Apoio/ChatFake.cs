using Microsoft.Extensions.AI;

namespace Jornal.Integration.Tests.Apoio;

/// <summary>
/// <see cref="IChatClient"/> que devolve respostas prontas, em ordem. Uma exceção na fila
/// simula o provider fora do ar. Conta as chamadas para provar as novas tentativas.
/// </summary>
public class ChatFake(params object[] respostas) : IChatClient
{
    private readonly Queue<object> _respostas = new(respostas);

    public int Chamadas { get; private set; }

    /// <summary>As mensagens de cada chamada, na ordem, para conferir o prompt enviado.</summary>
    public List<IReadOnlyList<ChatMessage>> Conversas { get; } = [];

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        Chamadas++;
        Conversas.Add(messages.ToList());
        var proxima = _respostas.Count > 0 ? _respostas.Dequeue() : "";

        if (proxima is Exception e) throw e;
        return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, (string)proxima)));
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose() { }
}
