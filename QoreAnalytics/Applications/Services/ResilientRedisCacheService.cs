using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using QoreAnalytics.Applications.Configurations;
using QoreAnalytics.Interfaces;
using StackExchange.Redis;

namespace QoreAnalytics.Applications.Services
{
    /// <summary>
    /// Implementação resiliente de cache com Redis distribuído (versão O(1) por namespace),
    /// prevenção de stampede por single-flight, circuit breaker não bloqueante e fallback automático em memória.
    /// </summary>
    public sealed class ResilientRedisCacheService : IAppCacheService
    {
        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            ReferenceHandler = ReferenceHandler.IgnoreCycles
        };

        private readonly RedisSettings _settings;
        private readonly IMemoryCache _memoryCache;
        private readonly IConnectionMultiplexer? _mux;
        private readonly ILogger<ResilientRedisCacheService> _logger;

        private readonly ConcurrentDictionary<string, long> _localVersions = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, SemaphoreEntry> _inFlightLocks = new(StringComparer.Ordinal);

        private long _hits;
        private long _misses;
        private long _memoryFallbackHits;
        private long _redisErrors;
        private long _invalidations;
        private long _circuitOpenUntilTicks;
        private long _lastCircuitLogTicks;

        public ResilientRedisCacheService(
            IOptions<RedisSettings> options,
            IMemoryCache memoryCache,
            ILogger<ResilientRedisCacheService> logger,
            IConnectionMultiplexer? connectionMultiplexer = null)
        {
            _settings = options.Value;
            _memoryCache = memoryCache;
            _logger = logger;
            _mux = connectionMultiplexer;

            if (_mux != null)
            {
                _mux.ConnectionRestored += (_, args) =>
                {
                    Interlocked.Exchange(ref _circuitOpenUntilTicks, 0);
                    IncrementarTodasVersoesLocais();
                    _logger.LogInformation("Conexão Redis restaurada ({EndPoint}). Circuit breaker fechado.", args.EndPoint);
                };

                _mux.ConnectionFailed += (_, args) =>
                {
                    RegistrarFalhaRedis($"Falha de conexão Redis ({args.FailureType}): {args.Exception?.Message}");
                };
            }
        }

        public async Task<T> GetOrCreateAsync<T>(
            string ns,
            string cacheKey,
            Func<CancellationToken, Task<T>> factory,
            TimeSpan? ttl = null,
            Func<T, bool>? shouldCache = null,
            CancellationToken ct = default)
        {
            if (!_settings.Enabled)
            {
                return await factory(ct);
            }

            var ttlEfetivo = ResolverTtl(ns, ttl);

            if (DeveUsarRedis())
            {
                try
                {
                    var db = _mux!.GetDatabase();
                    var versao = await ObterVersaoRedisAsync(db, ns);
                    var redisDataKey = MontarChaveDadosRedis(ns, versao, cacheKey);

                    var cachedBytes = await db.StringGetAsync(redisDataKey);
                    if (cachedBytes.HasValue && TryDeserializar<T>(cachedBytes!, out var cachedVal))
                    {
                        Interlocked.Increment(ref _hits);
                        return cachedVal;
                    }

                    using var flight = AdquirirLock($"{ns}|r|{versao}|{cacheKey}");
                    await flight.WaitAsync(ct);

                    cachedBytes = await db.StringGetAsync(redisDataKey);
                    if (cachedBytes.HasValue && TryDeserializar<T>(cachedBytes!, out cachedVal))
                    {
                        Interlocked.Increment(ref _hits);
                        return cachedVal;
                    }

                    Interlocked.Increment(ref _misses);
                    var produzido = await factory(ct);

                    if (DeveArmazenar(produzido, shouldCache))
                    {
                        var bytes = JsonSerializer.SerializeToUtf8Bytes(produzido, JsonOpts);
                        await db.StringSetAsync(redisDataKey, bytes, ttlEfetivo);
                    }

                    return produzido;
                }
                catch (Exception ex) when (EhErroTransienteRedis(ex))
                {
                    RegistrarFalhaRedis(ex.Message);
                }
            }

            if (!_settings.FallbackToMemoryOnFailure)
            {
                return await factory(ct);
            }

            return await ObterOuCriarMemoriaAsync(ns, cacheKey, factory, ttlEfetivo, shouldCache, ct);
        }

        public T GetOrCreate<T>(
            string ns,
            string cacheKey,
            Func<T> factory,
            TimeSpan? ttl = null,
            Func<T, bool>? shouldCache = null)
        {
            if (!_settings.Enabled)
            {
                return factory();
            }

            var ttlEfetivo = ResolverTtl(ns, ttl);

            if (DeveUsarRedis())
            {
                try
                {
                    var db = _mux!.GetDatabase();
                    var versao = ObterVersaoRedis(db, ns);
                    var redisDataKey = MontarChaveDadosRedis(ns, versao, cacheKey);

                    var cachedBytes = db.StringGet(redisDataKey);
                    if (cachedBytes.HasValue && TryDeserializar<T>(cachedBytes!, out var cachedVal))
                    {
                        Interlocked.Increment(ref _hits);
                        return cachedVal;
                    }

                    using var flight = AdquirirLock($"{ns}|r|{versao}|{cacheKey}");
                    flight.Wait();

                    cachedBytes = db.StringGet(redisDataKey);
                    if (cachedBytes.HasValue && TryDeserializar<T>(cachedBytes!, out cachedVal))
                    {
                        Interlocked.Increment(ref _hits);
                        return cachedVal;
                    }

                    Interlocked.Increment(ref _misses);
                    var produzido = factory();

                    if (DeveArmazenar(produzido, shouldCache))
                    {
                        var bytes = JsonSerializer.SerializeToUtf8Bytes(produzido, JsonOpts);
                        db.StringSet(redisDataKey, bytes, ttlEfetivo);
                    }

                    return produzido;
                }
                catch (Exception ex) when (EhErroTransienteRedis(ex))
                {
                    RegistrarFalhaRedis(ex.Message);
                }
            }

            if (!_settings.FallbackToMemoryOnFailure)
            {
                return factory();
            }

            return ObterOuCriarMemoria(ns, cacheKey, factory, ttlEfetivo, shouldCache);
        }

        public async Task InvalidateNamespaceAsync(params string[] namespaces)
        {
            var targets = NormalizarNamespaces(namespaces);
            if (targets.Length == 0)
            {
                return;
            }

            foreach (var ns in targets)
            {
                _localVersions.AddOrUpdate(ns, 1, static (_, prev) => prev + 1);
            }

            Interlocked.Add(ref _invalidations, targets.Length);

            if (!DeveUsarRedis())
            {
                return;
            }

            try
            {
                var db = _mux!.GetDatabase();
                if (targets.Length == 1)
                {
                    await db.StringIncrementAsync(MontarChaveVersaoRedis(targets[0]));
                    return;
                }

                var batch = db.CreateBatch();
                var tasks = targets.Select(ns => batch.StringIncrementAsync(MontarChaveVersaoRedis(ns))).ToArray();
                batch.Execute();
                await Task.WhenAll(tasks);
            }
            catch (Exception ex) when (EhErroTransienteRedis(ex))
            {
                RegistrarFalhaRedis(ex.Message);
            }
        }

        public void InvalidateNamespace(params string[] namespaces)
        {
            var targets = NormalizarNamespaces(namespaces);
            if (targets.Length == 0)
            {
                return;
            }

            foreach (var ns in targets)
            {
                _localVersions.AddOrUpdate(ns, 1, static (_, prev) => prev + 1);
            }

            Interlocked.Add(ref _invalidations, targets.Length);

            if (!DeveUsarRedis())
            {
                return;
            }

            try
            {
                var db = _mux!.GetDatabase();
                foreach (var ns in targets)
                {
                    db.StringIncrement(MontarChaveVersaoRedis(ns));
                }
            }
            catch (Exception ex) when (EhErroTransienteRedis(ex))
            {
                RegistrarFalhaRedis(ex.Message);
            }
        }

        public async Task<CacheStatusDto> GetStatusAsync(CancellationToken ct = default)
        {
            var agoraTicks = DateTime.UtcNow.Ticks;
            var circuitUntil = Interlocked.Read(ref _circuitOpenUntilTicks);
            var circuitOpen = circuitUntil > agoraTicks;

            var hits = Interlocked.Read(ref _hits);
            var misses = Interlocked.Read(ref _misses);
            var fallbackHits = Interlocked.Read(ref _memoryFallbackHits);
            var total = hits + misses + fallbackHits;
            var hitRate = total > 0 ? Math.Round(((hits + fallbackHits) * 100.0) / total, 2) : 0;

            var redisConfigured = _mux != null;
            var redisConnected = _mux is { IsConnected: true };
            var activeBackend = !_settings.Enabled
                ? "disabled"
                : (redisConnected && !circuitOpen ? "redis" : (_settings.FallbackToMemoryOnFailure ? "memory-fallback" : "bypass"));

            double? pingMs = null;
            var versoes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

            if (DeveUsarRedis())
            {
                try
                {
                    var db = _mux!.GetDatabase();
                    var pong = await db.PingAsync();
                    pingMs = Math.Round(pong.TotalMilliseconds, 2);

                    var keys = CacheNamespaces.Todos.Select(ns => (RedisKey)MontarChaveVersaoRedis(ns)).ToArray();
                    var vals = await db.StringGetAsync(keys);
                    for (var i = 0; i < CacheNamespaces.Todos.Count; i++)
                    {
                        versoes[CacheNamespaces.Todos[i]] = vals[i].HasValue && long.TryParse((string?)vals[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;
                    }
                }
                catch (Exception ex) when (EhErroTransienteRedis(ex))
                {
                    RegistrarFalhaRedis(ex.Message);
                    activeBackend = _settings.FallbackToMemoryOnFailure ? "memory-fallback" : "bypass";
                    circuitUntil = Interlocked.Read(ref _circuitOpenUntilTicks);
                    circuitOpen = circuitUntil > DateTime.UtcNow.Ticks;
                }
            }

            if (versoes.Count == 0)
            {
                foreach (var ns in CacheNamespaces.Todos)
                {
                    versoes[ns] = _localVersions.GetValueOrDefault(ns, 0);
                }
            }

            return new CacheStatusDto
            {
                Enabled = _settings.Enabled,
                RedisConfigured = redisConfigured,
                RedisConnected = redisConnected,
                ActiveBackend = activeBackend,
                CircuitOpen = circuitOpen,
                CircuitRetryAtUtc = circuitOpen ? new DateTime(circuitUntil, DateTimeKind.Utc) : null,
                RedisPingMs = pingMs,
                InstanceName = ObterPrefixo(),
                Endpoint = ObterEndpointsSanitizados(),
                Hits = hits,
                Misses = misses,
                HitRatePercent = hitRate,
                MemoryFallbackHits = fallbackHits,
                RedisErrors = Interlocked.Read(ref _redisErrors),
                Invalidations = Interlocked.Read(ref _invalidations),
                NamespaceVersions = versoes
            };
        }

        private async Task<T> ObterOuCriarMemoriaAsync<T>(
            string ns,
            string cacheKey,
            Func<CancellationToken, Task<T>> factory,
            TimeSpan ttlEfetivo,
            Func<T, bool>? shouldCache,
            CancellationToken ct)
        {
            var versaoMem = _localVersions.GetValueOrDefault(ns, 0);
            var memKey = MontarChaveMemoria(ns, versaoMem, cacheKey);
            if (_memoryCache.TryGetValue(memKey, out T? cached) && cached is not null)
            {
                Interlocked.Increment(ref _memoryFallbackHits);
                return cached;
            }

            using var flight = AdquirirLock($"{ns}|m|{versaoMem}|{cacheKey}");
            await flight.WaitAsync(ct);

            if (_memoryCache.TryGetValue(memKey, out cached) && cached is not null)
            {
                Interlocked.Increment(ref _memoryFallbackHits);
                return cached;
            }

            Interlocked.Increment(ref _misses);
            var produzido = await factory(ct);
            if (DeveArmazenar(produzido, shouldCache))
            {
                _memoryCache.Set(memKey, produzido, LimitarTtlMemoria(ttlEfetivo));
            }

            return produzido;
        }

        private T ObterOuCriarMemoria<T>(
            string ns,
            string cacheKey,
            Func<T> factory,
            TimeSpan ttlEfetivo,
            Func<T, bool>? shouldCache)
        {
            var versaoMem = _localVersions.GetValueOrDefault(ns, 0);
            var memKey = MontarChaveMemoria(ns, versaoMem, cacheKey);
            if (_memoryCache.TryGetValue(memKey, out T? cached) && cached is not null)
            {
                Interlocked.Increment(ref _memoryFallbackHits);
                return cached;
            }

            using var flight = AdquirirLock($"{ns}|m|{versaoMem}|{cacheKey}");
            flight.Wait();

            if (_memoryCache.TryGetValue(memKey, out cached) && cached is not null)
            {
                Interlocked.Increment(ref _memoryFallbackHits);
                return cached;
            }

            Interlocked.Increment(ref _misses);
            var produzido = factory();
            if (DeveArmazenar(produzido, shouldCache))
            {
                _memoryCache.Set(memKey, produzido, LimitarTtlMemoria(ttlEfetivo));
            }

            return produzido;
        }

        private bool DeveUsarRedis()
        {
            if (!_settings.Enabled || _mux == null || !_mux.IsConnected)
            {
                return false;
            }

            return DateTime.UtcNow.Ticks >= Interlocked.Read(ref _circuitOpenUntilTicks);
        }

        private void RegistrarFalhaRedis(string mensagem)
        {
            Interlocked.Increment(ref _redisErrors);
            var cooldownSeg = Math.Clamp(_settings.CircuitBreakSeconds, 3, 300);
            var agora = DateTime.UtcNow;
            var retryUntil = agora.AddSeconds(cooldownSeg).Ticks;
            Interlocked.Exchange(ref _circuitOpenUntilTicks, retryUntil);

            var ultimoLog = Interlocked.Read(ref _lastCircuitLogTicks);
            if (agora.Ticks - ultimoLog > TimeSpan.FromSeconds(10).Ticks &&
                Interlocked.CompareExchange(ref _lastCircuitLogTicks, agora.Ticks, ultimoLog) == ultimoLog)
            {
                _logger.LogWarning(
                    "Redis indisponível; circuit breaker aberto por {Cooldown}s (fallback memória={Fallback}). Detalhe: {Detalhe}",
                    cooldownSeg,
                    _settings.FallbackToMemoryOnFailure,
                    mensagem);
            }
        }

        private static bool EhErroTransienteRedis(Exception ex) =>
            ex is RedisException ||
            ex is TimeoutException ||
            ex is SocketException ||
            ex.InnerException is RedisException ||
            ex.InnerException is SocketException;

        private async Task<long> ObterVersaoRedisAsync(IDatabase db, string ns)
        {
            var val = await db.StringGetAsync(MontarChaveVersaoRedis(ns));
            return val.HasValue && long.TryParse((string?)val, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;
        }

        private long ObterVersaoRedis(IDatabase db, string ns)
        {
            var val = db.StringGet(MontarChaveVersaoRedis(ns));
            return val.HasValue && long.TryParse((string?)val, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;
        }

        private void IncrementarTodasVersoesLocais()
        {
            foreach (var ns in CacheNamespaces.Todos)
            {
                _localVersions.AddOrUpdate(ns, 1, static (_, prev) => prev + 1);
            }
        }

        private string ObterPrefixo() =>
            string.IsNullOrWhiteSpace(_settings.InstanceName) ? "qore:" : _settings.InstanceName.Trim();

        private string MontarChaveVersaoRedis(string ns) => $"{ObterPrefixo()}v:{ns}";

        private string MontarChaveDadosRedis(string ns, long versao, string cacheKey) =>
            $"{ObterPrefixo()}data:{ns}:v{versao}:{cacheKey}";

        private static string MontarChaveMemoria(string ns, long versao, string cacheKey) =>
            $"mem:{ns}:v{versao}:{cacheKey}";

        private TimeSpan ResolverTtl(string ns, TimeSpan? explicitTtl)
        {
            if (explicitTtl.HasValue && explicitTtl.Value > TimeSpan.Zero)
            {
                return explicitTtl.Value;
            }

            var seconds = ns switch
            {
                CacheNamespaces.Dashboard => _settings.DashboardTtlSeconds,
                CacheNamespaces.Planos or CacheNamespaces.Projetos or CacheNamespaces.Empresas
                    or CacheNamespaces.Enums or CacheNamespaces.Assinaturas => _settings.CatalogTtlSeconds,
                _ => _settings.DefaultTtlSeconds
            };

            return TimeSpan.FromSeconds(Math.Clamp(seconds, 5, 86400));
        }

        private TimeSpan LimitarTtlMemoria(TimeSpan ttl)
        {
            var maxMem = TimeSpan.FromSeconds(Math.Clamp(_settings.MemoryFallbackMaxTtlSeconds, 5, 300));
            return ttl < maxMem ? ttl : maxMem;
        }

        private static bool DeveArmazenar<T>(T valor, Func<T, bool>? shouldCache)
        {
            if (valor is null)
            {
                return false;
            }

            return shouldCache == null || shouldCache(valor);
        }

        private static bool TryDeserializar<T>(RedisValue raw, out T value)
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<T>((byte[])raw!, JsonOpts);
                if (parsed is not null)
                {
                    value = parsed;
                    return true;
                }
            }
            catch
            {
                // Ignora payload incompatível após evolução de DTO e refaz o cache
            }

            value = default!;
            return false;
        }

        private static string[] NormalizarNamespaces(string[] namespaces) =>
            namespaces == null || namespaces.Length == 0
                ? Array.Empty<string>()
                : namespaces
                    .Where(ns => !string.IsNullOrWhiteSpace(ns))
                    .Select(ns => ns.Trim().ToLowerInvariant())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();

        private string? ObterEndpointsSanitizados()
        {
            if (_mux == null) return null;
            var eps = _mux.GetEndPoints();
            if (eps.Length == 0) return null;

            return string.Join(", ", eps.Select(ep => ep switch
            {
                DnsEndPoint dns => $"{dns.Host}:{dns.Port}",
                IPEndPoint ip => $"{ip.Address}:{ip.Port}",
                _ => ep.ToString() ?? "redis"
            }));
        }

        private LockLease AdquirirLock(string lockKey)
        {
            while (true)
            {
                var entry = _inFlightLocks.GetOrAdd(lockKey, static _ => new SemaphoreEntry());
                lock (entry)
                {
                    if (!entry.Removed)
                    {
                        entry.RefCount++;
                        return new LockLease(_inFlightLocks, lockKey, entry);
                    }
                }
            }
        }

        private sealed class SemaphoreEntry
        {
            public SemaphoreSlim Semaphore { get; } = new(1, 1);
            public int RefCount;
            public bool Removed;
        }

        private sealed class LockLease : IDisposable
        {
            private readonly ConcurrentDictionary<string, SemaphoreEntry> _map;
            private readonly string _key;
            private readonly SemaphoreEntry _entry;
            private bool _acquired;

            public LockLease(ConcurrentDictionary<string, SemaphoreEntry> map, string key, SemaphoreEntry entry)
            {
                _map = map;
                _key = key;
                _entry = entry;
            }

            public async Task WaitAsync(CancellationToken ct)
            {
                await _entry.Semaphore.WaitAsync(ct);
                _acquired = true;
            }

            public void Wait()
            {
                _entry.Semaphore.Wait();
                _acquired = true;
            }

            public void Dispose()
            {
                if (_acquired)
                {
                    _acquired = false;
                    _entry.Semaphore.Release();
                }

                lock (_entry)
                {
                    _entry.RefCount--;
                    if (_entry.RefCount <= 0)
                    {
                        _entry.Removed = true;
                        _map.TryRemove(new KeyValuePair<string, SemaphoreEntry>(_key, _entry));
                    }
                }
            }
        }
    }
}
