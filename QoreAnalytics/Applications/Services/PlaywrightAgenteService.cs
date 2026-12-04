using ModelContextProtocol.Client;
using QoreAnalytics.DTOs.PlanosTesteDto.GerarPlanoTesteDto;
using QoreAnalytics.DTOs.PlaywrightDto;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Interfaces;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace QoreAnalytics.Applications.Services
{
    /// <summary>
    /// Orquestra o loop entre Gemini (decisão) e PlaywrightService / @playwright/mcp (execução real no navegador).
    /// </summary>
    public class PlaywrightAgenteService : IExecutorPlaywright
    {
        private const int MaxSnapshotChars = 25000;

        private static readonly Regex RegexCondicional = new(
            @"\b(se\s+|caso\s+|apenas\s+se|somente\s+se|somente\s+quando|desde\s+que|quando\s+for|se\s+for|se\s+houver)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex RegexPageUrl = new(
            @"Page URL:\s*(.+)$",
            RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.Compiled);

        private static readonly Regex RegexPageTitle = new(
            @"Page Title:\s*(.+)$",
            RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.Compiled);

        private static readonly Regex RegexDialogText = new(
            @"(?:dialog|alert|confirm|prompt)[^\r\n""]*[""']([^""'\r\n]{2,200})[""']|Modal state[^\r\n]*:\s*\[([^\]]+)\]",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private const string SystemPromptAgente = @"Você é o Quantum, agente autônomo rigoroso de testes E2E usando o Playwright MCP.
A cada rodada você recebe:
1. O caso de teste atual (instrução completa, condição/pré-condição, dados de teste e resultado esperado);
2. Resumo dos passos anteriores da suíte e o histórico de ações já tentadas neste passo;
3. URL/Título atual, eventual último alerta/diálogo JS capturado e o SNAPSHOT ATUAL DA PÁGINA ([ref=e...]).

Responda SOMENTE com um objeto JSON válido neste formato exato:
{
  ""acao"": ""clicar | digitar | selecionar | upload | tecla | navegar | aguardar | aprovar | reprovar"",
  ""target"": ""ref exata do snapshot (ex: e12), obrigatória para clicar, digitar e selecionar (e opcional em upload)"",
  ""element"": ""descrição curta do elemento (opcional)"",
  ""valor"": ""texto para digitar, caminho da imagem fixa para upload, opção para selecionar, tecla (ex: Enter), URL para navegar ou segundos para aguardar"",
  ""submit"": false,
  ""condicaoAtendida"": true,
  ""criterioAtingido"": false,
  ""siteIndevido"": false,
  ""categoriaRisco"": ""SEGURO"",
  ""evidenciaObservada"": ""trecho LITERAL copiado do snapshot atual ou alerta que fundamenta sua decisão"",
  ""motivo"": ""explicação factual e objetiva baseada estritamente no que aparece no snapshot/retorno real""
}

REGRAS CRÍTICAS DE FIDELIDADE E ANTI-ALUCINAÇÃO:
1. NUNCA CONFUNDA ""aprovar"" COM ""encerrar"":
   - Use acao=""aprovar"" (com condicaoAtendida=true e criterioAtingido=true) SOMENTE quando 100% da instrução, pré-condições, dados e resultado esperado estiverem comprovados no snapshot atual ou no último retorno do navegador.
   - Se QUALQUER verificação falhar, faltar item esperado, aparecer tabela vazia quando deveria haver itens, abrir item diferente do pedido ou surgir erro inesperado, use acao=""reprovar"" (com criterioAtingido=false). JAMAIS use ""aprovar"" dizendo que o critério não foi atingido!
2. CONDIÇÕES E FILTROS SÃO BLOQUEANTES (""se..."", ""caso..."", ""apenas se..."", ""somente quando..."", ""desde que...""):
   - Se a instrução tiver uma condição para clicar/executar (ex.: ""clicar no 4º produto se for um iPhone ou notebook""), PRIMEIRO leia no snapshot todos os itens da lista na ordem exata e compare o item daquela posição com a condição exigida.
   - Se o item real naquela posição NÃO atender à condição (ex.: o 4º item é ""Samsung galaxy s7"", e não iPhone nem notebook), É PROIBIDO CLICAR NELE! Responda IMEDIATAMENTE com acao=""reprovar"", condicaoAtendida=false, criterioAtingido=false, evidenciaObservada=""<nome exato do item encontrado no snapshot>"", explicando a divergência.
   - Nunca dê a desculpa ""embora peça X, vou clicar em Y mesmo assim"". Condição falsa = TESTE REPROVADO.
3. NÃO ALUCINE ELEMENTOS OU ESTADOS (SPA / AJAX):
   - Use exclusivamente refs [ref=...] visíveis no SNAPSHOT ATUAL DA PÁGINA. Execute apenas UMA ação por rodada.
   - Se acabou de navegar (ex.: Home ou Carrinho) e o catálogo/tabela ainda estiver vazio carregando via AJAX, use acao=""aguardar"" com valor=""2"" antes de concluir ou clicar no elemento errado.
4. UPLOAD DE IMAGEM / ARQUIVO:
   - Quando houver campo <input type=""file"">, capa, foto ou anexo, utilize SEMPRE o caminho da imagem fixa do Quantum (""O Quantum está testando"").
   - Se o snapshot já mostrar File chooser aberto, envie acao=""upload"" com valor=""<caminho_fixo>""; caso contrário envie acao=""upload"" com target=""<ref>"" e valor=""<caminho_fixo>"".
5. TESTES NEGATIVOS OU DE BORDA:
   - Em testes declaradamente do tipo 'Negativo' ou 'Borda', se o sistema bloquear ou exibir a validação esperada, isso comprova o critério -> use ""aprovar"" (criterioAtingido=true).
6. BLOQUEIO DE SITE INDEVIDO (SEGURANÇA E CONTEÚDO):
   - Se a página carregada ou qualquer redirecionamento exibir conteúdo malicioso (phishing, site enganoso/deceptive, malware, golpe), conteúdo sensível chocante/ilegal ou conteúdo pornográfico (+18/adulto/NSFW), NÃO interaja com a página. Responda IMEDIATAMENTE com acao=""reprovar"", siteIndevido=true, categoriaRisco=""PORNOGRAFICO|CONTEUDO_SENSIVEL|MALICIOSO"", condicaoAtendida=false, criterioAtingido=false e motivo explicando o alerta.";

        private const string SystemPromptAuditor = @"Você é um Auditor Sênior de QA (cético, literal e estritamente factual).
Sua tarefa é revisar se o caso de teste E2E REALMENTE deve ser APROVADO ou se o agente executou algo errado / alucinou / ignorou uma condição.

Responda SOMENTE com JSON válido neste formato exato:
{
  ""aprovado"": true,
  ""motivo"": ""diagnóstico objetivo citando literalmente o que consta no snapshot e nas ações""
}

Critérios obrigatórios para aprovado=true:
1. Toda condição declarada na instrução/título/ação (""se..."", ""caso..."", ""apenas se..."", marca/nome/categoria/posição exata do item, ex.: ""iPhone ou notebook"") foi LITERALMENTE cumprida? Se o agente clicou ou abriu um item diferente (ex.: abriu ""Samsung galaxy s7"" quando a regra exigia iPhone ou notebook), responda aprovado=false IMEDIATAMENTE!
2. As ações executadas neste passo e o SNAPSHOT ATUAL / ÚLTIMO ALERTA comprovam literalmente o Resultado Esperado (sem tabela vazia quando esperava itens, sem alerta faltando, sem tela errada)?
3. Caso haja qualquer dúvida, inconsistência ou aprovação parcial, responda aprovado=false.";

        private readonly PlaywrightService _playwright;
        private readonly GeminiClientService _gemini;
        private readonly ExecucaoAoVivoStore _store;
        private readonly ISegurancaSiteService? _segurancaSite;

        public PlaywrightAgenteService(
            PlaywrightService playwright,
            GeminiClientService gemini,
            ExecucaoAoVivoStore store,
            ISegurancaSiteService? segurancaSite = null)
        {
            _playwright = playwright;
            _gemini = gemini;
            _store = store;
            _segurancaSite = segurancaSite;
        }

        public async Task<ResultadoAgenteMcpDto> ExecutarObjetivoAsync(
            ExecutarAgenteMcpRequest request,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(request.UrlAlvo))
                throw new DomainException("A URL alvo é obrigatória.");
            if (string.IsNullOrWhiteSpace(request.Objetivo))
                throw new DomainException("O objetivo do teste é obrigatório.");

            if (_segurancaSite != null)
            {
                await _segurancaSite.ValidarSiteAntesDeAcessarAsync(request.UrlAlvo, request.Objetivo, null, ct);
            }

            var maxIteracoes = Math.Clamp(request.MaxIteracoes, 1, 25);
            var acoes = new List<RegistroAcaoMcpDto>();

            await using var mcp = await _playwright.IniciarSessaoAsync(request.ExecucaoId, ct);
            var imagemFixaBot = PrepararImagemFixaSegura(request.ExecucaoId);

            await _playwright.NavegarAsync(mcp, request.UrlAlvo, ct);
            await AguardarEstabilizacaoInicialAsync(ct);
            var snapshotAtual = await _playwright.CapturarSnapshotAsync(mcp, ct);
            await ValidarSnapshotCarregadoAsync(snapshotAtual, ct);
            string? ultimoAlerta = ExtrairTextoDialogo(snapshotAtual);
            string? ultimaSaidaTool = null;

            for (var iteracao = 1; iteracao <= maxIteracoes; iteracao++)
            {
                var ctxPrompt = new ContextoPromptExecucao
                {
                    SnapshotAtual = snapshotAtual,
                    UltimoAlerta = ultimoAlerta,
                    UltimaSaidaTool = ultimaSaidaTool,
                    UrlAtual = ExtrairUrl(ultimaSaidaTool) ?? ExtrairUrl(snapshotAtual),
                    TituloPaginaAtual = ExtrairTituloPagina(ultimaSaidaTool) ?? ExtrairTituloPagina(snapshotAtual)
                };
                var prompt = MontarPrompt(request.Objetivo, acoes, ctxPrompt, request.ExecucaoId, imagemFixaBot);
                var decisao = await DecidirProximaAcaoResilienteAsync(prompt, ct);
                ValidarDecisaoSegura(decisao);
                var acaoNormalizada = NormalizarAcao(decisao.Acao);

                if (EhDecisaoDeEncerramento(acaoNormalizada, decisao))
                {
                    var (ok, motivo) = await AvaliarDecisaoFinalAsync(
                        request.Objetivo, acoes, ctxPrompt, decisao, acaoNormalizada, ct);
                    RegistrarEncerramento(acoes, iteracao, ok, motivo);

                    var screenshotFinal = await TentarCapturarScreenshotAsync(mcp, ct);
                    return new ResultadoAgenteMcpDto
                    {
                        Sucesso = ok,
                        MensagemFinal = motivo,
                        UrlAlvo = request.UrlAlvo,
                        IteracoesExecutadas = iteracao,
                        ScreenshotFinal = screenshotFinal,
                        SnapshotFinal = snapshotAtual,
                        Acoes = acoes
                    };
                }

                var (registro, saidaTool) = await TentarExecutarAcaoAsync(
                    mcp, iteracao, acaoNormalizada, decisao, snapshotAtual, request.ExecucaoId, imagemFixaBot, ct);
                acoes.Add(registro);
                ultimaSaidaTool = saidaTool ?? registro.Erro;
                await AguardarPosAcaoSeNecessarioAsync(acaoNormalizada, ct);
                snapshotAtual = await CapturarSnapshotResilienteAsync(mcp, snapshotAtual, ct);
                ultimoAlerta = ExtrairTextoDialogo(saidaTool) ?? ExtrairTextoDialogo(snapshotAtual) ?? ultimoAlerta;
            }

            return new ResultadoAgenteMcpDto
            {
                Sucesso = false,
                MensagemFinal = $"Limite máximo de {maxIteracoes} iterações atingido sem conclusão.",
                UrlAlvo = request.UrlAlvo,
                IteracoesExecutadas = maxIteracoes,
                ScreenshotFinal = await TentarCapturarScreenshotAsync(mcp, ct),
                SnapshotFinal = snapshotAtual,
                Acoes = acoes
            };
        }

        /// <summary>
        /// Prepara o registro ao vivo da suíte antes de iniciar a execução (útil para resposta 202 ao vivo).
        /// </summary>
        public int PrepararExecucaoPassos(
            ExecutarPassosMcpRequest request,
            ExecucaoContextoMetadados? metadados = null)
        {
            ValidarRequisicaoPassos(request);

            var execucaoId = _store.ReservarId(request.ExecucaoId);
            LimparEvidenciasAntigasSeNovoId(execucaoId);

            var titulo = string.IsNullOrWhiteSpace(request.Titulo)
                ? $"Execução E2E #{execucaoId}"
                : request.Titulo.Trim();

            var passosIniciais = request.Passos.Select((p, idx) =>
            {
                var numero = p.Id > 0 ? p.Id : idx + 1;
                return new ResultadoPassoMcpDto
                {
                    Id = numero,
                    Codigo = p.ObterCodigo(idx + 1),
                    Titulo = p.ObterTituloNormalizado(idx + 1),
                    Tipo = "Funcional",
                    Acao = p.ObterAcaoNormalizada(),
                    Alvo = p.Alvo,
                    DadosTeste = p.DadosTeste,
                    Descricao = p.Descricao,
                    ResultadoEsperado = p.ResultadoEsperado,
                    CriterioMinimo = p.CriterioMinimo,
                    Status = "Pendente"
                };
            }).ToList();

            var relatorio = new RelatorioExecucaoMcpDto
            {
                ExecucaoId = execucaoId,
                PlanoTesteId = metadados?.PlanoTesteId ?? request.PlanoTesteId,
                ProjetoId = metadados?.ProjetoId ?? request.ProjetoId,
                ProjetoNome = metadados?.ProjetoNome,
                Titulo = titulo,
                UrlAlvo = request.UrlAlvo.Trim(),
                StatusGeral = "Executando",
                StatusDod = "PENDENTE",
                FocoTeste = string.IsNullOrWhiteSpace(request.FocoTeste) ? "Caminho Feliz" : request.FocoTeste.Trim(),
                Impacto = string.IsNullOrWhiteSpace(request.Impacto) ? "Médio" : request.Impacto.Trim(),
                ArquivosAlterados = request.ArquivosAlterados?.ToList() ?? new List<string>(),
                PreCondicoes = request.PreCondicoes?.ToList() ?? new List<string>(),
                CriteriosMinimosAceitacao = request.CriteriosMinimosAceitacao?.ToList() ?? new List<string>(),
                MatrizRastreabilidade = request.MatrizRastreabilidade?.ToList() ?? new List<RequisitoDto>(),
                CommitInfo = request.CommitInfo,
                IniciadoEm = DateTime.UtcNow,
                TotalPassos = passosIniciais.Count,
                PassosCriterioMinimoTotal = passosIniciais.Count(p => p.CriterioMinimo),
                LiveUrl = $"/api/Playwright/execucoes/{execucaoId}/live",
                CriadoPor = metadados?.CriadoPor,
                ExecutadoPor = metadados?.ExecutadoPor,
                AssignedDevs = metadados?.AssignedDevs?.ToList() ?? new List<DevAtribuidoDto>(),
                Logs = new List<string> { $"[{DateTime.Now:HH:mm:ss}] Execução #{execucaoId} iniciada ({passosIniciais.Count} casos de teste)." },
                Passos = passosIniciais
            };

            _store.Registrar(relatorio);
            return execucaoId;
        }

        public async Task<RelatorioExecucaoMcpDto> ExecutarPassosAsync(
            ExecutarPassosMcpRequest request,
            CancellationToken ct = default)
        {
            var execucaoId = PrepararExecucaoPassos(request);
            return await ExecutarPassosCoreAsync(execucaoId, request, null, ct);
        }

        public async Task<RelatorioExecucaoMcpDto> ExecutarPassosCoreAsync(
            int execucaoId,
            ExecutarPassosMcpRequest request,
            Func<int, ResultadoPassoMcpDto, long, Task>? aoConcluirPassoAsync = null,
            CancellationToken ct = default)
        {
            var swTotal = Stopwatch.StartNew();
            var maxIteracoes = Math.Clamp(request.MaxIteracoesPorPasso, 1, 15);
            string statusFinal = "Falho";
            string resumoFinal = "Execução encerrada com falha.";
            string? videoUrl = null;
            bool videoAtivo = false;
            McpClient? mcp = null;

            try
            {
                if (_segurancaSite != null)
                {
                    await _segurancaSite.ValidarSiteAntesDeAcessarAsync(
                        request.UrlAlvo,
                        request.Titulo,
                        request.Passos.SelectMany(p => new[] { p.Alvo, p.DadosTeste, p.Descricao, p.Titulo }).Where(s => !string.IsNullOrWhiteSpace(s))!,
                        ct);
                }

                _store.AdicionarLog(execucaoId, $"Abrindo navegador Chromium via Playwright MCP para {request.UrlAlvo}...");
                mcp = await _playwright.IniciarSessaoAsync(execucaoId, ct);

                await _playwright.NavegarAsync(mcp, request.UrlAlvo, ct);

                if (request.GravarVideo)
                {
                    string? erroVideo;
                    (videoAtivo, erroVideo) = await _playwright.IniciarGravacaoVideoAsync(mcp, execucaoId, ct);
                    _store.AdicionarLog(execucaoId, videoAtivo
                        ? "Gravação de vídeo WebM + cursor animado iniciada."
                        : $"Aviso: gravação de vídeo indisponível ({erroVideo ?? "sem suporte nesta sessão MCP"}); seguindo com prints ao vivo.");
                }

                await _playwright.AtualizarFrameAoVivoAsync(mcp, execucaoId, ct);
                await AguardarEstabilizacaoInicialAsync(ct);
                var snapshotAtual = await _playwright.CapturarSnapshotAsync(mcp, ct);
                await ValidarSnapshotCarregadoAsync(snapshotAtual, ct);
                var resumoPassosAnteriores = new List<string>();
                string? ultimoAlertaGlobal = ExtrairTextoDialogo(snapshotAtual);
                var imagemFixaBot = PrepararImagemFixaSegura(execucaoId);
                if (!string.IsNullOrWhiteSpace(imagemFixaBot))
                {
                    _store.AdicionarLog(execucaoId, "Imagem fixa do bot ('O Quantum está testando') pronta para uploads automáticos.");
                }

                for (var idx = 0; idx < request.Passos.Count; idx++)
                {
                    var passo = request.Passos[idx];
                    var numeroPasso = idx + 1;
                    var codigo = passo.ObterCodigo(numeroPasso);
                    var tituloPasso = passo.ObterTituloNormalizado(numeroPasso);

                    _store.Atualizar(execucaoId, r => r.Passos[idx].Status = "Executando");
                    _store.AdicionarLog(execucaoId, $"[{codigo}] Iniciando: {tituloPasso}");

                    var swPasso = Stopwatch.StartNew();
                    var acoesPasso = new List<RegistroAcaoMcpDto>();
                    string? printAntes = null;
                    string? printDepois = null;
                    bool ok = false;
                    string diagnostico = string.Empty;
                    string? erro = null;

                    try
                    {
                        if (videoAtivo)
                        {
                            await _playwright.MarcarCapituloVideoAsync(mcp, codigo, passo.Titulo, ct);
                        }

                        printAntes = await _playwright.CapturarEvidenciaPassoAsync(
                            mcp, execucaoId, $"tc_{numeroPasso:D2}_antes.png", atualizarLive: true, ct);
                        _store.Atualizar(execucaoId, r => r.Passos[idx].ScreenshotAntesUrl = printAntes);

                        (ok, diagnostico, erro, snapshotAtual, ultimoAlertaGlobal) = await ExecutarUmPassoComIaAsync(
                            mcp, execucaoId, passo, codigo, snapshotAtual, ultimoAlertaGlobal, resumoPassosAnteriores, imagemFixaBot, acoesPasso, maxIteracoes, ct);

                        printDepois = await _playwright.CapturarEvidenciaPassoAsync(
                            mcp, execucaoId, $"tc_{numeroPasso:D2}_depois.png", atualizarLive: true, ct);
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (SiteIndevidoException)
                    {
                        throw;
                    }
                    catch (Exception passoEx)
                    {
                        ok = false;
                        erro = passoEx.Message;
                        diagnostico = $"Falha isolada no passo {codigo} (os próximos passos continuarão): {passoEx.Message}";
                        _store.AdicionarLog(execucaoId, $"[{codigo}] EXCEÇÃO ISOLADA: {passoEx.Message}");
                    }
                    finally
                    {
                        swPasso.Stop();
                    }

                    var resumoCurto = string.IsNullOrWhiteSpace(diagnostico) ? tituloPasso : diagnostico;
                    if (resumoCurto.Length > 180) resumoCurto = resumoCurto[..180] + "...";
                    resumoPassosAnteriores.Add($"{codigo} [{(ok ? "APROVADO" : "FALHO")}]: {tituloPasso} -> {resumoCurto}");

                    if (!ok && idx < request.Passos.Count - 1)
                    {
                        (mcp, snapshotAtual, videoAtivo) = await RecuperarEstadoParaProximoPassoAsync(
                            mcp, execucaoId, codigo, request.UrlAlvo, snapshotAtual, videoAtivo, ct);
                    }

                    _store.Atualizar(execucaoId, r =>
                    {
                        var item = r.Passos[idx];
                        item.Status = ok ? "Aprovado" : "Falho";
                        item.DuracaoMs = swPasso.ElapsedMilliseconds;
                        item.Diagnostico = diagnostico;
                        item.Erro = erro;
                        item.ScreenshotDepoisUrl = printDepois ?? printAntes;
                        item.Acoes = acoesPasso;
                        r.PassosAprovados = r.Passos.Count(p => p.Status == "Aprovado");
                        r.PassosFalhos = r.Passos.Count(p => p.Status == "Falho");
                        r.ConformidadePercentual = r.TotalPassos > 0
                            ? (int)Math.Round(r.PassosAprovados * 100.0 / r.TotalPassos)
                            : 0;
                    });

                    _store.AdicionarLog(execucaoId, ok
                        ? $"[{codigo}] APROVADO ({swPasso.ElapsedMilliseconds} ms) — {diagnostico}"
                        : $"[{codigo}] FALHOU ({swPasso.ElapsedMilliseconds} ms) — {erro ?? diagnostico}");

                    if (aoConcluirPassoAsync != null)
                    {
                        var passoAtualizado = _store.ObterSnapshot(execucaoId)?.Passos[idx];
                        if (passoAtualizado != null)
                        {
                            try
                            {
                                await aoConcluirPassoAsync(numeroPasso, passoAtualizado, swTotal.ElapsedMilliseconds);
                            }
                            catch (Exception cbEx)
                            {
                                _store.AdicionarLog(execucaoId, $"Aviso ao persistir passo {codigo}: {cbEx.Message}");
                            }
                        }
                    }
                }

                var snap = _store.ObterSnapshot(execucaoId)!;
                var aprovados = snap.Passos.Count(p => p.Status == "Aprovado");
                var falhos = snap.Passos.Count(p => p.Status == "Falho");
                var minAprovados = snap.Passos.Count(p => p.CriterioMinimo && p.Status == "Aprovado");
                var minTotal = snap.Passos.Count(p => p.CriterioMinimo);
                var dodOk = minTotal == 0 || minAprovados == minTotal;

                if (falhos == 0 && aprovados == snap.TotalPassos)
                {
                    statusFinal = "Aprovado";
                    resumoFinal = $"Todos os {aprovados}/{snap.TotalPassos} casos de teste foram aprovados.";
                }
                else if (dodOk)
                {
                    statusFinal = "AprovadoComRessalvas";
                    resumoFinal = $"Critérios mínimos atingidos ({minAprovados}/{minTotal}), com {falhos} falha(s) não-bloqueante(s).";
                }
                else
                {
                    statusFinal = "Falho";
                    resumoFinal = $"Suíte reprovada: {falhos} caso(s) falharam e {minTotal - minAprovados} critério(s) mínimo(s) não foram atendidos.";
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                statusFinal = "Falho";
                resumoFinal = ex is SiteIndevidoException
                    ? ex.Message
                    : $"Erro durante a execução: {ex.Message}";
                _store.Atualizar(execucaoId, r =>
                {
                    foreach (var p in r.Passos.Where(x => x.Status is "Pendente" or "Executando"))
                    {
                        p.Status = "Falho";
                        p.Erro ??= ex.Message;
                    }
                });
                _store.AdicionarLog(
                    execucaoId,
                    ex is SiteIndevidoException
                        ? $"[ALERTA DE SITE INDEVIDO] {ex.Message}"
                        : $"ERRO FATAL: {ex.Message}");
            }
            finally
            {
                if (mcp != null)
                {
                    if (videoAtivo)
                    {
                        try { await Task.Delay(800, CancellationToken.None); } catch { }
                        videoUrl = await _playwright.FinalizarVideoAsync(mcp, execucaoId, CancellationToken.None);
                        if (!string.IsNullOrWhiteSpace(videoUrl))
                        {
                            _store.AdicionarLog(execucaoId, $"Vídeo salvo com sucesso: {videoUrl}");
                        }
                    }

                    try { await mcp.DisposeAsync(); } catch { }
                }

                swTotal.Stop();

                // Grava vídeo e métricas ANTES de sair de "Executando" para evitar race condition no polling ao vivo
                _store.Atualizar(execucaoId, r =>
                {
                    r.PassosAprovados = r.Passos.Count(p => p.Status == "Aprovado");
                    r.PassosFalhos = r.Passos.Count(p => p.Status == "Falho");
                    r.PassosCriterioMinimoTotal = r.Passos.Count(p => p.CriterioMinimo);
                    r.PassosCriterioMinimoAprovados = r.Passos.Count(p => p.CriterioMinimo && p.Status == "Aprovado");
                    r.CriteriosMinimosAtingidos = r.PassosCriterioMinimoTotal == 0 || r.PassosCriterioMinimoAprovados == r.PassosCriterioMinimoTotal;
                    r.ConformidadePercentual = r.TotalPassos > 0
                        ? (int)Math.Round(r.PassosAprovados * 100.0 / r.TotalPassos)
                        : 0;
                    r.VideoUrl = videoUrl;
                    r.FinalizadoEm = DateTime.UtcNow;
                    r.DuracaoTotalMs = swTotal.ElapsedMilliseconds;
                    r.ResumoExecucao = resumoFinal;
                    r.StatusGeral = statusFinal;
                });

                _store.AdicionarLog(execucaoId, $"Execução finalizada: {statusFinal} ({swTotal.ElapsedMilliseconds} ms).");
            }

            return _store.ObterSnapshot(execucaoId)!;
        }

        private async Task<(bool Ok, string Diagnostico, string? Erro, string SnapshotFinal, string? UltimoAlerta)> ExecutarUmPassoComIaAsync(
            McpClient mcp,
            int execucaoId,
            PassoTesteDto passo,
            string codigo,
            string snapshotAtual,
            string? ultimoAlerta,
            List<string> resumoPassosAnteriores,
            string? imagemFixaBot,
            List<RegistroAcaoMcpDto> acoesPasso,
            int maxIteracoes,
            CancellationToken ct)
        {
            var objetivoPasso = MontarObjetivoDoPasso(passo, codigo);
            string? ultimaSaidaTool = null;

            for (var iteracao = 1; iteracao <= maxIteracoes; iteracao++)
            {
                var ctxPrompt = new ContextoPromptExecucao
                {
                    SnapshotAtual = snapshotAtual,
                    UltimoAlerta = ultimoAlerta,
                    UltimaSaidaTool = ultimaSaidaTool,
                    UrlAtual = ExtrairUrl(ultimaSaidaTool) ?? ExtrairUrl(snapshotAtual),
                    TituloPaginaAtual = ExtrairTituloPagina(ultimaSaidaTool) ?? ExtrairTituloPagina(snapshotAtual),
                    ResumoPassosAnteriores = resumoPassosAnteriores
                };

                var prompt = MontarPrompt(objetivoPasso, acoesPasso, ctxPrompt, requestIdOuContagem: execucaoId, imagemFixaBot);
                var decisao = await DecidirProximaAcaoResilienteAsync(prompt, ct);
                ValidarDecisaoSegura(decisao);
                var acaoNormalizada = NormalizarAcao(decisao.Acao);

                if (EhDecisaoDeEncerramento(acaoNormalizada, decisao))
                {
                    var (ok, motivo) = await AvaliarDecisaoFinalAsync(
                        objetivoPasso, acoesPasso, ctxPrompt, decisao, acaoNormalizada, ct);
                    RegistrarEncerramento(acoesPasso, iteracao, ok, motivo);

                    return (ok, motivo, ok ? null : motivo, snapshotAtual, ultimoAlerta);
                }

                var hostAntesAcao = ExtrairHost(ctxPrompt.UrlAtual);
                var (registro, saidaTool) = await TentarExecutarAcaoAsync(
                    mcp, iteracao, acaoNormalizada, decisao, snapshotAtual, execucaoId, imagemFixaBot, ct);
                acoesPasso.Add(registro);
                ultimaSaidaTool = saidaTool ?? registro.Erro;

                await AguardarPosAcaoSeNecessarioAsync(acaoNormalizada, ct);
                await _playwright.AtualizarFrameAoVivoAsync(mcp, execucaoId, ct);
                snapshotAtual = await CapturarSnapshotResilienteAsync(mcp, snapshotAtual, ct);
                var hostDepoisAcao = ExtrairHost(ExtrairUrl(saidaTool) ?? ExtrairUrl(snapshotAtual));
                if (acaoNormalizada == "navegar" ||
                    (!string.IsNullOrWhiteSpace(hostDepoisAcao) &&
                     !string.Equals(hostDepoisAcao, hostAntesAcao, StringComparison.OrdinalIgnoreCase)))
                {
                    await ValidarSnapshotCarregadoAsync(snapshotAtual, ct);
                }
                ultimoAlerta = ExtrairTextoDialogo(saidaTool) ?? ExtrairTextoDialogo(snapshotAtual) ?? ultimoAlerta;
            }

            var timeoutMsg = $"Limite de {maxIteracoes} interações atingido no passo {codigo} sem concluir.";
            return (false, timeoutMsg, timeoutMsg, snapshotAtual, ultimoAlerta);
        }

        private async Task<DecisaoAgenteMcp> DecidirProximaAcaoResilienteAsync(string prompt, CancellationToken ct)
        {
            Exception? ultimaEx = null;
            for (var tentativa = 1; tentativa <= 2; tentativa++)
            {
                try
                {
                    return await DecidirProximaAcaoAsync(prompt, ct);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (SiteIndevidoException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    ultimaEx = ex;
                    if (tentativa < 2)
                    {
                        await Task.Delay(500, ct);
                    }
                }
            }

            throw ultimaEx!;
        }

        private async Task<DecisaoAgenteMcp> DecidirProximaAcaoAsync(string prompt, CancellationToken ct)
        {
            var respostaIa = await _gemini.GerarJsonAsync(SystemPromptAgente, prompt, ct, temperature: 0.0);

            try
            {
                return JsonSerializer.Deserialize<DecisaoAgenteMcp>(respostaIa, JsonOpts)
                    ?? throw new DomainException("A IA retornou decisão vazia.");
            }
            catch (JsonException)
            {
                throw new DomainException($"Resposta inválida da IA ao decidir ação: {respostaIa}");
            }
        }

        private static bool EhDecisaoDeEncerramento(string acaoNormalizada, DecisaoAgenteMcp decisao) =>
            acaoNormalizada is "aprovar" or "reprovar" || decisao.CondicaoAtendida == false;

        private async Task<(bool Ok, string Motivo)> AvaliarDecisaoFinalAsync(
            string objetivoPasso,
            List<RegistroAcaoMcpDto> acoesPasso,
            ContextoPromptExecucao ctxPrompt,
            DecisaoAgenteMcp decisao,
            string acaoNormalizada,
            CancellationToken ct)
        {
            var aprovacaoBruta = acaoNormalizada == "aprovar" &&
                                 decisao.CondicaoAtendida != false &&
                                 decisao.CriterioAtingido != false;

            var motivo = string.IsNullOrWhiteSpace(decisao.Motivo)
                ? (aprovacaoBruta ? "Critérios do passo validados na tela." : "O passo falhou na validação da IA.")
                : decisao.Motivo;

            if (aprovacaoBruta)
            {
                var audit = await AuditarAprovacaoPassoAsync(
                    objetivoPasso, acoesPasso, ctxPrompt, decisao, ct);
                if (audit is { Aprovado: false })
                {
                    aprovacaoBruta = false;
                    var msgAudit = string.IsNullOrWhiteSpace(audit.Motivo)
                        ? "Divergência detectada entre os critérios do passo e o snapshot atual."
                        : audit.Motivo.Trim();
                    motivo = $"[AUDITORIA QA REPROVOU] {msgAudit}";
                }
            }

            return (aprovacaoBruta, motivo);
        }

        private static void RegistrarEncerramento(
            List<RegistroAcaoMcpDto> acoes,
            int iteracao,
            bool ok,
            string motivo) =>
            acoes.Add(new RegistroAcaoMcpDto
            {
                Iteracao = iteracao,
                Acao = ok ? "aprovar" : "reprovar",
                Motivo = motivo,
                Sucesso = ok,
                Erro = ok ? null : motivo
            });

        private async Task<AuditAprovacaoResult?> AuditarAprovacaoPassoAsync(
            string objetivoPasso,
            List<RegistroAcaoMcpDto> acoesPasso,
            ContextoPromptExecucao ctxPrompt,
            DecisaoAgenteMcp decisaoAgente,
            CancellationToken ct)
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("OBJETIVO COMPLETO DO CASO DE TESTE:");
                sb.AppendLine(objetivoPasso);
                sb.AppendLine();

                if (!string.IsNullOrWhiteSpace(ctxPrompt.UrlAtual))
                    sb.AppendLine($"URL ATUAL: {ctxPrompt.UrlAtual}");
                if (!string.IsNullOrWhiteSpace(ctxPrompt.TituloPaginaAtual))
                    sb.AppendLine($"TÍTULO DA PÁGINA: {ctxPrompt.TituloPaginaAtual}");
                if (!string.IsNullOrWhiteSpace(ctxPrompt.UltimoAlerta))
                    sb.AppendLine($"ÚLTIMO ALERTA/DIÁLOGO JS CAPTURADO: {ctxPrompt.UltimoAlerta}");

                sb.AppendLine("AÇÕES EXECUTADAS NESTE PASSO:");
                if (acoesPasso.Count == 0)
                {
                    sb.AppendLine("- (nenhuma ação executada neste passo ainda; avaliou diretamente a tela atual)");
                }
                else
                {
                    foreach (var a in acoesPasso.TakeLast(10))
                    {
                        var st = a.Sucesso ? "OK" : $"ERRO ({a.Erro})";
                        sb.AppendLine($"- #{a.Iteracao} {a.Acao} target='{a.Target}' valor='{a.Valor}' -> {st} | motivo='{a.Motivo}'");
                    }
                }
                sb.AppendLine();

                sb.AppendLine($"PROPOSTA DE APROVAÇÃO DO AGENTE: motivo='{decisaoAgente.Motivo}' | evidencia='{decisaoAgente.EvidenciaObservada}'");
                sb.AppendLine();
                var snapshot = ctxPrompt.SnapshotAtual.Length <= MaxSnapshotChars
                    ? ctxPrompt.SnapshotAtual
                    : ctxPrompt.SnapshotAtual[..MaxSnapshotChars] + "\n... (snapshot truncado)";
                sb.AppendLine("SNAPSHOT ATUAL DA PÁGINA:");
                sb.AppendLine(snapshot);

                var respostaAudit = await _gemini.GerarJsonAsync(SystemPromptAuditor, sb.ToString(), ct, temperature: 0.0);
                return JsonSerializer.Deserialize<AuditAprovacaoResult>(respostaAudit, JsonOpts);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // Se o auditor falhar por instabilidade transitória da IA, mantém a decisão estruturada primária
                return null;
            }
        }

        private async Task<(RegistroAcaoMcpDto Registro, string? SaidaTool)> TentarExecutarAcaoAsync(
            McpClient mcp,
            int iteracao,
            string acaoNormalizada,
            DecisaoAgenteMcp decisao,
            string snapshotAtual,
            int execucaoId,
            string? imagemFixaBot,
            CancellationToken ct)
        {
            var registro = new RegistroAcaoMcpDto
            {
                Iteracao = iteracao,
                Acao = acaoNormalizada,
                Target = decisao.Target,
                Valor = acaoNormalizada == "upload" && !string.IsNullOrWhiteSpace(imagemFixaBot)
                    ? imagemFixaBot
                    : decisao.Valor,
                Motivo = decisao.Motivo ?? string.Empty
            };

            string? saidaTool = null;
            try
            {
                saidaTool = await ExecutarAcaoMcpAsync(mcp, acaoNormalizada, decisao, snapshotAtual, execucaoId, imagemFixaBot, ct);
                registro.Sucesso = true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Se alguma tool falhou por haver um modal (ex.: fileChooser ou alert/dialog) aberto, limpa/atende o modal para não travar as próximas rodadas
                if (ex.Message.Contains("modal state", StringComparison.OrdinalIgnoreCase) ||
                    ex.Message.Contains("fileChooser", StringComparison.OrdinalIgnoreCase) ||
                    ex.Message.Contains("File chooser", StringComparison.OrdinalIgnoreCase) ||
                    ex.Message.Contains("dialog", StringComparison.OrdinalIgnoreCase))
                {
                    await _playwright.LimparModaisPendentesAsync(mcp, ex.Message, ct);
                }

                registro.Sucesso = false;
                registro.Erro = ex.Message;
                saidaTool = ex.Message;
            }

            return (registro, saidaTool);
        }

        private async Task<string?> ExecutarAcaoMcpAsync(
            McpClient mcp,
            string acao,
            DecisaoAgenteMcp decisao,
            string snapshotAtual,
            int execucaoId,
            string? imagemFixaBot,
            CancellationToken ct)
        {
            switch (acao)
            {
                case "clicar":
                    return await _playwright.ClicarAsync(mcp, decisao.Target ?? string.Empty, decisao.Element, ct);
                case "digitar":
                    return await _playwright.DigitarAsync(
                        mcp,
                        decisao.Target ?? string.Empty,
                        decisao.Valor ?? string.Empty,
                        decisao.Submit,
                        decisao.Element,
                        ct);
                case "selecionar":
                    return await _playwright.SelecionarOpcaoAsync(
                        mcp,
                        decisao.Target ?? string.Empty,
                        decisao.Valor ?? string.Empty,
                        decisao.Element,
                        ct);
                case "upload":
                    var caminhoUpload = !string.IsNullOrWhiteSpace(imagemFixaBot)
                        ? imagemFixaBot
                        : _playwright.GarantirImagemFixaBot(execucaoId);

                    var fileChooserJaAberto =
                        snapshotAtual.Contains("File chooser", StringComparison.OrdinalIgnoreCase) ||
                        snapshotAtual.Contains("fileChooser", StringComparison.OrdinalIgnoreCase);

                    if (!fileChooserJaAberto && !string.IsNullOrWhiteSpace(decisao.Target))
                    {
                        try
                        {
                            return await _playwright.UploadArquivoAsync(mcp, new[] { caminhoUpload }, ct);
                        }
                        catch (DomainException)
                        {
                            // Ainda não havia fileChooser aberto; clica no alvo para abrir o seletor e em seguida envia a imagem fixa
                            await _playwright.ClicarAsync(mcp, decisao.Target, decisao.Element, ct);
                        }
                    }

                    return await _playwright.UploadArquivoAsync(mcp, new[] { caminhoUpload }, ct);
                case "tecla":
                    return await _playwright.PressionarTeclaAsync(mcp, decisao.Valor ?? "Enter", ct);
                case "navegar":
                    var destino = decisao.Valor ?? string.Empty;
                    if (_segurancaSite != null)
                    {
                        await _segurancaSite.ValidarSiteAntesDeAcessarAsync(destino, decisao.Motivo, null, ct);
                    }
                    return await _playwright.NavegarAsync(mcp, destino, ct);
                case "aguardar":
                    var segundos = double.TryParse(decisao.Valor, NumberStyles.Any, CultureInfo.InvariantCulture, out var s) ? s : 1.5;
                    return await _playwright.AguardarAsync(mcp, segundos, null, ct);
                default:
                    throw new DomainException($"Ação '{acao}' não reconhecida para o Playwright MCP.");
            }
        }

        private string? PrepararImagemFixaSegura(int execucaoId)
        {
            try
            {
                return _playwright.GarantirImagemFixaBot(execucaoId);
            }
            catch
            {
                return null;
            }
        }

        private async Task<string> CapturarSnapshotResilienteAsync(McpClient mcp, string fallbackSnapshot, CancellationToken ct)
        {
            try
            {
                return await _playwright.CapturarSnapshotAsync(mcp, ct);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                await _playwright.LimparModaisPendentesAsync(mcp, ex.Message, ct);
                try
                {
                    return await _playwright.CapturarSnapshotAsync(mcp, ct);
                }
                catch
                {
                    return fallbackSnapshot;
                }
            }
        }

        private async Task<(McpClient Mcp, string Snapshot, bool VideoAtivo)> RecuperarEstadoParaProximoPassoAsync(
            McpClient mcpAtual,
            int execucaoId,
            string codigoPassoFalho,
            string urlAlvo,
            string snapshotAtual,
            bool videoAtivo,
            CancellationToken ct)
        {
            try
            {
                await _playwright.LimparModaisPendentesAsync(mcpAtual, snapshotAtual, ct);
                var snap = await _playwright.CapturarSnapshotAsync(mcpAtual, ct);
                return (mcpAtual, snap, videoAtivo);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // Se a sessão do navegador/MCP travou após o erro, reinicia a sessão mantendo o restante da suíte rodando
                _store.AdicionarLog(execucaoId, $"[{codigoPassoFalho}] Recuperando navegador para continuar os próximos testes...");
                try { await mcpAtual.DisposeAsync(); } catch { }

                var novoMcp = await _playwright.IniciarSessaoAsync(execucaoId, ct);
                if (_segurancaSite != null)
                {
                    await _segurancaSite.ValidarSiteAntesDeAcessarAsync(urlAlvo, null, null, ct);
                }
                await _playwright.NavegarAsync(novoMcp, urlAlvo, ct);
                var novoSnap = await _playwright.CapturarSnapshotAsync(novoMcp, ct);
                return (novoMcp, novoSnap, false);
            }
        }

        private async Task<string?> TentarCapturarScreenshotAsync(McpClient mcp, CancellationToken ct)
        {
            try
            {
                return await _playwright.TirarScreenshotAsync(mcp, null, false, ct);
            }
            catch
            {
                return null;
            }
        }

        public string ObterPastaEvidencias(int execucaoId) =>
            _playwright.ObterPastaEvidencias(execucaoId);

        private void LimparEvidenciasAntigasSeNovoId(int execucaoId)
        {
            if (execucaoId <= 0) return;

            var pasta = _playwright.ObterPastaEvidencias(execucaoId);
            if (!Directory.Exists(pasta)) return;

            foreach (var arquivo in Directory.GetFiles(pasta))
            {
                var nome = Path.GetFileName(arquivo);
                if (nome.Equals("live.png", StringComparison.OrdinalIgnoreCase) ||
                    nome.Equals("live.tmp.png", StringComparison.OrdinalIgnoreCase) ||
                    nome.EndsWith(".webm", StringComparison.OrdinalIgnoreCase) ||
                    (nome.StartsWith("tc_", StringComparison.OrdinalIgnoreCase) &&
                     nome.EndsWith(".png", StringComparison.OrdinalIgnoreCase)))
                {
                    try { File.Delete(arquivo); } catch { }
                }
            }
        }

        private static void ValidarRequisicaoPassos(ExecutarPassosMcpRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.UrlAlvo))
                throw new DomainException("A URL alvo é obrigatória.");
            if (request.Passos == null || request.Passos.Count == 0)
                throw new DomainException("Informe ao menos um caso de teste em 'passos' para executar.");
        }

        private static string NormalizarAcao(string? acao)
        {
            var norm = (acao ?? string.Empty).Trim().ToLowerInvariant();
            return norm switch
            {
                "concluir" or "passar" or "aprovado" or "ok" or "sucesso" => "aprovar",
                "falhar" or "falhou" or "reprovado" or "rejeitar" or "erro" => "reprovar",
                "esperar" or "wait" => "aguardar",
                "anexar" or "enviar_arquivo" or "file_upload" or "upload_arquivo" or "imagem" => "upload",
                _ => norm
            };
        }

        private static Task AguardarEstabilizacaoInicialAsync(CancellationToken ct) =>
            Task.Delay(650, ct);

        private static Task AguardarPosAcaoSeNecessarioAsync(string acaoNormalizada, CancellationToken ct) =>
            acaoNormalizada switch
            {
                "navegar" => Task.Delay(750, ct),
                "clicar" or "tecla" => Task.Delay(350, ct),
                _ => Task.CompletedTask
            };

        private static string? ExtrairUrl(string? texto)
        {
            if (string.IsNullOrWhiteSpace(texto)) return null;
            var m = RegexPageUrl.Match(texto);
            return m.Success ? m.Groups[1].Value.Trim() : null;
        }

        private static string? ExtrairTituloPagina(string? texto)
        {
            if (string.IsNullOrWhiteSpace(texto)) return null;
            var m = RegexPageTitle.Match(texto);
            return m.Success ? m.Groups[1].Value.Trim() : null;
        }

        private static string? ExtrairTextoDialogo(string? texto)
        {
            if (string.IsNullOrWhiteSpace(texto)) return null;
            var m = RegexDialogText.Match(texto);
            if (!m.Success) return null;
            var valor = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
            return string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
        }

        private static string MontarObjetivoDoPasso(PassoTesteDto passo, string codigo)
        {
            var sb = new StringBuilder();
            var titulo = passo.ObterTituloNormalizado(passo.Id > 0 ? passo.Id : 1);
            var acaoBruta = string.IsNullOrWhiteSpace(passo.Acao) ? passo.ObterAcaoNormalizada() : passo.Acao.Trim();
            var instrucaoCompleta = new[] { passo.Descricao, passo.Acao, titulo }
                .FirstOrDefault(s => !string.IsNullOrWhiteSpace(s))?.Trim() ?? titulo;

            sb.AppendLine($"CASO DE TESTE ATUAL: {codigo} - {titulo}");
            if (!string.IsNullOrWhiteSpace(passo.DadosTeste))
                sb.AppendLine($"Dados de teste: {passo.DadosTeste}");
            sb.AppendLine($"Ação / Comando completo: {acaoBruta} | Alvo sugerido: {passo.Alvo}");
            sb.AppendLine($"Instrução completa a executar: {instrucaoCompleta}");
            if (!string.IsNullOrWhiteSpace(passo.Acao) &&
                !string.Equals(passo.Acao.Trim(), instrucaoCompleta, StringComparison.OrdinalIgnoreCase))
            {
                sb.AppendLine($"Detalhe adicional de ação: {passo.Acao.Trim()}");
            }
            sb.AppendLine($"Resultado esperado para APROVAR: {passo.ResultadoEsperado}");

            if (RegexCondicional.IsMatch(instrucaoCompleta) || RegexCondicional.IsMatch(acaoBruta) || RegexCondicional.IsMatch(titulo))
            {
                sb.AppendLine("ALERTA DE CONDIÇÃO BLOQUEANTE: Este caso possui cláusula condicional ('se...', 'caso...', 'apenas se...').");
                sb.AppendLine("Antes de clicar/aprovar, valide literalmente no snapshot se o elemento real satisfaz essa condição. Se NÃO satisfizer, NÃO clique e responda imediatamente com acao='reprovar', condicaoAtendida=false e criterioAtingido=false.");
            }

            if (passo.CriterioMinimo && !string.IsNullOrWhiteSpace(passo.ResultadoEsperado))
                sb.AppendLine($"Critério mínimo obrigatório (DoD): {passo.ResultadoEsperado}");

            return sb.ToString();
        }

        private static string MontarPrompt(
            string objetivo,
            List<RegistroAcaoMcpDto> historico,
            ContextoPromptExecucao ctx,
            int requestIdOuContagem,
            string? imagemFixaBot)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"OBJETIVO DO TESTE:\n{objetivo}\n");
            sb.AppendLine(TestDataGerador.GerarBlocoPrompt(
                requestIdOuContagem > 0 ? requestIdOuContagem : historico.Count + 1,
                imagemFixaBot));

            if (ctx.ResumoPassosAnteriores is { Count: > 0 })
            {
                sb.AppendLine("CONTEXTO DOS PASSOS ANTERIORES DESTA EXECUÇÃO:");
                foreach (var r in ctx.ResumoPassosAnteriores.TakeLast(6))
                {
                    sb.AppendLine($"- {r}");
                }
                sb.AppendLine();
            }

            if (historico.Count > 0)
            {
                sb.AppendLine("HISTÓRICO RECENTE DESTE PASSO:");
                foreach (var h in historico.TakeLast(8))
                {
                    var status = h.Sucesso ? "OK" : $"ERRO ({h.Erro})";
                    sb.AppendLine($"- #{h.Iteracao} {h.Acao} target='{h.Target}' valor='{h.Valor}' -> {status} ({h.Motivo})");
                }
                sb.AppendLine();
            }

            if (!string.IsNullOrWhiteSpace(ctx.UrlAtual))
                sb.AppendLine($"URL ATUAL: {ctx.UrlAtual}");
            if (!string.IsNullOrWhiteSpace(ctx.TituloPaginaAtual))
                sb.AppendLine($"TÍTULO ATUAL: {ctx.TituloPaginaAtual}");
            if (!string.IsNullOrWhiteSpace(ctx.UltimoAlerta))
                sb.AppendLine($"ÚLTIMO ALERTA/DIÁLOGO JS CAPTURADO: {ctx.UltimoAlerta}");
            if (!string.IsNullOrWhiteSpace(ctx.UltimaSaidaTool))
            {
                var saidaResumida = ctx.UltimaSaidaTool.Length <= 800
                    ? ctx.UltimaSaidaTool
                    : ctx.UltimaSaidaTool[..800] + "...";
                sb.AppendLine($"ÚLTIMO RETORNO DO NAVEGADOR:\n{saidaResumida}");
            }

            var snapshot = ctx.SnapshotAtual.Length <= MaxSnapshotChars
                ? ctx.SnapshotAtual
                : ctx.SnapshotAtual[..MaxSnapshotChars] + "\n... (snapshot truncado)";

            sb.AppendLine("SNAPSHOT ATUAL DA PÁGINA:");
            sb.AppendLine(snapshot);

            return sb.ToString();
        }

        private sealed class ContextoPromptExecucao
        {
            public string SnapshotAtual { get; set; } = string.Empty;
            public string? UrlAtual { get; set; }
            public string? TituloPaginaAtual { get; set; }
            public string? UltimoAlerta { get; set; }
            public string? UltimaSaidaTool { get; set; }
            public List<string>? ResumoPassosAnteriores { get; set; }
        }

        private sealed class AuditAprovacaoResult
        {
            public bool Aprovado { get; set; }
            public string? Motivo { get; set; }
        }

        private class DecisaoAgenteMcp
        {
            public string? Acao { get; set; }
            public string? Target { get; set; }
            public string? Element { get; set; }
            public string? Valor { get; set; }
            public bool Submit { get; set; }
            public bool? CondicaoAtendida { get; set; }
            public bool? CriterioAtingido { get; set; }
            public bool SiteIndevido { get; set; }
            public string? CategoriaRisco { get; set; }
            public string? EvidenciaObservada { get; set; }
            public string? Motivo { get; set; }
        }

        private async Task ValidarSnapshotCarregadoAsync(string snapshot, CancellationToken ct)
        {
            if (_segurancaSite == null) return;
            var urlAtual = ExtrairUrl(snapshot);
            var tituloAtual = ExtrairTituloPagina(snapshot);
            await _segurancaSite.ValidarPaginaCarregadaAsync(urlAtual, tituloAtual, snapshot, ct);
        }

        private static void ValidarDecisaoSegura(DecisaoAgenteMcp decisao)
        {
            if (!decisao.SiteIndevido) return;
            var cat = string.IsNullOrWhiteSpace(decisao.CategoriaRisco) ? "INDEVIDO" : decisao.CategoriaRisco.Trim();
            var motivo = string.IsNullOrWhiteSpace(decisao.Motivo)
                ? "Alerta de site indevido: a IA detectou conteúdo malicioso, sensível ou pornográfico na página e bloqueou a continuação."
                : (decisao.Motivo.StartsWith("Alerta de site indevido", StringComparison.OrdinalIgnoreCase)
                    ? decisao.Motivo
                    : $"Alerta de site indevido: {decisao.Motivo}");
            throw new SiteIndevidoException(cat, motivo);
        }

        private static string? ExtrairHost(string? url)
        {
            if (string.IsNullOrWhiteSpace(url)) return null;
            return Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) ? uri.Host : null;
        }
    }
}
