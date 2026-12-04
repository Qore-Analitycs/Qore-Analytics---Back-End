using QoreAnalytics.DTOs.PlanosTesteDto.GerarPlanoTesteDto;
using QoreAnalytics.Enums;
using System.Linq;
using System.Net;
using System.Text.Json.Serialization;

namespace QoreAnalytics.DTOs.PlaywrightDto
{
    internal static class UrlPublicaHelper
    {
        internal static string Resolver(string? url, string? baseUrl)
        {
            if (string.IsNullOrWhiteSpace(url)) return string.Empty;
            var limpa = url.Trim();
            var baseNorm = string.IsNullOrWhiteSpace(baseUrl) ? string.Empty : baseUrl.Trim().TrimEnd('/');
            if (limpa.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                limpa.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                limpa.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(baseNorm))
            {
                return limpa;
            }
            return limpa.StartsWith('/') ? $"{baseNorm}{limpa}" : $"{baseNorm}/{limpa}";
        }

        internal static string? ResolverOpcional(string? url, string? baseUrl)
            => string.IsNullOrWhiteSpace(url) ? url : Resolver(url, baseUrl);
    }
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
        public List<Guid> AssignedDevs { get; set; } = new();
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
        public List<Guid> AssignedDevs { get; set; } = new();
    }

    public class DevAtribuidoDto
    {
        public Guid Id { get; set; }
        public string Nome { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Cargo { get; set; } = "DEV";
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
        public int EmpresaId { get; set; }
        public string Empresa { get; set; } = string.Empty;
        public string AssinandoComoTexto =>
            !string.IsNullOrWhiteSpace(Empresa)
                ? $"{Nome} - {Cargo} - {Empresa}"
                : $"{Nome} - {Cargo}";
    }

    public class AssinaturaPerfilDto
    {
        public Guid UsuarioId { get; set; }
        public string Nome { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Cargo { get; set; } = string.Empty;
        public int EmpresaId { get; set; }
        public string Empresa { get; set; } = string.Empty;
        public string AssinandoComoTexto { get; set; } = string.Empty;
        public string? AssinaturaBase64 { get; set; }
        public bool PossuiAssinaturaSalva => !string.IsNullOrWhiteSpace(AssinaturaBase64);
    }

    public class SalvarAssinaturaPadraoRequest
    {
        public string? AssinaturaBase64 { get; set; }
    }

    public class AvaliarDodRequest
    {
        [JsonConverter(typeof(JsonStringEnumConverter))]
        public TpDecisaoDod DecisaoParecer { get; set; } = TpDecisaoDod.APROVADO_POR_QA;
        public string? JustificativaTecnica { get; set; }
        public string? AssinaturaBase64 { get; set; }
        public bool SalvarAssinatura { get; set; }
        public bool TermoAceito { get; set; }
    }

    public class AvaliacaoDodDto
    {
        public int Id { get; set; }
        public string Decisao { get; set; } = string.Empty;
        public string JustificativaTecnica { get; set; } = string.Empty;
        public string HashAssinatura { get; set; } = string.Empty;
        public string? AssinaturaBase64 { get; set; }
        public bool TermoAceito { get; set; } = true;
        public DateTime AssinadoEm { get; set; }
        public string AssinadoEmFormatado { get; set; } = string.Empty;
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
        public AutorExecucaoDto? CriadoPor { get; set; }
        public AutorExecucaoDto? ExecutadoPor { get; set; }
        public List<DevAtribuidoDto> AssignedDevs { get; set; } = new();
        public int TotalPassos { get; set; }
        public List<PassoTesteDto> Passos { get; set; } = new();
        public string StatusUrl { get; set; } = string.Empty;
        public string LiveUrl { get; set; } = string.Empty;
        public string VideoUrl { get; set; } = string.Empty;
        public string RelatorioUrl { get; set; } = string.Empty;
        public string ExportarRelatorioUrl { get; set; } = string.Empty;

        internal ExecucaoIniciadaDto ComBaseUrl(string baseUrl)
        {
            var clone = (ExecucaoIniciadaDto)MemberwiseClone();
            clone.StatusUrl = UrlPublicaHelper.Resolver(StatusUrl, baseUrl);
            clone.LiveUrl = UrlPublicaHelper.Resolver(LiveUrl, baseUrl);
            clone.VideoUrl = UrlPublicaHelper.Resolver(VideoUrl, baseUrl);
            clone.RelatorioUrl = UrlPublicaHelper.Resolver(RelatorioUrl, baseUrl);
            clone.ExportarRelatorioUrl = UrlPublicaHelper.Resolver(ExportarRelatorioUrl, baseUrl);
            return clone;
        }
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
        public string TaxaSucessoTexto { get; set; } = "0% (0/0)";
        public string? FocoTeste { get; set; }
        public string? Impacto { get; set; }
        public DateTime IniciadoEm { get; set; }
        public DateTime? FinalizadoEm { get; set; }
        public string DataExecucao { get; set; } = string.Empty;
        public string HoraExecucao { get; set; } = string.Empty;
        public string DataHoraExecucaoFormatada { get; set; } = string.Empty;
        public long DuracaoTotalMs { get; set; }
        public string DuracaoFormatada { get; set; } = "0.0s";
        public int TotalPassos { get; set; }
        public int PassosAprovados { get; set; }
        public int PassosFalhos { get; set; }
        public string ExecutadoPorNome { get; set; } = "Execução Automatizada";
        public string ExecutadoPorCargo { get; set; } = string.Empty;
        public AutorExecucaoDto? CriadoPor { get; set; }
        public AutorExecucaoDto? ExecutadoPor { get; set; }
        public List<DevAtribuidoDto> AssignedDevs { get; set; } = new();
        public AvaliacaoDodDto? AvaliacaoDod { get; set; }
        public string LiveUrl { get; set; } = string.Empty;
        public string? VideoUrl { get; set; }
        public string RelatorioUrl { get; set; } = string.Empty;
        public string ExportarRelatorioUrl { get; set; } = string.Empty;

        internal ExecucaoResumoDto ComBaseUrl(string baseUrl)
        {
            var clone = (ExecucaoResumoDto)MemberwiseClone();
            clone.LiveUrl = UrlPublicaHelper.Resolver(LiveUrl, baseUrl);
            clone.VideoUrl = UrlPublicaHelper.ResolverOpcional(VideoUrl, baseUrl);
            clone.RelatorioUrl = UrlPublicaHelper.Resolver(RelatorioUrl, baseUrl);
            clone.ExportarRelatorioUrl = UrlPublicaHelper.Resolver(ExportarRelatorioUrl, baseUrl);
            return clone;
        }
    }

    /// <summary>
    /// Histórico de logs focado exclusivamente nos testes executados, quem executou e quando.
    /// </summary>
    public class HistoricoLogTesteDto
    {
        public int ExecucaoId { get; set; }
        public int? PlanoTesteId { get; set; }
        public int? ProjetoId { get; set; }
        public string? ProjetoNome { get; set; }
        public string TituloTeste { get; set; } = string.Empty;
        public string UrlAlvo { get; set; } = string.Empty;
        public string FocoTeste { get; set; } = "Caminho Feliz";
        public string Impacto { get; set; } = "Médio";
        public string StatusTeste { get; set; } = "PENDENTE";
        public string StatusBadge { get; set; } = "PENDENTE";
        public string StatusDod { get; set; } = "PENDENTE";
        public int TotalPassos { get; set; }
        public int PassosAprovados { get; set; }
        public int PassosFalhos { get; set; }
        public int TaxaSucessoPercentual { get; set; }
        public string TaxaSucessoTexto { get; set; } = "0% (0/0)";
        public Guid? ExecutadoPorId { get; set; }
        public string ExecutadoPorNome { get; set; } = "Execução Automatizada";
        public string ExecutadoPorCargo { get; set; } = string.Empty;
        public string ExecutadoPorEmail { get; set; } = string.Empty;
        public string ExecutadoPorResumo { get; set; } = "Execução Automatizada";
        public string CargoUsuarioSolicitante { get; set; } = string.Empty;
        public AutorExecucaoDto? CriadoPor { get; set; }
        public List<DevAtribuidoDto> AssignedDevs { get; set; } = new();
        public AvaliacaoDodDto? AvaliacaoDod { get; set; }
        public string? AssinaturaQaBase64 { get; set; }
        public DateTime IniciadoEm { get; set; }
        public DateTime? FinalizadoEm { get; set; }
        public string DataExecucao { get; set; } = string.Empty;
        public string HoraExecucao { get; set; } = string.Empty;
        public string DataHoraExecucaoFormatada { get; set; } = string.Empty;
        public long DuracaoTotalMs { get; set; }
        public string DuracaoFormatada { get; set; } = "0.0s";
        public List<HistoricoPassoLogDto> Passos { get; set; } = new();
        public List<string> Logs { get; set; } = new();
        public string RelatorioUrl { get; set; } = string.Empty;
        public string ExportarRelatorioUrl { get; set; } = string.Empty;

        internal HistoricoLogTesteDto ComBaseUrl(string baseUrl)
        {
            var clone = (HistoricoLogTesteDto)MemberwiseClone();
            clone.RelatorioUrl = UrlPublicaHelper.Resolver(RelatorioUrl, baseUrl);
            clone.ExportarRelatorioUrl = UrlPublicaHelper.Resolver(ExportarRelatorioUrl, baseUrl);
            return clone;
        }
    }

    public class HistoricoPassoLogDto
    {
        public int Numero { get; set; }
        public string Codigo { get; set; } = string.Empty;
        public string Titulo { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string StatusBadge { get; set; } = string.Empty;
        public bool CriterioMinimo { get; set; }
        public string DuracaoSegundosTexto { get; set; } = "0.0s";
        public string? Erro { get; set; }
    }

    /// <summary>
    /// Relatório estruturado completo da tela "Detalhe do teste" (vídeo com marcadores, roteiro manual e resultados).
    /// </summary>
    public class RelatorioDetalheTesteDto
    {
        public int ExecucaoId { get; set; }
        public int? PlanoTesteId { get; set; }
        public int? ProjetoId { get; set; }
        public string? ProjetoNome { get; set; }
        public string CategoriaTopo { get; set; } = "Detalhe do teste";
        public string Titulo { get; set; } = string.Empty;
        public string Subtitulo { get; set; } =
            "Inspeção detalhada de telemetria visual, rastreamento de interação Playwright e validações de estado do DOM";
        public string UrlAlvo { get; set; } = string.Empty;
        public string StatusGeral { get; set; } = string.Empty;
        public string CompartilharUrl { get; set; } = string.Empty;
        public string ExportarHtmlUrl { get; set; } = string.Empty;
        public string VideoUrl { get; set; } = string.Empty;
        public string VideoDownloadUrl { get; set; } = string.Empty;
        public SessaoVideoRelatorioDto SessaoVideo { get; set; } = new();
        public List<ItemRoteiroValidacaoDto> RoteiroValidacaoManual { get; set; } = new();
        public ResumoResultadoRelatorioDto ResultadoTeste { get; set; } = new();
        public AutorExecucaoDto? CriadoPor { get; set; }
        public AutorExecucaoDto? ExecutadoPor { get; set; }
        public List<DevAtribuidoDto> AssignedDevs { get; set; } = new();
        public AvaliacaoDodDto? AssinaturaDocumento { get; set; }

        internal RelatorioDetalheTesteDto ComBaseUrl(string baseUrl)
        {
            var clone = (RelatorioDetalheTesteDto)MemberwiseClone();
            clone.CompartilharUrl = UrlPublicaHelper.Resolver(CompartilharUrl, baseUrl);
            clone.ExportarHtmlUrl = UrlPublicaHelper.Resolver(ExportarHtmlUrl, baseUrl);
            clone.VideoUrl = UrlPublicaHelper.Resolver(VideoUrl, baseUrl);
            clone.VideoDownloadUrl = UrlPublicaHelper.Resolver(VideoDownloadUrl, baseUrl);
            clone.SessaoVideo = SessaoVideo.ComBaseUrl(baseUrl);
            clone.ResultadoTeste = ResultadoTeste.ComBaseUrl(baseUrl);
            return clone;
        }
    }

    public class SessaoVideoRelatorioDto
    {
        public string TituloSessao { get; set; } = string.Empty;
        public string QualidadeBadge { get; set; } = "HD 1080P";
        public DateTime DataExecucao { get; set; }
        public string DataExecucaoFormatada { get; set; } = string.Empty;
        public long DuracaoTotalMs { get; set; }
        public string DuracaoFormatada { get; set; } = "00:00.0";
        public string VideoUrl { get; set; } = string.Empty;
        public string VideoDownloadUrl { get; set; } = string.Empty;
        public List<MarcadorTimelineVideoDto> MarcadoresTimeline { get; set; } = new();

        internal SessaoVideoRelatorioDto ComBaseUrl(string baseUrl)
        {
            var clone = (SessaoVideoRelatorioDto)MemberwiseClone();
            clone.VideoUrl = UrlPublicaHelper.Resolver(VideoUrl, baseUrl);
            clone.VideoDownloadUrl = UrlPublicaHelper.Resolver(VideoDownloadUrl, baseUrl);
            return clone;
        }
    }

    public class MarcadorTimelineVideoDto
    {
        public int NumeroPasso { get; set; }
        public string Codigo { get; set; } = string.Empty;
        public string Rotulo { get; set; } = string.Empty;
        public string TempoFormatado { get; set; } = "0:00";
        public double TempoSegundos { get; set; }
    }

    public class ItemRoteiroValidacaoDto
    {
        public int Numero { get; set; }
        public string Codigo { get; set; } = string.Empty;
        public string AcaoInstrucao { get; set; } = string.Empty;
        public string DadosEntrada { get; set; } = string.Empty;
        public string ResultadoEsperado { get; set; } = string.Empty;
        public bool CriterioMinimo { get; set; }
    }

    public class ResumoResultadoRelatorioDto
    {
        public int TaxaSucessoPercentual { get; set; }
        public string TaxaSucessoTexto { get; set; } = string.Empty;
        public int PassaramQuantidade { get; set; }
        public string PassaramTexto { get; set; } = string.Empty;
        public int NaoPassaramQuantidade { get; set; }
        public string NaoPassaramTexto { get; set; } = string.Empty;
        public ContadoresFiltroRelatorioDto Filtros { get; set; } = new();
        public List<ItemResultadoPassoRelatorioDto> Passos { get; set; } = new();

        internal ResumoResultadoRelatorioDto ComBaseUrl(string baseUrl)
        {
            var clone = (ResumoResultadoRelatorioDto)MemberwiseClone();
            clone.Passos = Passos.Select(p => p.ComBaseUrl(baseUrl)).ToList();
            return clone;
        }
    }

    public class ContadoresFiltroRelatorioDto
    {
        public int Todos { get; set; }
        public int Passaram { get; set; }
        public int NaoPassaram { get; set; }
    }

    public class ItemResultadoPassoRelatorioDto
    {
        public int Numero { get; set; }
        public string NumeroFormatado { get; set; } = string.Empty;
        public string Codigo { get; set; } = string.Empty;
        public string Titulo { get; set; } = string.Empty;
        public string Subtitulo { get; set; } = string.Empty;
        public long DuracaoMs { get; set; }
        public string DuracaoSegundosTexto { get; set; } = "0.0s";
        public bool Passou { get; set; }
        public string StatusBadge { get; set; } = "PASSOU";
        public bool CriterioMinimo { get; set; }
        public string? MensagemErro { get; set; }
        public double TempoVideoSegundos { get; set; }
        public string? ScreenshotAntesUrl { get; set; }
        public string? ScreenshotDepoisUrl { get; set; }

        internal ItemResultadoPassoRelatorioDto ComBaseUrl(string baseUrl)
        {
            var clone = (ItemResultadoPassoRelatorioDto)MemberwiseClone();
            clone.ScreenshotAntesUrl = UrlPublicaHelper.ResolverOpcional(ScreenshotAntesUrl, baseUrl);
            clone.ScreenshotDepoisUrl = UrlPublicaHelper.ResolverOpcional(ScreenshotDepoisUrl ?? ScreenshotAntesUrl, baseUrl);
            return clone;
        }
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
        public AutorExecucaoDto? CriadoPor { get; set; }
        public List<DevAtribuidoDto> AssignedDevs { get; set; } = new();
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
