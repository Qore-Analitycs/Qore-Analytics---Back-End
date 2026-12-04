using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using QoreAnalytics.Applications.Autentication;
using QoreAnalytics.Applications.Services;
using QoreAnalytics.DTOs.RepositorioDto;
using QoreAnalytics.Enums;
using QoreAnalytics.Models;

namespace QoreAnalytics.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Roles = "ADMIN,QA")]
    public class RepositorioController : ControllerBase
    {
        private readonly RepositorioService _repositorioService;

        public RepositorioController(RepositorioService repositorioService)
        {
            _repositorioService = repositorioService;
        }

        [HttpPost]
        [Authorize(Roles = "ADMIN")]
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
            catch (Exception e)
            {
                return BadRequest(e.Message);
            }
        }

        [HttpGet]
        public ActionResult<List<ListarRepositorioDto>> listarRepositorios()
        {
            try
            {
                List<TbRepositoriosGit> repositorios = _repositorioService.listarRepositorios();
                return Ok(repositorios);
            }catch (Exception e)
            {
                return BadRequest(e.Message);
            }   

        }

        [HttpDelete("{id}")]
        [Authorize(Roles = "ADMIN")]
        [ExigirPerfis(TpPerfilUsuario.ADMIN)]
        public ActionResult deletarRepositorio(int id)
        {
            try
            {
                _repositorioService.deletarRepositorio(id);
                return Ok();
            }
            catch (Exception e)
            {
                return BadRequest(e.Message);
            }
        }
    }
}
