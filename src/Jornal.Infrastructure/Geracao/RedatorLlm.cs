using Jornal.Core.Comum;
using Jornal.Core.Geracao;
using Jornal.Core.Recuperacao;
using Jornal.Infrastructure.Comum;
using Jornal.Infrastructure.Ia;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpcoesDeChat = Microsoft.Extensions.AI.ChatOptions;

namespace Jornal.Infrastructure.Geracao;

/// <summary>
/// Redator da spec 06: uma chamada por assunto, com o prompt <c>Prompts:Manchetes</c>, validação
/// local e o verificador (RN01). Sem chat configurado, a edição inteira sai no modo extrativo;
/// se o chat falhar no meio, só aquela matéria sai no modo extrativo. A edição nunca depende
/// de um provider externo para existir.
/// </summary>
public class RedatorLlm(
    IChatClient chat,
    IVerificador verificador,
    IOptions<JornalOptions> options,
    ILogger<RedatorLlm> log) : IRedator
{
    /// <summary>JSON inválido ou fora das regras locais: até 2 tentativas por redação.</summary>
    public const int TentativasDeRedacao = 2;

    /// <summary>Reprovada pelo verificador: mais uma redação com "não diga isto" (spec 06).</summary>
    public const int TentativasDeVerificacao = 2;

    public async Task<EdicaoRascunho> RedigirAsync(PautaDaEdicao pauta, CancellationToken ct)
    {
        if (chat is ChatIndisponivel indisponivel)
        {
            log.LogWarning("Chat indisponível, edição no modo extrativo: {Motivo}", indisponivel.Motivo);
            return RedatorExtrativo.Redigir(pauta);
        }

        var modelo = ModeloDePrompt.Ler(await File.ReadAllTextAsync(
            LocalizadorDeArquivos.Resolver(options.Value.Prompts.Manchetes), ct));

        var aprovadas = new List<MateriaRascunho>();
        var descartadas = new List<(MateriaRascunho, string)>();
        var extrativas = 0;

        foreach (var assunto in pauta.Assuntos.Concat(pauta.Sugestoes))
        {
            try
            {
                var (materia, motivo) = await RedigirAssuntoAsync(modelo, assunto, ct);
                if (motivo is null) aprovadas.Add(materia);
                else descartadas.Add((materia, motivo));
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                log.LogWarning(e, "Redação de um assunto de {Secao} falhou; usando o modo extrativo nele", assunto.Secao);
                aprovadas.AddRange(RedatorExtrativo.RedigirAssunto(assunto));
                extrativas++;
            }
        }

        var nomeDoModelo = chat.GetService<ChatClientMetadata>()?.DefaultModelId ?? options.Value.Ai.Chat.Model;
        return new EdicaoRascunho(
            pauta.PerfilId, pauta.PerfilVersao, pauta.Referencia, aprovadas, descartadas,
            modelo.Identificador,
            extrativas == 0 ? nomeDoModelo : $"{nomeDoModelo} + extrativo em {extrativas}");
    }

    private async Task<(MateriaRascunho Materia, string? Motivo)> RedigirAssuntoAsync(
        ModeloDePrompt modelo, Assunto assunto, CancellationToken ct)
    {
        var base_ = assunto.Base.Concat(assunto.Par?.Base ?? []).ToList();
        var relacionados = assunto.Relacionados.Concat(assunto.Par?.Relacionados ?? []).ToList();
        var profundidade = assunto.Tipo == TipoMateria.Sugestao ? Profundidade.Breve : assunto.Profundidade;

        var usuario = ModeloDePrompt.Renderizar(modelo.Usuario, new Dictionary<string, object?>
        {
            ["secao"] = assunto.Secao,
            ["profundidade"] = profundidade.ToString().ToLowerInvariant(),
            ["formato"] = assunto.Formato == FormatoMateria.Duplo ? "duplo" : "simples",
            ["trechos"] = TrechosNoPrompt.Lista(base_),
            ["relacionados"] = TrechosNoPrompt.Lista(relacionados)
        });

        var naoDiga = new List<string>();
        MateriaRascunho? ultima = null;

        for (var verificacao = 1; verificacao <= TentativasDeVerificacao; verificacao++)
        {
            var (materia, motivo) = await RedigirComValidacaoAsync(
                modelo, usuario, naoDiga, base_, relacionados, profundidade, assunto.Formato, ct);
            if (motivo is not null) return (materia with { Assunto = assunto }, motivo);

            ultima = materia;
            var resultado = await verificador.VerificarAsync(materia, base_.Concat(relacionados).ToList(), ct);
            if (resultado.Aprovada) return (materia with { Assunto = assunto }, null);

            naoDiga.AddRange(resultado.NaoSustentadas.Select(a => a.Texto));
            log.LogInformation("Verificador reprovou \"{Titulo}\" ({Tentativa}): {Afirmacoes}",
                materia.Titulo, verificacao, string.Join(" | ", resultado.NaoSustentadas.Select(a => a.Texto)));
        }

        return (ultima! with { Assunto = assunto }, MontadorDeEdicao.MotivoVerificador);
    }

    private async Task<(MateriaRascunho Materia, string? Motivo)> RedigirComValidacaoAsync(
        ModeloDePrompt modelo,
        string usuario,
        IReadOnlyList<string> naoDiga,
        IReadOnlyCollection<TrechoRecuperado> base_,
        IReadOnlyCollection<TrechoRecuperado> relacionados,
        Profundidade profundidade,
        FormatoMateria formato,
        CancellationToken ct)
    {
        string? correcao = null;
        MateriaRascunho? ultima = null;

        for (var tentativa = 1; tentativa <= TentativasDeRedacao; tentativa++)
        {
            var mensagens = new List<ChatMessage>
            {
                new(ChatRole.System, modelo.SistemaComExemplos),
                new(ChatRole.User, Complementar(usuario, correcao, naoDiga))
            };

            string? texto;
            try
            {
                var resposta = await chat.GetResponseAsync(mensagens,
                    new OpcoesDeChat { ResponseFormat = ChatResponseFormat.Json, Temperature = 0.4f }, ct);
                texto = resposta.Text;
            }
            catch (System.ClientModel.ClientResultException e) when (e.Status == 400 && e.Message.Contains("json_validate_failed"))
            {
                texto = null;
            }

            var materia = texto is null ? null : InterpretadorRedacao.LerRedator(texto);
            if (materia is null)
            {
                correcao = "A resposta anterior não era o JSON pedido.";
                continue;
            }

            if (materia.SemBase) return (materia, MontadorDeEdicao.MotivoSemBase);

            var problemas = ValidadorDeMateria.Validar(materia, base_, relacionados, profundidade, formato);
            if (problemas.Count == 0) return (materia, null);

            ultima = materia;
            correcao = $"Corrija a resposta anterior: {string.Join("; ", problemas)}.";
            log.LogInformation("Validação local recusou \"{Titulo}\": {Problemas}", materia.Titulo, correcao);
        }

        return (ultima ?? new MateriaRascunho("", "", "", [], [], false), MontadorDeEdicao.MotivoValidacao);
    }

    private static string Complementar(string usuario, string? correcao, IReadOnlyList<string> naoDiga)
    {
        var texto = usuario;
        if (correcao is not null) texto += $"\n\nATENÇÃO: {correcao}";
        if (naoDiga.Count > 0)
            texto += "\n\nNÃO DIGA (não está nos trechos):\n" + string.Join("\n", naoDiga.Select(a => $"- {a}"));
        return texto;
    }
}

/// <summary>Formata trechos para as listas <c>{{#trechos}}</c> dos prompts: id, fonte, data e texto.</summary>
public static class TrechosNoPrompt
{
    private static readonly TimeZoneInfo Fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    public static List<IReadOnlyDictionary<string, object?>> Lista(IEnumerable<TrechoRecuperado> trechos) =>
        trechos
            .Select(t => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>
            {
                ["id"] = t.RefPrompt,
                ["fonte"] = t.Fonte,
                ["data"] = TimeZoneInfo.ConvertTime(t.PublicadoEm, Fuso).ToString("dd/MM"),
                ["texto"] = t.Texto.ReplaceLineEndings(" ")
            })
            .ToList();
}
