using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using QoreAnalytics.Applications.Autentication;
using QoreAnalytics.Applications.Services;
using QoreAnalytics.DTOs.DashboardDto;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Interfaces;

namespace QoreAnalytics.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class DashboardController : ControllerBase
    {
        private readonly DashboardService _dashboardService;
        private readonly IProjetoAcessoService _acessoService;

        public DashboardController(
            DashboardService dashboardService,
            IProjetoAcessoService acessoService)
        {
            _dashboardService = dashboardService;
            _acessoService = acessoService;
        }

        // GET: api/Dashboard?projetoId=&empresaId=&dias=30&statusExecucoes=&limiteRecentes=6&usuarioId=
        // GET: api/Dashboard/monitoramento?projetoId=&empresaId=&dias=30&statusExecucoes=&limiteRecentes=6&usuarioId=
        [HttpGet]
        [HttpGet("monitoramento")]
        public async Task<ActionResult<PainelMonitoramentoDto>> ObterPainelMonitoramento(
            [FromQuery] int? projetoId = null,
            [FromQuery] int? empresaId = null,
            [FromQuery] int dias = 30,
            [FromQuery] string? statusExecucoes = null,
            [FromQuery] int limiteRecentes = 6,
            [FromQuery] Guid? usuarioId = null,
            CancellationToken ct = default)
        {
            return await ExecutarSeguroAsync(async () =>
            {
                var usuarioEfetivo = usuarioId ?? HttpContextCallerHelper.ExtrairUsuarioFallback(Request);
                var filtro = await _acessoService.ResolverFiltroAsync(User, projetoId, usuarioEfetivo, ct);
                var painel = await _dashboardService.ObterPainelMonitoramentoAsync(
                    filtro,
                    empresaId,
                    dias,
                    statusExecucoes,
                    limiteRecentes,
                    ct);

                return Ok(painel);
            });
        }

        // GET: api/Dashboard/historico-latencia?projetoId=&empresaId=&dias=30&usuarioId=
        // Períodos sugeridos: 30, 20, 15 ou 7 dias. Ao clicar em um projeto, passe ?projetoId={id}.
        [HttpGet("historico-latencia")]
        public async Task<ActionResult<HistoricoExecucoesLatenciaDto>> ObterHistoricoLatencia(
            [FromQuery] int? projetoId = null,
            [FromQuery] int? empresaId = null,
            [FromQuery] int dias = 30,
            [FromQuery] Guid? usuarioId = null,
            CancellationToken ct = default)
        {
            return await ExecutarSeguroAsync(async () =>
            {
                var usuarioEfetivo = usuarioId ?? HttpContextCallerHelper.ExtrairUsuarioFallback(Request);
                var filtro = await _acessoService.ResolverFiltroAsync(User, projetoId, usuarioEfetivo, ct);
                var historico = await _dashboardService.ObterHistoricoExecucoesLatenciaAsync(
                    filtro,
                    empresaId,
                    dias,
                    ct);

                return Ok(historico);
            });
        }

        // GET: api/Dashboard/execucoes-recentes?projetoId=&empresaId=&dias=&status=&limite=6&usuarioId=
        // Filtros de status: Todas | Aprovadas | Com falha | Em execução. Ao clicar em um projeto, passe ?projetoId={id}.
        [HttpGet("execucoes-recentes")]
        public async Task<ActionResult<ExecucoesRecentesPainelDto>> ObterExecucoesRecentes(
            [FromQuery] int? projetoId = null,
            [FromQuery] int? empresaId = null,
            [FromQuery] int? dias = null,
            [FromQuery] string? status = null,
            [FromQuery] int limite = 6,
            [FromQuery] Guid? usuarioId = null,
            CancellationToken ct = default)
        {
            return await ExecutarSeguroAsync(async () =>
            {
                var usuarioEfetivo = usuarioId ?? HttpContextCallerHelper.ExtrairUsuarioFallback(Request);
                var filtro = await _acessoService.ResolverFiltroAsync(User, projetoId, usuarioEfetivo, ct);
                var recentes = await _dashboardService.ObterExecucoesRecentesAsync(
                    filtro,
                    empresaId,
                    dias,
                    status,
                    limite,
                    ct);

                return Ok(recentes);
            });
        }

        private async Task<ActionResult> ExecutarSeguroAsync(Func<Task<ActionResult>> acao)
        {
            try
            {
                return await acao();
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { mensagem = ex.Message });
            }
            catch (DomainException ex)
            {
                return BadRequest(new { mensagem = ex.Message });
            }
        }
    }
}
