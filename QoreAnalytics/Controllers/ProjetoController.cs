using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using QoreAnalytics.Applications.Autentication;
using QoreAnalytics.Applications.Services;
using QoreAnalytics.DTOs.PaginadoDto;
using QoreAnalytics.DTOs.ProjetoDTO;
using QoreAnalytics.Enums;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Interfaces;

namespace QoreAnalytics.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class ProjetoController : ControllerBase
    {
        private readonly ProjetoService _service;
        private readonly IProjetoAcessoService _acessoService;

        public ProjetoController(
            ProjetoService service,
            IProjetoAcessoService acessoService)
        {
            _service = service;
            _acessoService = acessoService;
        }

        [HttpGet]
        public ActionResult<PaginadoDto<LerProjetosDTO>> Listar(
            [FromQuery] string? nome = null,
            [FromQuery] string? busca = null,
            [FromQuery] string? empresa = null,
            [FromQuery] int? empresaId = null,
            [FromQuery] bool? status = null,
            [FromQuery] bool? ativo = null,
            [FromQuery] int? pagina = null,
            [FromQuery] int? tamanhoPagina = null,
            [FromQuery] Guid? usuarioId = null)
        {
            return Executar(() =>
            {
                var usuarioEfetivo = usuarioId ?? HttpContextCallerHelper.ExtrairUsuarioFallback(Request);
                var filtro = _acessoService.ResolverFiltro(User, null, usuarioEfetivo);
                var termoBusca = !string.IsNullOrWhiteSpace(nome) ? nome : busca;
                var filtroStatus = status ?? ativo;
                var projetos = _service.Listar(
                    termoBusca,
                    empresa,
                    empresaId,
                    filtroStatus,
                    pagina,
                    tamanhoPagina,
                    filtro.ProjetosPermitidos);
                return Ok(projetos);
            });
        }

        [HttpGet("{id}")]
        public ActionResult<LerProjetosDTO> ObterPorId(int id, [FromQuery] Guid? usuarioId = null)
        {
            return Executar(() =>
            {
                var usuarioEfetivo = usuarioId ?? HttpContextCallerHelper.ExtrairUsuarioFallback(Request);
                var escopo = _acessoService.ResolverEscopo(User, usuarioEfetivo);
                _acessoService.GarantirAcessoProjeto(escopo, id);
                return Ok(_service.ObterPorId(id));
            });
        }

        [HttpPost]
        [Authorize(Roles = "ADMIN")]
        [ExigirPerfis(TpPerfilUsuario.ADMIN)]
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
        [Authorize(Roles = "ADMIN")]
        [ExigirPerfis(TpPerfilUsuario.ADMIN)]
        public ActionResult<LerProjetosDTO> Atualizar(int id, [FromBody] AtualizarProjetoDTO dto)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            return Executar(() => Ok(_service.Atualizar(id, dto)));
        }

        [HttpPatch("{id}/ativar")]
        [Authorize(Roles = "ADMIN")]
        [ExigirPerfis(TpPerfilUsuario.ADMIN)]
        public ActionResult<LerProjetosDTO> Ativar(int id)
        {
            return Executar(() => Ok(_service.AlterarStatus(id, true)));
        }

        [HttpPatch("{id}/desativar")]
        [Authorize(Roles = "ADMIN")]
        [ExigirPerfis(TpPerfilUsuario.ADMIN)]
        public ActionResult<LerProjetosDTO> Desativar(int id)
        {
            return Executar(() => Ok(_service.AlterarStatus(id, false)));
        }

        [HttpPut("{id}/usuarios")]
        [Authorize(Roles = "ADMIN")]
        [ExigirPerfis(TpPerfilUsuario.ADMIN)]
        public ActionResult<LerProjetosDTO> DefinirUsuarios(int id, [FromBody] VincularUsuariosProjetoDTO dto)
        {
            return Executar(() => Ok(_service.DefinirUsuarios(id, dto.UsuariosIds)));
        }

        [HttpPost("{id}/usuarios/{usuarioId}")]
        [Authorize(Roles = "ADMIN")]
        [ExigirPerfis(TpPerfilUsuario.ADMIN)]
        public ActionResult<LerProjetosDTO> AdicionarUsuario(int id, Guid usuarioId)
        {
            return Executar(() => Ok(_service.AdicionarUsuario(id, usuarioId)));
        }

        [HttpDelete("{id}/usuarios/{usuarioId}")]
        [Authorize(Roles = "ADMIN")]
        [ExigirPerfis(TpPerfilUsuario.ADMIN)]
        public ActionResult<LerProjetosDTO> RemoverUsuario(int id, Guid usuarioId)
        {
            return Executar(() => Ok(_service.RemoverUsuario(id, usuarioId)));
        }

        [HttpDelete("{id}")]
        [Authorize(Roles = "ADMIN")]
        [ExigirPerfis(TpPerfilUsuario.ADMIN)]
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
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { mensagem = ex.Message });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { mensagem = ex.Message });
            }
            catch (SiteIndevidoException ex)
            {
                return BadRequest(new { alertaSiteIndevido = true, categoriaRisco = ex.Categoria, valido = false, mensagem = ex.Message });
            }
            catch (DomainException ex)
            {
                return BadRequest(new { mensagem = ex.Message });
            }
        }
    }
}
