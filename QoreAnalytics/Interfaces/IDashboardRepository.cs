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
        public TpTipoTeste? TipoTeste { get; set; }
    }

    public sealed class PlanoDashboardRegistro
    {
        public int Id { get; set; }
        public int ProjetoId { get; set; }
        public int? EmpresaId { get; set; }
        public string UrlAlvo { get; set; } = string.Empty;
        public string? ModeloIaUtilizado { get; set; }
        public DateTime CriadoEm { get; set; }
        public bool PossuiExecucao { get; set; }
        public bool PossuiTipoRegressao { get; set; }
    }

    public sealed class LogModoDashboardRegistro
    {
        public int? ExecucaoId { get; set; }
        public string NomeAcao { get; set; } = string.Empty;
        public string? DadosDetalhesJson { get; set; }
    }

    public sealed class ProjetoDashboardRegistro
    {
        public int Id { get; set; }
        public string Nome { get; set; } = string.Empty;
        public string? UrlAlvo { get; set; }
        public int EmpresaId { get; set; }
        public string? EmpresaNome { get; set; }
        public bool Ativo { get; set; }
        public int TotalRepositoriosAtivos { get; set; }
    }

    public sealed class DadosDashboardSnapshot
    {
        public List<ExecucaoDashboardRegistro> Execucoes { get; set; } = new();
        public List<PassoLatenciaDashboardRegistro> PassosExecutados { get; set; } = new();
        public List<PlanoDashboardRegistro> Planos { get; set; } = new();
        public List<LogModoDashboardRegistro> LogsModo { get; set; } = new();
        public List<ProjetoDashboardRegistro> Projetos { get; set; } = new();
    }

    /// <summary>
    /// Seam de leitura otimizada para agregações do Painel de Monitoramento (Dashboard).
    /// </summary>
    public interface IDashboardRepository
    {
        Task<DadosDashboardSnapshot> ObterDadosAsync(
            int? projetoId,
            int? empresaId,
            DateTime inicioJanelaUtc,
            CancellationToken ct = default);
    }
}
