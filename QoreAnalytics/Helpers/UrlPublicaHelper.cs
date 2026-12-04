using System;
using Microsoft.AspNetCore.Http;

namespace QoreAnalytics.Helpers
{
    /// <summary>
    /// Resolve URLs relativas (fotos, relatórios, vídeos e screenshots) contra a base pública da requisição HTTP.
    /// </summary>
    public static class UrlPublicaHelper
    {
        public static string ObterBaseUrlPublica(HttpRequest? request)
        {
            if (request == null || !request.Host.HasValue)
            {
                return string.Empty;
            }

            return $"{request.Scheme}://{request.Host}{request.PathBase}".TrimEnd('/');
        }

        public static string Resolver(string? url, string? baseUrl)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                return string.Empty;
            }

            var limpa = url.Trim();
            var baseNorm = string.IsNullOrWhiteSpace(baseUrl) ? string.Empty : baseUrl.Trim().TrimEnd('/');

            if (limpa.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                limpa.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                limpa.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(baseNorm))
            {
                return limpa;
            }

            return limpa.StartsWith('/') ? $"{baseNorm}{limpa}" : $"{baseNorm}/{limpa}";
        }

        public static string? ResolverOpcional(string? url, string? baseUrl)
            => string.IsNullOrWhiteSpace(url) ? url : Resolver(url, baseUrl);
    }
}
