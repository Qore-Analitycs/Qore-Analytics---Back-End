using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using QoreAnalytics.Applications.Autentication;
using QoreAnalytics.Applications.Services;
using QoreAnalytics.DTOs.PlaywrightDto;
using QoreAnalytics.Enums;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Interfaces;

namespace QoreAnalytics.Controllers
{
    /// <summary>
    /// Listagem e salvamento de roteiros/planos de teste com controle RBAC (ADMIN/QA/DEV).
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class PlanosTesteController : ControllerBase
    {
        private readonly ExecucaoOrquestradorService _orquestrador;
        private readonly IProjetoAcessoService? _acessoService;

        public PlanosTesteController(
            ExecucaoOrquestradorService orquestrador,
            IProjetoAcessoService? acessoService = null)
        {
            _orquestrador = orquestrador;
            _acessoService = acessoService;
        }

        // GET: api/PlanosTeste?projetoId=2&usuarioId=
        [HttpGet]
        public async Task<ActionResult<List<PlanoListAllDto>>> Listar(
            [FromQuery] int? projetoId = null,
            [FromQuery] Guid? usuarioId = null,
            CancellationToken ct = default)
        {
            try
            {
                var escopo = _acessoService != null
                    ? await _acessoService.ResolverEscopoAsync(User, usuarioId ?? HttpContextCallerHelper.ExtrairUsuarioFallback(Request), ct)
                    : null;

                if (projetoId is > 0 && escopo != null && !escopo.AcessoIrrestrito)
                {
                    _acessoService!.GarantirAcessoProjeto(escopo, projetoId);
                }

                var planos = await _orquestrador.ListarPlanosAsync(projetoId, escopo, ct);
                return Ok(planos);
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { mensagem = ex.Message });
            }
        }

        // GET: api/PlanosTeste/{id}?usuarioId=
        [HttpGet("{id}")]
        public async Task<ActionResult<PlanoListAllDto>> ObterPorId(
            int id,
            [FromQuery] Guid? usuarioId = null,
            CancellationToken ct = default)
        {
            try
            {
                var escopo = _acessoService != null
                    ? await _acessoService.ResolverEscopoAsync(User, usuarioId ?? HttpContextCallerHelper.ExtrairUsuarioFallback(Request), ct)
                    : null;

                var plano = await _orquestrador.ObterPlanoAsync(id, ct);
                if (plano == null)
                {
                    return NotFound(new { mensagem = $"Plano de teste com ID {id} não foi encontrado." });
                }

                if (escopo != null)
                {
                    _acessoService!.GarantirAcessoExecucao(
                        escopo,
                        plano.CriadoPor?.Id,
                        plano.CriadoPor?.Id,
                        plano.AssignedDevs.Select(d => d.Id));
                }

                return Ok(plano);
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { mensagem = ex.Message });
            }
        }

        // POST: api/PlanosTeste/salvar
        // Atende ao botão secundário "Salvar Roteiro" (permitido somente a ADMIN/QA; QA deve informar 'assignedDevs')
        [HttpPost("salvar")]
        [ExigirPerfis(TpPerfilUsuario.ADMIN, TpPerfilUsuario.QA)]
        public async Task<ActionResult<PlanoListAllDto>> SalvarRoteiro(
            [FromBody] SalvarRoteiroRequest request,
            CancellationToken ct = default)
        {
            try
            {
                var caller = HttpContextCallerHelper.ExtrairContextoCaller(HttpContext, request?.UsuarioId);
                var salvo = await _orquestrador.SalvarRoteiroAsync(request!, caller, ct);
                return CreatedAtAction(nameof(ObterPorId), new { id = salvo.Id }, salvo);
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { mensagem = ex.Message });
            }
            catch (SiteIndevidoException ex)
            {
                return BadRequest(new { alertaSiteIndevido = true, categoriaRisco = ex.Categoria, valido = false, mensagem = ex.Message });
            }
            catch (DomainException ex)
            {
                return BadRequest(new { mensagem = ex.Message });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { mensagem = ex.Message });
            }
        }
    }
}
