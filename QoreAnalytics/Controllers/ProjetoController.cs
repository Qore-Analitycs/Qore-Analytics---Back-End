using Microsoft.AspNetCore.Mvc;
using QoreAnalytics.Applications.Services;
using QoreAnalytics.DTOs.ProjetoDTO;
using QoreAnalytics.Enums;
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
        public ActionResult<List<LerProjetosDTO>> Listar(
            [FromQuery] string? nome = null,
            [FromQuery] string? busca = null,
            [FromQuery] TpEmpresa? empresa = null,
            [FromQuery] int? empresaId = null,
            [FromQuery] bool? status = null,
            [FromQuery] bool? ativo = null)
        {
            var termoBusca = !string.IsNullOrWhiteSpace(nome) ? nome : busca;
            var filtroEmpresa = empresa ?? (empresaId.HasValue && Enum.IsDefined(typeof(TpEmpresa), empresaId.Value)
                ? (TpEmpresa)empresaId.Value
                : null);
            var filtroStatus = status ?? ativo;
            var projetos = _service.Listar(termoBusca, filtroEmpresa, filtroStatus);
            return Ok(projetos);
        }

        [HttpGet("{id}")]
        public ActionResult<LerProjetosDTO> ObterPorId(int id)
        {
            return Executar(() => Ok(_service.ObterPorId(id)));
        }

        [HttpPost]
        public ActionResult<LerProjetosDTO> Criar([FromBody] CriarProjetoDTO dto)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            return Executar(() =>
            {
                var novoProjeto = _service.Adicionar(dto);
                return CreatedAtAction(nameof(ObterPorId), new { id = novoProjeto.Id }, novoProjeto);
            });
        }

        [HttpPut("{id}")]
        public ActionResult<LerProjetosDTO> Atualizar(int id, [FromBody] AtualizarProjetoDTO dto)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            return Executar(() => Ok(_service.Atualizar(id, dto)));
        }

        [HttpPatch("{id}/ativar")]
        public ActionResult<LerProjetosDTO> Ativar(int id)
        {
            return Executar(() => Ok(_service.AlterarStatus(id, true)));
        }

        [HttpPatch("{id}/desativar")]
        public ActionResult<LerProjetosDTO> Desativar(int id)
        {
            return Executar(() => Ok(_service.AlterarStatus(id, false)));
        }

        [HttpPut("{id}/usuarios")]
        public ActionResult<LerProjetosDTO> DefinirUsuarios(int id, [FromBody] VincularUsuariosProjetoDTO dto)
        {
            return Executar(() => Ok(_service.DefinirUsuarios(id, dto.UsuariosIds)));
        }

        [HttpPost("{id}/usuarios/{usuarioId}")]
        public ActionResult<LerProjetosDTO> AdicionarUsuario(int id, Guid usuarioId)
        {
            return Executar(() => Ok(_service.AdicionarUsuario(id, usuarioId)));
        }

        [HttpDelete("{id}/usuarios/{usuarioId}")]
        public ActionResult<LerProjetosDTO> RemoverUsuario(int id, Guid usuarioId)
        {
            return Executar(() => Ok(_service.RemoverUsuario(id, usuarioId)));
        }

        [HttpDelete("{id}")]
        public IActionResult Remover(int id)
        {
            return Executar(() =>
            {
                _service.Remover(id);
                return NoContent();
            });
        }

        private ActionResult Executar(Func<ActionResult> acao)
        {
            try
            {
                return acao();
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { mensagem = ex.Message });
            }
            catch (DomainException ex)
            {
                return BadRequest(new { mensagem = ex.Message });
            }
        }
    }
}
