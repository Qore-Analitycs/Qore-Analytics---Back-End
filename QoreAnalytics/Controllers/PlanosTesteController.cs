using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using QoreAnalytics.Applications.Conversoes;
using QoreAnalytics.Applications.Services;
using QoreAnalytics.DTOs.PlanosTesteDto;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Models;

namespace QoreAnalytics.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class PlanosTesteController : ControllerBase
    {
        private readonly PlanosTesteService _service;
        public PlanosTesteController(PlanosTesteService service)
        {
            _service = service;
        }
        // GET: api/PlanosTeste
        [HttpGet]
        public ActionResult<List<LerPlanosTesteDto>> Listar()
        {
            var planos = _service.Listar();
            return Ok(planos);
        }
        // GET: api/PlanosTeste/{id}
        [HttpGet("{id}")]
        public ActionResult<LerPlanosTesteDto> ObterPorId(int id)
        {
            try
            {
                var plano = _service.ObterPorId(id);
                return Ok(plano);
            }
            catch (DomainException ex)
            {
                return NotFound(new { mensagem = ex.Message });
            }
        }
        // POST: api/PlanosTeste
        [HttpPost]
        public ActionResult<LerPlanosTesteDto> Criar([FromBody] CriarPlanosTesteDto dto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }
            try
            {
                var novoPlano = _service.Adicionar(dto);
                return CreatedAtAction(nameof(ObterPorId), new { id = novoPlano.Id }, novoPlano);
            }
            catch (DomainException ex)
            {
                return BadRequest(new { mensagem = ex.Message });
            }
        }
        // PUT: api/PlanosTeste/{id}
        [HttpPut("{id}")]
        public ActionResult<LerPlanosTesteDto> Atualizar(int id, [FromBody] AtuaizarPlanosTesteDto dto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }
            try
            {
                var planoAtualizado = _service.Atualizar(id, dto);
                return Ok(planoAtualizado);
            }
            catch (DomainException ex)
            {
                return NotFound(new { mensagem = ex.Message });
            }
        }
        // DELETE: api/PlanosTeste/{id}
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

