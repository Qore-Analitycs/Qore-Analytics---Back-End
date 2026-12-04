using System.Diagnostics;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using QoreAnalytics.Applications.Configurations;
using QoreAnalytics.Exceptions;

namespace QoreAnalytics.Applications.Services
{
    /// <summary>
    /// Gerencia sessões do navegador via servidor @playwright/mcp usando o SDK oficial MCP.
    /// </summary>
    public class PlaywrightService
    {
        private static readonly SemaphoreSlim _ffmpegLock = new(1, 1);
        private static volatile bool _ffmpegVerificado;

        private readonly PlaywrightMcpSettings _settings;
        private readonly IWebHostEnvironment _env;

        public PlaywrightService(
            IOptions<PlaywrightMcpSettings> settings,
            IWebHostEnvironment env)
        {
            _settings = settings.Value;
            _env = env;
        }

        public string ObterPastaEvidencias(int execucaoId)
        {
            return Path.Combine(
                _env.ContentRootPath,
                _settings.EvidenciasFolder,
                execucaoId.ToString());
        }

        /// <summary>
        /// Garante que o executável FFmpeg do Playwright exista na máquina atual; se faltar, instala via npx antes de gravar vídeo.
        /// </summary>
        public async Task GarantirFfmpegInstaladoAsync(CancellationToken ct = default)
        {
            if (_ffmpegVerificado && PossuiFfmpegInstalado())
            {
                return;
            }

            await _ffmpegLock.WaitAsync(ct);
            try
            {
                if (PossuiFfmpegInstalado())
                {
                    _ffmpegVerificado = true;
                    return;
                }

                var psi = new ProcessStartInfo
                {
                    FileName = OperatingSystem.IsWindows() ? "npx.cmd" : "npx",
                    WorkingDirectory = _env.ContentRootPath,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                psi.ArgumentList.Add("-y");
                psi.ArgumentList.Add(_settings.Package);
                psi.ArgumentList.Add("install-browser");
                psi.ArgumentList.Add("ffmpeg");

                using var proc = Process.Start(psi);
                if (proc != null)
                {
                    using var ctsTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    ctsTimeout.CancelAfter(TimeSpan.FromSeconds(120));
                    try
                    {
                        await proc.WaitForExitAsync(ctsTimeout.Token);
                    }
                    catch
                    {
                        try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); } catch { }
                    }
                }

                _ffmpegVerificado = PossuiFfmpegInstalado();
            }
            catch
            {
                // Se não conseguir instalar agora (ex.: sem internet), não trava a execução dos passos
            }
            finally
            {
                _ffmpegLock.Release();
            }
        }

        private static bool PossuiFfmpegInstalado()
        {
            var customPath = Environment.GetEnvironmentVariable("PLAYWRIGHT_BROWSERS_PATH");
            var cacheRoot = !string.IsNullOrWhiteSpace(customPath) && !customPath.Equals("0", StringComparison.Ordinal)
                ? customPath
                : (OperatingSystem.IsWindows()
                    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ms-playwright")
                    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "ms-playwright"));

            if (!Directory.Exists(cacheRoot))
            {
                return false;
            }

            var exeNames = OperatingSystem.IsWindows()
                ? new[] { "ffmpeg-win64.exe" }
                : (OperatingSystem.IsMacOS()
                    ? new[] { "ffmpeg-mac", "ffmpeg" }
                    : new[] { "ffmpeg-linux", "ffmpeg" });

            return Directory.EnumerateDirectories(cacheRoot, "ffmpeg-*")
                .Any(dir => exeNames.Any(exe => File.Exists(Path.Combine(dir, exe))));
        }

        /// <summary>
        /// Sobe uma sessão isolada do @playwright/mcp e retorna o cliente MCP conectado.
        /// Use com "await using" para encerrar o navegador ao final da execução.
        /// </summary>
        public async Task<McpClient> IniciarSessaoAsync(int execucaoId, CancellationToken ct = default)
        {
            await GarantirFfmpegInstaladoAsync(ct);

            var pastaEvidencias = ObterPastaEvidencias(execucaoId);
            Directory.CreateDirectory(pastaEvidencias);

            var emContainerLinux = OperatingSystem.IsLinux() &&
                (string.Equals(Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER"), "true", StringComparison.OrdinalIgnoreCase) ||
                 File.Exists("/.dockerenv"));

            var usarBinarioGlobal = emContainerLinux &&
                (File.Exists("/usr/bin/playwright-mcp") || File.Exists("/usr/local/bin/playwright-mcp"));

            var argumentos = new List<string>();
            if (!usarBinarioGlobal)
            {
                var pacote = emContainerLinux && _settings.Package.EndsWith("@latest", StringComparison.OrdinalIgnoreCase)
                    ? _settings.Package[..^"@latest".Length]
                    : _settings.Package;

                argumentos.Add(emContainerLinux ? "--no-install" : "-y");
                argumentos.Add(pacote);
            }

            var browserSelecionado = !string.IsNullOrWhiteSpace(_settings.Browser)
                ? _settings.Browser.Trim()
                : (emContainerLinux || (OperatingSystem.IsLinux() && !File.Exists("/opt/google/chrome/chrome"))
                    ? "chromium"
                    : null);

            if (!string.IsNullOrWhiteSpace(browserSelecionado))
            {
                argumentos.Add("--browser");
                argumentos.Add(browserSelecionado);
            }

            if (!string.IsNullOrWhiteSpace(_settings.ExecutablePath))
            {
                argumentos.Add("--executable-path");
                argumentos.Add(_settings.ExecutablePath.Trim());
            }

            argumentos.Add("--output-dir");
            argumentos.Add(pastaEvidencias);
            argumentos.Add("--ignore-https-errors");

            if (!string.IsNullOrWhiteSpace(_settings.ViewportSize))
            {
                argumentos.Add("--viewport-size");
                argumentos.Add(_settings.ViewportSize.Trim());
            }

            if (!string.IsNullOrWhiteSpace(_settings.Capabilities))
            {
                argumentos.Add("--caps");
                argumentos.Add(_settings.Capabilities.Trim());
            }

            if (_settings.Headless)
            {
                argumentos.Add("--headless");
            }

            if (_settings.Isolated)
            {
                argumentos.Add("--isolated");
            }

            if (_settings.AllowUnrestrictedFileAccess)
            {
                argumentos.Add("--allow-unrestricted-file-access");
            }

            var usarNoSandbox = _settings.NoSandbox ?? emContainerLinux;
            if (usarNoSandbox)
            {
                argumentos.Add("--no-sandbox");
            }

            var comando = OperatingSystem.IsWindows()
                ? "npx.cmd"
                : (usarBinarioGlobal ? "playwright-mcp" : "npx");

            var transportOptions = new StdioClientTransportOptions
            {
                Name = "playwright-mcp",
                Command = comando,
                Arguments = argumentos,
                WorkingDirectory = _env.ContentRootPath,
                ShutdownTimeout = TimeSpan.FromSeconds(10)
            };

            var transport = new StdioClientTransport(transportOptions);
            return await McpClient.CreateAsync(transport, cancellationToken: ct);
        }

        /// <summary>
        /// Lista todas as ferramentas disponíveis no servidor @playwright/mcp conectado.
        /// </summary>
        public async Task<IList<McpClientTool>> ListarToolsAsync(McpClient client, CancellationToken ct = default)
        {
            return await client.ListToolsAsync(cancellationToken: ct);
        }

        /// <summary>
        /// Executa uma ferramenta do Playwright MCP e retorna o conteúdo textual da resposta.
        /// </summary>
        public async Task<string> ExecutarToolAsync(
            McpClient client,
            string nomeTool,
            IReadOnlyDictionary<string, object?>? argumentos = null,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(nomeTool))
            {
                throw new DomainException("O nome da ferramenta MCP é obrigatório.");
            }

            var result = await client.CallToolAsync(
                nomeTool,
                argumentos ?? new Dictionary<string, object?>(),
                cancellationToken: ct);

            var texto = string.Join(
                Environment.NewLine,
                result.Content.OfType<TextContentBlock>().Select(b => b.Text));

            if (result.IsError == true)
            {
                throw new DomainException(
                    string.IsNullOrWhiteSpace(texto)
                        ? $"Erro ao executar ferramenta '{nomeTool}' no Playwright MCP."
                        : texto);
            }

            return texto;
        }

        /// <summary>
        /// Navega o navegador da sessão MCP até a URL informada.
        /// </summary>
        public Task<string> NavegarAsync(McpClient client, string url, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(url) ||
                !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                throw new DomainException("Informe uma URL válida (http:// ou https://) para navegar.");
            }

            return ExecutarToolAsync(
                client,
                "browser_navigate",
                new Dictionary<string, object?> { ["url"] = uri.ToString() },
                ct);
        }

        /// <summary>
        /// Captura a Árvore de Acessibilidade atual da página com as referências ([ref=...]).
        /// </summary>
        public Task<string> CapturarSnapshotAsync(McpClient client, CancellationToken ct = default)
        {
            return ExecutarToolAsync(client, "browser_snapshot", null, ct);
        }

        /// <summary>
        /// Clica em um elemento identificado por ref do snapshot (ex.: "e12") ou seletor único.
        /// </summary>
        public Task<string> ClicarAsync(
            McpClient client,
            string target,
            string? element = null,
            CancellationToken ct = default)
        {
            var args = CriarArgsAlvo(target, element);
            return ExecutarToolAsync(client, "browser_click", args, ct);
        }

        /// <summary>
        /// Preenche texto em um campo identificado por ref/seletor e opcionalmente envia Enter.
        /// </summary>
        public Task<string> DigitarAsync(
            McpClient client,
            string target,
            string texto,
            bool submit = false,
            string? element = null,
            CancellationToken ct = default)
        {
            var args = CriarArgsAlvo(target, element);
            args["text"] = texto;
            if (submit)
            {
                args["submit"] = true;
            }

            return ExecutarToolAsync(client, "browser_type", args, ct);
        }

        /// <summary>
        /// Seleciona uma opção em um dropdown/select identificado por ref/seletor.
        /// </summary>
        public Task<string> SelecionarOpcaoAsync(
            McpClient client,
            string target,
            string valor,
            string? element = null,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(valor))
            {
                throw new DomainException("Informe o valor a selecionar no campo.");
            }

            var args = CriarArgsAlvo(target, element);
            args["values"] = new[] { valor };
            return ExecutarToolAsync(client, "browser_select_option", args, ct);
        }

        /// <summary>
        /// Garante que a imagem fixa única do bot ("O Quantum está testando") esteja disponível para upload pelo Playwright MCP.
        /// </summary>
        public string GarantirImagemFixaBot(int execucaoId)
        {
            var candidatos = new[]
            {
                Path.Combine(_env.ContentRootPath, "Assets", "quantum_testando.png"),
                Path.Combine(AppContext.BaseDirectory, "Assets", "quantum_testando.png")
            };

            var origem = candidatos.FirstOrDefault(File.Exists);
            var pastaDestino = ObterPastaEvidencias(execucaoId);
            Directory.CreateDirectory(pastaDestino);

            var destino = Path.Combine(pastaDestino, "quantum_testando.png");
            if (!string.IsNullOrWhiteSpace(origem))
            {
                if (!File.Exists(destino) || new FileInfo(destino).Length != new FileInfo(origem).Length)
                {
                    File.Copy(origem, destino, overwrite: true);
                }
                return destino;
            }

            throw new DomainException("Imagem fixa do Quantum ('Assets/quantum_testando.png') não encontrada no servidor.");
        }

        /// <summary>
        /// Envia arquivos para o seletor de arquivos ativo no navegador (browser_file_upload)
        /// ou cancela um seletor aberto quando paths for nulo/vazio.
        /// </summary>
        public Task<string> UploadArquivoAsync(
            McpClient client,
            string[]? paths,
            CancellationToken ct = default)
        {
            var args = new Dictionary<string, object?>();
            if (paths is { Length: > 0 })
            {
                args["paths"] = paths;
            }

            return ExecutarToolAsync(client, "browser_file_upload", args, ct);
        }

        /// <summary>
        /// Limpa estados modais pendentes (File chooser ou Dialog JS) para evitar que travem os próximos passos.
        /// </summary>
        public async Task LimparModaisPendentesAsync(
            McpClient client,
            string? contextoErroOuSnapshot = null,
            CancellationToken ct = default)
        {
            var ctx = contextoErroOuSnapshot ?? string.Empty;

            if (ctx.Contains("fileChooser", StringComparison.OrdinalIgnoreCase) ||
                ctx.Contains("File chooser", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(ctx))
            {
                try { await UploadArquivoAsync(client, null, ct); } catch { }
            }

            if (ctx.Contains("dialog", StringComparison.OrdinalIgnoreCase) ||
                ctx.Contains("alert", StringComparison.OrdinalIgnoreCase) ||
                ctx.Contains("confirm", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    await ExecutarToolAsync(
                        client,
                        "browser_handle_dialog",
                        new Dictionary<string, object?> { ["accept"] = true },
                        ct);
                }
                catch { }
            }
        }

        /// <summary>
        /// Pressiona uma tecla do teclado (ex.: "Enter", "Tab", "Escape").
        /// </summary>
        public Task<string> PressionarTeclaAsync(McpClient client, string tecla, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(tecla))
            {
                throw new DomainException("Informe o nome da tecla a pressionar.");
            }

            return ExecutarToolAsync(
                client,
                "browser_press_key",
                new Dictionary<string, object?> { ["key"] = tecla.Trim() },
                ct);
        }

        /// <summary>
        /// Aguarda um tempo em segundos ou até determinado texto aparecer na página.
        /// </summary>
        public Task<string> AguardarAsync(
            McpClient client,
            double? segundos = null,
            string? texto = null,
            CancellationToken ct = default)
        {
            var args = new Dictionary<string, object?>();
            if (segundos.HasValue && segundos.Value > 0)
            {
                args["time"] = Math.Min(segundos.Value, 15);
            }
            if (!string.IsNullOrWhiteSpace(texto))
            {
                args["text"] = texto.Trim();
            }
            if (args.Count == 0)
            {
                args["time"] = 1;
            }

            return ExecutarToolAsync(client, "browser_wait_for", args, ct);
        }

        /// <summary>
        /// Salva um screenshot na pasta de evidências (--output-dir) ou no caminho relativo informado.
        /// </summary>
        public Task<string> TirarScreenshotAsync(
            McpClient client,
            string? caminhoRelativo = null,
            bool fullPage = false,
            CancellationToken ct = default)
        {
            var args = new Dictionary<string, object?>
            {
                ["fullPage"] = fullPage
            };

            if (!string.IsNullOrWhiteSpace(caminhoRelativo))
            {
                args["filename"] = caminhoRelativo.Trim();
            }

            return ExecutarToolAsync(client, "browser_take_screenshot", args, ct);
        }

        /// <summary>
        /// Tira um print nomeado na pasta de evidências da execução e devolve a URL pública (/evidencias/...).
        /// </summary>
        public async Task<string?> CapturarEvidenciaPassoAsync(
            McpClient client,
            int execucaoId,
            string nomeArquivo,
            bool atualizarLive = true,
            CancellationToken ct = default)
        {
            try
            {
                var pastaEvidencias = ObterPastaEvidencias(execucaoId);
                Directory.CreateDirectory(pastaEvidencias);

                var caminhoRelativo = Path.Combine(_settings.EvidenciasFolder, execucaoId.ToString(), nomeArquivo)
                    .Replace('\\', '/');

                await TirarScreenshotAsync(client, caminhoRelativo, false, ct);

                var destino = Path.Combine(pastaEvidencias, nomeArquivo);
                if (!File.Exists(destino)) return null;

                if (atualizarLive)
                {
                    var liveTmp = Path.Combine(pastaEvidencias, "live.tmp.png");
                    var livePath = Path.Combine(pastaEvidencias, "live.png");
                    File.Copy(destino, liveTmp, overwrite: true);
                    File.Move(liveTmp, livePath, overwrite: true);
                }

                return $"/evidencias/{execucaoId}/{nomeArquivo}";
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Atualiza o frame ao vivo (live.png) atomicamente para exibição em tempo real durante a execução.
        /// </summary>
        public async Task AtualizarFrameAoVivoAsync(McpClient client, int execucaoId, CancellationToken ct = default)
        {
            try
            {
                var pastaEvidencias = ObterPastaEvidencias(execucaoId);
                Directory.CreateDirectory(pastaEvidencias);

                var relTmp = Path.Combine(_settings.EvidenciasFolder, execucaoId.ToString(), "live.tmp.png")
                    .Replace('\\', '/');

                await TirarScreenshotAsync(client, relTmp, false, ct);

                var absTmp = Path.Combine(pastaEvidencias, "live.tmp.png");
                var absLive = Path.Combine(pastaEvidencias, "live.png");
                if (File.Exists(absTmp))
                {
                    File.Move(absTmp, absLive, overwrite: true);
                }
            }
            catch
            {
                // Falha momentânea de captura ao vivo não interrompe o teste
            }
        }

        /// <summary>
        /// Inicia gravação de vídeo WebM com cursor animado e destaque visual de ações (requer --caps devtools e FFmpeg).
        /// </summary>
        public async Task<(bool Sucesso, string? Erro)> IniciarGravacaoVideoAsync(
            McpClient client,
            int execucaoId,
            CancellationToken ct = default)
        {
            try
            {
                var relVideo = Path.Combine(_settings.EvidenciasFolder, execucaoId.ToString(), "video.webm")
                    .Replace('\\', '/');

                await ExecutarToolAsync(client, "browser_start_video", new Dictionary<string, object?>
                {
                    ["filename"] = relVideo,
                    ["size"] = new Dictionary<string, object?> { ["width"] = 1280, ["height"] = 720 },
                    ["fps"] = 25,
                    ["cursor"] = true
                }, ct);

                try
                {
                    await ExecutarToolAsync(client, "browser_video_show_actions", new Dictionary<string, object?>
                    {
                        ["duration"] = 600,
                        ["position"] = "top-right",
                        ["cursor"] = "pointer"
                    }, ct);
                }
                catch { }

                return (true, null);
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        /// <summary>
        /// Adiciona um marcador de capítulo no vídeo gravado antes de um caso de teste.
        /// </summary>
        public async Task MarcarCapituloVideoAsync(
            McpClient client,
            string titulo,
            string? descricao = null,
            CancellationToken ct = default)
        {
            try
            {
                var args = new Dictionary<string, object?>
                {
                    ["title"] = titulo,
                    ["duration"] = 850
                };
                if (!string.IsNullOrWhiteSpace(descricao))
                {
                    args["description"] = descricao;
                }

                await ExecutarToolAsync(client, "browser_video_chapter", args, ct);
            }
            catch { }
        }

        /// <summary>
        /// Finaliza a gravação do vídeo WebM e garante que video.webm esteja salvo e disponível em /evidencias/{id}/video.webm.
        /// </summary>
        public async Task<string?> FinalizarVideoAsync(McpClient client, int execucaoId, CancellationToken ct = default)
        {
            try
            {
                await ExecutarToolAsync(client, "browser_stop_video", null, ct);
            }
            catch { }

            var pastaEvidencias = ObterPastaEvidencias(execucaoId);
            var destino = Path.Combine(pastaEvidencias, "video.webm");

            if (!File.Exists(destino) && Directory.Exists(pastaEvidencias))
            {
                var gerado = Directory.GetFiles(pastaEvidencias, "*.webm")
                    .OrderByDescending(f => new FileInfo(f).Length)
                    .FirstOrDefault();

                if (!string.IsNullOrWhiteSpace(gerado))
                {
                    File.Move(gerado, destino, overwrite: true);
                }
            }

            if (File.Exists(destino) && new FileInfo(destino).Length > 0)
            {
                return $"/evidencias/{execucaoId}/video.webm";
            }

            return null;
        }

        private static Dictionary<string, object?> CriarArgsAlvo(string target, string? element)
        {
            if (string.IsNullOrWhiteSpace(target))
            {
                throw new DomainException("O alvo (ref ou seletor) da ação é obrigatório.");
            }

            var args = new Dictionary<string, object?>
            {
                ["target"] = target.Trim()
            };

            if (!string.IsNullOrWhiteSpace(element))
            {
                args["element"] = element.Trim();
            }

            return args;
        }
    }
}
