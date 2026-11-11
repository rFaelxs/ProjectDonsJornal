using System.Globalization;

namespace Jornal.Web.Services;

/// <summary>Datas e horários como o site mostra, sempre no horário de Brasília.</summary>
public static class DataDoSite
{
    private static readonly CultureInfo PortuguesDoBrasil = new("pt-BR");
    private static readonly TimeZoneInfo Fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    /// <summary>Agora, no horário de Brasília.</summary>
    public static DateTime Agora(TimeProvider relogio) =>
        TimeZoneInfo.ConvertTime(relogio.GetUtcNow(), Fuso).DateTime;

    /// <summary>A data do cabeçalho: "sábado, 7 nov 2026".</summary>
    public static string Cabecalho(DateTime dia) =>
        $"{DiaDaSemana(DateOnly.FromDateTime(dia))}, {dia.Day} {PortuguesDoBrasil.DateTimeFormat.GetMonthName(dia.Month)[..3]} {dia.Year}";

    /// <summary>O dia sem o "-feira": "sexta, 06/11".</summary>
    public static string DiaCurto(DateOnly dia) => $"{DiaDaSemana(dia)}, {dia:dd/MM}";

    /// <summary>"Bom dia" das 5h ao meio-dia, "Boa tarde" até as 18h e "Boa noite" no resto.</summary>
    public static string Saudacao(DateTime agora) => agora.Hour switch
    {
        >= 5 and < 12 => "Bom dia",
        >= 12 and < 18 => "Boa tarde",
        _ => "Boa noite"
    };

    /// <summary>
    /// "6 h 49 min", "49 min", "2 h" ou, passando de um dia, "1 dia e 6 h". Arredonda o minuto
    /// para cima.
    /// </summary>
    public static string Duracao(TimeSpan intervalo)
    {
        var minutos = Math.Max(1, (int)Math.Ceiling(intervalo.TotalMinutes));
        if (minutos >= 24 * 60)
        {
            var (dias, horas) = (minutos / (24 * 60), minutos % (24 * 60) / 60);
            var texto = dias == 1 ? "1 dia" : $"{dias} dias";
            return horas == 0 ? texto : $"{texto} e {horas} h";
        }

        var (h, m) = (minutos / 60, minutos % 60);
        return h == 0 ? $"{m} min" : m == 0 ? $"{h} h" : $"{h} h {m} min";
    }

    private static string DiaDaSemana(DateOnly dia) =>
        PortuguesDoBrasil.DateTimeFormat.GetDayName(dia.DayOfWeek).Split('-')[0];
}
