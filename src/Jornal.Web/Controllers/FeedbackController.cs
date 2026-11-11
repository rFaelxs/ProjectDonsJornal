using Jornal.Core.Comum;
using Jornal.Core.Feedback;
using Jornal.Core.Geracao;
using Jornal.Web.Models;
using Jornal.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace Jornal.Web.Controllers;

/// <summary>
/// Avaliação da edição, confirmação dos ajustes propostos e histórico (spec 08). Nada muda no
/// perfil antes de o leitor marcar e confirmar (RF40, RN10).
/// </summary>
public class FeedbackController(
    PerfilDoNavegador navegador,
    IEdicoesService edicoes,
    IFeedbackService feedback) : Controller
{
    /// <summary>
    /// O formulário de avaliação. <c>?sobre=sobrou</c> ou <c>faltou</c> começa o comentário por essa
    /// palavra, e <c>?sobre=bom</c> já marca 5 estrelas: são os atalhos da página inicial.
    /// </summary>
    [HttpGet("edicoes/{numero:int}/avaliar")]
    public async Task<IActionResult> Avaliar(int numero, [FromQuery] string? sobre, CancellationToken ct)
    {
        if (await navegador.ObterAsync(Request, ct) is not { } perfil) return RedirectToAction("Novo", "Perfil");
        return await Formulario(perfil.UsuarioId, numero, null, ct, sobre);
    }

    [HttpPost("edicoes/{numero:int}/avaliar")]
    public async Task<IActionResult> Avaliar(int numero, FormularioAvaliacao form, CancellationToken ct)
    {
        if (await navegador.ObterAsync(Request, ct) is not { } perfil) return RedirectToAction("Novo", "Perfil");

        try
        {
            await feedback.AvaliarAsync(perfil.UsuarioId, numero,
                new NovaAvaliacao(form.Nota, form.SecoesLidas(), form.Comentario, form.NovoTopico), ct);
        }
        catch (RegraNegocioException e)
        {
            return await Formulario(perfil.UsuarioId, numero, e.Message, ct);
        }

        return RedirectToAction(nameof(Ajustes), new { numero });
    }

    /// <summary>A tela de confirmação: cada ajuste proposto em linguagem natural, com checkbox (RF40).</summary>
    [HttpGet("edicoes/{numero:int}/ajustes")]
    public async Task<IActionResult> Ajustes(int numero, CancellationToken ct)
    {
        if (await navegador.ObterAsync(Request, ct) is not { } perfil) return RedirectToAction("Novo", "Perfil");
        if (await feedback.ObterAsync(perfil.UsuarioId, numero, ct) is not { } avaliacao) return RedirectToAction(nameof(Avaliar), new { numero });

        return View(new AjustesViewModel { Avaliacao = avaliacao });
    }

    [HttpPost("edicoes/{numero:int}/ajustes")]
    public async Task<IActionResult> Confirmar(int numero, string acao, List<Guid> confirmados, CancellationToken ct)
    {
        if (await navegador.ObterAsync(Request, ct) is not { } perfil) return RedirectToAction("Novo", "Perfil");
        if (await feedback.ObterAsync(perfil.UsuarioId, numero, ct) is not { } avaliacao) return NotFound();

        try
        {
            var marcados = acao == "confirmar" ? confirmados : [];
            var versao = await feedback.ConfirmarAsync(perfil.UsuarioId, avaliacao.AvaliacaoId, marcados, ct);

            TempData["Aviso"] = versao is { } v
                ? $"Perfil atualizado para a versão {v}. As mudanças valem a partir da próxima edição."
                : "Nada foi alterado no seu perfil.";
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            TempData["Aviso"] = "Não foi possível gerar o vetor do tema novo agora (o Ollama não respondeu). Nada foi alterado; tente de novo.";
            return RedirectToAction(nameof(Ajustes), new { numero });
        }

        return RedirectToAction(nameof(Historico));
    }

    [HttpGet("historico")]
    public async Task<IActionResult> Historico(CancellationToken ct)
    {
        if (await navegador.ObterAsync(Request, ct) is not { } perfil) return RedirectToAction("Novo", "Perfil");

        return View(new HistoricoViewModel
        {
            Apelido = perfil.Apelido,
            Eventos = await feedback.HistoricoAsync(perfil.UsuarioId, ct)
        });
    }

    private async Task<IActionResult> Formulario(Guid usuarioId, int numero, string? erro, CancellationToken ct, string? sobre = null)
    {
        var edicao = await edicoes.ObterAsync(usuarioId, numero, ct);
        if (edicao is null || edicao.Status != StatusEdicao.Pronta) return NotFound();

        return View("Avaliar", new AvaliarViewModel
        {
            Numero = numero,
            DataDaEdicao = edicao.DataRef.ToString("dd/MM/yyyy"),
            SecoesDaEdicao = edicao.Materias.Where(MontadorDeEdicao.Publicada)
                .OrderBy(m => m.Ordem).Select(m => m.Secao).Distinct().ToList(),
            Existente = await feedback.ObterAsync(usuarioId, numero, ct),
            NotaInicial = sobre == "bom" ? 5 : null,
            ComentarioInicial = sobre switch { "sobrou" => "Sobrou: ", "faltou" => "Faltou: ", _ => null },
            Erro = erro
        });
    }
}
