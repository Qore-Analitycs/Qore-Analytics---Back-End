using QoreAnalytics.DTOs.PlanosTesteDto.GerarPlanoTesteDto;

namespace QoreAnalytics.Interfaces
{
    public class GitHubDiffContextoDto
    {
        public string UrlOriginal { get; set; } = string.Empty;
        public string UrlRepositorio { get; set; } = string.Empty;
        public string HashCommit { get; set; } = string.Empty;
        public string NomeBranch { get; set; } = "main";
        public string NomeAutor { get; set; } = string.Empty;
        public string Mensagem { get; set; } = string.Empty;
        public List<string> ArquivosAlterados { get; set; } = new();
        public string ResumoDiff { get; set; } = string.Empty;

        public GitHubCommitInfoDto ParaCommitInfo() => new()
        {
            UrlRepositorio = UrlRepositorio,
            HashCommit = HashCommit,
            NomeBranch = NomeBranch,
            NomeAutor = NomeAutor,
            Mensagem = Mensagem
        };
    }

    /// <summary>
    /// Seam para extração de arquivos alterados e diff unificado a partir de URL de PR, Commit ou Repositório do GitHub.
    /// </summary>
    public interface IGitHubDiffPort
    {
        Task<GitHubDiffContextoDto?> ExtrairContextoAsync(
            string? urlPullRequestOuCommit,
            string? githubToken = null,
            CancellationToken ct = default);
    }
}
