using QoreAnalytics.Interfaces;
using QoreAnalytics.Models;

namespace QoreAnalytics.Repositories
{
    public class UserRepository : IUserRepository
    {
        private readonly QaClaudeContext _context;

        public UserRepository(QaClaudeContext context)
        {
            _context = context;
        }

        public void AlterarUsuario(TbUsuario usuario)
        {
            throw new NotImplementedException();
        }

        public void AtivarUsuario(int id)
        {
            throw new NotImplementedException();
        }

        public TbUsuario CriarUsuario(TbUsuario usuario)
        {
            throw new NotImplementedException();
        }

        public void DesativarUsuario(int id)
        {
            throw new NotImplementedException();
        }

        public TbUsuario? ObterUsuarioPorEmail(string email)
        {
            return _context.TbUsuarios.FirstOrDefault(u => u.Email == email);
        }

        public TbUsuario? ObterUsuarioPorId(int id)
        {
            throw new NotImplementedException();
        }

        public List<TbUsuario> ObterUsuarios()
        {
            return _context.TbUsuarios.ToList();
        }
    }
}
