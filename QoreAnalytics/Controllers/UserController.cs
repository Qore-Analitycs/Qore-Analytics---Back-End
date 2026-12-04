using System;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using QoreAnalytics.Applications.Autentication;
using QoreAnalytics.Applications.Services;
using QoreAnalytics.DTOs.PaginadoDto;
using QoreAnalytics.DTOs.UserDto;
using QoreAnalytics.Enums;
using QoreAnalytics.Helpers;
using QoreAnalytics.Models;

namespace QoreAnalytics.Controllers
{
    [Route("api/")]
    [Authorize]
    public class UserController : Controller
    {
        private readonly UserService _userService;

        public UserController(UserService userService)
        {
            _userService = userService;
        }

        [HttpGet("usuarios")]
        [Authorize(Roles = "ADMIN,QA")]
        public ActionResult<PaginadoDto<ListarUsuarioDto>> ObterUsuarios(
            [FromQuery] string? nome,
            [FromQuery] int? pagina,
            [FromQuery] int? cargo,
            [FromQuery] bool? status,
            [FromQuery] int? projetoId,
            [FromQuery] int? tamanhoPagina)
        {
            PaginadoDto<ListarUsuarioDto> usuarios = _userService.ObterUsuarios(pagina, tamanhoPagina, nome, cargo, status, projetoId);
            var baseUrl = UrlPublicaHelper.ObterBaseUrlPublica(Request);
            if (usuarios.Itens != null)
            {
                foreach (var item in usuarios.Itens)
                {
                    item.Imagem = UrlPublicaHelper.ResolverOpcional(item.Imagem, baseUrl);
                }
            }
            return Ok(usuarios);
        }

        [HttpPost("usuarios")]
        [Authorize(Roles = "ADMIN")]
        [ExigirPerfis(TpPerfilUsuario.ADMIN)]
        public ActionResult CriarUsuario([FromBody] CriarUsuarioDto criarUsuarioDto)
        {
            try
            {
                _userService.CriarUsuario(criarUsuarioDto);
                return Created();
            }
            catch (Exception e)
            {
                return BadRequest(new { mensagem = e.Message });
            }
        }

        [HttpGet("usuarios/{id}")]
        public ActionResult<ListarUsuarioDto> ObterUsuarioPorId(Guid id)
        {
            if (!User.IsInRole("ADMIN") && !User.IsInRole("QA") &&
                !string.Equals(User.FindFirstValue(ClaimTypes.NameIdentifier), id.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                return Forbid();
            }

            try
            {
                ListarUsuarioDto usuario = _userService.ObterUsuarioPorId(id);
                usuario.Imagem = UrlPublicaHelper.ResolverOpcional(usuario.Imagem, UrlPublicaHelper.ObterBaseUrlPublica(Request));
                return Ok(usuario);
            }
            catch (Exception e)
            {
                return NotFound(e.Message);
            }
        }

        [HttpPatch("usuarios/desativar/{id}")]
        [Authorize(Roles = "ADMIN")]
        [ExigirPerfis(TpPerfilUsuario.ADMIN)]
        public ActionResult DesativarUsuario(Guid id)
        {
            try
            {
                _userService.DesativarUsuario(id);
                return Ok();
            }
            catch (Exception e)
            {
                return NotFound(e.Message);
            }
        }

        [HttpPatch("usuarios/ativar/{id}")]
        [Authorize(Roles = "ADMIN")]
        [ExigirPerfis(TpPerfilUsuario.ADMIN)]
        public ActionResult AtivarUsuario(Guid id)
        {
            try
            {
                _userService.AtivarUsuario(id);
                return Ok();
            }
            catch (Exception e)
            {
                return NotFound(e.Message);
            }
        }

        [HttpPatch("usuarios/alterar/{id}")]
        [Authorize(Roles = "ADMIN")]
        [ExigirPerfis(TpPerfilUsuario.ADMIN)]
        public ActionResult AlterarUsuario(Guid id, [FromForm] AlterarUsuarioDto alterarUsuarioDto)
        {
            try
            {
                _userService.AlterarUsuario(alterarUsuarioDto, id);
                return Ok();
            }
            catch (Exception e)
            {
                return BadRequest(new { mensagem = e.Message });
            }
        }

        [HttpPatch("usuarios/{id}/projeto")]
        [HttpPatch("usuarios/{id}/projetos")]
        [Authorize(Roles = "ADMIN")]
        [ExigirPerfis(TpPerfilUsuario.ADMIN)]
        public ActionResult<ListarUsuarioDto> AlterarProjetoUsuario(Guid id, [FromBody] AlterarProjetoUsuarioDto dto)
        {
            try
            {
                var atualizado = _userService.AlterarProjetoUsuario(id, dto?.ProjetoId, dto?.ProjetosIds);
                return Ok(atualizado);
            }
            catch (KeyNotFoundException e)
            {
                return NotFound(new { mensagem = e.Message });
            }
            catch (Exception e)
            {
                return BadRequest(new { mensagem = e.Message });
            }
        }


        [HttpPut("usuarios/atualizar-foto/{id}")]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(3 * 1024 * 1024)]
        public async Task<IActionResult> Atualizar(Guid id, IFormFile arquivo)
        {
            if (!PodeAlterar(id)) return Forbid();

            var fotoUrl = await _userService.AtualizarAsync(id, arquivo);
            var fotoPublica = UrlPublicaHelper.ResolverOpcional(fotoUrl, UrlPublicaHelper.ObterBaseUrlPublica(Request));
            return Ok(new { fotoUrl = fotoPublica });
        }

        private bool PodeAlterar(Guid id)
        {
            var meuId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            return string.Equals(meuId, id.ToString(), StringComparison.OrdinalIgnoreCase) || User.IsInRole("ADMIN");
        }
    }
}
