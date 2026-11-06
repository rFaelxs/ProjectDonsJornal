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

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        Chamadas++;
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
