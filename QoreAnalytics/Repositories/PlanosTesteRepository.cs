using Microsoft.EntityFrameworkCore;
using QoreAnalytics.Context;
using QoreAnalytics.Interfaces;
using QoreAnalytics.Models;

namespace QoreAnalytics.Repositories
{
    public class PlanosTesteRepository : IPlanosTesteRepository
    {
        private readonly QaAnalitycsContext _context;

        public PlanosTesteRepository(QaAnalitycsContext context)
        {
            _context = context;
        }
        public List<TbPlanosTeste> Listar()
        {
            return _context.TbPlanosTestes.ToList();
        }

        public TbPlanosTeste? ObterPorId(int id)
        {
            return _context.TbPlanosTestes
                .FirstOrDefault(p => p.Id == id);
        }
        public void Adicionar(TbPlanosTeste planosTeste)
        {
            _context.TbPlanosTestes.Add(planosTeste);
            _context.SaveChanges();
        }

        public void Atualizar(TbPlanosTeste planosTeste)
        {
            _context.SaveChanges();
        }

        public void Remover(TbPlanosTeste planosTeste)
        {
            _context.TbPlanosTestes.Remove(planosTeste);
            _context.SaveChanges();
        }
        public TbProjeto? ObterProjetoPorId(int id)
        {
            return _context.TbProjetos
                .FirstOrDefault(p => p.Id == id);
        }
    }
}
