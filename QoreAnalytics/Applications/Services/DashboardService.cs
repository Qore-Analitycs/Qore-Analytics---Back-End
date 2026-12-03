using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using QoreAnalytics.DTOs.DashboardDto;
using QoreAnalytics.DTOs.PlaywrightDto;
using QoreAnalytics.Enums;
using QoreAnalytics.Interfaces;

namespace QoreAnalytics.Applications.Services
{
    /// <summary>
    /// Agrega histórico de execuções/latência e execuções recentes respeitando o escopo DEV/QA/ADMIN.
    /// </summary>
    public class DashboardService
    {
        private static readonly int[] OpcoesPeriodoPadrao = { 30, 20, 15, 7 };

        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly IDashboardRepository _repositorio;
        private readonly ExecucaoAoVivoStore _store;
        private readonly IAppCacheService? _cache;

        public DashboardService(
            IDashboardRepository repositorio,
            ExecucaoAoVivoStore store,
            IAppCacheService? cache = null)
        {
            _repositorio = repositorio;
            _store = store;
            _cache = cache;
        }

        public async Task<PainelMonitoramentoDto> ObterPainelMonitoramentoAsync(
            FiltroProjetosResolvido filtro,
            int? empresaId = null,
            int dias = 30,
            string? statusExecucoes = null,
            int limiteRecentes = 6,
            CancellationToken ct = default)
        {
            var janelaDias = NormalizarJanelaDias(dias);
            var empresaFiltro = empresaId is > 0 ? empresaId : null;
            var limiteEfetivo = Math.Clamp(limiteRecentes, 1, 50);

            if (_cache == null || TemExecucaoAoVivoNoEscopo(filtro))
            {
                return await MontarPainelMonitoramentoAsync(filtro, empresaFiltro, janelaDias, statusExecucoes, limiteEfetivo, ct);
            }

            var cacheKey = CacheKeyBuilder.Build(
                "painel",
                CacheKeyBuilder.BuildScope(filtro.Escopo),
                filtro.ProjetoIdSolicitado,
                empresaFiltro,
                janelaDias,
                statusExecucoes,
                limiteEfetivo);

            return await _cache.GetOrCreateAsync(
                CacheNamespaces.Dashboard,
                cacheKey,
                token => MontarPainelMonitoramentoAsync(filtro, empresaFiltro, janelaDias, statusExecucoes, limiteEfetivo, token),
                shouldCache: _ => !TemExecucaoAoVivoNoEscopo(filtro),
                ct: ct);
        }

        private async Task<PainelMonitoramentoDto> MontarPainelMonitoramentoAsync(
            FiltroProjetosResolvido filtro,
            int? empresaId,
            int janelaDias,
            string? statusExecucoes,
            int limiteRecentes,
            CancellationToken ct)
        {
            var agoraUtc = DateTime.UtcNow;
            var historico = await ObterHistoricoExecucoesLatenciaAsync(filtro, empresaId, janelaDias, ct);
            var recentes = await ObterExecucoesRecentesAsync(filtro, empresaId, null, statusExecucoes, limiteRecentes, ct);

            return new PainelMonitoramentoDto
            {
                Titulo = "Painel de Monitoramento",
                AtualizadoEm = agoraUtc,
                JanelaDias = janelaDias,
                OpcoesPeriodoDias = OpcoesPeriodoPadrao,
                ProjetoIdFiltro = filtro.ProjetoIdSolicitado,
                EmpresaIdFiltro = empresaId is > 0 ? empresaId : null,
                PerfilUsuario = filtro.Escopo.Perfil?.ToString(),
                ProjetosPermitidos = filtro.Escopo.AcessoIrrestrito
                    ? null
                    : filtro.Escopo.ProjetosPermitidos,
                HistoricoExecucoesLatencia = historico,
                ExecucoesRecentes = recentes
            };
        }

        public async Task<HistoricoExecucoesLatenciaDto> ObterHistoricoExecucoesLatenciaAsync(
            FiltroProjetosResolvido filtro,
            int? empresaId = null,
            int dias = 30,
            CancellationToken ct = default)
        {
            var janelaDias = NormalizarJanelaDias(dias);
            var empresaFiltro = empresaId is > 0 ? empresaId : null;

            if (_cache == null || TemExecucaoAoVivoNoEscopo(filtro))
            {
                return await MontarHistoricoExecucoesLatenciaAsync(filtro, empresaFiltro, janelaDias, ct);
            }

            var cacheKey = CacheKeyBuilder.Build(
                "lat",
                CacheKeyBuilder.BuildScope(filtro.Escopo),
                filtro.ProjetoIdSolicitado,
                empresaFiltro,
                janelaDias);

            return await _cache.GetOrCreateAsync(
                CacheNamespaces.Dashboard,
                cacheKey,
                token => MontarHistoricoExecucoesLatenciaAsync(filtro, empresaFiltro, janelaDias, token),
                shouldCache: _ => !TemExecucaoAoVivoNoEscopo(filtro),
                ct: ct);
        }

        private async Task<HistoricoExecucoesLatenciaDto> MontarHistoricoExecucoesLatenciaAsync(
            FiltroProjetosResolvido filtro,
            int? empresaId,
            int janelaDias,
            CancellationToken ct)
        {
            var agoraUtc = DateTime.UtcNow;
            var inicioJanelaUtc = agoraUtc.AddDays(-janelaDias);

            var snapshot = await _repositorio.ObterDadosHistoricoLatenciaAsync(
                filtro.ProjetoIdSolicitado,
                empresaId,
                filtro.ProjetosPermitidos,
                inicioJanelaUtc,
                filtro.Escopo,
                ct);

            var execucoesUnificadas = MesclarExecucoesComLive(
                snapshot.Execucoes,
                _store.ListarSnapshots(),
                filtro.ProjetoIdSolicitado,
                filtro.ProjetosPermitidos,
                inicioJanelaUtc,
                filtro.Escopo);

            var resultado = ConstruirHistoricoELatencia(
                execucoesUnificadas,
                snapshot.PassosExecutados,
                janelaDias,
                filtro.ProjetoIdSolicitado,
                empresaId,
                agoraUtc,
                ObterFusoBrasilia());
            resultado.PerfilUsuario = filtro.Escopo.Perfil?.ToString();
            return resultado;
        }

        public async Task<ExecucoesRecentesPainelDto> ObterExecucoesRecentesAsync(
            FiltroProjetosResolvido filtro,
            int? empresaId = null,
            int? dias = null,
            string? status = null,
            int limite = 6,
            CancellationToken ct = default)
        {
            var limiteEfetivo = Math.Clamp(limite, 1, 50);
            var empresaFiltro = empresaId is > 0 ? empresaId : null;
            int? diasNormalizados = dias is > 0 ? NormalizarJanelaDias(dias) : null;

            if (_cache == null || TemExecucaoAoVivoNoEscopo(filtro))
            {
                return await MontarExecucoesRecentesAsync(filtro, empresaFiltro, diasNormalizados, status, limiteEfetivo, ct);
            }

            var cacheKey = CacheKeyBuilder.Build(
                "rec",
                CacheKeyBuilder.BuildScope(filtro.Escopo),
                filtro.ProjetoIdSolicitado,
                empresaFiltro,
                diasNormalizados,
                status,
                limiteEfetivo);

            return await _cache.GetOrCreateAsync(
                CacheNamespaces.Dashboard,
                cacheKey,
                token => MontarExecucoesRecentesAsync(filtro, empresaFiltro, diasNormalizados, status, limiteEfetivo, token),
                shouldCache: _ => !TemExecucaoAoVivoNoEscopo(filtro),
                ct: ct);
        }

        private async Task<ExecucoesRecentesPainelDto> MontarExecucoesRecentesAsync(
            FiltroProjetosResolvido filtro,
            int? empresaId,
            int? diasNormalizados,
            string? status,
            int limiteEfetivo,
            CancellationToken ct)
        {
            var agoraUtc = DateTime.UtcNow;
            DateTime? inicioJanelaUtc = diasNormalizados.HasValue
                ? agoraUtc.AddDays(-diasNormalizados.Value)
                : null;

            var snapshot = await _repositorio.ObterDadosExecucoesRecentesAsync(
                filtro.ProjetoIdSolicitado,
                empresaId,
                filtro.ProjetosPermitidos,
                inicioJanelaUtc,
                filtro.Escopo,
                ct);

            var execucoesUnificadas = MesclarExecucoesComLive(
                snapshot.Execucoes,
                _store.ListarSnapshots(),
                filtro.ProjetoIdSolicitado,
                filtro.ProjetosPermitidos,
                inicioJanelaUtc,
                filtro.Escopo);

            var modosPorExecucao = ExtrairModosExecucao(snapshot.LogsModo);
            var resultado = ConstruirExecucoesRecentes(
                execucoesUnificadas,
                modosPorExecucao,
                filtro.ProjetoIdSolicitado,
                empresaId,
                status,
                limiteEfetivo,
                agoraUtc);
            resultado.PerfilUsuario = filtro.Escopo.Perfil?.ToString();
            return resultado;
        }

        private bool TemExecucaoAoVivoNoEscopo(FiltroProjetosResolvido filtro) =>
            _store.ListarSnapshots().Any(s =>
                (string.Equals(s.StatusGeral, "Executando", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(s.StatusGeral, "Pendente", StringComparison.OrdinalIgnoreCase)) &&
                (!filtro.ProjetoIdSolicitado.HasValue || s.ProjetoId == filtro.ProjetoIdSolicitado.Value) &&
                filtro.Escopo.PodeAcessarProjeto(s.ProjetoId) &&
                filtro.Escopo.PodeAcessarExecucao(
                    s.CriadoPor?.Id,
                    s.ExecutadoPor?.Id,
                    s.AssignedDevs.Select(d => d.Id)));

        private static int NormalizarJanelaDias(int? dias) =>
            dias is > 0 ? Math.Clamp(dias.Value, 1, 365) : 30;

        private static List<ExecucaoConsolidada> MesclarExecucoesComLive(
            List<ExecucaoDashboardRegistro> banco,
            List<RelatorioExecucaoMcpDto> liveSnapshots,
            int? projetoId,
            IReadOnlyList<int>? projetosPermitidos,
            DateTime? inicioJanelaUtc,
            EscopoAcessoUsuario? escopo)
        {
            if (escopo == null && projetosPermitidos is { Count: 0 })
            {
                return new List<ExecucaoConsolidada>();
            }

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
                if (inicioJanelaUtc.HasValue && live.IniciadoEm < inicioJanelaUtc.Value) continue;
                if (projetoId is > 0 && live.ProjetoId != projetoId.Value) continue;

                if (escopo != null)
                {
                    if (!escopo.PodeAcessarExecucao(
                            live.CriadoPor?.Id,
                            live.ExecutadoPor?.Id,
                            live.AssignedDevs.Select(d => d.Id)))
                    {
                        continue;
                    }
                }
                else if (projetosPermitidos != null && (!live.ProjetoId.HasValue || !projetosPermitidos.Contains(live.ProjetoId.Value)))
                {
                    continue;
                }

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

        private static HistoricoExecucoesLatenciaDto ConstruirHistoricoELatencia(
            List<ExecucaoConsolidada> execucoes,
            List<PassoLatenciaDashboardRegistro> passos,
            int janelaDias,
            int? projetoId,
            int? empresaId,
            DateTime agoraUtc,
            TimeZoneInfo tzBrasilia)
        {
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

            var culturaPtBr = new CultureInfo("pt-BR");
            var (pontos, maxThroughputRpm) = ConstruirPontosHorariosReais(execucoes, latenciasPorExecucao, tzBrasilia);
            var pontosDiarios = ConstruirPontosDiarios(execucoes, latenciasPorExecucao, janelaDias, agoraUtc, tzBrasilia, culturaPtBr);
            var resumoGeral = CalcularMetricasGrupo(execucoes, latenciasPorExecucao);
            var p90Geral = Math.Round(CalcularPercentil(todasLatenciasMs, 0.90), 0);
            var totalAbortados = execucoes.Count(e => e.StatusExecucao == TpStatusExecucao.ABORTADO_TIMEOUT);
            var taxaDescarte = execucoes.Count > 0
                ? Math.Round(totalAbortados * 100.0 / execucoes.Count, 3)
                : 0.0;

            return new HistoricoExecucoesLatenciaDto
            {
                JanelaDias = janelaDias,
                OpcoesPeriodoDias = OpcoesPeriodoPadrao,
                ProjetoIdFiltro = projetoId,
                EmpresaIdFiltro = empresaId is > 0 ? empresaId : null,
                ExecucoesBemSucedidas = resumoGeral.Aprovadas,
                FalhasTimeouts = resumoGeral.Falhas,
                TotalPassosExecutados = passos.Count > 0 ? passos.Count : resumoGeral.VolumePassos,
                LatenciaMediaP90Ms = p90Geral,
                LatenciaMediaP90Texto = $"{p90Geral.ToString("N0", culturaPtBr)} ms",
                CapacidadeMaximaAferidaRpm = Math.Round(maxThroughputRpm, 1),
                CapacidadeMaximaAferidaTexto = $"{Math.Round(maxThroughputRpm, 1).ToString("0.#", culturaPtBr)} req/min",
                TaxaDescartePercentual = taxaDescarte,
                TaxaDescarteTexto = $"{taxaDescarte.ToString("0.###", culturaPtBr)}%",
                Pontos = pontos,
                PontosDiarios = pontosDiarios
            };
        }

        private static (List<PontoHistoricoHorarioDto> Pontos, double MaxThroughputRpm) ConstruirPontosHorariosReais(
            List<ExecucaoConsolidada> execucoes,
            Dictionary<int, List<double>> latenciasPorExecucao,
            TimeZoneInfo tzBrasilia)
        {
            var gruposReais = execucoes
                .Select(e => new
                {
                    Execucao = e,
                    Local = TimeZoneInfo.ConvertTimeFromUtc(NormalizarUtc(e.IniciadoEm), tzBrasilia)
                })
                .GroupBy(x => new DateTime(x.Local.Year, x.Local.Month, x.Local.Day, x.Local.Hour, 0, 0))
                .OrderBy(g => g.Key)
                .ToList();

            var pontos = new List<PontoHistoricoHorarioDto>(gruposReais.Count);
            double maxThroughputRpm = 0;

            foreach (var grupo in gruposReais)
            {
                var naFaixa = grupo.Select(x => x.Execucao).ToList();
                var primeiroLocal = grupo.OrderBy(x => x.Local).First().Local;
                var rotuloHorario = naFaixa.Count == 1
                    ? primeiroLocal.ToString("HH:mm", CultureInfo.InvariantCulture)
                    : grupo.Key.ToString("HH:00", CultureInfo.InvariantCulture);

                var metricas = CalcularMetricasGrupo(naFaixa, latenciasPorExecucao);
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
                    Horario = rotuloHorario,
                    Data = grupo.Key.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    DataHora = $"{grupo.Key:dd/MM} {rotuloHorario}",
                    IniciadoEm = NormalizarUtc(naFaixa.Min(e => e.IniciadoEm)),
                    ExecucoesBemSucedidas = metricas.Aprovadas,
                    FalhasTimeouts = metricas.Falhas,
                    TotalExecucoes = naFaixa.Count,
                    VolumePassos = metricas.VolumePassos,
                    LatenciaP90Ms = metricas.LatenciaP90Ms
                });
            }

            return (pontos, maxThroughputRpm);
        }

        private static List<PontoHistoricoDiarioDto> ConstruirPontosDiarios(
            List<ExecucaoConsolidada> execucoes,
            Dictionary<int, List<double>> latenciasPorExecucao,
            int janelaDias,
            DateTime agoraUtc,
            TimeZoneInfo tzBrasilia,
            CultureInfo culturaPtBr)
        {
            var execucoesPorDia = execucoes
                .GroupBy(e => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(NormalizarUtc(e.IniciadoEm), tzBrasilia)))
                .ToDictionary(g => g.Key, g => g.ToList());

            var hojeLocal = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(agoraUtc, tzBrasilia));
            var primeiroDia = hojeLocal.AddDays(-(janelaDias - 1));
            var pontosDiarios = new List<PontoHistoricoDiarioDto>(janelaDias);

            for (var i = 0; i < janelaDias; i++)
            {
                var dia = primeiroDia.AddDays(i);
                var doDia = execucoesPorDia.TryGetValue(dia, out var encontradas)
                    ? encontradas
                    : new List<ExecucaoConsolidada>();

                var metricas = CalcularMetricasGrupo(doDia, latenciasPorExecucao);
                pontosDiarios.Add(new PontoHistoricoDiarioDto
                {
                    Data = dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    DataRotulo = dia.ToString("dd/MM", culturaPtBr),
                    ExecucoesBemSucedidas = metricas.Aprovadas,
                    FalhasTimeouts = metricas.Falhas,
                    TotalExecucoes = doDia.Count,
                    VolumePassos = metricas.VolumePassos,
                    LatenciaP90Ms = metricas.LatenciaP90Ms
                });
            }

            return pontosDiarios;
        }

        private static (int Aprovadas, int Falhas, int VolumePassos, double LatenciaP90Ms) CalcularMetricasGrupo(
            List<ExecucaoConsolidada> execucoes,
            Dictionary<int, List<double>> latenciasPorExecucao)
        {
            if (execucoes.Count == 0)
            {
                return (0, 0, 0, 0);
            }

            var aprovadas = execucoes.Count(e => e.StatusExecucao is TpStatusExecucao.APROVADO or TpStatusExecucao.ISENTO_NAO_CODIGO);
            var falhas = execucoes.Count(e => e.StatusExecucao is TpStatusExecucao.FALHO or TpStatusExecucao.ABORTADO_TIMEOUT);
            var volumePassos = execucoes.Sum(e => e.TotalPassos);
            var latenciaP90 = CalcularP90Execucoes(execucoes, latenciasPorExecucao);
            return (aprovadas, falhas, volumePassos, latenciaP90);
        }

        private static double CalcularP90Execucoes(
            List<ExecucaoConsolidada> execucoes,
            Dictionary<int, List<double>> latenciasPorExecucao)
        {
            if (execucoes.Count == 0) return 0;

            var latencias = execucoes
                .SelectMany(e => latenciasPorExecucao.TryGetValue(e.ExecucaoId, out var l) && l.Count > 0
                    ? l
                    : (e.DuracaoMs > 0 ? new List<double> { e.DuracaoMs } : new List<double>()))
                .ToList();

            return Math.Round(CalcularPercentil(latencias, 0.90), 0);
        }

        private static ExecucoesRecentesPainelDto ConstruirExecucoesRecentes(
            List<ExecucaoConsolidada> execucoes,
            Dictionary<int, string> modosPorExecucao,
            int? projetoId,
            int? empresaId,
            string? statusFiltro,
            int limite,
            DateTime agoraUtc)
        {
            var aprovadas = execucoes.Count(e => e.StatusExecucao is TpStatusExecucao.APROVADO or TpStatusExecucao.ISENTO_NAO_CODIGO);
            var comFalha = execucoes.Count(e => e.StatusExecucao is TpStatusExecucao.FALHO or TpStatusExecucao.ABORTADO_TIMEOUT);
            var emExecucao = execucoes.Count(e => e.StatusExecucao is TpStatusExecucao.EXECUTANDO or TpStatusExecucao.PENDENTE);

            IEnumerable<ExecucaoConsolidada> filtradas = execucoes;
            var filtroNorm = (statusFiltro ?? string.Empty).Trim().ToLowerInvariant();
            var rotuloStatus = "Todas";

            if (filtroNorm is "aprovada" or "aprovadas" or "aprovado")
            {
                rotuloStatus = "Aprovadas";
                filtradas = filtradas.Where(e => e.StatusExecucao is TpStatusExecucao.APROVADO or TpStatusExecucao.ISENTO_NAO_CODIGO);
            }
            else if (filtroNorm is "falha" or "falhas" or "com falha" or "comfalha" or "falhou")
            {
                rotuloStatus = "Com falha";
                filtradas = filtradas.Where(e => e.StatusExecucao is TpStatusExecucao.FALHO or TpStatusExecucao.ABORTADO_TIMEOUT);
            }
            else if (filtroNorm is "executando" or "em execucao" or "em execução")
            {
                rotuloStatus = "Em execução";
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
                ProjetoIdFiltro = projetoId,
                EmpresaIdFiltro = empresaId is > 0 ? empresaId : null,
                StatusFiltro = rotuloStatus,
                Limite = limite,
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
