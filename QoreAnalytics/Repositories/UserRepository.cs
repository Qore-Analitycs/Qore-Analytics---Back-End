using QoreAnalytics.Context;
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

        public TbUsuario? ObterUsuarioPorEmail(string email)
        {
            return _context.TbUsuarios.FirstOrDefault(u => u.Email == email);
        }
    }
}
