using Microsoft.AspNetCore.Mvc;
using QoreAnalytics.Applications.Services;
using QoreAnalytics.DTOs.PassosTesteDto;
using QoreAnalytics.Exceptions;

namespace QoreAnalytics.Controllers
{
    /// <summary>
    /// Endpoints REST para gerenciamento dos passos de teste vinculados aos planos de teste.
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    public class PassosTesteController : ControllerBase
    {
        private readonly PassosTesteService _service;

        public PassosTesteController(PassosTesteService service)
        {
            _service = service;
        }

        // GET: api/PassosTeste
        //[HttpGet]
        //public ActionResult<List<LerPassosTesteDto>> Listar()
        //{
        //    var passos = _service.Listar();
        //    return Ok(passos);
        //}

        //// GET: api/PassosTeste/plano/{planoTesteId}
        //[HttpGet("plano/{planoTesteId}")]
        //public ActionResult<List<LerPassosTesteDto>> ListarPorPlano(int planoTesteId)
        //{
        //    return ExecutarAcao(() => Ok(_service.ListarPorPlanoId(planoTesteId)));
        //}

        //// GET: api/PassosTeste/{id}
        //[HttpGet("{id}")]
        //public ActionResult<LerPassosTesteDto> ObterPorId(int id)
        //{
        //    return ExecutarAcao(() => Ok(_service.ObterPorId(id)));
        //}

        //// POST: api/PassosTeste
        //[HttpPost]
        //public ActionResult<LerPassosTesteDto> Criar([FromBody] CriarPassosTesteDto dto)
        //{
        //    if (!ModelState.IsValid)
        //    {
        //        return BadRequest(ModelState);
        //    }

        //    return ExecutarAcao(() =>
        //    {
        //        var novoPasso = _service.Adicionar(dto);
        //        return CreatedAtAction(nameof(ObterPorId), new { id = novoPasso.Id }, novoPasso);
        //    });
        //}

        //// PUT: api/PassosTeste/{id}
        //[HttpPut("{id}")]
        //public ActionResult<LerPassosTesteDto> Atualizar(int id, [FromBody] AtualizarPassosTesteDto dto)
        //{
        //    if (!ModelState.IsValid)
        //    {
        //        return BadRequest(ModelState);
        //    }

        //    return ExecutarAcao(() => Ok(_service.Atualizar(id, dto)));
        //}

        //// DELETE: api/PassosTeste/{id}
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

        [HttpPost("gerar")]
        public async Task<IActionResult> Gerar(
            [FromBody] string request)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(request))
                    return BadRequest("O prompt é obrigatório.");

                var resposta = await _service.GerarPlanoAsync(
                    request
                );

                return Ok(new
                {
                    Resposta = resposta
                });
            }
            catch (Exception e)
            {
                return BadRequest(e.Message);
            }
        }

    }
}
