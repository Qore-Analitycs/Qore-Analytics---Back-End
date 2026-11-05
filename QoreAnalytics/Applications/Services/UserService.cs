using QoreAnalytics.Applications.Autentication;
using QoreAnalytics.DTOs.AutenticacaoDto;
using QoreAnalytics.DTOs.UserDto;
using QoreAnalytics.Exceptions;
using QoreAnalytics.Interfaces;
using QoreAnalytics.Models;
using QoreAnalytics.Repositories;

namespace QoreAnalytics.Applications.Services
{
    public class UserService
    {
        private readonly IUserRepository _userRepository;

        public UserService(IUserRepository userRepository)
        {
            _userRepository = userRepository;
        }

        public List<ListarUsuarioDto> ObterUsuarios()
        {
            List<TbUsuario> usuarios = _userRepository.ObterUsuarios();

            List<ListarUsuarioDto> usuariosDto = usuarios.Select(usuario => new ListarUsuarioDto
            {
                Id = usuario.Id,
                Nome = usuario.Nome,
                Email = usuario.Email,
                Ativo = usuario.EstaAtivo,
                Cargo = usuario.Perfil?.Descricao,
                //Empresa = usuario.
            }).ToList();

            return usuariosDto;
        }
    }
}
