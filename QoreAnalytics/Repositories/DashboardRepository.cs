using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using QoreAnalytics.Context;
using QoreAnalytics.Interfaces;
using QoreAnalytics.Models;

namespace QoreAnalytics.Repositories
{
    public class DashboardRepository : IDashboardRepository
    {
        private readonly QaAnalitycsContext _context;

        public DashboardRepository(QaAnalitycsContext context)
        {
            _context = context;
        }

        public async Task<DadosHistoricoLatenciaSnapshot> ObterDadosHistoricoLatenciaAsync(
            int? projetoId,
            int? empresaId,
            IReadOnlyList<int>? projetosPermitidos,
            DateTime inicioJanelaUtc,
            CancellationToken ct = default)
        {
            if (projetosPermitidos is { Count: 0 })
            {
                return new DadosHistoricoLatenciaSnapshot();
            }

            await ExecucaoRepositorio.GarantirSchemaAtualizadoAsync(_context, ct);

            var execucoes = await ProjetarExecucoesAsync(
                ConstruirQueryExecucoes(projetoId, empresaId, projetosPermitidos, inicioJanelaUtc),
                ct);

            var execucaoIds = execucoes.Select(e => e.Id).ToList();
            var passos = execucaoIds.Count == 0
                ? new List<PassoLatenciaDashboardRegistro>()
                : await _context.TbPassosExecucaos
                    .AsNoTracking()
                    .Where(pe => execucaoIds.Contains(pe.ExecucaoTesteId))
                    .Select(pe => new PassoLatenciaDashboardRegistro
                    {
                        ExecucaoTesteId = pe.ExecucaoTesteId,
                        DuracaoMs = pe.DuracaoMs,
                        StatusPasso = pe.StatusPasso
                    })
                    .ToListAsync(ct);

            return new DadosHistoricoLatenciaSnapshot
            {
                Execucoes = execucoes,
                PassosExecutados = passos
            };
        }

        public async Task<DadosExecucoesRecentesSnapshot> ObterDadosExecucoesRecentesAsync(
            int? projetoId,
            int? empresaId,
            IReadOnlyList<int>? projetosPermitidos,
            DateTime? inicioJanelaUtc,
            CancellationToken ct = default)
        {
            if (projetosPermitidos is { Count: 0 })
            {
                return new DadosExecucoesRecentesSnapshot();
            }

            await ExecucaoRepositorio.GarantirSchemaAtualizadoAsync(_context, ct);

            var execucoes = await ProjetarExecucoesAsync(
                ConstruirQueryExecucoes(projetoId, empresaId, projetosPermitidos, inicioJanelaUtc),
                ct);

            var execucaoIds = execucoes.Select(e => e.Id).ToList();
            var logsModo = new List<LogModoDashboardRegistro>();

            if (execucaoIds.Count > 0)
            {
                var recursos = execucaoIds.Select(id => $"execucoes/{id}").ToList();
                logsModo = await _context.TbLogsAuditoria
                    .AsNoTracking()
                    .Where(l => l.NomeAcao == "EXECUTAR_TESTE" && recursos.Contains(l.RecursoAfetado))
                    .Select(l => new LogModoDashboardRegistro
                    {
                        NomeAcao = l.NomeAcao,
                        DadosDetalhesJson = l.DadosDetalhesJson
                    })
                    .ToListAsync(ct);
            }

            return new DadosExecucoesRecentesSnapshot
            {
                Execucoes = execucoes,
                LogsModo = logsModo
            };
        }

        private IQueryable<TbExecucoesTeste> ConstruirQueryExecucoes(
            int? projetoId,
            int? empresaId,
            IReadOnlyList<int>? projetosPermitidos,
            DateTime? inicioJanelaUtc)
        {
            var query = _context.TbExecucoesTestes
                .AsNoTracking()
                .AsQueryable();

            if (inicioJanelaUtc.HasValue)
            {
                query = query.Where(e => e.IniciadoEm >= inicioJanelaUtc.Value);
            }

            if (projetoId is > 0)
            {
                query = query.Where(e => e.PlanoTeste != null && e.PlanoTeste.ProjetoId == projetoId.Value);
            }

            if (projetosPermitidos != null)
            {
                query = query.Where(e => e.PlanoTeste != null && projetosPermitidos.Contains(e.PlanoTeste.ProjetoId));
            }

            if (empresaId is > 0)
            {
                query = query.Where(e => e.PlanoTeste != null && e.PlanoTeste.Projeto.EmpresaId == empresaId.Value);
            }

            return query;
        }

        private static Task<List<ExecucaoDashboardRegistro>> ProjetarExecucoesAsync(
            IQueryable<TbExecucoesTeste> query,
            CancellationToken ct)
        {
            return query
                .OrderByDescending(e => e.IniciadoEm)
                .Select(e => new ExecucaoDashboardRegistro
                {
                    Id = e.Id,
                    PlanoTesteId = e.PlanoTesteId,
                    ProjetoId = e.PlanoTeste != null ? e.PlanoTeste.ProjetoId : null,
                    EmpresaId = e.PlanoTeste != null ? e.PlanoTeste.Projeto.EmpresaId : null,
                    ProjetoNome = e.PlanoTeste != null ? e.PlanoTeste.Projeto.Nome : null,
                    Titulo = e.PlanoTeste != null ? e.PlanoTeste.Titulo : null,
                    UrlAlvo = e.PlanoTeste != null ? e.PlanoTeste.UrlAlvo : null,
                    CommitGitId = e.CommitGitId,
                    HashCommit = e.CommitGit != null ? e.CommitGit.HashCommit : null,
                    StatusExecucao = e.StatusExecucao,
                    StatusDod = e.StatusDod,
                    PassosAprovados = e.PassosAprovados,
                    PassosFalhos = e.PassosFalhos,
                    PassosAutoCurados = e.PassosAutoCurados,
                    PassosIgnorados = e.PassosIgnorados,
                    TotalPassos = e.TotalPassos,
                    IniciadoEm = e.IniciadoEm,
                    FinalizadoEm = e.FinalizadoEm,
                    LogsBrutos = e.LogsBrutos
                })
                .ToListAsync(ct);
        }
    }
}
