using System;
using System.Collections.Generic;

namespace QoreAnalytics.DTOs.DashboardDto
{
    /// <summary>
    /// Resposta consolidada do Painel de Monitoramento (Dashboard), respeitando o escopo DEV/QA/ADMIN.
    /// </summary>
    public class PainelMonitoramentoDto
    {
        public string Titulo { get; set; } = "Painel de Monitoramento";
        public DateTime AtualizadoEm { get; set; }
        public int JanelaDias { get; set; } = 30;
        public IReadOnlyList<int> OpcoesPeriodoDias { get; set; } = new[] { 30, 20, 15, 7 };
        public int? ProjetoIdFiltro { get; set; }
        public int? EmpresaIdFiltro { get; set; }
        public string? PerfilUsuario { get; set; }
        public IReadOnlyList<int>? ProjetosPermitidos { get; set; }
        public HistoricoExecucoesLatenciaDto HistoricoExecucoesLatencia { get; set; } = new();
        public ExecucoesRecentesPainelDto ExecucoesRecentes { get; set; } = new();
    }

    public class HistoricoExecucoesLatenciaDto
    {
        public string Titulo { get; set; } = "Histórico de Execuções e Latência";
        public string Subtitulo { get; set; } = "Volume real de execuções por horário contra picos de latência (ms)";
        public int JanelaDias { get; set; } = 30;
        public IReadOnlyList<int> OpcoesPeriodoDias { get; set; } = new[] { 30, 20, 15, 7 };
        public int? ProjetoIdFiltro { get; set; }
        public int? EmpresaIdFiltro { get; set; }
        public string? PerfilUsuario { get; set; }
        public int ExecucoesBemSucedidas { get; set; }
        public int FalhasTimeouts { get; set; }
        public int TotalPassosExecutados { get; set; }
        public double LatenciaMediaP90Ms { get; set; }
        public string LatenciaMediaP90Texto { get; set; } = "0 ms";
        public double CapacidadeMaximaAferidaRpm { get; set; }
        public string CapacidadeMaximaAferidaTexto { get; set; } = "0 req/min";
        public double TaxaDescartePercentual { get; set; }
        public string TaxaDescarteTexto { get; set; } = "0%";
        public List<PontoHistoricoHorarioDto> Pontos { get; set; } = new();
        public List<PontoHistoricoDiarioDto> PontosDiarios { get; set; } = new();
    }

    public class PontoHistoricoHorarioDto
    {
        public string Horario { get; set; } = string.Empty;
        public string Data { get; set; } = string.Empty;
        public string DataHora { get; set; } = string.Empty;
        public DateTime IniciadoEm { get; set; }
        public int ExecucoesBemSucedidas { get; set; }
        public int FalhasTimeouts { get; set; }
        public int TotalExecucoes { get; set; }
        public int VolumePassos { get; set; }
        public double LatenciaP90Ms { get; set; }
    }

    public class PontoHistoricoDiarioDto
    {
        public string Data { get; set; } = string.Empty;
        public string DataRotulo { get; set; } = string.Empty;
        public int ExecucoesBemSucedidas { get; set; }
        public int FalhasTimeouts { get; set; }
        public int TotalExecucoes { get; set; }
        public int VolumePassos { get; set; }
        public double LatenciaP90Ms { get; set; }
    }

    public class ExecucoesRecentesPainelDto
    {
        public string Titulo { get; set; } = "Execuções Recentes";
        public string Subtitulo { get; set; } = "Últimas 6 execuções dos pipelines de teste";
        public string AtualizadoTexto { get; set; } = "sem execuções recentes";
        public int? ProjetoIdFiltro { get; set; }
        public int? EmpresaIdFiltro { get; set; }
        public string? PerfilUsuario { get; set; }
        public string StatusFiltro { get; set; } = "Todas";
        public int Limite { get; set; } = 6;
        public ContadoresExecucoesRecentesDto Contadores { get; set; } = new();
        public List<ItemExecucaoRecenteDashboardDto> Itens { get; set; } = new();
    }

    public class ContadoresExecucoesRecentesDto
    {
        public int Todas { get; set; }
        public int Aprovadas { get; set; }
        public int ComFalha { get; set; }
        public int EmExecucao { get; set; }
    }

    public class ItemExecucaoRecenteDashboardDto
    {
        public int ExecucaoId { get; set; }
        public int? PlanoTesteId { get; set; }
        public int? ProjetoId { get; set; }
        public string? ProjetoNome { get; set; }
        public string Suite { get; set; } = string.Empty;
        public string Tipo { get; set; } = string.Empty;
        public string BuildReferencia { get; set; } = string.Empty;
        public string Subtitulo { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string StatusCodigo { get; set; } = string.Empty;
        public int TestesAprovados { get; set; }
        public int TestesTotal { get; set; }
        public string TestesTexto { get; set; } = "0/0";
        public long DuracaoMs { get; set; }
        public string DuracaoFormatada { get; set; } = "0m 00s";
        public DateTime IniciadoEm { get; set; }
        public string InicioRelativo { get; set; } = string.Empty;
        public string UrlAlvo { get; set; } = string.Empty;
        public string RelatorioUrl { get; set; } = string.Empty;
    }
}
