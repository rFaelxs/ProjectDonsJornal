using Jornal.Core.Ciclo;
using Jornal.Core.Comum;
using Jornal.Core.Geracao;
using Jornal.Core.Perfis;
using Jornal.Infrastructure.Comum;
using Jornal.Web.Models;
using Jornal.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Jornal.Web.Controllers;

/// <summary>
/// Entrega na página web (spec 07, RF35): lista das edições, leitura em HTML e o PDF. As
/// edições são as do perfil deste navegador.
/// </summary>
[Route("edicoes")]
public class EdicoesController(
    IPerfilService perfis,
    IEdicoesService edicoes,
    ICicloDiario ciclo,
    IOptions<JornalOptions> options) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if (await PerfilAsync(ct) is not { } perfil) return RedirectToAction("Novo", "Perfil");

        return View(new EdicoesViewModel
        {
            Apelido = perfil.Apelido,
            Edicoes = await edicoes.ListarAsync(perfil.UsuarioId, ct)
        });
    }

    /// <summary>A edição em HTML, com o mesmo conteúdo do PDF e a lista do que foi descartado.</summary>
    [HttpGet("{numero:int}")]
    public async Task<IActionResult> Ver(int numero, CancellationToken ct)
    {
        if (await PerfilAsync(ct) is not { } perfil) return RedirectToAction("Novo", "Perfil");
        if (await edicoes.ObterAsync(perfil.UsuarioId, numero, ct) is not { } edicao) return NotFound();

        var resumo = (await edicoes.ListarAsync(perfil.UsuarioId, ct)).First(r => r.Numero == numero);
        var fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

        return View(new EdicaoViewModel
        {
            Resumo = resumo,
            Impressa = EdicaoImpressa.De(edicao, options.Value.Edicao.Nome, null, fuso,
                edicao.GeradaEm ?? DateTimeOffset.UtcNow),
            Descartadas = edicao.Materias
                .Where(m => !MontadorDeEdicao.Publicada(m))
                .OrderBy(m => m.Ordem)
                .Select(m => (m.Titulo, m.MotivoDescarte ?? ""))
                .ToList()
        });
    }

    [HttpGet("{numero:int}/pdf")]
    public async Task<IActionResult> Pdf(int numero, CancellationToken ct)
    {
        if (await PerfilAsync(ct) is not { } perfil) return RedirectToAction("Novo", "Perfil");

        var resumo = (await edicoes.ListarAsync(perfil.UsuarioId, ct)).FirstOrDefault(r => r.Numero == numero);
        if (resumo?.PdfCaminho is null) return NotFound();

        var caminho = LocalizadorDeArquivos.NoProjeto(resumo.PdfCaminho);
        if (!System.IO.File.Exists(caminho)) return NotFound();

        return PhysicalFile(caminho, "application/pdf", $"edicao-{numero}-{resumo.DataRef:yyyy-MM-dd}.pdf");
    }

    /// <summary>
    /// Gera a edição de hoje na hora, com o acervo já coletado. É o "gerar ao vivo" da demo; a
    /// coleta fica com o agendador e o CLI, porque leva minutos.
    /// </summary>
    [HttpPost("gerar")]
    public async Task<IActionResult> Gerar(bool refazer, CancellationToken ct)
    {
        if (await PerfilAsync(ct) is not { } perfil) return RedirectToAction("Novo", "Perfil");

        try
        {
            var resultado = await ciclo.ExecutarAsync(new PedidoDeCiclo(perfil.UsuarioId, SemColeta: true, Refazer: refazer), ct);
            TempData["Aviso"] = resultado.Sucesso
                ? "Edição gerada."
                : $"Não foi possível gerar a edição ({resultado.Erro}).";
        }
        catch (RegraNegocioException e)
        {
            TempData["Aviso"] = e.Message;
        }

        return RedirectToAction("Index", "Home");
    }

    private async Task<PerfilAtual?> PerfilAsync(CancellationToken ct) =>
        (ApelidoDoNavegador.Ler(Request) is { } apelido ? await perfis.ObterAsync(apelido, ct) : null)
        ?? await perfis.ObterAsync(null, ct);
}
