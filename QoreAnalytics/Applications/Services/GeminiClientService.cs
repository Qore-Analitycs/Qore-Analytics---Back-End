using Microsoft.Extensions.Options;
using QoreAnalytics.Applications.Configurations;
using QoreAnalytics.Exceptions;
using System.Collections.Concurrent;
using System.Text.Json;

namespace QoreAnalytics.Applications.Services
{
    /// <summary>
    /// Cliente HTTP compartilhado para chamadas à API do Google Gemini com cadeia de fallback multi-modelo e cooldown automático.
    /// </summary>
    public class GeminiClientService
    {
        private static readonly TimeSpan CooldownDuracao = TimeSpan.FromSeconds(40);
        private static readonly ConcurrentDictionary<string, DateTimeOffset> CooldownPorModelo = new(StringComparer.OrdinalIgnoreCase);

        private static readonly string[] CadeiaFallbackPadrao =
        [
            "gemini-3.5-flash-lite",
            "gemini-3.5-flash",
            "gemini-2.5-flash",
            "gemini-2.5-flash-lite",
            "gemini-3.1-flash-lite",
            "gemini-flash-lite-latest",
            "gemini-2.0-flash"
        ];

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
            CancellationToken ct = default)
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

            var payload = new
            {
                systemInstruction = new { parts = new[] { new { text = systemInstruction } } },
                contents = new[] { new { parts = new[] { new { text = userPrompt } } } },
                generationConfig = new { responseMimeType = "application/json" }
            };

            const int tentativasPorModelo = 2;

            foreach (var modelo in modelosDisponiveis)
            {
                for (var tentativa = 1; tentativa <= tentativasPorModelo; tentativa++)
                {
                    try
                    {
                        using var req = new HttpRequestMessage(
                            HttpMethod.Post, $"models/{modelo}:generateContent");
                        req.Headers.Add("x-goog-api-key", cfg.ApiKey);
                        req.Content = JsonContent.Create(payload);

                        using var response = await _httpClient.SendAsync(req, ct);
                        var corpo = await response.Content.ReadAsStringAsync(ct);

                        if (response.IsSuccessStatusCode)
                        {
                            CooldownPorModelo.TryRemove(modelo, out _);
                            return LimparCercasMarkdown(ExtrairTexto(corpo));
                        }

                        var status = (int)response.StatusCode;

                        if (status == 404)
                        {
                            CooldownPorModelo[modelo] = DateTimeOffset.UtcNow.AddMinutes(5);
                            break;
                        }

                        if (status is 429 or 503)
                        {
                            CooldownPorModelo[modelo] = DateTimeOffset.UtcNow.Add(CooldownDuracao);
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
                    catch (TaskCanceledException)
                    {
                        // Timeout transitório: tenta novamente ou avança para o próximo modelo
                    }
                    catch (HttpRequestException)
                    {
                        // Falha transitória de rede: tenta novamente ou avança para o próximo modelo
                    }

                    if (tentativa < tentativasPorModelo)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(2 * tentativa), ct);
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

            if (json.RootElement.TryGetProperty("candidates", out var candidates)
                && candidates.GetArrayLength() > 0
                && candidates[0].TryGetProperty("content", out var content)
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

            throw new DomainException("A IA não retornou conteúdo. Tente reformular o pedido.");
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
