using System;
using System.Linq;
using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using QoreAnalytics.DTOs.PlaywrightDto;

namespace QoreAnalytics.Applications.Autentication
{
    /// <summary>
    /// Helper centralizado para extrair identificação do chamador (JWT, X-Usuario-Id ou ?usuarioId=) e contexto HTTP.
    /// </summary>
    public static class HttpContextCallerHelper
    {
        public static Guid? ExtrairUsuarioFallback(HttpRequest request)
        {
            if (request.Headers.TryGetValue("X-Usuario-Id", out var headerVal) &&
                Guid.TryParse(headerVal.FirstOrDefault(), out var headerGuid) &&
                headerGuid != Guid.Empty)
            {
                return headerGuid;
            }

            if (request.Query.TryGetValue("usuarioId", out var queryVal) &&
                Guid.TryParse(queryVal.FirstOrDefault(), out var queryGuid) &&
                queryGuid != Guid.Empty)
            {
                return queryGuid;
            }

            return null;
        }

        public static ContextoCallerExecucao ExtrairContextoCaller(HttpContext httpContext, Guid? payloadUsuarioId = null)
        {
            Guid? usuarioId = null;
            var claimId = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (Guid.TryParse(claimId, out var parsed) && parsed != Guid.Empty)
            {
                usuarioId = parsed;
            }
            else
            {
                usuarioId = ExtrairUsuarioFallback(httpContext.Request) ?? payloadUsuarioId;
            }

            var ip = httpContext.Connection.RemoteIpAddress ?? IPAddress.Loopback;
            var ua = httpContext.Request.Headers.UserAgent.ToString();

            return new ContextoCallerExecucao
            {
                UsuarioId = usuarioId,
                EnderecoIp = ip,
                AgenteUsuario = string.IsNullOrWhiteSpace(ua) ? null : ua
            };
        }
    }
}
