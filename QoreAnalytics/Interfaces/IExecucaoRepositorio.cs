using QoreAnalytics.DTOs.PlanosTesteDto.GerarPlanoTesteDto;
using QoreAnalytics.DTOs.PlaywrightDto;
using QoreAnalytics.Enums;
using System.Net;

namespace QoreAnalytics.Interfaces
{
    public class CriarExecucaoDbCommand
    {
        public int? PlanoTesteId { get; set; }
        public int? ProjetoId { get; set; }
        public string Titulo { get; set; } = string.Empty;
        public string UrlAlvo { get; set; } = string.Empty;
        public string? FocoTeste { get; set; }
        public string? Impacto { get; set; }
        public List<string> ArquivosAlterados { get; set; } = new();
        public List<string> PreCondicoes { get; set; } = new();
        public List<string> CriteriosMinimosAceitacao { get; set; } = new();
        public List<RequisitoDto> MatrizRastreabilidade { get; set; } = new();
        public GitHubCommitInfoDto? CommitInfo { get; set; }
        public string? ModeloIaUtilizado { get; set; }
        public string? PromptOrigem { get; set; }
        public string ModoExecucao { get; set; } = "executar-passos";
        public List<PassoTesteDto> Passos { get; set; } = new();
        public Guid? UsuarioId { get; set; }
        public List<DevAtribuidoDto> AssignedDevs { get; set; } = new();
        public IPAddress EnderecoIp { get; set; } = IPAddress.Loopback;
        public string? AgenteUsuario { get; set; }
    }

    public class SalvarRoteiroDbCommand
    {
        public int ProjetoId { get; set; }
        public string Titulo { get; set; } = string.Empty;
        public string UrlAlvo { get; set; } = string.Empty;
        public string? PromptOrigem { get; set; }
        public List<PassoTesteDto> Passos { get; set; } = new();
        public Guid? UsuarioId { get; set; }
        public List<DevAtribuidoDto> AssignedDevs { get; set; } = new();
        public IPAddress EnderecoIp { get; set; } = IPAddress.Loopback;
        public string? AgenteUsuario { get; set; }
    }

    public class ExecucaoInicialCriada
    {
        public int ExecucaoId { get; set; }
        public int? PlanoTesteId { get; set; }
        public int? ProjetoId { get; set; }
        public string? ProjetoNome { get; set; }
        public AutorExecucaoDto? CriadoPor { get; set; }
        public AutorExecucaoDto? ExecutadoPor { get; set; }
        public List<DevAtribuidoDto> AssignedDevs { get; set; } = new();
        public Dictionary<int, int> PassoTesteIdPorNumero { get; set; } = new();
    }

    public class AtualizarPassoExecucaoDbCommand
    {
        public int ExecucaoId { get; set; }
        public short NumeroPasso { get; set; }
        public TpStatusPasso StatusPasso { get; set; }
        public int DuracaoMs { get; set; }
        public int TimestampRelativoMs { get; set; }
        public string? CaminhoCapturaTela { get; set; }
        public string? DetalhesErro { get; set; }
    }

    public class MidiaExecucaoDbItem
    {
        public TpTipoMidia TipoMidia { get; set; }
        public string CaminhoArmazenamento { get; set; } = string.Empty;
        public long TamanhoBytes { get; set; }
    }

    public class FinalizarExecucaoDbCommand
    {
        public int ExecucaoId { get; set; }
        public RelatorioExecucaoMcpDto Relatorio { get; set; } = null!;
        public List<MidiaExecucaoDbItem> Midias { get; set; } = new();
        public string? VideoBase64Backup { get; set; }
    }

    public class RegistrarAvaliacaoDodDbCommand
    {
        public int ExecucaoId { get; set; }
        public Guid UsuarioId { get; set; }
        public TpDecisaoDod DecisaoParecer { get; set; }
        public string? JustificativaTecnica { get; set; }
        public string? AssinaturaBase64 { get; set; }
        public bool SalvarAssinatura { get; set; }
        public bool TermoAceito { get; set; }
        public IPAddress EnderecoIp { get; set; } = IPAddress.Loopback;
        public string? AgenteUsuario { get; set; }
    }

    /// <summary>
    /// Seam de persistência relacional para planos gerados, execuções, mídias, autoria e homologação DoD.
    /// </summary>
    public interface IExecucaoRepositorio
    {
        Task<AutorExecucaoDto?> ObterAutorPorIdAsync(Guid usuarioId, CancellationToken ct = default);
        Task<AssinaturaPerfilDto?> ObterAssinaturaPerfilAsync(Guid usuarioId, CancellationToken ct = default);
        Task<AssinaturaPerfilDto> SalvarAssinaturaPadraoUsuarioAsync(Guid usuarioId, string? assinaturaBase64, CancellationToken ct = default);
        Task<ExecucaoInicialCriada> CriarExecucaoInicialAsync(CriarExecucaoDbCommand command, CancellationToken ct = default);
        Task<PlanoListAllDto> SalvarPlanoRoteiroAsync(SalvarRoteiroDbCommand command, CancellationToken ct = default);
        Task<List<DevAtribuidoDto>> ObterDevsDoPlanoAsync(int planoTesteId, CancellationToken ct = default);
        Task AtualizarPassoExecucaoAsync(AtualizarPassoExecucaoDbCommand command, CancellationToken ct = default);
        Task<string> FinalizarExecucaoAsync(FinalizarExecucaoDbCommand command, CancellationToken ct = default);
        Task<List<ExecucaoResumoDto>> ListarExecucoesAsync(int? projetoId, Guid? usuarioId, EscopoAcessoUsuario? escopo = null, CancellationToken ct = default);
        Task<List<HistoricoLogTesteDto>> ListarHistoricoLogsAsync(int? projetoId, Guid? usuarioId, EscopoAcessoUsuario? escopo = null, CancellationToken ct = default);
        Task<RelatorioExecucaoMcpDto?> ObterExecucaoDetalhadaAsync(int execucaoId, CancellationToken ct = default);
        Task<AvaliacaoDodDto> RegistrarAvaliacaoDodAsync(RegistrarAvaliacaoDodDbCommand command, CancellationToken ct = default);
        Task<List<PlanoListAllDto>> ListarPlanosAsync(int? projetoId, EscopoAcessoUsuario? escopo = null, CancellationToken ct = default);
        Task<PlanoListAllDto?> ObterPlanoPorIdAsync(int planoId, CancellationToken ct = default);
        Task<int> RecuperarExecucoesOrfasStartupAsync(CancellationToken ct = default);
        Task GarantirSchemaAtualizadoAsync(CancellationToken ct = default);
        Task<string?> ObterVideoBase64BackupAsync(int execucaoId, CancellationToken ct = default);
        Task SalvarVideoBase64BackupAsync(int execucaoId, string videoBase64, CancellationToken ct = default);
    }
}
