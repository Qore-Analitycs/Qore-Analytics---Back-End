using Microsoft.EntityFrameworkCore;
using QoreAnalytics.Context;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Interfaces;
using QoreAnalytics.Models;

namespace QoreAnalytics.Repositories
{
    public class RepositorioRepository : IRepositorioRepository
    {

        private readonly QaAnalitycsContext _context;

        public RepositorioRepository(QaAnalitycsContext context)
        {
            _context = context;
        }

        public void atualizarRepositorio(TbRepositoriosGit repositorio)
        {
            TbRepositoriosGit? existingRepositorio = _context.TbRepositoriosGits.Find(repositorio.Id);
            if (existingRepositorio != null)
            {
                existingRepositorio.SegredoWebhookCriptografado = repositorio.SegredoWebhookCriptografado;
                existingRepositorio.BranchPadrao = repositorio.BranchPadrao;

                _context.SaveChanges();
            }
        }

        public void criarRepositorio(TbRepositoriosGit repositorio)
        {
            _context.TbRepositoriosGits.Add(repositorio);
            _context.SaveChanges();
        }

        public void deletarRepositorio(int id)
        {
            TbRepositoriosGit? repositorio = _context.TbRepositoriosGits.Find(id);
            if (repositorio != null)
            {
                _context.TbRepositoriosGits.Remove(repositorio);
                _context.SaveChanges();
            }
        }

        public List<TbRepositoriosGit> listarRepositorios()
        {
            return _context.TbRepositoriosGits.ToList();
        }
    }
}
