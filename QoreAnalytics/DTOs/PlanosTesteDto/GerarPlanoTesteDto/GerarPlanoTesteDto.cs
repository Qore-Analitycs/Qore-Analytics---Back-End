namespace QoreAnalytics.DTOs.PlanosTesteDto.GerarPlanoTesteDto
{
    /// <summary>
    /// Entrada do planejador IA para preencher a tela de Criação de Teste E2E (Prompt livre e/ou Pull Request / Commit do GitHub).
    /// </summary>
    public class GerarRoteiroRequest
    {
        public int? ProjetoId { get; set; }
        public string? UrlPullRequest { get; set; }
        public string? Branch { get; set; }
        public string? CommitSha { get; set; }
        public string? UrlAlvo { get; set; }
        public string Prompt { get; set; } = string.Empty;
        public string? GithubToken { get; set; }
        public Guid? UsuarioId { get; set; }
        public List<Guid> AssignedDevs { get; set; } = new();
    }

    public class GitHubCommitInfoDto
    {
        public string UrlRepositorio { get; set; } = string.Empty;
        public string HashCommit { get; set; } = string.Empty;
        public string NomeBranch { get; set; } = "main";
        public string NomeAutor { get; set; } = string.Empty;
        public string Mensagem { get; set; } = string.Empty;
    }

    public class GerarPlanoTesteDto
    {
        public int? ProjetoId { get; set; }
        public string Titulo { get; set; } = "";
        public string Commit { get; set; } = "N/A";
        public string Nome { get; set; } = "";
        public string Data { get; set; } = DateTime.Now.ToString("dd/MM/yyyy");
        public string FocoTeste { get; set; } = "Caminho Feliz e Validação";
        public int TotalArquivosAlterados => ArquivosAlterados?.Count ?? 0;
        public List<string> ArquivosAlterados { get; set; } = new();
        public string Impacto { get; set; } = "Médio";
        public List<string> PreCondicoes { get; set; } = new();
        public List<string> CriteriosMinimosAceitacao { get; set; } = new();
        public string UrlAlvo { get; set; } = "";
        public Guid? CriadoPorUsuarioId { get; set; }
        public List<Guid> AssignedDevs { get; set; } = new();
        public List<PassoTesteDto> Passos { get; set; } = new();
    }
}
