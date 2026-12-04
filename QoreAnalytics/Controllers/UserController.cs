using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using QoreAnalytics.Applications.Autentication;
using QoreAnalytics.Applications.Services;
using QoreAnalytics.DTOs.PaginadoDto;
using QoreAnalytics.DTOs.PaginadoDto.UsuarioPaginadoDto;
using QoreAnalytics.DTOs.UserDto;
using QoreAnalytics.Enums;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Helpers;
using QoreAnalytics.Interfaces;

namespace QoreAnalytics.Controllers
{
    [Route("api/")]
    [ApiController]
    [Authorize]
    public class UserController : ControllerBase
    {
        private readonly UserService _userService;
        private readonly IProjetoAcessoService _acessoService;

        public UserController(
            UserService userService,
            IProjetoAcessoService acessoService)
        {
            _userService = userService;
            _acessoService = acessoService;
        }

        [HttpGet("usuarios")]
        [ExigirPerfis(TpPerfilUsuario.ADMIN, TpPerfilUsuario.QA)]
        public ActionResult<UsuarioPaginadoDto> ObterUsuarios(
            [FromQuery] string? nome,
            [FromQuery] int? pagina,
            [FromQuery] int? cargo,
            [FromQuery] bool? status,
            [FromQuery] int? projetoId,
            [FromQuery] int? tamanhoPagina)
        {
            UsuarioPaginadoDto usuarios = _userService.ObterUsuarios(pagina, tamanhoPagina, nome, cargo, status, projetoId);
            var baseUrl = UrlPublicaHelper.ObterBaseUrlPublica(Request);

            return Ok(new UsuarioPaginadoDto
            {
                TotalItens = usuarios.TotalItens,
                PorCargo = usuarios.PorCargo.ToList(),
                Itens = (usuarios.Itens ?? new List<ListarUsuarioDto>())
                    .Select(item => ClonarUsuarioComUrl(item, baseUrl))
                    .ToList()
            });
        }

        [HttpPost("usuarios")]
        [ExigirPerfis(TpPerfilUsuario.ADMIN)]
        public ActionResult CriarUsuario([FromBody] CriarUsuarioDto criarUsuarioDto)
        {
            try
            {
                _userService.CriarUsuario(criarUsuarioDto);
                return Created();
            }
            catch (Exception e)
            {
                return BadRequest(new { mensagem = e.Message });
            }
        }

        [HttpGet("usuarios/{id}")]
        public ActionResult<ListarUsuarioDto> ObterUsuarioPorId(Guid id)
        {
            EscopoAcessoUsuario escopo;
            try
            {
                escopo = _acessoService.ResolverEscopo(User);
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { mensagem = ex.Message });
            }

            if (!escopo.EhAdmin && !escopo.EhQa && escopo.UsuarioId != id)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { mensagem = "Acesso negado." });
            }

            try
            {
                ListarUsuarioDto usuario = _userService.ObterUsuarioPorId(id);
                return Ok(ClonarUsuarioComUrl(usuario, UrlPublicaHelper.ObterBaseUrlPublica(Request)));
            }
            catch (Exception e)
            {
                return NotFound(new { mensagem = e.Message });
            }
        }

        [HttpPatch("usuarios/desativar/{id}")]
        [ExigirPerfis(TpPerfilUsuario.ADMIN)]
        public ActionResult DesativarUsuario(Guid id)
        {
            try
            {
                var escopo = _acessoService.ResolverEscopo(User);
                if (escopo.UsuarioId == id)
                {
                    return BadRequest(new { mensagem = "Não é possível desativar o próprio usuário autenticado." });
                }

                _userService.DesativarUsuario(id);
                return Ok();
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { mensagem = ex.Message });
            }
            catch (Exception e)
            {
                return NotFound(new { mensagem = e.Message });
            }
        }

        [HttpPatch("usuarios/ativar/{id}")]
        [ExigirPerfis(TpPerfilUsuario.ADMIN)]
        public ActionResult AtivarUsuario(Guid id)
        {
            try
            {
                _userService.AtivarUsuario(id);
                return Ok();
            }
            catch (Exception e)
            {
                return NotFound(new { mensagem = e.Message });
            }
        }

        [HttpPatch("usuarios/alterar/{id}")]
        [ExigirPerfis(TpPerfilUsuario.ADMIN)]
        public ActionResult AlterarUsuario(Guid id, [FromForm] AlterarUsuarioDto alterarUsuarioDto)
        {
            try
            {
                _userService.AlterarUsuario(alterarUsuarioDto, id);
                return Ok();
            }
            catch (Exception e)
            {
                return BadRequest(new { mensagem = e.Message });
            }
        }

        [HttpPatch("usuarios/{id}/projeto")]
        [HttpPatch("usuarios/{id}/projetos")]
        [ExigirPerfis(TpPerfilUsuario.ADMIN)]
        public ActionResult<ListarUsuarioDto> AlterarProjetoUsuario(Guid id, [FromBody] AlterarProjetoUsuarioDto dto)
        {
            try
            {
                var atualizado = _userService.AlterarProjetoUsuario(id, dto?.ProjetoId, dto?.ProjetosIds);
                return Ok(ClonarUsuarioComUrl(atualizado, UrlPublicaHelper.ObterBaseUrlPublica(Request)));
            }
            catch (KeyNotFoundException e)
            {
                return NotFound(new { mensagem = e.Message });
            }
            catch (Exception e)
            {
                return BadRequest(new { mensagem = e.Message });
            }
        }


        [HttpPut("usuarios/atualizar-foto/{id}")]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(3 * 1024 * 1024)]
        public async Task<IActionResult> Atualizar(Guid id, IFormFile arquivo)
        {
            try
            {
                var escopo = await _acessoService.ResolverEscopoAsync(User);
                if (!escopo.EhAdmin && escopo.UsuarioId != id)
                {
                    return StatusCode(StatusCodes.Status403Forbidden, new { mensagem = "Acesso negado." });
                }

                var fotoUrl = await _userService.AtualizarAsync(id, arquivo);
                var fotoPublica = UrlPublicaHelper.ResolverOpcional(fotoUrl, UrlPublicaHelper.ObterBaseUrlPublica(Request));
                return Ok(new { fotoUrl = fotoPublica });
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { mensagem = ex.Message });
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

        private static ListarUsuarioDto ClonarUsuarioComUrl(ListarUsuarioDto u, string baseUrl) => new()
        {
            Id = u.Id,
            Nome = u.Nome,
            Email = u.Email,
            Ativo = u.Ativo,
            Cargo = new CargoDto { Id = u.Cargo.Id, Nome = u.Cargo.Nome },
            Imagem = UrlPublicaHelper.ResolverOpcional(u.Imagem, baseUrl),
            ProjetoId = u.ProjetoId,
            Projeto = u.Projeto,
            Projetos = u.Projetos.Select(p => new ProjetoResumoUsuarioDto { Id = p.Id, Nome = p.Nome }).ToList()
        };
    }
}
