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
    string? nome, int? empresaId, bool? status, int pagina, int tamanhoPagina)
        {
            ExecucaoRepositorio.GarantirSchemaAtualizado(_context);

            var query = _context.TbProjetos.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(nome))
                query = query.Where(p => EF.Functions.ILike(p.Nome, $"%{nome.Trim()}%"));

            if (empresaId.HasValue)
                query = query.Where(p => p.EmpresaId == empresaId.Value);

            if (status.HasValue)
                query = query.Where(p => p.Ativo == status.Value);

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
    }
}
