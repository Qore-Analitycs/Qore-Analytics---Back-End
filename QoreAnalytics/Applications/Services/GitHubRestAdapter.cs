using QoreAnalytics.Exceptions;
using QoreAnalytics.Interfaces;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace QoreAnalytics.Applications.Services
{
    /// <summary>
    /// Adapter unificado para validação e inspeção automática de links do GitHub (branches + commits) e extração de diff.
    /// </summary>
    public class GitHubRestAdapter : IGitHubDiffPort
    {
        private const string MensagemLinkInvalido = "Link inválido";
        private const int MaxPatchChars = 12000;

        private static readonly HashSet<string> RotasReservadasGitHub = new(StringComparer.OrdinalIgnoreCase)
        {
            "settings", "orgs", "organizations", "features", "marketplace", "explore",
            "topics", "trending", "collections", "events", "sponsors", "login", "signup",
            "pricing", "about", "security", "pulls", "issues", "notifications", "new",
            "codespaces", "search", " enterprises", "site", "customer-stories", "readme"
        };

        private static readonly Regex RegexUrlGitHub = new(
            @"^(?:https?://)?(?:www\.)?github\.com/(?<owner>[A-Za-z0-9](?:[A-Za-z0-9._-]*[A-Za-z0-9])?)/(?<repo>[A-Za-z0-9._-]+)(?:$|/(?<resto>[^\s#?]*))(?:\?[^\s#]*)?(?:#[^\s]*)?$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex RegexRestoPr = new(
            @"^pull/(?<pr>\d+)(?:/(?:files|commits|checks))?$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex RegexRestoCommit = new(
            @"^commit/(?<sha>[0-9a-fA-F]{7,40})$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex RegexRestoBranch = new(
            @"^(?:tree|commits)/(?<branch>.+)$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex RegexSha = new(
            @"(?<sha>[0-9a-fA-F]{7,40})",
            RegexOptions.Compiled);

        private static readonly Regex RegexDiffGit = new(
            @"^diff --git a/.+? b/(?<arquivo>.+?)\r?$",
            RegexOptions.Multiline | RegexOptions.Compiled);

        private readonly HttpClient _httpClient;

        public GitHubRestAdapter(HttpClient httpClient)
        {
            _httpClient = httpClient;
        }

        public GitHubUrlParseDto? ParseUrl(string? url)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                return null;
            }

            var match = RegexUrlGitHub.Match(url.Trim());
            if (!match.Success)
            {
                return null;
            }

            var owner = match.Groups["owner"].Value.Trim();
            var repo = LimparRepo(match.Groups["repo"].Value.Trim());

            if (string.IsNullOrWhiteSpace(owner) ||
                string.IsNullOrWhiteSpace(repo) ||
                RotasReservadasGitHub.Contains(owner) ||
                repo is "." or "..")
            {
                return null;
            }

            var resto = match.Groups["resto"].Success
                ? match.Groups["resto"].Value.Trim().Trim('/')
                : string.Empty;

            string? pr = null;
            string? commit = null;
            string? branch = null;

            if (!string.IsNullOrEmpty(resto) &&
                !resto.Equals("commits", StringComparison.OrdinalIgnoreCase) &&
                !resto.Equals("pulls", StringComparison.OrdinalIgnoreCase))
            {
                var mPr = RegexRestoPr.Match(resto);
                var mCommit = RegexRestoCommit.Match(resto);
                var mBranch = RegexRestoBranch.Match(resto);

                if (mPr.Success)
                {
                    pr = mPr.Groups["pr"].Value;
                }
                else if (mCommit.Success)
                {
                    commit = mCommit.Groups["sha"].Value;
                }
                else if (mBranch.Success)
                {
                    branch = Uri.UnescapeDataString(mBranch.Groups["branch"].Value.Trim().Trim('/'));
                    if (string.IsNullOrWhiteSpace(branch)) return null;
                }
                else
                {
                    return null;
                }
            }

            return new GitHubUrlParseDto
            {
                Owner = owner,
                Repo = repo,
                UrlRepositorio = $"https://github.com/{owner}/{repo}",
                BranchDetectada = branch,
                CommitDetectado = commit,
                PullRequestDetectado = pr
            };
        }

        public async Task<GitHubInspecaoRespostaDto> InspecionarRepositorioAsync(
            string? url,
            string? branch = null,
            string? githubToken = null,
            CancellationToken ct = default)
        {
            var parsed = ParseUrl(url) ?? throw new DomainException(MensagemLinkInvalido);
            var token = NormalizarToken(githubToken);
            var branchManual = NormalizarToken(branch);

            string? prBranch = null;
            string? prSha = null;

            if (!string.IsNullOrWhiteSpace(parsed.PullRequestDetectado) && branchManual == null)
            {
                (prBranch, prSha) = await ValidarEObterResumoPrAsync(parsed, parsed.PullRequestDetectado, token, ct);
            }

            var branchAlvo = branchManual ?? prBranch ?? parsed.BranchDetectada;

            var branchesTask = ObterBranchesValidandoAsync(parsed, token, ct);
            var commitsTask = ObterCommitsValidandoAsync(parsed, branchAlvo, token, limite: 20, ct);

            await Task.WhenAll(branchesTask, commitsTask);

            var branches = await branchesTask;
            var (commits, branchInferida) = await commitsTask;

            string commitSelecionado;
            var shaAlvo = branchManual == null ? (parsed.CommitDetectado ?? prSha) : null;

            if (!string.IsNullOrWhiteSpace(shaAlvo))
            {
                var existente = commits.FirstOrDefault(c =>
                    c.Sha.StartsWith(shaAlvo, StringComparison.OrdinalIgnoreCase) ||
                    shaAlvo.StartsWith(c.Sha, StringComparison.OrdinalIgnoreCase));

                if (existente != null)
                {
                    commitSelecionado = existente.Sha;
                }
                else
                {
                    var avulso = await ObterCommitUnicoValidandoAsync(parsed, shaAlvo, token, ct);
                    commits.Insert(0, avulso);
                    commitSelecionado = avulso.Sha;
                }
            }
            else
            {
                commitSelecionado = commits.FirstOrDefault()?.Sha ?? string.Empty;
            }

            var branchSelecionada = branchAlvo
                ?? branchInferida
                ?? EscolherBranchPadrao(branches);

            if (!string.IsNullOrWhiteSpace(branchSelecionada) &&
                !branches.Contains(branchSelecionada, StringComparer.Ordinal))
            {
                branches.Insert(0, branchSelecionada);
            }

            return new GitHubInspecaoRespostaDto
            {
                Valido = true,
                Owner = parsed.Owner,
                Repositorio = parsed.Repo,
                UrlRepositorio = parsed.UrlRepositorio,
                BranchSelecionada = branchSelecionada,
                CommitSelecionado = commitSelecionado,
                Branches = branches,
                Commits = commits
            };
        }

        public Task<GitHubDiffContextoDto?> ExtrairContextoAsync(
            string? urlPullRequestOuCommit,
            string? githubToken = null,
            CancellationToken ct = default)
        {
            return ExtrairContextoAsync(urlPullRequestOuCommit, branch: null, commitSha: null, githubToken, ct);
        }

        public async Task<GitHubDiffContextoDto?> ExtrairContextoAsync(
            string? urlPullRequestOuCommit,
            string? branch,
            string? commitSha,
            string? githubToken = null,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(urlPullRequestOuCommit))
            {
                return null;
            }

            var urlLimpa = urlPullRequestOuCommit.Trim();
            var parsed = ParseUrl(urlLimpa) ?? throw new DomainException(MensagemLinkInvalido);
            var token = NormalizarToken(githubToken);

            try
            {
                if (!string.IsNullOrWhiteSpace(parsed.PullRequestDetectado))
                {
                    var prCtx = await ExtrairDePullRequestAsync(urlLimpa, parsed, parsed.PullRequestDetectado, token, ct);
                    return prCtx ?? throw new DomainException(MensagemLinkInvalido);
                }

                var branchEfetiva = NormalizarToken(branch) ?? parsed.BranchDetectada ?? "main";
                var shaEfetivo = NormalizarToken(commitSha) ?? parsed.CommitDetectado;

                if (string.IsNullOrWhiteSpace(shaEfetivo))
                {
                    shaEfetivo = await DescobrirUltimoCommitShaAsync(parsed, branchEfetiva, token, ct);
                }

                if (!string.IsNullOrWhiteSpace(shaEfetivo))
                {
                    var commitCtx = await ExtrairDeCommitAsync(urlLimpa, parsed, shaEfetivo, branchEfetiva, token, ct);
                    if (commitCtx != null) return commitCtx;
                }
            }
            catch (DomainException)
            {
                throw;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                // Falha transitória de rede após URL sintaticamente válida
            }

            throw new DomainException(MensagemLinkInvalido);
        }

        private async Task<(string? Branch, string? Sha)> ValidarEObterResumoPrAsync(
            GitHubUrlParseDto parsed,
            string prNumber,
            string? token,
            CancellationToken ct)
        {
            try
            {
                using var resp = await SendGitHubAsync(
                    $"repos/{parsed.Owner}/{parsed.Repo}/pulls/{prNumber}",
                    token,
                    "application/vnd.github+json",
                    ct);

                if (resp.IsSuccessStatusCode)
                {
                    await using var stream = await resp.Content.ReadAsStreamAsync(ct);
                    using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
                    var root = doc.RootElement;
                    var sha = root.TryGetProperty("head", out var h) ? LerString(h, "sha") : null;
                    var br = root.TryGetProperty("head", out var hb) ? LerString(hb, "ref") : null;
                    return (br, sha);
                }

                if (resp.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized)
                {
                    throw new DomainException(MensagemLinkInvalido);
                }
            }
            catch (DomainException)
            {
                throw;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                // Fallback via .patch abaixo
            }

            var (statusPatch, textoPatch) = await BaixarTextoPublicoComStatusAsync(
                $"{parsed.UrlRepositorio}/pull/{prNumber}.patch",
                ct);
            if (statusPatch == HttpStatusCode.NotFound || string.IsNullOrWhiteSpace(textoPatch))
            {
                throw new DomainException(MensagemLinkInvalido);
            }

            var mSha = Regex.Match(textoPatch, @"^From (?<sha>[0-9a-fA-F]{7,40})\b", RegexOptions.Multiline);
            return (null, mSha.Success ? mSha.Groups["sha"].Value : null);
        }

        private async Task<List<string>> ObterBranchesValidandoAsync(
            GitHubUrlParseDto parsed,
            string? token,
            CancellationToken ct)
        {
            try
            {
                using var resp = await SendGitHubAsync(
                    $"repos/{parsed.Owner}/{parsed.Repo}/branches?per_page=50",
                    token,
                    "application/vnd.github+json",
                    ct);

                if (resp.IsSuccessStatusCode)
                {
                    await using var stream = await resp.Content.ReadAsStreamAsync(ct);
                    using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
                    return doc.RootElement.ValueKind == JsonValueKind.Array
                        ? doc.RootElement.EnumerateArray()
                            .Select(b => LerString(b, "name"))
                            .Where(b => !string.IsNullOrWhiteSpace(b))
                            .Cast<string>()
                            .Distinct(StringComparer.Ordinal)
                            .ToList()
                        : new List<string>();
                }

                if (resp.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized)
                {
                    throw new DomainException(MensagemLinkInvalido);
                }
            }
            catch (DomainException)
            {
                throw;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                // Continua para fallback público HTML em caso de rate-limit
            }

            var (statusHtml, html) = await BaixarTextoPublicoComStatusAsync($"{parsed.UrlRepositorio}/branches/all", ct);
            if (statusHtml == HttpStatusCode.NotFound || string.IsNullOrWhiteSpace(html))
            {
                throw new DomainException(MensagemLinkInvalido);
            }

            var branches = ExtrairBranchesDoHtml(parsed, html);
            return branches.Count > 0 ? branches : ["main"];
        }

        private async Task<(List<GitHubCommitOpcaoDto> Commits, string? BranchInferida)> ObterCommitsValidandoAsync(
            GitHubUrlParseDto parsed,
            string? branch,
            string? token,
            int limite,
            CancellationToken ct)
        {
            try
            {
                var rota = $"repos/{parsed.Owner}/{parsed.Repo}/commits?per_page={limite}";
                if (!string.IsNullOrWhiteSpace(branch))
                {
                    rota += $"&sha={Uri.EscapeDataString(branch)}";
                }

                using var resp = await SendGitHubAsync(rota, token, "application/vnd.github+json", ct);

                if (resp.IsSuccessStatusCode)
                {
                    await using var stream = await resp.Content.ReadAsStreamAsync(ct);
                    using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
                    return (ParsearCommitsApi(doc.RootElement), branch);
                }

                if (resp.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.UnprocessableEntity or HttpStatusCode.Unauthorized)
                {
                    throw new DomainException(MensagemLinkInvalido);
                }
            }
            catch (DomainException)
            {
                throw;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                // Continua para fallback Atom XML em caso de rate-limit
            }

            return await ListarCommitsViaAtomValidandoAsync(parsed, branch, limite, ct);
        }

        private async Task<GitHubCommitOpcaoDto> ObterCommitUnicoValidandoAsync(
            GitHubUrlParseDto parsed,
            string sha,
            string? token,
            CancellationToken ct)
        {
            try
            {
                using var resp = await SendGitHubAsync(
                    $"repos/{parsed.Owner}/{parsed.Repo}/commits/{Uri.EscapeDataString(sha)}",
                    token,
                    "application/vnd.github+json",
                    ct);

                if (resp.IsSuccessStatusCode)
                {
                    await using var stream = await resp.Content.ReadAsStreamAsync(ct);
                    using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
                    var item = ParsearCommitItemApi(doc.RootElement);
                    if (item != null) return item;
                }

                if (resp.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.UnprocessableEntity or HttpStatusCode.Unauthorized)
                {
                    throw new DomainException(MensagemLinkInvalido);
                }
            }
            catch (DomainException)
            {
                throw;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                // Fallback via .patch
            }

            var (statusPatch, textoPatch) = await BaixarTextoPublicoComStatusAsync(
                $"{parsed.UrlRepositorio}/commit/{Uri.EscapeDataString(sha)}.patch",
                ct);
            if (statusPatch == HttpStatusCode.NotFound || string.IsNullOrWhiteSpace(textoPatch))
            {
                throw new DomainException(MensagemLinkInvalido);
            }

            var ctx = ExtrairDePatchTexto(textoPatch, parsed.UrlRepositorio, parsed, sha, "main");
            var shortSha = ctx.HashCommit[..Math.Min(7, ctx.HashCommit.Length)];
            return new GitHubCommitOpcaoDto
            {
                Sha = ctx.HashCommit,
                ShortSha = shortSha,
                Titulo = $"{shortSha} - {ctx.Mensagem}",
                Mensagem = ctx.Mensagem,
                Autor = ctx.NomeAutor
            };
        }

        private async Task<GitHubDiffContextoDto?> ExtrairDePullRequestAsync(
            string urlOriginal,
            GitHubUrlParseDto parsed,
            string prNumber,
            string? token,
            CancellationToken ct)
        {
            using var prDoc = await GetJsonAsync($"repos/{parsed.Owner}/{parsed.Repo}/pulls/{prNumber}", token, ct);
            if (prDoc != null)
            {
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

                using var filesDoc = await GetJsonAsync($"repos/{parsed.Owner}/{parsed.Repo}/pulls/{prNumber}/files?per_page=50", token, ct);
                if (filesDoc != null && filesDoc.RootElement.ValueKind == JsonValueKind.Array)
                {
                    ExtrairArquivosEPatch(filesDoc.RootElement, arquivos, sbDiff);
                }

                return new GitHubDiffContextoDto
                {
                    UrlOriginal = urlOriginal,
                    UrlRepositorio = parsed.UrlRepositorio,
                    HashCommit = NormalizarHash(sha),
                    NomeBranch = branch,
                    NomeAutor = autor,
                    Mensagem = titulo,
                    ArquivosAlterados = arquivos,
                    ResumoDiff = Truncar(sbDiff.ToString(), MaxPatchChars)
                };
            }

            var (statusPatch, patchTexto) = await BaixarTextoPublicoComStatusAsync(
                $"{parsed.UrlRepositorio}/pull/{prNumber}.patch",
                ct);
            return statusPatch == HttpStatusCode.NotFound || string.IsNullOrWhiteSpace(patchTexto)
                ? null
                : ExtrairDePatchTexto(patchTexto, urlOriginal, parsed, $"pr-{prNumber}", parsed.BranchDetectada ?? "main");
        }

        private async Task<string?> DescobrirUltimoCommitShaAsync(
            GitHubUrlParseDto parsed,
            string? branch,
            string? token,
            CancellationToken ct)
        {
            var rota = $"repos/{parsed.Owner}/{parsed.Repo}/commits?per_page=1";
            if (!string.IsNullOrWhiteSpace(branch))
            {
                rota += $"&sha={Uri.EscapeDataString(branch)}";
            }

            using var listDoc = await GetJsonAsync(rota, token, ct);
            if (listDoc != null && listDoc.RootElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in listDoc.RootElement.EnumerateArray())
                {
                    var sha = LerString(item, "sha");
                    if (!string.IsNullOrWhiteSpace(sha)) return sha;
                }
            }

            var (commitsAtom, _) = await ListarCommitsViaAtomValidandoAsync(parsed, branch, 1, ct);
            return commitsAtom.FirstOrDefault()?.Sha;
        }

        private async Task<GitHubDiffContextoDto?> ExtrairDeCommitAsync(
            string urlOriginal,
            GitHubUrlParseDto parsed,
            string shaOuRef,
            string branchPadrao,
            string? token,
            CancellationToken ct)
        {
            using var commitDoc = await GetJsonAsync(
                $"repos/{parsed.Owner}/{parsed.Repo}/commits/{Uri.EscapeDataString(shaOuRef)}",
                token,
                ct);
            if (commitDoc != null)
            {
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
                    UrlRepositorio = parsed.UrlRepositorio,
                    HashCommit = NormalizarHash(sha),
                    NomeBranch = branchPadrao,
                    NomeAutor = autor,
                    Mensagem = mensagem.Split('\n')[0].Trim(),
                    ArquivosAlterados = arquivos,
                    ResumoDiff = Truncar(sbDiff.ToString(), MaxPatchChars)
                };
            }

            var (statusPatch, patchTexto) = await BaixarTextoPublicoComStatusAsync(
                $"{parsed.UrlRepositorio}/commit/{Uri.EscapeDataString(shaOuRef)}.patch",
                ct);
            return statusPatch == HttpStatusCode.NotFound || string.IsNullOrWhiteSpace(patchTexto)
                ? null
                : ExtrairDePatchTexto(patchTexto, urlOriginal, parsed, shaOuRef, branchPadrao);
        }

        private static List<string> ExtrairBranchesDoHtml(GitHubUrlParseDto parsed, string html)
        {
            var branches = new List<string>();
            var vistos = new HashSet<string>(StringComparer.Ordinal);

            void Adicionar(string? br)
            {
                if (string.IsNullOrWhiteSpace(br)) return;
                var limpo = Uri.UnescapeDataString(br).Trim().TrimEnd('/');
                if (string.IsNullOrWhiteSpace(limpo) || limpo.Equals("HEAD", StringComparison.OrdinalIgnoreCase)) return;
                if (vistos.Add(limpo))
                {
                    branches.Add(limpo);
                }
            }

            var embeddedMatch = Regex.Match(
                html,
                @"<script[^>]*data-target=""react-app\.embeddedData""[^>]*>(?<json>.*?)</script>",
                RegexOptions.Singleline | RegexOptions.IgnoreCase);
            if (embeddedMatch.Success)
            {
                try
                {
                    using var doc = JsonDocument.Parse(embeddedMatch.Groups["json"].Value);
                    if (doc.RootElement.TryGetProperty("payload", out var payload) &&
                        payload.TryGetProperty("branches", out var arr) &&
                        arr.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in arr.EnumerateArray())
                        {
                            Adicionar(LerString(item, "name"));
                        }
                    }
                }
                catch
                {
                    // Continua para regex HTML se o formato embutido mudar
                }
            }

            if (branches.Count > 0) return branches;

            var ownerEsc = Regex.Escape(parsed.Owner);
            var repoEsc = Regex.Escape(parsed.Repo);
            var rxHref = new Regex(
                $@"href=""/{ownerEsc}/{repoEsc}/tree/(?<branch>[^""?#<\s]+)""",
                RegexOptions.IgnoreCase);
            var rxAttr = new Regex(
                @"(?:data-branch-name|branch)=""(?<branch>[^""<>]+)""",
                RegexOptions.IgnoreCase);

            foreach (Match m in rxHref.Matches(html).Concat<Match>(rxAttr.Matches(html)))
            {
                Adicionar(m.Groups["branch"].Value);
            }

            return branches;
        }

        private async Task<(List<GitHubCommitOpcaoDto> Commits, string? BranchInferida)> ListarCommitsViaAtomValidandoAsync(
            GitHubUrlParseDto parsed,
            string? branch,
            int limite,
            CancellationToken ct)
        {
            var atomUrl = string.IsNullOrWhiteSpace(branch)
                ? $"{parsed.UrlRepositorio}/commits.atom"
                : $"{parsed.UrlRepositorio}/commits/{Uri.EscapeDataString(branch)}.atom";

            var (status, xml) = await BaixarTextoPublicoComStatusAsync(
                atomUrl,
                ct,
                "application/atom+xml, application/xml, text/xml");

            if (status == HttpStatusCode.NotFound || string.IsNullOrWhiteSpace(xml))
            {
                throw new DomainException(MensagemLinkInvalido);
            }

            try
            {
                var doc = XDocument.Parse(xml);
                XNamespace atom = "http://www.w3.org/2005/Atom";
                var lista = new List<GitHubCommitOpcaoDto>();

                var feedId = (string?)doc.Root?.Element(atom + "id") ?? string.Empty;
                var idxCommits = feedId.IndexOf("/commits/", StringComparison.OrdinalIgnoreCase);
                var branchDoAtom = idxCommits >= 0 ? feedId[(idxCommits + "/commits/".Length)..].Trim('/') : branch;

                foreach (var entry in doc.Descendants(atom + "entry").Take(limite))
                {
                    var href = entry.Elements(atom + "link")
                        .Select(l => (string?)l.Attribute("href"))
                        .FirstOrDefault(h => !string.IsNullOrWhiteSpace(h))
                        ?? (string?)entry.Element(atom + "id")
                        ?? string.Empty;

                    var shaMatch = RegexSha.Match(href.Split('/').LastOrDefault() ?? href);
                    if (!shaMatch.Success) continue;

                    var sha = shaMatch.Groups["sha"].Value;
                    var shortSha = sha[..Math.Min(7, sha.Length)];
                    var msg = ((string?)entry.Element(atom + "title") ?? $"Commit {shortSha}")
                        .Split('\n')[0]
                        .Trim();
                    var autor = ((string?)entry.Element(atom + "author")?.Element(atom + "name") ?? "github").Trim();
                    var updatedRaw = (string?)entry.Element(atom + "updated");
                    DateTimeOffset? data = DateTimeOffset.TryParse(updatedRaw, out var parsedDate) ? parsedDate : null;

                    lista.Add(new GitHubCommitOpcaoDto
                    {
                        Sha = sha,
                        ShortSha = shortSha,
                        Titulo = $"{shortSha} - {msg}",
                        Mensagem = msg,
                        Autor = autor,
                        Data = data
                    });
                }

                return (lista, string.IsNullOrWhiteSpace(branchDoAtom) ? branch : branchDoAtom);
            }
            catch (DomainException)
            {
                throw;
            }
            catch
            {
                throw new DomainException(MensagemLinkInvalido);
            }
        }

        private static GitHubDiffContextoDto ExtrairDePatchTexto(
            string patchTexto,
            string urlOriginal,
            GitHubUrlParseDto parsed,
            string shaFallback,
            string branchPadrao)
        {
            var shaMatch = Regex.Match(patchTexto, @"^From (?<sha>[0-9a-fA-F]{7,40})\b", RegexOptions.Multiline);
            var autorMatch = Regex.Match(patchTexto, @"^From:\s*(?<autor>.+?)(?:\s*<[^>]*>)?\r?$", RegexOptions.Multiline);
            var assuntoMatch = Regex.Match(patchTexto, @"^Subject:\s*(?:\[PATCH[^\]]*\]\s*)?(?<msg>.+?)\r?$", RegexOptions.Multiline);

            var sha = shaMatch.Success ? shaMatch.Groups["sha"].Value : shaFallback;
            var autor = autorMatch.Success ? autorMatch.Groups["autor"].Value.Trim() : "github";
            var mensagem = assuntoMatch.Success ? assuntoMatch.Groups["msg"].Value.Trim() : $"Commit {sha}";

            var arquivos = RegexDiffGit.Matches(patchTexto)
                .Select(m => m.Groups["arquivo"].Value.Trim())
                .Where(a => !string.IsNullOrWhiteSpace(a))
                .Distinct(StringComparer.Ordinal)
                .ToList();

            var inicioDiff = patchTexto.IndexOf("diff --git ", StringComparison.Ordinal);
            var corpoDiff = inicioDiff >= 0 ? patchTexto[inicioDiff..] : patchTexto;

            return new GitHubDiffContextoDto
            {
                UrlOriginal = urlOriginal,
                UrlRepositorio = parsed.UrlRepositorio,
                HashCommit = NormalizarHash(sha),
                NomeBranch = branchPadrao,
                NomeAutor = autor,
                Mensagem = mensagem.Split('\n')[0].Trim(),
                ArquivosAlterados = arquivos,
                ResumoDiff = Truncar($"Commit {sha}: {mensagem}\n\n{corpoDiff}", MaxPatchChars)
            };
        }

        private static List<GitHubCommitOpcaoDto> ParsearCommitsApi(JsonElement root)
        {
            var lista = new List<GitHubCommitOpcaoDto>();
            if (root.ValueKind != JsonValueKind.Array) return lista;

            foreach (var item in root.EnumerateArray())
            {
                var dto = ParsearCommitItemApi(item);
                if (dto != null) lista.Add(dto);
            }

            return lista;
        }

        private static GitHubCommitOpcaoDto? ParsearCommitItemApi(JsonElement item)
        {
            var sha = LerString(item, "sha");
            if (string.IsNullOrWhiteSpace(sha)) return null;

            var shortSha = sha[..Math.Min(7, sha.Length)];
            var mensagem = $"Commit {shortSha}";
            var autor = item.TryGetProperty("author", out var ghAuthor)
                ? (LerString(ghAuthor, "login") ?? "github")
                : "github";
            DateTimeOffset? data = null;

            if (item.TryGetProperty("commit", out var commitObj))
            {
                mensagem = LerString(commitObj, "message") ?? mensagem;
                if (commitObj.TryGetProperty("author", out var commitAuthor))
                {
                    autor = LerString(commitAuthor, "name") ?? autor;
                    var dataStr = LerString(commitAuthor, "date");
                    if (DateTimeOffset.TryParse(dataStr, out var dt))
                    {
                        data = dt;
                    }
                }
            }

            var linhaUnica = mensagem.Split('\n')[0].Trim();
            return new GitHubCommitOpcaoDto
            {
                Sha = sha,
                ShortSha = shortSha,
                Titulo = $"{shortSha} - {linhaUnica}",
                Mensagem = linhaUnica,
                Autor = autor,
                Data = data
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
            using var resp = await SendGitHubAsync(relativeUrl, token, "application/vnd.github+json", ct);
            if (resp.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized)
            {
                throw new DomainException(MensagemLinkInvalido);
            }
            if (!resp.IsSuccessStatusCode) return null;

            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        }

        private async Task<HttpResponseMessage> SendGitHubAsync(
            string url,
            string? token,
            string accept,
            CancellationToken ct)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.UserAgent.ParseAdd("QoreAnalytics-QA/1.0");
            req.Headers.Accept.ParseAdd(accept);

            var tokenLimpo = NormalizarToken(token);
            if (tokenLimpo != null)
            {
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokenLimpo);
            }

            return await _httpClient.SendAsync(req, ct);
        }

        private async Task<(HttpStatusCode? Status, string? Conteudo)> BaixarTextoPublicoComStatusAsync(
            string absoluteUrl,
            CancellationToken ct,
            string accept = "text/html, text/plain")
        {
            try
            {
                using var resp = await SendGitHubAsync(absoluteUrl, token: null, accept, ct);
                if (!resp.IsSuccessStatusCode)
                {
                    return (resp.StatusCode, null);
                }

                var txt = await resp.Content.ReadAsStringAsync(ct);
                return (resp.StatusCode, txt);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                return (null, null);
            }
        }

        private static string EscolherBranchPadrao(List<string> branches)
        {
            foreach (var preferida in new[] { "main", "master", "develop", "dev" })
            {
                var achou = branches.FirstOrDefault(b => b.Equals(preferida, StringComparison.OrdinalIgnoreCase));
                if (achou != null) return achou;
            }

            return branches.FirstOrDefault() ?? "main";
        }

        private static string? NormalizarToken(string? valor)
        {
            if (string.IsNullOrWhiteSpace(valor)) return null;
            var t = valor.Trim();
            return t.Equals("null", StringComparison.OrdinalIgnoreCase) ||
                   t.Equals("string", StringComparison.OrdinalIgnoreCase)
                ? null
                : t;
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
