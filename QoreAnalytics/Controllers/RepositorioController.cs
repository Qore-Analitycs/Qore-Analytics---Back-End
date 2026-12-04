using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using QoreAnalytics.Applications.Autentication;
using QoreAnalytics.Applications.Services;
using QoreAnalytics.DTOs.RepositorioDto;
using QoreAnalytics.Enums;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Interfaces;

namespace QoreAnalytics.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    [ExigirPerfis(TpPerfilUsuario.ADMIN, TpPerfilUsuario.QA)]
    public class RepositorioController : ControllerBase
    {
        private readonly RepositorioService _repositorioService;
        private readonly IProjetoAcessoService _acessoService;

        public RepositorioController(
            RepositorioService repositorioService,
            IProjetoAcessoService acessoService)
        {
            _repositorioService = repositorioService;
            _acessoService = acessoService;
        }

        [HttpPost]
        [ExigirPerfis(TpPerfilUsuario.ADMIN)]
        public ActionResult criarRepositorio([FromBody] CriarRepositorioDto dto)
        {
            try
            {
                _repositorioService.criarRepositorio(dto);
                return Ok(new
                {
                    mensagem = "Repositório criado com sucesso.",
                    repositorio = dto
                });
            }
            catch (DomainException e)
            {
                return BadRequest(new { mensagem = e.Message });
            }
            catch (Exception e)
            {
                return BadRequest(new { mensagem = e.Message });
            }
        }

        [HttpGet]
        public ActionResult<List<ListarRepositorioDto>> listarRepositorios()
        {
            try
            {
                var escopo = _acessoService.ResolverEscopo(User);
                List<ListarRepositorioDto> repositorios = _repositorioService.listarRepositorios(escopo);
                return Ok(repositorios);
            }
            catch (UnauthorizedAccessException e)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { mensagem = e.Message });
            }
            catch (Exception e)
            {
                return BadRequest(new { mensagem = e.Message });
            }
        }

        [HttpDelete("{id}")]
        [ExigirPerfis(TpPerfilUsuario.ADMIN)]
        public ActionResult deletarRepositorio(int id)
        {
            try
            {
                _repositorioService.deletarRepositorio(id);
                return Ok();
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
    }
}
