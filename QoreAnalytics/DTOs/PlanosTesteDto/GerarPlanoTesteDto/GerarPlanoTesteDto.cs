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
        public string UrlAlvo { get; set; } = "";
        public DateTime DataTeste { get; set; } = DateTime.UtcNow;
        public string DataTesteFormatada { get; set; } = DateTime.Now.ToString("dd/MM/yyyy");
        public string Resumo { get; set; } = "";
        public string FocoTeste { get; set; } = "Caminho Feliz e Validação";
        public string Impacto { get; set; } = "Médio";
        public List<string> ArquivosAlterados { get; set; } = new();
        public List<string> PreCondicoes { get; set; } = new();
        public List<string> CriteriosMinimosAceitacao { get; set; } = new();
        public GitHubCommitInfoDto? CommitInfo { get; set; }
        public List<RequisitoDto> MatrizRastreabilidade { get; set; } = new();
        public List<PassoTesteDto> Passos { get; set; } = new();
    }
}
