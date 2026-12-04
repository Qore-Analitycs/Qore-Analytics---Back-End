using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using QoreAnalytics.Applications.Autentication;
using QoreAnalytics.Applications.Services;
using QoreAnalytics.DTOs.PaginadoDto;
using QoreAnalytics.DTOs.PlaywrightDto;
using QoreAnalytics.Enums;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Helpers;
using QoreAnalytics.Interfaces;

namespace QoreAnalytics.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class PlaywrightController : ControllerBase
    {
        private readonly PlaywrightService _playwrightService;
        private readonly ExecucaoOrquestradorService _orquestrador;
        private readonly IProjetoAcessoService _acessoService;

        public PlaywrightController(
            PlaywrightService playwrightService,
            ExecucaoOrquestradorService orquestrador,
            IProjetoAcessoService acessoService)
        {
            _playwrightService = playwrightService;
            _orquestrador = orquestrador;
            _acessoService = acessoService;
        }

        // Endpoints legados de diagnóstico/POC (não usados no fluxo atual):
        //// GET: api/Playwright/tools
        //[HttpGet("tools")]
        //public async Task<IActionResult> ListarTools(CancellationToken ct)
        //{
        //    return await ExecutarSeguroAsync(async () =>
        //    {
        //        await using var client = await _playwrightService.IniciarSessaoAsync(0, ct);
        //        var tools = await _playwrightService.ListarToolsAsync(client, ct);

        //        var resposta = tools.Select(t => new
        //        {
        //            nome = t.Name,
        //            descricao = t.Description,
        //            parametros = t.JsonSchema
        //        });

        //        return Ok(new { total = tools.Count, tools = resposta });
        //    });
        //}

        //// POST: api/Playwright/testar-navegacao
        //[HttpPost("testar-navegacao")]
        //public async Task<IActionResult> TestarNavegacao([FromBody] TestarNavegacaoRequest request, CancellationToken ct)
        //{
        //    return await ExecutarSeguroAsync(async () =>
        //    {
        //        await using var client = await _playwrightService.IniciarSessaoAsync(0, ct);

        //        var resultadoNavegacao = await _playwrightService.NavegarAsync(client, request.Url, ct);
        //        var snapshot = await _playwrightService.CapturarSnapshotAsync(client, ct);

        //        return Ok(new
        //        {
        //            url = request.Url,
        //            resultadoNavegacao,
        //            snapshot
        //        });
        //    });
        //}

        //// POST: api/Playwright/executar-agente
        //[HttpPost("executar-agente")]
        //public async Task<ActionResult<ResultadoAgenteMcpDto>> ExecutarAgente(
        //    [FromBody] ExecutarAgenteMcpRequest request,
        //    CancellationToken ct)
        //{
        //    return await ExecutarSeguroAsync(async () =>
        //    {
        //        var resultado = await _agenteService.ExecutarObjetivoAsync(request, ct);
        //        return Ok(resultado);
        //    });
        //}

        //// POST: api/Playwright/executar-completo
        //// Comentado para manter o prompt exclusivo em POST /api/PassosTeste/gerar e a execução em POST /api/Playwright/executar-passos/iniciar
        //[HttpPost("executar-completo")]
        //public async Task<ActionResult<ExecucaoIniciadaDto>> ExecutarCompleto(
        //    [FromBody] ExecutarCompletoRequest request,
        //    CancellationToken ct)
        //{
        //    return await ExecutarSeguroAsync(async () =>
        //    {
        //        var iniciado = await _orquestrador.IniciarExecucaoCompletaAsync(
        //            request,
        //            ExtrairContextoCaller(),
        //            ct);
        //        return Accepted(iniciado);
        //    });
        //}

        //// POST: api/Playwright/executar-passos
        //// Versão síncrona bloqueante comentada; usar executar-completo ou executar-passos/iniciar (assíncronos ao vivo)
        //[HttpPost("executar-passos")]
        //public async Task<ActionResult<RelatorioExecucaoMcpDto>> ExecutarPassos(
        //    [FromBody] ExecutarPassosMcpRequest request,
        //    CancellationToken ct)
        //{
        //    return await ExecutarSeguroAsync(async () =>
        //    {
        //        var relatorio = await _orquestrador.ExecutarPassosSincronoAsync(
        //            request,
        //            ExtrairContextoCaller(),
        //            ct);
        //        return Ok(relatorio);
        //    });
        //}

        // POST: api/Playwright/executar-passos/iniciar
        // Persiste os passos e inicia a execução em background (ADMIN/QA; QA deve informar 'assignedDevs'; DEV bloqueado com 403)
        [HttpPost("executar-passos/iniciar")]
        [Authorize(Roles = "ADMIN,QA")]
        [ExigirPerfis(TpPerfilUsuario.ADMIN, TpPerfilUsuario.QA)]
        public async Task<ActionResult<ExecucaoIniciadaDto>> IniciarExecucaoPassos(
            [FromBody] ExecutarPassosMcpRequest request,
            CancellationToken ct)
        {
            return await ExecutarSeguroAsync(async () =>
            {
                var caller = HttpContextCallerHelper.ExtrairContextoCaller(HttpContext, request?.UsuarioId);
                var iniciado = await _orquestrador.IniciarExecucaoPassosAsync(
                    request!,
                    caller,
                    ct);
                return Accepted(iniciado.ComBaseUrl(ObterBaseUrlRequisicao()));
            });
        }

        // GET: api/Playwright/execucoes?projetoId=&usuarioId=&executadoPorId=&pagina=1&tamanhoPagina=10
        // ListAll unificado filtrado por RBAC: DEV (atribuídos), QA (criados/executados), ADMIN (todos)
        [HttpGet("execucoes")]
        public async Task<ActionResult<PaginadoDto<ExecucaoResumoDto>>> ListarExecucoes(
            [FromQuery] int? projetoId = null,
            [FromQuery] Guid? usuarioId = null,
            [FromQuery] Guid? executadoPorId = null,
            [FromQuery] int? pagina = null,
            [FromQuery] int? tamanhoPagina = null,
            CancellationToken ct = default)
        {
            return await ExecutarSeguroAsync(async () =>
            {
                var escopo = await _acessoService.ResolverEscopoAsync(
                    User,
                    usuarioId ?? HttpContextCallerHelper.ExtrairUsuarioFallback(Request),
                    ct);
                var filtroAutor = ResolverFiltroAutor(executadoPorId, escopo, usuarioId);
                var execucoes = await _orquestrador.ListarExecucoesAsync(
                    projetoId,
                    filtroAutor,
                    escopo,
                    pagina,
                    tamanhoPagina,
                    ct);
                var baseUrl = ObterBaseUrlRequisicao();
                return Ok(new PaginadoDto<ExecucaoResumoDto>
                {
                    TotalItens = execucoes.TotalItens,
                    Itens = execucoes.Itens.Select(item => item.ComBaseUrl(baseUrl)).ToList()
                });
            });
        }

        // GET: api/Playwright/historico?projetoId=&usuarioId=&executadoPorId=
        // GET: api/Playwright/execucoes/historico?projetoId=&usuarioId=&executadoPorId=
        // Histórico de logs validado por cargo: DEV (atribuídos), QA (criados/executados), ADMIN (todos)
        [HttpGet("historico")]
        [HttpGet("execucoes/historico")]
        public async Task<ActionResult<List<HistoricoLogTesteDto>>> ListarHistoricoLogs(
            [FromQuery] int? projetoId = null,
            [FromQuery] Guid? usuarioId = null,
            [FromQuery] Guid? executadoPorId = null,
            CancellationToken ct = default)
        {
            return await ExecutarSeguroAsync(async () =>
            {
                var escopo = await _acessoService.ResolverEscopoAsync(
                    User,
                    usuarioId ?? HttpContextCallerHelper.ExtrairUsuarioFallback(Request),
                    ct);
                var filtroAutor = ResolverFiltroAutor(executadoPorId, escopo, usuarioId);
                var historico = await _orquestrador.ListarHistoricoLogsAsync(
                    projetoId,
                    filtroAutor,
                    escopo,
                    ct);
                var baseUrl = ObterBaseUrlRequisicao();
                return Ok(historico.Select(item => item.ComBaseUrl(baseUrl)).ToList());
            });
        }

        // GET: api/Playwright/execucoes/{id}?usuarioId=
        [HttpGet("execucoes/{id}")]
        public async Task<ActionResult<RelatorioExecucaoMcpDto>> ObterExecucao(
            int id,
            [FromQuery] Guid? usuarioId = null,
            CancellationToken ct = default)
        {
            return await ExecutarSeguroAsync(async () =>
            {
                var escopo = await _acessoService.ResolverEscopoAsync(
                    User,
                    usuarioId ?? HttpContextCallerHelper.ExtrairUsuarioFallback(Request),
                    ct);
                var relatorio = await _orquestrador.ObterExecucaoAsync(id, ct);
                if (relatorio == null)
                    return NotFound(new { mensagem = $"Execução #{id} não encontrada." });

                _acessoService.GarantirAcessoExecucao(
                    escopo,
                    relatorio.CriadoPor?.Id,
                    relatorio.ExecutadoPor?.Id,
                    relatorio.AssignedDevs.Select(d => d.Id));
                return Ok(relatorio.ComBaseUrl(ObterBaseUrlRequisicao()));
            });
        }

        // POST: api/Playwright/execucoes/{id}/avaliar-dod
        // POST: api/Playwright/execucoes/{id}/assinar
        // Homologação/assinatura digital do documento restrita a usuários com perfil QA ou ADMIN (validado via JWT NameIdentifier no banco)
        [HttpPost("execucoes/{id}/avaliar-dod")]
        [HttpPost("execucoes/{id}/assinar")]
        [Authorize(Roles = "ADMIN,QA")]
        [ExigirPerfis(TpPerfilUsuario.ADMIN, TpPerfilUsuario.QA)]
        public async Task<ActionResult<AvaliacaoDodDto>> AvaliarDod(
            int id,
            [FromBody] AvaliarDodRequest request,
            CancellationToken ct)
        {
            return await ExecutarSeguroAsync(async () =>
            {
                var resultado = await _orquestrador.AvaliarDodAsync(
                    id,
                    request,
                    HttpContextCallerHelper.ExtrairContextoCaller(HttpContext),
                    ct);
                return Ok(resultado);
            });
        }

        // GET: api/Playwright/assinatura
        // Retorna os dados do assinante logado ("Nome - Cargo - Empresa") e o preview da assinatura salva no perfil
        [HttpGet("assinatura")]
        [Authorize]
        public async Task<ActionResult<AssinaturaPerfilDto>> ObterMinhaAssinatura(CancellationToken ct)
        {
            return await ExecutarSeguroAsync(async () =>
            {
                var perfil = await _orquestrador.ObterAssinaturaPerfilAsync(
                    HttpContextCallerHelper.ExtrairContextoCaller(HttpContext),
                    ct);
                return Ok(perfil);
            });
        }

        // PUT: api/Playwright/assinatura
        // Salva ou atualiza a assinatura padrão do usuário logado (checkbox "Salvar Assinatura")
        [HttpPut("assinatura")]
        [Authorize(Roles = "ADMIN,QA")]
        [ExigirPerfis(TpPerfilUsuario.ADMIN, TpPerfilUsuario.QA)]
        public async Task<ActionResult<AssinaturaPerfilDto>> SalvarMinhaAssinatura(
            [FromBody] SalvarAssinaturaPadraoRequest request,
            CancellationToken ct)
        {
            return await ExecutarSeguroAsync(async () =>
            {
                var perfil = await _orquestrador.SalvarAssinaturaPadraoAsync(
                    request,
                    HttpContextCallerHelper.ExtrairContextoCaller(HttpContext),
                    ct);
                return Ok(perfil);
            });
        }

        // GET: api/Playwright/execucoes/{id}/live
        [HttpGet("execucoes/{id}/live")]
        [AllowAnonymous]
        public IActionResult ObterFrameAoVivo(int id)
        {
            var pasta = _playwrightService.ObterPastaEvidencias(id);
            var livePath = Path.Combine(pasta, "live.png");

            if (!System.IO.File.Exists(livePath))
                return NoContent();

            Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate, max-age=0";
            return PhysicalFile(livePath, "image/png");
        }

        // GET: api/Playwright/execucoes/{id}/video
        [HttpGet("execucoes/{id}/video")]
        [AllowAnonymous]
        public async Task<IActionResult> ObterVideo(
            int id,
            [FromQuery] bool download = false,
            CancellationToken ct = default)
        {
            var videoPath = await _orquestrador.GarantirArquivoVideoLocalAsync(id, ct);
            if (string.IsNullOrWhiteSpace(videoPath) || !System.IO.File.Exists(videoPath))
                return NotFound(new { mensagem = $"Vídeo da execução #{id} não disponível." });

            return download
                ? PhysicalFile(videoPath, "video/webm", $"execucao-{id}.webm", enableRangeProcessing: true)
                : PhysicalFile(videoPath, "video/webm", enableRangeProcessing: true);
        }

        // GET: api/Playwright/execucoes/{id}/relatorio?usuarioId=
        // Retorna todos os dados estruturados da tela "Detalhe do teste / Relatório" (vídeo + timeline + roteiro + resultados)
        [HttpGet("execucoes/{id}/relatorio")]
        public async Task<ActionResult<RelatorioDetalheTesteDto>> ObterRelatorioDetalhe(
            int id,
            [FromQuery] Guid? usuarioId = null,
            CancellationToken ct = default)
        {
            return await ExecutarSeguroAsync(async () =>
            {
                var escopo = await _acessoService.ResolverEscopoAsync(
                    User,
                    usuarioId ?? HttpContextCallerHelper.ExtrairUsuarioFallback(Request),
                    ct);
                var relatorio = await _orquestrador.ObterRelatorioDetalheAsync(id, ct);
                if (relatorio == null)
                    return NotFound(new { mensagem = $"Execução #{id} não encontrada." });

                _acessoService.GarantirAcessoExecucao(
                    escopo,
                    relatorio.CriadoPor?.Id,
                    relatorio.ExecutadoPor?.Id,
                    relatorio.AssignedDevs.Select(d => d.Id));
                return Ok(relatorio.ComBaseUrl(ObterBaseUrlRequisicao()));
            });
        }

        // GET: api/Playwright/execucoes/{id}/relatorio/exportar?download=false&usuarioId=
        // Exporta o relatório visual completo em HTML (autônomo quando download=true, com vídeo embutido para funcionar offline)
        [HttpGet("execucoes/{id}/relatorio/exportar")]
        public async Task<IActionResult> ExportarRelatorioHtml(
            int id,
            [FromQuery] bool download = false,
            [FromQuery] Guid? usuarioId = null,
            CancellationToken ct = default)
        {
            return await ExecutarSeguroAsync(async () =>
            {
                var escopo = await _acessoService.ResolverEscopoAsync(
                    User,
                    usuarioId ?? HttpContextCallerHelper.ExtrairUsuarioFallback(Request),
                    ct);
                var resumo = await _orquestrador.ObterExecucaoAsync(id, ct);
                if (resumo == null)
                    return NotFound(new { mensagem = $"Execução #{id} não encontrada." });

                _acessoService.GarantirAcessoExecucao(
                    escopo,
                    resumo.CriadoPor?.Id,
                    resumo.ExecutadoPor?.Id,
                    resumo.AssignedDevs.Select(d => d.Id));

                var baseUrl = ObterBaseUrlRequisicao();
                var html = await _orquestrador.GerarHtmlRelatorioExportacaoAsync(
                    id,
                    baseUrl,
                    incorporarVideoOffline: true,
                    ct);
                if (html == null)
                    return NotFound(new { mensagem = $"Execução #{id} não encontrada." });

                var bytes = System.Text.Encoding.UTF8.GetBytes(html);
                return download
                    ? File(bytes, "text/html; charset=utf-8", $"relatorio-execucao-{id}.html")
                    : Content(html, "text/html; charset=utf-8");
            });
        }

        private string ObterBaseUrlRequisicao()
            => UrlPublicaHelper.ObterBaseUrlPublica(Request);

        private static Guid? ResolverFiltroAutor(Guid? executadoPorId, EscopoAcessoUsuario escopo, Guid? usuarioId)
        {
            if (executadoPorId.HasValue && executadoPorId.Value != Guid.Empty)
            {
                return executadoPorId.Value;
            }

            // Se ADMIN informar ?usuarioId= diferente do seu próprio ID, usa como filtro de autor.
            return escopo.EhAdmin &&
                   usuarioId.HasValue &&
                   usuarioId.Value != Guid.Empty &&
                   usuarioId != escopo.UsuarioId
                ? usuarioId.Value
                : null;
        }

        private async Task<ActionResult> ExecutarSeguroAsync(Func<Task<ActionResult>> acao)
        {
            try
            {
                return await acao();
            }
            catch (SiteIndevidoException ex)
            {
                return BadRequest(new { alertaSiteIndevido = true, categoriaRisco = ex.Categoria, valido = false, mensagem = ex.Message });
            }
            catch (DomainException ex)
            {
                return BadRequest(new { mensagem = ex.Message });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { mensagem = ex.Message });
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { mensagem = ex.Message });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensagem = $"Falha no Playwright MCP: {ex.Message}" });
            }
        }
    }

    //public class TestarNavegacaoRequest
    //{
    //    public string Url { get; set; } = string.Empty;
    //}
}
