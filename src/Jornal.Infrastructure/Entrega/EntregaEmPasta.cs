using System.Globalization;
using System.Text;
using Jornal.Core.Comum;
using Jornal.Core.Geracao;
using Jornal.Infrastructure.Comum;
using Microsoft.Extensions.Options;

namespace Jornal.Infrastructure.Entrega;

/// <summary>
/// Entrega em pasta (RF35): <c>data/edicoes/{apelido}/{yyyy-MM-dd}-n{numero}.pdf</c> e a cópia
/// <c>ultima.pdf</c>. A página <c>/edicoes</c> serve o mesmo arquivo.
/// </summary>
public class EntregaEmPasta(IOptions<JornalOptions> options) : IEntregaEdicao
{
    public async Task<string> EntregarAsync(Edicao edicao, string apelido, byte[] pdf, CancellationToken ct)
    {
        var relativa = Path.Combine(options.Value.Entrega.Pasta, NomeDePasta(apelido));
        var pasta = LocalizadorDeArquivos.NoProjeto(relativa);
        Directory.CreateDirectory(pasta);

        var nome = $"{edicao.DataRef:yyyy-MM-dd}-n{edicao.Numero}.pdf";
        await File.WriteAllBytesAsync(Path.Combine(pasta, nome), pdf, ct);
        await File.WriteAllBytesAsync(Path.Combine(pasta, "ultima.pdf"), pdf, ct);

        return Path.Combine(relativa, nome).Replace(Path.DirectorySeparatorChar, '/');
    }

    /// <summary>Apelido sem acento nem caractere especial, para virar nome de pasta.</summary>
    public static string NomeDePasta(string apelido)
    {
        var sb = new StringBuilder();
        foreach (var c in apelido.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            else if (sb.Length > 0 && sb[^1] != '-') sb.Append('-');
        }

        var nome = sb.ToString().Trim('-');
        return nome.Length == 0 ? "usuario" : nome;
    }
}
