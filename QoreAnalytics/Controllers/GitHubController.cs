using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QoreAnalytics.Applications.Autentication;
using QoreAnalytics.Enums;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Interfaces;

namespace QoreAnalytics.Controllers
{
    /// <summary>
    /// Endpoint único para validar o link do GitHub e carregar automaticamente branches e commits na tela de Criação de Teste E2E.
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Roles = "ADMIN,QA")]
    [ExigirPerfis(TpPerfilUsuario.ADMIN, TpPerfilUsuario.QA)]
    public class GitHubController : ControllerBase
    {
        private readonly IGitHubDiffPort _gitHub;

        public GitHubController(IGitHubDiffPort gitHub)
        {
            _gitHub = gitHub;
        }

        // GET: api/GitHub/repositorio?url=...&branch=...
        [HttpGet("repositorio")]
        public async Task<ActionResult<GitHubInspecaoRespostaDto>> InspecionarRepositorio(
            [FromQuery] string? url,
            [FromQuery] string? branch = null,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                return BadRequest(new { valido = false, mensagem = "Link inválido" });
            }

            try
            {
                var token = Request?.Headers["X-GitHub-Token"].FirstOrDefault();
                var resposta = await _gitHub.InspecionarRepositorioAsync(url, branch, token, ct);
                return Ok(resposta);
            }
            catch (DomainException ex)
            {
                return BadRequest(new { valido = false, mensagem = ex.Message });
            }
            catch
            {
                return BadRequest(new { valido = false, mensagem = "Link inválido" });
            }
        }
    }
}
