using Jornal.Core.Comum;
using Jornal.Core.Geracao;
using Jornal.Core.Recuperacao;
using Jornal.Infrastructure.Comum;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpcoesDeChat = Microsoft.Extensions.AI.ChatOptions;

namespace Jornal.Infrastructure.Geracao;

/// <summary>
/// Segunda chamada ao LLM (RN01, RN05): lista as afirmações da matéria e marca cada uma como
/// sustentada ou não pelos trechos, com o prompt <c>Prompts:Verificador</c> e temperatura 0.
/// Sem um JSON válido em duas tentativas, lança: o redator troca a matéria pela versão
/// extrativa, que é segura por construção.
/// </summary>
public class VerificadorLlm(
    IChatClient chat,
    IOptions<JornalOptions> options,
    ILogger<VerificadorLlm> log) : IVerificador
{
    public const int Tentativas = 2;

    public async Task<VerificacaoResultado> VerificarAsync(
        MateriaRascunho materia, IReadOnlyList<TrechoRecuperado> baseDeTrechos, CancellationToken ct)
    {
        var modelo = ModeloDePrompt.Ler(await File.ReadAllTextAsync(
            LocalizadorDeArquivos.Resolver(options.Value.Prompts.Verificador), ct));

        var usuario = ModeloDePrompt.Renderizar(modelo.Usuario, new Dictionary<string, object?>
        {
            ["trechos"] = TrechosNoPrompt.Lista(baseDeTrechos),
            ["titulo"] = materia.Titulo,
            ["linha_fina"] = materia.LinhaFina,
            ["texto"] = materia.Texto,
            ["status"] = materia.Relacionados
                .Where(r => r.Status is not null)
                .Select(r => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?> { ["valor"] = r.Status })
                .ToList()
        });

        var mensagens = new List<ChatMessage>
        {
            new(ChatRole.System, modelo.SistemaComExemplos),
            new(ChatRole.User, usuario)
        };

        for (var tentativa = 1; tentativa <= Tentativas; tentativa++)
        {
            string? texto;
            try
            {
                var resposta = await chat.GetResponseAsync(mensagens,
                    new OpcoesDeChat { ResponseFormat = ChatResponseFormat.Json, Temperature = 0 }, ct);
                texto = resposta.Text;
            }
            catch (System.ClientModel.ClientResultException e) when (e.Status == 400 && e.Message.Contains("json_validate_failed"))
            {
                texto = null;
            }

            if (texto is not null && InterpretadorRedacao.LerVerificador(texto) is { } resultado) return resultado;

            log.LogWarning("Verificador devolveu JSON inválido na tentativa {Tentativa}", tentativa);
        }

        throw new InvalidOperationException("O verificador não devolveu um JSON válido.");
    }
}
