using Microsoft.AspNetCore.Mvc;
using QoreAnalytics.Applications.Services;
using QoreAnalytics.DTOs.DashboardDto;

namespace QoreAnalytics.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class DashboardController : ControllerBase
    {
        private readonly DashboardService _dashboardService;

        public DashboardController(DashboardService dashboardService)
        {
            _dashboardService = dashboardService;
        }

        // GET: api/Dashboard?projetoId=&empresaId=&dias=30&statusExecucoes=&limiteRecentes=6
        // GET: api/Dashboard/monitoramento?projetoId=&empresaId=&dias=30&statusExecucoes=&limiteRecentes=6
        [HttpGet]
        [HttpGet("monitoramento")]
        public async Task<ActionResult<PainelMonitoramentoDto>> ObterPainelMonitoramento(
            [FromQuery] int? projetoId = null,
            [FromQuery] int? empresaId = null,
            [FromQuery] int dias = 30,
            [FromQuery] string? statusExecucoes = null,
            [FromQuery] int limiteRecentes = 6,
            CancellationToken ct = default)
        {
            var painel = await _dashboardService.ObterPainelMonitoramentoAsync(
                projetoId,
                empresaId,
                dias,
                statusExecucoes,
                limiteRecentes,
                ct);

            return Ok(painel);
        }
    }
}
