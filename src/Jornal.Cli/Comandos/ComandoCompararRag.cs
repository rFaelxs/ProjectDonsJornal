using System.Globalization;
using Jornal.Core.Comum;
using Jornal.Core.Geracao;
using Jornal.Infrastructure.Ia;
using Jornal.Infrastructure.Persistencia;
using Jornal.Infrastructure.Recuperacao;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpcoesDeChat = Microsoft.Extensions.AI.ChatOptions;

namespace Jornal.Cli.Comandos;

/// <summary>
/// <c>comparar-rag --tema "texto"</c> (spec 09, momento "com × sem RAG" da demo). Faz a mesma
/// pergunta ao mesmo chat: de um lado sem contexto, do outro com os trechos recuperados do acervo
/// das últimas 24 horas. As fontes da coluna da direita vêm do acervo, não do modelo (RF31).
/// </summary>
public static class ComandoCompararRag
{
    public const int MaximoDeTrechos = 6;

    private const string SistemaSemContexto =
        "Você responde em português do Brasil, em até 6 linhas. Se não souber, diga que não sabe.";

    private const string SistemaComContexto =
        "Você responde em português do Brasil, em até 6 linhas, usando SOMENTE os TRECHOS fornecidos. " +
        "Se os trechos não tratam do assunto, diga que não encontrou. Cite o id do trecho entre colchetes.";

    public static async Task<int> ExecutarAsync(IServiceProvider sp, Argumentos args, CancellationToken ct)
    {
        var tema = args.Valor("tema");
        if (string.IsNullOrWhiteSpace(tema))
        {
            Console.Error.WriteLine("Uso: jornal comparar-rag --tema \"cibersegurança\" [--horas 24]");
            return 64;
        }

        using var escopo = sp.CreateScope();
        var s = escopo.ServiceProvider;
        var opcoes = s.GetRequiredService<IOptions<JornalOptions>>().Value;
        var chat = s.GetRequiredService<IChatClient>();
        var horas = int.TryParse(args.Valor("horas"), out var h) ? h : opcoes.Recuperacao.JanelaHoras;

        var vetor = (await s.GetRequiredService<IEmbeddingGenerator<string, Embedding<float>>>()
            .GenerateAsync([tema], cancellationToken: ct))[0].Vector.ToArray();
        var agora = DateTimeOffset.UtcNow;
        var trechos = (await s.GetRequiredService<BuscaVetorial>().BuscarAsync(vetor, agora.AddHours(-horas), agora, null, 12, ct))
            .Where(t => t.Similaridade >= opcoes.Recuperacao.LimiarSimilaridade)
            .Take(MaximoDeTrechos)
            .ToList();

        var fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
        string Data(DateTimeOffset d) => TimeZoneInfo.ConvertTime(d, fuso).ToString("dd/MM", CultureInfo.InvariantCulture);

        Console.WriteLine($"Pergunta: \"Quais as notícias de hoje sobre {tema}?\"");
        Console.WriteLine($"Trechos recuperados (últimas {horas}h, similaridade ≥ {opcoes.Recuperacao.LimiarSimilaridade:F2}): {trechos.Count}");
        for (var i = 0; i < trechos.Count; i++)
            Console.WriteLine($"  [t_{i + 1}] {trechos[i].Similaridade:F3}  {trechos[i].Fonte}, {Data(trechos[i].PublicadoEm)}  {ComandoPauta.Corta(trechos[i].Titulo ?? trechos[i].Texto, 70)}");

        if (chat is ChatIndisponivel indisponivel)
        {
            Console.Error.WriteLine();
            Console.Error.WriteLine($"Chat indisponível: {indisponivel.Motivo}");
            return 69;
        }

        var pergunta = $"Quais as notícias de hoje sobre {tema}?";
        var contexto = trechos.Count == 0
            ? "(nenhum trecho encontrado)"
            : string.Join('\n', trechos.Select((t, i) => $"[t_{i + 1}] ({t.Fonte}, {Data(t.PublicadoEm)}) {t.Texto.ReplaceLineEndings(" ")}"));

        try
        {
            var sem = await chat.GetResponseAsync(
                [new(ChatRole.System, SistemaSemContexto), new(ChatRole.User, pergunta)],
                new OpcoesDeChat { Temperature = 0 }, ct);
            var com = await chat.GetResponseAsync(
                [new(ChatRole.System, SistemaComContexto), new(ChatRole.User, $"{pergunta}\n\nTRECHOS:\n{contexto}")],
                new OpcoesDeChat { Temperature = 0 }, ct);

            var fontes = trechos.Count == 0
                ? ""
                : "\n\nFontes: " + string.Join(" · ", trechos.Select(t => $"{t.Fonte}, {Data(t.PublicadoEm)}").Distinct());

            Console.WriteLine();
            Console.WriteLine(LadoALado.Colunas("SEM RAG: o modelo sozinho", sem.Text.Trim(), "COM RAG: só os trechos do acervo", com.Text.Trim() + fontes));
            return 0;
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            Console.Error.WriteLine($"\nO chat falhou: {e.Message}");
            return 69;
        }
    }
}
