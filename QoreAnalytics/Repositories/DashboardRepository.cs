using Microsoft.EntityFrameworkCore;
using QoreAnalytics.Context;
using QoreAnalytics.Interfaces;

namespace QoreAnalytics.Repositories
{
    public class DashboardRepository : IDashboardRepository
    {
        private readonly QaAnalitycsContext _context;

        public DashboardRepository(QaAnalitycsContext context)
        {
            _context = context;
        }

        public async Task<DadosDashboardSnapshot> ObterDadosAsync(
            int? projetoId,
            int? empresaId,
            DateTime inicioJanelaUtc,
            CancellationToken ct = default)
        {
            await ExecucaoRepositorio.GarantirSchemaAtualizadoAsync(_context, ct);

            var projetosQuery = _context.TbProjetos
                .AsNoTracking()
                .AsQueryable();

            if (projetoId is > 0)
            {
                projetosQuery = projetosQuery.Where(p => p.Id == projetoId.Value);
            }

            if (empresaId is > 0)
            {
                projetosQuery = projetosQuery.Where(p => p.EmpresaId == empresaId.Value);
            }

            var projetos = await projetosQuery
                .Select(p => new ProjetoDashboardRegistro
                {
                    Id = p.Id,
                    Nome = p.Nome,
                    UrlAlvo = p.UrlAlvo,
                    EmpresaId = p.EmpresaId,
                    EmpresaNome = p.EmpresaNavigation != null ? p.EmpresaNavigation.Nome : null,
                    Ativo = p.Ativo,
                    TotalRepositoriosAtivos = p.TbRepositoriosGits.Count(r => r.EstaAtivo)
                })
                .OrderBy(p => p.Id)
                .ToListAsync(ct);

            var planosQuery = _context.TbPlanosTestes
                .AsNoTracking()
                .AsQueryable();

            if (projetoId is > 0)
            {
                planosQuery = planosQuery.Where(p => p.ProjetoId == projetoId.Value);
            }

            if (empresaId is > 0)
            {
                planosQuery = planosQuery.Where(p => p.Projeto.EmpresaId == empresaId.Value);
            }

            var planos = await planosQuery
                .Select(p => new PlanoDashboardRegistro
                {
                    Id = p.Id,
                    ProjetoId = p.ProjetoId,
                    EmpresaId = p.Projeto.EmpresaId,
                    UrlAlvo = p.UrlAlvo,
                    ModeloIaUtilizado = p.ModeloIaUtilizado,
                    CriadoEm = p.CriadoEm,
                    PossuiExecucao = p.TbExecucoesTestes.Any(),
                    PossuiTipoRegressao = p.TbPassosTestes.Any(s => s.TipoTeste == Enums.TpTipoTeste.REGRESSAO)
                })
                .ToListAsync(ct);

            var execucoesQuery = _context.TbExecucoesTestes
                .AsNoTracking()
                .Where(e => e.IniciadoEm >= inicioJanelaUtc);

            if (projetoId is > 0)
            {
                execucoesQuery = execucoesQuery.Where(e => e.PlanoTeste != null && e.PlanoTeste.ProjetoId == projetoId.Value);
            }

            if (empresaId is > 0)
            {
                execucoesQuery = execucoesQuery.Where(e => e.PlanoTeste != null && e.PlanoTeste.Projeto.EmpresaId == empresaId.Value);
            }

            var execucoes = await execucoesQuery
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

            var execucaoIds = execucoes.Select(e => e.Id).ToList();
            var passosExecutados = new List<PassoLatenciaDashboardRegistro>();
            var logsModo = new List<LogModoDashboardRegistro>();

            if (execucaoIds.Count > 0)
            {
                passosExecutados = await _context.TbPassosExecucaos
                    .AsNoTracking()
                    .Where(pe => execucaoIds.Contains(pe.ExecucaoTesteId))
                    .Select(pe => new PassoLatenciaDashboardRegistro
                    {
                        ExecucaoTesteId = pe.ExecucaoTesteId,
                        DuracaoMs = pe.DuracaoMs,
                        StatusPasso = pe.StatusPasso,
                        TipoTeste = pe.PassoTeste != null ? pe.PassoTeste.TipoTeste : null
                    })
                    .ToListAsync(ct);

                var recursos = execucaoIds.Select(id => $"execucoes/{id}").ToList();
                logsModo = await _context.TbLogsAuditoria
                    .AsNoTracking()
                    .Where(l => (l.NomeAcao == "EXECUTAR_TESTE" && recursos.Contains(l.RecursoAfetado)) ||
                                l.NomeAcao == "SALVAR_ROTEIRO")
                    .Select(l => new LogModoDashboardRegistro
                    {
                        NomeAcao = l.NomeAcao,
                        DadosDetalhesJson = l.DadosDetalhesJson
                    })
                    .ToListAsync(ct);
            }
            else
            {
                logsModo = await _context.TbLogsAuditoria
                    .AsNoTracking()
                    .Where(l => l.NomeAcao == "SALVAR_ROTEIRO")
                    .Select(l => new LogModoDashboardRegistro
                    {
                        NomeAcao = l.NomeAcao,
                        DadosDetalhesJson = l.DadosDetalhesJson
                    })
                    .ToListAsync(ct);
            }

            return new DadosDashboardSnapshot
            {
                Execucoes = execucoes,
                PassosExecutados = passosExecutados,
                Planos = planos,
                LogsModo = logsModo,
                Projetos = projetos
            };
        }
    }
}
