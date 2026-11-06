using Jornal.Core.Geracao;
using Jornal.Core.Perfis;
using Jornal.Web.Models;
using Jornal.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace Jornal.Web.Controllers;

/// <summary>Página inicial e páginas de erro.</summary>
public class HomeController(IPerfilService perfis, IEdicoesService edicoes, TimeProvider relogio) : Controller
{
    /// <summary>
    /// A edição de hoje, ou o convite para o onboarding. Se a de hoje falhou, mostra a última
    /// pronta com o aviso (RN09).
    /// </summary>
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var categorias = await perfis.ListarCategoriasAsync(ct);
        var perfil = (ApelidoDoNavegador.Ler(Request) is { } apelido ? await perfis.ObterAsync(apelido, ct) : null)
                     ?? await perfis.ObterAsync(null, ct);

        ResumoDaEdicao? deHoje = null, ultimaPronta = null;
        if (perfil is not null)
        {
            var fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
            var hoje = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(relogio.GetUtcNow(), fuso).DateTime);
            deHoje = await edicoes.DoDiaAsync(perfil.UsuarioId, hoje, ct);
            ultimaPronta = await edicoes.UltimaProntaAsync(perfil.UsuarioId, ct);
        }

        return View(new InicioViewModel
        {
            Perfil = perfil,
            CategoriasDisponiveis = categorias.Count(c => c.Disponivel),
            EdicaoDeHoje = deHoje,
            UltimaPronta = ultimaPronta
        });
    }

    public IActionResult Erro() => View();

    public IActionResult NaoEncontrado() => View();
}
