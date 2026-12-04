using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace QoreAnalytics.Interfaces
{
    /// <summary>
    /// Namespaces de cache versionados (invalidação O(1) via incremento atômico de versão, sem KEYS *).
    /// </summary>
    public static class CacheNamespaces
    {
        public const string Dashboard = "dashboard";
        public const string Execucoes = "execucoes";
        public const string Historico = "historico";
        public const string Planos = "planos";
        public const string Relatorios = "relatorios";
        public const string Assinaturas = "assinaturas";
        public const string Projetos = "projetos";
        public const string Empresas = "empresas";
        public const string Usuarios = "usuarios";
        public const string Enums = "enums";
        public const string Moderacao = "moderacao";

        public static readonly IReadOnlyList<string> Todos = new[]
        {
            Dashboard,
            Execucoes,
            Historico,
            Planos,
            Relatorios,
            Assinaturas,
            Projetos,
            Empresas,
            Usuarios,
            Enums,
            Moderacao
        };
    }

    /// <summary>
    /// Montador determinístico de chaves de cache com isolamento estrito por escopo RBAC.
    /// </summary>
    public static class CacheKeyBuilder
    {
        public static string Build(params object?[] parts)
        {
            if (parts == null || parts.Length == 0)
            {
                return "default";
            }

            var normalized = new string[parts.Length];
            for (var i = 0; i < parts.Length; i++)
            {
                normalized[i] = FormatarParte(parts[i]);
            }

            return string.Join("|", normalized);
        }

        public static string BuildScope(EscopoAcessoUsuario? escopo)
        {
            if (escopo == null || escopo.AcessoIrrestrito)
            {
                return "admin:all";
            }

            var perfil = escopo.Perfil?.ToString() ?? "USER";
            var uid = escopo.UsuarioId?.ToString("N") ?? "anon";
            var pids = escopo.ProjetosPermitidos
                .Distinct()
                .OrderBy(id => id)
                .ToArray();

            var pidPart = pids.Length == 0 ? "none" : string.Join(",", pids);
            if (pidPart.Length > 48)
            {
                pidPart = "h" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(pidPart)))[..12];
            }

            return $"{perfil}:{uid}:p[{pidPart}]";
        }

        private static string FormatarParte(object? valor) => valor switch
        {
            null => "_",
            string s => string.IsNullOrWhiteSpace(s) ? "_" : Uri.EscapeDataString(s.Trim().ToLowerInvariant()),
            DateTime dt => dt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
            Guid g => g.ToString("N"),
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture) ?? "_",
            _ => valor.ToString() ?? "_"
        };
    }

    public sealed class CacheStatusDto
    {
        public bool Enabled { get; set; }
        public bool RedisConfigured { get; set; }
        public bool RedisConnected { get; set; }
        public string ActiveBackend { get; set; } = "disabled";
        public bool CircuitOpen { get; set; }
        public DateTime? CircuitRetryAtUtc { get; set; }
        public double? RedisPingMs { get; set; }
        public string InstanceName { get; set; } = string.Empty;
        public string? Endpoint { get; set; }
        public long Hits { get; set; }
        public long Misses { get; set; }
        public double HitRatePercent { get; set; }
        public long MemoryFallbackHits { get; set; }
        public long RedisErrors { get; set; }
        public long Invalidations { get; set; }
        public Dictionary<string, long> NamespaceVersions { get; set; } = new();
    }

    /// <summary>
    /// Contrato central de cache distribuído com fallback em memória e proteção contra stampede.
    /// </summary>
    public interface IAppCacheService
    {
        Task<T> GetOrCreateAsync<T>(
            string ns,
            string cacheKey,
            Func<CancellationToken, Task<T>> factory,
            TimeSpan? ttl = null,
            Func<T, bool>? shouldCache = null,
            CancellationToken ct = default);

        T GetOrCreate<T>(
            string ns,
            string cacheKey,
            Func<T> factory,
            TimeSpan? ttl = null,
            Func<T, bool>? shouldCache = null);

        Task InvalidateNamespaceAsync(params string[] namespaces);

        void InvalidateNamespace(params string[] namespaces);

        Task<CacheStatusDto> GetStatusAsync(CancellationToken ct = default);
    }
}
