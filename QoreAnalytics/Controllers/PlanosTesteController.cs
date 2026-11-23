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
        //// GET: api/PlanosTeste
        //[HttpGet]
        //public ActionResult<List<LerPlanosTesteDto>> Listar()
        //{
        //    var planos = _service.Listar();
        //    return Ok(planos);
        //}
        //// GET: api/PlanosTeste/{id}
        //[HttpGet("{id}")]
        //public ActionResult<LerPlanosTesteDto> ObterPorId(int id)
        //{
        //    return ExecutarAcao(() => Ok(_service.ObterPorId(id)));
        //}

        //// POST: api/PlanosTeste
        //[HttpPost]
        //public ActionResult<LerPlanosTesteDto> Criar([FromBody] CriarPlanosTesteDto dto)
        //{
        //    if (!ModelState.IsValid)
        //    {
        //        return BadRequest(ModelState);
        //    }

        //    return ExecutarAcao(() =>
        //    {
        //        var novoPlano = _service.Adicionar(dto);
        //        return CreatedAtAction(nameof(ObterPorId), new { id = novoPlano.Id }, novoPlano);
        //    });
        //}

        //// PUT: api/PlanosTeste/{id}
        //[HttpPut("{id}")]
        //public ActionResult<LerPlanosTesteDto> Atualizar(int id, [FromBody] AtuaizarPlanosTesteDto dto)
        //{
        //    if (!ModelState.IsValid)
        //    {
        //        return BadRequest(ModelState);
        //    }

        //    return ExecutarAcao(() => Ok(_service.Atualizar(id, dto)));
        //}

        //// DELETE: api/PlanosTeste/{id}
        //[HttpDelete("{id}")]
        //public IActionResult Remover(int id)
        //{
        //    return ExecutarAcao(() =>
        //    {
        //        _service.Remover(id);
        //        return NoContent();
        //    });
        //}

        //private ActionResult ExecutarAcao(Func<ActionResult> acao)
        //{
        //    try
        //    {
        //        return acao();
        //    }
        //    catch (Exception ex) when (ex is KeyNotFoundException or DomainException)
        //    {
        //        return ex is KeyNotFoundException
        //            ? NotFound(new { mensagem = ex.Message })
        //            : BadRequest(new { mensagem = ex.Message });
        //    }
        //}
    }
}

