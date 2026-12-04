using System;
using System.IO;
using System.Linq;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using QoreAnalytics.Applications.Autentication;
using QoreAnalytics.Interfaces;

namespace QoreAnalytics.Middleware
{
    /// <summary>
    /// Middleware central de RBAC que bloqueia perfil DEV em rotas de escrita/criação/execução de testes (HTTP 403)
    /// e valida perfis declarados via [ExigirPerfis(...)].
    /// </summary>
    public sealed class AutorizacaoRbacMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly IHostEnvironment _env;

        public AutorizacaoRbacMiddleware(RequestDelegate next, IHostEnvironment env)
        {
            _next = next;
            _env = env;
        }

        public async Task InvokeAsync(HttpContext context, IProjetoAcessoService acessoService)
        {
            var metodo = context.Request.Method;
            var path = context.Request.Path.Value ?? string.Empty;

            var endpoint = context.GetEndpoint();
            var attrPerfis = endpoint?.Metadata.GetOrderedMetadata<ExigirPerfisAttribute>().LastOrDefault();

            if (!path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase) ||
                HttpMethods.IsHead(metodo) ||
                HttpMethods.IsOptions(metodo) ||
                path.StartsWith("/api/Autenticacao/login", StringComparison.OrdinalIgnoreCase) ||
                endpoint?.Metadata.GetMetadata<Microsoft.AspNetCore.Authorization.IAllowAnonymous>() != null)
            {
                await _next(context);
                return;
            }

            var fallbackId = await ExtrairUsuarioFallbackAsync(context);
            var usuarioEfetivo = acessoService.ResolverUsuarioEfetivoId(context.User, fallbackId);

            if (!usuarioEfetivo.HasValue)
            {
                if (attrPerfis != null)
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    context.Response.ContentType = "application/json; charset=utf-8";
                    await context.Response.WriteAsJsonAsync(
                        new { mensagem = "Autenticação necessária para acessar este recurso." },
                        context.RequestAborted);
                    return;
                }

                await _next(context);
                return;
            }

            EscopoAcessoUsuario escopo;
            try
            {
                escopo = await acessoService.ResolverEscopoAsync(context.User, fallbackId, context.RequestAborted);
                context.Items["Qore.EscopoAcessoUsuario"] = escopo;
            }
            catch (UnauthorizedAccessException ex)
            {
                await ResponderProibidoAsync(context, ex.Message);
                return;
            }

            if (!HttpMethods.IsGet(metodo) && escopo.EhDev && !EhRotaExcecaoEscrita(path))
            {
                await ResponderProibidoAsync(
                    context,
                    "Acesso negado (403): usuários com perfil DEV possuem permissão estritamente de leitura (Read-Only) e não podem criar ou executar testes.");
                return;
            }

            if (attrPerfis is { PerfisPermitidos.Length: > 0 } &&
                (!escopo.Perfil.HasValue || !attrPerfis.PerfisPermitidos.Contains(escopo.Perfil.Value)))
            {
                await ResponderProibidoAsync(
                    context,
                    $"Acesso negado (403): o perfil '{escopo.Perfil}' não possui permissão para esta rota.");
                return;
            }

            await _next(context);
        }

        private static bool EhRotaExcecaoEscrita(string path) =>
            path.StartsWith("/api/Autenticacao/login", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("/api/usuarios/atualizar-foto", StringComparison.OrdinalIgnoreCase);

        private async Task<Guid?> ExtrairUsuarioFallbackAsync(HttpContext context)
        {
            if (!_env.IsDevelopment())
            {
                return null;
            }

            if (Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var jwtId) &&
                jwtId != Guid.Empty)
            {
                return null;
            }

            if (context.Request.Headers.TryGetValue("X-Usuario-Id", out var headerVal) &&
                Guid.TryParse(headerVal.FirstOrDefault(), out var headerGuid) &&
                headerGuid != Guid.Empty)
            {
                return headerGuid;
            }

            if (context.Request.Query.TryGetValue("usuarioId", out var queryVal) &&
                Guid.TryParse(queryVal.FirstOrDefault(), out var queryGuid) &&
                queryGuid != Guid.Empty)
            {
                return queryGuid;
            }

            if (context.Request.ContentType != null &&
                context.Request.ContentType.Contains("application/json", StringComparison.OrdinalIgnoreCase) &&
                context.Request.ContentLength is > 0 and < 2_097_152)
            {
                context.Request.EnableBuffering();
                using var reader = new StreamReader(context.Request.Body, Encoding.UTF8, leaveOpen: true);
                var corpo = await reader.ReadToEndAsync(context.RequestAborted);
                context.Request.Body.Position = 0;

                if (!string.IsNullOrWhiteSpace(corpo))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(corpo);
                        if (doc.RootElement.ValueKind == JsonValueKind.Object)
                        {
                            foreach (var prop in doc.RootElement.EnumerateObject())
                            {
                                if (string.Equals(prop.Name, "usuarioId", StringComparison.OrdinalIgnoreCase) &&
                                    prop.Value.ValueKind == JsonValueKind.String &&
                                    Guid.TryParse(prop.Value.GetString(), out var bodyGuid) &&
                                    bodyGuid != Guid.Empty)
                                {
                                    return bodyGuid;
                                }
                            }
                        }
                    }
                    catch
                    {
                        // Deixa o controller validar payloads JSON inválidos
                    }
                }
            }

            return null;
        }

        private static async Task ResponderProibidoAsync(HttpContext context, string mensagem)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            context.Response.ContentType = "application/json; charset=utf-8";
            await context.Response.WriteAsJsonAsync(new { mensagem }, context.RequestAborted);
        }
    }
}
