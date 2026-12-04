using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using QoreAnalytics.Enums;

namespace QoreAnalytics.Interfaces
{
    public sealed class ExecucaoDashboardRegistro
    {
        public int Id { get; set; }
        public int? PlanoTesteId { get; set; }
        public int? ProjetoId { get; set; }
        public int? EmpresaId { get; set; }
        public string? ProjetoNome { get; set; }
        public string? Titulo { get; set; }
        public string? UrlAlvo { get; set; }
        public int? CommitGitId { get; set; }
        public string? HashCommit { get; set; }
        public TpStatusExecucao StatusExecucao { get; set; }
        public TpStatusDod StatusDod { get; set; }
        public short PassosAprovados { get; set; }
        public short PassosFalhos { get; set; }
        public short PassosAutoCurados { get; set; }
        public short PassosIgnorados { get; set; }
        public short? TotalPassos { get; set; }
        public DateTime IniciadoEm { get; set; }
        public DateTime? FinalizadoEm { get; set; }
        public string? LogsBrutos { get; set; }
    }

    public sealed class PassoLatenciaDashboardRegistro
    {
        public int ExecucaoTesteId { get; set; }
        public int DuracaoMs { get; set; }
        public TpStatusPasso StatusPasso { get; set; }
    }

    public sealed class LogModoDashboardRegistro
    {
        public string NomeAcao { get; set; } = string.Empty;
        public string? DadosDetalhesJson { get; set; }
    }

    public sealed class DadosHistoricoLatenciaSnapshot
    {
        public List<ExecucaoDashboardRegistro> Execucoes { get; set; } = new();
        public List<PassoLatenciaDashboardRegistro> PassosExecutados { get; set; } = new();
    }

    public sealed class DadosExecucoesRecentesSnapshot
    {
        public List<ExecucaoDashboardRegistro> Execucoes { get; set; } = new();
        public List<LogModoDashboardRegistro> LogsModo { get; set; } = new();
    }

    /// <summary>
    /// Seam de leitura otimizada para histórico/latência e execuções recentes do Painel de Monitoramento.
    /// </summary>
    public interface IDashboardRepository
    {
        Task<DadosHistoricoLatenciaSnapshot> ObterDadosHistoricoLatenciaAsync(
            int? projetoId,
            int? empresaId,
            IReadOnlyList<int>? projetosPermitidos,
            DateTime inicioJanelaUtc,
            EscopoAcessoUsuario? escopo = null,
            CancellationToken ct = default);

        Task<DadosExecucoesRecentesSnapshot> ObterDadosExecucoesRecentesAsync(
            int? projetoId,
            int? empresaId,
            IReadOnlyList<int>? projetosPermitidos,
            DateTime? inicioJanelaUtc,
            EscopoAcessoUsuario? escopo = null,
            CancellationToken ct = default);
    }
}
