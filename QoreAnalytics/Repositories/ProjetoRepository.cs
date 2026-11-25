using Microsoft.EntityFrameworkCore;
using QoreAnalytics.Context;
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

        public List<TbProjeto> Listar()
        {
            return _context.TbProjetos
                .Include(p => p.Usuarios)
                    .ThenInclude(u => u.Perfil)
                .AsNoTracking()
                .OrderByDescending(p => p.CriadoEm)
                .ToList();
        }

        public TbProjeto? ObterPorId(int id)
        {
            return _context.TbProjetos
                .Include(p => p.Usuarios)
                    .ThenInclude(u => u.Perfil)
                .FirstOrDefault(p => p.Id == id);
        }

        public bool NomeExiste(string nome, int? idIgnorar = null)
        {
            string nomeLimpo = nome.Trim().ToLower();
            return _context.TbProjetos
                .Any(p => p.Nome.ToLower() == nomeLimpo && (!idIgnorar.HasValue || p.Id != idIgnorar.Value));
        }

        public void Adicionar(TbProjeto projeto)
        {
            _context.TbProjetos.Add(projeto);
            _context.SaveChanges();
        }

        public void Atualizar(TbProjeto projeto)
        {
            _context.SaveChanges();
        }

        public void Remover(TbProjeto projeto)
        {
            _context.TbProjetos.Remove(projeto);
            _context.SaveChanges();
        }

        public List<TbUsuario> ObterUsuariosPorIds(List<Guid> ids)
        {
            return _context.TbUsuarios
                .Where(u => ids.Contains(u.Id) && u.EstaAtivo)
                .ToList();
        }
    }
}