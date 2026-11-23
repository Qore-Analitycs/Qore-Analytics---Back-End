using QoreAnalytics.DTOs.PlanosTesteDto.GerarPlanoTesteDto;
using QoreAnalytics.DTOs.PlaywrightDto;
using QoreAnalytics.Enums;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Interfaces;

namespace QoreAnalytics.Applications.Services
{
    /// <summary>
    /// Deep Module que consolida geração via IA, persistência transacional no PostgreSQL,
    /// execução ao vivo via Playwright MCP, rastreamento de autoria/perfil e homologação DoD.
    /// </summary>
    public class ExecucaoOrquestradorService
    {
        private readonly IGeradorPlanoTeste _geradorPlano;
        private readonly IExecucaoRepositorio _repositorio;
        private readonly IExecutorPlaywright _executor;
        private readonly ExecucaoAoVivoStore _store;
        private readonly IServiceScopeFactory _scopeFactory;

        public ExecucaoOrquestradorService(
            IGeradorPlanoTeste geradorPlano,
            IExecucaoRepositorio repositorio,
            IExecutorPlaywright executor,
            ExecucaoAoVivoStore store,
            IServiceScopeFactory scopeFactory)
        {
            _geradorPlano = geradorPlano;
            _repositorio = repositorio;
            _executor = executor;
            _store = store;
            _scopeFactory = scopeFactory;
        }

        /// <summary>
        /// Fluxo em 1 requisição: gera plano/passos com Gemini, persiste no banco e executa ao vivo em background.
        /// </summary>
        public async Task<ExecucaoIniciadaDto> IniciarExecucaoCompletaAsync(
            ExecutarCompletoRequest request,
            ContextoCallerExecucao caller,
            CancellationToken ct = default)
        {
            ValidarUrlAlvo(request.UrlAlvo);
            if (string.IsNullOrWhiteSpace(request.Prompt) &&
                string.IsNullOrWhiteSpace(request.UrlPullRequest))
            {
                throw new DomainException("Informe o prompt com o objetivo dos testes ou a URL do Pull Request / Commit.");
            }

            var promptLimpo = (request.Prompt ?? string.Empty).Trim();
            var planoGerado = await _geradorPlano.GerarRoteiroAsync(new GerarRoteiroRequest
            {
                UrlPullRequest = request.UrlPullRequest,
                UrlAlvo = request.UrlAlvo,
                Prompt = promptLimpo,
                GithubToken = request.GithubToken
            }, ct);

            if (planoGerado.Passos == null || planoGerado.Passos.Count == 0)
            {
                throw new DomainException("A IA não retornou nenhum passo de teste executável.");
            }

            var execRequest = new ExecutarPassosMcpRequest
            {
                ProjetoId = request.ProjetoId,
                Titulo = string.IsNullOrWhiteSpace(request.Titulo) ? planoGerado.Titulo : request.Titulo.Trim(),
                UrlAlvo = request.UrlAlvo.Trim(),
                FocoTeste = planoGerado.FocoTeste,
                Impacto = planoGerado.Impacto,
                ArquivosAlterados = planoGerado.ArquivosAlterados,
                PreCondicoes = planoGerado.PreCondicoes,
                CriteriosMinimosAceitacao = planoGerado.CriteriosMinimosAceitacao,
                MatrizRastreabilidade = planoGerado.MatrizRastreabilidade,
                PromptOrigem = promptLimpo,
                UrlPullRequest = request.UrlPullRequest,
                CommitInfo = planoGerado.CommitInfo,
                Passos = planoGerado.Passos,
                MaxIteracoesPorPasso = request.MaxIteracoesPorPasso,
                GravarVideo = request.GravarVideo,
                UsuarioId = request.UsuarioId
            };

            return await IniciarEmBackgroundInternoAsync(
                execRequest,
                caller,
                modoExecucao: "executar-completo",
                promptOrigem: promptLimpo,
                modeloIa: "gemini",
                ct);
        }

        /// <summary>
        /// Salva um roteiro revisado/editado no front em tb_planos_teste + tb_passos_teste sem iniciar o navegador.
        /// </summary>
        public Task<PlanoListAllDto> SalvarRoteiroAsync(
            SalvarRoteiroRequest request,
            ContextoCallerExecucao caller,
            CancellationToken ct = default)
        {
            if (request.ProjetoId <= 0)
            {
                throw new DomainException("Informe um projetoId válido para salvar o roteiro.");
            }

            ValidarUrlAlvo(request.UrlAlvo);
            ValidarPassosObrigatorios(request.Passos);

            var usuarioIdEfetivo = caller.UsuarioId ?? request.UsuarioId;
            return _repositorio.SalvarPlanoRoteiroAsync(new SalvarRoteiroDbCommand
            {
                ProjetoId = request.ProjetoId,
                Titulo = string.IsNullOrWhiteSpace(request.Titulo) ? "Roteiro E2E" : request.Titulo.Trim(),
                UrlAlvo = request.UrlAlvo.Trim(),
                PromptOrigem = request.PromptOrigem,
                Passos = request.Passos,
                UsuarioId = usuarioIdEfetivo,
                EnderecoIp = caller.EnderecoIp,
                AgenteUsuario = caller.AgenteUsuario
            }, ct);
        }

        /// <summary>
        /// Persiste os passos recebidos e inicia a execução ao vivo em background.
        /// </summary>
        public Task<ExecucaoIniciadaDto> IniciarExecucaoPassosAsync(
            ExecutarPassosMcpRequest request,
            ContextoCallerExecucao caller,
            CancellationToken ct = default)
        {
            ValidarUrlAlvo(request.UrlAlvo);
            ValidarPassosObrigatorios(request.Passos);

            return IniciarEmBackgroundInternoAsync(
                request,
                caller,
                modoExecucao: "executar-passos/iniciar",
                promptOrigem: null,
                modeloIa: null,
                ct);
        }

        /// <summary>
        /// Persiste os passos recebidos, executa sincronamente no Playwright e devolve o relatório final salvo.
        /// </summary>
        public async Task<RelatorioExecucaoMcpDto> ExecutarPassosSincronoAsync(
            ExecutarPassosMcpRequest request,
            ContextoCallerExecucao caller,
            CancellationToken ct = default)
        {
            ValidarUrlAlvo(request.UrlAlvo);
            ValidarPassosObrigatorios(request.Passos);

            var preparado = await PrepararExecucaoPersistidaAsync(
                request,
                caller,
                modoExecucao: "executar-passos",
                promptOrigem: null,
                modeloIa: null,
                ct);

            await ExecutarComPersistenciaCoreAsync(
                preparado.ExecucaoId,
                request,
                _executor,
                _repositorio,
                _store,
                ct);

            return await ObterExecucaoAsync(preparado.ExecucaoId, ct)
                ?? _store.ObterSnapshot(preparado.ExecucaoId)!;
        }

        /// <summary>
        /// ListAll unificado: mescla execuções ao vivo (em memória) com o histórico completo do PostgreSQL.
        /// </summary>
        public async Task<List<ExecucaoResumoDto>> ListarExecucoesAsync(
            int? projetoId,
            Guid? usuarioId,
            CancellationToken ct = default)
        {
            var persistidas = await _repositorio.ListarExecucoesAsync(projetoId, usuarioId, ct);
            var porId = persistidas.ToDictionary(x => x.ExecucaoId);

            foreach (var live in _store.ListarSnapshots())
            {
                if (projetoId.HasValue && projetoId.Value > 0 && live.ProjetoId != projetoId.Value) continue;
                if (usuarioId.HasValue && live.ExecutadoPor?.Id != usuarioId.Value) continue;

                var resumoLive = ConverterParaResumo(live);

                // Se já existe no banco, sobrepõe somente enquanto estiver executando ao vivo
                if (!porId.TryGetValue(live.ExecucaoId, out var existente) ||
                    string.Equals(live.StatusGeral, "Executando", StringComparison.OrdinalIgnoreCase))
                {
                    if (existente?.AvaliacaoDod != null && resumoLive.AvaliacaoDod == null)
                    {
                        resumoLive.AvaliacaoDod = existente.AvaliacaoDod;
                    }
                    porId[live.ExecucaoId] = resumoLive;
                }
            }

            return porId.Values
                .OrderByDescending(x => x.IniciadoEm)
                .ToList();
        }

        /// <summary>
        /// Consulta detalhes completos de uma execução (em tempo real se rodando, ou reconstruído do PostgreSQL).
        /// </summary>
        public async Task<RelatorioExecucaoMcpDto?> ObterExecucaoAsync(
            int execucaoId,
            CancellationToken ct = default)
        {
            var live = _store.ObterSnapshot(execucaoId);
            if (live != null && string.Equals(live.StatusGeral, "Executando", StringComparison.OrdinalIgnoreCase))
            {
                return live;
            }

            var doBanco = await _repositorio.ObterExecucaoDetalhadaAsync(execucaoId, ct);
            return doBanco ?? live;
        }

        /// <summary>
        /// Registra parecer formal DoD (restrito a QA ou ADMIN) e atualiza estado em memória/banco.
        /// </summary>
        public async Task<AvaliacaoDodDto> AvaliarDodAsync(
            int execucaoId,
            AvaliarDodRequest request,
            ContextoCallerExecucao caller,
            CancellationToken ct = default)
        {
            if (!caller.UsuarioId.HasValue)
            {
                throw new UnauthorizedAccessException("É necessário estar autenticado como QA ou ADMIN para homologar o DoD.");
            }

            var resultado = await _repositorio.RegistrarAvaliacaoDodAsync(new RegistrarAvaliacaoDodDbCommand
            {
                ExecucaoId = execucaoId,
                UsuarioId = caller.UsuarioId.Value,
                DecisaoParecer = request.DecisaoParecer,
                JustificativaTecnica = request.JustificativaTecnica,
                EnderecoIp = caller.EnderecoIp,
                AgenteUsuario = caller.AgenteUsuario
            }, ct);

            _store.Atualizar(execucaoId, r =>
            {
                r.AvaliacaoDod = resultado;
                r.StatusDod = request.DecisaoParecer.ToString();
                r.CriteriosMinimosAtingidos = request.DecisaoParecer == TpDecisaoDod.APROVADO_POR_QA;
            });

            return resultado;
        }

        public Task<List<PlanoListAllDto>> ListarPlanosAsync(int? projetoId, CancellationToken ct = default) =>
            _repositorio.ListarPlanosAsync(projetoId, ct);

        public Task<PlanoListAllDto?> ObterPlanoAsync(int planoId, CancellationToken ct = default) =>
            _repositorio.ObterPlanoPorIdAsync(planoId, ct);

        private async Task<ExecucaoIniciadaDto> IniciarEmBackgroundInternoAsync(
            ExecutarPassosMcpRequest request,
            ContextoCallerExecucao caller,
            string modoExecucao,
            string? promptOrigem,
            string? modeloIa,
            CancellationToken ct)
        {
            var preparado = await PrepararExecucaoPersistidaAsync(
                request,
                caller,
                modoExecucao,
                promptOrigem,
                modeloIa,
                ct);

            var execucaoId = preparado.ExecucaoId;

            _ = Task.Run(async () =>
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                var executorBg = scope.ServiceProvider.GetRequiredService<IExecutorPlaywright>();
                var repoBg = scope.ServiceProvider.GetRequiredService<IExecucaoRepositorio>();
                await ExecutarComPersistenciaCoreAsync(
                    execucaoId,
                    request,
                    executorBg,
                    repoBg,
                    _store,
                    CancellationToken.None);
            });

            return preparado;
        }

        private async Task<ExecucaoIniciadaDto> PrepararExecucaoPersistidaAsync(
            ExecutarPassosMcpRequest request,
            ContextoCallerExecucao caller,
            string modoExecucao,
            string? promptOrigem,
            string? modeloIa,
            CancellationToken ct)
        {
            // Se houver usuário autenticado no JWT, ele sempre prevalece sobre eventual usuarioId do payload
            var usuarioIdEfetivo = caller.UsuarioId ?? request.UsuarioId;
            var projetoIdEfetivo = request.ProjetoId is > 0 ? request.ProjetoId : null;

            var tituloEfetivo = string.IsNullOrWhiteSpace(request.Titulo)
                ? "Execução E2E Automatizada"
                : request.Titulo.Trim();

            var inicioDb = await _repositorio.CriarExecucaoInicialAsync(new CriarExecucaoDbCommand
            {
                PlanoTesteId = request.PlanoTesteId,
                ProjetoId = projetoIdEfetivo,
                Titulo = tituloEfetivo,
                UrlAlvo = request.UrlAlvo.Trim(),
                FocoTeste = request.FocoTeste,
                Impacto = request.Impacto,
                ArquivosAlterados = request.ArquivosAlterados ?? new List<string>(),
                PreCondicoes = request.PreCondicoes ?? new List<string>(),
                CriteriosMinimosAceitacao = request.CriteriosMinimosAceitacao ?? new List<string>(),
                MatrizRastreabilidade = request.MatrizRastreabilidade ?? new List<RequisitoDto>(),
                CommitInfo = request.CommitInfo,
                ModeloIaUtilizado = modeloIa ?? "gemini",
                PromptOrigem = promptOrigem ?? request.PromptOrigem,
                ModoExecucao = modoExecucao,
                Passos = request.Passos,
                UsuarioId = usuarioIdEfetivo,
                EnderecoIp = caller.EnderecoIp,
                AgenteUsuario = caller.AgenteUsuario
            }, ct);

            request.ExecucaoId = inicioDb.ExecucaoId;
            request.Titulo = string.IsNullOrWhiteSpace(request.Titulo)
                ? $"Execução E2E #{inicioDb.ExecucaoId}"
                : request.Titulo.Trim();

            var execucaoId = _executor.PrepararExecucaoPassos(request, new ExecucaoContextoMetadados
            {
                PlanoTesteId = inicioDb.PlanoTesteId,
                ProjetoId = inicioDb.ProjetoId,
                ProjetoNome = inicioDb.ProjetoNome,
                ExecutadoPor = inicioDb.ExecutadoPor
            });

            if (inicioDb.ExecutadoPor != null)
            {
                _store.AdicionarLog(
                    execucaoId,
                    $"Iniciado por {inicioDb.ExecutadoPor.Nome} ({inicioDb.ExecutadoPor.Cargo}).");
            }

            return new ExecucaoIniciadaDto
            {
                ExecucaoId = execucaoId,
                PlanoTesteId = inicioDb.PlanoTesteId,
                ProjetoId = inicioDb.ProjetoId,
                ProjetoNome = inicioDb.ProjetoNome,
                Titulo = request.Titulo,
                UrlAlvo = request.UrlAlvo.Trim(),
                ExecutadoPor = inicioDb.ExecutadoPor,
                TotalPassos = request.Passos.Count,
                Passos = request.Passos,
                StatusUrl = $"/api/Playwright/execucoes/{execucaoId}",
                LiveUrl = $"/api/Playwright/execucoes/{execucaoId}/live",
                VideoUrl = $"/api/Playwright/execucoes/{execucaoId}/video"
            };
        }

        private static async Task ExecutarComPersistenciaCoreAsync(
            int execucaoId,
            ExecutarPassosMcpRequest request,
            IExecutorPlaywright executor,
            IExecucaoRepositorio repositorio,
            ExecucaoAoVivoStore store,
            CancellationToken ct)
        {
            try
            {
                await executor.ExecutarPassosCoreAsync(
                    execucaoId,
                    request,
                    async (numeroPasso, passoResultado, timestampRelativoMs) =>
                    {
                        await repositorio.AtualizarPassoExecucaoAsync(new AtualizarPassoExecucaoDbCommand
                        {
                            ExecucaoId = execucaoId,
                            NumeroPasso = (short)numeroPasso,
                            StatusPasso = MapearStatusPasso(passoResultado.Status),
                            DuracaoMs = (int)Math.Min(int.MaxValue, passoResultado.DuracaoMs),
                            TimestampRelativoMs = (int)Math.Min(int.MaxValue, timestampRelativoMs),
                            CaminhoCapturaTela = passoResultado.ScreenshotDepoisUrl ?? passoResultado.ScreenshotAntesUrl,
                            DetalhesErro = passoResultado.Erro
                        }, ct);
                    },
                    ct);
            }
            catch (Exception ex)
            {
                store.AdicionarLog(execucaoId, $"Erro inesperado no orquestrador: {ex.Message}");
            }
            finally
            {
                var relatorioFinal = store.ObterSnapshot(execucaoId);
                if (relatorioFinal != null)
                {
                    try
                    {
                        var midias = ColetarMidiasGeradas(executor.ObterPastaEvidencias(execucaoId), relatorioFinal);
                        var statusDod = await repositorio.FinalizarExecucaoAsync(new FinalizarExecucaoDbCommand
                        {
                            ExecucaoId = execucaoId,
                            Relatorio = relatorioFinal,
                            Midias = midias
                        }, CancellationToken.None);

                        store.Atualizar(execucaoId, r => r.StatusDod = statusDod);
                    }
                    catch (Exception ex)
                    {
                        store.AdicionarLog(execucaoId, $"Aviso ao persistir fechamento no banco: {ex.Message}");
                    }
                }
            }
        }

        private static List<MidiaExecucaoDbItem> ColetarMidiasGeradas(string pastaEvidencias, RelatorioExecucaoMcpDto relatorio)
        {
            var midias = new List<MidiaExecucaoDbItem>();
            if (!Directory.Exists(pastaEvidencias)) return midias;

            if (!string.IsNullOrWhiteSpace(relatorio.VideoUrl))
            {
                var videoFile = Path.Combine(pastaEvidencias, "video.webm");
                if (File.Exists(videoFile))
                {
                    midias.Add(new MidiaExecucaoDbItem
                    {
                        TipoMidia = TpTipoMidia.VIDEO_WEBM,
                        CaminhoArmazenamento = relatorio.VideoUrl,
                        TamanhoBytes = new FileInfo(videoFile).Length
                    });
                }
            }

            foreach (var passo in relatorio.Passos)
            {
                AdicionarImagemSeExistir(midias, pastaEvidencias, passo.ScreenshotAntesUrl);
                AdicionarImagemSeExistir(midias, pastaEvidencias, passo.ScreenshotDepoisUrl);
            }

            return midias;
        }

        private static void AdicionarImagemSeExistir(
            List<MidiaExecucaoDbItem> midias,
            string pastaEvidencias,
            string? urlPublica)
        {
            if (string.IsNullOrWhiteSpace(urlPublica)) return;

            var nomeArquivo = Path.GetFileName(urlPublica);
            if (string.IsNullOrWhiteSpace(nomeArquivo)) return;

            var caminhoDisco = Path.Combine(pastaEvidencias, nomeArquivo);
            if (!File.Exists(caminhoDisco)) return;

            midias.Add(new MidiaExecucaoDbItem
            {
                TipoMidia = TpTipoMidia.IMAGEM,
                CaminhoArmazenamento = urlPublica,
                TamanhoBytes = new FileInfo(caminhoDisco).Length
            });
        }

        private static ExecucaoResumoDto ConverterParaResumo(RelatorioExecucaoMcpDto r)
        {
            return new ExecucaoResumoDto
            {
                ExecucaoId = r.ExecucaoId,
                PlanoTesteId = r.PlanoTesteId,
                ProjetoId = r.ProjetoId,
                ProjetoNome = r.ProjetoNome,
                Titulo = r.Titulo,
                UrlAlvo = r.UrlAlvo,
                StatusGeral = r.StatusGeral,
                StatusDod = r.StatusDod,
                CriteriosMinimosAtingidos = r.CriteriosMinimosAtingidos,
                ConformidadePercentual = r.ConformidadePercentual,
                FocoTeste = r.FocoTeste,
                Impacto = r.Impacto,
                IniciadoEm = r.IniciadoEm,
                FinalizadoEm = r.FinalizadoEm,
                DuracaoTotalMs = r.DuracaoTotalMs,
                TotalPassos = r.TotalPassos,
                PassosAprovados = r.PassosAprovados,
                PassosFalhos = r.PassosFalhos,
                ExecutadoPor = r.ExecutadoPor,
                AvaliacaoDod = r.AvaliacaoDod,
                LiveUrl = r.LiveUrl,
                VideoUrl = r.VideoUrl
            };
        }

        private static TpStatusPasso MapearStatusPasso(string? status)
        {
            return status switch
            {
                "Aprovado" => TpStatusPasso.APROVADO,
                "Executando" => TpStatusPasso.EXECUTANDO,
                "Pendente" => TpStatusPasso.PENDENTE,
                _ => TpStatusPasso.FALHO
            };
        }

        private static void ValidarUrlAlvo(string? urlAlvo)
        {
            if (string.IsNullOrWhiteSpace(urlAlvo) ||
                !Uri.TryCreate(urlAlvo.Trim(), UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                throw new DomainException("Informe uma URL alvo válida (http:// ou https://).");
            }
        }

        private static void ValidarPassosObrigatorios(List<PassoTesteDto>? passos)
        {
            if (passos == null || passos.Count == 0)
            {
                throw new DomainException("Informe ao menos um caso de teste em 'passos' para executar.");
            }
        }
    }
}
