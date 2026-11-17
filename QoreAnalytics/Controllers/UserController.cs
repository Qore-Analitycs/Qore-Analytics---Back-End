using Microsoft.AspNetCore.Mvc;
using QoreAnalytics.Applications.Services;
using QoreAnalytics.DTOs.UserDto;
using QoreAnalytics.Models;
using System.Security.Claims;

namespace QoreAnalytics.Controllers
{
    [Route("api/")]
    public class UserController : Controller
    {
        private readonly UserService _userService;

        public UserController(UserService userService)
        {
            _userService = userService;
        }

        [HttpGet("usuarios")]
        public ActionResult<List<ListarUsuarioDto>> ObterUsuarios()
        {
            List<ListarUsuarioDto> usuarios = _userService.ObterUsuarios();
            return Ok(usuarios);
        }

        [HttpPost("usuarios")]
        public ActionResult CriarUsuario([FromBody] CriarUsuarioDto criarUsuarioDto)
        {
            try
            {
                _userService.CriarUsuario(criarUsuarioDto);
                return Created();
            }catch (Exception e)
            {
                return BadRequest(e);
            }
           
        }

        [HttpGet("usuarios/{id}")]
        public ActionResult<ListarUsuarioDto> ObterUsuarioPorId(Guid id)
        {
            try
            {
                ListarUsuarioDto usuario = _userService.ObterUsuarioPorId(id);
                return Ok(usuario);
            }
            catch (Exception e)
            {
                return NotFound(e.Message);
            }
        }

        [HttpPatch("usuarios/desativar/{id}")]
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

        [HttpPatch("usuarios/redefinir-senha/{id}")]
        public ActionResult RedefinirSenha(Guid id, [FromBody] AlterarSenhaDto alterarSenhaDto)
        {
            try
            {
                _userService.AlterarSenha(alterarSenhaDto, id);
                return Ok();
            }
            catch (Exception e)
            {
                return NotFound(e.Message);
            }
        }

        [HttpPut("usuarios/alterar/{id}")]
        public ActionResult AlterarUsuario(Guid id, [FromForm] AlterarUsuarioDto alterarUsuarioDto)
        {
            try
            {
                _userService.AlterarUsuario(alterarUsuarioDto, id);
                return Ok();
            }
            catch (Exception e)
            {
                return NotFound(e.Message);
            }
        }


        [HttpPut("usuarios/atualizar-foto/{id}")]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(3 * 1024 * 1024)]
        public async Task<IActionResult> Atualizar(Guid id, IFormFile arquivo)
        {
            //if (!PodeAlterar(id)) return Forbid();

            var fotoUrl = await _userService.AtualizarAsync(id, arquivo);
            return Ok(new { fotoUrl });
        }

        private bool PodeAlterar(Guid id)
        {
            var meuId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            return meuId == id.ToString() || User.IsInRole("ADMIN");
        }
    }
}
