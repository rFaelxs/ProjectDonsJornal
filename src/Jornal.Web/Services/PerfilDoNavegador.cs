using Jornal.Core.Perfis;

namespace Jornal.Web.Services;

/// <summary>
/// O perfil deste navegador: o apelido da URL ou do cookie e, na falta dele, o primeiro perfil
/// cadastrado (o MVP não tem login, spec 09).
/// </summary>
public class PerfilDoNavegador(IPerfilService perfis)
{
    public async Task<PerfilAtual?> ObterAsync(HttpRequest requisicao, CancellationToken ct) =>
        (ApelidoDoNavegador.Ler(requisicao) is { } apelido ? await perfis.ObterAsync(apelido, ct) : null)
        ?? await perfis.ObterAsync(null, ct);
}
