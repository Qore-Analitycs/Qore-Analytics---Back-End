using QoreAnalytics.DTOs.DashboardDto;
using QoreAnalytics.DTOs.PlaywrightDto;
using QoreAnalytics.Enums;
using QoreAnalytics.Interfaces;
using System.Globalization;
using System.Text.Json;

namespace QoreAnalytics.Applications.Services
{
    /// <summary>
    /// Agrega dados reais de execuções, latência de passos, planos e ambientes no Painel de Monitoramento.
    /// </summary>
    public class DashboardService
    {
        private static readonly (string Rotulo, int HoraInicio, int HoraFim)[] FaixasHorarias =
        {
            ("00:00", 0, 3),
            ("04:00", 4, 7),
            ("08:00", 8, 11),
            ("12:00", 12, 15),
            ("16:00", 16, 19),
            ("20:00", 20, 22),
            ("23:59", 23, 23)
        };

        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly IDashboardRepository _repositorio;
        private readonly ExecucaoAoVivoStore _store;

        public DashboardService(
            IDashboardRepository repositorio,
            ExecucaoAoVivoStore store)
        {
            _repositorio = repositorio;
            _store = store;
        }

        public async Task<PainelMonitoramentoDto> ObterPainelMonitoramentoAsync(
            int? projetoId = null,
            int? empresaId = null,
            int dias = 30,
            string? statusExecucoes = null,
            int limiteRecentes = 6,
            CancellationToken ct = default)
        {
            var janelaDias = Math.Clamp(dias, 1, 365);
            var limite = Math.Clamp(limiteRecentes, 1, 50);
            var agoraUtc = DateTime.UtcNow;
            var inicioJanelaUtc = agoraUtc.AddDays(-janelaDias);

            var snapshotBanco = await _repositorio.ObterDadosAsync(projetoId, empresaId, inicioJanelaUtc, ct);
            var tzBrasilia = ObterFusoBrasilia();

            // Mescla execuções do PostgreSQL com execuções em andamento no store em memória
            var execucoesUnificadas = MesclarExecucoesComLive(
                snapshotBanco.Execucoes,
                _store.ListarSnapshots(),
                projetoId,
                inicioJanelaUtc);

            var modosPorExecucao = ExtrairModosExecucao(snapshotBanco.LogsModo);

            var historico = MontarHistoricoELatencia(execucoesUnificadas, snapshotBanco.PassosExecutados, tzBrasilia);
            var distribuicao = MontarDistribuicaoPorTipo(execucoesUnificadas, snapshotBanco.Planos, snapshotBanco.PassosExecutados, modosPorExecucao);
            var recentes = MontarExecucoesRecentes(execucoesUnificadas, modosPorExecucao, statusExecucoes, limite, agoraUtc);
            var ambientes = MontarAmbientesMonitorados(snapshotBanco.Projetos, snapshotBanco.Planos, execucoesUnificadas, snapshotBanco.PassosExecutados);

            return new PainelMonitoramentoDto
            {
                Titulo = "Painel de Monitoramento",
                AtualizadoEm = agoraUtc,
                JanelaDias = janelaDias,
                ProjetoIdFiltro = projetoId is > 0 ? projetoId : null,
                EmpresaIdFiltro = empresaId is > 0 ? empresaId : null,
                HistoricoExecucoesLatencia = historico,
                DistribuicaoPorTipo = distribuicao,
                ExecucoesRecentes = recentes,
                AmbientesMonitorados = ambientes
            };
        }

        private List<ExecucaoConsolidada> MesclarExecucoesComLive(
            List<ExecucaoDashboardRegistro> banco,
            List<RelatorioExecucaoMcpDto> liveSnapshots,
            int? projetoId,
            DateTime inicioJanelaUtc)
        {
            var porId = new Dictionary<int, ExecucaoConsolidada>();

            foreach (var e in banco)
            {
                var snap = DeserializarLogsBrutos(e.LogsBrutos);
                var totalPassos = e.TotalPassos ?? (short)(e.PassosAprovados + e.PassosFalhos + e.PassosAutoCurados + e.PassosIgnorados);
                var duracaoMs = snap?.DuracaoTotalMs is > 0
                    ? snap.DuracaoTotalMs
                    : (e.FinalizadoEm.HasValue ? Math.Max(0L, (long)(e.FinalizadoEm.Value - e.IniciadoEm).TotalMilliseconds) : 0L);

                porId[e.Id] = new ExecucaoConsolidada
                {
                    ExecucaoId = e.Id,
                    PlanoTesteId = e.PlanoTesteId,
                    ProjetoId = e.ProjetoId,
                    ProjetoNome = e.ProjetoNome,
                    Titulo = !string.IsNullOrWhiteSpace(e.Titulo)
                        ? e.Titulo
                        : (!string.IsNullOrWhiteSpace(snap?.Titulo) ? snap.Titulo : $"Execução E2E #{e.Id}"),
                    UrlAlvo = !string.IsNullOrWhiteSpace(e.UrlAlvo)
                        ? e.UrlAlvo
                        : (snap?.UrlAlvo ?? string.Empty),
                    HasCommit = e.CommitGitId.HasValue || !string.IsNullOrWhiteSpace(snap?.CommitInfo?.HashCommit),
                    HashCommit = !string.IsNullOrWhiteSpace(e.HashCommit) ? e.HashCommit : snap?.CommitInfo?.HashCommit,
                    StatusExecucao = e.StatusExecucao,
                    StatusDod = e.StatusDod,
                    PassosAprovados = e.PassosAprovados,
                    PassosFalhos = e.PassosFalhos,
                    TotalPassos = totalPassos,
                    DuracaoMs = duracaoMs,
                    IniciadoEm = e.IniciadoEm,
                    FinalizadoEm = e.FinalizadoEm
                };
            }

            foreach (var live in liveSnapshots)
            {
                if (live.IniciadoEm < inicioJanelaUtc) continue;
                if (projetoId is > 0 && live.ProjetoId != projetoId.Value) continue;

                var jaExiste = porId.TryGetValue(live.ExecucaoId, out var existente);
                var emAndamento = string.Equals(live.StatusGeral, "Executando", StringComparison.OrdinalIgnoreCase) ||
                                  string.Equals(live.StatusGeral, "Pendente", StringComparison.OrdinalIgnoreCase);

                if (!jaExiste || emAndamento)
                {
                    var statusExec = live.StatusGeral switch
                    {
                        "Executando" => TpStatusExecucao.EXECUTANDO,
                        "Pendente" => TpStatusExecucao.PENDENTE,
                        "Falho" => TpStatusExecucao.FALHO,
                        _ => TpStatusExecucao.APROVADO
                    };

                    var aprovados = (short)(live.PassosAprovados > 0 ? live.PassosAprovados : live.Passos.Count(p => p.Status == "Aprovado"));
                    var falhos = (short)(live.PassosFalhos > 0 ? live.PassosFalhos : live.Passos.Count(p => p.Status == "Falho"));
                    var total = live.TotalPassos > 0 ? live.TotalPassos : live.Passos.Count;

                    porId[live.ExecucaoId] = new ExecucaoConsolidada
                    {
                        ExecucaoId = live.ExecucaoId,
                        PlanoTesteId = live.PlanoTesteId ?? existente?.PlanoTesteId,
                        ProjetoId = live.ProjetoId ?? existente?.ProjetoId,
                        ProjetoNome = live.ProjetoNome ?? existente?.ProjetoNome,
                        Titulo = !string.IsNullOrWhiteSpace(live.Titulo) ? live.Titulo : (existente?.Titulo ?? $"Execução E2E #{live.ExecucaoId}"),
                        UrlAlvo = !string.IsNullOrWhiteSpace(live.UrlAlvo) ? live.UrlAlvo : (existente?.UrlAlvo ?? string.Empty),
                        HasCommit = (existente?.HasCommit ?? false) || !string.IsNullOrWhiteSpace(live.CommitInfo?.HashCommit),
                        HashCommit = existente?.HashCommit ?? live.CommitInfo?.HashCommit,
                        StatusExecucao = statusExec,
                        StatusDod = existente?.StatusDod ?? TpStatusDod.PENDENTE,
                        PassosAprovados = aprovados,
                        PassosFalhos = falhos,
                        TotalPassos = total,
                        DuracaoMs = live.DuracaoTotalMs > 0
                            ? live.DuracaoTotalMs
                            : Math.Max(0L, (long)(DateTime.UtcNow - live.IniciadoEm).TotalMilliseconds),
                        IniciadoEm = live.IniciadoEm,
                        FinalizadoEm = live.FinalizadoEm
                    };
                }
            }

            return porId.Values.OrderByDescending(e => e.IniciadoEm).ToList();
        }

        private static HistoricoExecucoesLatenciaDto MontarHistoricoELatencia(
            List<ExecucaoConsolidada> execucoes,
            List<PassoLatenciaDashboardRegistro> passos,
            TimeZoneInfo tzBrasilia)
        {
            var execucoesPorId = execucoes.ToDictionary(e => e.ExecucaoId);
            var latenciasPorExecucao = passos
                .GroupBy(p => p.ExecucaoTesteId)
                .ToDictionary(g => g.Key, g => g.Where(x => x.DuracaoMs > 0).Select(x => (double)x.DuracaoMs).ToList());

            var todasLatenciasMs = passos
                .Where(p => p.DuracaoMs > 0)
                .Select(p => (double)p.DuracaoMs)
                .ToList();

            if (todasLatenciasMs.Count == 0)
            {
                todasLatenciasMs = execucoes
                    .Where(e => e.DuracaoMs > 0)
                    .Select(e => (double)e.DuracaoMs)
                    .ToList();
            }

            var p90Geral = Math.Round(CalcularPercentil(todasLatenciasMs, 0.90), 0);
            var pontos = new List<PontoHistoricoHorarioDto>(FaixasHorarias.Length);
            double maxThroughputRpm = 0;

            foreach (var (rotulo, horaInicio, horaFim) in FaixasHorarias)
            {
                var naFaixa = execucoes
                    .Where(e =>
                    {
                        var horaLocal = TimeZoneInfo.ConvertTimeFromUtc(NormalizarUtc(e.IniciadoEm), tzBrasilia).Hour;
                        return horaLocal >= horaInicio && horaLocal <= horaFim;
                    })
                    .ToList();

                var ok = naFaixa.Count(e => e.StatusExecucao is TpStatusExecucao.APROVADO or TpStatusExecucao.ISENTO_NAO_CODIGO);
                var falhas = naFaixa.Count(e => e.StatusExecucao is TpStatusExecucao.FALHO or TpStatusExecucao.ABORTADO_TIMEOUT);
                var volumePassos = naFaixa.Sum(e => e.TotalPassos);

                var latenciasFaixa = naFaixa
                    .SelectMany(e => latenciasPorExecucao.TryGetValue(e.ExecucaoId, out var l) && l.Count > 0
                        ? l
                        : (e.DuracaoMs > 0 ? new List<double> { e.DuracaoMs } : new List<double>()))
                    .ToList();

                var p90Faixa = Math.Round(CalcularPercentil(latenciasFaixa, 0.90), 0);

                // Capacidade aferida em passos/ações por minuto durante execuções da faixa
                foreach (var exec in naFaixa)
                {
                    if (exec.DuracaoMs > 0 && exec.TotalPassos > 0)
                    {
                        var rpm = exec.TotalPassos / (exec.DuracaoMs / 60000.0);
                        if (rpm > maxThroughputRpm) maxThroughputRpm = rpm;
                    }
                }

                pontos.Add(new PontoHistoricoHorarioDto
                {
                    Horario = rotulo,
                    ExecucoesBemSucedidas = ok,
                    FalhasTimeouts = falhas,
                    TotalExecucoes = naFaixa.Count,
                    VolumePassos = volumePassos,
                    LatenciaP90Ms = p90Faixa
                });
            }

            var totalOk = execucoes.Count(e => e.StatusExecucao is TpStatusExecucao.APROVADO or TpStatusExecucao.ISENTO_NAO_CODIGO);
            var totalFalhas = execucoes.Count(e => e.StatusExecucao is TpStatusExecucao.FALHO or TpStatusExecucao.ABORTADO_TIMEOUT);
            var totalAbortados = execucoes.Count(e => e.StatusExecucao == TpStatusExecucao.ABORTADO_TIMEOUT);
            var totalGeral = execucoes.Count;
            var taxaDescarte = totalGeral > 0
                ? Math.Round(totalAbortados * 100.0 / totalGeral, 3)
                : 0.0;

            var culturaPtBr = new CultureInfo("pt-BR");
            return new HistoricoExecucoesLatenciaDto
            {
                ExecucoesBemSucedidas = totalOk,
                FalhasTimeouts = totalFalhas,
                TotalPassosExecutados = passos.Count > 0 ? passos.Count : execucoes.Sum(e => e.TotalPassos),
                LatenciaMediaP90Ms = p90Geral,
                LatenciaMediaP90Texto = $"{p90Geral.ToString("N0", culturaPtBr)} ms",
                CapacidadeMaximaAferidaRpm = Math.Round(maxThroughputRpm, 1),
                CapacidadeMaximaAferidaTexto = $"{Math.Round(maxThroughputRpm, 1).ToString("0.#", culturaPtBr)} req/min",
                TaxaDescartePercentual = taxaDescarte,
                TaxaDescarteTexto = $"{taxaDescarte.ToString("0.###", culturaPtBr)}%",
                Pontos = pontos
            };
        }

        private static DistribuicaoPorTipoDto MontarDistribuicaoPorTipo(
            List<ExecucaoConsolidada> execucoes,
            List<PlanoDashboardRegistro> planos,
            List<PassoLatenciaDashboardRegistro> passos,
            Dictionary<int, string> modosPorExecucao)
        {
            var planosPorId = planos.ToDictionary(p => p.Id);

            int automatizados = 0;
            int manuais = 0;
            int aplicacaoCompleta = 0;
            int porCommit = 0;

            foreach (var e in execucoes)
            {
                modosPorExecucao.TryGetValue(e.ExecucaoId, out var modo);
                var ehRegressao = e.PlanoTesteId.HasValue &&
                                  planosPorId.TryGetValue(e.PlanoTesteId.Value, out var planoRef) &&
                                  planoRef.PossuiTipoRegressao;

                if (e.HasCommit)
                {
                    porCommit++;
                }
                else if (string.Equals(modo, "executar-completo", StringComparison.OrdinalIgnoreCase) || ehRegressao)
                {
                    aplicacaoCompleta++;
                }
                else
                {
                    automatizados++;
                }
            }

            // Planos salvos manualmente ainda sem execução automática contabilizam como Testes Manuais
            manuais = planos.Count(p => !p.PossuiExecucao);

            var total = automatizados + manuais + aplicacaoCompleta + porCommit;
            var percentuais = DistribuirPercentuaisExatos(new[] { automatizados, manuais, aplicacaoCompleta, porCommit });

            int cobertura;
            if (planos.Count > 0)
            {
                var planosExecutados = planos.Count(p => p.PossuiExecucao);
                cobertura = (int)Math.Round(planosExecutados * 100.0 / planos.Count);
            }
            else if (execucoes.Count > 0)
            {
                var totalPassos = execucoes.Sum(e => e.TotalPassos);
                var totalAprovados = execucoes.Sum(e => e.PassosAprovados);
                cobertura = totalPassos > 0 ? (int)Math.Round(totalAprovados * 100.0 / totalPassos) : 0;
            }
            else
            {
                cobertura = 0;
            }

            return new DistribuicaoPorTipoDto
            {
                CoberturaPercentual = Math.Clamp(cobertura, 0, 100),
                TotalItens = total,
                Itens = new List<ItemDistribuicaoTipoDto>
                {
                    new() { Tipo = "Testes Automatizados", Quantidade = automatizados, Percentual = percentuais[0], Cor = "#f97316" },
                    new() { Tipo = "Testes Manuais", Quantidade = manuais, Percentual = percentuais[1], Cor = "#2563eb" },
                    new() { Tipo = "Testes de Aplicação Completa", Quantidade = aplicacaoCompleta, Percentual = percentuais[2], Cor = "#7c3aed" },
                    new() { Tipo = "Testes Por Commit", Quantidade = porCommit, Percentual = percentuais[3], Cor = "#1e293b" }
                }
            };
        }

        private static ExecucoesRecentesPainelDto MontarExecucoesRecentes(
            List<ExecucaoConsolidada> execucoes,
            Dictionary<int, string> modosPorExecucao,
            string? statusFiltro,
            int limite,
            DateTime agoraUtc)
        {
            var aprovadas = execucoes.Count(e => e.StatusExecucao is TpStatusExecucao.APROVADO or TpStatusExecucao.ISENTO_NAO_CODIGO);
            var comFalha = execucoes.Count(e => e.StatusExecucao is TpStatusExecucao.FALHO or TpStatusExecucao.ABORTADO_TIMEOUT);
            var emExecucao = execucoes.Count(e => e.StatusExecucao is TpStatusExecucao.EXECUTANDO or TpStatusExecucao.PENDENTE);

            IEnumerable<ExecucaoConsolidada> filtradas = execucoes;
            var filtroNorm = (statusFiltro ?? string.Empty).Trim().ToLowerInvariant();
            if (filtroNorm is "aprovada" or "aprovadas" or "aprovado")
            {
                filtradas = filtradas.Where(e => e.StatusExecucao is TpStatusExecucao.APROVADO or TpStatusExecucao.ISENTO_NAO_CODIGO);
            }
            else if (filtroNorm is "falha" or "falhas" or "com falha" or "comfalha" or "falhou")
            {
                filtradas = filtradas.Where(e => e.StatusExecucao is TpStatusExecucao.FALHO or TpStatusExecucao.ABORTADO_TIMEOUT);
            }
            else if (filtroNorm is "executando" or "em execucao" or "em execução")
            {
                filtradas = filtradas.Where(e => e.StatusExecucao is TpStatusExecucao.EXECUTANDO or TpStatusExecucao.PENDENTE);
            }

            var recentesLista = filtradas
                .Take(limite)
                .Select(e =>
                {
                    modosPorExecucao.TryGetValue(e.ExecucaoId, out var modo);
                    var tipoLabel = e.HasCommit
                        ? "Testes por commit"
                        : (string.Equals(modo, "executar-completo", StringComparison.OrdinalIgnoreCase)
                            ? "Testes E2E"
                            : "Testes automatizados");

                    var buildRef = !string.IsNullOrWhiteSpace(e.HashCommit)
                        ? $"commit #{e.HashCommit[..Math.Min(7, e.HashCommit.Length)]}"
                        : $"execução #{e.ExecucaoId}";

                    var statusUi = e.StatusExecucao switch
                    {
                        TpStatusExecucao.APROVADO or TpStatusExecucao.ISENTO_NAO_CODIGO => "Aprovada",
                        TpStatusExecucao.EXECUTANDO => "Em execução",
                        TpStatusExecucao.PENDENTE => "Pendente",
                        _ => "Falhou"
                    };

                    var total = e.TotalPassos > 0 ? e.TotalPassos : (e.PassosAprovados + e.PassosFalhos);
                    return new ItemExecucaoRecenteDashboardDto
                    {
                        ExecucaoId = e.ExecucaoId,
                        PlanoTesteId = e.PlanoTesteId,
                        ProjetoId = e.ProjetoId,
                        ProjetoNome = e.ProjetoNome,
                        Suite = e.Titulo,
                        Tipo = tipoLabel,
                        BuildReferencia = buildRef,
                        Subtitulo = $"{tipoLabel} • {buildRef}",
                        Status = statusUi,
                        StatusCodigo = e.StatusExecucao.ToString(),
                        TestesAprovados = e.PassosAprovados,
                        TestesTotal = total,
                        TestesTexto = $"{e.PassosAprovados}/{total}",
                        DuracaoMs = e.DuracaoMs,
                        DuracaoFormatada = FormatarDuracaoMinutosSegundos(e.DuracaoMs),
                        IniciadoEm = e.IniciadoEm,
                        InicioRelativo = FormatarTempoRelativo(e.IniciadoEm, agoraUtc),
                        UrlAlvo = e.UrlAlvo,
                        RelatorioUrl = $"/api/Playwright/execucoes/{e.ExecucaoId}/relatorio"
                    };
                })
                .ToList();

            var ultimaAtualizacao = execucoes.Count > 0
                ? $"atualizado {FormatarTempoRelativo(execucoes[0].IniciadoEm, agoraUtc)}"
                : "sem execuções recentes";

            return new ExecucoesRecentesPainelDto
            {
                Subtitulo = $"Últimas {limite} execuções dos pipelines de teste ({ultimaAtualizacao})",
                AtualizadoTexto = ultimaAtualizacao,
                Contadores = new ContadoresExecucoesRecentesDto
                {
                    Todas = execucoes.Count,
                    Aprovadas = aprovadas,
                    ComFalha = comFalha,
                    EmExecucao = emExecucao
                },
                Itens = recentesLista
            };
        }

        private static AmbientesMonitoradosPainelDto MontarAmbientesMonitorados(
            List<ProjetoDashboardRegistro> projetos,
            List<PlanoDashboardRegistro> planos,
            List<ExecucaoConsolidada> execucoes,
            List<PassoLatenciaDashboardRegistro> passos)
        {
            var latenciaMediaPorExecucao = passos
                .Where(p => p.DuracaoMs > 0)
                .GroupBy(p => p.ExecucaoTesteId)
                .ToDictionary(g => g.Key, g => g.Average(x => x.DuracaoMs));

            var ambientes = new List<AmbienteMonitoradoDto>();

            foreach (var proj in projetos.Where(p => p.Ativo))
            {
                var planosProjeto = planos.Where(p => p.ProjetoId == proj.Id).ToList();
                var execsProjeto = execucoes.Where(e => e.ProjetoId == proj.Id).ToList();

                var urlMaisRecente = execsProjeto
                    .Select(e => e.UrlAlvo)
                    .FirstOrDefault(u => !string.IsNullOrWhiteSpace(u))
                    ?? planosProjeto.Select(p => p.UrlAlvo).FirstOrDefault(u => !string.IsNullOrWhiteSpace(u))
                    ?? proj.UrlAlvo;

                var totalPassos = execsProjeto.Sum(e => e.TotalPassos);
                var totalAprovados = execsProjeto.Sum(e => e.PassosAprovados);
                var alertas = execsProjeto.Count(e => e.StatusExecucao is TpStatusExecucao.FALHO or TpStatusExecucao.ABORTADO_TIMEOUT ||
                                                      e.StatusDod is TpStatusDod.IMPEDITIVO_BLOCKER or TpStatusDod.REPROVADO_POR_QA);

                var latenciasProjeto = execsProjeto
                    .Select(e => latenciaMediaPorExecucao.TryGetValue(e.ExecucaoId, out var med) ? med : (double)e.DuracaoMs)
                    .Where(ms => ms > 0)
                    .ToList();

                var latenciaMedia = latenciasProjeto.Count > 0 ? (long)Math.Round(latenciasProjeto.Average()) : 0L;
                var emExecucao = execsProjeto.Any(e => e.StatusExecucao == TpStatusExecucao.EXECUTANDO);

                var detalhe = execsProjeto.Count > 0
                    ? $"{totalPassos} validações • {execsProjeto.Count} execuções"
                    : $"{planosProjeto.Count} planos • {proj.TotalRepositoriosAtivos} repositório(s)";

                ambientes.Add(CriarItemAmbiente(
                    proj.Id,
                    !string.IsNullOrWhiteSpace(proj.EmpresaNome) ? $"{proj.Nome} - {proj.EmpresaNome}" : proj.Nome,
                    proj.EmpresaNome,
                    urlMaisRecente,
                    planosProjeto.Count,
                    execsProjeto,
                    totalPassos,
                    totalAprovados,
                    alertas,
                    latenciaMedia,
                    emExecucao,
                    detalhe));
            }

            // Inclui alvos avulsos executados sem projeto vinculado (se existirem)
            var gruposAvulsos = execucoes
                .Where(e => !e.ProjetoId.HasValue && !string.IsNullOrWhiteSpace(e.UrlAlvo))
                .GroupBy(e => ExtrairHostOuUrl(e.UrlAlvo), StringComparer.OrdinalIgnoreCase);

            foreach (var grupo in gruposAvulsos)
            {
                var execsGrupo = grupo.ToList();
                var totalPassos = execsGrupo.Sum(e => e.TotalPassos);
                var totalAprovados = execsGrupo.Sum(e => e.PassosAprovados);
                var alertas = execsGrupo.Count(e => e.StatusExecucao is TpStatusExecucao.FALHO or TpStatusExecucao.ABORTADO_TIMEOUT ||
                                                    e.StatusDod is TpStatusDod.IMPEDITIVO_BLOCKER or TpStatusDod.REPROVADO_POR_QA);
                var latenciasGrupo = execsGrupo
                    .Select(e => latenciaMediaPorExecucao.TryGetValue(e.ExecucaoId, out var med) ? med : (double)e.DuracaoMs)
                    .Where(ms => ms > 0)
                    .ToList();
                var latenciaMedia = latenciasGrupo.Count > 0 ? (long)Math.Round(latenciasGrupo.Average()) : 0L;
                var emExecucao = execsGrupo.Any(e => e.StatusExecucao == TpStatusExecucao.EXECUTANDO);

                ambientes.Add(CriarItemAmbiente(
                    0,
                    grupo.Key,
                    null,
                    execsGrupo.First().UrlAlvo,
                    0,
                    execsGrupo,
                    totalPassos,
                    totalAprovados,
                    alertas,
                    latenciaMedia,
                    emExecucao,
                    $"{totalPassos} validações • {execsGrupo.Count} execuções"));
            }

            var ordenados = ambientes
                .OrderByDescending(a => a.UltimaExecucaoEm ?? DateTime.MinValue)
                .ThenBy(a => a.Id)
                .ToList();

            return new AmbientesMonitoradosPainelDto
            {
                TotalAmbientes = ordenados.Count,
                Itens = ordenados
            };
        }

        private static AmbienteMonitoradoDto CriarItemAmbiente(
            int id,
            string nome,
            string? empresaNome,
            string? urlAlvo,
            int totalPlanos,
            List<ExecucaoConsolidada> execucoes,
            int totalPassos,
            int totalAprovados,
            int alertas,
            long latenciaMedia,
            bool emExecucao,
            string detalhe)
        {
            double saude;
            string badgeStatus;
            string nivelSaude;

            if (execucoes.Count == 0)
            {
                saude = 100.0;
                badgeStatus = "Operacional";
                nivelSaude = "azul";
            }
            else
            {
                saude = totalPassos > 0
                    ? Math.Round(totalAprovados * 100.0 / totalPassos, 1)
                    : (alertas == 0 ? 100.0 : Math.Round((execucoes.Count - alertas) * 100.0 / execucoes.Count, 1));

                if (emExecucao)
                {
                    badgeStatus = "Operacional";
                    nivelSaude = "azul";
                }
                else if (saude >= 99.9 && alertas == 0)
                {
                    badgeStatus = "100% Saudável";
                    nivelSaude = "verde";
                }
                else if (saude >= 80.0)
                {
                    badgeStatus = $"{saude.ToString("0.#", CultureInfo.InvariantCulture)}% Saudável";
                    nivelSaude = "laranja";
                }
                else
                {
                    badgeStatus = $"{saude.ToString("0.#", CultureInfo.InvariantCulture)}% Crítico";
                    nivelSaude = "vermelho";
                }
            }

            var metricaSecundaria = alertas > 0
                ? $"{alertas} alerta(s) • latência: {latenciaMedia}ms"
                : $"latência: {latenciaMedia}ms";

            return new AmbienteMonitoradoDto
            {
                Id = id,
                Nome = nome,
                EmpresaNome = empresaNome,
                UrlAlvo = urlAlvo,
                TotalPlanos = totalPlanos,
                TotalExecucoes = execucoes.Count,
                TotalPassosExecutados = totalPassos,
                Detalhe = detalhe,
                SaudePercentual = saude,
                BadgeStatus = badgeStatus,
                NivelSaude = nivelSaude,
                LatenciaMediaMs = latenciaMedia,
                AlertasAbertos = alertas,
                MetricaSecundaria = metricaSecundaria,
                UltimaExecucaoEm = execucoes.FirstOrDefault()?.IniciadoEm
            };
        }

        private static string ExtrairHostOuUrl(string url)
        {
            return Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) && !string.IsNullOrWhiteSpace(uri.Host)
                ? uri.Host
                : url.Trim();
        }

        private static Dictionary<int, string> ExtrairModosExecucao(List<LogModoDashboardRegistro> logs)
        {
            var modos = new Dictionary<int, string>();
            foreach (var log in logs)
            {
                if (!string.Equals(log.NomeAcao, "EXECUTAR_TESTE", StringComparison.OrdinalIgnoreCase) ||
                    string.IsNullOrWhiteSpace(log.DadosDetalhesJson))
                {
                    continue;
                }

                try
                {
                    using var doc = JsonDocument.Parse(log.DadosDetalhesJson);
                    var root = doc.RootElement;
                    if (root.TryGetProperty("execucaoId", out var idEl) &&
                        idEl.TryGetInt32(out var execId) &&
                        root.TryGetProperty("modo", out var modoEl) &&
                        modoEl.ValueKind == JsonValueKind.String)
                    {
                        var modo = modoEl.GetString();
                        if (!string.IsNullOrWhiteSpace(modo))
                        {
                            modos[execId] = modo;
                        }
                    }
                }
                catch
                {
                    // Ignora log com JSON legado inválido
                }
            }

            return modos;
        }

        private static int[] DistribuirPercentuaisExatos(int[] quantidades)
        {
            var resultado = new int[quantidades.Length];
            var total = quantidades.Sum();
            if (total <= 0) return resultado;

            var restos = new double[quantidades.Length];
            var somaPiso = 0;

            for (var i = 0; i < quantidades.Length; i++)
            {
                var exato = quantidades[i] * 100.0 / total;
                resultado[i] = (int)Math.Floor(exato);
                restos[i] = exato - resultado[i];
                somaPiso += resultado[i];
            }

            var faltando = 100 - somaPiso;
            foreach (var idx in Enumerable.Range(0, quantidades.Length).OrderByDescending(i => restos[i]))
            {
                if (faltando <= 0) break;
                if (quantidades[idx] == 0) continue;
                resultado[idx]++;
                faltando--;
            }

            return resultado;
        }

        private static double CalcularPercentil(List<double> valores, double percentil)
        {
            if (valores.Count == 0) return 0;
            var ordenados = valores.OrderBy(v => v).ToList();
            if (ordenados.Count == 1) return ordenados[0];

            var pos = percentil * (ordenados.Count - 1);
            var baixo = (int)Math.Floor(pos);
            var alto = (int)Math.Ceiling(pos);
            if (baixo == alto) return ordenados[baixo];

            var fracao = pos - baixo;
            return ordenados[baixo] + (ordenados[alto] - ordenados[baixo]) * fracao;
        }

        private static string FormatarDuracaoMinutosSegundos(long duracaoMs)
        {
            var ts = TimeSpan.FromMilliseconds(Math.Max(0, duracaoMs));
            var totalMin = (int)ts.TotalMinutes;
            return $"{totalMin}m {ts.Seconds:D2}s";
        }

        private static string FormatarTempoRelativo(DateTime dataUtc, DateTime agoraUtc)
        {
            var diff = agoraUtc - NormalizarUtc(dataUtc);
            if (diff.TotalSeconds < 60) return "agora";
            if (diff.TotalMinutes < 60) return $"há {(int)diff.TotalMinutes} min";
            if (diff.TotalHours < 24) return $"há {(int)diff.TotalHours} h";
            var dias = (int)diff.TotalDays;
            return dias == 1 ? "há 1 dia" : $"há {dias} dias";
        }

        private static DateTime NormalizarUtc(DateTime dt) =>
            dt.Kind == DateTimeKind.Utc ? dt : DateTime.SpecifyKind(dt, DateTimeKind.Utc);

        private static TimeZoneInfo ObterFusoBrasilia()
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(
                    OperatingSystem.IsWindows() ? "E. South America Standard Time" : "America/Sao_Paulo");
            }
            catch
            {
                return TimeZoneInfo.CreateCustomTimeZone("BRT", TimeSpan.FromHours(-3), "Brasília", "Brasília");
            }
        }

        private static LogsBrutosParcialJson? DeserializarLogsBrutos(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try
            {
                return JsonSerializer.Deserialize<LogsBrutosParcialJson>(json, JsonOpts);
            }
            catch
            {
                return null;
            }
        }

        private sealed class ExecucaoConsolidada
        {
            public int ExecucaoId { get; set; }
            public int? PlanoTesteId { get; set; }
            public int? ProjetoId { get; set; }
            public string? ProjetoNome { get; set; }
            public string Titulo { get; set; } = string.Empty;
            public string UrlAlvo { get; set; } = string.Empty;
            public bool HasCommit { get; set; }
            public string? HashCommit { get; set; }
            public TpStatusExecucao StatusExecucao { get; set; }
            public TpStatusDod StatusDod { get; set; }
            public short PassosAprovados { get; set; }
            public short PassosFalhos { get; set; }
            public int TotalPassos { get; set; }
            public long DuracaoMs { get; set; }
            public DateTime IniciadoEm { get; set; }
            public DateTime? FinalizadoEm { get; set; }
        }

        private sealed class LogsBrutosParcialJson
        {
            public string? Titulo { get; set; }
            public string? UrlAlvo { get; set; }
            public long DuracaoTotalMs { get; set; }
            public GitHubCommitResumoJson? CommitInfo { get; set; }
        }

        private sealed class GitHubCommitResumoJson
        {
            public string? HashCommit { get; set; }
        }
    }
}
