using Microsoft.AspNetCore.Mvc;
using QoreAnalytics.Applications.Services;
using QoreAnalytics.DTOs.PlaywrightDto;
using QoreAnalytics.Exceptions;
using System.Net;
using System.Security.Claims;

namespace QoreAnalytics.Controllers
{
    /// <summary>
    /// Listagem básica (ListAll) e salvamento de roteiros/planos de teste com seus respectivos passos.
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    public class PlanosTesteController : ControllerBase
    {
        private readonly ExecucaoOrquestradorService _orquestrador;

        public PlanosTesteController(ExecucaoOrquestradorService orquestrador)
        {
            _orquestrador = orquestrador;
        }

        // GET: api/PlanosTeste?projetoId=2
        [HttpGet]
        public async Task<ActionResult<List<PlanoListAllDto>>> Listar(
            [FromQuery] int? projetoId = null,
            CancellationToken ct = default)
        {
            var planos = await _orquestrador.ListarPlanosAsync(projetoId, ct);
            return Ok(planos);
        }

        // GET: api/PlanosTeste/{id}
        [HttpGet("{id}")]
        public async Task<ActionResult<PlanoListAllDto>> ObterPorId(int id, CancellationToken ct = default)
        {
            var plano = await _orquestrador.ObterPlanoAsync(id, ct);
            return plano == null
                ? NotFound(new { mensagem = $"Plano de teste com ID {id} não foi encontrado." })
                : Ok(plano);
        }

        // POST: api/PlanosTeste/salvar
        // Atende ao botão secundário "Salvar Roteiro" da tela sem disparar o navegador
        [HttpPost("salvar")]
        public async Task<ActionResult<PlanoListAllDto>> SalvarRoteiro(
            [FromBody] SalvarRoteiroRequest request,
            CancellationToken ct = default)
        {
            try
            {
                var salvo = await _orquestrador.SalvarRoteiroAsync(request, ExtrairContextoCaller(), ct);
                return CreatedAtAction(nameof(ObterPorId), new { id = salvo.Id }, salvo);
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

        private ContextoCallerExecucao ExtrairContextoCaller()
        {
            Guid? usuarioId = null;
            var claimId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (Guid.TryParse(claimId, out var parsed))
            {
                usuarioId = parsed;
            }

            var ip = HttpContext.Connection.RemoteIpAddress ?? IPAddress.Loopback;
            var ua = Request.Headers.UserAgent.ToString();

            return new ContextoCallerExecucao
            {
                UsuarioId = usuarioId,
                EnderecoIp = ip,
                AgenteUsuario = string.IsNullOrWhiteSpace(ua) ? null : ua
            };
        }
    }
}
