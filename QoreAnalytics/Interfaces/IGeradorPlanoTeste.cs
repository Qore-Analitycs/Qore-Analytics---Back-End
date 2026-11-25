using QoreAnalytics.DTOs.PlanosTesteDto.GerarPlanoTesteDto;

namespace QoreAnalytics.Interfaces
{
    /// <summary>
    /// Seam para geração estruturada de planos e casos de teste a partir de prompt e/ou PR/commit do GitHub.
    /// </summary>
    public interface IGeradorPlanoTeste
    {
        Task<GerarPlanoTesteDto> GerarPlanoAsync(string prompt);

        Task<GerarPlanoTesteDto> GerarRoteiroAsync(
            GerarRoteiroRequest request,
            CancellationToken ct = default);
    }
}
