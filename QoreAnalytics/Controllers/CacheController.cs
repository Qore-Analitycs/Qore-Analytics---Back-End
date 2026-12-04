using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using QoreAnalytics.Applications.Autentication;
using QoreAnalytics.Enums;
using QoreAnalytics.Interfaces;

namespace QoreAnalytics.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Roles = "ADMIN")]
    [ExigirPerfis(TpPerfilUsuario.ADMIN)]
    public class CacheController : ControllerBase
    {
        private readonly IAppCacheService _cache;
        private readonly IProjetoAcessoService _acessoService;

        public CacheController(IAppCacheService cache, IProjetoAcessoService acessoService)
        {
            _cache = cache;
            _acessoService = acessoService;
        }

        [HttpGet("status")]
        public async Task<ActionResult<CacheStatusDto>> ObterStatus(CancellationToken ct = default)
        {
            var erroAcesso = await ValidarAdminAsync(ct);
            if (erroAcesso != null)
            {
                return erroAcesso;
            }

            return Ok(await _cache.GetStatusAsync(ct));
        }

        [HttpPost("invalidate")]
        public async Task<ActionResult<CacheStatusDto>> Invalidar(
            [FromQuery] string? ns = null,
            CancellationToken ct = default)
        {
            var erroAcesso = await ValidarAdminAsync(ct);
            if (erroAcesso != null)
            {
                return erroAcesso;
            }

            var alvos = string.IsNullOrWhiteSpace(ns)
                ? CacheNamespaces.Todos.ToArray()
                : ns.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            await _cache.InvalidateNamespaceAsync(alvos);
            return Ok(await _cache.GetStatusAsync(ct));
        }

        private async Task<ActionResult?> ValidarAdminAsync(CancellationToken ct)
        {
            try
            {
                var caller = HttpContextCallerHelper.ExtrairContextoCaller(HttpContext);
                if (!caller.UsuarioId.HasValue)
                {
                    return StatusCode(StatusCodes.Status401Unauthorized,
                        new { mensagem = "Autenticação de administrador necessária." });
                }

                var escopo = await _acessoService.ResolverEscopoAsync(User, caller.UsuarioId, ct);
                if (!escopo.EhAdmin)
                {
                    return StatusCode(StatusCodes.Status403Forbidden,
                        new { mensagem = "Acesso negado (403): apenas administradores podem inspecionar ou invalidar o cache." });
                }

                return null;
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { mensagem = ex.Message });
            }
        }
    }
}
