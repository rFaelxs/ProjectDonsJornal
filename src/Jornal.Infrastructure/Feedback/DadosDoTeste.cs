using System.Globalization;
using System.Text;
using Jornal.Core.Feedback;
using Jornal.Core.Geracao;
using Jornal.Core.Perfis;
using Jornal.Infrastructure.Comum;
using Jornal.Infrastructure.Entrega;
using Jornal.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace Jornal.Infrastructure.Feedback;

/// <summary>
/// Exportação para a análise do teste de usuário e exclusão de dados (spec 08, RNF06). O
/// usuário aparece sempre pelo apelido, e o comentário livre passa pela remoção de e-mails,
/// telefones e CPFs antes de sair (CA-08.5).
/// </summary>
public class DadosDoTeste(JornalDbContext db) : IDadosDoTeste
{
    public async Task<IReadOnlyList<string>> ExportarAsync(string pasta, CancellationToken ct)
    {
        Directory.CreateDirectory(pasta);

        var edicoes = await db.Edicoes.AsNoTracking()
            .Include(e => e.Usuario).Include(e => e.Materias).Include(e => e.Avaliacao).ThenInclude(a => a!.Ajustes)
            .OrderBy(e => e.Usuario!.Apelido).ThenBy(e => e.Numero).ToListAsync(ct);

        var catalogo = await NomesDoCatalogoAsync(ct);
        var sugestoes = await db.SugestoesAuxiliares.AsNoTracking().Include(s => s.Perfil).ThenInclude(p => p!.Usuario)
            .OrderBy(s => s.Perfil!.Usuario!.Apelido).ThenBy(s => s.SugeridoEm).ToListAsync(ct);

        return
        [
            await Gravar(pasta, "edicoes.csv",
                ["apelido", "edicao", "data", "perfil_versao", "status", "paginas", "redacao", "prompt",
                 "materias_publicadas", "materias_descartadas", "nota", "comentario", "novo_topico"],
                edicoes.Select(e => new[]
                {
                    e.Usuario!.Apelido, N(e.Numero), e.DataRef.ToString("yyyy-MM-dd"), N(e.PerfilVersao), e.Status.ToString(),
                    N(e.Paginas), e.ModeloChat, e.PromptVersao,
                    N(e.Materias.Count(MontadorDeEdicao.Publicada)), N(e.Materias.Count(m => !MontadorDeEdicao.Publicada(m))),
                    e.Avaliacao is { } a ? N(a.Nota) : null,
                    AnonimizadorDeTexto.Anonimizar(e.Avaliacao?.Comentario),
                    AnonimizadorDeTexto.Anonimizar(e.Avaliacao?.NovoTopico)
                }), ct),

            await Gravar(pasta, "secoes_avaliadas.csv", ["apelido", "edicao", "secao", "avaliacao"],
                edicoes.Where(e => e.Avaliacao is not null).SelectMany(e => e.Avaliacao!.SecoesAvaliadas
                    .Select(s => new[] { e.Usuario!.Apelido, N(e.Numero), s.Key, s.Value.ToString() })), ct),

            await Gravar(pasta, "auxiliares.csv",
                ["apelido", "tipo", "nome", "similaridade", "resposta", "sugerido_em", "respondido_em"],
                sugestoes.Select(s => new[]
                {
                    s.Perfil!.Usuario!.Apelido, s.RefTipo.ToString(),
                    catalogo.GetValueOrDefault((s.RefTipo, s.RefId), s.RefId.ToString()),
                    s.Similaridade.ToString("F3", CultureInfo.InvariantCulture), s.Resposta.ToString(),
                    s.SugeridoEm.ToString("o"), s.RespondidoEm?.ToString("o")
                }), ct),

            await Gravar(pasta, "ajustes.csv",
                ["apelido", "edicao", "tipo", "descricao", "justificativa", "status", "perfil_versao"],
                edicoes.Where(e => e.Avaliacao is not null).SelectMany(e => e.Avaliacao!.Ajustes.Select(a => new[]
                {
                    e.Usuario!.Apelido, N(e.Numero), a.Tipo.ToString(), PayloadDeAjuste.Ler(a.Payload)?.Descricao,
                    AnonimizadorDeTexto.Anonimizar(a.Justificativa), a.Status.ToString(),
                    a.AplicadoNaVersao is { } v ? N(v) : null
                })), ct)
        ];
    }

    public async Task<bool> ExcluirUsuarioAsync(string apelido, CancellationToken ct)
    {
        var usuario = await db.Usuarios.FirstOrDefaultAsync(u => u.Apelido == apelido, ct);
        if (usuario is null) return false;

        db.Usuarios.Remove(usuario);
        await db.SaveChangesAsync(ct);

        var pasta = LocalizadorDeArquivos.NoProjeto(Path.Combine("data", "edicoes", EntregaEmPasta.NomeDePasta(apelido)));
        if (Directory.Exists(pasta)) Directory.Delete(pasta, recursive: true);

        return true;
    }

    private async Task<Dictionary<(RefTipoSugestao, Guid), string>> NomesDoCatalogoAsync(CancellationToken ct)
    {
        var mapa = new Dictionary<(RefTipoSugestao, Guid), string>();
        foreach (var c in await db.Categorias.AsNoTracking().Select(c => new { c.Id, c.Nome }).ToListAsync(ct))
            mapa[(RefTipoSugestao.Categoria, c.Id)] = c.Nome;
        foreach (var s in await db.Subtemas.AsNoTracking().Select(s => new { s.Id, s.Nome }).ToListAsync(ct))
            mapa[(RefTipoSugestao.Subtema, s.Id)] = s.Nome;
        return mapa;
    }

    private static string N(int n) => n.ToString(CultureInfo.InvariantCulture);

    private static async Task<string> Gravar(
        string pasta, string nome, string[] cabecalho, IEnumerable<string?[]> linhas, CancellationToken ct)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(',', cabecalho));
        foreach (var linha in linhas) sb.AppendLine(string.Join(',', linha.Select(Campo)));

        var caminho = Path.Combine(pasta, nome);
        await File.WriteAllTextAsync(caminho, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), ct);
        return caminho;
    }

    /// <summary>Aspas e vírgulas escapadas pelo padrão do CSV. Quebra de linha vira espaço.</summary>
    private static string Campo(string? valor)
    {
        if (string.IsNullOrEmpty(valor)) return "";
        var v = valor.ReplaceLineEndings(" ");
        return v.Contains(',') || v.Contains('"') ? $"\"{v.Replace("\"", "\"\"")}\"" : v;
    }
}
