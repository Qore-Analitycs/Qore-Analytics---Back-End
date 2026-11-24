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

    public class GitHubUrlParseDto
    {
        public string Owner { get; set; } = string.Empty;
        public string Repo { get; set; } = string.Empty;
        public string UrlRepositorio { get; set; } = string.Empty;
        public string? BranchDetectada { get; set; }
        public string? CommitDetectado { get; set; }
        public string? PullRequestDetectado { get; set; }
    }

    public class GitHubCommitOpcaoDto
    {
        public string Sha { get; set; } = string.Empty;
        public string ShortSha { get; set; } = string.Empty;
        public string Titulo { get; set; } = string.Empty;
        public string Mensagem { get; set; } = string.Empty;
        public string Autor { get; set; } = string.Empty;
        public DateTimeOffset? Data { get; set; }
    }

    public class GitHubInspecaoRespostaDto
    {
        public bool Valido { get; set; } = true;
        public string Owner { get; set; } = string.Empty;
        public string Repositorio { get; set; } = string.Empty;
        public string UrlRepositorio { get; set; } = string.Empty;
        public string BranchSelecionada { get; set; } = string.Empty;
        public string CommitSelecionado { get; set; } = string.Empty;
        public List<string> Branches { get; set; } = new();
        public List<GitHubCommitOpcaoDto> Commits { get; set; } = new();
    }

    /// <summary>
    /// Seam para inspeção de link do GitHub (branches + commits) e extração de diff unificado para geração de testes.
    /// </summary>
    public interface IGitHubDiffPort
    {
        GitHubUrlParseDto? ParseUrl(string? url);

        Task<GitHubInspecaoRespostaDto> InspecionarRepositorioAsync(
            string? url,
            string? branch = null,
            string? githubToken = null,
            CancellationToken ct = default);

        Task<GitHubDiffContextoDto?> ExtrairContextoAsync(
            string? urlPullRequestOuCommit,
            string? githubToken = null,
            CancellationToken ct = default);

        Task<GitHubDiffContextoDto?> ExtrairContextoAsync(
            string? urlPullRequestOuCommit,
            string? branch,
            string? commitSha,
            string? githubToken = null,
            CancellationToken ct = default);
    }
}
