using Microsoft.Extensions.Options;
using QoreAnalytics.Applications.Configurations;
using QoreAnalytics.Exceptions;
using System.Text.Json;

namespace QoreAnalytics.Applications.Services
{
    /// <summary>
    /// Cliente HTTP compartilhado para chamadas à API do Google Gemini com fallback de modelos e retry.
    /// </summary>
    public class GeminiClientService
    {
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

            var modelos = new[] { cfg.Model }
                .Concat(cfg.ModelosReserva ?? [])
                .Where(m => !string.IsNullOrWhiteSpace(m))
                .Select(m => m.Replace("models/", "").Trim())
                .Distinct()
                .ToList();

            if (modelos.Count == 0)
            {
                throw new DomainException("Nenhum modelo de IA configurado.");
            }

            var payload = new
            {
                systemInstruction = new { parts = new[] { new { text = systemInstruction } } },
                contents = new[] { new { parts = new[] { new { text = userPrompt } } } },
                generationConfig = new { responseMimeType = "application/json" }
            };

            const int tentativasPorModelo = 2;

            foreach (var modelo in modelos)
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
                            return LimparCercasMarkdown(ExtrairTexto(corpo));
                        }

                        var status = (int)response.StatusCode;

                        if (status == 404) break;

                        if (status is not (429 or 500 or 503 or 504))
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
                        // Timeout transitório: tenta novamente antes de passar ao próximo modelo
                    }
                    catch (HttpRequestException)
                    {
                        // Falha transitória de rede: tenta novamente antes de passar ao próximo modelo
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
            if (!limpo.StartsWith("```", StringComparison.Ordinal))
            {
                return limpo;
            }

            var quebra = limpo.IndexOf('\n');
            var fim = limpo.LastIndexOf("```", StringComparison.Ordinal);
            if (quebra >= 0 && fim > quebra + 1)
            {
                return limpo[(quebra + 1)..fim].Trim();
            }

            return limpo.Replace("```json", string.Empty, StringComparison.OrdinalIgnoreCase)
                        .Replace("```", string.Empty)
                        .Trim();
        }
    }
}
