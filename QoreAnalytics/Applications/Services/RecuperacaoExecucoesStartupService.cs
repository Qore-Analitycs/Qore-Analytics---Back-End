using QoreAnalytics.Interfaces;

namespace QoreAnalytics.Applications.Services
{
    /// <summary>
    /// Recupera execuções órfãs presas em PENDENTE/EXECUTANDO caso a aplicação tenha sido reiniciada durante um teste.
    /// </summary>
    public class RecuperacaoExecucoesStartupService : IHostedService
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

        public async Task StartAsync(CancellationToken cancellationToken)
        {
            try
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                var repositorio = scope.ServiceProvider.GetRequiredService<IExecucaoRepositorio>();
                var recuperadas = await repositorio.RecuperarExecucoesOrfasStartupAsync(cancellationToken);
                if (recuperadas > 0)
                {
                    _logger.LogInformation("Recuperadas {Quantidade} execuções órfãs interrompidas antes do startup.", recuperadas);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Não foi possível verificar execuções órfãs no startup.");
            }
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
