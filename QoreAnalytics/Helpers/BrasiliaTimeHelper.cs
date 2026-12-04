using System;
using System.Globalization;

namespace QoreAnalytics.Helpers
{
    /// <summary>
    /// Utilitário centralizado para normalização UTC e formatação de datas no fuso horário de Brasília (BRT / UTC-3).
    /// </summary>
    public static class BrasiliaTimeHelper
    {
        private static readonly CultureInfo CulturaPtBr = new("pt-BR");

        public static TimeZoneInfo ObterFusoBrasilia()
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(
                    OperatingSystem.IsWindows() ? "E. South America Standard Time" : "America/Sao_Paulo");
            }
            catch
            {
                return TimeZoneInfo.CreateCustomTimeZone("BRT", TimeSpan.FromHours(-3), "Brasília", "Brasília");
            }
        }

        public static DateTime NormalizarUtc(DateTime dt) =>
            dt.Kind == DateTimeKind.Utc ? dt : DateTime.SpecifyKind(dt, DateTimeKind.Utc);

        public static DateTime ConverterParaBrasilia(DateTime dataUtc) =>
            TimeZoneInfo.ConvertTimeFromUtc(NormalizarUtc(dataUtc), ObterFusoBrasilia());

        public static (string Data, string Hora, string DataHora) FormatarDataHoraCurta(DateTime dataUtc)
        {
            var local = ConverterParaBrasilia(dataUtc);
            var dataStr = local.ToString("dd/MM/yyyy");
            var horaStr = local.ToString("HH:mm");
            return (dataStr, horaStr, $"{dataStr} às {horaStr}");
        }

        public static string FormatarDataRelatorio(DateTime dataUtc)
        {
            var local = ConverterParaBrasilia(dataUtc);
            var mes = CulturaPtBr.TextInfo.ToTitleCase(local.ToString("MMMM", CulturaPtBr));
            return $"{local:dd} de {mes} {local:yyyy}, {local:HH:mm} BRT";
        }
    }
}
