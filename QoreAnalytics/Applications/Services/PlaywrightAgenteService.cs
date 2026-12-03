using ModelContextProtocol.Client;
using QoreAnalytics.DTOs.PlanosTesteDto.GerarPlanoTesteDto;
using QoreAnalytics.DTOs.PlaywrightDto;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Interfaces;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace QoreAnalytics.Applications.Services
{
    /// <summary>
    /// Orquestra o loop entre Gemini (decisão) e PlaywrightService / @playwright/mcp (execução real no navegador).
    /// </summary>
    public class PlaywrightAgenteService : IExecutorPlaywright
    {
        private const int MaxSnapshotChars = 25000;

        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private const string SystemPromptAgente = @"Você é o Quantum, agente autônomo de testes E2E usando o Playwright MCP.
A cada rodada você recebe:
1. O objetivo ou caso de teste atual (com descrição, dados e resultado esperado);
2. O histórico das ações já executadas;
3. O snapshot YAML da página atual, onde cada elemento interativo possui uma referência como [ref=e12].

Responda SOMENTE com um objeto JSON válido neste formato exato:
{
  ""acao"": ""clicar | digitar | selecionar | upload | tecla | navegar | aguardar | concluir | falhar"",
  ""target"": ""ref exata do snapshot (ex: e12), obrigatória para clicar, digitar e selecionar (e opcional em upload)"",
  ""element"": ""descrição curta do elemento (opcional)"",
  ""valor"": ""texto para digitar, caminho da imagem fixa para upload, opção para selecionar, tecla (ex: Enter), URL para navegar ou segundos para aguardar"",
  ""submit"": false,
  ""motivo"": ""explicação curta do motivo desta decisão ou diagnóstico da validação""
}

Regras:
- Execute apenas UMA ação por rodada usando exclusivamente refs [ref=e...] presentes no snapshot atual.
- Se uma ação anterior falhou, observe o erro e o novo snapshot para corrigir a estratégia.
- UPLOAD DE IMAGEM / ARQUIVO (obrigatório quando houver campo <input type=""file"">, capa, foto ou anexo):
  * NUNCA peça imagem ao usuário nem deixe campo obrigatório de imagem sem envio.
  * Utilize SEMPRE o caminho da imagem fixa do Quantum informada no bloco de massa (""O Quantum está testando"").
  * Se o snapshot já mostrar '[Modal state: File chooser]' ou seletor de arquivos aberto, responda imediatamente com acao=""upload"" e valor=""<caminho_fixo>"".
  * Caso contrário, envie acao=""upload"" com target=""<ref do botão ou input de arquivo>"" e valor=""<caminho_fixo>"" (ou clique no botão de upload e na rodada seguinte use acao=""upload"").
- Em testes do tipo 'Negativo' ou 'Borda', se o sistema bloquear ou exibir a mensagem de erro esperada, use ""concluir"".
- Use ""concluir"" apenas quando o snapshot comprovar que todo o resultado esperado do passo foi atingido.
- Use ""falhar"" apenas para encerrar o passo atual se houver erro realmente bloqueante nesse passo; a suíte continuará automaticamente para os próximos testes.";

        private readonly PlaywrightService _playwright;
        private readonly GeminiClientService _gemini;
        private readonly ExecucaoAoVivoStore _store;

        public PlaywrightAgenteService(
            PlaywrightService playwright,
            GeminiClientService gemini,
            ExecucaoAoVivoStore store)
        {
            _playwright = playwright;
            _gemini = gemini;
            _store = store;
        }

        public async Task<ResultadoAgenteMcpDto> ExecutarObjetivoAsync(
            ExecutarAgenteMcpRequest request,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(request.UrlAlvo))
                throw new DomainException("A URL alvo é obrigatória.");
            if (string.IsNullOrWhiteSpace(request.Objetivo))
                throw new DomainException("O objetivo do teste é obrigatório.");

            var maxIteracoes = Math.Clamp(request.MaxIteracoes, 1, 25);
            var acoes = new List<RegistroAcaoMcpDto>();

            await using var mcp = await _playwright.IniciarSessaoAsync(request.ExecucaoId, ct);
            var imagemFixaBot = PrepararImagemFixaSegura(request.ExecucaoId);

            await _playwright.NavegarAsync(mcp, request.UrlAlvo, ct);
            var snapshotAtual = await _playwright.CapturarSnapshotAsync(mcp, ct);

            for (var iteracao = 1; iteracao <= maxIteracoes; iteracao++)
            {
                var prompt = MontarPrompt(request.Objetivo, acoes, snapshotAtual, request.ExecucaoId, imagemFixaBot);
                var decisao = await DecidirProximaAcaoAsync(prompt, ct);
                var acaoNormalizada = NormalizarAcao(decisao.Acao);

                if (acaoNormalizada is "concluir" or "falhar")
                {
                    var sucesso = acaoNormalizada == "concluir";
                    acoes.Add(new RegistroAcaoMcpDto
                    {
                        Iteracao = iteracao,
                        Acao = acaoNormalizada,
                        Motivo = decisao.Motivo ?? string.Empty,
                        Sucesso = sucesso
                    });

                    var screenshotFinal = await TentarCapturarScreenshotAsync(mcp, ct);
                    return new ResultadoAgenteMcpDto
                    {
                        Sucesso = sucesso,
                        MensagemFinal = string.IsNullOrWhiteSpace(decisao.Motivo)
                            ? (sucesso ? "Objetivo concluído com sucesso." : "Execução marcada como falha pela IA.")
                            : decisao.Motivo,
                        UrlAlvo = request.UrlAlvo,
                        IteracoesExecutadas = iteracao,
                        ScreenshotFinal = screenshotFinal,
                        SnapshotFinal = snapshotAtual,
                        Acoes = acoes
                    };
                }

                var registro = await TentarExecutarAcaoAsync(
                    mcp, iteracao, acaoNormalizada, decisao, snapshotAtual, request.ExecucaoId, imagemFixaBot, ct);
                acoes.Add(registro);
                snapshotAtual = await CapturarSnapshotResilienteAsync(mcp, snapshotAtual, ct);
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
                var snapshotAtual = await _playwright.CapturarSnapshotAsync(mcp, ct);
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

                        (ok, diagnostico, erro, snapshotAtual) = await ExecutarUmPassoComIaAsync(
                            mcp, execucaoId, passo, codigo, snapshotAtual, imagemFixaBot, acoesPasso, maxIteracoes, ct);

                        printDepois = await _playwright.CapturarEvidenciaPassoAsync(
                            mcp, execucaoId, $"tc_{numeroPasso:D2}_depois.png", atualizarLive: true, ct);
                    }
                    catch (OperationCanceledException)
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
                resumoFinal = $"Erro durante a execução: {ex.Message}";
                _store.Atualizar(execucaoId, r =>
                {
                    foreach (var p in r.Passos.Where(x => x.Status is "Pendente" or "Executando"))
                    {
                        p.Status = "Falho";
                        p.Erro ??= ex.Message;
                    }
                });
                _store.AdicionarLog(execucaoId, $"ERRO FATAL: {ex.Message}");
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

        private async Task<(bool Ok, string Diagnostico, string? Erro, string SnapshotFinal)> ExecutarUmPassoComIaAsync(
            McpClient mcp,
            int execucaoId,
            PassoTesteDto passo,
            string codigo,
            string snapshotAtual,
            string? imagemFixaBot,
            List<RegistroAcaoMcpDto> acoesPasso,
            int maxIteracoes,
            CancellationToken ct)
        {
            var objetivoPasso = MontarObjetivoDoPasso(passo, codigo);

            for (var iteracao = 1; iteracao <= maxIteracoes; iteracao++)
            {
                var prompt = MontarPrompt(objetivoPasso, acoesPasso, snapshotAtual, execucaoId, imagemFixaBot);
                var decisao = await DecidirProximaAcaoResilienteAsync(prompt, ct);
                var acaoNormalizada = NormalizarAcao(decisao.Acao);

                if (acaoNormalizada is "concluir" or "falhar")
                {
                    var ok = acaoNormalizada == "concluir";
                    var motivo = string.IsNullOrWhiteSpace(decisao.Motivo)
                        ? (ok ? "Critérios do passo validados na tela." : "O passo falhou na validação da IA.")
                        : decisao.Motivo;

                    acoesPasso.Add(new RegistroAcaoMcpDto
                    {
                        Iteracao = iteracao,
                        Acao = acaoNormalizada,
                        Motivo = motivo,
                        Sucesso = ok,
                        Erro = ok ? null : motivo
                    });

                    return (ok, motivo, ok ? null : motivo, snapshotAtual);
                }

                var registro = await TentarExecutarAcaoAsync(
                    mcp, iteracao, acaoNormalizada, decisao, snapshotAtual, execucaoId, imagemFixaBot, ct);
                acoesPasso.Add(registro);

                await _playwright.AtualizarFrameAoVivoAsync(mcp, execucaoId, ct);
                snapshotAtual = await CapturarSnapshotResilienteAsync(mcp, snapshotAtual, ct);
            }

            var timeoutMsg = $"Limite de {maxIteracoes} interações atingido no passo {codigo} sem concluir.";
            return (false, timeoutMsg, timeoutMsg, snapshotAtual);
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
            var respostaIa = await _gemini.GerarJsonAsync(SystemPromptAgente, prompt, ct);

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

        private async Task<RegistroAcaoMcpDto> TentarExecutarAcaoAsync(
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

            try
            {
                await ExecutarAcaoMcpAsync(mcp, acaoNormalizada, decisao, snapshotAtual, execucaoId, imagemFixaBot, ct);
                registro.Sucesso = true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Se alguma tool falhou por haver um modal (ex.: fileChooser) aberto, limpa/atende o modal para não travar as próximas rodadas
                if (ex.Message.Contains("modal state", StringComparison.OrdinalIgnoreCase) ||
                    ex.Message.Contains("fileChooser", StringComparison.OrdinalIgnoreCase) ||
                    ex.Message.Contains("File chooser", StringComparison.OrdinalIgnoreCase))
                {
                    await _playwright.LimparModaisPendentesAsync(mcp, ex.Message, ct);
                }

                registro.Sucesso = false;
                registro.Erro = ex.Message;
            }

            return registro;
        }

        private async Task ExecutarAcaoMcpAsync(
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
                    await _playwright.ClicarAsync(mcp, decisao.Target ?? string.Empty, decisao.Element, ct);
                    break;
                case "digitar":
                    await _playwright.DigitarAsync(
                        mcp,
                        decisao.Target ?? string.Empty,
                        decisao.Valor ?? string.Empty,
                        decisao.Submit,
                        decisao.Element,
                        ct);
                    break;
                case "selecionar":
                    await _playwright.SelecionarOpcaoAsync(
                        mcp,
                        decisao.Target ?? string.Empty,
                        decisao.Valor ?? string.Empty,
                        decisao.Element,
                        ct);
                    break;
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
                            await _playwright.UploadArquivoAsync(mcp, new[] { caminhoUpload }, ct);
                            break;
                        }
                        catch (DomainException)
                        {
                            // Ainda não havia fileChooser aberto; clica no alvo para abrir o seletor e em seguida envia a imagem fixa
                            await _playwright.ClicarAsync(mcp, decisao.Target, decisao.Element, ct);
                        }
                    }

                    await _playwright.UploadArquivoAsync(mcp, new[] { caminhoUpload }, ct);
                    break;
                case "tecla":
                    await _playwright.PressionarTeclaAsync(mcp, decisao.Valor ?? "Enter", ct);
                    break;
                case "navegar":
                    await _playwright.NavegarAsync(mcp, decisao.Valor ?? string.Empty, ct);
                    break;
                case "aguardar":
                    var segundos = double.TryParse(decisao.Valor, NumberStyles.Any, CultureInfo.InvariantCulture, out var s) ? s : 1;
                    await _playwright.AguardarAsync(mcp, segundos, null, ct);
                    break;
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
                "anexar" or "enviar_arquivo" or "file_upload" or "upload_arquivo" or "imagem" => "upload",
                _ => norm
            };
        }

        private static string MontarObjetivoDoPasso(PassoTesteDto passo, string codigo)
        {
            var sb = new StringBuilder();
            var titulo = passo.ObterTituloNormalizado(passo.Id > 0 ? passo.Id : 1);
            var acao = passo.ObterAcaoNormalizada();
            sb.AppendLine($"CASO DE TESTE ATUAL: {codigo} - {titulo}");
            if (!string.IsNullOrWhiteSpace(passo.DadosTeste))
                sb.AppendLine($"Dados de teste: {passo.DadosTeste}");
            sb.AppendLine($"Ação sugerida: {acao} | Alvo sugerido: {passo.Alvo}");
            sb.AppendLine($"Instrução a executar: {(!string.IsNullOrWhiteSpace(passo.Descricao) ? passo.Descricao : titulo)}");
            sb.AppendLine($"Resultado esperado para APROVAR: {passo.ResultadoEsperado}");

            if (passo.CriterioMinimo && !string.IsNullOrWhiteSpace(passo.ResultadoEsperado))
                sb.AppendLine($"Critério mínimo obrigatório (DoD): {passo.ResultadoEsperado}");

            return sb.ToString();
        }

        private static string MontarPrompt(
            string objetivo,
            List<RegistroAcaoMcpDto> historico,
            string snapshotAtual,
            int execucaoId,
            string? imagemFixaBot)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"OBJETIVO DO TESTE:\n{objetivo}\n");
            sb.AppendLine(TestDataGerador.GerarBlocoPrompt(
                execucaoId > 0 ? execucaoId : historico.Count + 1,
                imagemFixaBot));

            if (historico.Count > 0)
            {
                sb.AppendLine("HISTÓRICO RECENTE:");
                foreach (var h in historico.TakeLast(8))
                {
                    var status = h.Sucesso ? "OK" : $"ERRO ({h.Erro})";
                    sb.AppendLine($"- #{h.Iteracao} {h.Acao} target='{h.Target}' valor='{h.Valor}' -> {status} ({h.Motivo})");
                }
                sb.AppendLine();
            }

            var snapshot = snapshotAtual.Length <= MaxSnapshotChars
                ? snapshotAtual
                : snapshotAtual[..MaxSnapshotChars] + "\n... (snapshot truncado)";

            sb.AppendLine("SNAPSHOT ATUAL DA PÁGINA:");
            sb.AppendLine(snapshot);

            return sb.ToString();
        }

        private class DecisaoAgenteMcp
        {
            public string? Acao { get; set; }
            public string? Target { get; set; }
            public string? Element { get; set; }
            public string? Valor { get; set; }
            public bool Submit { get; set; }
            public string? Motivo { get; set; }
        }
    }
}
