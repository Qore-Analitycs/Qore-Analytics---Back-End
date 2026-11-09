using Microsoft.EntityFrameworkCore;
using QoreAnalytics.Context;
using QoreAnalytics.Interfaces;
using QoreAnalytics.Models;

namespace QoreAnalytics.Repositories
{
    public class UserRepository : IUserRepository
    {
        private readonly QaAnalitycsContext _context;

        public UserRepository(QaAnalitycsContext context)
        {
            _context = context;
        }

        public void AlterarSenha(TbUsuario usuario)
        {
            TbUsuario? usuarioExistente = _context.Find<TbUsuario>(usuario.Id);

            if(usuarioExistente != null)
            {
                usuarioExistente.HashSenha = usuario.HashSenha;
                _context.SaveChanges();
            }
        }

        public void AlterarUsuario(TbUsuario usuario)
        {
            TbUsuario? usuarioExistente = _context.Find<TbUsuario>(usuario.Id);
            if (usuarioExistente != null)
            {
                usuarioExistente.Nome = usuario.Nome;
                usuarioExistente.Email = usuario.Email;
                _context.SaveChanges();
            }
        }

        public void AtivarUsuario(Guid id)
        {
            TbUsuario? usuario = _context.TbUsuarios.Find(id);

            usuario?.EstaAtivo = true;

            _context.SaveChanges();
        }

        public void CriarUsuario(TbUsuario usuario)
        {
            _context.TbUsuarios.Add(usuario);
            _context.SaveChanges();
        }

        public void DesativarUsuario(Guid id)
        {
            TbUsuario? usuario = _context.TbUsuarios.Find(id);

            usuario?.EstaAtivo = false;

            _context.SaveChanges();
        }

        public TbUsuario? getMe(string token)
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
