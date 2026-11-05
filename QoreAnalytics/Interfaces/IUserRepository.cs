using QoreAnalytics.Models;
using QoreAnalytics.Repositories;

namespace QoreAnalytics.Interfaces
{
    public interface IUserRepository
    {

        TbUsuario? ObterUsuarioPorEmail(string email);
    }
}
