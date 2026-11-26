using QoreAnalytics.Enums;
using QoreAnalytics.Models;

namespace QoreAnalytics.Interfaces
{
    public interface IProjetoRepository
    {
        List<TbProjeto> Listar();
        TbProjeto? ObterPorId(int id);
        bool NomeExiste(string nome, int? idIgnorar = null);
        void Adicionar(TbProjeto projeto);
        void Atualizar(TbProjeto projeto);
        void Remover(TbProjeto projeto);
        List<TbUsuario> ObterUsuariosPorIds(List<Guid> ids);
        Dictionary<int, (TpEmpresa Empresa, bool Ativo)> ObterMetadadosProjetos(IEnumerable<TbProjeto> projetos);
        (TpEmpresa Empresa, bool Ativo) ObterMetadadosProjeto(TbProjeto projeto);
        void SalvarMetadadosProjeto(int projetoId, TpEmpresa empresa, bool ativo);
    }
}
