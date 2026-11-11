using QoreAnalytics.Models;

namespace QoreAnalytics.Interfaces
{
    public interface    IPlanosTesteRepository
    {
        List<TbPlanosTeste> Listar();
        TbPlanosTeste? ObterPorId(int id);
        TbProjeto? ObterProjetoPorId(int id);
        void Adicionar(TbPlanosTeste planosteste);
        void Atualizar(TbPlanosTeste planosteste);
        void Remover(TbPlanosTeste planosteste);
    }
}
