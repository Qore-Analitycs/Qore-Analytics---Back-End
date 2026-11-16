using Microsoft.EntityFrameworkCore;
using QoreAnalytics.Context;
using QoreAnalytics.Interfaces;
using QoreAnalytics.Models;

namespace QoreAnalytics.Repositories
{
	public class PassosTesteRepository : IPassosTesteRepository
	{
		private readonly QaAnalitycsContext _context;

		public PassosTesteRepository(QaAnalitycsContext context)
		{
			_context = context;
		}

		public List<TbPassosTeste> Listar()
		{
			return _context.TbPassosTestes
				.AsNoTracking()
				.OrderBy(p => p.PlanoTesteId)
				.ThenBy(p => p.NumeroPasso)
				.ToList();
		}

		public List<TbPassosTeste> ListarPorPlanoId(int planoTesteId)
		{
			return _context.TbPassosTestes
				.AsNoTracking()
				.Where(p => p.PlanoTesteId == planoTesteId)
				.OrderBy(p => p.NumeroPasso)
				.ToList();
		}

		public TbPassosTeste? ObterPorId(int id)
		{
			return _context.TbPassosTestes
				.FirstOrDefault(p => p.Id == id);
		}

		public TbPlanosTeste? ObterPlanoPorId(int planoTesteId)
		{
			return _context.TbPlanosTestes
				.FirstOrDefault(p => p.Id == planoTesteId);
		}

		public bool NumeroPassoExiste(int planoTesteId, short numeroPasso, int? idIgnorar = null)
		{
			return _context.TbPassosTestes
				.Any(p => p.PlanoTesteId == planoTesteId &&
						  p.NumeroPasso == numeroPasso &&
						  (!idIgnorar.HasValue || p.Id != idIgnorar.Value));
		}

		public void Adicionar(TbPassosTeste passoTeste)
		{
			_context.TbPassosTestes.Add(passoTeste);
			_context.SaveChanges();
		}

		public void Atualizar(TbPassosTeste passoTeste)
		{
			_context.SaveChanges();
		}

		public void Remover(TbPassosTeste passoTeste)
		{
			_context.TbPassosTestes.Remove(passoTeste);
			_context.SaveChanges();
		}
	}
}