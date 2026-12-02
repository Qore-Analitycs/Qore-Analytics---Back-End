namespace QoreAnalytics.DTOs.DashboardDto
{
    /// <summary>
    /// Resposta consolidada do Painel de Monitoramento (Dashboard).
    /// </summary>
    public class PainelMonitoramentoDto
    {
        public string Titulo { get; set; } = "Painel de Monitoramento";
        public DateTime AtualizadoEm { get; set; }
        public int JanelaDias { get; set; }
        public int? ProjetoIdFiltro { get; set; }
        public int? EmpresaIdFiltro { get; set; }
        public HistoricoExecucoesLatenciaDto HistoricoExecucoesLatencia { get; set; } = new();
        public DistribuicaoPorTipoDto DistribuicaoPorTipo { get; set; } = new();
        public ExecucoesRecentesPainelDto ExecucoesRecentes { get; set; } = new();
        public AmbientesMonitoradosPainelDto AmbientesMonitorados { get; set; } = new();
    }

    public class HistoricoExecucoesLatenciaDto
    {
        public string Titulo { get; set; } = "Histórico de Execuções e Latência";
        public string Subtitulo { get; set; } = "Volume horário de execuções ponderado contra picos de latência (ms)";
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
    }

    public class PontoHistoricoHorarioDto
    {
        public string Horario { get; set; } = string.Empty;
        public int ExecucoesBemSucedidas { get; set; }
        public int FalhasTimeouts { get; set; }
        public int TotalExecucoes { get; set; }
        public int VolumePassos { get; set; }
        public double LatenciaP90Ms { get; set; }
    }

    public class DistribuicaoPorTipoDto
    {
        public string Titulo { get; set; } = "Distribuição por Tipo";
        public int CoberturaPercentual { get; set; }
        public string RotuloCentro { get; set; } = "COBERTURA";
        public int TotalItens { get; set; }
        public List<ItemDistribuicaoTipoDto> Itens { get; set; } = new();
    }

    public class ItemDistribuicaoTipoDto
    {
        public string Tipo { get; set; } = string.Empty;
        public int Quantidade { get; set; }
        public int Percentual { get; set; }
        public string Cor { get; set; } = "#f97316";
    }

    public class ExecucoesRecentesPainelDto
    {
        public string Titulo { get; set; } = "Execuções Recentes";
        public string Subtitulo { get; set; } = "Últimas 6 execuções dos pipelines de teste";
        public string AtualizadoTexto { get; set; } = "atualizado agora";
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

    public class AmbientesMonitoradosPainelDto
    {
        public string Titulo { get; set; } = "Ambientes Monitorados";
        public int TotalAmbientes { get; set; }
        public List<AmbienteMonitoradoDto> Itens { get; set; } = new();
    }

    public class AmbienteMonitoradoDto
    {
        public int Id { get; set; }
        public string Nome { get; set; } = string.Empty;
        public string? EmpresaNome { get; set; }
        public string? UrlAlvo { get; set; }
        public int TotalPlanos { get; set; }
        public int TotalExecucoes { get; set; }
        public int TotalPassosExecutados { get; set; }
        public string Detalhe { get; set; } = string.Empty;
        public double SaudePercentual { get; set; }
        public string BadgeStatus { get; set; } = "Operacional";
        public string NivelSaude { get; set; } = "azul";
        public long LatenciaMediaMs { get; set; }
        public int AlertasAbertos { get; set; }
        public string MetricaSecundaria { get; set; } = "latência: 0ms";
        public DateTime? UltimaExecucaoEm { get; set; }
    }
}
