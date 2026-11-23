using Microsoft.AspNetCore.Mvc;
using QoreAnalytics.DTOs.PlanosTesteDto.GerarPlanoTesteDto;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Interfaces;

namespace QoreAnalytics.Controllers
{
    /// <summary>
    /// Endpoint único que recebe o prompt (e PR opcional) para gerar o roteiro e preencher a tela antes da execução.
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    public class PassosTesteController : ControllerBase
    {
        private readonly IGeradorPlanoTeste _gerador;

        public PassosTesteController(IGeradorPlanoTeste gerador)
        {
            _gerador = gerador;
        }

        // POST: api/PassosTeste/gerar
        [HttpPost("gerar")]
        public async Task<ActionResult<GerarPlanoTesteDto>> Gerar(
            [FromBody] GerarRoteiroRequest request,
            CancellationToken ct)
        {
            try
            {
                if (request == null ||
                    (string.IsNullOrWhiteSpace(request.Prompt) &&
                     string.IsNullOrWhiteSpace(request.UrlPullRequest)))
                {
                    return BadRequest(new { mensagem = "Informe o prompt do fluxo ou a URL do Pull Request / Commit." });
                }

                GerarPlanoTesteDto resposta = await _gerador.GerarRoteiroAsync(request, ct);
                return Ok(new { Resposta = resposta });
            }
            catch (DomainException ex)
            {
                return BadRequest(new { mensagem = ex.Message });
            }
            catch (Exception e)
            {
                return BadRequest(new { mensagem = e.Message });
            }
        }
    }
}
