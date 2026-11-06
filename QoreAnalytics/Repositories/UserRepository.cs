using Microsoft.EntityFrameworkCore;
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

        public void AlterarUsuario(TbUsuario usuario)
        {
            throw new NotImplementedException();
        }

        public void AtivarUsuario(int id)
        {
            throw new NotImplementedException();
        }

        public void CriarUsuario(TbUsuario usuario)
        {
            _context.TbUsuarios.Add(usuario);
            _context.SaveChanges();
        }

        public void DesativarUsuario(int id)
        {
            throw new NotImplementedException();
        }

        public TbUsuario? ObterUsuarioPorEmail(string email)
        {
            return _context.TbUsuarios.FirstOrDefault(u => u.Email == email);
        }

        public TbUsuario? ObterUsuarioPorId(Guid id)
        {
            return _context.TbUsuarios.FirstOrDefault(u => u.Id == id);
        }

        public List<TbUsuario> ObterUsuarios()
        {
            return _context.TbUsuarios
            .Include(u => u.Perfil)
            .AsNoTracking()
            .ToList();
        }
    }
}
