using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using QoreAnalytics.Applications.Services;
using QoreAnalytics.DTOs.ProjetoDTO;
using QoreAnalytics.Exceptions;

namespace QoreAnalytics.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class ProjetoController : ControllerBase
    {
        private readonly ProjetoService _service;

        public ProjetoController(ProjetoService service)
        {
            _service = service;
        }

        [HttpGet]
        public ActionResult<List<LerProjetosDTO>> Listar()
        {
            var projetos = _service.Listar();
            return Ok(projetos);
        }

        [HttpGet("{id}")]
        public ActionResult<LerProjetosDTO> ObterPorId(int id)
        {
            try
            {
                var projeto = _service.ObterPorId(id);
                return Ok(projeto);
            }
            catch (DomainException ex)
            {
                return NotFound(new { mensagem = ex.Message });
            }
        }

        [HttpPost]
        public ActionResult<LerProjetosDTO> Criar([FromBody] CriarProjetoDTO dto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            try
            {
                var novoProjeto = _service.Adicionar(dto);
                return CreatedAtAction(nameof(ObterPorId), new { id = novoProjeto.Id }, novoProjeto);
            }
            catch (DomainException ex)
            {
                return BadRequest(new { mensagem = ex.Message });
            }
       
        }

        [HttpPut("{id}")]
        public ActionResult<LerProjetosDTO> Atualizar(int id, [FromBody] AtualizarProjetoDTO dto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            try
            {
                var projetoAtualizado = _service.Atualizar(id, dto);
                return Ok(projetoAtualizado);
            }
            catch (DomainException ex)
            {
                return NotFound(new { mensagem = ex.Message });
            }
        }

        [HttpDelete("{id}")]
        public IActionResult Remover(int id)
        {
            try
            {
                _service.Remover(id);
                return NoContent();
            }
            catch (DomainException ex)
            {
                return NotFound(new { mensagem = ex.Message });
            }
       
        }
    }
}
