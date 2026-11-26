using Microsoft.AspNetCore.Mvc;
using QoreAnalytics.Applications.Services;
using QoreAnalytics.DTOs.EmpresaDto;
using QoreAnalytics.Exceptions;

namespace QoreAnalytics.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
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

        [HttpPost]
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
