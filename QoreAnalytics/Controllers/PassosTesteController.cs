using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using QoreAnalytics.Applications.Autentication;
using QoreAnalytics.DTOs.PlanosTesteDto.GerarPlanoTesteDto;
using QoreAnalytics.Enums;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Interfaces;

namespace QoreAnalytics.Controllers
{
    /// <summary>
    /// Endpoint único que recebe o prompt (e PR opcional) para gerar o roteiro e preencher a tela antes da execução.
    /// Restrito a ADMIN e QA; QA deve informar 'assignedDevs'.
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    [ExigirPerfis(TpPerfilUsuario.ADMIN, TpPerfilUsuario.QA)]
    public class PassosTesteController : ControllerBase
    {
        private readonly IGeradorPlanoTeste _gerador;
        private readonly IProjetoAcessoService? _acessoService;

        public PassosTesteController(
            IGeradorPlanoTeste gerador,
            IProjetoAcessoService? acessoService = null)
        {
            _gerador = gerador;
            _acessoService = acessoService;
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
                     string.IsNullOrWhiteSpace(request.UrlPullRequest) &&
                     request.ProjetoId is not > 0))
                {
                    return BadRequest(new { mensagem = "Informe o prompt do fluxo, a URL do Pull Request ou um projetoId com repositório vinculado." });
                }

                EscopoAcessoUsuario? escopo = null;
                List<Guid> devsValidadosIds = new();

                if (_acessoService != null)
                {
                    var fallbackId = HttpContextCallerHelper.ExtrairUsuarioFallback(Request) ?? request.UsuarioId;
                    escopo = await _acessoService.ResolverEscopoAsync(User, fallbackId, ct);
                    _acessoService.GarantirPermissaoCriacaoExecucaoTeste(escopo);

                    if (request.ProjetoId is > 0)
                    {
                        _acessoService.GarantirAcessoProjeto(escopo, request.ProjetoId);
                    }

                    var devs = await _acessoService.ValidarDevsAtribuidosAsync(
                        request.AssignedDevs,
                        obrigatorio: false,
                        projetoId: request.ProjetoId,
                        ct: ct);
                    devsValidadosIds = devs.Select(d => d.Id).ToList();
                }

                GerarPlanoTesteDto resposta = await _gerador.GerarRoteiroAsync(request, ct);
                if (escopo != null)
                {
                    resposta.CriadoPorUsuarioId = escopo.UsuarioId;
                    resposta.AssignedDevs = devsValidadosIds;
                }

                return Ok(new { Resposta = resposta });
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { mensagem = ex.Message });
            }
            catch (SiteIndevidoException ex)
            {
                return BadRequest(new { alertaSiteIndevido = true, categoriaRisco = ex.Categoria, valido = false, mensagem = ex.Message });
            }
            catch (DomainException ex)
            {
                return BadRequest(new { valido = false, mensagem = ex.Message });
            }
            catch (Exception e)
            {
                return BadRequest(new { mensagem = e.Message });
            }
        }
    }
}
