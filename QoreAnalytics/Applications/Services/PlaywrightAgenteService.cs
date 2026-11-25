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

        private const string SystemPromptAgente = @"Você é um agente autônomo de testes E2E usando o Playwright MCP.
A cada rodada você recebe:
1. O objetivo ou caso de teste atual (com descrição, dados e resultado esperado);
2. O histórico das ações já executadas;
3. O snapshot YAML da página atual, onde cada elemento interativo possui uma referência como [ref=e12].

Responda SOMENTE com um objeto JSON válido neste formato exato:
{
  ""acao"": ""clicar | digitar | selecionar | tecla | navegar | aguardar | concluir | falhar"",
  ""target"": ""ref exata do snapshot (ex: e12), obrigatória para clicar, digitar e selecionar"",
  ""element"": ""descrição curta do elemento (opcional)"",
  ""valor"": ""texto para digitar, opção para selecionar, tecla (ex: Enter), URL para navegar ou segundos para aguardar"",
  ""submit"": false,
  ""motivo"": ""explicação curta do motivo desta decisão ou diagnóstico da validação""
}

Regras:
- Execute apenas UMA ação por rodada usando exclusivamente refs [ref=e...] presentes no snapshot atual.
- Se uma ação anterior falhou, observe o erro e o novo snapshot para corrigir a estratégia.
- Em testes do tipo 'Negativo' ou 'Borda', se o sistema bloquear ou exibir a mensagem de erro esperada, use ""concluir"".
- Use ""concluir"" apenas quando o snapshot comprovar que todo o resultado esperado do passo foi atingido.
- Use ""falhar"" se encontrar erro bloqueante (ex.: HTTP 500/502, elemento inexistente após tentativas ou comportamento diferente do esperado).";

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

            await _playwright.NavegarAsync(mcp, request.UrlAlvo, ct);
            var snapshotAtual = await _playwright.CapturarSnapshotAsync(mcp, ct);

            for (var iteracao = 1; iteracao <= maxIteracoes; iteracao++)
            {
                var prompt = MontarPrompt(request.Objetivo, acoes, snapshotAtual);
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

                var registro = await TentarExecutarAcaoAsync(mcp, iteracao, acaoNormalizada, decisao, ct);
                acoes.Add(registro);
                snapshotAtual = await _playwright.CapturarSnapshotAsync(mcp, ct);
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

            var passosIniciais = request.Passos.Select((p, idx) => new ResultadoPassoMcpDto
            {
                Id = p.Id > 0 ? p.Id : idx + 1,
                Codigo = string.IsNullOrWhiteSpace(p.Codigo) ? $"TC-{idx + 1:D2}" : p.Codigo,
                Titulo = p.Titulo,
                Tipo = string.IsNullOrWhiteSpace(p.Tipo) ? "Funcional" : p.Tipo,
                Acao = p.Acao,
                Alvo = p.Alvo,
                DadosTeste = p.DadosTeste,
                Descricao = p.Descricao,
                ResultadoEsperado = p.ResultadoEsperado,
                CriterioMinimo = p.CriterioMinimo,
                Status = "Pendente"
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
                ExecutadoPor = metadados?.ExecutadoPor,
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

                for (var idx = 0; idx < request.Passos.Count; idx++)
                {
                    var passo = request.Passos[idx];
                    var numeroPasso = idx + 1;
                    var codigo = string.IsNullOrWhiteSpace(passo.Codigo) ? $"TC-{numeroPasso:D2}" : passo.Codigo;

                    _store.Atualizar(execucaoId, r => r.Passos[idx].Status = "Executando");
                    _store.AdicionarLog(execucaoId, $"[{codigo}] Iniciando: {passo.Titulo}");

                    if (videoAtivo)
                    {
                        await _playwright.MarcarCapituloVideoAsync(mcp, codigo, passo.Titulo, ct);
                    }

                    var swPasso = Stopwatch.StartNew();
                    var acoesPasso = new List<RegistroAcaoMcpDto>();

                    var printAntes = await _playwright.CapturarEvidenciaPassoAsync(
                        mcp, execucaoId, $"tc_{numeroPasso:D2}_antes.png", atualizarLive: true, ct);
                    _store.Atualizar(execucaoId, r => r.Passos[idx].ScreenshotAntesUrl = printAntes);

                    var (ok, diagnostico, erro, novoSnapshot) = await ExecutarUmPassoComIaAsync(
                        mcp, execucaoId, passo, codigo, snapshotAtual, acoesPasso, maxIteracoes, ct);

                    snapshotAtual = novoSnapshot;

                    var printDepois = await _playwright.CapturarEvidenciaPassoAsync(
                        mcp, execucaoId, $"tc_{numeroPasso:D2}_depois.png", atualizarLive: true, ct);

                    swPasso.Stop();

                    _store.Atualizar(execucaoId, r =>
                    {
                        var item = r.Passos[idx];
                        item.Status = ok ? "Aprovado" : "Falho";
                        item.DuracaoMs = swPasso.ElapsedMilliseconds;
                        item.Diagnostico = diagnostico;
                        item.Erro = erro;
                        item.ScreenshotDepoisUrl = printDepois;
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
            List<RegistroAcaoMcpDto> acoesPasso,
            int maxIteracoes,
            CancellationToken ct)
        {
            var objetivoPasso = MontarObjetivoDoPasso(passo, codigo);

            for (var iteracao = 1; iteracao <= maxIteracoes; iteracao++)
            {
                var prompt = MontarPrompt(objetivoPasso, acoesPasso, snapshotAtual);
                var decisao = await DecidirProximaAcaoAsync(prompt, ct);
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

                var registro = await TentarExecutarAcaoAsync(mcp, iteracao, acaoNormalizada, decisao, ct);
                acoesPasso.Add(registro);

                await _playwright.AtualizarFrameAoVivoAsync(mcp, execucaoId, ct);
                snapshotAtual = await _playwright.CapturarSnapshotAsync(mcp, ct);
            }

            var timeoutMsg = $"Limite de {maxIteracoes} interações atingido no passo {codigo} sem concluir.";
            return (false, timeoutMsg, timeoutMsg, snapshotAtual);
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
            CancellationToken ct)
        {
            var registro = new RegistroAcaoMcpDto
            {
                Iteracao = iteracao,
                Acao = acaoNormalizada,
                Target = decisao.Target,
                Valor = decisao.Valor,
                Motivo = decisao.Motivo ?? string.Empty
            };

            try
            {
                await ExecutarAcaoMcpAsync(mcp, acaoNormalizada, decisao, ct);
                registro.Sucesso = true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                registro.Sucesso = false;
                registro.Erro = ex.Message;
            }

            return registro;
        }

        private async Task ExecutarAcaoMcpAsync(
            McpClient mcp,
            string acao,
            DecisaoAgenteMcp decisao,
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
            return (acao ?? string.Empty).Trim().ToLowerInvariant();
        }

        private static string MontarObjetivoDoPasso(PassoTesteDto passo, string codigo)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"CASO DE TESTE ATUAL: {codigo} - {passo.Titulo}");
            sb.AppendLine($"Tipo: {passo.Tipo} | Prioridade: {passo.Prioridade}");
            if (!string.IsNullOrWhiteSpace(passo.PreCondicao))
                sb.AppendLine($"Pré-condição: {passo.PreCondicao}");
            if (!string.IsNullOrWhiteSpace(passo.DadosTeste))
                sb.AppendLine($"Dados de teste: {passo.DadosTeste}");
            sb.AppendLine($"Ação sugerida: {passo.Acao} | Alvo sugerido: {passo.Alvo}");
            sb.AppendLine($"Instrução a executar: {passo.Descricao}");
            sb.AppendLine($"Resultado esperado para APROVAR: {passo.ResultadoEsperado}");

            var criterios = passo.CriteriosMinimos?.Where(c => !string.IsNullOrWhiteSpace(c)).ToList() ?? [];
            if (criterios.Count > 0)
                sb.AppendLine($"Critérios mínimos: {string.Join("; ", criterios)}");
            else if (!string.IsNullOrWhiteSpace(passo.CriterioMinimoDescricao))
                sb.AppendLine($"Critério mínimo: {passo.CriterioMinimoDescricao}");

            return sb.ToString();
        }

        private static string MontarPrompt(
            string objetivo,
            List<RegistroAcaoMcpDto> historico,
            string snapshotAtual)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"OBJETIVO DO TESTE:\n{objetivo}\n");
            sb.AppendLine(TestDataGerador.GerarBlocoPrompt(historico.Count + 1));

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
