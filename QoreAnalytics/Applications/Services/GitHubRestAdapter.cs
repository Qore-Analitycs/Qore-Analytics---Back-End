using QoreAnalytics.Interfaces;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace QoreAnalytics.Applications.Services
{
    /// <summary>
    /// Adapter para consulta de Pull Requests, Commits e Diffs via GitHub REST API v3.
    /// </summary>
    public class GitHubRestAdapter : IGitHubDiffPort
    {
        private const int MaxPatchChars = 12000;

        private static readonly Regex RegexPr = new(
            @"github\.com/(?<owner>[^/\s]+)/(?<repo>[^/\s]+)/pull/(?<pr>\d+)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex RegexCommit = new(
            @"github\.com/(?<owner>[^/\s]+)/(?<repo>[^/\s]+)/commit/(?<sha>[0-9a-fA-F]{7,40})",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex RegexRepo = new(
            @"github\.com/(?<owner>[^/\s]+)/(?<repo>[^/\s#?]+)(?:/tree/(?<branch>[^/\s#?]+))?",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private readonly HttpClient _httpClient;

        public GitHubRestAdapter(HttpClient httpClient)
        {
            _httpClient = httpClient;
        }

        public async Task<GitHubDiffContextoDto?> ExtrairContextoAsync(
            string? urlPullRequestOuCommit,
            string? githubToken = null,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(urlPullRequestOuCommit))
            {
                return null;
            }

            var urlLimpa = urlPullRequestOuCommit.Trim();

            try
            {
                var matchPr = RegexPr.Match(urlLimpa);
                if (matchPr.Success)
                {
                    return await ExtrairDePullRequestAsync(
                        urlLimpa,
                        matchPr.Groups["owner"].Value,
                        LimparRepo(matchPr.Groups["repo"].Value),
                        matchPr.Groups["pr"].Value,
                        githubToken,
                        ct);
                }

                var matchCommit = RegexCommit.Match(urlLimpa);
                if (matchCommit.Success)
                {
                    return await ExtrairDeCommitAsync(
                        urlLimpa,
                        matchCommit.Groups["owner"].Value,
                        LimparRepo(matchCommit.Groups["repo"].Value),
                        matchCommit.Groups["sha"].Value,
                        "main",
                        githubToken,
                        ct);
                }

                var matchRepo = RegexRepo.Match(urlLimpa);
                if (matchRepo.Success)
                {
                    var branch = matchRepo.Groups["branch"].Success
                        ? matchRepo.Groups["branch"].Value
                        : "HEAD";
                    return await ExtrairDeCommitAsync(
                        urlLimpa,
                        matchRepo.Groups["owner"].Value,
                        LimparRepo(matchRepo.Groups["repo"].Value),
                        branch,
                        branch == "HEAD" ? "main" : branch,
                        githubToken,
                        ct);
                }
            }
            catch
            {
                // Degradação graciosa: se o GitHub estiver inacessível ou privado sem token, devolve contexto mínimo da URL
            }

            return new GitHubDiffContextoDto
            {
                UrlOriginal = urlLimpa,
                UrlRepositorio = urlLimpa,
                Mensagem = $"Referência Git informada: {urlLimpa}"
            };
        }

        private async Task<GitHubDiffContextoDto?> ExtrairDePullRequestAsync(
            string urlOriginal,
            string owner,
            string repo,
            string prNumber,
            string? token,
            CancellationToken ct)
        {
            using var prDoc = await GetJsonAsync($"repos/{owner}/{repo}/pulls/{prNumber}", token, ct);
            if (prDoc == null) return null;

            var root = prDoc.RootElement;
            var titulo = LerString(root, "title") ?? $"PR #{prNumber}";
            var corpo = LerString(root, "body") ?? string.Empty;
            var autor = root.TryGetProperty("user", out var u) ? (LerString(u, "login") ?? "github") : "github";
            var sha = root.TryGetProperty("head", out var h) ? (LerString(h, "sha") ?? string.Empty) : string.Empty;
            var branch = root.TryGetProperty("head", out var hb) ? (LerString(hb, "ref") ?? "main") : "main";

            var arquivos = new List<string>();
            var sbDiff = new StringBuilder();
            sbDiff.AppendLine($"Pull Request #{prNumber}: {titulo}");
            if (!string.IsNullOrWhiteSpace(corpo))
            {
                sbDiff.AppendLine($"Descrição do PR: {corpo}");
            }

            using var filesDoc = await GetJsonAsync($"repos/{owner}/{repo}/pulls/{prNumber}/files?per_page=50", token, ct);
            if (filesDoc != null && filesDoc.RootElement.ValueKind == JsonValueKind.Array)
            {
                ExtrairArquivosEPatch(filesDoc.RootElement, arquivos, sbDiff);
            }

            return new GitHubDiffContextoDto
            {
                UrlOriginal = urlOriginal,
                UrlRepositorio = $"https://github.com/{owner}/{repo}",
                HashCommit = NormalizarHash(sha),
                NomeBranch = branch,
                NomeAutor = autor,
                Mensagem = titulo,
                ArquivosAlterados = arquivos,
                ResumoDiff = Truncar(sbDiff.ToString(), MaxPatchChars)
            };
        }

        private async Task<GitHubDiffContextoDto?> ExtrairDeCommitAsync(
            string urlOriginal,
            string owner,
            string repo,
            string shaOuRef,
            string branchPadrao,
            string? token,
            CancellationToken ct)
        {
            using var commitDoc = await GetJsonAsync($"repos/{owner}/{repo}/commits/{shaOuRef}", token, ct);
            if (commitDoc == null) return null;

            var root = commitDoc.RootElement;
            var sha = LerString(root, "sha") ?? shaOuRef;
            var mensagem = "Commit " + sha;
            var autor = "github";

            if (root.TryGetProperty("commit", out var commitObj))
            {
                mensagem = LerString(commitObj, "message") ?? mensagem;
                if (commitObj.TryGetProperty("author", out var autorObj))
                {
                    autor = LerString(autorObj, "name") ?? autor;
                }
            }

            var arquivos = new List<string>();
            var sbDiff = new StringBuilder();
            sbDiff.AppendLine($"Commit {sha}: {mensagem}");

            if (root.TryGetProperty("files", out var filesEl) && filesEl.ValueKind == JsonValueKind.Array)
            {
                ExtrairArquivosEPatch(filesEl, arquivos, sbDiff);
            }

            return new GitHubDiffContextoDto
            {
                UrlOriginal = urlOriginal,
                UrlRepositorio = $"https://github.com/{owner}/{repo}",
                HashCommit = NormalizarHash(sha),
                NomeBranch = branchPadrao,
                NomeAutor = autor,
                Mensagem = mensagem.Split('\n')[0].Trim(),
                ArquivosAlterados = arquivos,
                ResumoDiff = Truncar(sbDiff.ToString(), MaxPatchChars)
            };
        }

        private static void ExtrairArquivosEPatch(JsonElement filesArray, List<string> arquivos, StringBuilder sbDiff)
        {
            foreach (var file in filesArray.EnumerateArray())
            {
                var filename = LerString(file, "filename");
                if (string.IsNullOrWhiteSpace(filename)) continue;

                arquivos.Add(filename);
                var status = LerString(file, "status") ?? "modified";
                sbDiff.AppendLine($"\n--- Arquivo: {filename} ({status}) ---");

                var patch = LerString(file, "patch");
                if (!string.IsNullOrWhiteSpace(patch) && sbDiff.Length < MaxPatchChars)
                {
                    sbDiff.AppendLine(Truncar(patch, 1800));
                }
            }
        }

        private async Task<JsonDocument?> GetJsonAsync(string relativeUrl, string? token, CancellationToken ct)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, relativeUrl);
            req.Headers.UserAgent.ParseAdd("QoreAnalytics-QA/1.0");
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

            if (!string.IsNullOrWhiteSpace(token))
            {
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
            }

            using var resp = await _httpClient.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode) return null;

            var stream = await resp.Content.ReadAsStreamAsync(ct);
            return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        }

        private static string LimparRepo(string repo) =>
            repo.EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? repo[..^4] : repo;

        private static string NormalizarHash(string? sha)
        {
            if (string.IsNullOrWhiteSpace(sha)) return "0000000";
            var limpo = sha.Trim();
            return limpo.Length > 64 ? limpo[..64] : (limpo.Length < 7 ? limpo.PadRight(7, '0') : limpo);
        }

        private static string? LerString(JsonElement el, string prop) =>
            el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        private static string Truncar(string texto, int max) =>
            texto.Length <= max ? texto : texto[..max] + "\n... (diff truncado)";
    }
}
