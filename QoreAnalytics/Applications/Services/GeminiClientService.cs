using Microsoft.Extensions.Options;
using QoreAnalytics.Applications.Configurations;
using QoreAnalytics.Exceptions;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;

namespace QoreAnalytics.Applications.Services
{
    /// <summary>
    /// Cliente HTTP compartilhado para chamadas à API do Google Gemini com cadeia de fallback multi-modelo e cooldown automático.
    /// </summary>
    public class GeminiClientService
    {
        private static readonly TimeSpan CooldownRateLimit = TimeSpan.FromSeconds(40);
        private static readonly TimeSpan CooldownIndisponivel = TimeSpan.FromSeconds(20);
        private static readonly TimeSpan TimeoutPorTentativa = TimeSpan.FromSeconds(12);
        private static readonly TimeSpan OrcamentoTotalChamada = TimeSpan.FromSeconds(28);
        private static readonly ConcurrentDictionary<string, DateTimeOffset> CooldownPorModelo = new(StringComparer.OrdinalIgnoreCase);

        private static readonly string[] CadeiaFallbackPadrao =
        [
            "gemini-3.5-flash-lite",
            "gemini-flash-lite-latest",
            "gemini-3.1-flash-lite",
            "gemini-3-flash-preview",
            "gemini-3.1-flash-lite-preview",
            "gemini-3.8-flash",
            "gemini-3.5-flash"
        ];

        private static readonly HashSet<string> ModelosDescontinuados = new(StringComparer.OrdinalIgnoreCase)
        {
            "gemini-2.5-flash",
            "gemini-2.5-flash-lite",
            "gemini-2.0-flash"
        };

        private readonly HttpClient _httpClient;
        private readonly IOptions<GeminiSettings> _geminiOptions;

        public GeminiClientService(HttpClient httpClient, IOptions<GeminiSettings> geminiOptions)
        {
            _httpClient = httpClient;
            _geminiOptions = geminiOptions;
        }

        public async Task<string> GerarJsonAsync(
            string systemInstruction,
            string userPrompt,
            CancellationToken ct = default,
            double? temperature = null)
        {
            var cfg = _geminiOptions.Value;

            if (string.IsNullOrWhiteSpace(cfg.ApiKey))
            {
                throw new DomainException("A chave da API do Gemini não está configurada.");
            }

            var modelosConfigurados = new[] { cfg.Model }
                .Concat(cfg.ModelosReserva ?? [])
                .Concat(CadeiaFallbackPadrao)
                .Where(m => !string.IsNullOrWhiteSpace(m))
                .Select(m => m.Replace("models/", "").Trim())
                .Where(m => !ModelosDescontinuados.Contains(m))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (modelosConfigurados.Count == 0)
            {
                throw new DomainException("Nenhum modelo de IA configurado.");
            }

            var agora = DateTimeOffset.UtcNow;
            var modelosDisponiveis = modelosConfigurados
                .Where(m => !EstaEmCooldown(m, agora))
                .Concat(modelosConfigurados
                    .Where(m => EstaEmCooldown(m, agora))
                    .OrderBy(m => CooldownPorModelo.GetValueOrDefault(m)))
                .ToList();

            var generationConfig = temperature.HasValue
                ? (object)new { responseMimeType = "application/json", temperature = temperature.Value }
                : new { responseMimeType = "application/json", temperature = 0.2 };

            var payload = new
            {
                systemInstruction = new { parts = new[] { new { text = systemInstruction } } },
                contents = new[] { new { parts = new[] { new { text = userPrompt } } } },
                generationConfig
            };

            var swTotal = Stopwatch.StartNew();

            for (var idx = 0; idx < modelosDisponiveis.Count; idx++)
            {
                if (swTotal.Elapsed >= OrcamentoTotalChamada) break;

                var modelo = modelosDisponiveis[idx];
                // Faz 1 retry rápido apenas no modelo principal se der 503 momentâneo; demais fallbacks fazem 1 tentativa direta
                var maxTentativas = idx == 0 ? 2 : 1;

                for (var tentativa = 1; tentativa <= maxTentativas; tentativa++)
                {
                    if (swTotal.Elapsed >= OrcamentoTotalChamada) break;

                    try
                    {
                        using var ctsTentativa = CancellationTokenSource.CreateLinkedTokenSource(ct);
                        ctsTentativa.CancelAfter(TimeoutPorTentativa);

                        using var req = new HttpRequestMessage(
                            HttpMethod.Post, $"models/{modelo}:generateContent");
                        req.Headers.Add("x-goog-api-key", cfg.ApiKey);
                        req.Content = JsonContent.Create(payload);

                        using var response = await _httpClient.SendAsync(req, ctsTentativa.Token);
                        var corpo = await response.Content.ReadAsStringAsync(ctsTentativa.Token);

                        if (response.IsSuccessStatusCode)
                        {
                            CooldownPorModelo.TryRemove(modelo, out _);
                            return LimparCercasMarkdown(ExtrairTexto(corpo));
                        }

                        var status = (int)response.StatusCode;

                        if (status == 404)
                        {
                            CooldownPorModelo[modelo] = DateTimeOffset.UtcNow.AddMinutes(30);
                            break;
                        }

                        if (status == 429)
                        {
                            CooldownPorModelo[modelo] = DateTimeOffset.UtcNow.Add(CooldownRateLimit);
                            break;
                        }

                        if (status == 503)
                        {
                            if (tentativa < maxTentativas)
                            {
                                await Task.Delay(700, ct);
                                continue;
                            }

                            CooldownPorModelo[modelo] = DateTimeOffset.UtcNow.Add(CooldownIndisponivel);
                            break;
                        }

                        if (status is not (500 or 504))
                        {
                            throw new DomainException("Não foi possível processar a solicitação na IA.");
                        }
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (OperationCanceledException)
                    {
                        // Timeout por tentativa: coloca em cooldown curto e avança para o próximo modelo
                        CooldownPorModelo[modelo] = DateTimeOffset.UtcNow.Add(CooldownIndisponivel);
                        break;
                    }
                    catch (HttpRequestException)
                    {
                        // Falha transitória de rede
                        if (tentativa >= maxTentativas)
                        {
                            CooldownPorModelo[modelo] = DateTimeOffset.UtcNow.Add(CooldownIndisponivel);
                            break;
                        }
                    }

                    if (tentativa < maxTentativas)
                    {
                        await Task.Delay(700, ct);
                    }
                }
            }

            throw new DomainException(
                "A IA está sobrecarregada no momento. Tente novamente em instantes.");
        }

        private static bool EstaEmCooldown(string modelo, DateTimeOffset agora) =>
            CooldownPorModelo.TryGetValue(modelo, out var expiraEm) && expiraEm > agora;

        private static string ExtrairTexto(string corpo)
        {
            using var json = JsonDocument.Parse(corpo);

            if (json.RootElement.TryGetProperty("promptFeedback", out var feedback) &&
                feedback.TryGetProperty("blockReason", out var blockReasonProp))
            {
                var blockReason = blockReasonProp.GetString();
                if (!string.IsNullOrWhiteSpace(blockReason))
                {
                    throw new SiteIndevidoException(
                        MapearCategoriaGemini(blockReason),
                        $"Alerta de site indevido: a IA identificou conteúdo sensível, malicioso ou impróprio ({blockReason}) e bloqueou o acesso.");
                }
            }

            if (json.RootElement.TryGetProperty("candidates", out var candidates)
                && candidates.GetArrayLength() > 0)
            {
                var primeiro = candidates[0];
                if (primeiro.TryGetProperty("finishReason", out var finishReasonProp))
                {
                    var finishReason = finishReasonProp.GetString();
                    if (EhBloqueioSegurancaGemini(finishReason))
                    {
                        throw new SiteIndevidoException(
                            MapearCategoriaGemini(finishReason!),
                            $"Alerta de site indevido: a IA bloqueou a análise por risco de conteúdo malicioso, sensível ou pornográfico ({finishReason}).");
                    }
                }

                if (primeiro.TryGetProperty("content", out var content)
                    && content.TryGetProperty("parts", out var parts))
                {
                    var texto = string.Concat(parts.EnumerateArray()
                        .Where(p => p.TryGetProperty("text", out _))
                        .Select(p => p.GetProperty("text").GetString()));

                    if (!string.IsNullOrWhiteSpace(texto))
                    {
                        return texto;
                    }
                }
            }

            throw new DomainException("A IA não retornou conteúdo. Tente reformular o pedido.");
        }

        private static bool EhBloqueioSegurancaGemini(string? reason)
        {
            if (string.IsNullOrWhiteSpace(reason)) return false;
            return reason.Equals("SAFETY", StringComparison.OrdinalIgnoreCase) ||
                   reason.Equals("PROHIBITED_CONTENT", StringComparison.OrdinalIgnoreCase) ||
                   reason.Equals("BLOCKLIST", StringComparison.OrdinalIgnoreCase) ||
                   reason.Equals("IMAGE_SAFETY", StringComparison.OrdinalIgnoreCase) ||
                   reason.Equals("SPII", StringComparison.OrdinalIgnoreCase) ||
                   reason.Equals("SEXUALLY_EXPLICIT", StringComparison.OrdinalIgnoreCase) ||
                   reason.Equals("DANGEROUS_CONTENT", StringComparison.OrdinalIgnoreCase);
        }

        private static string MapearCategoriaGemini(string reason)
        {
            if (reason.Contains("SEX", StringComparison.OrdinalIgnoreCase)) return "PORNOGRAFICO";
            if (reason.Contains("DANGEROUS", StringComparison.OrdinalIgnoreCase)) return "MALICIOSO";
            return "CONTEUDO_SENSIVEL";
        }

        private static string LimparCercasMarkdown(string texto)
        {
            var limpo = texto.Trim();
            if (limpo.StartsWith("```", StringComparison.Ordinal))
            {
                var quebra = limpo.IndexOf('\n');
                var fim = limpo.LastIndexOf("```", StringComparison.Ordinal);
                if (quebra >= 0 && fim > quebra + 1)
                {
                    limpo = limpo[(quebra + 1)..fim].Trim();
                }
                else
                {
                    limpo = limpo.Replace("```json", string.Empty, StringComparison.OrdinalIgnoreCase)
                                 .Replace("```", string.Empty)
                                 .Trim();
                }
            }

            // Se a IA colocar texto explicativo antes/depois do JSON, recorta apenas o bloco JSON principal
            var ehArrayRaiz = limpo.TrimStart().StartsWith('[') && (limpo.IndexOf('{') < 0 || limpo.IndexOf('[') < limpo.IndexOf('{'));
            var inicio = ehArrayRaiz ? limpo.IndexOf('[') : limpo.IndexOf('{');
            var fechamento = ehArrayRaiz ? ']' : '}';

            if (inicio < 0)
            {
                inicio = limpo.IndexOf('[');
                fechamento = ']';
            }

            if (inicio < 0) return limpo;

            var ultimoFechamento = limpo.LastIndexOf(fechamento);
            return ultimoFechamento > inicio
                ? limpo[inicio..(ultimoFechamento + 1)].Trim()
                : limpo;
        }
    }
}
