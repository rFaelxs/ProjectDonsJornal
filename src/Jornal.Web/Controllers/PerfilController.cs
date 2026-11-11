using Jornal.Core.Comum;
using Jornal.Core.Perfis;
using Jornal.Web.Models;
using Jornal.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Jornal.Web.Controllers;

/// <summary>
/// Onboarding (<c>/perfil/novo</c>) e edição (<c>/perfil/editar</c>) do perfil, spec 03.
/// Cada passo é um POST para <see cref="Passo"/>; as regras ficam no Model
/// (<see cref="IPerfilService"/> e <see cref="RegrasPerfil"/>).
/// </summary>
[Route("perfil")]
public class PerfilController(
    IPerfilService perfis,
    ProtetorDeEstado protetor,
    TimeProvider relogio,
    IOptions<JornalOptions> options) : Controller
{
    private int CategoriasExigidas => options.Value.Perfil.CategoriasExigidas;

    /// <summary>O perfil salvo. Sem perfil, manda para o onboarding.</summary>
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var perfil = await PerfilDoNavegadorAsync(ct);
        if (perfil is null) return RedirectToAction(nameof(Novo));

        ApelidoDoNavegador.Gravar(Response, perfil.Apelido);
        return View(new PerfilViewModel
        {
            Perfil = perfil,
            Catalogo = await perfis.ListarCategoriasAsync(ct)
        });
    }

    /// <summary>Passo 1 do onboarding.</summary>
    [HttpGet("novo")]
    public async Task<IActionResult> Novo(CancellationToken ct) =>
        await Exibir(PassoOnboarding.Consentimento, new EstadoOnboarding(), ct);

    /// <summary>
    /// Abre o assistente no passo 2 com o perfil atual preenchido. Com <c>?passo=Horario</c>, vai
    /// direto ao horário: é o atalho "Alterar horário" da página inicial.
    /// </summary>
    [HttpGet("editar")]
    public async Task<IActionResult> Editar([FromQuery] PassoOnboarding? passo, CancellationToken ct)
    {
        var perfil = await PerfilDoNavegadorAsync(ct);
        if (perfil is null) return RedirectToAction(nameof(Novo));

        var estado = new EstadoOnboarding
        {
            Edicao = true,
            Apelido = perfil.Apelido,
            ConsentimentoEm = perfil.ConsentimentoEm,
            Categorias = perfil.Categorias.ToList(),
            TextoLivre = perfil.TextoLivre,
            TextoExtraido = perfil.TextoLivre,
            Temas = perfil.Temas.ToList(),
            Sugestoes = perfil.Sugestoes.ToList(),
            Horario = perfil.Horario
        };

        return await Exibir(passo == PassoOnboarding.Horario ? PassoOnboarding.Horario : PassoOnboarding.Categorias, estado, ct);
    }

    /// <summary>Recebe um passo, valida, e mostra o próximo (ou o anterior, ao voltar).</summary>
    [HttpPost("passo")]
    public async Task<IActionResult> Passo(FormularioOnboarding form, CancellationToken ct)
    {
        var estado = protetor.Abrir(form.Estado);
        if (estado is null)
            return RedirectToAction(nameof(Novo));

        if (form.Acao == "voltar")
            return await Exibir(Anterior(estado.Passo, estado), estado, ct);

        return estado.Passo switch
        {
            PassoOnboarding.Consentimento => await ConsentimentoAsync(form, estado, ct),
            PassoOnboarding.Categorias => await CategoriasAsync(form, estado, ct),
            PassoOnboarding.TextoLivre => await TextoLivreAsync(form, estado, ct),
            PassoOnboarding.Temas => await TemasAsync(form, estado, ct),
            PassoOnboarding.Sugestoes => await SugestoesAsync(form, estado, ct),
            PassoOnboarding.Horario => await SalvarAsync(form, estado, ct),
            _ => BadRequest()
        };
    }

    private async Task<IActionResult> ConsentimentoAsync(FormularioOnboarding form, EstadoOnboarding estado, CancellationToken ct)
    {
        if (!form.Consentimento)
            ModelState.AddModelError(nameof(form.Consentimento), "É preciso aceitar o termo para continuar.");
        if (string.IsNullOrWhiteSpace(form.Apelido))
            ModelState.AddModelError(nameof(form.Apelido), "Escolha um apelido.");
        else if (await perfis.ObterAsync(form.Apelido, ct) is not null)
            ModelState.AddModelError(nameof(form.Apelido), "Este apelido já tem perfil. Use \"Editar perfil\".");

        estado.Apelido = form.Apelido?.Trim() ?? "";
        if (!ModelState.IsValid) return await Exibir(PassoOnboarding.Consentimento, estado, ct);

        estado.ConsentimentoEm = relogio.GetUtcNow();
        return await Exibir(PassoOnboarding.Categorias, estado, ct);
    }

    private async Task<IActionResult> CategoriasAsync(FormularioOnboarding form, EstadoOnboarding estado, CancellationToken ct)
    {
        var catalogo = await perfis.ListarCategoriasAsync(ct);
        var disponiveis = catalogo.Where(c => c.Disponivel).ToDictionary(c => c.Id);
        var ids = form.CategoriasIds.Where(disponiveis.ContainsKey).ToList();

        estado.Categorias = ids
            .Select(id => new EscolhaDeCategoria(id,
                disponiveis[id].Subtemas.Select(s => s.Id).Where(form.SubtemasIds.Contains).ToList()))
            .ToList();

        try
        {
            RegrasPerfil.ValidarCategorias(ids, CategoriasExigidas);
        }
        catch (RegraNegocioException e)
        {
            ModelState.AddModelError(nameof(form.CategoriasIds), e.Message);
            return await Exibir(PassoOnboarding.Categorias, estado, ct);
        }

        estado.Temas = estado.Temas
            .Select(t => t.CategoriaId is { } c && !ids.Contains(c) ? t with { CategoriaId = null } : t)
            .ToList();

        return await Exibir(PassoOnboarding.TextoLivre, estado, ct);
    }

    private async Task<IActionResult> TextoLivreAsync(FormularioOnboarding form, EstadoOnboarding estado, CancellationToken ct)
    {
        estado.TextoLivre = string.IsNullOrWhiteSpace(form.TextoLivre) ? null : form.TextoLivre.Trim();

        if (estado.TextoLivre != estado.TextoExtraido)
        {
            var extracao = await perfis.ExtrairTemasAsync(
                estado.TextoLivre, estado.Categorias.Select(c => c.CategoriaId).ToList(), ct);
            var catalogo = await perfis.ListarCategoriasAsync(ct);

            estado.Temas = extracao.Temas
                .Select(t => new TemaConfirmado(t.Texto, t.Tipo,
                    catalogo.FirstOrDefault(c => c.Slug == t.CategoriaSlug)?.Id))
                .ToList();
            estado.TextoExtraido = estado.TextoLivre;
            estado.ExtracaoUsouFallback = extracao.UsouFallback;
        }

        return await Exibir(PassoOnboarding.Temas, estado, ct);
    }

    private async Task<IActionResult> TemasAsync(FormularioOnboarding form, EstadoOnboarding estado, CancellationToken ct)
    {
        var escolhidas = estado.Categorias.Select(c => c.CategoriaId).ToHashSet();

        estado.Temas = form.Temas
            .Where(l => !l.Remover && !string.IsNullOrWhiteSpace(l.Texto))
            .Select(l => new TemaConfirmado(l.Texto!.Trim(), l.Tipo,
                l.CategoriaId is { } c && escolhidas.Contains(c) ? c : null))
            .DistinctBy(t => (RegrasPerfil.Normalizar(t.Texto), t.Tipo))
            .ToList();

        IReadOnlyList<SugestaoProposta> propostas;
        try
        {
            propostas = await perfis.SugerirAuxiliaresAsync(estado.Categorias, estado.Temas, ct);
            estado.SugestoesIndisponiveis = false;
        }
        catch (Exception e) when (EhFalhaDeInfraestrutura(e, ct))
        {
            propostas = [];
            estado.SugestoesIndisponiveis = true;
        }

        var agora = relogio.GetUtcNow();
        var anteriores = estado.Sugestoes.ToDictionary(s => OnboardingViewModel.ChaveDaSugestao(s.Sugestao));

        var novas = propostas
            .Select(p => anteriores.TryGetValue(OnboardingViewModel.ChaveDaSugestao(p), out var r)
                ? r with { Sugestao = p }
                : new RespostaDeSugestao(p, RespostaSugestao.Pendente, agora, null))
            .ToList();

        var foraDaLista = estado.Sugestoes
            .Where(s => s.Resposta == RespostaSugestao.Aceito &&
                        novas.All(n => OnboardingViewModel.ChaveDaSugestao(n.Sugestao) != OnboardingViewModel.ChaveDaSugestao(s.Sugestao)) &&
                        !escolhidas.Contains(s.Sugestao.CategoriaId));

        estado.Sugestoes = [.. novas, .. foraDaLista];
        return await Exibir(PassoOnboarding.Sugestoes, estado, ct);
    }

    private async Task<IActionResult> SugestoesAsync(FormularioOnboarding form, EstadoOnboarding estado, CancellationToken ct)
    {
        var agora = relogio.GetUtcNow();

        estado.Sugestoes = estado.Sugestoes
            .Select(s =>
            {
                if (!form.Respostas.TryGetValue(OnboardingViewModel.ChaveDaSugestao(s.Sugestao), out var resposta) ||
                    resposta == s.Resposta)
                    return s;

                return s with
                {
                    Resposta = resposta,
                    RespondidoEm = resposta == RespostaSugestao.Pendente ? null : agora
                };
            })
            .ToList();

        return await Exibir(PassoOnboarding.Horario, estado, ct);
    }

    private async Task<IActionResult> SalvarAsync(FormularioOnboarding form, EstadoOnboarding estado, CancellationToken ct)
    {
        estado.Horario = form.Horario ?? estado.Horario;

        try
        {
            await perfis.SalvarAsync(new PerfilRascunho(
                estado.Apelido, estado.ConsentimentoEm, estado.Categorias, estado.TextoLivre,
                estado.Temas, estado.Sugestoes, estado.Horario), ct);
        }
        catch (RegraNegocioException e)
        {
            ModelState.AddModelError("", $"{e.Regra}: {e.Message}");
            var passo = e.Regra is "RN07" or "RN08" ? PassoOnboarding.Categorias : PassoOnboarding.Horario;
            return await Exibir(passo, estado, ct);
        }
        catch (Exception e) when (EhFalhaDeInfraestrutura(e, ct))
        {
            ModelState.AddModelError("",
                "Não foi possível gerar os embeddings dos temas agora: o Ollama não respondeu a tempo. " +
                "Nada foi perdido; confira se ele está de pé e clique em Salvar de novo.");
            return await Exibir(PassoOnboarding.Horario, estado, ct);
        }

        ApelidoDoNavegador.Gravar(Response, estado.Apelido);
        TempData["Aviso"] = estado.Edicao
            ? "Perfil atualizado. As mudanças valem a partir da próxima edição."
            : "Perfil criado.";

        return RedirectToAction(nameof(Index));
    }

    /// <summary>O perfil deste navegador (URL ou cookie); sem nenhum, o primeiro cadastrado.</summary>
    private async Task<PerfilAtual?> PerfilDoNavegadorAsync(CancellationToken ct) =>
        (ApelidoDoNavegador.Ler(Request) is { } apelido ? await perfis.ObterAsync(apelido, ct) : null)
        ?? await perfis.ObterAsync(null, ct);

    /// <summary>
    /// Ollama fora, lento ou sem o modelo. Não é erro do usuário: a tela avisa e mantém o
    /// estado, em vez de cair na página de erro.
    /// </summary>
    private static bool EhFalhaDeInfraestrutura(Exception e, CancellationToken ct) =>
        !ct.IsCancellationRequested && e is HttpRequestException or TaskCanceledException or TimeoutException;

    private static PassoOnboarding Anterior(PassoOnboarding passo, EstadoOnboarding estado)
    {
        var minimo = estado.Edicao ? PassoOnboarding.Categorias : PassoOnboarding.Consentimento;
        return passo <= minimo ? minimo : passo - 1;
    }

    private async Task<IActionResult> Exibir(PassoOnboarding passo, EstadoOnboarding estado, CancellationToken ct)
    {
        estado.Passo = passo;
        return View("Onboarding", new OnboardingViewModel
        {
            Passo = passo,
            Estado = estado,
            EstadoProtegido = protetor.Proteger(estado),
            Catalogo = await perfis.ListarCategoriasAsync(ct),
            CategoriasExigidas = CategoriasExigidas
        });
    }
}
