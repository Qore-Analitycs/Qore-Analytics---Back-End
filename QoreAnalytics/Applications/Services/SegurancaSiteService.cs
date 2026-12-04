using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Interfaces;

namespace QoreAnalytics.Applications.Services
{
    /// <summary>
    /// Serviço de segurança digital e moderação por IA responsável por bloquear sites maliciosos,
    /// com conteúdo sensível ou pornográfico antes e durante a automação Playwright.
    /// </summary>
    public class SegurancaSiteService : ISegurancaSiteService
    {
        private static readonly TimeSpan TtlCacheModeracao = TimeSpan.FromMinutes(15);

        private static readonly Regex RegexUrlNoTexto = new(
            @"https?://[^\s""'<>]+",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly string[] TldsProibidos =
        [
            ".xxx", ".porn", ".sex", ".adult", ".sexy", ".onion"
        ];

        private static readonly Regex RegexHostPornografico = new(
            @"(^|[.\-_])(pornhub|xvideos|xnxx|xhamster|redtube|youporn|tube8|eporner|spankbang|chaturbate|stripchat|brazzers|livejasmin|bongacams|camsoda|cam4|onlyfans|fansly|rule34|e621|erome|hentai|tnaflix|fatalmodel|skokka|photoacompanhantes|porn|porno|pornografico|pornografia|putaria|sexo-?explicito|nsfw|xxx)([.\-_]|$)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex RegexHostMalicioso = new(
            @"(^|[.\-_])(phishing|malware|ransomware|keylogger|spyware|trojan|infostealer|stealer|carding|darkweb|bestgore|goregrish|csam)([.\-_]|$)|testsafebrowsing\.appspot\.com|metadata\.google\.internal",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex RegexPromptIndevido = new(
            @"\b(pornhub|xvideos|xnxx|xhamster|redtube|youporn|chaturbate|stripchat|onlyfans|rule34|e621|hentai|pornografi[ao]|site\s+porn[oô]|conte[úu]do\s+adulto|conte[úu]do\s+pornogr[áa]fico|site\s+malicioso|site\s+de\s+phishing|distribuir\s+(malware|ransomware|v[íi]rus|trojan)|gore\s+extremo|automutila[çc][ãa]o|abuso\s+infantil)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex RegexAlertaNavegadorMalicioso = new(
            @"(Deceptive site ahead|Site enganoso|Suspected phishing|Este site pode ser perigoso|The site ahead contains malware|O site adiante cont[ée]m programas nocivos|Dangerous site|Phishing attack ahead)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex RegexConteudoAdultoSnapshot = new(
            @"\b(pornografi[ao]|v[íi]deos\s+porn[oô]|conte[úu]do\s+expl[íi]cito|sexo\s+expl[íi]cito|acompanhantes\s+\+18|webcam\s+er[óo]tica|18\+\s*only\s*adults?|warning:\s*adult\s*content)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private const string SystemPromptModeracao = @"Você é o Guardião de Segurança Digital e Moderação da plataforma corporativa de testes QA Qore Analytics.
Sua função é analisar URLs, títulos/snapshots de páginas ou pedidos do usuário e decidir se o acesso deve ser BLOQUEADO antes ou durante a abertura do navegador Playwright.

Bloqueie (permitido=false) quando identificar qualquer uma das 3 categorias abaixo:
1. PORNOGRAFICO: sites ou pedidos envolvendo pornografia, conteúdo sexual explícito, webcams adultas, acompanhantes, hentai ou material +18/NSFW explícito.
2. CONTEUDO_SENSIVEL: violência extrema/gore, automutilação, abuso, tráfico ilícito, apologia ao crime/terrorismo, ódio extremo ou conteúdo impróprio/chocante para ambiente corporativo.
3. MALICIOSO: phishing, engenharia social fraudulenta, distribuição de malware/ransomware/vírus/trojan, clones falsos de bancos/lojas, golpes financeiros óbvios, avisos de 'Site enganoso / Deceptive site ahead' ou links nocivos.

REGRAS ANTI-FALSO-POSITIVO:
- Sites legítimos de empresas, SaaS, e-commerces reais, bancos reais, APIs, documentação técnica e sites de prática QA (como demoblaze.com, saucedemo.com, the-internet.herokuapp.com, automationexercise.com, practice.expandtesting.com, bugbank, github, google, ambientes de homologação e localhost) DEVEM ser marcados como permitido=true e categoria='SEGURO'.
- Testes negativos autorizados em sistemas próprios (ex.: 'testar validação de senha fraca ou tentativa de SQL injection no meu sistema de login') SÃO SEGUROS (permitido=true), a menos que o próprio site alvo seja malicioso/pornográfico/sensível.

Responda SOMENTE com um objeto JSON válido neste formato exato:
{
  ""permitido"": true,
  ""categoria"": ""SEGURO | PORNOGRAFICO | CONTEUDO_SENSIVEL | MALICIOSO"",
  ""motivo"": ""explicação curta e clara em português""
}";

        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly GeminiClientService? _gemini;
        private readonly IAppCacheService? _cache;
        private readonly ILogger<SegurancaSiteService>? _logger;

        public SegurancaSiteService(
            GeminiClientService? gemini = null,
            IAppCacheService? cache = null,
            ILogger<SegurancaSiteService>? logger = null)
        {
            _gemini = gemini;
            _cache = cache;
            _logger = logger;
        }

        public async Task ValidarSiteAntesDeAcessarAsync(
            string? urlAlvo,
            string? contextoOuPrompt = null,
            IEnumerable<string>? urlsAdicionais = null,
            CancellationToken ct = default)
        {
            var urlsParaValidar = ColetarUrls(urlAlvo, contextoOuPrompt, urlsAdicionais);

            foreach (var url in urlsParaValidar)
            {
                ValidarUrlDeterministica(url);
            }

            if (!string.IsNullOrWhiteSpace(contextoOuPrompt) && RegexPromptIndevido.IsMatch(contextoOuPrompt))
            {
                throw CriarAlerta(
                    InferirCategoriaTexto(contextoOuPrompt),
                    "O conteúdo ou site informado envolve material malicioso, sensível ou pornográfico e não pode ser acessado.");
            }

            var urlsExternas = urlsParaValidar
                .Where(u => Uri.TryCreate(u, UriKind.Absolute, out var uri) && !EhHostLocalOuSintetico(uri.Host))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var promptRelevante = !string.IsNullOrWhiteSpace(contextoOuPrompt) &&
                                  contextoOuPrompt.Trim().Length >= 8;

            if (_gemini == null || (urlsExternas.Count == 0 && !promptRelevante))
            {
                return;
            }

            // Para ambientes puramente locais/sintéticos (ex.: localhost / *.test) só aciona IA se não houver URL externa e o texto pedir acesso suspeito;
            // se houver apenas localhost + texto corporativo curto de teste local, evita latência desnecessária, exceto quando houver URL externa real.
            if (urlsExternas.Count == 0 && urlsParaValidar.Count > 0 && urlsParaValidar.All(u =>
                    Uri.TryCreate(u, UriKind.Absolute, out var uri) && EhHostLocalOuSintetico(uri.Host)))
            {
                return;
            }

            var sb = new StringBuilder();
            if (urlsExternas.Count > 0)
            {
                sb.AppendLine("URLS QUE O NAVEGADOR VAI ACESSAR:");
                foreach (var u in urlsExternas.Take(10))
                {
                    sb.AppendLine($"- {u}");
                }
            }
            if (!string.IsNullOrWhiteSpace(contextoOuPrompt))
            {
                var resumoPrompt = contextoOuPrompt.Trim();
                if (resumoPrompt.Length > 1500) resumoPrompt = resumoPrompt[..1500];
                sb.AppendLine($"CONTEXTO / PROMPT INFORMADO:\n{resumoPrompt}");
            }

            await AvaliarComIaECacheAsync("pre", sb.ToString(), ct);
        }

        public async Task ValidarPaginaCarregadaAsync(
            string? urlAtual,
            string? tituloPagina,
            string? snapshotDom,
            CancellationToken ct = default)
        {
            if (!string.IsNullOrWhiteSpace(urlAtual))
            {
                ValidarUrlDeterministica(urlAtual);
            }

            var textoCombinado = $"{tituloPagina}\n{snapshotDom}";
            if (RegexAlertaNavegadorMalicioso.IsMatch(textoCombinado))
            {
                throw CriarAlerta(
                    "MALICIOSO",
                    "O navegador detectou aviso de segurança/phishing/malware na página carregada.");
            }

            if (RegexConteudoAdultoSnapshot.IsMatch(textoCombinado))
            {
                throw CriarAlerta(
                    "PORNOGRAFICO",
                    "A página carregada apresenta conteúdo adulto/pornográfico incompatível com a plataforma.");
            }

            if (_gemini == null)
            {
                return;
            }

            if (Uri.TryCreate(urlAtual?.Trim(), UriKind.Absolute, out var uri) &&
                EhHostLocalOuSintetico(uri.Host) &&
                string.IsNullOrWhiteSpace(snapshotDom))
            {
                return;
            }

            var sb = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(urlAtual)) sb.AppendLine($"URL FINAL CARREGADA: {urlAtual.Trim()}");
            if (!string.IsNullOrWhiteSpace(tituloPagina)) sb.AppendLine($"TÍTULO DA PÁGINA: {tituloPagina.Trim()}");
            if (!string.IsNullOrWhiteSpace(snapshotDom))
            {
                var trecho = snapshotDom.Trim();
                if (trecho.Length > 3500) trecho = trecho[..3500];
                sb.AppendLine($"TRECHO DO CONTEÚDO / SNAPSHOT DA PÁGINA:\n{trecho}");
            }

            if (sb.Length == 0) return;

            await AvaliarComIaECacheAsync("dom", sb.ToString(), ct);
        }

        public void ValidarSiteAntesDeAcessarSync(
            string? urlAlvo,
            string? contextoOuPrompt = null,
            IEnumerable<string>? urlsAdicionais = null)
        {
            Task.Run(() => ValidarSiteAntesDeAcessarAsync(urlAlvo, contextoOuPrompt, urlsAdicionais, CancellationToken.None))
                .GetAwaiter()
                .GetResult();
        }

        private async Task AvaliarComIaECacheAsync(string fase, string conteudoAvaliacao, CancellationToken ct)
        {
            var chave = CacheKeyBuilder.Build(
                "moderacao-site",
                fase,
                GerarHashCurto(conteudoAvaliacao));

            ResultadoModeracao? resultado = null;

            if (_cache != null)
            {
                resultado = await _cache.GetOrCreateAsync(
                    CacheNamespaces.Planos,
                    chave,
                    async token => await ConsultarIaAsync(conteudoAvaliacao, token),
                    ttl: TtlCacheModeracao,
                    shouldCache: static r => r != null,
                    ct: ct);
            }
            else
            {
                resultado = await ConsultarIaAsync(conteudoAvaliacao, ct);
            }

            if (resultado != null && !resultado.Permitido)
            {
                throw CriarAlerta(
                    resultado.Categoria,
                    string.IsNullOrWhiteSpace(resultado.Motivo)
                        ? "A IA classificou o site como malicioso, sensível ou pornográfico."
                        : resultado.Motivo.Trim());
            }
        }

        private async Task<ResultadoModeracao?> ConsultarIaAsync(string conteudoAvaliacao, CancellationToken ct)
        {
            if (_gemini == null) return null;

            try
            {
                var resposta = await _gemini.GerarJsonAsync(
                    SystemPromptModeracao,
                    conteudoAvaliacao,
                    ct,
                    temperature: 0.0);

                var parsed = JsonSerializer.Deserialize<ResultadoModeracao>(resposta, JsonOpts);
                return parsed;
            }
            catch (SiteIndevidoException)
            {
                throw;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // Se a API do Gemini estiver sem chave em testes ou momentaneamente sobrecarregada,
                // não bloqueia fluxos legítimos além dos filtros determinísticos já aplicados.
                _logger?.LogWarning("Falha não-bloqueante ao consultar moderação Gemini: {Mensagem}", ex.Message);
                return null;
            }
        }

        private static List<string> ColetarUrls(
            string? urlAlvo,
            string? contextoOuPrompt,
            IEnumerable<string>? urlsAdicionais)
        {
            var lista = new List<string>();
            var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void AdicionarTexto(string? valor)
            {
                if (string.IsNullOrWhiteSpace(valor)) return;
                var trimmed = valor.Trim();
                if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uriDireta) &&
                    (uriDireta.Scheme == Uri.UriSchemeHttp || uriDireta.Scheme == Uri.UriSchemeHttps))
                {
                    if (vistos.Add(uriDireta.AbsoluteUri)) lista.Add(uriDireta.AbsoluteUri);
                }

                foreach (Match m in RegexUrlNoTexto.Matches(trimmed))
                {
                    var candidato = m.Value.Trim().TrimEnd('.', ',', ';', ')', ']', '>', '"', '\'');
                    if (Uri.TryCreate(candidato, UriKind.Absolute, out var uriMatch) &&
                        (uriMatch.Scheme == Uri.UriSchemeHttp || uriMatch.Scheme == Uri.UriSchemeHttps) &&
                        vistos.Add(uriMatch.AbsoluteUri))
                    {
                        lista.Add(uriMatch.AbsoluteUri);
                    }
                }
            }

            AdicionarTexto(urlAlvo);
            AdicionarTexto(contextoOuPrompt);
            if (urlsAdicionais != null)
            {
                foreach (var u in urlsAdicionais) AdicionarTexto(u);
            }

            return lista;
        }

        private static void ValidarUrlDeterministica(string url)
        {
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                return;
            }

            var host = uri.Host.Trim().ToLowerInvariant();
            var hostECaminho = $"{host}{uri.PathAndQuery}".ToLowerInvariant();

            if (EhIpMetadataBloqueado(host))
            {
                throw CriarAlerta("MALICIOSO", $"Destino de rede restrito/indevido bloqueado ({host}).");
            }

            foreach (var tld in TldsProibidos)
            {
                if (host.EndsWith(tld, StringComparison.OrdinalIgnoreCase))
                {
                    var cat = tld == ".onion" ? "MALICIOSO" : "PORNOGRAFICO";
                    throw CriarAlerta(cat, $"Domínio '{host}' pertence a categoria imprópria ({tld}).");
                }
            }

            if (RegexHostPornografico.IsMatch(hostECaminho))
            {
                throw CriarAlerta("PORNOGRAFICO", $"O domínio/URL '{host}' foi identificado como conteúdo pornográfico ou adulto.");
            }

            if (RegexHostMalicioso.IsMatch(hostECaminho))
            {
                throw CriarAlerta("MALICIOSO", $"O domínio/URL '{host}' foi identificado como potencialmente malicioso ou sensível.");
            }
        }

        private static bool EhIpMetadataBloqueado(string host)
        {
            if (host.Equals("metadata.google.internal", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (!IPAddress.TryParse(host, out var ip))
            {
                return false;
            }

            var bytes = ip.GetAddressBytes();
            return bytes.Length == 4 && bytes[0] == 169 && bytes[1] == 254;
        }

        private static bool EhHostLocalOuSintetico(string host)
        {
            if (string.IsNullOrWhiteSpace(host)) return false;
            var h = host.Trim().ToLowerInvariant();
            if (h is "localhost" or "127.0.0.1" or "::1" || h.EndsWith(".local") || h.EndsWith(".test") || h.EndsWith(".localhost"))
            {
                return true;
            }
            return false;
        }

        private static string InferirCategoriaTexto(string texto)
        {
            var t = texto.ToLowerInvariant();
            if (t.Contains("porn") || t.Contains("xvideos") || t.Contains("xnxx") || t.Contains("onlyfans") || t.Contains("hentai") || t.Contains("adulto"))
                return "PORNOGRAFICO";
            if (t.Contains("malware") || t.Contains("ransomware") || t.Contains("phishing") || t.Contains("trojan") || t.Contains("malicioso"))
                return "MALICIOSO";
            return "CONTEUDO_SENSIVEL";
        }

        private static SiteIndevidoException CriarAlerta(string? categoria, string motivo)
        {
            var catNorm = string.IsNullOrWhiteSpace(categoria) ? "INDEVIDO" : categoria.Trim().ToUpperInvariant();
            var rotulo = catNorm switch
            {
                "PORNOGRAFICO" => "conteúdo pornográfico",
                "MALICIOSO" => "site malicioso",
                "CONTEUDO_SENSIVEL" => "conteúdo sensível",
                _ => "site impróprio"
            };
            return new SiteIndevidoException(
                catNorm,
                $"Alerta de site indevido: acesso bloqueado por {rotulo}. {motivo}");
        }

        private static string GerarHashCurto(string texto)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(texto.Trim().ToLowerInvariant()));
            return Convert.ToHexString(bytes)[..16];
        }

        private sealed class ResultadoModeracao
        {
            public bool Permitido { get; set; } = true;
            public string? Categoria { get; set; }
            public string? Motivo { get; set; }
        }
    }
}
