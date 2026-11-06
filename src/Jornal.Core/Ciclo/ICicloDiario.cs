namespace Jornal.Core.Ciclo;

/// <summary>O que aconteceu numa execução do ciclo (spec 07).</summary>
public record ResultadoCiclo(
    Guid CicloId,
    StatusCiclo Status,
    EtapaCiclo EtapaFinal,
    Guid? EdicaoId,
    int ItensColetados,
    int TrechosIndexados,
    /// <summary>Preenchido quando o status é Falhou. Ex.: "sem_material".</summary>
    string? Erro)
{
    public bool Sucesso => Status == StatusCiclo.Ok;
}

/// <summary>
/// Um pedido de execução do ciclo. Sem <see cref="Referencia"/>, é o ciclo de agora (agendador).
/// Com ela, é a "edição seguinte" da demo (<c>jornal gerar --data</c>).
/// </summary>
public record PedidoDeCiclo(
    Guid UsuarioId,
    DateTimeOffset? Referencia = null,
    /// <summary>Pula coleta e indexação: usa só o acervo que já existe.</summary>
    bool SemColeta = false,
    /// <summary>Gera de novo a edição do dia, mantendo o número. Sem isto, edição existente é erro (CA-07.4).</summary>
    bool Refazer = false);

/// <summary>Coleta → indexação → recuperação → geração → PDF → entrega (RF33).</summary>
public interface ICicloDiario
{
    Task<ResultadoCiclo> ExecutarAsync(PedidoDeCiclo pedido, CancellationToken ct);
}

/// <summary>Regra do agendador (spec 07), pura para ser testada sem relógio nem banco.</summary>
public static class RegrasDoAgendador
{
    /// <summary>
    /// Gera quando o horário do perfil já passou hoje e ainda não há edição de hoje. Se a máquina
    /// estava desligada no horário, gera ao subir no mesmo dia (catch-up); dias anteriores, nunca,
    /// porque a pergunta é sempre sobre hoje.
    /// </summary>
    public static bool PrecisaGerar(TimeOnly horario, DateTime agoraLocal, bool jaTemEdicaoHoje) =>
        !jaTemEdicaoHoje && TimeOnly.FromDateTime(agoraLocal) >= horario;
}
