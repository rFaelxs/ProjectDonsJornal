using Jornal.Core.Perfis;
using Jornal.Web.Models;
using Jornal.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace Jornal.Web.Controllers;

/// <summary>Página inicial e páginas de erro.</summary>
public class HomeController(IPerfilService perfis) : Controller
{
    /// <summary>Resumo do perfil ou o convite para o onboarding.</summary>
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var categorias = await perfis.ListarCategoriasAsync(ct);

        return View(new InicioViewModel
        {
            Perfil = (ApelidoDoNavegador.Ler(Request) is { } apelido ? await perfis.ObterAsync(apelido, ct) : null)
                     ?? await perfis.ObterAsync(null, ct),
            CategoriasDisponiveis = categorias.Count(c => c.Disponivel)
        });
    }

    public IActionResult Erro() => View();

    public IActionResult NaoEncontrado() => View();
}
