using QoreAnalytics.DTOs.PlanosTesteDto.GerarPlanoTesteDto;

namespace QoreAnalytics.DTOs.PlaywrightDto
{
    public class ExecutarAgenteMcpRequest
    {
        public string UrlAlvo { get; set; } = string.Empty;
        public string Objetivo { get; set; } = string.Empty;
        public int MaxIteracoes { get; set; } = 10;
        public int ExecucaoId { get; set; } = 0;
    }

    public class ResultadoAgenteMcpDto
    {
        public bool Sucesso { get; set; }
        public string MensagemFinal { get; set; } = string.Empty;
        public string UrlAlvo { get; set; } = string.Empty;
        public int IteracoesExecutadas { get; set; }
        public string? ScreenshotFinal { get; set; }
        public string? SnapshotFinal { get; set; }
        public List<RegistroAcaoMcpDto> Acoes { get; set; } = new();
    }

    public class ExecutarPassosMcpRequest
    {
        public string? Titulo { get; set; }
        public string UrlAlvo { get; set; } = string.Empty;
        public List<PassoTesteDto> Passos { get; set; } = new();
        public int MaxIteracoesPorPasso { get; set; } = 6;
        public int ExecucaoId { get; set; } = 0;
        public bool GravarVideo { get; set; } = true;
    }

    public class RelatorioExecucaoMcpDto
    {
        public int ExecucaoId { get; set; }
        public string Titulo { get; set; } = string.Empty;
        public string UrlAlvo { get; set; } = string.Empty;
        public string StatusGeral { get; set; } = "Executando";
        public bool CriteriosMinimosAtingidos { get; set; }
        public DateTime IniciadoEm { get; set; } = DateTime.UtcNow;
        public DateTime? FinalizadoEm { get; set; }
        public long DuracaoTotalMs { get; set; }
        public int TotalPassos { get; set; }
        public int PassosAprovados { get; set; }
        public int PassosFalhos { get; set; }
        public int PassosCriterioMinimoTotal { get; set; }
        public int PassosCriterioMinimoAprovados { get; set; }
        public string? VideoUrl { get; set; }
        public string LiveUrl { get; set; } = string.Empty;
        public string ResumoExecucao { get; set; } = string.Empty;
        public List<string> Logs { get; set; } = new();
        public List<ResultadoPassoMcpDto> Passos { get; set; } = new();
    }

    public class ResultadoPassoMcpDto
    {
        public int Id { get; set; }
        public string Codigo { get; set; } = string.Empty;
        public string Titulo { get; set; } = string.Empty;
        public string Tipo { get; set; } = string.Empty;
        public bool CriterioMinimo { get; set; }
        public string Status { get; set; } = "Pendente";
        public long DuracaoMs { get; set; }
        public string Diagnostico { get; set; } = string.Empty;
        public string? Erro { get; set; }
        public string? ScreenshotAntesUrl { get; set; }
        public string? ScreenshotDepoisUrl { get; set; }
        public List<RegistroAcaoMcpDto> Acoes { get; set; } = new();
    }

    public class RegistroAcaoMcpDto
    {
        public int Iteracao { get; set; }
        public string Acao { get; set; } = string.Empty;
        public string? Target { get; set; }
        public string? Valor { get; set; }
        public string Motivo { get; set; } = string.Empty;
        public bool Sucesso { get; set; }
        public string? Erro { get; set; }
    }
}
