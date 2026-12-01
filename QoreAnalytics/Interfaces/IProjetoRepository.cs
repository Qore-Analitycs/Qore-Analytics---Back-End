using QoreAnalytics.DTOs.PaginadoDto;
using QoreAnalytics.DTOs.ProjetoDTO;
using QoreAnalytics.Models;

namespace QoreAnalytics.Interfaces
{
    public interface IProjetoRepository
    {
        (List<TbProjeto> Itens, int Total) Listar(string? nome, int? empresaId, bool? status, int pagina, int tamanhoPagina);
        TbProjeto? ObterPorId(int id);
        bool NomeExiste(string nome, int? idIgnorar = null);
        void Adicionar(TbProjeto projeto);
        void Atualizar(TbProjeto projeto);
        void Remover(TbProjeto projeto);
        List<TbUsuario> ObterUsuariosPorIds(List<Guid> ids);
        List<TbProjetosUsuario> ObterVinculosDeUsuarios(List<Guid> usuariosIds);
        Dictionary<int, (int EmpresaId, string? EmpresaNome, bool Ativo)> ObterMetadadosProjetos(IEnumerable<TbProjeto> projetos);
        (int EmpresaId, string? EmpresaNome, bool Ativo) ObterMetadadosProjeto(TbProjeto projeto);
        void SalvarMetadadosProjeto(int projetoId, int empresaId, string empresaNome, bool ativo);
    }
}
