using System;
using System.Collections.Generic;
using System.Linq;
using StackExchange.Redis;

namespace QoreAnalytics.Applications.Configurations
{
    /// <summary>
    /// Configurações de cache distribuído com Redis e fallback resiliente em memória.
    /// </summary>
    public class RedisSettings
    {
        public bool Enabled { get; set; } = true;
        public string ConnectionString { get; set; } = string.Empty;
        public string InstanceName { get; set; } = "qore:";
        public int DefaultTtlSeconds { get; set; } = 120;
        public int DashboardTtlSeconds { get; set; } = 60;
        public int CatalogTtlSeconds { get; set; } = 300;
        public int ConnectTimeoutMs { get; set; } = 1200;
        public int SyncTimeoutMs { get; set; } = 1200;
        public int CircuitBreakSeconds { get; set; } = 15;
        public bool FallbackToMemoryOnFailure { get; set; } = true;
        public int MemoryFallbackMaxTtlSeconds { get; set; } = 30;

        /// <summary>
        /// Resolve a string de conexão a partir das fontes suportadas (Redis:ConnectionString, ConnectionStrings:Redis ou REDIS_URL).
        /// </summary>
        public static string ResolverConnectionString(IConfiguration configuration)
        {
            var candidatos = new[]
            {
                configuration["Redis:ConnectionString"],
                configuration.GetConnectionString("Redis"),
                configuration["REDIS_URL"],
                configuration["REDIS_CONNECTION_STRING"]
            };

            return candidatos.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c))?.Trim() ?? string.Empty;
        }

        /// <summary>
        /// Converte connection strings no formato StackExchange.Redis ou URI (redis:// / rediss://) para ConfigurationOptions resilientes.
        /// </summary>
        public static ConfigurationOptions? CriarConfigurationOptions(RedisSettings settings)
        {
            var raw = (settings.ConnectionString ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(raw) || !settings.Enabled)
            {
                return null;
            }

            ConfigurationOptions options;
            if ((raw.StartsWith("redis://", StringComparison.OrdinalIgnoreCase) ||
                 raw.StartsWith("rediss://", StringComparison.OrdinalIgnoreCase)) &&
                Uri.TryCreate(raw, UriKind.Absolute, out var uri) &&
                !string.IsNullOrWhiteSpace(uri.Host))
            {
                var ssl = string.Equals(uri.Scheme, "rediss", StringComparison.OrdinalIgnoreCase);
                var port = uri.Port > 0 ? uri.Port : (ssl ? 6380 : 6379);

                options = new ConfigurationOptions
                {
                    Ssl = ssl
                };
                options.EndPoints.Add(uri.Host, port);

                if (!string.IsNullOrEmpty(uri.UserInfo))
                {
                    var sep = uri.UserInfo.IndexOf(':');
                    if (sep >= 0)
                    {
                        var user = Uri.UnescapeDataString(uri.UserInfo[..sep]);
                        var pass = Uri.UnescapeDataString(uri.UserInfo[(sep + 1)..]);
                        if (!string.IsNullOrWhiteSpace(user) &&
                            !string.Equals(user, "default", StringComparison.OrdinalIgnoreCase))
                        {
                            options.User = user;
                        }
                        if (!string.IsNullOrEmpty(pass))
                        {
                            options.Password = pass;
                        }
                    }
                    else
                    {
                        options.Password = Uri.UnescapeDataString(uri.UserInfo);
                    }
                }

                var dbPath = uri.AbsolutePath.Trim('/');
                if (int.TryParse(dbPath, out var dbIndex) && dbIndex >= 0)
                {
                    options.DefaultDatabase = dbIndex;
                }
            }
            else
            {
                options = ConfigurationOptions.Parse(raw, ignoreUnknown: true);
            }

            if (options.EndPoints.Count == 0)
            {
                return null;
            }

            var connectMs = Math.Clamp(settings.ConnectTimeoutMs, 200, 10000);
            var syncMs = Math.Clamp(settings.SyncTimeoutMs, 200, 10000);

            options.AbortOnConnectFail = false;
            options.ConnectTimeout = connectMs;
            options.SyncTimeout = syncMs;
            options.AsyncTimeout = syncMs;
            options.ConnectRetry = 1;
            options.KeepAlive = 30;

            return options;
        }
    }
}
