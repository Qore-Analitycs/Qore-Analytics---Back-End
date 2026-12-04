using QoreAnalytics.Interfaces;

namespace QoreAnalytics.Applications.Services
{
    /// <summary>
    /// Recupera execuções órfãs presas em PENDENTE/EXECUTANDO caso a aplicação tenha sido reiniciada durante um teste.
    /// </summary>
    public class RecuperacaoExecucoesStartupService : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<RecuperacaoExecucoesStartupService> _logger;

        public RecuperacaoExecucoesStartupService(
            IServiceScopeFactory scopeFactory,
            ILogger<RecuperacaoExecucoesStartupService> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await Task.Yield();
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                cts.CancelAfter(TimeSpan.FromSeconds(30));

                await using var scope = _scopeFactory.CreateAsyncScope();
                var repositorio = scope.ServiceProvider.GetRequiredService<IExecucaoRepositorio>();
                await repositorio.GarantirSchemaAtualizadoAsync(cts.Token);
                var recuperadas = await repositorio.RecuperarExecucoesOrfasStartupAsync(cts.Token);
                if (recuperadas > 0)
                {
                    var cache = scope.ServiceProvider.GetService<IAppCacheService>();
                    if (cache != null)
                    {
                        await cache.InvalidateNamespaceAsync(
                            CacheNamespaces.Dashboard,
                            CacheNamespaces.Execucoes,
                            CacheNamespaces.Historico,
                            CacheNamespaces.Planos,
                            CacheNamespaces.Relatorios);
                    }

                    _logger.LogInformation("Recuperadas {Quantidade} execuções órfãs interrompidas antes do startup.", recuperadas);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Não foi possível verificar execuções órfãs no startup: {Mensagem}", ex.Message);
            }
        }
    }
}
