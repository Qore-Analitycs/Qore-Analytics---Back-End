using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using QoreAnalytics.Applications.Autentication;
using QoreAnalytics.Applications.Services;
using QoreAnalytics.DTOs.EmpresaDto;
using QoreAnalytics.DTOs.ProjetoDTO;
using QoreAnalytics.Enums;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Interfaces;

namespace QoreAnalytics.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class EmpresaController : ControllerBase
    {
        private readonly EmpresaService _service;
        private readonly IProjetoAcessoService _acessoService;

        public EmpresaController(
            EmpresaService service,
            IProjetoAcessoService acessoService)
        {
            _service = service;
            _acessoService = acessoService;
        }

        [HttpGet]
        public ActionResult<List<ListarEmpresaDTO>> Listar(
            [FromQuery] string? nome = null,
            [FromQuery] string? busca = null)
        {
            try
            {
                var escopo = _acessoService.ResolverEscopo(User);
                var termo = !string.IsNullOrWhiteSpace(nome) ? nome : busca;
                return Ok(_service.Listar(termo, escopo));
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { mensagem = ex.Message });
            }
        }

        [HttpGet("{id}")]
        public ActionResult<ListarEmpresaDTO> ObterPorId(int id)
        {
            if (id <= 0)
            {
                return BadRequest(new { mensagem = "Informe um ID de empresa válido." });
            }

            try
            {
                var escopo = _acessoService.ResolverEscopo(User);
                return Ok(_service.ObterPorId(id, escopo));
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { mensagem = ex.Message });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { mensagem = ex.Message });
            }
        }

        [HttpGet("{id}/projetos")]
        public ActionResult<List<LerProjetosDTO>> ListarProjetosDaEmpresa(int id)
        {
            if (id <= 0)
            {
                return BadRequest(new { mensagem = "Informe um ID de empresa válido." });
            }

            try
            {
                var escopo = _acessoService.ResolverEscopo(User);
                var empresa = _service.ObterPorId(id, escopo);
                return Ok(empresa.Projetos);
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { mensagem = ex.Message });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { mensagem = ex.Message });
            }
        }

        [HttpPost]
        [ExigirPerfis(TpPerfilUsuario.ADMIN)]
        public ActionResult<ListarEmpresaDTO> Criar([FromBody] CriarEmpresaDTO dto)
        {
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
