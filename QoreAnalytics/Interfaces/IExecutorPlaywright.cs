using QoreAnalytics.DTOs.PlaywrightDto;

namespace QoreAnalytics.Interfaces
{
    /// <summary>
    /// Metadados contextuais de banco/autoria associados a uma execução ao vivo.
    /// </summary>
    public class ExecucaoContextoMetadados
    {
        public int? PlanoTesteId { get; set; }
        public int? ProjetoId { get; set; }
        public string? ProjetoNome { get; set; }
        public AutorExecucaoDto? CriadoPor { get; set; }
        public AutorExecucaoDto? ExecutadoPor { get; set; }
        public List<DevAtribuidoDto> AssignedDevs { get; set; } = new();
    }

    /// <summary>
    /// Seam para execução autônoma no navegador via Playwright MCP + IA.
    /// </summary>
    public interface IExecutorPlaywright
    {
        Task<ResultadoAgenteMcpDto> ExecutarObjetivoAsync(
            ExecutarAgenteMcpRequest request,
            CancellationToken ct = default);

        int PrepararExecucaoPassos(
            ExecutarPassosMcpRequest request,
            ExecucaoContextoMetadados? metadados = null);

        Task<RelatorioExecucaoMcpDto> ExecutarPassosCoreAsync(
            int execucaoId,
            ExecutarPassosMcpRequest request,
            Func<int, ResultadoPassoMcpDto, long, Task>? aoConcluirPassoAsync = null,
            CancellationToken ct = default);

        string ObterPastaEvidencias(int execucaoId);
    }
}
