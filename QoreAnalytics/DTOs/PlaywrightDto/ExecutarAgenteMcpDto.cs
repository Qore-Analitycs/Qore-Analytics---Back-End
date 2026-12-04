using QoreAnalytics.DTOs.PlanosTesteDto.GerarPlanoTesteDto;
using QoreAnalytics.Helpers;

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
        public int? PlanoTesteId { get; set; }
        public int? ProjetoId { get; set; }
        public string? Titulo { get; set; }
        public string UrlAlvo { get; set; } = string.Empty;
        public string? Commit { get; set; }
        public string? Nome { get; set; }
        public string? Data { get; set; }
        public string? FocoTeste { get; set; }
        public string? Impacto { get; set; }
        public List<string> ArquivosAlterados { get; set; } = new();
        public List<string> PreCondicoes { get; set; } = new();
        public List<string> CriteriosMinimosAceitacao { get; set; } = new();
        public List<RequisitoDto> MatrizRastreabilidade { get; set; } = new();
        public GitHubCommitInfoDto? CommitInfo { get; set; }
        public List<PassoTesteDto> Passos { get; set; } = new();
        public int MaxIteracoesPorPasso { get; set; } = 6;
        public int ExecucaoId { get; set; } = 0;
        public bool GravarVideo { get; set; } = true;
        public Guid? UsuarioId { get; set; }
        public List<Guid> AssignedDevs { get; set; } = new();
    }

    public class RelatorioExecucaoMcpDto
    {
        public int ExecucaoId { get; set; }
        public int? PlanoTesteId { get; set; }
        public int? ProjetoId { get; set; }
        public string? ProjetoNome { get; set; }
        public string Titulo { get; set; } = string.Empty;
        public string UrlAlvo { get; set; } = string.Empty;
        public string StatusGeral { get; set; } = "Executando";
        public string StatusDod { get; set; } = "PENDENTE";
        public bool CriteriosMinimosAtingidos { get; set; }
        public int ConformidadePercentual { get; set; }
        public string FocoTeste { get; set; } = "Caminho Feliz";
        public string Impacto { get; set; } = "Médio";
        public List<string> ArquivosAlterados { get; set; } = new();
        public List<string> PreCondicoes { get; set; } = new();
        public List<string> CriteriosMinimosAceitacao { get; set; } = new();
        public List<RequisitoDto> MatrizRastreabilidade { get; set; } = new();
        public GitHubCommitInfoDto? CommitInfo { get; set; }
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
        public AutorExecucaoDto? CriadoPor { get; set; }
        public AutorExecucaoDto? ExecutadoPor { get; set; }
        public List<DevAtribuidoDto> AssignedDevs { get; set; } = new();
        public AvaliacaoDodDto? AvaliacaoDod { get; set; }
        public List<string> Logs { get; set; } = new();
        public List<ResultadoPassoMcpDto> Passos { get; set; } = new();

        internal RelatorioExecucaoMcpDto ComBaseUrl(string baseUrl)
        {
            var clone = (RelatorioExecucaoMcpDto)MemberwiseClone();
            clone.VideoUrl = UrlPublicaHelper.ResolverOpcional(VideoUrl, baseUrl);
            clone.LiveUrl = UrlPublicaHelper.Resolver(LiveUrl, baseUrl);
            clone.Passos = Passos.Select(p => p.ComBaseUrl(baseUrl)).ToList();
            return clone;
        }
    }

    public class ResultadoPassoMcpDto
    {
        public int Id { get; set; }
        public string Codigo { get; set; } = string.Empty;
        public string Titulo { get; set; } = string.Empty;
        public string Tipo { get; set; } = string.Empty;
        public string? Acao { get; set; }
        public string? Alvo { get; set; }
        public string? DadosTeste { get; set; }
        public string? Descricao { get; set; }
        public string? ResultadoEsperado { get; set; }
        public bool CriterioMinimo { get; set; }
        public string Status { get; set; } = "Pendente";
        public long DuracaoMs { get; set; }
        public int TimestampRelativoMs { get; set; }
        public string Diagnostico { get; set; } = string.Empty;
        public string? Erro { get; set; }
        public string? ScreenshotAntesUrl { get; set; }
        public string? ScreenshotDepoisUrl { get; set; }
        public List<RegistroAcaoMcpDto> Acoes { get; set; } = new();

        internal ResultadoPassoMcpDto ComBaseUrl(string baseUrl)
        {
            var clone = (ResultadoPassoMcpDto)MemberwiseClone();
            clone.ScreenshotAntesUrl = UrlPublicaHelper.ResolverOpcional(ScreenshotAntesUrl, baseUrl);
            clone.ScreenshotDepoisUrl = UrlPublicaHelper.ResolverOpcional(ScreenshotDepoisUrl ?? ScreenshotAntesUrl, baseUrl);
            return clone;
        }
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
