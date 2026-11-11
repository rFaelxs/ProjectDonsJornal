using Jornal.Core.Comum;
using Jornal.Core.Geracao;
using Jornal.Core.Perfis;
using Jornal.Web.Models;
using Jornal.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace Jornal.Web.Controllers;

/// <summary>Página inicial e páginas de erro.</summary>
public class HomeController(IPerfilService perfis, IEdicoesService edicoes, TimeProvider relogio) : Controller
{
    /// <summary>Quantas matérias o cartão da edição lista antes de resumir o resto.</summary>
    public const int MateriasNoCartao = 5;

    /// <summary>Palavras lidas por minuto, para estimar o tempo de leitura da edição.</summary>
    public const int PalavrasPorMinuto = 200;

    /// <summary>
    /// A edição de hoje, ou o convite para o onboarding. Se a de hoje falhou, mostra a última
    /// pronta com o aviso (RN09).
    /// </summary>
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var categorias = await perfis.ListarCategoriasAsync(ct);
        var perfil = (ApelidoDoNavegador.Ler(Request) is { } apelido ? await perfis.ObterAsync(apelido, ct) : null)
                     ?? await perfis.ObterAsync(null, ct);

        var agora = DataDoSite.Agora(relogio);
        var saudacao = DataDoSite.Saudacao(agora);

        if (perfil is null)
            return View(new InicioViewModel
            {
                Saudacao = $"{saudacao}.",
                CategoriasDisponiveis = categorias.Count(c => c.Disponivel)
            });

        var hoje = DateOnly.FromDateTime(agora);
        var deHoje = await edicoes.DoDiaAsync(perfil.UsuarioId, hoje, ct);
        var ultimaPronta = await edicoes.UltimaProntaAsync(perfil.UsuarioId, ct);
        var mostrada = deHoje is { Status: StatusEdicao.Pronta } ? deHoje : ultimaPronta;

        var publicadas = mostrada is not null && await edicoes.ObterAsync(perfil.UsuarioId, mostrada.Numero, ct) is { } edicao
            ? edicao.Materias.Where(MontadorDeEdicao.Publicada).OrderBy(m => m.Ordem).ToList()
            : [];

        var proxima = hoje.ToDateTime(perfil.Horario);
        if (proxima <= agora || deHoje is not null) proxima = proxima.AddDays(1);
        var quando = proxima.Date == agora.Date ? "Hoje" : "Amanhã";
        var horario = perfil.Horario.ToString("HH:mm");

        var anteriores = (await edicoes.ListarAsync(perfil.UsuarioId, ct))
            .Where(e => e.Status == StatusEdicao.Pronta && e.DataRef < (mostrada?.DataRef ?? hoje))
            .OrderByDescending(e => e.Numero)
            .Take(3)
            .Select(e => new EdicaoAnterior(e.Numero, DataDoSite.DiaCurto(e.DataRef), e.MateriasPublicadas, e.Nota is not null))
            .ToList();

        return View(new InicioViewModel
        {
            Perfil = perfil,
            Saudacao = $"{saudacao}, {perfil.Apelido}.",
            CategoriasDisponiveis = categorias.Count(c => c.Disponivel),
            EdicaoDeHoje = deHoje,
            UltimaPronta = ultimaPronta,
            Mostrada = mostrada,
            Materias = publicadas.Take(MateriasNoCartao).Select(m => new MateriaNaCapa(m.Titulo, m.Secao, Fontes(m))).ToList(),
            MateriasForaDaLista = Math.Max(0, publicadas.Count - MateriasNoCartao),
            MinutosDeLeitura = Math.Max(1, (int)Math.Round(publicadas.Sum(Palavras) / (double)PalavrasPorMinuto)),
            ProximaEdicao = $"{quando}, {horario}",
            ProximaEdicaoEm = $"daqui a {DataDoSite.Duracao(proxima - agora)}",
            Despedida = $"Até {quando.ToLowerInvariant()} às {horario}.",
            CategoriasDoPerfil = perfil.Categorias
                .Select(escolha => categorias.FirstOrDefault(c => c.Id == escolha.CategoriaId)?.Nome)
                .OfType<string>()
                .ToList(),
            Anteriores = anteriores
        });
    }

    public IActionResult Erro() => View();

    public IActionResult NaoEncontrado() => View();

    private static string Fontes(Materia materia) => string.Join(" · ", materia.Fontes
        .Where(f => f.Papel == PapelFonte.Base && f.Item is not null)
        .Select(f => f.Item!.Fonte)
        .Distinct());

    private static int Palavras(Materia materia) =>
        $"{materia.Titulo} {materia.LinhaFina} {materia.Texto}"
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
}
