using Microsoft.EntityFrameworkCore;
using QoreAnalytics.Context;
using QoreAnalytics.DTOs.PaginadoDto;
using QoreAnalytics.DTOs.ProjetoDTO;
using QoreAnalytics.Enums;
using QoreAnalytics.Interfaces;
using QoreAnalytics.Models;

namespace QoreAnalytics.Repositories
{
    public class ProjetoRepository : IProjetoRepository
    {
        private readonly QaAnalitycsContext _context;

        public ProjetoRepository(QaAnalitycsContext context)
        {
            _context = context;
        }

        public (List<TbProjeto> Itens, int Total) Listar(
            string? nome,
            int? empresaId,
            bool? status,
            int pagina,
            int tamanhoPagina,
            IReadOnlyList<int>? projetosPermitidos = null)
        {
            if (projetosPermitidos is { Count: 0 })
            {
                return (new List<TbProjeto>(), 0);
            }

            ExecucaoRepositorio.GarantirSchemaAtualizado(_context);

            var query = _context.TbProjetos.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(nome))
                query = query.Where(p => EF.Functions.ILike(p.Nome, $"%{nome.Trim()}%"));

            if (empresaId.HasValue)
                query = query.Where(p => p.EmpresaId == empresaId.Value);

            if (status.HasValue)
                query = query.Where(p => p.Ativo == status.Value);

            if (projetosPermitidos != null)
                query = query.Where(p => projetosPermitidos.Contains(p.Id));

            var total = query.Count(); // com filtros, antes do Skip/Take

            var itens = query
                .Include(p => p.EmpresaNavigation)
                .Include(p => p.Usuarios)
                    .ThenInclude(u => u.Perfil)
                .AsSplitQuery()
                .OrderByDescending(p => p.CriadoEm)
                .ThenBy(p => p.Id)
                .Skip((pagina - 1) * tamanhoPagina)
                .Take(tamanhoPagina)
                .ToList();

            return (itens, total);
        }

        public TbProjeto? ObterPorId(int id)
        {
            ExecucaoRepositorio.GarantirSchemaAtualizado(_context);

            return _context.TbProjetos
                .Include(p => p.EmpresaNavigation)
                .Include(p => p.Usuarios)
                    .ThenInclude(u => u.Perfil)
                .FirstOrDefault(p => p.Id == id);
        }

        public bool NomeExiste(string nome, int? idIgnorar = null)
        {
            ExecucaoRepositorio.GarantirSchemaAtualizado(_context);

            string nomeLimpo = nome.Trim().ToLower();
            return _context.TbProjetos
                .Any(p => p.Nome.ToLower() == nomeLimpo && (!idIgnorar.HasValue || p.Id != idIgnorar.Value));
        }

        public void Adicionar(TbProjeto projeto)
        {
            ExecucaoRepositorio.GarantirSchemaAtualizado(_context);

            _context.TbProjetos.Add(projeto);
            _context.SaveChanges();
        }

        public void Atualizar(TbProjeto projeto)
        {
            ExecucaoRepositorio.GarantirSchemaAtualizado(_context);

            _context.SaveChanges();
        }

        public void Remover(TbProjeto projeto)
        {
            ExecucaoRepositorio.GarantirSchemaAtualizado(_context);

            _context.TbProjetos.Remove(projeto);
            _context.SaveChanges();
        }

        public List<TbUsuario> ObterUsuariosPorIds(List<Guid> ids)
        {
            return _context.TbUsuarios
                .Include(u => u.Perfil)
                .Where(u => ids.Contains(u.Id) && u.EstaAtivo)
                .ToList();
        }

        public List<TbProjetosUsuario> ObterVinculosDeUsuarios(List<Guid> usuariosIds)
        {
            ExecucaoRepositorio.GarantirSchemaAtualizado(_context);

            return _context.TbProjetosUsuarios
                .AsNoTracking()
                .Include(pu => pu.Projeto)
                .Include(pu => pu.Usuario)
                    .ThenInclude(u => u.Perfil)
                .Where(pu => usuariosIds.Contains(pu.UsuarioId))
                .ToList();
        }

        public Dictionary<int, (int EmpresaId, string? EmpresaNome, bool Ativo)> ObterMetadadosProjetos(IEnumerable<TbProjeto> projetos)
        {
            var resultado = new Dictionary<int, (int, string?, bool)>();
            foreach (var p in projetos)
            {
                resultado[p.Id] = ObterMetadadosProjeto(p);
            }
            return resultado;
        }

        public (int EmpresaId, string? EmpresaNome, bool Ativo) ObterMetadadosProjeto(TbProjeto projeto)
        {
            var empId = projeto.EmpresaId > 0
                ? projeto.EmpresaId
                : (int)TpEmpresa.ALFA_SOLUCOES;

            var empNome = projeto.EmpresaNavigation?.Nome
                ?? (Enum.IsDefined(typeof(TpEmpresa), empId) ? ((TpEmpresa)empId).NomeExibicao() : null);

            return (empId, empNome, projeto.Ativo);
        }

        public void SalvarMetadadosProjeto(int projetoId, int empresaId, string empresaNome, bool ativo)
        {
            _context.TbProjetos
                .Where(p => p.Id == projetoId)
                .ExecuteUpdate(s => s
                    .SetProperty(p => p.EmpresaId, empresaId)
                    .SetProperty(p => p.Ativo, ativo));
        }

        public Dictionary<int, ProjetoTelemetriaRegistro> ObterTelemetriaProjetos(IEnumerable<TbProjeto> projetos)
        {
            var lista = projetos.ToList();
            if (lista.Count == 0)
            {
                return new Dictionary<int, ProjetoTelemetriaRegistro>();
            }

            ExecucaoRepositorio.GarantirSchemaAtualizado(_context);
            var projetoIds = lista.Select(p => p.Id).Distinct().ToList();

            var planos = _context.TbPlanosTestes
                .AsNoTracking()
                .Where(pl => projetoIds.Contains(pl.ProjetoId))
                .OrderByDescending(pl => pl.CriadoEm)
                .Select(pl => new { pl.ProjetoId, pl.UrlAlvo })
                .ToList();

            var reposPorProjeto = _context.TbRepositoriosGits
                .AsNoTracking()
                .Where(r => r.EstaAtivo && projetoIds.Contains(r.ProjetoId))
                .GroupBy(r => r.ProjetoId)
                .Select(g => new { ProjetoId = g.Key, Total = g.Count() })
                .ToDictionary(x => x.ProjetoId, x => x.Total);

            var execucoes = _context.TbExecucoesTestes
                .AsNoTracking()
                .Where(e => e.PlanoTeste != null && projetoIds.Contains(e.PlanoTeste.ProjetoId))
                .OrderByDescending(e => e.IniciadoEm)
                .Select(e => new
                {
                    e.Id,
                    ProjetoId = e.PlanoTeste!.ProjetoId,
                    e.StatusExecucao,
                    e.StatusDod,
                    e.PassosAprovados,
                    e.PassosFalhos,
                    e.PassosAutoCurados,
                    e.PassosIgnorados,
                    e.TotalPassos,
                    e.IniciadoEm,
                    e.FinalizadoEm,
                    UrlAlvo = e.PlanoTeste.UrlAlvo
                })
                .ToList();

            var execucaoIds = execucoes.Select(e => e.Id).ToList();
            var latenciaMediaPorExecucao = execucaoIds.Count == 0
                ? new Dictionary<int, double>()
                : _context.TbPassosExecucaos
                    .AsNoTracking()
                    .Where(pe => execucaoIds.Contains(pe.ExecucaoTesteId) && pe.DuracaoMs > 0)
                    .GroupBy(pe => pe.ExecucaoTesteId)
                    .Select(g => new { ExecucaoId = g.Key, MediaMs = g.Average(x => (double)x.DuracaoMs) })
                    .ToDictionary(x => x.ExecucaoId, x => x.MediaMs);

            var resultado = new Dictionary<int, ProjetoTelemetriaRegistro>(lista.Count);

            foreach (var proj in lista)
            {
                var planosProjeto = planos.Where(p => p.ProjetoId == proj.Id).ToList();
                var execsProjeto = execucoes.Where(e => e.ProjetoId == proj.Id).ToList();
                var reposAtivos = reposPorProjeto.GetValueOrDefault(proj.Id);

                var urlMaisRecente = execsProjeto
                    .Select(e => e.UrlAlvo)
                    .FirstOrDefault(u => !string.IsNullOrWhiteSpace(u))
                    ?? planosProjeto.Select(p => p.UrlAlvo).FirstOrDefault(u => !string.IsNullOrWhiteSpace(u))
                    ?? proj.UrlAlvo
                    ?? string.Empty;

                var totalTestes = execsProjeto.Sum(e =>
                    e.TotalPassos ?? (e.PassosAprovados + e.PassosFalhos + e.PassosAutoCurados + e.PassosIgnorados));
                var totalAprovados = execsProjeto.Sum(e => (int)e.PassosAprovados);
                var alertas = execsProjeto.Count(e =>
                    e.StatusExecucao is TpStatusExecucao.FALHO or TpStatusExecucao.ABORTADO_TIMEOUT ||
                    e.StatusDod is TpStatusDod.IMPEDITIVO_BLOCKER or TpStatusDod.REPROVADO_POR_QA);

                var latenciasProjeto = execsProjeto
                    .Select(e =>
                    {
                        if (latenciaMediaPorExecucao.TryGetValue(e.Id, out var med) && med > 0)
                            return med;
                        return e.FinalizadoEm.HasValue
                            ? Math.Max(0.0, (e.FinalizadoEm.Value - e.IniciadoEm).TotalMilliseconds)
                            : 0.0;
                    })
                    .Where(ms => ms > 0)
                    .ToList();

                var latenciaMedia = latenciasProjeto.Count > 0
                    ? (long)Math.Round(latenciasProjeto.Average())
                    : 0L;

                var emExecucao = execsProjeto.Any(e => e.StatusExecucao is TpStatusExecucao.EXECUTANDO or TpStatusExecucao.PENDENTE);

                double saude;
                string badgeStatus;
                string nivelSaude;

                if (execsProjeto.Count == 0)
                {
                    saude = 100.0;
                    badgeStatus = "Operacional";
                    nivelSaude = "azul";
                }
                else
                {
                    saude = totalTestes > 0
                        ? Math.Round(totalAprovados * 100.0 / totalTestes, 1)
                        : (alertas == 0 ? 100.0 : Math.Round((execsProjeto.Count - alertas) * 100.0 / execsProjeto.Count, 1));

                    if (emExecucao)
                    {
                        badgeStatus = "Operacional";
                        nivelSaude = "azul";
                    }
                    else if (saude >= 99.9 && alertas == 0)
                    {
                        badgeStatus = "100% Saudável";
                        nivelSaude = "verde";
                    }
                    else if (saude >= 80.0)
                    {
                        badgeStatus = $"{saude.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)}% Saudável";
                        nivelSaude = "laranja";
                    }
                    else
                    {
                        badgeStatus = $"{saude.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)}% Crítico";
                        nivelSaude = "vermelho";
                    }
                }

                var detalhe = execsProjeto.Count > 0
                    ? $"{totalTestes} validações • {execsProjeto.Count} execuções"
                    : $"{planosProjeto.Count} planos • {reposAtivos} repositório(s)";

                var metricaSecundaria = alertas > 0
                    ? $"{alertas} alerta(s) • latência: {latenciaMedia}ms"
                    : $"latência: {latenciaMedia}ms";

                resultado[proj.Id] = new ProjetoTelemetriaRegistro
                {
                    ProjetoId = proj.Id,
                    UrlAlvo = urlMaisRecente,
                    TotalPlanos = planosProjeto.Count,
                    TotalExecucoes = execsProjeto.Count,
                    TotalTestesExecutados = totalTestes,
                    DetalheMonitoramento = detalhe,
                    SaudePercentual = saude,
                    BadgeStatus = badgeStatus,
                    NivelSaude = nivelSaude,
                    LatenciaMediaMs = latenciaMedia,
                    LatenciaTexto = $"{latenciaMedia}ms",
                    AlertasAbertos = alertas,
                    MetricaSecundaria = metricaSecundaria,
                    UltimaExecucaoEm = execsProjeto.FirstOrDefault()?.IniciadoEm,
                    EmExecucao = emExecucao
                };
            }

            return resultado;
        }
    }
}
