using QoreAnalytics.Models;
using QoreAnalytics.Repositories;

namespace QoreAnalytics.Interfaces
{
    public interface IUserRepository
    {
        List<TbUsuario> ObterUsuarios();
        TbUsuario? ObterUsuarioPorId(Guid id);
        TbUsuario? ObterUsuarioPorEmail(string email);
        void DesativarUsuario(Guid id);
        void AlterarUsuario(TbUsuario usuario);
        void AlterarSenha(TbUsuario usuario);
        TbUsuario? getMe(string token);
        void AtivarUsuario(Guid id);
        void CriarUsuario(TbUsuario usuario);
        
    }
}
