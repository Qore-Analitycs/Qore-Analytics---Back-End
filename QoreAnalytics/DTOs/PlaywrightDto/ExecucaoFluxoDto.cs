using QoreAnalytics.DTOs.PlanosTesteDto.GerarPlanoTesteDto;
using QoreAnalytics.Enums;
using System.Net;
using System.Text.Json.Serialization;

namespace QoreAnalytics.DTOs.PlaywrightDto
{
    /// <summary>
    /// Requisição única para gerar os passos via IA, persistir no banco e executar no Playwright.
    /// </summary>
    public class ExecutarCompletoRequest
    {
        public int? ProjetoId { get; set; }
        public string? Titulo { get; set; }
        public string UrlAlvo { get; set; } = string.Empty;
        public string? UrlPullRequest { get; set; }
        public string Prompt { get; set; } = string.Empty;
        public string? GithubToken { get; set; }
        public int MaxIteracoesPorPasso { get; set; } = 6;
        public bool GravarVideo { get; set; } = true;
        public Guid? UsuarioId { get; set; }
    }

    /// <summary>
    /// Requisição para o botão secundário "Salvar Roteiro" (persiste plano e passos editados no front sem executar o navegador).
    /// </summary>
    public class SalvarRoteiroRequest
    {
        public int ProjetoId { get; set; }
        public string? Titulo { get; set; }
        public string UrlAlvo { get; set; } = string.Empty;
        public string? PromptOrigem { get; set; }
        public string? FocoTeste { get; set; }
        public string? Impacto { get; set; }
        public List<string> ArquivosAlterados { get; set; } = new();
        public List<string> PreCondicoes { get; set; } = new();
        public List<string> CriteriosMinimosAceitacao { get; set; } = new();
        public List<PassoTesteDto> Passos { get; set; } = new();
        public Guid? UsuarioId { get; set; }
    }

    /// <summary>
    /// Contexto extraído da requisição HTTP (JWT + IP + User-Agent) sem acoplar serviços ao HttpContext.
    /// </summary>
    public class ContextoCallerExecucao
    {
        public Guid? UsuarioId { get; set; }
        public IPAddress EnderecoIp { get; set; } = IPAddress.Loopback;
        public string? AgenteUsuario { get; set; }
    }

    public class AutorExecucaoDto
    {
        public Guid Id { get; set; }
        public string Nome { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Cargo { get; set; } = string.Empty;
    }

    public class AvaliarDodRequest
    {
        [JsonConverter(typeof(JsonStringEnumConverter))]
        public TpDecisaoDod DecisaoParecer { get; set; } = TpDecisaoDod.APROVADO_POR_QA;
        public string JustificativaTecnica { get; set; } = string.Empty;
    }

    public class AvaliacaoDodDto
    {
        public int Id { get; set; }
        public string Decisao { get; set; } = string.Empty;
        public string JustificativaTecnica { get; set; } = string.Empty;
        public string HashAssinatura { get; set; } = string.Empty;
        public DateTime AssinadoEm { get; set; }
        public AutorExecucaoDto? AvaliadoPor { get; set; }
    }

    public class ExecucaoIniciadaDto
    {
        public int ExecucaoId { get; set; }
        public int? PlanoTesteId { get; set; }
        public int? ProjetoId { get; set; }
        public string? ProjetoNome { get; set; }
        public string Titulo { get; set; } = string.Empty;
        public string UrlAlvo { get; set; } = string.Empty;
        public AutorExecucaoDto? ExecutadoPor { get; set; }
        public int TotalPassos { get; set; }
        public List<PassoTesteDto> Passos { get; set; } = new();
        public string StatusUrl { get; set; } = string.Empty;
        public string LiveUrl { get; set; } = string.Empty;
        public string VideoUrl { get; set; } = string.Empty;
    }

    public class ExecucaoResumoDto
    {
        public int ExecucaoId { get; set; }
        public int? PlanoTesteId { get; set; }
        public int? ProjetoId { get; set; }
        public string? ProjetoNome { get; set; }
        public string Titulo { get; set; } = string.Empty;
        public string UrlAlvo { get; set; } = string.Empty;
        public string StatusGeral { get; set; } = "PENDENTE";
        public string StatusDod { get; set; } = "PENDENTE";
        public bool CriteriosMinimosAtingidos { get; set; }
        public int ConformidadePercentual { get; set; }
        public string? FocoTeste { get; set; }
        public string? Impacto { get; set; }
        public DateTime IniciadoEm { get; set; }
        public DateTime? FinalizadoEm { get; set; }
        public long DuracaoTotalMs { get; set; }
        public int TotalPassos { get; set; }
        public int PassosAprovados { get; set; }
        public int PassosFalhos { get; set; }
        public AutorExecucaoDto? ExecutadoPor { get; set; }
        public AvaliacaoDodDto? AvaliacaoDod { get; set; }
        public string LiveUrl { get; set; } = string.Empty;
        public string? VideoUrl { get; set; }
    }

    public class PlanoListAllDto
    {
        public int Id { get; set; }
        public int ProjetoId { get; set; }
        public string ProjetoNome { get; set; } = string.Empty;
        public string Titulo { get; set; } = string.Empty;
        public string UrlAlvo { get; set; } = string.Empty;
        public string? ModeloIaUtilizado { get; set; }
        public string? PromptOrigem { get; set; }
        public DateTime CriadoEm { get; set; }
        public int TotalPassos { get; set; }
        public List<PassoPlanoResumoDto> Passos { get; set; } = new();
    }

    public class PassoPlanoResumoDto
    {
        public int Id { get; set; }
        public short NumeroPasso { get; set; }
        public string? CodigoIdentificador { get; set; }
        public string TipoTeste { get; set; } = string.Empty;
        public string TituloPasso { get; set; } = string.Empty;
        public string AcaoExecucao { get; set; } = string.Empty;
        public string? ResultadoEsperado { get; set; }
        public bool EhCriterioCriticoDod { get; set; }
    }
}
