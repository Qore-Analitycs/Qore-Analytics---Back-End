using Microsoft.AspNetCore.Mvc;
using QoreAnalytics.Applications.Services;
using QoreAnalytics.DTOs.UserDto;
using QoreAnalytics.Models;

namespace QoreAnalytics.Controllers
{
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
    }
}
