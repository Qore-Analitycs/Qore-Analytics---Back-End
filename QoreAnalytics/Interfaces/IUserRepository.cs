using QoreAnalytics.Models;
using QoreAnalytics.Repositories;

namespace QoreAnalytics.Interfaces
{
    public interface IUserRepository
    {
        List<TbUsuario> ObterUsuarios();
        TbUsuario? ObterUsuarioPorId(Guid id);
        TbUsuario? ObterUsuarioPorEmail(string email);
        void DesativarUsuario(int id);
        void AlterarUsuario(TbUsuario usuario);
        void AtivarUsuario(int id);
        void CriarUsuario(TbUsuario usuario);
        
    }
}
