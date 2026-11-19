using Microsoft.AspNetCore.Mvc;
using QoreAnalytics.Applications.Services;
using QoreAnalytics.DTOs.PlaywrightDto;
using QoreAnalytics.Exceptions;

namespace QoreAnalytics.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class PlaywrightController : ControllerBase
    {
        private readonly PlaywrightService _playwrightService;
        private readonly PlaywrightAgenteService _agenteService;
        private readonly ExecucaoAoVivoStore _store;
        private readonly IServiceScopeFactory _scopeFactory;

        public PlaywrightController(
            PlaywrightService playwrightService,
            PlaywrightAgenteService agenteService,
            ExecucaoAoVivoStore store,
            IServiceScopeFactory scopeFactory)
        {
            _playwrightService = playwrightService;
            _agenteService = agenteService;
            _store = store;
            _scopeFactory = scopeFactory;
        }

        // GET: api/Playwright/tools
        // Lista todas as ferramentas disponíveis no @playwright/mcp
        [HttpGet("tools")]
        public async Task<IActionResult> ListarTools(CancellationToken ct)
        {
            return await ExecutarSeguroAsync(async () =>
            {
                await using var client = await _playwrightService.IniciarSessaoAsync(0, ct);
                var tools = await _playwrightService.ListarToolsAsync(client, ct);

                var resposta = tools.Select(t => new
                {
                    nome = t.Name,
                    descricao = t.Description,
                    parametros = t.JsonSchema
                });

                return Ok(new { total = tools.Count, tools = resposta });
            });
        }

        // POST: api/Playwright/testar-navegacao
        // Abre a URL no navegador MCP e devolve a Árvore de Acessibilidade (snapshot)
        [HttpPost("testar-navegacao")]
        public async Task<IActionResult> TestarNavegacao([FromBody] TestarNavegacaoRequest request, CancellationToken ct)
        {
            return await ExecutarSeguroAsync(async () =>
            {
                await using var client = await _playwrightService.IniciarSessaoAsync(0, ct);

                var resultadoNavegacao = await _playwrightService.NavegarAsync(client, request.Url, ct);
                var snapshot = await _playwrightService.CapturarSnapshotAsync(client, ct);

                return Ok(new
                {
                    url = request.Url,
                    resultadoNavegacao,
                    snapshot
                });
            });
        }

        // POST: api/Playwright/executar-agente
        // Executa o loop Gemini + @playwright/mcp para um objetivo livre em texto
        [HttpPost("executar-agente")]
        public async Task<ActionResult<ResultadoAgenteMcpDto>> ExecutarAgente(
            [FromBody] ExecutarAgenteMcpRequest request,
            CancellationToken ct)
        {
            return await ExecutarSeguroAsync(async () =>
            {
                var resultado = await _agenteService.ExecutarObjetivoAsync(request, ct);
                return Ok(resultado);
            });
        }

        // POST: api/Playwright/executar-passos
        // Executa de forma síncrona todos os PassoTesteDto gerados (com prints antes/depois + vídeo WebM) e devolve o relatório final
        [HttpPost("executar-passos")]
        public async Task<ActionResult<RelatorioExecucaoMcpDto>> ExecutarPassos(
            [FromBody] ExecutarPassosMcpRequest request,
            CancellationToken ct)
        {
            return await ExecutarSeguroAsync(async () =>
            {
                var relatorio = await _agenteService.ExecutarPassosAsync(request, ct);
                return Ok(relatorio);
            });
        }

        // POST: api/Playwright/executar-passos/iniciar
        // Inicia a execução em background para acompanhamento AO VIVO via /execucoes/{id} e /execucoes/{id}/live
        [HttpPost("executar-passos/iniciar")]
        public ActionResult IniciarExecucaoPassos([FromBody] ExecutarPassosMcpRequest request)
        {
            try
            {
                var execucaoId = _agenteService.PrepararExecucaoPassos(request);

                _ = Task.Run(async () =>
                {
                    await using var scope = _scopeFactory.CreateAsyncScope();
                    var agente = scope.ServiceProvider.GetRequiredService<PlaywrightAgenteService>();
                    await agente.ExecutarPassosCoreAsync(execucaoId, request, CancellationToken.None);
                });

                return Accepted(new
                {
                    execucaoId,
                    statusUrl = $"/api/Playwright/execucoes/{execucaoId}",
                    liveUrl = $"/api/Playwright/execucoes/{execucaoId}/live",
                    videoUrl = $"/api/Playwright/execucoes/{execucaoId}/video"
                });
            }
            catch (DomainException ex)
            {
                return BadRequest(new { mensagem = ex.Message });
            }
        }

        // GET: api/Playwright/execucoes
        [HttpGet("execucoes")]
        public ActionResult<List<RelatorioExecucaoMcpDto>> ListarExecucoes()
        {
            return Ok(_store.ListarSnapshots());
        }

        // GET: api/Playwright/execucoes/{id}
        [HttpGet("execucoes/{id}")]
        public ActionResult<RelatorioExecucaoMcpDto> ObterExecucao(int id)
        {
            var relatorio = _store.ObterSnapshot(id);
            return relatorio == null
                ? NotFound(new { mensagem = $"Execução #{id} não encontrada." })
                : Ok(relatorio);
        }

        // GET: api/Playwright/execucoes/{id}/live
        // Retorna o frame atual (live.png) enquanto a execução roda ao vivo
        [HttpGet("execucoes/{id}/live")]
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
        // Faz streaming do vídeo .webm gravado após o término da execução
        [HttpGet("execucoes/{id}/video")]
        public IActionResult ObterVideo(int id)
        {
            var pasta = _playwrightService.ObterPastaEvidencias(id);
            var videoPath = Path.Combine(pasta, "video.webm");

            if (!System.IO.File.Exists(videoPath))
                return NotFound(new { mensagem = $"Vídeo da execução #{id} não disponível." });

            return PhysicalFile(videoPath, "video/webm", enableRangeProcessing: true);
        }

        private async Task<ActionResult> ExecutarSeguroAsync(Func<Task<ActionResult>> acao)
        {
            try
            {
                return await acao();
            }
            catch (DomainException ex)
            {
                return BadRequest(new { mensagem = ex.Message });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensagem = $"Falha no Playwright MCP: {ex.Message}" });
            }
        }
    }

    public class TestarNavegacaoRequest
    {
        public string Url { get; set; } = string.Empty;
    }
}
