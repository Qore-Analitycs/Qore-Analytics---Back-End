using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using QoreAnalytics.Applications.Services;
using QoreAnalytics.DTOs.AutenticacaoDto;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Helpers;
using QoreAnalytics.Models;
using System.Security.Claims;

namespace QoreAnalytics.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class AutenticacaoController : ControllerBase
    {
        private readonly AutenticacaoService _autenticacaoService;

        public AutenticacaoController(AutenticacaoService autenticacaoService)
        {
            _autenticacaoService = autenticacaoService;
        }

        [HttpPost("login")]
        [AllowAnonymous]
        public ActionResult<TokenDto> Login(LoginDto loginDto)
        {
            try
            {
                TokenDto tokenDto = _autenticacaoService.Login(loginDto);
                return Ok(tokenDto);
            }
            catch (DomainException ex)
            {
                return BadRequest(ex.Message);
            }
        }

        [HttpGet("me")]
        [Authorize]
        public IActionResult Me()
        {
            var idClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(idClaim, out var id))
                return Unauthorized();

            var me = _autenticacaoService.ObterMe(id);
            if (me is null) return NotFound();

            var resposta = new MeDto
            {
                Nome = me.Nome,
                Email = me.Email,
                Cargo = me.Cargo,
                id = me.id,
                pathFoto = string.IsNullOrWhiteSpace(me.pathFoto)
                    ? me.pathFoto
                    : UrlPublicaHelper.ResolverOpcional(
                        me.pathFoto,
                        UrlPublicaHelper.ObterBaseUrlPublica(Request))
            };

            return Ok(resposta);
        }
    }
}
