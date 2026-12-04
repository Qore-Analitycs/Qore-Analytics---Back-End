using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QoreAnalytics.Applications.Autentication;
using QoreAnalytics.Applications.Services;
using QoreAnalytics.DTOs.EmpresaDto;
using QoreAnalytics.DTOs.ProjetoDTO;
using QoreAnalytics.Enums;
using QoreAnalytics.Exceptions;

namespace QoreAnalytics.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class EmpresaController : ControllerBase
    {
        private readonly EmpresaService _service;

        public EmpresaController(EmpresaService service)
        {
            _service = service;
        }

        [HttpGet]
        public ActionResult<List<ListarEmpresaDTO>> Listar(
            [FromQuery] string? nome = null,
            [FromQuery] string? busca = null)
        {
            var termo = !string.IsNullOrWhiteSpace(nome) ? nome : busca;
            return Ok(_service.Listar(termo));
        }

        [HttpGet("{id}")]
        public ActionResult<ListarEmpresaDTO> ObterPorId(int id)
        {
            try
            {
                return Ok(_service.ObterPorId(id));
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { mensagem = ex.Message });
            }
        }

        [HttpGet("{id}/projetos")]
        public ActionResult<List<LerProjetosDTO>> ListarProjetosDaEmpresa(int id)
        {
            try
            {
                var empresa = _service.ObterPorId(id);
                return Ok(empresa.Projetos);
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { mensagem = ex.Message });
            }
        }

        [HttpPost]
        [Authorize(Roles = "ADMIN")]
        [ExigirPerfis(TpPerfilUsuario.ADMIN)]
        public ActionResult<ListarEmpresaDTO> Criar([FromBody] CriarEmpresaDTO dto)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            try
            {
                var criada = _service.Criar(dto);
                return StatusCode(StatusCodes.Status201Created, criada);
            }
            catch (DomainException ex)
            {
                return BadRequest(new { mensagem = ex.Message });
            }
        }
    }
}
