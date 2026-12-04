using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using QoreAnalytics.Applications.Autenticacao;
using QoreAnalytics.Applications.Configurations;
using QoreAnalytics.Context;
using QoreAnalytics.Enums;
using QoreAnalytics.Interfaces;
using QoreAnalytics.Models;
using QoreAnalytics.Repositories;

namespace QoreAnalytics.Applications.Services
{
    /// <summary>
    /// Garante no startup a existência do usuário administrador definido pelas variáveis de ambiente (ex.: Easypanel).
    /// Nunca armazena credenciais padrão em código-fonte.
    /// </summary>
    public class AdminSeedStartupService : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IOptions<AdminSeedSettings> _options;
        private readonly ILogger<AdminSeedStartupService> _logger;

        public AdminSeedStartupService(
            IServiceScopeFactory scopeFactory,
            IOptions<AdminSeedSettings> options,
            ILogger<AdminSeedStartupService> logger)
        {
            _scopeFactory = scopeFactory;
            _options = options;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await Task.Yield();

            var cfg = _options.Value;
            var emailNorm = (cfg.Email ?? string.Empty).Trim().ToLowerInvariant();
            var nomeLimpo = string.IsNullOrWhiteSpace(cfg.Nome) ? "Administrador" : cfg.Nome.Trim();
            var senha = cfg.Senha ?? string.Empty;

            if (string.IsNullOrWhiteSpace(emailNorm) || string.IsNullOrWhiteSpace(senha))
            {
                return;
            }

            if (emailNorm.Length < 5 || emailNorm.Length > 150 || nomeLimpo.Length < 2 || nomeLimpo.Length > 120)
            {
                _logger.LogWarning("AdminSeed ignorado: nome ou e-mail fora dos limites permitidos.");
                return;
            }

            const int maxTentativas = 8;
            for (var tentativa = 1; tentativa <= maxTentativas; tentativa++)
            {
                try
                {
                    await using var scope = _scopeFactory.CreateAsyncScope();
                    var context = scope.ServiceProvider.GetRequiredService<QaAnalitycsContext>();

                    await ExecucaoRepositorio.GarantirSchemaAtualizadoAsync(context, stoppingToken, _logger);

                    var perfilAdmin = await context.TbPerfis
                        .FirstOrDefaultAsync(p => p.Nome == TpPerfilUsuario.ADMIN, stoppingToken);

                    if (perfilAdmin == null)
                    {
                        var perfisExistentes = await context.TbPerfis.AsNoTracking().Select(p => p.Nome).ToListAsync(stoppingToken);
                        if (!perfisExistentes.Contains(TpPerfilUsuario.DEV))
                        {
                            context.TbPerfis.Add(new TbPerfi
                            {
                                Nome = TpPerfilUsuario.DEV,
                                Descricao = "Desenvolvedor: submissão de diffs, disparos manuais e visualização de RCA"
                            });
                        }
                        if (!perfisExistentes.Contains(TpPerfilUsuario.QA))
                        {
                            context.TbPerfis.Add(new TbPerfi
                            {
                                Nome = TpPerfilUsuario.QA,
                                Descricao = "Analista de Qualidade: governança de suítes, DoD e homologação de Self-Healing"
                            });
                        }
                        perfilAdmin = new TbPerfi
                        {
                            Nome = TpPerfilUsuario.ADMIN,
                            Descricao = "Administrador: controle de usuários, repositórios e infraestrutura"
                        };
                        context.TbPerfis.Add(perfilAdmin);
                        await context.SaveChangesAsync(stoppingToken);
                    }

                    var usuario = await context.TbUsuarios
                        .FirstOrDefaultAsync(u => u.Email.ToLower() == emailNorm, stoppingToken);

                    if (usuario == null)
                    {
                        var hashSenha = CriptografiaUsuario.CriptografarSenha(senha);
                        context.TbUsuarios.Add(new TbUsuario
                        {
                            Nome = nomeLimpo,
                            Email = emailNorm,
                            EstaAtivo = true,
                            PerfilId = perfilAdmin.Id,
                            HashSenha = hashSenha,
                            CriadoEm = DateTime.UtcNow
                        });
                        await context.SaveChangesAsync(stoppingToken);
                        InvalidarCacheUsuarios(scope.ServiceProvider);
                        _logger.LogInformation("Usuário ADMIN bootstrap criado via variáveis de ambiente ({Email}).", emailNorm);
                    }
                    else if (cfg.AtualizarSeExistir)
                    {
                        var alterado = false;
                        if (!string.Equals(usuario.Nome, nomeLimpo, StringComparison.Ordinal))
                        {
                            usuario.Nome = nomeLimpo;
                            alterado = true;
                        }
                        if (!string.Equals(usuario.Email, emailNorm, StringComparison.Ordinal))
                        {
                            usuario.Email = emailNorm;
                            alterado = true;
                        }
                        if (!usuario.EstaAtivo)
                        {
                            usuario.EstaAtivo = true;
                            alterado = true;
                        }
                        if (usuario.PerfilId != perfilAdmin.Id)
                        {
                            usuario.PerfilId = perfilAdmin.Id;
                            alterado = true;
                        }
                        if (usuario.HashSenha == null ||
                            !CriptografiaUsuario.VerificarSenha(senha, usuario.HashSenha) ||
                            !CriptografiaUsuario.EhHashBCrypt(usuario.HashSenha))
                        {
                            usuario.HashSenha = CriptografiaUsuario.CriptografarSenha(senha);
                            alterado = true;
                        }

                        if (alterado)
                        {
                            await context.SaveChangesAsync(stoppingToken);
                            InvalidarCacheUsuarios(scope.ServiceProvider);
                            _logger.LogInformation("Usuário ADMIN bootstrap sincronizado via variáveis de ambiente ({Email}).", emailNorm);
                        }
                    }

                    return;
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    if (tentativa >= maxTentativas)
                    {
                        _logger.LogWarning("Não foi possível garantir o usuário ADMIN bootstrap no startup: {Mensagem}", ex.Message);
                        return;
                    }

                    await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
                }
            }
        }

        private static void InvalidarCacheUsuarios(IServiceProvider provider)
        {
            var cache = provider.GetService<IAppCacheService>();
            cache?.InvalidateNamespace(CacheNamespaces.Usuarios);
        }
    }
}
