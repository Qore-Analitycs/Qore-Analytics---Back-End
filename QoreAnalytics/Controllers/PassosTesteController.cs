using Microsoft.AspNetCore.Mvc;
using QoreAnalytics.DTOs.PlanosTesteDto.GerarPlanoTesteDto;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Interfaces;
using System.Text.Json;

namespace QoreAnalytics.Controllers
{
    /// <summary>
    /// Endpoint de geração de roteiro e casos de teste via IA (em memória, para preenchimento e edição no frontend antes de salvar/executar).
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    public class PassosTesteController : ControllerBase
    {
        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly IGeradorPlanoTeste _gerador;

        public PassosTesteController(IGeradorPlanoTeste gerador)
        {
            _gerador = gerador;
        }

        // POST: api/PassosTeste/gerar
        // Aceita tanto um objeto { "urlPullRequest", "urlAlvo", "prompt", "githubToken" } quanto uma string simples
        [HttpPost("gerar")]
        public async Task<IActionResult> Gerar([FromBody] JsonElement request, CancellationToken ct)
        {
            try
            {
                var roteiroRequest = ExtrairRequisicao(request);
                if (string.IsNullOrWhiteSpace(roteiroRequest.Prompt) &&
                    string.IsNullOrWhiteSpace(roteiroRequest.UrlPullRequest))
                {
                    return BadRequest(new { mensagem = "Informe o prompt do fluxo ou a URL do Pull Request / Commit." });
                }

                GerarPlanoTesteDto resposta = await _gerador.GerarRoteiroAsync(roteiroRequest, ct);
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

        private static GerarRoteiroRequest ExtrairRequisicao(JsonElement body)
        {
            if (body.ValueKind == JsonValueKind.String)
            {
                return new GerarRoteiroRequest
                {
                    Prompt = body.GetString() ?? string.Empty
                };
            }

            if (body.ValueKind == JsonValueKind.Object)
            {
                return JsonSerializer.Deserialize<GerarRoteiroRequest>(body.GetRawText(), JsonOpts)
                    ?? new GerarRoteiroRequest();
            }

            return new GerarRoteiroRequest();
        }
    }
}
