using QoreAnalytics.DTOs.PaginadoDto;
using QoreAnalytics.DTOs.PlanosTesteDto.GerarPlanoTesteDto;
using QoreAnalytics.DTOs.PlaywrightDto;
using QoreAnalytics.Enums;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Interfaces;
using System.Globalization;
using System.Net;
using System.Text;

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
        private readonly IProjetoRepository? _projetoRepository;
        private readonly IHostApplicationLifetime? _hostLifetime;
        private readonly IProjetoAcessoService? _acessoService;
        private readonly IAppCacheService? _cache;
        private readonly ISegurancaSiteService? _segurancaSite;

        public ExecucaoOrquestradorService(
            IGeradorPlanoTeste geradorPlano,
            IExecucaoRepositorio repositorio,
            IExecutorPlaywright executor,
            ExecucaoAoVivoStore store,
            IServiceScopeFactory scopeFactory,
            IProjetoRepository? projetoRepository = null,
            IHostApplicationLifetime? hostLifetime = null,
            IProjetoAcessoService? acessoService = null,
            IAppCacheService? cache = null,
            ISegurancaSiteService? segurancaSite = null)
        {
            _geradorPlano = geradorPlano;
            _repositorio = repositorio;
            _executor = executor;
            _store = store;
            _scopeFactory = scopeFactory;
            _projetoRepository = projetoRepository;
            _hostLifetime = hostLifetime;
            _acessoService = acessoService;
            _cache = cache;
            _segurancaSite = segurancaSite;
        }

        /// <summary>
        /// Fluxo em 1 requisição: gera plano/passos com Gemini, persiste no banco e executa ao vivo em background.
        /// </summary>
        public async Task<ExecucaoIniciadaDto> IniciarExecucaoCompletaAsync(
            ExecutarCompletoRequest request,
            ContextoCallerExecucao caller,
            CancellationToken ct = default)
        {
            request.UrlAlvo = ResolverUrlAlvo(request.UrlAlvo, request.ProjetoId, request.Prompt, null);
            ValidarUrlAlvo(request.UrlAlvo);
            await ValidarSegurancaSiteAsync(request.UrlAlvo, request.Prompt, null, ct);
            if (string.IsNullOrWhiteSpace(request.Prompt) &&
                string.IsNullOrWhiteSpace(request.UrlPullRequest))
            {
                throw new DomainException("Informe o prompt com o objetivo dos testes ou a URL do Pull Request / Commit.");
            }

            var promptLimpo = (request.Prompt ?? string.Empty).Trim();
            var (_, devsValidados) = await ValidarCriacaoOuExecucaoAsync(
                caller,
                request.UsuarioId,
                request.AssignedDevs,
                planoTesteId: null,
                ct);

            var planoGerado = await _geradorPlano.GerarRoteiroAsync(new GerarRoteiroRequest
            {
                ProjetoId = request.ProjetoId,
                UrlPullRequest = request.UrlPullRequest,
                UrlAlvo = request.UrlAlvo,
                Prompt = promptLimpo,
                GithubToken = request.GithubToken,
                UsuarioId = caller.UsuarioId ?? request.UsuarioId,
                AssignedDevs = devsValidados.Select(d => d.Id).ToList()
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
                MatrizRastreabilidade = new List<RequisitoDto>(),
                CommitInfo = !string.IsNullOrWhiteSpace(planoGerado.Commit)
                    ? new GitHubCommitInfoDto
                    {
                        UrlRepositorio = request.UrlPullRequest ?? string.Empty,
                        HashCommit = planoGerado.Commit,
                        NomeAutor = planoGerado.Nome
                    }
                    : null,
                Passos = planoGerado.Passos,
                MaxIteracoesPorPasso = request.MaxIteracoesPorPasso,
                GravarVideo = request.GravarVideo,
                UsuarioId = caller.UsuarioId ?? request.UsuarioId,
                AssignedDevs = devsValidados.Select(d => d.Id).ToList()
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
        public async Task<PlanoListAllDto> SalvarRoteiroAsync(
            SalvarRoteiroRequest request,
            ContextoCallerExecucao caller,
            CancellationToken ct = default)
        {
            if (request.ProjetoId <= 0)
            {
                throw new DomainException("Informe um projetoId válido para salvar o roteiro.");
            }

            request.UrlAlvo = ResolverUrlAlvo(request.UrlAlvo, request.ProjetoId, request.PromptOrigem, request.Passos);
            ValidarUrlAlvo(request.UrlAlvo);
            ValidarPassosObrigatorios(request.Passos);
            await ValidarSegurancaSiteAsync(request.UrlAlvo, request.PromptOrigem ?? request.Titulo, request.Passos, ct);

            var (escopo, devsValidados) = await ValidarCriacaoOuExecucaoAsync(
                caller,
                request.UsuarioId,
                request.AssignedDevs,
                planoTesteId: null,
                ct);

            var planoSalvo = await _repositorio.SalvarPlanoRoteiroAsync(new SalvarRoteiroDbCommand
            {
                ProjetoId = request.ProjetoId,
                Titulo = string.IsNullOrWhiteSpace(request.Titulo) ? "Roteiro E2E" : request.Titulo.Trim(),
                UrlAlvo = request.UrlAlvo.Trim(),
                PromptOrigem = request.PromptOrigem,
                Passos = request.Passos,
                UsuarioId = escopo.UsuarioId,
                AssignedDevs = devsValidados,
                EnderecoIp = caller.EnderecoIp,
                AgenteUsuario = caller.AgenteUsuario
            }, ct);

            await InvalidarCachesExecucaoAsync(_cache, incluirPlanos: true);
            return planoSalvo;
        }

        /// <summary>
        /// Persiste os passos recebidos e inicia a execução ao vivo em background.
        /// </summary>
        public async Task<ExecucaoIniciadaDto> IniciarExecucaoPassosAsync(
            ExecutarPassosMcpRequest request,
            ContextoCallerExecucao caller,
            CancellationToken ct = default)
        {
            request.UrlAlvo = ResolverUrlAlvo(request.UrlAlvo, request.ProjetoId, null, request.Passos);
            ValidarUrlAlvo(request.UrlAlvo);
            ValidarPassosObrigatorios(request.Passos);
            await ValidarSegurancaSiteAsync(request.UrlAlvo, request.Titulo, request.Passos, ct);

            return await IniciarEmBackgroundInternoAsync(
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
            request.UrlAlvo = ResolverUrlAlvo(request.UrlAlvo, request.ProjetoId, null, request.Passos);
            ValidarUrlAlvo(request.UrlAlvo);
            ValidarPassosObrigatorios(request.Passos);
            await ValidarSegurancaSiteAsync(request.UrlAlvo, request.Titulo, request.Passos, ct);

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
                _cache,
                ct);

            return await ObterExecucaoAsync(preparado.ExecucaoId, ct)
                ?? _store.ObterSnapshot(preparado.ExecucaoId)!;
        }

        /// <summary>
        /// ListAll unificado: mescla execuções ao vivo (em memória) com o histórico completo do PostgreSQL filtrado por escopo RBAC.
        /// </summary>
        public async Task<PaginadoDto<ExecucaoResumoDto>> ListarExecucoesAsync(
            int? projetoId,
            Guid? executadoPorId = null,
            EscopoAcessoUsuario? escopo = null,
            int? pagina = null,
            int? tamanhoPagina = null,
            CancellationToken ct = default)
        {
            int paginaAtual = Math.Max(pagina ?? 1, 1);
            int tamanho = Math.Clamp(tamanhoPagina ?? 10, 1, 100);

            if (_cache == null || TemExecucaoAoVivo(projetoId, escopo, executadoPorId))
            {
                return await MontarExecucoesPaginadasAsync(projetoId, executadoPorId, escopo, paginaAtual, tamanho, ct);
            }

            var cacheKey = CacheKeyBuilder.Build(
                "list",
                CacheKeyBuilder.BuildScope(escopo),
                projetoId is > 0 ? projetoId : null,
                executadoPorId,
                paginaAtual,
                tamanho);

            return await _cache.GetOrCreateAsync(
                CacheNamespaces.Execucoes,
                cacheKey,
                token => MontarExecucoesPaginadasAsync(projetoId, executadoPorId, escopo, paginaAtual, tamanho, token),
                shouldCache: _ => !TemExecucaoAoVivo(projetoId, escopo, executadoPorId),
                ct: ct);
        }

        private async Task<PaginadoDto<ExecucaoResumoDto>> MontarExecucoesPaginadasAsync(
            int? projetoId,
            Guid? executadoPorId,
            EscopoAcessoUsuario? escopo,
            int paginaAtual,
            int tamanho,
            CancellationToken ct)
        {
            var persistidas = await _repositorio.ListarExecucoesAsync(projetoId, executadoPorId, escopo, ct);
            var porId = persistidas.ToDictionary(x => x.ExecucaoId);

            foreach (var live in _store.ListarSnapshots())
            {
                if (projetoId.HasValue && projetoId.Value > 0 && live.ProjetoId != projetoId.Value) continue;
                if (!SnapshotCorrespondeEscopo(live, escopo, executadoPorId)) continue;

                var resumoLive = ConverterParaResumo(live);

                // Se já existe no banco, sobrepõe somente enquanto estiver executando ao vivo
                if (!porId.TryGetValue(live.ExecucaoId, out var existente) ||
                    EhExecucaoAtiva(live.StatusGeral))
                {
                    if (existente?.AvaliacaoDod != null && resumoLive.AvaliacaoDod == null)
                    {
                        resumoLive.AvaliacaoDod = existente.AvaliacaoDod;
                    }
                    porId[live.ExecucaoId] = resumoLive;
                }
            }

            var ordenadas = porId.Values
                .OrderByDescending(x => x.IniciadoEm)
                .ThenBy(x => x.ExecucaoId)
                .ToList();

            return new PaginadoDto<ExecucaoResumoDto>
            {
                TotalItens = ordenadas.Count,
                Itens = ordenadas
                    .Skip((paginaAtual - 1) * tamanho)
                    .Take(tamanho)
                    .ToList()
            };
        }

        /// <summary>
        /// Histórico de logs focado exclusivamente nos testes executados, em quem executou, DEVs atribuídos e cargo solicitante.
        /// </summary>
        public async Task<List<HistoricoLogTesteDto>> ListarHistoricoLogsAsync(
            int? projetoId,
            Guid? executadoPorId = null,
            EscopoAcessoUsuario? escopo = null,
            CancellationToken ct = default)
        {
            if (_cache == null || TemExecucaoAoVivo(projetoId, escopo, executadoPorId))
            {
                return await MontarHistoricoLogsAsync(projetoId, executadoPorId, escopo, ct);
            }

            var cacheKey = CacheKeyBuilder.Build(
                "hist",
                CacheKeyBuilder.BuildScope(escopo),
                projetoId is > 0 ? projetoId : null,
                executadoPorId);

            return await _cache.GetOrCreateAsync(
                CacheNamespaces.Historico,
                cacheKey,
                token => MontarHistoricoLogsAsync(projetoId, executadoPorId, escopo, token),
                shouldCache: _ => !TemExecucaoAoVivo(projetoId, escopo, executadoPorId),
                ct: ct);
        }

        private async Task<List<HistoricoLogTesteDto>> MontarHistoricoLogsAsync(
            int? projetoId,
            Guid? executadoPorId,
            EscopoAcessoUsuario? escopo,
            CancellationToken ct)
        {
            var doBanco = await _repositorio.ListarHistoricoLogsAsync(projetoId, executadoPorId, escopo, ct);
            var porId = doBanco.ToDictionary(x => x.ExecucaoId);

            foreach (var live in _store.ListarSnapshots())
            {
                if (projetoId.HasValue && projetoId.Value > 0 && live.ProjetoId != projetoId.Value)
                    continue;

                if (!SnapshotCorrespondeEscopo(live, escopo, executadoPorId))
                    continue;

                if (!porId.ContainsKey(live.ExecucaoId) ||
                    EhExecucaoAtiva(live.StatusGeral))
                {
                    porId[live.ExecucaoId] = MapearLiveParaHistorico(live, escopo);
                }
            }

            return porId.Values
                .OrderByDescending(x => x.IniciadoEm)
                .ToList();
        }

        private static bool SnapshotCorrespondeEscopo(
            RelatorioExecucaoMcpDto live,
            EscopoAcessoUsuario? escopo,
            Guid? executadoPorId)
        {
            if (escopo != null &&
                !escopo.PodeAcessarExecucao(
                    live.CriadoPor?.Id,
                    live.ExecutadoPor?.Id,
                    live.AssignedDevs.Select(d => d.Id)))
            {
                return false;
            }

            if (executadoPorId.HasValue && live.ExecutadoPor?.Id != executadoPorId.Value)
            {
                return false;
            }

            return true;
        }

        private static HistoricoLogTesteDto MapearLiveParaHistorico(
            RelatorioExecucaoMcpDto live,
            EscopoAcessoUsuario? escopo)
        {
            var (dataStr, horaStr, dataHoraStr) = FormatarDataHoraCurtaBrasilia(live.IniciadoEm);
            var duracaoSeg = Math.Max(0.0, Math.Round(live.DuracaoTotalMs / 1000.0, 1));
            var duracaoStr = $"{duracaoSeg.ToString("0.0", CultureInfo.InvariantCulture)}s";

            var nomeAutor = !string.IsNullOrWhiteSpace(live.ExecutadoPor?.Nome)
                ? live.ExecutadoPor.Nome.Trim()
                : (!string.IsNullOrWhiteSpace(live.CommitInfo?.NomeAutor)
                    ? live.CommitInfo.NomeAutor.Trim()
                    : "Execução Automatizada");
            var cargoAutor = live.ExecutadoPor?.Cargo?.Trim() ?? string.Empty;
            var emailAutor = live.ExecutadoPor?.Email?.Trim() ?? string.Empty;
            var resumoAutor = !string.IsNullOrWhiteSpace(cargoAutor)
                ? $"{nomeAutor} ({cargoAutor})"
                : nomeAutor;

            var statusBadge = live.StatusGeral switch
            {
                "Aprovado" or "AprovadoComRessalvas" => "PASSOU",
                "Executando" => "EXECUTANDO",
                "Pendente" => "PENDENTE",
                _ => "NÃO PASSOU"
            };

            var passosLog = (live.Passos ?? new List<ResultadoPassoMcpDto>())
                .Select((p, idx) =>
                {
                    var num = idx + 1;
                    var passou = string.Equals(p.Status, "Aprovado", StringComparison.OrdinalIgnoreCase);
                    var seg = Math.Max(0.1, Math.Round(p.DuracaoMs / 1000.0, 1));
                    return new HistoricoPassoLogDto
                    {
                        Numero = num,
                        Codigo = string.IsNullOrWhiteSpace(p.Codigo) ? $"TC-{num:D2}" : p.Codigo,
                        Titulo = string.IsNullOrWhiteSpace(p.Titulo) ? $"Passo {num}" : p.Titulo,
                        Status = p.Status,
                        StatusBadge = passou ? "PASSOU" : (string.Equals(p.Status, "Executando", StringComparison.OrdinalIgnoreCase) ? "EXECUTANDO" : "NÃO PASSOU"),
                        CriterioMinimo = p.CriterioMinimo,
                        DuracaoSegundosTexto = $"{seg.ToString("0.0", CultureInfo.InvariantCulture)}s",
                        Erro = p.Erro
                    };
                })
                .ToList();

            var logsFocados = (live.Logs ?? new List<string>())
                .Where(l => !string.IsNullOrWhiteSpace(l) &&
                            !l.Contains("Abrindo navegador Chromium", StringComparison.OrdinalIgnoreCase) &&
                            !l.Contains("Gravação de vídeo", StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (logsFocados.Count == 0)
            {
                logsFocados.Add($"[{horaStr}] Teste '{live.Titulo}' executado por {resumoAutor} ({live.PassosAprovados}/{live.TotalPassos} passos aprovados).");
            }

            return new HistoricoLogTesteDto
            {
                ExecucaoId = live.ExecucaoId,
                PlanoTesteId = live.PlanoTesteId,
                ProjetoId = live.ProjetoId,
                ProjetoNome = live.ProjetoNome,
                TituloTeste = live.Titulo,
                UrlAlvo = live.UrlAlvo,
                FocoTeste = string.IsNullOrWhiteSpace(live.FocoTeste) ? "Caminho Feliz" : live.FocoTeste,
                Impacto = string.IsNullOrWhiteSpace(live.Impacto) ? "Médio" : live.Impacto,
                StatusTeste = live.StatusGeral,
                StatusBadge = statusBadge,
                StatusDod = live.StatusDod,
                TotalPassos = live.TotalPassos,
                PassosAprovados = live.PassosAprovados,
                PassosFalhos = live.PassosFalhos,
                TaxaSucessoPercentual = live.ConformidadePercentual,
                TaxaSucessoTexto = $"{live.ConformidadePercentual}% ({live.PassosAprovados}/{live.TotalPassos})",
                ExecutadoPorId = live.ExecutadoPor?.Id,
                ExecutadoPorNome = nomeAutor,
                ExecutadoPorCargo = cargoAutor,
                ExecutadoPorEmail = emailAutor,
                ExecutadoPorResumo = resumoAutor,
                CargoUsuarioSolicitante = escopo?.Perfil?.ToString() ?? (escopo?.AcessoIrrestrito == false ? string.Empty : "ADMIN"),
                CriadoPor = live.CriadoPor,
                AssignedDevs = live.AssignedDevs.ToList(),
                AvaliacaoDod = live.AvaliacaoDod,
                AssinaturaQaBase64 = live.AvaliacaoDod?.AssinaturaBase64,
                IniciadoEm = live.IniciadoEm,
                FinalizadoEm = live.FinalizadoEm,
                DataExecucao = dataStr,
                HoraExecucao = horaStr,
                DataHoraExecucaoFormatada = dataHoraStr,
                DuracaoTotalMs = live.DuracaoTotalMs,
                DuracaoFormatada = duracaoStr,
                Passos = passosLog,
                Logs = logsFocados,
                RelatorioUrl = $"/api/Playwright/execucoes/{live.ExecucaoId}/relatorio",
                ExportarRelatorioUrl = $"/api/Playwright/execucoes/{live.ExecucaoId}/relatorio/exportar"
            };
        }

        /// <summary>
        /// Consulta detalhes completos de uma execução (em tempo real se rodando, ou reconstruído do PostgreSQL).
        /// </summary>
        public async Task<RelatorioExecucaoMcpDto?> ObterExecucaoAsync(
            int execucaoId,
            CancellationToken ct = default)
        {
            var live = _store.ObterSnapshot(execucaoId);
            if (live != null && EhExecucaoAtiva(live.StatusGeral))
            {
                return live;
            }

            if (_cache == null)
            {
                var doBancoSemCache = await _repositorio.ObterExecucaoDetalhadaAsync(execucaoId, ct);
                return doBancoSemCache ?? live;
            }

            return await _cache.GetOrCreateAsync(
                CacheNamespaces.Execucoes,
                CacheKeyBuilder.Build("det", execucaoId),
                async token => await _repositorio.ObterExecucaoDetalhadaAsync(execucaoId, token) ?? _store.ObterSnapshot(execucaoId),
                shouldCache: static r => r != null && !EhExecucaoAtiva(r.StatusGeral),
                ct: ct);
        }

        /// <summary>
        /// Registra parecer formal DoD / assinatura digital do documento (restrito a QA ou ADMIN) e atualiza estado em memória/banco.
        /// </summary>
        public async Task<AvaliacaoDodDto> AvaliarDodAsync(
            int execucaoId,
            AvaliarDodRequest request,
            ContextoCallerExecucao caller,
            CancellationToken ct = default)
        {
            if (!caller.UsuarioId.HasValue)
            {
                throw new UnauthorizedAccessException("É necessário estar autenticado como QA ou ADMIN para assinar e homologar o documento.");
            }

            var resultado = await _repositorio.RegistrarAvaliacaoDodAsync(new RegistrarAvaliacaoDodDbCommand
            {
                ExecucaoId = execucaoId,
                UsuarioId = caller.UsuarioId.Value,
                DecisaoParecer = request.DecisaoParecer,
                JustificativaTecnica = request.JustificativaTecnica,
                AssinaturaBase64 = request.AssinaturaBase64,
                SalvarAssinatura = request.SalvarAssinatura,
                TermoAceito = request.TermoAceito,
                EnderecoIp = caller.EnderecoIp,
                AgenteUsuario = caller.AgenteUsuario
            }, ct);

            _store.Atualizar(execucaoId, r =>
            {
                r.AvaliacaoDod = resultado;
                r.StatusDod = request.DecisaoParecer.ToString();
                r.CriteriosMinimosAtingidos = request.DecisaoParecer == TpDecisaoDod.APROVADO_POR_QA;
            });

            await InvalidarCachesExecucaoAsync(_cache, incluirPlanos: true);
            return resultado;
        }

        public async Task<AssinaturaPerfilDto> ObterAssinaturaPerfilAsync(
            ContextoCallerExecucao caller,
            CancellationToken ct = default)
        {
            if (!caller.UsuarioId.HasValue)
            {
                throw new UnauthorizedAccessException("É necessário estar autenticado para consultar sua assinatura.");
            }

            var usuarioId = caller.UsuarioId.Value;
            if (_cache == null)
            {
                return await _repositorio.ObterAssinaturaPerfilAsync(usuarioId, ct)
                    ?? throw new KeyNotFoundException("Usuário autenticado não encontrado.");
            }

            var assinatura = await _cache.GetOrCreateAsync(
                CacheNamespaces.Assinaturas,
                CacheKeyBuilder.Build("sig", usuarioId),
                token => _repositorio.ObterAssinaturaPerfilAsync(usuarioId, token),
                shouldCache: static a => a != null,
                ct: ct);

            return assinatura ?? throw new KeyNotFoundException("Usuário autenticado não encontrado.");
        }

        public async Task<AssinaturaPerfilDto> SalvarAssinaturaPadraoAsync(
            SalvarAssinaturaPadraoRequest request,
            ContextoCallerExecucao caller,
            CancellationToken ct = default)
        {
            if (!caller.UsuarioId.HasValue)
            {
                throw new UnauthorizedAccessException("É necessário estar autenticado para salvar sua assinatura.");
            }

            var salva = await _repositorio.SalvarAssinaturaPadraoUsuarioAsync(
                caller.UsuarioId.Value,
                request.AssinaturaBase64,
                ct);

            if (_cache != null)
            {
                await _cache.InvalidateNamespaceAsync(
                    CacheNamespaces.Assinaturas,
                    CacheNamespaces.Historico,
                    CacheNamespaces.Relatorios,
                    CacheNamespaces.Execucoes);
            }

            return salva;
        }

        public Task<List<PlanoListAllDto>> ListarPlanosAsync(
            int? projetoId,
            EscopoAcessoUsuario? escopo = null,
            CancellationToken ct = default)
        {
            if (_cache == null)
            {
                return _repositorio.ListarPlanosAsync(projetoId, escopo, ct);
            }

            var cacheKey = CacheKeyBuilder.Build(
                "orq-list",
                CacheKeyBuilder.BuildScope(escopo),
                projetoId is > 0 ? projetoId : null);

            return _cache.GetOrCreateAsync(
                CacheNamespaces.Planos,
                cacheKey,
                token => _repositorio.ListarPlanosAsync(projetoId, escopo, token),
                ct: ct);
        }

        public Task<PlanoListAllDto?> ObterPlanoAsync(int planoId, CancellationToken ct = default)
        {
            if (_cache == null)
            {
                return _repositorio.ObterPlanoPorIdAsync(planoId, ct);
            }

            return _cache.GetOrCreateAsync(
                CacheNamespaces.Planos,
                CacheKeyBuilder.Build("orq-id", planoId),
                token => _repositorio.ObterPlanoPorIdAsync(planoId, token),
                shouldCache: static p => p != null,
                ct: ct);
        }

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
            var tokenBg = _hostLifetime?.ApplicationStopping ?? CancellationToken.None;

            _ = Task.Run(async () =>
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                var executorBg = scope.ServiceProvider.GetRequiredService<IExecutorPlaywright>();
                var repoBg = scope.ServiceProvider.GetRequiredService<IExecucaoRepositorio>();
                var cacheBg = scope.ServiceProvider.GetService<IAppCacheService>();
                await ExecutarComPersistenciaCoreAsync(
                    execucaoId,
                    request,
                    executorBg,
                    repoBg,
                    _store,
                    cacheBg,
                    tokenBg);
            }, tokenBg);

            return preparado;
        }

        private async Task<(EscopoAcessoUsuario Escopo, List<DevAtribuidoDto> Devs)> ValidarCriacaoOuExecucaoAsync(
            ContextoCallerExecucao caller,
            Guid? payloadUsuarioId,
            IEnumerable<Guid>? assignedDevs,
            int? planoTesteId,
            CancellationToken ct)
        {
            var usuarioIdEfetivo = caller.UsuarioId ?? payloadUsuarioId;
            var escopo = _acessoService != null
                ? await _acessoService.ResolverEscopoAsync(null, usuarioIdEfetivo, ct)
                : new EscopoAcessoUsuario { UsuarioId = usuarioIdEfetivo };

            _acessoService?.GarantirPermissaoCriacaoExecucaoTeste(escopo);

            var devIds = (assignedDevs ?? Array.Empty<Guid>())
                .Where(id => id != Guid.Empty)
                .Distinct()
                .ToList();

            if (devIds.Count == 0 && planoTesteId is > 0)
            {
                var devsPlano = await _repositorio.ObterDevsDoPlanoAsync(planoTesteId.Value, ct);
                devIds = devsPlano.Select(d => d.Id).ToList();
            }

            var devsValidados = _acessoService != null
                ? await _acessoService.ValidarDevsAtribuidosAsync(devIds, obrigatorio: escopo.EhQa, ct)
                : new List<DevAtribuidoDto>();

            return (escopo, devsValidados);
        }

        private async Task<ExecucaoIniciadaDto> PrepararExecucaoPersistidaAsync(
            ExecutarPassosMcpRequest request,
            ContextoCallerExecucao caller,
            string modoExecucao,
            string? promptOrigem,
            string? modeloIa,
            CancellationToken ct)
        {
            var (escopo, devsValidados) = await ValidarCriacaoOuExecucaoAsync(
                caller,
                request.UsuarioId,
                request.AssignedDevs,
                request.PlanoTesteId,
                ct);

            var usuarioIdEfetivo = escopo.UsuarioId;
            var projetoIdEfetivo = request.ProjetoId is > 0 ? request.ProjetoId : null;

            var tituloEfetivo = string.IsNullOrWhiteSpace(request.Titulo)
                ? "Execução E2E Automatizada"
                : request.Titulo.Trim();

            if (request.CommitInfo == null &&
                (!string.IsNullOrWhiteSpace(request.Commit) || !string.IsNullOrWhiteSpace(request.Nome)))
            {
                var commitLimpo = (request.Commit ?? string.Empty).Trim();
                if (!string.IsNullOrWhiteSpace(commitLimpo) &&
                    !commitLimpo.Equals("N/A", StringComparison.OrdinalIgnoreCase))
                {
                    request.CommitInfo = new GitHubCommitInfoDto
                    {
                        HashCommit = commitLimpo,
                        NomeAutor = (request.Nome ?? string.Empty).Trim()
                    };
                }
            }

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
                PromptOrigem = promptOrigem,
                ModoExecucao = modoExecucao,
                Passos = request.Passos,
                UsuarioId = usuarioIdEfetivo,
                AssignedDevs = devsValidados,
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
                CriadoPor = inicioDb.CriadoPor,
                ExecutadoPor = inicioDb.ExecutadoPor,
                AssignedDevs = inicioDb.AssignedDevs
            });

            if (inicioDb.ExecutadoPor != null)
            {
                _store.AdicionarLog(
                    execucaoId,
                    $"Iniciado por {inicioDb.ExecutadoPor.Nome} ({inicioDb.ExecutadoPor.Cargo}).");
            }

            await InvalidarCachesExecucaoAsync(_cache, incluirPlanos: true);

            return new ExecucaoIniciadaDto
            {
                ExecucaoId = execucaoId,
                PlanoTesteId = inicioDb.PlanoTesteId,
                ProjetoId = inicioDb.ProjetoId,
                ProjetoNome = inicioDb.ProjetoNome,
                Titulo = request.Titulo,
                UrlAlvo = request.UrlAlvo.Trim(),
                CriadoPor = inicioDb.CriadoPor,
                ExecutadoPor = inicioDb.ExecutadoPor,
                AssignedDevs = inicioDb.AssignedDevs,
                TotalPassos = request.Passos.Count,
                Passos = request.Passos,
                StatusUrl = $"/api/Playwright/execucoes/{execucaoId}",
                LiveUrl = $"/api/Playwright/execucoes/{execucaoId}/live",
                VideoUrl = $"/api/Playwright/execucoes/{execucaoId}/video",
                RelatorioUrl = $"/api/Playwright/execucoes/{execucaoId}/relatorio",
                ExportarRelatorioUrl = $"/api/Playwright/execucoes/{execucaoId}/relatorio/exportar"
            };
        }

        private static async Task ExecutarComPersistenciaCoreAsync(
            int execucaoId,
            ExecutarPassosMcpRequest request,
            IExecutorPlaywright executor,
            IExecucaoRepositorio repositorio,
            ExecucaoAoVivoStore store,
            IAppCacheService? cache,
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
                        await InvalidarCachesExecucaoAsync(cache, incluirPlanos: false);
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
                        var pastaEvidencias = executor.ObterPastaEvidencias(execucaoId);
                        var midias = ColetarMidiasGeradas(pastaEvidencias, relatorioFinal);
                        var videoBase64 = await TentarLerVideoBase64DiscoAsync(pastaEvidencias);
                        var statusDod = await repositorio.FinalizarExecucaoAsync(new FinalizarExecucaoDbCommand
                        {
                            ExecucaoId = execucaoId,
                            Relatorio = relatorioFinal,
                            Midias = midias,
                            VideoBase64Backup = videoBase64
                        }, CancellationToken.None);

                        store.Atualizar(execucaoId, r => r.StatusDod = statusDod);
                    }
                    catch (Exception ex)
                    {
                        store.AdicionarLog(execucaoId, $"Aviso ao persistir fechamento no banco: {ex.Message}");
                    }
                }

                await InvalidarCachesExecucaoAsync(cache, incluirPlanos: true);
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
            var (dataStr, horaStr, dataHoraStr) = FormatarDataHoraCurtaBrasilia(r.IniciadoEm);
            var duracaoSeg = Math.Max(0.0, Math.Round(r.DuracaoTotalMs / 1000.0, 1));
            var nomeAutor = !string.IsNullOrWhiteSpace(r.ExecutadoPor?.Nome)
                ? r.ExecutadoPor.Nome.Trim()
                : (!string.IsNullOrWhiteSpace(r.CommitInfo?.NomeAutor) ? r.CommitInfo.NomeAutor.Trim() : "Execução Automatizada");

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
                TaxaSucessoTexto = $"{r.ConformidadePercentual}% ({r.PassosAprovados}/{r.TotalPassos})",
                FocoTeste = r.FocoTeste,
                Impacto = r.Impacto,
                IniciadoEm = r.IniciadoEm,
                FinalizadoEm = r.FinalizadoEm,
                DataExecucao = dataStr,
                HoraExecucao = horaStr,
                DataHoraExecucaoFormatada = dataHoraStr,
                DuracaoTotalMs = r.DuracaoTotalMs,
                DuracaoFormatada = $"{duracaoSeg.ToString("0.0", CultureInfo.InvariantCulture)}s",
                TotalPassos = r.TotalPassos,
                PassosAprovados = r.PassosAprovados,
                PassosFalhos = r.PassosFalhos,
                ExecutadoPorNome = nomeAutor,
                ExecutadoPorCargo = r.ExecutadoPor?.Cargo ?? string.Empty,
                CriadoPor = r.CriadoPor,
                ExecutadoPor = r.ExecutadoPor,
                AssignedDevs = r.AssignedDevs.ToList(),
                AvaliacaoDod = r.AvaliacaoDod,
                LiveUrl = r.LiveUrl,
                VideoUrl = r.VideoUrl,
                RelatorioUrl = $"/api/Playwright/execucoes/{r.ExecucaoId}/relatorio",
                ExportarRelatorioUrl = $"/api/Playwright/execucoes/{r.ExecucaoId}/relatorio/exportar"
            };
        }

        /// <summary>
        /// Monta o relatório completo estruturado para a tela "Detalhe do teste" e botão "Exportar Relatório".
        /// </summary>
        public async Task<RelatorioDetalheTesteDto?> ObterRelatorioDetalheAsync(
            int execucaoId,
            CancellationToken ct = default)
        {
            var live = _store.ObterSnapshot(execucaoId);
            if (_cache == null || (live != null && EhExecucaoAtiva(live.StatusGeral)))
            {
                return await MontarRelatorioDetalheAsync(execucaoId, ct);
            }

            return await _cache.GetOrCreateAsync(
                CacheNamespaces.Relatorios,
                CacheKeyBuilder.Build("rel", execucaoId),
                token => MontarRelatorioDetalheAsync(execucaoId, token),
                shouldCache: static r => r != null && !EhExecucaoAtiva(r.StatusGeral),
                ct: ct);
        }

        private async Task<RelatorioDetalheTesteDto?> MontarRelatorioDetalheAsync(
            int execucaoId,
            CancellationToken ct)
        {
            var rel = await ObterExecucaoAsync(execucaoId, ct);
            if (rel == null) return null;

            var videoUrl = $"/api/Playwright/execucoes/{execucaoId}/video";
            var videoDownloadUrl = $"/api/Playwright/execucoes/{execucaoId}/video?download=true";
            var duracaoFormatada = FormatarDuracaoRelatorio(rel.DuracaoTotalMs);
            var dataFormatada = FormatarDataBrasiliaRelatorio(rel.IniciadoEm);

            var marcadores = new List<MarcadorTimelineVideoDto>();
            var roteiro = new List<ItemRoteiroValidacaoDto>();
            var passosResultado = new List<ItemResultadoPassoRelatorioDto>();

            long acumuladoMs = 0;
            for (var i = 0; i < rel.Passos.Count; i++)
            {
                var p = rel.Passos[i];
                var numero = i + 1;
                var codigo = string.IsNullOrWhiteSpace(p.Codigo) ? $"TC-{numero:D2}" : p.Codigo;
                var tsMs = p.TimestampRelativoMs > 0
                    ? Math.Max(0, p.TimestampRelativoMs - p.DuracaoMs)
                    : acumuladoMs;
                var tempoSeg = Math.Round(Math.Max(0, tsMs) / 1000.0, 1);
                acumuladoMs += Math.Max(0, p.DuracaoMs);

                var tempoCurto = FormatarMinutoSegundo(tempoSeg);
                var rotuloCurto = ResumirRotuloTimeline(p.Acao, p.Titulo, numero);

                marcadores.Add(new MarcadorTimelineVideoDto
                {
                    NumeroPasso = numero,
                    Codigo = codigo,
                    TempoFormatado = tempoCurto,
                    TempoSegundos = tempoSeg,
                    Rotulo = $"{tempoCurto} {rotuloCurto}"
                });

                var instrucao = !string.IsNullOrWhiteSpace(p.Descricao)
                    ? p.Descricao.Trim()
                    : p.Titulo.Trim();
                var dadosEntrada = !string.IsNullOrWhiteSpace(p.DadosTeste)
                    ? p.DadosTeste.Trim()
                    : (!string.IsNullOrWhiteSpace(p.Alvo) ? $"Alvo: {p.Alvo.Trim()}" : "Interação na interface");
                var esperado = !string.IsNullOrWhiteSpace(p.ResultadoEsperado)
                    ? p.ResultadoEsperado.Trim()
                    : (!string.IsNullOrWhiteSpace(p.Diagnostico) ? p.Diagnostico.Trim() : "Execução concluída sem erros na interface.");

                roteiro.Add(new ItemRoteiroValidacaoDto
                {
                    Numero = numero,
                    Codigo = codigo,
                    AcaoInstrucao = instrucao,
                    DadosEntrada = dadosEntrada,
                    ResultadoEsperado = esperado,
                    CriterioMinimo = p.CriterioMinimo
                });

                var passou = string.Equals(p.Status, "Aprovado", StringComparison.OrdinalIgnoreCase);
                var duracaoSeg = Math.Max(0.1, Math.Round(p.DuracaoMs / 1000.0, 1));
                var erroFormatado = !passou && !string.IsNullOrWhiteSpace(p.Erro)
                    ? (p.Erro.StartsWith("Erro:", StringComparison.OrdinalIgnoreCase) ? p.Erro.Trim() : $"Erro: {p.Erro.Trim()}")
                    : null;

                passosResultado.Add(new ItemResultadoPassoRelatorioDto
                {
                    Numero = numero,
                    NumeroFormatado = $"#{numero:D2}",
                    Codigo = codigo,
                    Titulo = $"#{numero:D2} - {p.Titulo}",
                    Subtitulo = !string.IsNullOrWhiteSpace(p.Diagnostico) ? p.Diagnostico : esperado,
                    DuracaoMs = p.DuracaoMs,
                    DuracaoSegundosTexto = $"{duracaoSeg.ToString("0.0", CultureInfo.InvariantCulture)}s",
                    Passou = passou,
                    StatusBadge = passou ? "PASSOU" : "NÃO PASSOU",
                    CriterioMinimo = p.CriterioMinimo,
                    MensagemErro = erroFormatado,
                    TempoVideoSegundos = tempoSeg,
                    ScreenshotAntesUrl = p.ScreenshotAntesUrl,
                    ScreenshotDepoisUrl = p.ScreenshotDepoisUrl
                });
            }

            var total = passosResultado.Count > 0 ? passosResultado.Count : rel.TotalPassos;
            var passaram = passosResultado.Count(x => x.Passou);
            var naoPassaram = Math.Max(0, total - passaram);
            var taxa = total > 0 ? (int)Math.Round(passaram * 100.0 / total) : rel.ConformidadePercentual;

            var tituloRelatorio = rel.Titulo.StartsWith("Relatório", StringComparison.OrdinalIgnoreCase)
                ? rel.Titulo
                : $"Relatório: {rel.Titulo}";

            return new RelatorioDetalheTesteDto
            {
                ExecucaoId = rel.ExecucaoId,
                PlanoTesteId = rel.PlanoTesteId,
                ProjetoId = rel.ProjetoId,
                ProjetoNome = rel.ProjetoNome,
                Titulo = tituloRelatorio,
                UrlAlvo = rel.UrlAlvo,
                StatusGeral = rel.StatusGeral,
                CompartilharUrl = $"/api/Playwright/execucoes/{execucaoId}/relatorio",
                ExportarHtmlUrl = $"/api/Playwright/execucoes/{execucaoId}/relatorio/exportar",
                VideoUrl = videoUrl,
                VideoDownloadUrl = videoDownloadUrl,
                SessaoVideo = new SessaoVideoRelatorioDto
                {
                    TituloSessao = $"Gravação Contínua de Sessão Web ({duracaoFormatada})",
                    QualidadeBadge = "HD 1080P",
                    DataExecucao = rel.IniciadoEm,
                    DataExecucaoFormatada = dataFormatada,
                    DuracaoTotalMs = rel.DuracaoTotalMs,
                    DuracaoFormatada = duracaoFormatada,
                    VideoUrl = videoUrl,
                    VideoDownloadUrl = videoDownloadUrl,
                    MarcadoresTimeline = marcadores
                },
                RoteiroValidacaoManual = roteiro,
                ResultadoTeste = new ResumoResultadoRelatorioDto
                {
                    TaxaSucessoPercentual = taxa,
                    TaxaSucessoTexto = $"{taxa}% ({passaram}/{total})",
                    PassaramQuantidade = passaram,
                    PassaramTexto = passaram == 1 ? "1 Passo" : $"{passaram} Passos",
                    NaoPassaramQuantidade = naoPassaram,
                    NaoPassaramTexto = naoPassaram == 1 ? "1 Falha" : $"{naoPassaram} Falhas",
                    Filtros = new ContadoresFiltroRelatorioDto
                    {
                        Todos = total,
                        Passaram = passaram,
                        NaoPassaram = naoPassaram
                    },
                    Passos = passosResultado
                },
                CriadoPor = rel.CriadoPor,
                ExecutadoPor = rel.ExecutadoPor,
                AssignedDevs = rel.AssignedDevs.ToList(),
                AssinaturaDocumento = rel.AvaliacaoDod
            };
        }

        /// <summary>
        /// Gera um relatório HTML autônomo estilizado igual ao layout "Detalhe do teste" para exportação/impressão PDF.
        /// </summary>
        public Task<string?> GerarHtmlRelatorioExportacaoAsync(
            int execucaoId,
            CancellationToken ct = default)
            => GerarHtmlRelatorioExportacaoAsync(execucaoId, baseUrl: null, incorporarVideoOffline: true, ct);

        public async Task<string?> GerarHtmlRelatorioExportacaoAsync(
            int execucaoId,
            string? baseUrl,
            bool incorporarVideoOffline,
            CancellationToken ct = default)
        {
            var d = await ObterRelatorioDetalheAsync(execucaoId, ct);
            if (d == null) return null;

            static string H(string? s) => WebUtility.HtmlEncode(s ?? string.Empty);
            var baseNorm = string.IsNullOrWhiteSpace(baseUrl) ? string.Empty : baseUrl.Trim().TrimEnd('/');
            var videoSrc = UrlPublicaHelper.Resolver(d.VideoUrl, baseNorm);
            var videoDownloadHref = UrlPublicaHelper.Resolver(d.VideoDownloadUrl, baseNorm);
            var compartilharUrl = UrlPublicaHelper.Resolver(d.ExportarHtmlUrl, baseNorm);
            var pastaEvidencias = _executor.ObterPastaEvidencias(execucaoId);
            var videoLocalExiste = false;

            if (incorporarVideoOffline)
            {
                var dataUri = await TentarCarregarVideoDataUriAsync(execucaoId, ct);
                if (!string.IsNullOrWhiteSpace(dataUri))
                {
                    videoSrc = dataUri;
                    videoLocalExiste = true;
                }
            }
            else
            {
                var arquivoLocal = await GarantirArquivoVideoLocalAsync(execucaoId, ct);
                videoLocalExiste = !string.IsNullOrWhiteSpace(arquivoLocal) && File.Exists(arquivoLocal);
            }

            var sb = new StringBuilder();
            sb.AppendLine("<!DOCTYPE html><html lang=\"pt-BR\"><head><meta charset=\"UTF-8\">");
            sb.AppendLine($"<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>{H(d.Titulo)}</title>");
            sb.AppendLine("<style>");
            sb.AppendLine("*{box-sizing:border-box;margin:0;padding:0;font-family:'Inter',system-ui,-apple-system,sans-serif}");
            sb.AppendLine("body{background:#e9ecef;color:#18181b;padding:32px 20px}");
            sb.AppendLine(".container{max-width:1120px;margin:0 auto}");
            sb.AppendLine(".top-row{display:flex;justify-content:space-between;align-items:flex-start;gap:20px;margin-bottom:24px;flex-wrap:wrap}");
            sb.AppendLine(".crumb{font-size:13px;color:#52525b;margin-bottom:6px}");
            sb.AppendLine("h1{font-size:28px;font-weight:800;line-height:1.2;margin-bottom:8px;max-width:680px}");
            sb.AppendLine(".sub{font-size:14px;color:#52525b;max-width:560px;line-height:1.4}");
            sb.AppendLine(".actions{display:flex;flex-direction:column;gap:10px;min-width:210px}");
            sb.AppendLine(".btn{display:inline-flex;align-items:center;justify-content:center;gap:8px;padding:10px 18px;border-radius:8px;font-size:13px;font-weight:600;text-decoration:none;cursor:pointer;border:1px solid #d4d4d8;background:#fff;color:#18181b}");
            sb.AppendLine(".btn-primary{background:#f97316;color:#fff;border-color:#f97316}");
            sb.AppendLine(".card{background:#fff;border-radius:12px;padding:24px;margin-bottom:24px;box-shadow:0 2px 8px rgba(0,0,0,0.05)}");
            sb.AppendLine(".card-head{display:flex;justify-content:space-between;align-items:center;gap:12px;padding-bottom:14px;margin-bottom:16px;border-bottom:1px solid #f4f4f5;font-size:16px;font-weight:700;flex-wrap:wrap}");
            sb.AppendLine(".res-body{font-size:13px;color:#3f3f46;line-height:1.5}");
            sb.AppendLine(".auth-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(220px,1fr));gap:16px}");
            sb.AppendLine(".auth-item{background:#fafafa;border:1px solid #e4e4e7;border-radius:8px;padding:12px 14px}");
            sb.AppendLine(".auth-label{font-size:11px;text-transform:uppercase;letter-spacing:.04em;color:#71717a;margin-bottom:4px;font-weight:600}");
            sb.AppendLine(".auth-val{font-size:13px;font-weight:600;color:#18181b}");
            sb.AppendLine(".dod-badge{font-size:11px;font-weight:700;padding:4px 10px;border-radius:999px}");
            sb.AppendLine(".dod-ok{background:#dcfce7;color:#15803d}.dod-fail{background:#fee2e2;color:#b91c1c}.dod-pending{background:#fef3c7;color:#b45309}");
            sb.AppendLine(".no-video{padding:36px 20px;text-align:center;color:#94a3b8;font-size:13px}");
            sb.AppendLine(".video-head{display:flex;justify-content:space-between;align-items:center;margin-bottom:14px;font-size:13px;font-weight:600;flex-wrap:wrap;gap:10px}");
            sb.AppendLine(".dot{width:8px;height:8px;border-radius:50%;background:#f97316;display:inline-block;margin-right:6px}");
            sb.AppendLine(".badge-hd{background:#1e293b;color:#fff;font-size:11px;padding:2px 8px;border-radius:4px;margin-left:8px}");
            sb.AppendLine(".video-box{background:#0f172a;border-radius:10px;overflow:hidden}");
            sb.AppendLine("video{width:100%;max-height:500px;display:block;background:#0f172a}");
            sb.AppendLine(".markers{display:flex;justify-content:space-between;gap:8px;padding:10px 16px;background:#090d16;color:#cbd5e1;font-size:12px;flex-wrap:wrap}");
            sb.AppendLine(".marker{cursor:pointer;padding:4px 8px;border-radius:4px;background:#1e293b;color:#f8fafc;border:none;font-size:11px}");
            sb.AppendLine(".marker:hover{background:#f97316;color:#fff}");
            sb.AppendLine("h2{font-size:18px;font-weight:700;margin-bottom:16px}");
            sb.AppendLine("table{width:100%;border-collapse:collapse;font-size:13px}");
            sb.AppendLine("th{background:#f4f4f5;color:#52525b;text-align:left;padding:12px 14px;font-size:11px;text-transform:uppercase;letter-spacing:.04em}");
            sb.AppendLine("td{padding:14px;border-bottom:1px solid #f4f4f5;vertical-align:top;color:#3f3f46;line-height:1.45}");
            sb.AppendLine(".pill-input{display:inline-block;background:#f4f4f5;border:1px solid #e4e4e7;padding:6px 10px;border-radius:6px;font-size:12px;color:#27272a}");
            sb.AppendLine(".tag-min{display:inline-block;background:#f97316;color:#fff;font-size:10px;font-weight:700;padding:3px 8px;border-radius:4px;margin-top:6px;text-transform:uppercase}");
            sb.AppendLine(".metrics{display:grid;grid-template-columns:repeat(3,1fr);border:1px solid #e4e4e7;border-radius:10px;padding:14px 20px;margin-bottom:14px;gap:16px}");
            sb.AppendLine(".m-label{font-size:11px;color:#71717a;margin-bottom:4px}.m-val{font-size:14px;font-weight:700}");
            sb.AppendLine(".progress{height:6px;border-radius:999px;background:#ef4444;overflow:hidden;margin-bottom:16px}");
            sb.AppendLine(".progress-ok{height:100%;background:#10b981}");
            sb.AppendLine(".tabs{display:flex;gap:8px;margin-bottom:16px}");
            sb.AppendLine(".tab{padding:6px 12px;border-radius:6px;font-size:12px;font-weight:600;border:1px solid #e4e4e7;background:#fafafa;cursor:pointer}");
            sb.AppendLine(".tab.active{border-color:#fdba74;background:#fff7ed;color:#ea580c}");
            sb.AppendLine(".step-card{border-radius:10px;padding:16px;margin-bottom:12px;border:1px solid #d1fae5;background:#f0fdf4}");
            sb.AppendLine(".step-card.fail{border-color:#fecaca;background:#fef2f2}");
            sb.AppendLine(".step-top{display:flex;justify-content:space-between;align-items:center;gap:12px;margin-bottom:4px}");
            sb.AppendLine(".step-title{font-size:14px;font-weight:700}.step-sub{font-size:12px;color:#52525b}");
            sb.AppendLine(".badge-res{font-size:10px;font-weight:700;padding:3px 8px;border-radius:4px;background:#d1fae5;color:#047857}");
            sb.AppendLine(".step-card.fail .badge-res{background:#fee2e2;color:#b91c1c}");
            sb.AppendLine(".err-box{margin-top:10px;padding:10px 12px;border-radius:6px;background:#fee2e2;border:1px solid #fca5a5;color:#991b1b;font-size:12px;font-family:monospace}");
            sb.AppendLine(".step-foot{display:flex;justify-content:space-between;align-items:center;margin-top:8px}");
            sb.AppendLine(".link-retry{font-size:12px;color:#dc2626;font-weight:600;cursor:pointer;background:none;border:none;text-decoration:underline}");
            sb.AppendLine(".step-evidences{margin-top:10px;border-top:1px dashed rgba(0,0,0,.08);padding-top:8px}");
            sb.AppendLine(".step-evidences summary{font-size:12px;font-weight:600;color:#3f3f46;cursor:pointer;user-select:none}");
            sb.AppendLine(".step-evidences-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(240px,1fr));gap:12px;margin-top:10px}");
            sb.AppendLine(".step-shot{background:#fff;border:1px solid #e4e4e7;border-radius:8px;overflow:hidden}");
            sb.AppendLine(".step-shot img{width:100%;max-height:220px;object-fit:contain;display:block;background:#f8fafc}");
            sb.AppendLine(".step-shot figcaption{font-size:11px;color:#71717a;padding:6px 10px;border-top:1px solid #f4f4f5;text-align:center}");
            sb.AppendLine("@media print{body{background:#fff;padding:0}.actions,.tabs{display:none!important}.card{box-shadow:none;border:1px solid #e4e4e7;break-inside:avoid}}");
            sb.AppendLine("</style></head><body><div class=\"container\">");

            sb.AppendLine("<div class=\"top-row\"><div>");
            sb.AppendLine($"<div class=\"crumb\">{H(d.CategoriaTopo)}{(string.IsNullOrWhiteSpace(d.ProjetoNome) ? string.Empty : $" &bull; {H(d.ProjetoNome)}")}</div>");
            sb.AppendLine($"<h1>{H(d.Titulo)}</h1>");
            sb.AppendLine($"<p class=\"sub\">{H(d.Subtitulo)}</p></div>");
            sb.AppendLine("<div class=\"actions\">");
            sb.AppendLine($"<button class=\"btn\" data-share-url=\"{H(compartilharUrl)}\" onclick=\"compartilharRelatorio(this)\">Compartilhar</button>");
            if (videoLocalExiste)
            {
                sb.AppendLine($"<a id=\"btn-dl-video\" class=\"btn btn-primary\" href=\"{H(videoDownloadHref)}\" download=\"execucao-{execucaoId}.webm\">Vídeo (.webm)</a>");
            }
            sb.AppendLine("<button class=\"btn\" onclick=\"window.print()\">Imprimir / Salvar PDF</button>");
            sb.AppendLine("</div></div>");

            var criadoPorTexto = d.CriadoPor != null ? d.CriadoPor.AssinandoComoTexto : "Não identificado";
            var executadoPorTexto = d.ExecutadoPor != null ? d.ExecutadoPor.AssinandoComoTexto : "Execução Automatizada";
            var devsTexto = d.AssignedDevs.Count > 0
                ? string.Join(", ", d.AssignedDevs.Select(dev => $"{dev.Nome} ({dev.Email})"))
                : "Nenhum DEV vinculado";

            sb.AppendLine("<div class=\"card\"><div class=\"card-head\"><div>Rastreabilidade e Responsáveis</div></div>");
            sb.AppendLine("<div class=\"auth-grid\">");
            sb.AppendLine($"<div class=\"auth-item\"><div class=\"auth-label\">Projeto</div><div class=\"auth-val\">{H(d.ProjetoNome ?? $"Projeto #{d.ProjetoId}")}</div></div>");
            sb.AppendLine($"<div class=\"auth-item\"><div class=\"auth-label\">Criado por (QA)</div><div class=\"auth-val\">{H(criadoPorTexto)}</div></div>");
            sb.AppendLine($"<div class=\"auth-item\"><div class=\"auth-label\">Executado por</div><div class=\"auth-val\">{H(executadoPorTexto)}</div></div>");
            sb.AppendLine($"<div class=\"auth-item\"><div class=\"auth-label\">DEVs Atribuídos</div><div class=\"auth-val\">{H(devsTexto)}</div></div>");
            sb.AppendLine("</div></div>");

            sb.AppendLine("<div class=\"card\"><div class=\"video-head\">");
            sb.AppendLine($"<div><span class=\"dot\"></span>{H(d.SessaoVideo.TituloSessao)}<span class=\"badge-hd\">{H(d.SessaoVideo.QualidadeBadge)}</span></div>");
            sb.AppendLine($"<div>{H(d.SessaoVideo.DataExecucaoFormatada)}</div></div>");
            sb.AppendLine("<div class=\"video-box\">");
            if (videoLocalExiste)
            {
                sb.AppendLine($"<video id=\"vid\" controls preload=\"metadata\" src=\"{H(videoSrc)}\"></video>");
            }
            else
            {
                sb.AppendLine("<div class=\"no-video\">Gravação de vídeo indisponível nesta execução — evidências preservadas pelos prints e logs passo a passo.</div>");
            }
            sb.AppendLine("<div class=\"markers\">");
            foreach (var m in d.SessaoVideo.MarcadoresTimeline)
            {
                var seg = m.TempoSegundos.ToString("0.0", CultureInfo.InvariantCulture);
                sb.AppendLine($"<button type=\"button\" class=\"marker\" onclick=\"pularVideo({seg})\">{H(m.Rotulo)}</button>");
            }
            sb.AppendLine("</div></div></div>");

            sb.AppendLine("<div class=\"card\"><h2>Roteiro Detalhado de Validação Manual</h2>");
            sb.AppendLine("<table><thead><tr><th>Ação / Instrução</th><th>Dados de Entrada</th><th>Resultado Esperado</th></tr></thead><tbody>");
            foreach (var item in d.RoteiroValidacaoManual)
            {
                sb.AppendLine("<tr><td><div>" + H(item.AcaoInstrucao) + "</div>");
                if (item.CriterioMinimo) sb.AppendLine("<span class=\"tag-min\">Critério Mínimo</span>");
                sb.AppendLine($"</td><td><span class=\"pill-input\">{H(item.DadosEntrada)}</span></td>");
                sb.AppendLine($"<td>{H(item.ResultadoEsperado)}</td></tr>");
            }
            sb.AppendLine("</tbody></table></div>");

            var r = d.ResultadoTeste;
            sb.AppendLine("<div class=\"card\"><h2>Resultado do teste</h2>");
            sb.AppendLine("<div class=\"metrics\">");
            sb.AppendLine($"<div><div class=\"m-label\">Taxa de Sucesso</div><div class=\"m-val\" style=\"color:#ea580c\">{H(r.TaxaSucessoTexto)}</div></div>");
            sb.AppendLine($"<div><div class=\"m-label\">Passaram</div><div class=\"m-val\" style=\"color:#059669\">{H(r.PassaramTexto)}</div></div>");
            sb.AppendLine($"<div><div class=\"m-label\">Não Passaram</div><div class=\"m-val\" style=\"color:#dc2626\">{H(r.NaoPassaramTexto)}</div></div>");
            sb.AppendLine("</div>");
            sb.AppendLine($"<div class=\"progress\"><div class=\"progress-ok\" style=\"width:{r.TaxaSucessoPercentual}%\"></div></div>");

            sb.AppendLine("<div class=\"tabs\">");
            sb.AppendLine($"<button class=\"tab active\" onclick=\"filtrar('all',this)\">Todos ({r.Filtros.Todos})</button>");
            sb.AppendLine($"<button class=\"tab\" onclick=\"filtrar('ok',this)\">Passaram ({r.Filtros.Passaram})</button>");
            sb.AppendLine($"<button class=\"tab\" onclick=\"filtrar('fail',this)\">Não Passaram ({r.Filtros.NaoPassaram})</button>");
            sb.AppendLine("</div>");

            foreach (var p in r.Passos)
            {
                var cls = p.Passou ? "step-card ok" : "step-card fail";
                var seg = p.TempoVideoSegundos.ToString("0.0", CultureInfo.InvariantCulture);
                sb.AppendLine($"<div class=\"{cls}\" data-status=\"{(p.Passou ? "ok" : "fail")}\">");
                sb.AppendLine($"<div class=\"step-top\"><div class=\"step-title\">{H(p.Titulo)}</div>");
                sb.AppendLine($"<div><span style=\"font-size:12px;color:#71717a;margin-right:8px\">{H(p.DuracaoSegundosTexto)}</span><span class=\"badge-res\">{H(p.StatusBadge)}</span></div></div>");
                sb.AppendLine($"<div class=\"step-sub\">{H(p.Subtitulo)}</div>");
                if (!string.IsNullOrWhiteSpace(p.MensagemErro))
                {
                    sb.AppendLine($"<div class=\"err-box\">{H(p.MensagemErro)}</div>");
                }
                var evidenciasHtml = await RenderizarEvidenciasPassoHtmlAsync(
                    p,
                    pastaEvidencias,
                    baseNorm,
                    incorporarVideoOffline,
                    H,
                    ct);
                if (!string.IsNullOrEmpty(evidenciasHtml))
                {
                    sb.AppendLine(evidenciasHtml);
                }
                if (p.CriterioMinimo || !p.Passou)
                {
                    sb.AppendLine("<div class=\"step-foot\">");
                    sb.AppendLine(p.CriterioMinimo ? "<span class=\"tag-min\">Critério Mínimo</span>" : "<span></span>");
                    if (!p.Passou)
                    {
                        sb.AppendLine($"<button type=\"button\" class=\"link-retry\" onclick=\"pularVideo({seg})\">Olhar Novamente</button>");
                    }
                    sb.AppendLine("</div>");
                }
                sb.AppendLine("</div>");
            }

            sb.AppendLine("</div>");

            if (d.AssinaturaDocumento != null)
            {
                var ass = d.AssinaturaDocumento;
                var assinante = ass.AvaliadoPor?.AssinandoComoTexto ?? "QA / Responsável Técnico";
                var aprovado = string.Equals(ass.Decisao, nameof(TpDecisaoDod.APROVADO_POR_QA), StringComparison.OrdinalIgnoreCase);
                var badgeCls = aprovado ? "dod-badge dod-ok" : "dod-badge dod-fail";
                sb.AppendLine("<div class=\"card\"><div class=\"card-head\"><div>Assinatura e Homologação Interna do Documento</div>");
                sb.AppendLine($"<span class=\"{badgeCls}\">{H(ass.Decisao)}</span></div>");
                sb.AppendLine("<div class=\"res-body\" style=\"display:flex;justify-content:space-between;align-items:center;gap:24px;flex-wrap:wrap\">");
                sb.AppendLine("<div>");
                sb.AppendLine($"<div style=\"font-size:15px;font-weight:700;color:#111827;margin-bottom:4px\">Assinado por: {H(assinante)}</div>");
                sb.AppendLine($"<div style=\"font-size:13px;color:#52525b;margin-bottom:6px\">Data e hora: {H(ass.AssinadoEmFormatado)} BRT</div>");
                sb.AppendLine($"<div style=\"font-size:13px;color:#3f3f46;margin-bottom:6px\">{H(ass.JustificativaTecnica)}</div>");
                sb.AppendLine($"<div style=\"font-size:11px;color:#71717a;font-family:monospace\">Hash SHA-256: {H(ass.HashAssinatura)}</div>");
                sb.AppendLine("</div>");
                if (!string.IsNullOrWhiteSpace(ass.AssinaturaBase64))
                {
                    sb.AppendLine($"<div style=\"border:1px dashed #d4d4d8;border-radius:8px;padding:10px 18px;background:#fafafa;text-align:center\">");
                    sb.AppendLine($"<img src=\"{H(ass.AssinaturaBase64)}\" alt=\"Assinatura digital\" style=\"max-height:80px;max-width:260px;display:block;margin:0 auto 4px\"/>");
                    sb.AppendLine("<div style=\"font-size:11px;color:#71717a\">Assinatura Digital Registrada</div></div>");
                }
                else
                {
                    sb.AppendLine("<div style=\"border:1px dashed #d4d4d8;border-radius:8px;padding:14px 20px;background:#fafafa;text-align:center;color:#71717a;font-size:12px\">Homologação registrada eletronicamente sem assinatura desenhada.</div>");
                }
                sb.AppendLine("</div></div>");
            }
            else
            {
                sb.AppendLine("<div class=\"card\"><div class=\"card-head\"><div>Assinatura e Homologação Interna do Documento</div>");
                sb.AppendLine("<span class=\"dod-badge dod-pending\">PENDENTE_HOMOLOGACAO</span></div>");
                sb.AppendLine("<div class=\"res-body\" style=\"display:flex;justify-content:space-between;align-items:center;gap:24px;flex-wrap:wrap\">");
                sb.AppendLine($"<div>Aguardando assinatura digital e parecer de DoD pelo responsável ({H(executadoPorTexto)}).</div>");
                sb.AppendLine("<div style=\"border:1px dashed #d4d4d8;border-radius:8px;padding:14px 26px;background:#fafafa;color:#71717a;font-size:12px\">Assinatura Pendente</div>");
                sb.AppendLine("</div></div>");
            }

            sb.AppendLine("</div>");
            sb.AppendLine("<script>");
            sb.AppendLine("(function(){var v=document.getElementById('vid'),dl=document.getElementById('btn-dl-video');if(!v)return;var s=v.getAttribute('src')||'';if(s.indexOf('data:video/')===0){try{var p=s.split(','),m=p[0].match(/:(.*?);/)[1],b=atob(p[1]),u=new Uint8Array(b.length);for(var i=0;i<b.length;i++)u[i]=b.charCodeAt(i);var bu=URL.createObjectURL(new Blob([u],{type:m}));v.src=bu;if(dl)dl.href=bu;}catch(e){if(dl)dl.href=s;}}})();");
            sb.AppendLine("function compartilharRelatorio(btn){var u=(location.protocol==='file:'&&btn.dataset.shareUrl)?btn.dataset.shareUrl:window.location.href;if(navigator.clipboard)navigator.clipboard.writeText(u);btn.innerText='Link copiado!';}");
            sb.AppendLine("function pularVideo(s){var v=document.getElementById('vid');if(v){v.scrollIntoView({behavior:'smooth'});v.currentTime=s;v.play();}}");
            sb.AppendLine("function filtrar(st,btn){document.querySelectorAll('.tab').forEach(b=>b.classList.remove('active'));btn.classList.add('active');document.querySelectorAll('.step-card').forEach(c=>{c.style.display=(st==='all'||c.dataset.status===st)?'block':'none';});}");
            sb.AppendLine("</script></body></html>");

            return sb.ToString();
        }

        public async Task<string?> GarantirArquivoVideoLocalAsync(int execucaoId, CancellationToken ct = default)
        {
            try
            {
                var pasta = _executor.ObterPastaEvidencias(execucaoId);
                Directory.CreateDirectory(pasta);
                var videoPath = Path.Combine(pasta, "video.webm");

                if (File.Exists(videoPath) && new FileInfo(videoPath).Length > 0)
                {
                    return videoPath;
                }

                // Restaura exclusivamente o vídeo desta própria execução a partir do backup no PostgreSQL
                var base64Banco = await _repositorio.ObterVideoBase64BackupAsync(execucaoId, ct);
                if (!string.IsNullOrWhiteSpace(base64Banco))
                {
                    var bytesBanco = Convert.FromBase64String(base64Banco);
                    if (bytesBanco.Length > 0)
                    {
                        await File.WriteAllBytesAsync(videoPath, bytesBanco, ct);
                        return videoPath;
                    }
                }

                return null;
            }
            catch
            {
                return null;
            }
        }

        private static async Task<string?> TentarLerVideoBase64DiscoAsync(string pastaEvidencias)
        {
            const long limiteBytesVideoEmbutido = 25_000_000;
            try
            {
                var videoPath = Path.Combine(pastaEvidencias, "video.webm");
                if (!File.Exists(videoPath)) return null;

                var info = new FileInfo(videoPath);
                if (info.Length is <= 0 or > limiteBytesVideoEmbutido) return null;

                var bytes = await File.ReadAllBytesAsync(videoPath);
                return Convert.ToBase64String(bytes);
            }
            catch
            {
                return null;
            }
        }

        private async Task<string?> TentarCarregarVideoDataUriAsync(int execucaoId, CancellationToken ct)
        {
            const long limiteBytesVideoEmbutido = 35_000_000;
            try
            {
                var videoPath = await GarantirArquivoVideoLocalAsync(execucaoId, ct);
                if (string.IsNullOrWhiteSpace(videoPath) || !File.Exists(videoPath)) return null;

                var info = new FileInfo(videoPath);
                if (info.Length is <= 0 or > limiteBytesVideoEmbutido) return null;

                var bytes = await File.ReadAllBytesAsync(videoPath, ct);
                return "data:video/webm;base64," + Convert.ToBase64String(bytes);
            }
            catch
            {
                return null;
            }
        }

        private static async Task<string> RenderizarEvidenciasPassoHtmlAsync(
            ItemResultadoPassoRelatorioDto passo,
            string pastaEvidencias,
            string baseNorm,
            bool incorporarOffline,
            Func<string?, string> encodeHtml,
            CancellationToken ct)
        {
            var itens = new List<(string Label, string Src, string Href)>();
            var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            async Task AdicionarAsync(string label, string? url)
            {
                if (string.IsNullOrWhiteSpace(url) || !vistos.Add(url.Trim())) return;
                var href = UrlPublicaHelper.Resolver(url, baseNorm);
                var src = href;
                if (incorporarOffline)
                {
                    var dataUri = await TentarCarregarImagemDataUriAsync(pastaEvidencias, url, ct);
                    if (!string.IsNullOrWhiteSpace(dataUri))
                    {
                        src = dataUri;
                    }
                }
                if (!string.IsNullOrWhiteSpace(src))
                {
                    itens.Add((label, src, string.IsNullOrWhiteSpace(href) ? src : href));
                }
            }

            await AdicionarAsync("Antes", passo.ScreenshotAntesUrl);
            await AdicionarAsync("Depois", passo.ScreenshotDepoisUrl);

            if (itens.Count == 0) return string.Empty;

            var sb = new StringBuilder();
            sb.AppendLine("<details class=\"step-evidences\">");
            sb.AppendLine($"<summary>Ver evidências ({itens.Count})</summary>");
            sb.AppendLine("<div class=\"step-evidences-grid\">");
            foreach (var (label, src, href) in itens)
            {
                sb.AppendLine("<figure class=\"step-shot\">");
                sb.AppendLine($"<a href=\"{encodeHtml(href)}\" target=\"_blank\" rel=\"noopener noreferrer\">");
                sb.AppendLine($"<img src=\"{encodeHtml(src)}\" alt=\"{encodeHtml($"Screenshot {label.ToLowerInvariant()} - {passo.Titulo}")}\" loading=\"lazy\"/>");
                sb.AppendLine("</a>");
                sb.AppendLine($"<figcaption>{encodeHtml(label)}</figcaption>");
                sb.AppendLine("</figure>");
            }
            sb.AppendLine("</div></details>");
            return sb.ToString();
        }

        private static async Task<string?> TentarCarregarImagemDataUriAsync(
            string pastaEvidencias,
            string urlOrFile,
            CancellationToken ct)
        {
            const long limiteBytesImagem = 5_000_000;
            try
            {
                var nomeArquivo = Path.GetFileName(urlOrFile);
                if (string.IsNullOrWhiteSpace(nomeArquivo)) return null;
                var caminho = Path.Combine(pastaEvidencias, nomeArquivo);
                if (!File.Exists(caminho)) return null;

                var info = new FileInfo(caminho);
                if (info.Length is <= 0 or > limiteBytesImagem) return null;

                var ext = Path.GetExtension(nomeArquivo).ToLowerInvariant();
                var mime = ext switch
                {
                    ".jpg" or ".jpeg" => "image/jpeg",
                    ".webp" => "image/webp",
                    _ => "image/png"
                };

                var bytes = await File.ReadAllBytesAsync(caminho, ct);
                return $"data:{mime};base64,{Convert.ToBase64String(bytes)}";
            }
            catch
            {
                return null;
            }
        }

        private string ResolverUrlAlvo(
            string? urlAlvoInformada,
            int? projetoId,
            string? prompt,
            List<PassoTesteDto>? passos)
        {
            var limpa = urlAlvoInformada?.Trim();
            if (!string.IsNullOrWhiteSpace(limpa) &&
                !limpa.Equals("string", StringComparison.OrdinalIgnoreCase) &&
                !limpa.Equals("null", StringComparison.OrdinalIgnoreCase) &&
                Uri.TryCreate(limpa, UriKind.Absolute, out var uriDireta) &&
                (uriDireta.Scheme == Uri.UriSchemeHttp || uriDireta.Scheme == Uri.UriSchemeHttps))
            {
                return limpa;
            }

            if (projetoId is > 0 && _projetoRepository != null)
            {
                try
                {
                    var proj = _projetoRepository.ObterPorId(projetoId.Value);
                    if (!string.IsNullOrWhiteSpace(proj?.UrlAlvo))
                    {
                        return proj.UrlAlvo.Trim();
                    }
                }
                catch { }
            }

            return urlAlvoInformada ?? string.Empty;
        }

        private static (string Data, string Hora, string DataHora) FormatarDataHoraCurtaBrasilia(DateTime dataUtc)
        {
            TimeZoneInfo tz;
            try
            {
                tz = TimeZoneInfo.FindSystemTimeZoneById(
                    OperatingSystem.IsWindows() ? "E. South America Standard Time" : "America/Sao_Paulo");
            }
            catch
            {
                tz = TimeZoneInfo.CreateCustomTimeZone("BRT", TimeSpan.FromHours(-3), "Brasília", "Brasília");
            }

            var utc = dataUtc.Kind == DateTimeKind.Utc ? dataUtc : DateTime.SpecifyKind(dataUtc, DateTimeKind.Utc);
            var local = TimeZoneInfo.ConvertTimeFromUtc(utc, tz);
            var dataStr = local.ToString("dd/MM/yyyy");
            var horaStr = local.ToString("HH:mm");
            return (dataStr, horaStr, $"{dataStr} às {horaStr}");
        }

        private static string FormatarDuracaoRelatorio(long duracaoMs)
        {
            var ts = TimeSpan.FromMilliseconds(Math.Max(0, duracaoMs));
            var min = (int)ts.TotalMinutes;
            var seg = ts.Seconds + (ts.Milliseconds / 1000.0);
            return $"{min:D2}:{seg.ToString("00.0", CultureInfo.InvariantCulture)}";
        }

        private static string FormatarMinutoSegundo(double totalSegundos)
        {
            var ts = TimeSpan.FromSeconds(Math.Max(0, totalSegundos));
            return $"{(int)ts.TotalMinutes}:{ts.Seconds:D2}";
        }

        private static string FormatarDataBrasiliaRelatorio(DateTime dataUtc)
        {
            TimeZoneInfo tz;
            try
            {
                tz = TimeZoneInfo.FindSystemTimeZoneById(
                    OperatingSystem.IsWindows() ? "E. South America Standard Time" : "America/Sao_Paulo");
            }
            catch
            {
                tz = TimeZoneInfo.CreateCustomTimeZone("BRT", TimeSpan.FromHours(-3), "Brasília", "Brasília");
            }

            var utc = dataUtc.Kind == DateTimeKind.Utc ? dataUtc : DateTime.SpecifyKind(dataUtc, DateTimeKind.Utc);
            var local = TimeZoneInfo.ConvertTimeFromUtc(utc, tz);
            var cultura = new CultureInfo("pt-BR");
            var mes = cultura.TextInfo.ToTitleCase(local.ToString("MMMM", cultura));
            return $"{local:dd} de {mes} {local:yyyy}, {local:HH:mm} BRT";
        }

        private static string ResumirRotuloTimeline(string? acao, string? titulo, int numero)
        {
            if (!string.IsNullOrWhiteSpace(acao))
            {
                var a = acao.Trim().ToLowerInvariant();
                if (a.Contains("naveg")) return "Navegação";
                if (a.Contains("preench") || a.Contains("digit")) return "Formulário";
                if (a.Contains("clic")) return "Clique";
                if (a.Contains("selecion")) return "Seleção";
            }

            if (!string.IsNullOrWhiteSpace(titulo))
            {
                var palavras = titulo.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                return string.Join(' ', palavras.Take(2));
            }

            return $"Passo {numero}";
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

        private async Task ValidarSegurancaSiteAsync(
            string? urlAlvo,
            string? contexto,
            List<PassoTesteDto>? passos,
            CancellationToken ct)
        {
            if (_segurancaSite == null) return;

            var extras = passos?
                .SelectMany(p => new[] { p.Alvo, p.DadosTeste, p.Descricao, p.Titulo })
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => s!)
                .ToList();

            await _segurancaSite.ValidarSiteAntesDeAcessarAsync(urlAlvo, contexto, extras, ct);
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

        private static bool EhExecucaoAtiva(string? status) =>
            string.Equals(status, "Executando", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(status, "Pendente", StringComparison.OrdinalIgnoreCase);

        private bool TemExecucaoAoVivo(int? projetoId, EscopoAcessoUsuario? escopo, Guid? executadoPorId) =>
            _store.ListarSnapshots().Any(live =>
                EhExecucaoAtiva(live.StatusGeral) &&
                (!projetoId.HasValue || projetoId.Value <= 0 || live.ProjetoId == projetoId.Value) &&
                SnapshotCorrespondeEscopo(live, escopo, executadoPorId));

        private static Task InvalidarCachesExecucaoAsync(IAppCacheService? cache, bool incluirPlanos)
        {
            if (cache == null)
            {
                return Task.CompletedTask;
            }

            return incluirPlanos
                ? cache.InvalidateNamespaceAsync(
                    CacheNamespaces.Dashboard,
                    CacheNamespaces.Execucoes,
                    CacheNamespaces.Historico,
                    CacheNamespaces.Relatorios,
                    CacheNamespaces.Planos,
                    CacheNamespaces.Projetos)
                : cache.InvalidateNamespaceAsync(
                    CacheNamespaces.Dashboard,
                    CacheNamespaces.Execucoes,
                    CacheNamespaces.Historico,
                    CacheNamespaces.Relatorios);
        }
    }
}
