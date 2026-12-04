using QoreAnalytics.Models;

namespace QoreAnalytics.Interfaces
{
	public interface IPassosTesteRepository
	{
		List<TbPassosTeste> Listar();
		List<TbPassosTeste> ListarPorPlanoId(int planoTesteId);
		TbPassosTeste? ObterPorId(int id);
		TbPlanosTeste? ObterPlanoPorId(int planoTesteId);
		bool NumeroPassoExiste(int planoTesteId, short numeroPasso, int? idIgnorar = null);
		void Adicionar(TbPassosTeste passoTeste);
		void Atualizar(TbPassosTeste passoTeste);
		void Remover(TbPassosTeste passoTeste);
	}
}